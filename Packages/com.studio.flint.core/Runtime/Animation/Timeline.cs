using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>What a timeline track changes.</summary>
    public enum TimelineProperty
    {
        /// <summary>World units added to the base position, to the right.</summary>
        PositionX,
        /// <summary>World units added to the base position, upwards.</summary>
        PositionY,
        /// <summary>Radians added to the base turn about the horizontal axis, see <see cref="Tilt2D"/>.</summary>
        RotationX,
        /// <summary>Radians added to the base turn about the vertical axis, see <see cref="Tilt2D"/>.</summary>
        RotationY,
        /// <summary>Radians added to the base <see cref="Sprite2D.Rotation"/>.</summary>
        RotationZ,
        /// <summary>Factor on the base width.</summary>
        ScaleX,
        /// <summary>Factor on the base height.</summary>
        ScaleY,
        /// <summary>Factor on the base opacity.</summary>
        Alpha,
        /// <summary>World units added to the base position of a 3D entity, away from a camera that is not turned.</summary>
        PositionZ,
        /// <summary>Factor on the base depth of a 3D entity.</summary>
        ScaleZ,
    }

    /// <summary>What a timeline does at its end.</summary>
    public enum TimelineLoop
    {
        /// <summary>Stops there.</summary>
        Once,
        /// <summary>Starts over.</summary>
        Loop,
        /// <summary>Runs back to the start, then forwards again.</summary>
        PingPong,
    }

    /// <summary>A value a track passes through at one moment.</summary>
    public readonly struct TimelineKey
    {
        /// <summary>Seconds from the start of the clip.</summary>
        public readonly float Time;
        /// <summary>The value, in the unit of the track's <see cref="TimelineProperty"/>.</summary>
        public readonly float Value;
        /// <summary>How the track moves from this key to the next one.</summary>
        public readonly Ease Ease;

        /// <summary>The two handles of <see cref="Core.Ease.Curve"/>, see <see cref="Easing.Bezier"/>; zero otherwise.</summary>
        public readonly float4 Curve;

        /// <summary>Creates a key.</summary>
        public TimelineKey(float time, float value, Ease ease = Ease.Linear)
        {
            Time = time;
            Value = value;
            Ease = ease;
            Curve = default;
        }

        /// <summary>Creates a key that moves to the next one along a curve of its own.</summary>
        public TimelineKey(float time, float value, float4 curve)
        {
            Time = time;
            Value = value;
            Ease = Ease.Curve;
            Curve = curve;
        }

        /// <summary>The key at another time and with another value, leaving it the same way.</summary>
        public TimelineKey With(float time, float value) =>
            Ease == Ease.Curve ? new TimelineKey(time, value, Curve) : new TimelineKey(time, value, Ease);
    }

    /// <summary>Handle of a clip in a <see cref="TimelineLibrary"/>. The default value is "no clip".</summary>
    public readonly struct TimelineId
    {
        /// <summary>Library index plus one.</summary>
        public readonly int Value;

        internal TimelineId(int value) => Value = value;
    }

    /// <summary>
    /// Plays a keyframe clip on an entity. <see cref="PlayTimelinesJob"/> writes the properties the clip has tracks
    /// for, relative to the base values taken when it started; everything else stays with the game.
    /// </summary>
    public struct Timeline2D
    {
        /// <summary>Clip being played.</summary>
        public TimelineId Clip;
        /// <summary>
        /// Seconds into the clip; for <see cref="TimelineLoop.PingPong"/> into the way there and back, see
        /// <see cref="TimelineClipData.LocalTime"/>.
        /// </summary>
        public float Time;
        /// <summary>Playback rate: 1 is normal, 0 holds, negative plays backwards.</summary>
        public float Speed;
        internal int finished;
        internal int started;
        internal TimelineId from;
        internal float fromTime;
        internal float fade;
        internal float faded;
        // Which properties the last step wrote, a bit each.
        internal int written;
        /// <summary>Position the position tracks add to.</summary>
        public float2 Position;
        /// <summary>Scale the scale tracks multiply.</summary>
        public float2 Scale;
        /// <summary>Tilt the x and y rotation tracks add to.</summary>
        public float2 Tilt;
        /// <summary>Rotation the z rotation track adds to.</summary>
        public float Rotation;
        /// <summary>Color whose opacity the alpha track multiplies.</summary>
        public uint Color;

        /// <summary>Whether a clip that plays once has reached its end in the direction of play.</summary>
        public bool Finished => finished != 0;

        /// <summary>Whether a <see cref="CrossFade"/> is still under way.</summary>
        public bool Fading => from.Value != 0;

        /// <summary>
        /// Starts another clip of the entity from its beginning and blends into it over <paramref name="duration"/>
        /// seconds, while the clip that was playing runs on underneath. Both are relative to the same base values.
        /// Calling it again during a blend starts from the newer of the two clips.
        /// </summary>
        public void CrossFade(TimelineId clip, float duration)
        {
            from = duration > 0 ? Clip : default;
            fromTime = Time;
            fade = duration;
            faded = 0;
            Clip = clip;
            Time = 0;
            started = 0;
            finished = 0;
        }

        /// <summary>A timeline starting at the beginning of a clip, relative to what the entity looks like now.</summary>
        public static Timeline2D Play(TimelineId clip, Position2D position, Sprite2D sprite, Tilt2D tilt, float speed = 1) =>
            new Timeline2D
            {
                Clip = clip, Speed = speed, Position = position.Value, Scale = sprite.Scale, Tilt = tilt.Angles,
                Rotation = sprite.Rotation, Color = sprite.Color,
            };

        /// <summary>
        /// Like the other overload for a child, whose place, turn and size are its local ones, see <see cref="Child2D"/>.
        /// </summary>
        public static Timeline2D Play(TimelineId clip, in Child2D child, Sprite2D sprite, Tilt2D tilt, float speed = 1) =>
            new Timeline2D
            {
                Clip = clip, Speed = speed, Position = child.Position, Scale = child.Scale, Tilt = tilt.Angles,
                Rotation = child.Rotation, Color = sprite.Color,
            };
    }

    /// <summary>
    /// What the last step of <see cref="PlayTimelinesJob"/> made of the properties of one timeline, in the units of
    /// <see cref="TimelineProperty"/>; for what poses more than the job does, such as 3D entities.
    /// </summary>
    public unsafe struct TimelinePose
    {
        internal const int Count = (int)TimelineProperty.ScaleZ + 1;
        internal fixed float values[Count];
        internal int tracked;

        /// <summary>Whether the property is written: a clip being played or faded from has a track for it.</summary>
        public bool Has(TimelineProperty property) => (tracked & 1 << (int)property) != 0;

        /// <summary>The value of a property that <see cref="Has"/> answers true for.</summary>
        public float this[TimelineProperty property] => values[(int)property];
    }

    internal static unsafe class TimelineMath
    {
        // Keys are in ascending time and there is at least one.
        public static float Sample(TimelineKey* keys, int count, float time)
        {
            var low = 0;
            var high = count - 1;
            if (time <= keys[0].Time) return keys[0].Value;
            if (time >= keys[high].Time) return keys[high].Value;
            while (high - low > 1)
            {
                var middle = (low + high) >> 1;
                if (keys[middle].Time <= time) low = middle;
                else high = middle;
            }

            var from = keys[low];
            var to = keys[high];
            var share = (time - from.Time) / (to.Time - from.Time);
            var eased = from.Ease == Ease.Curve ? Easing.Bezier(from.Curve, share) : Easing.Apply(from.Ease, share);
            return math.lerp(from.Value, to.Value, eased);
        }

        // The stored time for a time that has run on: clamped, or wrapped into one period.
        public static float Advance(float length, TimelineLoop loop, float time)
        {
            if (!math.isfinite(time)) return 0;
            if (loop == TimelineLoop.Once) return math.clamp(time, 0, length);
            var period = loop == TimelineLoop.PingPong ? 2 * length : length;
            if (time >= 0 && time < period) return time;
            // Inline instead of "%", which is a library call.
            time -= period * math.floor(time / period);
            // Rounding can land on the period itself or just below zero.
            return time >= 0 && time < period ? time : 0;
        }

        public static float Local(float length, TimelineLoop loop, float stored) =>
            loop == TimelineLoop.PingPong && stored > length ? 2 * length - stored : stored;
    }
}

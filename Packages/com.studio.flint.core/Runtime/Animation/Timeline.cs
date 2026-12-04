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

        /// <summary>Creates a key.</summary>
        public TimelineKey(float time, float value, Ease ease = Ease.Linear)
        {
            Time = time;
            Value = value;
            Ease = ease;
        }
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
            return math.lerp(from.Value, to.Value, Easing.Apply(from.Ease, (time - from.Time) / (to.Time - from.Time)));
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

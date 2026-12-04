using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// Advances every <see cref="Timeline2D"/> by delta time and poses its entity. Run it in the fixed step. Timelines
    /// of unknown clips are left alone; a time or speed that is not finite restarts the clip. A delta time of zero poses
    /// without advancing.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct PlayTimelinesJob : IJob
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.PlayTimelines");

        /// <summary>Timelines to advance.</summary>
        public ComponentView<Timeline2D> Timelines;
        /// <summary>Positions to move.</summary>
        public ComponentView<Position2D> Positions;
        /// <summary>Sprites to turn, scale and fade.</summary>
        public ComponentView<Sprite2D> Sprites;
        /// <summary>Tilts for the x and y rotation tracks; entities without one do not tilt.</summary>
        public ComponentView<Tilt2D> Tilts;
        /// <summary>
        /// Children, whose position, turn and size tracks change their local values; default when there are none.
        /// </summary>
        public ComponentView<Child2D> Children;
        /// <summary>The clips.</summary>
        public TimelineView Clips;
        /// <summary>Step length in seconds.</summary>
        public float DeltaTime;

        /// <inheritdoc />
        public void Execute()
        {
            Marker.Begin();
            for (var i = 0; i < Timelines.Count; i++)
            {
                ref var timeline = ref Timelines.Data[i];
                var id = timeline.Clip.Value - 1;
                if ((uint)id >= (uint)Clips.Count) continue;
                var clip = Clips.Clips[id];

                var time = TimelineMath.Advance(clip.Length, clip.Loop, timeline.Time + DeltaTime * timeline.Speed);
                var ended = clip.Loop == TimelineLoop.Once
                            && (timeline.Speed > 0 && time >= clip.Length || timeline.Speed < 0 && time <= 0);
                timeline.finished = ended ? 1 : 0;
                timeline.Time = time;

                var local = TimelineMath.Local(clip.Length, clip.Loop, time);
                var entity = Timelines.Entities[i];
                var position = Positions.IndexOf(entity);
                var sprite = Sprites.IndexOf(entity);
                var tilt = Tilts.IndexOf(entity);
                // A child is placed from its local values, so those are what move.
                var child = Children.IndexOf(entity);
                for (var t = 0; t < clip.TrackCount; t++)
                {
                    var track = Clips.Tracks[clip.FirstTrack + t];
                    var value = TimelineMath.Sample(Clips.Keys + track.FirstKey, track.KeyCount, local);
                    switch (track.Property)
                    {
                        case TimelineProperty.PositionX:
                            if (child >= 0) Children.Data[child].Position.x = timeline.Position.x + value;
                            else if (position >= 0) Positions.Data[position].Value.x = timeline.Position.x + value;
                            break;
                        case TimelineProperty.PositionY:
                            if (child >= 0) Children.Data[child].Position.y = timeline.Position.y + value;
                            else if (position >= 0) Positions.Data[position].Value.y = timeline.Position.y + value;
                            break;
                        case TimelineProperty.RotationX:
                            if (tilt >= 0) Tilts.Data[tilt].Angles.x = timeline.Tilt.x + value;
                            break;
                        case TimelineProperty.RotationY:
                            if (tilt >= 0) Tilts.Data[tilt].Angles.y = timeline.Tilt.y + value;
                            break;
                        case TimelineProperty.RotationZ:
                            if (child >= 0) Children.Data[child].Rotation = timeline.Rotation + value;
                            else if (sprite >= 0) Sprites.Data[sprite].Rotation = timeline.Rotation + value;
                            break;
                        case TimelineProperty.ScaleX:
                            if (child >= 0) Children.Data[child].Scale.x = timeline.Scale.x * value;
                            else if (sprite >= 0) Sprites.Data[sprite].Scale.x = timeline.Scale.x * value;
                            break;
                        case TimelineProperty.ScaleY:
                            if (child >= 0) Children.Data[child].Scale.y = timeline.Scale.y * value;
                            else if (sprite >= 0) Sprites.Data[sprite].Scale.y = timeline.Scale.y * value;
                            break;
                        case TimelineProperty.Alpha:
                            if (sprite >= 0) Sprites.Data[sprite].Color = Faded(timeline.Color, value);
                            break;
                    }
                }
            }

            Marker.End();
        }

        // Alpha is the highest byte.
        private static uint Faded(uint color, float factor) =>
            color & 0x00FFFFFFu | (uint)math.clamp((color >> 24) * factor + 0.5f, 0, 255) << 24;
    }
}

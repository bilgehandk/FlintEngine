using Flint.Core;
using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core3D
{
    /// <summary>
    /// The transform the tracks of a <see cref="Timeline2D"/> on a 3D entity are relative to, taken when it started.
    /// </summary>
    public struct TimelineBase3D
    {
        /// <summary>Position the position tracks add to.</summary>
        public float3 Position;
        /// <summary>Rotation the rotation tracks turn further.</summary>
        public quaternion Rotation;
        /// <summary>Scale the scale tracks multiply.</summary>
        public float3 Scale;

        /// <summary>
        /// <paramref name="rotation"/> turned further by radians about the world axes, applied z, x, then y, as the
        /// rotation tracks do.
        /// </summary>
        public static quaternion Turned(quaternion rotation, float3 radians) => math.mul(quaternion.EulerZXY(radians), rotation);
    }

    /// <summary>
    /// Poses 3D entities from their timelines; run it after <see cref="PlayTimelinesJob"/>. Only the properties the clip
    /// has tracks for are written, relative to the <see cref="TimelineBase3D"/>; everything else stays with the game.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct PoseTimelines3DJob : IJob
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.PoseTimelines3D");

        /// <summary>The entities posed and what their tracks are relative to.</summary>
        public ComponentView<TimelineBase3D> Bases;
        /// <summary>Their timelines.</summary>
        public ComponentView<Timeline2D> Timelines;
        /// <summary>Positions to move.</summary>
        public ComponentView<Position3D> Positions;
        /// <summary>Rotations to turn; entities without one do not turn.</summary>
        public ComponentView<Rotation3D> Rotations;
        /// <summary>Scales to change; entities without one keep their size.</summary>
        public ComponentView<Scale3D> Scales;
        /// <summary>The clips.</summary>
        public TimelineView Clips;

        /// <inheritdoc />
        public unsafe void Execute()
        {
            Marker.Begin();
            for (var i = 0; i < Bases.Count; i++)
            {
                var entity = Bases.Entities[i];
                var playing = Timelines.IndexOf(entity);
                if (playing < 0 || !Clips.TryPose(Timelines.Data[playing], out var pose)) continue;
                var from = Bases.Data[i];

                var position = Positions.IndexOf(entity);
                if (position >= 0)
                {
                    ref var value = ref Positions.Data[position].Value;
                    if (pose.Has(TimelineProperty.PositionX)) value.x = from.Position.x + pose[TimelineProperty.PositionX];
                    if (pose.Has(TimelineProperty.PositionY)) value.y = from.Position.y + pose[TimelineProperty.PositionY];
                    if (pose.Has(TimelineProperty.PositionZ)) value.z = from.Position.z + pose[TimelineProperty.PositionZ];
                }

                var rotation = Rotations.IndexOf(entity);
                var turns = pose.Has(TimelineProperty.RotationX) || pose.Has(TimelineProperty.RotationY)
                            || pose.Has(TimelineProperty.RotationZ);
                if (rotation >= 0 && turns)
                {
                    // An untracked angle rests at zero, which turns nothing.
                    var radians = new float3(pose[TimelineProperty.RotationX], pose[TimelineProperty.RotationY],
                        pose[TimelineProperty.RotationZ]);
                    var start = math.lengthsq(from.Rotation.value) < 1e-8f ? quaternion.identity : from.Rotation;
                    Rotations.Data[rotation].Value = TimelineBase3D.Turned(start, radians);
                }

                var scale = Scales.IndexOf(entity);
                if (scale < 0) continue;
                ref var size = ref Scales.Data[scale].Value;
                if (pose.Has(TimelineProperty.ScaleX)) size.x = from.Scale.x * pose[TimelineProperty.ScaleX];
                if (pose.Has(TimelineProperty.ScaleY)) size.y = from.Scale.y * pose[TimelineProperty.ScaleY];
                if (pose.Has(TimelineProperty.ScaleZ)) size.z = from.Scale.z * pose[TimelineProperty.ScaleZ];
            }

            Marker.End();
        }
    }
}

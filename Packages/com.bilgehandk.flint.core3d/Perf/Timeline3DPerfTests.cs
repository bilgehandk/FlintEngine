using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core3D.Perf
{
    public sealed class Timeline3DPerfTests
    {
        // 5k posed entities, each with a track for all nine properties of space.
        [Test, Performance, Category("Performance")]
        public void Timeline3D_Pose5k()
        {
            const int count = 5000;
            var properties = new[]
            {
                TimelineProperty.PositionX, TimelineProperty.PositionY, TimelineProperty.PositionZ, TimelineProperty.RotationX,
                TimelineProperty.RotationY, TimelineProperty.RotationZ, TimelineProperty.ScaleX, TimelineProperty.ScaleY,
                TimelineProperty.ScaleZ,
            };
            var tracks = new TimelineTrackData[properties.Length];
            for (var t = 0; t < tracks.Length; t++)
                tracks[t] = new TimelineTrackData(properties[t], new[] { new TimelineKey(0, 1), new TimelineKey(2, 2) });

            using var library = new TimelineLibrary();
            library.Add(new TimelineAsset(new[] { new TimelineClipData("e", "c", 2, TimelineLoop.PingPong, tracks) }));
            using var world = new World(count);
            var timelines = world.Register<Timeline2D>(count);
            var bases = world.Register<TimelineBase3D>(count);
            var positions = world.Register<Position3D>(count);
            var rotations = world.Register<Rotation3D>(count);
            var scales = world.Register<Scale3D>(count);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                timelines.Add(e, Timeline2D.Play(library.Find("e", "c"), default, default, default));
                bases.Add(e, new TimelineBase3D { Rotation = quaternion.identity, Scale = 1 });
                positions.Add(e, default);
                rotations.Add(e, default);
                scales.Add(e, default);
            }

            new PlayTimelinesJob { Timelines = timelines.View(), Clips = library.View(), DeltaTime = 0.3f }.Run();
            Action pose = () => new PoseTimelines3DJob
            {
                Bases = bases.View(), Timelines = timelines.View(), Positions = positions.View(),
                Rotations = rotations.View(), Scales = scales.View(), Clips = library.View(),
            }.Run();
            PerfGate.Measure("timeline.pose3d.5k", 2.0, pose, samples: 100);
        }
    }
}

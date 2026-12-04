using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class TimelinePerfTests
    {
        // 10k posed entities, each with a track for all eight properties and eight keys per track.
        [Test, Performance, Category("Performance")]
        public void Timeline_Play10k()
        {
            const int count = 10000;
            var tracks = new TimelineTrackData[8];
            for (var t = 0; t < tracks.Length; t++)
            {
                var keys = new TimelineKey[8];
                for (var k = 0; k < keys.Length; k++) keys[k] = new TimelineKey(k * 0.25f, k % 3, (Ease)(k % 7));
                tracks[t] = new TimelineTrackData((TimelineProperty)t, keys);
            }

            using var library = new TimelineLibrary();
            library.Add(new TimelineAsset(new[] { new TimelineClipData("e", "c", 2, TimelineLoop.PingPong, tracks) }));
            using var world = new World(count);
            var timelines = world.Register<Timeline2D>(count);
            var positions = world.Register<Position2D>(count);
            var sprites = world.Register<Sprite2D>(count);
            var tilts = world.Register<Tilt2D>(count);
            var random = new FlintRandom(11);
            var sprite = new Sprite2D { Color = uint.MaxValue, Scale = 1 };
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                var timeline = Timeline2D.Play(library.Find("e", "c"), default, sprite, default);
                timeline.Time = random.NextFloat(0, 4);
                timelines.Add(e, timeline);
                positions.Add(e, default);
                sprites.Add(e, sprite);
                tilts.Add(e, default);
            }

            Action step = () => new PlayTimelinesJob
            {
                Timelines = timelines.View(), Positions = positions.View(), Sprites = sprites.View(), Tilts = tilts.View(),
                Clips = library.View(), DeltaTime = 1f / 60,
            }.Run();
            PerfGate.Measure("timeline.play.10k", 2.0, step, samples: 100);
        }
    }
}

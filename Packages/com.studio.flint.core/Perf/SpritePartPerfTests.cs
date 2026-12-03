using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class SpritePartPerfTests
    {
        // A thousand sliced panels, half of them cut by the edge of a scrolled list.
        [Test, Performance, Category("Performance")]
        public void NineSlice_Draw1kAndClip()
        {
            using var library = new SpriteLibrary();
            library.Add("panel", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            var slice = NineSlice.Create(library, "panel", 0.5f);
            using var stream = new SpriteStream(9000);
            var window = new Rect2D(new float2(-1000, 0), new float2(1000, 62));
            Action frame = () =>
            {
                stream.Clear();
                for (var i = 0; i < 1000; i++)
                {
                    var min = new float2(i % 10 * 12, i / 10 * 1.25f);
                    slice.Draw(stream, new Rect2D(min, min + new float2(10, 1.2f)), 0.5f, uint.MaxValue, 0);
                }

                stream.Clip(0, window, library.Table);
            };
            PerfGate.Measure("sprite.nineslice.clip.1k", 2.0, frame, samples: 100);
            Assert.Greater(stream.Count, 4000);
            Assert.Less(stream.Count, 5000);
            Assert.AreEqual(0, stream.GrowthCount);
        }
    }
}

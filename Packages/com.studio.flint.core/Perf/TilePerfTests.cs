using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class TilePerfTests
    {
        // A screen of 120 x 68 tiles out of a fully painted 512 x 512 map.
        [Test, Performance, Category("Performance")]
        public void Tiles_DrawAScreenfulOfALargeMap()
        {
            const int side = 512;
            using var library = new SpriteLibrary();
            library.Add("a", new SpriteInfo { Uv = 1, Size = 1, Pivot = 0.5f });
            var cells = new byte[side * side];
            for (var i = 0; i < cells.Length; i++) cells[i] = 1;
            using var level = TileLevel.Create(new TileMapAsset(1, 0, 0, new[] { new TileKind("a", true) }, side, cells), library);
            using var stream = new SpriteStream(8192);
            var view = new Rect2D(new float2(100, 100), new float2(220, 168));
            Action frame = () =>
            {
                stream.Clear();
                level.Draw(stream, view);
            };
            PerfGate.Measure("tilemap.draw.8k", 1.0, frame, samples: 100);
            Assert.AreEqual(120 * 68, stream.Count);
            Assert.AreEqual(0, stream.GrowthCount);
        }
    }
}

using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class PathPerfTests
    {
        // The longest kind of search a village or dungeon asks for: through walls with one gap, alternating ends.
        [Test, Performance, Category("Performance")]
        public void PathFinder_ThroughASerpentine128()
        {
            using var map = new Tilemap(128, 128, 0, 1);
            for (var x = 3; x < 128; x += 4)
            for (var y = 0; y < 127; y++)
                map.SetSolid(new int2(x, (x / 4 & 1) == 0 ? y : y + 1), true);
            using var finder = new PathFinder(128 * 128);
            var view = map.View();
            var found = false;
            Action frame = () => found = finder.TryFind(view, 0, new int2(126, 126));
            PerfGate.Measure("path.find.128x128", 2.0, frame, samples: 100);
            Assert.IsTrue(found);
            Assert.Greater(finder.Count, 3000);
            AllocAssert.Zero(frame);
        }
    }
}

using System;
using System.Collections.Generic;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class PathFinderTests
    {
        private readonly List<Tilemap> maps = new List<Tilemap>();
        private PathFinder finder;

        [SetUp]
        public void SetUp() => finder = new PathFinder(400);

        [TearDown]
        public void TearDown()
        {
            finder.Dispose();
            foreach (var map in maps) map.Dispose();
            maps.Clear();
        }

        // Rows from the top; # is solid.
        private Tilemap Map(params string[] rows)
        {
            var map = new Tilemap(rows[0].Length, rows.Length, 0, 1);
            maps.Add(map);
            for (var r = 0; r < rows.Length; r++)
            for (var x = 0; x < rows[r].Length; x++)
                map.SetSolid(new int2(x, rows.Length - 1 - r), rows[r][x] == '#');
            return map;
        }

        private void AssertWalkable(Tilemap map, int2 from, int2 to)
        {
            var at = from;
            for (var i = 0; i < finder.Count; i++)
            {
                Assert.AreEqual(1, math.csum(math.abs(finder[i] - at)), "one step to a side");
                at = finder[i];
                Assert.IsFalse(map.IsSolid(at));
            }

            Assert.AreEqual(to, at);
        }

        [Test]
        public void AFreeRow_IsWalkedStraight()
        {
            var map = Map(".....");
            Assert.IsTrue(finder.TryFind(map.View(), new int2(0, 0), new int2(4, 0)));
            Assert.AreEqual(4, finder.Count);
            Assert.AreEqual(new int2(1, 0), finder[0]);
            Assert.AreEqual(new int2(4, 0), finder[3]);
            Assert.Throws<ArgumentOutOfRangeException>(() => { var _ = finder[4]; });
            Assert.Throws<ArgumentOutOfRangeException>(() => { var _ = finder[-1]; });
            Assert.IsTrue(finder.TryFind(map.View(), new int2(2, 0), new int2(2, 0)));
            Assert.AreEqual(0, finder.Count);
        }

        [Test]
        public void AWall_IsWalkedAround()
        {
            var map = Map(
                "...#...",
                "...#...",
                "...#...",
                ".......");
            var from = new int2(0, 3);
            var to = new int2(6, 3);
            Assert.IsTrue(finder.TryFind(map.View(), from, to));
            Assert.AreEqual(12, finder.Count);
            AssertWalkable(map, from, to);
        }

        [Test]
        public void ThereIsNoPath_IntoWalls_OutOfTheMap_OrThroughThem()
        {
            var map = Map(
                "..#..",
                "..#..");
            var from = new int2(0, 0);
            Assert.IsTrue(finder.TryFind(map.View(), from, new int2(1, 1)));
            Assert.IsFalse(finder.TryFind(map.View(), from, new int2(4, 0)));
            Assert.AreEqual(0, finder.Count);
            Assert.IsFalse(finder.TryFind(map.View(), from, new int2(2, 0)));
            Assert.IsFalse(finder.TryFind(map.View(), from, new int2(5, 0)));
            Assert.IsFalse(finder.TryFind(map.View(), new int2(-1, 0), from));
        }

        [Test]
        public void OnRandomMaps_ThePathIsAsShortAsAFloodFindsIt()
        {
            var random = new FlintRandom(11);
            var found = 0;
            for (var round = 0; round < 300; round++)
            {
                var map = new Tilemap(20, 20, 0, 1);
                maps.Add(map);
                for (var y = 0; y < 20; y++)
                for (var x = 0; x < 20; x++)
                    map.SetSolid(new int2(x, y), random.NextInt(0, 100) < 28);
                var from = new int2(random.NextInt(0, 20), random.NextInt(0, 20));
                var to = new int2(random.NextInt(0, 20), random.NextInt(0, 20));
                map.SetSolid(from, false);
                var steps = Flood(map, from, to);
                Assert.AreEqual(steps >= 0, finder.TryFind(map.View(), from, to), $"round {round}");
                if (steps < 0) continue;
                found++;
                Assert.AreEqual(steps, finder.Count, $"round {round}");
                AssertWalkable(map, from, to);
            }

            Assert.Greater(found, 100);
        }

        private static int Flood(Tilemap map, int2 from, int2 to)
        {
            var distance = new Dictionary<int2, int> { [from] = 0 };
            var open = new Queue<int2>();
            open.Enqueue(from);
            var sides = new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };
            while (open.Count > 0)
            {
                var at = open.Dequeue();
                if (math.all(at == to)) return distance[at];
                foreach (var side in sides)
                {
                    var next = at + side;
                    if (math.any(next < 0 | next >= map.Size) || map.IsSolid(next) || distance.ContainsKey(next)) continue;
                    distance[next] = distance[at] + 1;
                    open.Enqueue(next);
                }
            }

            return -1;
        }

        [Test]
        public void AMapThatIsTooLarge_AndADisposedFinder_AreRefused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new PathFinder(0));
            var map = new Tilemap(21, 20, 0, 1);
            maps.Add(map);
            Assert.Throws<ArgumentException>(() => finder.TryFind(map.View(), 0, 1));
            finder.Dispose();
            Assert.Throws<ObjectDisposedException>(() => finder.TryFind(Map("..").View(), 0, 1));
        }

        [Test]
        public void Finding_AllocatesNothing()
        {
            var map = Map(
                "....#.....",
                ".##.#.###.",
                ".#......#.",
                ".#.####...");
            var view = map.View();
            AllocAssert.Zero(() =>
            {
                finder.TryFind(view, 0, new int2(9, 3));
                finder.TryFind(view, new int2(9, 0), new int2(0, 3));
            });
        }
    }
}

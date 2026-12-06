using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class TilemapTests
    {
        // 8x6 tiles of size 1 with the origin at (0,0).
        private Tilemap map;

        [SetUp]
        public void SetUp() => map = new Tilemap(8, 6, float2.zero, 1);

        [TearDown]
        public void TearDown() => map.Dispose();

        private (float2 center, TileHits hits) Move(float2 center, float2 half, float2 delta)
        {
            var hits = map.View().Move(ref center, half, delta);
            return (center, hits);
        }

        private static void Near(float2 expected, float2 actual)
        {
            Assert.AreEqual(expected.x, actual.x, 1e-4f, "x");
            Assert.AreEqual(expected.y, actual.y, 1e-4f, "y");
        }

        [Test]
        public void NewMap_IsEmpty_AndRemembersSolidTiles()
        {
            Assert.AreEqual(new int2(8, 6), map.Size);
            Assert.IsFalse(map.IsSolid(new int2(2, 3)));
            map.SetSolid(new int2(2, 3), true);
            Assert.IsTrue(map.IsSolid(new int2(2, 3)));
            Assert.IsFalse(map.IsSolid(new int2(3, 2)));
            map.SetSolid(new int2(2, 3), false);
            Assert.IsFalse(map.IsSolid(new int2(2, 3)));
        }

        [TestCase(-1, 0)]
        [TestCase(8, 0)]
        [TestCase(0, -1)]
        [TestCase(0, 6)]
        public void OutsideTheMap_IsEmpty_AndCannotBeSet(int x, int y)
        {
            Assert.IsFalse(map.IsSolid(new int2(x, y)));
            Assert.Throws<ArgumentOutOfRangeException>(() => map.SetSolid(new int2(x, y), true));
        }

        [Test]
        public void CellAt_UsesOriginAndTileSize()
        {
            using var shifted = new Tilemap(4, 4, new float2(-10, 5), 2);
            Assert.AreEqual(new int2(0, 0), shifted.CellAt(new float2(-9.9f, 5.1f)));
            Assert.AreEqual(new int2(1, 2), shifted.CellAt(new float2(-8, 9)));
            Assert.AreEqual(new int2(-1, -1), shifted.CellAt(new float2(-10.1f, 4.9f)));
        }

        [TestCase(0, 1, 1f)]
        [TestCase(1, 0, 1f)]
        [TestCase(1, 1, 0f)]
        [TestCase(1, 1, -1f)]
        [TestCase(1, 1, float.NaN)]
        [TestCase(1, 1, float.PositiveInfinity)]
        [TestCase(100000, 100000, 1f)]
        public void Constructor_RejectsInvalidArguments(int width, int height, float tileSize)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Tilemap(width, height, 0, tileSize));
        }

        [TestCase(float.NaN)]
        [TestCase(float.NegativeInfinity)]
        public void Constructor_RejectsAnOriginThatIsNotFinite(float bad)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Tilemap(2, 2, new float2(0, bad), 1));
        }

        [Test]
        public void Move_ThroughEmptySpace_GoesTheWholeWay()
        {
            var (center, hits) = Move(new float2(1.5f, 1.5f), 0.4f, new float2(3, 2));
            Near(new float2(4.5f, 3.5f), center);
            Assert.AreEqual(TileHits.None, hits);
        }

        [Test]
        public void Move_StopsAtAWallOnEachSide()
        {
            map.SetSolid(new int2(5, 2), true);
            map.SetSolid(new int2(1, 2), true);
            map.SetSolid(new int2(3, 4), true);
            map.SetSolid(new int2(3, 0), true);
            var start = new float2(3.5f, 2.5f);

            var right = Move(start, 0.4f, new float2(5, 0));
            Near(new float2(4.6f, 2.5f), right.center);
            Assert.AreEqual(TileHits.Right, right.hits);

            var left = Move(start, 0.4f, new float2(-5, 0));
            Near(new float2(2.4f, 2.5f), left.center);
            Assert.AreEqual(TileHits.Left, left.hits);

            var up = Move(start, 0.4f, new float2(0, 5));
            Near(new float2(3.5f, 3.6f), up.center);
            Assert.AreEqual(TileHits.Up, up.hits);

            var down = Move(start, 0.4f, new float2(0, -5));
            Near(new float2(3.5f, 1.4f), down.center);
            Assert.AreEqual(TileHits.Down, down.hits);
        }

        [Test]
        public void Move_AgainstAWall_SlidesAlongIt()
        {
            for (var y = 0; y < 6; y++) map.SetSolid(new int2(4, y), true);
            var (center, hits) = Move(new float2(3.5f, 1.5f), 0.4f, new float2(2, 2));
            Near(new float2(3.6f, 3.5f), center);
            Assert.AreEqual(TileHits.Right, hits);
        }

        [Test]
        public void Move_IntoACorner_ReportsBothSides()
        {
            for (var i = 0; i < 6; i++)
            {
                map.SetSolid(new int2(5, i), true);
                map.SetSolid(new int2(i, 4), true);
            }

            var (center, hits) = Move(new float2(3.5f, 2.5f), 0.5f, new float2(10, 10));
            Near(new float2(4.5f, 3.5f), center);
            Assert.AreEqual(TileHits.Right | TileHits.Up, hits);
        }

        [Test]
        public void Move_Fast_DoesNotTunnelThroughAThinWall()
        {
            map.SetSolid(new int2(4, 1), true);
            var (center, hits) = Move(new float2(0.5f, 1.5f), 0.25f, new float2(1e9f, 0));
            Near(new float2(3.75f, 1.5f), center);
            Assert.AreEqual(TileHits.Right, hits);
        }

        [Test]
        public void Move_RestingAgainstTiles_StaysFreeToSlide()
        {
            for (var x = 0; x < 8; x++) map.SetSolid(new int2(x, 0), true);
            // Standing exactly on the floor: moving sideways must not catch on the floor tiles.
            var slide = Move(new float2(1.5f, 1.5f), 0.5f, new float2(3, 0));
            Near(new float2(4.5f, 1.5f), slide.center);
            Assert.AreEqual(TileHits.None, slide.hits);
            var push = Move(new float2(1.5f, 1.5f), 0.5f, new float2(0, -1));
            Near(new float2(1.5f, 1.5f), push.center);
            Assert.AreEqual(TileHits.Down, push.hits);
        }

        [Test]
        public void Move_ThroughAGapOfExactlyItsHeight_Fits()
        {
            map.SetSolid(new int2(4, 1), true);
            map.SetSolid(new int2(4, 3), true);
            var (center, hits) = Move(new float2(1.5f, 2.5f), 0.5f, new float2(5, 0));
            Near(new float2(6.5f, 2.5f), center);
            Assert.AreEqual(TileHits.None, hits);
        }

        [Test]
        public void Move_StartingInsideATile_CanLeaveIt()
        {
            map.SetSolid(new int2(2, 2), true);
            var (center, hits) = Move(new float2(2.5f, 2.5f), 0.3f, new float2(2, 0));
            Near(new float2(4.5f, 2.5f), center);
            Assert.AreEqual(TileHits.None, hits);
        }

        [Test]
        public void Move_FromOutsideTheMap_StillHitsItsTiles()
        {
            map.SetSolid(new int2(0, 2), true);
            var (center, hits) = Move(new float2(-20, 2.5f), 0.4f, new float2(40, 0));
            Near(new float2(-0.4f, 2.5f), center);
            Assert.AreEqual(TileHits.Right, hits);
            var past = Move(new float2(-20, -20), 0.4f, new float2(40, 0));
            Near(new float2(20, -20), past.center);
            Assert.AreEqual(TileHits.None, past.hits);
        }

        [Test]
        public void Move_WithOriginAndTileSize_UsesWorldUnits()
        {
            using var shifted = new Tilemap(4, 4, new float2(-4, -4), 2);
            shifted.SetSolid(new int2(2, 1), true);
            var center = new float2(-3, -1);
            var hits = shifted.View().Move(ref center, 0.5f, new float2(10, 0));
            Near(new float2(-0.5f, -1), center);
            Assert.AreEqual(TileHits.Right, hits);
        }

        [Test]
        public void Move_InvalidInput_DoesNotMoveOrIgnoresTiles()
        {
            map.SetSolid(new int2(4, 1), true);
            var stuck = Move(new float2(1.5f, 1.5f), 0.4f, new float2(float.NaN, float.PositiveInfinity));
            Near(new float2(1.5f, 1.5f), stuck.center);
            // A body without a size does not touch tiles.
            var ghost = Move(new float2(1.5f, 1.5f), 0, new float2(5, 0));
            Near(new float2(6.5f, 1.5f), ghost.center);
            Assert.AreEqual(TileHits.None, ghost.hits);
        }

        // Oracle: advance in tiny steps, one axis after the other, and stop before the first overlap.
        [Test]
        public void Move_MatchesSmallSteps_OnRandomMaps()
        {
            const float step = 0.002f;
            var random = new FlintRandom(21);
            var blocked = 0;
            for (var n = 0; n < 600; n++)
            {
                using var random16 = new Tilemap(16, 16, float2.zero, 1);
                for (var i = 0; i < 50; i++) random16.SetSolid(new int2(random.NextInt(0, 16), random.NextInt(0, 16)), true);
                var half = new float2(random.NextFloat(0.1f, 1.2f), random.NextFloat(0.1f, 1.2f));
                var start = new float2(random.NextFloat(2, 14), random.NextFloat(2, 14));
                if (Overlaps(random16, start, half)) continue;
                var delta = new float2(random.NextFloat(-4, 4), random.NextFloat(-4, 4));

                var expected = start;
                for (var axis = 0; axis < 2; axis++)
                {
                    var steps = (int)math.ceil(math.abs(delta[axis]) / step);
                    var origin = expected[axis];
                    for (var s = 1; s <= steps; s++)
                    {
                        var next = expected;
                        next[axis] = origin + delta[axis] * s / steps;
                        if (Overlaps(random16, next, half))
                        {
                            blocked++;
                            break;
                        }

                        expected = next;
                    }
                }

                var center = start;
                random16.View().Move(ref center, half, delta);
                Assert.IsFalse(Overlaps(random16, center, half - 1e-3f), $"case {n}: ends inside a tile");
                Assert.AreEqual(expected.x, center.x, step * 1.5f, $"case {n}: x");
                Assert.AreEqual(expected.y, center.y, step * 1.5f, $"case {n}: y");
            }

            Assert.Greater(blocked, 100, "the cases must contain collisions");
        }

        private static bool Overlaps(Tilemap tiles, float2 center, float2 half)
        {
            var first = (int2)math.floor(center - half);
            var last = (int2)math.ceil(center + half) - 1;
            for (var y = first.y; y <= last.y; y++)
            for (var x = first.x; x <= last.x; x++)
                if (tiles.IsSolid(new int2(x, y))) return true;
            return false;
        }

        [Test]
        public void MoveAndSlideJob_MovesTileBodiesAndReportsTheirHits()
        {
            for (var y = 0; y < 6; y++) map.SetSolid(new int2(5, y), true);
            using var world = new World(8);
            var positions = world.Register<Position2D>(8);
            var velocities = world.Register<Velocity2D>(8);
            var bodies = world.Register<TileBody2D>(8);
            Entity Spawn(float2 position, float2? velocity, bool positioned = true)
            {
                var e = world.CreateEntity();
                if (positioned) positions.Add(e, new Position2D { Value = position });
                if (velocity.HasValue) velocities.Add(e, new Velocity2D { Value = velocity.Value });
                bodies.Add(e, new TileBody2D { HalfSize = 0.5f, Hits = TileHits.Left });
                return e;
            }

            var runner = Spawn(new float2(1.5f, 1.5f), new float2(10, 1));
            var walker = Spawn(new float2(1.5f, 3.5f), new float2(1, 0));
            var resting = Spawn(new float2(2.5f, 2.5f), null);
            Spawn(0, new float2(1, 1), positioned: false);
            var job = new MoveAndSlideJob
            {
                Bodies = bodies.View(), Positions = positions.View(), Velocities = velocities.View(), Map = map.View(), DeltaTime = 1,
            };
            job.Run();

            Near(new float2(4.5f, 2.5f), positions.Get(runner).Value);
            Assert.AreEqual(TileHits.Right, bodies.Get(runner).Hits);
            Assert.AreEqual(new float2(10, 1), velocities.Get(runner).Value, "the job leaves the velocity to the game");
            Near(new float2(2.5f, 3.5f), positions.Get(walker).Value);
            Assert.AreEqual(TileHits.None, bodies.Get(walker).Hits, "hits describe the latest step only");
            Near(new float2(2.5f, 2.5f), positions.Get(resting).Value);
            Assert.AreEqual(TileHits.None, bodies.Get(resting).Hits);
        }

        [Test]
        public void MoveAndSlideJob_DoesNotAllocate()
        {
            map.SetSolid(new int2(5, 1), true);
            using var world = new World(64);
            var positions = world.Register<Position2D>(64);
            var velocities = world.Register<Velocity2D>(64);
            var bodies = world.Register<TileBody2D>(64);
            for (var i = 0; i < 64; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = new float2(1.5f, 1.5f) });
                velocities.Add(e, new Velocity2D { Value = 1 });
                bodies.Add(e, new TileBody2D { HalfSize = 0.4f });
            }

            Action step = () => new MoveAndSlideJob
            {
                Bodies = bodies.View(), Positions = positions.View(), Velocities = velocities.View(), Map = map.View(), DeltaTime = 0.01f,
            }.Run();
            AllocAssert.Zero(step);
        }

        [Test]
        public void Disposed_Throws_AndDisposingTwiceIsFine()
        {
            var disposed = new Tilemap(2, 2, 0, 1);
            disposed.Dispose();
            disposed.Dispose();
            Assert.Throws<ObjectDisposedException>(() => disposed.IsSolid(0));
            Assert.Throws<ObjectDisposedException>(() => disposed.SetSolid(0, true));
            Assert.Throws<ObjectDisposedException>(() => disposed.View());
        }
    }
}

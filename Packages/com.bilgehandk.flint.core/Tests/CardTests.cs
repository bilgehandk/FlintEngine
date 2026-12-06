using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class CardTests
    {
        [TestCase(0f, 0f, 0f, 2f, 3f)]
        [TestCase(0f, 60f, 0f, 1f, 3f)]
        [TestCase(0f, 180f, 1f, 2f, 3f)]
        [TestCase(180f, 0f, 1f, 2f, 3f)]
        [TestCase(180f, 180f, 0f, -2f, -3f)]
        [TestCase(0f, 120f, 1f, 1f, 3f)]
        public void ATiltedSpriteWithABack_ShowsItUnmirrored_WhileTurnedAway(float x, float y, float back, float width, float height)
        {
            using var world = new World(4);
            var sprites = world.Register<Sprite2D>(4);
            var positions = world.Register<Position2D>(4);
            var tilts = world.Register<Tilt2D>(4);
            var backs = world.Register<Back2D>(4);
            using var table = new SpriteTable(2);
            var face = table.Add(new SpriteInfo { Uv = new float4(0, 0, 0.5f, 1), Size = 1, Pivot = 0.5f });
            var rear = table.Add(new SpriteInfo { Uv = new float4(0.5f, 0, 1, 1), Size = 1, Pivot = 0.5f });
            using var queue = new SpriteRenderQueue(4);
            var e = world.CreateEntity();
            positions.Add(e, default);
            sprites.Add(e, new Sprite2D { Sprite = face, Color = uint.MaxValue, Scale = new float2(2, 3) });
            tilts.Add(e, new Tilt2D { Angles = math.radians(new float2(x, y)) });
            backs.Add(e, new Back2D { Sprite = rear });
            queue.Tilts = tilts;
            queue.Backs = backs;

            queue.Prepare(sprites, positions, table, new Rect2D(-10, 10));

            var vertices = queue.Vertices;
            Assert.AreEqual(back * 0.5f, vertices[0].Uv.x, 1e-5f, "which picture");
            Assert.AreEqual(width, vertices[2].Position.x - vertices[0].Position.x, 1e-4f);
            Assert.AreEqual(height, vertices[2].Position.y - vertices[0].Position.y, 1e-4f);
        }

        [Test]
        public void ABackWithoutAPicture_LeavesTheFrontMirrored()
        {
            using var world = new World(4);
            var sprites = world.Register<Sprite2D>(4);
            var positions = world.Register<Position2D>(4);
            var tilts = world.Register<Tilt2D>(4);
            var backs = world.Register<Back2D>(4);
            using var table = new SpriteTable(1);
            var face = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            using var queue = new SpriteRenderQueue(4) { Tilts = tilts, Backs = backs };
            foreach (var withBack in new[] { true, false })
            {
                var e = world.CreateEntity();
                positions.Add(e, default);
                sprites.Add(e, new Sprite2D { Sprite = face, Color = uint.MaxValue, Scale = 1 });
                tilts.Add(e, new Tilt2D { Angles = new float2(0, math.PI) });
                if (withBack) backs.Add(e, default);
            }

            queue.Prepare(sprites, positions, table, new Rect2D(-10, 10));

            for (var quad = 0; quad < 2; quad++)
                Assert.AreEqual(-1, queue.Vertices[quad * 4 + 2].Position.x - queue.Vertices[quad * 4].Position.x, 1e-4f);
        }

        [Test]
        public void ABack_IsAFieldOfSceneFiles()
        {
            var schema = ComponentSchema.CreateStandard();

            var asset = SceneAsset.Load(SceneJson.Compile(
                "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [ { \"components\": { \"flint.back\": { \"Sprite\": \"rear\" } } } ] }", schema));

            Assert.IsNotNull(asset);
        }

        [Test]
        public void AFan_LiesOnAnArc_AndClosesUpWhenItWouldOpenTooFar()
        {
            var middle = HandLayout.Fan(1, 3, new float2(2, 1), 10, math.radians(10), math.radians(60), out var upright);
            var left = HandLayout.Fan(0, 3, new float2(2, 1), 10, math.radians(10), math.radians(60), out var leaning);
            var right = HandLayout.Fan(2, 3, new float2(2, 1), 10, math.radians(10), math.radians(60), out var other);

            Assert.AreEqual(new float2(2, 1), middle);
            Assert.AreEqual(0, upright);
            Assert.AreEqual(math.radians(10), leaning, 1e-6f);
            Assert.AreEqual(-leaning, other, 1e-6f);
            Assert.Less(left.x, 2);
            Assert.AreEqual(4 - left.x, right.x, 1e-5f);
            Assert.AreEqual(1 - 10 * (1 - math.cos(math.radians(10))), left.y, 1e-5f);
            HandLayout.Fan(0, 13, 0, 10, math.radians(10), math.radians(60), out var tight);
            Assert.AreEqual(math.radians(30), tight, 1e-5f);
            HandLayout.Fan(0, 1, 0, 10, math.radians(10), math.radians(60), out var alone);
            Assert.AreEqual(0, alone);
            Assert.Throws<ArgumentOutOfRangeException>(() => HandLayout.Fan(3, 3, 0, 10, 0.1f, 1, out _));
        }

        [Test]
        public void PreparingTwoSidedSprites_DoesNotAllocate()
        {
            using var world = new World(4);
            var sprites = world.Register<Sprite2D>(4);
            var positions = world.Register<Position2D>(4);
            var tilts = world.Register<Tilt2D>(4);
            var backs = world.Register<Back2D>(4);
            using var table = new SpriteTable(1);
            var face = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            using var queue = new SpriteRenderQueue(4) { Tilts = tilts, Backs = backs };
            var e = world.CreateEntity();
            positions.Add(e, default);
            sprites.Add(e, new Sprite2D { Sprite = face, Color = uint.MaxValue, Scale = 1 });
            tilts.Add(e, new Tilt2D { Angles = new float2(0, 3) });
            backs.Add(e, new Back2D { Sprite = face });
            Action prepare = () => queue.Prepare(sprites, positions, table, new Rect2D(-10, 10));
            prepare();

            AllocAssert.Zero(prepare);
        }
    }
}

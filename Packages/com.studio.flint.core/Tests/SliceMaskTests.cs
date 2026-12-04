using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // Component sprites that are nine sliced or only show inside a mask.
    public sealed unsafe class SliceMaskTests
    {
        private World world;
        private SpriteTable table;
        private SpriteRenderQueue queue;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;
        private ComponentStore<Sliced2D> sliced;
        private ComponentStore<Mask2D> masks;
        private ComponentStore<Masked2D> masked;
        private SpriteId square;

        [SetUp]
        public void SetUp()
        {
            world = new World(64);
            sprites = world.Register<Sprite2D>(64);
            positions = world.Register<Position2D>(64);
            sliced = world.Register<Sliced2D>(64);
            masks = world.Register<Mask2D>(64);
            masked = world.Register<Masked2D>(64);
            table = new SpriteTable(2);
            square = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            queue = new SpriteRenderQueue(256) { Slices = sliced, Masks = masks, Masked = masked };
        }

        [TearDown]
        public void TearDown()
        {
            queue.Dispose();
            table.Dispose();
            world.Dispose();
        }

        private Entity Sprite(float2 at, float2 scale = default, float rotation = 0, short layer = 0)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position2D { Value = at });
            sprites.Add(e, new Sprite2D
            {
                Sprite = square, Color = uint.MaxValue, Scale = math.all(scale == 0) ? 1 : scale, Rotation = rotation, Layer = layer,
            });
            return e;
        }

        private Entity Mask(float2 at, float2 size)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position2D { Value = at });
            masks.Add(e, new Mask2D { Size = size });
            return e;
        }

        private void Prepare(float view = 100) => queue.Prepare(sprites, positions, table, new Rect2D(-view, view));

        // Corners 0 and 2 are the bottom left and the top right of the unrotated picture.
        private void Quad(int quad, float minX, float minY, float maxX, float maxY, float u0, float v0, float u1, float v1)
        {
            var a = queue.Vertices[quad * 4];
            var b = queue.Vertices[quad * 4 + 2];
            var message = $"quad {quad}: {a.Position.xy} {b.Position.xy} uv {a.Uv} {b.Uv}";
            Assert.IsTrue(math.all(math.abs(new float4(a.Position.xy, b.Position.xy) - new float4(minX, minY, maxX, maxY)) < 1e-4f), message);
            Assert.IsTrue(math.all(math.abs(new float4(a.Uv, b.Uv) - new float4(u0, v0, u1, v1)) < 1e-4f), message);
        }

        [Test]
        public void Sliced_KeepsTheCorners_AndStretchesTheRest()
        {
            sliced.Add(Sprite(0), new Sliced2D { Size = new float2(4, 2), Border = 0.25f });

            Prepare();

            Assert.AreEqual(9, queue.QuadCount);
            Quad(0, -2, -1, -1.75f, -0.75f, 0, 0, 0.25f, 0.25f);
            Quad(4, -1.75f, -0.75f, 1.75f, 0.75f, 0.25f, 0.25f, 0.75f, 0.75f);
            Quad(8, 1.75f, 0.75f, 2, 1, 0.75f, 0.75f, 1, 1);
            Assert.AreEqual(1, queue.BatchCount);
            Assert.AreEqual(9, queue.Batch(0).QuadCount);
        }

        [Test]
        public void Sliced_WithoutBorders_IsOneQuadOfItsSize()
        {
            sliced.Add(Sprite(new float2(1, 1)), new Sliced2D { Size = new float2(4, 2) });

            Prepare();

            Assert.AreEqual(1, queue.QuadCount);
            Quad(0, -1, 0, 3, 2, 0, 0, 1, 1);
        }

        [Test]
        public void Sliced_TooSmallForItsBorders_ShrinksThem()
        {
            sliced.Add(Sprite(0), new Sliced2D { Size = new float2(0.25f, 2), Border = 0.25f });

            Prepare();

            Assert.AreEqual(6, queue.QuadCount, "no middle column");
            Quad(0, -0.125f, -1, 0, -0.75f, 0, 0, 0.25f, 0.25f);
        }

        [Test]
        public void Sliced_BordersWiderThanThePicture_AreCutToIt()
        {
            sliced.Add(Sprite(0), new Sliced2D { Size = 4, Border = 1 });

            Prepare();

            Assert.AreEqual(4, queue.QuadCount, "the two borders meet in the middle of the picture");
            Quad(0, -2, -2, -1.5f, -1.5f, 0, 0, 0.5f, 0.5f);
        }

        [Test]
        public void Sliced_ScaleAndRotation_ApplyToTheWhole()
        {
            sliced.Add(Sprite(0, new float2(2, 1), math.PI / 2), new Sliced2D { Size = new float2(4, 2), Border = 0.25f });

            Prepare();

            // The lower left corner (-4, -1) after doubling the width, turned a quarter.
            Assert.IsTrue(math.distance(queue.Vertices[0].Position.xy, new float2(1, -4)) < 1e-4f, queue.Vertices[0].Position.xy.ToString());
        }

        [Test]
        public void Sliced_IsCulledByItsSize()
        {
            sliced.Add(Sprite(new float2(8, 0)), new Sliced2D { Size = new float2(10, 1) });
            Sprite(new float2(8, 0));

            Prepare(4);

            Assert.AreEqual(1, queue.QuadCount);
        }

        [Test]
        public void Sliced_WithAnEmptySize_DrawsNothing()
        {
            sliced.Add(Sprite(0), default);

            Prepare();

            Assert.AreEqual(0, queue.QuadCount);
            Assert.AreEqual(0, queue.BatchCount);
        }

        [Test]
        public void Sliced_KeepsItsPlaceInTheOrder_AndTheQueueGrowsForIt()
        {
            using var small = new SpriteRenderQueue(1) { Slices = sliced };
            sliced.Add(Sprite(0), new Sliced2D { Size = 2, Border = 0.25f });
            Sprite(new float2(10, 0));
            Sprite(new float2(20, 0), layer: -1);

            small.Prepare(sprites, positions, table, new Rect2D(-100, 100));

            Assert.AreEqual(11, small.QuadCount);
            Assert.AreEqual(19.5f, small.Vertices[0].Position.x, 1e-5f);
            Assert.AreEqual(-1, small.Vertices[4].Position.x, 1e-5f);
            Assert.AreEqual(9.5f, small.Vertices[40].Position.x, 1e-5f);
        }

        [Test]
        public void Masked_ShowsOnlyWhatIsInside()
        {
            var mask = Mask(new float2(1, 0), new float2(2, 4));
            masked.Add(Sprite(0, 2), new Masked2D { Mask = mask });

            Prepare();

            Assert.AreEqual(1, queue.QuadCount);
            Quad(0, 0, -1, 1, 1, 0.5f, 0, 1, 1);
        }

        [Test]
        public void Masked_Mirrored_KeepsTheRightPartOfThePicture()
        {
            var mask = Mask(new float2(1, 0), new float2(2, 4));
            masked.Add(Sprite(0, new float2(-2, 2)), new Masked2D { Mask = mask });

            Prepare();

            // Mirrored, the picture's left half is on the right.
            Quad(0, 1, -1, 0, 1, 0, 0, 0.5f, 1);
        }

        [Test]
        public void Masked_Outside_OrWithoutAMask_IsNotDrawn()
        {
            var mask = Mask(new float2(10, 0), 2);
            masked.Add(Sprite(0), new Masked2D { Mask = mask });
            var gone = Mask(0, 10);
            masked.Add(Sprite(0), new Masked2D { Mask = gone });
            world.DestroyEntity(gone);
            masked.Add(Sprite(0), default);
            masked.Add(Sprite(0), new Masked2D { Mask = Sprite(new float2(50, 50)) });

            Prepare();

            Assert.AreEqual(1, queue.QuadCount, "only the sprite that is no mask and has none");
            Assert.AreEqual(1, queue.BatchCount);
        }

        [Test]
        public void Masked_Turned_StaysWholeWhileItsCenterIsInside()
        {
            var mask = Mask(0, 1);
            masked.Add(Sprite(new float2(0.4f, 0), 4, 0.5f), new Masked2D { Mask = mask });
            masked.Add(Sprite(new float2(0.6f, 0), 4, 0.5f), new Masked2D { Mask = mask });

            Prepare();

            Assert.AreEqual(1, queue.QuadCount);
            Assert.AreEqual(new float2(0, 1), queue.Vertices[1].Uv);
        }

        [Test]
        public void Masked_Sliced_IsTrimmedPiecewise()
        {
            var mask = Mask(new float2(-2, 0), new float2(4, 10));
            var panel = Sprite(0);
            sliced.Add(panel, new Sliced2D { Size = new float2(4, 2), Border = 0.25f });
            masked.Add(panel, new Masked2D { Mask = mask });

            Prepare();

            Assert.AreEqual(6, queue.QuadCount);
            Quad(1, -1.75f, -1, 0, -0.75f, 0.25f, 0, 0.5f, 0.25f);
        }

        [Test]
        public void Masked_FollowsTheInterpolatedMask()
        {
            var previous = world.Register<PreviousPosition2D>(4);
            var mask = Mask(new float2(2, 0), 2);
            previous.Add(mask, new PreviousPosition2D { Value = new float2(0, 0) });
            masked.Add(Sprite(0, 4), new Masked2D { Mask = mask });

            queue.Prepare(sprites, positions, table, new Rect2D(-100, 100), previous, 0.5f);

            Quad(0, 0, -1, 2, 1, 0.5f, 0.25f, 1, 0.75f);
        }

        [Test]
        public void SlicedAndMasked_PrepareWithoutAllocating()
        {
            var mask = Mask(0, 4);
            for (var i = 0; i < 16; i++)
            {
                var e = Sprite(new float2(i * 0.2f, 0));
                sliced.Add(e, new Sliced2D { Size = 2, Border = 0.25f });
                masked.Add(e, new Masked2D { Mask = mask });
            }

            Prepare();
            Action prepare = () => Prepare();

            AllocAssert.Zero(prepare);
            Assert.AreEqual(0, queue.GrowthCount);
        }

        [Test]
        public void Scenes_MayContainSlicesAndMasks()
        {
            var schema = ComponentSchema.CreateStandard();
            var bytes = SceneJson.Compile(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""window"", ""components"": { ""flint.position"": {}, ""flint.mask"": { ""Size"": [3, 2] } } },
              { ""name"": ""panel"", ""components"": { ""flint.position"": {}, ""flint.sliced"": { ""Border"": 0.25 },
                ""flint.masked"": { ""Mask"": ""window"" } } },
              { ""name"": ""plain"", ""components"": { ""flint.sliced"": {} } } ] }", schema);
            using var loaded = new World(8);
            schema.RegisterStores(loaded, 8);
            using var template = SceneAsset.Load(bytes).Bind(loaded, schema);
            var scene = template.Instantiate();

            var window = scene[0];
            Assert.AreEqual(new float2(3, 2), loaded.Store<Mask2D>().Get(window).Size);
            Assert.AreEqual(window, loaded.Store<Masked2D>().Get(scene[1]).Mask);
            Assert.AreEqual(new float2(1, 1), loaded.Store<Sliced2D>().Get(scene[2]).Size);
            Assert.AreEqual(new float4(0.25f), loaded.Store<Sliced2D>().Get(scene[1]).Border);
        }
    }
}

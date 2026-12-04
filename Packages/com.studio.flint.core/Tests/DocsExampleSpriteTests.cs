using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleSpriteTests
    {
        private sealed class Bumper : FlintBehaviour
        {
            private SequenceId pop;

            // snippet:behaviour-sequence
            // Made once, played as often as needed: grow, then settle back.
            protected override void Start() => pop = Scene.AddSequence(new[]
            {
                Tween2D.Scale(1, 1.3f, 0.1f, Ease.QuadOut),
                Tween2D.Scale(1.3f, 1, 0.2f, Ease.QuadOut),
            });

            protected override void OnTriggerEnter2D(Entity other) => PlaySequence(pop);
            // endsnippet

            public void Bump() => PlaySequence(pop);
        }

        [Test]
        public void Sequence_Example()
        {
            using var world = new World(4);
            using var scene = new BehaviourScene(world, 4);
            var entity = scene.Create(0);
            world.Store<Sprite2D>().Add(entity, new Sprite2D { Scale = 1 });
            var bumper = scene.Add<Bumper>(entity);
            scene.FixedStep(default, 0.05f);
            bumper.Bump();
            for (var i = 0; i < 3; i++) scene.FixedStep(default, 0.05f);
            Assert.Greater(world.Store<Sprite2D>().Get(entity).Scale.x, 1.05f);
        }

        [Test]
        public void SlicesMasksAndLayers_Example()
        {
            using var world = new World(8);
            var schema = ComponentSchema.CreateStandard();
            schema.RegisterStores(world, 8);
            using var library = new SpriteLibrary();
            library.Add("panel", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            using var queue = new SpriteRenderQueue(64);
            queue.Slices = world.Store<Sliced2D>();
            queue.Masks = world.Store<Mask2D>();
            queue.Masked = world.Store<Masked2D>();

            // snippet:sprite-sliced-masked
            var layers = SortingLayers.Parse(@"{ ""format"": ""flint.layers"", ""version"": 1,
                ""layers"": [ { ""name"": ""Interface"", ""value"": 100 } ] }");
            var scene = SceneJson.Compile(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
                { ""name"": ""window"", ""components"": {
                    ""flint.position"": {},
                    ""flint.mask"": { ""Size"": [6, 4] } } },
                { ""name"": ""frame"", ""components"": {
                    ""flint.position"": { ""Value"": [0, 2] },
                    ""flint.sprite"": { ""Sprite"": ""panel"", ""Layer"": ""Interface+1"" },
                    ""flint.sliced"": { ""Size"": [6, 3], ""Border"": 0.5 },
                    ""flint.masked"": { ""Mask"": ""window"" } } } ] }", schema, layers: layers);
            // endsnippet

            using var template = SceneAsset.Load(scene).Bind(world, schema, library);
            var entities = template.Instantiate();
            queue.Prepare(world.Store<Sprite2D>(), world.Store<Position2D>(), library.Table, new Rect2D(-20, 20));
            Assert.AreEqual(101, world.Store<Sprite2D>().Get(entities[1]).Layer);
            Assert.AreEqual(6, queue.QuadCount, "the top row is above the window");
        }

        [Test]
        public void NineSliceAndClip_Example()
        {
            using var library = new SpriteLibrary();
            library.Add("panel", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            using var stream = new SpriteStream(64);

            // snippet:sprite-nineslice
            // Once: a panel picture whose border is half a unit on every side.
            var panel = NineSlice.Create(library, "panel", 0.5f);

            // Every frame: any size, the corners keep their shape.
            var window = new Rect2D(new float2(0, 0), new float2(8, 5));
            panel.Draw(stream, window, scale: 1, color: uint.MaxValue, layer: 0);

            // What a scrolled list shows: everything added from here on is cut to the window.
            var first = stream.Count;
            for (var row = 0; row < 4; row++)
                panel.Draw(stream, new Rect2D(new float2(1, row * 2 - 1), new float2(7, row * 2 + 0.8f)), 0.5f, uint.MaxValue, 1);
            stream.Clip(first, window, library.Table);
            // endsnippet

            Assert.Greater(stream.Count, 9);
            Assert.Less(stream.Count, 45);
        }
    }
}

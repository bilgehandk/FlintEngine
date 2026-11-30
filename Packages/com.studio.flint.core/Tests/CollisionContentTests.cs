using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class CollisionContentTests
    {
        private const string Scene = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
            { ""components"": { ""flint.collider"": { ""HalfSize"": [1, 2] }, ""flint.tile-body"": { ""HalfSize"": 0.5 } } },
            { ""components"": { ""flint.collider"": { ""Shape"": ""Circle"", ""HalfSize"": 3, ""Offset"": [0, 1], ""Layers"": 2, ""Mask"": 5 } } }
        ] }";

        [Test]
        public void StandardSchema_LoadsCollidersAndTileBodies_WithDefaults()
        {
            var schema = ComponentSchema.CreateStandard();
            using var world = new World(4);
            var colliders = world.Register<Collider2D>(4);
            var bodies = world.Register<TileBody2D>(4);
            using var library = new SpriteLibrary();
            using var template = SceneAsset.Load(SceneJson.Compile(Scene, schema)).Bind(world, schema, library);
            var created = template.Instantiate();

            var box = colliders.Get(created[0]);
            Assert.AreEqual(ColliderShape.Box, box.Shape);
            Assert.AreEqual(new float2(1, 2), box.HalfSize);
            Assert.AreEqual(1u, box.Layers, "left out, so the default layer");
            Assert.AreEqual(uint.MaxValue, box.Mask, "left out, so everything");
            Assert.AreEqual(new float2(0.5f), bodies.Get(created[0]).HalfSize);
            Assert.AreEqual(TileHits.None, bodies.Get(created[0]).Hits);

            var circle = colliders.Get(created[1]);
            Assert.AreEqual(ColliderShape.Circle, circle.Shape);
            Assert.AreEqual(3, circle.HalfSize.x);
            Assert.AreEqual(new float2(0, 1), circle.Offset);
            Assert.AreEqual(2u, circle.Layers);
            Assert.AreEqual(5u, circle.Mask);
        }
    }
}

using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleTilemapTests
    {
        [Test]
        public void Docs_TileLevelExample_DrawsAndBlocks()
        {
            using var sprites = new SpriteLibrary();
            sprites.Add("wall", new SpriteInfo { Size = 1, Pivot = 0.5f });
            var file = TileMapJson.Compile(@"{ ""format"": ""flint.tilemap"", ""version"": 1, ""origin"": [-0.5, -0.5],
                ""tiles"": [ { ""sprite"": ""wall"", ""solid"": true } ], ""rows"": [ ""0.0"", ""000"" ] }");
            using var text = new SpriteStream(16);
            var view = new Rect2D(-10, 10);
            var position = new float2(1, 3);

            // snippet:tile-level
            // Once, when the content has arrived. Keep the level as long as the sprites.
            using var level = TileLevel.Create(TileMapAsset.Load(file), sprites);

            // FixedStep: move a box against the solid tiles.
            level.Collision.View().Move(ref position, halfSize: 0.4f, delta: new float2(0, -5));

            // Render: add the visible tiles to a stream and pass it to the render queue.
            text.Clear();
            level.Draw(text, view);
            // endsnippet

            Assert.AreEqual(5, text.Count);
            Assert.AreEqual(0.9f, position.y, 1e-4f);
        }
    }
}

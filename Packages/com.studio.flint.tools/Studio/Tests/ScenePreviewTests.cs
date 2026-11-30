using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Studio.Tests
{
    public sealed class ScenePreviewTests
    {
        // A sprite right of and above the center: reading pixels shows whether the picture is mirrored or flipped.
        [Test]
        public void Render_DrawsSpritesWhereTheViewportSaysTheyAre()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");

            using var preview = new ScenePreview("Assets/Game/Source");
            CollectionAssert.Contains(preview.SpriteNames, "stone");
            Assert.IsNull(preview.Info("nothing"));
            var document = SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
                { ""components"": { ""flint.position"": { ""Value"": [2, 1] }, ""flint.sprite"": { ""Sprite"": ""stone"", ""Scale"": 8 } } },
                { ""components"": { ""flint.position"": { ""Value"": [0, 0] }, ""flint.sprite"": { ""Sprite"": ""nothing"" } } } ] }",
                ComponentSchema.CreateStandard());
            var viewport = new SceneViewport { Center = 0, HalfHeight = 4, Size = new float2(256, 256) };
            var picture = preview.Render(document, viewport, 256, 256);
            Assert.AreEqual(1, preview.QuadCount);
            Assert.AreEqual(1, preview.DrawCalls);

            var map = TilemapDocument.Empty();
            map.Paint(new[] { map.CellAt(new float2(-2, 1)), map.CellAt(new float2(40, 0)) }, map.AddKind("stone", true));
            map.AddKind("nothing", false);
            preview.Render(document, viewport, 256, 256, map);
            Assert.AreEqual(2, preview.QuadCount, "the sprite and the one tile in view");
            picture = preview.Render(document, viewport, 256, 256);

            var previous = RenderTexture.active;
            var read = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = picture;
                read.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
                var background = (Color32)read.GetPixel(10, 10);
                // Texture rows start at the bottom, the viewport's at the top.
                Color32 At(float2 world)
                {
                    var screen = viewport.WorldToScreen(world);
                    return read.GetPixel((int)screen.x, 255 - (int)screen.y);
                }

                Assert.AreNotEqual(background, At(new float2(2, 1)), "the sprite");
                Assert.AreEqual(background, At(new float2(-2, 1)), "not mirrored");
                Assert.AreEqual(background, At(new float2(2, -1.5f)), "not upside down");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(read);
            }
        }
    }
}

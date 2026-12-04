using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Studio.Tests
{
    public sealed class ScenePreviewTests
    {
        [Test]
        public void Measure_CountsWhatAViewWouldDraw_WithoutTouchingTheEditorsCounts()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");

            using var preview = new ScenePreview("Assets/Game/Source");
            var document = SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
                { ""components"": { ""flint.position"": { ""Value"": [0, 0] }, ""flint.sprite"": { ""Sprite"": ""stone"", ""Scale"": 4 }, ""flint.collider"": {} } },
                { ""components"": { ""flint.position"": { ""Value"": [100, 0] }, ""flint.sprite"": { ""Sprite"": ""stone"" } } } ] }",
                ComponentSchema.CreateStandard());
            var size = preview.Info("stone").Value.Size * 4;
            var load = preview.Measure(document, new Rect2D(-8, 8), null, false);
            Assert.AreEqual(1, load.Sprites);
            Assert.AreEqual(1, load.DrawCalls);
            Assert.AreEqual(size.x * size.y / 256, load.Overdraw, 1e-4);
            Assert.AreEqual(1, load.Colliders);
            long bytes = 0;
            foreach (var name in preview.AtlasNames) bytes += AtlasReport.Bytes(preview.Atlas(name).Value.report.Size, "none");
            Assert.AreEqual(bytes, load.TextureBytes);
            Assert.AreEqual(0, preview.QuadCount, "nothing was rendered for the editor yet");
        }

        // A sprite right of and above the center: reading pixels shows whether the picture is mirrored or flipped.
        [Test]
        public void Measure_CountsSlicesAndMasks_AsTheGameDrawsThem()
        {
            using var preview = new ScenePreview("Assets/Game/Source");
            var document = SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
                { ""name"": ""window"", ""components"": { ""flint.position"": { ""Value"": [-2, 0] }, ""flint.mask"": { ""Size"": [4, 10] } } },
                { ""components"": { ""flint.position"": {}, ""flint.sprite"": { ""Sprite"": ""stone"" },
                  ""flint.sliced"": { ""Size"": [4, 2], ""Border"": 0.1 }, ""flint.masked"": { ""Mask"": ""window"" } } } ] }",
                ComponentSchema.CreateStandard());
            var view = new Rect2D(-8, 8);

            var load = preview.Measure(document, view, null, false);

            Assert.AreEqual(6, load.Sprites, "two of the three columns are inside the mask");
            Assert.AreEqual(1, load.DrawCalls);
            // Again, and with more entities than before.
            var many = new System.Text.StringBuilder();
            for (var i = 0; i < 40; i++)
                many.Append(i == 0 ? "" : ",").Append(@"{ ""components"": { ""flint.position"": {}, ""flint.sprite"": { ""Sprite"": ""stone"" } } }");
            var crowd = SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [" + many + "] }",
                ComponentSchema.CreateStandard());
            Assert.AreEqual(40, preview.Measure(crowd, view, null, false).Sprites);
            Assert.AreEqual(6, preview.Measure(document, view, null, false).Sprites);
        }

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

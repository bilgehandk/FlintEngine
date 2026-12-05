using System;
using Flint.Core;
using Flint.Core3D;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Host3D.Tests
{
    // The stage's picture drawn into a texture at once, as an editor does it without a camera.
    public sealed class MeshStageRecordTests
    {
        private const int Width = 200;
        private const int Height = 100;

        private static Texture2D Shoot(MeshStage stage)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; run PlayMode tests without -nographics.");

            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var picture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            using var commands = new UnityEngine.Rendering.CommandBuffer();
            try
            {
                commands.SetRenderTarget(target);
                stage.Record(commands, (float)Width / Height);
                Graphics.ExecuteCommandBuffer(commands);
                var previous = RenderTexture.active;
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                RenderTexture.active = previous;
                return picture;
            }
            finally
            {
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }

        private static void Pixel(Texture2D picture, MeshStage stage, float3 world, int r, int g, int b, string what)
        {
            var at = stage.View.WorldToScreen(world, (float)Width / Height);
            var seen = (Color32)picture.GetPixel((int)(at.x * Width), (int)(at.y * Height));
            Assert.IsTrue(math.abs(seen.r - r) <= 3 && math.abs(seen.g - g) <= 3 && math.abs(seen.b - b) <= 3, $"{what}: {seen}");
        }

        [Test]
        public void ARecordedPicture_ShowsWhatTheCameraSees_UprightAndWithDepth()
        {
            using var world = new World(64);
            var app = new StageApp(a =>
            {
                // Above and to the right of the middle, so that a mirrored picture would be caught.
                a.Add(new float3(3, 2, 0), 2, StageApp.Green);
                a.Add(new float3(0, 0, 0), 3, StageApp.Red);
                // Added later and farther away.
                a.Add(new float3(0, 0, 4), 7, StageApp.Blue);
            });
            try
            {
                app.Initialize(world);
                app.Stage.View = Camera3D.Perspective(new float3(2, 1, -20), quaternion.identity, math.PI / 6, 1, 60);
                app.Stage.Background = new Color(0.2f, 0.4f, 0.6f);
                app.Stage.Prepare(world, 1, (float)Width / Height);

                var picture = Shoot(app.Stage);

                Pixel(picture, app.Stage, new float3(3, 2, 0), 0, 255, 0, "up and to the right");
                Pixel(picture, app.Stage, new float3(0, 0, 0), 255, 0, 0, "the near square over the far one");
                Pixel(picture, app.Stage, new float3(-2.5f, 0, 4), 0, 0, 255, "the far one beside it");
                Pixel(picture, app.Stage, new float3(9, -3, 4), 51, 102, 153, "the stage's background");
                UnityEngine.Object.Destroy(picture);
            }
            finally
            {
                app.Dispose();
            }
        }

        [Test]
        public void ManyRecordedInstances_KeepTheirOwnColours()
        {
            const int count = 1600;
            using var world = new World(2048);
            var app = new StageApp(a =>
            {
                for (var i = 0; i < count; i++)
                    a.Add(new float3(i % 40 * 0.25f - 4.875f, i / 40 * 0.25f - 4.875f, 0), 0.25f, 0xFF000000u | (uint)(i % 251) | (uint)(i / 251 * 40) << 8);
            });
            try
            {
                app.Initialize(world);
                app.Stage.Prepare(world, 1, (float)Width / Height);

                var picture = Shoot(app.Stage);

                var wrong = 0;
                for (var i = 0; i < count; i++)
                {
                    var at = app.Stage.View.WorldToScreen(new float3(i % 40 * 0.25f - 4.875f, i / 40 * 0.25f - 4.875f, 0), (float)Width / Height);
                    var seen = (Color32)picture.GetPixel((int)(at.x * Width), (int)(at.y * Height));
                    if (math.abs(seen.r - i % 251) > 3 || math.abs(seen.g - i / 251 * 40) > 3) wrong++;
                }

                Assert.AreEqual(0, wrong);
                UnityEngine.Object.Destroy(picture);
            }
            finally
            {
                app.Dispose();
            }
        }
    }
}

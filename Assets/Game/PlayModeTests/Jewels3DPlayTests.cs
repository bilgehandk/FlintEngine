using System.Collections;
using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using Game.Jewels;
using Game.Jewels3D;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Game.PlayModeTests
{
    // The 3D sample on a real host: it plays a move by itself and what it plays is on the screen.
    public sealed class Jewels3DPlayTests
    {
        private const int Patience = 1500;

        private sealed class ScriptedInput : IInputSource
        {
            public RawInput Next = new RawInput { Pointer = 0.5f };

            public void Poll(ref RawInput input)
            {
                input = Next;
                Next.Pressed = Next.Released = 0;
            }
        }

        private static IEnumerator Until(System.Func<bool> done, string what)
        {
            for (var i = 0; i < Patience && !done(); i++) yield return null;
            Assert.IsTrue(done(), what);
        }

        // One press and release, held long enough for the fixed steps to see both.
        private static IEnumerator Tap(ScriptedInput input, float2 screen)
        {
            input.Next.Pointer = screen;
            input.Next.Held = input.Next.Pressed = RawInput.Bit(InputButton.Pointer);
            for (var i = 0; i < 3; i++) yield return null;
            input.Next.Held = 0;
            input.Next.Released = RawInput.Bit(InputButton.Pointer);
            for (var i = 0; i < 3; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator AMoveTappedOnTheHost_Scores_AndTheGemsAreOnTheScreen()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; run PlayMode tests without -nographics.");

            var provider = new MemoryAssetProvider();
            foreach (var file in Jewels3DApp.Files)
                provider.Add(file, File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, "Flint", file)));
            var app = new Jewels3DApp(provider, new MemorySaveStore(), seed: 5);
            var input = new ScriptedInput();
            // As large as the screen the host reads, so that the picture and the pointer agree on its shape.
            var width = Screen.width;
            var height = Screen.height;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var cameraObject = new GameObject("View");
            var camera = cameraObject.AddComponent<Camera>();
            camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.magenta;
            var material = new Material(Shader.Find(SpriteMeshRenderer.ShaderName));
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.ViewCamera = camera;
            host.SpriteMaterial = material;
            host.InputSource = input;
            var picture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                host.Run(app);
                yield return Until(() => app.Game.Phase == JewelsPhase.Waiting, "the board never settled");
                Assert.IsTrue(app.Game.Board.TryFindMove(out var a, out var b));

                yield return Tap(input, app.Game.ScreenOf(a));
                Assert.AreEqual(a, app.Game.Selected);
                yield return Tap(input, app.Game.ScreenOf(b));
                yield return Until(() => app.Game.Score > 0 && app.Game.Phase == JewelsPhase.Waiting, "the move never scored");
                // The render texture still holds the frame before this one, which may have been mid fall.
                for (var i = 0; i < 2; i++) yield return null;

                var previous = RenderTexture.active;
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                RenderTexture.active = previous;
                var background = (Color32)app.Stage.Background;
                var size = app.Game.Board.Size;
                for (var y = 0; y < size.y; y++)
                for (var x = 0; x < size.x; x++)
                {
                    var at = app.Game.ScreenOf(new int2(x, y));
                    var pixel = (Color32)picture.GetPixel((int)(at.x * width), (int)(at.y * height));
                    var apart = math.abs(pixel.r - background.r) + math.abs(pixel.g - background.g) + math.abs(pixel.b - background.b);
                    Assert.Greater(apart, 40, $"nothing is drawn at cell {x},{y}: {pixel}");
                }
            }
            finally
            {
                // At once: a render texture must not be released while a camera still draws into it.
                Object.DestroyImmediate(go);
                app.Dispose();
                Object.DestroyImmediate(cameraObject);
                Object.Destroy(material);
                Object.Destroy(picture);
                target.Release();
                Object.Destroy(target);
            }
        }
    }
}

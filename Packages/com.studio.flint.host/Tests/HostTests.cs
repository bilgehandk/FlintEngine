using System;
using System.Collections;
using System.Collections.Generic;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Flint.Host.Tests
{
    public sealed class HostTests
    {
        private sealed class CountingApp : IFlintApp
        {
            public int Initialized, Steps, Renders;
            public void Initialize(World world) => Initialized++;
            public void FixedStep(World world, in InputState input, float deltaTime) => Steps++;
            public void Render(World world, RenderFrame frame) => Renders++;
        }

        /// <summary>One opaque sprite per entry, all on a camera looking at (-5,-5)..(5,5).</summary>
        private sealed class SpriteApp : IFlintApp, IDisposable
        {
            public readonly SpriteTable Table = new SpriteTable(1);
            private readonly (float2 position, uint color, short layer)[] spawns;
            private ComponentStore<Sprite2D> sprites;
            private ComponentStore<Position2D> positions;

            public SpriteApp(params (float2, uint, short)[] spawns) => this.spawns = spawns;

            public void Initialize(World world)
            {
                sprites = world.Register<Sprite2D>(16);
                positions = world.Register<Position2D>(16);
                var square = Table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 4, Pivot = 0.5f });
                foreach (var (position, color, layer) in spawns)
                {
                    var e = world.CreateEntity();
                    positions.Add(e, new Position2D { Value = position });
                    sprites.Add(e, new Sprite2D { Sprite = square, Color = color, Scale = 1, Layer = layer });
                }
            }

            public void FixedStep(World world, in InputState input, float deltaTime) { }

            public void Render(World world, RenderFrame frame) =>
                frame.Sprites.Prepare(sprites, positions, Table, Rect2D.FromCamera(float2.zero, 5, 1));

            public void Dispose() => Table.Dispose();
        }

        // Packed RGBA, red in the lowest byte.
        private const uint Red = 0xFF0000FF;
        private const uint Blue = 0xFFFF0000;
        private const uint HalfGreen = 0x8000FF00;

        [UnityTest]
        public IEnumerator FlintHost_Run_DrivesAppOnRealFrames()
        {
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            var app = new CountingApp();
            host.Run(app);
            Assert.Throws<InvalidOperationException>(() => host.Run(app));

            for (var i = 0; i < 30; i++) yield return null;

            Assert.GreaterOrEqual(app.Renders, 29);
            Assert.AreEqual(app.Steps, host.Loop.Tick);
            UnityEngine.Object.Destroy(go);
            yield return null;
            Assert.IsNull(host.Loop, "Destroying the host must dispose the loop.");
        }

        private sealed class BeepApp : IFlintApp, IAudioApp
        {
            private AudioQueue audio;
            private SoundId beep;

            public void BindAudio(AudioQueue queue, SoundCatalog sounds)
            {
                audio = queue;
                beep = sounds.Find("beep");
            }

            public void Initialize(World world) { }
            public void FixedStep(World world, in InputState input, float deltaTime) => audio.Play(beep, 0.5f);
            public void Render(World world, RenderFrame frame) { }
        }

        private sealed class RestingApp : IFlintApp, IRestingApp
        {
            public bool Resting { get; set; }
            public void Initialize(World world) { }
            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) { }
        }

        [UnityTest]
        public IEnumerator FlintHost_WhileTheAppRests_DrawsEveryNthFrameAndNeverAfterItWakes()
        {
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.RestingFrameInterval = 4;
            var app = new RestingApp();
            host.Run(app);
            yield return null;
            Assert.AreEqual(1, OnDemandRendering.renderFrameInterval, "an app that moves is drawn every frame");
            app.Resting = true;
            yield return null;
            Assert.AreEqual(4, OnDemandRendering.renderFrameInterval);
            app.Resting = false;
            yield return null;
            Assert.AreEqual(1, OnDemandRendering.renderFrameInterval);
            app.Resting = true;
            yield return null;
            UnityEngine.Object.Destroy(go);
            yield return null;
            Assert.AreEqual(1, OnDemandRendering.renderFrameInterval, "a host that goes leaves the interval as it was");
        }

        [UnityTest]
        public IEnumerator FlintHost_WithoutAnInterval_IgnoresARestingApp()
        {
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.Run(new RestingApp { Resting = true });
            yield return null;
            Assert.AreEqual(1, OnDemandRendering.renderFrameInterval);
            UnityEngine.Object.Destroy(go);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FlintHost_WithSounds_PlaysThemOnItsOwnSources()
        {
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            var clip = AudioClip.Create("beep", 8000, 1, 8000, false);
            host.Sounds = new[] { clip };
            host.Run(new BeepApp());
            for (var i = 0; i < 10; i++) yield return null;

            var sources = go.GetComponents<AudioSource>();
            Assert.Greater(sources.Length, 1, "one source per voice");
            Assert.AreSame(clip, sources[0].clip);
            Assert.AreEqual(0.5f, sources[0].volume);
            Assert.AreEqual(0, go.transform.childCount, "sounds create no GameObjects");
            UnityEngine.Object.Destroy(go);
            UnityEngine.Object.Destroy(clip);
            yield return null;
        }

        // Start-up time is measured from outside by waiting for this line (tools/measure.py).
        [UnityTest]
        public IEnumerator FlintHost_FirstFrameWithSprites_IsLoggedOnce()
        {
            var logged = 0;
            void Count(string message, string stack, LogType type)
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(message, @"^FLINT_FIRST_SPRITES t=\d+\.\d{3} frame=\d+$")) logged++;
            }

            Application.logMessageReceived += Count;
            var empty = new GameObject("Empty").AddComponent<FlintHost>();
            var go = new GameObject("Host");
            using var app = new SpriteApp((float2.zero, Red, 0));
            try
            {
                empty.Run(new CountingApp());
                yield return null;
                yield return null;
                Assert.AreEqual(0, logged, "nothing to see yet");
                go.AddComponent<Camera>();
                go.GetComponent<Camera>().enabled = false;
                var host = go.AddComponent<FlintHost>();
                host.Run(app);
                for (var i = 0; i < 5; i++) yield return null;
                Assert.AreEqual(1, logged);
            }
            finally
            {
                Application.logMessageReceived -= Count;
                UnityEngine.Object.Destroy(empty.gameObject);
                UnityEngine.Object.Destroy(go);
            }

            yield return null;
        }

        // Regression: running the game in the editor left vSync switched off in the project's quality settings.
        [UnityTest]
        public IEnumerator FlintHost_Destroyed_PutsTheFrameSettingsBack()
        {
            var vSync = QualitySettings.vSyncCount;
            var rate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = 30;
            try
            {
                var go = new GameObject("Host");
                go.AddComponent<FlintHost>().Run(new CountingApp());
                yield return null;
                Assert.AreEqual(0, QualitySettings.vSyncCount);
                UnityEngine.Object.Destroy(go);
                yield return null;
                Assert.AreEqual(1, QualitySettings.vSyncCount);
                Assert.AreEqual(30, Application.targetFrameRate);
            }
            finally
            {
                QualitySettings.vSyncCount = vSync;
                Application.targetFrameRate = rate;
            }
        }

        [UnityTest]
        public IEnumerator FlintHost_WithSpriteMaterial_DrawsSortedSpritesToTheCamera()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; run PlayMode tests without -nographics.");

            // Red on the left, blue on the right, and a half transparent green on top of both in the middle.
            using var app = new SpriteApp(
                (new float2(-2.5f, 0), Red, 0),
                (new float2(2.5f, 0), Blue, 0),
                (new float2(0, 0), HalfGreen, 1));
            var target = new RenderTexture(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
            var camera = CreateCamera(target);
            var material = new Material(Shader.Find(SpriteMeshRenderer.ShaderName));
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.SpriteMaterial = material;
            host.Run(app);

            // WaitForEndOfFrame never fires in batchmode; a few frames guarantee that one complete camera render happened.
            for (var i = 0; i < 4; i++) yield return null;

            var pixels = Read(target);
            try
            {
                // 64 px span 10 units: x = -4 is pixel 6, x = 0 is pixel 32, x = 4 is pixel 57.
                AssertColor(new Color32(255, 0, 0, 255), pixels.GetPixel(6, 32), "red sprite");
                AssertColor(new Color32(0, 0, 255, 255), pixels.GetPixel(57, 32), "blue sprite");
                AssertColor(new Color32(0, 0, 0, 255), pixels.GetPixel(32, 61), "background above every sprite");
                // Green at half alpha over red (left half of the middle sprite) and blue (right half).
                AssertColor(new Color32(127, 128, 0, 255), pixels.GetPixel(24, 32), "green blended over red");
                AssertColor(new Color32(0, 128, 127, 255), pixels.GetPixel(40, 32), "green blended over blue");
            }
            finally
            {
                UnityEngine.Object.Destroy(go);
                UnityEngine.Object.Destroy(camera.gameObject);
                UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(pixels);
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }

        /// <summary>Holds "right" forever.</summary>
        private sealed class HoldRight : IInputSource
        {
            public void Poll(ref RawInput input) => input = new RawInput { Held = RawInput.Bit(InputButton.Right) };
        }

        /// <summary>One sprite steered by input, with the camera locked on it.</summary>
        private sealed class FollowApp : IFlintApp, IDisposable
        {
            public readonly SpriteTable Table = new SpriteTable(1);
            public Entity Player;
            public ComponentStore<Position2D> Positions;
            public bool Disposed;
            private ComponentStore<PreviousPosition2D> previous;
            private ComponentStore<Sprite2D> sprites;

            public void Initialize(World world)
            {
                sprites = world.Register<Sprite2D>(1);
                Positions = world.Register<Position2D>(1);
                previous = world.Register<PreviousPosition2D>(1);
                Player = world.CreateEntity();
                Positions.Add(Player, default);
                previous.Add(Player, default);
                var square = Table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
                sprites.Add(Player, new Sprite2D { Sprite = square, Color = Red, Scale = 1 });
            }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                previous.Get(Player).Value = Positions.Get(Player).Value;
                Positions.Get(Player).Value += input.Move * 60 * deltaTime;
            }

            public void Render(World world, RenderFrame frame)
            {
                frame.Camera = new Camera2D(math.lerp(previous.Get(Player).Value, Positions.Get(Player).Value, frame.Alpha), 5);
                frame.Sprites.Prepare(sprites, Positions, Table, frame.View, previous, frame.Alpha);
            }

            public void Dispose()
            {
                Disposed = true;
                Table.Dispose();
            }
        }

        private sealed class FollowAsset : FlintAppAsset
        {
            public FollowApp Created;
            public override IFlintApp CreateApp() => Created = new FollowApp();
        }

        private sealed class RememberedAsset : FlintAppAsset
        {
            public readonly List<FollowApp> Made = new List<FollowApp>();
            public override IFlintApp CreateApp() => throw new InvalidOperationException("The history makes the apps.");

            public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save)
            {
                Made.Add(new FollowApp());
                return Made[Made.Count - 1];
            }
        }

        [UnityTest]
        public IEnumerator FlintHost_InTheEditor_RemembersTheFrames_AndGoesBack()
        {
            var asset = ScriptableObject.CreateInstance<RememberedAsset>();
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.AppAsset = asset;
            host.InputSource = new HoldRight();
            try
            {
                for (var i = 0; i < 20; i++) yield return null;
                Assert.IsNotNull(host.History);
                var all = host.History.Count;
                Assert.Greater(all, 5);
                var running = asset.Made[asset.Made.Count - 1];
                var far = running.Positions.Get(running.Player).Value.x;

                host.History.Seek(all / 2);

                var again = asset.Made[asset.Made.Count - 1];
                Assert.IsTrue(running.Disposed);
                Assert.AreSame(again, host.Loop.App);
                Assert.Less(again.Positions.Get(again.Player).Value.x, far);
                yield return null;
                yield return null;
                Assert.Greater(host.History.Count, all / 2, "the game goes on");
            }
            finally
            {
                UnityEngine.Object.Destroy(go);
            }

            yield return null;
            Assert.IsTrue(asset.Made[asset.Made.Count - 1].Disposed, "the history disposes what it made");
            UnityEngine.Object.Destroy(asset);
        }

        [UnityTest]
        public IEnumerator FlintHost_WithAnAuthoredScene_RemembersIt_UnlessToldNotTo()
        {
            foreach (var keep in new[] { true, false })
            {
                var go = new GameObject("Host");
                var root = go.AddComponent<FlintSceneRoot>();
                root.atlas = "arcade.atlas.bytes";
                var host = go.AddComponent<FlintHost>();
                host.SceneRoot = root;
                host.KeepHistory = keep;
                host.InputSource = new HoldRight();
                try
                {
                    // Without a history the content comes over several frames.
                    for (var i = 0; i < 300 && !(host.Loop?.App is ILoadingApp { IsLoaded: true } && (!keep || host.History.Count > 3)); i++)
                        yield return null;
                    Assert.IsTrue(((ILoadingApp)host.Loop.App).IsLoaded);
                    Assert.AreEqual(keep, host.History != null);
                    if (keep)
                    {
                        host.History.Seek(2);
                        Assert.IsTrue(((ILoadingApp)host.Loop.App).IsLoaded, "the game is there again at once");
                    }
                }
                finally
                {
                    UnityEngine.Object.Destroy(go);
                }

                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator FlintHost_InputMovesThePlayer_AndTheCameraFollowsOnScreen()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; run PlayMode tests without -nographics.");

            var target = new RenderTexture(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
            var camera = CreateCamera(target);
            var material = new Material(Shader.Find(SpriteMeshRenderer.ShaderName));
            var app = new FollowApp();
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.SpriteMaterial = material;
            host.ViewCamera = camera;
            host.InputSource = new HoldRight();
            host.Run(app);

            for (var i = 0; i < 20; i++) yield return null;

            var pixels = Read(target);
            try
            {
                var player = app.Positions.Get(app.Player).Value.x;
                Assert.Greater(player, 1f, "input must move the player");
                // The camera is interpolated between the last two steps, which are one unit apart.
                Assert.That(camera.transform.position.x, Is.InRange(player - 1.001f, player + 0.001f));
                Assert.AreEqual(64, host.Loop.Screen.Size.x, "the screen comes from the camera");
                AssertColor(new Color32(255, 0, 0, 255), pixels.GetPixel(32, 32), "player in the middle");
                AssertColor(new Color32(0, 0, 0, 255), pixels.GetPixel(4, 32), "background at the side");
            }
            finally
            {
                UnityEngine.Object.Destroy(go);
                UnityEngine.Object.Destroy(camera.gameObject);
                UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(pixels);
                target.Release();
                UnityEngine.Object.Destroy(target);
            }

            yield return null;
            Assert.IsFalse(app.Disposed, "an app passed to Run stays the caller's");
            app.Dispose();
        }

        [UnityTest]
        public IEnumerator FlintHost_WithAnAppAsset_StartsItAndDisposesIt()
        {
            var asset = ScriptableObject.CreateInstance<FollowAsset>();
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.AppAsset = asset;
            Assert.IsNull(host.Loop, "the asset starts in Start, not in AddComponent");

            for (var i = 0; i < 3; i++) yield return null;

            Assert.IsNotNull(host.Loop);
            var app = asset.Created;
            UnityEngine.Object.Destroy(go);
            yield return null;
            Assert.IsTrue(app.Disposed);
            UnityEngine.Object.Destroy(asset);
        }

        /// <summary>
        /// Stacked sprites in the middle of the screen. Draw order across atlas pages and 16-bit chunks must
        /// still decide which one is visible.
        /// </summary>
        private sealed class StackApp : IFlintApp, IDisposable
        {
            private readonly SpriteTable table = new SpriteTable(2);
            private readonly (int count, uint color, int page)[] stack;
            private ComponentStore<Sprite2D> sprites;
            private ComponentStore<Position2D> positions;

            public StackApp(params (int, uint, int)[] stack) => this.stack = stack;

            public void Initialize(World world)
            {
                sprites = world.Register<Sprite2D>(20000);
                positions = world.Register<Position2D>(20000);
                var ids = new[]
                {
                    table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 4, Pivot = 0.5f }),
                    table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 4, Pivot = 0.5f, Page = 1 }),
                };
                foreach (var (count, color, page) in stack)
                    for (var i = 0; i < count; i++)
                    {
                        var e = world.CreateEntity();
                        positions.Add(e, default);
                        sprites.Add(e, new Sprite2D { Sprite = ids[page], Color = color, Scale = 1 });
                    }
            }

            public void FixedStep(World world, in InputState input, float deltaTime) { }

            public void Render(World world, RenderFrame frame) =>
                frame.Sprites.Prepare(sprites, positions, table, Rect2D.FromCamera(float2.zero, 5, 1));

            public void Dispose() => table.Dispose();
        }

        // Draws the stack with a white page 0 and a page 1 whose texture is pure green, and returns the center pixel.
        private static IEnumerator CenterPixel(StackApp app, Action<Color> assert)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; run PlayMode tests without -nographics.");

            var target = new RenderTexture(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
            var camera = CreateCamera(target);
            var first = new Material(Shader.Find(SpriteMeshRenderer.ShaderName));
            var second = new Material(first);
            var green = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            green.SetPixel(0, 0, Color.green);
            green.Apply();
            second.mainTexture = green;
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.SpriteMaterial = first;
            host.AdditionalPageMaterials = new[] { second };
            host.Run(app);

            for (var i = 0; i < 4; i++) yield return null;

            var pixels = Read(target);
            try
            {
                assert(pixels.GetPixel(32, 32));
            }
            finally
            {
                UnityEngine.Object.Destroy(go);
                UnityEngine.Object.Destroy(camera.gameObject);
                UnityEngine.Object.Destroy(first);
                UnityEngine.Object.Destroy(second);
                UnityEngine.Object.Destroy(green);
                UnityEngine.Object.Destroy(pixels);
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }

        [UnityTest]
        public IEnumerator Drawing_AcrossAtlasPages_KeepsTheSortOrder()
        {
            // White tint on page 1 shows its green texture. Red, green page, blue: blue is on top.
            using var app = new StackApp((1, Red, 0), (1, 0xFFFFFFFF, 1), (1, Blue, 0));
            yield return CenterPixel(app, c => AssertColor(new Color32(0, 0, 255, 255), c, "the last of three pages"));
        }

        [UnityTest]
        public IEnumerator Drawing_AcrossAtlasPages_UsesTheMaterialOfEachPage()
        {
            using var app = new StackApp((1, Red, 0), (1, Blue, 0), (1, 0xFFFFFFFF, 1));
            yield return CenterPixel(app, c => AssertColor(new Color32(0, 255, 0, 255), c, "page 1 on top"));
        }

        [UnityTest]
        public IEnumerator Drawing_AcrossChunks_KeepsTheSortOrder()
        {
            // The blue sprite is alone in the third chunk.
            using var app = new StackApp((QuadIndices.MaxQuadsPerChunk, Red, 0), (QuadIndices.MaxQuadsPerChunk, Red, 0), (1, Blue, 0));
            yield return CenterPixel(app, c => AssertColor(new Color32(0, 0, 255, 255), c, "the last chunk"));
        }

        // Which way a host draws: records of 24 bytes where that gives the same picture, meshes everywhere else.
        [TestCase(SpriteDrawing.Automatic, SpriteMeshRenderer.ShaderName, true)]
        [TestCase(SpriteDrawing.Mesh, SpriteMeshRenderer.ShaderName, false)]
        [TestCase(SpriteDrawing.Textures, SpriteMeshRenderer.ShaderName, true)]
        [TestCase(SpriteDrawing.Textures, "Unlit/Texture", false)]
        [TestCase(SpriteDrawing.Automatic, "Unlit/Texture", false)]
        public void FlintHost_ChoosesHowToDraw(SpriteDrawing drawing, string shader, bool records)
        {
            if (!SpriteInstanceRenderer.IsSupported) Assert.Ignore("Needs a device that reads buffers in vertex shaders.");
            var material = new Material(Shader.Find(shader));
            var go = new GameObject("Host");
            try
            {
                var host = go.AddComponent<FlintHost>();
                host.SpriteMaterial = material;
                host.SpriteDrawing = drawing;
                host.Run(new CountingApp());
                Assert.AreEqual(records, host.Loop.Sprites.WantsInstances);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        [UnityTest]
        public IEnumerator StreamingProvider_LoadsAFileOverSeveralFrames()
        {
            var folder = System.IO.Path.Combine(Application.streamingAssetsPath, "FlintTest");
            var created = !System.IO.Directory.Exists(Application.streamingAssetsPath);
            System.IO.Directory.CreateDirectory(folder);
            var expected = new byte[100000];
            for (var i = 0; i < expected.Length; i++) expected[i] = (byte)(i * 7);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "a file #1.bytes"), expected);
            try
            {
                var provider = new StreamingAssetProvider("FlintTest");
                using var request = provider.Load("a file #1.bytes");
                using var missing = provider.Load("missing.bytes");
                // No bytes before the load finished. It runs beside the game and may finish between any two lines.
                if (!request.IsDone)
                {
                    try
                    {
                        request.GetBytes();
                        Assert.IsTrue(request.IsDone, "bytes were given before the load finished");
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }
                for (var i = 0; i < 600 && !(request.IsDone && missing.IsDone); i++) yield return null;

                Assert.IsTrue(request.Succeeded, request.Error);
                CollectionAssert.AreEqual(expected, request.GetBytes());
                Assert.IsTrue(missing.IsDone);
                Assert.IsFalse(missing.Succeeded);
                StringAssert.Contains("missing.bytes", missing.Error);
                Assert.Throws<InvalidOperationException>(() => missing.GetBytes());
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
                if (created) System.IO.Directory.Delete(Application.streamingAssetsPath, true);
            }
        }

        private static Camera CreateCamera(RenderTexture target)
        {
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5;
            camera.aspect = 1;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.targetTexture = target;
            return camera;
        }

        private static Texture2D Read(RenderTexture source)
        {
            // Linear read/write keeps the stored bytes free of sRGB conversion, so expectations are plain blend math.
            var previous = RenderTexture.active;
            RenderTexture.active = source;
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true);
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            return texture;
        }

        private static void AssertColor(Color32 expected, Color actual, string what)
        {
            Color32 got = actual;
            const int tolerance = 2;
            var close = Math.Abs(expected.r - got.r) <= tolerance && Math.Abs(expected.g - got.g) <= tolerance &&
                        Math.Abs(expected.b - got.b) <= tolerance;
            Assert.IsTrue(close, $"{what}: expected {expected}, got {got}");
        }
    }
}

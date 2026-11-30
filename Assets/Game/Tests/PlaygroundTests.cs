using System;
using System.IO;
using System.Linq;
using Flint.Tools;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using Game.Editor;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Tests
{
    public sealed class PlaygroundTests
    {
        private sealed class ScriptedInput : IInputSource
        {
            public RawInput Next;

            public void Poll(ref RawInput input)
            {
                input = Next;
                Next.Pressed = Next.Released = 0;
            }
        }

        private PlaygroundApp app;
        private ScriptedInput input;
        private HostLoop loop;

        private const string Content = "Assets/StreamingAssets/Flint/";

        /// <summary>Entities of the arena: the player, the stones around it and four pillars of four stones.</summary>
        private const int ArenaEntities = 173;

        private static MemoryAssetProvider CommittedContent() => new MemoryAssetProvider()
            .Add(PlaygroundApp.AtlasFile, File.ReadAllBytes(Content + PlaygroundApp.AtlasFile))
            .Add(PlaygroundApp.SceneFile, File.ReadAllBytes(Content + PlaygroundApp.SceneFile));

        [SetUp]
        public void SetUp()
        {
            app = new PlaygroundApp(CommittedContent());
            input = new ScriptedInput { Next = new RawInput { Pointer = 0.5f } };
            loop = new HostLoop(app, 4096, spriteCapacity: 4096, input: input) { Screen = ScreenInfo.FromPixels(1600, 900) };
            // The first step builds the arena from the loaded content.
            Run(1);
        }

        [TearDown]
        public void TearDown()
        {
            loop.Dispose();
            app.Dispose();
        }

        private void Run(int frames)
        {
            for (var i = 0; i < frames; i++) loop.Frame(1.0 / 60);
        }

        private float2 PlayerPosition => loop.World.Store<Position2D>().Get(app.Player).Value;
        private static ulong Bit(InputButton button) => RawInput.Bit(button);

        private void Tap(InputButton button)
        {
            input.Next.Pressed = input.Next.Released = Bit(button);
            Run(1);
        }

        [Test]
        public void Playground_Start_ShowsThePlayerAndTheSparks()
        {
            Assert.IsTrue(app.Ready);
            Assert.AreEqual(PlaygroundApp.InitialSparks, app.SparkCount);
            Assert.AreEqual(PlaygroundApp.InitialSparks + ArenaEntities, loop.World.EntityCount);
            Assert.LessOrEqual(ArenaEntities, PlaygroundApp.SceneCapacity);
            Assert.AreEqual(1, loop.Sprites.BatchCount, "one atlas, one draw call");
            Assert.Greater(loop.Sprites.QuadCount, 1);
            Assert.AreEqual(PlaygroundApp.CameraHalfHeight, loop.Camera.HalfHeight);
        }

        [Test]
        public void Playground_Movement_SteersThePlayerAtItsSpeed()
        {
            input.Next.Held = Bit(InputButton.Right);
            Run(60);
            Assert.AreEqual(PlaygroundApp.PlayerSpeed, PlayerPosition.x, 0.05f);
            Assert.AreEqual(0, PlayerPosition.y, 1e-4f);
        }

        [Test]
        public void Playground_Player_StaysInsideTheArena()
        {
            input.Next.Held = Bit(InputButton.Up) | Bit(InputButton.Left);
            Run(600);
            Assert.GreaterOrEqual(PlayerPosition.x, -PlaygroundApp.ArenaHalfSize.x);
            Assert.LessOrEqual(PlayerPosition.y, PlaygroundApp.ArenaHalfSize.y);
        }

        [Test]
        public void Playground_Pillar_BlocksThePlayer_WhichSlidesAlongIt()
        {
            // Up to the height of the upper right pillar, which covers x 11..13 and y 5..7, then into it.
            input.Next.Held = Bit(InputButton.Up);
            Run(40);
            var height = PlayerPosition.y;
            input.Next.Held = Bit(InputButton.Right);
            Run(180);
            var half = loop.World.Store<TileBody2D>().Get(app.Player).HalfSize;
            Assert.AreEqual(11 - half.x, PlayerPosition.x, 1e-3f);
            Assert.AreEqual(height, PlayerPosition.y, 1e-4f);

            // Diagonally into its face the player keeps climbing and gets past the corner.
            input.Next.Held = Bit(InputButton.Right) | Bit(InputButton.Up);
            Run(120);
            Assert.Greater(PlayerPosition.x, 13);
        }

        [Test]
        public void Playground_SparksTouchingThePlayer_LightUp()
        {
            Tap(InputButton.Primary);
            Run(1);
            var sprites = loop.World.Store<Sprite2D>();
            var velocities = loop.World.Store<Velocity2D>();
            var lit = 0;
            for (var i = 0; i < velocities.Count; i++)
                if (sprites.Get(velocities.EntityAt(i)).Color == PlaygroundApp.TouchTint) lit++;
            // The whole burst starts inside the player; a few of the other sparks may be touching it as well.
            Assert.That(lit, Is.InRange(PlaygroundApp.BurstSize, PlaygroundApp.BurstSize + 40));
            Assert.AreNotEqual(PlaygroundApp.TouchTint, sprites.Get(app.Player).Color);
        }

        [Test]
        public void Playground_Camera_FollowsThePlayer()
        {
            input.Next.Held = Bit(InputButton.Down);
            Run(30);
            Assert.AreEqual(PlayerPosition.x, loop.Camera.Center.x, 0.2f);
            Assert.AreEqual(PlayerPosition.y, loop.Camera.Center.y, 0.2f);
        }

        [Test]
        public void Playground_HoldingThePointer_WalksTowardsIt_AndStopsThere()
        {
            Run(1);
            input.Next.Held = Bit(InputButton.Pointer);
            input.Next.Pointer = new float2(0.75f, 0.5f);
            var before = PlayerPosition;
            Run(10);
            Assert.Greater(PlayerPosition.x, before.x);
            // The camera follows, so the target keeps moving ahead until the arena edge is reached.
            Run(900);
            Assert.AreEqual(PlaygroundApp.ArenaHalfSize.x, PlayerPosition.x, 0.01f);
        }

        [TestCase(InputButton.Primary)]
        [TestCase(InputButton.Pointer)]
        public void Playground_PrimaryOrClick_SpawnsOneBurst(InputButton button)
        {
            Run(1);
            Tap(button);
            Run(5);
            Assert.AreEqual(PlaygroundApp.InitialSparks + PlaygroundApp.BurstSize, app.SparkCount);
        }

        [Test]
        public void Playground_Bursts_StopAtTheLimit()
        {
            for (var i = 0; i < 120; i++) Tap(InputButton.Primary);
            Assert.AreEqual(PlaygroundApp.MaxSparks, app.SparkCount);
            Assert.AreEqual(PlaygroundApp.MaxSparks + ArenaEntities, loop.World.EntityCount);
        }

        [Test]
        public void Playground_Sparks_StayInsideTheArena([Values(1, 2)] int seconds)
        {
            Run(seconds * 600);
            var positions = loop.World.Store<Position2D>().View();
            var sparks = loop.World.Store<Velocity2D>().View();
            Assert.AreEqual(app.SparkCount, sparks.Count);
            unsafe
            {
                // Only sparks have a velocity; the stones of the arena stand just outside it.
                for (var i = 0; i < sparks.Count; i++)
                {
                    var p = positions.Data[positions.IndexOf(sparks.Entities[i])].Value;
                    Assert.LessOrEqual(math.abs(p.x), PlaygroundApp.ArenaHalfSize.x + 1e-3f);
                    Assert.LessOrEqual(math.abs(p.y), PlaygroundApp.ArenaHalfSize.y + 1e-3f);
                }
            }
        }

        [Test]
        public void Playground_Start_PausesAndResumes()
        {
            Run(5);
            Tap(InputButton.Start);
            var tick = loop.Tick;
            var hash = loop.World.ComputeHash();
            Run(20);
            Assert.AreEqual(tick, loop.Tick);
            Assert.AreEqual(hash, loop.World.ComputeHash());
            Tap(InputButton.Start);
            Run(2);
            Assert.Greater(loop.Tick, tick);
        }

        [Test]
        public void Playground_SameInput_GivesTheSameWorld()
        {
            using var otherApp = new PlaygroundApp(CommittedContent());
            var otherInput = new ScriptedInput { Next = new RawInput { Pointer = 0.5f } };
            using var other = new HostLoop(otherApp, 4096, spriteCapacity: 4096, input: otherInput) { Screen = ScreenInfo.FromPixels(1600, 900) };
            other.Frame(1.0 / 60);
            for (var i = 0; i < 200; i++)
            {
                var raw = new RawInput
                {
                    Held = i % 50 < 25 ? Bit(InputButton.Right) : Bit(InputButton.Up),
                    Pressed = i % 40 == 0 ? Bit(InputButton.Primary) : 0,
                    Pointer = 0.5f,
                };
                input.Next = otherInput.Next = raw;
                loop.Frame(1.0 / 60);
                other.Frame(1.0 / 60);
            }

            Assert.AreEqual(loop.World.ComputeHash(), other.World.ComputeHash());
        }

        [Test]
        public void Playground_Frames_DoNotAllocate_EvenWhileSpawning()
        {
            Run(5);
            var frame = 0;
            Action step = () =>
            {
                input.Next.Pressed = frame++ % 4 == 0 ? Bit(InputButton.Primary) : 0;
                input.Next.Held = Bit(InputButton.Right);
                loop.Frame(1.0 / 60);
            };
            AllocAssert.Zero(step, 200);
            Assert.AreEqual(0, loop.World.GrowthCount);
            Assert.AreEqual(0, loop.Sprites.GrowthCount);
        }

        [Test]
        public void Playground_WhileLoading_ShowsNothingAndDoesNotChangeTheWorld()
        {
            var content = CommittedContent();
            content.Hold = true;
            using var loading = new PlaygroundApp(content);
            using var waiting = new HostLoop(loading, 4096, input: input) { Screen = ScreenInfo.FromPixels(1600, 900) };
            for (var i = 0; i < 30; i++) waiting.Frame(1.0 / 60);
            Assert.IsFalse(loading.Ready);
            Assert.AreEqual(0, waiting.World.EntityCount);
            Assert.AreEqual(0, waiting.Sprites.QuadCount);

            content.Hold = false;
            waiting.Frame(1.0 / 60);
            Assert.IsTrue(loading.Ready);
            Assert.Greater(waiting.Sprites.QuadCount, 0);
        }

        [Test]
        public void Playground_MissingContent_FailsWithTheFileName()
        {
            using var broken = new PlaygroundApp(new MemoryAssetProvider());
            using var failing = new HostLoop(broken, 16);
            var error = Assert.Throws<InvalidOperationException>(() => failing.Frame(1.0 / 60));
            StringAssert.Contains(PlaygroundApp.SceneFile, error.Message);
        }

        // The binaries that ship are committed; they must be what the sources compile to.
        [Test]
        public void Playground_CommittedContent_MatchesItsSources()
        {
            var root = Path.Combine("Temp", "FlintPlayground");
            try
            {
                ContentCompiler.CompileFolder("Assets/Game/Source", root, root);
                foreach (var file in new[] { PlaygroundApp.AtlasFile, PlaygroundApp.SceneFile })
                    CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(root, file)), File.ReadAllBytes(Content + file),
                        $"{file} is stale: run Flint/Compile Game Content");
                CollectionAssert.AreEqual(Pixels(Path.Combine(root, "playground.png")), Pixels(PlaygroundSetup.TexturePath),
                    "the atlas texture is stale");
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static Color32[] Pixels(string path)
        {
            var texture = new Texture2D(2, 2);
            texture.LoadImage(File.ReadAllBytes(path));
            var pixels = texture.GetPixels32();
            UnityEngine.Object.DestroyImmediate(texture);
            return pixels;
        }

        [Test]
        public void Playground_MainScene_RunsItWithTheGeneratedAtlas()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Game/Scenes/Main.unity");
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(r => r.GetComponent<FlintHost>()).Single(h => h != null);
            Assert.IsInstanceOf<PlaygroundAsset>(host.AppAsset);
            Assert.IsNotNull(host.ViewCamera);
            Assert.AreEqual(PlaygroundSetup.MaterialPath, AssetDatabase.GetAssetPath(host.SpriteMaterial));
            Assert.AreEqual(PlaygroundSetup.TexturePath, AssetDatabase.GetAssetPath(host.SpriteMaterial.mainTexture));
            var settings = new SerializedObject(host);
            Assert.GreaterOrEqual(settings.FindProperty("entityCapacity").intValue, PlaygroundApp.MaxSparks + PlaygroundApp.SceneCapacity);
            Assert.GreaterOrEqual(settings.FindProperty("spriteCapacity").intValue, PlaygroundApp.MaxSparks + PlaygroundApp.SceneCapacity);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}

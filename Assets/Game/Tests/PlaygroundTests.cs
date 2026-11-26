using System;
using System.Linq;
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

        [SetUp]
        public void SetUp()
        {
            app = new PlaygroundApp();
            input = new ScriptedInput { Next = new RawInput { Pointer = 0.5f } };
            loop = new HostLoop(app, 4096, spriteCapacity: 4096, input: input) { Screen = ScreenInfo.FromPixels(1600, 900) };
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
            Run(1);
            Assert.AreEqual(PlaygroundApp.InitialSparks, app.SparkCount);
            Assert.AreEqual(PlaygroundApp.InitialSparks + 1, loop.World.EntityCount);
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
            Assert.AreEqual(PlaygroundApp.MaxSparks + 1, loop.World.EntityCount);
        }

        [Test]
        public void Playground_Sparks_StayInsideTheArena([Values(1, 2)] int seconds)
        {
            Run(seconds * 600);
            var positions = loop.World.Store<Position2D>().View();
            unsafe
            {
                for (var i = 0; i < positions.Count; i++)
                {
                    var p = positions.Data[i].Value;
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
            using var otherApp = new PlaygroundApp();
            var otherInput = new ScriptedInput { Next = new RawInput { Pointer = 0.5f } };
            using var other = new HostLoop(otherApp, 4096, spriteCapacity: 4096, input: otherInput) { Screen = ScreenInfo.FromPixels(1600, 900) };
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
        public void Playground_MainScene_RunsItWithTheLogoTexture()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Game/Scenes/Main.unity");
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(r => r.GetComponent<FlintHost>()).Single(h => h != null);
            Assert.IsInstanceOf<PlaygroundAsset>(host.AppAsset);
            Assert.IsNotNull(host.ViewCamera);
            Assert.AreEqual(PlaygroundSetup.MaterialPath, AssetDatabase.GetAssetPath(host.SpriteMaterial));
            Assert.AreEqual(PlaygroundSetup.TexturePath, AssetDatabase.GetAssetPath(host.SpriteMaterial.mainTexture));
            var settings = new SerializedObject(host);
            Assert.GreaterOrEqual(settings.FindProperty("entityCapacity").intValue, PlaygroundApp.MaxSparks + 1);
            Assert.GreaterOrEqual(settings.FindProperty("spriteCapacity").intValue, PlaygroundApp.MaxSparks + 1);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}

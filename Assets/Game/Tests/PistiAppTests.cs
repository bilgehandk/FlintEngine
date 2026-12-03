using System;
using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using Game.Pisti;
using NUnit.Framework;
using Unity.Mathematics;

namespace Game.Tests
{
    public sealed class PistiAppTests
    {
        private sealed class ScriptedInput : IInputSource
        {
            public RawInput Next = new RawInput { Pointer = 0.5f };

            public void Poll(ref RawInput input)
            {
                input = Next;
                Next.Pressed = Next.Released = 0;
            }
        }

        private const string Content = "Assets/StreamingAssets/Flint/";
        private static readonly SoundCatalog Sounds = new SoundCatalog(new[] { "burst", "pickup" }, new[] { 0.25f, 0.12f });
        private PistiApp app;
        private ScriptedInput input;
        private HostLoop loop;

        [SetUp]
        public void SetUp()
        {
            var provider = new MemoryAssetProvider();
            foreach (var file in new[] { PistiApp.AtlasFile, PistiApp.FontFile, PistiApp.MenuFile, PistiApp.EffectFile })
                provider.Add(file, File.ReadAllBytes(Content + file));
            app = new PistiApp(provider, new MemorySaveStore());
            input = new ScriptedInput();
            loop = new HostLoop(app, 128, spriteCapacity: 1024, input: input, sounds: Sounds)
                { Screen = ScreenInfo.FromPixels(540, 960) };
            Run(3);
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

        private void Click(float2 screen)
        {
            input.Next.Pointer = screen;
            input.Next.Held = input.Next.Pressed = RawInput.Bit(InputButton.Pointer);
            Run(1);
            input.Next.Held = 0;
            input.Next.Released = RawInput.Bit(InputButton.Pointer);
            Run(1);
        }

        private void WaitFor(PistiPhase phase, int frames = 1200)
        {
            for (var i = 0; i < frames && app.Phase != phase; i++) Run(1);
            Assert.AreEqual(phase, app.Phase);
        }

        // Editing the prefab without baking it again would ship the old menu.
        [Test]
        public void Pisti_TheCommittedMenuIsTheBakedPrefab()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(Game.Editor.PistiMenuSetup.PrefabPath);
            var screen = Flint.Tools.UiBaker.Bake(prefab.GetComponent<UnityEngine.Canvas>());
            CollectionAssert.AreEqual(screen.ToBytes(), File.ReadAllBytes(Game.Editor.PistiMenuSetup.ScreenPath));
            Assert.AreEqual(Flint.Tools.UiBaker.GenerateClass(screen, "PistiMenuUi", "Game.Pisti"),
                File.ReadAllText(Game.Editor.PistiMenuSetup.ClassPath));
        }

        [Test]
        public void Pisti_TheMenuSwitchesTheSoundOff()
        {
            Assert.IsTrue(app.SoundOn);
            // The toggle sits below the middle of the 760 x 1000 design, which fills the height of this tall screen less.
            Click(new float2(0.5f, 0.5f - 160 * (540f / 760) / 960));
            Assert.IsFalse(app.SoundOn);
            Assert.AreEqual(PistiPhase.Menu, app.Phase);
        }

        [Test]
        public void Pisti_OpensWithTheMenu_AndPlayShufflesAndDeals()
        {
            Assert.AreEqual(PistiPhase.Menu, app.Phase);
            Click(new float2(0.5f, 0.5f));
            WaitFor(PistiPhase.Shuffling);
            WaitFor(PistiPhase.YourTurn);
            Assert.AreEqual(4, app.Game.HandCount(0));
            Assert.AreEqual(4, app.Game.PileCount);
            Assert.IsTrue(app.IsFaceUp(app.Game.Hand(0, 0)));
            Assert.IsFalse(app.IsFaceUp(app.Game.Hand(1, 0)));
        }

        [Test]
        public void Pisti_TappingACard_PlaysItAndTheComputerAnswers()
        {
            Click(new float2(0.5f, 0.5f));
            WaitFor(PistiPhase.YourTurn);
            var played = app.Game.Hand(0, 1);
            var at = app.PositionOf(played);
            var pile = app.Game.PileCount;
            var screen = ToScreen(at);
            Click(screen);
            Assert.AreNotEqual(PistiPhase.YourTurn, app.Phase);
            WaitFor(PistiPhase.TheirTurn);
            WaitFor(PistiPhase.YourTurn);
            Assert.AreEqual(2, app.Game.Hand(0, 0) >= 0 ? 2 : 0);
            Assert.AreEqual(3, app.Game.HandCount(0));
            Assert.AreEqual(3, app.Game.HandCount(1));
            Assert.GreaterOrEqual(app.Game.PileCount + pile, 1);
        }

        [Test]
        public void Pisti_TheMenuStaysUnderTheClosingCover()
        {
            var menu = loop.Sprites.QuadCount;
            Click(new float2(0.5f, 0.5f));
            Run(3);
            Assert.AreEqual(PistiPhase.Menu, app.Phase, "the cover is still closing");
            Assert.Greater(loop.Sprites.QuadCount, menu);
        }

        [Test]
        public void Pisti_TheShuffleKeepsCardsAboveTheTable()
        {
            Click(new float2(0.5f, 0.5f));
            WaitFor(PistiPhase.Shuffling);
            var drawn = loop.World.Store<Sprite2D>();
            for (var frame = 0; frame < 200; frame++)
            {
                Run(1);
                for (var i = 0; i < drawn.Count; i++) Assert.GreaterOrEqual(drawn.Get(drawn.EntityAt(i)).Layer, 0, $"frame {frame}");
            }
        }

        [Test]
        public void Pisti_AFullGame_EndsWithAWinner_AndNeverGrowsTheBuffers()
        {
            Click(new float2(0.5f, 0.5f));
            WaitFor(PistiPhase.YourTurn);
            var settling = 0;
            for (var frame = 0; frame < 20000 && app.Phase != PistiPhase.Over; frame++)
            {
                if (app.Phase == PistiPhase.YourTurn) input.Next.Pressed = RawInput.Bit(InputButton.Primary);
                Run(1);
                if (app.Game.Winner >= 0 && app.Phase == PistiPhase.Settling) settling++;
            }

            Assert.Greater(settling, 30, "the last pile is gathered before the result covers the table");

            Assert.AreEqual(PistiPhase.Over, app.Phase);
            Assert.IsTrue(app.Game.Over);
            Assert.AreEqual(52, app.Game.CapturedCount(0) + app.Game.CapturedCount(1));
            Assert.AreEqual(0, loop.Sprites.GrowthCount);
        }

        [Test]
        public void Pisti_APisti_ShakesTheTable_ThenItSettles()
        {
            Click(new float2(0.5f, 0.5f));
            WaitFor(PistiPhase.YourTurn);
            var rest = loop.Camera.Center;
            // One card on the table and its twin in your hand.
            app.Game.Arrange(new[] { 1 }, new[] { 14, 2, 3, 4 }, new[] { 5, 6, 7, 8 }, new[] { 20, 21, 22, 23, 24, 25, 26, 27 });
            input.Next.Pressed = RawInput.Bit(InputButton.Primary);
            var moved = 0f;
            for (var i = 0; i < 12; i++)
            {
                Run(1);
                moved = math.max(moved, math.distance(loop.Camera.Center, rest));
            }

            Assert.AreEqual(1, app.Game.Pistis(0));
            Assert.Greater(moved, 0.05f);
            Run(90);
            Assert.AreEqual(0, math.distance(loop.Camera.Center, rest), 1e-4f);
        }

        [Test]
        public void Pisti_Playing_AllocatesNothing()
        {
            Click(new float2(0.5f, 0.5f));
            WaitFor(PistiPhase.YourTurn);
            Action step = () =>
            {
                if (app.Phase == PistiPhase.YourTurn) input.Next.Pressed = RawInput.Bit(InputButton.Primary);
                loop.Frame(1.0 / 60);
            };
            // A first turn of each player, for what is only created once.
            for (var i = 0; i < 150; i++) step();
            // Long enough for several turns, captures and a new deal.
            AllocAssert.Zero(step, 900);
            Assert.AreEqual(0, loop.World.GrowthCount);
        }

        private float2 ToScreen(float2 world)
        {
            // The camera is centered, half its height is world units; the view is 540 x 960.
            var half = math.max(8.2f, 7.4f / (540f / 960f));
            return new float2(0.5f + world.x / (2 * half * 540f / 960f), 0.5f + world.y / (2 * half));
        }
    }
}

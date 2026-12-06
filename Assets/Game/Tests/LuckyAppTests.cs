using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using Game.Lucky;
using NUnit.Framework;
using Unity.Mathematics;

namespace Game.Tests
{
    public sealed class LuckyAppTests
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
        private LuckyApp app;
        private ScriptedInput input;
        private HostLoop loop;

        [SetUp]
        public void SetUp()
        {
            var provider = new MemoryAssetProvider();
            foreach (var file in new[] { LuckyApp.AtlasFile, LuckyApp.FontFile, LuckyApp.EffectFile })
                provider.Add(file, File.ReadAllBytes(Content + file));
            app = new LuckyApp(provider, new MemorySaveStore());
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

        private void Click(Rect2D rect)
        {
            input.Next.Pointer = app.ScreenPoint(rect);
            input.Next.Held = input.Next.Pressed = RawInput.Bit(InputButton.Pointer);
            Run(1);
            input.Next.Held = 0;
            input.Next.Released = RawInput.Bit(InputButton.Pointer);
            Run(1);
        }

        [Test]
        public void TheGame_OpensOnTheMenuAndDrawsEverythingAsSprites()
        {
            Assert.AreEqual(LuckyScreen.Menu, app.Screen);
            Assert.Greater(app.DrawnSprites, 20, "panels, cards and text are sprites of one stream");
        }

        [Test]
        public void Play_StartsARunWithAHandAndTheFirstBlind()
        {
            Click(app.StartRect);
            Run(2);
            Assert.AreEqual(LuckyScreen.Playing, app.Screen);
            Assert.AreEqual(LuckyRun.HandSize, app.Run.Hand.Count);
            Assert.AreEqual(100, app.Run.Target);
        }

        [Test]
        public void ATapOnACard_ChoosesItAndAtMostFiveCanBeChosen()
        {
            Click(app.StartRect);
            Run(4);
            for (var i = 0; i < 7; i++) Click(app.HandSlot(i));
            Assert.AreEqual(5, app.SelectedCount);
            Click(app.HandSlot(0));
            Assert.AreEqual(4, app.SelectedCount, "a second tap takes it back");
        }

        [Test]
        public void PlayingAHand_CountsItAndComesBack()
        {
            Click(app.StartRect);
            Run(4);
            Click(app.HandSlot(0));
            Click(app.HandSlot(1));
            Run(2);
            Click(app.PlayRect);
            Run(2);
            Assert.AreEqual(LuckyScreen.Scoring, app.Screen);
            Assert.AreEqual(3, app.Run.HandsLeft);
            Run(150);
            Assert.AreNotEqual(LuckyScreen.Scoring, app.Screen);
            Assert.Greater(app.Run.Score, 0);
        }

        [Test]
        public void DiscardingCards_SpendsADiscardAndKeepsTheHandFull()
        {
            Click(app.StartRect);
            Run(4);
            Click(app.HandSlot(2));
            Run(2);
            Click(app.DiscardRect);
            Run(2);
            Assert.AreEqual(2, app.Run.DiscardsLeft);
            Assert.AreEqual(LuckyRun.HandSize, app.Run.Hand.Count);
            Assert.AreEqual(0, app.SelectedCount);
        }

        [Test]
        public void ClearingABlind_OpensTheShopAndTheNextBlindLeavesIt()
        {
            Click(app.StartRect);
            Run(4);
            app.Run.Arrange(score: app.Run.Target - 1);
            Click(app.HandSlot(0));
            Run(2);
            Click(app.PlayRect);
            Run(200);
            Assert.AreEqual(LuckyScreen.Shop, app.Screen);
            Assert.AreEqual(RunPhase.Shop, app.Run.Phase);
            Click(app.StartRect);
            Run(2);
            Assert.AreEqual(LuckyScreen.Playing, app.Screen);
            Assert.AreEqual(1, app.Run.BlindIndex);
        }

        [Test]
        public void FailingABlind_EndsTheRunAndSavesTheBestAnte()
        {
            Click(app.StartRect);
            Run(4);
            app.Run.Arrange(ante: 3, blind: 0, score: 0, target: 1000000);
            for (var hand = 0; hand < 4; hand++)
            {
                Click(app.HandSlot(0));
                Run(2);
                Click(app.PlayRect);
                Run(200);
            }

            Assert.AreEqual(LuckyScreen.Over, app.Screen);
            Assert.AreEqual(3, app.Best);
        }

        [Test]
        public void TheGame_RestsWhenNothingMoves_AndWakesOnATouch()
        {
            Assert.IsFalse(app.Resting, "the menu bobs its cards");
            Run(60 * 6);
            Assert.IsTrue(app.Resting, "and holds them still after a few seconds");
            Click(app.StartRect);
            Run(120);
            Assert.IsTrue(app.Resting, "a hand on the table that nobody touches");
            input.Next.Pointer = new float2(0.3f, 0.7f);
            Run(1);
            Assert.IsFalse(app.Resting, "a moving pointer wakes it");
            Run(60);
            Assert.IsTrue(app.Resting);
            Click(app.HandSlot(0));
            Assert.IsFalse(app.Resting);
            Run(120);
            Click(app.PlayRect);
            Run(2);
            Assert.IsFalse(app.Resting, "a hand being counted is never resting");
        }

        // What the Frame Debugger would show, counted: the whole interface, cards and text, is one batch of one atlas page,
        // so a frame costs one draw call on every screen.
        [Test]
        public void EveryScreen_IsOneBatchAndSoOneDrawCall()
        {
            Assert.AreEqual(1, loop.Sprites.BatchCount, "menu");
            Click(app.StartRect);
            Run(4);
            Click(app.HandSlot(0));
            Run(2);
            Assert.AreEqual(1, loop.Sprites.BatchCount, "playing");
            Click(app.PlayRect);
            Run(40);
            Assert.AreEqual(1, loop.Sprites.BatchCount, "counting");
            app.Run.Arrange(score: app.Run.Target - 1);
            Run(200);
            Click(app.HandSlot(0));
            Run(2);
            Click(app.PlayRect);
            Run(200);
            Assert.AreEqual(LuckyScreen.Shop, app.Screen);
            Assert.AreEqual(1, loop.Sprites.BatchCount, "shop");
        }

        [Test]
        public void TheSpritesOfAFrame_StayFewAcrossScreens()
        {
            Click(app.StartRect);
            Run(4);
            Assert.Less(app.DrawnSprites, 400, "a full hand with jokers and text is a few hundred sprites");
        }
    }
}

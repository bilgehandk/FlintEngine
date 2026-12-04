using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using Game.Jewels;
using NUnit.Framework;
using Unity.Mathematics;

namespace Game.Tests
{
    // The match three sample, played headless with the pointer and the keys.
    public sealed class JewelsTests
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
        private JewelsApp app;
        private ScriptedInput input;
        private HostLoop loop;
        private MemorySaveStore store;

        [SetUp]
        public void SetUp()
        {
            store = new MemorySaveStore();
            Start();
        }

        private void Start()
        {
            var provider = new MemoryAssetProvider();
            foreach (var file in new[] { JewelsApp.AtlasFile, JewelsApp.FontFile, JewelsApp.EffectFile })
                provider.Add(file, File.ReadAllBytes(Content + file));
            app = new JewelsApp(provider, store, seed: 5);
            input = new ScriptedInput();
            loop = new HostLoop(app, 256, spriteCapacity: 1024, input: input, sounds: Sounds) { Screen = ScreenInfo.FromPixels(540, 960) };
            // The tiles of a new game drop in first.
            Run(3);
            Settle();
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

        private void Settle()
        {
            for (var i = 0; i < 900 && app.Phase != JewelsPhase.Waiting && app.Phase != JewelsPhase.Over; i++) Run(1);
            Assert.That(app.Phase, Is.EqualTo(JewelsPhase.Waiting).Or.EqualTo(JewelsPhase.Over));
        }

        private void Press(float2 screen)
        {
            input.Next.Pointer = screen;
            input.Next.Held = input.Next.Pressed = RawInput.Bit(InputButton.Pointer);
            Run(1);
        }

        private void Release()
        {
            input.Next.Held = 0;
            input.Next.Released = RawInput.Bit(InputButton.Pointer);
            Run(1);
        }

        private void Tap(int2 cell)
        {
            Press(app.ScreenOf(cell));
            Release();
        }

        private void Key(InputButton button)
        {
            input.Next.Held = input.Next.Pressed = RawInput.Bit(button);
            Run(1);
            input.Next.Held = 0;
            input.Next.Released = RawInput.Bit(button);
            Run(1);
        }

        // Two neighbours whose exchange makes nothing.
        private (int2, int2) Useless()
        {
            for (var y = 0; y < app.Board.Size.y; y++)
            for (var x = 0; x + 1 < app.Board.Size.x; x++)
                if (!app.Board.CanSwap(new int2(x, y), new int2(x + 1, y)))
                    return (new int2(x, y), new int2(x + 1, y));
            Assert.Fail("every pair makes a line");
            return default;
        }

        [Test]
        public void Jewels_StartsWithAFullBoardWithoutLines_AndAMove()
        {
            Assert.AreEqual(JewelsPhase.Waiting, app.Phase);
            Assert.AreEqual(JewelsApp.Moves, app.MovesLeft);
            Assert.AreEqual(0, app.Score);
            Assert.AreEqual(0, app.Board.FindMatches());
            Assert.IsTrue(app.Board.TryFindMove(out _, out _));
        }

        [Test]
        public void TappingTwoNeighboursThatMakeALine_Scores_AndSpendsAMove()
        {
            Assert.IsTrue(app.Board.TryFindMove(out var a, out var b));

            Tap(a);
            Assert.AreEqual(a, app.Selected);
            Tap(b);
            Run(15);
            Settle();

            Assert.Greater(app.Score, 0);
            Assert.AreEqual(JewelsApp.Moves - 1, app.MovesLeft);
            Assert.AreEqual(0, app.Board.FindMatches(), "every line was cleared, chains too");
            for (var y = 0; y < app.Board.Size.y; y++)
            for (var x = 0; x < app.Board.Size.x; x++)
                Assert.AreNotEqual(MatchBoard.Empty, app.Board[new int2(x, y)]);
        }

        [Test]
        public void DraggingATileOntoItsNeighbour_SwapsThem()
        {
            Assert.IsTrue(app.Board.TryFindMove(out var a, out var b));

            Press(app.ScreenOf(a));
            input.Next.Pointer = app.ScreenOf(b);
            input.Next.Held = RawInput.Bit(InputButton.Pointer);
            Run(1);
            Release();
            Run(15);
            Settle();

            Assert.AreEqual(JewelsApp.Moves - 1, app.MovesLeft);
        }

        [Test]
        public void ASwapThatMakesNothing_ComesBack_AndCostsNothing()
        {
            var (a, b) = Useless();
            var first = app.Board[a];

            Tap(a);
            Tap(b);
            Run(2);
            Assert.AreEqual(JewelsPhase.Returning, app.Phase);
            Settle();

            Assert.AreEqual(first, app.Board[a]);
            Assert.AreEqual(JewelsApp.Moves, app.MovesLeft);
        }

        [Test]
        public void TappingFarAway_OnlyMovesTheSelection_AndTappingAgainDropsIt()
        {
            Tap(new int2(0, 0));
            Tap(new int2(4, 4));
            Assert.AreEqual(new int2(4, 4), app.Selected);
            Tap(new int2(4, 4));
            Assert.AreEqual(new int2(-1, -1), app.Selected);
        }

        [Test]
        public void TheKeys_MoveACursor_AndSwapAGrabbedTile()
        {
            Assert.IsTrue(app.Board.TryFindMove(out var a, out var b));
            var at = app.Cursor;
            while (at.x != a.x)
            {
                Key(a.x > at.x ? InputButton.Right : InputButton.Left);
                at = app.Cursor;
            }

            while (at.y != a.y)
            {
                Key(a.y > at.y ? InputButton.Up : InputButton.Down);
                at = app.Cursor;
            }

            Key(InputButton.Primary);
            Assert.AreEqual(a, app.Selected);
            Key(b.x > a.x ? InputButton.Right : InputButton.Up);
            Run(15);
            Settle();

            Assert.AreEqual(JewelsApp.Moves - 1, app.MovesLeft);
        }

        [Test]
        public void WaitingLong_ShowsAHint()
        {
            Assert.IsFalse(app.Hinting);
            Run(60 * 7);
            Assert.IsTrue(app.Hinting);
        }

        [Test]
        public void TheGameEndsWhenTheMovesRunOut_KeepsTheBest_AndStartsAgain()
        {
            for (var move = 0; move < JewelsApp.Moves; move++)
            {
                Assert.AreEqual(JewelsPhase.Waiting, app.Phase);
                Assert.IsTrue(app.Board.TryFindMove(out var a, out var b), "a stuck board is shuffled");
                Tap(a);
                Tap(b);
                Run(15);
                Settle();
            }

            Assert.AreEqual(JewelsPhase.Over, app.Phase);
            var score = app.Score;
            Assert.AreEqual(score, app.Best);

            Key(InputButton.Start);
            Run(3);
            Settle();
            Assert.AreEqual(JewelsPhase.Waiting, app.Phase);
            Assert.AreEqual(0, app.Score);
            Assert.AreEqual(score, app.Best);

            loop.Dispose();
            app.Dispose();
            Start();
            Assert.AreEqual(score, app.Best, "the best score was saved");
        }

        [Test]
        public void ARestingBoard_DoesNotAllocate()
        {
            Run(30);

            AllocAssert.Zero(() => loop.Frame(1.0 / 60));
        }
    }
}

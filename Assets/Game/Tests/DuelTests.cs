using System;
using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using Game.Duel;
using NUnit.Framework;
using Unity.Mathematics;

namespace Game.Tests
{
    public sealed class DuelTests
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

        private const float Aspect = 540f / 960;
        // On a screen of 540 x 960, from the middle of the screen.
        private static readonly float2 PlayButton = new float2(0.5f, 0.5f);
        private static readonly float2 LanguageButton = new float2(0.5f, 0.39f);
        private static readonly float2 UndoButton = new float2(0.5f - 13.2f / (100 * Aspect), 0.055f);
        private static readonly float2 EndButton = new float2(0.5f + 13.2f / (100 * Aspect), 0.055f);

        private MemorySaveStore store;
        private DuelGame game;
        private ScriptedInput input;
        private HostLoop loop;

        [SetUp]
        public void SetUp()
        {
            store = new MemorySaveStore();
            Open();
        }

        [TearDown]
        public void TearDown() => Close();

        private void Open()
        {
            var assets = new MemoryAssetProvider();
            foreach (var file in new[] { "pisti.atlas.bytes", "pisti.font.bytes", "pisti.fx.bytes", "duel.strings.bytes" })
                assets.Add(file, File.ReadAllBytes("Assets/StreamingAssets/Flint/" + file));
            game = new DuelGame(assets, store);
            input = new ScriptedInput();
            loop = new HostLoop(game, 128, spriteCapacity: 1024, input: input) { Screen = ScreenInfo.FromPixels(540, 960) };
            Run(3);
        }

        private void Close()
        {
            loop.Dispose();
            game.Dispose();
        }

        private DuelDirector Director => game.Director;

        private void Run(int frames)
        {
            for (var i = 0; i < frames; i++) loop.Frame(1.0 / 60);
        }

        private static float2 HalfScreen(float2 world)
        {
            var half = math.max(9, 4.4f / Aspect);
            return world / (2 * half * new float2(Aspect, 1)) + 0.5f;
        }

        private void Down(float2 screen)
        {
            input.Next.Pointer = screen;
            input.Next.Held = input.Next.Pressed = RawInput.Bit(InputButton.Pointer);
            Run(1);
        }

        private void Move(float2 screen)
        {
            input.Next.Pointer = screen;
            Run(1);
        }

        private void Up()
        {
            input.Next.Held = 0;
            input.Next.Released = RawInput.Bit(InputButton.Pointer);
            Run(2);
        }

        private void Click(float2 screen)
        {
            Down(screen);
            Up();
        }

        private void Press(InputButton button)
        {
            input.Next.Pressed = input.Next.Released = RawInput.Bit(button);
            Run(2);
        }

        private float2 HandAt(int index) => HalfScreen(DuelLayout.Hand(index, Director.State.Bottom.Hand.Length));
        private static float2 ColumnAt(int column, int row = 0) => HalfScreen(DuelLayout.Board.Center(new int2(column, row)));

        private void Drag(int index, float2 to)
        {
            Down(HandAt(index));
            Move(to);
            Up();
        }

        private int Affordable()
        {
            var side = Director.State.Bottom;
            for (var i = 0; i < side.Hand.Length; i++)
                if (DuelRules.Cost(side.Hand[i]) <= side.Energy) return i;
            return -1;
        }

        // A duel whose first hand has something to play.
        private void Deal()
        {
            Click(PlayButton);
            for (var tries = 0; tries < 20 && Affordable() < 0; tries++)
            {
                game.Load(true);
                Run(3);
            }

            Assert.AreEqual(DuelPhase.YourTurn, Director.Phase);
            Run(30);
        }

        [Test]
        public void TheMenuWaits_AndPlayDeals()
        {
            Assert.AreEqual(DuelPhase.Menu, Director.Phase);
            Run(60);
            Assert.AreEqual(DuelPhase.Menu, Director.Phase);
            Click(PlayButton);
            Assert.AreEqual(DuelPhase.YourTurn, Director.Phase);
        }

        [Test]
        public void DraggingACardToAColumn_PlaysIt_AndUndoTakesItBack()
        {
            Deal();
            var before = Director.State;
            var card = Affordable();
            Drag(card, ColumnAt(1));
            Assert.AreEqual(before.Bottom.Hand[card], Director.State.Bottom.Units[1].Card);
            Assert.Greater(Director.State.Bottom.Units[1].Strength, 0);
            Assert.AreEqual(1, Director.Undoable);
            Click(UndoButton);
            Assert.AreEqual(before, Director.State);
            Assert.AreEqual(0, Director.Undoable);
        }

        [Test]
        public void ACardLetGoBesideYourColumns_StaysInTheHand()
        {
            Deal();
            var before = Director.State;
            var card = Affordable();
            Drag(card, ColumnAt(1, 1));
            Drag(card, new float2(0.5f, 0.9f));
            Assert.AreEqual(before, Director.State);
        }

        [Test]
        public void ATapOnACard_ThenOnAColumn_PlaysItToo_AndSoDoTheKeys()
        {
            Deal();
            var card = Affordable();
            Click(HandAt(card));
            Assert.AreEqual(card, Director.Selected);
            Click(HandAt(card));
            Assert.AreEqual(-1, Director.Selected);
            Click(HandAt(card));
            Click(ColumnAt(2));
            Assert.Greater(Director.State.Bottom.Units[2].Strength, 0);
            Press(InputButton.Back);
            Assert.AreEqual(0, Director.State.Bottom.Units[2].Strength);

            for (var i = 0; i <= card; i++) Press(InputButton.Right);
            Assert.AreEqual(card, Director.Selected);
            Press(InputButton.Primary);
            Assert.Greater(Director.State.Bottom.Units[0].Strength, 0);
        }

        [Test]
        public void EndingTheTurn_LetsTheComputerMove_AndComesBack()
        {
            Deal();
            Drag(Affordable(), ColumnAt(0));
            Click(EndButton);
            Assert.AreEqual(DuelPhase.TheirTurn, Director.Phase);
            Assert.AreEqual(0, Director.Undoable, "what was ended stays");
            for (var i = 0; i < 600 && Director.Phase == DuelPhase.TheirTurn; i++) Run(1);
            Assert.AreEqual(DuelPhase.YourTurn, Director.Phase);
            Assert.AreEqual(3, Director.State.Turn);
        }

        private void PlayToTheEnd()
        {
            for (var i = 0; i < 20000 && Director.Phase != DuelPhase.Over; i++)
            {
                if (Director.Phase == DuelPhase.YourTurn)
                {
                    // The computer's own choice, entered through the keys.
                    if (DuelOpponent.TryChoose(Director.State, out var hand, out var column) && column == FirstFree(hand))
                    {
                        while (Director.Selected != hand) Press(InputButton.Right);
                        Press(InputButton.Primary);
                    }
                    else Press(InputButton.Start);
                }
                else Run(1);
            }

            Assert.AreEqual(DuelPhase.Over, Director.Phase);
        }

        private int FirstFree(int hand)
        {
            for (var column = 0; column < DuelRules.Columns; column++)
                if (DuelRules.CanPlay(Director.State, hand, column)) return column;
            return -1;
        }

        [Test]
        public void AWin_IsCounted_AndRemembered()
        {
            Deal();
            for (var games = 0; games < 30 && Director.Wins == 0; games++)
            {
                if (games > 0)
                {
                    game.Load(true);
                    Run(3);
                }

                PlayToTheEnd();
            }

            Assert.AreEqual(1, Director.Wins);
            Close();
            Open();
            Assert.AreEqual(1, Director.Wins);
        }

        [Test]
        public void TheLanguage_Switches_AndIsRemembered()
        {
            Click(LanguageButton);
            Assert.AreEqual("tr", game.Texts.Language);
            Close();
            Open();
            Assert.AreEqual("tr", game.Texts.Language);
        }

        [Test]
        public void ATurnWithADragAndTheComputersAnswer_AllocatesNothing()
        {
            Deal();
            var held = RawInput.Bit(InputButton.Pointer);
            var frames = 0;
            Action turn = () =>
            {
                var at = frames++ % 240;
                if (at == 0)
                {
                    input.Next.Pointer = HalfScreen(DuelLayout.Hand(0, Director.State.Bottom.Hand.Length));
                    input.Next.Held = input.Next.Pressed = held;
                }
                else if (at < 30) input.Next.Pointer = math.lerp(input.Next.Pointer, ColumnAt(at % 3), 0.2f);
                else if (at == 30)
                {
                    input.Next.Held = 0;
                    input.Next.Released = held;
                }
                else if (at == 40) input.Next.Pressed = input.Next.Released = RawInput.Bit(InputButton.Start);

                loop.Frame(1.0 / 60);
            };
            // The first turns run every path once: the editor allocates the first time a piece of code runs.
            for (var i = 0; i < 480; i++) turn();
            var round = Director.State.Turn;
            AllocAssert.Zero(turn, 720);
            Assert.Greater(Director.State.Turn, round, "turns passed while measuring");
        }
    }
}

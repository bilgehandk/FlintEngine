using System;
using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using Game.Dash;
using NUnit.Framework;
using Unity.Mathematics;

namespace Game.Tests
{
    public sealed class DashTests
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

        private sealed class Motor : IHapticOutput
        {
            public Haptic Last;
            public void Play(Haptic strength) => Last = strength;
        }

        // On a screen of 540 x 960 the buttons of the menu, from the middle of the screen.
        private static readonly float2 PlayButton = new float2(0.5f, 0.5f);
        private static readonly float2 LanguageButton = new float2(0.5f, 0.39f);
        private static readonly float2 AgainButton = new float2(0.5f, 0.41f);

        private MemorySaveStore store;
        private DashGame game;
        private ScriptedInput input;
        private Motor motor;
        private HostLoop loop;

        private static MemoryAssetProvider CommittedContent()
        {
            var provider = new MemoryAssetProvider();
            foreach (var file in new[] { "dash.atlas.bytes", "dash.anim.bytes", "dash.font.bytes", "dash.fx.bytes", "dash.strings.bytes" })
                provider.Add(file, File.ReadAllBytes("Assets/StreamingAssets/Flint/" + file));
            return provider;
        }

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
            game = new DashGame(CommittedContent(), store);
            input = new ScriptedInput();
            motor = new Motor();
            loop = new HostLoop(game, 256, spriteCapacity: 1024, input: input) { Screen = ScreenInfo.FromPixels(540, 960), HapticOutput = motor };
            Run(3);
        }

        private void Close()
        {
            loop.Dispose();
            game.Dispose();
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
            Run(2);
        }

        private void Press(InputButton button)
        {
            input.Next.Pressed = input.Next.Released = RawInput.Bit(button);
            Run(1);
        }

        private Director Director => game.Director;

        private void Crash()
        {
            // Standing still runs into a wall sooner or later.
            for (var i = 0; i < 3600 && Director.Phase == DashPhase.Playing; i++) Run(1);
            Assert.AreEqual(DashPhase.Over, Director.Phase);
        }

        [Test]
        public void Rules_AlwaysLeaveAWayThrough()
        {
            var rules = DashRules.New(7);
            // The lanes a runner can be in, one bit each: from one row to the next it moves at most one lane.
            var reach = 1 << 1;
            var rows = 0;
            var coins = 0;
            for (var i = 0; i < 60 * 600; i++)
            {
                if (!rules.Advance(1f / 60, out var row)) continue;
                rows++;
                Assert.AreNotEqual(0, row.Blocked);
                reach = (reach | reach << 1 | reach >> 1) & 7 & ~row.Blocked;
                Assert.AreNotEqual(0, reach, "there is a way through");
                if (row.Coin < 0) continue;
                coins++;
                Assert.AreNotEqual(0, reach & 1 << row.Coin, "a coin lies where one can get");
            }

            Assert.Greater(rows, 1000);
            Assert.Greater(coins, rows / 3);
        }

        [Test]
        public void Rules_GetFasterByLevel_UpToATop_AndTheSameSeedGivesTheSameRoad()
        {
            DashRules a = DashRules.New(3), b = DashRules.New(3);
            Assert.AreEqual(DashRules.StartSpeed, a.Speed);
            for (var i = 0; i < 60 * 200; i++)
            {
                var due = a.Advance(1f / 60, out var row);
                Assert.AreEqual(due, b.Advance(1f / 60, out var other));
                Assert.AreEqual(row.Blocked, other.Blocked);
            }

            Assert.Greater(a.Level, 10);
            Assert.AreEqual(DashRules.TopSpeed, a.Speed);
            a.CollectCoin();
            Assert.AreEqual((int)a.Distance + DashRules.CoinPoints, a.Score);
        }

        [Test]
        public void TheMenuWaits_AndPlayStartsARun()
        {
            Assert.AreEqual(DashPhase.Menu, Director.Phase);
            Run(120);
            Assert.AreEqual(0, Director.Rules.Distance);
            Click(PlayButton);
            Assert.AreEqual(DashPhase.Playing, Director.Phase);
            Run(60);
            Assert.Greater(Director.Rules.Score, 0);
        }

        [Test]
        public void TapsAndKeys_ChangeLanes()
        {
            Click(PlayButton);
            Assert.AreEqual(1, game.Runner.Lane);
            Click(new float2(0.1f, 0.2f));
            Assert.AreEqual(0, game.Runner.Lane);
            Click(new float2(0.1f, 0.2f));
            Assert.AreEqual(0, game.Runner.Lane, "there is no lane further out");
            Click(new float2(0.9f, 0.2f));
            Assert.AreEqual(1, game.Runner.Lane);
            Press(InputButton.Right);
            Run(1);
            Assert.AreEqual(2, game.Runner.Lane);
            Run(20);
            Assert.AreEqual(DashRules.LaneX(2), game.Scene.PositionOf(game.Runner.Entity).x, 1e-3f);
        }

        [Test]
        public void ACrash_EndsTheRun_ShakesTheDevice_AndKeepsTheBest()
        {
            Click(PlayButton);
            Crash();
            var score = Director.Rules.Score;
            Assert.IsTrue(Director.Record);
            Assert.AreEqual(score, Director.Best);
            Assert.AreEqual(Haptic.Heavy, motor.Last);
            var distance = Director.Rules.Distance;
            Run(30);
            Assert.AreEqual(distance, Director.Rules.Distance, "the road stands");

            Click(AgainButton);
            Assert.AreEqual(DashPhase.Over, Director.Phase, "a finger still tapping presses nothing");
            Run(40);
            Click(AgainButton);
            Assert.AreEqual(DashPhase.Playing, Director.Phase);
            Assert.AreEqual(score, Director.Best);

            Close();
            Open();
            Assert.AreEqual(score, game.Director.Best, "also after the game was closed");
        }

        [Test]
        public void TheLanguage_Switches_AndIsRemembered()
        {
            Assert.AreEqual("en", game.Texts.Language);
            Click(LanguageButton);
            Assert.AreEqual("tr", game.Texts.Language);
            Close();
            Open();
            Assert.AreEqual("tr", game.Texts.Language);
        }

        [Test]
        public void ARunnerThatLooksAhead_CollectsCoins_AndSurvives()
        {
            Click(PlayButton);
            for (var i = 0; i < 60 * 45 && Director.Phase == DashPhase.Playing; i++)
            {
                Steer();
                Run(1);
            }

            Assert.AreEqual(DashPhase.Playing, Director.Phase, $"crashed after {Director.Rules.Time} s");
            Assert.Greater(Director.Rules.Coins, 10);
            Assert.GreaterOrEqual(Director.Rules.Level, 4);
        }

        // Moves towards a free lane of the nearest row ahead. Allocates nothing.
        private void Steer()
        {
            var runner = game.Runner;
            var walls = game.Scene.World.Store<Collider2D>();
            var positions = game.Scene.World.Store<Position2D>();
            var nearest = float.MaxValue;
            var blocked = 0;
            for (var pass = 0; pass < 2; pass++)
            for (var i = 0; i < walls.Count; i++)
            {
                var entity = walls.EntityAt(i);
                if (!game.Scene.CompareTag(entity, "wall")) continue;
                var at = positions.Get(entity).Value;
                // Rows that still can touch the runner.
                if (at.y < Runner.Line - 1.3f) continue;
                if (pass == 0) nearest = math.min(nearest, at.y);
                else if (at.y < nearest + 1) blocked |= 1 << ((int)math.round(at.x / DashRules.LaneWidth) + 1);
            }

            if ((blocked & 1 << runner.Lane) == 0) return;
            var towards = runner.Lane == 0 ? 1 : runner.Lane == 2 ? -1 : (blocked & 1) == 0 ? -1 : 1;
            input.Next.Pressed = input.Next.Released = RawInput.Bit(towards < 0 ? InputButton.Left : InputButton.Right);
        }

        [Test]
        public void ARun_AllocatesNothing()
        {
            Click(PlayButton);
            Action frame = () =>
            {
                Steer();
                loop.Frame(1.0 / 60);
            };
            // The editor allocates once in the life of the process when the code of a first coin runs for the first
            // time: five objects, and none for the first coin of a second game.
            for (var i = 0; i < 3600 && Director.Rules.Coins < 1; i++) frame();
            var coins = Director.Rules.Coins;
            AllocAssert.Zero(frame, 900);
            Assert.AreEqual(DashPhase.Playing, Director.Phase, "measured while running");
            Assert.Greater(Director.Rules.Coins, coins, "coins were collected while measuring");
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using Game.Arcade;
using Game.Ember;
using NUnit.Framework;
using Unity.Mathematics;

namespace Game.Tests
{
    public sealed class EmberTests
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

        private sealed class Speakers : IAudioOutput
        {
            public readonly List<int> Played = new List<int>(4096);
            public void Play(int voice, SoundId sound, float volume, float pitch) => Played.Add(sound.Value);
        }

        private static readonly SoundCatalog Sounds = new SoundCatalog(new[] { "burst", "pickup" }, new[] { 0.25f, 0.12f });
        private static readonly float2 MiddleButton = new float2(0.5f, 0.5f);
        private static readonly float2 PauseButton = new float2(0.96f, 0.96f);
        private static readonly float2 FarAway = new float2(50, 50);

        private MemorySaveStore store;
        private EmberGame game;
        private ScriptedInput input;
        private Speakers speakers;
        private HostLoop loop;

        private static MemoryAssetProvider CommittedContent()
        {
            var provider = new MemoryAssetProvider();
            foreach (var file in new[] { "arcade.atlas.bytes", "arcade.anim.bytes", "arcade.font.bytes", "arcade.tilemap.bytes", "arcade.fx.bytes" })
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
            game = new EmberGame(CommittedContent(), store);
            input = new ScriptedInput();
            speakers = new Speakers();
            loop = new HostLoop(game, 256, spriteCapacity: 1024, input: input, sounds: Sounds, audio: speakers)
                { Screen = ScreenInfo.FromPixels(1600, 900) };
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

        private void Press(InputButton button)
        {
            input.Next.Pressed = input.Next.Released = RawInput.Bit(button);
            Run(1);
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

        private void Play()
        {
            Press(InputButton.Start);
            Run(2);
            Assert.AreEqual(EmberPhase.Playing, game.Referee.Phase);
        }

        private ref float2 PositionOf(Entity entity) => ref game.Scene.PositionOf(entity);

        private List<Entity> Slimes()
        {
            var found = new List<Entity>();
            var velocities = loop.World.Store<Velocity2D>();
            for (var i = 0; i < velocities.Count; i++)
                if (game.Scene.CompareTag(velocities.EntityAt(i), "slime")) found.Add(velocities.EntityAt(i));
            return found;
        }

        private void CalmSlimes()
        {
            foreach (var slime in Slimes())
            {
                game.Scene.GetBehaviour<Slime>(slime).Heading = 0;
                game.Scene.Teleport(slime, FarAway);
            }
        }

        private void TouchCoin()
        {
            game.Scene.Teleport(game.Hero, PositionOf(game.Coin));
            Run(1);
        }

        private void TouchSlime()
        {
            game.Scene.Teleport(game.Hero, PositionOf(Slimes()[0]));
            Run(1);
        }

        [Test]
        public void Ember_OpensWithTheMenuAndAWorldThatStandsStill()
        {
            Assert.AreEqual(EmberPhase.Menu, game.Referee.Phase);
            Assert.AreEqual(2, Slimes().Count);
            var before = loop.World.ComputeHash();
            input.Next.Held = RawInput.Bit(InputButton.Left);
            Run(30);
            Assert.AreEqual(before, loop.World.ComputeHash());
            Assert.Greater(loop.Sprites.QuadCount, 240, "tiles and menu");
        }

        [Test]
        public void Ember_StartKeyOrPlayButton_StartsAFreshGame()
        {
            Play();
            var slime = PositionOf(Slimes()[0]);
            Run(10);
            Assert.AreNotEqual(slime, PositionOf(Slimes()[0]));
            Close();
            Open();
            Click(MiddleButton);
            Run(2);
            Assert.AreEqual(EmberPhase.Playing, game.Referee.Phase);
            Assert.IsFalse(game.Referee.Rules.Dashing, "the click that started the game is not a tap");
        }

        [Test]
        public void Ember_KeysWalkTheHero()
        {
            Play();
            CalmSlimes();
            var start = PositionOf(game.Hero).x;
            input.Next.Held = RawInput.Bit(InputButton.Left);
            input.Next.Axis = new float2(-1, 0);
            Run(30);
            Assert.AreEqual(start - 3, PositionOf(game.Hero).x, 0.25f);
        }

        [Test]
        public void Ember_ACoin_Scores_Sounds_AndMovesAway()
        {
            Play();
            CalmSlimes();
            var place = PositionOf(game.Coin);
            TouchCoin();
            Assert.AreEqual(ArcadeRules.CoinPoints, game.Referee.Rules.Score);
            Assert.Greater(math.distance(PositionOf(game.Coin), place), 1);
            Assert.AreEqual(1, speakers.Played.Count);
            Assert.Greater(game.Scene.Particles.Count, 0);
        }

        [Test]
        public void Ember_EveryFifthCoin_BringsASlime()
        {
            Play();
            CalmSlimes();
            for (var i = 0; i < ArcadeRules.CoinsPerSlime; i++)
            {
                TouchCoin();
                CalmSlimes();
                game.Scene.Teleport(game.Hero, 0);
                Run(1);
            }

            Run(1);
            Assert.AreEqual(3, Slimes().Count);
        }

        [Test]
        public void Ember_ThreeTouchesEndTheGame_AndSaveTheBest()
        {
            Play();
            CalmSlimes();
            TouchCoin();
            for (var i = 0; i < ArcadeRules.StartLives; i++)
            {
                TouchSlime();
                game.Scene.Teleport(game.Hero, 0);
                Run((int)(ArcadeRules.InvulnerableSeconds * 60) + 5);
            }

            Assert.AreEqual(EmberPhase.Over, game.Referee.Phase);
            Assert.AreEqual(ArcadeRules.CoinPoints, store.Read(EmberGame.BestKey));
            Press(InputButton.Start);
            Run(2);
            Assert.AreEqual(EmberPhase.Playing, game.Referee.Phase);
            Assert.AreEqual(0, game.Referee.Rules.Score);
            Assert.AreEqual(2, Slimes().Count);
        }

        [Test]
        public void Ember_ThePauseButton_HoldsTheWorld()
        {
            Play();
            Click(PauseButton);
            Assert.AreEqual(EmberPhase.Paused, game.Referee.Phase);
            Run(1);
            var before = loop.World.ComputeHash();
            Run(30);
            Assert.AreEqual(before, loop.World.ComputeHash());
            Press(InputButton.Start);
            Run(3);
            Assert.AreEqual(EmberPhase.Playing, game.Referee.Phase);
            Assert.AreNotEqual(before, loop.World.ComputeHash());
        }

        [Test]
        public void Ember_Playing_AllocatesNothing()
        {
            Play();
            var frame = 0;
            Action step = () =>
            {
                frame++;
                input.Next.Held = RawInput.Bit(frame % 120 < 60 ? InputButton.Left : InputButton.Right);
                if (frame % 50 == 0) input.Next.Pressed = RawInput.Bit(InputButton.Primary);
                if (frame % 20 == 0) game.Scene.Teleport(game.Hero, PositionOf(game.Coin));
                loop.Frame(1.0 / 60);
            };
            AllocAssert.Zero(step, 200, warmup: 150);
            Assert.AreEqual(0, loop.World.GrowthCount);
            Assert.AreEqual(0, loop.Sprites.GrowthCount);
        }
    }
}

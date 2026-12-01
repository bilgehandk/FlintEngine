using System.IO;
using Flint.Core;
using Flint.Host;
using Game.Arcade;
using NUnit.Framework;
using Unity.Mathematics;

namespace Game.Tests
{
    /// <summary>The sample game's particles and music.</summary>
    public sealed class ArcadeEffectsTests
    {
        private const string Content = "Assets/StreamingAssets/Flint/";
        private static readonly SoundCatalog Sounds = new SoundCatalog(new[] { "burst", "pickup", "theme" }, new[] { 0.25f, 0.12f, 8f });

        private sealed class Keys : IInputSource
        {
            private ulong pressed;

            public void Press(InputButton button) => pressed |= RawInput.Bit(button);

            public void Poll(ref RawInput input)
            {
                input = new RawInput { Pointer = 0.5f, Pressed = pressed, Released = pressed };
                pressed = 0;
            }
        }

        private sealed class Speakers : IAudioOutput, IMusicOutput
        {
            public MusicDeck First;

            public void Play(int voice, SoundId sound, float volume, float pitch) { }

            public void Music(int deck, in MusicDeck state)
            {
                if (deck == 0) First = state;
            }
        }

        private ArcadeApp app;
        private HostLoop loop;
        private Keys keys;
        private Speakers speakers;
        private MemorySaveStore store;

        [SetUp]
        public void SetUp() => store = new MemorySaveStore();

        [TearDown]
        public void TearDown()
        {
            loop?.Dispose();
            app?.Dispose();
            loop = null;
            app = null;
        }

        private void Open(SoundCatalog sounds = null)
        {
            var assets = new MemoryAssetProvider();
            foreach (var path in Directory.GetFiles(Content, "arcade*.bytes")) assets.Add(Path.GetFileName(path), File.ReadAllBytes(path));
            app = new ArcadeApp(assets, store);
            keys = new Keys();
            speakers = new Speakers();
            loop = new HostLoop(app, 256, spriteCapacity: 1024, input: keys, sounds: sounds ?? Sounds, audio: speakers)
                { Screen = ScreenInfo.FromPixels(1600, 900) };
            Run(3);
        }

        private void Run(int frames)
        {
            for (var i = 0; i < frames; i++) loop.Frame(1.0 / 60);
        }

        private void Press(InputButton button, int frames = 3)
        {
            keys.Press(button);
            Run(frames);
        }

        private ref float2 PositionOf(Entity entity) => ref loop.World.Store<Position2D>().Get(entity).Value;

        // Slimes out of the way, so that only what the test does happens.
        private void CalmSlimes()
        {
            var velocities = loop.World.Store<Velocity2D>();
            for (var i = 0; i < velocities.Count; i++) PositionOf(velocities.EntityAt(i)) = 40 + i * 3;
        }

        [Test]
        public void Coin_BurstsIntoSparks_ThatDieAway()
        {
            Open();
            Press(InputButton.Start);
            CalmSlimes();
            Assert.AreEqual(0, app.Particles);
            var quads = loop.Sprites.QuadCount;
            PositionOf(app.Player) = PositionOf(app.Coin);
            Run(2);
            Assert.Greater(app.Particles, 0);
            Assert.Greater(loop.Sprites.QuadCount, quads, "they are drawn");
            CalmSlimes();
            PositionOf(app.Player) = 40 * new float2(-1, -1);
            Run(120);
            Assert.AreEqual(0, app.Particles);
        }

        [Test]
        public void AHit_Bursts_AndParticlesStandStillWhilePaused()
        {
            Open();
            Press(InputButton.Start);
            var slime = loop.World.Store<Velocity2D>().EntityAt(0);
            PositionOf(slime) = PositionOf(app.Player);
            Run(1);
            var alive = app.Particles;
            Assert.Greater(alive, 0);
            Press(InputButton.Start, 90);
            Assert.AreEqual(ArcadePhase.Paused, app.Phase);
            Assert.AreEqual(alive, app.Particles);
        }

        [Test]
        public void ANewGame_StartsWithoutOldParticles()
        {
            Open();
            Press(InputButton.Start);
            CalmSlimes();
            PositionOf(app.Player) = PositionOf(app.Coin);
            Run(1);
            Press(InputButton.Start);
            Press(InputButton.Down, 1);
            Press(InputButton.Down, 1);
            Press(InputButton.Primary);
            Assert.AreEqual(ArcadePhase.Menu, app.Phase);
            Assert.AreEqual(0, app.Particles);
        }

        [Test]
        public void Music_FadesIn_AndIsQuieterWhilePaused()
        {
            Open();
            Run(120);
            Assert.AreEqual(Sounds.Find("theme").Value, speakers.First.Track.Value);
            var full = speakers.First.Volume;
            Assert.Greater(full, 0.2f);
            Press(InputButton.Start);
            Assert.AreEqual(full, speakers.First.Volume, 1e-4f);
            Press(InputButton.Start);
            Assert.AreEqual(ArcadePhase.Paused, app.Phase);
            Assert.Less(speakers.First.Volume, full * 0.6f);
            Assert.AreEqual(1, speakers.First.Start, "the theme never started over");
        }

        [Test]
        public void SoundSwitchedOff_SilencesTheMusic()
        {
            store.Write(ArcadeApp.SoundKey, 0);
            Open();
            Run(60);
            Assert.AreEqual(0, speakers.First.Track.Value);
            Press(InputButton.Down, 1);
            Press(InputButton.Down, 1);
            Press(InputButton.Primary, 90);
            Assert.IsTrue(app.SoundOn);
            Assert.Greater(speakers.First.Volume, 0.2f);
            Press(InputButton.Primary, 60);
            Assert.IsFalse(app.SoundOn);
            Assert.AreEqual(0, speakers.First.Track.Value);
        }

        [Test]
        public void AHostWithoutTheTheme_PlaysOn()
        {
            Open(SoundCatalog.Empty);
            Run(30);
            Assert.AreEqual(0, speakers.First.Track.Value);
            Assert.AreEqual(ArcadePhase.Menu, app.Phase);
        }
    }
}

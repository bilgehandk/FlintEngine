using Flint.Core;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleAudioTests
    {
        // snippet:audio
        public sealed class Cannon : IFlintApp, IAudioApp
        {
            private AudioQueue audio;
            private SoundId shot;

            // Called before Initialize. Sounds are the clips assigned to FlintHost, found by clip name.
            public void BindAudio(AudioQueue queue, SoundCatalog sounds)
            {
                audio = queue;
                shot = sounds.Find("shot");
            }

            public void Initialize(World world) { }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                if (input.WasPressed(InputButton.Primary)) audio.Play(shot, volume: 0.8f, priority: 1);
            }

            public void Render(World world, RenderFrame frame) { }
        }
        // endsnippet

        // snippet:mixer
        public sealed class Radio : IFlintApp, IAudioApp, IMusicApp, IMixerApp
        {
            // Normally mixer.bytes, compiled from the project's mixer.json and loaded like any content.
            private const string Buses = @"{ ""format"": ""flint.mixer"", ""version"": 1,
              ""buses"": [
                { ""name"": ""music"", ""volume"": 0.8, ""duck"": { ""by"": ""voice"", ""volume"": 0.3, ""attack"": 0.1, ""release"": 0.6 } },
                { ""name"": ""voice"" } ],
              ""sounds"": { ""hello"": ""voice"" } }";

            private AudioQueue audio;
            private AudioMixer mixer;
            private SoundId hello, theme;
            private bool muffled;

            public MixerAsset Mixing { get; } = MixerJson.Parse(Buses);

            public void BindAudio(AudioQueue queue, SoundCatalog sounds)
            {
                audio = queue;
                hello = sounds.Find("hello");
            }

            public void BindMusic(MusicPlayer music, SoundCatalog sounds)
            {
                theme = sounds.Find("theme");
                music.Play(theme);
            }

            public void BindMixer(AudioMixer bound) => mixer = bound;

            public void Initialize(World world) { }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                // The music makes room while this is heard.
                if (input.WasPressed(InputButton.Primary)) audio.Play(hello);
                if (!input.WasPressed(InputButton.Start)) return;
                // A pause menu: the music goes dull behind it.
                muffled = !muffled;
                mixer.SetLowPass(mixer.MusicBus, muffled ? 600 : 0);
            }

            public void Render(World world, RenderFrame frame) { }
        }
        // endsnippet

        private sealed class Music : IAudioOutput, IMusicOutput
        {
            public float Volume;
            void IAudioOutput.Play(int voice, SoundId sound, float volume, float pitch) { }
            void IMusicOutput.Music(int deck, in MusicDeck state) { if (deck == 0) Volume = state.Volume; }
        }

        [Test]
        public void Docs_MixerExample_DucksTheMusic()
        {
            var output = new Music();
            using var loop = new HostLoop(new Radio(), 1, input: new PressOnce(),
                sounds: new SoundCatalog(new[] { "hello", "theme" }, new[] { 5f, 60f }), audio: output);
            for (var i = 0; i < 120; i++) loop.Frame(1.0 / 60);
            Assert.AreEqual(0.8f * 0.3f, output.Volume, 1e-4f);
        }

        private sealed class Output : IAudioOutput
        {
            public int Plays;
            public void Play(int voice, SoundId sound, float volume, float pitch) => Plays++;
        }

        private sealed class PressOnce : IInputSource
        {
            private bool pressed;

            public void Poll(ref RawInput input)
            {
                input.Pressed = pressed ? 0 : RawInput.Bit(InputButton.Primary);
                pressed = true;
            }
        }

        [Test]
        public void Docs_AudioExample_PlaysTheShot()
        {
            var output = new Output();
            using var loop = new HostLoop(new Cannon(), 1, input: new PressOnce(),
                sounds: new SoundCatalog(new[] { "shot" }, new[] { 0.2f }), audio: output);
            loop.Frame(1.0 / 60);
            loop.Frame(1.0 / 60);
            Assert.AreEqual(1, output.Plays);
        }
    }
}

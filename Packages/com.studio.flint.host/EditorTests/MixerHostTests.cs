using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using UnityEngine;

namespace Flint.Host.EditorTests
{
    // The host applies the app's mixer to what it plays and hands the app's input map to the input source.
    public sealed class MixerHostTests
    {
        private const string File = @"{ ""format"": ""flint.mixer"", ""version"": 1,
          ""buses"": [
            { ""name"": ""master"", ""volume"": 0.5 },
            { ""name"": ""music"", ""duck"": { ""by"": ""voice"", ""volume"": 0.5, ""attack"": 0, ""release"": 0 } },
            { ""name"": ""voice"", ""lowPass"": 800 } ],
          ""sounds"": { ""hello"": ""voice"" } }";

        private static readonly SoundCatalog Sounds = new SoundCatalog(new[] { "hello", "theme", "bang" }, new[] { 0.5f, 10f, 1f });

        private static MixerAsset Asset() => MixerAsset.Load(MixerJson.Compile(File));

        private sealed class App : IFlintApp, IAudioApp, IMusicApp, IMixerApp
        {
            public AudioQueue Audio;
            public MusicPlayer Music;
            public AudioMixer Mixer;
            public Action<AudioQueue, MusicPlayer> OnRender;
            public MixerAsset Mixing { get; set; }
            public void BindAudio(AudioQueue audio, SoundCatalog sounds) => Audio = audio;
            public void BindMusic(MusicPlayer music, SoundCatalog sounds) => Music = music;
            public void BindMixer(AudioMixer mixer) => Mixer = mixer;
            public void Initialize(World world) { }
            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) => OnRender?.Invoke(Audio, Music);
        }

        private sealed class Output : IMixedAudioOutput, IMusicOutput
        {
            public readonly float[] Volume = new float[4];
            public readonly float[] Cutoff = new float[4];
            public readonly float[] Deck = new float[MusicPlayer.Decks];
            public readonly float[] DeckCutoff = new float[MusicPlayer.Decks];
            public float PlayedVolume, CutoffWhenPlayed;
            public int Mixes;

            public void Play(int voice, SoundId sound, float volume, float pitch)
            {
                PlayedVolume = volume;
                CutoffWhenPlayed = Cutoff[voice];
            }

            public void Mix(int voice, float volume, float lowPass)
            {
                Mixes++;
                Volume[voice] = volume;
                Cutoff[voice] = lowPass;
            }

            public void Music(int deck, in MusicDeck state) => Deck[deck] = state.Volume;
            public void MixMusic(int deck, float lowPass) => DeckCutoff[deck] = lowPass;
        }

        private sealed class PlainOutput : IAudioOutput
        {
            public float PlayedVolume;
            public void Play(int voice, SoundId sound, float volume, float pitch) => PlayedVolume = volume;
        }

        private static App PlayingHello(bool once = true)
        {
            var asked = false;
            var app = new App { Mixing = Asset() };
            app.OnRender = (audio, music) =>
            {
                if (asked && once) return;
                asked = true;
                audio.Play(Sounds.Find("hello"), 0.8f);
                music.Play(Sounds.Find("theme"), 0);
            };
            return app;
        }

        [Test]
        public void ASound_PlaysThroughItsBus_WhichIsSetBeforeItStarts()
        {
            var app = PlayingHello();
            var output = new Output();
            using var loop = new HostLoop(app, 1, sounds: Sounds, audio: output, voices: 4);
            Assert.AreSame(loop.Mixer, app.Mixer);

            loop.Frame(0.1);

            Assert.AreEqual(0.4f, output.PlayedVolume, 1e-5f, "the sound's volume through the master");
            Assert.AreEqual(800, output.CutoffWhenPlayed);
        }

        [Test]
        public void ChangesToABus_ReachWhatIsPlaying_AndMusicDucksUnderIt()
        {
            var app = PlayingHello();
            var output = new Output();
            using var loop = new HostLoop(app, 1, sounds: Sounds, audio: output, voices: 4);
            loop.Frame(0.1);
            Assert.AreEqual(0.25f, output.Deck[0], 1e-5f, "half under the voice, half by the master");

            app.Mixer.SetVolume(app.Mixer.Find("voice"), 0.5f);
            app.Mixer.SetLowPass(app.Mixer.Find("music"), 1000);
            loop.Frame(0.1);
            Assert.AreEqual(0.2f, output.Volume[0], 1e-5f);
            Assert.AreEqual(1000, output.DeckCutoff[0]);

            loop.Frame(1);
            loop.Frame(0.1);
            Assert.AreEqual(0.5f, output.Deck[0], 1e-5f, "the voice has ended");
        }

        [Test]
        public void AnOutputThatCannotMix_GetsTheGainWhenASoundStarts()
        {
            var output = new PlainOutput();
            using var loop = new HostLoop(PlayingHello(), 1, sounds: Sounds, audio: output);

            loop.Frame(0.1);

            Assert.AreEqual(0.4f, output.PlayedVolume, 1e-5f);
        }

        [Test]
        public void AMixerThatArrivesLater_IsTakenOver_Once()
        {
            var app = new App();
            using var loop = new HostLoop(app, 1, sounds: Sounds);
            loop.Frame(0.1);
            Assert.AreEqual(1, loop.Mixer.BusCount);

            app.Mixing = Asset();
            loop.Frame(0.1);
            Assert.AreEqual(3, loop.Mixer.BusCount);

            loop.Mixer.SetVolume(default, 1);
            loop.Frame(0.1);
            Assert.AreEqual(1, loop.Mixer.Volume(default), "the same file is not read again");
        }

        [Test]
        public void MixedFrames_DoNotAllocate()
        {
            var output = new Output();
            using var loop = new HostLoop(PlayingHello(false), 1, sounds: Sounds, audio: output, voices: 4);
            Action frame = () => loop.Frame(1.0 / 60);

            AllocAssert.Zero(frame);

            Assert.Greater(output.Mixes, 50);
        }

        [Test]
        public void UnityOutput_GivesAFilteredVoiceAnObjectOfItsOwn_AndKeepsItsSound()
        {
            var owner = new GameObject("audio");
            var clips = new[] { AudioClip.Create("hello", 4410, 1, 44100, false) };
            try
            {
                using var output = new UnityAudioOutput(owner, clips, 2);
                output.Mix(0, 0.5f, 0);
                Assert.AreEqual(0, owner.transform.childCount, "nothing extra without a filter");
                output.Play(0, output.Catalog.Find("hello"), 0.5f, 1);

                output.Mix(0, 0.25f, 800);

                Assert.AreEqual(1, owner.transform.childCount);
                var child = owner.transform.GetChild(0);
                var source = child.GetComponent<AudioSource>();
                var filter = child.GetComponent<AudioLowPassFilter>();
                Assert.AreSame(clips[0], source.clip);
                Assert.AreEqual(0.25f, source.volume, 1e-5f);
                Assert.IsTrue(filter.enabled);
                Assert.AreEqual(800, filter.cutoffFrequency, 0.5f);
                Assert.AreEqual(1, owner.GetComponents<AudioSource>().Length, "the voice moved");

                output.Mix(0, 0.25f, 0);
                Assert.IsFalse(filter.enabled);
                Assert.AreEqual(1, owner.transform.childCount, "the object stays for next time");

                var player = new MusicPlayer();
                player.Play(output.Catalog.Find("hello"), 0);
                output.Music(0, player.Deck(0));
                output.MixMusic(0, 500);
                Assert.AreEqual(2, owner.transform.childCount);
                Assert.IsTrue(owner.transform.GetChild(1).GetComponent<AudioSource>().loop);
                output.MixMusic(1, 500);
                Assert.AreEqual(2, owner.transform.childCount, "a deck that never played needs nothing");

                Assert.Throws<ArgumentOutOfRangeException>(() => output.Mix(2, 1, 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => output.MixMusic(2, 0));
                output.Dispose();
                output.Mix(0, 1, 0);
                output.MixMusic(0, 0);
                Assert.AreEqual(0, owner.transform.childCount);
                Assert.AreEqual(0, owner.GetComponents<AudioSource>().Length);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
                foreach (var clip in clips) UnityEngine.Object.DestroyImmediate(clip);
            }
        }
    }
}

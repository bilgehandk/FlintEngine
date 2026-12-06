using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using UnityEngine;

namespace Flint.Host.EditorTests
{
    public sealed class AudioHostTests
    {
        private sealed class SoundApp : IFlintApp, IAudioApp
        {
            public AudioQueue Audio;
            public SoundCatalog Sounds;
            public bool BoundBeforeInitialize;
            public Action<AudioQueue> OnStep, OnRender;

            public void BindAudio(AudioQueue audio, SoundCatalog sounds)
            {
                Audio = audio;
                Sounds = sounds;
            }

            public void Initialize(World world) => BoundBeforeInitialize = Audio != null;
            public void FixedStep(World world, in InputState input, float deltaTime) => OnStep?.Invoke(Audio);
            public void Render(World world, RenderFrame frame) => OnRender?.Invoke(Audio);
        }

        private sealed class Output : IAudioOutput
        {
            public readonly List<(int voice, int sound, float volume, float pitch)> Played =
                new List<(int, int, float, float)>(64);

            public void Play(int voice, SoundId sound, float volume, float pitch) => Played.Add((voice, sound.Value, volume, pitch));
        }

        private static readonly SoundCatalog Catalog = new SoundCatalog(new[] { "long", "short" }, new[] { 1f, 0.01f });

        private sealed class MusicApp : IFlintApp, IMusicApp
        {
            public MusicPlayer Music;
            public SoundCatalog Sounds;
            public bool BoundBeforeInitialize;
            public Action<MusicPlayer> OnRender;

            public void BindMusic(MusicPlayer music, SoundCatalog sounds)
            {
                Music = music;
                Sounds = sounds;
            }

            public void Initialize(World world) => BoundBeforeInitialize = Music != null;
            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) => OnRender?.Invoke(Music);
        }

        private sealed class MusicOutput : IAudioOutput, IMusicOutput
        {
            public readonly (int track, float volume)[] Heard = new (int, float)[MusicPlayer.Decks];

            public void Play(int voice, SoundId sound, float volume, float pitch) { }
            public void Music(int deck, in MusicDeck state) => Heard[deck] = (state.Track.Value, state.Volume);
        }

        [Test]
        public void Loop_GivesAMusicAppThePlayer_AndPlaysItsFadesInRealTime()
        {
            var output = new MusicOutput();
            var app = new MusicApp { OnRender = music => music.Play(Catalog.Find("long"), 1) };
            using var loop = new HostLoop(app, 1, sounds: Catalog, audio: output);
            Assert.IsTrue(app.BoundBeforeInitialize);
            Assert.AreSame(loop.Music, app.Music);
            Assert.AreSame(Catalog, app.Sounds);
            loop.TimeScale = 0;
            loop.Frame(0.25);
            Assert.AreEqual(Catalog.Find("long").Value, output.Heard[0].track);
            Assert.AreEqual(0.25f, output.Heard[0].volume, 1e-5f, "a paused game still fades");
        }

        [Test]
        public void UnityOutput_LoopsMusicOnItsOwnSources_AndStopsThem()
        {
            var owner = new GameObject("audio");
            var clips = new[] { AudioClip.Create("theme", 4410, 1, 44100, false), AudioClip.Create("other", 4410, 1, 44100, false) };
            try
            {
                using var output = new UnityAudioOutput(owner, clips, 2);
                Assert.AreEqual(2, owner.GetComponents<AudioSource>().Length, "no music source before music is asked for");
                var player = new MusicPlayer();
                var theme = output.Catalog.Find("theme");
                output.Music(0, player.Deck(0));
                Assert.AreEqual(2, owner.GetComponents<AudioSource>().Length);
                player.Play(theme, 0, 0.5f);
                output.Music(0, player.Deck(0));
                var sources = owner.GetComponents<AudioSource>();
                Assert.AreEqual(3, sources.Length);
                var music = sources[2];
                Assert.IsTrue(music.loop);
                Assert.AreSame(clips[0], music.clip);
                Assert.AreEqual(0.5f, music.volume, 1e-5f);
                player.Stop(0);
                output.Music(0, player.Deck(0));
                Assert.IsNull(music.clip);
                Assert.Throws<ArgumentOutOfRangeException>(() => output.Music(2, default));
                output.Dispose();
                Assert.AreEqual(0, owner.GetComponents<AudioSource>().Length);
                output.Music(0, default);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
                foreach (var clip in clips) UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void Loop_GivesTheAppItsQueueAndCatalog_BeforeInitialize()
        {
            var app = new SoundApp();
            using var loop = new HostLoop(app, 1, sounds: Catalog);
            Assert.IsTrue(app.BoundBeforeInitialize);
            Assert.AreSame(loop.Audio, app.Audio);
            Assert.AreSame(Catalog, app.Sounds);

            var silent = new SoundApp();
            using var other = new HostLoop(silent, 1);
            Assert.AreSame(SoundCatalog.Empty, silent.Sounds);
        }

        [Test]
        public void Frame_PlaysWhatStepsAndRenderAskedFor_AndEmptiesTheQueue()
        {
            var shortSound = Catalog.Find("short");
            var longSound = Catalog.Find("long");
            var output = new Output();
            var app = new SoundApp
            {
                OnStep = audio => audio.Play(longSound, 0.5f, 2),
                OnRender = audio => audio.Play(shortSound),
            };
            using var loop = new HostLoop(app, 1, sounds: Catalog, audio: output, voices: 4);
            loop.Frame(2.0 / 60);
            Assert.AreEqual(2, output.Played.Count, "two steps asked for the same sound, which plays once");
            Assert.AreEqual((0, longSound.Value, 0.5f, 2f), output.Played[0]);
            Assert.AreEqual((1, shortSound.Value, 1f, 1f), output.Played[1]);
            Assert.AreEqual(0, loop.Audio.Count);
        }

        [Test]
        public void Voices_AreFreedByRealTime_AlsoWhilePaused()
        {
            var longSound = Catalog.Find("long");
            var output = new Output();
            var play = true;
            var app = new SoundApp { OnRender = audio => { if (play) audio.Play(longSound); } };
            using var loop = new HostLoop(app, 1, sounds: Catalog, audio: output, voices: 2);
            loop.TimeScale = 0;
            loop.Frame(0.1);
            loop.Frame(0.1);
            play = false;
            loop.Frame(2);
            play = true;
            loop.Frame(0.1);
            Assert.AreEqual(new[] { 0, 1, 0 }, new[] { output.Played[0].voice, output.Played[1].voice, output.Played[2].voice });
        }

        [Test]
        public void WithoutAnOutput_TheQueueIsStillEmptied()
        {
            var app = new SoundApp { OnRender = audio => audio.Play(Catalog.Find("long")) };
            using var loop = new HostLoop(app, 1, sounds: Catalog);
            loop.Frame(0.1);
            Assert.AreEqual(0, loop.Audio.Count);
        }

        [Test]
        public void Loop_RejectsAnImpossibleVoiceCount()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new HostLoop(new SoundApp(), 1, voices: 0));
        }

        private sealed class CountingOutput : IAudioOutput
        {
            public int Plays;
            public void Play(int voice, SoundId sound, float volume, float pitch) => Plays++;
        }

        [Test]
        public void FramesWithSounds_DoNotAllocate()
        {
            var longSound = Catalog.Find("long");
            var app = new SoundApp { OnStep = audio => audio.Play(longSound) };
            var output = new CountingOutput();
            using var loop = new HostLoop(app, 1, sounds: Catalog, audio: output, voices: 2);
            Action frame = () => loop.Frame(1.0 / 60);
            AllocAssert.Zero(frame);
            Assert.Greater(output.Plays, 50);
        }

        private static AudioClip Clip(string name, int samples) => AudioClip.Create(name, samples, 1, 8000, false);

        [Test]
        public void UnityOutput_DescribesItsClips_AndConfiguresOneSourcePerVoice()
        {
            var owner = new GameObject("Host");
            var clips = new[] { Clip("beep", 800), Clip("boom", 4000) };
            try
            {
                var output = new UnityAudioOutput(owner, clips, 3);
                Assert.AreEqual(2, output.Catalog.Count);
                Assert.AreEqual(0.1f, output.Catalog.Length(output.Catalog.Find("beep")), 1e-5f);
                var sources = owner.GetComponents<AudioSource>();
                Assert.AreEqual(3, sources.Length);
                foreach (var source in sources)
                {
                    Assert.IsFalse(source.playOnAwake);
                    Assert.IsFalse(source.loop);
                    Assert.AreEqual(0, source.spatialBlend, "2D sound");
                }

                output.Play(1, output.Catalog.Find("boom"), 0.25f, 1.5f);
                Assert.AreSame(clips[1], sources[1].clip);
                Assert.AreEqual(0.25f, sources[1].volume);
                Assert.AreEqual(1.5f, sources[1].pitch);
                output.Play(0, default, 1, 1);
                Assert.IsNull(sources[0].clip, "an unknown sound is ignored");
                Assert.Throws<ArgumentOutOfRangeException>(() => output.Play(3, output.Catalog.Find("beep"), 1, 1));

                output.Dispose();
                output.Dispose();
                Assert.IsEmpty(owner.GetComponents<AudioSource>());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
                foreach (var clip in clips) UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void UnityOutput_RejectsInvalidArguments_WithoutLeavingSources()
        {
            var owner = new GameObject("Host");
            var clip = Clip("beep", 100);
            try
            {
                Assert.Throws<ArgumentNullException>(() => new UnityAudioOutput(null, new[] { clip }, 1));
                Assert.Throws<ArgumentNullException>(() => new UnityAudioOutput(owner, null, 1));
                Assert.Throws<ArgumentOutOfRangeException>(() => new UnityAudioOutput(owner, new[] { clip }, 0));
                Assert.Throws<ArgumentException>(() => new UnityAudioOutput(owner, new[] { clip, null }, 1));
                Assert.Throws<ArgumentException>(() => new UnityAudioOutput(owner, new[] { clip, clip }, 1));
                Assert.IsEmpty(owner.GetComponents<AudioSource>());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }
    }
}

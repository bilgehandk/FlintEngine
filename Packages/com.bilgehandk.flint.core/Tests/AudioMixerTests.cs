using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    // Buses with volumes, mutes, low pass cut-offs and ducking, read from mixer.json.
    public sealed class AudioMixerTests
    {
        private const string File = @"{ ""format"": ""flint.mixer"", ""version"": 1,
          ""buses"": [
            { ""name"": ""master"", ""volume"": 0.5 },
            { ""name"": ""music"", ""volume"": 0.8, ""duck"": { ""by"": ""voice"", ""volume"": 0.25, ""attack"": 0.1, ""release"": 0.5 } },
            { ""name"": ""voice"", ""lowPass"": 8000 },
            { ""name"": ""effects"", ""muted"": true } ],
          ""sounds"": { ""hello"": ""voice"", ""bang"": ""effects"", ""unheard"": ""voice"" } }";

        private static SoundCatalog Sounds() => new SoundCatalog(new[] { "hello", "bang", "other" }, new[] { 1f, 1f, 1f });

        private static AudioMixer Mixer(string json = File)
        {
            var mixer = new AudioMixer();
            mixer.Configure(MixerAsset.Load(MixerJson.Compile(json)), Sounds());
            return mixer;
        }

        private static uint Active(AudioMixer mixer, string bus) => 1u << mixer.Find(bus).Index;

        [Test]
        public void WithoutAFile_ThereIsOnlyTheMaster()
        {
            var mixer = new AudioMixer();

            Assert.AreEqual(1, mixer.BusCount);
            Assert.AreEqual("master", mixer.NameOf(default));
            Assert.AreEqual(1, mixer.Gain(default));
            Assert.AreEqual(0, mixer.LowPass(default));
            Assert.AreEqual(default(BusId), mixer.BusOf(Sounds().Find("hello")));
            Assert.AreEqual(default(BusId), mixer.MusicBus);
            Assert.IsFalse(mixer.HasFilters);
        }

        [Test]
        public void EveryBus_PlaysThroughTheMaster()
        {
            var mixer = Mixer();

            Assert.AreEqual(4, mixer.BusCount);
            Assert.AreEqual(0.5f, mixer.Gain(default), 1e-6f);
            Assert.AreEqual(0.4f, mixer.Gain(mixer.Find("music")), 1e-6f);
            Assert.AreEqual(0.5f, mixer.Gain(mixer.Find("voice")), 1e-6f);
            Assert.AreEqual(0, mixer.Gain(mixer.Find("effects")), "muted");
            Assert.AreEqual(8000, mixer.LowPass(mixer.Find("voice")));
            Assert.AreEqual(0, mixer.LowPass(mixer.Find("music")));
            Assert.IsTrue(mixer.HasFilters);
        }

        [Test]
        public void Sounds_GoToTheirBus_MusicToTheBusOfThatName()
        {
            var mixer = Mixer();
            var sounds = Sounds();

            Assert.AreEqual("voice", mixer.NameOf(mixer.BusOf(sounds.Find("hello"))));
            Assert.AreEqual("effects", mixer.NameOf(mixer.BusOf(sounds.Find("bang"))));
            Assert.AreEqual("master", mixer.NameOf(mixer.BusOf(sounds.Find("other"))));
            Assert.AreEqual("master", mixer.NameOf(mixer.BusOf(default)));
            Assert.AreEqual("music", mixer.NameOf(mixer.MusicBus));
        }

        [Test]
        public void TheGame_MayTurnBusesWhileItRuns()
        {
            var mixer = Mixer();
            var voice = mixer.Find("voice");

            mixer.SetVolume(voice, 0.5f);
            mixer.SetLowPass(default, 500);
            Assert.AreEqual(0.25f, mixer.Gain(voice), 1e-6f);
            Assert.AreEqual(500, mixer.LowPass(voice), "the lower of the bus and the master");
            Assert.AreEqual(500, mixer.LowPass(mixer.Find("music")));
            mixer.SetMuted(voice, true);
            Assert.IsTrue(mixer.IsMuted(voice));
            Assert.AreEqual(0, mixer.Gain(voice));
            mixer.SetMuted(voice, false);
            mixer.SetVolume(voice, 7);
            Assert.AreEqual(1, mixer.Volume(voice));
            mixer.SetVolume(voice, -1);
            Assert.AreEqual(0, mixer.Volume(voice));
            mixer.SetVolume(voice, float.NaN);
            Assert.AreEqual(0, mixer.Volume(voice), "not a number changes nothing");
            mixer.SetLowPass(default, -3);
            Assert.AreEqual(8000, mixer.LowPass(voice));
            Assert.Throws<ArgumentException>(() => mixer.Find("choir"));
            Assert.IsFalse(mixer.TryFind(null, out _));
        }

        [Test]
        public void ABus_IsTurnedDownWhileAnotherPlays_AndComesBack()
        {
            var mixer = Mixer();
            var music = mixer.Find("music");

            mixer.Update(0.05f, Active(mixer, "voice"));
            Assert.AreEqual(0.4f * 0.625f, mixer.Gain(music), 1e-5f, "half way in half the attack time");
            mixer.Update(1, Active(mixer, "voice"));
            Assert.AreEqual(0.1f, mixer.Gain(music), 1e-5f);
            mixer.Update(0.25f, Active(mixer, "effects"));
            Assert.AreEqual(0.4f * 0.625f, mixer.Gain(music), 1e-5f);
            mixer.Update(1, 0);
            Assert.AreEqual(0.4f, mixer.Gain(music), 1e-5f);
            mixer.Update(float.NaN, Active(mixer, "voice"));
            mixer.Update(-1, Active(mixer, "voice"));
            Assert.AreEqual(0.4f, mixer.Gain(music), 1e-5f);
        }

        [Test]
        public void WithoutTimes_DuckingIsAtOnce()
        {
            var mixer = Mixer(@"{ ""format"": ""flint.mixer"", ""version"": 1, ""buses"": [
              { ""name"": ""a"", ""duck"": { ""by"": ""b"", ""volume"": 0.5 } }, { ""name"": ""b"" } ] }");

            mixer.Update(0.001f, Active(mixer, "b"));
            Assert.AreEqual(0.5f, mixer.Gain(mixer.Find("a")), 1e-6f);
            mixer.Update(0.001f, 0);
            Assert.AreEqual(1, mixer.Gain(mixer.Find("a")), 1e-6f);
            Assert.AreEqual("master", mixer.NameOf(default), "the master is there even when the file does not write it");
            Assert.AreEqual(3, mixer.BusCount);
        }

        [Test]
        public void AnotherFile_ReplacesTheBuses()
        {
            var mixer = Mixer();

            mixer.Configure(null, Sounds());

            Assert.AreEqual(1, mixer.BusCount);
            Assert.AreEqual(1, mixer.Gain(default));
        }

        [TestCase(@"""buses"": [ { ""name"": """" } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"" }, { ""name"": ""a"" } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"", ""volume"": 1.5 } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"", ""volume"": -1 } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"", ""muted"": 1 } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"", ""lowPass"": 5 } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"", ""lowPass"": 30000 } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"", ""duck"": { ""by"": ""a"", ""volume"": 0.5 } } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"", ""duck"": { ""by"": ""c"", ""volume"": 0.5 } } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"", ""duck"": { ""volume"": 0.5 } } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"" }, { ""name"": ""b"", ""duck"": { ""by"": ""a"", ""volume"": 2 } } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"" }, { ""name"": ""b"", ""duck"": { ""by"": ""a"", ""volume"": 0.5, ""attack"": -1 } } ]")]
        [TestCase(@"""buses"": [ { ""name"": ""a"" }, { ""name"": ""master"", ""duck"": { ""by"": ""a"", ""volume"": 0.5 } } ]")]
        [TestCase(@"""buses"": [], ""sounds"": { ""x"": ""nowhere"" }")]
        [TestCase(@"""buses"": [], ""extra"": 1")]
        public void ABrokenFile_IsRefused(string body) =>
            Assert.Throws<FlintAssetException>(() => MixerJson.Compile(@"{ ""format"": ""flint.mixer"", ""version"": 1, " + body + " }"));

        [Test]
        public void MoreThanThirtyTwoBuses_AreRefused()
        {
            var buses = new System.Text.StringBuilder();
            for (var i = 0; i < 32; i++) buses.Append(i == 0 ? "" : ",").Append(@"{ ""name"": ""b" + i + @""" }");

            Assert.Throws<FlintAssetException>(() =>
                MixerJson.Compile(@"{ ""format"": ""flint.mixer"", ""version"": 1, ""buses"": [" + buses + "] }"));
        }

        [Test]
        public void ADamagedBinary_IsRefused()
        {
            var bytes = MixerJson.Compile(File);
            for (var length = 0; length < bytes.Length; length += 3)
            {
                var cut = new byte[length];
                Array.Copy(bytes, cut, length);
                Assert.Throws<FlintAssetException>(() => MixerAsset.Load(cut), $"cut at {length}");
            }
        }

        [Test]
        public void Updating_AllocatesNothing()
        {
            var mixer = Mixer();
            var sound = Sounds().Find("hello");
            var voice = Active(mixer, "voice");

            AllocAssert.Zero(() =>
            {
                mixer.Update(0.016f, voice);
                mixer.Gain(mixer.BusOf(sound));
                mixer.LowPass(mixer.MusicBus);
            });
        }
    }
}

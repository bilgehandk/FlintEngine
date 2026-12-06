using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    // The mixer and the input map being edited, without any window.
    public sealed class AudioInputDocumentTests
    {
        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.GetFullPath(Path.Combine("Temp", "FlintAudioInput", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        private string At(string file) => Path.Combine(folder, file);

        [Test]
        public void ANewMixer_HasTheMaster_AndWhatIsSavedCompiles()
        {
            var mixer = MixerDocument.Load(folder);
            Assert.AreEqual("master", mixer.Buses.Single().Name);
            mixer.Add("music");
            mixer.Add("voice");
            var music = mixer.Buses[1];
            music.Volume = 0.5f;
            music.DuckBy = "voice";
            music.DuckVolume = 0.25f;
            music.Attack = 0.1f;
            music.Release = 0.75f;
            mixer.Set(1, music);
            var master = mixer.Buses[0];
            master.Muted = true;
            master.LowPass = 900;
            mixer.Set(0, master);
            mixer.Assign("hello", "voice");

            mixer.Save(At("mixer.json"));

            Assert.IsFalse(mixer.IsDirty);
            var compiled = new AudioMixer();
            compiled.Configure(MixerJson.Parse(File.ReadAllText(At("mixer.json"))), new SoundCatalog(new[] { "hello" }, new[] { 1f }));
            Assert.AreEqual(3, compiled.BusCount);
            Assert.IsTrue(compiled.IsMuted(default));
            Assert.AreEqual(0.5f, compiled.Volume(compiled.Find("music")));
            var again = MixerDocument.Load(folder);
            Assert.AreEqual(mixer.ToJson(), again.ToJson(), "everything survives a round trip");
            Assert.AreEqual(0.75f, again.Buses[1].Release);
            Assert.AreEqual(900, again.Buses[0].LowPass);
        }

        [Test]
        public void RenamingABus_KeepsWhatRefersToIt_AndRemovingItLetsGo()
        {
            var mixer = MixerDocument.Load(folder);
            mixer.Add("music");
            mixer.Add("voice");
            var music = mixer.Buses[1];
            music.DuckBy = "voice";
            mixer.Set(1, music);
            mixer.Assign("hello", "voice");

            var voice = mixer.Buses[2];
            voice.Name = "speech";
            mixer.Set(2, voice);

            Assert.AreEqual("speech", mixer.Buses[1].DuckBy);
            Assert.AreEqual("speech", mixer.Sounds.Single().Value);
            mixer.Remove(2);
            Assert.AreEqual("", mixer.Buses[1].DuckBy);
            Assert.AreEqual(0, mixer.Sounds.Count);
            mixer.Undo();
            Assert.AreEqual("speech", mixer.Sounds.Single().Value);
            mixer.Redo();
            Assert.AreEqual(2, mixer.Buses.Count);
        }

        [Test]
        public void AMixer_RefusesWhatCannotBePlayed()
        {
            var mixer = MixerDocument.Load(folder);
            mixer.Add("music");
            var before = mixer.ToJson();

            Assert.Throws<FlintAssetException>(() => mixer.Add("music"));
            Assert.Throws<FlintAssetException>(() => mixer.Add("master"));
            Assert.Throws<FlintAssetException>(() => mixer.Add(""));
            Assert.Throws<FlintAssetException>(() => mixer.Remove(0));
            var master = mixer.Buses[0];
            master.Name = "main";
            Assert.Throws<FlintAssetException>(() => mixer.Set(0, master));
            var music = mixer.Buses[1];
            music.Volume = 2;
            Assert.Throws<FlintAssetException>(() => mixer.Set(1, music));
            Assert.Throws<FlintAssetException>(() => mixer.Assign("a", "nowhere"));
            Assert.Throws<FlintAssetException>(() => mixer.Assign("", "music"));

            Assert.AreEqual(before, mixer.ToJson());
        }

        [Test]
        public void Sounds_AreAssignedMovedAndTakenOut()
        {
            var mixer = MixerDocument.Load(folder);
            mixer.Add("effects");
            mixer.Assign("b", "effects");
            mixer.Assign("a", "effects");
            mixer.Assign("b", "master");
            CollectionAssert.AreEqual(new[] { "b", "a" }, mixer.Sounds.Select(s => s.Key));
            Assert.AreEqual("master", mixer.Sounds[0].Value);
            mixer.Unassign("b");
            Assert.AreEqual("a", mixer.Sounds.Single().Key);
        }

        [Test]
        public void UnsavedMixerWork_IsRestored()
        {
            var mixer = MixerDocument.Load(folder);
            var saved = mixer.ToJson();
            mixer.Add("music");

            var restored = MixerDocument.Restore(folder, mixer.ToJson(), saved);

            Assert.IsTrue(restored.IsDirty);
            Assert.AreEqual(2, restored.Buses.Count);
        }

        [Test]
        public void AnInputMap_IsBuiltUp_AndWhatIsSavedCompiles()
        {
            var map = InputDocument.Load(folder);
            Assert.AreEqual(0, map.Actions.Count);
            map.Add("jump");
            map.Add("Primary");
            map.AddKey(0, "Space");
            map.AddKey(0, "JoystickButton0");
            map.AddKey(0, "Space");
            map.Rename(0, "leap");
            map.Rename(0, "leap");
            map.RemoveKey(0, 1);

            map.Save(At("input.json"));

            var compiled = InputJson.Parse(File.ReadAllText(At("input.json")));
            Assert.AreEqual("leap", compiled[0].Name);
            CollectionAssert.AreEqual(new[] { "Space" }, compiled[0].Keys);
            Assert.AreEqual(2, InputDocument.Load(folder).Actions.Count);
            map.Remove(0);
            Assert.AreEqual("Primary", map.Actions.Single().Name);
            map.Undo();
            Assert.AreEqual(2, map.Actions.Count);
            map.Redo();
            Assert.IsTrue(map.IsDirty);
        }

        [Test]
        public void AnInputMap_RefusesTakenAndEmptyNames_AndRestoresUnsavedWork()
        {
            var map = InputDocument.Load(folder);
            var saved = map.ToJson();
            map.Add("jump");

            Assert.Throws<FlintAssetException>(() => map.Add("jump"));
            Assert.Throws<FlintAssetException>(() => map.Add(""));
            Assert.Throws<FlintAssetException>(() => map.AddKey(0, ""));

            var restored = InputDocument.Restore(folder, map.ToJson(), saved);
            Assert.IsTrue(restored.IsDirty);
            Assert.AreEqual("jump", restored.Actions.Single().Name);
        }
    }
}

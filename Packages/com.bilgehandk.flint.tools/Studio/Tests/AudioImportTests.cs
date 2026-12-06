using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    // Adding a sound or music from a file, and the dialog that asks for the file.
    public sealed class AudioImportTests
    {
        private string root;
        private string source;
        private string song;

        [SetUp]
        public void SetUp()
        {
            root = Path.GetFullPath(Path.Combine("Temp", "FlintAudioImport", Guid.NewGuid().ToString("N")));
            source = Path.Combine(root, "Source");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(Path.Combine(root, "Downloads"));
            song = Path.Combine(root, "Downloads", "Night Drive.wav");
            File.WriteAllBytes(song, new byte[] { 1, 2, 3 });
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        [Test]
        public void ASound_IsCopiedNextToTheGamesAudio_AndPlaysThroughTheMaster()
        {
            var name = AudioImport.Import(source, song, false);

            Assert.AreEqual("Night Drive", name);
            Assert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(root, "Audio", "Night Drive.wav")));
            var mixer = MixerDocument.Load(source);
            Assert.AreEqual(new[] { "master" }, mixer.Buses.Select(b => b.Name));
            Assert.AreEqual("master", mixer.Sounds.Single(s => s.Key == "Night Drive").Value);
        }

        [Test]
        public void Music_GetsTheMusicBus_OnceHoweverOftenItIsAdded()
        {
            AudioImport.Import(source, song, true);
            AudioImport.Import(source, song, true);

            var mixer = MixerDocument.Load(source);
            Assert.AreEqual(1, mixer.Buses.Count(b => b.Name == "music"));
            Assert.AreEqual("music", mixer.Sounds.Single().Value);
            // The saved file is one the game can read.
            Assert.DoesNotThrow(() => MixerJson.Parse(File.ReadAllText(Path.Combine(source, "mixer.json"))));
        }

        [Test]
        public void ANewFileWithTheSameName_ReplacesTheOldOne()
        {
            AudioImport.Import(source, song, false);
            File.WriteAllBytes(song, new byte[] { 9 });
            AudioImport.Import(source, song, false);

            Assert.AreEqual(new byte[] { 9 }, File.ReadAllBytes(Path.Combine(root, "Audio", "Night Drive.wav")));
        }

        [Test]
        public void WhatIsNotASound_OrNotThere_IsRefusedWithAReason()
        {
            var text = Path.Combine(root, "notes.txt");
            File.WriteAllText(text, "x");

            Assert.That(Assert.Throws<FlintAssetException>(() => AudioImport.Import(source, text, false)).Message, Does.Contain("not a sound"));
            Assert.That(Assert.Throws<FlintAssetException>(() => AudioImport.Import(source, Path.Combine(root, "gone.wav"), false)).Message, Does.Contain("does not exist"));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, "Audio")));
        }

        [TestCase("a.wav", true)]
        [TestCase("a.OGG", true)]
        [TestCase("a.mp3", true)]
        [TestCase("a.aiff", true)]
        [TestCase("a.png", false)]
        public void TheEndingsOfSounds_AreKnown(string file, bool audio) => Assert.AreEqual(audio, AudioImport.IsAudio(file));

        [Test]
        public void TheChooser_ListsEveryEndingItIsGiven()
        {
            File.WriteAllText(Path.Combine(root, "Downloads", "b.ogg"), "x");
            File.WriteAllText(Path.Combine(root, "Downloads", "c.png"), "x");

            var files = FileChooser.Files(Path.Combine(root, "Downloads"), AudioImport.Endings).Select(Path.GetFileName);

            Assert.AreEqual(new[] { "b.ogg", "Night Drive.wav" }, files);
        }

        [Test]
        public void FindersDialog_AsksForTheEndingsAndCancelGivesNothing()
        {
            var script = NativeFilePicker.Script("Add a \"sound\"", ".wav,.ogg");

            Assert.AreEqual("POSIX path of (choose file with prompt \"Add a \\\"sound\\\"\" of type {\"wav\", \"ogg\"})", script);
            Assert.AreEqual("/Users/a/b.wav", NativeFilePicker.Parse(0, "/Users/a/b.wav\n"));
            Assert.IsNull(NativeFilePicker.Parse(1, "execution error: User canceled. (-128)"));
            Assert.IsNull(NativeFilePicker.Parse(0, "\n"));
        }
    }
}

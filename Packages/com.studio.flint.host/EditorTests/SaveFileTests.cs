using System;
using System.IO;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    public sealed class SaveFileTests
    {
        private string folder;

        [SetUp]
        public void SetUp() => folder = Path.Combine(Path.GetTempPath(), "flint-saves-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private ISaveStore Store(bool onDisk) => onDisk ? new PlayerPrefsSaveStore(folder) : (ISaveStore)new MemorySaveStore();

        private static SaveData Coins(int coins)
        {
            var data = new SaveData();
            data.SetInt("coins", coins);
            return data;
        }

        [Test]
        public void SavedData_IsThereForTheNextReader([Values] bool onDisk)
        {
            var store = Store(onDisk);
            Assert.AreEqual(0, store.LoadData("slot").Count, "nothing saved yet");

            store.StoreData("slot", Coins(5));
            store.StoreData("slot", Coins(6));

            Assert.AreEqual(6, store.LoadData("slot").GetInt("coins"));
            if (onDisk) Assert.AreEqual(6, new PlayerPrefsSaveStore(folder).LoadData("slot").GetInt("coins"));
        }

        [Test]
        public void ADamagedSave_GivesTheOneBefore_AndIsPutRight([Values] bool onDisk)
        {
            var store = Store(onDisk);
            var files = (ISaveFiles)store;
            store.StoreData("slot", Coins(5));
            store.StoreData("slot", Coins(6));
            var bytes = files.ReadFile("slot");
            bytes[bytes.Length - 1] ^= 1;
            files.WriteFile("slot", bytes);
            // The write above made the good second save the backup.

            Assert.AreEqual(6, store.LoadData("slot").GetInt("coins"));
            Assert.AreEqual(6, SaveData.Load(files.ReadFile("slot")).GetInt("coins"), "the file is good again");
        }

        [Test]
        public void WithNothingReadable_TheGameStartsFresh([Values] bool onDisk)
        {
            var store = Store(onDisk);
            ((ISaveFiles)store).WriteFile("slot", new byte[] { 1 });
            ((ISaveFiles)store).WriteFile("slot", new byte[] { 2 });

            Assert.AreEqual(0, store.LoadData("slot").Count);
        }

        [Test]
        public void NamesThatLeaveTheFolder_AreRefused([Values] bool onDisk)
        {
            var files = (ISaveFiles)Store(onDisk);
            foreach (var name in new[] { "", "..", "a/b", "a\\b", "c:d" })
            {
                Assert.Throws<ArgumentException>(() => files.ReadFile(name), name);
                Assert.Throws<ArgumentException>(() => files.WriteFile(name, new byte[1]), name);
            }

            Assert.Throws<ArgumentNullException>(() => files.WriteFile("slot", null));
        }

        private sealed class IntsOnly : ISaveStore
        {
            public int Read(string key, int fallback = 0) => fallback;
            public void Write(string key, int value) { }
        }

        [Test]
        public void AStoreWithoutFiles_SaysSo() =>
            Assert.Throws<InvalidOperationException>(() => new IntsOnly().LoadData("slot"));

        // Buys one thing per press and saves how many it has.
        private sealed class Shopper : IFlintApp
        {
            private readonly ISaveStore save;
            public int Seen;

            public Shopper(ISaveStore save) => this.save = save;
            public void Initialize(World world) { }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                var data = save.LoadData("slot");
                Seen = data.GetInt("coins");
                data.SetInt("coins", Seen + 1);
                save.StoreData("slot", data);
            }

            public void Render(World world, RenderFrame frame) { }
        }

        [Test]
        public void GoingBack_PutsSaveFilesBack()
        {
            var store = new MemorySaveStore();
            store.StoreData("slot", Coins(100));
            using var rewind = new FlintRewind(save => new Shopper(save), store, new RewindSettings { Capacity = 100 });
            for (var i = 0; i < 20; i++) rewind.Frame(1.0 / 60);

            rewind.Seek(5);

            Assert.AreEqual(105, store.LoadData("slot").GetInt("coins"));
            rewind.Frame(1.0 / 60);
            Assert.AreEqual(105, ((Shopper)rewind.App).Seen);
        }
    }
}

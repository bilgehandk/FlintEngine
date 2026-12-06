using NUnit.Framework;
using UnityEngine;

namespace Flint.Host.Tests
{
    public sealed class SaveStoreTests
    {
        // Not a key any game uses; removed again after each test.
        private const string Key = "flint.tests.save-store";

        [TearDown]
        public void TearDown() => PlayerPrefs.DeleteKey(Key);

        [Test]
        public void Memory_ReturnsTheFallbackUntilSomethingIsWritten()
        {
            ISaveStore store = new MemorySaveStore();
            Assert.AreEqual(7, store.Read(Key, 7));
            Assert.AreEqual(0, store.Read(Key));
            store.Write(Key, 12);
            store.Write(Key, 13);
            Assert.AreEqual(13, store.Read(Key, 7));
        }

        [Test]
        public void PlayerPrefs_KeepsValuesForTheNextStore()
        {
            PlayerPrefs.DeleteKey(Key);
            Assert.AreEqual(5, new PlayerPrefsSaveStore().Read(Key, 5));
            new PlayerPrefsSaveStore().Write(Key, -3);
            Assert.AreEqual(-3, new PlayerPrefsSaveStore().Read(Key, 5));
            Assert.AreEqual(-3, PlayerPrefs.GetInt(Key));
        }

        [Test]
        public void BothStores_RejectAMissingKey()
        {
            foreach (var store in new ISaveStore[] { new MemorySaveStore(), new PlayerPrefsSaveStore() })
            {
                Assert.Throws<System.ArgumentException>(() => store.Read(""));
                Assert.Throws<System.ArgumentException>(() => store.Write(null, 1));
            }
        }
    }
}

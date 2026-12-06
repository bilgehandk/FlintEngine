using System;
using System.IO;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    public sealed class FileAssetTests
    {
        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "flint-files-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(folder, "sub"));
            File.WriteAllBytes(Path.Combine(folder, "sub", "a.bytes"), new byte[] { 1, 2, 3 });
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        [Test]
        public void AFileIsThereAtOnce()
        {
            using var request = new FileAssetProvider(folder).Load("sub/a.bytes");

            Assert.IsTrue(request.Succeeded);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, request.GetBytes());
        }

        [Test]
        public void AMissingFileIsAnError_AndAPathOutOfTheFolderIsRefused()
        {
            var provider = new FileAssetProvider(folder);
            using var request = provider.Load("sub/b.bytes");

            Assert.IsTrue(request.IsDone);
            StringAssert.Contains("sub/b.bytes", request.Error);
            Assert.Throws<InvalidOperationException>(() => request.GetBytes());
            Assert.Throws<ArgumentException>(() => provider.Load("../a.bytes"));
        }
    }
}

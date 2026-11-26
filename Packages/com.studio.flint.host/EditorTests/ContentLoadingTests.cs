using System;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    public sealed class ContentLoadingTests
    {
        [Test]
        public void MemoryProvider_Load_ReturnsACopyOfTheFile()
        {
            var source = new byte[] { 1, 2, 3 };
            var provider = new MemoryAssetProvider().Add("a.bytes", source);
            source[0] = 9;
            using var request = provider.Load("a.bytes");
            Assert.IsTrue(request.IsDone);
            Assert.IsTrue(request.Succeeded);
            Assert.IsNull(request.Error);
            var first = request.GetBytes();
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, first);
            first[1] = 9;
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, provider.Load("a.bytes").GetBytes());
        }

        [Test]
        public void MemoryProvider_MissingFile_FailsWithItsName()
        {
            using var request = new MemoryAssetProvider().Load("nothing.bytes");
            Assert.IsTrue(request.IsDone);
            Assert.IsFalse(request.Succeeded);
            StringAssert.Contains("nothing.bytes", request.Error);
            Assert.Throws<InvalidOperationException>(() => request.GetBytes());
        }

        [Test]
        public void MemoryProvider_Hold_KeepsRequestsPending()
        {
            var provider = new MemoryAssetProvider { Hold = true }.Add("a", new byte[1]);
            using var request = provider.Load("a");
            using var missing = provider.Load("b");
            Assert.IsFalse(request.IsDone);
            Assert.IsFalse(request.Succeeded);
            Assert.IsNull(missing.Error, "no verdict while pending");
            Assert.Throws<InvalidOperationException>(() => request.GetBytes());
            provider.Hold = false;
            Assert.IsTrue(request.Succeeded);
            Assert.IsNotNull(missing.Error);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("/etc/passwd")]
        [TestCase("../secret")]
        [TestCase("a/../../b")]
        [TestCase("a\\b")]
        [TestCase("C:/x")]
        [TestCase("http://example.com/x")]
        [TestCase("a//b")]
        [TestCase("./a")]
        public void StreamingProvider_RejectsPathsThatLeaveItsFolder(string path)
        {
            Assert.Throws<ArgumentException>(() => StreamingAssetProvider.CheckPath(path));
            Assert.Throws<ArgumentException>(() => new StreamingAssetProvider().Load(path));
        }

        [TestCase("a.bytes")]
        [TestCase("levels/one two.scene.bytes")]
        [TestCase("..hidden")]
        public void StreamingProvider_AcceptsRelativePaths(string path)
        {
            Assert.AreEqual(path, StreamingAssetProvider.CheckPath(path));
        }
    }
}

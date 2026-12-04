using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Flint.Tools.Tests
{
    public sealed class PackagePathsTests
    {
        private string folder;

        [SetUp]
        public void SetUp() => folder = Path.Combine(Path.GetTempPath(), "flint-packages-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private void Write(string relative, string text)
        {
            var path = Path.Combine(folder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        [Test]
        public void TheAssembliesOfAGame_AreNotUnitysFlintsOrTests()
        {
            foreach (var name in new[] { "Assembly-CSharp", "Game", "Game.Tests", "Unity.Burst", "UnityEngine.UI", "Flint.Core" })
                Write($"Library/ScriptAssemblies/{name}.dll", "not really");

            var found = ProjectAssemblies.Find(folder).Select(Path.GetFileNameWithoutExtension);

            CollectionAssert.AreEqual(new[] { "Assembly-CSharp", "Game" }, found);
            Assert.AreEqual(2, ProjectAssemblies.Load(folder).Count, "files that are no assemblies are reported");
        }

        [Test]
        public void ContentSchemas_AreFoundInTheAssembliesGiven()
        {
            Assert.IsEmpty(ContentSchemas.ProvidersIn(new[] { typeof(PackagePathsTests).Assembly }), "tests are no part of a game");
            Assert.IsEmpty(ContentSchemas.ProvidersIn(new System.Reflection.Assembly[0]));
        }

        [Test]
        public void APackageFile_IsFoundInTheProjectOrInUnitysCopy()
        {
            Write("Packages/com.x.a/Fonts/in.ttf", "1");
            Write("Library/PackageCache/com.x.b@abc123/Fonts/fetched.ttf", "2");

            Assert.AreEqual("1", File.ReadAllText(PackagePaths.Find(folder, "Packages/com.x.a/Fonts/in.ttf")));
            Assert.AreEqual("2", File.ReadAllText(PackagePaths.Find(folder, "Packages/com.x.b/Fonts/fetched.ttf")));
            Assert.IsFalse(File.Exists(PackagePaths.Find(folder, "Packages/com.x.c/Fonts/none.ttf")));
        }
    }
}

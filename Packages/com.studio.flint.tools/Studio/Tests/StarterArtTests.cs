using System;
using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Tools;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    public sealed class StarterArtTests
    {
        private string root, source;

        [SetUp]
        public void SetUp()
        {
            root = Path.GetFullPath(Path.Combine("Temp", "FlintStarter", Guid.NewGuid().ToString("N")));
            source = Path.Combine(root, "Source");
            Directory.CreateDirectory(source);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        [Test]
        public void Ensure_CreatesEveryStarterSprite_OneUnitLarge()
        {
            Assert.IsTrue(StarterArt.Ensure(source));
            Assert.IsFalse(StarterArt.Ensure(source), "nothing left to add");
            var output = Path.Combine(root, "out");
            ContentCompiler.CompileAtlases(source, output, output);
            var atlas = SpriteAtlas.Load(File.ReadAllBytes(Path.Combine(output, "starter.atlas.bytes")));
            CollectionAssert.AreEquivalent(SceneTemplates.StarterSprites, atlas.Sprites.Select(s => s.Name).ToArray());
            Assert.IsTrue(atlas.Sprites.All(s => s.Info.Size.x == 1 && s.Info.Size.y >= 1));
        }

        [Test]
        public void Ensure_KeepsWhatTheProjectAlreadyHas()
        {
            var mine = Path.Combine(source, "mine.atlas", "starter-player.png");
            Directory.CreateDirectory(Path.GetDirectoryName(mine));
            File.WriteAllBytes(mine, new byte[] { 1 });
            StarterArt.Ensure(source);
            Assert.AreEqual(1, new FileInfo(mine).Length);
            Assert.IsFalse(File.Exists(Path.Combine(source, "starter.atlas", "starter-player.png")), "no second sprite of that name");
            var wall = Path.Combine(source, "starter.atlas", "starter-wall.png");
            File.WriteAllBytes(wall, new byte[] { 2 });
            StarterArt.Ensure(source);
            Assert.AreEqual(1, new FileInfo(wall).Length, "an edited picture is not replaced");
        }
    }
}

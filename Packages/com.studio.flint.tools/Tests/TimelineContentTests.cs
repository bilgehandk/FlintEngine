using System.IO;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Tools.Tests
{
    public sealed class TimelineContentTests
    {
        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "flint-timeline-" + Path.GetRandomFileName());
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        [Test]
        public void CompileFolder_CompilesPrefabs_AsScenesOfTheirOwn()
        {
            File.WriteAllText(Path.Combine(folder, "coin.prefab.json"),
                "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [ { \"name\": \"coin\" } ] }");

            ContentCompiler.CompileFolder(folder, Path.Combine(folder, "textures"), Path.Combine(folder, "bytes"));

            Assert.AreEqual(1, SceneAsset.Load(File.ReadAllBytes(Path.Combine(folder, "bytes", "coin.prefab.bytes"))).EntityCount);
        }

        [Test]
        public void CompileFolder_CompilesTimelines_ThatBelongToTheSceneOfTheirName()
        {
            File.WriteAllText(Path.Combine(folder, "arena.timeline.json"),
                "{ \"format\": \"flint.timeline\", \"version\": 1, \"clips\": [ { \"entity\": \"a\", \"name\": \"b\", \"length\": 1, \"tracks\": [] } ] }");

            ContentCompiler.CompileFolder(folder, Path.Combine(folder, "textures"), Path.Combine(folder, "bytes"));

            var asset = TimelineAsset.Load(File.ReadAllBytes(Path.Combine(folder, "bytes", "arena.timeline.bytes")));
            Assert.AreEqual("b", asset.Clips[0].Name);
            Assert.AreEqual("arena.timeline.bytes", ContentCompiler.SceneSidecar(folder, "arena", "timeline"));
            Assert.IsNull(ContentCompiler.SceneSidecar(folder, "arena", "tilemap"));
        }
    }
}

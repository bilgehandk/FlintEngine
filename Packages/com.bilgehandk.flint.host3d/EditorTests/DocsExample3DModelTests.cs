using System.IO;
using Flint.Core;
using Flint.Core3D;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Host3D.EditorTests
{
    // The model example of the 3D documentation page.
    public sealed class DocsExample3DModelTests
    {
        private static void Load(MeshStage stage, World world, ComponentSchema schema, string folder)
        {
            // snippet:model-load
            // The content compiler made these from gem.glb and board.scene.json.
            var gem = MeshAsset.Load(File.ReadAllBytes(Path.Combine(folder, "gem.mesh.bytes")));
            stage.AddMesh("gem", gem);
            var material = Path.Combine(folder, "gem.material.bytes");       // only textured models have one
            if (File.Exists(material)) stage.AddMaterial("gem", MaterialAsset.Load(File.ReadAllBytes(material)));

            schema.RegisterStores(world, 256);
            var scene = SceneAsset.Load(File.ReadAllBytes(Path.Combine(folder, "board.scene.bytes")));
            using var template = scene.Bind(world, schema, names: stage.Names);
            template.Instantiate();
            // endsnippet
        }

        [Test]
        public void AModelAndAScene_AreLoadedByName()
        {
            var folder = Path.Combine(Path.GetTempPath(), "flint-model-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var schema = ComponentSchema.CreateStandard().Add3D();
                File.WriteAllBytes(Path.Combine(folder, "gem.mesh.bytes"), GlbReader.Read(GlbBuilder.Triangle().ToBytes()).Mesh.ToBytes());
                File.WriteAllBytes(Path.Combine(folder, "board.scene.bytes"), SceneJson.Compile(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
                  { ""components"": { ""flint3d.position"": {}, ""flint3d.mesh"": { ""Mesh"": ""gem"" } } } ] }", schema));
                using var stage = new MeshStage();
                using var world = new World(256);

                Load(stage, world, schema, folder);
                stage.Prepare(world, 1, 1);

                Assert.AreEqual(1, stage.Queue.InstanceCount);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}

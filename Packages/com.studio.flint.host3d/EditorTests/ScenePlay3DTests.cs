using System.IO;
using Flint.Core;
using Flint.Core3D;
using Flint.Host;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host3D.EditorTests
{
    // A scene with meshes, played without game code, as Studio's Play button and its builds do.
    public sealed class ScenePlay3DTests
    {
        private const string Scene = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
          { ""name"": ""gem"", ""components"": { ""flint3d.position"": { ""Value"": [4, 0, 2] }, ""flint3d.mesh"": { ""Mesh"": ""gem"" } } } ] }";

        private static MemoryAssetProvider Content()
        {
            var atlas = new SpriteAtlas(4, 4, new[] { new NamedSprite("a", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f }) });
            var model = GlbReader.Read(GlbBuilder.Triangle().ToBytes());
            return new MemoryAssetProvider().Add("one.atlas.bytes", atlas.ToBytes())
                .Add("level.scene.bytes", SceneJson.Compile(Scene, ComponentSchema.CreateStandard().Add3D()))
                .Add("gem.mesh.bytes", model.Mesh.ToBytes());
        }

        private static ScenePlayApp App(IAssetProvider content, ComponentSchema schema, ScenePlay3D meshes) =>
            new ScenePlayApp(content, schema, "level.scene.bytes", new[] { "one.atlas.bytes" }, extension: meshes);

        [TestCase(false)]
        [TestCase(true)]
        public void TheMeshesOfAScene_AreShownInTheMiddle(bool schemaKnows3D)
        {
            var meshes = new ScenePlay3D(new[] { "gem.mesh.bytes" });
            var schema = ComponentSchema.CreateStandard();
            if (schemaKnows3D) schema.Add3D();
            using var app = App(Content(), schema, meshes);
            using var loop = new HostLoop(app, 64, spriteCapacity: 64) { Screen = ScreenInfo.FromPixels(800, 600) };

            for (var i = 0; i < 3; i++) loop.Frame(1.0 / 60);

            Assert.IsTrue(app.Ready);
            Assert.AreSame(meshes.Stage, app.Underlay);
            Assert.AreEqual(1, meshes.Stage.Queue.InstanceCount);
            var gem = app.Entity("gem");
            Assert.IsTrue(meshes.Stage.TryExtent(loop.World, out var min, out var max));
            var middle = meshes.Stage.View.WorldToScreen((min + max) * 0.5f, 800f / 600).xy;
            Assert.Less(math.distance(0.5f, middle), 1e-3f);
            Assert.IsTrue(loop.World.IsAlive(gem));
        }

        [Test]
        public void AMeshThatWasNotCompiled_IsNamed()
        {
            var content = Content();
            using var app = App(content, ComponentSchema.CreateStandard(), new ScenePlay3D(new string[0]));
            using var loop = new HostLoop(app, 64, spriteCapacity: 64);

            var error = Assert.Throws<FlintAssetException>(() => { for (var i = 0; i < 3; i++) loop.Frame(1.0 / 60); });

            StringAssert.Contains("mesh 'gem'", error.Message);
        }

        [Test]
        public void AFileThatIsNotThere_IsAnError()
        {
            using var app = App(Content(), ComponentSchema.CreateStandard(), new ScenePlay3D(new[] { "gem.mesh.bytes", "no.mesh.bytes" }));
            using var loop = new HostLoop(app, 64, spriteCapacity: 64);

            var error = Assert.Throws<System.InvalidOperationException>(() => { for (var i = 0; i < 3; i++) loop.Frame(1.0 / 60); });

            StringAssert.Contains("no.mesh.bytes", error.Message);
        }

        [Test]
        public void TheAssetOfABuiltScene_BringsItsMeshes()
        {
            var meshes = ScriptableObject.CreateInstance<ScenePlay3DAsset>();
            var asset = ScriptableObject.CreateInstance<ScenePlayAsset>();
            try
            {
                meshes.Set(new[] { "gem.mesh.bytes" }, new string[0]);
                asset.Set("level.scene.bytes", new[] { "one.atlas.bytes" }, extension: meshes);
                var app = (ScenePlayApp)asset.CreateApp(Content(), new MemorySaveStore());
                using (app)
                using (var loop = new HostLoop(app, 64, spriteCapacity: 64))
                {
                    for (var i = 0; i < 3; i++) loop.Frame(1.0 / 60);

                    Assert.IsTrue(app.Ready);
                    Assert.IsNotNull(app.Underlay);
                }

                CollectionAssert.AreEqual(new[] { "gem.mesh.bytes" }, meshes.MeshFiles);
                CollectionAssert.IsEmpty(meshes.MaterialFiles);
            }
            finally
            {
                Object.DestroyImmediate(asset);
                Object.DestroyImmediate(meshes);
            }
        }

        [Test]
        public void ASceneWithoutMeshes_StaysFlat_ThoughTheProjectHasModels()
        {
            var content = Content().Add("flat.scene.bytes", SceneJson.Compile(
                @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [] }", ComponentSchema.CreateStandard()));
            using var app = new ScenePlayApp(content, ComponentSchema.CreateStandard(), "flat.scene.bytes", new[] { "one.atlas.bytes" },
                extension: new ScenePlay3D(new[] { "gem.mesh.bytes" }));
            using var loop = new HostLoop(app, 64, spriteCapacity: 64);

            for (var i = 0; i < 3; i++) loop.Frame(1.0 / 60);

            Assert.IsTrue(app.Ready);
            Assert.IsNull(app.Underlay, "the sprite camera keeps clearing the screen itself");
        }

        [Test]
        public void APlainScene_HasNothingUnderIt()
        {
            using var app = new ScenePlayApp(Content(), ComponentSchema.CreateStandard(), "level.scene.bytes", new string[0]);

            Assert.IsNull(app.Underlay);
        }
    }
}

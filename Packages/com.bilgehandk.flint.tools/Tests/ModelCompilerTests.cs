using System;
using System.IO;
using Flint.Core;
using Flint.Core3D;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Tools.Tests
{
    // Model files of a source folder become meshes and materials.
    public sealed class ModelCompilerTests
    {
        private static readonly byte[] Png = { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 1 };

        private string root, source, textures, binaries;

        [SetUp]
        public void SetUp()
        {
            root = Path.GetFullPath(Path.Combine("Temp", "FlintContent", Guid.NewGuid().ToString("N")));
            source = Path.Combine(root, "source");
            textures = Path.Combine(root, "textures");
            binaries = Path.Combine(root, "binaries");
            Directory.CreateDirectory(source);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        private void Compile() => ContentCompiler.CompileFolder(source, textures, binaries);

        private void Write(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(source, name), bytes);

        private string Out(string name) => Path.Combine(binaries, name);

        private static byte[] Textured()
        {
            var glb = new GlbBuilder();
            var positions = glb.Floats("VEC3", 0, 0, 0, 1, 0, 0, 0, 1, 0);
            var uvs = glb.Floats("VEC2", 0, 0, 1, 0, 0, 1);
            var view = glb.View(Png);
            glb.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {positions}, ""TEXCOORD_0"": {uvs} }}, ""material"": 0 }} ] }}";
            glb.Materials = @"{ ""pbrMetallicRoughness"": { ""baseColorTexture"": { ""index"": 0 } } }";
            glb.Textures = @"{ ""source"": 0 }";
            glb.Images = $@"{{ ""bufferView"": {view}, ""mimeType"": ""image/png"" }}";
            return glb.ToBytes();
        }

        [Test]
        public void TheCompiledFilesOfTheModels_AreListed_ForAScenePlayedWithoutCode()
        {
            ContentCompiler.ModelFiles(source, out var none, out var neither);
            CollectionAssert.IsEmpty(none);
            CollectionAssert.IsEmpty(neither);
            Write("wood.glb", Textured());
            Write("gem.glb", GlbBuilder.Triangle().ToBytes());

            ContentCompiler.ModelFiles(source, out var meshes, out var materials);

            CollectionAssert.AreEqual(new[] { "gem.mesh.bytes", "wood.mesh.bytes" }, meshes);
            CollectionAssert.AreEqual(new[] { "wood.material.bytes" }, materials);
            Write("bad.glb", new byte[] { 1, 2, 3 });
            var error = Assert.Throws<FlintAssetException>(() => ContentCompiler.ModelFiles(source, out _, out _));
            StringAssert.Contains("bad.glb", error.Message);
        }

        [Test]
        public void AModel_BecomesAMesh_AndAMaterialWhenItIsTextured()
        {
            Write("gem.glb", GlbBuilder.Triangle().ToBytes());
            Write("wood.glb", Textured());

            Compile();

            Assert.AreEqual(3, MeshAsset.Load(File.ReadAllBytes(Out("gem.mesh.bytes"))).Positions.Length);
            Assert.IsFalse(File.Exists(Out("gem.material.bytes")));
            Assert.AreEqual(3, MeshAsset.Load(File.ReadAllBytes(Out("wood.mesh.bytes"))).Positions.Length);
            CollectionAssert.AreEqual(Png, MaterialAsset.Load(File.ReadAllBytes(Out("wood.material.bytes"))).Image.ToArray());

            // A model that lost its texture loses its material file.
            Write("wood.glb", GlbBuilder.Triangle().ToBytes());
            Compile();
            Assert.IsFalse(File.Exists(Out("wood.material.bytes")));
        }

        [Test]
        public void ABrokenModel_IsNamed()
        {
            Write("bad.glb", new byte[40]);

            var error = Assert.Throws<FlintAssetException>(Compile);

            StringAssert.Contains("bad.glb", error.Message);
        }

        [Test]
        public void Scenes_MayUseTheModels_WithoutAnySchemaOfTheProject()
        {
            Write("gem.glb", GlbBuilder.Triangle().ToBytes());
            Write("board.scene.json", System.Text.Encoding.UTF8.GetBytes(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""components"": { ""flint3d.position"": {}, ""flint3d.mesh"": { ""Mesh"": ""gem"" } } } ] }"));

            Compile();

            Assert.AreEqual(1, SceneAsset.Load(File.ReadAllBytes(Out("board.scene.bytes"))).EntityCount);
        }
    }
}

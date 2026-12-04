using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core3D.Tests
{
    // Models come from binary glTF files; what Flint does not draw is refused, not left out.
    public sealed class GlbReaderTests
    {
        private static readonly byte[] Png = { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 1, 2, 3 };

        private static void Close(float3 expected, float3 actual) =>
            Assert.Less(math.distance(expected, actual), 1e-5f, $"{expected} != {actual}");

        private static float3 Front(MeshAsset mesh, int triangle = 0)
        {
            var a = mesh.Positions[mesh.Indices[triangle * 3]];
            var b = mesh.Positions[mesh.Indices[triangle * 3 + 1]];
            var c = mesh.Positions[mesh.Indices[triangle * 3 + 2]];
            return math.normalize(math.cross(b - a, c - a));
        }

        private static MeshAsset Read(GlbBuilder glb) => GlbReader.Read(glb.ToBytes()).Mesh;

        [Test]
        public void ATriangleFacingItsViewer_StillDoesInFlint()
        {
            var model = GlbReader.Read(GlbBuilder.Triangle().ToBytes());

            var mesh = model.Mesh;
            Assert.IsNull(model.Material);
            Assert.AreEqual(3, mesh.Positions.Length);
            Assert.AreEqual(3, mesh.Indices.Length);
            // Flint's camera looks along +z, so a face towards the viewer points to -z, and runs clockwise.
            Close(new float3(0, 0, -1), Front(mesh));
            foreach (var normal in mesh.Normals) Close(new float3(0, 0, -1), normal);
            Assert.AreEqual(uint.MaxValue, mesh.Colors[0]);
        }

        [Test]
        public void Normals_Coordinates_AndIndices_AreRead()
        {
            var glb = new GlbBuilder();
            var positions = glb.Floats("VEC3", 0, 0, 1, 1, 0, 1, 1, 1, 1, 0, 1, 1);
            var normals = glb.Floats("VEC3", 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1);
            var uvs = glb.Floats("VEC2", 0, 1, 1, 1, 1, 0, 0, 0);
            var indices = glb.Shorts(0, 1, 2, 0, 2, 3);
            glb.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {positions}, ""NORMAL"": {normals}, ""TEXCOORD_0"": {uvs} }}, ""indices"": {indices} }} ] }}";

            var mesh = Read(glb);

            Assert.AreEqual(4, mesh.Positions.Length);
            Assert.AreEqual(6, mesh.Indices.Length);
            Close(new float3(1, 1, -1), mesh.Positions[2]);
            Close(new float3(0, 0, -1), mesh.Normals[0]);
            Close(new float3(0, 0, -1), Front(mesh, 1));
            // Texture coordinates count from the bottom in Flint.
            Assert.AreEqual(new float2(0, 0), mesh.Uvs[0]);
            Assert.AreEqual(new float2(1, 1), mesh.Uvs[2]);
            Close(new float3(0.5f, 0.5f, -1), mesh.Bounds.Center);
            Close(new float3(0.5f, 0.5f, 0), mesh.Bounds.Extents);
        }

        [Test]
        public void Nodes_PlaceAndTurnTheirMeshes()
        {
            var glb = GlbBuilder.Triangle();
            // A parent that moves, a child that doubles and turns a quarter about y, and a second copy mirrored in x.
            glb.Nodes = @"{ ""translation"": [10, 0, 0], ""children"": [1] },
              { ""mesh"": 0, ""scale"": [2, 2, 2], ""rotation"": [0, 0.70710678, 0, 0.70710678] },
              { ""mesh"": 0, ""matrix"": [-1,0,0,0, 0,1,0,0, 0,0,1,0, 0,5,0,1] }";
            glb.SceneNodes = "0, 2";

            var mesh = Read(glb);

            Assert.AreEqual(6, mesh.Positions.Length);
            Close(new float3(10, 0, 2), mesh.Positions[1]);
            // Turned a quarter about y, what faced +z faces +x.
            Close(new float3(1, 0, 0), mesh.Normals[0]);
            Close(new float3(1, 0, 0), Front(mesh));
            Close(new float3(-1, 5, 0), mesh.Positions[4]);
            Close(new float3(0, 0, -1), Front(mesh, 1));
            Close(new float3(0, 0, -1), mesh.Normals[3]);
        }

        [Test]
        public void Colours_OfVerticesAndMaterials_AreMultipliedAndMadeSrgb()
        {
            var glb = new GlbBuilder();
            var positions = glb.Floats("VEC3", 0, 0, 0, 1, 0, 0, 0, 1, 0);
            var colors = glb.Accessor(glb.View(new byte[] { 255, 255, 255, 255, 0, 255, 0, 128, 255, 0, 0, 255 }), 5121, "VEC4", 3, true);
            glb.Meshes = $@"{{ ""primitives"": [
              {{ ""attributes"": {{ ""POSITION"": {positions}, ""COLOR_0"": {colors} }}, ""material"": 0 }},
              {{ ""attributes"": {{ ""POSITION"": {positions} }}, ""material"": 1 }} ] }}";
            glb.Materials = @"{ ""pbrMetallicRoughness"": { ""baseColorFactor"": [0.5, 1, 1, 1] } }, { }";

            var mesh = Read(glb);

            // Half in linear light is 188 in sRGB.
            Assert.AreEqual(188u, mesh.Colors[0] & 255);
            Assert.AreEqual(255u, mesh.Colors[0] >> 8 & 255);
            Assert.AreEqual(128u, mesh.Colors[1] >> 24);
            Assert.AreEqual(0u, mesh.Colors[1] & 255);
            Assert.AreEqual(uint.MaxValue, mesh.Colors[3], "a material without a colour is white");
        }

        private static GlbBuilder Textured(string mime = "image/png", byte[] image = null)
        {
            var glb = new GlbBuilder();
            var positions = glb.Floats("VEC3", 0, 0, 0, 1, 0, 0, 0, 1, 0);
            var uvs = glb.Floats("VEC2", 0, 0, 1, 0, 0, 1);
            var view = glb.View(image ?? Png);
            glb.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {positions}, ""TEXCOORD_0"": {uvs} }}, ""material"": 0 }} ] }}";
            glb.Materials = @"{ ""pbrMetallicRoughness"": { ""baseColorTexture"": { ""index"": 0 } } }";
            glb.Textures = @"{ ""source"": 0 }";
            glb.Images = $@"{{ ""bufferView"": {view}, ""mimeType"": ""{mime}"" }}";
            return glb;
        }

        [Test]
        public void ATexture_BecomesTheMaterial()
        {
            var model = GlbReader.Read(Textured().ToBytes());

            CollectionAssert.AreEqual(Png, model.Material.Image.ToArray());
        }

        private static void Refused(GlbBuilder glb, string because) => Refused(glb.ToBytes(), because);

        private static void Refused(byte[] bytes, string because)
        {
            var error = Assert.Throws<FlintAssetException>(() => GlbReader.Read(bytes));
            StringAssert.Contains(because, error.Message);
        }

        [Test]
        public void WhatIsNotDrawn_IsRefusedByName()
        {
            Refused(GlbBuilder.Triangle(primitive: @", ""mode"": 1"), "triangles");
            Refused(GlbBuilder.Triangle(primitive: @", ""targets"": [ { } ]"), "morph");
            var skinned = GlbBuilder.Triangle();
            skinned.Nodes = @"{ ""mesh"": 0, ""skin"": 0 }";
            Refused(skinned, "skin");
            var animated = GlbBuilder.Triangle();
            animated.Extra = @", ""animations"": [ { } ]";
            Refused(animated, "animation");
            var extended = GlbBuilder.Triangle();
            extended.Extra = @", ""extensionsRequired"": [ ""KHR_draco_mesh_compression"" ]";
            Refused(extended, "KHR_draco_mesh_compression");
            var sparse = new GlbBuilder();
            var accessor = sparse.Accessor(sparse.View(new byte[36]), 5126, "VEC3", 3, extra: @", ""sparse"": { }");
            sparse.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {accessor} }} }} ] }}";
            Refused(sparse, "sparse");
            var blended = Textured();
            blended.Materials = @"{ ""alphaMode"": ""BLEND"" }";
            Refused(blended, "opaque");
            Refused(Textured("image/ktx2"), "PNG or JPEG");
            Refused(Textured(image: new byte[] { 1, 2, 3, 4 }), "PNG or JPEG");
            var linked = Textured();
            linked.Images = @"{ ""uri"": ""wood.png"" }";
            Refused(linked, "inside the file");
            var half = Textured();
            half.Meshes = half.Meshes.Replace(@"""material"": 0 }", @"""material"": 0 }, { ""attributes"": { ""POSITION"": 0 } }");
            Refused(half, "one texture");
        }

        [Test]
        public void BrokenFiles_AreRefused()
        {
            var good = GlbBuilder.Triangle().ToBytes();
            Refused(new byte[8], "binary glTF");
            var other = (byte[])good.Clone();
            other[0] = 0;
            Refused(other, "binary glTF");
            var old = (byte[])good.Clone();
            old[4] = 1;
            Refused(old, "version");
            var cut = new byte[good.Length - 4];
            System.Array.Copy(good, cut, cut.Length);
            Refused(cut, "length");
            Refused(GlbBuilder.Pack("{ nonsense", new byte[0]), "line 1");
            Refused(GlbBuilder.Pack(@"{ ""asset"": { ""version"": ""2.0"" } }", new byte[0]), "scene");

            var beyond = GlbBuilder.Triangle();
            var indices = beyond.Shorts(0, 1, 3);
            beyond.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": 0 }}, ""indices"": {indices} }} ] }}";
            Refused(beyond, "index");
            var long_ = new GlbBuilder();
            var accessor = long_.Accessor(long_.View(new byte[24]), 5126, "VEC3", 3);
            long_.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {accessor} }} }} ] }}";
            Refused(long_, "outside");
            var pair = new GlbBuilder();
            var two = pair.Floats("VEC3", 0, 0, 0, 1, 0, 0);
            pair.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {two} }} }} ] }}";
            Refused(pair, "three");
            var infinite = new GlbBuilder();
            var bad = infinite.Floats("VEC3", 0, 0, 0, float.NaN, 0, 0, 0, 1, 0);
            infinite.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {bad} }} }} ] }}";
            Refused(infinite, "finite");
            var loop = GlbBuilder.Triangle();
            loop.Nodes = @"{ ""children"": [0] }";
            Refused(loop, "twice");
            var empty = GlbBuilder.Triangle();
            empty.Nodes = @"{ }";
            Refused(empty, "no triangles");
            var missing = GlbBuilder.Triangle();
            missing.Nodes = @"{ ""mesh"": 3 }";
            Refused(missing, "meshes");
        }

        [Test]
        public void InterleavedViews_AreStepped()
        {
            var glb = new GlbBuilder();
            var values = new float[] { 0, 0, 0, 9, 1, 0, 0, 9, 0, 1, 0, 9 };
            var bytes = new byte[values.Length * 4];
            System.Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            var accessor = glb.Accessor(glb.View(bytes, 16), 5126, "VEC3", 3);
            glb.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {accessor} }} }} ] }}";

            var mesh = Read(glb);

            Close(new float3(1, 0, 0), mesh.Positions[1]);
            Close(new float3(0, 1, 0), mesh.Positions[2]);
        }
    }
}

using System;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core3D.Tests
{
    // Meshes and materials as content, and the 3D components in scenes.
    public sealed class Content3DTests
    {
        private static MeshAsset Quad() => new MeshAsset(
            new[] { new float3(0, 0, 0), new float3(0, 2, 0), new float3(4, 2, 0), new float3(4, 0, 0) },
            new[] { new float3(0, 0, -1), new float3(0, 0, -1), new float3(0, 0, -1), new float3(0, 0, -1) },
            new[] { new float2(0, 0), new float2(0, 1), new float2(1, 1), new float2(1, 0) },
            new[] { 1u, 2u, 3u, 4u }, new[] { 0, 1, 2, 0, 2, 3 });

        private static readonly byte[] Png = { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 7 };

        [Test]
        public void AMesh_ComesBackAsItWasWritten()
        {
            var bytes = Quad().ToBytes();

            var mesh = MeshAsset.Load(bytes);

            CollectionAssert.AreEqual(Quad().Positions.ToArray(), mesh.Positions.ToArray());
            CollectionAssert.AreEqual(Quad().Normals.ToArray(), mesh.Normals.ToArray());
            CollectionAssert.AreEqual(Quad().Uvs.ToArray(), mesh.Uvs.ToArray());
            CollectionAssert.AreEqual(new[] { 1u, 2u, 3u, 4u }, mesh.Colors.ToArray());
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 0, 2, 3 }, mesh.Indices.ToArray());
            Assert.AreEqual(new float3(2, 1, 0), mesh.Bounds.Center);
            Assert.AreEqual(new float3(2, 1, 0), mesh.Bounds.Extents);
            CollectionAssert.AreEqual(bytes, mesh.ToBytes());
        }

        [Test]
        public void ABrokenMesh_IsRefused()
        {
            var one = new[] { new float3(0) };
            var uv = new[] { new float2(0) };
            var color = new[] { 0u };
            Assert.Throws<ArgumentException>(() => new MeshAsset(one, one, uv, color, new[] { 0, 0 }), "no whole triangle");
            Assert.Throws<ArgumentException>(() => new MeshAsset(one, one, uv, color, new int[0]));
            Assert.Throws<ArgumentException>(() => new MeshAsset(one, one, uv, color, new[] { 0, 0, 1 }));
            Assert.Throws<ArgumentException>(() => new MeshAsset(one, new float3[0], uv, color, new[] { 0, 0, 0 }));
            Assert.Throws<ArgumentException>(() => new MeshAsset(new[] { new float3(float.NaN) }, one, uv, color, new[] { 0, 0, 0 }));
            Assert.Throws<ArgumentException>(() => new MeshAsset(new float3[0], new float3[0], new float2[0], new uint[0], new[] { 0, 0, 0 }));
            Assert.Throws<ArgumentNullException>(() => new MeshAsset(null, one, uv, color, new[] { 0, 0, 0 }));

            var bytes = Quad().ToBytes();
            var cut = new byte[bytes.Length - 1];
            Array.Copy(bytes, cut, cut.Length);
            Assert.Throws<FlintAssetException>(() => MeshAsset.Load(cut));
            Assert.Throws<FlintAssetException>(() => MeshAsset.Load(new MaterialAsset(Png).ToBytes()), "another kind");
            var wrong = (byte[])bytes.Clone();
            wrong[wrong.Length - 4] = 200;
            ContentFormat.Seal(wrong);
            Assert.Throws<FlintAssetException>(() => MeshAsset.Load(wrong), "an index beyond the vertices");
        }

        [Test]
        public void AMaterial_IsAPictureThatComesBack()
        {
            var material = MaterialAsset.Load(new MaterialAsset(Png).ToBytes());

            CollectionAssert.AreEqual(Png, material.Image.ToArray());
            Assert.Throws<ArgumentException>(() => new MaterialAsset(new byte[] { 1, 2, 3 }));
            Assert.Throws<ArgumentNullException>(() => new MaterialAsset(null));
            var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };
            CollectionAssert.AreEqual(jpeg, new MaterialAsset(jpeg).Image.ToArray());
            Assert.Throws<FlintAssetException>(() => MaterialAsset.Load(Quad().ToBytes()));
        }

        private const string Scene = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
          { ""name"": ""card"", ""components"": {
            ""flint3d.position"": { ""Value"": [1, 2, 3] },
            ""flint3d.rotation"": { ""Value"": [0, 90, 0] },
            ""flint3d.scale"": { ""Value"": 2 },
            ""flint3d.mesh"": { ""Mesh"": ""card"", ""Material"": ""faces"" },
            ""flint3d.blob-shadow"": { ""Ground"": -1 },
            ""flint3d.previous"": {} } },
          { ""components"": { ""flint3d.position"": {}, ""flint3d.mesh"": { ""Mesh"": ""gem"", ""Color"": ""#FF0000"" } } } ] }";

        [Test]
        public void AScene_NamesItsMeshesAndMaterials()
        {
            var schema = ComponentSchema.CreateStandard().Add3D();
            using var world = new World(8);
            schema.RegisterStores(world, 8);
            using var table = new MeshTable(4);
            var gem = table.Add(default);
            var card = table.Add(default);
            var names = new AssetNames3D();
            names.Add("gem", gem);
            names.Add("card", card);
            names.Add("faces", new MaterialId(5));

            using var template = SceneAsset.Load(SceneJson.Compile(Scene, schema)).Bind(world, schema, names: names);
            var created = template.Instantiate();

            var first = world.Store<Mesh3D>().Get(created[0]);
            Assert.AreEqual(card.Value, first.Mesh.Value);
            Assert.AreEqual(5, first.Material.Value);
            Assert.AreEqual(uint.MaxValue, first.Color);
            var second = world.Store<Mesh3D>().Get(created[1]);
            Assert.AreEqual(gem.Value, second.Mesh.Value);
            Assert.AreEqual(0, second.Material.Value, "the default material");
            Assert.AreEqual(0xFF0000FFu, second.Color);
            Assert.AreEqual(new float3(1, 2, 3), world.Store<Position3D>().Get(created[0]).Value);
            Assert.AreEqual(new float3(2), world.Store<Scale3D>().Get(created[0]).Value);
            Assert.Less(math.distance(quaternion.RotateY(math.PI / 2).value, world.Store<Rotation3D>().Get(created[0]).Value.value), 1e-6f);
            var shadow = world.Store<BlobShadow3D>().Get(created[0]);
            Assert.AreEqual(-1, shadow.Ground);
            Assert.AreEqual(0.5f, shadow.Radius);
            Assert.AreEqual(0.5f, shadow.Strength);
        }

        [Test]
        public void TheNames_GiveTypedHandles()
        {
            using var table = new MeshTable(2);
            var gem = table.Add(default);
            var names = new AssetNames3D();
            names.Add("gem", gem);
            names.Add("glass", new MaterialId(3));

            Assert.IsTrue(names.TryFindMesh("gem", out var mesh));
            Assert.AreEqual(gem.Value, mesh.Value);
            Assert.IsTrue(names.TryFindMaterial("glass", out var material));
            Assert.AreEqual(3, material.Value);
            Assert.IsFalse(names.TryFindMesh("glass", out mesh));
            Assert.AreEqual(0, mesh.Value, "no mesh");
            Assert.IsFalse(names.TryFindMaterial(null, out material));
            Assert.AreEqual(0, material.Value, "the default material");
        }

        [Test]
        public void TheNames_GoBothWays_AndAreUnique()
        {
            using var table = new MeshTable(4);
            var gem = table.Add(default);
            var names = new AssetNames3D();
            names.Add("gem", gem);
            names.Add("gem", new MaterialId(3));

            Assert.IsTrue(names.TryFind(Content3D.MeshKind, "gem", out var handle));
            Assert.AreEqual(gem.Value, handle);
            Assert.AreEqual("gem", names.NameOf(Content3D.MaterialKind, 3));
            Assert.IsNull(names.NameOf(Content3D.MeshKind, 3));
            Assert.IsNull(names.NameOf("sound", 1));
            Assert.IsFalse(names.TryFind("sound", "gem", out _));
            Assert.IsFalse(names.TryFind(Content3D.MeshKind, null, out _));
            Assert.Throws<ArgumentException>(() => names.Add("gem", gem));
            Assert.Throws<ArgumentException>(() => names.Add("", gem));
            Assert.Throws<ArgumentException>(() => names.Add("nothing", default(MeshId)));
            Assert.Throws<ArgumentException>(() => names.Add("standard", default(MaterialId)), "null means it already");
        }
    }
}

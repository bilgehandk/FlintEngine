using System;
using Flint.Core;
using Flint.Core3D;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host3D.Tests
{
    // Meshes and materials from content, loaded into a stage under names that scenes use.
    public sealed class MeshStageAssetTests
    {
        private static MeshAsset Quad() => new MeshAsset(
            new[] { new float3(0, 0, 0), new float3(0, 2, 0), new float3(4, 2, 0), new float3(4, 0, 0) },
            new[] { new float3(0, 0, -1), new float3(0, 0, -1), new float3(0, 0, -1), new float3(0, 0, -1) },
            new[] { new float2(0, 0), new float2(0, 1), new float2(1, 1), new float2(1, 0) },
            new[] { 0xFF0000FFu, 2u, 3u, 4u }, new[] { 0, 1, 2, 0, 2, 3 });

        private static MaterialAsset Picture()
        {
            var texture = new Texture2D(3, 2);
            var asset = new MaterialAsset(texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            return asset;
        }

        [Test]
        public void AMeshOfContent_IsDrawnUnderItsName()
        {
            using var stage = new MeshStage();

            var id = stage.AddMesh("board", Quad());

            Assert.IsTrue(stage.Names.TryFind(Content3D.MeshKind, "board", out var handle));
            Assert.AreEqual(id.Value, handle);
            var mesh = stage.MeshOf(id);
            Assert.AreEqual(4, mesh.vertexCount);
            Assert.AreEqual(new Vector3(4, 2, 0), mesh.vertices[2]);
            Assert.AreEqual(new Vector3(0, 0, -1), mesh.normals[0]);
            Assert.AreEqual(new Vector2(1, 1), mesh.uv[2]);
            Assert.AreEqual(new Color32(255, 0, 0, 255), mesh.colors32[0]);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 0, 2, 3 }, mesh.triangles);
            Assert.AreEqual(new Vector3(2, 1, 0), mesh.bounds.center);
        }

        [Test]
        public void AMaterialOfContent_HoldsItsPicture()
        {
            using var stage = new MeshStage();

            var id = stage.AddMaterial("wood", Picture());

            Assert.IsTrue(stage.Names.TryFind(Content3D.MaterialKind, "wood", out var handle));
            Assert.AreEqual(id.Value, handle);
            var material = stage.MaterialOf(id);
            Assert.AreEqual(3, material.mainTexture.width);
            Assert.IsTrue(material.enableInstancing);
            Assert.AreEqual(MeshStage.ShaderName, material.shader.name);
        }

        [Test]
        public void WhatCannotBeAdded_IsRefused()
        {
            using var stage = new MeshStage(1);
            stage.AddMesh("one", Quad());

            Assert.Throws<ArgumentException>(() => stage.AddMesh("one", Quad()));
            Assert.Throws<InvalidOperationException>(() => stage.AddMesh("two", Quad()), "full");
            Assert.IsFalse(stage.Names.TryFind(Content3D.MeshKind, "two", out _));
            Assert.Throws<ArgumentException>(() => stage.AddMesh("", Quad()));
            Assert.Throws<ArgumentNullException>(() => stage.AddMesh("three", (MeshAsset)null));
            Assert.Throws<ArgumentNullException>(() => stage.AddMaterial("m", (MaterialAsset)null));
            var header = new MaterialAsset(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0, 0 });
            Assert.Throws<FlintAssetException>(() => stage.AddMaterial("broken", header));
            stage.AddMaterial("m", Picture());
            Assert.Throws<ArgumentException>(() => stage.AddMaterial("m", Picture()));
        }

        [Test]
        public void AScreenPoint_PicksTheMeshUnderIt()
        {
            using var stage = new MeshStage();
            var id = stage.AddMesh("board", Quad());
            stage.View = Camera3D.Orthographic(new float3(2, 1, -10), quaternion.identity, 4, 0.1f, 100);
            using var world = new World(4);
            ComponentSchema.CreateStandard().Add3D().RegisterStores(world, 4);
            var e = world.CreateEntity();
            world.Store<Position3D>().Add(e, default);
            world.Store<Mesh3D>().Add(e, new Mesh3D { Mesh = id });

            Assert.IsTrue(stage.TryPick(world, 0.5f, 1, out var hit));
            Assert.AreEqual(e, hit);
            Assert.IsFalse(stage.TryPick(world, new float2(0.95f, 0.5f), 1, out _));
        }

        [Test]
        public void WhatTheStageMade_GoesWithIt()
        {
            var stage = new MeshStage();
            var mesh = stage.MeshOf(stage.AddMesh("board", Quad()));
            var material = stage.MaterialOf(stage.AddMaterial("wood", Picture()));
            var texture = material.mainTexture;

            stage.Dispose();

            Assert.IsTrue(mesh == null);
            Assert.IsTrue(material == null);
            Assert.IsTrue(texture == null);
        }
    }
}

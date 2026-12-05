using System;
using Flint.Core;
using Flint.Core3D;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;
using UnityEngine;

namespace Flint.Host3D.EditorTests
{
    public sealed class MeshStageTests
    {
        private World world;
        private MeshStage stage;
        private GameObject cameraObject;
        private Camera over;
        private Mesh mesh;

        [SetUp]
        public void SetUp()
        {
            world = new World(5001);
            stage = new MeshStage(8, 5001) { View = Camera3D.Perspective(new float3(0, 0, -80), quaternion.identity, math.PI / 2, 1, 200) };
            cameraObject = new GameObject("View");
            over = cameraObject.AddComponent<Camera>();
            over.depth = 3;
            mesh = new Mesh
            {
                vertices = new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0) },
                triangles = new[] { 0, 1, 2 },
            };
            mesh.RecalculateBounds();
        }

        [TearDown]
        public void TearDown()
        {
            stage.Dispose();
            world.Dispose();
            UnityEngine.Object.DestroyImmediate(cameraObject);
            UnityEngine.Object.DestroyImmediate(mesh);
        }

        private void Fill(int count)
        {
            var meshes = world.Register<Mesh3D>(count);
            var places = world.Register<Position3D>(count);
            var ids = new MeshId[8];
            for (var i = 0; i < ids.Length; i++) ids[i] = stage.AddMesh(mesh);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                places.Add(e, new Position3D { Value = new float3(i % 100 - 50, i / 100 - 25, 0) });
                meshes.Add(e, new Mesh3D { Mesh = ids[i % 8], Color = uint.MaxValue });
            }
        }

        [Test]
        public void AWorldWithoutMeshes_PreparesNothing()
        {
            Fill(3);
            stage.Prepare(world, 1, 1);
            Assert.AreEqual(3, stage.Queue.InstanceCount);
            using var empty = new World(1);

            stage.Prepare(empty, 1, 1);

            Assert.AreEqual(0, stage.Queue.InstanceCount);
            stage.Present(over);
        }

        [Test]
        public void TheStage_HasACameraOfItsOwn_UnderTheOneItIsPresentedBelow()
        {
            stage.Background = Color.green;

            stage.Present(over);

            var under = stage.Eye;
            Assert.AreNotSame(over, under);
            Assert.AreEqual(2, under.depth);
            Assert.AreEqual(1 << stage.Layer, under.cullingMask);
            Assert.AreEqual(Color.green, under.backgroundColor);
            Assert.AreEqual(90, under.fieldOfView, 1e-3f);
            Assert.IsFalse(under.orthographic);
            Assert.AreEqual(new Vector3(0, 0, -80), under.transform.position);
            stage.View = Camera3D.Orthographic(0, quaternion.identity, 4, 0, 10);
            stage.Present(over);
            Assert.AreSame(under, stage.Eye);
            Assert.IsTrue(under.orthographic);
            Assert.AreEqual(4, under.orthographicSize);

            stage.Dispose();
            Assert.IsTrue(under == null, "the camera goes with the stage");
            stage.Dispose();
            Assert.Throws<ObjectDisposedException>(() => stage.Present(over));
            Assert.Throws<ObjectDisposedException>(() => stage.Prepare(world, 1, 1));
        }

        // The meshes are drawn on a layer, not for one camera: a draw bound to a camera showed nothing while playing.
        [Test]
        public void TheCameraAbove_DoesNotSeeTheStagesLayer_UntilTheStageLetsGo()
        {
            var otherObject = new GameObject("Other");
            var other = otherObject.AddComponent<Camera>();
            over.cullingMask = -1;
            other.cullingMask = 1;

            stage.Present(over);
            Assert.AreEqual(~(1 << 31), over.cullingMask);
            stage.Layer = 30;
            stage.Present(over);
            Assert.AreEqual(~(1 << 30), over.cullingMask);
            stage.Present(other);
            Assert.AreEqual(-1, over.cullingMask);
            Assert.AreEqual(1, other.cullingMask, "a camera that did not see the layer is left as it was");
            stage.Present(over);
            Assert.AreEqual(1, other.cullingMask);
            stage.Dispose();
            Assert.AreEqual(-1, over.cullingMask);

            UnityEngine.Object.DestroyImmediate(otherObject);
        }

        [Test]
        public void WhatCannotBeDrawn_IsRefused()
        {
            Assert.Throws<ArgumentNullException>(() => stage.AddMesh(null));
            Assert.Throws<ArgumentNullException>(() => stage.AddMaterial(null));
            Assert.Throws<ArgumentNullException>(() => stage.Present(null));
            Assert.Throws<ArgumentNullException>(() => stage.Prepare(null, 1, 1));
            var plain = new Material(Shader.Find(MeshStage.ShaderName));
            try
            {
                var error = Assert.Throws<ArgumentException>(() => stage.AddMaterial(plain));
                StringAssert.Contains("instancing", error.Message);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(plain);
            }
        }

        [Test]
        public void AMeshWithoutColoursAndNormals_IsCompleted()
        {
            stage.AddMesh(mesh);

            Assert.AreEqual(Color.white, mesh.colors[2]);
            Assert.AreEqual(3, mesh.normals.Length);
        }

        [Test]
        public void TheShippedMaterials_DrawInstances()
        {
            foreach (var name in new[] { "Flint3D/FlintMesh", "Flint3D/FlintShadow" })
            {
                var material = Resources.Load<Material>(name);
                Assert.IsNotNull(material, name);
                Assert.IsTrue(material.enableInstancing, name);
                Assert.IsTrue(material.shader.isSupported, name);
            }
        }

        [Test]
        public void PreparingAndPresenting_DoesNotAllocate()
        {
            Fill(2100);
            stage.Prepare(world, 0.5f, 2);
            stage.Present(over);
            Action frame = () =>
            {
                stage.Prepare(world, 0.5f, 2);
                stage.Present(over);
            };

            AllocAssert.Zero(frame);
        }

        [Test]
        public void Recording_DoesNotAllocate()
        {
            Fill(700);
            stage.Prepare(world, 0.5f, 2);
            using var commands = new UnityEngine.Rendering.CommandBuffer();
            Action frame = () =>
            {
                commands.Clear();
                stage.Record(commands, 2);
            };
            frame();

            AllocAssert.Zero(frame);
        }

        // The CPU side of a whole 3D frame: 5,000 instances of eight meshes prepared and handed to the engine.
        [Test, Performance, Category("Performance")]
        public void Frame_5kMeshes()
        {
            Fill(5000);
            Action frame = () =>
            {
                stage.Prepare(world, 1, 2);
                stage.Present(over);
            };

            PerfGate.Measure("mesh.stage.5k", 2.0, frame, samples: 100);
            Assert.AreEqual(5000, stage.Queue.InstanceCount);
        }
    }
}

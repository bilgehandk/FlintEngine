using System;
using Flint.Core;
using Flint.Core3D;
using Flint.Host;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host3D.EditorTests
{
    // The stage example of the 3D documentation page.
    public sealed class DocsExample3DStageTests
    {
        // snippet:mesh-stage
        private sealed class CardTable : IFlintApp, IUnderlayApp, IDisposable
        {
            private readonly MeshStage stage = new MeshStage();
            private readonly Mesh card;
            private ComponentStore<Position3D> positions;
            private ComponentStore<Rotation3D> rotations;
            private ComponentStore<Previous3D> previous;
            private Entity dealt;

            public CardTable(Mesh card) => this.card = card;

            public IUnderlay Underlay => stage;                // drawn under the sprites and the interface

            public void Initialize(World world)
            {
                var meshes = world.Register<Mesh3D>(64);
                positions = world.Register<Position3D>(64);
                rotations = world.Register<Rotation3D>(64);
                previous = world.Register<Previous3D>(64);
                var shadows = world.Register<BlobShadow3D>(64);

                var from = new float3(0, 7, -7);
                stage.View = Camera3D.Perspective(from, Camera3D.LookAt(from, 0), math.radians(40), 0.3f, 60);

                var entity = dealt = world.CreateEntity();
                positions.Add(entity, new Position3D { Value = new float3(0, 0.6f, 0) });
                rotations.Add(entity, new Rotation3D { Value = quaternion.identity });
                previous.Add(entity, new Previous3D { Position = new float3(0, 0.6f, 0), Rotation = quaternion.identity, Scale = 1 });
                meshes.Add(entity, new Mesh3D { Mesh = stage.AddMesh(card), Color = uint.MaxValue });
                shadows.Add(entity, new BlobShadow3D { Radius = 0.9f, Strength = 0.5f, Ground = 0 });
            }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                new SnapshotTransformsJob { Positions = positions.View(), Rotations = rotations.View(), Previous = previous.View() }.Run();
                ref var rotation = ref rotations.Get(dealt);
                rotation.Value = math.mul(quaternion.RotateY(deltaTime), rotation.Value);
            }

            public void Render(World world, RenderFrame frame) => stage.Prepare(world, frame.Alpha, frame.Screen.Aspect);

            public void Dispose() => stage.Dispose();
        }
        // endsnippet

        [Test]
        public void TheCardTable_PreparesItsCardAndShadow()
        {
            var mesh = new Mesh { vertices = new[] { new Vector3(-0.5f, 0, 0), new Vector3(0, 1, 0), new Vector3(0.5f, 0, 0) }, triangles = new[] { 0, 1, 2 } };
            mesh.RecalculateBounds();
            try
            {
                using var app = new CardTable(mesh);
                using var loop = new HostLoop(app, 8);

                loop.Frame(0.1);

                Assert.AreEqual(2, ((MeshStage)app.Underlay).Queue.InstanceCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}

using Flint.Core;
using Flint.Core3D;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host3D.EditorTests
{
    // The picking example of the 3D documentation page.
    public sealed class DocsExample3DPickTests
    {
        private static Entity Under(MeshStage stage, World world, in InputState input, float aspect, out float3 table)
        {
            // snippet:mesh-pick
            // The pointer from (0, 0) bottom left to (1, 1), and the screen's width over height.
            var screen = input.Pointer;
            // The nearest mesh under it, by the turned box around each mesh.
            stage.TryPick(world, screen, aspect, out var picked);
            // Or the point of a plane under it, for example the table a card is dragged over.
            var ray = stage.View.ScreenRay(screen, aspect);
            table = ray.TryHitPlane(float3.zero, math.up(), out var distance) ? ray.At(distance) : float3.zero;
            // endsnippet
            return picked;
        }

        [Test]
        public void AMeshAndTheTable_AreFoundUnderThePointer()
        {
            using var stage = new MeshStage();
            // A tile lying flat on the table.
            var tile = new Mesh
            {
                vertices = new[] { new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            var id = stage.AddMesh(tile);
            var from = new float3(0, 10, 0);
            stage.View = Camera3D.Perspective(from, Camera3D.LookAt(from, float3.zero, new float3(0, 0, 1)), 1, 0.1f, 100);
            using var world = new World(4);
            ComponentSchema.CreateStandard().Add3D().RegisterStores(world, 4);
            var lying = world.CreateEntity();
            world.Store<Position3D>().Add(lying, default);
            world.Store<Mesh3D>().Add(lying, new Mesh3D { Mesh = id });

            var picked = Under(stage, world, new InputState { Pointer = 0.5f }, 1, out var table);

            Assert.AreEqual(lying, picked);
            Assert.Less(math.length(table), 1e-3f);
            Object.DestroyImmediate(tile);
        }
    }
}

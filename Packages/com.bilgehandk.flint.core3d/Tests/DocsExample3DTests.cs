using Flint.Core;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core3D.Tests
{
    // The example of the 3D documentation page.
    public sealed class DocsExample3DTests
    {
        [Test]
        public void ACard_IsDealtAlongATimeline()
        {
            const string json = @"{ ""format"": ""flint.timeline"", ""version"": 1, ""clips"": [ { ""entity"": ""card"", ""name"": ""deal"", ""length"": 1,
                ""tracks"": [ { ""property"": ""position.z"", ""keys"": [ { ""t"": 0, ""v"": 0 }, { ""t"": 1, ""v"": 3 } ] },
                              { ""property"": ""rotation.y"", ""keys"": [ { ""t"": 0, ""v"": 180 }, { ""t"": 1, ""v"": 0 } ] } ] } ] }";

            // snippet:timeline-3d
            using var clips = new TimelineLibrary();
            clips.Add(TimelineAsset.Load(TimelineJson.Compile(json)));
            using var world = new World(16);
            var timelines = world.Register<Timeline2D>(16);
            var bases = world.Register<TimelineBase3D>(16);
            var positions = world.Register<Position3D>(16);
            var rotations = world.Register<Rotation3D>(16);
            var scales = world.Register<Scale3D>(16);

            var card = world.CreateEntity();
            var at = new float3(1, 0.05f, 0);
            positions.Add(card, new Position3D { Value = at });
            rotations.Add(card, new Rotation3D { Value = quaternion.identity });
            // The tracks are relative to this: one clip serves every card, wherever it starts.
            bases.Add(card, new TimelineBase3D { Position = at, Rotation = quaternion.identity, Scale = 1 });
            timelines.Add(card, Timeline2D.Play(clips.Find("card", "deal"), default, default, default));

            // In every fixed step: advance the timelines, then pose the entities in space.
            new PlayTimelinesJob { Timelines = timelines.View(), Clips = clips.View(), DeltaTime = 0.5f }.Run();
            new PoseTimelines3DJob
            {
                Bases = bases.View(), Timelines = timelines.View(), Positions = positions.View(),
                Rotations = rotations.View(), Scales = scales.View(), Clips = clips.View(),
            }.Run();
            // endsnippet

            Assert.AreEqual(new float3(1, 0.05f, 1.5f), positions.Get(card).Value);
            var half = quaternion.RotateY(math.PI / 2);
            Assert.Greater(math.abs(math.dot(half, rotations.Get(card).Value)), 0.99999f);
        }

        [Test]
        public void ATiltedCard_BecomesOneInstance()
        {
            // snippet:mesh-queue
            using var world = new World(64);
            var meshes = world.Register<Mesh3D>(64);
            var positions = world.Register<Position3D>(64);
            var rotations = world.Register<Rotation3D>(64);
            var scales = world.Register<Scale3D>(64);

            using var table = new MeshTable(8);
            var card = table.Add(new MeshBounds { Extents = new float3(0.7f, 1, 0.02f) });

            var entity = world.CreateEntity();
            positions.Add(entity, new Position3D { Value = new float3(0, 0, 0) });
            rotations.Add(entity, new Rotation3D { Value = quaternion.RotateY(math.radians(25)) });
            meshes.Add(entity, new Mesh3D { Mesh = card, Material = new MaterialId(0), Color = uint.MaxValue });

            using var queue = new MeshRenderQueue(64);
            var from = new float3(0, 6, -8);
            var camera = Camera3D.Perspective(from, Camera3D.LookAt(from, 0), math.radians(45), 0.3f, 100);
            queue.Prepare(meshes, positions, rotations, scales, table, camera, aspect: 16f / 9);

            // One batch per mesh and material; the host draws each with one instanced call.
            var batch = queue.Batch(0);
            var matrices = queue.Matrices.GetSubArray(batch.Start, batch.Count);

            var ray = camera.ScreenRay(new float2(0.5f, 0.5f), 16f / 9);   // what was tapped
            // endsnippet

            Assert.AreEqual(1, matrices.Length);
            Assert.IsTrue(math.all(math.abs(math.cross(ray.Direction, math.normalize(-from))) < 1e-4f));
        }
    }
}

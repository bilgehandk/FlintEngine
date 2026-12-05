using System.Linq;
using Flint.Core;
using Flint.Core3D;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class SpaceModelTests
    {
        private static readonly float2 Size = new float2(800, 600);

        private static SceneDocument Scene(string entities) => SceneDocument.Parse(
            @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [" + entities + "] }",
            ComponentSchema.CreateStandard().Add3D());

        private const string Two = @"
            { ""name"": ""gem"", ""components"": { ""flint3d.position"": { ""Value"": [1, 2, 3] },
              ""flint3d.rotation"": { ""Value"": [10, 20, 30] }, ""flint3d.scale"": { ""Value"": [2, 2, 2] },
              ""flint3d.previous"": { ""Position"": [1, 2, 3] },
              ""flint3d.mesh"": { ""Mesh"": ""ruby"", ""Material"": ""glass"", ""Color"": ""#ff0000"" } } },
            { ""name"": ""bare"", ""components"": { ""flint3d.position"": {}, ""flint3d.rotation"": { ""Value"": [0, 1, 0, 0] } } },
            { ""name"": ""flat"", ""components"": { ""flint.position"": {} } }";

        // Looking down +z from ten units in front of the origin.
        private static Camera3D Front => Camera3D.Perspective(new float3(0, 0, -10), quaternion.identity, math.PI / 3, 0.1f, 100);

        private static Camera3D Above
        {
            get
            {
                var view = new OrbitView { Pitch = 0.8f, Yaw = 0.4f, Distance = 10 };
                return view.Camera;
            }
        }

        private static void Near(float3 expected, float3 actual, float within = 1e-3f) =>
            Assert.Less(math.distance(expected, actual), within, $"expected {expected}, got {actual}");

        [Test]
        public void ASceneIsThreeDimensional_WhenSomethingHasAPlaceInSpace()
        {
            Assert.IsTrue(SceneSpace.Has3D(Scene(Two)));
            Assert.IsFalse(SceneSpace.Has3D(Scene(@"{ ""components"": { ""flint.position"": {} } }")));
        }

        [Test]
        public void AnEntity_IsReadWithWhatTheGameWouldGiveIt()
        {
            var document = Scene(Two);

            Assert.IsTrue(SceneSpace.TryRead(document, document.Entities[0].Id, out var gem));
            Near(new float3(1, 2, 3), gem.Position);
            Near(new float3(2), gem.Scale);
            var turn = quaternion.Euler(math.radians(new float3(10, 20, 30)));
            Assert.Greater(math.abs(math.dot(turn.value, gem.Rotation.value)), 0.99999f);
            Assert.AreEqual("ruby", gem.Mesh);
            Assert.AreEqual("glass", gem.Material);
            Assert.AreEqual(0xFF0000FFu, gem.Color);

            Assert.IsTrue(SceneSpace.TryRead(document, document.Entities[1].Id, out var bare));
            Near(0, bare.Position);
            Near(1, bare.Scale);
            Assert.AreEqual(1, bare.Rotation.value.y, 1e-6f);
            Assert.IsNull(bare.Mesh);
            Assert.IsNull(bare.Material);
            Assert.AreEqual(uint.MaxValue, bare.Color);

            Assert.IsFalse(SceneSpace.TryRead(document, document.Entities[2].Id, out _));
        }

        [Test]
        public void ScreenPoints_AndRays_AgreeFromTheTopLeft()
        {
            var camera = Above;
            var point = new float3(1.5f, -0.5f, 2);

            Assert.IsTrue(Gizmo3D.TryProject(camera, Size, point, out var screen));
            var ray = Gizmo3D.Ray(camera, Size, screen);
            Near(point, ray.At(math.dot(point - ray.Origin, ray.Direction)));

            Assert.IsTrue(Gizmo3D.TryProject(Front, Size, new float3(0, 1, 0), out var higher));
            Assert.Less(higher.y, 300, "up is towards the top of the screen");
            Assert.IsFalse(Gizmo3D.TryProject(Front, Size, new float3(0, 0, -20), out _), "behind the camera");
        }

        [Test]
        public void TheArms_KeepTheirLengthOnScreen_AndPointAlongTheAxes()
        {
            var camera = Above;

            Assert.IsTrue(Gizmo3D.TryArms(camera, Size, new float3(1, 0, 1), out var arms));

            Assert.IsTrue(Gizmo3D.TryProject(camera, Size, new float3(1, 0, 1), out var middle));
            Assert.Less(math.distance(middle, arms.Center), 0.01f);
            Assert.Greater(arms.X.x, arms.Center.x);
            Assert.Less(arms.Y.y, arms.Center.y);
            // An arm that lies across the view is as long as the arms of the flat gizmo.
            Assert.IsTrue(Gizmo3D.TryArms(Front, Size, 0, out var across));
            Assert.AreEqual(Gizmo.Arm, math.distance(across.Center, across.X), 0.5f);
            Assert.AreEqual(Gizmo.Arm, math.distance(across.Center, across.Y), 0.5f);
        }

        [Test]
        public void TheHandleUnderThePointer_IsFound()
        {
            var camera = Above;
            Assert.IsTrue(Gizmo3D.TryArms(camera, Size, 0, out var arms));

            Assert.AreEqual(GizmoHandle.Both, Gizmo3D.Hit(GizmoMode.Move, arms, arms.Center + 3));
            Assert.AreEqual(GizmoHandle.X, Gizmo3D.Hit(GizmoMode.Move, arms, math.lerp(arms.Center, arms.X, 0.8f)));
            Assert.AreEqual(GizmoHandle.Y, Gizmo3D.Hit(GizmoMode.Move, arms, math.lerp(arms.Center, arms.Y, 0.8f)));
            Assert.AreEqual(GizmoHandle.Z, Gizmo3D.Hit(GizmoMode.Scale, arms, math.lerp(arms.Center, arms.Z, 0.8f)));
            Assert.AreEqual(GizmoHandle.None, Gizmo3D.Hit(GizmoMode.Move, arms, arms.Center + 200));
            Assert.AreEqual(GizmoHandle.Ring, Gizmo3D.Hit(GizmoMode.Rotate, arms, arms.Center + new float2(Gizmo.Radius, 0)));
            Assert.AreEqual(GizmoHandle.None, Gizmo3D.Hit(GizmoMode.Rotate, arms, arms.Center));
            Assert.AreEqual(GizmoHandle.None, Gizmo3D.Hit(GizmoMode.None, arms, arms.Center));
        }

        [Test]
        public void Dragging_FollowsThePointer_AlongAnAxisTheGroundOrUpright()
        {
            var camera = Above;
            var origin = new float3(1, 1, 0);
            float2 On(float3 world)
            {
                Assert.IsTrue(Gizmo3D.TryProject(camera, Size, world, out var screen));
                return screen;
            }

            Near(new float3(2, 0, 0), Gizmo3D.Drag(camera, Size, origin, GizmoHandle.X, On(origin), On(origin + new float3(2, 0, 0)), false));
            Near(new float3(0, -1, 0), Gizmo3D.Drag(camera, Size, origin, GizmoHandle.Y, On(origin), On(origin - new float3(0, 1, 0)), false));
            Near(new float3(0, 0, 3), Gizmo3D.Drag(camera, Size, origin, GizmoHandle.Z, On(origin), On(origin + new float3(0, 0, 3)), false));
            Near(new float3(1, 0, -2), Gizmo3D.Drag(camera, Size, origin, GizmoHandle.Both, On(origin), On(origin + new float3(1, 0, -2)), false));
            var lifted = Gizmo3D.Drag(camera, Size, origin, GizmoHandle.Both, On(origin), On(origin + new float3(0, 2, 0)), true);
            Near(new float3(0, 2, 0), lifted, 0.05f);
        }

        [Test]
        public void ALevelLook_StillDragsFreely_AcrossTheView()
        {
            var moved = Gizmo3D.Drag(Front, Size, 0, GizmoHandle.Both, new float2(400, 300), new float2(500, 300), false);
            Assert.Greater(moved.x, 0.5f);
            Assert.AreEqual(0, moved.y, 1e-3f);
            // Along an axis that points at the camera a pointer says nothing.
            Near(0, Gizmo3D.Drag(Front, Size, 0, GizmoHandle.Z, new float2(400, 300), new float2(400, 300), false));
        }

        [Test]
        public void AnArea_SelectsWhatHasItsMiddleInside()
        {
            var document = Scene(@"
                { ""components"": { ""flint3d.position"": {} } },
                { ""components"": { ""flint3d.position"": { ""Value"": [3, 0, 0] } } },
                { ""components"": { ""flint3d.position"": { ""Value"": [0, 0, -30] } } }");
            var ids = document.Entities.Select(e => e.Id).ToArray();

            CollectionAssert.AreEqual(new[] { ids[0] }, SceneSpace.PickArea(document, Front, Size, new float2(350, 250), new float2(450, 350), null));
            CollectionAssert.AreEqual(new[] { ids[0], ids[1] }, SceneSpace.PickArea(document, Front, Size, 0, Size, null));
            CollectionAssert.AreEqual(new[] { ids[1] }, SceneSpace.PickArea(document, Front, Size, 0, Size, id => id == ids[0]));
        }

        [Test]
        public void Moving_SnapsTheLeader_MovesThePreviousPlaceTooAndIsOneUndoStep()
        {
            var document = Scene(Two + @", { ""components"": { ""flint3d.position"": { ""Value"": [5, 0, 0] } } }");
            var before = document.ToJson();
            var ids = document.Entities.Select(e => e.Id).ToArray();

            using (var move = new SpaceTransform(document, ids))
            {
                move.Move(new float3(0.4f, 0, 0), 1);
                move.Move(new float3(1.2f, 0, 0.6f), 1);
            }

            SceneSpace.TryRead(document, ids[0], out var leader);
            Near(new float3(2, 2, 4), leader.Position);
            CollectionAssert.AreEqual(new[] { 2f, 2, 4 }, document.Get(ids[0], "flint3d.previous", "Position").AsVector(3));
            SceneSpace.TryRead(document, ids[3], out var follower);
            Near(new float3(6, 0, 1), follower.Position);
            Assert.IsNull(document.Get(ids[2], "flint3d.position", "Value"), "a flat entity stays flat");
            document.Undo();
            Assert.AreEqual(before, document.ToJson());
        }

        [Test]
        public void Turning_IsAboutTheUprightAxis_HoweverTheTurnIsWritten()
        {
            var document = Scene(Two + @", { ""components"": { ""flint3d.position"": {} } }");
            var ids = new[] { document.Entities[0].Id, document.Entities[1].Id, document.Entities[3].Id };
            SceneSpace.TryRead(document, ids[0], out var gem);
            SceneSpace.TryRead(document, ids[1], out var bare);

            using (var turn = new SpaceTransform(document, ids)) turn.Turn(math.radians(47), math.radians(15));

            var by = quaternion.RotateY(math.radians(45));
            CollectionAssert.AreEqual(new[] { 10f, 65, 30 }, document.Get(ids[0], "flint3d.rotation", "Value").AsVector(3));
            SceneSpace.TryRead(document, ids[0], out var gemAfter);
            Assert.Greater(math.abs(math.dot(math.mul(by, gem.Rotation).value, gemAfter.Rotation.value)), 0.99999f);
            SceneSpace.TryRead(document, ids[1], out var bareAfter);
            Assert.Greater(math.abs(math.dot(math.mul(by, bare.Rotation).value, bareAfter.Rotation.value)), 0.99999f);
            Assert.AreEqual(4, document.Get(ids[1], "flint3d.rotation", "Value").Items.Count, "four numbers stay four");
            CollectionAssert.AreEqual(new[] { 0f, 45, 0 }, document.Get(ids[2], "flint3d.rotation", "Value").AsVector(3), "a turn is added where there was none");
        }

        [Test]
        public void Scaling_MultipliesWhatWasThere()
        {
            var document = Scene(Two);
            var id = document.Entities[0].Id;

            using (var scale = new SpaceTransform(document, new[] { id }))
            {
                scale.Scale(new float3(3, 3, 3));
                scale.Scale(new float3(1.5f, 1, 0.5f));
            }

            CollectionAssert.AreEqual(new[] { 3f, 2, 1 }, document.Get(id, "flint3d.scale", "Value").AsVector(3));
            document.Undo();
            CollectionAssert.AreEqual(new[] { 2f, 2, 2 }, document.Get(id, "flint3d.scale", "Value").AsVector(3));
        }

        [Test]
        public void Scaling_AddsASizeWhereThereWasNone()
        {
            var document = Scene(Two);
            var id = document.Entities[1].Id;

            using (var scale = new SpaceTransform(document, new[] { id, document.Entities[2].Id })) scale.Scale(new float3(2, 1, 1));

            CollectionAssert.AreEqual(new[] { 2f, 1, 1 }, document.Get(id, "flint3d.scale", "Value").AsVector(3));
            Assert.IsNull(document.Find(document.Entities[2].Id).Component("flint3d.scale"), "a flat entity stays flat");
        }

        [Test]
        public void ComingBack_LeavesTheFileAsItWas_WhateverTheDragHadWritten()
        {
            var document = Scene(@"
                { ""components"": { ""flint3d.position"": {}, ""flint3d.rotation"": { ""Value"": [0, 5, 0] }, ""flint3d.scale"": { ""Value"": [2, 2, 2] } } },
                { ""components"": { ""flint3d.position"": {}, ""flint3d.rotation"": {}, ""flint3d.scale"": {} } },
                { ""components"": { ""flint3d.position"": {} } }");
            var before = document.ToJson();

            using (var change = new SpaceTransform(document, document.Entities.Select(e => e.Id)))
            {
                change.Turn(1, 0);
                change.Scale(2);
                Assert.AreNotEqual(before, document.ToJson());
                change.Turn(0, 0);
                change.Scale(1);
                change.Turn(0, 0);
                change.Scale(1);
            }

            Assert.AreEqual(before, document.ToJson());
        }

        [Test]
        public void ADragThatEndsWhereItBegan_ChangesNothing()
        {
            var document = Scene(Two);
            var ids = document.Entities.Select(e => e.Id).ToArray();

            using (var move = new SpaceTransform(document, ids))
            {
                move.Move(0, 1);
                move.Turn(0, 0);
                move.Scale(1);
            }

            Assert.IsFalse(document.CanUndo);
            using (var nothing = new SpaceTransform(document, new[] { ids[2] })) nothing.Move(1, 0);
            Assert.IsFalse(document.CanUndo);
        }
    }
}

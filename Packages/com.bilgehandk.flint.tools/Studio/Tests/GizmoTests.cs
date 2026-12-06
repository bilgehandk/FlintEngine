using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class GizmoTests
    {
        private static readonly float2 Origin = new float2(200, 200);

        private static SceneDocument Two()
        {
            var document = SceneDocument.Parse("{\"format\": \"flint.scene\", \"version\": 1, \"entities\": ["
                + "{\"name\": \"a\", \"components\": {\"flint.position\": {\"Value\": [1.3, 2.7]}, \"flint.sprite\": {\"Sprite\": \"stone\", \"Scale\": [2, 3]}}},"
                + "{\"name\": \"b\", \"components\": {\"flint.position\": {\"Value\": [5, 5]}}}]}", ComponentSchema.CreateStandard());
            return document;
        }

        private static int Id(SceneDocument document, string name) => document.Entities.Single(e => e.Name == name).Id;
        private static float[] Vector(SceneDocument d, string name, string key, string field) => d.Get(Id(d, name), key, field).AsVector(2);

        [TestCase(GizmoMode.Move, 250, 200, GizmoHandle.X)]
        [TestCase(GizmoMode.Move, 200, 140, GizmoHandle.Y)]
        [TestCase(GizmoMode.Move, 205, 196, GizmoHandle.Both)]
        [TestCase(GizmoMode.Move, 200, 260, GizmoHandle.None)]
        [TestCase(GizmoMode.Rotate, 260, 200, GizmoHandle.Ring)]
        [TestCase(GizmoMode.Rotate, 200, 200, GizmoHandle.None)]
        [TestCase(GizmoMode.Scale, 270, 202, GizmoHandle.X)]
        [TestCase(GizmoMode.Scale, 199, 130, GizmoHandle.Y)]
        [TestCase(GizmoMode.Scale, 196, 204, GizmoHandle.Both)]
        [TestCase(GizmoMode.None, 250, 200, GizmoHandle.None)]
        public void AHandle_IsFoundUnderThePointer(GizmoMode mode, float x, float y, GizmoHandle expected) =>
            Assert.AreEqual(expected, Gizmo.Hit(mode, Origin, new float2(x, y)));

        [Test]
        public void Rotating_TurnsWithThePointerAndSnapsInSteps()
        {
            var document = Two();
            using (var turn = new TransformSession(document, new[] { Id(document, "a"), Id(document, "b") }, GizmoMode.Rotate, GizmoHandle.Ring))
            {
                // From the right of the origin to above it on screen, which is a quarter turn counter clockwise.
                turn.Update(Origin, new float2(260, 200), new float2(200, 140), 0);
                Assert.AreEqual(math.PI / 2, (float)document.Get(Id(document, "a"), "flint.sprite", "Rotation").AsNumber(), 1e-4f);
                turn.Update(Origin, new float2(260, 200), new float2(259, 192), math.radians(15));
                Assert.AreEqual(math.radians(15), (float)document.Get(Id(document, "a"), "flint.sprite", "Rotation").AsNumber(), 1e-4f);
            }

            Assert.IsNull(document.Entities.Single(e => e.Name == "b").Components.FirstOrDefault(c => c.Key == "flint.sprite"),
                "an entity without a sprite has nothing to turn");
            document.Undo();
            Assert.AreEqual(0, (float)document.Get(Id(document, "a"), "flint.sprite", "Rotation").AsNumber());
            Assert.IsFalse(document.CanUndo, "the whole drag is one step");
        }

        [TestCase(GizmoHandle.X, 340, 200, 4f, 3f)]
        [TestCase(GizmoHandle.Y, 200, 165, 2f, 1.5f)]
        [TestCase(GizmoHandle.Both, 200, 130, 4f, 6f)]
        public void Scaling_GrowsAsFarAsThePointerWent(GizmoHandle handle, float x, float y, float scaleX, float scaleY)
        {
            var document = Two();
            var from = handle == GizmoHandle.X ? new float2(270, 200) : handle == GizmoHandle.Y ? new float2(200, 130) : new float2(235, 200);

            using (var grow = new TransformSession(document, new[] { Id(document, "a") }, GizmoMode.Scale, handle))
                grow.Update(Origin, from, new float2(x, y), 0);

            CollectionAssert.AreEqual(new[] { scaleX, scaleY }, Vector(document, "a", "flint.sprite", "Scale"));
        }

        [Test]
        public void Scaling_FromTheOriginItself_ChangesNothing()
        {
            var document = Two();

            using (var grow = new TransformSession(document, new[] { Id(document, "a") }, GizmoMode.Scale, GizmoHandle.X))
                grow.Update(Origin, Origin, new float2(300, 200), 0);

            CollectionAssert.AreEqual(new[] { 2f, 3f }, Vector(document, "a", "flint.sprite", "Scale"));
        }

        [Test]
        public void MovingAlongOneAxis_LeavesTheOtherUnsnapped()
        {
            var document = Two();

            using (var drag = new DragSession(document, new[] { Id(document, "a") }))
                drag.MoveBy(new float2(1, 0), 0.5f);

            CollectionAssert.AreEqual(new[] { 2.5f, 2.7f }, Vector(document, "a", "flint.position", "Value"));
        }

        [Test]
        public void ATiltedSprite_IsPickedAndDrawnAtItsShortenedSize()
        {
            var document = Two();
            document.Change("Tilt", edit =>
            {
                edit.AddComponent(Id(document, "a"), "flint.tilt");
                edit.Set(Id(document, "a"), "flint.tilt", "Angles", SceneValue.Vector(0, math.radians(60)));
            });

            Assert.IsTrue(ScenePicker.TryReadSprite(document, Id(document, "a"), out _, out var sprite, out _));

            Assert.AreEqual(1, sprite.Scale.x, 1e-5f);
            Assert.AreEqual(3, sprite.Scale.y, 1e-5f);
        }

        [Test]
        public void ASpriteTurnedAway_IsReadWithItsBack_NotMirrored()
        {
            var document = Two();
            document.Change("Turn over", edit =>
            {
                edit.AddComponent(Id(document, "a"), "flint.tilt");
                edit.Set(Id(document, "a"), "flint.tilt", "Angles", SceneValue.Vector(0, math.PI));
            });
            Assert.IsTrue(ScenePicker.TryReadSprite(document, Id(document, "a"), out var front, out var mirrored, out _));
            Assert.Less(mirrored.Scale.x, 0, "without a back the front shows mirrored");

            document.Change("Back", edit =>
            {
                edit.AddComponent(Id(document, "a"), "flint.back");
                edit.Set(Id(document, "a"), "flint.back", "Sprite", SceneValue.Text("rear"));
            });

            Assert.IsTrue(ScenePicker.TryReadSprite(document, Id(document, "a"), out var name, out var sprite, out _));
            Assert.AreNotEqual(front, name);
            Assert.AreEqual("rear", name);
            Assert.AreEqual(-mirrored.Scale.x, sprite.Scale.x, 1e-5f);
        }
    }
}

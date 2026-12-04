using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    // Parents and children in a scene being edited: the file always shows children where the game will put them.
    public sealed class SceneHierarchyTests
    {
        private static StudioSession Session() => new StudioSession(SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""body"", ""components"": { ""flint.position"": { ""Value"": [2, 0] }, ""flint.sprite"": { ""Sprite"": ""a"" } } },
              { ""name"": ""hand"", ""components"": { ""flint.position"": { ""Value"": [3, 1] }, ""flint.sprite"": { ""Sprite"": ""a"" } } },
              { ""components"": { ""flint.position"": { ""Value"": [4, 1] } } } ] }", ComponentSchema.CreateStandard()));

        private static int Id(StudioSession s, int index) => s.Document.Entities[index].Id;

        private static int Named(StudioSession s, string name) => s.Document.Entities.First(e => e.Name == name).Id;

        private static void At(StudioSession s, int id, float x, float y)
        {
            var value = s.Document.Get(id, "flint.position", "Value").AsVector(2);
            Assert.AreEqual(x, value[0], 1e-4f);
            Assert.AreEqual(y, value[1], 1e-4f);
        }

        private static float[] Local(StudioSession s, int id) => s.Document.Get(id, "flint.child", "Position").AsVector(2);

        private static void Move(StudioSession s, int id, float x, float y) =>
            s.Document.Change("Move", edit => edit.Set(id, "flint.position", "Value", SceneValue.Vector(x, y)));

        [Test]
        public void Parenting_KeepsTheChildWhereItIs()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);

            s.SetParent(hand, body);

            At(s, hand, 3, 1);
            CollectionAssert.AreEqual(new[] { 1f, 1f }, Local(s, hand));
            Assert.AreEqual("body", s.Document.Get(hand, "flint.child", "Parent").AsText());
            s.Undo();
            Assert.IsNull(s.Document.Find(hand).Component("flint.child"));
        }

        [Test]
        public void MovingTheParent_MovesTheChildren_AndTheirChildren()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1), tip = Id(s, 2);
            s.SetParent(hand, body);
            s.SetParent(tip, hand);

            Move(s, body, 12, 5);

            At(s, hand, 13, 6);
            At(s, tip, 14, 6);
            s.Document.Compile();
        }

        [Test]
        public void TurningAndGrowingTheParent_PlacesTheChild()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);

            s.Document.Change("Turn", edit =>
            {
                edit.Set(body, "flint.sprite", "Rotation", SceneValue.Number(math.PI / 2));
                edit.Set(body, "flint.sprite", "Scale", SceneValue.Vector(2, 2));
            });

            At(s, hand, 0, 2);
            Assert.AreEqual(math.PI / 2, s.Document.Get(hand, "flint.sprite", "Rotation").AsNumber(), 1e-4);
            CollectionAssert.AreEqual(new[] { 2f, 2f }, s.Document.Get(hand, "flint.sprite", "Scale").AsVector(2));
        }

        [Test]
        public void MovingTheChild_ChangesItsLocalPlace()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);

            Move(s, hand, 2, 7);

            CollectionAssert.AreEqual(new[] { 0f, 7f }, Local(s, hand));
            At(s, hand, 2, 7);
        }

        [Test]
        public void MovingBothTogether_LeavesTheLocalPlace()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);
            s.Select(body, hand);

            s.Nudge(1, 1);

            At(s, hand, 4, 2);
            CollectionAssert.AreEqual(new[] { 1f, 1f }, Local(s, hand));
        }

        [Test]
        public void EditingTheLocalPlace_MovesTheChild()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);

            s.Document.Change("Offset", edit => edit.Set(hand, "flint.child", "Position", SceneValue.Vector(-1, 0)));

            At(s, hand, 1, 0);
        }

        [Test]
        public void ChoosingTheParentAsAField_KeepsThePlaceToo()
        {
            var s = Session();
            var hand = Id(s, 1);

            s.Document.Change("Parent", edit =>
            {
                edit.AddComponent(hand, "flint.child");
                edit.Set(hand, "flint.child", "Parent", SceneValue.Text("body"));
            });

            At(s, hand, 3, 1);
            CollectionAssert.AreEqual(new[] { 1f, 1f }, Local(s, hand));
        }

        [Test]
        public void RenamingTheParent_ChangesNothingElse()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);

            s.Rename(body, "torso");

            Assert.AreEqual("torso", s.Document.Get(hand, "flint.child", "Parent").AsText());
            At(s, hand, 3, 1);
        }

        [Test]
        public void AnUnnamedParent_GetsAName()
        {
            var s = Session();
            int hand = Id(s, 1), nameless = Id(s, 2);

            s.SetParent(hand, nameless);

            Assert.AreEqual("entity", s.Document.Find(nameless).Name);
            At(s, hand, 3, 1);
            s.Undo();
            Assert.AreEqual(string.Empty, s.Document.Find(nameless).Name, "one step");
        }

        [Test]
        public void Unparenting_KeepsTheChildWhereItIs()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);
            Move(s, body, 10, 10);

            s.SetParent(hand, -1);

            At(s, hand, 11, 11);
            Assert.IsNull(s.Document.Find(hand).Component("flint.child"));
        }

        [Test]
        public void ACycle_IsRefused()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);
            var before = s.Document.ToJson();

            Assert.Throws<FlintAssetException>(() => s.SetParent(body, hand));
            Assert.Throws<FlintAssetException>(() => s.SetParent(hand, hand));

            Assert.AreEqual(before, s.Document.ToJson());
        }

        [Test]
        public void DeletingTheParent_DeletesItsChildren()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1), tip = Id(s, 2);
            s.SetParent(hand, body);
            s.SetParent(tip, hand);
            s.Select(hand, body);

            s.DeleteSelection();

            Assert.AreEqual(0, s.Document.Entities.Count);
            s.Undo();
            Assert.AreEqual(3, s.Document.Entities.Count);
        }

        [Test]
        public void DuplicatingTheParent_CopiesTheSubtree()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);
            s.Select(body, hand);

            s.DuplicateSelection();

            Assert.AreEqual(5, s.Document.Entities.Count);
            var copy = Named(s, "hand 2");
            Assert.AreEqual("body 2", s.Document.Get(copy, "flint.child", "Parent").AsText());
            CollectionAssert.AreEqual(new[] { Named(s, "body 2") }, s.Selection.ToArray());
            Move(s, Named(s, "body 2"), 20, 0);
            At(s, copy, 21, 1);
            At(s, hand, 3, 1);
        }

        [Test]
        public void TheTree_ListsChildrenBelowTheirParents()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1), nameless = Id(s, 2);
            s.SetParent(body, nameless);
            s.SetParent(hand, body);

            var tree = SceneHierarchy.Tree(s.Document);

            CollectionAssert.AreEqual(new[] { nameless, body, hand }, tree.Select(n => n.Entity.Id).ToArray());
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, tree.Select(n => n.Depth).ToArray());
        }

        [Test]
        public void AStaleFile_IsPutRight_AndCountsAsUnsaved()
        {
            var document = SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""a"", ""components"": { ""flint.position"": { ""Value"": [2, 2] } } },
              { ""components"": { ""flint.position"": {}, ""flint.child"": { ""Parent"": ""a"", ""Position"": [1, 0] } } } ] }",
                ComponentSchema.CreateStandard());

            CollectionAssert.AreEqual(new[] { 3f, 2f }, document.Get(document.Entities[1].Id, "flint.position", "Value").AsVector(2));
            Assert.IsTrue(document.IsDirty);
            Assert.IsFalse(document.CanUndo);
        }

        private static ScenePose Pose(StudioSession s, int id, TimelineProperty property, float value)
        {
            var clip = s.AddTimeline(id);
            s.Timeline.SetKey(clip, property, 0, value);
            return s.Timeline.Pose(clip, 0);
        }

        private static float2 Drawn(StudioSession s, int id, ScenePose pose)
        {
            Assert.IsTrue(ScenePicker.TryReadSprite(s.Document, id, out _, out _, out var position, pose));
            return position;
        }

        [Test]
        public void APosedParent_CarriesItsChildren_InTheSceneView()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);

            var drawn = Drawn(s, hand, Pose(s, body, TimelineProperty.RotationZ, 90));

            Assert.AreEqual(1, drawn.x, 1e-4f);
            Assert.AreEqual(1, drawn.y, 1e-4f);
        }

        [Test]
        public void APosedChild_MovesWithinItsParent()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);
            s.Document.Change("Grow", edit => edit.Set(body, "flint.sprite", "Scale", SceneValue.Vector(2, 2)));

            var drawn = Drawn(s, hand, Pose(s, hand, TimelineProperty.PositionX, 1));

            // At (4, 2) after the parent grew, and one local unit further right.
            Assert.AreEqual(6, drawn.x, 1e-4f);
            Assert.AreEqual(2, drawn.y, 1e-4f);
        }

        [Test]
        public void RecordingAChild_WritesKeysInItsParentsFrame()
        {
            var s = Session();
            int body = Id(s, 0), hand = Id(s, 1);
            s.SetParent(hand, body);
            s.Document.Change("Mirror", edit => edit.Set(body, "flint.sprite", "Scale", SceneValue.Vector(-2, 2)));
            var clip = s.AddTimeline(hand);

            using (var record = new RecordSession(s.Timeline, clip, 0, GizmoMode.Move, GizmoHandle.Both, SceneHierarchy.ParentFrame(s.Document, hand)))
                record.Update(0, 0, 0, new float2(4, 2), 0);
            using (var record = new RecordSession(s.Timeline, clip, 0, GizmoMode.Rotate, GizmoHandle.Ring, SceneHierarchy.ParentFrame(s.Document, hand)))
                record.Update(0, new float2(10, 0), new float2(0, -10), 0, 0);

            Assert.AreEqual(-2, s.Timeline.ValueAt(clip, TimelineProperty.PositionX, 0), 1e-4f);
            Assert.AreEqual(1, s.Timeline.ValueAt(clip, TimelineProperty.PositionY, 0), 1e-4f);
            Assert.AreEqual(-90, s.Timeline.ValueAt(clip, TimelineProperty.RotationZ, 0), 1e-3f);
        }
    }
}

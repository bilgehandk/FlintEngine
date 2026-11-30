using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class SceneViewportTests
    {
        private static SceneViewport View() => new SceneViewport { Center = new float2(2, 1), HalfHeight = 5, Size = new float2(800, 400) };

        private static void Near(float2 expected, float2 actual) => Assert.AreEqual(0, math.distance(expected, actual), 1e-4f, actual.ToString());

        [Test]
        public void ScreenAndWorld_AreInverse_WithTheOriginAtTheTopLeft()
        {
            var view = View();
            Near(new float2(2, 1), view.ScreenToWorld(new float2(400, 200)));
            Near(new float2(-8, 6), view.ScreenToWorld(float2.zero));
            Near(new float2(12, -4), view.ScreenToWorld(new float2(800, 400)));
            Near(new float2(37, 55), view.WorldToScreen(view.ScreenToWorld(new float2(37, 55))));
            Assert.AreEqual(40, view.PixelsPerUnit, 1e-4f);
        }

        [Test]
        public void Zoom_KeepsThePointUnderTheCursor_AndHasLimits()
        {
            var view = View();
            var cursor = new float2(100, 300);
            var before = view.ScreenToWorld(cursor);
            view.ZoomAt(cursor, 0.5f);
            Assert.AreEqual(2.5f, view.HalfHeight, 1e-4f);
            Near(before, view.ScreenToWorld(cursor));
            view.ZoomAt(cursor, 1e-9f);
            Assert.AreEqual(SceneViewport.MinHalfHeight, view.HalfHeight);
            view.ZoomAt(cursor, 1e9f);
            Assert.AreEqual(SceneViewport.MaxHalfHeight, view.HalfHeight);
            view.ZoomAt(cursor, float.NaN);
            Assert.AreEqual(SceneViewport.MaxHalfHeight, view.HalfHeight);
        }

        [Test]
        public void Pan_MovesTheWorldWithThePointer()
        {
            var view = View();
            var grabbed = view.ScreenToWorld(new float2(10, 10));
            view.Pan(new float2(80, -40));
            Near(grabbed, view.ScreenToWorld(new float2(90, -30)));
        }

        [Test]
        public void Frame_ShowsARectangleWhole()
        {
            var view = View();
            view.Frame(new Rect2D(new float2(0, 0), new float2(40, 4)), margin: 1);
            Near(new float2(20, 2), view.Center);
            Assert.AreEqual(10, view.HalfHeight, 1e-4f, "limited by the width: 40 units over an aspect of 2");
            view.Frame(new Rect2D(3, 3), margin: 1);
            Near(3, view.Center);
            Assert.Greater(view.HalfHeight, 0);
        }

        [TestCase(1.26f, -1.26f, 0.5f, 1.5f, -1.5f)]
        [TestCase(1.24f, 0.74f, 0.5f, 1f, 0.5f)]
        [TestCase(1.24f, 0.74f, 0f, 1.24f, 0.74f)]
        public void Snap_RoundsToTheStep(float x, float y, float step, float ex, float ey)
        {
            Near(new float2(ex, ey), SceneViewport.Snap(new float2(x, y), step));
        }

        // back (layer 0), front (layer 1) overlapping at the origin; marker has a position but no sprite.
        private static SceneDocument Scene()
        {
            return SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""front"", ""components"": { ""flint.position"": { ""Value"": [0.5, 0] }, ""flint.sprite"": { ""Sprite"": ""box"", ""Layer"": 1 } } },
              { ""name"": ""back"", ""components"": { ""flint.position"": { ""Value"": [0, 0] }, ""flint.previous-position"": {}, ""flint.sprite"": { ""Sprite"": ""box"", ""Scale"": 2 } } },
              { ""name"": ""marker"", ""components"": { ""flint.position"": { ""Value"": [10, 0] } } },
              { ""name"": ""nowhere"" } ] }", ComponentSchema.CreateStandard());
        }

        private static SpriteInfo? Sprites(string name) =>
            name == "box" ? new SpriteInfo { Size = 1, Pivot = 0.5f } : (SpriteInfo?)null;

        private static string Name(SceneDocument document, int id) => document.Find(id)?.Name;

        [TestCase(0f, 0f, "front")]
        [TestCase(-0.9f, 0f, "back")]
        [TestCase(10.1f, 0.1f, "marker")]
        [TestCase(5f, 5f, null)]
        public void Pick_ReturnsWhatIsDrawnOnTop(float x, float y, string expected)
        {
            var document = Scene();
            Assert.AreEqual(expected, Name(document, ScenePicker.Pick(document, Sprites, new float2(x, y), 0.25f)));
        }

        [Test]
        public void Pick_FollowsRotationAndScale()
        {
            var document = Scene();
            var back = document.Entities[1].Id;
            document.Change("Stretch", e =>
            {
                e.Set(back, "flint.sprite", "Scale", SceneValue.Vector(6, 0.2f));
                e.Set(back, "flint.sprite", "Rotation", SceneValue.Number(math.PI / 2));
            });
            Assert.AreEqual(back, ScenePicker.Pick(document, Sprites, new float2(0, 2.5f), 0.1f));
            Assert.AreEqual(-1, ScenePicker.Pick(document, Sprites, new float2(-2.5f, 0), 0.1f));
        }

        [Test]
        public void PickArea_ReturnsEverythingItTouches()
        {
            var document = Scene();
            var names = ScenePicker.PickArea(document, Sprites, new Rect2D(new float2(-5, -5), new float2(5, 5)), 0.25f)
                .Select(id => Name(document, id)).ToArray();
            CollectionAssert.AreEquivalent(new[] { "front", "back" }, names);
            Assert.AreEqual(3, ScenePicker.PickArea(document, Sprites, new Rect2D(-100, 100), 0.25f).Count);
        }

        [Test]
        public void Drag_MovesTheSelectionTogether_SnapsTheFirst_AndUndoesAtOnce()
        {
            var document = Scene();
            var original = document.ToJson();
            var front = document.Entities[0].Id;
            var back = document.Entities[1].Id;
            var nowhere = document.Entities[3].Id;
            using (var drag = new DragSession(document, new[] { front, back, nowhere }))
            {
                drag.MoveBy(new float2(0.3f, 0.2f), 0);
                drag.MoveBy(new float2(1.1f, 0.9f), 1);
            }

            // front snaps from (1.6, 0.9) to (2, 1); back moves by the same (1.5, 1).
            CollectionAssert.AreEqual(new[] { 2f, 1f }, document.Get(front, "flint.position", "Value").AsVector(2));
            CollectionAssert.AreEqual(new[] { 1.5f, 1f }, document.Get(back, "flint.position", "Value").AsVector(2));
            CollectionAssert.AreEqual(new[] { 1.5f, 1f }, document.Get(back, "flint.previous-position", "Value").AsVector(2),
                "the snapshot moves along, so nothing slides in on the first frame");
            Assert.IsNull(document.Find(nowhere).Component("flint.position"));
            document.Undo();
            Assert.AreEqual(original, document.ToJson());
            Assert.IsFalse(document.CanUndo);
        }

        [Test]
        public void Drag_WithoutMovement_RecordsNothing()
        {
            var document = Scene();
            using (var drag = new DragSession(document, new[] { document.Entities[0].Id })) drag.MoveBy(0, 0);
            Assert.IsFalse(document.CanUndo);
        }
    }
}

using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Flint.Host;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using Object = UnityEngine.Object;
using TimelineProperty = Flint.Core.TimelineProperty;

namespace Flint.Studio.Tests
{
    // The real window, driven like a user would. Needs a graphics device: tools/test.sh playmode runs it.
    public sealed class StudioWindowTests
    {
        private const string Scene = "Temp/FlintStudioWindow.scene.json";
        private const string Text = "{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": [\n"
            + "    {\"name\": \"left\", \"components\": {\"flint.position\": {\"Value\": [-4, 0]}, \"flint.sprite\": {\"Sprite\": \"stone\", \"Scale\": 16}}},\n"
            + "    {\"name\": \"right\", \"components\": {\"flint.position\": {\"Value\": [4, 0]}, \"flint.sprite\": {\"Sprite\": \"stone\", \"Scale\": 16}, \"flint.collider\": {}}},\n"
            + "    {\"name\": \"mark\", \"components\": {\"flint.position\": {\"Value\": [0, 4]}}}\n  ]\n}\n";

        private StudioWindow window;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            File.WriteAllText(Scene, Text);
            window = ScriptableObject.CreateInstance<StudioWindow>();
            Set("scenePath", Scene);
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 20 && (window.Session == null || float.IsNaN(View.contentRect.width) || View.contentRect.width < 2); i++) yield return null;
            for (var i = 0; i < 5; i++) yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null)
            {
                window.DiscardChanges();
                while (window.Session != null && window.Session.CanUndo) window.Session.Undo();
                window.Close();
                window = null;
            }

            File.Delete(Scene);
            File.Delete(StudioSession.TilesPathOf(Scene));
            File.Delete(StudioSession.TimelinePathOf(Scene));
        }

        private object Get(string field) => typeof(StudioWindow).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
        private void Set(string field, object value) => typeof(StudioWindow).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(window, value);
        private SceneViewPanel View => (SceneViewPanel)Get("scene");
        private string Status => ((Label)Get("status")).text;
        private int Id(string name) => window.Session.Document.Entities.Single(e => e.Name == name).Id;
        private void Run(string command) => window.CreateCommands().Single(c => c.Name == command).Run();

        private Vector2 OnScreen(float2 world)
        {
            var local = View.Viewport.WorldToScreen(world);
            return View.worldBound.position + new Vector2(local.x, local.y);
        }

        private void Mouse(EventType type, Vector2 at, int button = 0, EventModifiers modifiers = EventModifiers.None)
        {
            if (type == EventType.MouseDown) TestPointer.ReleaseButtons(window);
            window.SendEvent(new Event { type = type, mousePosition = at, button = button, clickCount = 1, modifiers = modifiers });
        }

        private void Key(KeyCode key, EventModifiers modifiers = EventModifiers.None) =>
            window.SendEvent(new Event { type = EventType.KeyDown, keyCode = key, modifiers = modifiers });

        private TimelinePanel Animator => (TimelinePanel)Get("timeline");

        private static void Click(Button button)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator Assets_CanBeNarrowedToEveryKind_AndTablesOpenInTheirEditor()
        {
            yield return Open();

            var kinds = window.rootVisualElement.Q<DropdownField>("asset-kind").choices;

            CollectionAssert.AreEqual(new[] { "All" }.Concat(System.Enum.GetNames(typeof(AssetKind))), kinds);
            Assert.IsTrue(window.CreateCommands().Any(c => c.Name == "Open table editor"));
        }

        [UnityTest]
        public IEnumerator Menus_HoldEveryCommand_AndOpen()
        {
            yield return Open();
            var commands = window.CreateCommands().Select(c => c.Name).ToList();

            var listed = StudioMenus.All.SelectMany(m => m.Commands(commands)).Where(n => n != null).ToList();

            CollectionAssert.AreEquivalent(commands, listed, "every command is in exactly one menu");
            CollectionAssert.IsSubsetOf(StudioMenus.Entity.Where(n => n != null), commands);
            var bar = window.rootVisualElement.Q("menu-bar");
            CollectionAssert.AreEqual(StudioMenus.All.Select(m => m.Title), bar.Query<Button>().ToList().Select(b => b.text));
            Assert.IsNotNull(bar.Q<Button>("menu-edit"));
        }

        [UnityTest]
        public IEnumerator TheHierarchy_HidesAnEntityWithItsEye_AndSavesItAsAPrefab()
        {
            yield return Open();
            var left = Id("left");
            for (var i = 0; i < 3; i++) yield return null;

            Click(window.rootVisualElement.Q<Button>("eye-" + left));

            Assert.IsTrue(window.Session.IsHidden(left));
            window.Run("Show all hidden");
            Assert.IsFalse(window.Session.IsHidden(left));
            window.Session.Select(left);
            window.Run("Hide selection");
            Assert.IsTrue(window.Session.IsHidden(left));

            window.Run("Save as prefab");

            var prefab = window.Session.PrefabPath(left, "Assets/Game/Source");
            Assert.IsTrue(File.Exists(prefab), prefab);
            var before = window.Session.Document.Entities.Count;
            window.PlacePrefab(prefab, new float2(3, 3));
            Assert.AreEqual(before + 1, window.Session.Document.Entities.Count);
            File.Delete(prefab);
            if (File.Exists(prefab + ".meta")) File.Delete(prefab + ".meta");
        }

        [UnityTest]
        public IEnumerator APlacedPrefab_IsLinked_AndTheInspectorRevertsRestoresAndUnpacksIt()
        {
            yield return Open();
            var left = Id("left");
            window.Session.Select(left);
            window.Run("Save as prefab");
            var prefab = window.Session.PrefabPath(left, "Assets/Game/Source");
            try
            {
                Assert.AreEqual("left", window.Session.Document.Find(left).Prefab, "what it was made from is its first copy");
                window.PlacePrefab(prefab, new float2(3, 3));
                var placed = window.Session.Selection.Single();
                var inspector = window.rootVisualElement.Q<InspectorPanel>();
                for (var i = 0; i < 3; i++) yield return null;
                StringAssert.Contains("left", inspector.Q<Label>("prefab-name").text);
                var panel = window.rootVisualElement.Q<HierarchyPanel>();
                Assert.IsTrue(panel.Query<VisualElement>(className: "prefab-instance").ToList().Any(r => (int)r.userData == placed));

                File.WriteAllText(prefab, File.ReadAllText(prefab).Replace("\"flint.sprite\"", "\"flint.velocity\": {}, \"flint.sprite\""));
                typeof(StudioWindow).GetMethod("OnFocus", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(window, null);
                Assert.IsNotNull(window.Session.Document.Find(placed).Component("flint.velocity"), "the file changed outside");
                window.Session.Document.Change("Remove velocity", edit => edit.RemoveComponent(placed, "flint.velocity"));
                window.Session.ApplyToPrefab(placed);

                window.Session.Document.Change("Remove", edit => edit.RemoveComponent(placed, "flint.sprite"));
                for (var i = 0; i < 3; i++) yield return null;
                Click(inspector.Q<Button>("restore-flint.sprite"));
                Assert.IsNotNull(window.Session.Document.Find(placed).Component("flint.sprite"));

                window.Session.Document.Change("Add", edit => edit.AddComponent(placed, "flint.velocity"));
                for (var i = 0; i < 3; i++) yield return null;
                Click(inspector.Q<Button>("prefab-apply"));
                Assert.IsNotNull(window.Session.Document.Find(left).Component("flint.velocity"), "the other copy follows");

                window.Session.Document.Change("Add", edit => edit.AddComponent(placed, "flint.tilt"));
                for (var i = 0; i < 3; i++) yield return null;
                Click(inspector.Q<Button>("prefab-revert"));
                Assert.IsNull(window.Session.Document.Find(placed).Component("flint.tilt"));

                for (var i = 0; i < 3; i++) yield return null;
                Click(inspector.Q<Button>("prefab-unpack"));
                Assert.IsNull(window.Session.Document.Find(placed).Prefab);
                for (var i = 0; i < 3; i++) yield return null;
                Assert.IsNull(inspector.Q<Label>("prefab-name"));
            }
            finally
            {
                File.Delete(prefab);
                if (File.Exists(prefab + ".meta")) File.Delete(prefab + ".meta");
            }
        }

        [UnityTest]
        public IEnumerator ASheetThatDoesNotFitTheCellSize_SaysWhy()
        {
            yield return Open();
            var sheet = new Texture2D(10, 10);
            File.WriteAllBytes("Temp/FlintSheet.png", sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            window.rootVisualElement.Q<IntegerField>("slice-width").value = 3;

            window.SliceSheet("Temp/FlintSheet.png");

            StringAssert.Contains("not a whole number", ((Label)Get("status")).text);
            File.Delete("Temp/FlintSheet.png");
        }

        [UnityTest]
        public IEnumerator Animator_KeysTheSelectedEntity_ShowsThePose_AndSavesIt()
        {
            yield return Open();
            Run("Show animation");
            window.Session.Select(Id("left"));
            yield return null;
            Assert.IsNull(Animator.Pose, "nothing to show without a clip");

            Click(Animator.Q<Button>("timeline-new"));
            yield return null;

            Assert.AreEqual(1, window.Session.Timeline.Clips.Count);
            Assert.AreEqual("left", window.Session.Timeline.Clips[0].Entity);
            Assert.AreEqual(0, Animator.Clip);

            Animator.Seek(0);
            Click(Animator.Q<Button>("key-add-position.x"));
            Animator.Seek(1);
            Animator.Q<FloatField>("key-value-position.x").value = 4;
            Animator.Q<FloatField>("key-value-rotation.y").value = 60;
            yield return null;

            var keys = window.Session.Timeline.Clips[0].Keys(TimelineProperty.PositionX);
            CollectionAssert.AreEqual(new[] { 0f, 4f }, keys.Select(k => k.Value));
            Animator.Seek(0.5f);
            Assert.AreEqual(2, Animator.Q<FloatField>("key-value-position.x").value, 1e-3f);
            Assert.IsTrue(ScenePicker.TryReadSprite(window.Session.Document, Id("left"), out _, out _, out var posed, Animator.Pose));
            Assert.AreEqual(-2, posed.x, 1e-3f);
            Assert.AreEqual(-4, window.Session.Document.Get(Id("left"), "flint.position", "Value").AsVector(2)[0], "the scene stays");

            Run("Save");
            Assert.IsTrue(File.Exists(StudioSession.TimelinePathOf(Scene)));
            Run("Show assets");
            Assert.IsNull(Animator.Pose, "a hidden animator poses nothing");
        }

        [UnityTest]
        public IEnumerator Animator_CurveView_DragsKeysAndHandles()
        {
            yield return Open();
            Run("Show animation");
            window.Session.Select(Id("left"));
            window.Session.AddTimeline(Id("left"));
            window.Session.Timeline.SetKey(0, TimelineProperty.RotationZ, 0, 0);
            window.Session.Timeline.SetKey(0, TimelineProperty.RotationZ, 1, 90);
            for (var i = 0; i < 4; i++) yield return null;
            var lane = Animator.Q<TimelineLane>("lane-rotation.z");
            lane.Down(lane.At(0), 1, false);
            lane.Up();

            Animator.Q<Toggle>("timeline-curve").value = true;
            for (var i = 0; i < 4; i++) yield return null;
            var view = Animator.Q<CurveView>("curve-view");
            Assert.AreEqual(DisplayStyle.Flex, view.resolvedStyle.display);
            Assert.AreEqual(DisplayStyle.None, lane.parent.resolvedStyle.display, "the curve takes the place of the rows");

            var before = window.Session.Timeline.Clips[0].Keys(TimelineProperty.RotationZ)[0];
            var handle = view.HandlePoint(0);
            view.Down(handle, false);
            view.Drag(handle + new Vector2(20, -30), false);
            view.Up();
            var key = window.Session.Timeline.Clips[0].Keys(TimelineProperty.RotationZ)[0];
            Assert.AreEqual(Core.Ease.Curve, key.Ease);
            Assert.Greater(key.Curve.x, 0.333f);
            Assert.Greater(key.Curve.y, 0.333f, "up is a larger value");
            window.Session.Undo();
            Assert.AreEqual(before.Ease, window.Session.Timeline.Clips[0].Keys(TimelineProperty.RotationZ)[0].Ease, "one drag, one step");

            for (var i = 0; i < 2; i++) yield return null;
            view.Down(view.PointOf(1, 90), false);
            view.Drag(view.PointOf(0.5f, 45), false);
            view.Up();
            var moved = window.Session.Timeline.Clips[0].Keys(TimelineProperty.RotationZ)[1];
            Assert.AreEqual(0.5f, moved.Time, 1e-3f);
            Assert.AreEqual(45, moved.Value, 1.5f);
            Assert.AreEqual((TimelineProperty.RotationZ, 1), Animator.Key);

            Animator.Q<Toggle>("timeline-curve").value = false;
            for (var i = 0; i < 2; i++) yield return null;
            Assert.AreEqual(DisplayStyle.Flex, lane.parent.resolvedStyle.display);
        }

        [UnityTest]
        public IEnumerator Animator_EventLane_AddsNamesMovesAndRemovesEvents()
        {
            yield return Open();
            Run("Show animation");
            window.Session.Select(Id("left"));
            window.Session.AddTimeline(Id("left"));
            for (var i = 0; i < 4; i++) yield return null;
            var lane = Animator.Q<TimelineLane>("lane-events");

            lane.Down(lane.At(0.25f), 2, false);
            lane.Up();
            Assert.AreEqual("event", window.Session.Timeline.Clips[0].Events.Single().Name);
            Animator.Q<TextField>("timeline-event").value = "hit";
            Assert.AreEqual("hit", window.Session.Timeline.Clips[0].Events[0].Name);

            lane.Down(lane.At(0.25f), 1, false);
            lane.Drag(lane.At(0.75f), false);
            lane.Up();
            Assert.AreEqual(0.75f, window.Session.Timeline.Clips[0].Events[0].Time, 1e-3f);
            Click(Animator.Q<Button>("timeline-remove-key"));
            Assert.IsEmpty(window.Session.Timeline.Clips[0].Events);
        }

        [UnityTest]
        public IEnumerator Animator_LanesDragKeys_AndPlayingMovesThePlayhead()
        {
            yield return Open();
            Run("Show animation");
            window.Session.Select(Id("left"));
            window.Session.AddTimeline(Id("left"));
            window.Session.Timeline.SetKey(0, TimelineProperty.Alpha, 0, 1);
            for (var i = 0; i < 4; i++) yield return null;
            var lane = Animator.Q<TimelineLane>("lane-alpha");

            lane.Down(lane.At(0), 1, false);
            Assert.AreEqual((TimelineProperty.Alpha, 0), Animator.Key);
            lane.Drag(lane.At(0.52f), false);
            lane.Drag(lane.At(0.74f), false);
            lane.Up();
            Assert.AreEqual(0.75f, window.Session.Timeline.Clips[0].Keys(TimelineProperty.Alpha)[0].Time, 1e-3f);
            Animator.Q<DropdownField>("timeline-ease").value = "step";
            Assert.AreEqual(Core.Ease.Step, window.Session.Timeline.Clips[0].Keys(TimelineProperty.Alpha)[0].Ease);

            lane.Down(lane.At(0.25f), 2, false);
            lane.Up();
            Assert.AreEqual(2, window.Session.Timeline.Clips[0].Keys(TimelineProperty.Alpha).Count);
            Click(Animator.Q<Button>("timeline-remove-key"));
            Assert.AreEqual(1, window.Session.Timeline.Clips[0].Keys(TimelineProperty.Alpha).Count);

            var ruler = Animator.Q<TimelineLane>("timeline-ruler");
            ruler.Down(ruler.At(0.5f), 1, false);
            ruler.Up();
            Assert.AreEqual(0.5f, Animator.Head, 1e-3f);
            Animator.Advance(0.75f);
            Assert.AreEqual(0.25f, Animator.Head, 1e-3f, "a looping clip starts over");
            Animator.Playing = true;
            Assert.IsTrue(Animator.Playing);
            var start = Animator.Head;
            var deadline = Time.realtimeSinceStartup + 5;
            while (Animator.Head == start && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.AreNotEqual(start, Animator.Head);
            Run("Show console");
            Assert.IsFalse(Animator.Playing);
        }

        [UnityTest]
        public IEnumerator Animator_Recording_TurnsADragIntoKeys()
        {
            yield return Open();
            Run("Show animation");
            window.Session.Select(Id("left"));
            window.Session.AddTimeline(Id("left"));
            Run("Tool: Move");
            Animator.Recording = true;
            Animator.Seek(0.5f);
            for (var i = 0; i < 4; i++) yield return null;

            var from = OnScreen(new float2(-4, 0));
            Mouse(EventType.MouseDown, from);
            Mouse(EventType.MouseDrag, from + new Vector2(80, 0));
            Mouse(EventType.MouseUp, from + new Vector2(80, 0));

            var keys = window.Session.Timeline.Clips[0].Keys(TimelineProperty.PositionX);
            Assert.AreEqual(1, keys.Count);
            Assert.AreEqual(80 / View.Viewport.PixelsPerUnit, keys[0].Value, 0.05f);
            Assert.AreEqual(-4, window.Session.Document.Get(Id("left"), "flint.position", "Value").AsVector(2)[0], "recording leaves the scene alone");
        }

        [UnityTest]
        public IEnumerator Console_ListsWhatTheEditorSaid_AndWhatWasLogged()
        {
            yield return Open();
            Run("Show console");
            Debug.LogWarning("flint console check");
            Run("Save");
            for (var i = 0; i < 4; i++) yield return null;

            var log = (ConsoleLog)Get("log");
            Assert.IsTrue(log.Entries.Any(e => e.Level == ConsoleLevel.Warning && e.Message == "flint console check"));
            Assert.IsTrue(log.Entries.Any(e => e.Message.StartsWith("Saved ")));
            var panel = (ConsolePanel)Get("console");
            var list = panel.Q<ListView>("console-list");
            Assert.AreEqual(log.Entries.Count, list.itemsSource.Count);
            panel.Q<Toggle>("console-info").value = false;
            Assert.Less(list.itemsSource.Count, log.Entries.Count);
            list.SetSelection(list.itemsSource.Cast<ConsoleEntry>().ToList().FindIndex(e => e.Message == "flint console check"));
            StringAssert.Contains("flint console check", panel.Q<Label>("console-detail").text);
            Click(panel.Q<Button>("console-clear"));
            for (var i = 0; i < 3; i++) yield return null;
            Assert.AreEqual(0, list.itemsSource.Count);
        }

        [UnityTest]
        public IEnumerator TheHierarchy_ParentsByDragging_AndShowsTheTree()
        {
            yield return Open();
            for (var i = 0; i < 3; i++) yield return null;
            int left = Id("left"), right = Id("right");
            var panel = window.rootVisualElement.Q<HierarchyPanel>();
            VisualElement Row(int id) => panel.Query<VisualElement>(className: "entity-row").ToList().Single(r => (int)r.userData == id);
            var empty = panel.Q<ListView>().worldBound.max - new Vector2(20, 8);

            Mouse(EventType.MouseDown, Row(left).worldBound.center);
            Mouse(EventType.MouseDrag, Row(right).worldBound.center);
            Mouse(EventType.MouseUp, Row(right).worldBound.center);
            for (var i = 0; i < 3; i++) yield return null;

            Assert.AreEqual("right", window.Session.Document.Get(left, "flint.child", "Parent")?.AsText());
            var items = panel.Q<ListView>().itemsSource.Cast<SceneEntity>().Select(e => e.Id).ToList();
            Assert.AreEqual(items.IndexOf(right) + 1, items.IndexOf(left), "listed under its parent");
            Assert.Greater(Row(left).resolvedStyle.paddingLeft, Row(right).resolvedStyle.paddingLeft, "and set further in");

            Mouse(EventType.MouseDown, Row(left).worldBound.center);
            Mouse(EventType.MouseDrag, empty);
            Mouse(EventType.MouseUp, empty);
            for (var i = 0; i < 3; i++) yield return null;

            Assert.IsNull(window.Session.Document.Find(left).Component("flint.child"));
            window.Session.Select(left, right);
            Run("Parent selection");
            Assert.AreEqual("right", window.Session.Document.Get(left, "flint.child", "Parent")?.AsText());
            window.Session.Select(left);
            Run("Unparent");
            Assert.IsNull(window.Session.Document.Find(left).Component("flint.child"));
        }

        [UnityTest]
        public IEnumerator Window_OpensTheSceneFramed_AndListsIt()
        {
            yield return Open();
            Assert.AreEqual(3, window.Session.Document.Entities.Count);
            Assert.IsTrue(math.all(View.Viewport.View.Min < new float2(-4.5f, -0.5f) & View.Viewport.View.Max > new float2(4.5f, 4)));
            Assert.AreEqual(3, window.rootVisualElement.Q<HierarchyPanel>().Q<ListView>().itemsSource.Count);
            StringAssert.Contains("3 entities", ((Label)Get("statistics")).text);
            StringAssert.Contains("2 sprites in view", ((Label)Get("statistics")).text);
        }

        [UnityTest]
        public IEnumerator Gizmos_MoveAlongAnAxis_TurnAndScaleTheSelection()
        {
            yield return Open();
            var session = window.Session;
            var left = Id("left");
            session.Select(left);
            window.rootVisualElement.Q<SceneViewPanel>().Focus();
            Assert.AreEqual(0, View.SnapStep, "entities are placed freely unless snapping is chosen");
            float[] Field(string key, string field) => session.Document.Get(left, key, field).AsVector(2);
            Vector2 At(float x, float y) => OnScreen(new float2(Field("flint.position", "Value")[0], Field("flint.position", "Value")[1])) + new Vector2(x, y);
            void Drag(Vector2 from, Vector2 to)
            {
                Mouse(EventType.MouseDown, from);
                Mouse(EventType.MouseDrag, to);
                Mouse(EventType.MouseUp, to);
            }

            Key(KeyCode.W);
            Assert.AreEqual(SceneTool.Move, View.Tool);
            Drag(At(45, 0), At(45 + View.Viewport.PixelsPerUnit, 40));
            Assert.AreEqual(-3, Field("flint.position", "Value")[0], 0.05f);
            Assert.AreEqual(0, Field("flint.position", "Value")[1], "the horizontal arm moves only sideways");

            Key(KeyCode.E);
            Drag(At(Gizmo.Radius, 0), At(0, -Gizmo.Radius));
            Assert.AreEqual(math.PI / 2, (float)session.Document.Get(left, "flint.sprite", "Rotation").AsNumber(), 0.02f);

            Key(KeyCode.R);
            Drag(At(60, 0), At(30, 0));
            Assert.AreEqual(8, Field("flint.sprite", "Scale")[0], 0.5f);
            Assert.AreEqual(16, Field("flint.sprite", "Scale")[1]);
            CollectionAssert.AreEqual(new[] { left }, session.Selection, "using a handle keeps the selection");
        }

        [UnityTest]
        public IEnumerator Mouse_SelectsDragsAddsAndSelectsAreas()
        {
            yield return Open();
            var session = window.Session;
            Mouse(EventType.MouseDown, OnScreen(new float2(-4, 0)));
            Mouse(EventType.MouseUp, OnScreen(new float2(-4, 0)));
            CollectionAssert.AreEqual(new[] { Id("left") }, session.Selection);
            Assert.IsFalse(session.Document.CanUndo, "a click changes nothing");

            Mouse(EventType.MouseDown, OnScreen(new float2(-4, 0)));
            Mouse(EventType.MouseDrag, OnScreen(new float2(-3, 1)));
            Mouse(EventType.MouseDrag, OnScreen(new float2(-2, 2)));
            Mouse(EventType.MouseUp, OnScreen(new float2(-2, 2)));
            CollectionAssert.AreEqual(new[] { -2f, 2f }, session.Document.Get(Id("left"), "flint.position", "Value").AsVector(2));
            Assert.AreEqual("Move", session.Document.UndoName);
            session.Document.Undo();
            Assert.IsFalse(session.Document.CanUndo);

            Mouse(EventType.MouseDown, OnScreen(new float2(4, 0)), modifiers: EventModifiers.Shift);
            Mouse(EventType.MouseUp, OnScreen(new float2(4, 0)), modifiers: EventModifiers.Shift);
            Assert.AreEqual(2, session.Selection.Count);

            // Both points are outside every sprite; the stones are four units wide.
            Mouse(EventType.MouseDown, OnScreen(new float2(-6.4f, -3.5f)));
            Mouse(EventType.MouseDrag, OnScreen(new float2(6.4f, 5)));
            Mouse(EventType.MouseUp, OnScreen(new float2(6.4f, 5)));
            Assert.AreEqual(3, session.Selection.Count, "the area covers everything");
            Assert.IsFalse(session.Document.CanUndo, "selecting an area moves nothing");

            Mouse(EventType.MouseDown, OnScreen(new float2(0, -2)));
            Mouse(EventType.MouseUp, OnScreen(new float2(0, -2)));
            Assert.IsEmpty(session.Selection, "clicking nothing clears");
        }

        // UI Toolkit keeps which buttons are down for the whole editor. A press whose release it never saw, from another
        // window or from the machine's own mouse, would turn the next press into a mere movement.
        [UnityTest]
        public IEnumerator Mouse_Works_AfterAButtonWasLeftPressedElsewhere()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            var other = ScriptableObject.CreateInstance<StudioWindow>();
            Set(other, "scenePath", null);
            other.position = new Rect(10, 10, 1200, 700);
            other.Show();
            yield return null;
            yield return null;
            other.SendEvent(new Event { type = EventType.MouseDown, mousePosition = new Vector2(600, 300), button = 0, clickCount = 1 });
            other.DiscardChanges();
            other.Close();

            yield return Open();
            var before = View.Viewport.Center;
            var center = View.worldBound.center;
            Mouse(EventType.MouseDown, center, 1);
            Mouse(EventType.MouseDrag, center + new Vector2(80, 0), 1);
            Mouse(EventType.MouseUp, center + new Vector2(80, 0), 1);
            Assert.Less(View.Viewport.Center.x, before.x);
        }

        private static void Set(StudioWindow target, string field, object value) =>
            typeof(StudioWindow).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);

        [UnityTest]
        public IEnumerator Mouse_PansAndZooms()
        {
            yield return Open();
            var center = View.worldBound.center;
            var before = View.Viewport.Center;
            Mouse(EventType.MouseDown, center, 1);
            Mouse(EventType.MouseDrag, center + new Vector2(80, 0), 1);
            Mouse(EventType.MouseUp, center + new Vector2(80, 0), 1);
            Assert.Less(View.Viewport.Center.x, before.x);
            var height = View.Viewport.HalfHeight;
            window.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition = center, delta = new Vector2(0, -3) });
            Assert.Less(View.Viewport.HalfHeight, height);
        }

        [UnityTest]
        public IEnumerator Commands_EditTheScene_AndKeysRunThem()
        {
            yield return Open();
            var session = window.Session;
            Run("Add entity");
            Assert.AreEqual(4, session.Document.Entities.Count);
            Run("Duplicate");
            Assert.AreEqual(5, session.Document.Entities.Count);
            View.Focus();
            Key(KeyCode.Delete);
            Assert.AreEqual(4, session.Document.Entities.Count);
            Run("Undo");
            Run("Redo");
            Assert.AreEqual(4, session.Document.Entities.Count);

            session.Select(Id("left"));
            View.Focus();
            View.SnapStep = 0.5f;
            Key(KeyCode.RightArrow);
            Assert.AreEqual(-3.5f, session.Document.Get(Id("left"), "flint.position", "Value").AsVector(2)[0]);
            Key(KeyCode.LeftArrow);
            Key(KeyCode.UpArrow);
            Key(KeyCode.DownArrow);
            Key(KeyCode.F);
            Assert.AreEqual(-4, View.Viewport.Center.x, 0.01f);
            Key(KeyCode.F, EventModifiers.Shift);
            Assert.AreNotEqual(-4, View.Viewport.Center.x);
            Run("Select all entities");
            Assert.AreEqual(4, session.Selection.Count);
            Run("Reload sprites");
            yield return null;

            Run("Save");
            Assert.IsFalse(session.Document.IsDirty);
            Assert.AreEqual(session.Document.ToJson(), File.ReadAllText(Scene));
            Run("Reload scene from disk");
            Assert.AreNotSame(session, window.Session);
        }

        [UnityTest]
        public IEnumerator Inspector_EditsWriteTheDocument_AndRefusalsAreShown()
        {
            yield return Open();
            var session = window.Session;
            session.Select(Id("right"));
            yield return null;
            var inspector = window.rootVisualElement.Q<InspectorPanel>();
            T Field<T>(string label) where T : VisualElement => inspector.Query<T>().ToList()
                .First(f => f.Q<Label>(className: "unity-base-field__label")?.text == label);

            Field<LongField>("Layer").value = 3;
            Assert.AreEqual(3, session.Document.Get(Id("right"), "flint.sprite", "Layer").AsNumber());
            // The turn is typed in degrees in the Transform section and written in radians.
            inspector.Query<FloatField>().ToList().Single(f => f.tooltip == "rotation z").value = 85.94367f;
            Assert.AreEqual(1.5, session.Document.Get(Id("right"), "flint.sprite", "Rotation").AsNumber(), 1e-3);
            Field<DropdownField>("Sprite").value = "ember";
            Field<DropdownField>("Shape").value = "Circle";
            Field<ColorField>("Color").value = Color.red;
            Field<MaskField>("Flags").value = 1;
            Assert.AreEqual("ember", session.Document.Get(Id("right"), "flint.sprite", "Sprite").AsText());
            Assert.AreEqual("Circle", session.Document.Get(Id("right"), "flint.collider", "Shape").AsText());
            Assert.AreEqual(0xFF0000FFu, session.Document.Get(Id("right"), "flint.sprite", "Color").AsColor());
            Assert.AreEqual("YSort", session.Document.Get(Id("right"), "flint.sprite", "Flags").AsText());
            inspector.Query<FloatField>().ToList().First(f => f.tooltip == "x").value = 7;
            Assert.AreEqual(7, session.Document.Get(Id("right"), "flint.position", "Value").AsVector(2)[0]);
            Field<DropdownField>("Sprite").value = "(none)";
            Assert.IsTrue(session.Document.Get(Id("right"), "flint.sprite", "Sprite").IsNull);
            Assert.AreEqual(2, ((ListView)Get("problemList")).itemsSource.Count, "no sprite chosen, and the collider has no size");

            var name = inspector.Q<TextField>();
            name.value = "left";
            StringAssert.Contains("already used", Status);
            Assert.AreEqual("right", session.Document.Find(session.Selection[0]).Name);
            name.value = "renamed";
            Assert.AreEqual("renamed", session.Document.Find(session.Selection[0]).Name);
        }

        [UnityTest]
        public IEnumerator Inspector_HasATransformAndASpriteRenderer()
        {
            yield return Open();
            var session = window.Session;
            session.Select(Id("right"));
            yield return null;
            var inspector = window.rootVisualElement.Q<InspectorPanel>();
            CollectionAssert.IsSupersetOf(inspector.Query<Foldout>().ToList().Select(f => f.text), new[] { "Transform", "Sprite Renderer", "Collider" });
            FloatField Part(string tip) => inspector.Query<FloatField>().ToList().Single(f => f.tooltip == tip);
            float[] Field(string key, string field) => session.Document.Get(Id("right"), key, field).AsVector(2);

            Part("scale x").value = 2;
            CollectionAssert.AreEqual(new[] { 2f, 16f }, Field("flint.sprite", "Scale"));
            Part("rotation z").value = 90;
            Assert.AreEqual(math.PI / 2, (float)session.Document.Get(Id("right"), "flint.sprite", "Rotation").AsNumber(), 1e-3f);
            Part("rotation y").value = 60;
            CollectionAssert.AreEqual(new[] { 0f, 1.0472f }, Field("flint.tilt", "Angles"), "the tilt is added when first used");
            Part("rotation x").value = 30;
            Assert.AreEqual(0.5236f, Field("flint.tilt", "Angles")[0], 1e-3f);
            Assert.AreEqual(60, Part("rotation y").value, 0.01f);

            inspector.Q<Toggle>("flip-x").value = true;
            CollectionAssert.AreEqual(new[] { -2f, 16f }, Field("flint.sprite", "Scale"));
            Assert.AreEqual(2, Part("scale x").value);
            Assert.IsNotNull(inspector.Q<Image>("sprite-preview").image);

            var collider = inspector.Query<Foldout>().ToList().Single(f => f.text == "Collider");
            collider.value = false;
            session.Select(Id("left"));
            session.Select(Id("right"));
            yield return null;
            Assert.IsFalse(inspector.Query<Foldout>().ToList().Single(f => f.text == "Collider").value, "a closed section stays closed");
            inspector.Query<Foldout>().ToList().Single(f => f.text == "Collider").value = true;
        }

        [UnityTest]
        public IEnumerator Assets_AreListed_Filtered_AndPlacedByDoubleClickOrDrag()
        {
            yield return Open();
            var assets = window.rootVisualElement.Q<AssetsPanel>();
            CollectionAssert.Contains(assets.Shown.Select(a => a.Name).ToArray(), "stone");
            assets.Q<ToolbarSearchField>().value = "ston";
            CollectionAssert.AreEqual(new[] { "stone" }, assets.Shown.Select(a => a.Name).ToArray());
            yield return null;
            yield return null;

            var tile = assets.Q<VisualElement>(className: "asset-tile");
            var from = tile.worldBound.center;
            var to = OnScreen(new float2(0, -2));
            Mouse(EventType.MouseDown, from);
            Mouse(EventType.MouseDrag, (from + to) / 2);
            Mouse(EventType.MouseDrag, to);
            Mouse(EventType.MouseUp, to);
            Assert.AreEqual(4, window.Session.Document.Entities.Count, "dropped into the scene");
            var added = window.Session.Selection.Single();
            Assert.AreEqual("stone", window.Session.Document.Get(added, "flint.sprite", "Sprite").AsText());
            CollectionAssert.AreEqual(new[] { 0f, -2f }, window.Session.Document.Get(added, "flint.position", "Value").AsVector(2));

            // Released outside the scene: nothing happens.
            Mouse(EventType.MouseDown, from);
            Mouse(EventType.MouseDrag, from + new Vector2(30, 0));
            Mouse(EventType.MouseUp, from + new Vector2(30, 0));
            Assert.AreEqual(4, window.Session.Document.Entities.Count);

            TestPointer.ReleaseButtons(window);
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = from, button = 0, clickCount = 2 });
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = from, button = 0, clickCount = 2 });
            Assert.AreEqual(5, window.Session.Document.Entities.Count, "double click adds at the view center");
        }

        [UnityTest]
        public IEnumerator Commands_OfferATemplateForEveryGenre()
        {
            yield return Open();
            var names = window.CreateCommands().Select(c => c.Name).ToList();
            foreach (var template in SceneTemplates.All) CollectionAssert.Contains(names, "New scene: " + template.Title);
            CollectionAssert.IsSubsetOf(new[] { "Play", "Run game", "Import picture…" }, names);
        }

        [UnityTest]
        public IEnumerator Tiles_ArePaintedErasedFilledAndUndone_WithTheMouse()
        {
            yield return Open();
            var session = window.Session;
            var tiles = session.Tiles;
            Run("Tool: Paint");
            Mouse(EventType.MouseDown, OnScreen(new float2(0, -2)));
            Mouse(EventType.MouseUp, OnScreen(new float2(0, -2)));
            Assert.IsTrue(tiles.IsEmpty, "nothing to paint with yet");
            StringAssert.Contains("palette", Status);

            window.AddTile("stone");
            yield return null;
            yield return null;
            void Drag(float2 from, float2 to, EventModifiers modifiers = EventModifiers.None)
            {
                Mouse(EventType.MouseDown, OnScreen(from), modifiers: modifiers);
                Mouse(EventType.MouseDrag, OnScreen(to), modifiers: modifiers);
                Mouse(EventType.MouseUp, OnScreen(to), modifiers: modifiers);
            }

            int Kind(float x, float y) => tiles.KindAt(tiles.CellAt(new float2(x, y)));

            Drag(new float2(-2, -2), new float2(2, -2));
            for (var x = -2; x <= 2; x++) Assert.AreEqual(0, Kind(x, -2), $"the stroke has no gap at {x}");
            Assert.AreEqual(3, session.Document.Entities.Count, "painting does not touch entities");
            StringAssert.Contains("5 tiles", ((Label)Get("statistics")).text);
            Run("Undo");
            Assert.AreEqual(-1, Kind(0, -2), "one stroke, one step");
            Run("Redo");

            Run("Tool: Erase");
            Drag(new float2(0, -2), new float2(0, -2));
            Assert.AreEqual(-1, Kind(0, -2));

            Run("Tool: Rectangle");
            Drag(new float2(-2, 1), new float2(2, 3));
            Assert.AreEqual(0, Kind(0, 2));
            Drag(new float2(-1, 2), new float2(1, 2), EventModifiers.Shift);
            Assert.AreEqual(-1, Kind(0, 2), "shift erases");

            Run("Tool: Fill");
            Drag(new float2(0, 2), new float2(0, 2));
            Assert.AreEqual(0, Kind(1, 2));

            var palette = window.rootVisualElement.Q<TilePalette>();
            Assert.AreEqual(DisplayStyle.Flex, palette.resolvedStyle.display);
            var solid = palette.Q<Toggle>();
            Assert.IsTrue(solid.value, "new tiles are solid");
            solid.value = false;
            Assert.IsFalse(tiles.Kinds[0].Solid);

            Run("Save");
            Assert.AreEqual(tiles.ToJson(), File.ReadAllText(session.TilesPath));
            Assert.IsFalse(session.IsDirty);

            window.rootVisualElement.Q<SceneViewPanel>().Focus();
            Key(KeyCode.V);
            Assert.AreEqual(SceneTool.Select, View.Tool);
            yield return null;
            Assert.AreEqual(DisplayStyle.None, palette.resolvedStyle.display);
            Key(KeyCode.B);
            Assert.AreEqual(SceneTool.Paint, View.Tool);
            Key(KeyCode.X);
            Key(KeyCode.U);
            Key(KeyCode.G);
            Assert.AreEqual(SceneTool.Fill, View.Tool);

            var assets = window.rootVisualElement.Q<AssetsPanel>();
            assets.Q<ToolbarSearchField>().value = "ember1";
            yield return null;
            yield return null;
            var tile = assets.Q<VisualElement>(className: "asset-tile").worldBound.center;
            TestPointer.ReleaseButtons(window);
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = tile, button = 0, clickCount = 2 });
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = tile, button = 0, clickCount = 2 });
            Assert.AreEqual("ember1", tiles.Kinds[View.Brush].Sprite, "with a tile tool a double click adds to the palette");
            Assert.AreEqual(3, session.Document.Entities.Count);
            File.Delete(session.TilesPath);
        }

        [UnityTest]
        public IEnumerator Screen_FramesWhatTheChosenDeviceShows_AroundThePlayer()
        {
            yield return Open();
            Assert.IsNull(View.Screen, "off until chosen");
            var picker = window.rootVisualElement.Q<DropdownField>("screen");
            CollectionAssert.AreEqual(new[] { "No screen frame" }.Concat(DeviceScreen.All.Select(s => s.Title)).ToArray(), picker.choices);
            var turn = window.rootVisualElement.Q<ToolbarToggle>("landscape");
            Assert.IsFalse(turn.enabledSelf);

            picker.value = "iPhone 16e";
            yield return null;
            var phone = DeviceScreen.Find("iphone-16e");
            Assert.AreSame(phone, View.Screen);
            Assert.IsTrue(turn.enabledSelf);
            var upright = View.ScreenView.Value;
            Assert.AreEqual(2 * ScenePlayApp.FollowHalfHeight, upright.Max.y - upright.Min.y, 1e-4, "the height the game shows");
            Assert.AreEqual(new float2(0, 2), (upright.Min + upright.Max) * 0.5f, "no player here: around the middle of the entities");
            var label = View.Q<Label>("screen-label");
            Assert.AreEqual("iPhone 16e · 1170×2532", label.text);

            turn.value = true;
            Assert.Greater(View.ScreenView.Value.Max.x, upright.Max.x);

            // The player is what the game's camera follows.
            window.Session.Select(Id("left"));
            window.rootVisualElement.Q<InspectorPanel>().Q<TextField>().value = "player";
            Assert.AreEqual(new float2(-4, 0), (View.ScreenView.Value.Min + View.ScreenView.Value.Max) * 0.5f);

            window.rootVisualElement.Q<FloatField>("view-height").value = 20;
            Assert.AreEqual(20, View.ScreenView.Value.Max.y - View.ScreenView.Value.Min.y, 1e-4);
            window.rootVisualElement.Q<FloatField>("view-height").value = -1;
            Assert.AreEqual(20, window.rootVisualElement.Q<FloatField>("view-height").value, "a height must be positive");

            Run("Frame screen");
            Assert.IsTrue(math.all(View.Viewport.View.Min <= View.ScreenView.Value.Min & View.Viewport.View.Max >= View.ScreenView.Value.Max));

            picker.value = "Desktop 1080p";
            Assert.IsFalse(turn.enabledSelf);
            picker.value = "No screen frame";
            Assert.IsNull(View.ScreenView);
            Assert.AreEqual(DisplayStyle.None, label.style.display.value);
        }

        [UnityTest]
        public IEnumerator RightPanel_SwitchesBetweenItsTabs()
        {
            yield return Open();
            var inspector = window.rootVisualElement.Q<InspectorPanel>();
            var atlas = window.rootVisualElement.Q<AtlasPanel>();
            Assert.AreEqual(DisplayStyle.None, atlas.style.display.value);
            Run("Show atlas");
            Assert.AreEqual(DisplayStyle.Flex, atlas.style.display.value);
            Assert.AreEqual(DisplayStyle.None, inspector.style.display.value);
            CollectionAssert.Contains(atlas.Q<DropdownField>("atlas").choices, "playground");
            StringAssert.Contains("sprites", atlas.Q<Label>("atlas-stats").text);
            Run("Show inspector");
            Assert.AreEqual(DisplayStyle.Flex, inspector.style.display.value);
        }

        [UnityTest]
        public IEnumerator AtlasPanel_ShowsAPage_AndAppliesItsSettings()
        {
            // Field changes are only announced inside a window.
            yield return Open();
            const string source = "Temp/FlintAtlasPanel";
            const string cache = "Temp/FlintAtlasPanelCache";
            Directory.CreateDirectory(source + "/small.atlas");
            var picture = new Texture2D(32, 32);
            File.WriteAllBytes(source + "/small.atlas/box.png", picture.EncodeToPNG());
            Object.DestroyImmediate(picture);
            ScenePreview preview = null;
            string message = null;
            try
            {
                preview = new ScenePreview(source, cache);
                var panel = new AtlasPanel(source, () => preview, () =>
                {
                    preview?.Dispose();
                    preview = null;
                    preview = new ScenePreview(source, cache);
                }, (text, _) => message = text);
                window.rootVisualElement.Add(panel);
                panel.Refresh();
                StringAssert.Contains("1 sprite", panel.Q<Label>("atlas-stats").text);
                StringAssert.Contains("64×64", panel.Q<Label>("atlas-stats").text);
                Assert.IsNotNull(panel.Q<Image>("atlas-page").image);

                panel.Q<DropdownField>("compression").value = "astc4x4";
                StringAssert.Contains("pixel art", panel.Q<Label>("atlas-advice").text);
                panel.Q<IntegerField>("padding").value = 0;
                panel.Apply();
                StringAssert.Contains("32×32", panel.Q<Label>("atlas-stats").text);
                Assert.AreEqual("astc4x4", AtlasSettings.Load(source + "/small.atlas").MobileCompression);

                panel.Q<DropdownField>("max-size").value = "16";
                panel.Apply();
                StringAssert.Contains("do not fit", message);
                Assert.AreEqual(4096, AtlasSettings.Load(source + "/small.atlas").MaxSize);
                Assert.AreEqual("4096", panel.Q<DropdownField>("max-size").value, "the fields show what is saved");

                panel.Q<IntegerField>("padding").value = -3;
                Assert.AreEqual(0, panel.Q<IntegerField>("padding").value);
            }
            finally
            {
                preview?.Dispose();
                Directory.Delete(source, true);
                if (Directory.Exists(cache)) Directory.Delete(cache, true);
            }
        }

        [UnityTest]
        public IEnumerator Performance_JudgesTheChosenScreen_AndFollowsEdits()
        {
            yield return Open();
            Run("Show performance");
            var panel = window.rootVisualElement.Q<PerfPanel>();
            Assert.AreEqual(DisplayStyle.Flex, panel.style.display.value);
            string Title() => panel.Q<Label>("perf-title").text;
            string Value(int row) => panel.Query<Label>(className: "perf-value").ToList()[row].text;
            Assert.AreEqual(5, panel.Query<VisualElement>(className: "perf-row").ToList().Count);
            StringAssert.Contains("Desktop 1080p", Title());
            StringAssert.Contains("Desktop budgets", Title());
            StringAssert.StartsWith("2 /", Value(0));
            StringAssert.StartsWith("1 /", Value(4));

            window.Session.AddEntity(0, 0, "stone");
            StringAssert.StartsWith("3 /", Value(0));

            window.rootVisualElement.Q<DropdownField>("screen").value = "iPhone 16e";
            StringAssert.Contains("iPhone 16e", Title());
            StringAssert.Contains("Phone budgets", Title());
            panel.Q<DropdownField>("perf-target").value = "Desktop budgets";
            StringAssert.Contains("Desktop budgets", Title());
        }

        [UnityTest]
        public IEnumerator Hierarchy_ShowsThePictureOfEachEntity()
        {
            yield return Open();
            var rows = window.rootVisualElement.Q<HierarchyPanel>().Query<VisualElement>(className: "entity-row").ToList();
            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual("left", rows[0].Q<Label>().text);
            Assert.IsNotNull(rows[0].Q<Image>().image, "a sprite shows itself");
            Assert.IsNull(rows[2].Q<Image>().image, "an entity without a sprite has none");
        }

        [UnityTest]
        public IEnumerator Hierarchy_DrawsARowAgain_WhenItsSpriteChanges()
        {
            yield return Open();
            var picture = window.rootVisualElement.Q<HierarchyPanel>().Query<VisualElement>(className: "entity-row").ToList()[0].Q<Image>();
            var drawn = 0;
            picture.generateVisualContent += _ => drawn++;
            // Selecting restyles the row, which draws it; only what follows counts.
            window.Session.Select(Id("left"));
            for (var i = 0; i < 3; i++)
            {
                window.Repaint();
                yield return null;
            }

            var before = drawn;
            window.Session.SetOnSelection("flint.sprite", "Sprite", SceneValue.Text("ember"));
            for (var i = 0; i < 3; i++)
            {
                window.Repaint();
                yield return null;
            }

            Assert.Greater(drawn, before, $"row size {picture.layout.size}, in a panel {picture.panel != null}, "
                                          + $"focused {UnityEditor.EditorWindow.focusedWindow == window}");
        }

        [UnityTest]
        public IEnumerator HierarchySearch_AndPalette_Filter()
        {
            yield return Open();
            var hierarchy = window.rootVisualElement.Q<HierarchyPanel>();
            hierarchy.Q<ToolbarSearchField>().value = "collider";
            Assert.AreEqual(1, hierarchy.Q<ListView>().itemsSource.Count);
            hierarchy.Q<ToolbarSearchField>().value = string.Empty;
            hierarchy.Q<ListView>().SetSelection(2);
            CollectionAssert.AreEqual(new[] { Id("mark") }, window.Session.Selection);

            var palette = window.rootVisualElement.Q<CommandPalette>();
            palette.Open();
            yield return null;
            yield return null;
            Assert.IsTrue(palette.IsOpen);
            var query = palette.Q<TextField>();
            query.value = "dupl";
            using (var down = KeyDownEvent.GetPooled('\0', KeyCode.DownArrow, EventModifiers.None)) { down.target = query; query.SendEvent(down); }
            using (var enter = KeyDownEvent.GetPooled('\n', KeyCode.Return, EventModifiers.None)) { enter.target = query; query.SendEvent(enter); }
            yield return null;
            Assert.IsFalse(palette.IsOpen);
            Assert.AreEqual(4, window.Session.Document.Entities.Count);
            palette.Open();
            yield return null;
            using (var escape = KeyDownEvent.GetPooled('\0', KeyCode.Escape, EventModifiers.None)) { escape.target = query; query.SendEvent(escape); }
            yield return null;
            Assert.IsFalse(palette.IsOpen);
        }
    }
}

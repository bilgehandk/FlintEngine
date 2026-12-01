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
            Field<FloatField>("Rotation").value = 1.5f;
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
            Key(KeyCode.E);
            Key(KeyCode.R);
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

using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    // The designer window, driven like a user would. Needs a graphics device.
    public sealed class UiDesignerWindowTests
    {
        private const string Folder = "Temp/FlintUiDesigner";

        private UiDesignerWindow window;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.CreateDirectory(Folder);
            window = ScriptableObject.CreateInstance<UiDesignerWindow>();
            typeof(UiDesignerWindow).BaseType.GetField("folder", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(window, Folder);
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 20 && (float.IsNaN(Canvas.contentRect.width) || Canvas.contentRect.width < 2); i++) yield return null;
            for (var i = 0; i < 3; i++) yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null)
            {
                window.DiscardChanges();
                window.Close();
                window = null;
            }

            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }

        private VisualElement Root => window.rootVisualElement;
        private VisualElement Canvas => Root.Q<VisualElement>("ui-canvas");
        private UiElement Element(string name) => window.Document.Elements[window.Document.IndexOf(name)];
        private VisualElement Box(string name) => Canvas.Query<VisualElement>(className: "ui-element").ToList().Single(e => e.name == name);

        private void Mouse(EventType type, Vector2 at)
        {
            if (type == EventType.MouseDown) TestPointer.ReleaseButtons(window);
            window.SendEvent(new Event { type = type, mousePosition = at, button = 0, clickCount = 1 });
        }

        private void Key(KeyCode key) => window.SendEvent(new Event { type = EventType.KeyDown, keyCode = key });

        private void Drag(Vector2 from, Vector2 to)
        {
            Mouse(EventType.MouseDown, from);
            Mouse(EventType.MouseDrag, to);
            Mouse(EventType.MouseUp, to);
        }

        [UnityTest]
        public IEnumerator WithoutAFile_NewMakesOne_AndSaveWritesIt()
        {
            yield return Open();
            Assert.IsNull(window.Document);
            window.New();
            Assert.IsNotNull(window.Document);
            Assert.IsTrue(File.Exists(Folder + "/screen.ui.json"));
            window.New();
            Assert.IsTrue(File.Exists(Folder + "/screen-2.ui.json"));
            CollectionAssert.AreEqual(new[] { "screen-2.ui.json", "screen.ui.json" }.OrderBy(n => n, System.StringComparer.Ordinal).ToArray(),
                Root.Q<DropdownField>("file").choices);
            window.Add(UiElementKind.Button);
            Assert.IsTrue(window.hasUnsavedChanges);
            window.SaveChanges();
            Assert.IsFalse(window.hasUnsavedChanges);
            StringAssert.Contains("\"button\"", File.ReadAllText(Folder + "/screen-2.ui.json"));

            Root.Q<DropdownField>("file").value = "screen.ui.json";
            Assert.IsEmpty(window.Document.Elements);
        }

        [UnityTest]
        public IEnumerator Canvas_ShowsTheElements_AndTheMouseMovesAndResizesThem()
        {
            yield return Open();
            window.New();
            window.Add(UiElementKind.Button);
            yield return null;
            yield return null;
            Assert.AreEqual("button", window.Selected);
            var box = Box("button").worldBound;
            Assert.Greater(box.width, 20);
            var screen = Canvas.Q<VisualElement>("ui-screen").worldBound;
            Assert.AreEqual(screen.center.x, box.center.x, 1.5f);
            Assert.AreEqual(screen.center.y, box.center.y, 1.5f);
            var unit = screen.height / 100;

            Drag(box.center, box.center + new Vector2(10 * unit, -5 * unit));
            Assert.AreEqual(new float2(10, 5), Element("button").Offset);
            window.Document.Undo();
            Assert.AreEqual(float2.zero, Element("button").Offset, "one drag, one step");

            yield return null;
            box = Box("button").worldBound;
            var corner = new Vector2(box.xMax - 3, box.yMax - 3);
            Drag(corner, corner + new Vector2(10 * unit, 4 * unit));
            Assert.AreEqual(new float2(40, 14), Element("button").Size);
            yield return null;
            var resized = Box("button").worldBound;
            Assert.AreEqual(box.xMin, resized.xMin, 1.5f, "the upper left corner stays");
            Assert.AreEqual(box.yMin, resized.yMin, 1.5f, "warnings appearing below must not move the canvas");

            Drag(screen.min + new Vector2(3, 3), screen.min + new Vector2(3, 3));
            Assert.IsNull(window.Selected);
        }

        [UnityTest]
        public IEnumerator Properties_EditTheSelection_AndKeysNudgeAndDeleteIt()
        {
            yield return Open();
            window.New();
            window.Add(UiElementKind.Label);
            yield return null;
            Root.Q<TextField>("name").value = "title";
            Assert.AreEqual("title", window.Selected);
            Root.Q<TextField>("text").value = "EMBER";
            Root.Q<Vector2Field>("size").value = new Vector2(50, 12);
            Root.Q<Vector2Field>("offset").value = new Vector2(0, 3);
            Root.Q<FloatField>("textHeight").value = 9;
            Root.Q<TextField>("color").value = "#FF000080";
            var title = Element("title");
            Assert.AreEqual("EMBER", title.Text);
            Assert.AreEqual(new float2(50, 12), title.Size);
            Assert.AreEqual(9, title.TextHeight);
            Assert.AreEqual(0x800000FFu, title.Color);
            Root.Q<TextField>("color").value = "";
            Assert.IsNull(Element("title").Color);
            Root.Q<TextField>("color").value = "red";
            Assert.IsNull(Element("title").Color);
            Assert.AreEqual("", Root.Q<TextField>("color").value, "a refused value goes back");

            var before = window.Document.RectOn("title", window.Screen, false);
            Root.Q<EnumField>("anchor").value = UiAnchor.TopLeft;
            Assert.AreEqual(UiAnchor.TopLeft, Element("title").Anchor);
            Assert.Less(math.cmax(math.abs(window.Document.RectOn("title", window.Screen, false).Min - before.Min)), 1e-3f);

            var offset = Element("title").Offset;
            Canvas.Focus();
            yield return null;
            Key(KeyCode.RightArrow);
            Key(KeyCode.DownArrow);
            Assert.AreEqual(offset + new float2(1, -1), Element("title").Offset);
            Key(KeyCode.Delete);
            Assert.IsEmpty(window.Document.Elements);
            Assert.IsNull(window.Selected);
        }

        [UnityTest]
        public IEnumerator AToggle_ShowsItsMarkWhereTheGameDrawsIt()
        {
            yield return Open();
            window.New();
            window.Add(UiElementKind.Toggle);
            yield return null;
            yield return null;
            var box = Box("toggle").worldBound;
            var mark = Box("toggle").Q<VisualElement>("ui-mark").worldBound;
            // Inside the outline the editor draws around the element.
            var outline = Box("toggle").resolvedStyle.borderLeftWidth;
            Assert.AreEqual(box.height / 2, mark.height, 1.5f);
            Assert.AreEqual(box.xMin + outline + box.height / 4, mark.xMin, 1.5f);
        }

        // The field being typed in must not be replaced by a new one when its value is taken.
        [UnityTest]
        public IEnumerator EditingAField_KeepsTheField()
        {
            yield return Open();
            window.New();
            window.Add(UiElementKind.Panel);
            yield return null;
            var size = Root.Q<Vector2Field>("size");
            size.value = new Vector2(30, 20);
            Assert.AreSame(size, Root.Q<Vector2Field>("size"), "replaced while the player is typing in it");
            Assert.AreEqual(new float2(30, 20), Element("panel").Size);
            window.Document.Undo();
            Assert.AreEqual(new Vector2(40, 40), Root.Q<Vector2Field>("size").value, "the fields follow undo");
        }

        // Undo while an element is being dragged would throw out of the editor's shortcut.
        [UnityTest]
        public IEnumerator Undo_WhileDragging_WaitsForTheDrop()
        {
            yield return Open();
            window.New();
            window.Add(UiElementKind.Button);
            yield return null;
            yield return null;
            var box = Box("button").worldBound;
            Mouse(EventType.MouseDown, box.center);
            Mouse(EventType.MouseDrag, box.center + new Vector2(40, 0));
            var undo = typeof(DocumentWindow<UiDocument>).GetMethod("Undo", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.DoesNotThrow(() => undo.Invoke(window, null));
            Mouse(EventType.MouseUp, box.center + new Vector2(40, 0));
            Assert.AreNotEqual(float2.zero, Element("button").Offset, "the drag was not undone behind its back");
            undo.Invoke(window, null);
            Assert.AreEqual(float2.zero, Element("button").Offset, "after the drop it is one step");
        }

        [UnityTest]
        public IEnumerator ChoosingAScreen_ShapesTheCanvas_AndProblemsAreListed()
        {
            yield return Open();
            window.New();
            window.Add(UiElementKind.Panel);
            var problems = Root.Q<Label>("ui-problems");
            Assert.IsEmpty(problems.text);
            Root.Q<Vector2Field>("size").value = new Vector2(90, 20);
            StringAssert.Contains("panel leaves the safe area", problems.text);

            Root.Q<DropdownField>("screen").value = "iPhone 16e";
            yield return null;
            yield return null;
            var screen = Canvas.Q<VisualElement>("ui-screen").worldBound;
            Assert.Greater(screen.height, screen.width);
            Root.Q<ToolbarToggle>("landscape").value = true;
            yield return null;
            yield return null;
            screen = Canvas.Q<VisualElement>("ui-screen").worldBound;
            Assert.Greater(screen.width, screen.height);
        }
    }
}

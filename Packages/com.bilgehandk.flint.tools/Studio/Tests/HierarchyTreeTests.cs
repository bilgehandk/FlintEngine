using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using Object = UnityEngine.Object;

namespace Flint.Studio.Tests
{
    public sealed class HierarchyTreeTests
    {
        private const string Scene = "Temp/FlintStudioTree.scene.json";
        private const string Text = "{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": [\n"
            + "    {\"name\": \"table\", \"components\": {\"flint.position\": {\"Value\": [0, 0]}}},\n"
            + "    {\"name\": \"cup\", \"components\": {\"flint.position\": {\"Value\": [1, 0]}}},\n"
            + "    {\"name\": \"spoon\", \"components\": {\"flint.position\": {\"Value\": [2, 0]}}},\n"
            + "    {\"name\": \"alone\", \"components\": {\"flint.position\": {\"Value\": [3, 0]}, \"flint.sprite\": {\"Sprite\": \"stone\", \"Scale\": 16}}}\n  ]\n}\n";

        private StudioWindow window;

        private IEnumerator Open(string text = Text)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            File.WriteAllText(Scene, text);
            window = ScriptableObject.CreateInstance<StudioWindow>();
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            yield return Frames(4);
            window.OpenScene(Scene);
            yield return Frames(4);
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

            File.Delete(Scene);
            File.Delete(StudioSession.TilesPathOf(Scene));
            File.Delete(StudioSession.TimelinePathOf(Scene));
        }

        private static IEnumerator Frames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        private HierarchyPanel Panel => window.rootVisualElement.Q<HierarchyPanel>();
        private string[] Names => Panel.Shown.Select(e => e.Name).ToArray();
        private int Id(string name) => window.Session.Document.Entities.Single(e => e.Name == name).Id;
        private VisualElement Row(string name) => Panel.Query(className: "entity-row").ToList().Single(r => r.Q<Label>(className: "row").text == name);

        private void Family()
        {
            window.Session.SetParent(Id("cup"), Id("table"));
            window.Session.SetParent(Id("spoon"), Id("table"));
        }

        private static void Click(Button button)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private static void Press(VisualElement target, KeyCode key)
        {
            using var down = KeyDownEvent.GetPooled('\0', key, EventModifiers.None);
            down.target = target;
            target.SendEvent(down);
        }

        [UnityTest]
        public IEnumerator AParent_FoldsItsChildrenAwayAndGivesThemBack()
        {
            yield return Open();
            Family();
            yield return Frames(3);
            CollectionAssert.AreEqual(new[] { "table", "cup", "spoon", "alone" }, Names);
            Assert.AreEqual(Visibility.Hidden, Row("alone").Q<Button>(className: "entity-fold").resolvedStyle.visibility);

            Click(Row("table").Q<Button>(className: "entity-fold"));
            yield return Frames(3);

            CollectionAssert.AreEqual(new[] { "table", "alone" }, Names);

            // Choosing a folded away child, say in the scene view, opens the way to it.
            window.Session.Select(Id("spoon"));
            yield return Frames(3);

            CollectionAssert.AreEqual(new[] { "table", "cup", "spoon", "alone" }, Names);
        }

        [UnityTest]
        public IEnumerator Rename_TurnsTheRowIntoAFieldThatReturnTakes()
        {
            yield return Open();
            window.Session.Select(Id("cup"));

            window.Run("Rename");
            yield return Frames(3);
            var field = Panel.Q<TextField>("entity-rename");
            Assert.AreEqual("cup", field.value);
            field.value = "mug";
            Press(field, KeyCode.Return);
            yield return Frames(3);

            CollectionAssert.Contains(Names, "mug");
            Assert.IsNull(Panel.Q<TextField>("entity-rename"));
            Assert.AreEqual("Rename", window.Session.UndoName);
        }

        [UnityTest]
        public IEnumerator Escape_LeavesTheNameAsItWas()
        {
            yield return Open();
            window.Session.Select(Id("cup"));
            window.Run("Rename");
            yield return Frames(3);
            var field = Panel.Q<TextField>("entity-rename");
            field.value = "mug";

            Press(field, KeyCode.Escape);
            yield return Frames(3);

            CollectionAssert.Contains(Names, "cup");
            Assert.IsNull(Panel.Q<TextField>("entity-rename"));
            Assert.IsFalse(window.Session.CanUndo);
        }

        [UnityTest]
        public IEnumerator AnEntityWithoutAPicture_HasASignInstead()
        {
            yield return Open();

            var sign = Row("table").Q<TextElement>(className: "entity-sign");
            Assert.AreEqual(DisplayStyle.Flex, sign.resolvedStyle.display);
            Assert.IsNotEmpty(sign.text);
            Assert.AreEqual(DisplayStyle.None, Row("table").Q<Image>().resolvedStyle.display);
        }

        [UnityTest]
        public IEnumerator AnEmptyScene_SaysHowToAddTheFirstEntity()
        {
            yield return Open("{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": []\n}\n");

            var empty = Panel.Q<Label>("hierarchy-empty");
            Assert.AreEqual(DisplayStyle.Flex, empty.resolvedStyle.display);
            StringAssert.Contains("+", empty.text);

            window.Run("Add entity");
            yield return Frames(3);

            Assert.AreEqual(DisplayStyle.None, empty.resolvedStyle.display);
        }
    }
}

using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    // The script editor window, driven like a user would. Needs a graphics device.
    public sealed class ScriptWindowTests
    {
        private const string Folder = "Temp/FlintScripts";
        private const string Made = Folder + "/Game/Scripts/Chaser.cs";
        private const string There = Folder + "/Game/Hero.cs";

        private ScriptWindow window;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            Clean();
            Directory.CreateDirectory(Folder + "/Game");
            File.WriteAllText(There, "class Hero\n{\n    int a = 1 < 2 ? 3 : 4;\n}\n");
            window = ScriptableObject.CreateInstance<ScriptWindow>();
            typeof(ScriptWindow).BaseType.GetField("folder", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(window, Folder);
            window.position = new Rect(10, 10, 1000, 600);
            window.Show();
            yield return Frames(6);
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

            Clean();
        }

        private static void Clean()
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }

        private static IEnumerator Frames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        private VisualElement Root => window.rootVisualElement;
        private TextField Code => Root.Q<TextField>("script-text");

        private void Key(KeyCode key, char character = '\0')
        {
            using var pressed = KeyDownEvent.GetPooled(character, key, EventModifiers.None);
            var target = Code.Q("unity-text-input");
            pressed.target = target;
            target.SendEvent(pressed);
        }

        [UnityTest]
        public IEnumerator TheScripts_AreListed_AndTheFirstIsShownWithNumbersAndColours()
        {
            yield return Open();

            CollectionAssert.AreEqual(new[] { "Game/Hero.cs" },
                Root.Q("script-list").Query<Button>().ToList().Select(b => b.text).ToArray());
            StringAssert.StartsWith("class Hero", Code.value);
            Assert.AreEqual("1\n2\n3\n4\n5", Root.Q<Label>("script-lines").text);
            var colours = Root.Q<Label>("script-colors");
            StringAssert.Contains("<color=", colours.text);
            StringAssert.Contains("<noparse><</noparse>", colours.text, "what the code says is not read as a tag");
            var typed = Code.Q<TextElement>();
            Assert.AreEqual(typed.worldBound.x, colours.worldBound.x, 0.6f, "the colours lie where the letters are");
            Assert.AreEqual(typed.worldBound.y, colours.worldBound.y, 0.6f);
            Assert.AreEqual(typed.resolvedStyle.fontSize, colours.resolvedStyle.fontSize);
            Assert.Less(typed.resolvedStyle.color.a, 0.01f, "only the coloured text is seen");
        }

        [UnityTest]
        public IEnumerator ANewBehaviour_IsMadeUnderTheTypedName_AndShown()
        {
            yield return Open();
            Root.Q<TextField>("script-name").value = "Chaser";

            window.New();
            yield return Frames(3);

            StringAssert.Contains("class Chaser : FlintBehaviour", File.ReadAllText(Made));
            StringAssert.Contains("class Chaser", Code.value);
            Assert.AreEqual(2, Root.Q("script-list").Query<Button>().ToList().Count);
        }

        [UnityTest]
        public IEnumerator Typing_ChangesTheScript_WhichIsUndoneAndSaved()
        {
            yield return Open();
            var before = Code.value;

            Code.value = before + "// more\n";
            yield return Frames(2);

            Assert.IsTrue(window.hasUnsavedChanges);
            Assert.AreEqual("1\n2\n3\n4\n5\n6", Root.Q<Label>("script-lines").text);
            window.Document.Undo();
            Assert.AreEqual(before, Code.value);
            window.Document.Redo();
            window.SaveChanges();
            StringAssert.EndsWith("// more\n", File.ReadAllText(There));
            Assert.IsFalse(window.hasUnsavedChanges);
        }

        [UnityTest]
        public IEnumerator TabAndReturn_Indent()
        {
            yield return Open();
            Code.Focus();
            yield return null;
            Code.SelectRange(10, 10);

            Key(KeyCode.Tab);
            Key(KeyCode.None, '\t');
            yield return null;
            StringAssert.StartsWith("class Hero  \n", Code.value);
            Assert.AreEqual(12, Code.cursorIndex);

            Code.SelectRange(14, 14);
            Key(KeyCode.Return);
            Key(KeyCode.None, '\n');
            yield return null;

            StringAssert.StartsWith("class Hero  \n{\n    \n", Code.value);
            Assert.AreEqual(19, Code.cursorIndex);
        }

        [UnityTest]
        public IEnumerator TheSearch_NarrowsTheList()
        {
            yield return Open();

            Root.Q<UnityEditor.UIElements.ToolbarSearchField>().value = "nothing is called this";
            yield return Frames(2);

            Assert.IsEmpty(Root.Q("script-list").Query<Button>().ToList());
        }
    }
}

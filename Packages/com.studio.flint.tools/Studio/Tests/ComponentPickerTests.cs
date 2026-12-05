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
    public sealed class ComponentPickerTests
    {
        private const string Scene = "Temp/FlintStudioPicker.scene.json";
        private const string Text = "{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": [\n"
            + "    {\"name\": \"box\", \"components\": {\"flint.position\": {\"Value\": [0, 0]}}}\n  ]\n}\n";

        private StudioWindow window;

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

        [UnityTest]
        public IEnumerator AddComponent_IsFoundByTypingAndTakenWithReturn()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            File.WriteAllText(Scene, Text);
            window = ScriptableObject.CreateInstance<StudioWindow>();
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            yield return Frames(4);
            window.OpenScene(Scene);
            var box = window.Session.Document.Entities.Single().Id;
            window.Session.Select(box);
            yield return Frames(4);
            var root = window.rootVisualElement;
            var picker = root.Q<CommandPalette>("component-picker");
            Assert.IsFalse(picker.IsOpen);

            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                var add = root.Q<Button>("add-component");
                submit.target = add;
                add.SendEvent(submit);
            }

            yield return Frames(3);
            Assert.IsTrue(picker.IsOpen);
            var query = picker.Q<TextField>();
            Assert.AreEqual("Search components", query.textEdition.placeholder);
            query.value = "collid";
            yield return Frames(2);
            StringAssert.Contains("flint.collider", picker.Query(className: "palette-row").First().Q<Label>().text);
            using (var down = KeyDownEvent.GetPooled('\0', KeyCode.Return, EventModifiers.None))
            {
                down.target = query;
                query.SendEvent(down);
            }

            yield return Frames(3);

            Assert.IsFalse(picker.IsOpen);
            Assert.IsNotNull(window.Session.Document.Find(box).Component("flint.collider"));
        }
    }
}

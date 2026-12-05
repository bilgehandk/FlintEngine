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
    public sealed class FeedbackTests
    {
        private const string Scene = "Temp/FlintStudioFeedback.scene.json";
        private const string Text = "{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": [\n"
            + "    {\"name\": \"box\", \"components\": {\"flint.position\": {\"Value\": [0, 0]}}}\n  ]\n}\n";

        private StudioWindow window;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            File.WriteAllText(Scene, Text);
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

        private VisualElement Root => window.rootVisualElement;
        private string[] Toasts => Root.Query<Button>(className: "toast").ToList().Select(t => t.text).ToArray();

        [UnityTest]
        public IEnumerator Saving_IsConfirmedByANoteThatAClickTakesAway()
        {
            yield return Open();
            window.Session.Select(window.Session.Document.Entities.Single().Id);
            window.Session.Nudge(1, 0);
            CollectionAssert.IsEmpty(Toasts, "opening a scene is not news");

            window.Run("Save");
            yield return Frames(2);

            StringAssert.Contains("Saved", Toasts.Single());
            var note = Root.Q<Button>(className: "toast");
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = note;
                note.SendEvent(submit);
            }

            CollectionAssert.IsEmpty(Toasts);
        }

        [UnityTest]
        public IEnumerator TheSameNewsAgain_ReplacesItsNoteInsteadOfStacking()
        {
            yield return Open();

            window.Run("Save");
            window.Run("Save");
            window.Run("Save");
            yield return Frames(2);

            Assert.AreEqual(1, Toasts.Length);
        }

        [Test]
        public void OnlyAFewNotesStandAtOnce_TheNewestLast()
        {
            var stack = new ToastStack();

            for (var i = 1; i <= 5; i++) stack.Show("note " + i, false);
            stack.Show("broken", true);

            var notes = stack.Query<Button>(className: "toast").ToList();
            CollectionAssert.AreEqual(new[] { "note 4", "note 5", "broken" }, notes.Select(n => n.text).ToArray());
            Assert.IsTrue(notes[2].ClassListContains("toast-error"));
        }

        [UnityTest]
        public IEnumerator UnsavedWork_IsMarkedBesideTheScene()
        {
            yield return Open();
            var mark = Root.Q<Label>("unsaved-mark");
            Assert.AreEqual(Visibility.Hidden, mark.resolvedStyle.visibility);

            window.Session.Select(window.Session.Document.Entities.Single().Id);
            window.Session.Nudge(1, 0);
            yield return Frames(2);

            Assert.AreEqual(Visibility.Visible, mark.resolvedStyle.visibility);
            window.Run("Save");
            yield return Frames(2);
            Assert.AreEqual(Visibility.Hidden, mark.resolvedStyle.visibility);
        }

        [UnityTest]
        public IEnumerator TheKeyboardShortcuts_AreListedAndSearched()
        {
            yield return Open();
            var list = Root.Q<CommandPalette>("shortcut-list");

            window.Run("Keyboard shortcuts");
            yield return Frames(3);

            Assert.IsTrue(list.IsOpen);
            var names = list.Query(className: "palette-row").ToList().Select(r => r.Q<Label>().text).ToList();
            CollectionAssert.IsSupersetOf(names, new[] { "Save", "Rename", "Zoom the scene", "Pan the scene" });
            CollectionAssert.DoesNotContain(names, "Parent selection", "it has no key");
            list.Q<TextField>().value = "zoom";
            yield return Frames(2);
            Assert.AreEqual("Zoom the scene", list.Query(className: "palette-row").First().Q<Label>().text);
        }
    }
}

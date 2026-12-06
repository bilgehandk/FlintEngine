using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    public sealed class SceneTabsTests
    {
        private const string First = "Temp/FlintTabsFirst.scene.json";
        private const string Second = "Temp/FlintTabsSecond.scene.json";
        private const string Text = "{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": [\n"
            + "    {\"name\": \"box\", \"components\": {\"flint.position\": {\"Value\": [0, 0]}}}\n  ]\n}\n";

        private StudioWindow window;
        private string asked;
        private bool answer;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            File.WriteAllText(First, Text);
            File.WriteAllText(Second, Text.Replace("box", "ball"));
            window = ScriptableObject.CreateInstance<StudioWindow>();
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            yield return Frames(4);
            asked = null;
            answer = true;
            window.Ask = (title, message, ok, confirmed) =>
            {
                asked = message;
                if (answer) confirmed();
            };
            window.OpenScene(First);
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

            foreach (var scene in new[] { First, Second })
            {
                File.Delete(scene);
                File.Delete(StudioSession.TilesPathOf(scene));
                File.Delete(StudioSession.TimelinePathOf(scene));
            }
        }

        private static IEnumerator Frames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        private static VisualElement Bar(StudioWindow of) => of.rootVisualElement.Q("scene-tabs");

        private static string[] Titles(StudioWindow of) =>
            Bar(of).Query<Button>(className: "scene-tab-title").ToList().Select(b => b.text).ToArray();

        private static void Click(Button button)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private Button Tab(string title) =>
            Bar(window).Query<Button>(className: "scene-tab-title").ToList().Single(b => b.text.StartsWith(title, System.StringComparison.Ordinal));

        [UnityTest]
        public IEnumerator AnotherScene_OpensInATabOfItsOwn_AndNothingIsLost()
        {
            yield return Open();
            var first = window.Session;
            first.AddEntity(1, 1);
            first.Select(first.Document.Entities.First().Id);
            window.SceneView.Viewport.Center = new float2(7, 5);
            window.SceneView.Viewport.HalfHeight = 9;

            window.OpenScene(Second);
            yield return Frames(3);

            Assert.IsNull(asked, "nothing is lost, so nothing is asked");
            Assert.AreEqual("ball", window.Session.Document.Entities.Single().Name);
            CollectionAssert.IsSubsetOf(new[] { "FlintTabsFirst ●", "FlintTabsSecond" }, Titles(window));
            Assert.IsTrue(window.hasUnsavedChanges, "the other tab has unsaved work");
            Assert.IsTrue(Tab("FlintTabsSecond").parent.ClassListContains("active"));
            window.SceneView.Viewport.Center = new float2(-3, 0);

            Click(Tab("FlintTabsFirst"));
            yield return Frames(3);

            Assert.AreSame(first, window.Session);
            Assert.AreEqual(2, first.Document.Entities.Count);
            Assert.AreEqual(1, first.Selection.Count);
            Assert.IsTrue(first.CanUndo);
            Assert.AreEqual(7, window.SceneView.Viewport.Center.x, 1e-3f);
            Assert.AreEqual(9, window.SceneView.Viewport.HalfHeight, 1e-3f);
        }

        [UnityTest]
        public IEnumerator ASceneIsFramed_WhenFirstOpened()
        {
            yield return Open();
            window.SceneView.Viewport.HalfHeight = 50;
            window.SceneView.Viewport.Center = new float2(40, 40);

            window.OpenScene(Second);
            yield return Frames(4);

            Assert.AreEqual(0, window.SceneView.Viewport.Center.x, 1e-3f, "its one entity is in the middle");
            Assert.Less(window.SceneView.Viewport.HalfHeight, 16);
        }

        [UnityTest]
        public IEnumerator OpeningAnOpenScene_ShowsItsTab()
        {
            yield return Open();
            window.OpenScene(Second);
            var count = Titles(window).Length;

            window.OpenScene(First);

            Assert.AreEqual(count, Titles(window).Length);
            Assert.AreEqual("box", window.Session.Document.Entities.Single().Name);
        }

        [UnityTest]
        public IEnumerator ClosingATabWithUnsavedWork_Asks()
        {
            yield return Open();
            window.Session.AddEntity(1, 1);
            var count = Titles(window).Length;
            answer = false;

            window.Run("Close scene");

            StringAssert.Contains("FlintTabsFirst", asked);
            Assert.AreEqual(count, Titles(window).Length);

            answer = true;
            window.Run("Close scene");
            yield return Frames(2);

            Assert.AreEqual(count - 1, Titles(window).Length);
            Assert.IsFalse(Titles(window).Any(t => t.StartsWith("FlintTabsFirst", System.StringComparison.Ordinal)));
            Assert.IsFalse(window.hasUnsavedChanges);
            Assert.AreEqual(Text, File.ReadAllText(First));
        }

        [UnityTest]
        public IEnumerator TheCrossOfATab_ClosesIt_AndTheLastOneStays()
        {
            yield return Open();
            window.OpenScene(Second);
            yield return Frames(2);
            while (Titles(window).Length > 1)
            {
                Click(Bar(window).Query<Button>(className: "scene-tab-close").First());
                yield return Frames(2);
            }

            Assert.IsNull(asked);
            Assert.AreEqual(DisplayStyle.None, Bar(window).Q<Button>(className: "scene-tab-close").resolvedStyle.display);
            window.Run("Close scene");
            Assert.AreEqual(1, Titles(window).Length);
        }

        [UnityTest]
        public IEnumerator SavingTheWindow_SavesEveryTab()
        {
            yield return Open();
            window.Session.AddEntity(1, 1);
            window.OpenScene(Second);
            window.Session.AddEntity(2, 2);

            window.SaveChanges();

            Assert.IsFalse(window.hasUnsavedChanges);
            StringAssert.Contains("\"box\"", File.ReadAllText(First));
            Assert.AreNotEqual(Text, File.ReadAllText(First));
            Assert.AreNotEqual(Text.Replace("box", "ball"), File.ReadAllText(Second));
        }

        // What the editor does around a script reload: the window is written out and read into a new one.
        [UnityTest]
        public IEnumerator TheTabsAndTheirUnsavedWork_SurviveAReload()
        {
            yield return Open();
            window.Session.AddEntity(1, 1);
            window.OpenScene(Second);
            yield return Frames(2);
            var titles = Titles(window);
            var written = EditorJsonUtility.ToJson(window);
            window.DiscardChanges();
            window.Close();

            window = ScriptableObject.CreateInstance<StudioWindow>();
            EditorJsonUtility.FromJsonOverwrite(written, window);
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            yield return Frames(6);

            CollectionAssert.AreEqual(titles, Titles(window));
            Assert.AreEqual("ball", window.Session.Document.Entities.Single().Name);
            Assert.IsTrue(window.hasUnsavedChanges);
            window.OpenScene(First);
            Assert.AreEqual(2, window.Session.Document.Entities.Count);
            Assert.IsTrue(window.Session.IsDirty);
        }
    }
}

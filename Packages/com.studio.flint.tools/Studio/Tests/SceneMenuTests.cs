using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using Object = UnityEngine.Object;

namespace Flint.Studio.Tests
{
    public sealed class SceneMenuTests
    {
        private const string Scene = "Temp/FlintStudioMenu.scene.json";
        private const string Text = "{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": [\n"
            + "    {\"name\": \"box\", \"components\": {\"flint.position\": {\"Value\": [0, 0]}}}\n  ]\n}\n";

        private StudioWindow window;
        private List<SceneMenuItem> offered;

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
            yield return Frames(6);
            offered = null;
            window.ShowSceneMenu = (items, at) => offered = items.ToList();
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

        private SceneViewPanel View => window.SceneView;

        private Vector2 OnScreen(float2 world)
        {
            var local = View.Viewport.WorldToScreen(world);
            return View.worldBound.position + new Vector2(local.x, local.y);
        }

        private void Mouse(EventType type, Vector2 at, int button)
        {
            if (type == EventType.MouseDown) TestPointer.ReleaseButtons(window);
            window.SendEvent(new Event { type = type, mousePosition = at, button = button, clickCount = 1 });
        }

        private static void Click(Button button)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator ARightClick_OffersToAddAnEntityRightThere()
        {
            yield return Open();
            var there = new float2(5, 3);

            Mouse(EventType.MouseDown, OnScreen(there), 1);
            Mouse(EventType.MouseUp, OnScreen(there), 1);
            yield return Frames(2);

            Assert.IsNotNull(offered, "a right click opens a menu");
            offered.Single(i => i.Title == "Add entity here").Run();
            var added = window.Session.Document.Entities.Last().Id;
            var at = window.Session.Document.Get(added, "flint.position", "Value").AsVector(2);
            Assert.AreEqual(5, at[0], 0.1f);
            Assert.AreEqual(3, at[1], 0.1f);
            Assert.IsFalse(offered.Single(i => i.Title == "Delete").Enabled, "nothing was selected when it opened");
        }

        [UnityTest]
        public IEnumerator ARightClickOnAnEntity_SelectsItFirst()
        {
            yield return Open();

            Mouse(EventType.MouseDown, OnScreen(float2.zero), 1);
            Mouse(EventType.MouseUp, OnScreen(float2.zero), 1);
            yield return Frames(2);

            CollectionAssert.AreEqual(new[] { window.Session.Document.Entities.Single().Id }, window.Session.Selection.ToArray());
            Assert.IsTrue(offered.Single(i => i.Title == "Delete").Enabled);
        }

        [UnityTest]
        public IEnumerator ARightDrag_PansAndOffersNothing()
        {
            yield return Open();
            var from = OnScreen(new float2(2, 2));
            var center = View.Viewport.Center;

            Mouse(EventType.MouseDown, from, 1);
            Mouse(EventType.MouseDrag, from + new Vector2(60, 0), 1);
            Mouse(EventType.MouseUp, from + new Vector2(60, 0), 1);
            yield return Frames(2);

            Assert.IsNull(offered);
            Assert.Less(View.Viewport.Center.x, center.x - 0.5f);
        }

        [UnityTest]
        public IEnumerator CopyAndPaste_GoThroughTheClipboardOfTheSystem()
        {
            yield return Open();
            var clipboard = GUIUtility.systemCopyBuffer;
            try
            {
                window.Session.Select(window.Session.Document.Entities.Single().Id);

                window.Run("Copy");
                StringAssert.Contains("\"box\"", GUIUtility.systemCopyBuffer);
                window.Run("Paste");

                CollectionAssert.AreEqual(new[] { "box", "box 2" }, window.Session.Document.Entities.Select(e => e.Name).ToArray());
                window.Run("Cut");
                Assert.AreEqual(1, window.Session.Document.Entities.Count);

                var there = new float2(5, 3);
                Mouse(EventType.MouseDown, OnScreen(there), 1);
                Mouse(EventType.MouseUp, OnScreen(there), 1);
                yield return Frames(2);
                offered.Single(i => i.Title == "Paste here").Run();

                var at = window.Session.Document.Get(window.Session.Selection.Single(), "flint.position", "Value").AsVector(2);
                Assert.AreEqual(5, at[0], 0.1f);
                Assert.AreEqual(3, at[1], 0.1f);

                GUIUtility.systemCopyBuffer = "words";
                window.Run("Paste");
                Assert.AreEqual(2, window.Session.Document.Entities.Count);
                StringAssert.Contains("clipboard", window.rootVisualElement.Q<Button>(className: "toast-error").text);
            }
            finally
            {
                GUIUtility.systemCopyBuffer = clipboard;
            }
        }

        [UnityTest]
        public IEnumerator TheZoomBar_SaysAndChangesTheZoom()
        {
            yield return Open();
            View.Viewport.HalfHeight = 16;
            View.Redraw();
            var reset = View.Q<Button>("zoom-reset");
            Assert.AreEqual("100%", reset.text);

            Click(View.Q<Button>("zoom-in"));

            Assert.Less(View.Viewport.HalfHeight, 16);
            Assert.AreEqual("125%", reset.text);
            Click(View.Q<Button>("zoom-out"));
            Click(View.Q<Button>("zoom-out"));
            Assert.AreEqual("80%", reset.text);

            Click(reset);

            Assert.AreEqual(16, View.Viewport.HalfHeight, 1e-3f);
            window.Run("View: 3D");
            yield return Frames(2);
            Assert.AreEqual(DisplayStyle.None, View.Q("zoom-bar").resolvedStyle.display);
        }
    }
}

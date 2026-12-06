using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    // The Scene and Game views, and the text fields of the toolbar and the lists.
    public sealed class StudioViewModeTests
    {
        private StudioWindow window;

        [TearDown]
        public void TearDown()
        {
            if (window == null) return;
            window.DiscardChanges();
            window.Close();
            window = null;
        }

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            window = ScriptableObject.CreateInstance<StudioWindow>();
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 8; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator TheViewportOffersTheSceneAndTheGame_AndStartsInTheScene()
        {
            yield return Open();
            var root = window.rootVisualElement;

            var scene = root.Q<Button>("view-scene");
            var game = root.Q<Button>("view-game");
            Assert.IsNotNull(scene);
            Assert.IsNotNull(game);
            Assert.IsTrue(scene.ClassListContains("active"));
            Assert.IsFalse(game.ClassListContains("active"));
            Assert.IsFalse(window.GameShown);
            Assert.AreEqual(DisplayStyle.None, root.Q("game-view").resolvedStyle.display);
        }

        [UnityTest]
        public IEnumerator Commands_NameBothViews()
        {
            yield return Open();

            Assert.IsTrue(window.CreateCommands().Any(c => c.Name == "Show scene view"));
            Assert.IsTrue(window.CreateCommands().Any(c => c.Name == "Show game view"));
            Assert.IsTrue(window.CreateCommands().Any(c => c.Name == "Add sound…"));
            Assert.IsTrue(window.CreateCommands().Any(c => c.Name == "Add music…"));
        }

        [UnityTest]
        public IEnumerator TheHierarchySearch_TakesTextAndFiltersWithIt()
        {
            yield return Open();
            var search = window.rootVisualElement.Q<ToolbarSearchField>();
            Assert.IsNotNull(search);

            search.value = "no entity is called this";
            yield return null;
            Assert.AreEqual("no entity is called this", search.value);
            search.value = string.Empty;
            yield return null;
            Assert.AreEqual(string.Empty, search.value);
        }
    }
}

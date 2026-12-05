using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using Object = UnityEngine.Object;

namespace Flint.Studio.Tests
{
    public sealed class AssetsMenuTests
    {
        private StudioWindow window;
        private List<SceneMenuItem> offered;
        private string clipboard;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            clipboard = GUIUtility.systemCopyBuffer;
            window = ScriptableObject.CreateInstance<StudioWindow>();
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 8; i++) yield return null;
            offered = null;
            window.ShowSceneMenu = (items, at) => offered = items.ToList();
        }

        [TearDown]
        public void TearDown()
        {
            if (window == null) return;
            GUIUtility.systemCopyBuffer = clipboard;
            window.DiscardChanges();
            window.Close();
            window = null;
        }

        private AssetsPanel Panel => window.rootVisualElement.Q<AssetsPanel>();

        private void Press(VisualElement target, int button)
        {
            TestPointer.ReleaseButtons(window);
            var at = target.worldBound.center;
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = at, button = button, clickCount = 1 });
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = at, button = button, clickCount = 1 });
        }

        [UnityTest]
        public IEnumerator AClickOnAnAsset_SelectsItAndSaysWhereItIs()
        {
            yield return Open();
            var tiles = Panel.Query(className: "asset-tile").ToList();
            var info = Panel.Q<Label>("asset-info");
            Assert.AreEqual(DisplayStyle.None, info.resolvedStyle.display);

            Press(tiles[1], 0);
            yield return null;
            yield return null;

            Assert.IsTrue(tiles[1].ClassListContains("selected"));
            Assert.AreEqual(1, Panel.Query(className: "selected").ToList().Count);
            Assert.AreEqual(DisplayStyle.Flex, info.resolvedStyle.display);
            StringAssert.Contains(Panel.Shown[1].Name, info.text);
            StringAssert.Contains(Panel.Shown[1].Path, info.text);
        }

        [UnityTest]
        public IEnumerator ARightClickOnAnAsset_OffersWhatCanBeDoneWithIt()
        {
            yield return Open();
            var tile = Panel.Query(className: "asset-tile").ToList()[0];

            Press(tile, 1);
            yield return null;

            CollectionAssert.AreEqual(new[] { "Place in the scene", null, "Copy name", "Open its folder" }, offered.Select(i => i.Title).ToArray());
            offered.Single(i => i.Title == "Copy name").Run();
            Assert.AreEqual(Panel.Shown[0].Name, GUIUtility.systemCopyBuffer);
        }

        [UnityTest]
        public IEnumerator ASearchThatFindsNothing_SaysSo()
        {
            yield return Open();
            var empty = Panel.Q<Label>("asset-empty");
            Assert.AreEqual(DisplayStyle.None, empty.resolvedStyle.display);

            Panel.Q<UnityEditor.UIElements.ToolbarSearchField>().value = "no asset is called this";
            yield return null;
            yield return null;

            Assert.AreEqual(DisplayStyle.Flex, empty.resolvedStyle.display);
        }

        [UnityTest]
        public IEnumerator TheCellSizesOfSlicing_AreShownOnlyWhenAskedFor()
        {
            yield return Open();
            var bar = Panel.Q(className: "slice-bar");
            Assert.AreEqual(DisplayStyle.None, bar.resolvedStyle.display);

            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                var toggle = Panel.Q<Button>("slice-toggle");
                submit.target = toggle;
                toggle.SendEvent(submit);
            }

            yield return null;
            yield return null;

            Assert.AreEqual(DisplayStyle.Flex, bar.resolvedStyle.display);
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    public sealed class PanelLayoutWindowTests
    {
        private StudioWindow window;
        private List<SceneMenuItem> offered;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            StudioWindow.ForgetLayout();
            yield return Show();
        }

        private IEnumerator Show()
        {
            window = ScriptableObject.CreateInstance<StudioWindow>();
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            yield return Frames(8);
            offered = null;
            window.ShowSceneMenu = (items, at) => offered = items.ToList();
        }

        private void Close()
        {
            if (window == null) return;
            window.DiscardChanges();
            window.Close();
            window = null;
        }

        [TearDown]
        public void TearDown()
        {
            Close();
            StudioWindow.ForgetLayout();
        }

        private static IEnumerator Frames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        private Button Tab(string title) => window.rootVisualElement.Query<Button>(className: "tab").ToList().Single(b => b.text == title);
        private TabPanel Area(string name) => window.rootVisualElement.Q<TabPanel>(name);
        private string[] TitlesIn(string area) => Area(area).Query<Button>(className: "tab").ToList().Select(b => b.text).ToArray();

        private void Mouse(EventType type, Vector2 at, int button)
        {
            if (type == EventType.MouseDown) TestPointer.ReleaseButtons(window);
            window.SendEvent(new Event { type = type, mousePosition = at, button = button, clickCount = 1 });
        }

        [UnityTest]
        public IEnumerator TheMenuOfATab_MovesItsPanel()
        {
            yield return Open();
            var at = Tab("Console").worldBound.center;

            Mouse(EventType.MouseDown, at, 1);
            Mouse(EventType.MouseUp, at, 1);
            yield return Frames(2);

            Assert.IsFalse(offered.Single(i => i.Title == "Move to the bottom").Enabled, "it is there");
            offered.Single(i => i.Title == "Move to the right").Run();
            yield return Frames(4);

            CollectionAssert.AreEqual(new[] { "Inspector", "Atlas", "Performance", "Console" }, TitlesIn("area-right"));
            CollectionAssert.AreEqual(new[] { "Assets", "Animation" }, TitlesIn("area-bottom"));
            var console = window.rootVisualElement.Q<ConsolePanel>();
            Assert.AreSame(Area("area-right"), console.GetFirstAncestorOfType<TabPanel>());
            Assert.Greater(console.resolvedStyle.height, 50, "the moved panel is on show");
        }

        [UnityTest]
        public IEnumerator DraggingATab_PutsItsPanelWhereItIsDropped()
        {
            yield return Open();
            var from = Tab("Animation").worldBound.center;
            var first = Tab("Inspector").worldBound;
            var to = new Vector2(first.xMin + 3, first.center.y);

            Mouse(EventType.MouseDown, from, 0);
            Mouse(EventType.MouseDrag, from + new Vector2(0, -40), 0);
            Mouse(EventType.MouseDrag, to, 0);
            Mouse(EventType.MouseUp, to, 0);
            yield return Frames(4);

            CollectionAssert.AreEqual(new[] { "Animation", "Inspector", "Atlas", "Performance" }, TitlesIn("area-right"));
        }

        [UnityTest]
        public IEnumerator TheLayout_IsKept_AndCanBeReset()
        {
            yield return Open();
            window.MovePanel("Hierarchy", PanelArea.Right);
            yield return Frames(3);
            Assert.AreEqual(DisplayStyle.Flex, Area("area-left").Q("area-empty").resolvedStyle.display);
            Close();

            yield return Show();

            CollectionAssert.Contains(TitlesIn("area-right"), "Hierarchy");
            window.Run("Reset layout");
            yield return Frames(3);

            CollectionAssert.AreEqual(new[] { "Hierarchy" }, TitlesIn("area-left"));
            Assert.AreEqual(DisplayStyle.None, Area("area-left").Q("area-empty").resolvedStyle.display);
        }

        [UnityTest]
        public IEnumerator ShowingAPanel_FindsItWhereverItIs_AndUnhidesItsPlace()
        {
            yield return Open();
            window.MovePanel("Console", PanelArea.Left);
            window.Run("Show assets");
            Area("area-left").Show(window.rootVisualElement.Q<HierarchyPanel>());
            window.Run("Toggle hierarchy");
            yield return Frames(4);

            window.Run("Show console");
            yield return Frames(4);

            Assert.IsFalse(window.rootVisualElement.Q<Dock>("dock-left").Hidden);
            Assert.AreSame(window.rootVisualElement.Q<ConsolePanel>(), Area("area-left").Current);
        }
    }
}

using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using Object = UnityEngine.Object;

namespace Flint.Studio.Tests
{
    // How the Studio looks and handles, in the real window. Needs a graphics device.
    public sealed class StudioLookTests
    {
        private const string Folder = "Packages/com.bilgehandk.flint.tools/Studio/UI/";

        private sealed class Blank : EditorWindow { }

        private EditorWindow window;

        [TearDown]
        public void TearDown()
        {
            if (window is StudioWindow studio) studio.DiscardChanges();
            if (window != null) window.Close();
            window = null;
            Dock.Forget("dock-bottom");
        }

        private static void NeedsGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
        }

        private static IEnumerator Frames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        private IEnumerator OpenStudio()
        {
            NeedsGraphics();
            var studio = ScriptableObject.CreateInstance<StudioWindow>();
            window = studio;
            studio.position = new Rect(10, 10, 1200, 700);
            studio.Show();
            yield return Frames(8);
        }

        private static void Click(Button button)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator InTheApplication_ScrollBarsAreThinAndTabsAreNotButtons()
        {
            NeedsGraphics();
            window = ScriptableObject.CreateInstance<Blank>();
            window.position = new Rect(10, 10, 400, 300);
            window.Show();
            var root = window.rootVisualElement;
            root.AddToClassList("app");
            root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(Folder + "Studio.uss"));
            root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(Folder + "App/StudioApp.uss"));
            var scroll = new ScrollView { verticalScrollerVisibility = ScrollerVisibility.AlwaysVisible };
            scroll.style.height = 100;
            var tabs = new TabPanel();
            tabs.Add("One", new VisualElement());
            tabs.Add("Two", new VisualElement());
            root.Add(scroll);
            root.Add(tabs);
            yield return Frames(5);

            Assert.LessOrEqual(scroll.verticalScroller.resolvedStyle.width, 10);
            var other = root.Query<Button>(className: "tab").ToList()[1];
            Assert.AreEqual(0, other.resolvedStyle.backgroundColor.a, 0.01f, "a tab that is not shown has no button face");
        }

        [UnityTest]
        public IEnumerator InTheApplication_TheHintOfASearchBoxIsDimmerThanWhatIsTyped()
        {
            NeedsGraphics();
            window = ScriptableObject.CreateInstance<Blank>();
            window.position = new Rect(10, 10, 400, 300);
            window.Show();
            var root = window.rootVisualElement;
            root.AddToClassList("app");
            root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(Folder + "Studio.uss"));
            root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(Folder + "App/StudioApp.uss"));
            var field = new TextField();
            field.textEdition.placeholder = "Search things";
            root.Add(field);
            yield return Frames(5);

            var input = field.Q(className: "unity-base-text-field__input--placeholder");
            var hint = input.Q<TextElement>();
            Assert.AreEqual("Search things", field.textEdition.placeholder);
            Assert.Less(hint.resolvedStyle.color.r, 0.65f);
        }

        [UnityTest]
        public IEnumerator Tabs_AreOnlyAsWideAsTheirNames()
        {
            yield return OpenStudio();

            foreach (var tab in window.rootVisualElement.Query<Button>(className: "tab").ToList())
                if (tab.resolvedStyle.width > 0)
                    Assert.Less(tab.resolvedStyle.width, 130, tab.text);
        }

        [UnityTest]
        public IEnumerator ClickingTheShownTabOfTheLowerPanel_FoldsItDownToItsTabs()
        {
            yield return OpenStudio();
            var assets = window.rootVisualElement.Q<AssetsPanel>();
            var lower = assets.GetFirstAncestorOfType<TabPanel>();
            var tab = lower.Query<Button>(className: "tab").ToList().Single(b => b.text == "Assets");
            var open = lower.resolvedStyle.height;
            Assert.Greater(open, 120);

            Click(tab);
            yield return Frames(6);

            Assert.IsTrue(lower.Folded);
            Assert.Less(lower.resolvedStyle.height, 40, "only the tabs stay");
            Assert.Greater(tab.resolvedStyle.height, 10);

            Click(tab);
            yield return Frames(6);

            Assert.IsFalse(lower.Folded);
            Assert.AreEqual(open, lower.resolvedStyle.height, 3);
        }

        [UnityTest]
        public IEnumerator ShowingAPanelOfAFoldedTabBar_UnfoldsIt()
        {
            yield return OpenStudio();
            var studio = (StudioWindow)window;
            var lower = window.rootVisualElement.Q<AssetsPanel>().GetFirstAncestorOfType<TabPanel>();
            Click(lower.Query<Button>(className: "tab").ToList().Single(b => b.text == "Assets"));
            yield return Frames(6);

            studio.Run("Show console");
            yield return Frames(6);

            Assert.IsFalse(lower.Folded);
            Assert.Greater(lower.resolvedStyle.height, 120);
        }

        [UnityTest]
        public IEnumerator EverySearchBox_SaysWhatItSearches()
        {
            yield return OpenStudio();
            var root = window.rootVisualElement;

            Assert.AreEqual("Search entities", root.Q<HierarchyPanel>().Q<ToolbarSearchField>().placeholderText);
            Assert.AreEqual("Search assets", root.Q<AssetsPanel>().Q<ToolbarSearchField>().placeholderText);
            Assert.AreEqual("Search messages", root.Q<TextField>("console-search").textEdition.placeholder);
        }
    }
}

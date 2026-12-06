using System.Collections;
using System.Collections.Generic;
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
    public sealed class AssetsMenuTests
    {
        private const string Source = "Assets/Game/Source";
        private const string Prefab = Source + "/zz-menu-asset.prefab.json";
        private const string Renamed = Source + "/zz-menu-renamed.prefab.json";
        private const string Table = Source + "/zz-menu-asset.table.json";
        private const string RenamedTable = Source + "/zz-menu-renamed.table.json";
        private const string User = Source + "/zz-menu-user.scene.json";
        private const string Trash = "Temp/FlintStudioTrash";

        private StudioWindow window;
        private List<SceneMenuItem> offered;
        private string clipboard;
        private string asked;
        private bool wrote;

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

        // A prefab of its own in the source folder, with a scene that links to it.
        private IEnumerator OpenWithAPrefab()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            wrote = true;
            File.WriteAllText(Prefab, "{\"format\": \"flint.scene\", \"version\": 1, \"entities\": [{\"name\": \"thing\"}]}");
            File.WriteAllText(User, "{\"format\": \"flint.scene\", \"version\": 1, \"entities\": [{\"name\": \"a\", \"prefab\": \"zz-menu-asset\"}]}");
            yield return Open();
            window.TrashFolder = Trash;
            asked = null;
            window.Ask = (title, message, ok, confirmed) =>
            {
                asked = message;
                confirmed();
            };
            Panel.Q<UnityEditor.UIElements.ToolbarSearchField>().value = "zz-menu-asset";
            for (var i = 0; i < 3; i++) yield return null;
            Press(Panel.Query(className: "asset-tile").ToList().Single(), 1);
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null)
            {
                GUIUtility.systemCopyBuffer = clipboard;
                window.DiscardChanges();
                window.Close();
                window = null;
            }

            if (!wrote) return;
            wrote = false;
            foreach (var file in new[] { Prefab, Renamed, User, Table, RenamedTable })
            {
                File.Delete(file);
                File.Delete(file + ".meta");
            }

            if (Directory.Exists(Trash)) Directory.Delete(Trash, true);
            UnityEditor.AssetDatabase.Refresh();
        }

        private void Key(VisualElement target, KeyCode key)
        {
            using var pressed = KeyDownEvent.GetPooled('\0', key, EventModifiers.None);
            pressed.target = target;
            target.SendEvent(pressed);
        }

        [UnityTest]
        public IEnumerator Renaming_HappensInThePlaceOfTheName_AndTakesTheLinksAlong()
        {
            yield return OpenWithAPrefab();
            offered.Single(i => i.Title == "Rename…").Run();
            yield return null;
            var field = Panel.Q<TextField>("asset-rename");
            Assert.AreEqual("zz-menu-asset", field.value);

            field.value = "zz-menu-renamed";
            Key(field.Q("unity-text-input"), KeyCode.Return);
            for (var i = 0; i < 3; i++) yield return null;

            Assert.IsTrue(File.Exists(Renamed) && !File.Exists(Prefab));
            StringAssert.Contains("\"prefab\": \"zz-menu-renamed\"", File.ReadAllText(User));
            Assert.IsNull(Panel.Q<TextField>("asset-rename"));
            Assert.IsNull(asked, "no code names it, so nothing is asked");
        }

        [UnityTest]
        public IEnumerator EscapeLeavesTheNameAsItWas()
        {
            yield return OpenWithAPrefab();
            offered.Single(i => i.Title == "Rename…").Run();
            yield return null;
            var field = Panel.Q<TextField>("asset-rename");

            field.value = "zz-menu-renamed";
            Key(field.Q("unity-text-input"), KeyCode.Escape);
            yield return null;

            Assert.IsTrue(File.Exists(Prefab) && !File.Exists(Renamed));
            Assert.IsNull(Panel.Q<TextField>("asset-rename"));
        }

        [UnityTest]
        public IEnumerator Deleting_SaysWhoUsesIt_AndCanBeTakenBack()
        {
            yield return OpenWithAPrefab();

            offered.Single(i => i.Title == "Delete").Run();
            for (var i = 0; i < 3; i++) yield return null;

            StringAssert.Contains("zz-menu-user.scene.json", asked);
            Assert.IsFalse(File.Exists(Prefab));
            Assert.IsEmpty(Panel.Shown);

            window.Run("Restore deleted asset");
            for (var i = 0; i < 3; i++) yield return null;

            Assert.IsTrue(File.Exists(Prefab));
            Assert.AreEqual(1, Panel.Shown.Count);
        }

        [UnityTest]
        public IEnumerator AnEditorThatShowsARenamedFile_FollowsIt()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            wrote = true;
            TableDocument.Empty().Save(Table);
            yield return Open();
            TableEditorWindow.OpenFile(Table);
            var editor = UnityEditor.EditorWindow.GetWindow<TableEditorWindow>();
            try
            {
                for (var i = 0; i < 4; i++) yield return null;
                Panel.Q<UnityEditor.UIElements.ToolbarSearchField>().value = "zz-menu-asset";
                for (var i = 0; i < 3; i++) yield return null;
                Press(Panel.Query(className: "asset-tile").ToList().Single(), 1);
                yield return null;
                offered.Single(i => i.Title == "Rename…").Run();
                yield return null;
                var field = Panel.Q<TextField>("asset-rename");

                field.value = "zz-menu-renamed";
                Key(field.Q("unity-text-input"), KeyCode.Return);
                for (var i = 0; i < 3; i++) yield return null;

                Assert.AreEqual("zz-menu-renamed.table.json", editor.rootVisualElement.Q<DropdownField>("file").value);
            }
            finally
            {
                editor.DiscardChanges();
                editor.Close();
            }
        }

        [UnityTest]
        public IEnumerator RenamingAnAssetOutOfSight_BringsItIntoView()
        {
            yield return Open();
            var last = Panel.Shown.Last();

            Panel.BeginRename(last);
            for (var i = 0; i < 4; i++) yield return null;

            var field = Panel.Q<TextField>("asset-rename");
            var view = Panel.Q<ScrollView>().contentViewport.worldBound;
            Assert.Less(field.worldBound.center.y, view.yMax);
            Assert.Greater(field.worldBound.center.y, view.yMin);
        }

        [UnityTest]
        public IEnumerator UnsavedWork_RefusesADeletion()
        {
            yield return OpenWithAPrefab();
            window.Session.AddEntity(0, 0, null);

            offered.Single(i => i.Title == "Delete").Run();
            yield return null;

            Assert.IsTrue(File.Exists(Prefab));
            Assert.IsNull(asked);
            StringAssert.Contains("Save", window.rootVisualElement.Q<Button>(className: "toast-error").text);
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

            CollectionAssert.AreEqual(new[] { "Place in the scene", null, "Rename…", "Delete", null, "Copy name", "Open its folder" }, offered.Select(i => i.Title).ToArray());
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

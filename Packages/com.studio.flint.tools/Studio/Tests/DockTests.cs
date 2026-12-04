using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    public sealed class DockTests
    {
        private const string Key = "test-dock";

        [TearDown]
        public void TearDown() => Dock.Forget(Key);

        [Test]
        public void ASize_IsRememberedAndNeverTooSmallToGrabAgain()
        {
            Assert.AreEqual(220, Dock.SizeOf(Key, 220));

            Dock.Remember(Key, 340);
            Assert.AreEqual(340, Dock.SizeOf(Key, 220));

            Dock.Remember(Key, 3);
            Assert.AreEqual(340, Dock.SizeOf(Key, 220), "a hidden pane measures next to nothing");
            Dock.Remember(Key, float.NaN);
            Assert.AreEqual(340, Dock.SizeOf(Key, 220));
        }

        [UnityTest]
        public IEnumerator EveryPanelOfTheStudio_CanBeResizedAndHidden()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            var window = ScriptableObject.CreateInstance<StudioWindow>();
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 5; i++) yield return null;
            try
            {
                var root = window.rootVisualElement;
                var docks = root.Query<Dock>().ToList();
                CollectionAssert.IsSupersetOf(docks.Select(d => d.name), new[] { "dock-left", "dock-right", "dock-bottom", "dock-problems" });
                var thumbnails = root.Q<Slider>("asset-size");
                var before = thumbnails.value;
                thumbnails.value = 112;
                for (var i = 0; i < 3; i++) yield return null;
                Assert.AreEqual(112, root.Q(className: "asset-picture").resolvedStyle.width, 1);
                thumbnails.value = before;

                var hierarchy = root.Q<HierarchyPanel>();
                Assert.Greater(hierarchy.resolvedStyle.width, 100);
                window.CreateCommands().Single(c => c.Name == "Toggle hierarchy").Run();
                for (var i = 0; i < 5; i++) yield return null;
                Assert.IsTrue(root.Q<Dock>("dock-left").Hidden);
                window.CreateCommands().Single(c => c.Name == "Toggle hierarchy").Run();
                for (var i = 0; i < 5; i++) yield return null;
                Assert.IsFalse(root.Q<Dock>("dock-left").Hidden);
                Assert.Greater(hierarchy.resolvedStyle.width, 100);
            }
            finally
            {
                window.DiscardChanges();
                window.Close();
            }
        }

        [UnityTest]
        public IEnumerator TheOtherWindows_HaveResizableSidesToo()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            foreach (var type in new[] { typeof(AnimationEditorWindow), typeof(EffectEditorWindow), typeof(UiDesignerWindow) })
            {
                var window = (UnityEditor.EditorWindow)ScriptableObject.CreateInstance(type);
                window.position = new Rect(10, 10, 1200, 700);
                window.Show();
                for (var i = 0; i < 5; i++) yield return null;
                var docks = window.rootVisualElement.Query<Dock>().ToList().Count;
                window.Close();

                Assert.GreaterOrEqual(docks, 2, type.Name);
            }
        }
    }
}

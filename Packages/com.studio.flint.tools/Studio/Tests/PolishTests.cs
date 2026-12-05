using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    public sealed class PolishTests
    {
        private StudioWindow window;
        private List<SceneMenuItem> offered;

        [TearDown]
        public void TearDown()
        {
            if (window != null)
            {
                window.DiscardChanges();
                window.Close();
                window = null;
            }

            PlayerPrefs.DeleteKey(InterfaceScale.Key);
        }

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            window = ScriptableObject.CreateInstance<StudioWindow>();
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 8; i++) yield return null;
            offered = null;
            window.ShowSceneMenu = (items, at) => offered = items.ToList();
        }

        private static TilemapDocument Map()
        {
            var map = TilemapDocument.Empty();
            map.AddKind("a", true);
            map.AddKind("b", false);
            map.AddKind("c", true);
            map.Paint(new[] { new int2(0, 0) }, 0);
            map.Paint(new[] { new int2(1, 0) }, 1);
            map.Paint(new[] { new int2(2, 0) }, 2);
            return map;
        }

        [Test]
        public void RemovingAKindOfTile_EmptiesItsCells_AndKeepsTheOthers()
        {
            var map = Map();

            map.RemoveKind(0);

            CollectionAssert.AreEqual(new[] { "b", "c" }, map.Kinds.Select(k => k.Sprite).ToArray());
            Assert.AreEqual(-1, map.KindAt(new int2(0, 0)));
            Assert.AreEqual(0, map.KindAt(new int2(1, 0)));
            Assert.AreEqual(1, map.KindAt(new int2(2, 0)));
            Assert.AreEqual(new int2(2, 1), map.Size, "the painted rectangle is what is left");
            map.Undo();
            Assert.AreEqual(3, map.Kinds.Count);
            Assert.AreEqual(0, map.KindAt(new int2(0, 0)));
        }

        [Test]
        public void ThereIsNoKindToRemove_Throws()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => Map().RemoveKind(3));
        }

        [UnityTest]
        public IEnumerator ARightClickOnATileOfThePalette_RemovesIt()
        {
            yield return Open();
            window.Run("Tool: Paint");
            window.Session.Tiles.AddKind("zz-first", true);
            window.Session.Tiles.AddKind("zz-second", true);
            for (var i = 0; i < 3; i++) yield return null;
            var count = window.Session.Tiles.Kinds.Count;
            var entries = window.rootVisualElement.Q<TilePalette>().Query(className: "tile-entry").ToList();
            var at = entries[count - 2].Q(className: "tile-button").worldBound.center;

            TestPointer.ReleaseButtons(window);
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = at, button = 1, clickCount = 1 });
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = at, button = 1, clickCount = 1 });
            yield return null;
            offered.Single(i => i.Title == "Remove from the map").Run();
            yield return null;

            Assert.AreEqual(count - 1, window.Session.Tiles.Kinds.Count);
            Assert.AreEqual("zz-second", window.Session.Tiles.Kinds.Last().Sprite);
        }

        [UnityTest]
        public IEnumerator DistractionFree_LeavesTheScene_AndPutsBackWhatWasThere()
        {
            yield return Open();
            Dock Of(string name) => window.rootVisualElement.Q<Dock>(name);
            window.Run("Toggle assets");
            var before = window.SceneView.resolvedStyle.width;

            window.Run("Distraction free");
            for (var i = 0; i < 5; i++) yield return null;

            Assert.IsTrue(Of("dock-left").Hidden && Of("dock-right").Hidden && Of("dock-bottom").Hidden);
            Assert.Greater(window.SceneView.resolvedStyle.width, before + 300);

            window.Run("Distraction free");
            for (var i = 0; i < 5; i++) yield return null;

            Assert.IsFalse(Of("dock-left").Hidden || Of("dock-right").Hidden);
            Assert.IsTrue(Of("dock-bottom").Hidden, "it was hidden before");
        }

        [Test]
        public void TheSizeOfTheInterface_FollowsTheScreen_TimesWhatWasChosen()
        {
            PlayerPrefs.DeleteKey(InterfaceScale.Key);
            Assert.AreEqual(1, InterfaceScale.Chosen);
            Assert.AreEqual(1, InterfaceScale.Of(96), 1e-4f);
            Assert.AreEqual(2, InterfaceScale.Of(227), 1e-4f);

            InterfaceScale.Chosen = 1.25f;

            Assert.AreEqual(1.25f, InterfaceScale.Of(96), 1e-4f);
            Assert.AreEqual(2.5f, InterfaceScale.Of(227), 1e-4f);
            CollectionAssert.Contains(InterfaceScale.Choices, 1.25f);
            PlayerPrefs.SetFloat(InterfaceScale.Key, 40);
            Assert.AreEqual(1, InterfaceScale.Chosen, "a size that is not offered is not taken");
        }
    }
}

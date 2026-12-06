using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.ShortcutManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    // The animation editor window, driven like a user would. Needs a graphics device.
    public sealed class AnimationEditorWindowTests
    {
        private const string Folder = "Temp/FlintAnimationEditor";
        private const string Cache = "Temp/FlintAnimationEditorCache";

        private AnimationEditorWindow window;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            Clean();
            Directory.CreateDirectory(Folder + "/art.atlas");
            foreach (var name in new[] { "walk", "walk1", "walk2", "idle" })
            {
                var picture = new Texture2D(8, 8);
                File.WriteAllBytes($"{Folder}/art.atlas/{name}.png", picture.EncodeToPNG());
                Object.DestroyImmediate(picture);
            }

            File.WriteAllText(Folder + "/other.anim.json",
                "{\"format\": \"flint.animations\", \"version\": 1, \"clips\": [{\"name\": \"taken\", \"fps\": 1, \"frames\": [\"idle\"]}]}");
            window = ScriptableObject.CreateInstance<AnimationEditorWindow>();
            Set("folder", Folder);
            Set("cache", Cache);
            Set("path", Folder + "/other.anim.json");
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 5; i++) yield return null;
        }

        private void Set(string field, string value)
        {
            for (var type = typeof(AnimationEditorWindow); type != null; type = type.BaseType)
            {
                var found = type.GetField(field, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (found == null) continue;
                found.SetValue(window, value);
                return;
            }

            Assert.Fail("no field " + field);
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

            Clean();
        }

        private static void Clean()
        {
            foreach (var folder in new[] { Folder, Cache })
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private VisualElement Root => window.rootVisualElement;
        private System.Collections.Generic.List<VisualElement> Cells => Root.Query<VisualElement>(className: "anim-frame").ToList();
        private EditedClip Clip => window.Document.Find(window.Selected);
        private string Frames => string.Join(" ", Clip.Frames.Select(f => f.Sprite));
        private Label Time => Root.Q<Label>("time");

        private IEnumerator Click(VisualElement element)
        {
            yield return null;
            var at = element.worldBound.center;
            TestPointer.ReleaseButtons(window);
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = at, button = 0, clickCount = 1 });
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = at, button = 0, clickCount = 1 });
        }

        private IEnumerator NewWalk()
        {
            yield return Open();
            window.New();
            Root.Q<ToolbarSearchField>("sprite-filter").value = "walk";
            window.AddClipFromFilter();
        }

        [UnityTest]
        public IEnumerator NewFile_AndAClipFromTheFilteredSprites_PlaysAndSaves()
        {
            yield return NewWalk();
            Assert.IsTrue(File.Exists(Folder + "/clips.anim.json"));
            Assert.AreEqual("walk", window.Selected);
            Assert.AreEqual("walk walk1 walk2", Frames);
            Assert.AreEqual(3, Cells.Count);
            var preview = Root.Q<Image>("anim-preview");
            Assert.IsNotNull(preview.image);
            var first = preview.uv;
            window.SaveChanges();
            StringAssert.Contains("\"walk2\"", File.ReadAllText(Folder + "/clips.anim.json"));

            Assert.IsFalse(window.Playing);
            window.Advance(1);
            Assert.AreEqual(first, preview.uv, "time stands still until Play");
            window.Playing = true;
            // Eight frames a second.
            window.Advance(0.13f);
            Assert.AreNotEqual(first, preview.uv);
            StringAssert.Contains("frame 2 / 3", Time.text);
            Assert.IsTrue(Cells[1].ClassListContains("playing"));
            Root.Q<Slider>("speed").value = 2;
            window.Advance(0.065f);
            StringAssert.Contains("frame 3 / 3", Time.text);
        }

        // All frames share the atlas texture, so only the rectangle changes; the picture must still be drawn again.
        [UnityTest]
        public IEnumerator Preview_IsDrawnAgain_WhenTheFrameChanges()
        {
            yield return NewWalk();
            var preview = Root.Q<Image>("anim-preview");
            var drawn = 0;
            preview.generateVisualContent += _ => drawn++;
            for (var i = 0; i < 3; i++) yield return null;
            var before = drawn;
            window.Playing = true;
            window.Advance(0.13f);
            window.Playing = false;
            for (var i = 0; i < 3; i++)
            {
                window.Repaint();
                yield return null;
            }

            Assert.Greater(drawn, before);
        }

        [UnityTest]
        public IEnumerator EditingAClip_KeepsTheField()
        {
            yield return NewWalk();
            var fps = Root.Q<FloatField>("fps");
            fps.value = 12;
            Assert.AreSame(fps, Root.Q<FloatField>("fps"), "replaced while the player is typing in it");
            Assert.AreEqual(12, Clip.Fps);
            window.Document.Undo();
            Assert.AreEqual(8, Root.Q<FloatField>("fps").value, "the fields follow undo");
        }

        [UnityTest]
        public IEnumerator AClipThatDoesNotLoop_StopsAtItsEnd_AndPlayStartsItAgain()
        {
            yield return NewWalk();
            Root.Q<Toggle>("loop").value = false;
            window.Playing = true;
            window.Advance(10);
            Assert.IsFalse(window.Playing);
            StringAssert.Contains("frame 3 / 3", Time.text);
            window.Playing = true;
            StringAssert.Contains("frame 1 / 3", Time.text);
        }

        [UnityTest]
        public IEnumerator Timeline_SelectsFrames_AndTheButtonsRearrangeThem()
        {
            yield return NewWalk();
            yield return Click(Cells[1]);
            Assert.AreEqual(1, window.Frame);
            StringAssert.Contains("frame 2 / 3", Time.text, "the preview shows the chosen frame");
            window.MoveFrame(-1);
            Assert.AreEqual("walk1 walk walk2", Frames);
            Assert.AreEqual(0, window.Frame);
            window.MoveFrame(-1);
            Assert.AreEqual("walk1 walk walk2", Frames, "already first");
            window.DuplicateFrame();
            Assert.AreEqual("walk1 walk1 walk walk2", Frames);
            Assert.AreEqual(1, window.Frame);
            window.RemoveFrame();
            Assert.AreEqual("walk1 walk walk2", Frames);
            window.AddFrame("idle");
            Assert.AreEqual("walk1 walk idle walk2", Frames);
            Assert.AreEqual(2, window.Frame);

            // A longer frame is a wider cell.
            Root.Q<FloatField>("duration").value = 0.5f;
            Assert.AreEqual(0.5f, Clip.Frames[2].Duration);
            yield return null;
            yield return null;
            Assert.Greater(Cells[2].worldBound.width, 2 * Cells[0].worldBound.width);
            Root.Q<FloatField>("duration").value = 0;
            Assert.IsNull(Clip.Frames[2].Duration);
            Root.Q<DropdownField>("sprite").value = "walk2";
            Assert.AreEqual("walk1 walk walk2 walk2", Frames);
        }

        [UnityTest]
        public IEnumerator ClipsCanBeRenamedAndDeleted_AndProblemsAreListed()
        {
            yield return NewWalk();
            var problems = Root.Q<Label>("anim-problems");
            Assert.IsEmpty(problems.text);
            Root.Q<TextField>("clip-name").value = "taken";
            Assert.AreEqual("taken", window.Selected);
            StringAssert.Contains("another file", problems.text);
            Root.Q<TextField>("clip-name").value = "";
            Assert.AreEqual("taken", window.Selected, "a refused name changes nothing");
            Root.Q<FloatField>("fps").value = 4;
            Assert.AreEqual(4, Clip.Fps);
            Root.Q<FloatField>("fps").value = -1;
            Assert.AreEqual(4, Root.Q<FloatField>("fps").value);
            window.Document.Undo();
            window.RemoveClip();
            Assert.IsNull(window.Selected);
            Assert.IsEmpty(window.Document.Clips);
            Assert.AreEqual(0, Cells.Count);
        }

        [UnityTest]
        public IEnumerator OpeningAClipByName_SelectsIt()
        {
            yield return Open();
            window.Select("taken");
            Assert.AreEqual("taken", window.Selected);
            Assert.AreEqual(1, Cells.Count);
        }

        // The editor's own undo and save shortcuts win unless a window registers its own.
        [TestCase("Flint UI Designer")]
        [TestCase("Flint Animation Editor")]
        public void DocumentWindows_OwnTheirSaveAndUndoShortcuts(string title)
        {
            var ids = ShortcutManager.instance.GetAvailableShortcutIds().ToList();
            foreach (var action in new[] { "Save", "Undo", "Redo" }) CollectionAssert.Contains(ids, title + "/" + action);
        }
    }
}

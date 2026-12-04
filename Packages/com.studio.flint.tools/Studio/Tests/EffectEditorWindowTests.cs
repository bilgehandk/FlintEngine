using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using Object = UnityEngine.Object;

namespace Flint.Studio.Tests
{
    // The effect editor window, driven like a user would. Needs a graphics device.
    public sealed class EffectEditorWindowTests
    {
        private const string Folder = "Temp/FlintEffectEditor";
        private const string Cache = "Temp/FlintEffectEditorCache";

        private EffectEditorWindow window;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            Clean();
            Directory.CreateDirectory(Folder + "/art.atlas");
            var picture = new Texture2D(16, 16);
            var white = Enumerable.Repeat(new Color32(255, 255, 255, 255), 256).ToArray();
            picture.SetPixels32(white);
            File.WriteAllBytes(Folder + "/art.atlas/dot.png", picture.EncodeToPNG());
            Object.DestroyImmediate(picture);
            window = ScriptableObject.CreateInstance<EffectEditorWindow>();
            Set("folder", Folder);
            Set("cache", Cache);
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 5; i++) yield return null;
        }

        private void Set(string field, string value)
        {
            for (var type = typeof(EffectEditorWindow); type != null; type = type.BaseType)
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
        private Effect2D Effect => window.Document.Find(window.Selected).Value.Effect;

        // Pixels of the preview that are not the background.
        private int Lit()
        {
            var texture = (RenderTexture)Root.Q<Image>("effect-preview").image;
            var previous = RenderTexture.active;
            var read = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = texture;
                read.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                var pixels = read.GetPixels32();
                var background = pixels[0];
                return pixels.Count(p => p.r != background.r || p.g != background.g || p.b != background.b);
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(read);
            }
        }

        [UnityTest]
        public IEnumerator BeforeABuild_TheUnsavedWorkOfAPageIsSaved_AndAFileThatRefusesKeepsItUnsaved()
        {
            yield return Open();
            window.New();
            var name = window.Document.Add("dot");
            Assert.IsTrue(window.hasUnsavedChanges);
            var file = Directory.GetFiles(Folder, "*.fx.json").Single();

            File.SetAttributes(file, FileAttributes.ReadOnly);
            Assert.IsFalse(StudioShell.SaveUnsaved(new[] { window }));
            Assert.IsTrue(window.hasUnsavedChanges, "the work is still only in the window");

            File.SetAttributes(file, FileAttributes.Normal);
            Assert.IsTrue(StudioShell.SaveUnsaved(new[] { window }));
            Assert.IsFalse(window.hasUnsavedChanges);
            StringAssert.Contains(name, File.ReadAllText(file));
        }

        [UnityTest]
        public IEnumerator AddingAPreset_ShowsItsParticles_AndSaves()
        {
            yield return Open();
            window.New();
            window.AddEffect("pickup");
            yield return null;
            yield return null;
            Assert.AreEqual("pickup", window.Selected);
            window.Playing = false;
            window.Burst();
            Assert.AreEqual(Effect.Burst, window.Particles);
            window.Step(0.05f);
            Assert.Greater(Lit(), 0, "particles are drawn");
            StringAssert.Contains(window.Particles + " particles", Root.Q<Label>("effect-count").text);
            window.Step(10);
            Assert.AreEqual(0, window.Particles);
            Assert.AreEqual(0, Lit());
            window.SaveChanges();
            StringAssert.Contains("\"pickup\"", File.ReadAllText(Folder + "/effects.fx.json"));
        }

        [UnityTest]
        public IEnumerator Playing_RepeatsBursts_AndFlows()
        {
            yield return Open();
            window.New();
            window.AddEffect("pickup");
            window.Playing = false;
            window.Advance(1);
            Assert.AreEqual(0, window.Particles, "paused");
            window.Playing = true;
            Assert.AreEqual(Effect.Burst, window.Particles, "it starts with a burst");
            // The sparks die within half a second, so any seen after one second belong to a later burst.
            var later = 0;
            for (var i = 1; i <= 100; i++)
            {
                window.Advance(0.02f);
                if (i == 40) Assert.AreEqual(0, window.Particles, "the first burst is gone");
                if (i > 50) later = Math.Max(later, window.Particles);
            }

            Assert.AreEqual(Effect.Burst, later, "bursts again and again");

            window.AddEffect("smoke");
            window.Playing = true;
            for (var i = 0; i < 25; i++) window.Advance(0.02f);
            Assert.AreEqual(Effect.Rate * 0.5f, window.Particles, 2);
        }

        [UnityTest]
        public IEnumerator EditingAnEffect_KeepsTheFieldAndTheParticlesInTheAir()
        {
            yield return Open();
            window.New();
            window.AddEffect("explosion");
            yield return null;
            window.Playing = false;
            window.Burst();
            var alive = window.Particles;
            Assert.Greater(alive, 0);
            var burst = Root.Q<IntegerField>("burst");
            burst.value = 5;
            Assert.AreSame(burst, Root.Q<IntegerField>("burst"), "replaced while the player is typing in it");
            Root.Q<TextField>("colorStart").value = "#00FF00";
            Assert.AreEqual(alive, window.Particles, "editing does not clear the preview");
        }

        [UnityTest]
        public IEnumerator Properties_ChangeTheEffect_AndRefusedValuesGoBack()
        {
            yield return Open();
            window.New();
            window.AddEffect("explosion");
            yield return null;
            Root.Q<IntegerField>("burst").value = 7;
            Assert.AreEqual(7, Effect.Burst);
            window.Playing = false;
            window.Burst();
            Assert.AreEqual(7, window.Particles, "the preview uses the new settings");
            Root.Q<Vector2Field>("lifetime").value = new Vector2(2, 3);
            Assert.AreEqual(new float2(2, 3), Effect.Lifetime);
            Root.Q<Vector2Field>("lifetime").value = new Vector2(0, 3);
            Assert.AreEqual(new float2(2, 3), Effect.Lifetime);
            Assert.AreEqual(new Vector2(2, 3), Root.Q<Vector2Field>("lifetime").value);
            Root.Q<Vector2Field>("angle").value = new Vector2(0, 90);
            Assert.AreEqual(math.PI / 2, Effect.Angle.y, 1e-4f);
            Root.Q<Vector2Field>("speed").value = new Vector2(1, 2);
            Root.Q<Vector2Field>("gravity").value = new Vector2(0, -3);
            Root.Q<Vector2Field>("size").value = new Vector2(2, 1);
            Root.Q<Vector2Field>("spin").value = new Vector2(-10, 10);
            Root.Q<FloatField>("rate").value = 4;
            Root.Q<FloatField>("drag").value = 1;
            Root.Q<FloatField>("radius").value = 2;
            Root.Q<IntegerField>("layer").value = 3;
            Root.Q<TextField>("colorStart").value = "#00FF00";
            Root.Q<TextField>("colorEnd").value = "#00FF0000";
            var effect = Effect;
            Assert.AreEqual(new float2(1, 2), effect.Speed);
            Assert.AreEqual(new float2(0, -3), effect.Gravity);
            Assert.AreEqual(new float2(2, 1), effect.Size);
            Assert.AreEqual(4, effect.Rate);
            Assert.AreEqual(1, effect.Drag);
            Assert.AreEqual(2, effect.Radius);
            Assert.AreEqual(3, effect.Layer);
            Assert.AreEqual(0xFF00FF00u, effect.ColorStart);
            Assert.AreEqual(0x0000FF00u, effect.ColorEnd);
            Root.Q<TextField>("colorStart").value = "green";
            Assert.AreEqual(0xFF00FF00u, Effect.ColorStart);
            Root.Q<IntegerField>("layer").value = 100000;
            Assert.AreEqual(3, Effect.Layer);
            Root.Q<TextField>("effect-name").value = "boom";
            Assert.AreEqual("boom", window.Selected);
            window.RemoveEffect();
            Assert.IsNull(window.Selected);
            Assert.AreEqual(0, window.Particles);
        }

        [Test]
        public void TheWindow_OwnsItsSaveAndUndoShortcuts()
        {
            var ids = ShortcutManager.instance.GetAvailableShortcutIds().ToList();
            foreach (var action in new[] { "Save", "Undo", "Redo" }) CollectionAssert.Contains(ids, "Flint Effect Editor/" + action);
        }
    }
}

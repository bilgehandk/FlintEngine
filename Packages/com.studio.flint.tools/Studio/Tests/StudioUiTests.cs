using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Flint.Core;
using NUnit.Framework;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    // Regressions found by looking at the window.
    public sealed class StudioUiTests
    {
        [Test]
        public void Inspector_ShowsDifferingValuesAsMixed()
        {
            var session = new StudioSession(SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
                { ""components"": { ""flint.position"": { ""Value"": [1, 5] }, ""flint.sprite"": { ""Sprite"": ""a"", ""Layer"": 1 } } },
                { ""components"": { ""flint.position"": { ""Value"": [2, 5] }, ""flint.sprite"": { ""Sprite"": ""b"", ""Layer"": 2 } } } ] }",
                ComponentSchema.CreateStandard()));
            session.SelectAll();
            var panel = new InspectorPanel(() => new[] { "a", "b" }, action => action());
            panel.Show(session);

            string Shown(VisualElement field) => field.Query<TextElement>(className: "unity-text-element")
                .ToList().Where(t => !t.ClassListContains("unity-base-field__label")).Select(t => t.text).LastOrDefault();

            var floats = panel.Query<UnityEngine.UIElements.FloatField>().ToList();
            Assert.AreNotEqual("1", Shown(floats[0]), "the x positions differ");
            Assert.AreNotEqual("2", Shown(floats[0]));
            Assert.AreEqual("5", Shown(floats[1]), "the y positions agree");
            var layer = panel.Query<LongField>().ToList().Single(f => f.label == "Layer");
            Assert.AreNotEqual("0", Shown(layer));
            var sprite = panel.Query<DropdownField>().ToList().Single(f => f.label == "Sprite");
            CollectionAssert.DoesNotContain(new[] { "a", "b", "" }, Shown(sprite));
        }

        [Test]
        public void Inspector_NamesFieldsReadably()
        {
            var session = new StudioSession(SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
                { ""components"": { ""flint.collider"": { ""HalfSize"": 1 } } } ] }", ComponentSchema.CreateStandard()));
            session.SelectAll();
            var panel = new InspectorPanel(() => new string[0], action => action());
            panel.Show(session);
            var labels = panel.Query<Label>().ToList().Select(l => l.text).ToList();
            CollectionAssert.Contains(labels, "Half Size");
        }

        [Test]
        public void Commands_ShowOnlyShortcutsThatExist()
        {
            var bound = typeof(StudioWindow).GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                .SelectMany(m => m.GetCustomAttributesData().Where(a => a.AttributeType == typeof(ShortcutAttribute)))
                .Select(a => Label((KeyCode)(int)a.ConstructorArguments[2].Value, (ShortcutModifiers)(int)a.ConstructorArguments[3].Value))
                .ToList();
            var window = ScriptableObject.CreateInstance<StudioWindow>();
            try
            {
                var shown = window.CreateCommands().Select(c => c.Shortcut).Where(s => s.Contains("⌘")).ToList();
                Assert.IsNotEmpty(shown);
                CollectionAssert.IsSubsetOf(shown, bound);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void Window_FramesTheSceneWhenFirstOpened()
        {
            var window = ScriptableObject.CreateInstance<StudioWindow>();
            try
            {
                // A zoom of zero means "not chosen yet", which makes loading frame the whole scene.
                var zoom = typeof(StudioWindow).GetField("viewHalfHeight", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.AreEqual(0f, zoom.GetValue(window));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        private static string Label(KeyCode key, ShortcutModifiers modifiers) =>
            ((modifiers & ShortcutModifiers.Alt) != 0 ? "⌥" : "") + ((modifiers & ShortcutModifiers.Shift) != 0 ? "⇧" : "")
            + ((modifiers & ShortcutModifiers.Action) != 0 ? "⌘" : "") + (key == KeyCode.Backspace ? "⌫" : key == KeyCode.Slash ? "/" : key.ToString());
    }
}

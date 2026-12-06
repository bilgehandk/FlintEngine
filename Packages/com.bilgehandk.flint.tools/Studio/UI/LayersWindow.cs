using System;
using System.Linq;
using Flint.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEditor.UIElements;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// Edits the named sorting layers of the game (<c>layers.json</c>, menu <c>Flint → Sorting Layers</c>). Higher
    /// values draw on top. A layer that scenes or prefabs name cannot be renamed or removed.
    /// </summary>
    public sealed class LayersWindow : DocumentWindow<LayerDocument>
    {
        // Room between two new layers, so that one can later go between them.
        private const int Step = 10;

        private ScrollView list;
        private TextField added;
        private Button add;

        /// <summary>Opens or focuses the window.</summary>
#if UNITY_EDITOR
        [MenuItem("Flint/Sorting Layers")]
#endif
        public static LayersWindow Open()
        {
            var window = GetWindow<LayersWindow>();
            window.titleContent = new GUIContent("Flint Sorting Layers");
            window.minSize = new Vector2(420, 300);
            return window;
        }

        private protected override string Suffix => SortingLayers.FileName;
        private protected override string NewName => string.Empty;
        // A source folder has one list of layers.
        private protected override string FileToCreate() => folder + "/" + SortingLayers.FileName;
        private protected override LayerDocument CreateEmpty() => LayerDocument.Empty(folder);
        private protected override LayerDocument OpenDocument(string file) => LayerDocument.Load(folder);
        private protected override LayerDocument RestoreDocument(string unsavedText, string savedText) =>
            LayerDocument.Restore(folder, unsavedText, savedText);

        private protected override void BuildBody(VisualElement root, VisualElement toolbar)
        {
            list = new ScrollView();
            list.style.flexGrow = 1;
            root.Add(list);
            var bar = new VisualElement();
            bar.AddToClassList("toolbar");
            added = new TextField { name = "layer-new", tooltip = "Name of a new layer" };
            added.style.width = 180;
            bar.Add(added);
            add = new Button(Add) { name = "layer-add", text = "Add layer" };
            bar.Add(add);
            root.Add(bar);
        }

        private protected override void ShowDocument()
        {
            var layers = Document?.Items;
            var count = layers?.Count ?? 0;
            add.SetEnabled(Document != null);
            if (list.childCount != count)
            {
                list.Clear();
                for (var i = 0; i < count; i++) list.Add(Row(i));
            }

            for (var i = 0; i < count; i++)
            {
                list[i].Q<TextField>().SetValueWithoutNotify(layers[i].Name);
                list[i].Q<IntegerField>().SetValueWithoutNotify(layers[i].Value);
            }
        }

        private VisualElement Row(int index)
        {
            var row = new VisualElement();
            row.AddToClassList("toolbar");
            var name = new TextField { name = "layer-name-" + index, isDelayed = true };
            name.style.width = 180;
            name.RegisterValueChangedCallback(e => Attempt(() => Document.Rename(index, e.newValue)));
            row.Add(name);
            var value = new IntegerField { name = "layer-value-" + index, isDelayed = true };
            value.style.width = 90;
            value.RegisterValueChangedCallback(e => Attempt(() => Document.SetValue(index, Clamped(e.newValue))));
            row.Add(value);
            row.Add(new Button(() => Attempt(() => Document.Remove(index))) { name = "layer-remove-" + index, text = "Remove" });
            return row;
        }

        private void Add() => Attempt(() =>
        {
            var top = Document.Items.Count == 0 ? 0 : Document.Items.Max(layer => layer.Value) + Step;
            Document.Add(added.value, Clamped(top));
            added.SetValueWithoutNotify(string.Empty);
        });

        private static short Clamped(int value) => (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, value));

#if UNITY_EDITOR
        [Shortcut("Flint Sorting Layers/Save", typeof(LayersWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments a) => ((LayersWindow)a.context).Save();
        [Shortcut("Flint Sorting Layers/Undo", typeof(LayersWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments a) => ((LayersWindow)a.context).Undo();
        [Shortcut("Flint Sorting Layers/Redo", typeof(LayersWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShortcut(ShortcutArguments a) => ((LayersWindow)a.context).Redo();
#endif
    }
}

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
    /// Edits the game's input map (<c>input.json</c>, menu <c>Flint → Input Map</c>): which keys press the built-in
    /// buttons and the game's own actions. A key is added by pressing it, or by writing the name of its
    /// <see cref="KeyCode"/>, which also works for pad buttons.
    /// </summary>
    public sealed class InputMapWindow : DocumentWindow<InputDocument>
    {
        private ScrollView list;
        // The action that takes the next key press, or -1.
        private int listening = -1;

        /// <summary>Opens or focuses the window.</summary>
#if UNITY_EDITOR
        [MenuItem("Flint/Input Map")]
#endif
        public static InputMapWindow Open()
        {
            var window = GetWindow<InputMapWindow>();
            window.titleContent = new GUIContent("Flint Input Map");
            window.minSize = new Vector2(480, 320);
            return window;
        }

        private protected override string Suffix => InputDocument.FileName;
        private protected override string NewName => string.Empty;
        // A source folder has one input map.
        private protected override string FileToCreate() => folder + "/" + InputDocument.FileName;
        private protected override InputDocument CreateEmpty() => InputDocument.Load(folder);
        private protected override InputDocument OpenDocument(string file) => InputDocument.Load(folder);
        private protected override InputDocument RestoreDocument(string unsavedText, string savedText) =>
            InputDocument.Restore(folder, unsavedText, savedText);
        private protected override void Opened() => listening = -1;

        private protected override void BuildBody(VisualElement root, VisualElement toolbar)
        {
            listening = -1;
            list = new ScrollView();
            list.style.flexGrow = 1;
            root.Add(list);
            // While an action listens, the window takes the keys before any control does.
            root.focusable = true;
            root.RegisterCallback<KeyDownEvent>(Heard, TrickleDown.TrickleDown);
        }

        private protected override void ShowDocument()
        {
            list.Clear();
            if (Document == null) return;
            list.Add(new Label("The built-in buttons are " + string.Join(", ", Enum.GetNames(typeof(InputButton)))
                               + "; any other name is an action of the game's own."));
            for (var i = 0; i < Document.Actions.Count; i++) list.Add(Row(i));
            var bar = Line();
            var added = new TextField { name = "action-new" };
            added.style.width = 180;
            bar.Add(added);
            bar.Add(new Button(() => Attempt(() => Document.Add(added.value))) { name = "action-add", text = "Add action" });
            list.Add(bar);
        }

        private VisualElement Row(int index)
        {
            var action = Document.Actions[index];
            var row = Line();
            var name = new TextField { name = "action-name-" + index, isDelayed = true };
            name.style.width = 130;
            name.SetValueWithoutNotify(action.Name);
            name.RegisterValueChangedCallback(e => Attempt(() => Document.Rename(index, e.newValue)));
            row.Add(name);
            for (var k = 0; k < action.Keys.Count; k++)
            {
                var at = k;
                row.Add(new Button(() => Attempt(() => Document.RemoveKey(index, at)))
                    { name = $"action-{index}-key-{k}", text = action.Keys[k] + " ✕", tooltip = "Remove this key" });
            }

            row.Add(new Button(() => Listen(index))
                { name = "action-listen-" + index, text = listening == index ? "Press a key…" : "+ Key" });
            var typed = new TextField { name = "action-key-" + index, tooltip = "Name of a key, such as JoystickButton0" };
            typed.style.width = 130;
            row.Add(typed);
            row.Add(new Button(() => Attempt(() => AddNamed(index, typed.value))) { name = "action-addkey-" + index, text = "Add by name" });
            row.Add(new Button(() =>
            {
                listening = -1;
                Attempt(() => Document.Remove(index));
            }) { name = "action-remove-" + index, text = "Remove" });
            return row;
        }

        private void AddNamed(int index, string key)
        {
            if (!Enum.IsDefined(typeof(KeyCode), key)) throw new FlintAssetException($"There is no key '{key}'.");
            Document.AddKey(index, key);
        }

        private void Listen(int index)
        {
            listening = listening == index ? -1 : index;
            // The button would otherwise take Space and Return as another click.
            rootVisualElement.Focus();
            ShowDocument();
        }

        private void Heard(KeyDownEvent pressed)
        {
            if (listening < 0 || pressed.keyCode == KeyCode.None || Document == null) return;
            pressed.StopImmediatePropagation();
            var index = listening;
            listening = -1;
            if (index < Document.Actions.Count) Attempt(() => Document.AddKey(index, pressed.keyCode.ToString()));
            ShowDocument();
        }

        private static VisualElement Line()
        {
            var row = new VisualElement();
            row.AddToClassList("toolbar");
            row.style.flexWrap = Wrap.Wrap;
            row.style.height = StyleKeyword.Auto;
            return row;
        }

#if UNITY_EDITOR
        [Shortcut("Flint Input Map/Save", typeof(InputMapWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments a) => ((InputMapWindow)a.context).Save();
        [Shortcut("Flint Input Map/Undo", typeof(InputMapWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments a) => ((InputMapWindow)a.context).Undo();
        [Shortcut("Flint Input Map/Redo", typeof(InputMapWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShortcut(ShortcutArguments a) => ((InputMapWindow)a.context).Redo();
#endif
    }
}

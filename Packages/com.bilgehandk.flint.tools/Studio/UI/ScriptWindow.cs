using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
    /// Reads and changes the C# files of the game (menu <c>Flint → Script Editor</c>): a list of them, line numbers,
    /// colours and new behaviours. Unity compiles them; for completion and debugging a file opens in the program the
    /// computer has for it.
    /// </summary>
    public sealed class ScriptWindow : DocumentWindow<ScriptDocument>
    {
        // The text is laid out as one element, and one element holds only so many letters.
        internal const int Longest = 100000;
        private static readonly string[] MonospaceFonts = { "Menlo", "Consolas", "DejaVu Sans Mono", "Courier New" };

        private ScrollView list;
        private ToolbarSearchField search;
        private TextField code, newName;
        private Label lines, colours, note;
        private ScrollView page;
        private static Font monospace;

        /// <summary>Creates the window over all scripts of the project.</summary>
        public ScriptWindow() => folder = "Assets";

        /// <summary>Opens or focuses the window.</summary>
#if UNITY_EDITOR
        [MenuItem("Flint/Script Editor")]
#endif
        public static ScriptWindow Open()
        {
            var window = GetWindow<ScriptWindow>();
            window.titleContent = new GUIContent("Flint Script Editor");
            window.minSize = new Vector2(700, 400);
            return window;
        }

        /// <summary>Shows a script file.</summary>
        internal void ShowFile(string file) => Switch(file);

        private protected override string Suffix => ".cs";
        private protected override string NewName => "NewBehaviour";
        private protected override ScriptDocument CreateEmpty() => ScriptDocument.Behaviour(NewName);

        private protected override ScriptDocument CreateFor(string file) =>
            ScriptDocument.Behaviour(Path.GetFileNameWithoutExtension(file));

        private protected override string FileToCreate()
        {
            var typed = newName.value.Trim();
            // Refuses the name before anything is made.
            ScriptDocument.Behaviour(typed);
            return folder + "/Game/Scripts/" + typed + Suffix;
        }

        private protected override ScriptDocument OpenDocument(string file) => ScriptDocument.Open(file);
        private protected override ScriptDocument RestoreDocument(string unsavedText, string savedText) =>
            ScriptDocument.Restore(unsavedText, savedText);

        private protected override List<string> Files() => Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/'))
                .OrderBy(p => p, StringComparer.Ordinal).ToList()
            : new List<string>();

        private protected override string Choice(string file) =>
            file.StartsWith(folder + "/", StringComparison.Ordinal) ? file.Substring(folder.Length + 1) : file;

        private protected override void Saved()
        {
#if UNITY_EDITOR
            AssetDatabase.Refresh();
#else
            Report($"Saved {path}. Unity compiles it when the game is built or run.");
#endif
        }

        private protected override void Opened()
        {
            ShowList();
            if (page != null) page.scrollOffset = Vector2.zero;
        }

        private protected override void BuildBody(VisualElement root, VisualElement toolbar)
        {
            newName = new TextField { name = "script-name", value = NewName, tooltip = "Name of the class New makes" };
            newName.AddToClassList("script-name");
            toolbar.Insert(1, newName);
            toolbar.Add(new Button(OpenOutside) { name = "script-outside", text = "Open outside", tooltip = "Open the file in the program of the computer" });

            var body = new VisualElement();
            body.AddToClassList("script-body");
            var side = new VisualElement();
            side.AddToClassList("script-side");
            search = new ToolbarSearchField { tooltip = "Filter by file name", placeholderText = "Search scripts" };
            search.RegisterValueChangedCallback(_ => ShowList());
            side.Add(search);
            list = new ScrollView { name = "script-list" };
            list.style.flexGrow = 1;
            side.Add(list);
            body.Add(side);

            page = new ScrollView(ScrollViewMode.VerticalAndHorizontal) { name = "script-page" };
            page.AddToClassList("script-page");
            var row = new VisualElement();
            row.AddToClassList("script-row");
            lines = new Label { name = "script-lines" };
            lines.AddToClassList("script-code");
            lines.AddToClassList("script-lines");
            row.Add(lines);
            var stack = new VisualElement();
            stack.AddToClassList("script-stack");
            code = new TextField { name = "script-text", multiline = true };
            code.AddToClassList("script-code");
            code.AddToClassList("script-text");
            code.selectAllOnFocus = false;
            code.selectAllOnMouseUp = false;
            code.RegisterValueChangedCallback(e => Document?.Change(e.newValue));
            code.RegisterCallback<KeyDownEvent>(Typed, TrickleDown.TrickleDown);
            stack.Add(code);
            colours = new Label { name = "script-colors", pickingMode = PickingMode.Ignore, enableRichText = true };
            colours.AddToClassList("script-code");
            colours.AddToClassList("script-colors");
            stack.Add(colours);
            row.Add(stack);
            page.Add(row);
            body.Add(page);
            note = new Label { name = "script-note" };
            note.AddToClassList("script-note");
            body.Add(note);
            root.Add(body);

            monospace = monospace != null ? monospace : Font.CreateDynamicFontFromOSFont(MonospaceFonts, 13);
            if (monospace == null) return;
            foreach (var element in new VisualElement[] { lines, code, colours })
                element.style.unityFontDefinition = FontDefinition.FromFont(monospace);
        }

        private protected override void ShowDocument()
        {
            if (page == null) return;
            if (Document == null) ShowList();
            var text = Document?.Text ?? string.Empty;
            var fits = Document != null && text.Length <= Longest;
            page.style.display = fits ? DisplayStyle.Flex : DisplayStyle.None;
            note.style.display = fits ? DisplayStyle.None : DisplayStyle.Flex;
            note.text = Document == null ? "There is no script. Type a name above and press New."
                : "This file is too long to be edited here. Open outside shows it in the program of the computer.";
            if (!fits) return;
            if (code.value != text) code.SetValueWithoutNotify(text);
            colours.text = Coloured(text);
            lines.text = string.Join("\n", Enumerable.Range(1, text.Count(c => c == '\n') + 1));
        }

        private void ShowList()
        {
            if (list == null) return;
            list.Clear();
            var query = search.value ?? string.Empty;
            foreach (var file in Files())
            {
                var name = Choice(file);
                if (name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var chosen = file;
                var button = new Button(() => Switch(chosen)) { text = name, tooltip = file };
                button.AddToClassList("script-file");
                button.EnableInClassList("active", file == path);
                list.Add(button);
            }
        }

        private static string Coloured(string text)
        {
            var result = new StringBuilder(text.Length * 2);
            var from = 0;
            foreach (var span in CSharpText.Spans(text))
            {
                Plain(result, text, from, span.Start);
                result.Append("<color=").Append(ColourOf(span.Kind)).Append('>');
                Plain(result, text, span.Start, span.Start + span.Length);
                result.Append("</color>");
                from = span.Start + span.Length;
            }

            Plain(result, text, from, text.Length);
            return result.ToString();
        }

        // What the code says must not be taken for a tag of the label.
        private static void Plain(StringBuilder result, string text, int from, int to)
        {
            for (var i = from; i < to; i++)
                if (text[i] == '<') result.Append("<noparse><</noparse>");
                else result.Append(text[i]);
        }

        private static string ColourOf(CodeKind kind) =>
            kind == CodeKind.Keyword ? "#7FB4FF" : kind == CodeKind.Text ? "#E5A46A" : kind == CodeKind.Number ? "#B5D98C" : "#7C8A70";

        // Tab indents instead of leaving the text, and Return keeps the indent.
        private void Typed(KeyDownEvent e)
        {
            if (Document == null || e.actionKey || e.altKey) return;
            var tab = !e.shiftKey && (e.keyCode == KeyCode.Tab || e.character == '\t');
            var enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.character == '\n';
            if (!tab && !enter) return;
            e.StopImmediatePropagation();
            code.focusController?.IgnoreEvent(e);
            // A key arrives once as a key and once as the character it types.
            if (e.keyCode == KeyCode.None) return;
            var text = code.value;
            var start = Math.Min(code.cursorIndex, code.selectIndex);
            var end = Math.Max(code.cursorIndex, code.selectIndex);
            if (end > start) text = text.Remove(start, end - start);
            var (changed, cursor) = tab ? CSharpText.Indent(text, start) : CSharpText.NewLine(text, start);
            Document.Change(changed);
            code.schedule.Execute(() => code.SelectRange(cursor, cursor));
            code.SelectRange(cursor, cursor);
        }

        private void OpenOutside()
        {
            if (path != null) Application.OpenURL(new Uri(Path.GetFullPath(path)).AbsoluteUri);
        }

#if UNITY_EDITOR
        [Shortcut("Flint Script Editor/Save", typeof(ScriptWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments a) => ((ScriptWindow)a.context).Save();
        [Shortcut("Flint Script Editor/Undo", typeof(ScriptWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments a) => ((ScriptWindow)a.context).Undo();
        [Shortcut("Flint Script Editor/Redo", typeof(ScriptWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShortcut(ShortcutArguments a) => ((ScriptWindow)a.context).Redo();
#endif
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>
    /// A C# file of the game being edited. Its text has lines that end in <c>\n</c>; a file that ends them with
    /// <c>\r\n</c> is written back so.
    /// </summary>
    public sealed class ScriptDocument : IEditedDocument
    {
        private readonly History<string> history;
        private string lineEnd = "\n";
        // Where the letter typed last stands, while a word is being typed; otherwise -1.
        private int typed = -1;

        private ScriptDocument(string text)
        {
            history = new History<string>(text, text, () => Changed?.Invoke());
        }

        /// <inheritdoc />
        public event Action Changed;

        /// <summary>The text of the file.</summary>
        public string Text => history.Text;
        /// <inheritdoc />
        public bool IsDirty => history.IsDirty;
        /// <inheritdoc />
        public bool CanUndo => history.Depth > 0;
        /// <inheritdoc />
        public bool CanRedo => history.CanRedo;

        /// <summary>Reads a file.</summary>
        public static ScriptDocument Open(string path)
        {
            var read = File.ReadAllText(path);
            return new ScriptDocument(Lines(read)) { lineEnd = EndOf(read) };
        }

        /// <summary>Unsaved text laid over what the file holds.</summary>
        public static ScriptDocument Restore(string unsavedText, string savedText)
        {
            var document = new ScriptDocument(Lines(unsavedText)) { lineEnd = EndOf(savedText) };
            document.history.SetSaved(Lines(savedText));
            return document;
        }

        /// <summary>
        /// A new behaviour, a class called <paramref name="name"/>, as <c>Assets → Create → Flint → Behaviour</c> makes
        /// it. Throws <see cref="FlintAssetException"/> for a name a class cannot have.
        /// </summary>
        public static ScriptDocument Behaviour(string name)
        {
            if (!CSharpText.IsName(name))
                throw new FlintAssetException($"'{name}' cannot be the name of a class: use letters, digits and '_', not starting with a digit.");
            return new ScriptDocument(
                "using System;\nusing Flint.Core;\nusing Unity.Mathematics;\n\n"
                + "/// <summary>Put it on a Flint Entity; public fields show in the Inspector.</summary>\n"
                + $"[Serializable]\npublic sealed class {name} : FlintBehaviour\n{{\n"
                + "    protected override void Start()\n    {\n    }\n\n"
                + "    protected override void Update()\n    {\n    }\n}\n");
        }

        /// <summary>
        /// Takes another text. Letters typed one after the other make one step to undo, up to the end of a word.
        /// </summary>
        public void Change(string text)
        {
            text = Lines(text);
            if (text == history.Text) return;
            var at = Inserted(history.Text, text);
            var letter = at >= 0 && (char.IsLetterOrDigit(text[at]) || text[at] == '_');
            var goesOn = letter && typed >= 0 && at == typed + 1 && history.UndoName == "Typing";
            typed = letter ? at : -1;
            if (goesOn) history.Amend(text, text);
            else history.Apply(letter ? "Typing" : "Edit", text, text);
        }

        /// <inheritdoc />
        public void Undo()
        {
            typed = -1;
            history.Undo();
        }

        /// <inheritdoc />
        public void Redo()
        {
            typed = -1;
            history.Redo();
        }

        /// <inheritdoc />
        public string ToJson() => history.Text;

        /// <inheritdoc />
        public void Save(string path)
        {
            File.WriteAllText(path, lineEnd == "\n" ? history.Text : history.Text.Replace("\n", lineEnd));
            typed = -1;
            history.MarkSaved();
            Changed?.Invoke();
        }

        private static string Lines(string text) => text.Replace("\r\n", "\n");
        private static string EndOf(string text) => text.Contains("\r\n") ? "\r\n" : "\n";

        // Where one character was put in, or -1 if the change is another.
        private static int Inserted(string before, string after)
        {
            if (after.Length != before.Length + 1) return -1;
            var at = 0;
            while (at < before.Length && before[at] == after[at]) at++;
            return string.CompareOrdinal(before, at, after, at + 1, before.Length - at) == 0 ? at : -1;
        }
    }
}

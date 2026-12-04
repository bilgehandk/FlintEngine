using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>One action of an input map being edited.</summary>
    public sealed class InputRow
    {
        internal InputRow(string name, IReadOnlyList<string> keys)
        {
            Name = name;
            Keys = keys;
        }

        /// <summary>A built-in button's name, or one of the game's own.</summary>
        public string Name { get; }
        /// <summary>The names of its keys.</summary>
        public IReadOnlyList<string> Keys { get; }
    }

    /// <summary>The <c>input.json</c> of a source folder being edited. All changes can be undone.</summary>
    public sealed class InputDocument : IEditedDocument
    {
        /// <summary>The name of the file.</summary>
        public const string FileName = "input.json";

        private readonly History<IReadOnlyList<InputRow>> history;

        private InputDocument(IReadOnlyList<InputRow> actions) =>
            history = new History<IReadOnlyList<InputRow>>(actions, Write(actions), () => Changed?.Invoke());

        /// <summary>The input map of a source folder; empty when it has no input file yet.</summary>
        public static InputDocument Load(string folder)
        {
            var path = Path.Combine(folder, FileName);
            return new InputDocument(File.Exists(path) ? Read(File.ReadAllText(path)) : new InputRow[0]);
        }

        /// <summary>Unsaved work against the text the file holds now.</summary>
        public static InputDocument Restore(string folder, string unsaved, string saved)
        {
            var document = new InputDocument(Read(unsaved));
            document.history.SetSaved(Write(Read(saved)));
            return document;
        }

        /// <summary>Raised after every change, undo and redo.</summary>
        public event Action Changed;

        /// <summary>The actions, in file order.</summary>
        public IReadOnlyList<InputRow> Actions => history.State;
        /// <inheritdoc />
        public bool IsDirty => history.IsDirty;
        /// <inheritdoc />
        public bool CanUndo => history.Depth > 0;
        /// <inheritdoc />
        public bool CanRedo => history.CanRedo;
        /// <inheritdoc />
        public string ToJson() => history.Text;
        /// <inheritdoc />
        public void Undo() => history.Undo();
        /// <inheritdoc />
        public void Redo() => history.Redo();

        /// <inheritdoc />
        public void Save(string path)
        {
            File.WriteAllText(path, history.Text);
            history.MarkSaved();
        }

        /// <summary>Adds an action without keys.</summary>
        public void Add(string name) => Apply("Add action", Actions.Append(new InputRow(name, new string[0])).ToArray());

        /// <summary>Renames the action at an index.</summary>
        public void Rename(int index, string name) => Replace("Rename action", index, new InputRow(name, Actions[index].Keys));

        /// <summary>Removes the action at an index.</summary>
        public void Remove(int index) => Apply("Remove action", Actions.Where((_, i) => i != index).ToArray());

        /// <summary>Gives an action one more key; a key it already has is left as it is.</summary>
        public void AddKey(int index, string key)
        {
            var action = Actions[index];
            if (!action.Keys.Contains(key)) Replace("Add key", index, new InputRow(action.Name, action.Keys.Append(key).ToArray()));
        }

        /// <summary>Takes away the key at <paramref name="key"/> from an action.</summary>
        public void RemoveKey(int index, int key)
        {
            var action = Actions[index];
            Replace("Remove key", index, new InputRow(action.Name, action.Keys.Where((_, i) => i != key).ToArray()));
        }

        private void Replace(string name, int index, InputRow row)
        {
            var next = Actions.ToArray();
            next[index] = row;
            Apply(name, next);
        }

        private void Apply(string name, IReadOnlyList<InputRow> next)
        {
            var text = Write(next);
            if (text == history.Text) return;
            // The reader of the file decides what a map may hold.
            InputJson.Parse(text);
            history.Apply(name, next, text);
        }

        private static IReadOnlyList<InputRow> Read(string text)
        {
            var map = InputJson.Parse(text);
            var rows = new InputRow[map.Count];
            for (var i = 0; i < rows.Length; i++) rows[i] = new InputRow(map[i].Name, map[i].Keys);
            return rows;
        }

        private static string Write(IReadOnlyList<InputRow> actions)
        {
            var text = new StringBuilder("{\n  \"format\": \"flint.input\",\n  \"version\": 1,\n  \"actions\": [");
            for (var i = 0; i < actions.Count; i++)
            {
                text.Append(i == 0 ? "\n    {\"name\": " : ",\n    {\"name\": ");
                SceneValue.Quote(text, actions[i].Name);
                text.Append(", \"keys\": [");
                for (var k = 0; k < actions[i].Keys.Count; k++)
                {
                    if (k > 0) text.Append(", ");
                    SceneValue.Quote(text, actions[i].Keys[k]);
                }

                text.Append("]}");
            }

            return text.Append(actions.Count == 0 ? "]\n}\n" : "\n  ]\n}\n").ToString();
        }
    }
}

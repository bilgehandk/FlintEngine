using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>
    /// A dialogue file (<c>*.dialogue.json</c>) being edited. Talks and nodes are named; conditions and changes are
    /// entered as text such as <c>met atLeast 1, quest is 0</c> and <c>quest to 1, gold add -5</c>.
    /// </summary>
    public sealed class DialogueDocument : IEditedDocument
    {
        private static readonly string[] Tests = { "is", "not", "atLeast", "below" };
        private static readonly string[] Verbs = { "to", "add" };

        private readonly History<Dialogue[]> history;

        private DialogueDocument(Dialogue[] talks)
        {
            history = new History<Dialogue[]>(talks, Write(talks), () => Changed?.Invoke());
        }

        /// <inheritdoc />
        public event Action Changed;

        /// <summary>The names of the talks in file order.</summary>
        public IReadOnlyList<string> Names => history.State.Select(t => t.Name).ToArray();
        /// <inheritdoc />
        public bool IsDirty => history.IsDirty;
        /// <inheritdoc />
        public bool CanUndo => history.Depth > 0;
        /// <inheritdoc />
        public bool CanRedo => history.CanRedo;

        /// <summary>A file without talks.</summary>
        public static DialogueDocument Empty() => new DialogueDocument(Array.Empty<Dialogue>());

        /// <summary>Reads the text of a dialogue file.</summary>
        public static DialogueDocument Parse(string json) => new DialogueDocument(Read(json));

        /// <summary>Reads a dialogue file.</summary>
        public static DialogueDocument Open(string path) => Parse(File.ReadAllText(path));

        /// <summary>Unsaved work against the text its file holds now.</summary>
        public static DialogueDocument Restore(string unsaved, string saved)
        {
            var document = Parse(unsaved);
            document.history.SetSaved(Write(Read(saved)));
            return document;
        }

        /// <summary>The talk of this name, or null.</summary>
        public Dialogue Find(string name) => history.State.FirstOrDefault(t => t.Name == name);

        /// <summary>The talks as the game would read them.</summary>
        public DialogueAsset ToAsset() => new DialogueAsset(history.State);

        /// <summary>Where a talk starts, as text: <c>again if met atLeast 1; hello</c>.</summary>
        public string Starts(string talk)
        {
            var found = Require(talk);
            return string.Join("; ", found.Starts.Select(s => s.Conditions.Count == 0
                ? found.Nodes[s.Node].Id
                : found.Nodes[s.Node].Id + " if " + Format(s.Conditions)));
        }

        /// <summary>Conditions as text.</summary>
        public static string Format(IReadOnlyList<FlagCondition> conditions) =>
            string.Join(", ", conditions.Select(c => c.Flag + " " + Tests[(int)c.Test] + " " + c.Value.ToString(CultureInfo.InvariantCulture)));

        /// <summary>Changes as text.</summary>
        public static string Format(IReadOnlyList<FlagChange> changes) =>
            string.Join(", ", changes.Select(c => c.Flag + " " + Verbs[c.Adds ? 1 : 0] + " " + c.Value.ToString(CultureInfo.InvariantCulture)));

        /// <summary>Adds a talk with one node and returns its name.</summary>
        public string AddDialogue()
        {
            var name = Free("talk", n => Find(n) != null);
            var talk = new Dialogue(name, new[] { new DialogueStart(0) }, new[] { new DialogueNode("start", string.Empty, "...") });
            Apply("Add " + name, history.State.Append(talk).ToArray());
            return name;
        }

        /// <summary>Removes a talk.</summary>
        public void RemoveDialogue(string name)
        {
            var talk = Require(name);
            Apply("Remove " + name, history.State.Where(t => t != talk).ToArray());
        }

        /// <summary>Gives a talk another name.</summary>
        public void RenameDialogue(string name, string newName)
        {
            var talk = Require(name);
            Replace("Rename " + name, talk, new Dialogue(newName, talk.Starts.ToArray(), talk.Nodes.ToArray()));
        }

        /// <summary>Adds a node to a talk and returns its id.</summary>
        public string AddNode(string talk)
        {
            var found = Require(talk);
            var id = Free("node", n => found.Nodes.Any(x => x.Id == n));
            Replace("Add " + id, found,
                new Dialogue(talk, found.Starts.ToArray(), found.Nodes.Append(new DialogueNode(id, string.Empty, "...")).ToArray()));
            return id;
        }

        /// <summary>
        /// Removes a node. Links to it end the talk instead and starts at it are dropped; the last start cannot go.
        /// </summary>
        public void RemoveNode(string talk, string id)
        {
            var found = Require(talk);
            var gone = Index(found, id);
            int Moved(int to) => to == gone ? -1 : to > gone ? to - 1 : to;
            var starts = found.Starts.Where(s => s.Node != gone).Select(s => new DialogueStart(Moved(s.Node), s.Conditions.ToArray())).ToArray();
            if (starts.Length == 0) throw new FlintAssetException($"'{talk}' only starts at '{id}'; give it another start first.");
            var nodes = found.Nodes.Where((_, i) => i != gone).Select(n => new DialogueNode(n.Id, n.Speaker, n.Text, Moved(n.Next),
                n.Choices.Select(c => new DialogueChoice(c.Text, Moved(c.To), c.Conditions.ToArray(), c.Changes.ToArray())).ToArray(),
                n.Changes.ToArray())).ToArray();
            Replace("Remove " + id, found, new Dialogue(talk, starts, nodes));
        }

        /// <summary>Gives a node another id; links follow.</summary>
        public void RenameNode(string talk, string id, string newId) =>
            Node("Rename " + id, talk, id, n => new DialogueNode(newId, n.Speaker, n.Text, n.Next, n.Choices.ToArray(), n.Changes.ToArray()));

        /// <summary>Sets who speaks.</summary>
        public void SetSpeaker(string talk, string id, string speaker) =>
            Node("Speaker", talk, id, n => new DialogueNode(n.Id, speaker, n.Text, n.Next, n.Choices.ToArray(), n.Changes.ToArray()));

        /// <summary>Sets what is said.</summary>
        public void SetText(string talk, string id, string text) =>
            Node("Text", talk, id, n => new DialogueNode(n.Id, n.Speaker, text ?? string.Empty, n.Next, n.Choices.ToArray(), n.Changes.ToArray()));

        /// <summary>Sets the node that follows without a choice; null or empty ends the talk.</summary>
        public void SetNext(string talk, string id, string next)
        {
            var to = Link(Require(talk), next);
            Node("Next", talk, id, n => new DialogueNode(n.Id, n.Speaker, n.Text, to, n.Choices.ToArray(), n.Changes.ToArray()));
        }

        /// <summary>Sets what reaching a node changes.</summary>
        public void SetChanges(string talk, string id, string written)
        {
            var changes = Changes(written);
            Node("Changes", talk, id, n => new DialogueNode(n.Id, n.Speaker, n.Text, n.Next, n.Choices.ToArray(), changes));
        }

        /// <summary>Sets where a talk starts, from text such as <c>again if met atLeast 1; hello</c>.</summary>
        public void SetStarts(string talk, string written)
        {
            var found = Require(talk);
            var starts = (written ?? string.Empty).Split(';').Select(part =>
            {
                var words = part.Trim();
                var at = words.IndexOf(" if ", StringComparison.Ordinal);
                var id = (at < 0 ? words : words.Substring(0, at)).Trim();
                return new DialogueStart(Index(found, id), at < 0 ? null : Conditions(words.Substring(at + 4)));
            }).ToArray();
            Replace("Starts", found, new Dialogue(talk, starts, found.Nodes.ToArray()));
        }

        /// <summary>Adds an answer to a node and returns its number.</summary>
        public int AddChoice(string talk, string id)
        {
            var found = Require(talk);
            var count = found.Nodes[Index(found, id)].Choices.Count;
            Node("Add choice", talk, id, n => new DialogueNode(n.Id, n.Speaker, n.Text, n.Next,
                n.Choices.Append(new DialogueChoice("...")).ToArray(), n.Changes.ToArray()));
            return count;
        }

        /// <summary>Removes an answer.</summary>
        public void RemoveChoice(string talk, string id, int choice) =>
            Choices("Remove choice", talk, id, choice, list => list.RemoveAt(choice));

        /// <summary>Sets what an answer says.</summary>
        public void SetChoiceText(string talk, string id, int choice, string text) => Choice("Choice text", talk, id, choice,
            c => new DialogueChoice(text ?? string.Empty, c.To, c.Conditions.ToArray(), c.Changes.ToArray()));

        /// <summary>Sets where an answer leads; null or empty ends the talk.</summary>
        public void SetChoiceTo(string talk, string id, int choice, string to)
        {
            var target = Link(Require(talk), to);
            Choice("Choice link", talk, id, choice, c => new DialogueChoice(c.Text, target, c.Conditions.ToArray(), c.Changes.ToArray()));
        }

        /// <summary>Sets when an answer is offered.</summary>
        public void SetChoiceConditions(string talk, string id, int choice, string written)
        {
            var conditions = Conditions(written);
            Choice("Choice conditions", talk, id, choice, c => new DialogueChoice(c.Text, c.To, conditions, c.Changes.ToArray()));
        }

        /// <summary>Sets what taking an answer changes.</summary>
        public void SetChoiceChanges(string talk, string id, int choice, string written)
        {
            var changes = Changes(written);
            Choice("Choice changes", talk, id, choice, c => new DialogueChoice(c.Text, c.To, c.Conditions.ToArray(), changes));
        }

        /// <summary>
        /// Nodes no start leads to, and <c>@key</c> texts for which <paramref name="keyExists"/> says no; it may be null
        /// when the game has no text tables.
        /// </summary>
        public IReadOnlyList<string> Problems(Func<string, bool> keyExists)
        {
            var problems = new List<string>();
            foreach (var talk in history.State)
            {
                var reached = new bool[talk.Nodes.Count];
                var open = new Stack<int>(talk.Starts.Select(s => s.Node));
                while (open.Count > 0)
                {
                    var at = open.Pop();
                    if (at < 0 || reached[at]) continue;
                    reached[at] = true;
                    open.Push(talk.Nodes[at].Next);
                    foreach (var choice in talk.Nodes[at].Choices) open.Push(choice.To);
                }

                for (var i = 0; i < reached.Length; i++)
                {
                    var node = talk.Nodes[i];
                    if (!reached[i]) problems.Add($"Nothing leads to '{node.Id}' of '{talk.Name}'.");
                    if (keyExists == null) continue;
                    foreach (var text in new[] { node.Speaker, node.Text }.Concat(node.Choices.Select(c => c.Text)))
                        if (text.Length > 1 && text[0] == '@' && !keyExists(text.Substring(1)))
                            problems.Add($"{text} of '{talk.Name}' is in no text table.");
                }
            }

            return problems.Distinct().ToList();
        }

        /// <inheritdoc />
        public void Undo() => history.Undo();

        /// <inheritdoc />
        public void Redo() => history.Redo();

        /// <inheritdoc />
        public string ToJson() => history.Text;

        /// <inheritdoc />
        public void Save(string path)
        {
            File.WriteAllText(path, ToJson());
            history.MarkSaved();
        }

        private Dialogue Require(string talk) => Find(talk) ?? throw new FlintAssetException($"There is no dialogue '{talk}'.");

        private static int Index(Dialogue talk, string id)
        {
            for (var i = 0; i < talk.Nodes.Count; i++)
                if (talk.Nodes[i].Id == id) return i;
            throw new FlintAssetException($"There is no node '{id}' in '{talk.Name}'.");
        }

        private static int Link(Dialogue talk, string id) => string.IsNullOrEmpty(id) ? -1 : Index(talk, id);

        private static string Free(string stem, Func<string, bool> taken)
        {
            var name = stem;
            for (var i = 2; taken(name); i++) name = stem + "-" + i;
            return name;
        }

        private void Replace(string step, Dialogue old, Dialogue talk) =>
            Apply(step, history.State.Select(t => t == old ? talk : t).ToArray());

        private void Node(string step, string talk, string id, Func<DialogueNode, DialogueNode> edit)
        {
            var found = Require(talk);
            var at = Index(found, id);
            var nodes = found.Nodes.ToArray();
            nodes[at] = edit(nodes[at]);
            Replace(step, found, new Dialogue(talk, found.Starts.ToArray(), nodes));
        }

        private void Choices(string step, string talk, string id, int choice, Action<List<DialogueChoice>> edit)
        {
            var found = Require(talk);
            if ((uint)choice >= (uint)found.Nodes[Index(found, id)].Choices.Count)
                throw new FlintAssetException($"'{id}' has no choice {choice}.");
            Node(step, talk, id, n =>
            {
                var list = n.Choices.ToList();
                edit(list);
                return new DialogueNode(n.Id, n.Speaker, n.Text, n.Next, list.ToArray(), n.Changes.ToArray());
            });
        }

        private void Choice(string step, string talk, string id, int choice, Func<DialogueChoice, DialogueChoice> edit) =>
            Choices(step, talk, id, choice, list => list[choice] = edit(list[choice]));

        private static FlagCondition[] Conditions(string written) =>
            Triples(written, Tests, (flag, test, value) => new FlagCondition(flag, (FlagTest)test, value));

        private static FlagChange[] Changes(string written) =>
            Triples(written, Verbs, (flag, verb, value) => new FlagChange(flag, verb == 1, value));

        // "flag word number" items separated by commas.
        private static T[] Triples<T>(string written, string[] words, Func<string, int, int, T> make)
        {
            if (string.IsNullOrWhiteSpace(written)) return Array.Empty<T>();
            return written.Split(',').Select(item =>
            {
                var parts = item.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                var word = parts.Length == 3 ? Array.IndexOf(words, parts[1]) : -1;
                if (word < 0 || !int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
                    throw new FlintAssetException($"'{item.Trim()}' is not 'flag {string.Join("|", words)} number'.");
                return make(parts[0], word, value);
            }).ToArray();
        }

        private static Dialogue[] Read(string json)
        {
            var asset = DialogueJson.Parse(json);
            return asset.Names.Select(n =>
            {
                asset.TryGet(n, out var talk);
                return talk;
            }).ToArray();
        }

        private void Apply(string step, Dialogue[] talks)
        {
            try
            {
                // The asset is the judge of what valid talks are.
                new DialogueAsset(talks);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }

            var text = Write(talks);
            if (text != history.Text) history.Apply(step, talks, text);
        }

        // One node per line, choices below it.
        private static string Write(Dialogue[] talks)
        {
            var json = new StringBuilder("{\"format\": \"flint.dialogue\", \"version\": 1, \"dialogues\": {");
            for (var t = 0; t < talks.Length; t++)
            {
                var talk = talks[t];
                json.Append(t == 0 ? "\n " : ",\n ");
                SceneValue.Quote(json, talk.Name);
                json.Append(": {\"start\": [");
                for (var i = 0; i < talk.Starts.Count; i++)
                {
                    json.Append(i == 0 ? "{\"node\": " : ", {\"node\": ");
                    SceneValue.Quote(json, talk.Nodes[talk.Starts[i].Node].Id);
                    WriteConditions(json, talk.Starts[i].Conditions);
                    json.Append('}');
                }

                json.Append("], \"nodes\": {");
                for (var n = 0; n < talk.Nodes.Count; n++)
                {
                    var node = talk.Nodes[n];
                    json.Append(n == 0 ? "\n  " : ",\n  ");
                    SceneValue.Quote(json, node.Id);
                    json.Append(": {");
                    if (node.Speaker.Length > 0)
                    {
                        json.Append("\"speaker\": ");
                        SceneValue.Quote(json, node.Speaker);
                        json.Append(", ");
                    }

                    json.Append("\"text\": ");
                    SceneValue.Quote(json, node.Text);
                    WriteTarget(json, "next", talk, node.Next);
                    WriteChanges(json, node.Changes);
                    if (node.Choices.Count > 0)
                    {
                        json.Append(", \"choices\": [");
                        for (var c = 0; c < node.Choices.Count; c++)
                        {
                            var choice = node.Choices[c];
                            json.Append(c == 0 ? "\n   {\"text\": " : ",\n   {\"text\": ");
                            SceneValue.Quote(json, choice.Text);
                            WriteTarget(json, "to", talk, choice.To);
                            WriteConditions(json, choice.Conditions);
                            WriteChanges(json, choice.Changes);
                            json.Append('}');
                        }

                        json.Append(']');
                    }

                    json.Append('}');
                }

                json.Append("}}");
            }

            return json.Append(talks.Length == 0 ? "}}\n" : "\n}}\n").ToString();
        }

        private static void WriteTarget(StringBuilder json, string key, Dialogue talk, int to)
        {
            if (to < 0) return;
            json.Append(", \"").Append(key).Append("\": ");
            SceneValue.Quote(json, talk.Nodes[to].Id);
        }

        private static void WriteConditions(StringBuilder json, IReadOnlyList<FlagCondition> conditions)
        {
            if (conditions.Count == 0) return;
            json.Append(", \"if\": [");
            for (var i = 0; i < conditions.Count; i++)
                WriteFlag(json, i, conditions[i].Flag, Tests[(int)conditions[i].Test], conditions[i].Value);
            json.Append(']');
        }

        private static void WriteChanges(StringBuilder json, IReadOnlyList<FlagChange> changes)
        {
            if (changes.Count == 0) return;
            json.Append(", \"set\": [");
            for (var i = 0; i < changes.Count; i++)
                WriteFlag(json, i, changes[i].Flag, Verbs[changes[i].Adds ? 1 : 0], changes[i].Value);
            json.Append(']');
        }

        private static void WriteFlag(StringBuilder json, int index, string flag, string key, int value)
        {
            json.Append(index == 0 ? "{\"flag\": " : ", {\"flag\": ");
            SceneValue.Quote(json, flag);
            json.Append(", \"").Append(key).Append("\": ").Append(value.ToString(CultureInfo.InvariantCulture)).Append('}');
        }
    }
}

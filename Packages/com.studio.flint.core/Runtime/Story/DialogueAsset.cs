using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>How a flag is compared.</summary>
    public enum FlagTest
    {
        /// <summary>The flag equals the value.</summary>
        Is,
        /// <summary>The flag differs from the value.</summary>
        Not,
        /// <summary>The flag is the value or more.</summary>
        AtLeast,
        /// <summary>The flag is less than the value.</summary>
        Below,
    }

    /// <summary>Something that must be true of a flag.</summary>
    public readonly struct FlagCondition
    {
        /// <summary>The name of the flag.</summary>
        public readonly string Flag;
        /// <summary>The comparison.</summary>
        public readonly FlagTest Test;
        /// <summary>What it is compared with.</summary>
        public readonly int Value;
        internal readonly string Key;

        /// <summary>Creates a condition.</summary>
        public FlagCondition(string flag, FlagTest test, int value)
        {
            Flag = flag;
            Test = test;
            Value = value;
            Key = DialogueAsset.KeyOf(flag);
        }

        internal bool Holds(SaveData flags)
        {
            var now = flags.GetInt(Key);
            return Test == FlagTest.Is ? now == Value : Test == FlagTest.Not ? now != Value
                : Test == FlagTest.AtLeast ? now >= Value : now < Value;
        }
    }

    /// <summary>A change to a flag.</summary>
    public readonly struct FlagChange
    {
        /// <summary>The name of the flag.</summary>
        public readonly string Flag;
        /// <summary>Whether the value is added; otherwise the flag becomes it.</summary>
        public readonly bool Adds;
        /// <summary>The value.</summary>
        public readonly int Value;
        internal readonly string Key;

        /// <summary>Creates a change.</summary>
        public FlagChange(string flag, bool adds, int value)
        {
            Flag = flag;
            Adds = adds;
            Value = value;
            Key = DialogueAsset.KeyOf(flag);
        }

        internal void Apply(SaveData flags) => flags.SetInt(Key, Adds ? unchecked(flags.GetInt(Key) + Value) : Value);
    }

    /// <summary>Something the player can answer.</summary>
    public sealed class DialogueChoice
    {
        /// <summary>Creates a choice that leads to a node, or ends the talk when <paramref name="to"/> is -1.</summary>
        public DialogueChoice(string text, int to = -1, FlagCondition[] conditions = null, FlagChange[] changes = null)
        {
            Text = text;
            To = to;
            Conditions = conditions ?? Array.Empty<FlagCondition>();
            Changes = changes ?? Array.Empty<FlagChange>();
        }

        /// <summary>What is shown; a text that begins with <c>@</c> usually names a key of a <see cref="TextTable"/>.</summary>
        public string Text { get; }
        /// <summary>The node it leads to, or -1.</summary>
        public int To { get; }
        /// <summary>All must hold for the choice to be offered.</summary>
        public IReadOnlyList<FlagCondition> Conditions { get; }
        /// <summary>Applied when it is chosen.</summary>
        public IReadOnlyList<FlagChange> Changes { get; }
    }

    /// <summary>One thing that is said.</summary>
    public sealed class DialogueNode
    {
        /// <summary>Creates a node. Without choices it goes on to <paramref name="next"/>, or ends when that is -1.</summary>
        public DialogueNode(string id, string speaker, string text, int next = -1, DialogueChoice[] choices = null,
            FlagChange[] changes = null)
        {
            Id = id;
            Speaker = speaker ?? string.Empty;
            Text = text;
            Next = next;
            Choices = choices ?? Array.Empty<DialogueChoice>();
            Changes = changes ?? Array.Empty<FlagChange>();
        }

        /// <summary>The name of the node.</summary>
        public string Id { get; }
        /// <summary>Who says it; may be empty.</summary>
        public string Speaker { get; }
        /// <summary>What is said.</summary>
        public string Text { get; }
        /// <summary>The node that follows when no choice is offered, or -1.</summary>
        public int Next { get; }
        /// <summary>The possible answers.</summary>
        public IReadOnlyList<DialogueChoice> Choices { get; }
        /// <summary>Applied when the node is reached.</summary>
        public IReadOnlyList<FlagChange> Changes { get; }
    }

    /// <summary>A node a talk can start at, when its conditions hold.</summary>
    public sealed class DialogueStart
    {
        /// <summary>Creates a start.</summary>
        public DialogueStart(int node, FlagCondition[] conditions = null)
        {
            Node = node;
            Conditions = conditions ?? Array.Empty<FlagCondition>();
        }

        /// <summary>The node.</summary>
        public int Node { get; }
        /// <summary>All must hold.</summary>
        public IReadOnlyList<FlagCondition> Conditions { get; }
    }

    /// <summary>One talk: its nodes and where it starts.</summary>
    public sealed class Dialogue
    {
        /// <summary>Creates a talk; the first start whose conditions hold is taken.</summary>
        public Dialogue(string name, DialogueStart[] starts, DialogueNode[] nodes)
        {
            Name = name;
            Starts = starts;
            Nodes = nodes;
        }

        /// <summary>The name a game starts it by.</summary>
        public string Name { get; }
        /// <summary>Where it can start.</summary>
        public IReadOnlyList<DialogueStart> Starts { get; }
        /// <summary>The nodes; choices and links refer to them by number.</summary>
        public IReadOnlyList<DialogueNode> Nodes { get; }
    }

    /// <summary>
    /// The talks of a game as content. Nothing in them is a script: a node says something, offers choices, and tests and
    /// changes named whole-number flags. A <see cref="DialogueRunner"/> walks through them.
    /// </summary>
    public sealed class DialogueAsset
    {
        /// <summary>The start of the name of every flag in <see cref="SaveData"/>.</summary>
        public const string FlagPrefix = "flag.";
        /// <summary>Most choices of a node.</summary>
        public const int MaxChoices = 16;

        private readonly Dialogue[] talks;
        private readonly string[] names;
        private readonly Dictionary<string, Dialogue> byName = new Dictionary<string, Dialogue>(StringComparer.Ordinal);

        /// <summary>Creates the content. Throws when a name is taken twice or a link leads nowhere.</summary>
        public DialogueAsset(IReadOnlyList<Dialogue> dialogues)
        {
            if (dialogues == null) throw new ArgumentNullException(nameof(dialogues));
            talks = new Dialogue[dialogues.Count];
            names = new string[talks.Length];
            for (var i = 0; i < talks.Length; i++)
            {
                var talk = dialogues[i] ?? throw new ArgumentException("A dialogue is missing.", nameof(dialogues));
                Validate(talk);
                if (byName.ContainsKey(talk.Name)) throw new ArgumentException($"The dialogue '{talk.Name}' is there twice.");
                byName.Add(talk.Name, talk);
                talks[i] = talk;
                names[i] = talk.Name;
            }
        }

        /// <summary>The names of the talks, in order.</summary>
        public IReadOnlyList<string> Names => names;

        /// <summary>Looks a talk up by name.</summary>
        public bool TryGet(string name, out Dialogue dialogue)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            return byName.TryGetValue(name, out dialogue);
        }

        /// <summary>The key of a flag in <see cref="SaveData"/>.</summary>
        public static string KeyOf(string flag) =>
            string.IsNullOrEmpty(flag) ? throw new ArgumentException("A flag needs a name.", nameof(flag)) : FlagPrefix + flag;

        private static void Validate(Dialogue talk)
        {
            if (string.IsNullOrEmpty(talk.Name)) throw new ArgumentException("A dialogue needs a name.");
            if (talk.Nodes == null || talk.Starts == null || talk.Starts.Count == 0)
                throw new ArgumentException($"The dialogue '{talk.Name}' needs a start and nodes.");
            var count = talk.Nodes.Count;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            void Link(int to, bool mayEnd)
            {
                if (to >= count || to < (mayEnd ? -1 : 0)) throw new ArgumentException($"A link of '{talk.Name}' leads nowhere.");
            }

            foreach (var start in talk.Starts) Link(start.Node, false);
            foreach (var node in talk.Nodes)
            {
                if (node == null || string.IsNullOrEmpty(node.Id) || !ids.Add(node.Id))
                    throw new ArgumentException($"Every node of '{talk.Name}' needs a name of its own.");
                if (node.Text == null) throw new ArgumentException($"The node '{node.Id}' has no text.");
                if (node.Choices.Count > MaxChoices) throw new ArgumentException($"The node '{node.Id}' has more than {MaxChoices} choices.");
                Link(node.Next, true);
                foreach (var choice in node.Choices)
                {
                    if (choice == null || choice.Text == null) throw new ArgumentException($"A choice of '{node.Id}' has no text.");
                    Link(choice.To, true);
                }
            }
        }

        /// <summary>Serializes to the binary format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.DialogueKind, writer =>
        {
            void Conditions(IReadOnlyList<FlagCondition> list)
            {
                writer.Int32(list.Count);
                foreach (var item in list)
                {
                    writer.String(item.Flag);
                    writer.Int32((int)item.Test);
                    writer.Int32(item.Value);
                }
            }

            void Changes(IReadOnlyList<FlagChange> list)
            {
                writer.Int32(list.Count);
                foreach (var item in list)
                {
                    writer.String(item.Flag);
                    writer.Int32(item.Adds ? 1 : 0);
                    writer.Int32(item.Value);
                }
            }

            writer.Int32(talks.Length);
            foreach (var talk in talks)
            {
                writer.String(talk.Name);
                writer.Int32(talk.Starts.Count);
                foreach (var start in talk.Starts)
                {
                    writer.Int32(start.Node);
                    Conditions(start.Conditions);
                }

                writer.Int32(talk.Nodes.Count);
                foreach (var node in talk.Nodes)
                {
                    writer.String(node.Id);
                    writer.String(node.Speaker);
                    writer.String(node.Text);
                    writer.Int32(node.Next);
                    Changes(node.Changes);
                    writer.Int32(node.Choices.Count);
                    foreach (var choice in node.Choices)
                    {
                        writer.String(choice.Text);
                        writer.Int32(choice.To);
                        Conditions(choice.Conditions);
                        Changes(choice.Changes);
                    }
                }
            }
        });

        /// <summary>Reads the binary format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static DialogueAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.DialogueKind);
            try
            {
                FlagCondition[] Conditions()
                {
                    var list = new FlagCondition[reader.Count("condition", 10)];
                    for (var i = 0; i < list.Length; i++)
                    {
                        var flag = reader.String();
                        var test = reader.Int32();
                        if (test < 0 || test > (int)FlagTest.Below) throw new FlintAssetException($"Unknown comparison {test}.");
                        list[i] = new FlagCondition(flag, (FlagTest)test, reader.Int32());
                    }

                    return list;
                }

                FlagChange[] Changes()
                {
                    var list = new FlagChange[reader.Count("change", 10)];
                    for (var i = 0; i < list.Length; i++)
                    {
                        var flag = reader.String();
                        var adds = reader.Int32();
                        if (adds != 0 && adds != 1) throw new FlintAssetException($"Unknown change {adds}.");
                        list[i] = new FlagChange(flag, adds == 1, reader.Int32());
                    }

                    return list;
                }

                var talks = new Dialogue[reader.Count("dialogue", 10)];
                for (var t = 0; t < talks.Length; t++)
                {
                    var name = reader.String();
                    var starts = new DialogueStart[reader.Count("start", 8)];
                    for (var i = 0; i < starts.Length; i++)
                    {
                        var node = reader.Int32();
                        starts[i] = new DialogueStart(node, Conditions());
                    }

                    var nodes = new DialogueNode[reader.Count("node", 18)];
                    for (var n = 0; n < nodes.Length; n++)
                    {
                        var id = reader.String();
                        var speaker = reader.String();
                        var text = reader.String();
                        var next = reader.Int32();
                        var changes = Changes();
                        var choices = new DialogueChoice[reader.Count("choice", 14)];
                        for (var c = 0; c < choices.Length; c++)
                        {
                            var said = reader.String();
                            var to = reader.Int32();
                            var conditions = Conditions();
                            choices[c] = new DialogueChoice(said, to, conditions, Changes());
                        }

                        nodes[n] = new DialogueNode(id, speaker, text, next, choices, changes);
                    }

                    talks[t] = new Dialogue(name, starts, nodes);
                }

                reader.End();
                return new DialogueAsset(talks);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}

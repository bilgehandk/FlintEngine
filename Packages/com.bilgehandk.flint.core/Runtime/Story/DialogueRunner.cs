using System;

namespace Flint.Core
{
    /// <summary>
    /// Walks through a talk, one node at a time. The flags it tests and changes are whole numbers in a
    /// <see cref="SaveData"/>, so saving the game saves them. A game shows <see cref="Speaker"/>, <see cref="Text"/> and
    /// the offered choices, and calls <see cref="Choose"/> or <see cref="Advance"/>.
    /// </summary>
    public sealed class DialogueRunner
    {
        private readonly SaveData flags;
        // The choices of the current node whose conditions held when it was reached.
        private readonly int[] offered = new int[DialogueAsset.MaxChoices];
        // The save keys of the names the game asked for, so that asking again joins no strings.
        private readonly System.Collections.Generic.Dictionary<string, string> keys =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);
        private Dialogue talk;
        private DialogueNode node;

        /// <summary>A runner over the talks of an asset and the flags of a save.</summary>
        public DialogueRunner(DialogueAsset asset, SaveData flags)
        {
            Asset = asset ?? throw new ArgumentNullException(nameof(asset));
            this.flags = flags ?? throw new ArgumentNullException(nameof(flags));
        }

        /// <summary>The talks.</summary>
        public DialogueAsset Asset { get; }
        /// <summary>Whether a talk is going on.</summary>
        public bool IsRunning => node != null;
        /// <summary>Who speaks; empty when nobody does or no talk is going on.</summary>
        public string Speaker => node?.Speaker ?? string.Empty;
        /// <summary>What is said; empty when no talk is going on.</summary>
        public string Text => node?.Text ?? string.Empty;
        /// <summary>How many answers are offered; with none, <see cref="Advance"/> goes on.</summary>
        public int ChoiceCount { get; private set; }

        /// <summary>The value of a flag; zero until it is set. A name given for the first time allocates.</summary>
        public int Flag(string name) => flags.GetInt(Key(name));

        /// <summary>Sets a flag, for what happens outside the talks.</summary>
        public void SetFlag(string name, int value) => flags.SetInt(Key(name), value);

        /// <summary>The text of an offered choice.</summary>
        public string ChoiceText(int index)
        {
            if ((uint)index >= (uint)ChoiceCount) throw new ArgumentOutOfRangeException(nameof(index));
            return node.Choices[offered[index]].Text;
        }

        /// <summary>
        /// Starts a talk at the first start whose conditions hold; false when there is no such talk or none holds.
        /// </summary>
        public bool Start(string name)
        {
            Stop();
            if (!Asset.TryGet(name, out talk)) return false;
            for (var i = 0; i < talk.Starts.Count; i++)
            {
                var start = talk.Starts[i];
                if (!Hold(start.Conditions)) continue;
                Reach(start.Node);
                return true;
            }

            return false;
        }

        /// <summary>Takes an offered answer; false when there is no such one.</summary>
        public bool Choose(int index)
        {
            if ((uint)index >= (uint)ChoiceCount) return false;
            var choice = node.Choices[offered[index]];
            Apply(choice.Changes);
            Reach(choice.To);
            return true;
        }

        /// <summary>Goes on from a node that offers nothing; false while an answer is asked for or nothing runs.</summary>
        public bool Advance()
        {
            if (node == null || ChoiceCount > 0) return false;
            Reach(node.Next);
            return true;
        }

        /// <summary>Ends the talk.</summary>
        public void Stop()
        {
            node = null;
            ChoiceCount = 0;
        }

        private string Key(string name)
        {
            if (name != null && keys.TryGetValue(name, out var key)) return key;
            key = DialogueAsset.KeyOf(name);
            keys.Add(name, key);
            return key;
        }

        private void Reach(int index)
        {
            Stop();
            if (index < 0) return;
            node = talk.Nodes[index];
            Apply(node.Changes);
            for (var i = 0; i < node.Choices.Count; i++)
                if (Hold(node.Choices[i].Conditions)) offered[ChoiceCount++] = i;
        }

        private bool Hold(System.Collections.Generic.IReadOnlyList<FlagCondition> conditions)
        {
            for (var i = 0; i < conditions.Count; i++)
                if (!conditions[i].Holds(flags)) return false;
            return true;
        }

        private void Apply(System.Collections.Generic.IReadOnlyList<FlagChange> changes)
        {
            for (var i = 0; i < changes.Count; i++) changes[i].Apply(flags);
        }
    }
}

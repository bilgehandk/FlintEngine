using System;
using System.Collections.Generic;
using System.Globalization;

namespace Flint.Core
{
    /// <summary>Compiles the human readable dialogue format to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.dialogue", "version": 1, "dialogues": { "elder": { "start": "hello", "nodes": {
    /// "hello": { "speaker": "@elder", "text": "@elder.hello", "set": [ { "flag": "met", "add": 1 } ],
    /// "choices": [ { "text": "@yes", "to": "good", "if": [ { "flag": "quest", "is": 0 } ] } ] } } } } }</c>.
    /// <c>start</c> is a node, or a list of <c>{ "node", "if" }</c> of which the first that holds is taken. A condition
    /// has one of <c>is</c>, <c>not</c>, <c>atLeast</c> and <c>below</c>; a change one of <c>to</c> and <c>add</c>.
    /// </remarks>
    public static class DialogueJson
    {
        private static readonly string[] Tests = { "is", "not", "atLeast", "below" };

        /// <summary>Compiles the talks. Errors name the line.</summary>
        public static byte[] Compile(string json) => Parse(json).ToBytes();

        /// <summary>Reads the talks of a text. Errors name the line.</summary>
        public static DialogueAsset Parse(string json)
        {
            var root = JsonDocument.Open(json, "flint.dialogue", "dialogues");
            var talks = new List<Dialogue>();
            try
            {
                foreach (var member in JsonDocument.Require(root, "dialogues", JsonKind.Object).Members)
                    talks.Add(Talk(member.Key, member.Value));
                return new DialogueAsset(talks);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }

        private static Dialogue Talk(string name, JsonValue value)
        {
            JsonDocument.RequireKeys(value, "a dialogue", "start", "nodes");
            var members = JsonDocument.Require(value, "nodes", JsonKind.Object).Members;
            var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < members.Count; i++) numbers.Add(members[i].Key, i);

            int Node(JsonValue reference) =>
                reference.Kind == JsonKind.String && numbers.TryGetValue(reference.Text, out var number)
                    ? number
                    : throw new FlintAssetException($"Line {reference.Line}: there is no node '{reference.Text}' in '{name}'.");

            int Link(JsonValue parent, string key) => parent.Member(key) == null ? -1 : Node(parent.Member(key));

            var start = value.Member("start") ?? throw new FlintAssetException($"Line {value.Line}: \"start\" is missing.");
            var starts = new List<DialogueStart>();
            if (start.Kind == JsonKind.Array)
                foreach (var item in start.Items)
                {
                    JsonDocument.RequireKeys(item, "a start", "node", "if");
                    starts.Add(new DialogueStart(Node(JsonDocument.Require(item, "node", JsonKind.String)), Conditions(item)));
                }
            else starts.Add(new DialogueStart(Node(start)));
            if (starts.Count == 0) throw new FlintAssetException($"Line {start.Line}: \"start\" names no node.");

            var nodes = new DialogueNode[members.Count];
            for (var i = 0; i < nodes.Length; i++)
            {
                var node = members[i].Value;
                JsonDocument.RequireKeys(node, "a node", "speaker", "text", "next", "choices", "set");
                var choices = new List<DialogueChoice>();
                if (node.Member("choices") != null)
                    foreach (var choice in JsonDocument.Require(node, "choices", JsonKind.Array).Items)
                    {
                        JsonDocument.RequireKeys(choice, "a choice", "text", "to", "if", "set");
                        choices.Add(new DialogueChoice(JsonDocument.Require(choice, "text", JsonKind.String).Text,
                            Link(choice, "to"), Conditions(choice), Changes(choice)));
                    }

                var speaker = node.Member("speaker") == null ? string.Empty : JsonDocument.Require(node, "speaker", JsonKind.String).Text;
                nodes[i] = new DialogueNode(members[i].Key, speaker, JsonDocument.Require(node, "text", JsonKind.String).Text,
                    Link(node, "next"), choices.ToArray(), Changes(node));
            }

            return new Dialogue(name, starts.ToArray(), nodes);
        }

        private static FlagCondition[] Conditions(JsonValue parent)
        {
            if (parent.Member("if") == null) return null;
            var list = new List<FlagCondition>();
            foreach (var item in JsonDocument.Require(parent, "if", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(item, "a condition", "flag", "is", "not", "atLeast", "below");
                var test = One(item, Tests);
                list.Add(new FlagCondition(Name(item), (FlagTest)test, Whole(item, Tests[test])));
            }

            return list.ToArray();
        }

        private static FlagChange[] Changes(JsonValue parent)
        {
            if (parent.Member("set") == null) return null;
            var keys = new[] { "to", "add" };
            var list = new List<FlagChange>();
            foreach (var item in JsonDocument.Require(parent, "set", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(item, "a change", "flag", "to", "add");
                var which = One(item, keys);
                list.Add(new FlagChange(Name(item), which == 1, Whole(item, keys[which])));
            }

            return list.ToArray();
        }

        private static string Name(JsonValue item)
        {
            var value = JsonDocument.Require(item, "flag", JsonKind.String);
            return value.Text.Length > 0 ? value.Text : throw new FlintAssetException($"Line {value.Line}: a flag needs a name.");
        }

        // The index of the one key of the list that is there.
        private static int One(JsonValue item, string[] keys)
        {
            var found = -1;
            for (var i = 0; i < keys.Length; i++)
            {
                if (item.Member(keys[i]) == null) continue;
                if (found >= 0) throw new FlintAssetException($"Line {item.Line}: only one of \"{keys[found]}\" and \"{keys[i]}\" fits.");
                found = i;
            }

            return found >= 0 ? found : throw new FlintAssetException($"Line {item.Line}: one of \"{string.Join("\", \"", keys)}\" is needed.");
        }

        // A whole number; true and false stand for 1 and 0.
        private static int Whole(JsonValue item, string key)
        {
            var value = item.Member(key);
            if (value.Kind == JsonKind.Boolean) return value.Boolean ? 1 : 0;
            return value.Kind == JsonKind.Number && int.TryParse(value.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
                ? number
                : throw new FlintAssetException($"Line {value.Line}: \"{key}\" needs a whole number.");
        }
    }
}

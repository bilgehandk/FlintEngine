using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>The kinds a JSON value can have.</summary>
    public enum SceneValueKind
    {
        /// <summary>No value.</summary>
        Null,
        /// <summary>True or false.</summary>
        Bool,
        /// <summary>A number.</summary>
        Number,
        /// <summary>A string.</summary>
        Text,
        /// <summary>A list.</summary>
        Array,
        /// <summary>Named members.</summary>
        Object,
    }

    /// <summary>An immutable field value as it is written in a scene file. Numbers keep their spelling.</summary>
    public sealed class SceneValue : IEquatable<SceneValue>
    {
        private static readonly IReadOnlyList<SceneValue> NoItems = new SceneValue[0];
        private static readonly IReadOnlyList<KeyValuePair<string, SceneValue>> NoMembers = new KeyValuePair<string, SceneValue>[0];

        private readonly string text;
        private readonly bool flag;

        private SceneValue(SceneValueKind kind, string text = null, bool flag = false,
            IReadOnlyList<SceneValue> items = null, IReadOnlyList<KeyValuePair<string, SceneValue>> members = null)
        {
            Kind = kind;
            this.text = text;
            this.flag = flag;
            Items = items ?? NoItems;
            Members = members ?? NoMembers;
        }

        /// <summary>What the value is.</summary>
        public SceneValueKind Kind { get; }
        /// <summary>Elements of a list, empty for other kinds.</summary>
        public IReadOnlyList<SceneValue> Items { get; }
        /// <summary>Members of an object in file order, empty for other kinds.</summary>
        public IReadOnlyList<KeyValuePair<string, SceneValue>> Members { get; }
        /// <summary>Whether this is null.</summary>
        public bool IsNull => Kind == SceneValueKind.Null;

        /// <summary>The null value.</summary>
        public static SceneValue Null { get; } = new SceneValue(SceneValueKind.Null);

        /// <summary>A boolean.</summary>
        public static SceneValue Bool(bool value) => new SceneValue(SceneValueKind.Bool, flag: value);

        /// <summary>A string.</summary>
        public static SceneValue Text(string value) =>
            value == null ? Null : new SceneValue(SceneValueKind.Text, value);

        /// <summary>A finite number, written as briefly as its precision allows.</summary>
        public static SceneValue Number(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
            var culture = CultureInfo.InvariantCulture;
            string written;
            if (value == Math.Floor(value) && Math.Abs(value) < 1e15) written = ((long)value).ToString(culture);
            else if ((float)value == value) written = ((float)value).ToString("R", culture);
            else written = value.ToString("R", culture);
            return new SceneValue(SceneValueKind.Number, written);
        }

        /// <summary>A list of numbers, the usual form of a vector.</summary>
        public static SceneValue Vector(params float[] parts)
        {
            var items = new SceneValue[parts.Length];
            for (var i = 0; i < parts.Length; i++) items[i] = Number(parts[i]);
            return new SceneValue(SceneValueKind.Array, items: items);
        }

        /// <summary>The number, or zero for other kinds.</summary>
        public double AsNumber() =>
            Kind == SceneValueKind.Number ? double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) : 0;

        /// <summary>
        /// A color as the compiler packs it, red in the lowest byte, from a number or "#RRGGBB[AA]"; white for anything else.
        /// </summary>
        public uint AsColor()
        {
            if (Kind == SceneValueKind.Number) return (uint)AsNumber();
            if (Kind != SceneValueKind.Text || (text.Length != 7 && text.Length != 9) || text[0] != '#'
                || !uint.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgba))
                return uint.MaxValue;
            if (text.Length == 7) rgba = (rgba << 8) | 0xFF;
            return (rgba >> 24) | ((rgba >> 8) & 0xFF00) | ((rgba << 8) & 0xFF0000) | (rgba << 24);
        }

        /// <summary>The string, or null for other kinds.</summary>
        public string AsText() => Kind == SceneValueKind.Text ? text : null;

        /// <summary>The boolean, false for other kinds.</summary>
        public bool AsBool() => Kind == SceneValueKind.Bool && flag;

        /// <summary>
        /// The parts of a vector written as a list, as one number for all parts or as an object with x, y, z and w.
        /// Missing parts of an object come from <paramref name="fallback"/>, or are zero.
        /// </summary>
        public float[] AsVector(int size, float[] fallback = null)
        {
            var result = new float[size];
            for (var i = 0; i < size; i++)
            {
                result[i] = fallback != null && i < fallback.Length ? fallback[i] : 0;
                if (Kind == SceneValueKind.Number) result[i] = (float)AsNumber();
                else if (Kind == SceneValueKind.Array && i < Items.Count) result[i] = (float)Items[i].AsNumber();
            }

            foreach (var member in Members)
            {
                var part = "xyzw".IndexOf(member.Key, StringComparison.Ordinal);
                if (member.Key.Length == 1 && part >= 0 && part < size) result[part] = (float)member.Value.AsNumber();
            }

            return result;
        }

        /// <inheritdoc />
        public bool Equals(SceneValue other) => other != null && ToString() == other.ToString();

        /// <inheritdoc />
        public override bool Equals(object obj) => Equals(obj as SceneValue);

        /// <inheritdoc />
        public override int GetHashCode() => ToString().GetHashCode();

        /// <summary>The JSON text of the value.</summary>
        public override string ToString()
        {
            var builder = new StringBuilder();
            Write(builder);
            return builder.ToString();
        }

        internal void Write(StringBuilder to)
        {
            switch (Kind)
            {
                case SceneValueKind.Null: to.Append("null"); break;
                case SceneValueKind.Bool: to.Append(flag ? "true" : "false"); break;
                case SceneValueKind.Number: to.Append(text); break;
                case SceneValueKind.Text: Quote(to, text); break;
                case SceneValueKind.Array:
                    to.Append('[');
                    for (var i = 0; i < Items.Count; i++)
                    {
                        if (i > 0) to.Append(", ");
                        Items[i].Write(to);
                    }

                    to.Append(']');
                    break;
                default: WriteMembers(to, Members); break;
            }
        }

        internal static void WriteMembers(StringBuilder to, IReadOnlyList<KeyValuePair<string, SceneValue>> members)
        {
            to.Append('{');
            for (var i = 0; i < members.Count; i++)
            {
                if (i > 0) to.Append(", ");
                Quote(to, members[i].Key);
                to.Append(": ");
                members[i].Value.Write(to);
            }

            to.Append('}');
        }

        internal static void Quote(StringBuilder to, string value)
        {
            to.Append('"');
            foreach (var c in value)
            {
                if (c == '"' || c == '\\') to.Append('\\').Append(c);
                else if (c == '\n') to.Append("\\n");
                else if (c == '\t') to.Append("\\t");
                else if (c == '\r') to.Append("\\r");
                else if (c < ' ') to.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else to.Append(c);
            }

            to.Append('"');
        }

        internal static SceneValue From(JsonValue json)
        {
            switch (json.Kind)
            {
                case JsonKind.Null: return Null;
                case JsonKind.Boolean: return Bool(json.Boolean);
                case JsonKind.Number: return new SceneValue(SceneValueKind.Number, json.Text);
                case JsonKind.String: return Text(json.Text);
                case JsonKind.Array:
                    var items = new SceneValue[json.Items.Count];
                    for (var i = 0; i < items.Length; i++) items[i] = From(json.Items[i]);
                    return new SceneValue(SceneValueKind.Array, items: items);
                default:
                    var members = new List<KeyValuePair<string, SceneValue>>(json.Members.Count);
                    foreach (var member in json.Members)
                        members.Add(new KeyValuePair<string, SceneValue>(member.Key, From(member.Value)));
                    return new SceneValue(SceneValueKind.Object, members: members);
            }
        }
    }
}

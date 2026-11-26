using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Flint.Core
{
    internal enum JsonKind { Object, Array, String, Number, Boolean, Null }

    /// <summary>A parsed JSON value with the line it started on.</summary>
    internal sealed class JsonValue
    {
        public JsonKind Kind;
        public int Line;
        /// <summary>String content, or the literal text of a number.</summary>
        public string Text;
        public bool Boolean;
        public List<JsonValue> Items;
        /// <summary>Object members in source order; keys are unique.</summary>
        public List<KeyValuePair<string, JsonValue>> Members;

        public JsonValue Member(string key)
        {
            for (var i = 0; i < Members.Count; i++)
                if (Members[i].Key == key) return Members[i].Value;
            return null;
        }
    }

    /// <summary>A strict RFC 8259 parser: no comments, no trailing commas, no duplicate keys.</summary>
    internal sealed class JsonParser
    {
        private const int MaxDepth = 64;
        private readonly string text;
        private int position;
        private int line = 1;

        private JsonParser(string text) => this.text = text;

        public static JsonValue Parse(string text)
        {
            var parser = new JsonParser(text);
            var value = parser.Value(0);
            parser.SkipSpace();
            if (parser.position < text.Length) throw parser.Error("unexpected text after the document");
            return value;
        }

        private JsonValue Value(int depth)
        {
            if (depth > MaxDepth) throw Error("nested too deep");
            SkipSpace();
            var value = new JsonValue { Line = line };
            var next = Peek();
            if (next == '{') ReadObject(value, depth);
            else if (next == '[') ReadArray(value, depth);
            else if (next == '"')
            {
                value.Kind = JsonKind.String;
                value.Text = ReadString();
            }
            else if (next == '-' || next >= '0' && next <= '9')
            {
                value.Kind = JsonKind.Number;
                value.Text = ReadNumber();
            }
            else if (Take("true")) { value.Kind = JsonKind.Boolean; value.Boolean = true; }
            else if (Take("false")) value.Kind = JsonKind.Boolean;
            else if (Take("null")) value.Kind = JsonKind.Null;
            else throw Error("expected a value");
            return value;
        }

        private void ReadObject(JsonValue value, int depth)
        {
            value.Kind = JsonKind.Object;
            value.Members = new List<KeyValuePair<string, JsonValue>>();
            var keys = new HashSet<string>(System.StringComparer.Ordinal);
            position++;
            SkipSpace();
            if (Peek() == '}') { position++; return; }
            while (true)
            {
                SkipSpace();
                if (Peek() != '"') throw Error("expected a key");
                var key = ReadString();
                if (!keys.Add(key)) throw Error($"key '{key}' appears twice");
                SkipSpace();
                Expect(':');
                value.Members.Add(new KeyValuePair<string, JsonValue>(key, Value(depth + 1)));
                SkipSpace();
                if (Peek() == ',') { position++; continue; }
                Expect('}');
                return;
            }
        }

        private void ReadArray(JsonValue value, int depth)
        {
            value.Kind = JsonKind.Array;
            value.Items = new List<JsonValue>();
            position++;
            SkipSpace();
            if (Peek() == ']') { position++; return; }
            while (true)
            {
                value.Items.Add(Value(depth + 1));
                SkipSpace();
                if (Peek() == ',') { position++; continue; }
                Expect(']');
                return;
            }
        }

        private string ReadString()
        {
            position++;
            var result = new StringBuilder();
            while (true)
            {
                if (position >= text.Length) throw Error("unterminated string");
                var c = text[position++];
                if (c == '"') return result.ToString();
                if (c < ' ') throw Error("control character in a string");
                if (c != '\\') { result.Append(c); continue; }
                if (position >= text.Length) throw Error("unterminated escape");
                switch (text[position++])
                {
                    case '"': result.Append('"'); break;
                    case '\\': result.Append('\\'); break;
                    case '/': result.Append('/'); break;
                    case 'b': result.Append('\b'); break;
                    case 'f': result.Append('\f'); break;
                    case 'n': result.Append('\n'); break;
                    case 'r': result.Append('\r'); break;
                    case 't': result.Append('\t'); break;
                    case 'u':
                        if (position + 4 > text.Length || !ushort.TryParse(text.Substring(position, 4),
                                NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                            throw Error("invalid \\u escape");
                        result.Append((char)code);
                        position += 4;
                        break;
                    default: throw Error("unknown escape");
                }
            }
        }

        private string ReadNumber()
        {
            var start = position;
            if (Peek() == '-') position++;
            if (Peek() == '0') position++;
            else Digits();
            if (Peek() == '.') { position++; Digits(); }
            if (Peek() == 'e' || Peek() == 'E')
            {
                position++;
                if (Peek() == '+' || Peek() == '-') position++;
                Digits();
            }

            return text.Substring(start, position - start);
        }

        private void Digits()
        {
            var start = position;
            while (Peek() >= '0' && Peek() <= '9') position++;
            if (start == position) throw Error("expected a digit");
        }

        private char Peek() => position < text.Length ? text[position] : '\0';

        private bool Take(string word)
        {
            if (string.CompareOrdinal(text, position, word, 0, word.Length) != 0) return false;
            position += word.Length;
            return true;
        }

        private void Expect(char c)
        {
            if (Peek() != c) throw Error($"expected '{c}'");
            position++;
        }

        private void SkipSpace()
        {
            while (position < text.Length)
            {
                var c = text[position];
                if (c == '\n') line++;
                else if (c != ' ' && c != '\t' && c != '\r') return;
                position++;
            }
        }

        private FlintAssetException Error(string message) => new FlintAssetException($"JSON line {line}: {message}.");
    }
}

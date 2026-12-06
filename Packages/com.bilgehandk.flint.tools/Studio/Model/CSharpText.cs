using System.Collections.Generic;

namespace Flint.Studio
{
    /// <summary>What a part of C# code is, as far as its colour goes.</summary>
    public enum CodeKind
    {
        /// <summary>A word of the language.</summary>
        Keyword,
        /// <summary>A string or a character.</summary>
        Text,
        /// <summary>A number.</summary>
        Number,
        /// <summary>A comment.</summary>
        Comment,
    }

    /// <summary>A part of a text that has a colour.</summary>
    public readonly struct CodeSpan
    {
        internal CodeSpan(CodeKind kind, int start, int length)
        {
            Kind = kind;
            Start = start;
            Length = length;
        }

        /// <summary>What it is.</summary>
        public CodeKind Kind { get; }
        /// <summary>Where it starts.</summary>
        public int Start { get; }
        /// <summary>How many characters it has.</summary>
        public int Length { get; }
    }

    /// <summary>What an editor needs to know of C# code: its colours and how new lines are indented.</summary>
    public static class CSharpText
    {
        private const int Step = 4;

        private static readonly HashSet<string> Keywords = new HashSet<string>(System.StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
            "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally",
            "fixed", "float", "for", "foreach", "get", "goto", "if", "implicit", "in", "int", "interface", "internal", "is",
            "lock", "long", "nameof", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private",
            "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "set", "short", "sizeof", "stackalloc",
            "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked",
            "unsafe", "ushort", "using", "var", "virtual", "void", "volatile", "when", "where", "while", "yield",
        };

        /// <summary>Whether a class may be called so.</summary>
        public static bool IsName(string name)
        {
            if (string.IsNullOrEmpty(name) || char.IsDigit(name[0]) || Keywords.Contains(name)) return false;
            foreach (var c in name)
                if (!IsWord(c)) return false;
            return true;
        }

        /// <summary>The coloured parts of a text, in order and apart from each other.</summary>
        public static IReadOnlyList<CodeSpan> Spans(string code)
        {
            var spans = new List<CodeSpan>();
            var i = 0;
            while (i < code.Length)
            {
                var c = code[i];
                var next = i + 1 < code.Length ? code[i + 1] : '\0';
                var start = i;
                if (c == '/' && next == '/')
                {
                    while (i < code.Length && code[i] != '\n') i++;
                    spans.Add(new CodeSpan(CodeKind.Comment, start, i - start));
                }
                else if (c == '/' && next == '*')
                {
                    var end = code.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                    i = end < 0 ? code.Length : end + 2;
                    spans.Add(new CodeSpan(CodeKind.Comment, start, i - start));
                }
                else if (c == '"' || c == '\'' || (c == '@' || c == '$') && (next == '"' || (next == '@' || next == '$') && i + 2 < code.Length && code[i + 2] == '"'))
                {
                    var verbatim = false;
                    for (; code[i] == '@' || code[i] == '$'; i++) verbatim |= code[i] == '@';
                    i = AfterQuote(code, i, verbatim);
                    spans.Add(new CodeSpan(CodeKind.Text, start, i - start));
                }
                else if (char.IsDigit(c))
                {
                    while (i < code.Length && (IsWord(code[i]) || code[i] == '.' && i + 1 < code.Length && char.IsDigit(code[i + 1]))) i++;
                    spans.Add(new CodeSpan(CodeKind.Number, start, i - start));
                }
                else if (IsWord(c))
                {
                    while (i < code.Length && IsWord(code[i])) i++;
                    if (Keywords.Contains(code.Substring(start, i - start))) spans.Add(new CodeSpan(CodeKind.Keyword, start, i - start));
                }
                else i++;
            }

            return spans;
        }

        /// <summary>The text with a new line at the cursor, indented as the line before it, and where the cursor then is.</summary>
        public static (string text, int cursor) NewLine(string text, int cursor)
        {
            var line = cursor == 0 ? 0 : text.LastIndexOf('\n', cursor - 1) + 1;
            var indent = 0;
            while (line + indent < cursor && text[line + indent] == ' ') indent++;
            var last = cursor - 1;
            while (last >= line && text[last] == ' ') last--;
            if (last >= line && text[last] == '{') indent += Step;
            return (text.Insert(cursor, "\n" + new string(' ', indent)), cursor + 1 + indent);
        }

        /// <summary>The text with spaces at the cursor up to the next column of four.</summary>
        public static (string text, int cursor) Indent(string text, int cursor)
        {
            var line = cursor == 0 ? 0 : text.LastIndexOf('\n', cursor - 1) + 1;
            var count = Step - (cursor - line) % Step;
            return (text.Insert(cursor, new string(' ', count)), cursor + count);
        }

        private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';

        // The place after the quote that closes the one at `open`; a string that is not closed ends with its line.
        private static int AfterQuote(string code, int open, bool verbatim)
        {
            var quote = code[open];
            for (var i = open + 1; i < code.Length; i++)
            {
                if (!verbatim && code[i] == '\\') i++;
                else if (!verbatim && code[i] == '\n') return i;
                else if (code[i] == quote)
                {
                    if (!verbatim || i + 1 >= code.Length || code[i + 1] != quote) return i + 1;
                    i++;
                }
            }

            return code.Length;
        }
    }
}

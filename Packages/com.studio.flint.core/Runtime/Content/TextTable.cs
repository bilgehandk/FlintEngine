using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>
    /// The texts of a game in its languages: a key stands for a text, and <see cref="Language"/> says which one is read.
    /// Looking a text up allocates nothing.
    /// </summary>
    public sealed class TextTable
    {
        private readonly string[] languages;
        private readonly string[] keys;
        // By key, then by language.
        private readonly string[][] values;
        private readonly Dictionary<string, int> rows;
        // "@key" to key, so that resolving a written reference cuts no strings.
        private readonly Dictionary<string, string> references;
        private int language;

        /// <summary>
        /// Creates a table: <paramref name="texts"/> holds, for every key, one text per language. An empty text is not
        /// translated yet.
        /// </summary>
        public TextTable(IReadOnlyList<string> languageCodes, IReadOnlyList<string> keyNames, IReadOnlyList<string[]> texts)
        {
            if (languageCodes == null) throw new ArgumentNullException(nameof(languageCodes));
            if (keyNames == null) throw new ArgumentNullException(nameof(keyNames));
            if (texts == null || texts.Count != keyNames.Count) throw new ArgumentException("Every key needs its texts.", nameof(texts));
            if (languageCodes.Count == 0) throw new ArgumentException("A table needs at least one language.", nameof(languageCodes));
            languages = new string[languageCodes.Count];
            for (var i = 0; i < languages.Length; i++)
            {
                var code = languageCodes[i];
                if (string.IsNullOrEmpty(code)) throw new ArgumentException("A language code is empty.", nameof(languageCodes));
                if (Array.IndexOf(languages, code) >= 0) throw new ArgumentException($"The language '{code}' is there twice.", nameof(languageCodes));
                languages[i] = code;
            }

            references = new Dictionary<string, string>(keyNames.Count, StringComparer.Ordinal);
            keys = new string[keyNames.Count];
            values = new string[keys.Length][];
            rows = new Dictionary<string, int>(keys.Length, StringComparer.Ordinal);
            for (var i = 0; i < keys.Length; i++)
            {
                keys[i] = keyNames[i] ?? throw new ArgumentException("A key is missing.", nameof(keyNames));
                if (rows.ContainsKey(keys[i])) throw new ArgumentException($"The key '{keys[i]}' is there twice.", nameof(keyNames));
                if (texts[i] == null || texts[i].Length != languages.Length)
                    throw new ArgumentException($"The key '{keys[i]}' needs {languages.Length} texts.", nameof(texts));
                values[i] = (string[])texts[i].Clone();
                rows.Add(keys[i], i);
                references.Add("@" + keys[i], keys[i]);
            }
        }

        /// <summary>The language codes, such as <c>en</c> and <c>tr</c>; the first is the one to fall back to.</summary>
        public IReadOnlyList<string> Languages => languages;

        /// <summary>The language that is read. Throws for one the table does not have.</summary>
        public string Language
        {
            get => languages[language];
            set
            {
                if (!TrySetLanguage(value)) throw new ArgumentException($"There is no language '{value}'.", nameof(value));
            }
        }

        /// <summary>Counts the changes of language, so that what shows texts knows to read them again.</summary>
        public int Version { get; private set; }

        /// <summary>Reads another language from now on; false when the table does not have it.</summary>
        public bool TrySetLanguage(string code)
        {
            var found = Array.IndexOf(languages, code);
            if (found < 0) return false;
            if (found == language) return true;
            language = found;
            Version++;
            return true;
        }

        /// <summary>Whether there is such a key.</summary>
        public bool Has(string key) => rows.ContainsKey(key);

        /// <summary>
        /// The text of a key. One that is not translated reads as the first language; an unknown key reads as itself, so
        /// that it is noticed.
        /// </summary>
        public string Get(string key)
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (!rows.TryGetValue(key, out var row)) return key;
            var text = values[row][language];
            return string.IsNullOrEmpty(text) ? values[row][0] ?? key : text;
        }

        /// <summary>
        /// A text as it was written in content: <c>@key</c> reads the text of the key, anything else stays as it is,
        /// an unknown key too. Allocates nothing.
        /// </summary>
        public string Resolve(string written)
        {
            if (written == null) throw new ArgumentNullException(nameof(written));
            return references.TryGetValue(written, out var key) ? Get(key) : written;
        }

        /// <summary>The same as <see cref="Get"/>.</summary>
        public string this[string key] => Get(key);

        /// <summary>The table as a content file.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.TextKind, writer =>
        {
            writer.Int32(languages.Length);
            foreach (var code in languages) writer.String(code);
            writer.Int32(keys.Length);
            for (var i = 0; i < keys.Length; i++)
            {
                writer.String(keys[i]);
                foreach (var text in values[i]) writer.String(text ?? string.Empty);
            }
        });

        /// <summary>Reads a table written by <see cref="ToBytes"/>.</summary>
        public static TextTable Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.TextKind);
            var codes = new string[reader.Count("language", 2)];
            for (var i = 0; i < codes.Length; i++) codes[i] = reader.String();
            var names = new string[reader.Count("text", 2)];
            var texts = new string[names.Length][];
            for (var i = 0; i < names.Length; i++)
            {
                names[i] = reader.String();
                texts[i] = new string[codes.Length];
                for (var l = 0; l < codes.Length; l++) texts[i][l] = reader.String();
            }

            reader.End();
            try
            {
                return new TextTable(codes, names, texts);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}

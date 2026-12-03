using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>Compiles the human readable text table to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.strings", "version": 1, "languages": ["en", "tr"],
    /// "strings": { "menu.play": ["PLAY", "OYNA"] } }</c>. Every key has one text per language; <c>""</c> means not
    /// translated yet.
    /// </remarks>
    public static class TextJson
    {
        /// <summary>Compiles a table. Errors name the line.</summary>
        public static byte[] Compile(string json) => Parse(json).ToBytes();

        /// <summary>Reads the table of a text. Errors name the line.</summary>
        public static TextTable Parse(string json)
        {
            var root = JsonDocument.Open(json, "flint.strings", "languages", "strings");
            var codes = new List<string>();
            foreach (var item in JsonDocument.Require(root, "languages", JsonKind.Array).Items) codes.Add(Text(item));
            var strings = JsonDocument.Require(root, "strings", JsonKind.Object);
            var keys = new List<string>();
            var texts = new List<string[]>();
            foreach (var member in strings.Members)
            {
                var list = JsonDocument.Require(strings, member.Key, JsonKind.Array);
                var row = new string[list.Items.Count];
                for (var i = 0; i < row.Length; i++) row[i] = Text(list.Items[i]);
                if (row.Length != codes.Count)
                    throw new FlintAssetException($"Line {list.Line}: \"{member.Key}\" needs {codes.Count} texts, one per language.");
                keys.Add(member.Key);
                texts.Add(row);
            }

            try
            {
                return new TextTable(codes, keys, texts);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }

        private static string Text(JsonValue value) => value.Kind == JsonKind.String
            ? value.Text
            : throw new FlintAssetException($"Line {value.Line}: a string was expected.");
    }
}

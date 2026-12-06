using System;
using System.Collections.Generic;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>
    /// Changes single strings of a JSON text and leaves the rest of it as it was written. A string is found by where it
    /// stands: the keys that lead to it, with <see cref="Item"/> for a place in a list.
    /// </summary>
    internal static class JsonStrings
    {
        public const string Item = "[]";

        private sealed class Level
        {
            public bool List;
            public bool Key = true;
            public int Start;
            public bool Marked;
        }

        /// <summary>
        /// The text with every value <paramref name="old"/> that stands where <paramref name="where"/> says replaced.
        /// Throws <see cref="FlintAssetException"/> for text that is not JSON.
        /// </summary>
        public static string Replace(string json, string old, string replacement, Func<IReadOnlyList<string>, bool> where)
        {
            var found = new List<(int start, int end)>();
            Walk(json, (value, path, start, end, _) =>
            {
                if (value == old && where(path)) found.Add((start, end));
            }, null);
            var text = new StringBuilder(json);
            for (var i = found.Count - 1; i >= 0; i--)
                text.Remove(found[i].start, found[i].end - found[i].start).Insert(found[i].start, "\"" + replacement + "\"");
            return text.ToString();
        }

        /// <summary>
        /// The text without the objects of lists that hold the value <paramref name="value"/> where
        /// <paramref name="where"/> says.
        /// </summary>
        public static string Remove(string json, string value, Func<IReadOnlyList<string>, bool> where)
        {
            var found = new List<(int start, int end)>();
            Walk(json, (text, path, start, end, owner) =>
            {
                if (text == value && where(path)) owner.Marked = true;
            }, (level, end) =>
            {
                if (level.Marked) found.Add((level.Start, end));
            });
            var result = json;
            for (var i = found.Count - 1; i >= 0; i--)
            {
                var (start, end) = found[i];
                var before = start - 1;
                while (before >= 0 && char.IsWhiteSpace(result[before])) before--;
                if (result[before] == ',') start = before;
                else
                {
                    // The first of its list: what follows it goes instead, up to the next one.
                    var after = end;
                    while (after < result.Length && char.IsWhiteSpace(result[after])) after++;
                    if (after < result.Length && result[after] == ',')
                    {
                        end = after + 1;
                        while (end < result.Length && char.IsWhiteSpace(result[end])) end++;
                    }
                }

                result = result.Remove(start, end - start);
            }

            return result;
        }

        private static void Walk(string json, Action<string, IReadOnlyList<string>, int, int, Level> found, Action<Level, int> closed)
        {
            // Everything below may take the text to be well formed.
            JsonParser.Parse(json);
            var levels = new List<Level>();
            var path = new List<string>();
            for (var i = 0; i < json.Length; i++)
            {
                var c = json[i];
                var top = levels.Count == 0 ? null : levels[levels.Count - 1];
                if (c == '{' || c == '[')
                {
                    levels.Add(new Level { List = c == '[', Start = i });
                    path.Add(c == '[' ? Item : null);
                }
                else if (c == '}' || c == ']')
                {
                    closed?.Invoke(top, i + 1);
                    levels.RemoveAt(levels.Count - 1);
                    path.RemoveAt(path.Count - 1);
                }
                else if (c == ',') top.Key = true;
                else if (c == ':') top.Key = false;
                else if (c == '"')
                {
                    var end = i + 1;
                    while (json[end] != '"') end += json[end] == '\\' ? 2 : 1;
                    end++;
                    var value = JsonParser.Parse(json.Substring(i, end - i)).Text;
                    if (top != null && !top.List && top.Key) path[path.Count - 1] = value;
                    else found(value, path, i, end, top);
                    i = end - 1;
                }
            }
        }
    }
}

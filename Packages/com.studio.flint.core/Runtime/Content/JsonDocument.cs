using System;
using System.Globalization;

namespace Flint.Core
{
    /// <summary>Shared checks of the JSON content compilers; every failure names the line.</summary>
    internal static class JsonDocument
    {
        /// <summary>Parses a document and checks its "format" and "version".</summary>
        public static JsonValue Open(string json, string format, params string[] keys)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            var root = JsonParser.Parse(json);
            RequireKeys(root, "the document", keys);
            if (root.Member("format")?.Text != format) throw new FlintAssetException($"\"format\" must be \"{format}\".");
            if (root.Member("version")?.Text != "1") throw new FlintAssetException($"Only {format} version 1 is supported.");
            return root;
        }

        public static void RequireKeys(JsonValue value, string what, params string[] allowed)
        {
            if (value.Kind != JsonKind.Object) throw new FlintAssetException($"Line {value.Line}: {what} must be an object.");
            foreach (var member in value.Members)
                if (member.Key != "format" && member.Key != "version" && Array.IndexOf(allowed, member.Key) < 0)
                    throw new FlintAssetException($"Line {member.Value.Line}: unknown key '{member.Key}' in {what}.");
        }

        public static JsonValue Require(JsonValue parent, string key, JsonKind kind)
        {
            var value = parent.Member(key)
                        ?? throw new FlintAssetException($"Line {parent.Line}: \"{key}\" is missing.");
            return value.Kind == kind
                ? value
                : throw new FlintAssetException($"Line {value.Line}: \"{key}\" must be a JSON {kind.ToString().ToLowerInvariant()}.");
        }

        /// <summary>A finite number.</summary>
        public static float Number(JsonValue value, string key)
        {
            if (value.Kind != JsonKind.Number
                || !float.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                || float.IsInfinity(number))
                throw new FlintAssetException($"Line {value.Line}: \"{key}\" must be a number.");
            return number;
        }

        /// <summary>Two finite numbers, as a list of exactly two.</summary>
        public static Unity.Mathematics.float2 Pair(JsonValue parent, string key)
        {
            var value = Require(parent, key, JsonKind.Array);
            if (value.Items.Count != 2) throw new FlintAssetException($"Line {value.Line}: \"{key}\" needs two numbers.");
            return new Unity.Mathematics.float2(Number(value.Items[0], key), Number(value.Items[1], key));
        }

        /// <summary>A "#RRGGBB[AA]" string packed with red in the lowest byte, the layout of vertex colors.</summary>
        public static uint Color(JsonValue value)
        {
            var text = value.Text;
            if ((text.Length != 7 && text.Length != 9) || text[0] != '#'
                || !uint.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgba))
                throw new FlintAssetException($"Line {value.Line}: '{text}' is not a #RRGGBB or #RRGGBBAA color.");
            if (text.Length == 7) rgba = (rgba << 8) | 0xFF;
            return (rgba >> 24) | ((rgba >> 8) & 0xFF00) | ((rgba << 8) & 0xFF0000) | (rgba << 24);
        }

        /// <summary>A positive number, or <paramref name="fallback"/> when the key is absent.</summary>
        public static float Positive(JsonValue parent, string key, float fallback)
        {
            if (parent.Member(key) == null) return fallback;
            var value = Require(parent, key, JsonKind.Number);
            if (!float.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                || !(number > 0) || float.IsInfinity(number))
                throw new FlintAssetException($"Line {value.Line}: \"{key}\" must be a positive number.");
            return number;
        }
    }
}

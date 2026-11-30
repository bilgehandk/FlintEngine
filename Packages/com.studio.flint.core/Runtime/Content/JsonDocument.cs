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

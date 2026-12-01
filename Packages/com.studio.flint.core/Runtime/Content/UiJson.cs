using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Compiles the human readable interface layout format to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.ui", "version": 1, "elements": [ { "name": "play", "kind": "button",
    /// "anchor": "bottom", "size": [40, 10], "offset": [0, 8], "text": "PLAY" } ] }</c>. Kinds are panel, label,
    /// number, button, toggle, slider and bar; anchors are topLeft to bottomRight; <c>textHeight</c>, <c>color</c>
    /// ("#RRGGBB" or "#RRGGBBAA") and <c>value</c> are optional.
    /// </remarks>
    public static class UiJson
    {
        /// <summary>Compiles a layout. Errors name the line.</summary>
        public static byte[] Compile(string json) => Parse(json).ToBytes();

        /// <summary>Reads a layout from its text. Errors name the line.</summary>
        public static UiLayout Parse(string json)
        {
            var root = JsonDocument.Open(json, "flint.ui", "elements");
            var elements = new List<UiElement>();
            foreach (var item in JsonDocument.Require(root, "elements", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(item, "an element", "name", "kind", "anchor", "size", "offset", "text", "textHeight",
                    "color", "value");
                var element = new UiElement
                {
                    Name = JsonDocument.Require(item, "name", JsonKind.String).Text,
                    Kind = Word<UiElementKind>(item, "kind"),
                    Anchor = item.Member("anchor") == null ? UiAnchor.Center : Word<UiAnchor>(item, "anchor"),
                    Size = Pair(item, "size"),
                    Offset = item.Member("offset") == null ? float2.zero : Pair(item, "offset"),
                    Text = item.Member("text") == null ? string.Empty : JsonDocument.Require(item, "text", JsonKind.String).Text,
                    TextHeight = JsonDocument.Positive(item, "textHeight", UiElement.DefaultTextHeight),
                    Value = item.Member("value") == null ? 0 : Number(JsonDocument.Require(item, "value", JsonKind.Number), "value"),
                };
                if (item.Member("color") != null) element.Color = Color(JsonDocument.Require(item, "color", JsonKind.String));
                elements.Add(element);
            }

            try
            {
                return new UiLayout(elements);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }

        // A kind or anchor as it is written: the enum name starting in lower case.
        private static T Word<T>(JsonValue item, string key) where T : struct, Enum
        {
            var value = JsonDocument.Require(item, key, JsonKind.String);
            foreach (T candidate in Enum.GetValues(typeof(T)))
            {
                var name = candidate.ToString();
                if (value.Text == char.ToLowerInvariant(name[0]) + name.Substring(1)) return candidate;
            }

            throw new FlintAssetException($"Line {value.Line}: '{value.Text}' is not a known {key}.");
        }

        private static float2 Pair(JsonValue item, string key)
        {
            var value = JsonDocument.Require(item, key, JsonKind.Array);
            if (value.Items.Count != 2) throw new FlintAssetException($"Line {value.Line}: \"{key}\" needs two numbers.");
            return new float2(Number(value.Items[0], key), Number(value.Items[1], key));
        }

        private static float Number(JsonValue value, string key)
        {
            if (value.Kind != JsonKind.Number
                || !float.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                || float.IsInfinity(number))
                throw new FlintAssetException($"Line {value.Line}: \"{key}\" must be a number.");
            return number;
        }

        // Packs "#RRGGBB[AA]" with red in the lowest byte, the layout of vertex colors.
        private static uint Color(JsonValue value)
        {
            var text = value.Text;
            if ((text.Length != 7 && text.Length != 9) || text[0] != '#'
                || !uint.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgba))
                throw new FlintAssetException($"Line {value.Line}: '{text}' is not a #RRGGBB or #RRGGBBAA color.");
            if (text.Length == 7) rgba = (rgba << 8) | 0xFF;
            return (rgba >> 24) | ((rgba >> 8) & 0xFF00) | ((rgba << 8) & 0xFF0000) | (rgba << 24);
        }
    }
}

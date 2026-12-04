using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Flint.Core
{
    /// <summary>A name for a sorting layer value.</summary>
    public readonly struct SortingLayer
    {
        /// <summary>The name; it contains neither "+" nor "-".</summary>
        public string Name { get; }
        /// <summary>The layer value, see <see cref="Sprite2D.Layer"/>.</summary>
        public short Value { get; }

        /// <summary>Creates a named layer.</summary>
        public SortingLayer(string name, short value)
        {
            Name = name;
            Value = value;
        }
    }

    /// <summary>
    /// The named sorting layers of a project, read from <c>layers.json</c> in its source folder:
    /// <c>{ "format": "flint.layers", "version": 1, "layers": [ { "name": "Actors", "value": 0 } ] }</c>.
    /// Scenes and prefabs may then write a sprite's layer as <c>"Actors"</c>, or with an order inside it as
    /// <c>"Actors+2"</c>; compiled content holds only the number. For tools, not for the running game.
    /// </summary>
    public sealed class SortingLayers
    {
        private static readonly char[] Signs = { '+', '-' };

        /// <summary>The name of the file in a source folder.</summary>
        public const string FileName = "layers.json";

        private SortingLayers(IReadOnlyList<SortingLayer> items) => Items = items;

        /// <summary>No named layers.</summary>
        public static SortingLayers None { get; } = new SortingLayers(Array.Empty<SortingLayer>());

        /// <summary>The layers, in the order they were written.</summary>
        public IReadOnlyList<SortingLayer> Items { get; }

        /// <summary>Reads a layer file. Errors name the line.</summary>
        public static SortingLayers Parse(string json)
        {
            var root = JsonDocument.Open(json, "flint.layers", "layers");
            var layers = new List<SortingLayer>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in JsonDocument.Require(root, "layers", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(item, "a layer", "name", "value");
                var name = JsonDocument.Require(item, "name", JsonKind.String).Text;
                var value = JsonDocument.Require(item, "value", JsonKind.Number);
                if (name.Length == 0 || name.IndexOfAny(Signs) >= 0)
                    throw new FlintAssetException($"Line {item.Line}: '{name}' is not a layer name; it may not be empty or contain + or -.");
                if (!names.Add(name)) throw new FlintAssetException($"Line {item.Line}: layer '{name}' is named twice.");
                if (!short.TryParse(value.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
                    throw new FlintAssetException($"Line {value.Line}: a layer value is a whole number from -32768 to 32767.");
                layers.Add(new SortingLayer(name, number));
            }

            return new SortingLayers(layers);
        }

        /// <summary>The layers of a source folder; none when it has no layer file.</summary>
        public static SortingLayers In(string folder)
        {
            if (folder == null) throw new ArgumentNullException(nameof(folder));
            var path = Path.Combine(folder, FileName);
            if (!File.Exists(path)) return None;
            try
            {
                return Parse(File.ReadAllText(path));
            }
            catch (FlintAssetException exception)
            {
                throw new FlintAssetException($"{path}: {exception.Message}", exception);
            }
        }

        /// <summary>The value of "Name", "Name+2" or "Name-2"; false for anything else and for values out of range.</summary>
        public bool TryResolve(string text, out short value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text)) return false;
            var sign = text.IndexOfAny(Signs);
            var name = sign < 0 ? text : text.Substring(0, sign);
            var order = 0;
            if (sign >= 0 && !int.TryParse(text.Substring(sign), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out order))
                return false;
            foreach (var layer in Items)
            {
                if (!string.Equals(layer.Name, name, StringComparison.Ordinal)) continue;
                var sum = (long)layer.Value + order;
                if (sum < short.MinValue || sum > short.MaxValue) return false;
                value = (short)sum;
                return true;
            }

            return false;
        }
    }
}

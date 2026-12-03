using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Compiles the human readable tilemap format to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.tilemap", "version": 1, "tileSize": 1, "origin": [-4, -3], "layer": -100,
    /// "tiles": [ { "sprite": "wall", "solid": true, "auto": false } ], "rows": [ "0..0", "0000" ] }</c>.
    /// Rows are listed from the top; <c>.</c> is empty and a character of <see cref="Symbols"/> is the tile at that index.
    /// </remarks>
    public static class TileMapJson
    {
        /// <summary>The characters that stand for tile kinds 0, 1, 2 and so on.</summary>
        public const string Symbols = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        /// <summary>The character of an empty cell.</summary>
        public const char Empty = '.';
        /// <summary>The layer of a map that names none: below sprites.</summary>
        public const short DefaultLayer = -100;

        /// <summary>Compiles a tilemap. Errors name the line.</summary>
        public static byte[] Compile(string json)
        {
            var root = JsonDocument.Open(json, "flint.tilemap", "tileSize", "origin", "layer", "tiles", "rows");
            var tileSize = JsonDocument.Positive(root, "tileSize", 1);
            var origin = float2.zero;
            if (root.Member("origin") != null)
            {
                var value = JsonDocument.Require(root, "origin", JsonKind.Array);
                if (value.Items.Count != 2) throw new FlintAssetException($"Line {value.Line}: \"origin\" needs two numbers.");
                origin = new float2(Number(value.Items[0], "origin"), Number(value.Items[1], "origin"));
            }

            var layer = DefaultLayer;
            if (root.Member("layer") != null)
            {
                var value = JsonDocument.Require(root, "layer", JsonKind.Number);
                if (!short.TryParse(value.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out layer))
                    throw new FlintAssetException($"Line {value.Line}: \"layer\" must be a whole number from -32768 to 32767.");
            }

            var kinds = new List<TileKind>();
            foreach (var tile in JsonDocument.Require(root, "tiles", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(tile, "a tile", "sprite", "solid", "auto");
                var sprite = JsonDocument.Require(tile, "sprite", JsonKind.String).Text;
                if (sprite.Length == 0) throw new FlintAssetException($"Line {tile.Line}: a tile needs a sprite name.");
                kinds.Add(new TileKind(sprite, Flag(tile, "solid"), Flag(tile, "auto")));
            }

            var rows = JsonDocument.Require(root, "rows", JsonKind.Array).Items;
            var size = int2.zero;
            if (rows.Count > 0)
            {
                size = new int2(rows[0].Text?.Length ?? 0, rows.Count);
                if (size.x == 0) throw new FlintAssetException($"Line {rows[0].Line}: a row must not be empty.");
                if (size.x > TileMapAsset.MaxSide || size.y > TileMapAsset.MaxSide || (long)size.x * size.y > TileMapAsset.MaxCells)
                    throw new FlintAssetException($"A map of {size.x} x {size.y} tiles is not supported.");
            }

            var cells = new byte[size.x * size.y];
            for (var r = 0; r < rows.Count; r++)
            {
                var row = rows[r];
                if (row.Kind != JsonKind.String || row.Text.Length != size.x)
                    throw new FlintAssetException($"Line {row.Line}: every row must be a string of the same length.");
                var y = size.y - 1 - r;
                for (var x = 0; x < size.x; x++)
                {
                    var symbol = row.Text[x];
                    if (symbol == Empty) continue;
                    var kind = Symbols.IndexOf(symbol);
                    if (kind < 0 || kind >= kinds.Count)
                        throw new FlintAssetException($"Line {row.Line}: '{symbol}' is not a tile kind of this map.");
                    cells[y * size.x + x] = (byte)(kind + 1);
                }
            }

            try
            {
                return new TileMapAsset(tileSize, origin, layer, kinds, size, cells).ToBytes();
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }

        private static bool Flag(JsonValue tile, string name) =>
            tile.Member(name) != null && JsonDocument.Require(tile, name, JsonKind.Boolean).Boolean;

        private static float Number(JsonValue value, string what) =>
            value.Kind == JsonKind.Number
            && float.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && !float.IsInfinity(number)
                ? number
                : throw new FlintAssetException($"Line {value.Line}: \"{what}\" needs finite numbers.");
    }
}

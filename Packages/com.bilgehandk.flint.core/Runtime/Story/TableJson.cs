using System;
using System.Collections.Generic;
using System.Globalization;

namespace Flint.Core
{
    /// <summary>Compiles the human readable table format to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.table", "version": 1, "columns": [ { "name": "id", "type": "text" },
    /// { "name": "life", "type": "int" } ], "rows": [ [ "slime", 5 ] ] }</c>. Types are <c>text</c>, <c>int</c>,
    /// <c>number</c> and <c>bool</c>; every row has one value per column.
    /// </remarks>
    public static class TableJson
    {
        private static readonly string[] Types = { "text", "int", "number", "bool" };

        /// <summary>Compiles a table. Errors name the line.</summary>
        public static byte[] Compile(string json) => Parse(json).ToBytes();

        /// <summary>Reads the table of a text. Errors name the line.</summary>
        public static DataTable Parse(string json)
        {
            var root = JsonDocument.Open(json, "flint.table", "columns", "rows");
            var columns = JsonDocument.Require(root, "columns", JsonKind.Array).Items;
            var rows = JsonDocument.Require(root, "rows", JsonKind.Array).Items;
            var names = new string[columns.Count];
            var values = new Array[columns.Count];
            foreach (var row in rows)
                if (row.Kind != JsonKind.Array || row.Items.Count != columns.Count)
                    throw new FlintAssetException($"Line {row.Line}: a row needs {columns.Count} values.");
            for (var c = 0; c < names.Length; c++)
            {
                JsonDocument.RequireKeys(columns[c], "a column", "name", "type");
                names[c] = JsonDocument.Require(columns[c], "name", JsonKind.String).Text;
                var written = JsonDocument.Require(columns[c], "type", JsonKind.String);
                var type = Array.IndexOf(Types, written.Text);
                if (type < 0) throw new FlintAssetException($"Line {written.Line}: there is no type '{written.Text}'.");
                values[c] = type == 0 ? Column(rows, c, Text) : type == 1 ? (Array)Column(rows, c, Whole)
                    : type == 2 ? (Array)Column(rows, c, v => JsonDocument.Number(v, "a number column")) : Column(rows, c, Truth);
            }

            try
            {
                return new DataTable(names, values);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }

        private static T[] Column<T>(List<JsonValue> rows, int column, Func<JsonValue, T> read)
        {
            var result = new T[rows.Count];
            for (var r = 0; r < result.Length; r++) result[r] = read(rows[r].Items[column]);
            return result;
        }

        private static string Text(JsonValue value) => value.Kind == JsonKind.String
            ? value.Text
            : throw new FlintAssetException($"Line {value.Line}: a string was expected.");

        private static int Whole(JsonValue value) =>
            value.Kind == JsonKind.Number && int.TryParse(value.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
                ? number
                : throw new FlintAssetException($"Line {value.Line}: a whole number was expected.");

        private static bool Truth(JsonValue value) => value.Kind == JsonKind.Boolean
            ? value.Boolean
            : throw new FlintAssetException($"Line {value.Line}: true or false was expected.");
    }
}

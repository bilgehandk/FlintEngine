using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>What the values of a column are.</summary>
    public enum ColumnType
    {
        /// <summary>A string.</summary>
        Text,
        /// <summary>A whole number.</summary>
        Int,
        /// <summary>A number.</summary>
        Number,
        /// <summary>True or false.</summary>
        Bool,
    }

    /// <summary>
    /// Rows of game data, such as enemies or items. The first column is the <c>id</c> of a row. Look columns up once and
    /// keep their numbers; reading values allocates nothing.
    /// </summary>
    public sealed class DataTable
    {
        /// <summary>Most columns of a table.</summary>
        public const int MaxColumns = 64;

        private readonly string[] names;
        private readonly ColumnType[] types;
        // By column: string[], int[], float[] or bool[].
        private readonly Array[] values;
        private readonly Dictionary<string, int> rows;

        /// <summary>
        /// Creates a table over one array per column, all of the same length: <c>string[]</c>, <c>int[]</c>,
        /// <c>float[]</c> or <c>bool[]</c>. The first column is a text column called <c>id</c> with a value of its own in
        /// every row. The arrays are copied.
        /// </summary>
        public DataTable(IReadOnlyList<string> columnNames, IReadOnlyList<Array> columns)
        {
            if (columnNames == null) throw new ArgumentNullException(nameof(columnNames));
            if (columns == null) throw new ArgumentNullException(nameof(columns));
            if (columnNames.Count != columns.Count || columns.Count == 0 || columns.Count > MaxColumns || columnNames[0] != "id"
                || !(columns[0] is string[]))
                throw new ArgumentException($"A table has 1 to {MaxColumns} columns, the first a text column called \"id\".");
            names = new string[columns.Count];
            types = new ColumnType[columns.Count];
            values = new Array[columns.Count];
            RowCount = columns[0].Length;
            for (var i = 0; i < names.Length; i++)
            {
                var name = columnNames[i];
                if (string.IsNullOrEmpty(name)) throw new ArgumentException($"Column {i} has no name.");
                if (Array.IndexOf(names, name) >= 0) throw new ArgumentException($"The column '{name}' is there twice.");
                names[i] = name;
                var column = columns[i];
                types[i] = column is string[] text && Array.IndexOf(text, null) < 0 ? Core.ColumnType.Text
                    : column is int[] ? Core.ColumnType.Int : column is float[] ? Core.ColumnType.Number
                    : column is bool[] ? Core.ColumnType.Bool
                    : throw new ArgumentException($"The column '{name}' has values of a kind that is not supported, or missing ones.");
                if (column.Length != RowCount) throw new ArgumentException($"The column '{name}' needs {RowCount} values.");
                values[i] = (Array)column.Clone();
            }

            rows = new Dictionary<string, int>(RowCount, StringComparer.Ordinal);
            var ids = (string[])values[0];
            for (var i = 0; i < ids.Length; i++)
            {
                if (ids[i].Length == 0 || rows.ContainsKey(ids[i])) throw new ArgumentException($"The id '{ids[i]}' is empty or there twice.");
                rows.Add(ids[i], i);
            }
        }

        /// <summary>Number of columns.</summary>
        public int ColumnCount => names.Length;
        /// <summary>Number of rows.</summary>
        public int RowCount { get; }

        /// <summary>The name of a column.</summary>
        public string ColumnName(int column) => names[column];
        /// <summary>What the values of a column are.</summary>
        public ColumnType ColumnType(int column) => types[column];

        /// <summary>The number of the column with a name. Throws when there is none.</summary>
        public int Column(string name)
        {
            var found = Array.IndexOf(names, name);
            return found >= 0 ? found : throw new ArgumentException($"There is no column '{name}'.", nameof(name));
        }

        /// <summary>The number of the row with an id.</summary>
        public bool TryRow(string id, out int row) => rows.TryGetValue(id, out row);

        /// <summary>The number of the row with an id. Throws when there is none.</summary>
        public int Row(string id) => TryRow(id, out var row) ? row : throw new ArgumentException($"There is no row '{id}'.", nameof(id));

        /// <summary>The id of a row.</summary>
        public string Id(int row) => GetText(row, 0);

        /// <summary>A value of a text column.</summary>
        public string GetText(int row, int column) => Of<string>(row, column);
        /// <summary>A value of a whole number column.</summary>
        public int GetInt(int row, int column) => Of<int>(row, column);
        /// <summary>A value of a number or whole number column.</summary>
        public float GetNumber(int row, int column) =>
            Require(row, column) is int[] whole ? whole[row] : Of<float>(row, column);
        /// <summary>A value of a true or false column.</summary>
        public bool GetBool(int row, int column) => Of<bool>(row, column);

        private Array Require(int row, int column)
        {
            if ((uint)column >= (uint)names.Length) throw new ArgumentOutOfRangeException(nameof(column));
            if ((uint)row >= (uint)RowCount) throw new ArgumentOutOfRangeException(nameof(row));
            return values[column];
        }

        private T Of<T>(int row, int column) =>
            Require(row, column) is T[] typed ? typed[row]
                : throw new InvalidOperationException($"The column '{names[column]}' holds {types[column]} values.");

        /// <summary>Serializes to the binary format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.TableKind, writer =>
        {
            writer.Int32(names.Length);
            writer.Int32(RowCount);
            for (var c = 0; c < names.Length; c++)
            {
                writer.String(names[c]);
                writer.Int32((int)types[c]);
                for (var r = 0; r < RowCount; r++)
                    if (values[c] is string[] text) writer.String(text[r]);
                    else if (values[c] is int[] whole) writer.Int32(whole[r]);
                    else if (values[c] is float[] number) writer.Single(number[r]);
                    else writer.Int32(((bool[])values[c])[r] ? 1 : 0);
            }
        });

        /// <summary>Reads the binary format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static DataTable Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.TableKind);
            var count = reader.Int32();
            if (count < 1 || count > MaxColumns) throw new FlintAssetException($"Impossible column count {count}.");
            // Every row takes at least the two bytes of its id.
            var length = reader.Count("row", 2);
            var columnNames = new string[count];
            var columns = new Array[count];
            for (var c = 0; c < count; c++)
            {
                columnNames[c] = reader.String();
                var type = reader.Int32();
                if (type == (int)Core.ColumnType.Text)
                {
                    var text = new string[length];
                    for (var r = 0; r < length; r++) text[r] = reader.String();
                    columns[c] = text;
                }
                else if (type == (int)Core.ColumnType.Int)
                {
                    var whole = new int[length];
                    for (var r = 0; r < length; r++) whole[r] = reader.Int32();
                    columns[c] = whole;
                }
                else if (type == (int)Core.ColumnType.Number)
                {
                    var number = new float[length];
                    for (var r = 0; r < length; r++) number[r] = reader.Single();
                    columns[c] = number;
                }
                else if (type == (int)Core.ColumnType.Bool)
                {
                    var truth = new bool[length];
                    for (var r = 0; r < length; r++)
                    {
                        var value = reader.Int32();
                        if (value != 0 && value != 1) throw new FlintAssetException($"{value} is neither true nor false.");
                        truth[r] = value == 1;
                    }

                    columns[c] = truth;
                }
                else throw new FlintAssetException($"Unknown column type {type}.");
            }

            reader.End();
            try
            {
                return new DataTable(columnNames, columns);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}

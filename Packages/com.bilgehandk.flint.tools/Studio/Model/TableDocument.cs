using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>
    /// A data table file (<c>*.table.json</c>) being edited. Cells are shown and entered as text; a change is accepted
    /// only when the content compiler accepts the file it gives.
    /// </summary>
    public sealed class TableDocument : IEditedDocument
    {
        private static readonly string[] TypeNames = { "text", "int", "number", "bool" };

        private sealed class Table
        {
            public readonly string[] Names;
            public readonly ColumnType[] Types;
            // By row, then by column, in the canonical spelling of the column's type.
            public readonly string[][] Rows;

            public Table(string[] names, ColumnType[] types, string[][] rows)
            {
                Names = names;
                Types = types;
                Rows = rows;
            }
        }

        private readonly History<Table> history;

        private TableDocument(Table table)
        {
            history = new History<Table>(table, Write(table), () => Changed?.Invoke());
        }

        /// <inheritdoc />
        public event Action Changed;

        /// <summary>Number of columns, the <c>id</c> included.</summary>
        public int ColumnCount => history.State.Names.Length;
        /// <summary>Number of rows.</summary>
        public int RowCount => history.State.Rows.Length;
        /// <inheritdoc />
        public bool IsDirty => history.IsDirty;
        /// <inheritdoc />
        public bool CanUndo => history.Depth > 0;
        /// <inheritdoc />
        public bool CanRedo => history.CanRedo;

        /// <summary>A table with only the <c>id</c> column and no rows.</summary>
        public static TableDocument Empty() =>
            new TableDocument(new Table(new[] { "id" }, new[] { ColumnType.Text }, Array.Empty<string[]>()));

        /// <summary>Reads the text of a table file.</summary>
        public static TableDocument Parse(string json) => new TableDocument(Read(json));

        /// <summary>Reads a table file.</summary>
        public static TableDocument Open(string path) => Parse(File.ReadAllText(path));

        /// <summary>Unsaved work against the text its file holds now.</summary>
        public static TableDocument Restore(string unsaved, string saved)
        {
            var document = Parse(unsaved);
            document.history.SetSaved(Write(Read(saved)));
            return document;
        }

        /// <summary>The name of a column.</summary>
        public string ColumnName(int column) => history.State.Names[column];

        /// <summary>What the values of a column are.</summary>
        public ColumnType TypeOf(int column) => history.State.Types[column];

        /// <summary>A value as text; booleans are <c>true</c> or <c>false</c>.</summary>
        public string Cell(int row, int column) => history.State.Rows[row][column];

        /// <summary>Changes a value. Throws <see cref="FlintAssetException"/> when the text does not fit the column.</summary>
        public void SetCell(int row, int column, string text)
        {
            RequireRow(row);
            RequireColumn(column);
            var rows = history.State.Rows.ToArray();
            rows[row] = (string[])rows[row].Clone();
            rows[row][column] = Canonical(text, history.State.Types[column]);
            Apply("Edit " + ColumnName(column), history.State.Names, history.State.Types, rows);
        }

        /// <summary>Adds a row with empty values at the end and returns its number.</summary>
        public int AddRow()
        {
            var table = history.State;
            var row = table.Types.Select(Blank).ToArray();
            row[0] = FreeId("row");
            Apply("Add row", table.Names, table.Types, table.Rows.Append(row).ToArray());
            return RowCount - 1;
        }

        /// <summary>Copies a row below itself under a new id and returns the number of the copy.</summary>
        public int DuplicateRow(int row)
        {
            RequireRow(row);
            var rows = history.State.Rows.ToList();
            var copy = (string[])rows[row].Clone();
            copy[0] = FreeId(copy[0]);
            rows.Insert(row + 1, copy);
            Apply("Copy row", history.State.Names, history.State.Types, rows.ToArray());
            return row + 1;
        }

        /// <summary>Moves a row up or down, as far as the table goes, and returns where it is then.</summary>
        public int MoveRow(int row, int by)
        {
            RequireRow(row);
            var target = Math.Max(0, Math.Min(RowCount - 1, row + by));
            if (target == row) return row;
            var rows = history.State.Rows.ToList();
            var moved = rows[row];
            rows.RemoveAt(row);
            rows.Insert(target, moved);
            Apply("Move row", history.State.Names, history.State.Types, rows.ToArray());
            return target;
        }

        /// <summary>Removes a row.</summary>
        public void RemoveRow(int row)
        {
            RequireRow(row);
            Apply("Remove row", history.State.Names, history.State.Types, history.State.Rows.Where((_, i) => i != row).ToArray());
        }

        /// <summary>Adds a column with empty values at the end and returns its number.</summary>
        public int AddColumn(string name, ColumnType type)
        {
            var table = history.State;
            Apply("Add " + name, table.Names.Append(name).ToArray(), table.Types.Append(type).ToArray(),
                table.Rows.Select(r => r.Append(Blank(type)).ToArray()).ToArray());
            return ColumnCount - 1;
        }

        /// <summary>Gives a column another name; the <c>id</c> keeps its own.</summary>
        public void RenameColumn(int column, string name)
        {
            RequireOther(column);
            var names = (string[])history.State.Names.Clone();
            names[column] = name;
            Apply("Rename column", names, history.State.Types, history.State.Rows);
        }

        /// <summary>Changes what a column holds. Throws when a value does not fit the new type.</summary>
        public void SetColumnType(int column, ColumnType type)
        {
            RequireOther(column);
            var types = (ColumnType[])history.State.Types.Clone();
            types[column] = type;
            var rows = history.State.Rows.Select(r =>
            {
                var copy = (string[])r.Clone();
                copy[column] = Canonical(copy[column], type);
                return copy;
            }).ToArray();
            Apply("Change column type", history.State.Names, types, rows);
        }

        /// <summary>Removes a column; the <c>id</c> stays.</summary>
        public void RemoveColumn(int column)
        {
            RequireOther(column);
            var table = history.State;
            Apply("Remove " + table.Names[column], table.Names.Where((_, i) => i != column).ToArray(),
                table.Types.Where((_, i) => i != column).ToArray(),
                table.Rows.Select(r => r.Where((_, i) => i != column).ToArray()).ToArray());
        }

        /// <inheritdoc />
        public void Undo() => history.Undo();

        /// <inheritdoc />
        public void Redo() => history.Redo();

        /// <inheritdoc />
        public string ToJson() => history.Text;

        /// <inheritdoc />
        public void Save(string path)
        {
            File.WriteAllText(path, ToJson());
            history.MarkSaved();
        }

        private void RequireRow(int row)
        {
            if ((uint)row >= (uint)RowCount) throw new FlintAssetException($"There is no row {row}.");
        }

        private void RequireColumn(int column)
        {
            if ((uint)column >= (uint)ColumnCount) throw new FlintAssetException($"There is no column {column}.");
        }

        private void RequireOther(int column)
        {
            RequireColumn(column);
            if (column == 0) throw new FlintAssetException("The \"id\" column stays as it is.");
        }

        private string FreeId(string stem)
        {
            var id = stem;
            for (var i = 2; history.State.Rows.Any(r => r[0] == id); i++) id = stem + "-" + i;
            return id;
        }

        private static string Blank(ColumnType type) =>
            type == ColumnType.Text ? string.Empty : type == ColumnType.Bool ? "false" : "0";

        private static string Canonical(string text, ColumnType type)
        {
            text ??= string.Empty;
            if (type == ColumnType.Text) return text;
            var trimmed = text.Trim();
            var culture = CultureInfo.InvariantCulture;
            if (type == ColumnType.Int)
                return int.TryParse(trimmed, NumberStyles.AllowLeadingSign, culture, out var whole)
                    ? whole.ToString(culture)
                    : throw new FlintAssetException($"'{text}' is not a whole number.");
            if (type == ColumnType.Number)
                return float.TryParse(trimmed, NumberStyles.Float, culture, out var number) && !float.IsNaN(number) && !float.IsInfinity(number)
                    ? SceneValue.Number(number).ToString()
                    : throw new FlintAssetException($"'{text}' is not a number.");
            if (trimmed == "1" || string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase)) return "true";
            if (trimmed == "0" || string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase)) return "false";
            throw new FlintAssetException($"'{text}' is neither true nor false.");
        }

        private static Table Read(string json)
        {
            var data = TableJson.Parse(json);
            var names = new string[data.ColumnCount];
            var types = new ColumnType[names.Length];
            for (var c = 0; c < names.Length; c++)
            {
                names[c] = data.ColumnName(c);
                types[c] = data.ColumnType(c);
            }

            var rows = new string[data.RowCount][];
            for (var r = 0; r < rows.Length; r++)
            {
                rows[r] = new string[names.Length];
                for (var c = 0; c < names.Length; c++)
                    rows[r][c] = types[c] == ColumnType.Text ? data.GetText(r, c)
                        : types[c] == ColumnType.Int ? data.GetInt(r, c).ToString(CultureInfo.InvariantCulture)
                        : types[c] == ColumnType.Number ? SceneValue.Number(data.GetNumber(r, c)).ToString()
                        : data.GetBool(r, c) ? "true" : "false";
            }

            return new Table(names, types, rows);
        }

        private void Apply(string step, string[] names, ColumnType[] types, string[][] rows)
        {
            var table = new Table(names, types, rows);
            var text = Write(table);
            // The compiler is the judge of what a valid file is.
            TableJson.Parse(text);
            if (text != history.Text) history.Apply(step, table, text);
        }

        // One row per line.
        private static string Write(Table table)
        {
            var json = new StringBuilder("{\"format\": \"flint.table\", \"version\": 1,\n \"columns\": [");
            for (var c = 0; c < table.Names.Length; c++)
            {
                json.Append(c == 0 ? "\n  {\"name\": " : ",\n  {\"name\": ");
                SceneValue.Quote(json, table.Names[c] ?? string.Empty);
                json.Append(", \"type\": \"").Append(TypeNames[(int)table.Types[c]]).Append("\"}");
            }

            json.Append("],\n \"rows\": [");
            for (var r = 0; r < table.Rows.Length; r++)
            {
                json.Append(r == 0 ? "\n  [" : ",\n  [");
                for (var c = 0; c < table.Names.Length; c++)
                {
                    if (c > 0) json.Append(", ");
                    if (table.Types[c] == ColumnType.Text) SceneValue.Quote(json, table.Rows[r][c]);
                    else json.Append(table.Rows[r][c]);
                }

                json.Append(']');
            }

            return json.Append("]}\n").ToString();
        }
    }
}

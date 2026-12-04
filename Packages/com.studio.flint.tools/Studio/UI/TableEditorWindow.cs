using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Flint.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEditor.UIElements;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// Edits the data tables (<c>*.table.json</c>) of the game, such as the cards of a deck or the levels of a puzzle
    /// (menu <c>Flint → Table Editor</c>): a grid of typed columns where every row has an id of its own.
    /// </summary>
    public sealed class TableEditorWindow : DocumentWindow<TableDocument>
    {
        private static readonly List<string> Types = new List<string> { "text", "int", "number", "bool" };

        private ScrollView grid;
        private Label summary;
        private TextField newColumn, columnName;
        private DropdownField newType, columnType;
        private Button copyRow, deleteRow, rowUp, rowDown, deleteColumn;
        // The columns and the number of rows the grid was built for.
        private string built;

        /// <summary>The chosen row, or -1.</summary>
        public int Row { get; private set; } = -1;
        /// <summary>The chosen column, or -1.</summary>
        public int Column { get; private set; } = -1;

        /// <summary>Opens or focuses the window.</summary>
#if UNITY_EDITOR
        [MenuItem("Flint/Table Editor")]
#endif
        public static TableEditorWindow Open()
        {
            var window = GetWindow<TableEditorWindow>();
            window.titleContent = new GUIContent("Flint Table Editor");
            window.minSize = new Vector2(700, 400);
            return window;
        }

        /// <summary>Opens the window on a table file.</summary>
        public static void OpenFile(string file) => Open().Switch(file);

        /// <summary>Chooses a cell, a whole row (column -1) or a whole column (row -1).</summary>
        public void Select(int row, int column)
        {
            Row = row;
            Column = column;
            ShowSelection();
        }

        private protected override string Suffix => ".table.json";
        private protected override string NewName => "table";
        private protected override TableDocument CreateEmpty() => TableDocument.Empty();
        private protected override TableDocument OpenDocument(string file) => TableDocument.Open(file);
        private protected override TableDocument RestoreDocument(string unsavedText, string savedText) =>
            TableDocument.Restore(unsavedText, savedText);

        private protected override void Opened()
        {
            Row = Column = -1;
            built = null;
        }

        private protected override void BuildBody(VisualElement root, VisualElement toolbar)
        {
            built = null;
            var rows = Bar();
            rows.Add(Press("add-row", "+ Row", () => Row = Document.AddRow()));
            copyRow = Press("copy-row", "Copy", () => Row = Document.DuplicateRow(Row));
            deleteRow = Press("delete-row", "Delete", () => Document.RemoveRow(Row));
            rowUp = Press("row-up", "↑", () => Row = Document.MoveRow(Row, -1));
            rowDown = Press("row-down", "↓", () => Row = Document.MoveRow(Row, 1));
            foreach (var item in new[] { copyRow, deleteRow, rowUp, rowDown }) rows.Add(item);
            var gap = new VisualElement();
            gap.AddToClassList("spacer");
            rows.Add(gap);
            newColumn = new TextField { name = "new-column", tooltip = "Name of a new column" };
            newColumn.AddToClassList("table-name");
            newType = new DropdownField(Types, 0) { name = "new-type" };
            newType.AddToClassList("table-type");
            rows.Add(new Label("New column"));
            rows.Add(newColumn);
            rows.Add(newType);
            rows.Add(Press("add-column", "+ Column", () =>
            {
                Column = Document.AddColumn(newColumn.value.Trim(), (ColumnType)newType.index);
                newColumn.SetValueWithoutNotify(string.Empty);
            }));
            root.Add(rows);

            var columns = Bar();
            columnName = new TextField("Column") { name = "column-name", isDelayed = true };
            columnName.AddToClassList("table-column");
            columnName.RegisterValueChangedCallback(e => Attempt(() => Document.RenameColumn(Column, e.newValue.Trim())));
            columnType = new DropdownField(Types, 0) { name = "column-type" };
            columnType.AddToClassList("table-type");
            columnType.RegisterValueChangedCallback(_ => Attempt(() => Document.SetColumnType(Column, (ColumnType)columnType.index)));
            deleteColumn = Press("delete-column", "Delete column", () =>
            {
                var gone = Column;
                Column = -1;
                Document.RemoveColumn(gone);
            });
            summary = new Label { name = "table-summary" };
            columns.Add(columnName);
            columns.Add(columnType);
            columns.Add(deleteColumn);
            columns.Add(summary);
            root.Add(columns);

            grid = new ScrollView(ScrollViewMode.VerticalAndHorizontal) { name = "table-grid" };
            grid.AddToClassList("table-grid");
            root.Add(grid);
        }

        private protected override void ShowDocument()
        {
            if (grid == null) return;
            if (Document == null)
            {
                grid.Clear();
                built = null;
                return;
            }

            Row = Math.Min(Row, Document.RowCount - 1);
            Column = Math.Min(Column, Document.ColumnCount - 1);
            var shape = Shape();
            if (shape == built) ShowValues();
            else Build();
            built = shape;
            ShowSelection();
        }

        private string Shape() => Document.RowCount + string.Concat(Enumerable.Range(0, Document.ColumnCount)
            .Select(c => "\n" + Document.ColumnName(c) + "\t" + (int)Document.TypeOf(c)));

        private void ShowValues()
        {
            for (var r = 0; r < Document.RowCount; r++)
            for (var c = 0; c < Document.ColumnCount; c++)
            {
                var cell = grid.Q($"cell-{r}-{c}");
                if (cell is Toggle box) box.SetValueWithoutNotify(Document.Cell(r, c) == "true");
                else ((TextField)cell).SetValueWithoutNotify(Document.Cell(r, c));
            }
        }

        private void Build()
        {
            grid.Clear();
            var header = Line("table-header");
            header.Add(Corner("#", "table-number"));
            for (var c = 0; c < Document.ColumnCount; c++)
            {
                var column = c;
                var title = new Button(() => Select(-1, column))
                    { name = "column-" + c, text = $"{Document.ColumnName(c)}  ·  {Types[(int)Document.TypeOf(c)]}" };
                title.AddToClassList("table-cell");
                title.AddToClassList("table-title");
                header.Add(title);
            }

            grid.Add(header);
            for (var r = 0; r < Document.RowCount; r++)
            {
                var row = r;
                var line = Line("table-row");
                line.name = "row-" + r;
                var number = new Button(() => Select(row, -1)) { name = "pick-" + r, text = (r + 1).ToString(CultureInfo.InvariantCulture) };
                number.AddToClassList("table-number");
                line.Add(number);
                for (var c = 0; c < Document.ColumnCount; c++) line.Add(Cell(r, c));
                grid.Add(line);
            }
        }

        private VisualElement Cell(int row, int column)
        {
            VisualElement cell;
            if (Document.TypeOf(column) == ColumnType.Bool)
            {
                var box = new Toggle { value = Document.Cell(row, column) == "true" };
                box.RegisterValueChangedCallback(e => Attempt(() => Document.SetCell(row, column, e.newValue ? "true" : "false")));
                cell = box;
            }
            else
            {
                var text = new TextField { value = Document.Cell(row, column), isDelayed = true };
                text.RegisterValueChangedCallback(e => Attempt(() => Document.SetCell(row, column, e.newValue)));
                cell = text;
            }

            cell.name = $"cell-{row}-{column}";
            cell.AddToClassList("table-cell");
            cell.RegisterCallback<FocusInEvent>(_ => Select(row, column));
            return cell;
        }

        private void ShowSelection()
        {
            if (grid == null || Document == null) return;
            foreach (var item in new[] { copyRow, deleteRow, rowUp, rowDown }) item.SetEnabled(Row >= 0);
            var other = Column > 0;
            columnName.SetEnabled(other);
            columnType.SetEnabled(other);
            deleteColumn.SetEnabled(other);
            columnName.SetValueWithoutNotify(Column >= 0 ? Document.ColumnName(Column) : string.Empty);
            columnType.SetValueWithoutNotify(Column >= 0 ? Types[(int)Document.TypeOf(Column)] : Types[0]);
            summary.text = $"{Document.RowCount} rows · {Document.ColumnCount} columns";
            for (var r = 0; r < Document.RowCount; r++) grid.Q("row-" + r)?.EnableInClassList("chosen", r == Row);
        }

        private Button Press(string name, string text, Action run) =>
            new Button(() => Attempt(() =>
            {
                if (Document == null) return;
                run();
                ShowDocument();
            })) { name = name, text = text };

        private static VisualElement Bar()
        {
            var bar = new VisualElement();
            bar.AddToClassList("toolbar");
            return bar;
        }

        private static VisualElement Line(string style)
        {
            var line = new VisualElement();
            line.AddToClassList("table-line");
            line.AddToClassList(style);
            return line;
        }

        private static Label Corner(string text, string style)
        {
            var label = new Label(text);
            label.AddToClassList(style);
            return label;
        }

#if UNITY_EDITOR
        [Shortcut("Flint Table Editor/Save", typeof(TableEditorWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments a) => ((TableEditorWindow)a.context).Save();
        [Shortcut("Flint Table Editor/Undo", typeof(TableEditorWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments a) => ((TableEditorWindow)a.context).Undo();
        [Shortcut("Flint Table Editor/Redo", typeof(TableEditorWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShortcut(ShortcutArguments a) => ((TableEditorWindow)a.context).Redo();
#endif
    }
}

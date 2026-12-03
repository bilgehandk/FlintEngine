using System;
using System.IO;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    public sealed class TableDocumentTests
    {
        private const string Json = "{\"format\": \"flint.table\", \"version\": 1, \"columns\": [" +
            "{\"name\": \"id\", \"type\": \"text\"}, {\"name\": \"life\", \"type\": \"int\"}, " +
            "{\"name\": \"speed\", \"type\": \"number\"}, {\"name\": \"flies\", \"type\": \"bool\"}], " +
            "\"rows\": [[\"slime\", 5, 1.5, false], [\"bat \\\"b\\\"\", -2, 3, true]]}";

        private static DataTable Compiled(TableDocument document) => TableJson.Parse(document.ToJson());

        [Test]
        public void Parse_ShowsCellsAsText_AndWritesThemBack()
        {
            var document = TableDocument.Parse(Json);
            Assert.AreEqual(4, document.ColumnCount);
            Assert.AreEqual(2, document.RowCount);
            Assert.AreEqual("speed", document.ColumnName(2));
            Assert.AreEqual(ColumnType.Number, document.TypeOf(2));
            Assert.AreEqual("1.5", document.Cell(0, 2));
            Assert.AreEqual("true", document.Cell(1, 3));
            Assert.AreEqual("bat \"b\"", document.Cell(1, 0));
            Assert.IsFalse(document.IsDirty);
            var again = TableDocument.Parse(document.ToJson());
            Assert.AreEqual(document.ToJson(), again.ToJson());
            Assert.AreEqual(-2, Compiled(document).GetInt(1, 1));
        }

        [Test]
        public void Empty_HasOnlyTheIdColumn_AndGrows()
        {
            var document = TableDocument.Empty();
            Assert.AreEqual(1, document.ColumnCount);
            Assert.AreEqual("id", document.ColumnName(0));
            Assert.AreEqual(0, document.AddRow());
            Assert.AreEqual(1, document.AddRow());
            Assert.AreEqual("row", document.Cell(0, 0));
            Assert.AreEqual("row-2", document.Cell(1, 0));
            Assert.AreEqual(1, document.AddColumn("price", ColumnType.Int));
            Assert.AreEqual(2, document.AddColumn("rare", ColumnType.Bool));
            Assert.AreEqual(3, document.AddColumn("weight", ColumnType.Number));
            Assert.AreEqual(4, document.AddColumn("title", ColumnType.Text));
            Assert.AreEqual("0", document.Cell(0, 1));
            Assert.AreEqual("false", document.Cell(0, 2));
            Assert.AreEqual("0", document.Cell(0, 3));
            Assert.AreEqual(string.Empty, document.Cell(0, 4));
            Assert.AreEqual(2, Compiled(document).RowCount);
        }

        [Test]
        public void SetCell_KeepsTheCanonicalSpelling_AndRefusesWrongValues()
        {
            var document = TableDocument.Parse(Json);
            document.SetCell(0, 1, " 007 ");
            Assert.AreEqual("7", document.Cell(0, 1));
            document.SetCell(0, 2, "2.50");
            Assert.AreEqual("2.5", document.Cell(0, 2));
            document.SetCell(0, 3, "1");
            Assert.AreEqual("true", document.Cell(0, 3));
            document.SetCell(0, 3, "FALSE");
            Assert.AreEqual("false", document.Cell(0, 3));
            var before = document.ToJson();
            Assert.Throws<FlintAssetException>(() => document.SetCell(0, 1, "1.5"));
            Assert.Throws<FlintAssetException>(() => document.SetCell(0, 2, "NaN"));
            Assert.Throws<FlintAssetException>(() => document.SetCell(0, 2, "fast"));
            Assert.Throws<FlintAssetException>(() => document.SetCell(0, 3, "yes"));
            Assert.Throws<FlintAssetException>(() => document.SetCell(1, 0, "slime"), "ids are unique");
            Assert.Throws<FlintAssetException>(() => document.SetCell(0, 0, ""));
            Assert.Throws<FlintAssetException>(() => document.SetCell(9, 0, "x"));
            Assert.Throws<FlintAssetException>(() => document.SetCell(0, 9, "x"));
            Assert.AreEqual(before, document.ToJson());
        }

        [Test]
        public void Columns_CanBeRenamedRetypedAndRemoved_ButNotTheId()
        {
            var document = TableDocument.Parse(Json);
            document.RenameColumn(1, "hp");
            Assert.AreEqual("hp", document.ColumnName(1));
            document.SetColumnType(1, ColumnType.Number);
            Assert.AreEqual("5", document.Cell(0, 1));
            document.SetColumnType(1, ColumnType.Text);
            Assert.AreEqual(ColumnType.Text, document.TypeOf(1));
            Assert.Throws<FlintAssetException>(() => document.SetColumnType(2, ColumnType.Int), "1.5 is not whole");
            Assert.Throws<FlintAssetException>(() => document.RenameColumn(1, "speed"));
            Assert.Throws<FlintAssetException>(() => document.RenameColumn(1, ""));
            Assert.Throws<FlintAssetException>(() => document.AddColumn("speed", ColumnType.Int));
            Assert.Throws<FlintAssetException>(() => document.RenameColumn(0, "key"));
            Assert.Throws<FlintAssetException>(() => document.SetColumnType(0, ColumnType.Int));
            Assert.Throws<FlintAssetException>(() => document.RemoveColumn(0));
            document.RemoveColumn(1);
            Assert.AreEqual(3, document.ColumnCount);
            Assert.AreEqual("1.5", document.Cell(0, 1));
        }

        [Test]
        public void Rows_CanBeCopiedMovedAndRemoved_WithUndo()
        {
            var document = TableDocument.Parse(Json);
            var changes = 0;
            document.Changed += () => changes++;
            Assert.AreEqual(1, document.DuplicateRow(0));
            Assert.AreEqual("slime-2", document.Cell(1, 0));
            Assert.AreEqual("5", document.Cell(1, 1));
            Assert.AreEqual(0, document.MoveRow(1, -1));
            Assert.AreEqual("slime-2", document.Cell(0, 0));
            Assert.AreEqual(0, document.MoveRow(0, -1), "the first stays first");
            document.RemoveRow(0);
            Assert.AreEqual(2, document.RowCount);
            Assert.AreEqual(3, changes);
            Assert.IsTrue(document.CanUndo);
            document.Undo();
            Assert.AreEqual(3, document.RowCount);
            Assert.IsTrue(document.CanRedo);
            document.Redo();
            Assert.AreEqual(2, document.RowCount);
            Assert.Throws<FlintAssetException>(() => document.RemoveRow(2));
        }

        [Test]
        public void Files_AreSavedOpenedAndRestored()
        {
            var path = Path.GetFullPath(Path.Combine("Temp", Guid.NewGuid().ToString("N") + ".table.json"));
            try
            {
                var document = TableDocument.Parse(Json);
                document.AddRow();
                document.Save(path);
                Assert.IsFalse(document.IsDirty);
                Assert.AreEqual(3, TableDocument.Open(path).RowCount);
                var restored = TableDocument.Restore(Json, File.ReadAllText(path));
                Assert.IsTrue(restored.IsDirty);
                Assert.AreEqual(2, restored.RowCount);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}

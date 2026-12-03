using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class DataTableTests
    {
        private const string Json = @"{ ""format"": ""flint.table"", ""version"": 1,
            ""columns"": [ { ""name"": ""id"", ""type"": ""text"" }, { ""name"": ""life"", ""type"": ""int"" },
                         { ""name"": ""speed"", ""type"": ""number"" }, { ""name"": ""flies"", ""type"": ""bool"" },
                         { ""name"": ""name"", ""type"": ""text"" } ],
            ""rows"": [ [ ""slime"", 5, 1.5, false, ""@slime"" ], [ ""bat"", 3, 4, true, ""@bat"" ] ] }";

        private static DataTable Table() => DataTable.Load(TableJson.Compile(Json));

        [Test]
        public void RowsAreFoundByTheirId_AndReadByColumn()
        {
            var table = Table();
            Assert.AreEqual(5, table.ColumnCount);
            Assert.AreEqual(2, table.RowCount);
            Assert.AreEqual("speed", table.ColumnName(2));
            Assert.AreEqual(ColumnType.Number, table.ColumnType(2));
            var bat = table.Row("bat");
            Assert.AreEqual(1, bat);
            Assert.AreEqual("bat", table.Id(bat));
            Assert.AreEqual(3, table.GetInt(bat, table.Column("life")));
            Assert.AreEqual(4f, table.GetNumber(bat, table.Column("speed")));
            Assert.AreEqual(1.5f, table.GetNumber(0, 2));
            Assert.AreEqual(5f, table.GetNumber(0, 1), "a whole number is a number too");
            Assert.IsTrue(table.GetBool(bat, 3));
            Assert.IsFalse(table.GetBool(0, 3));
            Assert.AreEqual("@bat", table.GetText(bat, 4));
            Assert.IsFalse(table.TryRow("ghost", out _));
        }

        [Test]
        public void WrongNamesAndKinds_AreRefused()
        {
            var table = Table();
            Assert.Throws<ArgumentException>(() => table.Row("ghost"));
            Assert.Throws<ArgumentException>(() => table.Column("weight"));
            Assert.Throws<InvalidOperationException>(() => table.GetInt(0, 2));
            Assert.Throws<InvalidOperationException>(() => table.GetBool(0, 1));
            Assert.Throws<InvalidOperationException>(() => table.GetText(0, 1));
            Assert.Throws<InvalidOperationException>(() => table.GetNumber(0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => table.GetInt(2, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => table.GetInt(0, 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => table.Id(-1));
        }

        [Test]
        public void Reading_AllocatesNothing()
        {
            var table = Table();
            var sum = 0f;
            AllocAssert.Zero(() =>
            {
                var row = table.Row("bat");
                sum += table.GetInt(row, 1) + table.GetNumber(row, 2) + table.GetText(row, 4).Length;
                if (table.GetBool(row, 3)) sum++;
            });
            Assert.Greater(sum, 0);
        }

        [Test]
        public void TheBinaryForm_KeepsEverything_AndRefusesDamage()
        {
            var bytes = TableJson.Compile(Json);
            CollectionAssert.AreEqual(bytes, DataTable.Load(bytes).ToBytes());
            var random = new FlintRandom(6);
            for (var n = 0; n < 3000; n++)
            {
                var file = (byte[])bytes.Clone();
                for (var k = 0; k <= n % 3; k++)
                    file[random.NextInt(ContentFormat.HeaderSize, file.Length)] = (byte)random.NextInt(0, 256);
                ContentFormat.Seal(file);
                try
                {
                    DataTable.Load(file);
                }
                catch (FlintAssetException)
                {
                }
            }

            Assert.Throws<ArgumentNullException>(() => DataTable.Load(null));
        }

        [TestCase(@"""columns"": [], ""rows"": []", "id")]
        [TestCase(@"""columns"": [ { ""name"": ""id"", ""type"": ""int"" } ], ""rows"": []", "id")]
        [TestCase(@"""columns"": [ { ""name"": ""id"", ""type"": ""text"" }, { ""name"": ""id"", ""type"": ""int"" } ], ""rows"": []", "twice")]
        [TestCase(@"""columns"": [ { ""name"": ""id"", ""type"": ""date"" } ], ""rows"": []", "date")]
        [TestCase(@"""columns"": [ { ""name"": ""id"", ""type"": ""text"" } ], ""rows"": [ [] ]", "values")]
        [TestCase(@"""columns"": [ { ""name"": ""id"", ""type"": ""text"" } ], ""rows"": [ [ ""a"" ], [ ""a"" ] ]", "twice")]
        [TestCase(@"""columns"": [ { ""name"": ""id"", ""type"": ""text"" }, { ""name"": ""n"", ""type"": ""int"" } ], ""rows"": [ [ ""a"", 1.5 ] ]", "whole")]
        [TestCase(@"""columns"": [ { ""name"": ""id"", ""type"": ""text"" }, { ""name"": ""n"", ""type"": ""number"" } ], ""rows"": [ [ ""a"", ""x"" ] ]", "number")]
        [TestCase(@"""columns"": [ { ""name"": ""id"", ""type"": ""text"" }, { ""name"": ""n"", ""type"": ""bool"" } ], ""rows"": [ [ ""a"", 1 ] ]", "true")]
        [TestCase(@"""columns"": [ { ""name"": ""id"", ""type"": ""text"" } ], ""rows"": [ [ 4 ] ]", "string")]
        public void Compile_Errors_NameTheProblem(string body, string mentions)
        {
            var error = Assert.Throws<FlintAssetException>(() =>
                TableJson.Compile(@"{ ""format"": ""flint.table"", ""version"": 1, " + body + " }"));
            StringAssert.Contains(mentions, error.Message);
        }
    }
}

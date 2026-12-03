using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class TilemapDocumentTests
    {
        private const string Sample = "{\n  \"format\": \"flint.tilemap\",\n  \"version\": 1,\n  \"tileSize\": 1,\n  \"origin\": [-1.5, 0.5],\n  \"layer\": -100,\n"
            + "  \"tiles\": [\n    {\"sprite\": \"wall\", \"solid\": true},\n    {\"sprite\": \"grass\", \"solid\": false}\n  ],\n"
            + "  \"rows\": [\n    \"0.1\",\n    \"000\"\n  ]\n}\n";

        private static string Picture(TilemapDocument document)
        {
            var asset = TileMapAsset.Load(document.Compile());
            var rows = Enumerable.Range(0, asset.Size.y).Reverse().Select(y => new string(Enumerable.Range(0, asset.Size.x)
                .Select(x => asset.KindAt(new int2(x, y)) < 0 ? '.' : (char)('0' + asset.KindAt(new int2(x, y)))).ToArray()));
            return string.Join("/", rows);
        }

        private static int2[] Cells(params (int x, int y)[] cells) => cells.Select(c => new int2(c.x, c.y)).ToArray();

        [Test]
        public void AnAutoKind_StaysAutomatic_WhenEdited()
        {
            var document = TilemapDocument.Parse(
                "{ \"format\": \"flint.tilemap\", \"version\": 1, \"tiles\": [ { \"sprite\": \"w\", \"auto\": true } ], \"rows\": [ \"0\" ] }");
            document.SetSolid(0, true);
            Assert.IsTrue(document.Kinds[0].Auto);
            StringAssert.Contains("\"solid\": true, \"auto\": true}", document.ToJson());
            Assert.IsTrue(TilemapDocument.Parse(document.ToJson()).Kinds[0].Auto);
        }

        [Test]
        public void Parse_AndToJson_KeepTheText()
        {
            var document = TilemapDocument.Parse(Sample);
            Assert.AreEqual(Sample, document.ToJson());
            Assert.IsFalse(document.IsDirty);
            Assert.IsFalse(document.IsEmpty);
            Assert.AreEqual(1, document.TileSize);
            Assert.AreEqual(2, document.Kinds.Count);
            Assert.Throws<FlintAssetException>(() => TilemapDocument.Parse("{}"));
        }

        [Test]
        public void Empty_Map_CentersTilesOnWholeCoordinates()
        {
            var document = TilemapDocument.Empty();
            Assert.IsTrue(document.IsEmpty);
            Assert.AreEqual(document.ToJson(), TilemapDocument.Parse(document.ToJson()).ToJson());
            var cell = document.CellAt(new float2(0.4f, -0.4f));
            Assert.AreEqual(new float2(-0.5f, -0.5f), document.CellMin(cell));
            Assert.AreEqual(-1, document.KindAt(cell));
        }

        [Test]
        public void Cells_MeanTheSameAfterReloading()
        {
            var document = TilemapDocument.Empty();
            document.Paint(Cells((3, -2)), document.AddKind("wall", true));
            var again = TilemapDocument.Parse(document.ToJson());
            Assert.AreEqual(document.CellAt(new float2(3, -2)), again.CellAt(new float2(3, -2)));
            Assert.AreEqual(0, again.KindAt(new int2(3, -2)));
        }

        [Test]
        public void Cells_AreStableWhileTheMapGrowsAndShrinks()
        {
            var document = TilemapDocument.Parse(Sample);
            var corner = document.CellAt(new float2(-1, 1));
            Assert.AreEqual(0, document.KindAt(corner));
            document.Paint(Cells((corner.x - 2, corner.y - 1)), 1);
            Assert.AreEqual("..0.1/..000/1....", Picture(document));
            Assert.AreEqual(0, document.KindAt(corner), "the same cell after the map grew to the left and down");
            StringAssert.Contains("\"origin\": [-3.5, -0.5]", document.ToJson());
            document.Paint(Cells((corner.x - 2, corner.y - 1)), -1);
            Assert.AreEqual(Sample, document.ToJson(), "erasing trims the empty border again");
        }

        [Test]
        public void Paint_PlacesAndErases_AsOneUndoStepEach()
        {
            var document = TilemapDocument.Empty();
            var wall = document.AddKind("wall", true);
            document.Paint(Cells((0, 0), (1, 0), (1, 1)), wall);
            Assert.AreEqual(".0/00", Picture(document));
            document.Paint(Cells((0, 0), (7, 7)), -1);
            Assert.AreEqual("0/0", Picture(document));
            document.Undo();
            Assert.AreEqual(".0/00", Picture(document));
            document.Undo();
            Assert.AreEqual("", Picture(document));
            document.Undo();
            Assert.IsTrue(document.IsEmpty);
            Assert.IsFalse(document.CanUndo);
            document.Redo();
            document.Redo();
            Assert.AreEqual(".0/00", Picture(document));
        }

        [Test]
        public void Paint_WithoutDifference_RecordsNothing_AndAnUnknownKindThrows()
        {
            var document = TilemapDocument.Parse(Sample);
            var changes = 0;
            document.Changed += () => changes++;
            document.Paint(Cells((100, 100)), -1);
            document.Paint(Cells(), 0);
            Assert.AreEqual(0, changes);
            Assert.IsFalse(document.CanUndo);
            Assert.Throws<ArgumentOutOfRangeException>(() => document.Paint(Cells((0, 0)), 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => document.Paint(Cells((0, 0)), -2));
            Assert.Throws<ArgumentOutOfRangeException>(() => document.SetSolid(5, true));
        }

        [Test]
        public void Paint_TooFarAway_IsRefused()
        {
            var document = TilemapDocument.Parse(Sample);
            Assert.Throws<FlintAssetException>(() => document.Paint(Cells((100000, 0)), 0));
            Assert.AreEqual(Sample, document.ToJson());
        }

        [Test]
        public void Gesture_MakesAStrokeOneStep()
        {
            var document = TilemapDocument.Empty();
            document.AddKind("wall", true);
            using (document.Gesture("Stroke"))
            {
                document.Paint(Cells((0, 0)), 0);
                document.Paint(Cells((1, 0)), 0);
            }

            Assert.AreEqual("Stroke", document.UndoName);
            document.Undo();
            Assert.AreEqual("", Picture(document));
        }

        [Test]
        public void Rectangle_AndFlood_Fill()
        {
            var document = TilemapDocument.Empty();
            var wall = document.AddKind("wall", true);
            var floor = document.AddKind("floor", false);
            document.Rectangle(new int2(3, 3), new int2(0, 0), wall);
            Assert.AreEqual("0000/0000/0000/0000", Picture(document));
            document.Rectangle(new int2(1, 1), new int2(2, 2), -1);
            Assert.AreEqual("0000/0..0/0..0/0000", Picture(document));
            document.Flood(new int2(1, 1), floor);
            Assert.AreEqual("0000/0110/0110/0000", Picture(document), "the hole only");
            document.Flood(new int2(0, 0), floor);
            Assert.AreEqual("1111/1111/1111/1111", Picture(document), "the ring, which now touches nothing else of its kind");
            document.Flood(new int2(0, 0), floor);
            document.Flood(new int2(9, 9), wall);
            Assert.AreEqual(1, Picture(document).Count(c => c == '0'), "outside the map only that cell");
            document.Flood(new int2(0, 0), -1);
            Assert.AreEqual("0", Picture(document), "erasing a region");
        }

        [Test]
        public void Line_ConnectsCellsWithoutGaps()
        {
            CollectionAssert.AreEqual(Cells((0, 0), (1, 1), (2, 1), (3, 2)), TilemapDocument.Line(new int2(0, 0), new int2(3, 2)).ToArray());
            CollectionAssert.AreEqual(Cells((2, 2)), TilemapDocument.Line(2, 2).ToArray());
            CollectionAssert.AreEqual(Cells((0, 0), (0, -1), (0, -2)), TilemapDocument.Line(0, new int2(0, -2)).ToArray());
        }

        [Test]
        public void Kinds_AreAddedOnce_AndCanChangeSolidity()
        {
            var document = TilemapDocument.Empty();
            Assert.AreEqual(0, document.AddKind("wall", true));
            Assert.AreEqual(1, document.AddKind("grass", false));
            Assert.AreEqual(0, document.AddKind("wall", false), "already there; unchanged");
            Assert.IsTrue(document.Kinds[0].Solid);
            document.SetSolid(0, false);
            Assert.IsFalse(document.Kinds[0].Solid);
            document.Undo();
            Assert.IsTrue(document.Kinds[0].Solid);
            Assert.Throws<ArgumentException>(() => document.AddKind("", true));
            for (var i = 2; i < TileMapAsset.MaxKinds; i++) document.AddKind("s" + i, false);
            Assert.Throws<FlintAssetException>(() => document.AddKind("one-too-many", false));
        }

        [Test]
        public void Dirty_ComparesWithTheSavedText_AndRestoreBringsWorkBack()
        {
            var document = TilemapDocument.Parse(Sample);
            document.Paint(Cells((50, 1)), 0);
            Assert.IsTrue(document.IsDirty);
            var restored = TilemapDocument.Restore(document.ToJson(), Sample);
            Assert.IsTrue(restored.IsDirty);
            document.MarkSaved();
            Assert.IsFalse(document.IsDirty);
        }

        [Test]
        public void Session_Problems_IncludeTilesWithoutTheirSprite()
        {
            var session = new StudioSession(SceneDocument.Empty(ComponentSchema.CreateStandard()));
            session.Tiles.AddKind("gone", true);
            session.Tiles.AddKind("here", true);
            var problem = session.Problems(name => name == "here").Single();
            Assert.AreEqual(-1, problem.EntityId);
            StringAssert.Contains("gone", problem.Message);
        }

        // Session: one history over scene and tiles, in the order things happened.
        [Test]
        public void Session_UndoesSceneAndTileChangesInTheirOrder_AndSavesBoth()
        {
            var folder = Path.Combine("Temp", "FlintTiles-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var scenePath = Path.Combine(folder, "level.scene.json");
            File.WriteAllText(scenePath, SceneDocument.Empty(ComponentSchema.CreateStandard()).ToJson());
            try
            {
                var session = StudioSession.Open(scenePath, ComponentSchema.CreateStandard());
                Assert.IsTrue(session.Tiles.IsEmpty);
                var tilePath = Path.Combine(folder, "level.tilemap.json");
                Assert.AreEqual(tilePath, session.TilesPath);
                session.Save();
                Assert.IsFalse(File.Exists(tilePath), "no tiles, no file");

                var changes = 0;
                session.Changed += () => changes++;
                session.AddEntity(0, 0);
                session.Tiles.AddKind("wall", true);
                using (session.Tiles.Gesture("Stroke")) session.Tiles.Paint(Cells((0, 0)), 0);
                session.Document.Change("Add", e => e.Add("x"));
                Assert.Greater(changes, 3);
                Assert.IsTrue(session.IsDirty);
                Assert.AreEqual("Add", session.UndoName);

                session.Undo();
                Assert.AreEqual(1, session.Document.Entities.Count);
                Assert.AreEqual("Stroke", session.UndoName);
                session.Undo();
                Assert.AreEqual(-1, session.Tiles.KindAt(0));
                session.Undo();
                Assert.IsEmpty(session.Tiles.Kinds);
                session.Undo();
                Assert.IsEmpty(session.Document.Entities);
                Assert.IsFalse(session.CanUndo);
                Assert.IsNull(session.UndoName);
                session.Undo();
                session.Redo();
                Assert.AreEqual(1, session.Document.Entities.Count);
                session.Redo();
                Assert.AreEqual(1, session.Tiles.Kinds.Count);
                session.Tiles.Paint(Cells((2, 2)), 0);
                Assert.IsFalse(session.CanRedo, "a new change ends the undone future");

                session.Save();
                Assert.IsFalse(session.IsDirty);
                Assert.AreEqual(session.Tiles.ToJson(), File.ReadAllText(tilePath));
                var again = StudioSession.Open(scenePath, ComponentSchema.CreateStandard());
                Assert.AreEqual(0, again.Tiles.KindAt(new int2(2, 2)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}

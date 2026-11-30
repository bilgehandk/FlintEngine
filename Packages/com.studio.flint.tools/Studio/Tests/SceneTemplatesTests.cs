using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class SceneTemplatesTests
    {
        private static readonly string[] Ids = { "empty", "hyper-casual", "platformer", "cards", "rpg", "action" };

        [Test]
        public void All_CoverTheGenres_WithADescription()
        {
            CollectionAssert.AreEqual(Ids, SceneTemplates.All.Select(t => t.Id).ToArray());
            Assert.IsTrue(SceneTemplates.All.All(t => t.Title.Length > 0 && t.Description.Length > 20));
        }

        [TestCaseSource(nameof(Ids))]
        public void Build_GivesACleanScene_ThatUsesOnlyStarterSprites(string id)
        {
            var schema = ComponentSchema.CreateStandard();
            var document = SceneDocument.Parse(SceneTemplates.Build(id, schema), schema);
            var problems = document.Validate(name => SceneTemplates.StarterSprites.Contains(name));
            Assert.IsEmpty(problems.Select(p => p.Message).ToArray());
            if (id == "empty") Assert.IsEmpty(document.Entities);
            else Assert.AreEqual(1, document.Entities.Count(e => e.Name == "player"), "play mode steers the entity called player");
            Assert.AreEqual(SceneTemplates.Build(id, schema), document.ToJson());
        }

        [TestCase("hyper-casual", true)]
        [TestCase("platformer", true)]
        [TestCase("rpg", true)]
        [TestCase("empty", false)]
        [TestCase("cards", false)]
        [TestCase("action", false)]
        public void BuildTiles_GivesWallsToTheTemplatesThatNeedThem(string id, bool hasTiles)
        {
            var text = SceneTemplates.BuildTiles(id);
            Assert.AreEqual(hasTiles, text != null);
            if (!hasTiles) return;
            var document = TilemapDocument.Parse(text);
            Assert.AreEqual(text, document.ToJson());
            Assert.IsTrue(document.Kinds.All(k => SceneTemplates.StarterSprites.Contains(k.Sprite)));
            Assert.IsTrue(document.Kinds.Any(k => k.Solid));
        }

        // Regression: tiles were centered one unit off, so the platformer's player stood inside the ground.
        [TestCase("hyper-casual", 4f, 0f)]
        [TestCase("platformer", 0f, -3f)]
        [TestCase("rpg", -8f, 0f)]
        public void Templates_PutTilesWhereEntitiesExpectThem(string id, float wallX, float wallY)
        {
            var tiles = TilemapDocument.Parse(SceneTemplates.BuildTiles(id));
            Assert.AreEqual(0, tiles.KindAt(tiles.CellAt(new float2(wallX, wallY))));
            Assert.AreEqual(new float2(wallX - 0.5f, wallY - 0.5f), tiles.CellMin(tiles.CellAt(new float2(wallX, wallY))), "centered on whole numbers");
            var schema = ComponentSchema.CreateStandard();
            var scene = SceneDocument.Parse(SceneTemplates.Build(id, schema), schema);
            foreach (var entity in scene.Entities)
            {
                var at = scene.Get(entity.Id, "flint.position", "Value").AsVector(2);
                Assert.AreEqual(-1, tiles.KindAt(tiles.CellAt(new float2(at[0], at[1]))), $"{entity.Name} at {at[0]}, {at[1]} is inside a tile");
            }
        }

        [Test]
        public void Build_UnknownTemplate_Throws()
        {
            Assert.Throws<ArgumentException>(() => SceneTemplates.Build("shooter", ComponentSchema.CreateStandard()));
        }

        [Test]
        public void Create_WritesTheFirstFreeFileName_AndNeverOverwrites()
        {
            var folder = Path.Combine("Temp", "FlintTemplates-" + Guid.NewGuid().ToString("N"));
            try
            {
                var schema = ComponentSchema.CreateStandard();
                var first = SceneTemplates.Create(folder, "rpg", schema);
                var second = SceneTemplates.Create(folder, "rpg", schema);
                Assert.AreEqual("rpg.scene.json", Path.GetFileName(first));
                Assert.AreEqual("rpg-2.scene.json", Path.GetFileName(second));
                Assert.AreEqual(SceneTemplates.Build("rpg", schema), File.ReadAllText(first));
                Assert.AreEqual(SceneTemplates.BuildTiles("rpg"), File.ReadAllText(Path.Combine(folder, "rpg-2.tilemap.json")));
                File.Delete(first);
                Assert.AreEqual("rpg-3.scene.json", Path.GetFileName(SceneTemplates.Create(folder, "rpg", schema)),
                    "a tilemap left behind keeps its name taken");
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}

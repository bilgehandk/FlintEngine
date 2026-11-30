using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;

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
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class SceneDocumentTests
    {
        public struct Follower
        {
            public Entity Target;
            public float Speed;
        }

        private const string Position = "flint.position";
        private const string Sprite = "flint.sprite";

        private static ComponentSchema Schema() => ComponentSchema.CreateStandard().Add<Follower>("test.follower");

        private const string Sample = "{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": [\n"
            + "    {\"name\": \"hero\", \"components\": {\"flint.position\": {\"Value\": [1, 2.50]}, \"flint.sprite\": {\"Sprite\": \"logo\"}}},\n"
            + "    {\"name\": \"dog\", \"components\": {\"test.follower\": {\"Target\": \"hero\"}}},\n"
            + "    {}\n  ]\n}\n";

        private static SceneDocument Load() => SceneDocument.Parse(Sample, Schema());

        private static int Id(SceneDocument document, string name) => document.Entities.Single(e => e.Name == name).Id;

        [Test]
        public void ToJson_OfAnUntouchedDocument_IsTheSameText()
        {
            Assert.AreEqual(Sample, Load().ToJson());
        }

        [Test]
        public void ToJson_KeepsTheSampleGamesSceneByteForByte()
        {
            var text = File.ReadAllText("Assets/Game/Source/arena.scene.json");
            Assert.AreEqual(text, SceneDocument.Parse(text, ComponentSchema.CreateStandard()).ToJson());
        }

        [Test]
        public void Empty_Document_CompilesAndIsClean()
        {
            var document = SceneDocument.Empty(Schema());
            Assert.IsEmpty(document.Entities);
            Assert.IsFalse(document.IsDirty);
            Assert.IsFalse(document.CanUndo);
            Assert.AreEqual(0, SceneAsset.Load(document.Compile()).EntityCount);
            Assert.AreEqual(document.ToJson(), SceneDocument.Parse(document.ToJson(), Schema()).ToJson());
        }

        [Test]
        public void Parse_InvalidScene_ThrowsTheCompilersError()
        {
            Assert.Throws<FlintAssetException>(() => SceneDocument.Parse("{ }", Schema()));
            Assert.Throws<FlintAssetException>(() => SceneDocument.Parse(Sample.Replace("logo\"", "logo\", \"Nope\": 1"), Schema()));
        }

        [Test]
        public void Values_OfAField_AreTheWrittenOneOrTheDefault()
        {
            var document = Load();
            var hero = Id(document, "hero");
            CollectionAssert.AreEqual(new[] { 1f, 2.5f }, document.Get(hero, Position, "Value").AsVector(2));
            CollectionAssert.AreEqual(new[] { 1f, 1f }, document.Get(hero, Sprite, "Scale").AsVector(2), "the schema default");
            Assert.AreEqual(uint.MaxValue, (uint)document.Get(hero, Sprite, "Color").AsNumber());
            Assert.IsTrue(document.Find(hero).Component(Sprite).Has("Sprite"));
            Assert.IsFalse(document.Find(hero).Component(Sprite).Has("Scale"));
            Assert.IsNull(document.Find(12345));
        }

        [Test]
        public void Change_AddsAnEntityWithComponents_ThatCompiles()
        {
            var document = SceneDocument.Empty(Schema());
            var id = 0;
            Assert.IsTrue(document.Change("Add coin", edit =>
            {
                id = edit.Add("coin");
                edit.AddComponent(id, Position);
                edit.Set(id, Position, "Value", SceneValue.Vector(3, 4));
            }));
            StringAssert.Contains("{\"name\": \"coin\", \"components\": {\"flint.position\": {\"Value\": [3, 4]}}}", document.ToJson());

            using var world = new World(1);
            var positions = world.Register<Position2D>(1);
            using var library = new SpriteLibrary();
            using var template = SceneAsset.Load(document.Compile()).Bind(world, Schema(), library);
            Assert.AreEqual(new float2(3, 4), positions.Get(template.Instantiate()[0]).Value);
        }

        [Test]
        public void Change_ThatWouldNotCompile_IsRejectedWholeAndLeavesNoTrace()
        {
            var document = Load();
            var hero = Id(document, "hero");
            var changes = 0;
            document.Changed += () => changes++;
            var error = Assert.Throws<FlintAssetException>(() => document.Change("Break", edit =>
            {
                edit.Rename(hero, "renamed");
                edit.Set(hero, Position, "Value", SceneValue.Text("here"));
            }));
            StringAssert.Contains("Value", error.Message);
            Assert.AreEqual(Sample, document.ToJson());
            Assert.IsFalse(document.CanUndo);
            Assert.AreEqual(0, changes);
        }

        [Test]
        public void Change_WithoutAnyDifference_RecordsNothing()
        {
            var document = Load();
            Assert.IsFalse(document.Change("Nothing", edit => edit.Rename(Id(document, "hero"), "hero")));
            Assert.IsFalse(document.CanUndo);
        }

        [Test]
        public void Edit_OfSomethingThatDoesNotExist_Throws()
        {
            var document = Load();
            var hero = Id(document, "hero");
            Assert.Throws<FlintAssetException>(() => document.Change("x", e => e.Remove(999)));
            Assert.Throws<FlintAssetException>(() => document.Change("x", e => e.Set(hero, "flint.velocity", "Value", SceneValue.Vector(1, 1))));
            Assert.Throws<FlintAssetException>(() => document.Change("x", e => e.AddComponent(hero, "nope")));
            Assert.Throws<FlintAssetException>(() => document.Change("x", e => e.AddComponent(hero, Position)), "twice");
            Assert.Throws<FlintAssetException>(() => document.Change("x", e => e.RemoveComponent(hero, "flint.velocity")));
            Assert.Throws<FlintAssetException>(() => document.Change("x", e => e.Set(hero, Position, "Nope", SceneValue.Number(1))));
        }

        [Test]
        public void UndoAndRedo_WalkThroughTheHistory_KeepingIds()
        {
            var document = Load();
            var hero = Id(document, "hero");
            document.Change("Rename hero", e => e.Rename(hero, "knight"));
            document.Change("Remove dog", e => e.Remove(Id(document, "dog")));
            Assert.AreEqual("Remove dog", document.UndoName);

            document.Undo();
            Assert.AreEqual(3, document.Entities.Count);
            Assert.AreEqual("Remove dog", document.RedoName);
            document.Undo();
            Assert.AreEqual(Sample, document.ToJson());
            Assert.AreEqual("hero", document.Find(hero).Name);
            Assert.IsFalse(document.CanUndo);
            document.Redo();
            Assert.AreEqual("knight", document.Find(hero).Name);

            document.Change("Other", e => e.Add("other"));
            Assert.IsFalse(document.CanRedo, "a new change replaces the undone future");
            document.Undo();
            document.Undo();
            document.Undo();
            Assert.AreEqual(Sample, document.ToJson(), "undoing past the start does nothing");
        }

        [Test]
        public void Gesture_TurnsManyChangesIntoOneUndoStep()
        {
            var document = Load();
            var hero = Id(document, "hero");
            using (document.Gesture("Drag hero"))
            {
                for (var x = 1; x <= 5; x++) document.Change("move", e => e.Set(hero, Position, "Value", SceneValue.Vector(x, 0)));
                Assert.Throws<System.InvalidOperationException>(() => document.Undo(), "not in the middle of a gesture");
            }

            Assert.AreEqual("Drag hero", document.UndoName);
            document.Undo();
            Assert.AreEqual(Sample, document.ToJson());
            Assert.IsFalse(document.CanUndo);

            using (document.Gesture("Nothing happened")) { }
            Assert.IsFalse(document.CanUndo);
        }

        [Test]
        public void IsDirty_ComparesWithWhatWasSaved()
        {
            var document = Load();
            Assert.IsFalse(document.IsDirty);
            document.Change("Add", e => e.Add("x"));
            Assert.IsTrue(document.IsDirty);
            document.MarkSaved();
            Assert.IsFalse(document.IsDirty);
            document.Undo();
            Assert.IsTrue(document.IsDirty);
            document.Redo();
            Assert.IsFalse(document.IsDirty);
        }

        [Test]
        public void Changed_IsRaisedOncePerChangeUndoAndRedo()
        {
            var document = Load();
            var changes = 0;
            document.Changed += () => changes++;
            document.Change("Add two", e => { e.Add("a"); e.Add("b"); });
            document.Undo();
            document.Redo();
            Assert.AreEqual(3, changes);
        }

        [Test]
        public void Rename_UpdatesTheReferencesToTheEntity()
        {
            var document = Load();
            document.Change("Rename", e => e.Rename(Id(document, "hero"), "knight"));
            Assert.AreEqual("knight", document.Get(Id(document, "dog"), "test.follower", "Target").AsText());
        }

        [TestCase("dog", "used")]
        [TestCase("", "referred")]
        public void Rename_ToATakenName_OrAwayFromAReferencedOne_IsRejected(string name, string because)
        {
            var document = Load();
            var error = Assert.Throws<FlintAssetException>(() => document.Change("x", e => e.Rename(Id(document, "hero"), name)));
            StringAssert.Contains(because, error.Message);
        }

        [Test]
        public void Remove_ClearsTheReferencesToTheEntity()
        {
            var document = Load();
            document.Change("Remove", e => e.Remove(Id(document, "hero")));
            Assert.IsTrue(document.Get(Id(document, "dog"), "test.follower", "Target").IsNull);
        }

        [Test]
        public void Duplicate_CopiesTheEntityBehindItUnderAFreshName()
        {
            var document = Load();
            var hero = Id(document, "hero");
            var first = 0;
            var second = 0;
            document.Change("Duplicate", e => first = e.Duplicate(hero));
            document.Change("Duplicate", e => second = e.Duplicate(first));
            CollectionAssert.AreEqual(new[] { "hero", "hero 2", "hero 3", "dog", "" }, document.Entities.Select(e => e.Name).ToArray());
            CollectionAssert.AreEqual(new[] { 1f, 2.5f }, document.Get(second, Position, "Value").AsVector(2));
            Assert.AreEqual(5, document.Entities.Select(e => e.Id).Distinct().Count());
            var unnamed = 0;
            document.Change("Duplicate unnamed", e => unnamed = e.Duplicate(document.Entities[4].Id));
            Assert.AreEqual("", document.Find(unnamed).Name);
        }

        [Test]
        public void AddAndReorder_PlaceEntitiesWhereAsked()
        {
            var document = Load();
            var id = 0;
            document.Change("Add", e => id = e.Add("first", 0));
            Assert.AreEqual(id, document.Entities[0].Id);
            document.Change("Reorder", e => e.Reorder(id, 2));
            Assert.AreEqual(id, document.Entities[2].Id);
            document.Change("Reorder", e => e.Reorder(id, 99));
            Assert.AreEqual(id, document.Entities.Last().Id);
            Assert.Throws<FlintAssetException>(() => document.Change("x", e => e.Add("first")));
        }

        [Test]
        public void ResetAndRemoveComponent_ReturnToDefaults()
        {
            var document = Load();
            var hero = Id(document, "hero");
            document.Change("Reset", e => e.Reset(hero, Position, "Value"));
            Assert.IsFalse(document.Find(hero).Component(Position).Has("Value"));
            CollectionAssert.AreEqual(new[] { 0f, 0f }, document.Get(hero, Position, "Value").AsVector(2));
            document.Change("Remove", e => e.RemoveComponent(hero, Position));
            Assert.IsNull(document.Find(hero).Component(Position));
        }

        [Test]
        public void Validate_PointsAtWhatWillLookOrBehaveWrong()
        {
            var document = Load();
            var hero = Id(document, "hero");
            var lonely = 0;
            document.Change("Problems", e =>
            {
                e.Set(hero, Sprite, "Sprite", SceneValue.Text("missing"));
                lonely = e.Add("lonely");
                e.AddComponent(lonely, Sprite);
                e.AddComponent(lonely, "flint.collider");
            });

            var problems = document.Validate(name => name == "logo");
            Assert.That(problems.Where(p => p.EntityId == hero).Select(p => p.Message), Has.Some.Contains("missing"));
            var about = problems.Where(p => p.EntityId == lonely).Select(p => p.Message).ToArray();
            Assert.That(about, Has.Some.Contains("position"), "a sprite without a position is not drawn");
            Assert.That(about, Has.Some.Contains("no sprite"));
            Assert.That(about, Has.Some.Contains("collider"), "a collider without a size");
            Assert.IsEmpty(Load().Validate(name => true));
        }

        [Test]
        public void Values_ReadEveryWayJsonMayWriteAVector()
        {
            var text = Sample.Replace("[1, 2.50]", "{\"y\": 7}");
            var document = SceneDocument.Parse(text, Schema());
            CollectionAssert.AreEqual(new[] { 0f, 7f }, document.Get(Id(document, "hero"), Position, "Value").AsVector(2));
            var broadcast = SceneDocument.Parse(Sample.Replace("[1, 2.50]", "3"), Schema());
            CollectionAssert.AreEqual(new[] { 3f, 3f }, broadcast.Get(Id(broadcast, "hero"), Position, "Value").AsVector(2));
        }

        [Test]
        public void Text_WithQuotesAndControlCharacters_SurvivesTheRoundTrip()
        {
            var document = SceneDocument.Empty(Schema());
            var name = "a \"quoted\" \\ name\twith\nlines and ünïcode";
            document.Change("Add", e => e.Add(name));
            Assert.AreEqual(name, SceneDocument.Parse(document.ToJson(), Schema()).Entities[0].Name);
        }

        [Test]
        public void Components_DescribeWhatAnInspectorNeeds()
        {
            var document = SceneDocument.Empty(Schema());
            var collider = document.Components.Single(c => c.Key == "flint.collider");
            Assert.AreEqual("Collider", collider.Title);
            var byName = collider.Fields.ToDictionary(f => f.Name);
            Assert.AreEqual(FieldKind.Vector, byName["HalfSize"].Kind);
            Assert.AreEqual(2, byName["HalfSize"].Size);
            Assert.AreEqual(FieldKind.Enum, byName["Shape"].Kind);
            CollectionAssert.AreEqual(new[] { "Box", "Circle" }, byName["Shape"].Options);
            Assert.AreEqual("Box", byName["Shape"].Default.AsText());
            Assert.AreEqual(FieldKind.Integer, byName["Mask"].Kind);
            Assert.AreEqual(uint.MaxValue, (uint)byName["Mask"].Default.AsNumber());
            var sprite = document.Components.Single(c => c.Key == Sprite).Fields.ToDictionary(f => f.Name);
            Assert.AreEqual(FieldKind.Sprite, sprite["Sprite"].Kind);
            Assert.AreEqual(FieldKind.Color, sprite["Color"].Kind);
            Assert.AreEqual(FieldKind.Flags, sprite["Flags"].Kind);
            Assert.AreEqual(FieldKind.Number, sprite["Rotation"].Kind);
            Assert.AreEqual(FieldKind.Integer, sprite["Layer"].Kind);
            var follower = document.Components.Single(c => c.Key == "test.follower");
            Assert.AreEqual(FieldKind.Entity, follower.Fields.Single(f => f.Name == "Target").Kind);
            Assert.AreEqual(Schema().Count, document.Components.Count);
        }

        [TestCase("\"#FF8000\"", 0xFF0080FFu)]
        [TestCase("\"#FF800040\"", 0x400080FFu)]
        [TestCase("255", 255u)]
        [TestCase("\"nonsense\"", 0xFFFFFFFFu)]
        public void Colors_AreReadAsTheCompilerPacksThem(string written, uint expected)
        {
            var json = "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [ { \"components\": { \"flint.sprite\": { \"Color\": X } } } ] }";
            if (written.Contains("nonsense"))
            {
                Assert.AreEqual(expected, SceneValue.Text("nonsense").AsColor());
                return;
            }

            var document = SceneDocument.Parse(json.Replace("X", written), Schema());
            Assert.AreEqual(expected, document.Get(document.Entities[0].Id, Sprite, "Color").AsColor());
        }

        [Test]
        public void Restore_BringsBackUnsavedWork()
        {
            var edited = Load();
            edited.Change("Add", e => e.Add("new"));
            var restored = SceneDocument.Restore(edited.ToJson(), Sample, Schema());
            Assert.AreEqual(edited.ToJson(), restored.ToJson());
            Assert.IsTrue(restored.IsDirty);
            Assert.IsFalse(SceneDocument.Restore(Sample, Sample, Schema()).IsDirty);
        }

        public struct Blob
        {
            public bool On;
#pragma warning disable CS0169 // Components may not have padding bytes.
            private byte a, b, c;
#pragma warning restore CS0169
            public int2 Cell;
            public Inner Nested;
        }

        public struct Inner
        {
            public int Value;
        }

        [Test]
        public void Components_DescribeBooleansIntegerVectorsAndNestedData()
        {
            var document = SceneDocument.Empty(new ComponentSchema().Add<Blob>("test.blob"));
            var fields = document.Components[0].Fields.ToDictionary(f => f.Name);
            Assert.AreEqual(FieldKind.Boolean, fields["On"].Kind);
            Assert.IsFalse(fields["On"].Default.AsBool());
            Assert.AreEqual(FieldKind.IntegerVector, fields["Cell"].Kind);
            Assert.AreEqual(FieldKind.Other, fields["Nested"].Kind);
            var id = 0;
            document.Change("Add", e =>
            {
                id = e.Add("b");
                e.AddComponent(id, "test.blob");
                e.Set(id, "test.blob", "On", SceneValue.Bool(true));
            });
            Assert.IsTrue(document.Get(id, "test.blob", "On").AsBool());
        }
    }
}

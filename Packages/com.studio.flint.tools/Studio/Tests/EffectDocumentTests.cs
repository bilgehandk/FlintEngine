using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class EffectDocumentTests
    {
        private const string Text = "{\"format\": \"flint.effects\", \"version\": 1, \"effects\": [\n"
            + "  {\"name\": \"spark\", \"sprite\": \"dot\", \"burst\": 12, \"lifetime\": [0.2, 0.4], \"speed\": 3, \"angle\": [45, 135], \"gravity\": [0, -9]},\n"
            + "  {\"name\": \"plain\", \"sprite\": \"dot\"}\n"
            + "]}\n";

        private static Effect2D Effect(EffectDocument document, string name) => document.Find(name).Value.Effect;

        [Test]
        public void Parse_AndWrite_KeepOnlyWhatDiffersFromTheDefaults()
        {
            var document = EffectDocument.Parse(Text);
            Assert.AreEqual(Text, document.ToJson());
            CollectionAssert.AreEqual(new[] { "spark", "plain" }, document.Effects.Select(e => e.Name).ToArray());
            Assert.IsNull(document.Find("nothing"));
            Assert.IsFalse(document.IsDirty);
            Assert.AreEqual("{\"format\": \"flint.effects\", \"version\": 1, \"effects\": []}\n", EffectDocument.Empty().ToJson());
        }

        [Test]
        public void EverySetting_SurvivesWritingAndReading()
        {
            var document = EffectDocument.Empty();
            var name = document.Add("dot");
            var wanted = new Effect2D
            {
                Burst = 3, Rate = 7.5f, Lifetime = new float2(1, 2), Speed = new float2(-1, 4),
                Angle = math.radians(new float2(-30, 30)), Gravity = new float2(1, -2), Drag = 0.5f,
                Size = new float2(2, 0.5f), Spin = math.radians(new float2(-90, 90)), ColorStart = 0xFF2D8CFF,
                ColorEnd = 0x00112233, Layer = -4, Radius = 1.5f,
            };
            document.Change(name, _ => new NamedEffect(name, "dot", wanted));
            var read = EffectDocument.Parse(document.ToJson()).Find(name).Value.Effect;
            Assert.AreEqual(wanted.Burst, read.Burst);
            Assert.AreEqual(wanted.Rate, read.Rate);
            Assert.AreEqual(wanted.Lifetime, read.Lifetime);
            Assert.AreEqual(wanted.Speed, read.Speed);
            Assert.Less(math.cmax(math.abs(wanted.Angle - read.Angle)), 1e-4f);
            Assert.AreEqual(wanted.Gravity, read.Gravity);
            Assert.AreEqual(wanted.Drag, read.Drag);
            Assert.AreEqual(wanted.Size, read.Size);
            Assert.Less(math.cmax(math.abs(wanted.Spin - read.Spin)), 1e-4f);
            Assert.AreEqual(wanted.ColorStart, read.ColorStart);
            Assert.AreEqual(wanted.ColorEnd, read.ColorEnd);
            Assert.AreEqual(wanted.Layer, read.Layer);
            Assert.AreEqual(wanted.Radius, read.Radius);
            StringAssert.Contains("\"angle\": [-30, 30]", document.ToJson());
        }

        [Test]
        public void Add_NamesEffectsUniquely_AfterThePreset()
        {
            var document = EffectDocument.Empty();
            Assert.AreEqual("effect", document.Add("dot"));
            Assert.AreEqual("effect-2", document.Add("dot"));
            Assert.AreEqual("explosion", document.Add("dot", EffectPreset.Find("explosion")));
            Assert.AreEqual("explosion-2", document.Add("dot", EffectPreset.Find("explosion")));
        }

        [Test]
        public void Presets_AreAllUsable_AndDistinct()
        {
            var ids = EffectPreset.All.Select(p => p.Id).ToArray();
            CollectionAssert.AreEqual(new[] { "pickup", "explosion", "dust", "smoke", "confetti", "rain" }, ids);
            var texts = EffectPreset.All.Select(p =>
            {
                var document = EffectDocument.Empty();
                document.Add("dot", p);
                Assert.IsNotEmpty(p.Title);
                Assert.IsTrue(p.Effect.Burst > 0 || p.Effect.Rate > 0, p.Id);
                return document.ToJson().Replace(p.Id, "x");
            }).ToArray();
            CollectionAssert.AllItemsAreUnique(texts);
            Assert.IsNull(EffectPreset.Find("snow"));
        }

        [Test]
        public void Changes_TheCompilerWouldRefuse_LeaveNothingBehind()
        {
            var document = EffectDocument.Parse(Text);
            Assert.Throws<FlintAssetException>(() => document.Change("spark", e => new NamedEffect("plain", e.Sprite, e.Effect)));
            Assert.Throws<FlintAssetException>(() => document.Change("spark", e => new NamedEffect(e.Name, "", e.Effect)));
            Assert.Throws<FlintAssetException>(() => document.Change("spark", e =>
            {
                var effect = e.Effect;
                effect.Lifetime = 0;
                return new NamedEffect(e.Name, e.Sprite, effect);
            }));
            Assert.Throws<FlintAssetException>(() => document.Change("nothing", e => e));
            Assert.Throws<FlintAssetException>(() => document.Remove("nothing"));
            Assert.Throws<FlintAssetException>(() => document.Add(""));
            Assert.AreEqual(Text, document.ToJson());
            Assert.IsFalse(document.CanUndo);
        }

        [Test]
        public void Edits_CanBeUndone_Saved_AndRestored()
        {
            const string path = "Temp/FlintEffectDocument.fx.json";
            try
            {
                var document = EffectDocument.Parse(Text);
                var changes = 0;
                document.Changed += () => changes++;
                document.Remove("plain");
                Assert.IsTrue(document.IsDirty);
                document.Undo();
                Assert.AreEqual(Text, document.ToJson());
                document.Redo();
                Assert.IsTrue(document.CanUndo);
                Assert.IsFalse(document.CanRedo);
                Assert.AreEqual(3, changes);
                document.Save(path);
                Assert.IsFalse(document.IsDirty);
                Assert.AreEqual(document.ToJson(), EffectDocument.Open(path).ToJson());
                Assert.IsTrue(EffectDocument.Restore(Text, File.ReadAllText(path)).IsDirty);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void Problems_NameMissingSprites_AndNamesOfOtherFiles()
        {
            var document = EffectDocument.Parse(Text);
            Assert.IsEmpty(document.Problems(_ => true, new string[0]));
            var problems = document.Problems(_ => false, new[] { "plain" });
            Assert.AreEqual(3, problems.Count);
            Assert.IsTrue(problems.Any(p => p.Contains("another file")));
        }
    }
}

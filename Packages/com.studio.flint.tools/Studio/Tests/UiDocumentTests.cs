using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class UiDocumentTests
    {
        private static DeviceScreen Desktop => DeviceScreen.Find("desktop-1080p");
        private static DeviceScreen Phone => DeviceScreen.Find("iphone-16e");

        private static UiElement Element(UiDocument document, string name) => document.Elements[document.IndexOf(name)];

        [Test]
        public void Add_NamesElementsUniquely_WithASizeThatSuitsTheKind()
        {
            var document = UiDocument.Empty();
            Assert.AreEqual("button", document.Add(UiElementKind.Button));
            Assert.AreEqual("button-2", document.Add(UiElementKind.Button));
            Assert.AreEqual("label", document.Add(UiElementKind.Label));
            Assert.AreEqual("PLAY", Element(document, "button").Text);
            Assert.AreEqual("TEXT", Element(document, "label").Text);
            foreach (UiElementKind kind in System.Enum.GetValues(typeof(UiElementKind)))
                Assert.IsTrue(math.all(Element(document, document.Add(kind)).Size > 0));
        }

        [Test]
        public void Text_IsOneElementPerLine_WithOnlyWhatDiffersFromTheDefaults()
        {
            var document = UiDocument.Empty();
            document.Add(UiElementKind.Panel);
            document.Add(UiElementKind.Bar);
            document.Change("bar", e =>
            {
                e.Anchor = UiAnchor.TopLeft;
                e.Offset = new float2(2, -3);
                e.Value = 0.5f;
                e.Color = 0x80332211;
                return e;
            });
            const string expected = "{\n  \"format\": \"flint.ui\",\n  \"version\": 1,\n  \"elements\": [\n"
                + "    {\"name\": \"panel\", \"kind\": \"panel\", \"size\": [40, 40]},\n"
                + "    {\"name\": \"bar\", \"kind\": \"bar\", \"anchor\": \"topLeft\", \"size\": [40, 4], \"offset\": [2, -3], \"color\": \"#11223380\", \"value\": 0.5}\n"
                + "  ]\n}\n";
            Assert.AreEqual(expected, document.ToJson());
            Assert.AreEqual(expected, UiDocument.Parse(expected).ToJson());
            Assert.AreEqual("{\n  \"format\": \"flint.ui\",\n  \"version\": 1,\n  \"elements\": []\n}\n", UiDocument.Empty().ToJson());
        }

        [Test]
        public void Edits_CanBeUndoneAndRedone_AndMarkTheDocument()
        {
            var document = UiDocument.Empty();
            var changes = 0;
            document.Changed += () => changes++;
            Assert.IsFalse(document.IsDirty);
            Assert.IsFalse(document.CanUndo);
            document.Add(UiElementKind.Button);
            document.MoveBy("button", new float2(1, 2));
            Assert.AreEqual(2, changes);
            Assert.IsTrue(document.IsDirty);
            document.Undo();
            Assert.AreEqual(float2.zero, Element(document, "button").Offset);
            Assert.IsTrue(document.CanRedo);
            document.Redo();
            Assert.AreEqual(new float2(1, 2), Element(document, "button").Offset);
            document.Remove("button");
            Assert.IsEmpty(document.Elements);
            document.Undo();
            document.MarkSaved();
            Assert.IsFalse(document.IsDirty);
        }

        [Test]
        public void AGesture_IsOneUndoStep()
        {
            var document = UiDocument.Empty();
            document.Add(UiElementKind.Button);
            using (document.Gesture("Move"))
            {
                document.MoveBy("button", 1);
                document.MoveBy("button", 1);
            }

            Assert.AreEqual("Move", document.UndoName);
            document.Undo();
            Assert.AreEqual(float2.zero, Element(document, "button").Offset);
        }

        [Test]
        public void Changes_ThatCannotBeDrawn_AreRefusedAndLeaveNothingBehind()
        {
            var document = UiDocument.Empty();
            document.Add(UiElementKind.Button);
            document.Add(UiElementKind.Label);
            var before = document.ToJson();
            Assert.Throws<FlintAssetException>(() => document.Change("label", e => { e.Name = "button"; return e; }));
            Assert.Throws<FlintAssetException>(() => document.Change("label", e => { e.Size = 0; return e; }));
            Assert.Throws<FlintAssetException>(() => document.Change("missing", e => e));
            Assert.Throws<FlintAssetException>(() => document.Remove("missing"));
            Assert.AreEqual(before, document.ToJson());
        }

        [Test]
        public void RectOn_PlacesElementsAsTheGameDoes()
        {
            var document = UiDocument.Empty();
            document.Add(UiElementKind.Button);
            document.Change("button", e => { e.Anchor = UiAnchor.Top; return e; });
            var size = Element(document, "button").Size;
            var screen = UiDocument.ScreenRect(Phone, false, out var safe);
            Assert.AreEqual(100, screen.Max.y);
            Assert.AreEqual(100f * 1170 / 2532, screen.Max.x, 1e-4);
            var rect = document.RectOn("button", Phone, false);
            Assert.AreEqual(safe.Max.y, rect.Max.y, 1e-4, "under the notch");
            Assert.AreEqual(screen.Max.x / 2, (rect.Min.x + rect.Max.x) / 2, 1e-4);
            Assert.AreEqual(size.x, rect.Max.x - rect.Min.x, 1e-4);
        }

        [Test]
        public void SetRect_ResizesAndMoves_AndSetAnchorKeepsThePlace()
        {
            var document = UiDocument.Empty();
            document.Add(UiElementKind.Panel);
            var wanted = new Rect2D(new float2(10, 20), new float2(40, 50));
            document.SetRect("panel", wanted, Desktop, false);
            var rect = document.RectOn("panel", Desktop, false);
            Assert.Less(math.cmax(math.abs(rect.Min - wanted.Min)), 1e-3f);
            Assert.Less(math.cmax(math.abs(rect.Max - wanted.Max)), 1e-3f);
            foreach (UiAnchor anchor in System.Enum.GetValues(typeof(UiAnchor)))
            {
                document.SetAnchor("panel", anchor, Desktop, false);
                Assert.AreEqual(anchor, Element(document, "panel").Anchor);
                Assert.Less(math.cmax(math.abs(document.RectOn("panel", Desktop, false).Min - wanted.Min)), 1e-3f, anchor.ToString());
            }
        }

        [Test]
        public void HitTest_FindsTheElementDrawnLast()
        {
            var document = UiDocument.Empty();
            document.Add(UiElementKind.Panel);
            document.Add(UiElementKind.Button);
            var middle = new float2(100f * 16 / 9 / 2, 50);
            Assert.AreEqual("button", document.HitTest(middle, Desktop, false));
            Assert.AreEqual("panel", document.HitTest(middle + new float2(0, 15), Desktop, false));
            Assert.IsNull(document.HitTest(1, Desktop, false));
        }

        [Test]
        public void Problems_NameTheScreensOnWhichAnElementLeavesTheSafeArea()
        {
            var document = UiDocument.Empty();
            document.Add(UiElementKind.Button);
            Assert.IsEmpty(document.Problems());
            // Wider than an upright phone, narrower than any desktop.
            document.Change("button", e => { e.Size = new float2(80, 10); return e; });
            var problem = document.Problems().Single();
            StringAssert.StartsWith("button leaves the safe area on iPhone SE", problem);
            StringAssert.Contains("more", problem);
            document.Change("button", e => { e.Size = new float2(20, 10); e.Offset = new float2(0, 60); return e; });
            StringAssert.Contains("button", document.Problems().Single());
        }

        [Test]
        public void Save_WritesTheFile_ThatTheGameCanLoad()
        {
            const string path = "Temp/FlintUiDocument.ui.json";
            try
            {
                var document = UiDocument.Empty();
                document.Add(UiElementKind.Toggle);
                document.Save(path);
                Assert.IsFalse(document.IsDirty);
                Assert.AreEqual(1, UiLayout.Load(UiJson.Compile(File.ReadAllText(path))).Count);
                Assert.AreEqual(document.ToJson(), UiDocument.Open(path).ToJson());
                var restored = UiDocument.Restore(UiDocument.Empty().ToJson(), File.ReadAllText(path));
                Assert.IsTrue(restored.IsDirty, "unsaved work against what the file holds");
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}

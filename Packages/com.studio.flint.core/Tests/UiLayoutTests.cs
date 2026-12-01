using System;
using System.Linq;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class UiLayoutTests
    {
        // The view is 200 x 100 world units, so one UI unit (a hundredth of the height) is one world unit.
        private static readonly Rect2D View = new Rect2D(new float2(-100, -50), new float2(100, 50));
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;

        [SetUp]
        public void SetUp()
        {
            library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            library.Add("sheet", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = new float2(10, 1), Pivot = 0 });
            font = BitmapFont.Create(new FontAsset("sheet", new[] { "ABCDEFGHI0" }), library, "ui");
            ui = new Ui(font, library, "white", 128);
        }

        [TearDown]
        public void TearDown()
        {
            ui.Dispose();
            font.Dispose();
            library.Dispose();
        }

        private const string Json = @"{ ""format"": ""flint.ui"", ""version"": 1, ""elements"": [
  { ""name"": ""back"", ""kind"": ""panel"", ""anchor"": ""center"", ""size"": [80, 60], ""color"": ""#102030"" },
  { ""name"": ""title"", ""kind"": ""label"", ""anchor"": ""top"", ""size"": [60, 10], ""offset"": [0, -5], ""text"": ""ABC"", ""textHeight"": 6 },
  { ""name"": ""score"", ""kind"": ""number"", ""anchor"": ""topLeft"", ""size"": [20, 8], ""value"": 7 },
  { ""name"": ""play"", ""kind"": ""button"", ""anchor"": ""center"", ""size"": [20, 10], ""text"": ""A"" },
  { ""name"": ""sound"", ""kind"": ""toggle"", ""anchor"": ""bottomLeft"", ""size"": [20, 10], ""text"": ""B"", ""value"": 1 },
  { ""name"": ""volume"", ""kind"": ""slider"", ""anchor"": ""bottomRight"", ""size"": [40, 10] },
  { ""name"": ""health"", ""kind"": ""bar"", ""anchor"": ""bottom"", ""size"": [40, 4], ""value"": 0.5 } ] }";

        private static UiLayout Load() => UiLayout.Load(UiJson.Compile(Json));

        private static InputState Input(float2 at, bool pressed = false, bool released = false)
        {
            var input = new InputState { Pointer = (at - View.Min) / (View.Max - View.Min) };
            var pointer = RawInput.Bit(InputButton.Pointer);
            if (pressed)
            {
                input.Pressed |= pointer;
                input.Held |= pointer;
            }

            if (released) input.Released |= pointer;
            return input;
        }

        private int Draw(UiLayout layout, float[] values, InputState input)
        {
            ui.Begin(View, View, input);
            var changed = layout.Draw(ui, values);
            ui.End();
            return changed;
        }

        [Test]
        public void Compile_KeepsEveryElement_WithDefaultsWhereNothingIsWritten()
        {
            var layout = Load();
            Assert.AreEqual(7, layout.Count);
            CollectionAssert.AreEqual(new[] { "back", "title", "score", "play", "sound", "volume", "health" },
                layout.Elements.Select(e => e.Name).ToArray());
            var title = layout.Elements[1];
            Assert.AreEqual(UiElementKind.Label, title.Kind);
            Assert.AreEqual(UiAnchor.Top, title.Anchor);
            Assert.AreEqual(new float2(60, 10), title.Size);
            Assert.AreEqual(new float2(0, -5), title.Offset);
            Assert.AreEqual("ABC", title.Text);
            Assert.AreEqual(6, title.TextHeight);
            Assert.IsNull(title.Color);
            Assert.AreEqual(0xFF302010u, layout.Elements[0].Color);
            Assert.AreEqual(UiElement.DefaultTextHeight, layout.Elements[2].TextHeight);
            Assert.AreEqual(string.Empty, layout.Elements[0].Text);
            Assert.AreEqual(float2.zero, layout.Elements[0].Offset);
            Assert.AreEqual(3, layout.IndexOf("play"));
            Assert.AreEqual(-1, layout.IndexOf("quit"));
        }

        [Test]
        public void Values_StartAsWritten()
        {
            CollectionAssert.AreEqual(new[] { 0f, 0, 7, 0, 1, 0, 0.5f }, Load().CreateValues());
        }

        [Test]
        public void Draw_ReportsTheClickedButton()
        {
            var layout = Load();
            var values = layout.CreateValues();
            Assert.AreEqual(-1, Draw(layout, values, Input(0, pressed: true)));
            Assert.AreEqual(3, Draw(layout, values, Input(0, released: true)));
            Assert.AreEqual(-1, Draw(layout, values, Input(0)));
        }

        [Test]
        public void Draw_ChangesTheValueOfATogglesAndSliders()
        {
            var layout = Load();
            var values = layout.CreateValues();
            var toggle = new float2(-90, -45);
            Draw(layout, values, Input(toggle, pressed: true));
            Assert.AreEqual(4, Draw(layout, values, Input(toggle, released: true)));
            Assert.AreEqual(0, values[4]);
            Draw(layout, values, Input(toggle, pressed: true));
            Draw(layout, values, Input(toggle, released: true));
            Assert.AreEqual(1, values[4]);

            // The slider covers x 60 to 100.
            Assert.AreEqual(5, Draw(layout, values, Input(new float2(90, -45), pressed: true)));
            Assert.AreEqual(0.75f, values[5], 1e-5);
        }

        [Test]
        public void Draw_PlacesElementsAsPlaceSays()
        {
            var safe = new Rect2D(new float2(-90, -40), new float2(90, 40));
            var title = Load().Elements[1];
            ui.Begin(View, safe, Input(0));
            var inUi = ui.Place(title.Anchor, title.Size, title.Offset);
            ui.End();
            var placed = Ui.Place(title.Anchor, title.Size, title.Offset, safe, 1);
            Assert.AreEqual(inUi.Min, placed.Min);
            Assert.AreEqual(inUi.Max, placed.Max);
            Assert.AreEqual(new float2(-30, 25), placed.Min);
        }

        [Test]
        public void Draw_NeedsRoomForEveryValue() =>
            Assert.Throws<ArgumentException>(() => Draw(Load(), new float[6], Input(0)));

        [Test]
        public void Draw_AllocatesNothing()
        {
            var layout = Load();
            var values = layout.CreateValues();
            var input = Input(0);
            AllocAssert.Zero(() =>
            {
                ui.Begin(View, View, input);
                layout.Draw(ui, values);
                ui.End();
            });
        }

        [Test]
        public void Bytes_RoundTrip_AndDamageIsRefused()
        {
            var bytes = Load().ToBytes();
            var again = UiLayout.Load(bytes);
            CollectionAssert.AreEqual(bytes, again.ToBytes());
            bytes[bytes.Length - 1] ^= 1;
            Assert.Throws<FlintAssetException>(() => UiLayout.Load(bytes));
            Assert.Throws<ArgumentNullException>(() => UiLayout.Load(null));
        }

        private static string One(string element) => "{\"format\":\"flint.ui\",\"version\":1,\"elements\":[" + element + "]}";

        [TestCase(@"{""kind"":""panel"",""size"":[1,1]}")]
        [TestCase(@"{""name"":"""",""kind"":""panel"",""size"":[1,1]}")]
        [TestCase(@"{""name"":""a"",""kind"":""window"",""size"":[1,1]}")]
        [TestCase(@"{""name"":""a"",""kind"":""panel""}")]
        [TestCase(@"{""name"":""a"",""kind"":""panel"",""size"":[0,1]}")]
        [TestCase(@"{""name"":""a"",""kind"":""panel"",""size"":[1]}")]
        [TestCase(@"{""name"":""a"",""kind"":""panel"",""size"":[1,1],""anchor"":""middle""}")]
        [TestCase(@"{""name"":""a"",""kind"":""panel"",""size"":[1,1],""color"":""red""}")]
        [TestCase(@"{""name"":""a"",""kind"":""panel"",""size"":[1,1],""textHeight"":0}")]
        [TestCase(@"{""name"":""a"",""kind"":""panel"",""size"":[1,1],""value"":""x""}")]
        [TestCase(@"{""name"":""a"",""kind"":""panel"",""size"":[1,1],""width"":3}")]
        [TestCase(@"{""name"":""a"",""kind"":""panel"",""size"":[1,1]},{""name"":""a"",""kind"":""panel"",""size"":[1,1]}")]
        public void Compile_RefusesWhatItCannotDraw(string elements) =>
            Assert.Throws<FlintAssetException>(() => UiJson.Compile(One(elements)));

        [Test]
        public void Constructor_RefusesBadElements()
        {
            var good = new UiElement { Name = "a", Size = 1, TextHeight = 5 };
            Assert.DoesNotThrow(() => new UiLayout(new[] { good }));
            var bad = good;
            bad.Offset = float.NaN;
            Assert.Throws<ArgumentException>(() => new UiLayout(new[] { bad }));
            bad = good;
            bad.Kind = (UiElementKind)99;
            Assert.Throws<ArgumentException>(() => new UiLayout(new[] { bad }));
            bad = good;
            bad.Anchor = (UiAnchor)99;
            Assert.Throws<ArgumentException>(() => new UiLayout(new[] { bad }));
            bad = good;
            bad.Value = float.PositiveInfinity;
            Assert.Throws<ArgumentException>(() => new UiLayout(new[] { bad }));
            Assert.Throws<ArgumentNullException>(() => new UiLayout(null));
        }
    }
}

using System;
using System.Collections.Generic;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class UiScreenTests
    {
        private const float Step = 1f / 60;
        // A screen of 200 x 100 pixels showing 200 x 100 world units, designed at that size: one design pixel is one unit.
        private static readonly Rect2D View = new Rect2D(new float2(0, 0), new float2(200, 100));
        private static readonly float2 Pixels = new float2(200, 100);
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;

        [SetUp]
        public void SetUp()
        {
            library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            library.Add("frame", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            library.Add("sheet", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = new float2(10, 1), Pivot = 0 });
            font = BitmapFont.Create(new FontAsset("sheet", new[] { "ABCDEFGHI0" }), library, "ui");
            ui = new Ui(font, library, "white", 512);
        }

        [TearDown]
        public void TearDown()
        {
            ui.Dispose();
            font.Dispose();
            library.Dispose();
        }

        private static UiScaler Scaler => new UiScaler { Mode = UiScaleMode.MatchWidthOrHeight, Reference = Pixels, Match = 1 };

        // A rectangle given by its lower left corner and size in its parent.
        private static UiRect At(float x, float y, float width, float height) =>
            new UiRect { Position = new float2(x, y), Size = new float2(width, height) };

        private static UiNode Node(string name, UiNodeKind kind, UiRect rect, int parent = -1)
        {
            var node = UiNode.Create(name, kind);
            node.Rect = rect;
            node.Parent = parent;
            return node;
        }

        private static UiNode[] Menu()
        {
            var play = Node("Play", UiNodeKind.Button, At(10, 10, 60, 20), 0);
            var label = Node("Label", UiNodeKind.Text, UiRect.Stretch, 1);
            label.Text = "ABC";
            label.TextHeight = 10;
            var sound = Node("Sound", UiNodeKind.Toggle, At(10, 40, 20, 20), 0);
            sound.Mark = 4;
            var check = Node("Check", UiNodeKind.Image, UiRect.Stretch, 3);
            var volume = Node("Volume", UiNodeKind.Slider, At(100, 10, 80, 10), 0);
            volume.Mark = 6;
            volume.Maximum = 10;
            var fill = Node("Fill", UiNodeKind.Image, UiRect.Stretch, 5);
            return new[] { Node("Panel", UiNodeKind.Group, UiRect.Stretch), play, label, sound, check, volume, fill };
        }

        private static InputState Input(float2 at, bool pressed = false, bool held = false, bool released = false)
        {
            var input = new InputState { Pointer = at / Pixels };
            var pointer = RawInput.Bit(InputButton.Pointer);
            if (pressed) input.Pressed |= pointer;
            if (held || pressed) input.Held |= pointer;
            if (released) input.Released |= pointer;
            return input;
        }

        private static InputState Away => Input(new float2(199, 99));

        private void Frame(UiScreen screen, InputState input)
        {
            ui.Begin(View, View, input);
            screen.Draw(ui, Pixels, Step);
            ui.End();
        }

        private void Click(UiScreen screen, float2 at)
        {
            Frame(screen, Input(at, pressed: true));
            Frame(screen, Input(at, released: true));
        }

        [Test]
        public void ElementsAreFoundByNameAndPath()
        {
            var screen = new UiScreen(Menu(), Scaler);
            Assert.AreEqual(1, screen.IndexOf("Play"));
            Assert.AreEqual(2, screen.IndexOf("Panel/Play/Label"));
            Assert.AreEqual(-1, screen.IndexOf("Quit"));
            Assert.Throws<ArgumentException>(() => screen.Element("Quit"));
            Assert.AreEqual("Play", screen.Element("Play").Name);
        }

        // The generated class hands elements out through properties; what they return must be settable.
        private sealed class Typed
        {
            public Typed(UiScreen screen) => Volume = screen.Element("Volume");
            public UiElementRef Volume { get; }
        }

        [Test]
        public void AnElementCanBeChangedThroughAProperty()
        {
            var screen = new UiScreen(Menu(), Scaler);
            var typed = new Typed(screen);
            typed.Volume.Value = 3;
            Assert.AreEqual(3, screen.Element("Volume").Value);
            Assert.AreSame(typed.Volume, screen.Element("Volume"));
        }

        [Test]
        public void AButtonReportsItsClick_ForOneFrame()
        {
            var screen = new UiScreen(Menu(), Scaler);
            var play = screen.Element("Play");
            Click(screen, new float2(40, 20));
            Assert.IsTrue(play.Clicked);
            Assert.IsFalse(screen.Element("Sound").Clicked);
            Frame(screen, Away);
            Assert.IsFalse(play.Clicked);
            play.Interactable = false;
            Click(screen, new float2(40, 20));
            Assert.IsFalse(play.Clicked);
        }

        [Test]
        public void AToggleSwitches_AndItsMarkShowsOnlyWhileOn()
        {
            var screen = new UiScreen(Menu(), Scaler);
            var sound = screen.Element("Sound");
            Frame(screen, Away);
            var off = ui.Stream.Count;
            Click(screen, new float2(20, 50));
            Assert.IsTrue(sound.Changed);
            Assert.AreEqual(1, sound.Value);
            Frame(screen, Away);
            Assert.AreEqual(off + 1, ui.Stream.Count);
        }

        [Test]
        public void ASliderFollowsTheFinger_AndMovesItsFill()
        {
            var screen = new UiScreen(Menu(), Scaler);
            var volume = screen.Element("Volume");
            Frame(screen, Input(new float2(160, 15), pressed: true));
            Assert.AreEqual(7.5f, volume.Value, 1e-4f);
            Assert.IsTrue(volume.Changed);
            var fill = screen.Element("Fill").Rect;
            Assert.AreEqual(100, fill.Min.x, 1e-4f);
            Assert.AreEqual(160, fill.Max.x, 1e-4f);
            volume.Value = 100;
            Assert.AreEqual(10, volume.Value, "kept within its range");
        }

        [Test]
        public void HiddenElements_TakeTheirChildrenWithThem()
        {
            var screen = new UiScreen(Menu(), Scaler);
            Frame(screen, Away);
            var all = ui.Stream.Count;
            var play = screen.Element("Play");
            play.Active = false;
            Click(screen, new float2(40, 20));
            Assert.IsFalse(play.Clicked);
            Assert.AreEqual(all - 4, ui.Stream.Count, "the button picture and three letters");
        }

        [Test]
        public void TextAndNumbersAreChangedFromCode()
        {
            var screen = new UiScreen(Menu(), Scaler);
            var label = screen.Element("Panel/Play/Label");
            Frame(screen, Away);
            var before = ui.Stream.Count;
            label.Text = "ABCDE";
            Frame(screen, Away);
            Assert.AreEqual(before + 2, ui.Stream.Count);
            label.SetNumber(0);
            Frame(screen, Away);
            Assert.AreEqual(before - 2, ui.Stream.Count);
        }

        [Test]
        public void TheScalerGrowsTheScreen_AndRootsKeepToTheSafeArea()
        {
            var back = Node("Back", UiNodeKind.Image, UiRect.Stretch);
            back.CoversScreen = true;
            var corner = Node("Corner", UiNodeKind.Image, At(0, 0, 10, 10));
            var screen = new UiScreen(new[] { back, corner }, Scaler);
            var view = new Rect2D(new float2(0, 0), new float2(400, 200));
            var safe = new Rect2D(new float2(20, 10), new float2(380, 190));
            ui.Begin(view, safe, Away);
            screen.Draw(ui, new float2(800, 400), Step);
            ui.End();
            Assert.AreEqual(view.Min, screen.Element("Back").Rect.Min);
            Assert.AreEqual(view.Max, screen.Element("Back").Rect.Max);
            // Designed for 100 pixels of height, shown 200 units high: everything is twice as large.
            Assert.AreEqual(safe.Min, screen.Element("Corner").Rect.Min);
            Assert.AreEqual(safe.Min + 20, screen.Element("Corner").Rect.Max);
        }

        private static UiNode[] List(int rows)
        {
            var nodes = new List<UiNode>
            {
                Node("Scroll", UiNodeKind.Scroll, At(0, 0, 100, 40)),
                Node("Content", UiNodeKind.Group, new UiRect { AnchorMin = new float2(0, 1), AnchorMax = 1, Pivot = new float2(0, 1) }, 0),
            };
            var scroll = nodes[0];
            scroll.Mark = 1;
            nodes[0] = scroll;
            var content = nodes[1];
            content.Group = new UiGroup { Kind = UiGroupKind.Vertical, ControlWidth = true, ExpandWidth = true };
            content.FitHeight = true;
            nodes[1] = content;
            for (var i = 0; i < rows; i++)
                nodes.Add(Node("Row" + i, UiNodeKind.Button, At(0, 0, 100, 10), 1));
            return nodes.ToArray();
        }

        [Test]
        public void AScrollArea_FitsItsContent_AndClicksOnlyWhatIsInView()
        {
            var screen = new UiScreen(List(10), Scaler);
            Frame(screen, Away);
            Assert.AreEqual(100, screen.Element("Content").Rect.Max.y - screen.Element("Content").Rect.Min.y, 1e-4f);
            Assert.AreEqual(40, screen.Element("Row0").Rect.Max.y, 1e-4f);
            // Drag the content up by twenty units: row 2 comes to the top.
            Frame(screen, Input(new float2(50, 5), pressed: true));
            Frame(screen, Input(new float2(50, 25), held: true));
            for (var i = 0; i < 30; i++) Frame(screen, Input(new float2(50, 25), held: true));
            Frame(screen, Input(new float2(50, 25), released: true));
            Assert.AreEqual(40, screen.Element("Row2").Rect.Max.y, 1e-3f);
            for (var i = 0; i < 100; i++) Frame(screen, Away);
            Click(screen, new float2(50, 35));
            Assert.IsTrue(screen.Element("Row2").Clicked);
            Assert.IsFalse(screen.Element("Row0").Clicked);
        }

        [Test]
        public void BrokenScreensAreRefused()
        {
            var nodes = Menu();
            nodes[2].Parent = 5;
            Assert.Throws<ArgumentException>(() => new UiScreen(nodes, Scaler), "a parent must come before its child");
            nodes = Menu();
            nodes[3].Mark = 99;
            Assert.Throws<ArgumentException>(() => new UiScreen(nodes, Scaler));
            nodes = Menu();
            nodes[1].Name = "";
            Assert.Throws<ArgumentException>(() => new UiScreen(nodes, Scaler));
            nodes = Menu();
            nodes[1].Rect.Position = float.NaN;
            Assert.Throws<ArgumentException>(() => new UiScreen(nodes, Scaler));
        }

        [Test]
        public void AScreenSurvivesItsBytes()
        {
            var nodes = List(3);
            nodes[2].Sprite = "frame";
            nodes[2].Border = 0.5f;
            nodes[2].SliceScale = 4;
            nodes[2].Color = 0xFF102030;
            nodes[3].Text = "ABC";
            var bytes = new UiScreen(nodes, Scaler).ToBytes();
            var loaded = UiScreen.Load(bytes);
            CollectionAssert.AreEqual(bytes, loaded.ToBytes());
            Frame(loaded, Away);
            Assert.AreEqual(40, loaded.Element("Row0").Rect.Max.y, 1e-4f);
            bytes[bytes.Length - 1] ^= 1;
            Assert.Throws<FlintAssetException>(() => UiScreen.Load(bytes));
        }

        [Test]
        public void DrawingAndReading_AllocateNothing()
        {
            var screen = new UiScreen(List(20), Scaler);
            var row = screen.Element("Row3");
            var i = 0;
            var clicks = 0;
            Action step = () =>
            {
                i++;
                Frame(screen, Input(new float2(50, 5 + i % 30), pressed: i % 30 == 0, held: i % 30 != 29, released: i % 30 == 29));
                if (row.Clicked) clicks++;
                row.SetNumber(i);
            };
            AllocAssert.Zero(step, 200, warmup: 5);
            Assert.AreEqual(0, ui.Stream.GrowthCount);
        }
    }
}

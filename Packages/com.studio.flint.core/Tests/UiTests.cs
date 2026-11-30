using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class UiTests
    {
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;
        private World world;
        private SpriteRenderQueue queue;
        // The view is 200 x 100 world units, so one UI unit (a hundredth of the height) is one world unit.
        private static readonly Rect2D View = new Rect2D(new float2(-100, -50), new float2(100, 50));

        [SetUp]
        public void SetUp()
        {
            library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            library.Add("sheet", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = new float2(10, 1), Pivot = 0 });
            // Ten one unit cells.
            font = BitmapFont.Create(new FontAsset("sheet", new[] { "ABCDEFGHI0" }), library, "ui");
            ui = new Ui(font, library, "white", 64);
            world = new World(1);
            world.Register<Sprite2D>(1);
            world.Register<Position2D>(1);
            queue = new SpriteRenderQueue(256);
        }

        [TearDown]
        public void TearDown()
        {
            queue.Dispose();
            world.Dispose();
            ui.Dispose();
            font.Dispose();
            library.Dispose();
        }

        private static InputState Input(float2 at, bool pressed = false, bool held = false, bool released = false, params InputButton[] keys)
        {
            var input = new InputState { Pointer = (at - View.Min) / (View.Max - View.Min) };
            var pointer = RawInput.Bit(InputButton.Pointer);
            if (pressed) input.Pressed |= pointer;
            if (held || pressed) input.Held |= pointer;
            if (released)
            {
                input.Released |= pointer;
                input.Held &= ~pointer;
            }

            foreach (var key in keys) input.Pressed |= RawInput.Bit(key);
            return input;
        }

        private static InputState Away => Input(new float2(90, 40));
        private static Rect2D Box(float x, float y) => new Rect2D(new float2(x, y), new float2(x + 20, y + 10));

        private bool Frame(InputState input, Func<bool> draw)
        {
            ui.Begin(View, View, input);
            var result = draw();
            ui.End();
            return result;
        }

        private SpriteVertex* Prepare()
        {
            queue.Prepare(world.Store<Sprite2D>(), world.Store<Position2D>(), library.Table, View, ui.Stream);
            return queue.Vertices;
        }

        [TestCase(UiAnchor.TopLeft, -100f, 40f)]
        [TestCase(UiAnchor.Top, -10f, 40f)]
        [TestCase(UiAnchor.TopRight, 80f, 40f)]
        [TestCase(UiAnchor.Left, -100f, -5f)]
        [TestCase(UiAnchor.Center, -10f, -5f)]
        [TestCase(UiAnchor.Right, 80f, -5f)]
        [TestCase(UiAnchor.BottomLeft, -100f, -50f)]
        [TestCase(UiAnchor.Bottom, -10f, -50f)]
        [TestCase(UiAnchor.BottomRight, 80f, -50f)]
        public void Place_PutsARectangleAtAnAnchor(UiAnchor anchor, float x, float y)
        {
            ui.Begin(View, View, Away);
            var rect = ui.Place(anchor, new float2(20, 10));
            Assert.AreEqual(new float2(x, y), rect.Min);
            Assert.AreEqual(new float2(x + 20, y + 10), rect.Max);
            ui.End();
        }

        [Test]
        public void Place_UsesUnitsOfTheViewHeight_InsideTheSafeArea()
        {
            var view = new Rect2D(float2.zero, new float2(10, 20));
            var safe = new Rect2D(new float2(0, 1), new float2(10, 18));
            ui.Begin(view, safe, default);
            var rect = ui.Place(UiAnchor.TopLeft, new float2(10, 5), new float2(2, -3));
            // One unit is 0.2 world units here.
            Assert.AreEqual(0.4f, rect.Min.x, 1e-5f);
            Assert.AreEqual(18 - 0.6f - 1, rect.Min.y, 1e-5f);
            Assert.AreEqual(2, rect.Max.x - rect.Min.x, 1e-5f);
            ui.End();
        }

        [Test]
        public void Button_ClicksWhenPressedAndReleasedInside()
        {
            var inside = new float2(5, 5);
            bool Draw() => ui.Button(1, Box(0, 0), "AB");
            Assert.IsFalse(Frame(Input(inside), Draw));
            Assert.IsFalse(Frame(Input(inside, pressed: true), Draw));
            Assert.IsFalse(Frame(Input(inside, held: true), Draw));
            Assert.IsTrue(Frame(Input(inside, released: true), Draw));
            Assert.IsFalse(Frame(Input(inside), Draw));
            Assert.IsTrue(Frame(Input(inside, pressed: true, released: true), Draw), "a quick tap within one frame");
        }

        [Test]
        public void Button_DragOutOrDragIn_DoesNotClick()
        {
            var inside = new float2(5, 5);
            var outside = new float2(50, 5);
            bool Draw() => ui.Button(1, Box(0, 0), "A");
            Frame(Input(inside, pressed: true), Draw);
            Assert.IsFalse(Frame(Input(outside, released: true), Draw));
            Frame(Input(outside, pressed: true), Draw);
            Frame(Input(inside, held: true), Draw);
            Assert.IsFalse(Frame(Input(inside, released: true), Draw));
            Frame(Input(inside, pressed: true), Draw);
            Frame(Input(outside, held: true), Draw);
            Assert.IsTrue(Frame(Input(inside, released: true), Draw), "leaving and coming back is still a click");
        }

        [Test]
        public void Button_Disabled_IgnoresEverything()
        {
            var inside = new float2(5, 5);
            bool Draw() => ui.Button(1, Box(0, 0), "A", enabled: false);
            Frame(Input(inside, pressed: true), Draw);
            Assert.IsFalse(Frame(Input(inside, released: true), Draw));
            Assert.IsFalse(Frame(Input(inside, keys: new[] { InputButton.Down }), Draw));
            Assert.IsFalse(Frame(Input(inside, keys: new[] { InputButton.Primary }), Draw));
        }

        [Test]
        public void Button_Ids_MustNotBeZero()
        {
            ui.Begin(View, View, Away);
            Assert.Throws<ArgumentOutOfRangeException>(() => ui.Button(0, Box(0, 0), "A"));
            ui.End();
        }

        [Test]
        public void Keyboard_MovesAFocusAndPressesIt()
        {
            var clicked = 0;
            bool Draw()
            {
                if (ui.Button(1, Box(0, 20), "A")) clicked = 1;
                if (ui.Button(2, Box(0, 0), "B")) clicked = 2;
                return false;
            }

            Frame(Away, Draw);
            Frame(Input(0, keys: new[] { InputButton.Primary }), Draw);
            Assert.AreEqual(0, clicked, "nothing is focused until the keys are used");
            Frame(Input(0, keys: new[] { InputButton.Down }), Draw);
            Frame(Input(0, keys: new[] { InputButton.Primary }), Draw);
            Assert.AreEqual(1, clicked);
            Frame(Input(0, keys: new[] { InputButton.Down }), Draw);
            Frame(Input(0, keys: new[] { InputButton.Primary }), Draw);
            Assert.AreEqual(2, clicked);
            Frame(Input(0, keys: new[] { InputButton.Down }), Draw);
            Frame(Input(0, keys: new[] { InputButton.Primary }), Draw);
            Assert.AreEqual(1, clicked, "wraps around");
            Frame(Input(0, keys: new[] { InputButton.Up }), Draw);
            Frame(Input(0, keys: new[] { InputButton.Primary }), Draw);
            Assert.AreEqual(2, clicked);
            clicked = 0;
            Frame(Input(new float2(90, 40), pressed: true, released: true), Draw);
            Frame(Input(0, keys: new[] { InputButton.Primary }), Draw);
            Assert.AreEqual(0, clicked, "using the pointer hides the focus");
        }

        [Test]
        public void Toggle_FlipsItsValue()
        {
            var value = false;
            bool Draw() => ui.Toggle(3, Box(0, 0), "A", ref value);
            Frame(Input(new float2(5, 5), pressed: true), Draw);
            Assert.IsTrue(Frame(Input(new float2(5, 5), released: true), Draw));
            Assert.IsTrue(value);
            Assert.IsFalse(Frame(Input(new float2(5, 5)), Draw));
            Frame(Input(new float2(5, 5), pressed: true, released: true), Draw);
            Assert.IsFalse(value);
        }

        [Test]
        public void Slider_FollowsThePointerWhileHeld_AndTheArrowKeys()
        {
            var value = 0.5f;
            bool Draw() => ui.Slider(4, Box(0, 0), ref value);
            Assert.IsTrue(Frame(Input(new float2(5, 5), pressed: true), Draw));
            Assert.AreEqual(0.25f, value, 1e-5f);
            Assert.IsTrue(Frame(Input(new float2(90, 40), held: true), Draw), "keeps following outside");
            Assert.AreEqual(1, value);
            Frame(Input(new float2(-50, 5), held: true), Draw);
            Assert.AreEqual(0, value);
            Frame(Input(new float2(10, 5), released: true), Draw);
            Assert.IsFalse(Frame(Input(new float2(15, 5), held: false), Draw));
            Frame(Input(0, keys: new[] { InputButton.Down }), Draw);
            Assert.IsTrue(Frame(Input(0, keys: new[] { InputButton.Right }), Draw));
            Assert.AreEqual(0.1f, value, 1e-5f);
            Frame(Input(0, keys: new[] { InputButton.Left }), Draw);
            Frame(Input(0, keys: new[] { InputButton.Left }), Draw);
            Assert.AreEqual(0, value);
        }

        [Test]
        public void PointerOverUi_TellsTheGameToKeepOut()
        {
            Frame(Input(new float2(5, 5)), () =>
            {
                ui.Panel(Box(0, 0));
                return false;
            });
            Assert.IsTrue(ui.PointerOverUi);
            Frame(Input(new float2(50, 5)), () => ui.Button(1, Box(0, 0), "A"));
            Assert.IsFalse(ui.PointerOverUi);
            Frame(Input(new float2(5, 5)), () => ui.Button(1, Box(0, 0), "A"));
            Assert.IsTrue(ui.PointerOverUi);
        }

        [Test]
        public void Panel_FillsItsRectangle_AndWidgetsDrawInCallOrder()
        {
            ui.Begin(View, View, Away);
            ui.Panel(Box(0, 0), 0xFF000001);
            ui.Label(Box(0, 0), "A", 4);
            ui.Panel(Box(10, 0), 0xFF000002);
            ui.End();
            var v = Prepare();
            Assert.AreEqual(3, queue.QuadCount);
            Assert.AreEqual(new float2(0, 0), v[0].Position.xy);
            Assert.AreEqual(new float2(20, 10), v[2].Position.xy);
            Assert.AreEqual(0xFF000001, v[0].Color);
            Assert.AreEqual(0xFF000002, v[8].Color, "the later panel covers the earlier text");
        }

        [Test]
        public void Label_IsCentered_Aligned_AndSizedInUnits()
        {
            ui.Begin(View, View, Away);
            ui.Label(Box(0, 0), "AB", 4);
            ui.Label(Box(0, 0), "A", 4, TextAlign.Left);
            ui.Label(Box(0, 0), "A", 4, TextAlign.Right);
            ui.Number(Box(0, 0), 100, 4, TextAlign.Left);
            ui.End();
            var v = Prepare();
            // Glyph cells are square, so each character is 4 x 4.
            Assert.AreEqual(new float2(6, 3), v[0].Position.xy);
            Assert.AreEqual(new float2(14, 7), v[6].Position.xy);
            Assert.AreEqual(new float2(0, 3), v[8].Position.xy);
            Assert.AreEqual(new float2(16, 3), v[12].Position.xy);
            Assert.AreEqual(4 + 2, queue.QuadCount, "100 draws 0 twice; the font has no 1");
        }

        [Test]
        public void Label_WrapsToItsWidth()
        {
            ui.Begin(View, View, Away);
            ui.Label(new Rect2D(float2.zero, new float2(12, 40)), "AB CD EF\nG", 4);
            ui.End();
            var v = Prepare();
            Assert.AreEqual(7, queue.QuadCount);
            // Four lines of height 4 centered in 40: AB, CD, EF, G from the top.
            Assert.AreEqual(24, v[0].Position.y, 1e-4f);
            Assert.AreEqual(12, v[24].Position.y, 1e-4f);
        }

        [TestCase("hello world", 5, "hello|world")]
        [TestCase("a bb ccc", 4, "a bb|ccc")]
        [TestCase("abcdefg", 3, "abc|def|g")]
        [TestCase("  lead  gaps  ", 20, "  lead  gaps")]
        [TestCase("one\n\ntwo", 10, "one||two")]
        [TestCase("", 4, "")]
        [TestCase("ab cd", 2, "ab|cd")]
        public void Wrap_BreaksAtSpaces(string text, int width, string expected)
        {
            var lines = new System.Collections.Generic.List<string>();
            var position = 0;
            while (TextWrap.Next(text, ref position, width, out var start, out var length)) lines.Add(text.Substring(start, length));
            Assert.AreEqual(expected, string.Join("|", lines));
        }

        [Test]
        public void Bar_FillsAFraction()
        {
            ui.Begin(View, View, Away);
            ui.Bar(Box(0, 0), 0.25f, 0xFF00FF00);
            ui.Bar(Box(0, 20), float.NaN, 0xFF00FF00);
            ui.Bar(Box(0, -20), 7, 0xFF00FF00);
            ui.End();
            var v = Prepare();
            Assert.AreEqual(5, queue.QuadCount, "two backgrounds and fills, and a background alone for no fraction");
            Assert.AreEqual(new float2(5, 10), v[6].Position.xy);
        }

        [Test]
        public void Frames_DoNotAllocate()
        {
            var on = false;
            var level = 0.5f;
            long score = 0;
            Action frame = () =>
            {
                ui.Begin(View, View, Input(new float2(5, 5), pressed: score % 2 == 0, held: true));
                ui.Panel(ui.Place(UiAnchor.Center, 40));
                ui.Label(ui.Place(UiAnchor.Top, new float2(60, 20)), "ABC DEF GHI", 4);
                ui.Number(ui.Place(UiAnchor.TopLeft, 10), score++, 4);
                ui.Button(1, Box(0, 0), "AB");
                ui.Toggle(2, Box(0, 20), "CD", ref on);
                ui.Slider(3, Box(0, -20), ref level);
                ui.Bar(Box(40, 0), 0.5f, 1);
                ui.End();
            };
            AllocAssert.Zero(frame);
        }

        [Test]
        public void UseOutsideAFrame_AndInvalidConstruction_Throw()
        {
            Assert.Throws<InvalidOperationException>(() => ui.Panel(Box(0, 0)));
            Assert.Throws<InvalidOperationException>(() => ui.End());
            ui.Begin(View, View, Away);
            Assert.Throws<InvalidOperationException>(() => ui.Begin(View, View, Away));
            ui.End();
            Assert.Throws<ArgumentNullException>(() => new Ui(null, library, "white", 1));
            Assert.Throws<ArgumentNullException>(() => new Ui(font, null, "white", 1));
            Assert.Throws<FlintAssetException>(() => new Ui(font, library, "missing", 1));
            var disposed = new Ui(font, library, "white", 1);
            disposed.Dispose();
            disposed.Dispose();
            Assert.Throws<ObjectDisposedException>(() => disposed.Begin(View, View, Away));
        }
    }
}

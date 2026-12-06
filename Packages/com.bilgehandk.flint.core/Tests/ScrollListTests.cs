using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class ScrollListTests
    {
        private const float Step = 1f / 60;
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;
        private ScrollState scroll;
        private int clicked;
        private ListRows rows;
        // One UI unit is one world unit.
        private static readonly Rect2D View = new Rect2D(new float2(-100, -50), new float2(100, 50));
        // Four rows of ten units fit.
        private static readonly Rect2D List = new Rect2D(new float2(0, 0), new float2(40, 40));

        [SetUp]
        public void SetUp()
        {
            library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            library.Add("sheet", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = new float2(10, 1), Pivot = 0 });
            font = BitmapFont.Create(new FontAsset("sheet", new[] { "ABCDEFGHI0" }), library, "ui");
            ui = new Ui(font, library, "white", 512);
            scroll = default;
        }

        [TearDown]
        public void TearDown()
        {
            ui.Dispose();
            font.Dispose();
            library.Dispose();
        }

        private static InputState Input(float2 at, bool pressed = false, bool held = false, bool released = false)
        {
            var input = new InputState { Pointer = (at - View.Min) / (View.Max - View.Min) };
            var pointer = RawInput.Bit(InputButton.Pointer);
            if (pressed) input.Pressed |= pointer;
            if (held || pressed) input.Held |= pointer;
            if (released) input.Released |= pointer;
            return input;
        }

        private static InputState Away => Input(new float2(90, 40));

        private void Frame(InputState input, int count = 20)
        {
            clicked = -1;
            ui.Begin(View, View, input);
            rows = ui.BeginList(1, List, count, 10, ref scroll, Step);
            for (var i = rows.First; i < rows.End; i++)
                if (ui.Button(10 + i, ui.Row(i), "A"))
                    clicked = i;
            ui.EndList();
            ui.End();
        }

        private void Drag(float from, float to, int frames = 10)
        {
            Frame(Input(new float2(20, from), pressed: true));
            for (var i = 1; i <= frames; i++) Frame(Input(new float2(20, math.lerp(from, to, (float)i / frames)), held: true));
            Frame(Input(new float2(20, to), released: true));
        }

        private static InputState Wheel(float2 at, float x, float y)
        {
            var input = Input(at);
            input.Scroll = new float2(x, y);
            return input;
        }

        [Test]
        public void Wheel_OverTheArea_MovesIt()
        {
            Frame(Wheel(new float2(20, 20), 0, -1));
            Assert.AreEqual(6, scroll.Offset, "down moves further into the content");
            Frame(Wheel(new float2(20, 20), 0, 0.5f));
            Assert.AreEqual(3, scroll.Offset);
            Frame(Wheel(new float2(20, 20), 0, 100));
            Assert.AreEqual(0, scroll.Offset, "it stops at the start");
            Frame(Wheel(new float2(20, 20), 0, -100));
            Assert.AreEqual(160, scroll.Offset, "and at the end");
        }

        [Test]
        public void Wheel_Elsewhere_LeavesItAlone()
        {
            Frame(Wheel(new float2(90, 40), 0, -1));
            Assert.AreEqual(0, scroll.Offset);
        }

        [Test]
        public void Wheel_StopsAGlide()
        {
            Drag(5, 35, 3);
            var at = scroll.Offset;
            Frame(Wheel(new float2(20, 20), 0, 1));
            Assert.AreEqual(at - 6, scroll.Offset, 1e-4f);
            Frame(Away);
            Assert.AreEqual(at - 6, scroll.Offset, 1e-4f);
        }

        [TestCase(0, -1)]
        [TestCase(1, 0)]
        public void Wheel_MovesASidewaysArea_WithEitherAxis(float x, float y)
        {
            ui.Begin(View, View, Wheel(new float2(20, 20), x, y));
            ui.BeginScroll(1, List, 100, ref scroll, Step, UiAxis.Horizontal);
            ui.EndScroll();
            ui.End();
            Assert.AreEqual(6, scroll.Offset);
        }

        [Test]
        public void Wheel_ScrollingAllocatesNothing()
        {
            var down = Wheel(new float2(20, 20), 0, -1);
            var up = Wheel(new float2(20, 20), 0, 1);
            Action twice = () =>
            {
                Frame(down);
                Frame(up);
            };
            AllocAssert.Zero(twice, 100);
        }

        [Test]
        public void List_ShowsOnlyTheRowsInView()
        {
            Frame(Away);
            Assert.AreEqual(0, rows.First);
            Assert.AreEqual(4, rows.End);
            scroll.Offset = 25;
            Frame(Away);
            Assert.AreEqual(2, rows.First);
            Assert.AreEqual(7, rows.End);
        }

        [Test]
        public void List_PlacesRowsFromTheTop_MovedByTheOffset()
        {
            scroll.Offset = 5;
            ui.Begin(View, View, Away);
            ui.BeginList(1, List, 20, 10, ref scroll, Step);
            Assert.AreEqual(new float2(0, 35), ui.Row(0).Min);
            Assert.AreEqual(new float2(40, 45), ui.Row(0).Max);
            Assert.AreEqual(new float2(0, 25), ui.Row(1).Min);
            ui.EndList();
            ui.End();
        }

        [Test]
        public void List_KeepsTheOffsetWithinItsContent()
        {
            scroll.Offset = -30;
            Frame(Away);
            Assert.AreEqual(0, scroll.Offset);
            scroll.Offset = 1000;
            Frame(Away);
            Assert.AreEqual(160, scroll.Offset);
            Frame(Away, count: 2);
            Assert.AreEqual(0, scroll.Offset, "everything fits");
        }

        [Test]
        public void DraggingUp_ScrollsDown_AndClicksNothing()
        {
            Drag(5, 30);
            Assert.GreaterOrEqual(scroll.Offset, 25 - 1e-3f);
            Assert.AreEqual(-1, clicked);
        }

        [Test]
        public void ATap_ClicksTheRowUnderIt()
        {
            scroll.Offset = 20;
            Frame(Input(new float2(20, 25), pressed: true));
            Frame(Input(new float2(20, 25), released: true));
            Assert.AreEqual(3, clicked);
        }

        [Test]
        public void AFlick_GlidesOn_SlowsDown_AndStops()
        {
            Drag(5, 35, 4);
            var released = scroll.Offset;
            Frame(Away);
            var first = scroll.Offset - released;
            for (var i = 0; i < 30; i++) Frame(Away);
            var before = scroll.Offset;
            Frame(Away);
            Assert.Greater(first, 0);
            Assert.Less(scroll.Offset - before, first);
            for (var i = 0; i < 600; i++) Frame(Away);
            var rest = scroll.Offset;
            Frame(Away);
            Assert.AreEqual(rest, scroll.Offset);
        }

        [Test]
        public void ATapOnAGlidingList_StopsIt_WithoutClicking()
        {
            Drag(5, 35, 4);
            Frame(Input(new float2(20, 15), pressed: true));
            var stopped = scroll.Offset;
            Frame(Input(new float2(20, 15), released: true));
            Assert.AreEqual(-1, clicked);
            Frame(Away);
            Assert.AreEqual(stopped, scroll.Offset);
        }

        [Test]
        public void RowsOutsideTheList_AreNeitherSeenNorPressed()
        {
            scroll.Offset = 5;
            // Row 0 sticks out above the list.
            Frame(Input(new float2(20, 43), pressed: true));
            Frame(Input(new float2(20, 43), released: true));
            Assert.AreEqual(-1, clicked);
            using var queue = new SpriteRenderQueue(1024);
            using var world = new World(1);
            world.Register<Sprite2D>(1);
            world.Register<Position2D>(1);
            queue.Prepare(world.Store<Sprite2D>(), world.Store<Position2D>(), library.Table, View, ui.Stream);
            for (var i = 0; i < queue.QuadCount * 4; i++)
            {
                var y = queue.Vertices[i].Position.y;
                Assert.IsTrue(y >= -1e-3f && y <= 40 + 1e-3f, $"vertex at {y}");
            }
        }

        [Test]
        public void ListsDoNotNest_AndMustBeClosed()
        {
            ui.Begin(View, View, Away);
            ui.BeginList(1, List, 3, 10, ref scroll, Step);
            var other = default(ScrollState);
            Assert.Throws<InvalidOperationException>(() => ui.BeginList(2, List, 3, 10, ref other, Step));
            Assert.Throws<InvalidOperationException>(() => ui.End());
            ui.EndList();
            Assert.Throws<InvalidOperationException>(() => ui.EndList());
            ui.End();
        }

        [Test]
        public void TheKeys_BringTheRowTheyReachIntoView()
        {
            Frame(Away);
            // Twelve steps down from nothing reach the twelfth row, far below the four that fit.
            for (var i = 0; i < 12; i++)
            {
                var input = Away;
                input.Pressed = RawInput.Bit(InputButton.Down);
                Frame(input);
                Frame(Away);
            }

            Assert.AreEqual(80, scroll.Offset, 1e-3f, "the twelfth row is the lowest in view");
            var primary = Away;
            primary.Pressed = RawInput.Bit(InputButton.Primary);
            Frame(primary);
            Assert.AreEqual(11, clicked);
        }

        [Test]
        public void AHorizontalArea_FollowsTheFingerSideways()
        {
            Action<InputState> frame = input =>
            {
                ui.Begin(View, View, input);
                var content = ui.BeginScroll(1, List, 100, ref scroll, Step, UiAxis.Horizontal);
                Assert.AreEqual(-scroll.Offset, content.Min.x, 1e-4f);
                Assert.AreEqual(100, content.Max.x - content.Min.x, 1e-4f);
                ui.EndScroll();
                ui.End();
            };
            frame(Input(new float2(35, 20), pressed: true));
            frame(Input(new float2(15, 20), held: true));
            frame(Input(new float2(15, 20), released: true));
            Assert.AreEqual(20, scroll.Offset, 1e-3f);
        }

        [Test]
        public void Pictures_FillTheirRectangle_PlainOrSliced()
        {
            var sheet = library.Find("sheet");
            var frame = NineSlice.Create(library, "white", 0.5f);
            ui.Begin(View, View, Input(new float2(5, 5)));
            ui.Image(new Rect2D(0, 10), sheet, 0xFF0000FF);
            Assert.AreEqual(1, ui.Stream.Count);
            ui.Image(new Rect2D(20, 40), frame, 2);
            Assert.AreEqual(10, ui.Stream.Count);
            ui.End();
            Assert.IsFalse(ui.PointerOverUi, "pictures let the pointer through");
        }

        [Test]
        public void ScrollingAList_AllocatesNothing()
        {
            var i = 0;
            Action step = () =>
            {
                i++;
                var y = 5 + i % 30;
                Frame(Input(new float2(20, y), pressed: i % 30 == 0, held: i % 30 != 29, released: i % 30 == 29), 1000);
            };
            AllocAssert.Zero(step, 200);
            Assert.AreEqual(0, ui.Stream.GrowthCount);
        }
    }
}

using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class BoardTests
    {
        // Two cards that overlap, the second on top, and a table to drop them on.
        private static readonly Rect2D Low = new Rect2D(new float2(0, 0), new float2(2, 3));
        private static readonly Rect2D High = new Rect2D(new float2(1, 0), new float2(3, 3));
        private static readonly Rect2D Table = new Rect2D(new float2(10, 0), new float2(20, 10));
        private static readonly Rect2D Spot = new Rect2D(new float2(12, 2), new float2(14, 4));
        private PointerDrag drag;

        [SetUp]
        public void SetUp() => drag = new PointerDrag(0.5f);

        private static InputState At(float x, float y, bool pressed = false, bool released = false, bool held = false)
        {
            var bit = RawInput.Bit(InputButton.Pointer);
            return new InputState
            {
                PointerWorld = new float2(x, y),
                Pressed = pressed ? bit : 0,
                Released = released ? bit : 0,
                Held = pressed && !released || held ? bit : 0,
            };
        }

        private static InputState Down(float x, float y) => At(x, y, pressed: true);
        private static InputState Held(float x, float y) => At(x, y, held: true);
        private static InputState Up(float x, float y) => At(x, y, released: true);

        private DragResult Step(in InputState input, bool low = true, bool high = true)
        {
            drag.Begin(input);
            if (low) drag.Source(1, Low);
            if (high) drag.Source(2, High);
            drag.Target(7, Table);
            drag.Target(8, Spot);
            return drag.End();
        }

        private static void Expect(DragResult result, DragOutcome outcome, int item = -1, int target = -1)
        {
            Assert.AreEqual(outcome, result.Outcome);
            Assert.AreEqual(item, result.Item);
            Assert.AreEqual(target, result.Target);
        }

        [Test]
        public void APressOnNothing_PicksNothingUp()
        {
            Expect(Step(Down(5, 5)), DragOutcome.None);
            Assert.AreEqual(-1, drag.Item);
            Expect(Step(Up(1, 1)), DragOutcome.None);
        }

        [Test]
        public void TheLaterSourceLiesOnTop_AndAShortPressIsATap()
        {
            Step(Down(1.5f, 1));
            Assert.AreEqual(2, drag.Item);
            Assert.IsFalse(drag.IsDragging);
            Step(Held(1.7f, 1));
            Assert.IsFalse(drag.IsDragging, "a finger that trembles drags nothing");
            Expect(Step(Up(1.7f, 1)), DragOutcome.Tapped, item: 2);
            Assert.AreEqual(-1, drag.Item);
            Expect(Step(At(0.5f, 1, pressed: true, released: true)), DragOutcome.Tapped, item: 1);
        }

        [Test]
        public void MovingFarEnough_Drags_AndReleasingOnATargetDrops()
        {
            Step(Down(0.5f, 1));
            Expect(Step(Held(13, 3)), DragOutcome.None);
            Assert.IsTrue(drag.IsDragging);
            Assert.AreEqual(8, drag.Over, "the later target lies on top");
            // It was picked up half a unit left of its middle and half below.
            Assert.AreEqual(new float2(13.5f, 3.5f), drag.Center);
            Step(Held(18, 3));
            Assert.AreEqual(7, drag.Over);
            Expect(Step(Up(18, 3)), DragOutcome.Dropped, item: 1, target: 7);
            Assert.IsFalse(drag.IsDragging);
            Assert.AreEqual(-1, drag.Over);
        }

        [Test]
        public void ReleasingBesideEveryTarget_Cancels()
        {
            Step(Down(0.5f, 1));
            Step(Held(5, 5));
            Expect(Step(Up(5, 5)), DragOutcome.Cancelled, item: 1);
        }

        [Test]
        public void ADrag_EndsWhenItsItemOrThePointerIsGone_OrWhenAsked()
        {
            Step(Down(0.5f, 1));
            Expect(Step(Held(5, 5), low: false), DragOutcome.Cancelled, item: 1);

            Step(Down(0.5f, 1));
            Expect(Step(At(5, 5)), DragOutcome.Cancelled, item: 1);

            Step(Down(0.5f, 1));
            drag.Cancel();
            Assert.AreEqual(-1, drag.Item);
            Expect(Step(Up(13, 3)), DragOutcome.None);
        }

        [Test]
        public void PointerDrag_RefusesNonsense_AndAllocatesNothing()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new PointerDrag(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PointerDrag(float.NaN));
            drag.Begin(default);
            Assert.Throws<ArgumentOutOfRangeException>(() => drag.Source(-1, Low));
            Assert.Throws<ArgumentOutOfRangeException>(() => drag.Target(-1, Low));
            var down = Down(0.5f, 1);
            var move = Held(13, 3);
            var up = Up(13, 3);
            AllocAssert.Zero(() =>
            {
                Step(down);
                Step(move);
                Step(up);
            });
        }

        [Test]
        public void Rect_ContainsItsInsideAndItsLowerEdges()
        {
            Assert.IsTrue(Low.Contains(new float2(0, 0)));
            Assert.IsTrue(Low.Contains(new float2(1.9f, 2.9f)));
            Assert.IsFalse(Low.Contains(new float2(2, 1)), "two rectangles side by side never both contain a point");
            Assert.IsFalse(Low.Contains(new float2(1, -0.1f)));
        }

        [Test]
        public void UndoHistory_GivesBackWhatWasPushed_NewestFirst()
        {
            var history = new UndoHistory<int2>(3);
            var current = new int2(9, 9);
            Assert.IsFalse(history.TryUndo(ref current));
            Assert.AreEqual(new int2(9, 9), current);
            for (var i = 1; i <= 5; i++) history.Push(i);
            Assert.AreEqual(3, history.Count, "the oldest are forgotten");
            for (var i = 5; i >= 3; i--)
            {
                Assert.IsTrue(history.TryUndo(ref current));
                Assert.AreEqual(new int2(i, i), current);
            }

            Assert.IsFalse(history.TryUndo(ref current));
            history.Push(1);
            history.Clear();
            Assert.AreEqual(0, history.Count);
            Assert.Throws<ArgumentOutOfRangeException>(() => new UndoHistory<int>(0));
            AllocAssert.Zero(() =>
            {
                history.Push(2);
                history.TryUndo(ref current);
            });
        }

        [Test]
        public void BoardGrid_MapsPointsToCellsAndBack()
        {
            var grid = new BoardGrid(new float2(-3, 0), new float2(2, 3), new int2(3, 2));
            Assert.AreEqual(6, grid.Count);
            Assert.IsTrue(grid.TryCell(new float2(0.9f, 3.5f), out var cell));
            Assert.AreEqual(new int2(1, 1), cell);
            Assert.AreEqual(4, grid.Index(cell));
            Assert.AreEqual(cell, grid.Cell(4));
            Assert.AreEqual(new float2(0, 4.5f), grid.Center(cell));
            Assert.AreEqual(new float2(-1, 3), grid.CellRect(cell).Min);
            Assert.AreEqual(new float2(1, 6), grid.CellRect(cell).Max);
            Assert.IsFalse(grid.TryCell(new float2(-3.1f, 1), out _));
            Assert.IsFalse(grid.TryCell(new float2(3, 1), out _));
            Assert.IsFalse(grid.TryCell(new float2(0, float.NaN), out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.Index(new int2(3, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.Cell(6));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BoardGrid(0, new float2(0, 1), 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BoardGrid(0, 1, new int2(1, 0)));
        }

        [Test]
        public void HandLayout_SpreadsCards_AndSqueezesTooMany()
        {
            var center = new float2(1, -4);
            Assert.AreEqual(center, HandLayout.Slot(0, 1, center, 2, 10));
            Assert.AreEqual(new float2(-1, -4), HandLayout.Slot(0, 3, center, 2, 10));
            Assert.AreEqual(new float2(3, -4), HandLayout.Slot(2, 3, center, 2, 10));
            Assert.AreEqual(new float2(-4, -4), HandLayout.Slot(0, 11, center, 2, 10), "no wider than asked");
            Assert.AreEqual(new float2(6, -4), HandLayout.Slot(10, 11, center, 2, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => HandLayout.Slot(3, 3, center, 2, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => HandLayout.Slot(-1, 3, center, 2, 10));
        }
    }
}

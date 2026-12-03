using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class BoardPerfTests
    {
        // Far more cards than a table holds, declared while one is dragged over them.
        [Test, Performance, Category("Performance")]
        public void PointerDrag_10kRects()
        {
            var drag = new PointerDrag();
            var held = new InputState { PointerWorld = 0.5f, Held = RawInput.Bit(InputButton.Pointer) };
            var press = held;
            press.Pressed = held.Held;
            drag.Begin(press);
            drag.Source(0, new Rect2D(0, 1));
            drag.End();
            Action frame = () =>
            {
                drag.Begin(held);
                for (var i = 0; i < 9_000; i++) drag.Source(i, new Rect2D(i, i + 1));
                for (var i = 0; i < 1_000; i++) drag.Target(i, new Rect2D(-i, 1));
                drag.End();
            };
            PerfGate.Measure("board.drag.10k", 1.0, frame, samples: 100);
            Assert.AreEqual(0, drag.Item);
            AllocAssert.Zero(frame);
        }
    }
}

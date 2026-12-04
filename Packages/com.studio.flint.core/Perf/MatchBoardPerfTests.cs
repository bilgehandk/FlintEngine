using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class MatchBoardPerfTests
    {
        // A board far larger than any phone game: one swap, with every cascade that follows it.
        [Test, Performance, Category("Performance")]
        public void Board_Turn32x32()
        {
            using var board = new MatchBoard(new int2(32, 32), 6, 5);
            board.Deal();
            Action turn = () =>
            {
                if (!board.TryFindMove(out var a, out var b)) board.Shuffle();
                else board.TrySwap(a, b);
                while (board.FindMatches() > 0)
                {
                    board.Clear();
                    board.Collapse();
                }
            };
            PerfGate.Measure("board.match.turn.32x32", 2.0, turn, samples: 100);
        }
    }
}

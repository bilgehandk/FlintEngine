using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class MatchBoardTests
    {
        // Rows are written top first, as they look; '.' is empty and '#' a wall.
        private static MatchBoard Board(params string[] rows)
        {
            var board = new MatchBoard(new int2(rows[0].Length, rows.Length), 5, 1);
            for (var y = 0; y < rows.Length; y++)
            for (var x = 0; x < rows[0].Length; x++)
            {
                var c = rows[rows.Length - 1 - y][x];
                board[new int2(x, y)] = c == '.' ? (byte)0 : c == '#' ? MatchBoard.Wall : (byte)(c - '0');
            }

            return board;
        }

        private static string[] Picture(MatchBoard board)
        {
            var rows = new string[board.Size.y];
            for (var y = 0; y < board.Size.y; y++)
            {
                var row = new char[board.Size.x];
                for (var x = 0; x < board.Size.x; x++)
                {
                    var kind = board[new int2(x, y)];
                    row[x] = kind == 0 ? '.' : kind == MatchBoard.Wall ? '#' : (char)('0' + kind);
                }

                rows[board.Size.y - 1 - y] = new string(row);
            }

            return rows;
        }

        [Test]
        public void ThreeInARow_MatchAcrossAndUp_ButNotThroughWallsOrEmptiness()
        {
            using var board = Board(
                "11#1.",
                "22234",
                "34134",
                "...34");

            Assert.AreEqual(3, board.FindMatches());

            Assert.AreEqual(9, board.MatchedCount);
            Assert.IsTrue(board.IsMatched(new int2(0, 2)));
            Assert.IsTrue(board.IsMatched(new int2(3, 0)));
            Assert.IsFalse(board.IsMatched(new int2(0, 3)));
        }

        [TestCase(MatchShape.Three, "111", "232", "323")]
        [TestCase(MatchShape.Four, "1111", "2323", "3232")]
        [TestCase(MatchShape.Five, "11111", "23232", "32323")]
        [TestCase(MatchShape.Corner, "111", "123", "132")]
        [TestCase(MatchShape.Corner, "111", "213", "312")]
        public void TheShapeOfAGroup_IsNamed(MatchShape shape, params string[] rows)
        {
            using var board = Board(rows);

            Assert.AreEqual(1, board.FindMatches());

            Assert.AreEqual(shape, board.Group(0).Shape);
            Assert.AreEqual(1, board.Group(0).Kind);
            Assert.AreEqual(rows.Length - 1, board.Group(0).Pivot.y, "the pivot lies in the matched row");
        }

        [Test]
        public void TheCellsOfAGroup_CanBeRead_AndACornerPivotsWhereItsArmsMeet()
        {
            using var board = Board("232", "323", "111");
            board[new int2(1, 1)] = 1;
            board[new int2(1, 2)] = 1;

            Assert.AreEqual(1, board.FindMatches());

            var group = board.Group(0);
            Assert.AreEqual(5, group.Count);
            Assert.AreEqual(new int2(1, 0), group.Pivot);
            for (var i = 0; i < group.Count; i++) Assert.AreEqual(1, board[board.MatchedCell(group.First + i)]);
        }

        [Test]
        public void ASwap_CountsOnlyBetweenNeighboursThatMakeAMatch()
        {
            using var board = Board(
                "12#4",
                "2132",
                "1344");

            Assert.IsFalse(board.CanSwap(new int2(0, 0), new int2(2, 0)), "not neighbours");
            Assert.IsFalse(board.CanSwap(new int2(2, 2), new int2(3, 2)), "a wall stays");
            Assert.IsFalse(board.CanSwap(new int2(0, 0), new int2(1, 0)), "makes nothing");
            Assert.IsFalse(board.TrySwap(new int2(0, 0), new int2(1, 0)));
            Assert.IsFalse(board.CanSwap(new int2(0, 0), new int2(-1, 0)));
            var before = Picture(board);

            Assert.IsTrue(board.CanSwap(new int2(0, 1), new int2(1, 1)));
            CollectionAssert.AreEqual(before, Picture(board), "asking changes nothing");
            Assert.IsTrue(board.TrySwap(new int2(0, 1), new int2(1, 1)));
            Assert.AreEqual(1, board.FindMatches());
        }

        [Test]
        public void ClearingAndCollapsing_DropsWhatIsAbove_AndRefillsFromTheTop()
        {
            using var board = Board(
                "45",
                "23",
                "11",
                "15",
                "14");
            board[new int2(1, 2)] = 2;
            Assert.AreEqual(1, board.FindMatches());

            Assert.AreEqual(3, board.Clear());
            var falls = board.Collapse();

            Assert.AreEqual(2, board[new int2(0, 0)]);
            Assert.AreEqual(4, board[new int2(0, 1)]);
            Assert.AreEqual(5, falls, "two that drop and three new ones");
            Assert.AreEqual(new int2(0, 3), board.Fall(0).From);
            Assert.AreEqual(new int2(0, 0), board.Fall(0).To);
            Assert.IsFalse(board.Fall(0).Spawned);
            Assert.IsTrue(board.Fall(4).Spawned);
            Assert.AreEqual(new int2(0, 7), board.Fall(4).From, "new tiles queue above the board");
            for (var y = 0; y < 5; y++) Assert.That(board[new int2(0, y)], Is.InRange(1, 5));
        }

        [Test]
        public void AWall_HoldsWhatIsAboveIt_AndEachStretchRefillsFromItsOwnTop()
        {
            using var board = Board("3", ".", "#", "2", ".");

            board.Collapse();

            Assert.AreEqual(2, board[new int2(0, 0)]);
            Assert.AreEqual(3, board[new int2(0, 3)]);
            Assert.AreEqual(MatchBoard.Wall, board[new int2(0, 2)]);
            Assert.That(board[new int2(0, 1)], Is.InRange(1, 5));
            Assert.That(board[new int2(0, 4)], Is.InRange(1, 5));
        }

        [Test]
        public void Dealing_GivesNoMatchAtTheStart_AndAtLeastOneMove()
        {
            for (ulong seed = 0; seed < 20; seed++)
            {
                using var board = new MatchBoard(new int2(8, 8), 4, seed);

                Assert.IsTrue(board.Deal());

                Assert.AreEqual(0, board.FindMatches(), "seed " + seed);
                Assert.IsTrue(board.TryFindMove(out var a, out var b));
                Assert.IsTrue(board.CanSwap(a, b));
            }
        }

        [Test]
        public void TheSameSeed_DealsTheSameBoard()
        {
            using var one = new MatchBoard(new int2(6, 6), 5, 42);
            using var other = new MatchBoard(new int2(6, 6), 5, 42);
            one.Deal();
            other.Deal();

            CollectionAssert.AreEqual(Picture(one), Picture(other));
        }

        [Test]
        public void Shuffling_KeepsTheTiles_AndLeavesAMoveWithoutAMatch()
        {
            using var board = Board("1122", "3344", "1122", "3344");
            Assert.IsFalse(board.TryFindMove(out _, out _));

            Assert.IsTrue(board.Shuffle());

            Assert.AreEqual(0, board.FindMatches());
            Assert.IsTrue(board.TryFindMove(out _, out _));
            var tiles = string.Concat(Picture(board)).ToCharArray();
            Array.Sort(tiles);
            Assert.AreEqual("1111222233334444", new string(tiles));
        }

        [Test]
        public void Shuffling_ABoardThatCannotHaveAMove_SaysSo_AndChangesNothing()
        {
            using var board = Board("12", "34");

            Assert.IsFalse(board.Shuffle());

            CollectionAssert.AreEqual(new[] { "12", "34" }, Picture(board));
        }

        [Test]
        public void Arguments_AreChecked()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new MatchBoard(new int2(0, 3), 4, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MatchBoard(new int2(3, 3), 2, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MatchBoard(new int2(3, 3), 255, 1));
            using var board = new MatchBoard(new int2(3, 3), 4, 1);
            Assert.Throws<ArgumentOutOfRangeException>(() => board[new int2(3, 0)] = 1);
            Assert.Throws<ArgumentOutOfRangeException>(() => board.Group(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => board.Fall(0));
        }

        [Test]
        public void ATurn_DoesNotAllocate()
        {
            using var board = new MatchBoard(new int2(9, 9), 5, 3);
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
            turn();

            AllocAssert.Zero(turn);
        }
    }
}

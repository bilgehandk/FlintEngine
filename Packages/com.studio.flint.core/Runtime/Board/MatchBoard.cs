using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>The form of a group of matched tiles, which games usually reward differently.</summary>
    public enum MatchShape
    {
        /// <summary>Three in a line.</summary>
        Three,
        /// <summary>Four in a line.</summary>
        Four,
        /// <summary>Five or more in a line.</summary>
        Five,
        /// <summary>A line across and a line up that share a tile, such as an L or a T.</summary>
        Corner,
    }

    /// <summary>Tiles of one kind that matched together.</summary>
    public struct MatchGroup
    {
        /// <summary>Index of the group's first cell, see <see cref="MatchBoard.MatchedCell"/>.</summary>
        public int First;
        /// <summary>Number of cells.</summary>
        public int Count;
        /// <summary>The cell a special tile would appear on: where lines meet, else the middle of the line.</summary>
        public int2 Pivot;
        /// <summary>Its form.</summary>
        public MatchShape Shape;
        /// <summary>The kind of its tiles.</summary>
        public byte Kind;
    }

    /// <summary>A tile that moved down, or a new one that came in, when the board collapsed.</summary>
    public struct BoardFall
    {
        /// <summary>Where it was; above the top of its stretch for a new tile.</summary>
        public int2 From;
        /// <summary>Where it is now.</summary>
        public int2 To;
        /// <summary>Its kind.</summary>
        public byte Kind;
        /// <summary>Whether it is new.</summary>
        public bool Spawned;
    }

    /// <summary>
    /// The rules of a match three board: tiles of a few kinds on a grid whose row zero is at the bottom. It holds no
    /// entities and draws nothing; the game shows what <see cref="Fall"/> and <see cref="Group"/> tell. Nothing
    /// allocates after it is made.
    /// </summary>
    public sealed class MatchBoard : IDisposable
    {
        /// <summary>A cell without a tile.</summary>
        public const byte Empty = 0;
        /// <summary>A cell no tile can be in, which also holds up the tiles above.</summary>
        public const byte Wall = 255;
        private const int Attempts = 200;

        private NativeArray<byte> cells;
        private NativeArray<byte> saved;
        private NativeArray<byte> lines;
        private NativeArray<int> parent;
        private NativeArray<int> slot;
        private NativeArray<int> matched;
        private NativeList<MatchGroup> groups;
        private NativeList<BoardFall> falls;
        private FlintRandom random;
        private int matchedCount;

        private const byte Across = 1, Up = 2, LongFour = 4, LongFive = 8, Middle = 16;

        /// <summary>
        /// An empty board of <paramref name="size"/> cells with tiles of kinds 1 to <paramref name="kinds"/>; the same
        /// seed gives the same tiles.
        /// </summary>
        public MatchBoard(int2 size, int kinds, ulong seed)
        {
            if (!math.all(size > 0)) throw new ArgumentOutOfRangeException(nameof(size));
            if (kinds < 3 || kinds >= Wall) throw new ArgumentOutOfRangeException(nameof(kinds));
            Size = size;
            Kinds = kinds;
            random = new FlintRandom(seed);
            var count = size.x * size.y;
            cells = new NativeArray<byte>(count, Allocator.Persistent);
            saved = new NativeArray<byte>(count, Allocator.Persistent);
            lines = new NativeArray<byte>(count, Allocator.Persistent);
            parent = new NativeArray<int>(count, Allocator.Persistent);
            slot = new NativeArray<int>(count, Allocator.Persistent);
            matched = new NativeArray<int>(count, Allocator.Persistent);
            groups = new NativeList<MatchGroup>(count / 3 + 1, Allocator.Persistent);
            falls = new NativeList<BoardFall>(count, Allocator.Persistent);
        }

        /// <summary>Columns and rows.</summary>
        public int2 Size { get; }
        /// <summary>Number of tile kinds.</summary>
        public int Kinds { get; }
        /// <summary>Number of matched cells found by the latest <see cref="FindMatches"/>.</summary>
        public int MatchedCount => matchedCount;

        /// <summary>The kind in a cell, <see cref="Empty"/> or <see cref="Wall"/>.</summary>
        public byte this[int2 at]
        {
            get => cells[Index(at)];
            set
            {
                if (value != Wall && value > Kinds) throw new ArgumentOutOfRangeException(nameof(value));
                cells[Index(at)] = value;
            }
        }

        /// <summary>Fills every cell but the walls at random so that nothing matches yet.</summary>
        public void Fill()
        {
            var width = Size.x;
            for (var i = 0; i < cells.Length; i++)
            {
                if (cells[i] == Wall) continue;
                var x = i % width;
                // The kinds that would complete a line with the two to the left or the two below.
                var left = x >= 2 && cells[i - 1] == cells[i - 2] ? cells[i - 1] : Empty;
                var below = i >= 2 * width && cells[i - width] == cells[i - 2 * width] ? cells[i - width] : Empty;
                byte kind;
                do kind = Random();
                while (kind == left || kind == below);
                cells[i] = kind;
            }

            Forget();
        }

        /// <summary>
        /// Fills the board until it has at least one move; false when it never does, as on a board too small for one.
        /// </summary>
        public bool Deal()
        {
            for (var attempt = 0; attempt < Attempts; attempt++)
            {
                Fill();
                if (TryFindMove(out _, out _)) return true;
            }

            return false;
        }

        /// <summary>Finds every line of three or more and joins the lines that share a tile; returns the number of groups.</summary>
        public int FindMatches()
        {
            Forget();
            for (var i = 0; i < cells.Length; i++) parent[i] = i;
            for (var y = 0; y < Size.y; y++) Scan(y * Size.x, 1, Size.x, Across);
            for (var x = 0; x < Size.x; x++) Scan(x, Size.x, Size.y, Up);

            // One group per root, in the order of its first cell.
            for (var i = 0; i < cells.Length; i++) slot[i] = -1;
            for (var i = 0; i < cells.Length; i++)
            {
                if (lines[i] == 0) continue;
                var root = Root(i);
                if (slot[root] < 0)
                {
                    slot[root] = groups.Length;
                    groups.Add(new MatchGroup { Kind = cells[i] });
                }

                var group = groups[slot[root]];
                group.Count++;
                groups[slot[root]] = group;
            }

            for (var g = 0; g < groups.Length; g++)
            {
                var group = groups[g];
                group.First = matchedCount;
                matchedCount += group.Count;
                group.Count = 0;
                groups[g] = group;
            }

            for (var i = 0; i < cells.Length; i++)
            {
                if (lines[i] == 0) continue;
                var g = slot[Root(i)];
                var group = groups[g];
                matched[group.First + group.Count++] = i;
                groups[g] = group;
            }

            for (var g = 0; g < groups.Length; g++) groups[g] = Describe(groups[g]);
            return groups.Length;
        }

        /// <summary>A group found by the latest <see cref="FindMatches"/>.</summary>
        public MatchGroup Group(int index) =>
            (uint)index < (uint)groups.Length ? groups[index] : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>A matched cell, by its place in the list the groups point into.</summary>
        public int2 MatchedCell(int index) =>
            (uint)index < (uint)matchedCount ? Cell(matched[index]) : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>Whether the latest <see cref="FindMatches"/> found the cell in a line.</summary>
        public bool IsMatched(int2 at) => lines[Index(at)] != 0;

        /// <summary>Empties the matched cells and returns how many there were.</summary>
        public int Clear()
        {
            var count = matchedCount;
            for (var i = 0; i < count; i++) cells[matched[i]] = Empty;
            Forget();
            return count;
        }

        /// <summary>
        /// Lets every tile drop onto what is below and brings new ones in from the top of each stretch between walls.
        /// Returns the number of falls, column by column from the left, each from the bottom up.
        /// </summary>
        public int Collapse()
        {
            falls.Clear();
            Forget();
            for (var x = 0; x < Size.x; x++)
            {
                var start = 0;
                for (var y = 0; y <= Size.y; y++)
                {
                    if (y < Size.y && cells[y * Size.x + x] != Wall) continue;
                    Settle(x, start, y);
                    start = y + 1;
                }
            }

            return falls.Length;
        }

        /// <summary>A fall of the latest <see cref="Collapse"/>.</summary>
        public BoardFall Fall(int index) =>
            (uint)index < (uint)falls.Length ? falls[index] : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>Whether two cells are neighbouring tiles whose exchange makes a line.</summary>
        public bool CanSwap(int2 a, int2 b)
        {
            if (!Inside(a) || !Inside(b) || math.csum(math.abs(a - b)) != 1) return false;
            var i = a.y * Size.x + a.x;
            var j = b.y * Size.x + b.x;
            var first = cells[i];
            var second = cells[j];
            if (first == Empty || first == Wall || second == Empty || second == Wall || first == second) return false;
            cells[i] = second;
            cells[j] = first;
            var made = InLine(a) || InLine(b);
            cells[i] = first;
            cells[j] = second;
            return made;
        }

        /// <summary>Exchanges two tiles when that makes a line; false otherwise, and nothing moves.</summary>
        public bool TrySwap(int2 a, int2 b)
        {
            if (!CanSwap(a, b)) return false;
            var i = Index(a);
            var j = Index(b);
            var first = cells[i];
            cells[i] = cells[j];
            cells[j] = first;
            Forget();
            return true;
        }

        /// <summary>Looks for an exchange that makes a line, for hints and to notice that a board is stuck.</summary>
        public bool TryFindMove(out int2 a, out int2 b)
        {
            for (var y = 0; y < Size.y; y++)
            for (var x = 0; x < Size.x; x++)
            {
                a = new int2(x, y);
                b = a + new int2(1, 0);
                if (CanSwap(a, b)) return true;
                b = a + new int2(0, 1);
                if (CanSwap(a, b)) return true;
            }

            a = b = default;
            return false;
        }

        /// <summary>
        /// Mixes the tiles until nothing matches and there is a move; false when no order tried has that, and then
        /// nothing changed.
        /// </summary>
        public bool Shuffle()
        {
            saved.CopyFrom(cells);
            // The slots that hold a tile.
            var count = 0;
            for (var i = 0; i < cells.Length; i++)
                if (cells[i] != Empty && cells[i] != Wall)
                    slot[count++] = i;
            for (var attempt = 0; attempt < Attempts; attempt++)
            {
                for (var i = count - 1; i > 0; i--)
                {
                    var other = random.NextInt(0, i + 1);
                    var kind = cells[slot[i]];
                    cells[slot[i]] = cells[slot[other]];
                    cells[slot[other]] = kind;
                }

                if (!AnyLine() && TryFindMove(out _, out _))
                {
                    Forget();
                    return true;
                }
            }

            cells.CopyFrom(saved);
            Forget();
            return false;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (!cells.IsCreated) return;
            cells.Dispose();
            saved.Dispose();
            lines.Dispose();
            parent.Dispose();
            slot.Dispose();
            matched.Dispose();
            groups.Dispose();
            falls.Dispose();
        }

        private bool Inside(int2 at) => math.all(at >= 0 & at < Size);

        private int Index(int2 at) => Inside(at) ? at.y * Size.x + at.x : throw new ArgumentOutOfRangeException(nameof(at));

        private int2 Cell(int index) => new int2(index % Size.x, index / Size.x);

        private byte Random() => (byte)random.NextInt(1, Kinds + 1);

        private void Forget()
        {
            for (var i = 0; i < matchedCount; i++) lines[matched[i]] = 0;
            matchedCount = 0;
            groups.Clear();
        }

        // Marks the lines of one row or column and joins their cells.
        private void Scan(int first, int stride, int length, byte direction)
        {
            var run = 1;
            for (var n = 1; n <= length; n++)
            {
                var at = first + n * stride;
                var kind = cells[at - stride];
                if (n < length && cells[at] == kind && kind != Empty && kind != Wall)
                {
                    run++;
                    continue;
                }

                if (run >= 3)
                {
                    var length4 = run >= 5 ? LongFive : run == 4 ? LongFour : (byte)0;
                    for (var k = 0; k < run; k++)
                    {
                        var cell = at - (run - k) * stride;
                        lines[cell] |= (byte)(direction | length4 | (k == run / 2 ? Middle : 0));
                        Join(cell, at - stride);
                    }
                }

                run = 1;
            }
        }

        private int Root(int cell)
        {
            while (parent[cell] != cell)
            {
                parent[cell] = parent[parent[cell]];
                cell = parent[cell];
            }

            return cell;
        }

        private void Join(int a, int b) => parent[Root(a)] = Root(b);

        private MatchGroup Describe(MatchGroup group)
        {
            var seen = 0;
            var crossing = -1;
            var middle = -1;
            for (var i = group.First; i < group.First + group.Count; i++)
            {
                var flags = lines[matched[i]];
                seen |= flags;
                if ((flags & (Across | Up)) == (Across | Up) && crossing < 0) crossing = matched[i];
                if ((flags & Middle) != 0 && middle < 0) middle = matched[i];
            }

            group.Shape = (seen & LongFive) != 0 ? MatchShape.Five
                : (seen & (Across | Up)) == (Across | Up) ? MatchShape.Corner
                : (seen & LongFour) != 0 ? MatchShape.Four : MatchShape.Three;
            group.Pivot = Cell(crossing >= 0 ? crossing : middle);
            return group;
        }

        private bool InLine(int2 at) => Run(at, new int2(1, 0)) >= 3 || Run(at, new int2(0, 1)) >= 3;

        private int Run(int2 at, int2 step)
        {
            var kind = cells[at.y * Size.x + at.x];
            var length = 1;
            for (var sign = -1; sign <= 1; sign += 2)
            for (var next = at + sign * step; Inside(next) && cells[next.y * Size.x + next.x] == kind; next += sign * step)
                length++;
            return length;
        }

        private bool AnyLine()
        {
            var width = Size.x;
            for (var i = 0; i < cells.Length; i++)
            {
                var kind = cells[i];
                if (kind == Empty || kind == Wall) continue;
                if (i % width >= 2 && cells[i - 1] == kind && cells[i - 2] == kind) return true;
                if (i >= 2 * width && cells[i - width] == kind && cells[i - 2 * width] == kind) return true;
            }

            return false;
        }

        // The cells of one column from start up to, not including, end.
        private void Settle(int x, int start, int end)
        {
            var to = start;
            for (var y = start; y < end; y++)
            {
                var kind = cells[y * Size.x + x];
                if (kind == Empty) continue;
                if (y != to)
                {
                    cells[to * Size.x + x] = kind;
                    cells[y * Size.x + x] = Empty;
                    falls.Add(new BoardFall { From = new int2(x, y), To = new int2(x, to), Kind = kind });
                }

                to++;
            }

            var missing = end - to;
            for (; to < end; to++)
            {
                var kind = Random();
                cells[to * Size.x + x] = kind;
                falls.Add(new BoardFall { From = new int2(x, to + missing), To = new int2(x, to), Kind = kind, Spawned = true });
            }
        }
    }
}

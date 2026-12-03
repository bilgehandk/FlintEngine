using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// Shortest ways over the free tiles of a map, one step up, down, left or right at a time (A*). The memory for the
    /// largest map is taken once; the path found stays until the next search.
    /// </summary>
    public sealed unsafe class PathFinder : IDisposable
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.PathFinder");

        private readonly int capacity;
        private SearchState* state;
        private int2 size;

        /// <summary>Room for maps of up to <paramref name="maxCells"/> tiles.</summary>
        public PathFinder(int maxCells)
        {
            if (maxCells < 1 || maxCells > TileMapAsset.MaxCells) throw new ArgumentOutOfRangeException(nameof(maxCells));
            capacity = maxCells;
            state = (SearchState*)Allocate(sizeof(SearchState));
            *state = new SearchState
            {
                Cost = (int*)Allocate(maxCells * sizeof(int)),
                From = (int*)Allocate(maxCells * sizeof(int)),
                Seen = (int*)Allocate(maxCells * sizeof(int)),
                // A cell enters the heap at most once for each of its four neighbours.
                Heap = (Open*)Allocate((4L * maxCells + 1) * sizeof(Open)),
                Path = (int*)Allocate(maxCells * sizeof(int)),
            };
        }

        /// <summary>Steps of the path of the last search; zero when none was found or the goal was the start.</summary>
        public int Count { get; private set; }

        /// <summary>The cell after step <paramref name="index"/> + 1: the first one is next to the start, the last the goal.</summary>
        public int2 this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                var cell = state->Path[Count - 1 - index];
                return new int2(cell % size.x, cell / size.x);
            }
        }

        /// <summary>
        /// Searches a way between two cells of a map. False when the goal is solid, either end is outside the map or
        /// walls separate them. The start itself may be solid, so that whoever got stuck in a wall can leave it.
        /// </summary>
        public bool TryFind(in TilemapView map, int2 from, int2 to)
        {
            if (state == null) throw new ObjectDisposedException(nameof(PathFinder));
            size = map.Size;
            if ((long)size.x * size.y > capacity) throw new ArgumentException($"The map has more than {capacity} tiles.", nameof(map));
            Count = 0;
            if (math.any(from < 0 | from >= size) || math.any(to < 0 | to >= size) || map.IsSolid(to)) return false;
            // A new number marks the cells of this search, so nothing has to be cleared.
            if (state->Search == int.MaxValue / 2)
            {
                UnsafeUtility.MemClear(state->Seen, capacity * sizeof(int));
                state->Search = 0;
            }

            state->Search++;
            using (Marker.Auto())
                new SearchJob { Map = map, State = state, Start = from, Goal = to }.Run();
            Count = math.max(state->Length, 0);
            return state->Length >= 0;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (state == null) return;
            UnsafeUtility.Free(state->Cost, Allocator.Persistent);
            UnsafeUtility.Free(state->From, Allocator.Persistent);
            UnsafeUtility.Free(state->Seen, Allocator.Persistent);
            UnsafeUtility.Free(state->Heap, Allocator.Persistent);
            UnsafeUtility.Free(state->Path, Allocator.Persistent);
            UnsafeUtility.Free(state, Allocator.Persistent);
            state = null;
            Count = 0;
        }

        private static void* Allocate(long bytes)
        {
            var memory = UnsafeUtility.Malloc(bytes, 8, Allocator.Persistent);
            UnsafeUtility.MemClear(memory, bytes);
            return memory;
        }

        private struct Open
        {
            // The estimated length of the way through the cell, then what is left of it: of equals the nearer first.
            public long Key;
            public int Cell;
        }

        private struct SearchState
        {
            public int* Cost;
            public int* From;
            // Twice the search that reached a cell, plus one once its cost is final.
            public int* Seen;
            public Open* Heap;
            public int* Path;
            public int Search;
            public int Length;
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct SearchJob : IJob
        {
            public TilemapView Map;
            [NativeDisableUnsafePtrRestriction] public SearchState* State;
            public int2 Start;
            public int2 Goal;

            public void Execute()
            {
                var width = Map.Size.x;
                var start = Start.y * width + Start.x;
                var goal = Goal.y * width + Goal.x;
                var reached = State->Search * 2;
                var done = reached + 1;
                var count = 0;
                State->Length = -1;
                State->Cost[start] = 0;
                State->Seen[start] = reached;
                Push(ref count, start, 0, Distance(Start));
                while (count > 0)
                {
                    var cell = Pop(ref count);
                    if (State->Seen[cell] == done) continue;
                    State->Seen[cell] = done;
                    if (cell == goal)
                    {
                        var length = 0;
                        for (var at = goal; at != start; at = State->From[at]) State->Path[length++] = at;
                        State->Length = length;
                        return;
                    }

                    var here = new int2(cell % width, cell / width);
                    var cost = State->Cost[cell] + 1;
                    for (var side = 0; side < 4; side++)
                    {
                        var next = here + new int2(side == 0 ? 1 : side == 1 ? -1 : 0, side == 2 ? 1 : side == 3 ? -1 : 0);
                        if (math.any(next < 0 | next >= Map.Size) || Map.IsSolid(next)) continue;
                        var index = next.y * width + next.x;
                        var seen = State->Seen[index];
                        if (seen == done || seen == reached && State->Cost[index] <= cost) continue;
                        State->Seen[index] = reached;
                        State->Cost[index] = cost;
                        State->From[index] = cell;
                        var left = Distance(next);
                        Push(ref count, index, cost + left, left);
                    }
                }
            }

            private int Distance(int2 cell) => math.csum(math.abs(Goal - cell));

            private void Push(ref int count, int cell, int total, int left)
            {
                var key = (long)total << 32 | (uint)left;
                var at = count++;
                while (at > 0)
                {
                    var parent = (at - 1) / 2;
                    if (State->Heap[parent].Key <= key) break;
                    State->Heap[at] = State->Heap[parent];
                    at = parent;
                }

                State->Heap[at] = new Open { Key = key, Cell = cell };
            }

            private int Pop(ref int count)
            {
                var top = State->Heap[0].Cell;
                var last = State->Heap[--count];
                var at = 0;
                while (true)
                {
                    var child = at * 2 + 1;
                    if (child >= count) break;
                    if (child + 1 < count && State->Heap[child + 1].Key < State->Heap[child].Key) child++;
                    if (State->Heap[child].Key >= last.Key) break;
                    State->Heap[at] = State->Heap[child];
                    at = child;
                }

                State->Heap[at] = last;
                return top;
            }
        }
    }
}

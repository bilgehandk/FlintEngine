using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    internal struct CollisionBody
    {
        public float2 Center;
        public float2 Half;
        public int2 FirstCell;
        public int2 LastCell;
        public Entity Entity;
        public uint Layers;
        public uint Mask;
        public ColliderShape Shape;
        /// <summary>Covers too many cells for the grid and is tested against everything.</summary>
        public bool Large;
    }

    internal struct CellEntry
    {
        public int2 Cell;
        public int Body;
    }

    internal struct CollisionState
    {
        public UnsafeList<CollisionBody> Bodies;
        public UnsafeList<CellEntry> Entries;
        /// <summary>The entries grouped by bucket, bodies ascending inside each bucket.</summary>
        public UnsafeList<CellEntry> Sorted;
        /// <summary>Start of each bucket in <see cref="Sorted"/>, plus the end of the last one.</summary>
        public UnsafeList<int> Starts;
        public UnsafeList<int> Large;
        public UnsafeList<Contact2D> Contacts;
        public float FixedCellSize;
        public float CellSize;
        public int Growths;

        public CollisionState(int bodies, int contacts, float cellSize)
        {
            // Bodies no larger than a cell cover at most four cells.
            var entries = (int)math.min(4L * math.max(bodies, 1), 1 << 28);
            Bodies = new UnsafeList<CollisionBody>(math.max(bodies, 1), Allocator.Persistent);
            Entries = new UnsafeList<CellEntry>(entries, Allocator.Persistent);
            Sorted = new UnsafeList<CellEntry>(entries, Allocator.Persistent);
            Starts = new UnsafeList<int>(math.ceilpow2(entries) + 1, Allocator.Persistent);
            Large = new UnsafeList<int>(16, Allocator.Persistent);
            Contacts = new UnsafeList<Contact2D>(math.max(contacts, 1), Allocator.Persistent);
            FixedCellSize = cellSize;
            CellSize = cellSize;
            Growths = 0;
        }

        public void Dispose()
        {
            Bodies.Dispose();
            Entries.Dispose();
            Sorted.Dispose();
            Starts.Dispose();
            Large.Dispose();
            Contacts.Dispose();
        }
    }

    /// <summary>
    /// Gathers the valid bodies, files each one under the grid cells it covers, groups the entries by hashed cell and
    /// tests the pairs that share a cell. A pair that shares several cells is tested only in the cell that holds the
    /// lower left corner of the intersection of the two bounding boxes.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct DetectCollisionsJob : IJob
    {
        /// <summary>Most cells a body may cover before it leaves the grid.</summary>
        private const int MaxCellsPerBody = 16;
        // Far beyond any playable coordinate; keeps the conversion to int defined.
        private const float CellLimit = 1e9f;

        public ComponentView<Collider2D> Colliders;
        public ComponentView<Position2D> Positions;
        [NativeDisableUnsafePtrRestriction] public CollisionState* State;

        public void Execute()
        {
            State->Contacts.Clear();
            var extentSum = Gather();
            var count = State->Bodies.Length;
            if (State->FixedCellSize == 0)
                State->CellSize = count == 0 ? 0 : (float)math.clamp(2 * extentSum / count, 1e-6, 1e30);
            if (count < 2) return;
            FileIntoCells();
            GroupByBucket();
            FindContacts();
        }

        // Returns the sum of the larger side of every bounding box.
        private double Gather()
        {
            State->Bodies.Clear();
            var extentSum = 0.0;
            for (var i = 0; i < Colliders.Count; i++)
            {
                var collider = Colliders.Data[i];
                if (collider.Layers == 0 || collider.Mask == 0 || !collider.HasValidSize) continue;
                var entity = Colliders.Entities[i];
                var position = Positions.IndexOf(entity);
                if (position < 0) continue;
                var center = Positions.Data[position].Value + collider.Offset;
                if (!math.all(math.isfinite(center))) continue;

                var half = collider.Extents;
                extentSum += 2.0 * math.cmax(half);
                Add(ref State->Bodies, new CollisionBody
                {
                    Center = center, Half = half, Entity = entity,
                    Layers = collider.Layers, Mask = collider.Mask, Shape = collider.Shape,
                });
            }

            return extentSum;
        }

        private int2 Cell(float2 point) => (int2)math.clamp(math.floor(point / State->CellSize), -CellLimit, CellLimit);

        private void FileIntoCells()
        {
            State->Entries.Clear();
            State->Large.Clear();
            for (var i = 0; i < State->Bodies.Length; i++)
            {
                ref var body = ref State->Bodies.Ptr[i];
                body.FirstCell = Cell(body.Center - body.Half);
                body.LastCell = Cell(body.Center + body.Half);
                var span = body.LastCell - body.FirstCell + 1;
                body.Large = (long)span.x * span.y > MaxCellsPerBody;
                if (body.Large)
                {
                    Add(ref State->Large, i);
                    continue;
                }

                for (var y = body.FirstCell.y; y <= body.LastCell.y; y++)
                for (var x = body.FirstCell.x; x <= body.LastCell.x; x++)
                    Add(ref State->Entries, new CellEntry { Cell = new int2(x, y), Body = i });
            }
        }

        // Counting sort of the entries by bucket.
        private void GroupByBucket()
        {
            var count = State->Entries.Length;
            var buckets = math.ceilpow2(math.max(count, 1));
            Resize(ref State->Starts, buckets + 1);
            Resize(ref State->Sorted, count);
            var starts = State->Starts.Ptr;
            UnsafeUtility.MemClear(starts, (buckets + 1) * sizeof(int));

            for (var e = 0; e < count; e++) starts[Bucket(State->Entries.Ptr[e].Cell, buckets)]++;
            var end = 0;
            for (var b = 0; b < buckets; b++)
            {
                end += starts[b];
                starts[b] = end;
            }

            starts[buckets] = count;
            // Backwards, so that every bucket keeps its bodies in ascending order and ends up pointing at its start.
            for (var e = count - 1; e >= 0; e--)
            {
                var entry = State->Entries.Ptr[e];
                State->Sorted.Ptr[--starts[Bucket(entry.Cell, buckets)]] = entry;
            }
        }

        private static int Bucket(int2 cell, int buckets) => (int)(math.hash(cell) & (uint)(buckets - 1));

        private void FindContacts()
        {
            var bodies = State->Bodies.Ptr;
            var starts = State->Starts.Ptr;
            var sorted = State->Sorted.Ptr;
            var buckets = State->Starts.Length - 1;
            var nextLarge = 0;
            for (var i = 0; i < State->Bodies.Length; i++)
            {
                ref var body = ref bodies[i];
                if (body.Large)
                {
                    for (var j = i + 1; j < State->Bodies.Length; j++) TestPair(body, bodies[j]);
                    continue;
                }

                for (var y = body.FirstCell.y; y <= body.LastCell.y; y++)
                for (var x = body.FirstCell.x; x <= body.LastCell.x; x++)
                {
                    var cell = new int2(x, y);
                    var bucket = Bucket(cell, buckets);
                    // From the end: only the bodies after this one are partners.
                    var first = starts[bucket + 1];
                    while (first > starts[bucket] && sorted[first - 1].Body > i) first--;
                    for (var e = first; e < starts[bucket + 1]; e++)
                    {
                        // Different cells may share a bucket.
                        if (math.any(sorted[e].Cell != cell)) continue;
                        ref var other = ref bodies[sorted[e].Body];
                        if (math.all(math.max(body.FirstCell, other.FirstCell) == cell)) TestPair(body, other);
                    }
                }

                // Large bodies before this one have already tested it.
                while (nextLarge < State->Large.Length && State->Large.Ptr[nextLarge] <= i) nextLarge++;
                for (var l = nextLarge; l < State->Large.Length; l++) TestPair(body, bodies[State->Large.Ptr[l]]);
            }
        }

        private void TestPair(in CollisionBody a, in CollisionBody b)
        {
            if ((a.Mask & b.Layers) == 0 || (b.Mask & a.Layers) == 0) return;
            if (!Overlap2D.Centered(a.Shape, a.Half, a.Center, b.Shape, b.Half, b.Center, out var normal, out var depth)) return;
            Add(ref State->Contacts, new Contact2D { A = a.Entity, B = b.Entity, Normal = normal, Depth = depth });
        }

        private void Add<T>(ref UnsafeList<T> list, in T value) where T : unmanaged
        {
            if (list.Length == list.Capacity) State->Growths++;
            list.Add(value);
        }

        private void Resize<T>(ref UnsafeList<T> list, int length) where T : unmanaged
        {
            if (length > list.Capacity) State->Growths++;
            list.Resize(length, NativeArrayOptions.UninitializedMemory);
        }
    }
}

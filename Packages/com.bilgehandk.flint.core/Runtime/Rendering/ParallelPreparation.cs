using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// Runs the steps of <see cref="PrepareSpritesJob"/> on the job threads. Culling and writing are split into blocks;
    /// every block works in the part of the shared buffers that starts where the block starts, so no two blocks touch the
    /// same memory. What a block leaves over is closed up before the sort, which counts and scatters in blocks as well,
    /// and the batches of the blocks are joined after the writing.
    /// The result is the same, to the byte, as that of the single job.
    /// </summary>
    internal unsafe struct ParallelPreparation
    {
        private const int BlockSize = 1024;
        private const int SortBlockSize = 4096;
        private const int Buckets = 256;

        // Below this the jobs cost more to hand out than they save.
        private const int Threshold = 8192;

        // Visible items, bits of the keys and then batches of each block.
        private int* kept;
        private KeyBits* bits;
        private int* runs;
        // For each block of the sort, how many of its keys have each value of the digit being sorted.
        private int* histograms;

        /// <summary>The bits set in some key and the bits set in every key.</summary>
        private struct KeyBits
        {
            public ulong Any, All;
        }

        /// <summary>
        /// Whether a scene is worth splitting. Sliced and masked sprites make a varying number of quads, so a block cannot
        /// know where to write; those frames stay on one thread.
        /// </summary>
        public static bool Pays(int sprites, bool shapes) => !shapes && sprites >= Threshold && JobsUtility.JobWorkerCount > 0;

        public void Allocate(int capacity)
        {
            var blocks = Blocks(capacity);
            kept = Allocate<int>(blocks);
            bits = Allocate<KeyBits>(blocks);
            runs = Allocate<int>(blocks);
            histograms = Allocate<int>((capacity + SortBlockSize - 1) / SortBlockSize * Buckets);
        }

        public void Free()
        {
            UnsafeUtility.Free(kept, Allocator.Persistent);
            UnsafeUtility.Free(bits, Allocator.Persistent);
            UnsafeUtility.Free(runs, Allocator.Persistent);
            UnsafeUtility.Free(histograms, Allocator.Persistent);
        }

        /// <summary>Prepares a frame of <paramref name="total"/> component and streamed sprites and waits for it.</summary>
        public void Run(in PrepareSpritesJob frame, int total)
        {
            var blocks = Blocks(total);
            new CullJob { Frame = frame, Total = total, Kept = kept, Bits = bits }.Schedule(blocks, 1).Complete();

            // How much is left to sort, and which digits differ at all, decide what is handed out next.
            var count = 0;
            ulong varying = 0;
            new CloseUpJob { Items = frame.Items, Kept = kept, Bits = bits, Blocks = blocks, Count = &count, Varying = &varying }.Run();

            var source = frame.Items;
            var target = frame.Scratch;
            var sortBlocks = (count + SortBlockSize - 1) / SortBlockSize;
            var handle = default(JobHandle);
            for (var shift = 0; shift < 48; shift += 8)
            {
                // A digit shared by every key cannot change the order.
                if (((varying >> shift) & 0xFF) == 0) continue;
                handle = new CountJob { Source = source, Count = count, Shift = shift, Histograms = histograms }
                    .Schedule(sortBlocks, 1, handle);
                handle = new PlaceJob { Histograms = histograms, Blocks = sortBlocks }.Schedule(handle);
                handle = new ScatterJob { Source = source, Target = target, Count = count, Shift = shift, Histograms = histograms }
                    .Schedule(sortBlocks, 1, handle);
                var swap = source;
                source = target;
                target = swap;
            }

            var writeBlocks = Blocks(count);
            new WriteJob { Frame = frame, Sorted = source, Count = count, Runs = runs }.Schedule(writeBlocks, 1, handle).Complete();
            new JoinJob
            {
                Batches = frame.Batches, Runs = runs, Blocks = writeBlocks, Count = count,
                QuadCount = frame.QuadCount, BatchCount = frame.BatchCount,
            }.Run();
        }

        private static T* Allocate<T>(int count) where T : unmanaged =>
            (T*)UnsafeUtility.Malloc((long)count * sizeof(T), UnsafeUtility.AlignOf<T>(), Allocator.Persistent);

        private static int Blocks(int sprites) => (sprites + BlockSize - 1) / BlockSize;

        // Block `b` owns the sprites, then the streamed sprites, from b * BlockSize on.
        [BurstCompile(CompileSynchronously = true)]
        private struct CullJob : IJobParallelFor
        {
            public PrepareSpritesJob Frame;
            public int Total;
            [NativeDisableUnsafePtrRestriction] public int* Kept;
            [NativeDisableUnsafePtrRestriction] public KeyBits* Bits;

            public void Execute(int block)
            {
                var from = block * BlockSize;
                var to = math.min(from + BlockSize, Total);
                var components = Frame.Sprites.Count;
                var items = Frame.Items + from;
                var visible = 0;
                if (from < components)
                    visible = SpriteCulling.Cull(Frame.Sprites, from, math.min(to, components), Frame.Positions, Frame.Previous,
                        Frame.Alpha, Frame.Slices, Frame.Table, Frame.TableCount, Frame.View, items);
                if (to > components)
                {
                    var first = math.max(from - components, 0);
                    visible = SpriteCulling.CullStream(Frame.Stream + first, to - components - first, components + first,
                        Frame.Table, Frame.TableCount, Frame.View, items, visible);
                }

                var seen = new KeyBits { All = ulong.MaxValue };
                for (var i = 0; i < visible; i++)
                {
                    seen.Any |= items[i].Key;
                    seen.All &= items[i].Key;
                }

                Kept[block] = visible;
                Bits[block] = seen;
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct CloseUpJob : IJob
        {
            [NativeDisableUnsafePtrRestriction] public SortItem* Items;
            [NativeDisableUnsafePtrRestriction] public int* Kept;
            [NativeDisableUnsafePtrRestriction] public KeyBits* Bits;
            public int Blocks;
            [NativeDisableUnsafePtrRestriction] public int* Count;
            [NativeDisableUnsafePtrRestriction] public ulong* Varying;

            public void Execute()
            {
                var count = 0;
                var seen = new KeyBits { All = ulong.MaxValue };
                for (var block = 0; block < Blocks; block++)
                {
                    // Moves towards the front only, and keeps the order the sort relies on.
                    if (count != block * BlockSize)
                        UnsafeUtility.MemMove(Items + count, Items + block * BlockSize, (long)Kept[block] * sizeof(SortItem));
                    count += Kept[block];
                    seen.Any |= Bits[block].Any;
                    seen.All &= Bits[block].All;
                }

                *Count = count;
                *Varying = count == 0 ? 0 : seen.Any & ~seen.All;
            }
        }

        // The three steps of one pass of a stable radix sort.
        [BurstCompile(CompileSynchronously = true)]
        private struct CountJob : IJobParallelFor
        {
            [NativeDisableUnsafePtrRestriction] public SortItem* Source;
            public int Count;
            public int Shift;
            [NativeDisableUnsafePtrRestriction] public int* Histograms;

            public void Execute(int block)
            {
                var counts = stackalloc int[Buckets];
                UnsafeUtility.MemClear(counts, Buckets * sizeof(int));
                var to = math.min((block + 1) * SortBlockSize, Count);
                for (var i = block * SortBlockSize; i < to; i++) counts[(int)((Source[i].Key >> Shift) & 0xFF)]++;
                UnsafeUtility.MemCpy(Histograms + block * Buckets, counts, Buckets * sizeof(int));
            }
        }

        // Turns the counts into the place where each block puts its first key of each value.
        [BurstCompile(CompileSynchronously = true)]
        private struct PlaceJob : IJob
        {
            [NativeDisableUnsafePtrRestriction] public int* Histograms;
            public int Blocks;

            public void Execute()
            {
                var offset = 0;
                for (var bucket = 0; bucket < Buckets; bucket++)
                for (var block = 0; block < Blocks; block++)
                {
                    var size = Histograms[block * Buckets + bucket];
                    Histograms[block * Buckets + bucket] = offset;
                    offset += size;
                }
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct ScatterJob : IJobParallelFor
        {
            [NativeDisableUnsafePtrRestriction] public SortItem* Source;
            [NativeDisableUnsafePtrRestriction] public SortItem* Target;
            public int Count;
            public int Shift;
            [NativeDisableUnsafePtrRestriction] public int* Histograms;

            public void Execute(int block)
            {
                var places = stackalloc int[Buckets];
                UnsafeUtility.MemCpy(places, Histograms + block * Buckets, Buckets * sizeof(int));
                var to = math.min((block + 1) * SortBlockSize, Count);
                for (var i = block * SortBlockSize; i < to; i++) Target[places[(int)((Source[i].Key >> Shift) & 0xFF)]++] = Source[i];
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct WriteJob : IJobParallelFor
        {
            public PrepareSpritesJob Frame;
            [NativeDisableUnsafePtrRestriction] public SortItem* Sorted;
            public int Count;
            [NativeDisableUnsafePtrRestriction] public int* Runs;

            public void Execute(int block)
            {
                var from = block * BlockSize;
                // A block has at most one batch for each of its quads.
                var frame = Frame;
                frame.Batches += from;
                var to = math.min(from + BlockSize, Count);
                int written;
                if (frame.Records != null) frame.Write(Sorted, from, to, false, true, out _, out written);
                else frame.Write(Sorted, from, to, false, false, out _, out written);
                Runs[block] = written;
            }
        }

        // A run of one page that crosses a block was started again there; the two halves become one batch.
        [BurstCompile(CompileSynchronously = true)]
        private struct JoinJob : IJob
        {
            [NativeDisableUnsafePtrRestriction] public SpriteBatch* Batches;
            [NativeDisableUnsafePtrRestriction] public int* Runs;
            public int Blocks;
            public int Count;
            [NativeDisableUnsafePtrRestriction] public int* QuadCount;
            [NativeDisableUnsafePtrRestriction] public int* BatchCount;

            public void Execute()
            {
                var joined = 0;
                for (var block = 0; block < Blocks; block++)
                for (var run = 0; run < Runs[block]; run++)
                {
                    var next = Batches[block * BlockSize + run];
                    if (joined > 0 && Batches[joined - 1].Page == next.Page && Batches[joined - 1].Chunk == next.Chunk)
                        Batches[joined - 1].QuadCount += next.QuadCount;
                    else Batches[joined++] = next;
                }

                *QuadCount = Count;
                *BatchCount = joined;
            }
        }
    }
}

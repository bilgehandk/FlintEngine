using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>Turns sprite components into culled, sorted quad vertices without touching the engine.</summary>
    public sealed unsafe class SpriteRenderQueue : IDisposable
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Render.Prepare");

        private SortItem* items;
        private SortItem* scratch;
        private SpriteVertex* vertices;
        // Made when records are first asked for.
        private SpriteInstance2D* records;
        private int* quadCount;
        private int* batchCount;
        private SpriteBatch* batches;
        private ParallelPreparation parallel;
        private int capacity;
        private int growthCount;
        private Rect2D view;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        private AtomicSafetyHandle safety;
#endif

        /// <summary>Preallocates room for <paramref name="capacity"/> sprites.</summary>
        public SpriteRenderQueue(int capacity)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            quadCount = Allocate<int>(1);
            *quadCount = 0;
            batchCount = Allocate<int>(1);
            *batchCount = 0;
            Reserve(Math.Max(capacity, 1));
        }

        /// <summary>The tilts of the component sprites, or null, the default, when nothing is tilted.</summary>
        public ComponentStore<Tilt2D> Tilts { get; set; }
        /// <summary>The far sides of tilted sprites, or null, the default, when none has one.</summary>
        public ComponentStore<Back2D> Backs { get; set; }

        /// <summary>The component sprites that are nine sliced, or null, the default, when none is.</summary>
        public ComponentStore<Sliced2D> Slices { get; set; }
        /// <summary>The masks, or null, the default; without it masked sprites are not drawn.</summary>
        public ComponentStore<Mask2D> Masks { get; set; }
        /// <summary>The component sprites that only show inside a mask, or null, the default, when none does.</summary>
        public ComponentStore<Masked2D> Masked { get; set; }

        /// <summary>The table of the last preparation, which the records of <see cref="Instances"/> index into.</summary>
        public SpriteTable Table { get; private set; }

        /// <summary>
        /// Ask for one <see cref="SpriteInstance2D"/> per visible sprite instead of four vertices. A frame that cannot be
        /// told that way, because something in it is sliced, masked or a part of a picture, is written as vertices.
        /// </summary>
        public bool WantsInstances { get; set; }
        /// <summary>Whether the last preparation wrote <see cref="Instances"/>; otherwise it wrote <see cref="Vertices"/>.</summary>
        public bool Instanced { get; private set; }
        /// <summary>The records of the last instanced preparation, in draw order. Valid until the next preparation.</summary>
        public SpriteInstance2D* Instances => records;

        /// <summary>
        /// <see cref="Instances"/> as a native array, for example for <c>GraphicsBuffer.SetData</c>. Like
        /// <see cref="ChunkVertices"/> it aliases the queue's storage.
        /// </summary>
        public NativeArray<SpriteInstance2D> InstanceArray()
        {
            if (quadCount == null) throw new ObjectDisposedException(nameof(SpriteRenderQueue));
            if (!Instanced) throw new InvalidOperationException("The last preparation wrote vertices.");
            var array = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<SpriteInstance2D>(records, QuadCount, Allocator.None);
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            NativeArrayUnsafeUtility.SetAtomicSafetyHandle(ref array, safety);
#endif
            return array;
        }

        /// <summary>Visible quads of the last preparation.</summary>
        public int QuadCount => quadCount == null ? 0 : *quadCount;
        /// <summary>Number of 16-bit index chunks needed to draw them.</summary>
        public int ChunkCount => Instanced ? 0 : (QuadCount + QuadIndices.MaxQuadsPerChunk - 1) / QuadIndices.MaxQuadsPerChunk;
        /// <summary>Number of draw calls: runs of equal atlas page, split at chunk boundaries.</summary>
        public int BatchCount => quadCount == null ? 0 : *batchCount;

        /// <summary>One batch, in draw order.</summary>
        public SpriteBatch Batch(int index)
        {
            if ((uint)index >= (uint)BatchCount) throw new ArgumentOutOfRangeException(nameof(index));
            return batches[index];
        }

        /// <summary>How many times storage had to grow beyond its preallocation.</summary>
        public int GrowthCount => growthCount;
        /// <summary>Four vertices per quad in draw order, clockwise from the bottom left. Valid until the next preparation.</summary>
        public SpriteVertex* Vertices => vertices;
        /// <summary>The view rectangle of the last preparation; use it as the bounds of the drawn geometry.</summary>
        public Rect2D View => view;

        /// <summary>
        /// The vertices of one chunk as a native array, for example for <c>Mesh.SetVertexBufferData</c>.
        /// It aliases the queue's storage: it does not need disposing and becomes invalid when the storage grows or the queue is disposed.
        /// </summary>
        public NativeArray<SpriteVertex> ChunkVertices(int chunk)
        {
            if (quadCount == null) throw new ObjectDisposedException(nameof(SpriteRenderQueue));
            var quads = QuadsInChunk(chunk);
            var array = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<SpriteVertex>(
                vertices + (long)chunk * QuadIndices.MaxQuadsPerChunk * 4, quads * 4, Allocator.None);
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            NativeArrayUnsafeUtility.SetAtomicSafetyHandle(ref array, safety);
#endif
            return array;
        }

        /// <summary>Number of quads in a chunk.</summary>
        public int QuadsInChunk(int chunk)
        {
            if ((uint)chunk >= (uint)ChunkCount) throw new ArgumentOutOfRangeException(nameof(chunk));
            return Math.Min(QuadCount - chunk * QuadIndices.MaxQuadsPerChunk, QuadIndices.MaxQuadsPerChunk);
        }

        /// <summary>
        /// Culls against <paramref name="view"/>, sorts by layer, then Y (for <see cref="SpriteFlags.YSort"/>),
        /// then storage order, and writes the vertices. Mirrored sprites reverse their winding, so draw without face culling.
        /// </summary>
        public void Prepare(ComponentStore<Sprite2D> sprites, ComponentStore<Position2D> positions, SpriteTable table, in Rect2D view) =>
            Run(sprites, positions, table, view, default, 1, null);

        /// <summary>Like the first overload, and draws the sprites of a stream among those of the components.</summary>
        public void Prepare(ComponentStore<Sprite2D> sprites, ComponentStore<Position2D> positions, SpriteTable table, in Rect2D view,
            SpriteStream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            Run(sprites, positions, table, view, default, 1, stream);
        }

        /// <summary>
        /// Like the other overload, but draws entities that have a <see cref="PreviousPosition2D"/> between that and their
        /// current position. <paramref name="alpha"/> is clamped to [0, 1]; a value that is not a number counts as 1.
        /// Culling and Y sorting use the interpolated position.
        /// </summary>
        public void Prepare(ComponentStore<Sprite2D> sprites, ComponentStore<Position2D> positions, SpriteTable table, in Rect2D view,
            ComponentStore<PreviousPosition2D> previous, float alpha) =>
            Interpolated(sprites, positions, table, view, previous, alpha, null);

        /// <summary>
        /// Interpolates the component sprites and also draws the sprites of a stream, which are drawn where they are.
        /// </summary>
        public void Prepare(ComponentStore<Sprite2D> sprites, ComponentStore<Position2D> positions, SpriteTable table, in Rect2D view,
            ComponentStore<PreviousPosition2D> previous, float alpha, SpriteStream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            Interpolated(sprites, positions, table, view, previous, alpha, stream);
        }

        private void Interpolated(ComponentStore<Sprite2D> sprites, ComponentStore<Position2D> positions, SpriteTable table, in Rect2D view,
            ComponentStore<PreviousPosition2D> previous, float alpha, SpriteStream stream)
        {
            if (previous == null) throw new ArgumentNullException(nameof(previous));
            // Written so that NaN ends up at 1. At exactly 1 the snapshots are not read at all.
            if (!(alpha < 1)) alpha = 1;
            else if (alpha < 0) alpha = 0;
            Run(sprites, positions, table, view, alpha < 1 ? previous.View() : default, alpha, stream);
        }

        private void Run(ComponentStore<Sprite2D> sprites, ComponentStore<Position2D> positions, SpriteTable table, in Rect2D view,
            in ComponentView<PreviousPosition2D> previous, float alpha, SpriteStream stream)
        {
            if (quadCount == null) throw new ObjectDisposedException(nameof(SpriteRenderQueue));
            using (Marker.Auto())
            {
                this.view = view;
                Table = table;
                var streamed = stream == null ? null : stream.Items;
                var streamCount = streamed == null ? 0 : streamed->Length;
                // A sliced sprite is up to nine quads.
                var needed = sprites.Count + streamCount + (Slices == null ? 0 : Slices.Count * 8);
                if (needed > capacity)
                {
                    Reserve(Math.Max(needed, capacity * 2));
                    growthCount++;
                }

                var frame = new PrepareSpritesJob
                {
                    Sprites = sprites.View(),
                    Positions = positions.View(),
                    Previous = previous,
                    Alpha = alpha,
                    Tilts = Tilts == null ? default : Tilts.View(),
                    Backs = Backs == null ? default : Backs.View(),
                    Slices = Slices == null ? default : Slices.View(),
                    Masks = Masks == null ? default : Masks.View(),
                    Masked = Masked == null ? default : Masked.View(),
                    Stream = streamed == null ? null : streamed->Ptr,
                    StreamCount = streamCount,
                    StreamParts = streamed == null ? null : stream.Parts,
                    Table = table.Pointer,
                    TableCount = table.Count,
                    View = view,
                    Items = items,
                    Scratch = scratch,
                    Vertices = vertices,
                    QuadCount = quadCount,
                    Batches = batches,
                    BatchCount = batchCount,
                };

                Instanced = WantsInstances && !frame.Shapes && (stream == null || stream.PartList->Length == 0);
                if (Instanced)
                {
                    if (records == null) records = Allocate<SpriteInstance2D>(capacity);
                    frame.Records = records;
                }

                var total = sprites.Count + streamCount;
                if (ParallelPreparation.Pays(total, frame.Shapes)) parallel.Run(frame, total);
                else frame.Run();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (quadCount == null) return;
            Release();
            UnsafeUtility.Free(quadCount, Allocator.Persistent);
            UnsafeUtility.Free(batchCount, Allocator.Persistent);
            quadCount = null;
        }

        private void Reserve(int newCapacity)
        {
            Release();
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            safety = AtomicSafetyHandle.Create();
#endif
            capacity = newCapacity;
            items = Allocate<SortItem>(capacity);
            scratch = Allocate<SortItem>(capacity);
            vertices = Allocate<SpriteVertex>(capacity * 4);
            // Worst case: every quad uses another page than its neighbour.
            batches = Allocate<SpriteBatch>(capacity);
            parallel.Allocate(capacity);
        }

        private void Release()
        {
            if (items == null) return;
            UnsafeUtility.Free(items, Allocator.Persistent);
            UnsafeUtility.Free(scratch, Allocator.Persistent);
            UnsafeUtility.Free(vertices, Allocator.Persistent);
            UnsafeUtility.Free(batches, Allocator.Persistent);
            if (records != null) UnsafeUtility.Free(records, Allocator.Persistent);
            records = null;
            parallel.Free();
            items = null;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            AtomicSafetyHandle.Release(safety);
#endif
        }

        private static T* Allocate<T>(int count) where T : unmanaged =>
            (T*)UnsafeUtility.Malloc((long)count * sizeof(T), UnsafeUtility.AlignOf<T>(), Allocator.Persistent);
    }
}

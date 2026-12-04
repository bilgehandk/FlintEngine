using System;
using Flint.Core;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core3D
{
    /// <summary>Instances that one draw call can show: one mesh with one material.</summary>
    public struct MeshBatch
    {
        /// <summary>The mesh.</summary>
        public MeshId Mesh;
        /// <summary>The material.</summary>
        public MaterialId Material;
        /// <summary>The first instance.</summary>
        public int Start;
        /// <summary>How many instances, at most <see cref="MeshRenderQueue.MaxPerBatch"/>.</summary>
        public int Count;
    }

    /// <summary>
    /// Turns mesh components into the matrices and colours of what a camera sees, grouped by material and mesh, without
    /// touching the engine. Nothing is allocated while the preallocated room is enough.
    /// </summary>
    public sealed unsafe class MeshRenderQueue : IDisposable
    {
        /// <summary>The most instances Unity draws in one call.</summary>
        public const int MaxPerBatch = 1023;

        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Render3D.Prepare");

        private SortItem* items;
        private SortItem* scratch;
        private float4x4* visible;
        private uint* tints;
        private float4x4* matrices;
        private float4* colors;
        private MeshBatch* batches;
        // Instances, batches and culled entities of the last preparation.
        private int* counts;
        private int capacity;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        private AtomicSafetyHandle safety;
#endif

        /// <summary>Preallocates room for <paramref name="capacity"/> instances.</summary>
        public MeshRenderQueue(int capacity)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            counts = Allocate<int>(3);
            UnsafeUtility.MemClear(counts, 3 * sizeof(int));
            Reserve(Math.Max(capacity, 1));
        }

        /// <summary>Visible instances of the last preparation.</summary>
        public int InstanceCount => counts == null ? 0 : counts[0];
        /// <summary>Draw calls they need.</summary>
        public int BatchCount => counts == null ? 0 : counts[1];
        /// <summary>Meshes the camera could not see.</summary>
        public int CulledCount => counts == null ? 0 : counts[2];
        /// <summary>How many times storage had to grow beyond its preallocation.</summary>
        public int GrowthCount { get; private set; }

        /// <summary>
        /// The world matrix of every instance, in batch order. It aliases the queue's storage and is valid until the next
        /// preparation.
        /// </summary>
        public NativeArray<float4x4> Matrices => Alias(matrices);

        /// <summary>The colour of every instance, red, green, blue and alpha from 0 to 1; valid like <see cref="Matrices"/>.</summary>
        public NativeArray<float4> Colors => Alias(colors);

        /// <summary>One batch.</summary>
        public MeshBatch Batch(int index) =>
            (uint)index < (uint)BatchCount ? batches[index] : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>
        /// Culls the meshes against what <paramref name="camera"/> sees and writes the instances. With
        /// <paramref name="previous"/>, entities that have one are drawn between it and now; <paramref name="alpha"/> is
        /// clamped to [0, 1] and a value that is not a number counts as 1. <paramref name="rotations"/> and
        /// <paramref name="scales"/> may be null.
        /// </summary>
        public void Prepare(ComponentStore<Mesh3D> meshes, ComponentStore<Position3D> positions, ComponentStore<Rotation3D> rotations,
            ComponentStore<Scale3D> scales, MeshTable table, in Camera3D camera, float aspect,
            ComponentStore<Previous3D> previous = null, float alpha = 1)
        {
            if (counts == null) throw new ObjectDisposedException(nameof(MeshRenderQueue));
            if (!(alpha < 1)) alpha = 1;
            else if (alpha < 0) alpha = 0;
            using (Marker.Auto())
            {
                if (meshes.Count > capacity)
                {
                    Reserve(Math.Max(meshes.Count, capacity * 2));
                    GrowthCount++;
                }

                new PrepareMeshesJob
                {
                    Meshes = meshes.View(),
                    Positions = positions.View(),
                    Rotations = rotations == null ? default : rotations.View(),
                    Scales = scales == null ? default : scales.View(),
                    Previous = previous == null || alpha >= 1 ? default : previous.View(),
                    Alpha = alpha,
                    Table = table.Pointer,
                    TableCount = table.Count,
                    View = camera.Frustum(aspect),
                    Items = items,
                    Scratch = scratch,
                    Visible = visible,
                    Tints = tints,
                    Matrices = matrices,
                    Colors = colors,
                    Batches = batches,
                    Counts = counts,
                }.Run();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (counts == null) return;
            Release();
            UnsafeUtility.Free(counts, Allocator.Persistent);
            counts = null;
        }

        private NativeArray<T> Alias<T>(T* data) where T : unmanaged
        {
            var array = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<T>(data, InstanceCount, Allocator.None);
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            NativeArrayUnsafeUtility.SetAtomicSafetyHandle(ref array, safety);
#endif
            return array;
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
            visible = Allocate<float4x4>(capacity);
            tints = Allocate<uint>(capacity);
            matrices = Allocate<float4x4>(capacity);
            colors = Allocate<float4>(capacity);
            // Worst case: every instance differs from its neighbour.
            batches = Allocate<MeshBatch>(capacity);
        }

        private void Release()
        {
            if (items == null) return;
            UnsafeUtility.Free(items, Allocator.Persistent);
            UnsafeUtility.Free(scratch, Allocator.Persistent);
            UnsafeUtility.Free(visible, Allocator.Persistent);
            UnsafeUtility.Free(tints, Allocator.Persistent);
            UnsafeUtility.Free(matrices, Allocator.Persistent);
            UnsafeUtility.Free(colors, Allocator.Persistent);
            UnsafeUtility.Free(batches, Allocator.Persistent);
            items = null;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            AtomicSafetyHandle.Release(safety);
#endif
        }

        private static T* Allocate<T>(int count) where T : unmanaged =>
            (T*)UnsafeUtility.Malloc((long)count * sizeof(T), UnsafeUtility.AlignOf<T>(), Allocator.Persistent);
    }

    [BurstCompile]
    internal unsafe struct PrepareMeshesJob : IJob
    {
        public ComponentView<Mesh3D> Meshes;
        public ComponentView<Position3D> Positions;
        public ComponentView<Rotation3D> Rotations;
        public ComponentView<Scale3D> Scales;
        public ComponentView<Previous3D> Previous;
        public float Alpha;
        [NativeDisableUnsafePtrRestriction] public MeshBounds* Table;
        public int TableCount;
        public Frustum View;
        [NativeDisableUnsafePtrRestriction] public SortItem* Items;
        [NativeDisableUnsafePtrRestriction] public SortItem* Scratch;
        [NativeDisableUnsafePtrRestriction] public float4x4* Visible;
        [NativeDisableUnsafePtrRestriction] public uint* Tints;
        [NativeDisableUnsafePtrRestriction] public float4x4* Matrices;
        [NativeDisableUnsafePtrRestriction] public float4* Colors;
        [NativeDisableUnsafePtrRestriction] public MeshBatch* Batches;
        [NativeDisableUnsafePtrRestriction] public int* Counts;

        public void Execute()
        {
            var found = 0;
            var culled = 0;
            for (var i = 0; i < Meshes.Count; i++)
            {
                var mesh = Meshes.Data[i];
                if ((uint)(mesh.Mesh.Value - 1) >= (uint)TableCount) continue;
                var entity = Meshes.Entities[i];
                var at = Positions.IndexOf(entity);
                if (at < 0) continue;
                var position = Positions.Data[at].Value;
                Transforms.Read(entity, Rotations, Scales, out var rotation, out var scale);
                var before = Previous.IndexOf(entity);
                if (before >= 0)
                {
                    var old = Previous.Data[before];
                    position = math.lerp(old.Position, position, Alpha);
                    rotation = math.nlerp(old.Rotation, rotation, Alpha);
                    scale = math.lerp(old.Scale, scale, Alpha);
                }

                var basis = new float3x3(rotation);
                basis.c0 *= scale.x;
                basis.c1 *= scale.y;
                basis.c2 *= scale.z;
                var bounds = Table[mesh.Mesh.Value - 1];
                var center = math.mul(basis, bounds.Center) + position;
                // The box along the world axes around the turned and scaled box.
                var extents = math.abs(basis.c0) * bounds.Extents.x + math.abs(basis.c1) * bounds.Extents.y
                                                                      + math.abs(basis.c2) * bounds.Extents.z;
                if (!View.Intersects(center, extents))
                {
                    culled++;
                    continue;
                }

                Visible[found] = new float4x4(basis, position);
                Tints[found] = mesh.Color;
                Items[found] = new SortItem { Key = (ulong)(uint)mesh.Material.Value << 16 | (uint)mesh.Mesh.Value, Index = found };
                found++;
            }

            var sorted = RadixSort.Sort(Items, Scratch, found);
            var batches = 0;
            var key = ulong.MaxValue;
            for (var i = 0; i < found; i++)
            {
                var item = sorted[i];
                Matrices[i] = Visible[item.Index];
                var tint = Tints[item.Index];
                Colors[i] = new float4(tint & 0xFF, tint >> 8 & 0xFF, tint >> 16 & 0xFF, tint >> 24) * (1f / 255);
                if (item.Key != key || Batches[batches - 1].Count == MeshRenderQueue.MaxPerBatch)
                {
                    key = item.Key;
                    Batches[batches++] = new MeshBatch
                    {
                        Mesh = new MeshId((int)(key & 0xFFFF)), Material = new MaterialId((int)(key >> 16)), Start = i,
                    };
                }

                Batches[batches - 1].Count++;
            }

            Counts[0] = found;
            Counts[1] = batches;
            Counts[2] = culled;
        }
    }
}

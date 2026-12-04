using System;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Collections;
using Unity.Mathematics;

namespace Flint.Core3D
{
    /// <summary>Handle of a mesh of a <see cref="MeshTable"/>. The default value is no mesh.</summary>
    public readonly struct MeshId
    {
        /// <summary>1 for the first mesh of a table.</summary>
        public readonly int Value;

        internal MeshId(int value) => Value = value;
    }

    /// <summary>Which of the host's materials, counted from 0.</summary>
    public readonly struct MaterialId
    {
        /// <summary>The largest number of a material.</summary>
        public const int Max = ushort.MaxValue;

        /// <summary>The number.</summary>
        public readonly int Value;

        /// <summary>The material with a number from 0 to <see cref="Max"/>.</summary>
        public MaterialId(int value) =>
            Value = (uint)value <= Max ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>The box around a mesh, in the mesh's own space.</summary>
    public struct MeshBounds
    {
        /// <summary>The middle.</summary>
        public float3 Center;
        /// <summary>Half of the size.</summary>
        public float3 Extents;
    }

    /// <summary>The bounds of the meshes a game draws, which culling needs. The host keeps the meshes themselves.</summary>
    public sealed unsafe class MeshTable : IDisposable
    {
        private readonly int capacity;
        private MeshBounds* bounds;

        /// <summary>Room for <paramref name="capacity"/> meshes.</summary>
        public MeshTable(int capacity)
        {
            if (capacity < 1 || capacity > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(capacity));
            this.capacity = capacity;
            bounds = (MeshBounds*)UnsafeUtility.Malloc((long)capacity * sizeof(MeshBounds), UnsafeUtility.AlignOf<MeshBounds>(), Allocator.Persistent);
        }

        /// <summary>Meshes added.</summary>
        public int Count { get; private set; }

        internal MeshBounds* Pointer => bounds;

        /// <summary>Adds a mesh and returns its handle.</summary>
        public MeshId Add(in MeshBounds mesh)
        {
            if (bounds == null || Count == capacity) throw new InvalidOperationException($"The table has room for {capacity} meshes.");
            bounds[Count] = mesh;
            return new MeshId(++Count);
        }

        /// <summary>The bounds of a mesh.</summary>
        public MeshBounds Bounds(MeshId mesh) =>
            bounds != null && (uint)(mesh.Value - 1) < (uint)Count ? bounds[mesh.Value - 1] : throw new ArgumentOutOfRangeException(nameof(mesh));

        /// <inheritdoc />
        public void Dispose()
        {
            if (bounds == null) return;
            UnsafeUtility.Free(bounds, Allocator.Persistent);
            bounds = null;
            Count = 0;
        }
    }
}

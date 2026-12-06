using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>
    /// Unmanaged window onto a component store for systems and Burst jobs.
    /// Valid only until the next structural change of that store.
    /// </summary>
    public unsafe struct ComponentView<T> where T : unmanaged
    {
        /// <summary>Dense component array.</summary>
        [NativeDisableUnsafePtrRestriction] public T* Data;
        /// <summary>Entity owning each dense slot.</summary>
        [NativeDisableUnsafePtrRestriction] public Entity* Entities;
        [NativeDisableUnsafePtrRestriction] internal int* Sparse;
        internal int SparseLength;
        /// <summary>Number of dense slots.</summary>
        public int Count;

        /// <summary>Returns the dense slot of an entity, or -1 when it has no such component.</summary>
        public int IndexOf(Entity entity)
        {
            if ((uint)entity.Index >= (uint)SparseLength) return -1;
            var dense = Sparse[entity.Index] - 1;
            return dense >= 0 && Entities[dense] == entity ? dense : -1;
        }
    }
}

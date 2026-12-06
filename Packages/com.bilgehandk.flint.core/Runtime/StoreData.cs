using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>
    /// The untyped half of a <see cref="ComponentStore{T}"/>: a dense array of entities and values plus an entity-index
    /// lookup. It lives in native memory, so Burst code can change a store without knowing its component type.
    /// Always used through a pointer; never copy it.
    /// </summary>
    internal unsafe struct StoreData
    {
        private const int Alignment = 16;

        public byte* Values;
        public Entity* Entities;
        // Entity index -> dense index + 1, so that cleared memory means "absent".
        public int* Sparse;
        public int Count;
        public int Capacity;
        public int SparseLength;
        public int ElementSize;
        public int GrowthCount;

        public static StoreData* Allocate(int elementSize, int capacity, int entityCapacity)
        {
            var store = (StoreData*)Memory(sizeof(StoreData));
            *store = new StoreData
            {
                Values = Memory((long)capacity * elementSize),
                Entities = (Entity*)Memory((long)capacity * sizeof(Entity)),
                Sparse = (int*)Memory((long)entityCapacity * sizeof(int)),
                Capacity = capacity,
                SparseLength = entityCapacity,
                ElementSize = elementSize,
            };
            UnsafeUtility.MemClear(store->Sparse, (long)entityCapacity * sizeof(int));
            return store;
        }

        public static void Free(StoreData* store)
        {
            UnsafeUtility.Free(store->Values, Allocator.Persistent);
            UnsafeUtility.Free(store->Entities, Allocator.Persistent);
            UnsafeUtility.Free(store->Sparse, Allocator.Persistent);
            UnsafeUtility.Free(store, Allocator.Persistent);
        }

        public int IndexOf(Entity entity)
        {
            if ((uint)entity.Index >= (uint)SparseLength) return -1;
            var dense = Sparse[entity.Index] - 1;
            return dense >= 0 && Entities[dense] == entity ? dense : -1;
        }

        /// <summary>Appends a slot for an entity that lacks the component and returns it. The caller writes the value.</summary>
        public int Push(Entity entity)
        {
            if (Count >= Capacity) Grow();
            if (entity.Index >= SparseLength) GrowSparse(entity.Index);
            var dense = Count++;
            Entities[dense] = entity;
            Sparse[entity.Index] = dense + 1;
            return dense;
        }

        /// <summary>Adds or overwrites the value of a live entity. <paramref name="value"/> must not point into this store.</summary>
        public void Set(Entity entity, byte* value)
        {
            var dense = IndexOf(entity);
            if (dense < 0) dense = Push(entity);
            UnsafeUtility.MemCpy(Values + (long)dense * ElementSize, value, ElementSize);
        }

        /// <summary>Removes a component, moving the last dense element into the gap.</summary>
        public bool Remove(Entity entity)
        {
            var dense = IndexOf(entity);
            if (dense < 0) return false;

            var last = Count - 1;
            if (dense != last)
            {
                var moved = Entities[last];
                Entities[dense] = moved;
                UnsafeUtility.MemCpy(Values + (long)dense * ElementSize, Values + (long)last * ElementSize, ElementSize);
                Sparse[moved.Index] = dense + 1;
            }

            Sparse[entity.Index] = 0;
            Count = last;
            return true;
        }

        private void Grow()
        {
            var capacity = Capacity < 2 ? 4 : Capacity * 2;
            Values = Move(Values, (long)Count * ElementSize, (long)capacity * ElementSize);
            Entities = (Entity*)Move((byte*)Entities, (long)Count * sizeof(Entity), (long)capacity * sizeof(Entity));
            Capacity = capacity;
            GrowthCount++;
        }

        private void GrowSparse(int index)
        {
            var length = SparseLength * 2 > index + 1 ? SparseLength * 2 : index + 1;
            var used = (long)SparseLength * sizeof(int);
            Sparse = (int*)Move((byte*)Sparse, used, (long)length * sizeof(int));
            UnsafeUtility.MemClear(Sparse + SparseLength, (long)length * sizeof(int) - used);
            SparseLength = length;
            GrowthCount++;
        }

        private static byte* Move(byte* old, long used, long bytes)
        {
            var target = Memory(bytes);
            UnsafeUtility.MemCpy(target, old, used);
            UnsafeUtility.Free(old, Allocator.Persistent);
            return target;
        }

        // An empty array still gets an allocation, so that no pointer is ever null while the store is alive.
        private static byte* Memory(long bytes) =>
            (byte*)UnsafeUtility.Malloc(bytes > 0 ? bytes : 1, Alignment, Allocator.Persistent);
    }
}

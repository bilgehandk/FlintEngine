using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>
    /// Allocates entity handles and recycles destroyed slots in last-in first-out order.
    /// A mutable value type: keep one instance in a field and do not copy it.
    /// </summary>
    public struct EntityRegistry : IDisposable
    {
        // Odd generation = alive. Create and Destroy each add one.
        internal UnsafeList<int> Generations;
        internal UnsafeList<int> Free;
        private int capacity;
        private int aliveCount;
        private int growthCount;

        /// <summary>Preallocates room for <paramref name="capacity"/> entities.</summary>
        public EntityRegistry(int capacity, Allocator allocator)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            Generations = new UnsafeList<int>(capacity, allocator);
            Free = new UnsafeList<int>(capacity, allocator);
            this.capacity = capacity;
            aliveCount = 0;
            growthCount = 0;
        }

        /// <summary>Number of live entities.</summary>
        public int AliveCount => aliveCount;
        /// <summary>Number of slots ever used.</summary>
        public int SlotCount => Generations.Length;
        /// <summary>How many times storage had to grow beyond its preallocation.</summary>
        public int GrowthCount => growthCount;

        /// <summary>Creates an entity.</summary>
        public Entity Create()
        {
            aliveCount++;
            if (Free.Length > 0)
            {
                var recycled = Free[Free.Length - 1];
                Free.Length--;
                var generation = Generations[recycled] + 1;
                Generations[recycled] = generation;
                return new Entity(recycled, generation);
            }

            var index = Generations.Length;
            if (index >= capacity) Grow();
            Generations.Add(1);
            return new Entity(index, 1);
        }

        /// <summary>Destroys an entity. Returns false when the handle is not alive.</summary>
        public bool Destroy(Entity entity)
        {
            if (!IsAlive(entity)) return false;
            aliveCount--;
            if (entity.Generation == int.MaxValue)
            {
                // The generation counter is exhausted: retire the slot instead of repeating handles.
                Generations[entity.Index] = 0;
                return true;
            }

            Generations[entity.Index] = entity.Generation + 1;
            Free.Add(entity.Index);
            return true;
        }

        /// <summary>Whether the handle refers to a live entity.</summary>
        public bool IsAlive(Entity entity) =>
            (uint)entity.Index < (uint)Generations.Length
            && (entity.Generation & 1) == 1
            && Generations[entity.Index] == entity.Generation;

        internal unsafe void Hash(ref StateHasher hasher)
        {
            hasher.Append(Generations.Length);
            hasher.Append(Generations.Ptr, (long)Generations.Length * sizeof(int));
            hasher.Append(Free.Length);
            hasher.Append(Free.Ptr, (long)Free.Length * sizeof(int));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Generations.Dispose();
            Free.Dispose();
        }

        private void Grow()
        {
            capacity = Math.Max(4, capacity * 2);
            Generations.SetCapacity(capacity);
            Free.SetCapacity(capacity);
            growthCount++;
        }
    }
}

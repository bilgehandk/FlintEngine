using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>
    /// Sparse-set storage of one component type: a dense data array plus an entity-index lookup.
    /// Direct structural calls are for setup code; systems record a <see cref="CommandBuffer"/> instead.
    /// </summary>
    public sealed unsafe class ComponentStore<T> : IComponentStore where T : unmanaged
    {
        private readonly World world;
        private UnsafeList<T> data;
        private UnsafeList<Entity> entities;
        // Entity index -> dense index + 1, so that cleared memory means "absent".
        private UnsafeList<int> sparse;
        private int capacity;
        private int growthCount;

        internal ComponentStore(World world, int id, int capacity, int entityCapacity)
        {
            this.world = world;
            Id = new ComponentId<T>(id);
            this.capacity = capacity;
            data = new UnsafeList<T>(capacity, Allocator.Persistent);
            entities = new UnsafeList<Entity>(capacity, Allocator.Persistent);
            sparse = new UnsafeList<int>(entityCapacity, Allocator.Persistent);
            sparse.Resize(entityCapacity, NativeArrayOptions.ClearMemory);
        }

        /// <summary>Id used by command buffers.</summary>
        public ComponentId<T> Id { get; }
        /// <summary>Number of components.</summary>
        public int Count => data.Length;
        /// <summary>How many times storage had to grow beyond its preallocation.</summary>
        public int GrowthCount => growthCount;

        /// <summary>Whether the entity has this component.</summary>
        public bool Has(Entity entity) => IndexOf(entity) >= 0;

        /// <summary>Adds a component. Throws if the entity is dead or already has it.</summary>
        public void Add(Entity entity, in T value)
        {
            RequireAlive(entity);
            if (Has(entity)) throw new InvalidOperationException($"{entity} already has {typeof(T).Name}.");
            Append(entity, value);
        }

        /// <summary>Adds or overwrites a component. Throws if the entity is dead.</summary>
        public void Set(Entity entity, in T value)
        {
            RequireAlive(entity);
            var dense = IndexOf(entity);
            if (dense >= 0) data[dense] = value;
            else Append(entity, value);
        }

        /// <summary>Removes a component, moving the last dense element into the gap.</summary>
        public bool Remove(Entity entity)
        {
            var dense = IndexOf(entity);
            if (dense < 0) return false;

            var last = data.Length - 1;
            if (dense != last)
            {
                var moved = entities[last];
                entities[dense] = moved;
                data[dense] = data[last];
                sparse[moved.Index] = dense + 1;
            }

            sparse[entity.Index] = 0;
            data.Length = last;
            entities.Length = last;
            return true;
        }

        /// <summary>Reference to the component. Throws if absent. Invalidated by structural changes.</summary>
        public ref T Get(Entity entity)
        {
            var dense = IndexOf(entity);
            if (dense < 0) throw new InvalidOperationException($"{entity} has no {typeof(T).Name}.");
            return ref UnsafeUtility.ArrayElementAsRef<T>(data.Ptr, dense);
        }

        /// <summary>Copies the component if present.</summary>
        public bool TryGet(Entity entity, out T value)
        {
            var dense = IndexOf(entity);
            value = dense >= 0 ? data[dense] : default;
            return dense >= 0;
        }

        /// <summary>Entity stored in a dense slot.</summary>
        public Entity EntityAt(int denseIndex)
        {
            if ((uint)denseIndex >= (uint)entities.Length) throw new ArgumentOutOfRangeException(nameof(denseIndex));
            return entities[denseIndex];
        }

        /// <summary>Unmanaged view for systems.</summary>
        public ComponentView<T> View() => new ComponentView<T>
        {
            Data = data.Ptr,
            Entities = entities.Ptr,
            Sparse = sparse.Ptr,
            SparseLength = sparse.Length,
            Count = data.Length,
        };

        Type IComponentStore.ComponentType => typeof(T);
        int IComponentStore.ElementSize => sizeof(T);

        void IComponentStore.SetRaw(Entity entity, byte* value)
        {
            T copy;
            UnsafeUtility.MemCpy(&copy, value, sizeof(T));
            Set(entity, copy);
        }

        void IComponentStore.Hash(ref StateHasher hasher)
        {
            hasher.Append(sizeof(T));
            hasher.Append(data.Length);
            hasher.Append(entities.Ptr, (long)entities.Length * sizeof(Entity));
            hasher.Append(data.Ptr, (long)data.Length * sizeof(T));
        }

        void IDisposable.Dispose()
        {
            data.Dispose();
            entities.Dispose();
            sparse.Dispose();
        }

        private int IndexOf(Entity entity)
        {
            if ((uint)entity.Index >= (uint)sparse.Length) return -1;
            var dense = sparse[entity.Index] - 1;
            return dense >= 0 && entities[dense] == entity ? dense : -1;
        }

        /// <summary>Adds to an entity that is known to be alive and to lack this component, such as a just created one.</summary>
        internal void AppendNew(Entity entity, in T value) => Append(entity, value);

        private void RequireAlive(Entity entity)
        {
            if (!world.IsAlive(entity)) throw new InvalidOperationException($"{entity} is not alive.");
        }

        private void Append(Entity entity, in T value)
        {
            if (data.Length >= capacity)
            {
                capacity = Math.Max(4, capacity * 2);
                data.SetCapacity(capacity);
                entities.SetCapacity(capacity);
                growthCount++;
            }

            if (entity.Index >= sparse.Length)
            {
                sparse.Resize(Math.Max(entity.Index + 1, sparse.Length * 2), NativeArrayOptions.ClearMemory);
                growthCount++;
            }

            data.Add(value);
            entities.Add(entity);
            sparse[entity.Index] = data.Length;
        }
    }
}

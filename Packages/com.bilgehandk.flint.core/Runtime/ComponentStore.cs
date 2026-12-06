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
        // Null after the world is disposed.
        private StoreData* data;

        internal ComponentStore(World world, int id, int capacity, int entityCapacity)
        {
            this.world = world;
            Id = new ComponentId<T>(id);
            data = StoreData.Allocate(sizeof(T), capacity, entityCapacity);
        }

        internal StoreData* Data => data;

        /// <summary>Id used by command buffers.</summary>
        public ComponentId<T> Id { get; }
        /// <summary>Number of components.</summary>
        public int Count => data == null ? 0 : data->Count;
        /// <summary>How many times storage had to grow beyond its preallocation.</summary>
        public int GrowthCount => data == null ? 0 : data->GrowthCount;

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
            if (dense >= 0) Values[dense] = value;
            else Append(entity, value);
        }

        /// <summary>Removes a component, moving the last dense element into the gap.</summary>
        public bool Remove(Entity entity) => data != null && data->Remove(entity);

        /// <summary>Reference to the component. Throws if absent. Invalidated by structural changes.</summary>
        public ref T Get(Entity entity)
        {
            var dense = IndexOf(entity);
            if (dense < 0) throw new InvalidOperationException($"{entity} has no {typeof(T).Name}.");
            return ref UnsafeUtility.ArrayElementAsRef<T>(data->Values, dense);
        }

        /// <summary>Copies the component if present.</summary>
        public bool TryGet(Entity entity, out T value)
        {
            var dense = IndexOf(entity);
            value = dense >= 0 ? Values[dense] : default;
            return dense >= 0;
        }

        /// <summary>Entity stored in a dense slot.</summary>
        public Entity EntityAt(int denseIndex)
        {
            if ((uint)denseIndex >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(denseIndex));
            return data->Entities[denseIndex];
        }

        /// <summary>Unmanaged view for systems.</summary>
        public ComponentView<T> View() => data == null ? default : new ComponentView<T>
        {
            Data = Values,
            Entities = data->Entities,
            Sparse = data->Sparse,
            SparseLength = data->SparseLength,
            Count = data->Count,
        };

        void IComponentStore.Hash(ref StateHasher hasher)
        {
            hasher.Append(sizeof(T));
            hasher.Append(data->Count);
            hasher.Append(data->Entities, (long)data->Count * sizeof(Entity));
            hasher.Append(data->Values, (long)data->Count * sizeof(T));
        }

        object IComponentStore.Copy(Entity entity) => TryGet(entity, out var value) ? (object)value : null;

        bool IComponentStore.Write(Entity entity, object component)
        {
            if (!(component is T value) || !Has(entity)) return false;
            Get(entity) = value;
            return true;
        }

        void IDisposable.Dispose()
        {
            if (data == null) return;
            StoreData.Free(data);
            data = null;
        }

        private T* Values => (T*)data->Values;

        private int IndexOf(Entity entity) => data == null ? -1 : data->IndexOf(entity);

        /// <summary>Adds to an entity that is known to be alive and to lack this component, such as a just created one.</summary>
        internal void AppendNew(Entity entity, in T value) => Append(entity, value);

        private void RequireAlive(Entity entity)
        {
            if (!world.IsAlive(entity)) throw new InvalidOperationException($"{entity} is not alive.");
        }

        private void Append(Entity entity, in T value)
        {
            // The value may refer into this store, which can move while it makes room.
            var copy = value;
            var dense = data->Push(entity);
            Values[dense] = copy;
        }
    }
}

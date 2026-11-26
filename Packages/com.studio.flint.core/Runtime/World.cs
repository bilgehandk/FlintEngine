using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>Owns all entities and component stores. Not thread safe.</summary>
    public sealed unsafe class World : IDisposable
    {
        private static readonly ProfilerMarker PlaybackMarker = new ProfilerMarker("Flint.World.Playback");
        private static readonly ProfilerMarker HashMarker = new ProfilerMarker("Flint.World.ComputeHash");
        private static int nextWorldId;

        private readonly List<IComponentStore> stores = new List<IComponentStore>();
        private readonly int id = Interlocked.Increment(ref nextWorldId);
        private readonly int entityCapacity;
        private EntityRegistry registry;
        private UnsafeList<Entity> placeholders;
        private int nextBufferId;
        private bool disposed;

        /// <summary>Creates a world with room for <paramref name="entityCapacity"/> entities.</summary>
        public World(int entityCapacity)
        {
            registry = new EntityRegistry(entityCapacity, Allocator.Persistent);
            placeholders = new UnsafeList<Entity>(64, Allocator.Persistent);
            this.entityCapacity = entityCapacity;
        }

        /// <summary>Number of live entities.</summary>
        public int EntityCount => registry.AliveCount;

        /// <summary>Total storage growths of the registry and all stores.</summary>
        public int GrowthCount
        {
            get
            {
                var total = registry.GrowthCount;
                for (var i = 0; i < stores.Count; i++) total += stores[i].GrowthCount;
                return total;
            }
        }

        /// <summary>Registers a component type. Each type can be registered once.</summary>
        public ComponentStore<T> Register<T>(int capacity) where T : unmanaged
        {
            ThrowIfDisposed();
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            if (Find<T>() != null) throw new InvalidOperationException($"{typeof(T).Name} is already registered.");
            if (ComponentLayout.HasPadding(typeof(T)))
                throw new InvalidOperationException($"{typeof(T).Name} has padding bytes. Reorder or widen its fields so the layout is tightly packed.");

            var store = new ComponentStore<T>(this, stores.Count, capacity, entityCapacity);
            stores.Add(store);
            return store;
        }

        /// <summary>Returns the store of a registered type. Cache the result.</summary>
        public ComponentStore<T> Store<T>() where T : unmanaged =>
            Find<T>() ?? throw new InvalidOperationException($"{typeof(T).Name} is not registered.");

        /// <summary>Creates an entity without components.</summary>
        public Entity CreateEntity()
        {
            ThrowIfDisposed();
            return registry.Create();
        }

        /// <summary>Destroys an entity and its components. Returns false when it is not alive.</summary>
        public bool DestroyEntity(Entity entity)
        {
            if (!IsAlive(entity)) return false;
            for (var i = 0; i < stores.Count; i++) stores[i].Remove(entity);
            return registry.Destroy(entity);
        }

        /// <summary>Whether the handle refers to a live entity.</summary>
        public bool IsAlive(Entity entity) => !disposed && registry.IsAlive(entity);

        /// <summary>Creates a command buffer bound to this world. The caller disposes it.</summary>
        public CommandBuffer CreateCommandBuffer(int capacityBytes = 4096)
        {
            ThrowIfDisposed();
            return new CommandBuffer(id, ++nextBufferId, capacityBytes);
        }

        /// <summary>
        /// Applies all recorded commands in order and clears the buffer.
        /// Commands whose target no longer exists are skipped and counted.
        /// </summary>
        public PlaybackResult Playback(ref CommandBuffer commands)
        {
            ThrowIfDisposed();
            var state = commands.State;
            if (state == null) throw new InvalidOperationException("The command buffer is disposed or was never created.");
            if (state->WorldId != id) throw new InvalidOperationException("The command buffer belongs to another world.");

            using (PlaybackMarker.Auto())
            {
                try
                {
                    return Apply(state);
                }
                finally
                {
                    commands.Clear();
                    placeholders.Clear();
                }
            }
        }

        /// <summary>Deterministic hash of entities and component data.</summary>
        public ulong ComputeHash()
        {
            ThrowIfDisposed();
            using (HashMarker.Auto())
            {
                var hasher = new StateHasher();
                registry.Hash(ref hasher);
                hasher.Append(stores.Count);
                for (var i = 0; i < stores.Count; i++) stores[i].Hash(ref hasher);
                return hasher.Value;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (var i = 0; i < stores.Count; i++) stores[i].Dispose();
            stores.Clear();
            placeholders.Dispose();
            registry.Dispose();
        }

        private PlaybackResult Apply(CommandBuffer.Data* state)
        {
            int applied = 0, ignored = 0;
            var cursor = state->Bytes.Ptr;
            var end = cursor + state->Bytes.Length;
            while (cursor < end)
            {
                CommandBuffer.Header header;
                UnsafeUtility.MemCpy(&header, cursor, sizeof(CommandBuffer.Header));
                var payload = cursor + sizeof(CommandBuffer.Header);
                cursor = payload + header.Size;

                if (header.Op == CommandBuffer.Op.Create)
                {
                    placeholders.Add(registry.Create());
                    applied++;
                    continue;
                }

                var target = Resolve(header.Target, state->Stamp);
                if (header.Op == CommandBuffer.Op.Destroy)
                {
                    if (DestroyEntity(target)) applied++;
                    else ignored++;
                    continue;
                }

                if ((uint)header.Type >= (uint)stores.Count || (header.Op == CommandBuffer.Op.Set && stores[header.Type].ElementSize != header.Size))
                    throw new InvalidOperationException($"Command refers to component id {header.Type}, which this world does not have.");

                if (!IsAlive(target))
                {
                    ignored++;
                }
                else if (header.Op == CommandBuffer.Op.Set)
                {
                    stores[header.Type].SetRaw(target, payload);
                    applied++;
                }
                else if (stores[header.Type].Remove(target))
                {
                    applied++;
                }
                else
                {
                    ignored++;
                }
            }

            return new PlaybackResult(applied, ignored);
        }

        private Entity Resolve(Entity entity, int stamp)
        {
            if (entity.Index >= 0) return entity;
            var slot = -(entity.Index + 1);
            return entity.Generation == stamp && (uint)slot < (uint)placeholders.Length ? placeholders[slot] : Entity.Null;
        }

        internal bool IsDisposed => disposed;

        internal ComponentStore<T> Find<T>() where T : unmanaged
        {
            for (var i = 0; i < stores.Count; i++)
                if (stores[i] is ComponentStore<T> match) return match;
            return null;
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(World));
        }
    }
}

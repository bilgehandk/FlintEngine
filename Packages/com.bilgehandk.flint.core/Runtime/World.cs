using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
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
        // The StoreData pointer of every store, in registration order, for code that cannot see the typed stores.
        private UnsafeList<IntPtr> storeData;
        private int nextBufferId;
        private bool disposed;

        /// <summary>Creates a world with room for <paramref name="entityCapacity"/> entities.</summary>
        public World(int entityCapacity)
        {
            registry = new EntityRegistry(entityCapacity, Allocator.Persistent);
            placeholders = new UnsafeList<Entity>(64, Allocator.Persistent);
            storeData = new UnsafeList<IntPtr>(16, Allocator.Persistent);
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
            storeData.Add((IntPtr)store.Data);
            return store;
        }

        /// <summary>Returns the store of a registered type. Cache the result.</summary>
        public ComponentStore<T> Store<T>() where T : unmanaged =>
            Find<T>() ?? throw new InvalidOperationException($"{typeof(T).Name} is not registered.");

        /// <summary>The store of a type if it is registered. Cache the result.</summary>
        public bool TryStore<T>(out ComponentStore<T> store) where T : unmanaged
        {
            store = Find<T>();
            return store != null;
        }

        /// <summary>Creates an entity without components.</summary>
        public Entity CreateEntity()
        {
            ThrowIfDisposed();
            return registry.Create();
        }

        /// <summary>Destroys an entity and its components. Returns false when it is not alive.</summary>
        public bool DestroyEntity(Entity entity)
        {
            if (disposed) return false;
            fixed (EntityRegistry* target = &registry)
                return StructuralChanges.Destroy(target, (StoreData**)storeData.Ptr, storeData.Length, entity);
        }

        /// <summary>Replaces the contents of a list by every living entity, in slot order.</summary>
        public void CollectEntities(NativeList<Entity> into)
        {
            ThrowIfDisposed();
            into.Clear();
            for (var i = 0; i < registry.Generations.Length; i++)
            {
                var generation = registry.Generations[i];
                if ((generation & 1) == 1) into.Add(new Entity(i, generation));
            }
        }

        /// <summary>
        /// Replaces the contents of a list by a copy of every component of an entity, in the order the types were
        /// registered. For inspectors and logs: every copy is a new object, so it is not for use while playing.
        /// </summary>
        public void CopyComponents(Entity entity, List<object> into)
        {
            ThrowIfDisposed();
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            if (!IsAlive(entity)) return;
            for (var i = 0; i < stores.Count; i++)
            {
                var copy = stores[i].Copy(entity);
                if (copy != null) into.Add(copy);
            }
        }

        /// <summary>
        /// Writes a component such as <see cref="CopyComponents"/> gives back to an entity. False when the entity is not
        /// alive or has no component of that type.
        /// </summary>
        public bool WriteComponent(Entity entity, object component)
        {
            ThrowIfDisposed();
            if (!IsAlive(entity)) return false;
            for (var i = 0; i < stores.Count; i++)
                if (stores[i].Write(entity, component)) return true;
            return false;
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
                PlaybackOutcome outcome = default;
                try
                {
                    fixed (EntityRegistry* target = &registry)
                    fixed (UnsafeList<Entity>* created = &placeholders)
                    {
                        new PlaybackJob
                        {
                            Commands = state,
                            Registry = target,
                            Stores = (StoreData**)storeData.Ptr,
                            StoreCount = storeData.Length,
                            Placeholders = created,
                            Outcome = &outcome,
                        }.Run();
                    }
                }
                finally
                {
                    commands.Clear();
                    placeholders.Clear();
                }

                PlaybackRanInBurst = outcome.Managed == 0;
                if (outcome.Failed != 0)
                    throw new InvalidOperationException($"Command refers to component id {outcome.BadType}, which this world does not have.");
                return new PlaybackResult(outcome.Applied, outcome.Ignored);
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
            storeData.Dispose();
            registry.Dispose();
        }

        internal bool IsDisposed => disposed;
        internal bool PlaybackRanInBurst { get; private set; }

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

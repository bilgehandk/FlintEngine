using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// A scene prepared for one world. Instantiating it repeatedly (a prefab) copies native memory and allocates nothing
    /// on the managed heap.
    /// </summary>
    public sealed class SceneTemplate : IDisposable
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Content.Instantiate");

        private readonly World world;
        private readonly BoundBlock[] blocks;
        private NativeArray<Entity> entities;
        private bool disposed;
        // Entity names in scene order, null where there is none, and which of an instance are taken over.
        private readonly string[] names;
        private NativeArray<bool> taken;

        internal SceneTemplate(World world, int entityCount, BoundBlock[] blocks, string[] names)
        {
            this.names = names;
            taken = new NativeArray<bool>(entityCount, Allocator.Persistent);
            this.world = world;
            this.blocks = blocks;
            entities = new NativeArray<Entity>(entityCount, Allocator.Persistent);
        }

        /// <summary>Entities created per instance.</summary>
        public int EntityCount => entities.Length;

        /// <summary>
        /// Creates the entities and components, adding <paramref name="offset"/> to positions and position snapshots.
        /// Returns the new entities in scene order; the array is reused by the next call.
        /// This is a structural change: do not call it while a system is iterating.
        /// </summary>
        public NativeArray<Entity>.ReadOnly Instantiate(float2 offset = default) => Instantiate(offset, null, null, 0);

        internal World World => world;

        internal string NameOf(int index) => names[index];

        // Instantiates, except that a persistent entity of the scene whose name is among the living ones given is not
        // made: that entity takes its place and only receives its position.
        internal NativeArray<Entity>.ReadOnly Instantiate(float2 offset, string[] keptNames, Entity[] keptEntities, int keptCount)
        {
            if (disposed) throw new ObjectDisposedException(nameof(SceneTemplate));
            if (world.IsDisposed) throw new ObjectDisposedException(nameof(World));
            using (Marker.Auto())
            {
                var any = false;
                if (keptCount == 0)
                    for (var i = 0; i < entities.Length; i++) entities[i] = world.CreateEntity();
                else
                    for (var i = 0; i < entities.Length; i++)
                    {
                        var existing = Core.Entity.Null;
                        for (var k = 0; k < keptCount && names[i] != null; k++)
                            if (keptNames[k] == names[i] && world.IsAlive(keptEntities[k])) existing = keptEntities[k];
                        var takenOver = existing != Core.Entity.Null;
                        taken[i] = takenOver;
                        any |= takenOver;
                        entities[i] = takenOver ? existing : world.CreateEntity();
                    }

                // Nothing taken over is the common case, a prefab, and stays on the short path.
                for (var i = 0; i < blocks.Length; i++)
                    if (any) blocks[i].Place(entities, taken, offset);
                    else blocks[i].Append(entities, offset);
            }

            return entities.AsReadOnly();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            entities.Dispose();
            taken.Dispose();
            for (var i = 0; i < blocks.Length; i++) blocks[i].Dispose();
        }
    }

    internal abstract class BoundBlock : IDisposable
    {
        /// <summary>Adds the components to new entities.</summary>
        public abstract void Append(NativeArray<Entity> instance, float2 offset);
        /// <summary>Like <see cref="Append"/>, where some entities already live and only receive their position.</summary>
        public abstract void Place(NativeArray<Entity> instance, NativeArray<bool> taken, float2 offset);
        public abstract void Dispose();
    }

    /// <summary>The components of one type, ready to be copied into their store.</summary>
    internal sealed unsafe class BoundBlock<T> : BoundBlock where T : unmanaged
    {
        private readonly ComponentStore<T> store;
        private readonly int[] entityFields;
        private readonly bool isPosition = typeof(T) == typeof(Position2D) || typeof(T) == typeof(PreviousPosition2D);
        private NativeArray<int> indices;
        private NativeArray<T> values;

        public BoundBlock(ComponentStore<T> store, int[] entityFields, int[] indices, byte[] data)
        {
            this.store = store;
            this.entityFields = entityFields;
            this.indices = new NativeArray<int>(indices, Allocator.Persistent);
            values = new NativeArray<T>(indices.Length, Allocator.Persistent);
            fixed (byte* source = data) UnsafeUtility.MemCpy(values.GetUnsafePtr(), source, data.Length);
        }

        public override void Append(NativeArray<Entity> instance, float2 offset)
        {
            for (var i = 0; i < values.Length; i++)
            {
                var value = values[i];
                var bytes = (byte*)&value;
                for (var field = 0; field < entityFields.Length; field++)
                {
                    var target = UnsafeUtility.ReadArrayElement<Entity>(bytes + entityFields[field], 0);
                    if (target.Generation == SceneBuilder.ReferenceGeneration)
                        UnsafeUtility.WriteArrayElement(bytes + entityFields[field], 0, instance[target.Index]);
                }

                // Both position types are a single float2.
                if (isPosition) *(float2*)bytes += offset;
                store.AppendNew(instance[indices[i]], value);
            }
        }

        public override void Place(NativeArray<Entity> instance, NativeArray<bool> taken, float2 offset)
        {
            for (var i = 0; i < values.Length; i++)
            {
                // An entity that was taken over keeps its own components and only moves.
                var takenOver = taken[indices[i]];
                if (takenOver && !isPosition) continue;
                var value = values[i];
                var bytes = (byte*)&value;
                for (var field = 0; field < entityFields.Length; field++)
                {
                    var target = UnsafeUtility.ReadArrayElement<Entity>(bytes + entityFields[field], 0);
                    if (target.Generation == SceneBuilder.ReferenceGeneration)
                        UnsafeUtility.WriteArrayElement(bytes + entityFields[field], 0, instance[target.Index]);
                }

                if (isPosition) *(float2*)bytes += offset;
                var entity = instance[indices[i]];
                if (!takenOver) store.AppendNew(entity, value);
                else if (store.Has(entity)) store.Get(entity) = value;
                else store.Add(entity, value);
            }
        }

        public override void Dispose()
        {
            indices.Dispose();
            values.Dispose();
        }
    }
}

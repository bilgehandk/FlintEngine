using System;
using Flint.Core;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Benchmarks
{
    /// <summary>Per sprite GPU data of the instanced path; 32 bytes, std430 compatible.</summary>
    public struct SpriteInstance
    {
        /// <summary>World position.</summary>
        public float2 Position;
        /// <summary>Scale; negative mirrors.</summary>
        public float2 Scale;
        /// <summary>Rotation in radians.</summary>
        public float Rotation;
        /// <summary>Packed RGBA tint.</summary>
        public uint Color;
        /// <summary>Index into the sprite table buffer.</summary>
        public uint Sprite;
        /// <summary>Keeps the stride at 32 bytes.</summary>
        public uint Padding;
    }

    /// <summary>CPU half of the instanced path: shared culling and sorting, then one <see cref="SpriteInstance"/> per visible sprite.</summary>
    public sealed unsafe class SpriteInstanceWriter : IDisposable
    {
        private readonly int capacity;
        private SortItem* items;
        private SortItem* scratch;
        private SpriteInstance* instances;
        private int* visible;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        private AtomicSafetyHandle safety = AtomicSafetyHandle.Create();
#endif

        /// <summary>Room for <paramref name="capacity"/> sprites; it does not grow.</summary>
        public SpriteInstanceWriter(int capacity)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            this.capacity = math.max(capacity, 1);
            items = Allocate<SortItem>(this.capacity);
            scratch = Allocate<SortItem>(this.capacity);
            instances = Allocate<SpriteInstance>(this.capacity);
            visible = Allocate<int>(1);
            *visible = 0;
        }

        /// <summary>Visible sprites of the last preparation.</summary>
        public int Count => *visible;

        /// <summary>Instance <paramref name="index"/> in draw order.</summary>
        public SpriteInstance this[int index] =>
            (uint)index < (uint)*visible ? instances[index] : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>The visible instances as a native array aliasing this writer's storage.</summary>
        public NativeArray<SpriteInstance> AsArray()
        {
            var array = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<SpriteInstance>(instances, *visible, Allocator.None);
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            NativeArrayUnsafeUtility.SetAtomicSafetyHandle(ref array, safety);
#endif
            return array;
        }

        /// <summary>Culls against <paramref name="view"/>, sorts like <see cref="SpriteRenderQueue"/> and writes the instances.</summary>
        public void Prepare(ComponentStore<Sprite2D> sprites, ComponentStore<Position2D> positions, SpriteTable table, in Rect2D view)
        {
            if (sprites.Count > capacity) throw new InvalidOperationException($"{sprites.Count} sprites exceed the capacity of {capacity}.");
            new PrepareInstancesJob
            {
                Sprites = sprites.View(),
                Positions = positions.View(),
                Table = table.Pointer,
                TableCount = table.Count,
                View = view,
                Items = items,
                Scratch = scratch,
                Instances = instances,
                Visible = visible,
            }.Run();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (visible == null) return;
            UnsafeUtility.Free(items, Allocator.Persistent);
            UnsafeUtility.Free(scratch, Allocator.Persistent);
            UnsafeUtility.Free(instances, Allocator.Persistent);
            UnsafeUtility.Free(visible, Allocator.Persistent);
            visible = null;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            AtomicSafetyHandle.Release(safety);
#endif
        }

        private static T* Allocate<T>(int count) where T : unmanaged =>
            (T*)UnsafeUtility.Malloc((long)count * sizeof(T), UnsafeUtility.AlignOf<T>(), Allocator.Persistent);

        [BurstCompile(CompileSynchronously = true)]
        private struct PrepareInstancesJob : IJob
        {
            public ComponentView<Sprite2D> Sprites;
            public ComponentView<Position2D> Positions;
            [NativeDisableUnsafePtrRestriction] public SpriteInfo* Table;
            public int TableCount;
            public Rect2D View;
            [NativeDisableUnsafePtrRestriction] public SortItem* Items;
            [NativeDisableUnsafePtrRestriction] public SortItem* Scratch;
            [NativeDisableUnsafePtrRestriction] public SpriteInstance* Instances;
            [NativeDisableUnsafePtrRestriction] public int* Visible;

            public void Execute()
            {
                var count = SpriteCulling.Cull(Sprites, Positions, default, 1, default, Table, TableCount, View, Items);
                var sorted = RadixSort.Sort(Items, Scratch, count);
                for (var i = 0; i < count; i++)
                {
                    var slot = sorted[i].Index;
                    ref var sprite = ref Sprites.Data[slot];
                    Instances[i] = new SpriteInstance
                    {
                        Position = Positions.Data[Positions.IndexOf(Sprites.Entities[slot])].Value,
                        Scale = sprite.Scale,
                        Rotation = sprite.Rotation,
                        Color = sprite.Color,
                        Sprite = (uint)(sprite.Sprite.Value - 1),
                    };
                }

                *Visible = count;
            }
        }
    }
}

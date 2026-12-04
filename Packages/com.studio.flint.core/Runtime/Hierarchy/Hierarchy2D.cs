using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// Keeps an entity placed relative to a parent. <see cref="Hierarchy2D"/> writes the entity's
    /// <see cref="Position2D"/>, and the rotation and scale of its <see cref="Sprite2D"/> when it has one, from the
    /// parent's and these local values; change these, not the written ones.
    /// </summary>
    public struct Child2D
    {
        /// <summary>Whom it follows; <see cref="Entity.Null"/> follows nobody.</summary>
        public Entity Parent;
        /// <summary>Offset in the parent's frame, so it turns and grows with the parent.</summary>
        public float2 Position;
        /// <summary>Radians added to the parent's rotation.</summary>
        public float Rotation;
        /// <summary>Factor on the parent's scale.</summary>
        public float2 Scale;

        /// <summary>A child at an offset, not turned and at its own size.</summary>
        public static Child2D Of(Entity parent, float2 position) => new Child2D { Parent = parent, Position = position, Scale = 1 };
    }

    /// <summary>A position, rotation and scale, in the world or relative to another frame.</summary>
    public readonly struct Frame2D
    {
        /// <summary>Position.</summary>
        public readonly float2 Position;
        /// <summary>Counter clockwise rotation in radians.</summary>
        public readonly float Rotation;
        /// <summary>Scale; negative values mirror.</summary>
        public readonly float2 Scale;

        /// <summary>Creates a frame.</summary>
        public Frame2D(float2 position, float rotation, float2 scale)
        {
            Position = position;
            Rotation = rotation;
            Scale = scale;
        }

        /// <summary>The world frame of <paramref name="local"/>, given relative to this one.</summary>
        public Frame2D ToWorld(in Frame2D local)
        {
            math.sincos(Rotation, out var sin, out var cos);
            var offset = local.Position * Scale;
            return new Frame2D(Position + new float2(cos * offset.x - sin * offset.y, sin * offset.x + cos * offset.y),
                Rotation + Turn(local.Rotation), Scale * local.Scale);
        }

        /// <summary>
        /// <paramref name="world"/> relative to this frame, the reverse of <see cref="ToWorld"/>. On an axis this frame
        /// has no size on, position and scale come out as zero.
        /// </summary>
        public Frame2D ToLocal(in Frame2D world)
        {
            math.sincos(Rotation, out var sin, out var cos);
            var offset = world.Position - Position;
            var turned = new float2(cos * offset.x + sin * offset.y, cos * offset.y - sin * offset.x);
            return new Frame2D(Divide(turned), Turn(world.Rotation - Rotation), Divide(world.Scale));
        }

        // A mirrored frame turns its content the other way round.
        private float Turn(float angle) => Scale.x * Scale.y < 0 ? -angle : angle;

        private float2 Divide(float2 value) => math.select(value / Scale, 0, Scale == 0);
    }

    /// <summary>
    /// Places every <see cref="Child2D"/> after its parent, however they are stored. Run it after what moves parents.
    /// Children that are their own ancestor, and what hangs below them, are left alone.
    /// </summary>
    public sealed unsafe class Hierarchy2D : IDisposable
    {
        private NativeArray<byte> state;
        private NativeArray<int> chain;
        private NativeArray<float3> turns;
        private NativeReference<int> unresolved;
        private NativeList<Entity> orphans;
        private bool disposed;

        /// <summary>Preallocates room for <paramref name="capacity"/> children.</summary>
        public Hierarchy2D(int capacity)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            unresolved = new NativeReference<int>(Allocator.Persistent);
            orphans = new NativeList<Entity>(math.max(capacity, 1), Allocator.Persistent);
            Reserve(math.max(capacity, 1));
        }

        /// <summary>Children the last <see cref="Resolve"/> left alone because they are in or below a cycle.</summary>
        public int Unresolved => disposed ? 0 : unresolved.Value;

        /// <summary>How many times storage had to grow beyond its preallocation.</summary>
        public int GrowthCount { get; private set; }

        /// <summary>
        /// Writes the positions of all children, and the rotation and scale of their sprites. A parent's rotation and
        /// scale are those of its sprite, none without one. A child of a parent that is gone stays where it is.
        /// </summary>
        public void Resolve(ComponentStore<Child2D> children, ComponentStore<Position2D> positions, ComponentStore<Sprite2D> sprites = null)
        {
            ThrowIfDisposed();
            if (children == null) throw new ArgumentNullException(nameof(children));
            if (positions == null) throw new ArgumentNullException(nameof(positions));
            if (children.Count > state.Length)
            {
                Release();
                Reserve(math.max(children.Count, state.Length * 2));
                GrowthCount++;
            }

            new ResolveHierarchyJob
            {
                Children = children.View(), Positions = positions.View(), Sprites = sprites == null ? default : sprites.View(),
                State = state, Chain = chain, Turns = turns, Unresolved = unresolved,
            }.Run();
        }

        /// <summary>
        /// Destroys every child whose parent is gone, and their children in turn; returns how many. This is a structural
        /// change: do not call it while a system is iterating.
        /// </summary>
        public int DestroyOrphans(World world, ComponentStore<Child2D> children)
        {
            ThrowIfDisposed();
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (children == null) throw new ArgumentNullException(nameof(children));
            var destroyed = 0;
            do
            {
                orphans.Clear();
                var view = children.View();
                for (var i = 0; i < view.Count; i++)
                {
                    var parent = view.Data[i].Parent;
                    if (parent != Entity.Null && !world.IsAlive(parent)) orphans.Add(view.Entities[i]);
                }

                for (var i = 0; i < orphans.Length; i++) world.DestroyEntity(orphans[i]);
                destroyed += orphans.Length;
            } while (orphans.Length > 0);

            return destroyed;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Release();
            unresolved.Dispose();
            orphans.Dispose();
        }

        private void Reserve(int capacity)
        {
            state = new NativeArray<byte>(capacity, Allocator.Persistent);
            chain = new NativeArray<int>(capacity, Allocator.Persistent);
            turns = new NativeArray<float3>(capacity, Allocator.Persistent);
        }

        private void Release()
        {
            state.Dispose();
            chain.Dispose();
            turns.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(Hierarchy2D));
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct ResolveHierarchyJob : IJob
    {
        private const byte Unseen = 0, Waiting = 1, Placed = 2, Looped = 3;
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.ResolveHierarchy");

        public ComponentView<Child2D> Children;
        public ComponentView<Position2D> Positions;
        public ComponentView<Sprite2D> Sprites;
        public NativeArray<byte> State;
        public NativeArray<int> Chain;
        /// <summary>World rotation and scale of each placed child, for its own children.</summary>
        public NativeArray<float3> Turns;
        public NativeReference<int> Unresolved;

        public void Execute()
        {
            Marker.Begin();
            UnsafeUtility.MemClear(State.GetUnsafePtr(), Children.Count);
            var looped = 0;
            for (var first = 0; first < Children.Count; first++)
            {
                // Up to the first ancestor that needs no work, then down again.
                var length = 0;
                var next = first;
                while (next >= 0 && State[next] == Unseen)
                {
                    State[next] = Waiting;
                    Chain[length++] = next;
                    next = Children.IndexOf(Children.Data[next].Parent);
                }

                if (next >= 0 && State[next] != Placed)
                {
                    for (var i = 0; i < length; i++) State[Chain[i]] = Looped;
                    looped += length;
                    continue;
                }

                while (length > 0) Place(Chain[--length]);
            }

            Unresolved.Value = looped;
            Marker.End();
        }

        private void Place(int index)
        {
            State[index] = Placed;
            var child = Children.Data[index];
            var entity = Children.Entities[index];
            var own = Sprites.IndexOf(entity);
            var at = Positions.IndexOf(child.Parent);
            if (at < 0)
            {
                // Nobody to follow: its own children still see the way it looks.
                Turns[index] = own >= 0 ? new float3(Sprites.Data[own].Rotation, Sprites.Data[own].Scale) : new float3(0, 1, 1);
                return;
            }

            var turn = new float3(0, 1, 1);
            var above = Children.IndexOf(child.Parent);
            if (above >= 0) turn = Turns[above];
            else
            {
                var sprite = Sprites.IndexOf(child.Parent);
                if (sprite >= 0) turn = new float3(Sprites.Data[sprite].Rotation, Sprites.Data[sprite].Scale);
            }

            var world = new Frame2D(Positions.Data[at].Value, turn.x, turn.yz)
                .ToWorld(new Frame2D(child.Position, child.Rotation, child.Scale));
            Turns[index] = new float3(world.Rotation, world.Scale);
            var position = Positions.IndexOf(entity);
            if (position >= 0) Positions.Data[position].Value = world.Position;
            if (own < 0) return;
            Sprites.Data[own].Rotation = world.Rotation;
            Sprites.Data[own].Scale = world.Scale;
        }
    }
}

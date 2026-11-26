using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>What a playback did.</summary>
    public readonly struct PlaybackResult
    {
        /// <summary>Commands that changed the world.</summary>
        public readonly int Applied;
        /// <summary>Commands skipped because their target no longer existed.</summary>
        public readonly int Ignored;

        internal PlaybackResult(int applied, int ignored)
        {
            Applied = applied;
            Ignored = ignored;
        }
    }

    /// <summary>
    /// Records structural changes for later playback. Usable inside Burst jobs; one writer at a time.
    /// Copies of this struct share the same storage, so dispose exactly one of them.
    /// Create instances with <see cref="World.CreateCommandBuffer"/>.
    /// </summary>
    public unsafe struct CommandBuffer : IDisposable
    {
        internal enum Op { Create, Destroy, Set, Remove }

        internal struct Header
        {
            public Op Op;
            public int Type;
            public Entity Target;
            public int Size;
        }

        internal struct Data
        {
            public UnsafeList<byte> Bytes;
            public int Count;
            public int Created;
            public int WorldId;
            public int BufferId;
            public int Epoch;

            // Negative, so a placeholder can never pass for a live entity; unique per buffer and recording.
            public int Stamp => -(((BufferId & 0x7FF) << 20) | (Epoch & 0xFFFFF)) - 1;
        }

        [NativeDisableUnsafePtrRestriction] internal Data* State;

        internal CommandBuffer(int worldId, int bufferId, int capacityBytes)
        {
            State = (Data*)UnsafeUtility.Malloc(sizeof(Data), UnsafeUtility.AlignOf<Data>(), Allocator.Persistent);
            *State = new Data
            {
                Bytes = new UnsafeList<byte>(capacityBytes, Allocator.Persistent),
                WorldId = worldId,
                BufferId = bufferId,
            };
        }

        /// <summary>Number of recorded commands.</summary>
        public int Count => State->Count;

        /// <summary>Records an entity creation and returns a placeholder valid only in this buffer until playback.</summary>
        public Entity CreateEntity()
        {
            var placeholder = new Entity(-(State->Created + 1), State->Stamp);
            State->Created++;
            Write(Op.Create, 0, placeholder, null, 0);
            return placeholder;
        }

        /// <summary>Records an entity destruction.</summary>
        public void DestroyEntity(Entity entity) => Write(Op.Destroy, 0, entity, null, 0);

        /// <summary>Records adding or overwriting a component.</summary>
        public void Set<T>(Entity entity, ComponentId<T> id, in T value) where T : unmanaged
        {
            var copy = value;
            Write(Op.Set, id.Value, entity, &copy, sizeof(T));
        }

        /// <summary>Records removing a component.</summary>
        public void Remove<T>(Entity entity, ComponentId<T> id) where T : unmanaged => Write(Op.Remove, id.Value, entity, null, 0);

        /// <summary>Discards all recorded commands and invalidates placeholders.</summary>
        public void Clear()
        {
            State->Bytes.Clear();
            State->Count = 0;
            State->Created = 0;
            State->Epoch++;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (State == null) return;
            State->Bytes.Dispose();
            UnsafeUtility.Free(State, Allocator.Persistent);
            State = null;
        }

        private void Write(Op op, int type, Entity target, void* payload, int size)
        {
            var header = new Header { Op = op, Type = type, Target = target, Size = size };
            State->Bytes.AddRange(&header, sizeof(Header));
            if (size > 0) State->Bytes.AddRange(payload, size);
            State->Count++;
        }
    }
}

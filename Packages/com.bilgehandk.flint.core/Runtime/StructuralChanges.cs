using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Flint.Core
{
    /// <summary>Changes that touch the registry and every store, shared by direct calls and playback.</summary>
    internal static unsafe class StructuralChanges
    {
        /// <summary>Destroys an entity and its components. Returns false when it is not alive.</summary>
        public static bool Destroy(EntityRegistry* registry, StoreData** stores, int storeCount, Entity entity)
        {
            if (!registry->IsAlive(entity)) return false;
            // Most registered types are in nobody's hands; an empty store is passed without a look into its lookup.
            for (var i = 0; i < storeCount; i++)
                if (stores[i]->Count != 0) stores[i]->Remove(entity);
            return registry->Destroy(entity);
        }
    }

    internal struct PlaybackOutcome
    {
        public int Applied;
        public int Ignored;
        /// <summary>Non-zero when a command named a component the world does not have; playback stops there.</summary>
        public int Failed;
        public int BadType;
        /// <summary>Non-zero when the job ran as managed code, which is the case only with Burst disabled.</summary>
        public int Managed;
    }

    /// <summary>Applies the commands of one buffer in record order.</summary>
    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct PlaybackJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public CommandBuffer.Data* Commands;
        [NativeDisableUnsafePtrRestriction] public EntityRegistry* Registry;
        [NativeDisableUnsafePtrRestriction] public StoreData** Stores;
        public int StoreCount;
        /// <summary>Scratch list for the entities created by this playback, empty on entry.</summary>
        [NativeDisableUnsafePtrRestriction] public UnsafeList<Entity>* Placeholders;
        [NativeDisableUnsafePtrRestriction] public PlaybackOutcome* Outcome;

        public void Execute()
        {
            MarkManaged(ref Outcome->Managed);
            var cursor = Commands->Bytes.Ptr;
            var end = cursor + Commands->Bytes.Length;
            while (cursor < end)
            {
                CommandBuffer.Header header;
                UnsafeUtility.MemCpy(&header, cursor, sizeof(CommandBuffer.Header));
                var payload = cursor + sizeof(CommandBuffer.Header);
                cursor = payload + header.Size;

                if (header.Op == CommandBuffer.Op.Create)
                {
                    Placeholders->Add(Registry->Create());
                    Outcome->Applied++;
                    continue;
                }

                var target = Resolve(header.Target);
                if (header.Op == CommandBuffer.Op.Destroy)
                {
                    Count(StructuralChanges.Destroy(Registry, Stores, StoreCount, target));
                    continue;
                }

                if ((uint)header.Type >= (uint)StoreCount
                    || (header.Op == CommandBuffer.Op.Set && Stores[header.Type]->ElementSize != header.Size))
                {
                    Outcome->Failed = 1;
                    Outcome->BadType = header.Type;
                    return;
                }

                if (!Registry->IsAlive(target))
                {
                    Count(false);
                }
                else if (header.Op == CommandBuffer.Op.Set)
                {
                    Stores[header.Type]->Set(target, payload);
                    Count(true);
                }
                else
                {
                    Count(Stores[header.Type]->Remove(target));
                }
            }
        }

        private void Count(bool applied)
        {
            if (applied) Outcome->Applied++;
            else Outcome->Ignored++;
        }

        private Entity Resolve(Entity entity)
        {
            if (entity.Index >= 0) return entity;
            var slot = -(entity.Index + 1);
            return entity.Generation == Commands->Stamp && (uint)slot < (uint)Placeholders->Length
                ? (*Placeholders)[slot]
                : Entity.Null;
        }

        [BurstDiscard]
        private static void MarkManaged(ref int managed) => managed = 1;
    }
}

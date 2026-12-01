using System;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// Marks an entity that stays when the scene changes, such as the hero. In content the key is
    /// <c>flint.persistent</c>.
    /// </summary>
    public struct Persistent2D
    {
        // A component needs a size; the value is not used.
        internal int unused;
    }

    /// <summary>
    /// Changes the scene of a world: everything goes except the entities with <see cref="Persistent2D"/>, then the new
    /// scene appears. Where the new scene has a persistent entity with the name of one that stayed, no second one is
    /// made: the one that stayed is moved to its place and stands for it, also in references. Nothing is allocated after
    /// the first change to a scene.
    /// </summary>
    public sealed class SceneStage
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Scene.Change");

        private readonly World world;
        // The persistent entities that came from scenes, by name.
        private string[] names = new string[8];
        private Entity[] kept = new Entity[8];
        private int count;

        /// <summary>A stage for the scenes of this world. It should be the only one that changes them.</summary>
        public SceneStage(World world) => this.world = world ?? throw new ArgumentNullException(nameof(world));

        /// <summary>
        /// Replaces the scene. Returns the entities of the new one in scene order; the array belongs to the template and
        /// is reused by its next use. This is a structural change: do not call it while a system is iterating.
        /// </summary>
        public NativeArray<Entity>.ReadOnly Show(SceneTemplate template, float2 offset = default)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));
            if (template.World != world) throw new ArgumentException("The template was bound to another world.", nameof(template));
            using (Marker.Auto())
            {
                Remove(false);
                var created = template.Instantiate(offset, names, kept, count);
                Remember(template, created);
                Settle(created);
                return created;
            }
        }

        /// <summary>Removes every entity, persistent ones too, as for a new game.</summary>
        public void Clear()
        {
            Remove(true);
            count = 0;
        }

        private void Remove(bool everything)
        {
            var persistent = world.Find<Persistent2D>();
            using var alive = new NativeList<Entity>(math.max(world.EntityCount, 1), Allocator.Temp);
            world.CollectEntities(alive);
            for (var i = 0; i < alive.Length; i++)
                if (everything || persistent == null || !persistent.Has(alive[i])) world.DestroyEntity(alive[i]);
        }

        // What was moved to its place must not be drawn on the way there.
        private void Settle(NativeArray<Entity>.ReadOnly created)
        {
            var positions = world.Find<Position2D>();
            var previous = world.Find<PreviousPosition2D>();
            if (positions == null || previous == null) return;
            for (var i = 0; i < created.Length; i++)
                if (previous.Has(created[i]) && positions.Has(created[i]))
                    previous.Get(created[i]).Value = positions.Get(created[i]).Value;
        }

        private void Remember(SceneTemplate template, NativeArray<Entity>.ReadOnly created)
        {
            // Forget what died.
            var living = 0;
            for (var i = 0; i < count; i++)
            {
                if (!world.IsAlive(kept[i])) continue;
                names[living] = names[i];
                kept[living] = kept[i];
                living++;
            }

            count = living;
            var persistent = world.Find<Persistent2D>();
            if (persistent == null) return;
            for (var i = 0; i < created.Length; i++)
            {
                var name = template.NameOf(i);
                if (name == null || !persistent.Has(created[i]) || Array.IndexOf(kept, created[i], 0, count) >= 0) continue;
                if (count == kept.Length)
                {
                    Array.Resize(ref kept, count * 2);
                    Array.Resize(ref names, count * 2);
                }

                names[count] = name;
                kept[count] = created[i];
                count++;
            }
        }
    }
}

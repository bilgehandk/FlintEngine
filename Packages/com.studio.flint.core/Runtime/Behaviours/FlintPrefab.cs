using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>
    /// A recipe for an entity: a tag, components and behaviours. <see cref="BehaviourScene.Instantiate"/> makes one,
    /// like Unity's <c>Instantiate</c> does from a prefab.
    /// </summary>
    public sealed class FlintPrefab
    {
        internal readonly List<PrefabPart> Parts = new List<PrefabPart>();
        internal readonly List<BehaviourRecipe> Behaviours = new List<BehaviourRecipe>();

        /// <summary>Creates a prefab whose entities carry <paramref name="tag"/>; it may be null.</summary>
        public FlintPrefab(string tag = null) => Tag = tag;

        /// <summary>The tag of the entities.</summary>
        public string Tag { get; }

        /// <summary>Adds a component every instance starts with, replacing one of the same type.</summary>
        public FlintPrefab With<T>(T component) where T : unmanaged
        {
            for (var i = 0; i < Parts.Count; i++)
                if (Parts[i] is PrefabPart<T> part)
                {
                    part.Value = component;
                    return this;
                }

            Parts.Add(new PrefabPart<T> { Value = component });
            return this;
        }

        /// <summary>
        /// Adds a behaviour. <paramref name="setup"/> fills its fields and runs before every <c>Awake</c>, also when a
        /// pooled instance is used again.
        /// </summary>
        public FlintPrefab WithBehaviour<T>(Action<T> setup = null) where T : FlintBehaviour, new()
        {
            Behaviours.Add(new BehaviourRecipe<T>(setup));
            return this;
        }
    }

    internal abstract class PrefabPart
    {
        public abstract void AddTo(World world, Entity entity);
    }

    internal sealed class PrefabPart<T> : PrefabPart where T : unmanaged
    {
        public T Value;

        public override void AddTo(World world, Entity entity)
        {
            var store = world.Store<T>();
            if (store.Has(entity)) store.Set(entity, Value);
            else store.Add(entity, Value);
        }
    }

    internal abstract class BehaviourRecipe
    {
        public abstract FlintBehaviour Create();
        public abstract void Setup(FlintBehaviour behaviour);
    }

    internal sealed class BehaviourRecipe<T> : BehaviourRecipe where T : FlintBehaviour, new()
    {
        private readonly Action<T> setup;

        public BehaviourRecipe(Action<T> setup) => this.setup = setup;

        public override FlintBehaviour Create() => new T();

        public override void Setup(FlintBehaviour behaviour) => setup?.Invoke((T)behaviour);
    }

    // Behaviour instances of one prefab in one scene, kept for reuse.
    internal sealed class PrefabPool
    {
        public readonly Stack<FlintBehaviour>[] Free;

        public PrefabPool(int behaviours)
        {
            Free = new Stack<FlintBehaviour>[behaviours];
            for (var i = 0; i < behaviours; i++) Free[i] = new Stack<FlintBehaviour>();
        }
    }
}

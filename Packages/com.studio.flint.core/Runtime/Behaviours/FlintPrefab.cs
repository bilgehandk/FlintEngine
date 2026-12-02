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

        /// <summary>
        /// Adds a behaviour whose class is only known at run time. <paramref name="create"/> makes a new object and
        /// <paramref name="setup"/> fills it, before every <c>Awake</c>.
        /// </summary>
        public FlintPrefab WithBehaviour(Func<FlintBehaviour> create, Action<FlintBehaviour> setup = null)
        {
            Behaviours.Add(new FactoryRecipe(create ?? throw new ArgumentNullException(nameof(create)), setup));
            return this;
        }
    }

    /// <summary>
    /// A field that names a prefab made in the Unity editor. The Inspector shows it as a slot for a prefab with a
    /// Flint entity on it; baking the scene brings the prefab along.
    /// </summary>
    [Serializable]
    public struct FlintPrefabRef
    {
        /// <summary>The identifier of the prefab asset.</summary>
        public string guid;

        /// <summary>Whether a prefab was chosen.</summary>
        public bool IsSet => !string.IsNullOrEmpty(guid);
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

    internal sealed class FactoryRecipe : BehaviourRecipe
    {
        private readonly Func<FlintBehaviour> create;
        private readonly Action<FlintBehaviour> setup;

        public FactoryRecipe(Func<FlintBehaviour> create, Action<FlintBehaviour> setup)
        {
            this.create = create;
            this.setup = setup;
        }

        public override FlintBehaviour Create() => create();

        public override void Setup(FlintBehaviour behaviour) => setup?.Invoke(behaviour);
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

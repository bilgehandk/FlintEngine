#if UNITY_EDITOR || FLINT_STUDIO_APP
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Flint.Core;
using Flint.Host;
using Unity.Collections;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>
    /// What the Play Inspector and Studio's debugger show of a running game: its entities, and the components and scripts of the selected one.
    /// <see cref="Refresh"/> takes it from the game; nothing here is kept in step by itself.
    /// </summary>
    public sealed class PlayModel : IDisposable
    {
        private readonly List<Entity> shown = new List<Entity>();
        private readonly List<object> components = new List<object>();
        private readonly List<FlintBehaviour> scripts = new List<FlintBehaviour>();
        private readonly List<FlintBehaviour> found = new List<FlintBehaviour>();
        private NativeList<Entity> all = new NativeList<Entity>(Allocator.Persistent);
        private World world;
        private BehaviourScene scene;
        private IEntityNames names;

        /// <summary>The entities that match <see cref="Filter"/>, in slot order.</summary>
        public IReadOnlyList<Entity> Entities => shown;

        /// <summary>Only entities whose <see cref="Label"/> contains this are listed; case does not matter.</summary>
        public string Filter { get; set; } = "";

        /// <summary>The entity whose parts are shown; it is forgotten once it is not alive.</summary>
        public Entity Selected { get; set; }

        /// <summary>Copies of the components of the selected entity; change one and <see cref="Write"/> it.</summary>
        public IReadOnlyList<object> Components => components;

        /// <summary>The scripts of the selected entity themselves.</summary>
        public IReadOnlyList<FlintBehaviour> Scripts => scripts;

        /// <summary>Reads the game of a loop; null empties the model.</summary>
        public void Refresh(HostLoop loop)
        {
            shown.Clear();
            components.Clear();
            scripts.Clear();
            world = loop?.World;
            scene = (loop?.App as ISceneApp)?.Scene;
            names = loop?.App as IEntityNames;
            if (world == null)
            {
                Selected = Entity.Null;
                return;
            }

            world.CollectEntities(all);
            for (var i = 0; i < all.Length; i++)
                if (string.IsNullOrEmpty(Filter) || Label(all[i]).IndexOf(Filter, StringComparison.OrdinalIgnoreCase) >= 0)
                    shown.Add(all[i]);
            if (!world.IsAlive(Selected))
            {
                Selected = Entity.Null;
                return;
            }

            world.CopyComponents(Selected, components);
            scene?.ScriptsOf(Selected, scripts);
        }

        /// <summary>Slot, name, tag and script names of an entity.</summary>
        public string Label(Entity entity)
        {
            var text = new StringBuilder("#").Append(entity.Index);
            var name = names?.NameOf(entity);
            if (name != null) text.Append("  ").Append(name);
            if (scene == null) return text.ToString();
            var tag = scene.TagOf(entity);
            if (tag != null) text.Append("  ").Append(tag);
            scene.ScriptsOf(entity, found);
            for (var i = 0; i < found.Count; i++) text.Append(i == 0 ? "  ·  " : ", ").Append(found[i].GetType().Name);
            return text.ToString();
        }

        /// <summary>Writes a changed component back to the selected entity. False when it no longer has one.</summary>
        public bool Write(object component) => world != null && world.WriteComponent(Selected, component);

        /// <summary>The fields Unity's Inspector would show: public ones and those marked <c>SerializeField</c>.</summary>
        public static IReadOnlyList<FieldInfo> FieldsOf(Type type)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));
            var fields = new List<FieldInfo>();
            for (; type != null && type != typeof(object) && type != typeof(ValueType) && type != typeof(FlintBehaviour); type = type.BaseType)
            {
                var declared = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                var at = 0;
                foreach (var field in declared)
                    if (!field.IsInitOnly && !field.IsNotSerialized && (field.IsPublic || field.IsDefined(typeof(SerializeField))))
                        fields.Insert(at++, field);
            }

            return fields;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (all.IsCreated) all.Dispose();
        }
    }
}
#endif

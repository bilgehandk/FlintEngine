using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>An entity and how many parents it has above it.</summary>
    public readonly struct SceneNode
    {
        internal SceneNode(SceneEntity entity, int depth)
        {
            Entity = entity;
            Depth = depth;
        }

        /// <summary>The entity.</summary>
        public SceneEntity Entity { get; }
        /// <summary>Zero for an entity without a parent.</summary>
        public int Depth { get; }
    }

    /// <summary>
    /// Parents and children of a scene being edited. A scene file writes both where a child sits within its parent and
    /// where that puts it in the world; the editor keeps the two in step, with the rules of <see cref="Frame2D"/>.
    /// </summary>
    public static class SceneHierarchy
    {
        internal const string Child = "flint.child";
        private const string Position = "flint.position";
        private const string Sprite = "flint.sprite";
        // Numbers closer than this are the same place; written values are rounded well below it.
        private const float Tolerance = 1e-4f;

        /// <summary>Every entity, each directly followed by its children, in file order otherwise.</summary>
        public static IReadOnlyList<SceneNode> Tree(SceneDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            var entities = document.Entities;
            var parents = Parents(entities);
            var children = new Dictionary<int, List<SceneEntity>>();
            foreach (var entity in entities)
            {
                if (!parents.TryGetValue(entity.Id, out var parent)) continue;
                if (!children.TryGetValue(parent.Id, out var list)) children.Add(parent.Id, list = new List<SceneEntity>());
                list.Add(entity);
            }

            var result = new List<SceneNode>(entities.Count);
            var listed = new HashSet<int>();

            void Visit(SceneEntity entity, int depth)
            {
                if (!listed.Add(entity.Id)) return;
                result.Add(new SceneNode(entity, depth));
                if (!children.TryGetValue(entity.Id, out var list)) return;
                foreach (var child in list) Visit(child, depth + 1);
            }

            foreach (var entity in entities)
                if (!parents.ContainsKey(entity.Id)) Visit(entity, 0);
            // A file written by hand may hold a circle of parents, which no root reaches.
            foreach (var entity in entities) Visit(entity, 0);
            return result;
        }

        /// <summary>The place, turn and size in the world of an entity's parent; null without a parent.</summary>
        public static Frame2D? ParentFrame(SceneDocument document, int id)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            return Parents(document.Entities).TryGetValue(id, out var parent) && parent.Component(Position) != null
                ? Written(document, parent)
                : (Frame2D?)null;
        }

        /// <summary>
        /// Where an entity is drawn while <paramref name="pose"/> holds it or one of its parents; false when the pose
        /// does not touch it.
        /// </summary>
        public static bool TryPosedFrame(SceneDocument document, int id, ScenePose pose, out Frame2D frame)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            frame = default;
            var entity = document.Find(id);
            if (pose == null || entity?.Component(Position) == null) return false;
            if (document.Entities.Count == 0) return false;
            // The entity and its parents, as far up as they can be followed.
            var chain = new List<SceneEntity> { entity };
            var posed = entity.Name == pose.Entity;
            var parents = Parents(document.Entities);
            while (chain.Count <= parents.Count && parents.TryGetValue(chain[chain.Count - 1].Id, out var parent)
                                                && parent.Component(Position) != null)
            {
                chain.Add(parent);
                posed |= parent.Name == pose.Entity;
            }

            if (!posed) return false;
            var top = chain[chain.Count - 1];
            frame = Written(document, top);
            if (top.Name == pose.Entity) frame = pose.Apply(frame);
            for (var i = chain.Count - 2; i >= 0; i--)
            {
                var local = Local(document, chain[i]);
                frame = frame.ToWorld(chain[i].Name == pose.Entity ? pose.Apply(local) : local);
            }

            return true;
        }

        // The world place the file writes for an entity with a position; without a sprite, that of a child comes from
        // its parent.
        private static Frame2D Written(SceneDocument document, SceneEntity entity)
        {
            var position = Vector(document, entity, Position, "Value");
            if (entity.Component(Sprite) != null)
                return new Frame2D(position, Number(document, entity, Sprite, "Rotation"), Vector(document, entity, Sprite, "Scale"));
            var parents = Parents(document.Entities);
            if (!parents.TryGetValue(entity.Id, out var parent) || IsBelow(parents, entity.Id, entity.Id) || parent.Component(Position) == null)
                return new Frame2D(position, 0, 1);
            var world = Written(document, parent).ToWorld(Local(document, entity));
            return new Frame2D(position, world.Rotation, world.Scale);
        }

        private static Frame2D Local(SceneDocument document, SceneEntity entity) =>
            new Frame2D(Vector(document, entity, Child, "Position"), Number(document, entity, Child, "Rotation"),
                Vector(document, entity, Child, "Scale"));

        private static SceneValue Value(SceneDocument document, SceneEntity entity, string key, string field) =>
            entity.Component(key)?.Written(field) ?? document.Description(key).Field(field).Default;

        private static float Number(SceneDocument document, SceneEntity entity, string key, string field) =>
            (float)Value(document, entity, key, field).AsNumber();

        private static float2 Vector(SceneDocument document, SceneEntity entity, string key, string field)
        {
            var parts = Value(document, entity, key, field).AsVector(2, document.Description(key).Field(field).Default.AsVector(2));
            return new float2(parts[0], parts[1]);
        }

        /// <summary>The entities below one, however deep, in file order.</summary>
        public static IReadOnlyList<SceneEntity> Descendants(IReadOnlyList<SceneEntity> entities, int id)
        {
            if (entities == null) throw new ArgumentNullException(nameof(entities));
            var parents = Parents(entities);
            var result = new List<SceneEntity>();
            foreach (var entity in entities)
                if (entity.Id != id && IsBelow(parents, entity.Id, id)) result.Add(entity);
            return result;
        }

        internal static bool IsBelow(IReadOnlyList<SceneEntity> entities, int id, int ancestor) => IsBelow(Parents(entities), id, ancestor);

        private static bool IsBelow(Dictionary<int, SceneEntity> parents, int id, int ancestor)
        {
            // No chain is longer than the scene, unless it runs in a circle.
            for (var step = 0; step <= parents.Count && parents.TryGetValue(id, out var parent); step++)
            {
                if (parent.Id == ancestor) return true;
                id = parent.Id;
            }

            return false;
        }

        // The parent of every entity that names one that exists.
        private static Dictionary<int, SceneEntity> Parents(IReadOnlyList<SceneEntity> entities)
        {
            var result = new Dictionary<int, SceneEntity>();
            Dictionary<string, SceneEntity> named = null;
            foreach (var entity in entities)
            {
                var name = entity.Component(Child)?.Written("Parent")?.AsText();
                if (name == null) continue;
                if (named == null)
                {
                    named = new Dictionary<string, SceneEntity>(StringComparer.Ordinal);
                    foreach (var other in entities)
                        if (other.Name.Length > 0) named[other.Name] = other;
                }

                if (named.TryGetValue(name, out var parent)) result[entity.Id] = parent;
            }

            return result;
        }

        /// <summary>
        /// Brings <paramref name="after"/>, the entities as a change left them, in step. Where the change gave a child
        /// another parent or moved it, its local place follows; otherwise its place in the world follows its local
        /// place and its parent. <paramref name="before"/> is null for a file that was just read, which is not refused.
        /// </summary>
        internal static void Settle(SceneDocument document, IReadOnlyList<SceneEntity> before, List<SceneEntity> after)
        {
            var parents = Parents(after);
            if (parents.Count == 0) return;
            if (before != null)
                foreach (var pair in parents)
                    if (pair.Key == pair.Value.Id || IsBelow(parents, pair.Key, pair.Key))
                        throw new FlintAssetException("An entity cannot be its own parent, nor the parent of its own parent.");

            var settling = new Settling(document, before, after, parents);
            for (var i = 0; i < after.Count; i++) settling.Place(after[i].Id, 0);
        }

        private sealed class Settling
        {
            private readonly SceneDocument document;
            private readonly List<SceneEntity> after;
            private readonly Dictionary<int, SceneEntity> parents;
            private readonly Dictionary<int, SceneEntity> earlier = new Dictionary<int, SceneEntity>();
            private readonly Dictionary<int, SceneEntity> earlierParents;
            private readonly Dictionary<int, int> index = new Dictionary<int, int>();
            private readonly Dictionary<int, Frame2D> frames = new Dictionary<int, Frame2D>();

            public Settling(SceneDocument document, IReadOnlyList<SceneEntity> before, List<SceneEntity> after,
                Dictionary<int, SceneEntity> parents)
            {
                this.document = document;
                this.after = after;
                this.parents = parents;
                for (var i = 0; i < after.Count; i++) index[after[i].Id] = i;
                if (before == null) return;
                foreach (var entity in before) earlier[entity.Id] = entity;
                earlierParents = Parents(before);
            }

            // Places an entity after its parents and returns its world frame; null without a position.
            public Frame2D? Place(int id, int depth)
            {
                if (frames.TryGetValue(id, out var known)) return known;
                var entity = after[index[id]];
                if (entity.Component(Position) == null) return null;
                var own = World(entity, new Frame2D(0, 0, 1));
                if (!parents.TryGetValue(id, out var parent) || depth > after.Count) return Keep(id, own);
                var above = Place(parent.Id, depth + 1);
                if (above == null) return Keep(id, own);

                var local = Local(document, entity);
                var current = World(entity, above.Value.ToWorld(local));
                if (KeepsItsPlace(entity, parent.Id, local))
                {
                    Write(id, Child, local, above.Value.ToLocal(current), "Position", "Rotation", "Scale");
                    return Keep(id, current);
                }

                var placed = above.Value.ToWorld(local);
                if (entity.Component(Position) != null) WriteVector(id, Position, "Value", current.Position, placed.Position);
                if (entity.Component(Sprite) != null)
                {
                    WriteNumber(id, Sprite, "Rotation", current.Rotation, placed.Rotation);
                    WriteVector(id, Sprite, "Scale", current.Scale, placed.Scale);
                }

                return Keep(id, placed);
            }

            private Frame2D? Keep(int id, Frame2D frame)
            {
                frames[id] = frame;
                return frame;
            }

            // Whether the change asks for the child to stay where it now is, rather than at its local place.
            private bool KeepsItsPlace(SceneEntity entity, int parent, in Frame2D local)
            {
                if (earlierParents == null || !earlier.TryGetValue(entity.Id, out var old)) return false;
                var oldLocal = old.Component(Child) == null ? new Frame2D(0, 0, 1) : Local(document, old);
                if (!Same(oldLocal, local)) return false;
                if (!earlierParents.TryGetValue(entity.Id, out var oldParent) || oldParent.Id != parent) return true;
                // Only what both states have can be said to have moved.
                if (old.Component(Position) != null && !Same(Vector(document, old, Position, "Value"), Vector(document, entity, Position, "Value")))
                    return true;
                return old.Component(Sprite) != null && entity.Component(Sprite) != null
                       && (!Same(Number(document, old, Sprite, "Rotation"), Number(document, entity, Sprite, "Rotation"))
                           || !Same(Vector(document, old, Sprite, "Scale"), Vector(document, entity, Sprite, "Scale")));
            }

            // What the file writes for the entity; without a sprite, turn and size are those of the fallback.
            private Frame2D World(SceneEntity entity, in Frame2D fallback)
            {
                var sprite = entity.Component(Sprite) != null;
                return new Frame2D(Vector(document, entity, Position, "Value"),
                    sprite ? Number(document, entity, Sprite, "Rotation") : fallback.Rotation,
                    sprite ? Vector(document, entity, Sprite, "Scale") : fallback.Scale);
            }

            private void Write(int id, string key, in Frame2D old, in Frame2D next, string position, string rotation, string scale)
            {
                WriteVector(id, key, position, old.Position, next.Position);
                WriteNumber(id, key, rotation, old.Rotation, next.Rotation);
                WriteVector(id, key, scale, old.Scale, next.Scale);
            }

            private void WriteVector(int id, string key, string field, float2 old, float2 next)
            {
                if (!Same(old, next)) Set(id, key, field, SceneValue.Vector(Rounded(next.x), Rounded(next.y)));
            }

            private void WriteNumber(int id, string key, string field, float old, float next)
            {
                if (!Same(old, next)) Set(id, key, field, SceneValue.Number(Rounded(next)));
            }

            private void Set(int id, string key, string field, SceneValue value)
            {
                var entity = after[index[id]];
                var components = new List<SceneComponent>(entity.Components);
                var at = components.FindIndex(component => component.Key == key);
                components[at] = components[at].With(field, value);
                after[index[id]] = entity.WithComponents(components);
            }

            // Adding zero turns a negative zero into a plain one.
            private static float Rounded(float value) => (float)Math.Round(value, 5) + 0f;

            private static bool Same(float a, float b) => math.abs(a - b) <= Tolerance;

            private static bool Same(float2 a, float2 b) => math.all(math.abs(a - b) <= Tolerance);

            private static bool Same(in Frame2D a, in Frame2D b) =>
                Same(a.Position, b.Position) && Same(a.Rotation, b.Rotation) && Same(a.Scale, b.Scale);
        }
    }
}

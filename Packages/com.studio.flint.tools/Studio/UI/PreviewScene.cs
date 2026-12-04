using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    // The sprites of a document as components of a world of its own, rebuilt for every picture.
    internal sealed class PreviewScene : IDisposable
    {
        private readonly World world;
        private readonly ComponentStore<Sprite2D> sprites;
        private readonly ComponentStore<Position2D> positions;
        private readonly ComponentStore<Sliced2D> slices;
        private readonly ComponentStore<Mask2D> masks;
        private readonly ComponentStore<Masked2D> masked;
        private readonly List<Entity> entities = new List<Entity>();
        private readonly Dictionary<string, int> names = new Dictionary<string, int>(StringComparer.Ordinal);
        private int named;

        public PreviewScene(int capacity)
        {
            Capacity = capacity;
            world = new World(capacity);
            sprites = world.Register<Sprite2D>(capacity);
            positions = world.Register<Position2D>(capacity);
            slices = world.Register<Sliced2D>(capacity);
            masks = world.Register<Mask2D>(capacity);
            masked = world.Register<Masked2D>(capacity);
        }

        public int Capacity { get; }

        // Starts over with this many entities without components.
        public void Clear(int count)
        {
            foreach (var entity in entities) world.DestroyEntity(entity);
            entities.Clear();
            names.Clear();
            named = 0;
            for (var i = 0; i < count; i++) entities.Add(world.CreateEntity());
        }

        // Names the entities in order, so that masks may be referred to before they are added.
        public void Name(string name)
        {
            if (!string.IsNullOrEmpty(name)) names[name] = named;
            named++;
        }

        public void AddMask(int index, SceneDocument document, int id, ScenePose pose)
        {
            var size = document.Get(id, "flint.mask", "Size")?.AsVector(2);
            var at = document.Get(id, "flint.position", "Value")?.AsVector(2);
            if (size == null || at == null) return;
            var position = new float2(at[0], at[1]);
            if (SceneHierarchy.TryPosedFrame(document, id, pose, out var posed)) position = posed.Position;
            masks.Add(entities[index], new Mask2D { Size = new float2(size[0], size[1]) });
            Place(entities[index], position);
        }

        public void AddSprite(int index, SceneDocument document, int id, in Sprite2D sprite, float2 position)
        {
            var entity = entities[index];
            sprites.Add(entity, sprite);
            Place(entity, position);
            var size = document.Get(id, "flint.sliced", "Size")?.AsVector(2);
            if (size != null)
            {
                var border = document.Get(id, "flint.sliced", "Border").AsVector(4);
                slices.Add(entity, new Sliced2D
                {
                    Size = new float2(size[0], size[1]), Border = new float4(border[0], border[1], border[2], border[3]),
                });
            }

            if (document.Get(id, "flint.masked", "Mask") is SceneValue mask)
                masked.Add(entity, new Masked2D
                {
                    Mask = mask.AsText() != null && names.TryGetValue(mask.AsText(), out var found) ? entities[found] : Entity.Null,
                });
        }

        public void Prepare(SpriteRenderQueue queue, SpriteTable table, in Rect2D view, SpriteStream stream)
        {
            queue.Slices = slices;
            queue.Masks = masks;
            queue.Masked = masked;
            queue.Prepare(sprites, positions, table, view, stream);
        }

        public void Dispose() => world.Dispose();

        private void Place(Entity entity, float2 position)
        {
            if (!positions.Has(entity)) positions.Add(entity, new Position2D { Value = position });
        }
    }
}

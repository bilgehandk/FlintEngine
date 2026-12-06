using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>
    /// Finds entities in the scene view. An entity with a position and a known sprite covers that sprite's quad; one with
    /// only a position is a round marker.
    /// </summary>
    public static class ScenePicker
    {
        /// <summary>The id of the entity drawn on top at a world point, or -1.</summary>
        public static int Pick(SceneDocument document, Func<string, SpriteInfo?> sprites, float2 point, float markerRadius,
            ScenePose pose = null, Func<int, bool> hidden = null)
        {
            var found = -1;
            (int layer, int sorted, float depth, int index) top = default;
            for (var i = 0; i < document.Entities.Count; i++)
            {
                var id = document.Entities[i].Id;
                if (hidden != null && hidden(id)) continue;
                if (!TryShape(document, sprites, id, out var shape, pose)) continue;
                if (shape.Marker ? math.distance(point, shape.Position) > markerRadius : !shape.Contains(point)) continue;

                // The renderer's order: layer, then unsorted below Y sorted, then lower positions on top, then file order.
                var key = (shape.Marker ? int.MinValue : shape.Layer, shape.YSort ? 1 : 0, shape.YSort ? -shape.Position.y : 0, i);
                if (found >= 0 && key.CompareTo(top) < 0) continue;
                found = id;
                top = key;
            }

            return found;
        }

        /// <summary>Ids of the entities a world rectangle touches, in file order.</summary>
        public static IReadOnlyList<int> PickArea(SceneDocument document, Func<string, SpriteInfo?> sprites, Rect2D area, float markerRadius,
            ScenePose pose = null, Func<int, bool> hidden = null)
        {
            var result = new List<int>();
            foreach (var entity in document.Entities)
            {
                if (hidden != null && hidden(entity.Id)) continue;
                if (!TryBounds(document, sprites, entity.Id, markerRadius, out var bounds, pose)) continue;
                if (math.all(bounds.Min <= area.Max & area.Min <= bounds.Max)) result.Add(entity.Id);
            }

            return result;
        }

        /// <summary>
        /// The sprite component of an entity with a position, as the renderer takes it; false when there is none or no
        /// sprite is chosen. <see cref="Sprite2D.Sprite"/> is left empty: resolve <paramref name="name"/>. With a
        /// <paramref name="pose"/>, its entity is read as the clip has it.
        /// </summary>
        public static bool TryReadSprite(SceneDocument document, int id, out string name, out Sprite2D sprite, out float2 position,
            ScenePose pose = null)
        {
            sprite = default;
            position = default;
            name = document.Get(id, "flint.sprite", "Sprite")?.AsText();
            var at = document.Get(id, "flint.position", "Value");
            if (name == null || at == null) return false;
            var parts = at.AsVector(2);
            position = new float2(parts[0], parts[1]);
            var scale = document.Get(id, "flint.sprite", "Scale").AsVector(2);
            var flags = document.Get(id, "flint.sprite", "Flags");
            var sorted = flags.AsText() != null ? flags.AsText().Contains(nameof(SpriteFlags.YSort)) : ((int)flags.AsNumber() & 1) != 0;
            var size = new float2(scale[0], scale[1]);
            var tilt = document.Get(id, "flint.tilt", "Angles")?.AsVector(2);
            var angles = tilt == null ? float2.zero : new float2(tilt[0], tilt[1]);
            var rotation = (float)document.Get(id, "flint.sprite", "Rotation").AsNumber();
            var color = document.Get(id, "flint.sprite", "Color").AsColor();
            if (Posed(document, id, pose)) pose.Change(ref size, ref angles, ref rotation, ref color);
            if (SceneHierarchy.TryPosedFrame(document, id, pose, out var posed))
            {
                position = posed.Position;
                rotation = posed.Rotation;
                size = posed.Scale;
            }

            var turn = math.cos(angles.yx);
            var back = document.Get(id, "flint.back", "Sprite")?.AsText();
            if (turn.x * turn.y < 0 && back != null)
            {
                name = back;
                turn = math.abs(turn);
            }

            sprite = new Sprite2D
            {
                // The same foreshortening, and the same far side, as the renderer.
                Scale = size * turn,
                Rotation = rotation,
                Layer = SceneLayer.Value(document.Layers, document.Get(id, "flint.sprite", "Layer")),
                Color = color,
                Flags = sorted ? SpriteFlags.YSort : SpriteFlags.None,
            };
            return true;
        }

        private static bool Posed(SceneDocument document, int id, ScenePose pose) => pose != null && document.Find(id).Name == pose.Entity;

        /// <summary>The axis aligned bounds of what an entity covers; false when it has no position.</summary>
        public static bool TryBounds(SceneDocument document, Func<string, SpriteInfo?> sprites, int id, float markerRadius, out Rect2D bounds,
            ScenePose pose = null)
        {
            bounds = default;
            if (!TryShape(document, sprites, id, out var shape, pose)) return false;
            if (shape.Marker)
            {
                bounds = new Rect2D(shape.Position - markerRadius, shape.Position + markerRadius);
                return true;
            }

            var c = SpriteCulling.Transform(shape.Sprite, shape.Info, shape.Position);
            bounds = new Rect2D(
                math.min(math.min(c.BottomLeft, c.TopLeft), math.min(c.TopRight, c.BottomRight)),
                math.max(math.max(c.BottomLeft, c.TopLeft), math.max(c.TopRight, c.BottomRight)));
            return true;
        }

        private struct Shape
        {
            public float2 Position;
            public bool Marker;
            public Sprite2D Sprite;
            public SpriteInfo Info;
            public int Layer;
            public bool YSort;

            public bool Contains(float2 point)
            {
                // Into the sprite's own axes.
                math.sincos(-Sprite.Rotation, out var sin, out var cos);
                var offset = point - Position;
                var local = new float2(cos * offset.x - sin * offset.y, sin * offset.x + cos * offset.y);
                var a = -Info.Pivot * Info.Size * Sprite.Scale;
                var b = (1 - Info.Pivot) * Info.Size * Sprite.Scale;
                return math.all(local >= math.min(a, b) - 1e-5f & local <= math.max(a, b) + 1e-5f);
            }
        }

        private static bool TryShape(SceneDocument document, Func<string, SpriteInfo?> sprites, int id, out Shape shape, ScenePose pose)
        {
            shape = default;
            var position = document.Get(id, "flint.position", "Value");
            if (position == null) return false;
            var at = position.AsVector(2);
            shape.Position = new float2(at[0], at[1]);
            if (SceneHierarchy.TryPosedFrame(document, id, pose, out var posed)) shape.Position = posed.Position;

            var info = TryReadSprite(document, id, out var name, out var sprite, out _, pose) ? sprites(name) : null;
            if (info == null)
            {
                shape.Marker = true;
                return true;
            }

            shape.Info = info.Value;
            var sliced = document.Get(id, "flint.sliced", "Size")?.AsVector(2);
            if (sliced != null) shape.Info.Size = new float2(sliced[0], sliced[1]);
            shape.Sprite = sprite;
            shape.Layer = sprite.Layer;
            shape.YSort = sprite.Flags == SpriteFlags.YSort;
            return true;
        }
    }
}

using System;
using Flint.Core;
using Flint.Host;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using Collider2D = Flint.Core.Collider2D;

namespace Flint.Studio
{
    /// <summary>The colliders of a playing game, drawn over it where its camera shows them; the selected one in yellow.</summary>
    public sealed class ColliderOverlay : VisualElement
    {
        private readonly Func<HostLoop> target;
        private readonly Func<Entity> selected;

        /// <summary>Draws over the loop <paramref name="target"/> returns; the element has to cover the picture.</summary>
        public ColliderOverlay(Func<HostLoop> target, Func<Entity> selected)
        {
            this.target = target ?? throw new ArgumentNullException(nameof(target));
            this.selected = selected ?? throw new ArgumentNullException(nameof(selected));
            name = "collider-overlay";
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            // The game moves, so the drawing follows it every frame.
            schedule.Execute(MarkDirtyRepaint).Every(16);
        }

        // How many colliders the last drawing held.
        internal int Drawn { get; private set; }

        /// <summary>Where a world point is on a picture of a size, with y downwards as panels count.</summary>
        public static float2 ToPanel(in Camera2D camera, float2 world, float2 size)
        {
            var screen = camera.WorldToScreen(world, size.x / size.y);
            return new float2(screen.x * size.x, (1 - screen.y) * size.y);
        }

        private void Draw(MeshGenerationContext context)
        {
            Drawn = 0;
            var loop = target();
            var size = (float2)contentRect.size;
            if (loop == null || !math.all(size > 0) || !(loop.Camera.HalfHeight > 0)) return;
            var world = loop.World;
            if (!world.TryStore<Collider2D>(out var colliders) || !world.TryStore<Position2D>(out var positions)) return;
            var camera = loop.Camera;
            var scale = size.y / (camera.HalfHeight * 2);
            var chosen = selected();
            var painter = context.painter2D;
            painter.lineWidth = 1.5f;
            using var entities = new NativeList<Entity>(Allocator.Temp);
            world.CollectEntities(entities);
            for (var i = 0; i < entities.Length; i++)
            {
                if (!colliders.TryGet(entities[i], out var collider) || !positions.TryGet(entities[i], out var position)) continue;
                Drawn++;
                painter.strokeColor = entities[i] == chosen ? Color.yellow : Color.green;
                var middle = (Vector2)ToPanel(camera, position.Value + collider.Offset, size);
                var half = collider.HalfSize * scale;
                painter.BeginPath();
                if (collider.Shape == ColliderShape.Circle) painter.Arc(middle, half.x, 0, 360);
                else
                {
                    painter.MoveTo(middle + new Vector2(-half.x, -half.y));
                    painter.LineTo(middle + new Vector2(half.x, -half.y));
                    painter.LineTo(middle + new Vector2(half.x, half.y));
                    painter.LineTo(middle + new Vector2(-half.x, half.y));
                    painter.ClosePath();
                }

                painter.Stroke();
            }
        }
    }
}

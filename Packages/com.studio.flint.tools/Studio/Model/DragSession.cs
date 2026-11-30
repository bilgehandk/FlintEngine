using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>
    /// Moving the selected entities with the pointer, as one undo step. The first entity snaps to the grid and the others
    /// keep their offsets to it.
    /// </summary>
    public sealed class DragSession : IDisposable
    {
        private static readonly string[] Moved = { "flint.position", "flint.previous-position" };

        private readonly SceneDocument document;
        private readonly List<(int id, string key, float2 start)> targets = new List<(int, string, float2)>();
        private readonly IDisposable gesture;

        /// <summary>Starts dragging; entities without a position are left out.</summary>
        public DragSession(SceneDocument document, IEnumerable<int> ids)
        {
            this.document = document ?? throw new ArgumentNullException(nameof(document));
            foreach (var id in ids)
            foreach (var key in Moved)
            {
                var value = document.Get(id, key, "Value");
                if (value == null) continue;
                var parts = value.AsVector(2);
                targets.Add((id, key, new float2(parts[0], parts[1])));
            }

            gesture = document.Gesture("Move");
        }

        /// <summary>Places the entities <paramref name="delta"/> world units from where the drag started.</summary>
        public void MoveBy(float2 delta, float snap)
        {
            if (targets.Count == 0) return;
            var anchor = targets[0].start;
            var applied = SceneViewport.Snap(anchor + delta, snap) - anchor;
            // Without movement the pointer has not asked for snapping either.
            if (math.all(delta == 0)) applied = 0;
            document.Change("Move", edit =>
            {
                foreach (var (id, key, start) in targets)
                {
                    var target = start + applied;
                    var current = document.Get(id, key, "Value").AsVector(2);
                    if (math.any(new float2(current[0], current[1]) != target))
                        edit.Set(id, key, "Value", SceneValue.Vector(target.x, target.y));
                }
            });
        }

        /// <summary>Ends the drag.</summary>
        public void Dispose() => gesture.Dispose();
    }
}

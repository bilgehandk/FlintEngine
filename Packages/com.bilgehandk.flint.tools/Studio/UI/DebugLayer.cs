using System;
using Flint.Host;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>What Studio lays over a playing scene to debug it: the <see cref="DebugPanel"/> and the colliders.</summary>
    public sealed class DebugLayer : VisualElement
    {
        /// <summary>Debugs the loop that <paramref name="target"/> returns.</summary>
        public DebugLayer(Func<HostLoop> target)
        {
            name = "debug-layer";
            pickingMode = PickingMode.Ignore;
            this.StretchToParentSize();
            Panel = new DebugPanel(target);
            var colliders = new ColliderOverlay(target, () => Panel.Selected);
            colliders.StretchToParentSize();
            var shown = new Toggle("Colliders") { name = "debug-colliders", value = true };
            shown.RegisterValueChangedCallback(e => colliders.style.display = e.newValue ? DisplayStyle.Flex : DisplayStyle.None);
            Panel.Insert(1, shown);
            Add(colliders);
            Add(Panel);
        }

        /// <summary>The profiler and debugger.</summary>
        public DebugPanel Panel { get; }

        /// <summary>Leaves the game as it was found and removes the layer; it cannot be used afterwards.</summary>
        public void Close()
        {
            Panel.Close();
            RemoveFromHierarchy();
        }
    }
}

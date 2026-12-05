using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// Two panes with a line between them that is dragged to resize them. One of the two keeps its size, which is
    /// remembered, and can be hidden.
    /// </summary>
    internal sealed class Dock : TwoPaneSplitView
    {
        private const string Prefix = "Flint.Studio.Dock.";
        // Smaller than this a pane cannot be told from a hidden one.
        private const float Smallest = 40;

        private readonly int kept;

        /// <param name="key">What the size is remembered as, and the name of the element.</param>
        /// <param name="kept">The pane that keeps its size when the whole grows: 0 the first, 1 the second.</param>
        /// <param name="size">That pane's size until it is changed.</param>
        public Dock(string key, int kept, float size, TwoPaneSplitViewOrientation orientation, VisualElement first, VisualElement second)
            : base(kept, SizeOf(key, size), orientation)
        {
            this.kept = kept;
            name = key;
            AddToClassList("dock");
            style.flexGrow = 1;
            var horizontal = orientation == TwoPaneSplitViewOrientation.Horizontal;
            var pane = kept == 0 ? first : second;
            if (horizontal) pane.style.minWidth = Smallest * 3;
            else pane.style.minHeight = Smallest * 2;
            pane.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (!Hidden && !this.folded) Remember(key, horizontal ? e.newRect.width : e.newRect.height);
            });
            Add(first);
            Add(second);
        }

        /// <summary>A middle pane with a resizable one on each side of it, remembered as <c>key-left</c> and <c>key-right</c>.</summary>
        public static Dock Sides(string key, VisualElement left, VisualElement middle, VisualElement right) =>
            new Dock(key + "-left", 0, 220, TwoPaneSplitViewOrientation.Horizontal, left,
                new Dock(key + "-right", 1, 320, TwoPaneSplitViewOrientation.Horizontal, middle, right));

        /// <summary>Whether the sized pane is hidden.</summary>
        public bool Hidden { get; private set; }

        /// <summary>Hides the sized pane, or shows it again at the size it had.</summary>
        public void Toggle()
        {
            Hidden = !Hidden;
            if (Hidden) CollapseChild(kept);
            else UnCollapse();
        }

        private float unfolded;

        /// <summary>Shrinks the sized pane to <paramref name="height"/> or width, or gives it back the size it had.</summary>
        public void Fold(bool folded, float size)
        {
            if (Hidden) Toggle();
            var pane = this[kept];
            var horizontal = orientation == TwoPaneSplitViewOrientation.Horizontal;
            if (folded) unfolded = horizontal ? pane.resolvedStyle.width : pane.resolvedStyle.height;
            var next = folded ? size : unfolded;
            var smallest = folded ? size : Smallest * (horizontal ? 3 : 2);
            if (horizontal) pane.style.minWidth = smallest;
            else pane.style.minHeight = smallest;
            // A folded size is not the one to come back to.
            this.folded = folded;
            fixedPaneInitialDimension = next;
        }

        private bool folded;

        internal static float SizeOf(string key, float fallback) => PlayerPrefs.GetFloat(Prefix + key, fallback);

        internal static void Remember(string key, float size)
        {
            if (size >= Smallest) PlayerPrefs.SetFloat(Prefix + key, size);
        }

        internal static void Forget(string key) => PlayerPrefs.DeleteKey(Prefix + key);
    }
}

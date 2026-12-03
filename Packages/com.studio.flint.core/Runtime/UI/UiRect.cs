using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// Where a piece of interface lies inside its parent: the five values of a Unity <c>RectTransform</c>, with the same
    /// meaning. Lengths are in design pixels.
    /// </summary>
    public struct UiRect
    {
        /// <summary>The lower left anchor, as a fraction of the parent.</summary>
        public float2 AnchorMin;
        /// <summary>The upper right anchor, as a fraction of the parent.</summary>
        public float2 AnchorMax;
        /// <summary>The point of the rectangle that <see cref="Position"/> places, as a fraction of its size.</summary>
        public float2 Pivot;
        /// <summary>How far the pivot lies from the anchors; Unity's anchored position.</summary>
        public float2 Position;
        /// <summary>How much larger than the space between the anchors the rectangle is; Unity's size delta.</summary>
        public float2 Size;

        /// <summary>A rectangle that fills its parent.</summary>
        public static UiRect Stretch => new UiRect { AnchorMax = 1, Pivot = 0.5f };

        /// <summary>
        /// The rectangle inside <paramref name="parent"/>, where one design pixel is <paramref name="unit"/> long in the
        /// units of the parent.
        /// </summary>
        public readonly Rect2D Resolve(in Rect2D parent, float unit)
        {
            var room = parent.Max - parent.Min;
            var low = parent.Min + AnchorMin * room;
            var high = parent.Min + AnchorMax * room;
            var size = high - low + Size * unit;
            var min = math.lerp(low, high, Pivot) + Position * unit - Pivot * size;
            return new Rect2D(min, min + size);
        }
    }

    /// <summary>How an interface grows with the screen; the modes of Unity's <c>CanvasScaler</c>.</summary>
    public enum UiScaleMode
    {
        /// <summary>A design pixel is always the same number of screen pixels.</summary>
        ConstantPixelSize,
        /// <summary>Follows the width, the height or a mix of both of the reference resolution.</summary>
        MatchWidthOrHeight,
        /// <summary>The reference resolution always fits on the screen.</summary>
        Expand,
        /// <summary>The reference resolution always covers the screen.</summary>
        Shrink,
    }

    /// <summary>Turns design pixels into screen pixels and world units.</summary>
    public struct UiScaler
    {
        /// <summary>How the interface grows with the screen.</summary>
        public UiScaleMode Mode;
        /// <summary>The screen the interface was designed for, in pixels.</summary>
        public float2 Reference;
        /// <summary>0 follows the width, 1 the height, with <see cref="UiScaleMode.MatchWidthOrHeight"/>.</summary>
        public float Match;
        /// <summary>Screen pixels of a design pixel with <see cref="UiScaleMode.ConstantPixelSize"/>.</summary>
        public float ConstantFactor;

        /// <summary>Screen pixels that one design pixel covers.</summary>
        public readonly float Factor(float2 screenPixels)
        {
            if (Mode == UiScaleMode.ConstantPixelSize) return ConstantFactor;
            var ratio = screenPixels / Reference;
            if (Mode == UiScaleMode.Expand) return math.cmin(ratio);
            if (Mode == UiScaleMode.Shrink) return math.cmax(ratio);
            // Averaged as powers of two, so that twice as wide and half as high even out.
            return math.exp2(math.lerp(math.log2(ratio.x), math.log2(ratio.y), Match));
        }

        /// <summary>
        /// The world length of one design pixel when the screen shows <paramref name="viewHeight"/> world units; zero for
        /// a screen without a size.
        /// </summary>
        public readonly float Unit(float2 screenPixels, float viewHeight) =>
            math.all(screenPixels > 0) ? viewHeight / screenPixels.y * Factor(screenPixels) : 0;
    }
}

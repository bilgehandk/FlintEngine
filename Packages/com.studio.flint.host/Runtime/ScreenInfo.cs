using Flint.Core;
using Unity.Mathematics;

namespace Flint.Host
{
    /// <summary>Size and safe area of the output surface.</summary>
    public readonly struct ScreenInfo
    {
        /// <summary>Size in pixels, at least 1 by 1.</summary>
        public readonly int2 Size;
        /// <summary>Unobstructed part in normalized screen space.</summary>
        public readonly Rect2D SafeArea;

        private ScreenInfo(int2 size, Rect2D safeArea)
        {
            Size = size;
            SafeArea = safeArea;
        }

        /// <summary>Width divided by height.</summary>
        public float Aspect => (float)Size.x / Size.y;

        /// <summary>
        /// Builds screen information. Sizes below one pixel (a minimized window) become one;
        /// the safe area, given in pixels, is clamped to the screen and an empty one means the whole screen.
        /// </summary>
        public static ScreenInfo FromPixels(int width, int height, Rect2D safePixels)
        {
            var size = math.max(new int2(width, height), 1);
            var min = math.saturate(safePixels.Min / size);
            var max = math.saturate(safePixels.Max / size);
            var usable = math.all(max > min);
            return new ScreenInfo(size, usable ? new Rect2D(min, max) : new Rect2D(0, 1));
        }

        /// <summary>A screen without obstructions.</summary>
        public static ScreenInfo FromPixels(int width, int height) => FromPixels(width, height, default);
    }
}

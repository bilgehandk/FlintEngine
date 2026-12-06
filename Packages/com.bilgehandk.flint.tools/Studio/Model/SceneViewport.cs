using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>The editor's view of a scene. Screen positions are in pixels from the top left, y downwards.</summary>
    public sealed class SceneViewport
    {
        /// <summary>Closest zoom.</summary>
        public const float MinHalfHeight = 0.05f;
        /// <summary>Farthest zoom.</summary>
        public const float MaxHalfHeight = 5000;

        /// <summary>World position in the middle of the view.</summary>
        public float2 Center;
        /// <summary>Half of the visible height in world units.</summary>
        public float HalfHeight = 8;
        /// <summary>Size of the view in pixels.</summary>
        public float2 Size = new float2(800, 600);

        /// <summary>Screen pixels per world unit.</summary>
        public float PixelsPerUnit => math.max(Size.y, 1) / (2 * HalfHeight);

        /// <summary>The visible world rectangle.</summary>
        public Rect2D View => new Rect2D(Center - Size * 0.5f / PixelsPerUnit, Center + Size * 0.5f / PixelsPerUnit);

        /// <summary>World position of a screen point.</summary>
        public float2 ScreenToWorld(float2 screen) => Center + (screen - Size * 0.5f) * new float2(1, -1) / PixelsPerUnit;

        /// <summary>Screen position of a world point.</summary>
        public float2 WorldToScreen(float2 world) => Size * 0.5f + (world - Center) * new float2(1, -1) * PixelsPerUnit;

        /// <summary>Zooms by a factor (below one is closer) while the world point under the cursor stays there.</summary>
        public void ZoomAt(float2 cursor, float factor)
        {
            if (!(factor > 0)) return;
            var before = ScreenToWorld(cursor);
            HalfHeight = math.clamp(HalfHeight * factor, MinHalfHeight, MaxHalfHeight);
            Center += before - ScreenToWorld(cursor);
        }

        /// <summary>Moves the view so that the world follows a pointer that moved by this many pixels.</summary>
        public void Pan(float2 pixels) => Center -= pixels * new float2(1, -1) / PixelsPerUnit;

        /// <summary>Centers a rectangle and zooms until it fits, with <paramref name="margin"/> as a size factor.</summary>
        public void Frame(in Rect2D area, float margin = 1.2f)
        {
            Center = (area.Min + area.Max) * 0.5f;
            var half = (area.Max - area.Min) * 0.5f;
            var aspect = Size.x > 0 && Size.y > 0 ? Size.x / Size.y : 1;
            var needed = math.max(half.y, half.x / aspect) * margin;
            // A single point has no size to fit: show its surroundings.
            HalfHeight = needed > 0 ? math.clamp(needed, MinHalfHeight, MaxHalfHeight) : 4;
        }

        /// <summary>
        /// Rounds to the nearest multiple of <paramref name="step"/>; with a step of zero or less only to four decimals,
        /// which is far below a pixel and keeps the file readable.
        /// </summary>
        public static float2 Snap(float2 value, float step) =>
            step > 0 ? math.round(value / step) * step : math.round(value * 10000) / 10000;
    }
}

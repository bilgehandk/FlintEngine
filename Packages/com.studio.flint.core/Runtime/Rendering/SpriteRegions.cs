using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// Arithmetic on regions of a sprite, written as (left, bottom, right, top) fractions. Shared by sliced and clipped
    /// sprites; Burst compiles it as part of the calling job.
    /// </summary>
    internal static class SpriteRegions
    {
        /// <summary>
        /// Where a length is cut by a border at each end, as fractions of the length: 0, the end of the low border, the
        /// start of the high border and 1. Borders that are longer than the length together shrink to fit it.
        /// </summary>
        public static float4 SliceCuts(float low, float high, float length)
        {
            var fit = math.min(1, length / math.max(low + high, 1e-9f));
            return new float4(0, low * fit / length, 1 - high * fit / length, 1);
        }

        /// <summary>
        /// The part of <paramref name="region"/> of an unturned picture, <paramref name="extent"/> world units large and
        /// held at <paramref name="pivot"/> on <paramref name="position"/>, that lies in <paramref name="area"/>. A
        /// negative extent is a mirrored picture. False when nothing is left.
        /// </summary>
        public static bool TryCut(float4 region, float2 pivot, float2 extent, float2 position, in Rect2D area, out float4 cut)
        {
            cut = default;
            if (math.any(extent == 0)) return false;
            // The area in fractions of the picture; a mirrored picture turns it around.
            var a = (area.Min - position) / extent + pivot;
            var b = (area.Max - position) / extent + pivot;
            cut = new float4(math.max(region.xy, math.min(a, b)), math.min(region.zw, math.max(a, b)));
            return math.all(cut.zw > cut.xy);
        }

        /// <summary>Whether the middle of the region, with the picture turned, lies in the area.</summary>
        public static bool CenterInside(float4 region, float2 pivot, float2 extent, float2 position, float rotation, in Rect2D area)
        {
            var middle = ((region.xy + region.zw) * 0.5f - pivot) * extent;
            math.sincos(rotation, out var sin, out var cos);
            var center = position + new float2(cos * middle.x - sin * middle.y, sin * middle.x + cos * middle.y);
            return math.all(center >= area.Min & center <= area.Max);
        }
    }
}

using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Flint.Tools
{
    /// <summary>Places rectangles into the smallest power-of-two atlas (MaxRects, best short side fit).</summary>
    public static class AtlasPacker
    {
        private const int MinSide = 16;

        /// <summary>
        /// Packs rectangles that each keep <paramref name="padding"/> free pixels on all four sides. Returns false when they
        /// do not fit into <paramref name="maxSide"/>. <paramref name="positions"/> are the lower left corners of the
        /// rectangles themselves, in input order. The result depends only on the arguments.
        /// </summary>
        public static bool TryPack(IReadOnlyList<int2> sizes, int padding, int maxSide, out int2 atlasSize, out int2[] positions)
        {
            if (sizes == null) throw new ArgumentNullException(nameof(sizes));
            if (padding < 0) throw new ArgumentException("Padding cannot be negative.", nameof(padding));
            if (maxSide < 1) throw new ArgumentException("The atlas needs a positive size.", nameof(maxSide));

            long area = 0;
            var order = new int[sizes.Count];
            for (var i = 0; i < sizes.Count; i++)
            {
                if (math.any(sizes[i] < 1)) throw new ArgumentException($"Rectangle {i} is empty.", nameof(sizes));
                area += (long)(sizes[i].x + 2 * padding) * (sizes[i].y + 2 * padding);
                order[i] = i;
            }

            // Large rectangles first; the index keeps the order total and therefore deterministic.
            Array.Sort(order, (a, b) =>
            {
                var bySide = math.cmax(sizes[b]).CompareTo(math.cmax(sizes[a]));
                if (bySide != 0) return bySide;
                var byArea = (sizes[b].x * sizes[b].y).CompareTo(sizes[a].x * sizes[a].y);
                return byArea != 0 ? byArea : a.CompareTo(b);
            });

            var candidates = new List<int2>();
            for (var width = MinSide; width <= maxSide; width *= 2)
                for (var height = MinSide; height <= maxSide; height *= 2)
                    if ((long)width * height >= area) candidates.Add(new int2(width, height));
            // Smallest area, then the squarest, then wider than tall.
            candidates.Sort((a, b) =>
            {
                var byArea = ((long)a.x * a.y).CompareTo((long)b.x * b.y);
                if (byArea != 0) return byArea;
                var bySide = math.cmax(a).CompareTo(math.cmax(b));
                return bySide != 0 ? bySide : b.x.CompareTo(a.x);
            });

            foreach (var candidate in candidates)
            {
                if (!Place(sizes, order, padding, candidate, out positions)) continue;
                atlasSize = candidate;
                return true;
            }

            atlasSize = default;
            positions = null;
            return false;
        }

        private static bool Place(IReadOnlyList<int2> sizes, int[] order, int padding, int2 atlas, out int2[] positions)
        {
            positions = new int2[sizes.Count];
            var free = new List<Area> { new Area(0, atlas) };
            foreach (var index in order)
            {
                var size = sizes[index] + 2 * padding;
                var best = -1;
                var bestScore = new int4(int.MaxValue);
                for (var i = 0; i < free.Count; i++)
                {
                    var left = free[i].Max - free[i].Min - size;
                    if (math.any(left < 0)) continue;
                    var score = new int4(math.cmin(left), math.cmax(left), free[i].Min.y, free[i].Min.x);
                    if (!Less(score, bestScore)) continue;
                    best = i;
                    bestScore = score;
                }

                if (best < 0) return false;
                var used = new Area(free[best].Min, free[best].Min + size);
                positions[index] = used.Min + padding;
                Split(free, used);
            }

            return true;
        }

        // Every free area that touches the used one is replaced by the up to four maximal areas around it.
        private static void Split(List<Area> free, Area used)
        {
            var count = free.Count;
            for (var i = count - 1; i >= 0; i--)
            {
                var area = free[i];
                if (!math.all(area.Min < used.Max & used.Min < area.Max)) continue;
                free.RemoveAt(i);
                if (used.Min.x > area.Min.x) free.Add(new Area(area.Min, new int2(used.Min.x, area.Max.y)));
                if (used.Max.x < area.Max.x) free.Add(new Area(new int2(used.Max.x, area.Min.y), area.Max));
                if (used.Min.y > area.Min.y) free.Add(new Area(area.Min, new int2(area.Max.x, used.Min.y)));
                if (used.Max.y < area.Max.y) free.Add(new Area(new int2(area.Min.x, used.Max.y), area.Max));
            }

            // Areas inside other areas add nothing.
            for (var i = free.Count - 1; i >= 0; i--)
                for (var j = 0; j < free.Count; j++)
                {
                    if (i == j || !math.all(free[i].Min >= free[j].Min & free[i].Max <= free[j].Max)) continue;
                    free.RemoveAt(i);
                    break;
                }
        }

        private static bool Less(int4 a, int4 b)
        {
            for (var i = 0; i < 4; i++)
                if (a[i] != b[i]) return a[i] < b[i];
            return false;
        }

        private readonly struct Area
        {
            public readonly int2 Min;
            public readonly int2 Max;

            public Area(int2 min, int2 max)
            {
                Min = min;
                Max = max;
            }
        }
    }
}

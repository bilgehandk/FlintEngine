using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>How a tween speeds up and slows down.</summary>
    public enum Ease
    {
        /// <summary>Constant speed.</summary>
        Linear,
        /// <summary>Starts slowly.</summary>
        QuadIn,
        /// <summary>Ends slowly.</summary>
        QuadOut,
        /// <summary>Slow at both ends.</summary>
        QuadInOut,
        /// <summary>Ends very softly.</summary>
        CubicOut,
        /// <summary>A wave from one end to the other.</summary>
        SineInOut,
        /// <summary>Overshoots a little and comes back.</summary>
        BackOut,
        /// <summary>Holds the start until the very end, then jumps.</summary>
        Step,
        /// <summary>
        /// A curve of its own, given by two handles, see <see cref="Easing.Bezier"/>. Timeline keys can carry them;
        /// anywhere else it is linear.
        /// </summary>
        Curve,
    }

    /// <summary>The easing curves. Usable from Burst jobs.</summary>
    public static class Easing
    {
        private const float Overshoot = 1.70158f;

        /// <summary>
        /// The cubic Bézier from (0, 0) to (1, 1) with the handles (<c>x</c>, <c>y</c>) and (<c>z</c>, <c>w</c>), as CSS
        /// and Godot define it: how far the value has come at the share <paramref name="t"/> of the time. The handle times
        /// must lie in [0, 1]; the values may overshoot.
        /// </summary>
        public static float Bezier(float4 handles, float t)
        {
            if (!(t > 0)) return 0;
            if (t >= 1) return 1;
            // The curve's parameter at this share of the time: Newton's method, kept inside a shrinking bracket.
            var low = 0f;
            var high = 1f;
            var s = t;
            for (var i = 0; i < 24; i++)
            {
                var error = Along(handles.x, handles.z, s) - t;
                if (math.abs(error) < 1e-6f) break;
                if (error > 0) high = s;
                else low = s;
                var next = s - error / Slope(handles.x, handles.z, s);
                s = next > low && next < high ? next : 0.5f * (low + high);
            }

            return Along(handles.y, handles.w, s);
        }

        // One coordinate of the curve from 0 to 1 with the handle coordinates a and b, and its derivative.
        private static float Along(float a, float b, float s) => ((((1 + 3 * a - 3 * b) * s + (3 * b - 6 * a)) * s) + 3 * a) * s;

        private static float Slope(float a, float b, float s) => 3 * (1 + 3 * a - 3 * b) * s * s + 2 * (3 * b - 6 * a) * s + 3 * a;

        /// <summary>The curve at <paramref name="t"/>, clamped to [0, 1]; not a number counts as 0.</summary>
        public static float Apply(Ease ease, float t)
        {
            t = t > 0 ? math.min(t, 1) : 0;
            var back = t - 1;
            switch (ease)
            {
                case Ease.QuadIn: return t * t;
                case Ease.QuadOut: return t * (2 - t);
                case Ease.QuadInOut: return t < 0.5f ? 2 * t * t : 1 - 2 * back * back;
                case Ease.CubicOut: return 1 + back * back * back;
                case Ease.SineInOut: return 0.5f - 0.5f * math.cos(math.PI * t);
                case Ease.BackOut: return 1 + (Overshoot + 1) * back * back * back + Overshoot * back * back;
                case Ease.Step: return t < 1 ? 0 : 1;
                default: return t;
            }
        }
    }
}


namespace Flint.Core
{
    /// <summary>Maps the unobstructed part of a screen (notches, rounded corners) into the world.</summary>
    public static class SafeArea
    {
        /// <summary>
        /// The part of <paramref name="view"/> covered by <paramref name="normalized"/>,
        /// a rectangle in normalized screen space.
        /// </summary>
        public static Rect2D ToWorld(in Rect2D view, in Rect2D normalized)
        {
            var size = view.Max - view.Min;
            return new Rect2D(view.Min + size * normalized.Min, view.Min + size * normalized.Max);
        }
    }
}

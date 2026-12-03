using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>An orthographic, non-rotating 2D camera.</summary>
    public struct Camera2D
    {
        /// <summary>World point in the middle of the screen.</summary>
        public float2 Center;
        /// <summary>Half of the visible height in world units.</summary>
        public float HalfHeight;

        /// <summary>Creates a camera.</summary>
        public Camera2D(float2 center, float halfHeight)
        {
            Center = center;
            HalfHeight = halfHeight;
        }

        /// <summary>The visible world rectangle for a width / height ratio.</summary>
        public Rect2D View(float aspect) => Rect2D.FromCamera(Center, HalfHeight, aspect);

        /// <summary>
        /// This camera moved so that what it shows lies inside <paramref name="bounds"/>. On an axis where the view is
        /// larger than the bounds it is centered on them.
        /// </summary>
        public Camera2D ClampedTo(in Rect2D bounds, float aspect)
        {
            var half = new float2(HalfHeight * aspect, HalfHeight);
            var low = bounds.Min + half;
            var high = bounds.Max - half;
            var center = math.select(math.clamp(Center, low, high), (bounds.Min + bounds.Max) * 0.5f, low > high);
            return new Camera2D(center, HalfHeight);
        }

        /// <summary>World position of a normalized screen point, (0,0) bottom left and (1,1) top right.</summary>
        public float2 ScreenToWorld(float2 screen, float aspect)
        {
            var view = View(aspect);
            return view.Min + screen * (view.Max - view.Min);
        }

        /// <summary>Normalized screen position of a world point. The view must not be empty.</summary>
        public float2 WorldToScreen(float2 world, float aspect)
        {
            var view = View(aspect);
            return (world - view.Min) / (view.Max - view.Min);
        }

        /// <summary>Interpolates center and size; <paramref name="t"/> is clamped to [0, 1].</summary>
        public static Camera2D Lerp(in Camera2D from, in Camera2D to, float t)
        {
            // Plain floats: this runs every frame, and without Burst each float2 operator costs a call.
            t = t <= 0 ? 0 : t < 1 ? t : 1;
            Camera2D between;
            between.Center.x = from.Center.x + (to.Center.x - from.Center.x) * t;
            between.Center.y = from.Center.y + (to.Center.y - from.Center.y) * t;
            between.HalfHeight = from.HalfHeight + (to.HalfHeight - from.HalfHeight) * t;
            return between;
        }
    }
}

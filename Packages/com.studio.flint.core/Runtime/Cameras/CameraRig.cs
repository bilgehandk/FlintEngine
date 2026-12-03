using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// A camera that follows a target: it waits while the target is inside a dead zone, eases towards it, stays inside
    /// the level's bounds and shakes. Call <see cref="Step"/> in the fixed step and <see cref="At"/> when rendering.
    /// Nothing is allocated after construction.
    /// </summary>
    public sealed class CameraRig
    {
        private Camera2D previous;
        private Camera2D current;
        private float2 followed;
        private Rect2D bounds;
        private bool bounded;
        // The easing share only changes with the step length or the smoothing, so it is not worked out every step.
        private float easedStep, easedTime, eased = 1;

        /// <summary>The target may move this far from the camera on each axis before the camera follows.</summary>
        public float2 DeadZone;
        /// <summary>
        /// Seconds in which about 63 % of the remaining way is covered; 0 follows at once. It does not depend on the
        /// length of the steps.
        /// </summary>
        public float SmoothTime;
        /// <summary>The shake added on top of the following. Call <c>Shake.Add</c> when something hits.</summary>
        public CameraShake Shake;

        /// <summary>Creates a rig that sits on its target, with a shake of half a world unit seeded by <paramref name="seed"/>.</summary>
        public CameraRig(uint seed = 1)
        {
            Shake = CameraShake.Create(0.5f, seed: seed);
            previous = current = new Camera2D(0, 5);
        }

        /// <summary>Keeps what the camera shows inside <paramref name="level"/>, also while it shakes.</summary>
        public void SetBounds(in Rect2D level)
        {
            bounds = level;
            bounded = true;
        }

        /// <summary>Lets the camera go anywhere again.</summary>
        public void ClearBounds() => bounded = false;

        /// <summary>Puts the camera on the target at once, with nothing to interpolate from: for the start of a level.</summary>
        public void Snap(float2 target, float halfHeight, float aspect)
        {
            followed = Held(target, halfHeight, aspect);
            current = new Camera2D(Held(followed + Shake.Offset, halfHeight, aspect), halfHeight);
            previous = current;
        }

        /// <summary>Follows the target for one fixed step on a screen of the given width / height ratio.</summary>
        public void Step(float2 target, float halfHeight, float aspect, float deltaTime)
        {
            previous = current;
            if (deltaTime != easedStep || SmoothTime != easedTime)
            {
                easedStep = deltaTime;
                easedTime = SmoothTime;
                eased = SmoothTime > 0 ? 1 - math.exp(-deltaTime / SmoothTime) : 1;
            }

            // Axis by axis in plain floats: where nothing is compiled by Burst, each float2 operator costs a call.
            followed.x = Followed(followed.x, target.x, DeadZone.x);
            followed.y = Followed(followed.y, target.y, DeadZone.y);
            Shake.Step(deltaTime);
            var offset = Shake.Offset;
            float2 shaken;
            shaken.x = followed.x + offset.x;
            shaken.y = followed.y + offset.y;
            if (bounded)
            {
                var halfWidth = halfHeight * aspect;
                Hold(bounds.Min.x + halfWidth, bounds.Max.x - halfWidth, ref followed.x, ref shaken.x);
                Hold(bounds.Min.y + halfHeight, bounds.Max.y - halfHeight, ref followed.y, ref shaken.y);
            }

            current.Center = shaken;
            current.HalfHeight = halfHeight;
        }

        // One axis of one step: wait inside the dead zone, otherwise cover the eased share of the way.
        private float Followed(float from, float target, float deadZone)
        {
            var away = target - from;
            if (away > deadZone) away -= deadZone;
            else if (away < -deadZone) away += deadZone;
            else return from;
            return from + away * eased;
        }

        // The same rule as Camera2D.ClampedTo on one axis, with the limits worked out once for both centers.
        private static void Hold(float low, float high, ref float followed, ref float shaken)
        {
            if (low > high) low = high = (low + high) * 0.5f;
            followed = followed < low ? low : followed > high ? high : followed;
            shaken = shaken < low ? low : shaken > high ? high : shaken;
        }

        /// <summary>The camera to render with, between the previous step (0) and the last one (1).</summary>
        public Camera2D At(float alpha) => Camera2D.Lerp(previous, current, alpha);

        private float2 Held(float2 center, float halfHeight, float aspect) =>
            bounded ? new Camera2D(center, halfHeight).ClampedTo(bounds, aspect).Center : center;
    }
}

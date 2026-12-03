using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// A screen shake driven by "trauma": hits add to it, time takes it away, and the offset grows with its square, so a
    /// small hit is barely felt and a big one is. The same seed and the same steps give the same wobble.
    /// A value type with no allocations: keep it in a field and call <see cref="Step"/> once per fixed step.
    /// </summary>
    public struct CameraShake
    {
        private float2 previous;
        private float time;
        private uint seed;

        /// <summary>The largest offset on each axis, in world units, at full trauma.</summary>
        public float Amplitude;
        /// <summary>How fast the offset wobbles, in changes of direction per second.</summary>
        public float Frequency;
        /// <summary>Trauma lost per second.</summary>
        public float Decay;

        /// <summary>How shaken the camera is now, from 0 to 1.</summary>
        public float Trauma { get; private set; }

        /// <summary>The offset of the last step, to add to the camera's center.</summary>
        public float2 Offset { get; private set; }

        /// <summary>Creates a shake that is at rest.</summary>
        public static CameraShake Create(float amplitude, float frequency = 18, float decay = 1.8f, uint seed = 1) =>
            new CameraShake { Amplitude = amplitude, Frequency = frequency, Decay = decay, seed = seed * 0x9E3779B1u };

        /// <summary>Adds trauma; the total stays between 0 and 1.</summary>
        public void Add(float trauma) => Trauma = math.saturate(Trauma + trauma);

        /// <summary>Stops at once.</summary>
        public void Reset()
        {
            Trauma = 0;
            Offset = previous = 0;
        }

        /// <summary>Advances the shake by <paramref name="deltaTime"/> seconds.</summary>
        public void Step(float deltaTime)
        {
            previous = Offset;
            time += deltaTime;
            var trauma = Trauma - Decay * deltaTime;
            if (!(trauma > 0))
            {
                Trauma = 0;
                Offset = default;
                return;
            }

            Trauma = trauma;

            // Smooth value noise: a random point per change of direction, eased from one to the next. It is far cheaper
            // than gradient noise and a shake needs no more.
            var at = time * Frequency;
            var step = (uint)at;
            var share = at - step;
            share = share * share * (3 - 2 * share);
            var from = Point(step);
            var to = Point(step + 1);
            var strength = Amplitude * Trauma * Trauma;
            float2 offset;
            offset.x = (from.x + (to.x - from.x) * share) * strength;
            offset.y = (from.y + (to.y - from.y) * share) * strength;
            Offset = offset;
        }

        // Two numbers in [-1, 1] that only depend on the seed and the step.
        private float2 Point(uint step)
        {
            var hash = (step + seed) * 0x85EBCA6Bu;
            hash ^= hash >> 15;
            hash *= 0xC2B2AE35u;
            hash ^= hash >> 13;
            float2 point;
            point.x = (hash & 0xFFFF) * (2f / 65535f) - 1;
            point.y = (hash >> 16) * (2f / 65535f) - 1;
            return point;
        }

        /// <summary>The offset between the previous step (0) and the last one (1), for rendering between steps.</summary>
        public float2 OffsetAt(float alpha) => math.lerp(previous, Offset, math.saturate(alpha));
    }
}

using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// How the particles of one effect are born, move and look. Ranges are (lowest, highest); every particle takes its
    /// own value from them.
    /// </summary>
    public struct Effect2D
    {
        /// <summary>Picture of a particle.</summary>
        public SpriteId Sprite;
        /// <summary>Particles of one <see cref="ParticlePool.Burst"/>.</summary>
        public int Burst;
        /// <summary>Particles per second of <see cref="ParticlePool.Flow"/>.</summary>
        public float Rate;
        /// <summary>Seconds a particle lives.</summary>
        public float2 Lifetime;
        /// <summary>Starting speed in world units per second.</summary>
        public float2 Speed;
        /// <summary>Starting direction in radians, counter clockwise from the right.</summary>
        public float2 Angle;
        /// <summary>Acceleration of every particle.</summary>
        public float2 Gravity;
        /// <summary>How quickly particles slow down; zero keeps their speed.</summary>
        public float Drag;
        /// <summary>Sprite scale at birth and at death.</summary>
        public float2 Size;
        /// <summary>Turning speed in radians per second.</summary>
        public float2 Spin;
        /// <summary>Color at birth, red in the lowest byte.</summary>
        public uint ColorStart;
        /// <summary>Color at death.</summary>
        public uint ColorEnd;
        /// <summary>Sorting layer.</summary>
        public short Layer;
        /// <summary>Particles are born within this distance of the emitting position.</summary>
        public float Radius;

        // What is wrong with the numbers, or null. The sprite is checked where it is known.
        internal string Problem()
        {
            if (Burst < 0) return "the burst count cannot be negative";
            if (!(Rate >= 0) || float.IsInfinity(Rate)) return "the rate cannot be negative";
            if (!(Range(Lifetime) && Lifetime.x > 0)) return "the lifetime must be positive, lowest first";
            if (!Range(Speed)) return "the speed needs two numbers, lowest first";
            if (!Range(Angle)) return "the angle needs two numbers, lowest first";
            if (!Range(Spin)) return "the spin needs two numbers, lowest first";
            if (!math.all(math.isfinite(Gravity))) return "the gravity must be finite";
            if (!(Drag >= 0) || float.IsInfinity(Drag)) return "the drag cannot be negative";
            if (!math.all(math.isfinite(Size) & Size >= 0)) return "sizes cannot be negative";
            if (!(Radius >= 0) || float.IsInfinity(Radius)) return "the radius cannot be negative";
            return null;
        }

        private static bool Range(float2 value) => math.all(math.isfinite(value)) && value.x <= value.y;
    }

    /// <summary>Handle of an effect of a <see cref="ParticlePool"/>. The default value is "no effect".</summary>
    public readonly struct EffectId
    {
        /// <summary>Pool index plus one.</summary>
        public readonly int Value;

        internal EffectId(int value) => Value = value;
    }
}

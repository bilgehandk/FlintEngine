using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host3D
{
    /// <summary>The one light of a stage: a direction from far away plus a light from everywhere.</summary>
    public struct Light3D
    {
        /// <summary>Where the light travels to; it need not be one unit long.</summary>
        public float3 Direction;
        /// <summary>What a surface facing the light gets from it.</summary>
        public Color Color;
        /// <summary>What every surface gets.</summary>
        public Color Ambient;

        /// <summary>From above and in front, slightly to the left.</summary>
        public static Light3D Default => new Light3D
        {
            Direction = new float3(0.35f, -0.75f, 0.55f), Color = new Color(0.65f, 0.65f, 0.65f), Ambient = new Color(0.4f, 0.4f, 0.4f),
        };
    }
}

// The records of Flint/SpriteCompact read from textures, for devices whose vertex shaders cannot read buffers (WebGL 2).
// Unity makes no integer textures to read, so a record is two texels of four floats (1,024 records a row): the
// position, the rotation and the sprite, then the halves of the scale and of the colour, every one of them an exact
// small number. The sprite table is nine floats a row.
// Blending and depth rules are those of Flint/Sprite.
Shader "Flint/SpriteCompactTexture"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            Texture2D<float4> _InstanceTexture;
            Texture2D<float> _SpriteTexture;
            // The first record of this draw.
            int _First;
            sampler2D _MainTex;

            static const float2 Corners[4] = { float2(0, 0), float2(0, 1), float2(1, 1), float2(1, 0) };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            float Info(uint sprite, uint index)
            {
                return _SpriteTexture.Load(int3(index, sprite, 0));
            }

            Varyings vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
            {
                uint record = (uint)_First + instanceId;
                int2 at = int2((record & 1023u) * 2u, record >> 10);
                float4 first = _InstanceTexture.Load(int3(at.x, at.y, 0));
                float4 second = _InstanceTexture.Load(int3(at.x + 1, at.y, 0));
                float2 position = first.xy;
                float rotation = first.z;
                uint sprite = (uint)(first.w + 0.5);
                float2 corner = Corners[vertexId];
                float2 scale = float2(f16tof32((uint)(second.x + 0.5)), f16tof32((uint)(second.y + 0.5)));
                float2 size = float2(Info(sprite, 4), Info(sprite, 5));
                float2 pivot = float2(Info(sprite, 6), Info(sprite, 7));
                float2 local = (corner - pivot) * size * scale;
                float s, c;
                sincos(rotation, s, c);
                float2 world = float2(local.x * c - local.y * s, local.x * s + local.y * c) + position;

                Varyings output;
                output.position = mul(UNITY_MATRIX_VP, float4(world, 0, 1));
                float2 uvMin = float2(Info(sprite, 0), Info(sprite, 1));
                float2 uvMax = float2(Info(sprite, 2), Info(sprite, 3));
                output.uv = lerp(uvMin, uvMax, corner);
                uint packed = (uint)(second.z + 0.5) | ((uint)(second.w + 0.5) << 16);
                output.color = half4(packed & 0xFF, (packed >> 8) & 0xFF, (packed >> 16) & 0xFF, packed >> 24) / 255.0;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 color = tex2D(_MainTex, input.uv) * input.color;
                color.rgb *= color.a;
                return color;
            }
            ENDHLSL
        }
    }
}

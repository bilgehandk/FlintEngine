// Flint's sprites from 24 byte records: the vertex shader reads the record and the sprite table and makes the quad
// (SV_VertexID 0..5, SV_InstanceID). Blending and depth rules are those of Flint/Sprite.
// In a Resources folder so that every player has it without a material that refers to it.
Shader "Flint/SpriteCompact"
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
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            // SpriteInstance2D
            struct Instance
            {
                float2 position;
                uint scale;
                float rotation;
                uint color;
                uint sprite;
            };

            // SpriteInfo
            struct SpriteInfo
            {
                float4 uv;
                float2 size;
                float2 pivot;
                int page;
            };

            StructuredBuffer<Instance> _Instances;
            StructuredBuffer<SpriteInfo> _Sprites;
            // The first record of this draw.
            int _First;
            sampler2D _MainTex;

            // The two triangles of QuadIndices: bottom left, top left, top right, top right, bottom right, bottom left.
            static const float2 Corners[6] = { float2(0, 0), float2(0, 1), float2(1, 1), float2(1, 1), float2(1, 0), float2(0, 0) };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
            {
                Instance instance = _Instances[_First + instanceId];
                SpriteInfo info = _Sprites[instance.sprite];
                float2 corner = Corners[vertexId];
                float2 scale = float2(f16tof32(instance.scale), f16tof32(instance.scale >> 16));
                float2 local = (corner - info.pivot) * info.size * scale;
                float s, c;
                sincos(instance.rotation, s, c);
                float2 world = float2(local.x * c - local.y * s, local.x * s + local.y * c) + instance.position;

                Varyings output;
                output.position = mul(UNITY_MATRIX_VP, float4(world, 0, 1));
                output.uv = lerp(info.uv.xy, info.uv.zw, corner);
                uint packed = instance.color;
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

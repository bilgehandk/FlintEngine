// Benchmark path B: expands one quad per instance from structured buffers (SV_VertexID 0..5, SV_InstanceID).
// Same blending and depth rules as Flint/Sprite.
Shader "Flint/SpriteInstanced"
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

            struct Instance
            {
                float2 position;
                float2 scale;
                float rotation;
                uint color;
                uint sprite;
                uint padding;
            };

            struct SpriteInfo
            {
                float4 uv;
                float2 size;
                float2 pivot;
            };

            StructuredBuffer<Instance> _Instances;
            StructuredBuffer<SpriteInfo> _Sprites;
            sampler2D _MainTex;

            // Two clockwise triangles: bottom left, top left, top right, top right, bottom right, bottom left.
            static const float2 Corners[6] = { float2(0, 0), float2(0, 1), float2(1, 1), float2(1, 1), float2(1, 0), float2(0, 0) };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
            {
                Instance instance = _Instances[instanceId];
                SpriteInfo info = _Sprites[instance.sprite];
                float2 corner = Corners[vertexId];
                float2 local = (corner - info.pivot) * info.size * instance.scale;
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

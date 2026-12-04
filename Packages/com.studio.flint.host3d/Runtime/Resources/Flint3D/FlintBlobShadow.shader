// A soft round shadow: a level square of size 1 that is darkest in the middle; the instance alpha is its strength.
Shader "Flint/BlobShadow"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZWrite Off
        Cull Off
        // Lies just above the ground it falls on.
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling forcemaxcount:256
            #include "UnityCG.cginc"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _FlintTint)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float3 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 offset : TEXCOORD0;
                half strength : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.position = UnityObjectToClipPos(input.position);
                output.offset = input.position.xz * 2;
                output.strength = UNITY_ACCESS_INSTANCED_PROP(Props, _FlintTint).a;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half fade = saturate(1 - dot(input.offset, input.offset));
                return half4(0, 0, 0, input.strength * fade);
            }
            ENDHLSL
        }
    }
}

// Throwaway shader of the D0 measurement: unlit, vertex colour times a colour per instance, opaque with depth.
Shader "Spike/Mesh"
{
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            // 256 matrices fill the 16 KB block every WebGL 2 device has; without this the Web draws about 64 at a time.
            #pragma instancing_options assumeuniformscaling forcemaxcount:256
            #include "UnityCG.cginc"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float3 position : POSITION;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.position = UnityObjectToClipPos(input.position);
                float4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                // Without a property block the colour is zero: then the vertex colour alone shows.
                output.color = tint.a > 0 ? input.color * tint : input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return input.color;
            }
            ENDHLSL
        }
    }
}

// Opaque instanced meshes: texture times vertex colour times a colour per instance, lit by one directional light and
// an ambient one. Draw it with MeshStage, which provides the instance colours and the light.
Shader "Flint/Mesh"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            // 256 matrices fill the 16 KB block every WebGL 2 device has; without this the Web draws far fewer at a time.
            #pragma instancing_options assumeuniformscaling forcemaxcount:256
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color;
            float4 _FlintToLight;
            half4 _FlintLight;
            half4 _FlintAmbient;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _FlintTint)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color * _Color;
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                // Uneven scale would bend the normals: dividing by the squared length of each axis first straightens them.
                float3x3 model = (float3x3)unity_ObjectToWorld;
                float3 squared = float3(dot(model._m00_m10_m20, model._m00_m10_m20), dot(model._m01_m11_m21, model._m01_m11_m21),
                    dot(model._m02_m12_m22, model._m02_m12_m22));
                output.normal = mul(model, input.normal / max(squared, 1e-12));
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 color = tex2D(_MainTex, input.uv) * input.color * UNITY_ACCESS_INSTANCED_PROP(Props, _FlintTint);
                half facing = saturate(dot(normalize(input.normal), _FlintToLight.xyz));
                color.rgb *= _FlintAmbient.rgb + _FlintLight.rgb * facing;
                color.a = 1;
                return color;
            }
            ENDHLSL
        }
    }
}

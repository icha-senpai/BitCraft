Shader "BitCraft/Fallback/Wake Foam"
{
    Properties
    {
        [MainTexture] _BaseMap ("Foam Mask (R)", 2D) = "black" {}
        [MainColor] _BaseColor ("Foam Tint", Color) = (0.78, 0.95, 1, 0.52)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+10" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION, half4 color : COLOR, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.color = color * _BaseColor;
                output.uv = uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half foam = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).r;
                float2 edge = 1.0 - abs(input.uv * 2.0 - 1.0);
                return half4(input.color.rgb, input.color.a * foam * saturate(min(edge.x, edge.y) * 12.0));
            }
            ENDHLSL
        }
    }
}

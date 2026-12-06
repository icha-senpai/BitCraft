Shader "Hidden/BitCraft/Fallback Outline"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Silhouette"
            ZTest Always
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Cutoff;
            CBUFFER_END
            float _BitcraftOutlineCheckDepth, _BitcraftOutlineCheckCutout;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct MaskVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            MaskVaryings MaskVertex(Attributes input)
            {
                MaskVaryings output = (MaskVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS);
                output.positionCS = position.positionCS;
                output.eyeDepth = -position.positionVS.z;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half MaskFragment(MaskVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_BitcraftOutlineCheckCutout > 0)
                    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a - _Cutoff);

                if (_BitcraftOutlineCheckDepth > 0)
                {
                    float depth = SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS));
                    depth = IsPerspectiveProjection() ? LinearEyeDepth(depth, _ZBufferParams) : LinearDepthToEyeDepth(depth);
                    clip(depth + max(0.025, input.eyeDepth * 0.0002) - input.eyeDepth);
                }
                return 1;
            }
            ENDHLSL
        }
        Pass
        {
            Name "Border"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Border
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            half4 _BitcraftOutlineColor;
            float4 _BitcraftOutlineMaskPixelSize;

            half ReadMask(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).r;
            }

            half4 Border(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 step = _BitcraftOutlineMaskPixelSize.xy * 2;
                half outer = max(max(ReadMask(uv + float2(step.x, 0)), ReadMask(uv - float2(step.x, 0))),
                    max(ReadMask(uv + float2(0, step.y)), ReadMask(uv - float2(0, step.y))));
                float2 diagonal = step * 0.7071;
                outer = max(outer, max(max(ReadMask(uv + diagonal), ReadMask(uv - diagonal)),
                    max(ReadMask(uv + float2(diagonal.x, -diagonal.y)), ReadMask(uv + float2(-diagonal.x, diagonal.y)))));
                return half4(_BitcraftOutlineColor.rgb, _BitcraftOutlineColor.a * saturate(outer - ReadMask(uv)));
            }
            ENDHLSL
        }
    }
}

// Open stand-in for the Staggart "Stylized Water 2" shader, used in the public repository where that paid
// package is not included (remapped at publish time by OpenSource/publish_transform.py). Blends the
// material's shallow and deep colours by scene depth and animates two layers of surface normals.
// Positions the surface using BitCraft's water heightmap.
Shader "BitCraft/Fallback/Water"
{
    Properties
    {
        [HDR] _BaseColor ("Deep", Color) = (0.04, 0.26, 0.35, 0.44)
        [HDR] _ShallowColor ("Shallow", Color) = (0.17, 0.52, 0.49, 0.13)
        [HDR] _HorizonColor ("Horizon", Color) = (0.84, 1, 1, 0.15)
        _DepthVertical ("Vertical Depth", Range(0.01, 32)) = 14
        _DepthExp ("Exponential Blend", Range(0, 1)) = 0.4
        [Normal][NoScaleOffset] _BumpMap ("Ripple Normal Map", 2D) = "bump" {}
        _NormalTiling ("Ripple Tiling", Float) = 0.12
        _NormalSpeed ("Ripple Speed", Float) = 0.035
        _NormalStrength ("Ripple Strength", Range(0, 1)) = 0.32
        [HideInInspector] _HexHeightMap ("Water Height Map", 2D) = "black" {}
        [HideInInspector] _WorldSpaceSampling ("World Space Sampling", Float) = 0
        [HideInInspector] _SamplingOffset ("Sampling Offset", Vector) = (0, 0, 0, 0)
        [HideInInspector] _PositionVerticalOffset ("Vertical Offset", Float) = -0.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "ForwardLit"
            Stencil
            {
                Ref 8
                ReadMask 8
                Comp NotEqual
            }
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _ShallowColor, _HorizonColor;
                half _DepthVertical, _DepthExp;
                half _NormalStrength;
                float _NormalSpeed, _NormalTiling;
                float4 _HexHeightMap_TexelSize, _SamplingOffset;
                float _WorldSpaceSampling, _PositionVerticalOffset;
            CBUFFER_END

            TEXTURE2D(_HexHeightMap);
            SAMPLER(sampler_WaterHeight_point_clamp);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);
            float3 _FloatingOriginOffset;
            #include "../Lib/SampleHexHeightMap.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 offset = float3(_SamplingOffset.x, 0, _SamplingOffset.y);
                float3 samplePosition = _WorldSpaceSampling != 0
                    ? positionWS - _FloatingOriginOffset : input.positionOS.xyz;
                positionWS.y = sampleWaterHeightMap_float(samplePosition + offset, sampler_WaterHeight_point_clamp)
                    + _PositionVerticalOffset;
                o.positionWS = positionWS;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float2 uv = input.screenPos.xy / input.screenPos.w;
                float rawDepth = SampleSceneDepth(uv);
                float sceneDepth = IsPerspectiveProjection()
                    ? LinearEyeDepth(rawDepth, _ZBufferParams) : LinearDepthToEyeDepth(rawDepth);
                float surfaceDepth = -TransformWorldToView(input.positionWS).z;
                half depth = saturate((sceneDepth - surfaceDepth) / max(_DepthVertical, 0.01));
                depth = lerp(depth, 1 - exp(-depth * 4), _DepthExp);

                half4 water = lerp(_ShallowColor, _BaseColor, depth);
                float3 surfaceNormal = normalize(input.normalWS);
                // Cross two layers so the surface moves without a single repeating scroll.
                float2 rippleUV = (input.positionWS.xz - _FloatingOriginOffset.xz) * _NormalTiling;
                float phase = _Time.y * _NormalSpeed;
                half2 waveA = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap,
                    rippleUV + phase * float2(1, 0.37))).xy;
                half2 waveB = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap,
                    rippleUV.yx * 1.83 + phase * float2(-0.62, 0.85))).yx;
                half2 ripple = (waveA + waveB * 0.6) * _NormalStrength;
                float3 normalWS = normalize(surfaceNormal + float3(ripple.x, 0, ripple.y));
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                half fresnel = pow(1 - saturate(dot(surfaceNormal, viewDir)), 4);
                water.rgb = lerp(water.rgb, _HorizonColor.rgb, fresnel * saturate(_HorizonColor.a));

                Light light = GetMainLight();
                half rippleLight = 1 + dot(ripple, half2(0.4, 0.28));
                half3 color = water.rgb * rippleLight * (0.55 + SampleSH(surfaceNormal) * 0.4
                    + saturate(light.color) * saturate(dot(normalWS, light.direction)) * 0.35);
                half spec = pow(saturate(dot(normalWS, SafeNormalize(light.direction + viewDir))), 96);
                color += saturate(light.color) * spec * 0.35;
                color = MixFog(color, input.fogFactor);
                return half4(color, lerp(saturate(water.a), 1, fresnel * 0.23));
            }
            ENDHLSL
        }
    }
    FallBack Off
}

Shader "TacOps/SunShaft"
{
    Properties
    {
        _Color ("Sunbeam Tint", Color) = (1.0, 0.941, 0.824, 1.0)
        _Intensity ("Intensity", Range(0.0, 1.0)) = 0.11
        _SoftDepthFade ("Soft Depth Fade (m)", Range(0.05, 6.0)) = 1.6
        _EdgePower ("Cylindrical Edge Power", Range(0.5, 8.0)) = 2.4
        _TopFade ("Top Fade (UV)", Range(0.01, 0.65)) = 0.18
        _BottomFade ("Bottom Fade (UV)", Range(0.01, 0.85)) = 0.42
        _FresnelFade ("Edge-On View Fade Power", Range(0.25, 6.0)) = 1.85
        _NoiseSpeed ("Mote Shimmer Speed", Range(0.0, 1.5)) = 0.14
        _NoiseStrength ("Mote Shimmer Strength", Range(0.0, 0.65)) = 0.22
        _NearCamFade ("Near Camera Fade (m)", Range(0.2, 6.0)) = 1.8
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "UniversalMaterialType" = "Unlit"
            "RenderPipeline" = "UniversalPipeline"
            "ForceNoShadowCasting" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Intensity;
            float _SoftDepthFade;
            float _EdgePower;
            float _TopFade;
            float _BottomFade;
            float _FresnelFade;
            float _NoiseSpeed;
            float _NoiseStrength;
            float _NearCamFade;
        CBUFFER_END

        float TacOpsHash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float TacOpsValueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);

            float a = TacOpsHash21(i);
            float b = TacOpsHash21(i + float2(1.0, 0.0));
            float c = TacOpsHash21(i + float2(0.0, 1.0));
            float d = TacOpsHash21(i + float2(1.0, 1.0));

            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }
        ENDHLSL

        Pass
        {
            Name "SunShaftForward"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex SunShaftVert
            #pragma fragment SunShaftFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings SunShaftVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.uv = IN.uv;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 SunShaftFrag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 uv = saturate(IN.uv);

                // 1. Cylindrical cross-section fade along horizontal quad axis (uv.x: 0 -> 1)
                float cyl = saturate(sin(uv.x * PI));
                float edgeMask = pow(cyl, max(0.5, _EdgePower));

                // 2. Smooth vertical fade-in at skylight roof (uv.y = 1) and dissolve toward floor (uv.y = 0)
                //    Strictly keep edge0 < edge1 for WebGL 2.0 / GLSL ES 3.00 smoothstep safety.
                float topSpan = clamp(_TopFade, 0.01, 0.90);
                float botSpan = clamp(_BottomFade, 0.01, 0.90);
                float topMask = 1.0 - smoothstep(1.0 - topSpan, 1.0, uv.y);
                float bottomMask = smoothstep(0.0, botSpan, uv.y);
                float verticalAtten = lerp(0.40, 1.0, pow(uv.y, 0.72));

                // 3. Edge-on viewing fade so intersecting/angled cards never show hard razor edges
                float3 nWS = SafeNormalize(IN.normalWS);
                float3 camOffset = GetCameraPositionWS() - IN.positionWS;
                float camDist = length(camOffset);
                float3 vWS = camOffset * rcp(max(camDist, 1e-4));
                float ndotv = saturate(abs(dot(nWS, vWS)));
                float fresnelMask = pow(smoothstep(0.04, 0.96, ndotv), max(0.25, _FresnelFade));

                // 4. Gentle near-camera fade so walking inside a skylight shaft never clouds first-person sightlines
                float nearEnd = max(0.45, _NearCamFade);
                float nearStart = min(0.35, nearEnd * 0.45);
                float nearCamMask = smoothstep(nearStart, nearEnd, camDist);

                // 5. Soft scene depth intersection fade against floors, walls, trusses, and props
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                float rawSceneDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth;
                float fragEyeDepth;

                if (unity_OrthoParams.w > 0.5)
                {
                    #if defined(UNITY_REVERSED_Z)
                        float normScene = 1.0 - rawSceneDepth;
                        float normFrag = 1.0 - IN.positionCS.z;
                    #else
                        float normScene = rawSceneDepth;
                        float normFrag = IN.positionCS.z;
                    #endif
                    sceneEyeDepth = lerp(_ProjectionParams.y, _ProjectionParams.z, normScene);
                    fragEyeDepth = lerp(_ProjectionParams.y, _ProjectionParams.z, normFrag);
                }
                else
                {
                    sceneEyeDepth = LinearEyeDepth(rawSceneDepth, _ZBufferParams);
                    fragEyeDepth = LinearEyeDepth(IN.positionCS.z, _ZBufferParams);
                }

                float depthDiff = max(0.0, sceneEyeDepth - fragEyeDepth);
                float softFade = saturate(depthDiff / max(0.05, _SoftDepthFade));
                softFade = softFade * softFade * (3.0 - 2.0 * softFade);

                // 6. Delicate drifting diagonal volumetric sub-shafts + suspended dust-mote shimmer
                float t = _Time.y * _NoiseSpeed;
                float worldSeed = dot(IN.positionWS.xz, float2(0.07, 0.11));

                float2 streakUvA = float2(uv.x * 4.5 + uv.y * 0.28 + t * 0.14 + worldSeed * 0.35, uv.y * 1.15 - t * 0.04);
                float2 streakUvB = float2(uv.x * 8.2 - uv.y * 0.18 - t * 0.09 - worldSeed * 0.25, uv.y * 1.65 - t * 0.03);
                float streak = TacOpsValueNoise(streakUvA) * 0.65 + TacOpsValueNoise(streakUvB) * 0.35;

                float2 moteUvA = float2(uv.x * 18.0 + t * 0.32 + worldSeed, uv.y * 22.0 + t * 0.42);
                float2 moteUvB = float2(uv.x * 29.0 - t * 0.24 - worldSeed * 0.7, uv.y * 34.0 + t * 0.28);
                float moteBase = TacOpsValueNoise(moteUvA) * TacOpsValueNoise(moteUvB);
                float moteSparkle = smoothstep(0.56, 0.88, moteBase) * 0.55;

                float noiseAmt = clamp(_NoiseStrength, 0.0, 0.65);
                float shimmer = lerp(1.0, 0.70 + streak * 0.60 + moteSparkle, noiseAmt);

                float alpha = saturate(_Intensity * _Color.a * edgeMask * topMask * bottomMask * verticalAtten * fresnelMask * nearCamMask * softFade * shimmer);

                // Fade additive beam toward black with atmospheric fog so distant beams dissolve smoothly
                half fogFactor = half(IN.fogFactor);
                half3 finalCol = MixFogColor(_Color.rgb, half3(0.0, 0.0, 0.0), fogFactor);
                return half4(finalCol, half(alpha));
            }
            ENDHLSL
        }
    }

    FallBack Off
}

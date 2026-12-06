Shader "TacOps/PiPScopeLens"
{
    Properties
    {
        [NoScaleOffset] _ScopeRT ("Scope Render Texture", 2D) = "black" {}
        [NoScaleOffset] _ReticleTex ("Etched Reticle Texture", 2D) = "black" {}
        _ReticleDotColor ("Reticle Center Dot Color", Color) = (0.902, 0.141, 0.161, 1.0)
        _AdsBlend ("ADS Blend", Range(0.0, 1.0)) = 0.0
        _EyeOffset ("Eye Relief Offset (XY)", Vector) = (0.0, 0.0, 0.0, 0.0)
        _BarrelDistortion ("Optical Barrel Distortion", Range(0.0, 0.15)) = 0.045
        _LensTint ("Optical Coating Tint", Color) = (0.975, 0.992, 1.012, 1.0)
        _GlassReflectionColor ("Hipfire Glass Base", Color) = (0.022, 0.036, 0.052, 1.0)
        _RimFresnelColor ("AR Coating Fresnel Color", Color) = (0.14, 0.34, 0.42, 1.0)
        _ShadowRadius ("Eye Relief Shadow Radius", Range(0.60, 1.20)) = 0.975
        _ShadowSoftness ("Eye Relief Shadow Softness", Range(0.03, 0.35)) = 0.145
        _ReticleScale ("Reticle UV Scale", Range(0.75, 1.35)) = 1.10
        _DotRadiusUV ("Center Dot Radius (UV)", Range(0.001, 0.015)) = 0.0030
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry+5"
            "IgnoreProjector" = "True"
            "UniversalMaterialType" = "Unlit"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ReticleDotColor;
            half4 _LensTint;
            half4 _GlassReflectionColor;
            half4 _RimFresnelColor;
            float4 _EyeOffset;
            float _AdsBlend;
            float _BarrelDistortion;
            float _ShadowRadius;
            float _ShadowSoftness;
            float _ReticleScale;
            float _DotRadiusUV;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "PiPScopeLensForward"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex PiPScopeVert
            #pragma fragment PiPScopeFrag
            #pragma multi_compile_instancing

            TEXTURE2D(_ScopeRT);
            SAMPLER(sampler_ScopeRT);

            TEXTURE2D(_ReticleTex);
            SAMPLER(sampler_ReticleTex);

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
                float3 normalWS   : TEXCOORD1;
                float3 viewDirWS  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings PiPScopeVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                return OUT;
            }

            half4 PiPScopeFrag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // Normalized circular lens coordinates: (0,0) = exact optical axis, r = 1.0 = inner bezel rim.
                float2 p = (IN.uv - 0.5) * 2.0;
                float r2 = dot(p, p);
                float r = sqrt(max(r2, 1e-6));

                // Smooth viewing-angle Fresnel for subtle anti-reflective multi-coated optical glass realism.
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(IN.viewDirWS);
                float ndotv = saturate(abs(dot(nWS, vWS)));
                float fresnel = pow(1.0 - ndotv, 3.2);

                // -----------------------------------------------------------------
                // 1. Hipfire coated dark optical glass (zero stale RT sampling)
                // -----------------------------------------------------------------
                float radialDepth = saturate(1.0 - r2 * 0.55);
                float glintBand = smoothstep(0.35, 0.92, dot(normalize(p + float2(1e-4, 1e-4)), normalize(float2(-0.62, 0.78))))
                                * smoothstep(0.45, 0.95, r) * (1.0 - smoothstep(0.95, 1.02, r));
                half3 hipGlassCol = _GlassReflectionColor.rgb * (0.45 + 0.55 * radialDepth)
                                  + _RimFresnelColor.rgb * (0.20 + 0.65 * fresnel) * (0.35 + 0.65 * smoothstep(0.35, 1.0, r))
                                  + half3(0.18, 0.24, 0.28) * glintBand * 0.28;

                // Blend smoothly from hipfire coated glass -> live magnified PiP optical view.
                // ScopeRenderCamera activates at raw ADS > 0.04 so RT is always live before liveBlend > 0.
                float liveBlend = smoothstep(0.06, 0.30, saturate(_AdsBlend));
                if (liveBlend <= 0.001)
                {
                    return half4(hipGlassCol, 1.0);
                }

                // -----------------------------------------------------------------
                // 2. Magnified PiP World Sampling (pixel-exact center alignment!)
                //    p = (0,0) maps strictly to ScopeRT UV (0.5, 0.5) == bullet ray.
                //    (r2 - 1.0) keeps outer rim r=1.0 strictly inside [0..1] (zero edge clamp smear).
                // -----------------------------------------------------------------
                float distortFactor = 1.0 + _BarrelDistortion * (r2 - 1.0);
                float2 pDist = p * distortFactor;
                float2 baseScopeUv = pDist * 0.5 + 0.5;

                // Whisper-subtle optical glass chromatic dispersion ONLY near outer rim (zero at center!).
                float edgeMask = smoothstep(0.62, 1.0, r);
                float2 caDir = p * (_BarrelDistortion * 0.11 * edgeMask);
                float2 uvR = clamp(baseScopeUv + caDir, 0.002, 0.998);
                float2 uvG = clamp(baseScopeUv,         0.002, 0.998);
                float2 uvB = clamp(baseScopeUv - caDir, 0.002, 0.998);

                half rCh = SAMPLE_TEXTURE2D(_ScopeRT, sampler_ScopeRT, uvR).r;
                half gCh = SAMPLE_TEXTURE2D(_ScopeRT, sampler_ScopeRT, uvG).g;
                half bCh = SAMPLE_TEXTURE2D(_ScopeRT, sampler_ScopeRT, uvB).b;
                half3 scopeCol = half3(rCh, gCh, bCh) * _LensTint.rgb;

                // -----------------------------------------------------------------
                // 3. Crisp 1024x1024 Etched Black Mil-Dot / BDC Reticle + Pinpoint Dot
                //    Reticle stays strictly locked to exact optical center (0.5, 0.5).
                // -----------------------------------------------------------------
                float safeRetScale = max(0.25, _ReticleScale);
                float2 retUv = p * (0.5 / safeRetScale) + 0.5;
                half retAlpha = 0.0;
                if (retUv.x >= 0.0 && retUv.x <= 1.0 && retUv.y >= 0.0 && retUv.y <= 1.0)
                {
                    retAlpha = SAMPLE_TEXTURE2D(_ReticleTex, sampler_ReticleTex, retUv).a;
                }

                // Analytic derivative-AA center pinpoint dot + thin dark contrast halo (strictly non-blooming LDR!)
                float fw = max(fwidth(r), 0.0014);
                float dotRadiusP = max(0.002, _DotRadiusUV * 2.0);
                float ringOuterP = dotRadiusP + max(fw * 1.45, 0.0042);

                float dotCoreAlpha = 1.0 - smoothstep(dotRadiusP - fw * 0.85, dotRadiusP + fw * 0.85, r);
                float dotRingOuter = 1.0 - smoothstep(ringOuterP - fw * 0.85, ringOuterP + fw * 0.85, r);
                float dotRingAlpha = saturate(dotRingOuter - dotCoreAlpha) * 0.64;

                half3 etchedBlack = half3(0.012, 0.015, 0.019);
                // Strictly cap center dot below URP bloom threshold (1.32) so pinpoint stays surgical with zero halo bloom
                half3 pinpointCol = min(_ReticleDotColor.rgb, half3(0.95, 0.95, 0.95));

                scopeCol = lerp(scopeCol, etchedBlack, retAlpha);
                scopeCol = lerp(scopeCol, etchedBlack, dotRingAlpha);
                scopeCol = lerp(scopeCol, pinpointCol, dotCoreAlpha);

                // -----------------------------------------------------------------
                // 4. Physical Eye-Relief Optical Shadow (Scope Shadow) & Glass Rim Sheen
                // -----------------------------------------------------------------
                float2 eyeShift = clamp(_EyeOffset.xy, float2(-0.18, -0.18), float2(0.18, 0.18));
                float eyeDist = length(p - eyeShift);

                float shadowInner = _ShadowRadius - _ShadowSoftness;
                float shadowOuter = _ShadowRadius + _ShadowSoftness * 0.35;
                float eyeShadowMask = 1.0 - smoothstep(shadowInner, shadowOuter, eyeDist);

                // Subtle fixed optical tube bevel darkening right against the metal ocular housing
                float rimDepth = 1.0 - smoothstep(0.83, 1.01, r) * 0.62;
                float opticalTransmittance = saturate(eyeShadowMask * rimDepth);

                scopeCol *= opticalTransmittance;

                // Subtle multi-coated optical glass sheen on outer glass curvature
                float glassEdgeSheen = smoothstep(0.76, 0.98, r) * (0.025 + 0.055 * fresnel) * opticalTransmittance;
                scopeCol += _RimFresnelColor.rgb * glassEdgeSheen;

                half3 finalCol = lerp(hipGlassCol, scopeCol, liveBlend);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half DepthFrag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                return IN.positionCS.z;
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}

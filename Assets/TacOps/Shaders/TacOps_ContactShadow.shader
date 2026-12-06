Shader "TacOps/ContactShadow"
{
    Properties
    {
        _ShadowColor ("Shadow Color", Color) = (0.03, 0.045, 0.075, 1.0)
        _Opacity ("Opacity", Range(0.0, 1.0)) = 0.48
        _RectHalfSize ("Rect Half Size (UV XY)", Vector) = (0.42, 0.42, 0.0, 0.0)
        _CornerRadius ("Corner Radius (0=Box, 0.5=Ellipse)", Range(0.0, 0.5)) = 0.18
        _Softness ("Edge Softness (UV)", Range(0.01, 0.5)) = 0.18
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-10"
            "IgnoreProjector" = "True"
            "UniversalMaterialType" = "Unlit"
            "RenderPipeline" = "UniversalPipeline"
            "ForceNoShadowCasting" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ShadowColor;
            float4 _RectHalfSize;
            float _Opacity;
            float _CornerRadius;
            float _Softness;
        CBUFFER_END

        // Exact analytic 2D rounded-rectangle SDF (degenerates smoothly to a circle/ellipse when radius == halfSize).
        float TacOpsSdRoundedBox2D(float2 p, float2 halfSize, float radius)
        {
            float2 q = abs(p) - halfSize + radius;
            return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
        }
        ENDHLSL

        Pass
        {
            Name "ContactShadowForward"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -2, -2

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ContactShadowVert
            #pragma fragment ContactShadowFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float  fogFactor  : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings ContactShadowVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 ContactShadowFrag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 p = IN.uv - 0.5;
                float2 ap = abs(p);

                float2 halfSize = clamp(_RectHalfSize.xy, float2(0.02, 0.02), float2(0.49, 0.49));
                float minHalf = min(halfSize.x, halfSize.y);
                float radius = clamp(_CornerRadius, 0.0, minHalf);
                float soft = clamp(_Softness, 0.01, 0.50);

                float sd = TacOpsSdRoundedBox2D(p, halfSize, radius);

                // Clamp outer fade strictly inside UV [0, 1] so zero hard quad borders can ever appear.
                float maxOuter = max(0.008, 0.496 - max(halfSize.x, halfSize.y));
                float outerEdge = min(soft * 0.42, maxOuter);
                float innerEdge = -soft * 0.95;

                // Strictly keep innerEdge < outerEdge for WebGL 2.0 / GLSL ES 3.00 smoothstep safety.
                float rawMask = 1.0 - smoothstep(innerEdge, outerEdge, sd);

                // Natural indirect AO falloff: denser grounded core right under wheels/hull/boots, smooth penumbra skirt.
                float aoMask = pow(saturate(rawMask), 1.45);

                // When used as a circular/elliptical radial shadow (_CornerRadius near halfSize, e.g. 0.5 for boots),
                // add a gentle radial dome so the core peaks organically beneath the stance instead of looking like a flat disc.
                float roundness = smoothstep(0.65, 0.98, radius / max(0.02, minHalf));
                float2 ellipseSpan = max(halfSize + outerEdge, float2(0.05, 0.05));
                float normR2 = dot(p / ellipseSpan, p / ellipseSpan);
                float radialDome = lerp(1.0, saturate(1.0 - normR2), 0.42 * roundness);

                // Smooth safety taper right at quad perimeter (edge0 < edge1).
                float borderGuard = (1.0 - smoothstep(0.472, 0.50, ap.x)) * (1.0 - smoothstep(0.472, 0.50, ap.y));

                float alpha = saturate(aoMask * radialDome * borderGuard * _Opacity * _ShadowColor.a);

                // Blend shadow RGB with atmospheric fog so alpha-blended pads match the fogged floor underneath seamlessly.
                half fogFactor = half(IN.fogFactor);
                half3 finalCol = MixFog(_ShadowColor.rgb, fogFactor);
                return half4(finalCol, half(alpha));
            }
            ENDHLSL
        }
    }

    FallBack Off
}

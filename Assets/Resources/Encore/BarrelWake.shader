Shader "Encore/BarrelWake"
{
    Properties
    {
        [MainColor] _BaseColor ("Gas", Color) = (.8,.84,.9,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-3" "RenderType"="Transparent" }
        Pass
        {
            Name "Convection"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };
            Varyings Vert(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.uv = uv;
                return o;
            }
            // Adjacent light and dark folds suggest the hot boundary of a moving air column.
            // Only this tiny muzzle-local patch is shaded. No scene colour copy or scope warp.
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                float a = 16*p.y-12*_Time.y;
                float flutter = sin(a + sin(.67*a+1.3)) + .39*sin(2.27*a);
                float center = .38 + .19*p.y + (.045+.115*p.y)*flutter;
                float x = (p.x-center)/(.087+.185*p.y);
                float wave = sin(5*x + sin(a*1.3));
                half fade = smoothstep(0,.1,p.y) * (1-smoothstep(.23,1,p.y)) *
                     saturate(1-x*x) * smoothstep(0,.12,min(p.x,1-p.x));
                half alpha = fade*_BaseColor.a*(.045+.048*abs(wave));
                return half4(lerp(half3(.045,.05,.06),_BaseColor.rgb, .5+.5*wave),alpha);
            }
            ENDHLSL
        }
    }
}

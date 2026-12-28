Shader "Encore/Faceplate"
{
    Properties
    {
        [PerRendererData] _MainTex("Plates", 2D) = "white" {}
        _Relief("Bevels and optics", 2D) = "gray" {}
        _Color("Tint", Color) = (1,1,1,1)
        _MetalLift("Metal shadow lift", Range(0,1)) = 0.94
        _Sun("Key", Vector) = (0.5,0.65,0.57,0.75)
        _Key("Sunlight", Vector) = (1,0.94,0.85,1)
        _Sky("Skylight", Vector) = (0.66,0.73,0.84,1)
        _Ground("Bounce", Vector) = (0.31,0.28,0.26,1)
        _StencilComp("Stencil Comparison", Float) = 8
        _Stencil("Stencil ID", Float) = 0
        _StencilOp("Stencil Operation", Float) = 0
        _StencilWriteMask("Stencil Write Mask", Float) = 255
        _StencilReadMask("Stencil Read Mask", Float) = 255
        _ColorMask("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_Relief); SAMPLER(sampler_Relief);
            float4 _Sun, _Key, _Sky, _Ground, _Color, _ClipRect;
            half _MetalLift;

            struct Interpolators
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : COLOR;
                half4 slope : TEXCOORD1;
                #ifdef UNITY_UI_CLIP_RECT
                float2 local : TEXCOORD2;
                #endif
            };

            Interpolators vert(float3 p:POSITION, float2 uv:TEXCOORD0, float4 slope:TEXCOORD1, half4 color:COLOR)
            {
                Interpolators o;
                o.pos=TransformObjectToHClip(p);
                o.uv=uv;
                o.tint=color*_Color;
                o.slope=slope;
                #ifdef UNITY_UI_CLIP_RECT
                o.local=p.xy;
                #endif
                return o;
            }

            // Tapered light vanes share one mirrored pair of quads. Their tips
            // deploy in sequence, then the trailing edges burn away outwards.
            half4 Flare(Interpolators i)
            {
                half2 p=i.uv*half2(24,36)-half2(4,17);
                half3 emission=0;
                half coverage=0;
                [unroll] for(int j=0;j<3;j++)
                {
                    half t=i.slope.x-.074h*j;
                    half tip=(12+1.8h*i.slope.y-2.6h*j)*smoothstep(0,.24h,t);
                    half tail=tip*smoothstep(.34h,.87h,t);
                    half dy=abs(p.y-(2.5h-5*j+.51h*p.x));
                    half width=1.65h-.065h*p.x;
                    half d=max(dy-width,max(tail-p.x,p.x-tip));
                    half edge=1-smoothstep(-.50h,.50h,d);
                    half glow=saturate(1-.31h*max(d,0));
                    half power=step(j+.5h,i.slope.y)*smoothstep(0,.11h,t)*(1-smoothstep(.48h,.85h,t));
                    half3 core=lerp(i.tint.rgb,half3(1,1,1),.48h*saturate(1-dy));
                    coverage=max(coverage,edge*power);
                    emission+=(core*edge+.24h*i.tint.rgb*glow*glow)*power;
                }
                return half4(emission,.91h*coverage)*i.tint.a;
            }

            half4 frag(Interpolators i) : SV_Target
            {
                #ifdef UNITY_UI_CLIP_RECT
                clip(min(i.local-_ClipRect.xy,_ClipRect.zw-i.local));
                #endif
                if(i.slope.z>1.5h) return Flare(i);
                half4 plate=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                half4 detail=SAMPLE_TEXTURE2D(_Relief,sampler_Relief,i.uv);
                half a=plate.a*i.tint.a;

                // Recessed optics cast a small pool of light on the adjoining metal.
                if(detail.a>.5h)
                {
                    half3 core=lerp(i.tint.rgb,half3(1,1,1),.18h);
                    half3 glow=i.tint.rgb*detail.b*i.tint.a;
                    return half4(core*a+glow*.68h,a);
                }

                // Normals face the viewer. Reflect the current sky and ground across
                // the articulated plates, with a tight highlight in the sun direction.
                half2 bevel=detail.rg*2-1;
                bevel.x*=i.slope.z;
                half3 n=normalize(half3(i.slope.xy+bevel,1));
                half3 reflection=n*(2*n.z)-half3(0,0,1);
                half horizon=reflection.y+.14h*reflection.x*_Sun.x;
                half3 ambient=lerp(_Ground.rgb,_Sky.rgb,smoothstep(-.40h,.40h,horizon));
                half direct=saturate(dot(n,_Sun.xyz))*_Sun.w;
                half glint=pow(saturate(dot(reflection,_Sun.xyz)),18.0h)*_Sun.w;
                half ridge=saturate(length(bevel)*1.7h);
                half polish=smoothstep(.022h,.75h,plate.g);
                half3 alloy=i.tint.rgb*plate.rgb;
                half3 light=ambient+.32h*direct*_Key.rgb;
                half3 spec=_Key.rgb*(.80h*glint+.11h*ridge*direct);
                spec+=_Sky.rgb*pow(saturate(1-abs(horizon-.42h)),7.0h)*.18h;
                half3 shaded=alloy*light+spec*lerp(i.tint.rgb,half3(1,1,1),.46h)*polish;

                // Neutral fill on the alloy keeps the jaw legible in shade.
                // Leave the deep seams and the reflected colour of the sky intact.
                half lift=_MetalLift*smoothstep(.018h,.19h,plate.g);
                shaded+=.21h*lift*alloy*saturate(1-light);
                shaded+=lift*shaded*saturate(1-1.04h*shaded);
                half band=saturate(1-abs(i.slope.w-1));
                shaded+=.40h*band*band*polish*lerp(alloy,half3(1,1,1),.44h);
                // Roll the brightest reflections off gradually. The crown facets
                // should stay distinct when the sweep crosses them in full sun.
                half3 bright=max(shaded-.67h,0);
                shaded=min(shaded,.67h)+bright/(1+bright*3.05h);

                // The scene shows faintly through unlit recesses. No background quad.
                a*=lerp(.76h,.98h,polish);
                return half4(shaded*a,a);
            }
            ENDHLSL
        }
    }
}

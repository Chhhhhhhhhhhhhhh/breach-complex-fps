Shader "Encore/RangeHardware"
{
 SubShader
 {
    Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
    Pass
    {
        Name "Baked enamel"
        Tags { "LightMode"="UniversalForwardOnly" }
        HLSLPROGRAM
        #pragma target 3.5
        #pragma vertex vert
        #pragma fragment frag
        #pragma multi_compile_fog
        #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
        #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "SurfaceNoise.hlsl"
        struct A {float3 p:POSITION; float3 n:NORMAL; float4 finish:TEXCOORD0; half4 c:COLOR;};
        struct V {
            float4 clip:SV_POSITION;
            float3 w:TEXCOORD0;
            half3 n:TEXCOORD1;
            float3 rest:TEXCOORD2;
            half4 finish:TEXCOORD3;
            half4 dye:COLOR;
        };
        V vert(A a) {
            V o;
            o.w=TransformObjectToWorld(a.p);
            o.clip=TransformWorldToHClip(o.w);
            o.n=TransformObjectToWorldNormal(a.n);
            o.rest=a.p;
            o.finish=a.finish;
            o.dye=half4(SRGBToLinear(a.c.rgb),ComputeFogFactor(o.clip.z));
            return o;
        }
        half4 frag(V i):SV_Target {
            half3 n=normalize(i.n);
            half3 v=GetWorldSpaceNormalizeViewDir(i.w);
            // Dirt, burnishing and powder-coat wear move with the falling plate.
            float2 uv=i.rest.xy+i.rest.z*float2(.73,-.58);
            float pixel=max(length(ddx(uv)),length(ddy(uv)));
            float g=value2(uv*15.4);
            float grain=.5;
            [branch] if(pixel<.017)
                grain=lerp(value2(uv*158),.5,smoothstep(.001,.017,pixel));
            half bare=smoothstep(.79,.932,grain*.74+g*.26+i.finish.w*.191);
            half metal=saturate(i.finish.x+bare*.6);
            half3 pigment=i.dye.rgb*(.83+.23*g+.17*(grain-.5));
            pigment=lerp(pigment,half3(.24,.24,.22),bare*.334);
            half glow=i.finish.z;
            Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
            half facing=saturate(dot(n,sun.direction));
            half nv=saturate(dot(n,v));
            half3 h=SafeNormalize(sun.direction+v);
            half shine=saturate(i.finish.y+.12*i.finish.w+.15*bare);
            half spec=pow(saturate(dot(n,h)),exp2(3+shine*6));
            half3 key=sun.color*sun.shadowAttenuation*facing;
            half3 ambient=max(half3(.08,.09,.115),SampleSH(n));
            half occlusion=.52+.48*smoothstep(.01,.27,i.w.y);
            half3 diffuse=pigment*((ambient*.86+key*.34)*occlusion+glow*.72);
            half3 r=reflect(-v,n);
            half band=smoothstep(-.17,.29,r.y);
            half3 env=lerp(half3(.081,.066,.052),half3(.55,.66,.78),band);
            half3 f0=lerp(.038,pigment,metal);
            half3 finish=(env*shine*occlusion+spec*key*(.18+shine*1.36))*
                         lerp(f0,.88,Pow4(1-nv));
            return half4(MixFog(diffuse+finish,i.dye.a),1);
        }
        ENDHLSL
    }
    UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    UsePass "Universal Render Pipeline/Lit/DepthOnly"
    UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
}

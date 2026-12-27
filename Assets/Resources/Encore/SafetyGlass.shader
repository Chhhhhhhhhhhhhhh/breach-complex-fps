Shader "Encore/Safety glass"
{
 Properties
 {
    [NoScaleOffset]_Radiance("Incident sky",2D)="black"{}
    _Map("District",Float)=3
    _Impact("Existing stress",Float)=0
 }
 SubShader
 {
    Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
    Pass
    {
        Name "Laminated"
        Tags { "LightMode"="UniversalForward" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        HLSLPROGRAM
        #pragma vertex vertexGlass
        #pragma fragment pixelGlass
        #pragma target 4.5
        #pragma multi_compile_fog
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_Radiance); SAMPLER(sampler_Radiance);
        #include "Exposure.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Map,_Impact;
        CBUFFER_END
        float4 _EncoreConditions;
        struct IN {float4 p:POSITION;float3 n:NORMAL;};
        struct VS {
            float4 p:SV_POSITION;
            float4 world:TEXCOORD0;
            float3 n:TEXCOORD1;
            float4 local:TEXCOORD2;
        };
        VS vertexGlass(IN i){
            VS o;
            float3 pos=TransformObjectToWorld(i.p.xyz);
            o.p=TransformWorldToHClip(pos);
            o.world=float4(pos,ComputeFogFactor(o.p.z));
            o.n=TransformObjectToWorldNormal(i.n);
            float3 root=TransformObjectToWorld(float3(0,0,0));
            float2 metres=float2(length(TransformObjectToWorldDir(float3(1,0,0),false)),
                                length(TransformObjectToWorldDir(float3(0,1,0),false)));
            o.local.xy=i.p.xy*metres;
            o.local.z=frac(dot(root,float3(.247,.335,.138)));
            o.local.w=frac(dot(root,float3(.523,.172,.417)));
            return o;
        }
        float hashGlass(float2 p){
            float3 s=frac(float3(p.xyx)*float3(.1031,.1099,.1179));
            s+=dot(s,s.yzx+32.53);
            return frac((s.x+s.y)*s.z);
        }
        float grit(float2 q){
            float2 k=floor(q),f=frac(q);
            f=f*f*(3-2*f);
            return lerp(lerp(hashGlass(k),hashGlass(k+float2(1,0)),f.x),
                        lerp(hashGlass(k+float2(0,1)),hashGlass(k+1),f.x),f.y);
        }
        float fracture(float2 p,float count,float radius,float seed,float aa){
            float r=length(p);
            float t=atan2(p.y,p.x)*(.15915494*count)+seed;
            float branch=floor(t);
            float turn=hashGlass(float2(branch,seed))-.5;
            float fall=1-smoothstep(radius*(.468+turn*.78),radius*(.892+turn*.42),r);
            float shift=.5+turn*.63+(grit(float2(r*18,branch+seed))-.5)*.38;
            float cut=abs(frac(t)-shift)*r*(6.283/count);
            float light=1-smoothstep(.00032,.0011+aa,cut);
            float ripple=r*33+turn*5.67+grit(p*50+seed)*.521+.6*frac(t);
            float arcs=1-smoothstep(.011,.023+aa*30,abs(frac(ripple)-.5));
            light=max(light,arcs*.57*(1-smoothstep(.044,.23,r)));
            return saturate((light*fall+(1-smoothstep(.009,.021,r))*.71)*min(1,.00267/aa));
        }
        half4 pixelGlass(VS i):SV_Target{
            float3 eye=GetWorldSpaceNormalizeViewDir(i.world.xyz);
            float3 n=normalize(i.n);
            float2 p=i.local.xy,offset=i.local.zw;
            float aa=clamp(length(fwidth(p))*.6,.00026,.05);
            float2 map=p+offset*4;
            float wet=_EncoreConditions.x*(_Map==9?0:1);
            float2 co=0;
            float drop=0,run=0;
            // The trail still affects reflection LOD on distant wet glass.
            [branch] if(wet>0){
                float2 beads=map*88;
                float2 cell=floor(beads);
                co=frac(beads)-.5;
                float x=hashGlass(cell);
                co+=.18*float2(frac(x*34)-.5,frac(x*11)-.5);
                co.y*=.76;
                float radius=.046+x*x*.199;
                drop=wet*(1-smoothstep(radius*.51,radius+.054,length(co)))*smoothstep(.17,.78,x);
                float trail=grit(float2(map.x*119+grit(map*18)*.38,map.y*2.4+_Time.y*.14));
                run=wet*smoothstep(.736,.904,trail)*smoothstep(.1,.76,grit(map*11));
            }
            float3 tangent=normalize(float3(n.z,.001,-n.x));
            float thin=saturate(1-aa*139);
            float3 refracted=normalize(n+tangent*(co.x*drop*.789+run*.146)*thin+float3(0,co.y*drop*.643,0));
            float3 v=reflect(-eye,refracted);
            float fres=pow(1-saturate(dot(n,eye)),4);
            float3 glow=environmentLight(v,1.27+1.39*run,_Map);
            float grime=grit(map*7)*.56+grit(map*49)*.24+grit(map*3)*.2;
            float3 tint=lerp(float3(.038,.076,.085),float3(.11,.185,.197),grime);
            float3 light=tint+min(glow,1.76)*(.44+fres);
            float alpha=.079+.333*fres+.086*grime+thin*(.248*drop+.116*run);
            float3 sparkle=float3(.616,.754,.828);
            light+=sparkle*thin*(run*.123+drop*max(0,co.y+.082)*2.4);
            if(_Impact>.1&&aa<.014){
                float2 center=float2((offset.x-.5)*.68,(offset.y-.5)*.63);
                float k=fracture(p-center,15,.697,12*offset.x,aa);
                k=max(k,fracture(p-center-float2(.219,.163),9,.31,16*offset.y,aa)*.79);
                light=lerp(light,sparkle*1.22,saturate(k*1.63));
                alpha=max(alpha,k*.844);
            }
            if(_Map==9)alpha+=.17*_EncoreConditions.x*smoothstep(.514,.772,grime);
            return half4(MixFog(light,i.world.w),saturate(alpha));
        }
        ENDHLSL
    }
 }
}

Shader "Encore/Armorer"
{
 Properties
 {
    _BC("Albedo",2D)="gray"{}
    [Normal] _Normal("Normal",2D)="bump"{}
    _Roughness("Roughness",2D)="gray"{}
    _Metallic("Metal",2D)="white"{}
    _Gain("Exposure",Float)=1
 }
 SubShader
 {
    Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
    Pass
    {
        Tags {"LightMode"="SRPDefaultUnlit"}
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BC); SAMPLER(sampler_BC);
        TEXTURE2D(_Normal); SAMPLER(sampler_Normal);
        TEXTURE2D(_Roughness); SAMPLER(sampler_Roughness);
        TEXTURE2D(_Metallic); SAMPLER(sampler_Metallic);
        CBUFFER_START(UnityPerMaterial)
          float _Gain;
        CBUFFER_END
        struct Input {float4 p:POSITION; float3 n:NORMAL; float4 t:TANGENT; float2 uv:TEXCOORD0;};
        struct Vary {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 n:TEXCOORD1; float4 t:TEXCOORD2; float3 eye:TEXCOORD3;};
        Vary vert(Input i)
        {
            Vary o;
            float3 p=TransformObjectToWorld(i.p.xyz);
            o.pos=TransformWorldToHClip(p);
            o.uv=i.uv;
            o.n=TransformWorldToViewDir(TransformObjectToWorldNormal(i.n));
            o.t.xyz=TransformWorldToViewDir(TransformObjectToWorldDir(i.t.xyz));
            // The world-to-view transform reverses handedness. Compensate when
            // reconstructing the bitangent in view space so engraving catches light correctly.
            o.t.w=-i.t.w*GetOddNegativeScale();
            o.eye=TransformWorldToViewDir(GetWorldSpaceViewDir(p));
            return o;
        }
        half4 frag(Vary i):SV_Target
        {
            float3 a=SAMPLE_TEXTURE2D(_BC,sampler_BC,i.uv).rgb;
            float r=SAMPLE_TEXTURE2D(_Roughness,sampler_Roughness,i.uv).r;
            float m=SAMPLE_TEXTURE2D(_Metallic,sampler_Metallic,i.uv).r;
            float3 map=UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal,sampler_Normal,i.uv),1.18);
            float3 v=normalize(i.eye);
            float3 n=normalize(i.n*max(.25,map.z)+i.t.xyz*map.x+cross(i.n,i.t.xyz)*i.t.w*map.y);
            float3 refl=reflect(-v,n);
            float edge=1-saturate(dot(n,v));
            // A high key, a cool strip and a warm rear bounce stay fixed as the
            // gun rotates. Lift very dark finishes without bleaching desert paint.
            float key=saturate(dot(n,float3(-.39,.81,.43)));
            float fill=saturate(dot(n,float3(.76,.12,.63)));
            float hi=saturate(dot(refl,float3(-.53,.65,.54)));
            float warm=saturate(dot(refl,float3(.88,.42,-.21)));
            float strip=exp2(-abs(refl.y-.74)*lerp(31,7,r));
            float dark=1-smoothstep(.009,.13,dot(a,float3(.21,.72,.07)));
            float3 diffuse=(.26+1.08*key+.24*fill+.37*saturate(n.y))*float3(.96,1,1.055);
            diffuse*=1+.32*dark*saturate(n.z);

            // A low, angled softbox breaks up the flat silhouette of the receiver
            // and magazine. The reflection rolls off sooner on polished steel.
            float dy=refl.y-.02+.22*refl.x;
            float panel=saturate(2.5*refl.z-1.5)*exp2(-dy*dy*lerp(94,11,r));
            float3 light=float3(.77,.91,1)*(.015+.091*panel+.66*strip+.74*pow(hi,lerp(45,6,r)));
            light+=float3(1,.82,.63)*(.72*pow(warm,lerp(42,8,r)));
            light+=float3(.65,.82,.96)*edge*edge*(.39+.47*saturate(n.y));
            float3 rim=float3(.59,.82,1)*(.022*saturate(n.y*2)+.155*pow(saturate(n.y+.15),5));
            rim+=float3(1,.79,.60)*.074*pow(saturate(-n.y+.18),6);
            float3 finish=rim*(.9-.42*r)+(a*diffuse*lerp(1.22,.83,m)+light*(.19+m*.42)*(1.28-.73*r))*_Gain;
            return half4(finish/(1+finish*.85),1);
        }
        ENDHLSL
    }
 }
}

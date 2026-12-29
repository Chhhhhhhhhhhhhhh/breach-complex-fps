Shader "Encore/Pavement"
{
 Properties {
    _BaseMap("Aggregate",2D)="white"{}
    [Normal]_BumpMap("Relief",2D)="bump"{}
    _BaseColor("Pigment",Color)=(1,1,1,1)
    _Wet("Rain",Float)=0
    _Rainfall("Drops",Float)=0
    _Roof("Covered",Vector)=(15,12,0,0)
 }
 SubShader
 {
  Tags {"Queue"="Geometry" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline"}
  Pass
  {
   Name "Traffic surface"
   Tags {"LightMode"="UniversalForwardOnly"}
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #pragma multi_compile _ LIGHTMAP_ON
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   #include "SurfaceNoise.hlsl"
    #include "FieldBeam.hlsl"
   TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
   TEXTURE2D(_BumpMap);SAMPLER(sampler_BumpMap);
   CBUFFER_START(UnityPerMaterial)
     float4 _Roof;
     half4 _BaseColor;
     float _Wet,_Rainfall;
   CBUFFER_END
   struct A {float4 p:POSITION;float2 uv:TEXCOORD1;};
   struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 chart:TEXCOORD1;};
   V vert(A a) {
     V o;
     o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);
     o.chart=float3(a.uv*unity_LightmapST.xy+unity_LightmapST.zw,ComputeFogFactor(o.p.z));
     return o;
   }
   float strip(float coord,float extent,float pixel) {
     return (1-smoothstep(extent-.5*pixel,extent+.5*pixel,abs(coord)))*saturate(2*extent/pixel);
   }
   half4 frag(V i):SV_Target {
      float2 p=i.w.xz;
      float2 width=max(.0001,fwidth(p));
      float span=max(width.x,width.y);
      float3 v=GetWorldSpaceNormalizeViewDir(i.w);
      bool range=_Roof.z>.5;
      bool indoors=_Roof.w>.5;
      float2 q=mul(float2x2(.78,.63,-.63,.78),p);
      float big=value2(q*.257);
      float worn=value2(p*1.17);
      float pebble=value2(p*6.76);
      float grain=.5;
      [branch] if(span<.106) grain=lerp(value2(q*46),.5,smoothstep(.012,.106,span));
      // Project in metres on all slabs. Different aggregate sizes and a
      // second, rotated sample break up the repeat down the long lanes.
      float2 st=p*(range?.36:.284);
      half3 rock=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,st).rgb;
      half3 fleck=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q*.858).rgb;
      half2 grooves=UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,st)).xy;
      half3 paint=lerp(rock,fleck,.31)*_BaseColor.rgb;
      float mottling=.51*big+.32*worn+.17*pebble;
      paint*=.72+.52*mottling+.33*(grain-.5);
      if(range) paint=paint*half3(2.81,3.21,3.97)+half3(.012,.017,.026);
      else if(!indoors)paint*=half3(1.115,1.17,1.29);
      float cut=0;
      if(!range) {
          float2 gap=abs(frac(p*.25+.5)-.5)*4;
          float2 seam=(1-smoothstep(.002,.009+.53*width,gap))*saturate(.013/width);
          cut=max(seam.x,seam.y);
          paint*=1-.60*cut;
      }
      float tracks=0;
      float marking=0;
      if(!range && !indoors) {
          // Tyre wear in two wheel paths with a slightly different radius.
          float along=abs(p.y);
          float turn=min(16,abs(along-31));
          float lane=abs(abs(p.x)-7.42-turn*turn*.0087);
          tracks=(1-smoothstep(.05,.22,abs(lane-.88)))*(.55+.45*pebble);
          float y=along-35.4;
          float stripe=strip(abs(p.x)-3.19,.054,width.x)*smoothstep(26,28,along)*(1-smoothstep(43,45,along));
          float stop=strip(y,.071,width.y)*(1-smoothstep(3.1,3.2,abs(p.x)));
          float edge=abs(abs(p.x)-3.67);
          float chevron=strip(frac((p.x+sign(p.x)*along)*1.34)-.5,.235,span*1.5);
          marking=max(stripe,max(stop,chevron*strip(edge,.30,width.x)*(1-smoothstep(2.25,2.36,abs(y)))));
          marking*=smoothstep(.19,.53,.38*grain+.41*pebble+.21*worn);
          paint=lerp(paint,half3(.57,.337,.063)*(.67+.45*grain),.57*marking);
          paint*=1-.32*tracks;
      }
      float2 outer=abs(p)-_Roof.xy;
      float wet=_Wet*(range?1:smoothstep(-.15,.45,max(outer.x,outer.y)));
      float pool=wet*smoothstep(.488,.685,mottling+.057*(grain-.5)-.10*marking);
      float ripple=0;
      [branch] if(_Rainfall>.001 && pool>.04 && span<.059) {
          float2 s=p*2.2;
          float seed=hash2(floor(s));
          float age=frac(_Time.y*(1.16+.48*seed)+seed);
          float2 offset=(frac(seed*float2(35.2,17.7))-.5)*.28;
          float ring=length(frac(s)-.5-offset)-age*.36;
          ripple=(1-smoothstep(.0,.046,abs(ring)))*(1-age)*_Rainfall;
      }
      half3 n=normalize(half3(grooves.x,1.29,grooves.y));
      n=normalize(lerp(n,half3(0,1,0),pool*.95));
      Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
      float3 key=sun.color*sun.shadowAttenuation*saturate(dot(n,sun.direction));
      half3 fill=half3(.34,.407,.51);
      #if defined(LIGHTMAP_ON)
          // The range's old bake still contains the removed containers.
          // The port uses its original indirect lighting in the warehouse.
          if(!range) {
              half3 baked=SampleLightmap(i.chart.xy,n);
              fill=lerp(fill,clamp(baked,.055,1.78),indoors?.92:.655);
          }
      #endif
      half3 light=fill+key*.325;
      float edgeAO=range?smoothstep(.0,1.5,22-abs(p.y)):1;
      float rough=.69+.19*grain-.22*tracks-.15*wet-.4*pool;
      half3 h=SafeNormalize(v+sun.direction);
      float nh=saturate(dot(n,h));
      float fres=Pow4(1-saturate(dot(n,v)));
      half3 finish=paint*light*(1-.32*wet-.18*pool)*(.71+.29*edgeAO);
      finish+=key*pow(nh,exp2(4+6*saturate(1-rough)))*(.026+.207*pool);
      finish+=lerp(half3(.27,.35,.47),unity_FogColor.rgb,.5)*fres*(.024+.076*tracks+.32*pool+.044*wet);
      finish+=pool*ripple*.137;
      if(range) {
          float lane=abs(abs(p.y)-1.53);
          float groove=(1-smoothstep(.071,.16,lane+.016*grain));
          float railSect=strip(abs(p.y)-1.52,.016,width.y);
          float paintBreak=smoothstep(.16,.19,frac((p.x+.36)*.5));
          float five=strip(frac((p.x+20.5)*.2+.5)-.5,.004,.2*width.x);
          float laneTick=strip(abs(p.y)-1.68,.14,width.y);
          finish*=1-.13*groove*smoothstep(-19.0,-17.5,p.x);
          finish=lerp(finish,half3(.272,.284,.252),.27*paintBreak*railSect);
          finish=lerp(finish,half3(.55,.269,.061),.72*laneTick*five);
      }
      finish+=RailBeam(i.w,n,paint);
      return half4(MixFog(finish,i.chart.z),1);
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/ShadowCaster"
  UsePass "Universal Render Pipeline/Lit/DepthOnly"
  UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
}

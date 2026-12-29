Shader "Encore/Windscreen" {
Properties {
  [NoScaleOffset] _Radiance("Street radiance",2D)="black"{}
}
SubShader {
 Tags { "RenderType"="Transparent" "Queue"="Transparent-30" "RenderPipeline"="UniversalPipeline" }
 Pass {
  Tags { "LightMode"="UniversalForwardOnly" }
  Cull Back ZWrite On Blend One OneMinusSrcAlpha
  HLSLPROGRAM
  #pragma target 4.5
  #pragma vertex vert
  #pragma fragment frag
  #pragma multi_compile_fog
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
  TEXTURE2D(_Radiance); SAMPLER(sampler_Radiance);
  #include "Exposure.hlsl"
  #include "Local.hlsl"
  #include "SurfaceNoise.hlsl"
  float4 _EncoreConditions;
  float4 _EncoreMirrorPlane;
  float _EncoreRainfall;
  struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;half3 n:TEXCOORD1;float3 local:TEXCOORD2;float fog:TEXCOORD3;};
  V vert(float3 p:POSITION,float3 n:NORMAL){
      V o;o.local=p;o.w=TransformObjectToWorld(p);
      o.n=TransformObjectToWorldNormal(n);
      o.p=TransformWorldToHClip(o.w);o.fog=ComputeFogFactor(o.p.z);return o;
  }
  half4 frag(V i):SV_Target {
      half3 v=GetWorldSpaceNormalizeViewDir(i.w);
      half3 n=normalize(i.n);
      float3 axis=TransformWorldToObjectDir(n);
      float2 uv=float2(i.local.x+.61*i.local.z,i.local.y-.324*abs(i.local.z));
      float2 footprint=fwidth(uv);
      float rain=_EncoreConditions.x*(1-smoothstep(.002,.012,max(footprint.x,footprint.y)));
      float bead=0;
      [branch] if(rain>0) {
          float2 cell=uv*float2(104,89);
          float seed=hash2(floor(cell));
          float2 q=frac(cell)-.5+.43*(frac(seed*float2(183.24,3.75))-.5);
          float r=dot(q,q);
          bead=rain*(1-smoothstep(.002,.038,r))*step(.32,seed);
          float trails=value2(uv*float2(160,3)+float2(1,_Time.y*.12));
          float arc=length(float2(frac(i.local.x*1.37+.19)-.5,(i.local.y-.055)*2.37));
          float wipe=(1-smoothstep(.66,.727,arc))*smoothstep(.07,.13,arc)*smoothstep(.31,.54,axis.z);
          bead*=saturate(.435+trails)*(1-.60*wipe);
          n=normalize(n+bead*(float3(q.x,q.y,q.x*.61))*.91);
      }
      float nv=saturate(dot(n,v));
      float3 reflection=reflect(-v,n);
      float3 room=environmentLight(reflection,.82+bead,3);
      if(_EncoreMirrorPlane.z<.5 && _EncoreConditions.z>.5)
          room=nearbyRoom(i.w,reflection,.145,room);
      float fres=.045+.72*Pow4(1-nv);
      float sky=smoothstep(-.22,.67,reflection.y);
      float border=1-smoothstep(.018,.066,i.local.y);
      float tint=saturate(.207+.18*sky+fres+.34*border);
      float3 base=lerp(float3(.003,.007,.010),float3(.018,.038,.053),sky);
      // Very shallow curvature in the laminated windshield carries the
      // building lights across its surface as the viewer walks past it.
      float2 skyline=float2(atan2(reflection.x,reflection.z)*4.5,reflection.y*13);
      skyline+=i.local.xy*float2(.39,.52)+float2(i.local.z*.52,0);
      float2 w=abs(frac(skyline)-.5);
      float window=hash2(floor(skyline));
      float windows=(1-smoothstep(.239,.367,w.x))*(1-smoothstep(.103,.221,w.y));
      float valid=(1-smoothstep(.14,.52,max(fwidth(skyline.x),fwidth(skyline.y))))*sky;
      room+=half3(.48,.60,.81)*windows*valid*smoothstep(.6,.982,window)*.49;
      float3 c=base*(.28+.31*saturate(n.y))+room*(.069+fres+.049*sky);
      float3 leak=half3(.085,.137,.195)*bead*(.23+.54*sky);
      c+=leak;
      c*=1-.59*border;
      float lines=abs(frac(i.local.y*17.1)-.5);
      float heater=(1-smoothstep(.008,.026+.4*fwidth(i.local.y)*17.1,lines))*(1-smoothstep(.001,.009,fwidth(i.local.y)));
      c=lerp(c,half3(.092,.044,.017),heater*step(i.local.z,-.88)*smoothstep(.38,.79,-axis.z)*.86);
      return half4(MixFog(c,i.fog),tint);
  }
  ENDHLSL
 }
}
}

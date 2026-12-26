Shader "Encore/District" {
 SubShader {
  Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline"}
  Pass {
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct V {float4 p:SV_POSITION;float3 world:TEXCOORD0;float2 uv:TEXCOORD1; half4 color:COLOR;};
   V vert(float4 p:POSITION,float2 uv:TEXCOORD0,half4 color:COLOR) {
     V o; o.world=TransformObjectToWorld(p.xyz);o.p=TransformWorldToHClip(o.world);
     o.uv=uv;o.color=color;return o;
   }
   float hash(float2 p) { float3 a=frac(p.xyx*.1031); a+=dot(a,a.yzx+33.33); return frac((a.x+a.y)*a.z); }
   half4 frag(V i):SV_Target {
     float2 uv=i.uv*float2(.61,.34);
     float2 cell=floor(uv);
     float2 pane=abs(frac(uv)-.5);
     float w=step(pane.x,.36)*step(pane.y,.21)*i.color.a;
     float3 col=i.color.rgb*.23*(1-.31*w);
     col+=float3(1.35,.74,.35)*step(.916,hash(cell))*w;
     float dist=distance(_WorldSpaceCameraPos,i.world);
     float fog=clamp(.025+dist*.0052-i.world.y*.002,.18,.96);
     return half4(lerp(col,unity_FogColor.rgb,fog),1);
   }
   ENDHLSL
  }
 }
}

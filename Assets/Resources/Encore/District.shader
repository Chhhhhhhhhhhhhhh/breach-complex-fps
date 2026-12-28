Shader "Encore/District" {
 SubShader {
  Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline"}
  Pass {
   // The horizon boxes are closed on top with inward-facing triangles.
   Cull Front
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
     float2 pixel=max(fwidth(uv),.005);
     float2 aperture=1-smoothstep(float2(.36,.21)-.55*pixel,float2(.36,.21)+.55*pixel,pane);
     float resolved=1-smoothstep(.30,.91,max(pixel.x,pixel.y));
     float w=lerp(.3024,aperture.x*aperture.y,resolved)*i.color.a;
     float3 col=i.color.rgb*.23*(1-.31*w);
     // Let the top of a pane catch the sky and retain a subtle concrete sill.
     float y=frac(uv.y);
     col+=float3(.013,.022,.036)*w*y*resolved;
     float lit=lerp(.084,step(.916,hash(cell)),resolved);
     col+=float3(1.35,.74,.35)*lit*w;
     float dist=distance(_WorldSpaceCameraPos,i.world);
     float fog=clamp(.034+dist*.00445-i.world.y*.002,.18,.94);
     return half4(lerp(col,unity_FogColor.rgb,fog),1);
   }
   ENDHLSL
  }
 }
}

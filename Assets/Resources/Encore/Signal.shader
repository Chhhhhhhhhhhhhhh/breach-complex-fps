Shader "Encore/Signal" {
 Properties { [HDR]_Color("Tint",Color)=(1,1,1,1) _Soft("Soft edge",Float)=0 }
 SubShader {
  Tags {"Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline"}
  Pass {
   Cull Off Blend SrcAlpha OneMinusSrcAlpha ZWrite Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct V {float4 p:SV_POSITION;float2 uv:TEXCOORD0;half4 c:COLOR;};
   float4 _Color; float _Soft;
   V vert(float4 p:POSITION,float2 uv:TEXCOORD0,half4 color:COLOR) {
     V o; o.p=TransformObjectToHClip(p.xyz); o.uv=uv; o.c=color*_Color; return o;
   }
   half4 frag(V i):SV_Target {
     float2 u=i.uv*2-1;
     i.c.a*=lerp(1,pow(saturate(1-dot(u,u)),1.8),_Soft);
     return i.c;
   }
   ENDHLSL
  }
 }
}

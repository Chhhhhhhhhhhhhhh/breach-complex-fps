Shader "Encore/Signal" {
 Properties { [HDR]_Color("Tint",Color)=(1,1,1,1) _Soft("Soft edge",Float)=0
  _Canopy("Shelter",2D)="black" {} _Shelter("Clip to roofs",Float)=0 }
 SubShader {
  Tags {"Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline"}
  Pass {
   Cull Off Blend SrcAlpha OneMinusSrcAlpha ZWrite Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct V {float4 p:SV_POSITION;float2 uv:TEXCOORD0;half4 c:COLOR; float3 ws:TEXCOORD1;};
   float4 _Color; float _Soft,_Shelter;
   TEXTURE2D(_Canopy); SAMPLER(sampler_Canopy);
   V vert(float4 p:POSITION,float2 uv:TEXCOORD0,half4 color:COLOR) {
     V o; o.ws=TransformObjectToWorld(p.xyz); o.p=TransformWorldToHClip(o.ws); o.uv=uv; o.c=color*_Color; return o;
   }
   half4 frag(V i):SV_Target {
     if(_Shelter>.5){
       float h=SAMPLE_TEXTURE2D(_Canopy,sampler_Canopy,i.ws.xz/160+.5).r;
       clip(i.ws.y-(h*255-32)*.125+.015);
     }
     float2 u=i.uv*2-1;
     i.c.a*=lerp(1,pow(saturate(1-dot(u,u)),1.8),_Soft);
     return i.c;
   }
   ENDHLSL
  }
 }
}

Shader "Encore/Saloon" {
SubShader {
  Tags { "RenderType"="Opaque" "Queue"="Geometry+10" "RenderPipeline"="UniversalPipeline" }
  Pass {
   Tags { "LightMode"="UniversalForwardOnly" }
   Cull Back ZWrite On
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   struct A {float3 p:POSITION;float3 n:NORMAL;float4 uv:TEXCOORD0;half4 c:COLOR;};
   struct V {float4 p:SV_POSITION;half3 n:TEXCOORD0;float3 local:TEXCOORD1;half4 colour:COLOR;half3 v:TEXCOORD2;float fog:TEXCOORD3;};
   V vert(A i){
       V o;
       float3 w=TransformObjectToWorld(i.p);
       o.p=TransformWorldToHClip(w);
       o.n=TransformObjectToWorldNormal(i.n);
       o.v=GetWorldSpaceNormalizeViewDir(w);
       o.local=i.p;
       o.colour=half4(SRGBToLinear(i.c.rgb),i.uv.z);
       o.fog=ComputeFogFactor(o.p.z);
       return o;
   }
   half4 frag(V i):SV_Target {
       half3 n=normalize(i.n);
       half3 v=normalize(i.v);
       float y=i.local.y;
       half3 c=i.colour.rgb;
       float height=smoothstep(.02,.42,y);
       half rim=Pow4(1-saturate(dot(n,v)));
       if(i.colour.a>4.5 && i.colour.a<5.5){
           half pane=smoothstep(.09,.26,y)*(1-smoothstep(.401,.585,y))*(1-abs(n.y));
           c=lerp(half3(.003,.005,.009),half3(.073,.121,.157),pane);
           c+=half3(.011,.018,.026)*smoothstep(.095,.38,y);
       } else {
           float overhead=saturate(dot(n,normalize(float3(-.48,1,.35))));
           c*=half3(.65,.73,.9)*(.171+.874*overhead+.291*height);
           c+=(rim*.084+pow(overhead,14)*.042)*(.38+.62*height);
       }
       return half4(MixFog(c,i.fog),1);
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
}

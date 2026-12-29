Shader "Encore/District" {
 SubShader {
  Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline"}
  Pass {
   // The horizon boxes are closed on top with inward-facing triangles.
   Cull Front
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct V {float4 p:SV_POSITION;float3 world:TEXCOORD0;float2 uv:TEXCOORD1;half4 color:COLOR;};
   V vert(float4 p:POSITION,float2 uv:TEXCOORD0,half4 color:COLOR) {
     V o;o.world=TransformObjectToWorld(p.xyz);o.p=TransformWorldToHClip(o.world);
     o.uv=uv;o.color=color;return o;
   }
   float hash(float2 p) { float3 a=frac(p.xyx*.1031); a+=dot(a,a.yzx+33.33); return frac((a.x+a.y)*a.z); }
   half4 frag(V i):SV_Target {
     // Bay proportions and bands are keyed to the building, rather than
     // deriving occupancy from the viewing direction or time.
     float b=frac(i.color.g*63.7);
     float2 uv=i.uv*float2(lerp(.435,.614,b),lerp(.272,.315,b));
     float2 id=floor(uv);
     float2 st=frac(uv);
     float2 pixel=max(fwidth(uv),.005);
     float resolved=1-smoothstep(.29,.86,max(pixel.x,pixel.y));
     float2 panel=abs(st-.5);
     float slab=1-smoothstep(.033,.034+pixel.y,min(st.y,1-st.y));
     float band=step(.7,b);
     float2 frame=lerp(float2(.348,.257),float2(.472,.367),band);
     float2 aperture=1-smoothstep(frame-.52*pixel,frame+.52*pixel,panel);
     float w=lerp(frame.x*frame.y*4,aperture.x*aperture.y,resolved)*i.color.a;
     float3 wall=i.color.rgb*lerp(.32,.17,band);
     wall*=1-.26*resolved*slab*i.color.a;
     float office=hash(float2(floor(id.x*.34),id.y));
     float roll=hash(id);
     float blinds=smoothstep(.32,1.04,st.y+.53*roll);
     float3 glass=lerp(float3(.012,.023,.042),float3(.102,.174,.252),blinds);
     glass*=.45+.35*b+.4*roll;
     float lit=lerp(.097,step(.923,office*.57+.43*roll)+.54*step(.974,office),resolved);
     float3 lamp=lerp(float3(1.47,.733,.283),float3(.73,.946,1.17),step(.731,office)*step(.7,roll));
     float3 colour=lerp(wall,glass+lamp*lit*(.56+.47*st.y),w);
     float dist=distance(_WorldSpaceCameraPos,i.world);
     float clear=clamp(.855-.00263*dist+.0023*i.world.y,.17,.88);
     float fog=max(1-clear,saturate(1-exp2(-.5*dist*dist*unity_FogParams.x*unity_FogParams.x)));
     return half4(lerp(colour,unity_FogColor.rgb*half3(.93,.966,1),fog),1);
   }
   ENDHLSL
  }
 }
}

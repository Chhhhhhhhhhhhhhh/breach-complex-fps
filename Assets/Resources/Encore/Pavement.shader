Shader "Encore/Pavement" {
 Properties { _Wet("Rain",Float)=0 _Rainfall("Drops",Float)=0 _Roof("Covered",Vector)=(15,12,0,0) }
 SubShader {
  Tags {"Queue"="Transparent-100" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline"}
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;};
   #include "SurfaceNoise.hlsl"
   CBUFFER_START(UnityPerMaterial)
   float4 _Roof;float _Wet, _Rainfall;
   CBUFFER_END
   V vert(float4 p:POSITION) {
     V o; o.w=TransformObjectToWorld(p.xyz);o.p=TransformWorldToHClip(o.w);return o;
   }
   half4 frag(V i):SV_Target {
      float2 p=i.w.xz;
      float len=distance(i.w,_WorldSpaceCameraPos);
      // Band-limit the aggregate and expansion cuts separately. A shallow
      // view can cover many cm along one axis and only mm along the other.
      float2 width=max(.0001,fwidth(p));
      float span=max(width.x,width.y);
      float2 q=mul(float2x2(.78,.63,-.63,.78),p);
      float grain=.5;
      [branch] if(span<.106)
          grain=lerp(value2(p*19),.5,smoothstep(.016,.106,span));
      float f=value2(p*.34)*.47+value2(q*1.24)*.32+value2(p*5)*.15+grain*.06;
      float2 gap=abs(frac(p*.25+.5)-.5)*4;
      float2 cut=(1-smoothstep(.003,.01+.56*width,gap))*saturate(.014/width);
      float seam=max(cut.x,cut.y);
      float track=sin(.36*q.x+value2(q*.13)*1.9);
      track*=track; track*=track;
      float scuff=track*track*track*track*track*smoothstep(.35,.72,grain);
      float shade=.055+.32*smoothstep(.33,.7,f)+.31*seam+.22*scuff+.12*(grain-.5);
      float2 edge=abs(p)-_Roof.xy;
      float wet=_Wet*smoothstep(-.15,.45,max(edge.x,edge.y));
      half3 col=half3(.006,.009,.012);
      [branch] if(wet>.001) {
         float pool=smoothstep(.485,.655,f+.035*(grain-.5))*wet;
         float g=saturate(1-(_WorldSpaceCameraPos.y-i.w.y)/max(.001,len));
         float fresnel=g*g*g;
         float ripple=0;
         [branch] if(_Rainfall>.001 && len<14) {
            float2 s=p*2.2;
            float seed=hash2(floor(s));
            float age=frac(_Time.y*(1.16+.48*seed)+seed);
            float2 offset=(frac(seed*float2(35.2,17.7))-.5)*.28;
            float ring=length(frac(s)-.5-offset)-age*.36;
            ripple=(1-smoothstep(.0,.046,abs(ring)))*(1-age)*(1-len/14);
         }
         col+=pool*(unity_FogColor.rgb*(.045+fresnel*.41)+ripple*.086*_Rainfall);
         shade=lerp(shade,.34+pool*.21,wet);
      }
      return half4(col,saturate(shade)*(1-smoothstep(34,80,len)));
   }
   ENDHLSL
  }
 }
}

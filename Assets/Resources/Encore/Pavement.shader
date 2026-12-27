Shader "Encore/Pavement" {
 Properties { _Wet("Rain",Float)=0 _Rainfall("Drops",Float)=0 _Roof("Covered",Vector)=(15,12,0,0) }
 SubShader {
  Tags {"Queue"="Transparent-100" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline"}
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;};
   float4 _Roof;float _Wet, _Rainfall;
   V vert(float4 p:POSITION) {
     V o; o.w=TransformObjectToWorld(p.xyz);o.p=TransformWorldToHClip(o.w);return o;
   }
   float hash(float2 p) {float3 a=frac(p.xyx*.1031);a+=dot(a,a.yzx+33.33);return frac((a.x+a.y)*a.z);}
   float n(float2 p) {
      float2 a=floor(p), u=frac(p);u=u*u*(3.-2.*u);
      return lerp(lerp(hash(a),hash(a+float2(1,0)),u.x),lerp(hash(a+float2(0,1)),hash(a+1),u.x),u.y);
   }
   half4 frag(V i):SV_Target {
      float2 p=i.w.xz;
      float len=distance(i.w,_WorldSpaceCameraPos);
      float grain=n(p*19);
      float2 q=mul(float2x2(.78,.63,-.63,.78),p);
      float f=n(p*.34)*.47+n(q*1.24)*.32+n(p*5)*.15+grain*.06;
      float2 gap=abs(frac(p*.25+.5)-.5);
      float seam=1-smoothstep(.001,.003+fwidth(p.x)*.18,min(gap.x,gap.y));
      float scuff=pow(abs(sin(.36*q.x+n(q*.13)*1.9)),20)*smoothstep(.35,.72,grain);
      float shade=.06+.32*smoothstep(.33,.7,f)+.2*seam+.22*scuff;
      float2 edge=abs(p)-_Roof.xy;
      float wet=_Wet*smoothstep(-.15,.45,max(edge.x,edge.y));
      half3 col=half3(.006,.009,.012);
      if(wet>.001) {
         float pool=smoothstep(.485,.655,f+.035*(grain-.5))*wet;
         float fresnel=pow(saturate(1-normalize(_WorldSpaceCameraPos-i.w).y),3);
         float2 s=p*2.2;
         float age=frac(_Time.y*1.45+hash(floor(s)));
         float ring=length(frac(s)-.5)-age*.48;
         float ripple=(1-smoothstep(.0,.046,abs(ring)))*(1-age)*saturate(1-len/14);
         col+=pool*(unity_FogColor.rgb*(.045+fresnel*.41)+ripple*.086*_Rainfall);
         shade=lerp(shade,.34+pool*.21,wet);
      }
      return half4(col,saturate(shade)*(1-smoothstep(34,80,len)));
   }
   ENDHLSL
  }
 }
}

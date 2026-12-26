Shader "Encore/Coast" {
 Properties {
    [NoScaleOffset] _Tex("Clouds", Cube) = "white" {}
    _SunDir("Sun",Vector)=(0,1,0,0)
    _Haze("Haze",Color)=(1,1,1,1)
    _High("Upper sky",Color)=(1,1,1,1)
    _Cloud("Cloud tops",Color)=(1,1,1,1)
    _SunColor("Light",Color)=(1,1,1,1)
    _Rain("Rain",Float)=0
 }
 SubShader {
  Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
  Cull Off ZWrite Off
  Pass {
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURECUBE(_Tex); SAMPLER(sampler_Tex);
   float4 _SunDir, _SunColor, _Cloud, _High, _Haze;
   float _Rain;
   struct V {float4 pos:SV_POSITION; float3 dir:TEXCOORD0;};
   V vert(float4 pos:POSITION) {
     V o; o.pos=TransformObjectToHClip(pos.xyz); o.dir=pos.xyz; return o;
   }
   half4 frag(V i):SV_Target {
     float3 d=normalize(i.dir);
     float h=saturate(d.y);
     float3 uv=normalize(float3(-d.x+0.013*sin(_Time.y*.024),d.y+.04,-d.z));
     float3 tex=SAMPLE_TEXTURECUBE(_Tex,sampler_Tex,uv).rgb;
     float cloud=smoothstep(.035,.68,tex.r*.78+tex.g*.22);
     float3 sky=lerp(_Haze.rgb,_High.rgb,1-exp(-h*4.1));
     float lum=saturate(dot(d,normalize(_SunDir.xyz)));
     sky=lerp(sky,_Cloud.rgb*(.48+.65*tex.r),cloud*(.81+.18*_Rain)*smoothstep(.01,.27,h));
     float rim=pow(lum,9.0)*.37+pow(lum,85.0)*.7+pow(lum,1500.0)*1.6+smoothstep(.99976,.99984,lum)*5;
     sky+=_SunColor.rgb*rim*(1-cloud*.53)*(1-_Rain);
     return half4(sky,1);
   }
   ENDHLSL
  }
 }
}

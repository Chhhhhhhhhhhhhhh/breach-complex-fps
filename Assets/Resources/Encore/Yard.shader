Shader "Encore/Yard" {
 Properties { _MainTex("Board",2D)="white"{} }
 SubShader {
  Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline"}
  Pass {
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct V {float4 p:SV_POSITION;float2 uv:TEXCOORD0;half4 c:COLOR;float fog:TEXCOORD1;};
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   V vert(float4 p:POSITION,float2 uv:TEXCOORD0,half4 color:COLOR) {
      V o; o.p=TransformObjectToHClip(p.xyz);o.uv=uv;o.c=color;o.fog=ComputeFogFactor(o.p.z);return o;
   }
   half4 frag(V i):SV_Target {
      half3 c=i.c.rgb;
      if (i.c.a<.1) {
        float2 uv=i.uv;
        c=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv).rgb;
        // Three pools under the hooded strip lights at x=1/6, 1/2, 5/6.
        float u=frac(uv.x*3)-.5;
        float falloff=uv.y*uv.y*uv.y;
        float lamp=1-smoothstep(.0,.51,abs(u));
        float lip=1-smoothstep(.0,.042,min(uv.y,1-uv.y));
        c*=.69+.34*uv.y-.16*lip;
        c+=c*half3(.41,.335,.22)*falloff*lamp;
      }
      if (i.c.a>.95) c*=4.2;
      return half4(MixFog(c,i.fog),1);
   }
   ENDHLSL
  }
 }
}

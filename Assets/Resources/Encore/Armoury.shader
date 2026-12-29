Shader "Encore/Armoury" {
Properties {
 [NoScaleOffset] _BC("Receiver",2D)="white"{}
 [NoScaleOffset][Normal] _Normal("Machining",2D)="bump"{}
 [NoScaleOffset] _Metallic("Metal",2D)="black"{}
 [NoScaleOffset] _Roughness("Finish",2D)="gray"{}
 [NoScaleOffset] _Emission("Luminous paint",2D)="black"{}
 _Response("Ambient / edge / finish / grain", Vector)=(1.1,.56,1.01,.93)
 [NoScaleOffset] _Alpha("Housing aperture",2D)="white"{}
 [HideInInspector] _Clip("Cutout",Float)=0
 _TintColor("Tint",Color)=(1,1,1,1)
 _MetallicRemapping("Metal limits",Vector)=(.1,.7,0,0)
 _RoughnessRemapping("Gloss limits",Vector)=(.25,.6,0,0)
 [HDR] _EmissionColor("Marker colour",Color)=(1,1,1,1)
 _EmissionStrength("Markers",Float)=1
 [HideInInspector] _SharedMask("Combined mask",Float)=0
 [HideInInspector] _Cull("Cull",Float)=2
}
SubShader {
 Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
 Pass {
  Name "Receiver"
  Tags { "LightMode"="UniversalForwardOnly" }
  Cull [_Cull] ZWrite On
  HLSLPROGRAM
  #pragma target 4.5
  #pragma vertex vert
  #pragma fragment frag
  #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
  #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
  TEXTURE2D(_Alpha); SAMPLER(sampler_Alpha);
  TEXTURE2D(_BC); SAMPLER(sampler_BC);
  TEXTURE2D(_Normal); SAMPLER(sampler_Normal);
  TEXTURE2D(_Metallic); SAMPLER(sampler_Metallic);
  TEXTURE2D(_Roughness); SAMPLER(sampler_Roughness);
  TEXTURE2D(_Emission); SAMPLER(sampler_Emission);
  CBUFFER_START(UnityPerMaterial)
      float4 _Normal_TexelSize;
      half4 _Response;
      half4 _TintColor,_MetallicRemapping,_RoughnessRemapping,_EmissionColor;
      half _EmissionStrength,_SharedMask,_Cull,_Clip;
  CBUFFER_END
  TEXTURE2D(_EncoreNoiseLattice); SAMPLER(sampler_EncoreNoiseLattice);
  float _EncoreNoiseStep;
  struct A { float3 p:POSITION; float3 n:NORMAL; float4 t:TANGENT; float2 uv:TEXCOORD0; };
  struct V { float4 p:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1;
             half4 t:TEXCOORD2; float2 uv:TEXCOORD3; half3 ambient:TEXCOORD4; };
  V vert(A a) {
      V o;
      o.w=TransformObjectToWorld(a.p);
      o.p=TransformWorldToHClip(o.w);
      o.n=TransformObjectToWorldNormal(a.n);
      o.t=half4(TransformObjectToWorldDir(a.t.xyz),a.t.w*GetOddNegativeScale());
      o.uv=a.uv;o.ambient=SampleSH(o.n);
      return o;
  }

  half surfaceNoise(float2 p) {
      return SAMPLE_TEXTURE2D_LOD(_EncoreNoiseLattice,sampler_EncoreNoiseLattice,p*_EncoreNoiseStep,0).r-.5;
  }
  half3 readNormal(float2 uv) {
      return UnpackNormal(SAMPLE_TEXTURE2D(_Normal,sampler_Normal,uv));
  }
  // Estimate the local ridge from the normal map in texture space, not from
  // camera depth. Fine marks and edge wear remain attached to moving parts.
  half relief(float2 uv,float2 stepUV) {
      half a=readNormal(uv+float2(stepUV.x,0)).x-readNormal(uv-float2(stepUV.x,0)).x;
      half b=readNormal(uv+float2(0,stepUV.y)).y-readNormal(uv-float2(0,stepUV.y)).y;
      return clamp((a+b)*.72,-1,1);
  }
  half4 frag(V i):SV_Target {
      float2 uv=i.uv;
      if(_Clip>.5)clip(SAMPLE_TEXTURE2D(_Alpha,sampler_Alpha,uv).r-.5);
      float2 texel=uv*_Normal_TexelSize.zw;
      float2 footprint=fwidth(texel);
      float span=max(footprint.x,footprint.y);
      half detail=1-smoothstep(1.5,6.25,span);
      half3 albedo=SAMPLE_TEXTURE2D(_BC,sampler_BC,uv).rgb*_TintColor.rgb;
      half mask=SAMPLE_TEXTURE2D(_Metallic,sampler_Metallic,uv).r;
      half cut=SAMPLE_TEXTURE2D(_Roughness,sampler_Roughness,uv).r;
      cut=lerp(cut,.64-.24*mask,_SharedMask);
      half metal=saturate(lerp(_MetallicRemapping.x,_MetallicRemapping.y,mask));
      half gloss=lerp(_RoughnessRemapping.x,_RoughnessRemapping.y,1-cut);
      half3 slope=readNormal(uv);

      float2 grainUV=float2(texel.x*.904+texel.y*.43,texel.y*.904-texel.x*.43);
      half coarse=surfaceNoise(grainUV*.051);
      half fine=surfaceNoise(grainUV*.644)*(1-smoothstep(.8,2.9,span))*_Response.w;
      half grind=surfaceNoise(grainUV*float2(.011,.317))*(1-smoothstep(.94,4.67,span))*_Response.w;
      half reliefSign=relief(uv,_Normal_TexelSize.xy*2.35)*detail;
      // Fade curvature through the mip chain and use the underlying
      // geometry normal to emphasize exposed, hard edges.
      half bevel=dot(ddx(i.n),SafeNormalize(ddx(i.w)))+dot(ddy(i.n),SafeNormalize(ddy(i.w)));
      half lip=saturate(reliefSign-.083+bevel*.44)*(.54+.59*mask)*saturate(.81+.81*coarse+.74*grind)*_Response.y;
      half pocket=saturate(-reliefSign-bevel*.4);
      half nick=smoothstep(.295,.46,grind+fine*.61)*saturate(.36+coarse)*metal;
      albedo*=.971+.22*coarse+.244*fine+.203*grind*metal;
      albedo=lerp(albedo,half3(.301,.318,.322),lip*.65+nick*.22);
      gloss=clamp(gloss+.056+.093*grind+.106*fine+.102*lip-.087*pocket,.217,.822);
      metal=lerp(metal,.91,lip);
      slope.xy+=half2(fine*.042,grind*.055+fine*.021);

      half3 geometric=normalize(i.n);
      half3 t=SafeNormalize(i.t.xyz-geometric*dot(geometric,i.t.xyz));
      half3 b=cross(geometric,t)*i.t.w;
      half3 n=SafeNormalize(geometric*slope.z+t*slope.x+b*slope.y);
      half3 v=GetWorldSpaceNormalizeViewDir(i.w);
      float nv=saturate(dot(n,v));
      half edge=Pow4(1-nv);
      half cavity=(1-.63*pocket)*lerp(.673,1,saturate(slope.z));
      float roughAA=min(.197,.37*length(fwidth(n)));
      gloss=max(.192,gloss-roughAA);

      Light sun=GetMainLight();
      BRDFData brdf;
      half alpha=1;
      InitializeBRDFData(albedo,metal,0,gloss,alpha,brdf);
      half3 direct=LightingPhysicallyBased(brdf,sun,n,v);
      // Keep a tight highlight at the top of the bolt and a much broader
      // return on parkerized steel. Polymer stays diffuse and low contrast.
      half3 ray=reflect(-v,n);
      half sky=smoothstep(-.32,.64,ray.y);
      half3 hot=saturate(sun.color*.37);
      half3 fill=lerp(half3(.206,.233,.269),half3(.884,1.03,1.219),n.y*.5+.5);
      half3 wrapped=saturate((i.ambient+half3(.094,.144,.207))*.73);
      half3 indirect=albedo*(fill*.933+wrapped*.64)*(1-.24*metal);
      half3 raised=half3(.024,.029,.036)*(.54+.71*saturate(n.y*.66+.43));
      half painted=1-smoothstep(.015,.166,dot(albedo,half3(.23,.67,.10)));
      half grain=1+.216*coarse+.28*fine+.221*grind*metal;
      indirect+=raised*(.228+.772*painted)*grain;
      half3 environment=lerp(half3(.084,.077,.068),half3(.411,.51,.644),sky);
      float3 lightRay=SafeNormalize(sun.direction+float3(0,.10,0));
      float broad=pow(saturate(dot(ray,lightRay)),exp2(1.29+gloss*3.1));
      float band=pow(saturate(1-abs(ray.y-.21)),4.5+gloss*6);
      float slit=pow(saturate(dot(ray,normalize(half3(-.705,.44,-.56)))),7);
      float lift=pow(saturate(dot(ray,normalize(half3(.571,.67,.473)))),14);
      environment+=hot*(broad*.28+.11*band)+half3(.45,.58,.71)*(slit+.61*lift+.203*band);
      environment*=1+.12*grind+.087*fine;
      half3 reflection=lerp(.044,albedo+.047,metal);
      half3 spec=environment*lerp(reflection,.351,edge*.74)*(.45+.81*gloss);
      half3 col=direct*.644+indirect*_Response.x+spec*_Response.z;
      #if defined(_ADDITIONAL_LIGHTS)
          InputData inputData=(InputData)0;
          inputData.positionWS=i.w;
          inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.p);
          uint lights=GetAdditionalLightsCount();
          LIGHT_LOOP_BEGIN(lights)
              Light lamp=GetAdditionalLight(lightIndex,i.w);
              col+=LightingPhysicallyBased(brdf,lamp,n,v)*.78;
          LIGHT_LOOP_END
      #endif
      col*=cavity;
      half3 luminous=SAMPLE_TEXTURE2D(_Emission,sampler_Emission,uv).rgb;
      col+=luminous*_EmissionColor.rgb*_EmissionStrength;
      return half4(col,1);
  }
  ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 UsePass "Universal Render Pipeline/Lit/DepthNormals"
}
}

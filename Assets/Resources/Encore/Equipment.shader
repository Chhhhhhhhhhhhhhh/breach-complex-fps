Shader "Encore/Equipment" {
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
  Pass {
   Name "Yard equipment"
   Tags {"LightMode"="UniversalForwardOnly"}
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   #include "SurfaceNoise.hlsl"
    #include "FieldBeam.hlsl"
   float4 _EncoreYardWeather;
   struct A {float4 p:POSITION; float3 n:NORMAL; half4 c:COLOR; float4 uv:TEXCOORD0;};
   struct V {
      float4 clip:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1;
      float4 uv:TEXCOORD2; float3 rest:TEXCOORD3; half4 paint:COLOR;
   };
   V vert(A a) {
      V o;o.w=TransformObjectToWorld(a.p.xyz);o.clip=TransformWorldToHClip(o.w);
      o.n=TransformObjectToWorldNormal(a.n);o.rest=a.p.xyz;o.uv=a.uv;
      o.paint=half4(SRGBToLinear(a.c.rgb),ComputeFogFactor(o.clip.z));return o;
   }
   // Perspective depth for the sealed cab. Clip the viewing ray to the
   // trim before drawing each interior plane, including at the side windows.
   float cabRect(float2 p,float2 radius,float edge,float width) {
      float2 q=abs(p)-radius+edge;
      return 1-smoothstep(-width,width,length(max(q,0))+min(max(q.x,q.y),0)-edge);
   }
   half3 cabLight(float3 p,float3 ray,float px,float3 skylight) {
      float3 endWall=lerp(float3(-1.088,1.57,1.05),float3(1.088,2.58,2.22),step(0,ray));
      float3 t=(endWall-p)/(lerp(-1.,1.,step(0,ray))*max(abs(ray),.0001));
      float len=min(t.x,min(t.y,t.z));
      float3 wallHit=p+ray*len;
      float aa=clamp(px*1.4,.004,.035);
      float side=step(t.x,min(t.y,t.z));
      float window=side*cabRect(wallHit.zy-float2(1.523,2.267),float2(.398,.268),.036,aa);
      float other=(1-side)*step(t.z,t.y)*step(1.9,wallHit.z);
      window+=other*cabRect(float2(abs(wallHit.x)-.492,wallHit.y-2.256),float2(.456,.264),.047,aa);
      float ceiling=step(2.57,wallHit.y);
      half3 col=half3(.009,.012,.016)*(.51+.78*ceiling)+
                half3(.007,.010,.013)*smoothstep(1.87,2.52,wallHit.y);
      col+=window*skylight*(.13+.31*smoothstep(2,2.51,wallHit.y));
      float trimline=1-smoothstep(.006,aa+.012,abs(wallHit.y-2.396));
      col*=1-.47*trimline*(1-window);
      // One pair of head restraints and seat backs, then the controls.
      float iz=rcp((ray.z<0?-1:1)*max(.0001,abs(ray.z)));
      float seatT=(1.339-p.z)*iz;
      float2 q=p.xy+seatT*ray.xy;
      float2 xy=float2(abs(q.x)-.513,q.y-2.129);
      float rim=cabRect(xy,float2(.144,.113),.046,aa);
      float stem=cabRect(float2(abs(xy.x)-.064,xy.y+.152),float2(.011,.08),.004,aa);
      float back=cabRect(xy+float2(0,.389),float2(.266,.246),.052,aa);
      float sew=cabRect(xy,float2(.134,.098),.043,aa);
      half3 seat=half3(.005,.006,.008)+(.009+.012*saturate(xy.y*17))*sew+
                 .023*(rim-sew)+.021*stem;
      col=lerp(col,seat,max(rim,max(back,stem))*step(0,seatT)*step(seatT,len));
      float wheelT=(1.816-p.z)*iz;
      q=p.xy+wheelT*ray.xy-float2(-.49,1.929);
      float2 ellipse=q*float2(1,1.47);
      float rad=length(ellipse);
      float tyre=1-smoothstep(.014,.026+aa,abs(rad-.218));
      float hub=1-smoothstep(.072,.081+aa,rad);
      float ribs=(1-smoothstep(.008,.015+aa,abs(q.y+.041-abs(q.x)*.29)))*step(rad,.212);
      float steering=max(max(tyre,hub),ribs);
      col=lerp(col,half3(.003,.004,.006),steering*step(0,wheelT)*step(wheelT,len));
      return col;
   }
   half4 frag(V i):SV_Target {
      half3 n=normalize(i.n),v=GetWorldSpaceNormalizeViewDir(i.w);
      float nv=saturate(dot(n,v));
      float3 reflection=reflect(-v,n);
      float2 p=i.rest.xy+i.rest.z*float2(.742,-.447);
      if(abs(n.y)>.76 && abs(i.uv.z-6)<.5)p=i.rest.xz;
      float2 uv=i.uv.xy;
      float px=max(length(ddx(p)),length(ddy(p)));
      float microWeight=1-smoothstep(.003,.031,px);
      float g=value2(p*13.54);
      float fine=lerp(.5,value2(p*93.37),microWeight);
      float dust=1-smoothstep(.03,.57,i.rest.y+.111*(g-.5));
      float wet=_EncoreYardWeather.x;
      int kind=(int)round(i.uv.z);
      half3 pigment=i.paint.rgb*(.79+.27*g+.17*fine);
      half rough=.425,metal=.33;
      half ao=i.uv.w;
      if(kind==5) {
          float3 ray=TransformWorldToObjectDir(-v);
          float2 cut=min(uv,1-uv);
          float seal=smoothstep(.009,.041,min(cut.x,cut.y));
          float skyline=.091*floor(3*value2(float2(reflection.x*23,reflection.z*26)));
          float sky=smoothstep(skyline-.03,skyline+.024,reflection.y);
          float brow=smoothstep(.778,1,uv.y);
          float3 reflected=lerp(half3(.024,.032,.052),unity_FogColor.rgb*half3(.60,.78,.99),sky);
          float stripe=1-smoothstep(.018,.062,abs(reflection.y-.25));
          float sat=pow(1-nv,4);
          float3 ambient=lerp(half3(.36,.45,.56),unity_FogColor.rgb,.53);
          float3 inside=cabLight(i.rest,ray,px,ambient);
          float3 result=inside*(1-.77*sat);
          float transmission=smoothstep(-.10,.54,reflection.y);
          result+=reflected*(.092+.58*sat+.126*transmission)*(.86+.18*value2(p*4.7));
          result+=float3(.034,.044,.062)*transmission+.011*stripe;
          float water=value2(p*float2(112,57)+float2(0,_Time.y*2.77));
          float bead=smoothstep(.73,.88,water)*microWeight;
          result+=wet*(.021*fine+.079*bead);
          result*=lerp(.23,1,seal)*(1-.69*brow);
          return half4(MixFog(result,i.paint.a),1);
      }
      if(kind==4) {
          float2 threads=uv*float2(187,156);
          float2 footprint=fwidth(threads);
          float2 weave=cos(threads*6.283185)*(1-smoothstep(.24,.68,footprint));
          float crease=sin(uv.x*75.4+.73*g+.47*sin(uv.y*9));
          float fold=pow(saturate(1-uv.y),3);
          pigment*=.76+.222*fine+.055*(weave.x+weave.y)+.057*crease*(1-.56*fold);
          pigment*=1-.274*wet;
          rough=.85;metal=0;
      }
      if(kind==1){ rough=.718;metal=0; }
      if(kind==2){ rough=.371+.145*(fine-.5);metal=.72; }
      if(kind==6){
          rough=.839;metal=0;
          float grit=value2(p*float2(128,99)+g);
          pigment*=.487+.802*fine+.221*lerp(.5,grit,microWeight);
      }
      if(kind==7){
          float bars=frac(uv.y*6);
          pigment*=.55+.31*smoothstep(.53,.76,bars);
          rough=.57;metal=.46;
      }
      if(kind==3) {
          half3 lamp=i.paint.rgb*(.226+.39*nv*nv+1.74*pow(nv,18));
          lamp+=half3(.36,.33,.17)*pow(saturate(reflection.y),4);
          return half4(MixFog(lamp,i.paint.a),1);
      }
      pigment=lerp(pigment,half3(.072,.053,.034),saturate(dust*(.27+.31*g)));
      rough=lerp(rough,.27,wet*(kind==4?.1:.56));
      Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
      float3 key=sun.color*saturate(dot(n,sun.direction))*sun.shadowAttenuation;
      float3 ambient=lerp(half3(.224,.214,.207),half3(.583,.67,.77),.51+.47*n.y);
      float sheen=saturate(dot(n,SafeNormalize(v+sun.direction)));
      float highlight=pow(sheen,exp2(4+(1-rough)*5.7));
      float rim=Pow4(1-nv);
      float3 f0=lerp(.037,pigment,metal);
      float3 env=lerp(half3(.061,.057,.053),half3(.477,.592,.681),smoothstep(-.16,.17,reflection.y));
      float3 light=ambient+key*.328;
      float3 col=pigment*light*(1-.43*metal);
      col+=(env*(1-rough)+key*highlight*(2.07-1.9*rough))*lerp(f0,.89,rim);
      col*=ao*(.67+.33*smoothstep(.0,.156,i.rest.y));
      col+=RailBeam(i.w,n,pigment);
      return half4(MixFog(col,i.paint.a),1);
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/DepthOnly"
  UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
}

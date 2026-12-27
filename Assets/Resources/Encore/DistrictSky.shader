Shader "Encore/DistrictSky" {
 Properties {
    _SunDir("Direction to sun",Vector)=(0,1,0,0)
    _Haze("Horizon",Color)=(1,1,1,1)
    _High("Zenith",Color)=(1,1,1,1)
    _Cloud("Cloud albedo",Color)=(1,1,1,1)
    _SunColor("Sunlight",Color)=(1,1,1,1)
    _Rain("Cloud cover",Float)=0
    _Dusk("Dusk",Float)=0
    _Whiteout("Alpine mist",Float)=0
    _Location("Location",Float)=0
    [NoScaleOffset] _CloudVolume("Density",3D)="white"{}
    [NoScaleOffset] _EarlierClouds("Previous illumination",2D)="black"{}
    [NoScaleOffset] _LaterClouds("Next illumination",2D)="black"{}
    _HasClouds("Volumetric lighting",Float)=0
    _CloudBlend("Lighting blend",Float)=0
    _CloudDrift("Advection",Vector)=(0,0,0,0)
    _SkyTime("Weather clock",Vector)=(0,0,0,0)
 }
 SubShader {
  Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
  Cull Off ZWrite Off
  Pass {
   Name "ATMOSPHERE"
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   TEXTURE3D(_CloudVolume); SAMPLER(sampler_CloudVolume);
   TEXTURE2D(_EarlierClouds); SAMPLER(sampler_EarlierClouds);
   TEXTURE2D(_LaterClouds); SAMPLER(sampler_LaterClouds);
   float4 _SunDir, _SunColor, _Cloud, _High, _Haze, _CloudDrift, _SkyTime;
   float _Location, _Rain, _Dusk, _Whiteout, _CloudBlend, _HasClouds;
   struct V {float4 pos:SV_POSITION; float3 dir:TEXCOORD0;};
   V vert(float4 pos:POSITION)
   {
       V o; o.pos=TransformObjectToHClip(pos.xyz); o.dir=pos.xyz; return o;
   }
   float2 projected(float3 d,float2 drift)
   {
       d.xz+=drift*max(d.y,.04)*.984;
       return .5+.5*d.xz/(length(d)+d.y);
   }

   float4 lightField(float3 d)
   {
       float4 field=float4(0,0,0,1);
       if(_HasClouds>.5)
       {
           float2 a=projected(d,_CloudDrift.xy);
           float2 b=projected(d,_CloudDrift.zw);
           float4 l=SAMPLE_TEXTURE2D_LOD(_EarlierClouds,sampler_EarlierClouds,a,0);
           float4 r=SAMPLE_TEXTURE2D_LOD(_LaterClouds,sampler_LaterClouds,b,0);
           field=lerp(l,r,_CloudBlend);
       }
       else
       {
           // Also give hardware without compute support a moving, layered sky.
           float2 p=d.xz/(d.y+.062)+_SkyTime.xy;
           float3 uv=float3(p.x*.304,.53-_SkyTime.z*.00072,p.y*.304);
           float4 n=SAMPLE_TEXTURE3D_LOD(_CloudVolume,sampler_CloudVolume,uv,0);
           float f=dot(n,float4(.69,.19,.08,.04))+.34*_Rain;
           float alpha=smoothstep(.48,.76,f);
           field=float4(alpha*.55,alpha*(.21+.6*n.r),alpha*(1-alpha),1-alpha);
       }
       return field;
   }

   half4 frag(V i):SV_Target
   {
       float3 d=normalize(i.dir);
       if(d.y<=0) return half4(_Haze.rgb,1);
       float h=d.y;
       float mu=clamp(dot(d,_SunDir.xyz),-1,1);
       float chord=length(d-_SunDir.xyz);
       float sunHeight=saturate(_SunDir.y);
       float day=1-smoothstep(.38,.905,_Rain);
       float gold=(1-smoothstep(.18,.61,sunHeight))*day;
       float3 tint=_SunColor.rgb;
       float3 air=_Haze.rgb;
       float path=rcp(h+.072);
       float sunward=pow(saturate(mu),5);
       // Air mass near the horizon desaturates the sky and warms the solar side.
       float3 zenith=lerp(_High.rgb,float3(.037,.151,.324),.46*day);
       float3 sky=lerp(air,zenith,1-exp(-h*lerp(4.38,3.4,gold)));
       sky*=lerp(.96,1.075,mu*mu);
       sky+=float3(.67,.20,.048)*gold*exp(-h*4.75)*(.18+.82*sunward);
       sky+=tint*day*(.119*sunward+.09*pow(saturate(mu),19));
       // Wind-swept ice at a higher altitude. Both speed and heading differ
       // from the growing cumulus layer, especially apparent in a clear gap.
       float2 plane=d.xz*path+_SkyTime.xy*.29;
       float3 upper=float3(plane*.216,_SkyTime.z*.00041);
       float4 shear=SAMPLE_TEXTURE3D_LOD(_CloudVolume,sampler_CloudVolume,upper,0);
       float3 uv=float3(plane.x*.245+plane.y*.085,plane.y*.69-plane.x*.209,_SkyTime.z*.00072);
       uv+=.23*(shear.grb-.47);
       float4 high=SAMPLE_TEXTURE3D_LOD(_CloudVolume,sampler_CloudVolume,uv,0);
       float curl=SAMPLE_TEXTURE3D_LOD(_CloudVolume,sampler_CloudVolume,uv*float3(1.9,3.7,1)+.18*high.r,0).r;
       float cirrus=smoothstep(.47,.87,high.r*.53+.27*curl+.20*high.g)*smoothstep(.032,.31,h)*smoothstep(.2,.75,shear.r);
       sky=lerp(sky,_Cloud.rgb*(.81+.26*sunward),cirrus*(.205+.23*_Rain));

       // Smooth limb darkening on a small disc. The aureole has a narrow,
       // forward-scattering core and a diffuse falloff in humid air.
       float radius=.0068+.0013*gold;
       float aa=max(.00012,.62*fwidth(chord));
       float disc=1-smoothstep(radius-aa,radius+aa,chord);
       float limb=.59+.41*sqrt(saturate(1-chord*chord/(radius*radius)));
       float core=.39/(1+chord*chord*1340)+1.85/(1+chord*chord*22400);
       float mie=.29/(1+chord*chord*38);
       float3 solar=(tint*(core+mie)+lerp(tint,1,.36)*disc*limb*15.7)*day*(1-.77*cirrus);
       // Sub-voxel erosion uses the same wind coordinates as the marched deck.
       float reach=2.08/(h+sqrt(h*h+.009));
       float3 p=float3(d.xz*reach+_SkyTime.xy,_SkyTime.z*.0024);
       float4 tufts=SAMPLE_TEXTURE3D_LOD(_CloudVolume,sampler_CloudVolume,p*float3(1.625,1.625,1),0);
       float4 fine=SAMPLE_TEXTURE3D_LOD(_CloudVolume,sampler_CloudVolume,p*float3(5.7,5.7,1.43)+tufts.rgb*.176,0);
       float2 warp=.016*(tufts.rg-.49)+.0065*(fine.rg-.49);
       float4 c=lightField(normalize(d+float3(warp.x,warp.y,.46*warp.x)*smoothstep(.105,.58,h)));
       float alpha=1-c.a;
       float fineDetail=(fine.r-.5)*.64+(tufts.b-.47)*.44;
       float erosion=saturate(alpha+fineDetail*.72*alpha*c.a);
       c.rgb*=erosion/max(.001,alpha);
       alpha=erosion;
       c.a=1-alpha;
       float3 shade=lerp(float3(.095,.147,.225),float3(.221,.241,.301),_Rain);
       float3 cool=lerp(_Cloud.rgb,air,gold*.78);
       float3 base=cool*shade*alpha + lerp(cool,air,.23)*c.r*(.45+.39*_Rain);
       float3 lit=lerp(_Cloud.rgb,_Cloud.rgb*tint,.23);
       float3 clouds=base+lit*c.g*(1.04-.12*_Rain);
       float underside=dot(tufts.rgb,float3(.44,.31,.25))-.49;
       clouds*=1+(.17+.24*_Rain)*underside+.123*fineDetail;
       clouds+=_Cloud.rgb*alpha*_Rain*.19*smoothstep(.31,.81,shear.r);
       float forward=.24*sunward+.61/(1+chord*chord*16)+3.04/(1+chord*chord*186);
       clouds+=tint*c.b*forward*day*(.47+.53*c.a);
       // Haze accumulates between the observer and the cloud deck. Keep the
       // direct solar component separate so a thick cloud really eclipses it.
       float aerial=exp(-(.085+.018*_Rain+.088*_Whiteout)*max(path-1,0));
       clouds=lerp(air*alpha,clouds,aerial);
       float3 result=sky*c.a+clouds+solar*c.a*smoothstep(.015,.24,c.a);
       // Integrate sunlight reaching the thin air between the eye and deck.
       // Looking through a broken edge gives soft shafts pointing at the sun,
       // without a screen-aligned flare through roofs or a second solar disc.
       if(mu>.73 && day>.01 && _HasClouds>.5)
       {
           float2 from=projected(d,_CloudDrift.zw);
           float2 to=projected(_SunDir.xyz,_CloudDrift.zw);
           float2 start=projected(d,_CloudDrift.xy);
           float2 end=projected(_SunDir.xyz,_CloudDrift.xy);
           float visibility=0;
           [unroll] for (int j=0;j<8;j++)
           {
               float w=(j+.5)*.125;
               float2 uvLight=lerp(from,to,1-w*w);
               float before=SAMPLE_TEXTURE2D_LOD(_EarlierClouds,sampler_EarlierClouds,lerp(start,end,1-w*w),0).a;
               float after=SAMPLE_TEXTURE2D_LOD(_LaterClouds,sampler_LaterClouds,uvLight,0).a;
               visibility+=lerp(before,after,_CloudBlend);
           }
           float pathLight=visibility*.125*day*smoothstep(.73,.985,mu);
           result+=tint*pathLight*(.028+.068*gold+.037*alpha);
       }
       if(_Location==7)
           result+=float3(.116,.044,.012)*_Dusk*exp(-abs(h-.046)*28)*saturate(d.z+.48);
       float horizon=smoothstep(.0,.096,h)*(1-_Whiteout*(1-smoothstep(.125,.56,h)));
       result=lerp(air,result,horizon);
       return half4(max(result,0),1);
   }
   ENDHLSL
  }
 }
}

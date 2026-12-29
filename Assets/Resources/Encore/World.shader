Shader "Encore/World" {
Properties {
 [NoScaleOffset] _Fir("Rime",2D)="white"{}
 [NoScaleOffset] _Transport("Baked transport",2D)="white"{}
 [NoScaleOffset] _Labels("Printed stock",2D)="white"{}
 [NoScaleOffset] _SurfaceColour("Surface colour and height",2DArray)=""{}
 [NoScaleOffset] _SurfaceRelief("Surface detail and occlusion",2DArray)=""{}
 [NoScaleOffset] _LampField("Reflectors",2D)="black"{}
 [NoScaleOffset] _Radiance("Sky radiance",2D)="black"{}
 [HideInInspector] _SrcBlend("Src", Float)=1
 [HideInInspector] _DstBlend("Dst", Float)=0
 [HideInInspector] _Cull("Cull",Float)=2
 [HideInInspector] _ZWrite("ZWrite",Float)=1
 [HideInInspector] _Map("District",Float)=7
 [HideInInspector] _Finish("Finish",Float)=0
}
SubShader {
 Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
 HLSLINCLUDE
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 CBUFFER_START(UnityPerMaterial)
    float _Map,_Finish,_Cull,_ZWrite,_SrcBlend,_DstBlend;
 CBUFFER_END
 float4 _EncoreIncident[16];
 int _EncoreIncidentCount;
 float4 _EncoreConditions; // surface moisture or alpine frost, evening, quality, authored hour
 float _EncoreRainfall;
 float4 _EncoreSky;
 float4 _EncoreMirrorPlane;
 float4x4 _EncoreMirrorVP;
 TEXTURE2D(_EncoreMirror); SAMPLER(sampler_EncoreMirror);
 TEXTURE2D(_Labels); SAMPLER(sampler_Labels);
 TEXTURE2D(_Fir); SAMPLER(sampler_Fir);
 TEXTURE2D(_Transport); SAMPLER(sampler_Transport);
 TEXTURE2D_ARRAY(_SurfaceColour); SAMPLER(sampler_SurfaceColour);
 TEXTURE2D_ARRAY(_SurfaceRelief);
 TEXTURE2D(_LampField);
 TEXTURE2D(_Radiance); SAMPLER(sampler_Radiance);
 #include "Exposure.hlsl"
 struct A {float3 p:POSITION; float3 n:NORMAL; half4 c:COLOR; float2 uv:TEXCOORD0; float4 edge:TEXCOORD1;};
 struct V {
    float4 p:SV_POSITION; float3 w:TEXCOORD0;
    // All three corners carry the same face colour and material byte.
    half3 n:TEXCOORD1; nointerpolation half4 c:COLOR;
    float2 uv:TEXCOORD2; float fog:TEXCOORD3;
    float4 edge:TEXCOORD4;
 };
 V vert(A i) {
    V o;
    o.w=TransformObjectToWorld(i.p);
    o.p=TransformWorldToHClip(o.w);
    o.n=TransformObjectToWorldNormal(i.n);
    o.c=half4(SRGBToLinear(i.c.rgb),i.c.a);o.uv=i.uv;o.edge=i.edge;
    o.fog=ComputeFogFactor(o.p.z);
    return o;
 }
 float seams(float2 uv,float w) {
    float2 dv=max(fwidth(uv),.00001);
    float2 gap=abs(frac(uv+.5)-.5);
    float2 a=(1-smoothstep(w,w+.77*dv,gap))*saturate(2*w/dv);
    return max(a.x,a.y);
 }
 half4 firShade(float2 uv){
    half4 branch=SAMPLE_TEXTURE2D(_Fir,sampler_Fir,uv);
    float2 footprint=fwidth(uv);
    float fade=smoothstep(.018,.296,max(footprint.x,footprint.y));
    clip(branch.a-lerp(.389,.213,fade));
    return branch;
 }
 void wireMesh(float3 p,float3 n) {
    float2 uv=float2(abs(n.x)>abs(n.z)?p.z:p.x,p.y)*13;
    float2 f=abs(frac(uv+.5)-.5);
    clip(.052-min(f.x,f.y));
 }
 void fence(float3 p,float3 n,float2 tc) {
    if(_Finish>3.9){firShade(tc);return;}
    if(_Finish>=2.9)wireMesh(p,n);
 }
 ENDHLSL
 Pass {
    Name "Facade"
    Tags { "LightMode"="UniversalForwardOnly" }
    ZWrite [_ZWrite] Blend [_SrcBlend] [_DstBlend] Cull [_Cull]
    HLSLPROGRAM
    #pragma target 4.5
    #pragma vertex vert
    #pragma fragment shade
    #pragma shader_feature_local_fragment _ _SOLID_RIDGE _SOLID_FERRY _SOLID_BRIDGE
    #pragma shader_feature_local_fragment _ _SKIN_ALLOY _SKIN_CEMENT _SKIN_ROAD _SKIN_TRIM _SKIN_GRANITE _SKIN_SNOW _SKIN_ALPINE
    #pragma multi_compile_fog
    #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
    #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
    #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
    #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"
    #include "SurfaceNoise.hlsl"
    #include "FieldBeam.hlsl"
    #include "FieldBRDF.hlsl"
    #include "Local.hlsl"
    float4 _EncoreIncidentCells[145];

    // Independent, moving wave slopes. The screen coverage of each octave
    // naturally fades with distance without breaking the water at tile edges.
    float2 tide(float2 uv,float t,float far) {
        float2 f=0;
        f+=float2(.66,.192)*sin(dot(uv,float2(2.474,.94))+t*1.37+value2(uv*.74)*3);
        f+=float2(.18,.57)*sin(dot(uv,float2(-1.91,4.32))-t*1.74);
        f+=float2(-.58,.42)*sin(dot(uv,float2(-7.19,5.184))+t*2.28+value2(uv*2.8)*3.5)*far;
        f+=float2(.38,-.29)*sin(dot(uv,float2(17.53,-9.51))+t*3.179+value2(uv*4.12)*4)*far;
        return f;
    }
    half3 incidentLights(float3 p,float3 v,float3 n,float3 base,float film,float dist) {
        half3 result=0;
        float3 reflection=reflect(-v,n);
        if(_EncoreIncidentCount<=0||dist>=93)return 0;
        int cell=LightCell(p.xz);
        uint mask=(uint)_EncoreIncidentCells[cell>>2][cell&3];
        [loop]while(mask!=0u)
        {
            int j=(int)firstbitlow(mask);
            mask&=mask-1u;
            float4 src=_EncoreIncident[j];
            float3 vec=src.xyz-p;
            float sqr=dot(vec,vec),type=src.w;
            bool fire=type<1.5,signal=type>2.5;
            float reach=fire?142:signal?74:22;
            if(sqr>=reach)continue;
            float intensity=signal?.437+.627*sin(10*_Time.y+src.x)*sin(10*_Time.y+src.x):
                fire?.84+.13*sin(_Time.y*13)+.085*sin(_Time.y*21):1;
            // Roof-mounted strobes are baffled below their support plate.
            if(signal&&vec.y>0){
                float pitch=length(vec.xz)/max(.06,vec.y);
                intensity*=.041+.69*smoothstep(.93,2.61,pitch);
            }
            float3 l=vec*rsqrt(.025+sqr);
            float fade=1-sqr/reach;
            float energy=fade*fade*(fire?48:signal?7.65:4.2)*intensity/(.46+sqr);
            half3 col=signal?half3(.046,.222,.896):fire?half3(1.21,.27,.019):half3(1.58,.019,.003);
            float spec=pow(saturate(dot(l,reflection)),28);
            result+=col*energy*(!fire&&!signal?(.176+.824*saturate(n.y+.021)):1)*((.165+.835*saturate(dot(n,l)))*(base+.084)+film*(.11+.42*spec));
        }
        return result;
    }
    float4 mirrorLight(float3 world,float3 n,float sharp){
        if(_EncoreMirrorPlane.y<.5 || abs(world.y-_EncoreMirrorPlane.x)>.32)return 0;
        float4 cp=mul(_EncoreMirrorVP,float4(world.x,_EncoreMirrorPlane.x,world.z,1));
        float2 uv=cp.xy/cp.w*.5+.5;
        float edge=max(abs(uv.x-.5),abs(uv.y-.5));
        // Retire the sea reflection before the camera switches to wet paving.
        float moisture=_EncoreConditions.x;
        half mask=saturate((.497-edge)*25)*(1-smoothstep(.002,.055,moisture)+smoothstep(.055,.14,moisture));
        if(mask<=0)return 0;
        uv+=float2(n.x,n.z)*float2(.045,.106)*saturate(9/cp.w+.22);
        half3 col=SAMPLE_TEXTURE2D_LOD(_EncoreMirror,sampler_EncoreMirror,saturate(uv),sharp).rgb;
        return float4(min(col,8.5),mask);
    }
    float2 drops(float2 uv){
        float2 cell=floor(uv);
        float clock=_Time.y*(1+hash2(cell)*.5)+hash2(cell+.43);
        float2 off=float2(hash2(cell+floor(clock)),hash2(cell+floor(clock)+15))-.5;
        float2 delta=frac(uv)-.5-.35*off;
        float age=frac(clock),r=length(delta),t=r-age*.315;
        float ring=1-smoothstep(.002,.055,abs(t));
        return delta/max(.01,r)*ring*sin(88*t)*smoothstep(0,.14,age)*(1-age)*(1-age);
    }
    // Specialize opaque architecture while retaining the shared material layout.
    #if defined(_SOLID_RIDGE)
        #define _Map 9.0
        #define _Finish 0.0
    #elif defined(_SOLID_FERRY)
        #define _Map 7.0
        #define _Finish 0.0
    #elif defined(_SOLID_BRIDGE)
        #define _Map 3.0
        #define _Finish 0.0
    #endif
    // All rigid sections write depth and never discard pixels. Test them
    // before lighting the metal fittings hidden behind structural surfaces.
    #if defined(SHADER_API_D3D11) && (defined(_SOLID_RIDGE) || defined(_SOLID_FERRY) || defined(_SOLID_BRIDGE))
        [earlydepthstencil]
    #endif
    half4 shade(V i, FRONT_FACE_TYPE front:FRONT_FACE_SEMANTIC):SV_Target {
        float3 p=i.w;
        half3 normal=normalize(i.n)*IS_FRONT_VFACE(front,1,-1);
        half3 view=GetWorldSpaceNormalizeViewDir(p);
        float dist=distance(p,_WorldSpaceCameraPos);
        // Let the compiler eliminate the other material paths on homogeneous
        // cells. Mixed cells and the unmodified editor map keep the byte lookup.
        #if defined(_SKIN_ALLOY)
            int k=0;
        #elif defined(_SKIN_CEMENT)
            int k=1;
        #elif defined(_SKIN_ROAD)
            int k=2;
        #elif defined(_SKIN_TRIM)
            int k=8;
        #elif defined(_SKIN_GRANITE)
            int k=24;
        #elif defined(_SKIN_SNOW)
            int k=25;
        #elif defined(_SKIN_ALPINE)
            int k=26;
        #else
            int k=(int)round(i.c.a*255);
        #endif
        float rain=_EncoreConditions.x,dusk=_EncoreConditions.y;
        bool inMirror=_EncoreMirrorPlane.z>.5;
        float quality=inMirror?0:_EncoreConditions.z;
        float night=(_Map==3?1:0)*max(dusk,rain);
        float natural=_Map==7?.63*saturate(dusk+rain):night;
        half3 sky=lerp(half3(.378,.474,.59),half3(.19,.282,.419),rain);
        sky=lerp(sky,half3(.079,.137,.219),natural);
        float3 base=i.c.rgb;
        if(k==38){
            float2 q=p.xz;
            float2 drift=float2(.051,.013)*_Time.y;
            float froth=1-i.edge.y;
            float upwell=value2(q*.971+drift*2.71);
            float2 curl=tide(q,_Time.y,.38);
            float rip=value2(q*2.694+curl*.81-drift*3);
            float sparkle=value2(q*9+curl*.317+drift);
            float suds=smoothstep(.395,.719,.271*upwell+.464*rip+.283*sparkle+.198*froth-.062);
            float rim=smoothstep(.726,.972,froth+.098*curl.x);
            float fringe=saturate((.382+.666*suds)*rim+suds*smoothstep(.032,.76,froth)*upwell);
            float3 foam=lerp(float3(.041,.198,.223),float3(.679,.823,.87),suds*.738+.242*rim);
            return half4(MixFog(foam*(.47+.467*sparkle),i.fog),fringe*.903);
        }
        if(k==6||k==18||k==14){
            float intensity=k==6?6.77:k==18?2.08:1.43;
            intensity*=lerp(.8,1.18,dusk+rain);
            return half4(MixFog(base*intensity,i.fog),1);
        }
        if(_Finish>3.9){
            half4 f=firShade(i.uv);
            half3 leaves=base*(.37+1.26*f.r);
            half flake=smoothstep(.34,.827,f.g);
            half3 dust=lerp(leaves,half3(.793,.877,.964)*(.37+.67*f.g),flake);
            Light winter=GetMainLight(TransformWorldToShadowCoord(p));
            half illum=saturate(dot(winter.direction,normal))*.526+.14;
            half3 lit=dust*(sky*.941+half3(.129,.179,.214)+winter.color*illum*winter.shadowAttenuation*.445);
            return half4(MixFog(lit,i.fog),1);
        }
        if(_Finish>=2.9)wireMesh(p,normal);
        float sunup=saturate(normal.y);
        bool portable=_Finish<-.5;
        // This choice is uniform for a whole draw. Most meshes are already
        // authored in world space and need neither of the basis transforms.
        float3 absN=abs(normal),surfacePos=p;
        [branch] if(portable){
            absN=abs(TransformWorldToObjectDir(normal));
            surfacePos=TransformWorldToObject(p);
        }
        float3 T=absN.x>absN.z?float3(0,0,1):float3(1,0,0);
        float3 B=float3(0,1,0);
        if(absN.y>=max(absN.x,absN.z)){T=float3(1,0,0);B=float3(0,0,1);}
        float2 uv=float2(dot(T,surfacePos),dot(B,surfacePos));
        // Take derivatives before projection. A curved fender, elbow or round
        // rock must not hit the coarsest mip at the boundary of two axes.
        float3 dpdx=ddx(surfacePos),dpdy=ddy(surfacePos);
        float2 projX=float2(dot(dpdx,T),dot(dpdx,B)),projY=float2(dot(dpdy,T),dot(dpdy,B));
        [branch] if(portable){
            T=TransformObjectToWorldDir(T);B=TransformObjectToWorldDir(B);
        }
        if(k==19){
            // Window groups follow the actual facade and room bays. Change
            // occupancy, sill height, mullions and interior depth by address.
            float address=hash2(float2(floor(dot(p,normal)*3.1),round(base.r*463)));
            float2 st=uv*float2(.782+floor(address*4)*.061,.31348)+float2(address,0);
            float2 pane=frac(st);
            float2 cell=floor(st);
            float id=hash2(cell+address),suite=hash2(floor(cell*float2(.29,1))+address*25);
            float2 f=abs(pane-.5);
            float depth=saturate(dot(view,normal));
            float sill=_Map==3?.214+address*.193:.27+address*.157;
            float2 footprint=fwidth(st);
            float2 edgeAA=max(float2(.024,.0185),.51*footprint);
            float window=(1-smoothstep(.429-edgeAA.x,.429+edgeAA.x,f.x))*
                         (1-smoothstep(sill-edgeAA.y,sill+edgeAA.y,f.y))*(1-sunup);
            float lit=smoothstep(.336,.489,.63*suite+.37*id);
            float3 glow=lerp(half3(.27,.52,.81),half3(1,.666,.328),step(.41,hash2(cell+suite*.01+17)));
            if(_Map==3){
                float floorId=hash2(float2(address,cell.y));
                float wing=hash2(floor(cell*float2(.159,.436))+address);
                // Leave some mechanical storeys and whole suites dark.
                lit*=smoothstep(.101,.283,floorId)*smoothstep(.063,.387,wing);
                lit*=.893+.892*address;
                float west=step(.51,address);
                glow=lerp(glow,lerp(float3(.27,.71,.79),float3(1,.561,.227),west),.34);
                glow*=lerp(1,.776,smoothstep(41,133,dist));
            }
            float2 interior=pane-float2(dot(view,T),view.y)*.67;
            float shade=lerp(.21,.93,saturate(interior.y+.33));
            float blind=step(.667,id)*step(id-.575,pane.y);
            float curtain=step(frac(id*1.93),.41)*step(.73,pane.x);
            float2 frame=1-smoothstep(float2(.017,.009)-edgeAA,float2(.017,.009)+edgeAA,abs(pane-float2(.73,.646)));
            frame*=saturate(float2(.034,.018)/max(footprint,.0001));
            float bars=frame.y+frame.x*step(.34,address);
            float fittings=.4*step(.12+.241*id,interior.y)+.6*smoothstep(.035,.059,abs(frac(interior.x+.5*id)-.41));
            float slats=(.47+.29*step(.31,frac(st.y*21)))*(1-saturate(footprint.y*14));
            float visibility=(1-.76*saturate(bars))*(1-curtain*.84)*(1-blind*slats)*shade*fittings;
            float reflectance=.21+.45*value2(st*float2(.21,.11))+.37*pow(1-depth,2);
            float3 c=base*(.79+id*.56+sunup*.5);
            if(_Map==3){
                c*=.671+.734*hash2(float2(address,.913));
                c+=float3(.017,.029,.033)*smoothstep(.31,.637,reflectance);
            }
            c+=window*(glow*(.097+1.014*natural)*lit*(.39+.61*id)*visibility+sky*(.13+.37*(1-natural))*reflectance);
            c+=base*.53*step(.459,f.x)+base*.94*step(.459,f.y);
            float haze=1-exp(-max(0,dist-18)*(_Map==3?.0104:.0061));
            return half4(MixFog(lerp(c,sky*.34,haze*.89),i.fog),1);
        }
        bool smoothChart=i.uv.x<-.5;
        half4 irr=i.edge;
        [branch] if(!smoothChart)irr=SAMPLE_TEXTURE2D_LOD(_Transport,sampler_Transport,i.uv,0);
        half ao=irr.x, open=irr.y;
        // Materials are sampled in metres. Accents on a door or its frame
        // retain the same texel density as the surrounding structure.
        bool road=(k==2||k==7);
        bool pavement=(k==16||k==21);
        bool coated=(k==0||k==31||k==17);
        bool alpine=(k==26||k==12);
        bool lumber=(k==4||k==34||k==35);
        bool seat=(k==13||k==33||k==232);
        bool automobile=(k==28||k==29);
        bool concrete=(k==1||k==37||k==39);
        float exterior=saturate(open*2);
        float2 uvWidth=abs(projX)+abs(projY);
        float span=max(uvWidth.x,uvWidth.y);
        float macro=value2(uv*.328+12.4)*.53+value2(uv*1.26)*.31;
        // Keep the original 16 cm mottle nearby. Lose the highest octave
        // gradually when a pixel spans more than a single lattice cell.
        float micro=.5;
        [branch] if(span<.25)micro=lerp(value2(uv*6),.5,smoothstep(.085,.25,span));
        macro+=micro*.16;
        // Albedo/relief array slice and repeats per metre, indexed by the
        // material byte. Keep the three extended ranges out of the table.
        static const float2 surfaceTile[40]={
            float2(3,.459),float2(1,.378),float2(0,.267),float2(10,.382), // 0
            float2(12,.567),float2(3,.619),float2(3,.619),float2(0,.267),
            float2(11,1.626),float2(11,1.626),float2(3,.619),float2(8,.46), // 8
            float2(5,.473),float2(18,2.661),float2(3,.619),float2(3,.619),
            float2(10,.382),float2(3,.459),float2(3,.619),float2(3,.619), // 16
            float2(3,.619),float2(15,.45),float2(3,.619),float2(5,.473),
            float2(6,.569),float2(7,.44),float2(5,.059),float2(3,.619), // 24
            float2(3,.619),float2(3,.619),float2(9,1.48),float2(2,.353),
            float2(13,.489),float2(11,1.626),float2(4,.517),float2(20,.572), // 32
            float2(16,.687),float2(1,.378),float2(3,.619),float2(17,.678)
        };
        int tileId=k>=233?25:k>=40?5:k; // groomed snow or printed label
        float2 tileInfo=surfaceTile[tileId];
        if(k==232)tileInfo=float2(19,1.773);
        float slice=tileInfo.x,frequency=tileInfo.y;
        float2 tileRate=(k==35?float2(1.439,.896):k==232?float2(1,.807):float2(1,1))*frequency;
        float2 q=uv*tileRate;
        float2 gx=projX*tileRate,gy=projY*tileRate;
        // Offset the relief in metres. A short two-sample march keeps the
        // relief attached to the ground as the eye moves along the surface.
        bool relief=concrete||k==32||k==35||k==30||k==24||k==25||k==16||road;
        [branch] if(relief&&quality>.5&&dist<12.5)
        {
            float depth=k==32?.025:k==39?.017:k==24?.018:k==30?.0053:road?.007:.009;
            float fade=1-smoothstep(5.3,12.5,dist);
            float2 ray=float2(dot(view,T),dot(view,B))*tileRate*depth*fade/(.416+saturate(dot(view,normal)));
            half h0=SAMPLE_TEXTURE2D_ARRAY_GRAD(_SurfaceColour,sampler_SurfaceColour,q,(int)slice,gx,gy).a-.5;
            half h1=SAMPLE_TEXTURE2D_ARRAY_GRAD(_SurfaceColour,sampler_SurfaceColour,q+ray*h0,(int)slice,gx,gy).a-.5;
            q+=ray*(.41*h0+.59*h1);
        }
        // Rock gets its height, colour and cavity from the three projections
        // below. Don't fetch a fourth set from the dominant axis.
        bool stone=alpine||k==23;
        SampledSurface a=(SampledSurface)0;
        [branch] if(!stone)a=swatchGrad((int)slice,q,gx,gy);
        // Cross-fade at curved seams where the dominant projection changes.
        // Keep this limited to the small objects seen at arm's length.
        [branch] if(smoothChart&&quality>.5&&dist<18&&(seat||k==8||k==28||k==31||k==0))
        {
            float3 w=absN*absN;
            w=w*w*w;
            float top=max(w.x,max(w.y,w.z));
            float mid=min(max(w.x,w.y),max(min(w.x,w.y),w.z));
            [branch] if(mid>top*.024){
                bool zDom=w.z>w.x&&w.z>w.y;
                bool yDom=w.y>=max(w.x,w.z);
                float3 axis0=(zDom?(w.y>w.x):(yDom?w.z>w.x:true))?float3(1,0,0):float3(0,0,1);
                float3 axis1=!yDom&&(zDom?w.y>w.x:w.y>w.z)?float3(0,0,1):float3(0,1,0);
                float2 altUV=float2(dot(axis0,surfacePos),dot(axis1,surfacePos))*tileRate;
                SampledSurface alt=swatchGrad((int)slice,altUV,
                    float2(dot(axis0,dpdx),dot(axis1,dpdx))*tileRate,
                    float2(dot(axis0,dpdy),dot(axis1,dpdy))*tileRate);
                float f=mid/(top+mid)*(1-smoothstep(14,18,dist));
                a.reflectance=lerp(a.reflectance,alt.reflectance,f);
                a.rough=lerp(a.rough,alt.rough,f);
                a.cavity=lerp(a.cavity,alt.cavity,f);
                a.slope=lerp(a.slope,alt.slope,f)*lerp(1,.57,f*2);
            }
        }
        float grain=grey(a.reflectance);
        float3 patina=pigment(a,.48);
        float rawRough=a.rough;
        float variance=a.height-.5;
        float pits=1-a.cavity;
        float runoff=0;
        [branch] if(concrete||coated||k==21||k==5)
            runoff=value2(uv*float2(4.53,.213)+a.slope*.189);
        float3 colour=base;
        float2 detail=a.slope;
        float rough=.48, metal=.01;
        float isGround=smoothstep(.715,.97,sunup);
        float sludge=0,silica=0;
        // Bevel falloff uses the exported edge distance, independent of
        // map scale. Rectangles split by hidden tessellation have no wear.
        float4 sides=smoothChart?0:i.edge;
        float3 bevel=0;
        float shoulder=0,chip=0;
        // Round only the hard-surface material families which consume the bevel.
        [branch] if(!smoothChart&&k<40&&k!=11&&k!=7&&k!=9&&k!=26&&k!=25&&k!=24&&k!=12){
            float minimum=min(min(sides.x,sides.y),min(sides.z,sides.w));
            float2 size=sides.xy+sides.zw;
            float trim=(size.x>.016&&size.y>.016&&max(size.x,size.y)<54)?1:0;
            float radius=clamp(min(size.x,size.y)*.096,.0012,(concrete?.021:.0089));
            float aa=min(.1,max(.00025,fwidth(minimum)));
            shoulder=(1-smoothstep(.001,radius+aa*.76,minimum))*trim;
            chip=(1-smoothstep(.31*radius,2.7*radius+aa,minimum))*trim;
            bevel=bevelSlope(p,normal,-.39*radius*shoulder*shoulder);
            bevel*=saturate(1-aa*19);
        }
        if(concrete||pavement||k==3||k==32){
            SampledSurface b=swatchGrad(17,uv*1.21+float2(.172,.486),projX*1.21,projY*1.21);
            if(concrete){
                float soot=1-smoothstep(.1,1.17,p.y+runoff*.36-.15);
                float damp=saturate((.41-runoff)*2.75)*(.57+.43*macro);
                float3 pigmentMix=lerp(patina,pigment(b,.22),.134+.446*chip);
                float scale=clamp(.56+.756*macro+.23*(grey(b.reflectance)-1),.39,1.47);
                colour*=pigmentMix*scale;
                colour*=1-.317*damp-.203*soot;
                colour=lerp(colour,colour*float3(1.03,.778,.562),damp*.47);
                detail+=b.slope*.39;
                if(k==39){colour*=.793;detail*=1.11;}
                if(k==37){
                    float stain=smoothstep(.127,.766,runoff-.49*macro+.217);
                    colour*=1-.399*stain;
                    colour=lerp(colour,float3(.017,.033,.019),.48*stain*soot);
                }
                rough=.52+rawRough*.31;
            }else if(k==32){
                colour*=pigment(a,.893)*(.81+.3*macro);
                colour*=1-saturate(pits*1.7)*.641;
                detail+=b.slope*.27;
                rough=.69;
            }else{
                float2 cut=k==3?uv*4.13:k==16?uv*1.217:uv*float2(.274,.143);
                float grout=seams(cut,k==3?.018:k==16?.0046:.00087);
                float blocks=hash2(floor(cut));
                float mottled=clamp((grain-1)*.36+(grey(b.reflectance)-1)*.29+.88+.21*macro,.48,1.48);
                if(k==21)mottled=clamp(grain*.79+.38*macro-.13*runoff,.42,1.55);
                colour*=mottled*(.891+.158*blocks)*(1-.49*grout);
                detail=detail*(k==21?.76:.37)+b.slope*.202;
                rough=(k==3?.265:k==16?.333:.46)+.21*rawRough;
                if(_Map==7&&k==21){
                    SampledSurface steelScratch=swatch(3,uv*1.21+float2(.391,.735));
                    float traffic=abs(abs(p.x-3)-3.94);
                    float lane=(1-smoothstep(.091,.36,abs(traffic-1.08)+.124*macro))*(p.z> -34&&p.z<52?1:0);
                    float rust=smoothstep(.571,.82,.25*macro+.617*runoff+.236*grout);
                    float scour=saturate(.487+2*variance+.226*(grain-1));
                    colour*=clamp(.54+.299*grain+.233*grey(steelScratch.reflectance)-lane*.27,.43,1.542);
                    colour=lerp(colour,float3(.136,.094,.069),.374*rust);
                    metal=.116+.087*scour;
                    rough=.464+.168*rawRough+.113*rust-.067*lane;
                    detail=detail*1.196+steelScratch.slope*.537;
                    sludge=variance*.74+.399*(macro-.5)+rust*.17;
                }
            }
        }
        else if(road){
            SampledSurface b=swatchGrad(14,uv*.67+float2(.281,.714),projX*.67,projY*.67);
            float dust=grey(b.reflectance);
            float cavity=saturate((.992-grain)*1.49);
            float fissures=saturate(cavity+.739*pits);
            float grit=clamp(.738*grain+.498*dust-.16+.47*(macro-.5),.32,1.99);
            if(k==2)colour*=grit*(1-.27*fissures);
            else {
                float fade=smoothstep(.31,.687,.56*dust+.12*grain+.47*macro-.64*fissures-.06);
                colour=lerp(float3(.044,.051,.052)*grit,colour*(.664+.218*grit),fade);
            }
            detail=detail*.927+b.slope*.601;
            rough=.51+.20*rawRough+.085*(dust-1);
            sludge=variance*.24+.174*(dust-1);
        }
        else if(lumber||k==36){
            float grainLift=.858+.258*macro;
            colour*=patina*grainLift;
            if(k==35)colour*=.86+.147*grain;
            if(k==34)colour*=1-.44*seams(uv*float2(.199,5.74),.0064);
            detail*=k==36?1.12:.78;
            rough=(k==36?.477:.306)+rawRough*.31;
        }
        else if(stone){
            // Fifth-power blend weights often make two of the three fetches
            // irrelevant. Reuse explicit gradients from before the branch.
            float3 axis=abs(normal.xyz);
            float3 w=axis*axis;
            w=w*w*axis;
            w=max(0,w-.0007);
            w/=max(.001,w.x+w.y+w.z);
            float face=0,pocket=0;
            float3 slopes=0;
            [branch] if(w.x>0) {
                SampledSurface X=swatchGrad(5,p.zy*frequency+float2(.116,.752),dpdx.zy*frequency,dpdy.zy*frequency);
                face+=w.x*grey(X.reflectance);
                slopes.zy+=X.slope*w.x;
                pocket+=w.x*X.cavity;
            }
            [branch] if(w.y>0) {
                SampledSurface Y=swatchGrad(5,p.xz*frequency+float2(.437,.161),dpdx.xz*frequency,dpdy.xz*frequency);
                face+=w.y*grey(Y.reflectance);
                slopes.xz+=Y.slope*w.y;
                pocket+=w.y*Y.cavity;
            }
            [branch] if(w.z>0) {
                SampledSurface Z=swatchGrad(5,p.xy*frequency+float2(.335,.383),dpdx.xy*frequency,dpdy.xy*frequency);
                face+=w.z*grey(Z.reflectance);
                slopes.xy+=Z.slope*w.z;
                pocket+=w.z*Z.cavity;
            }
            float mineralScale=k==26?.327:.86;
            SampledSurface mineral=swatchGrad(17,uv*mineralScale,projX*mineralScale,projY*mineralScale);
            detail=float2(dot(slopes,T),dot(slopes,B))*.939+.23*mineral.slope;
            pits=1-pocket;
            float common=clamp(.81*face+.297*macro+.233*(grey(mineral.reflectance)-1),.251,1.76);
            float stratum=value2(uv*float2(.42,2.076)+face*1.17);
            colour*=common*(.57+.443*pocket)*(.768+.442*stratum);
            if(_Map==9&&k!=23){
                float slope=sunup+.29*(stratum-.5)+.423*detail.y+.181*(face-1);
                // Deposits settle in the lee of each ridge. A tilted bedding
                // plane and broken spurs interrupt horizontal repetition.
                float2 run=p.xz*.052+float2(.019,.004)*p.y+slopes.xz*.12;
                float snowline;
                [branch] if(k==26){
                    float deposit=value2(run)*.734+value2(run*2.711+float2(.35,.48))*.266;
                    snowline=smoothstep(.433,.819,slope+.00083*p.y+.296*(deposit-.5));
                }else snowline=smoothstep(.518,.863,slope-.08);
                float3 dust=half3(.876,.913,.976)*(.842+.111*common+.107*stratum);
                colour=lerp(colour,dust,snowline);
                detail*=1-.67*snowline;
            }
            rough=.826;
        }
        else if(k==24||k==25||k>=233){
            SampledSurface powder=swatch(6,uv*.913);
            float dent=saturate(variance*.71-.35*pits+macro*.33+.384);
            if(k==25||k>=233){
                SampledSurface pavementIce=swatch(8,uv*.435+float2(.286,.135));
                float cloud=value2(uv*.136)*.667+macro*.312;
                float melted=smoothstep(-30,-21,p.z)*(1-smoothstep(-14,-7,p.z))*(1-smoothstep(7,13,abs(p.x+3)));
                [branch] if(melted>0){
                    float runoffBand=smoothstep(.243,.713,value2(uv*.344)+.14*dent);
                    cloud-=melted*(.134+.247*runoffBand);
                }
                // Wind pushes snow into connected banks. Keep the broken,
                // granular fringe near the water line instead of a salt and
                // pepper pattern across the entire wet half of the street.
                float drift=value2(uv*float2(.315,.663)+macro*.34+float2(5.22,1.87));
                float shore=cloud+.125*(macro-.51)+.098*(drift-.5);
                float band=1-smoothstep(.052,.19,abs(shore-.424));
                float loose=(.152*(dent-.49)+.021*(grain-1))*band;
                float trail=smoothstep(.268,.608,shore+loose);
                float ice=1-smoothstep(.297,.57,shore+loose*.57);
                float3 asphalt=half3(.109,.113,.126)*clamp(pigment(pavementIce,.33),.668,1.51)*(.704+dent*.448);
                float3 dirty=base*half3(.839,.871,.907)*clamp(grain*.317+.58*dent+.241,.334,1.164);
                float3 fresh=base*half3(.954,.981,1.034)*clamp(grey(powder.reflectance)*.57+.232*dent+.301,.624,1.134);
                float ledge=smoothstep(.19,.52,trail);
                float trace=ledge*(1-smoothstep(.52,.76,trail));
                colour=lerp(asphalt*(.883+.119*ice),dirty,ledge);
                colour=lerp(colour,fresh,smoothstep(.485,.929,trail));
                colour*=1-.188*trace;
                if(k>=233){
                    // Sixteen cross-sections per tile follow the spline of
                    // the groomer. Blend the untouched shoulder back to snow.
                    float2 path=float2(sides.x,(sides.y+k-233)*.0625);
                    SampledSurface pressed=swatch(21,path);
                    float cut=saturate((1-grey(pressed.reflectance))*.892+.053);
                    float imprint=1-smoothstep(.327,.492,abs(path.x-.5)-.087*(pressed.height-.5));
                    float3 rut=clamp(pigment(pressed,.36)*(.469+.21*dent+.148*macro),.063,.89);
                    colour=lerp(colour,rut,imprint*.796);
                    ice=max(ice,imprint*.883*cut);
                    a.slope=lerp(a.slope,pressed.slope,imprint);
                    k=25;
                }
                detail=lerp(pavementIce.slope*.338,a.slope*(.613+.216*trace),trail)+powder.slope*.176;
                detail=lerp(detail,powder.slope*.623,smoothstep(.67,1,trail));
                rough=lerp(.55,.84,1-ice);
            }else{
                colour*=clamp(grain*.721+.199*grey(powder.reflectance)+.13*macro,.487,1.154);
                detail=.47*detail+.27*powder.slope;
                rough=.69;
            }
            // Snow crystals have isolated bright facets at low grazing angles.
            silica=smoothstep(.754,.953,hash2(floor(uv*166.7)))*saturate(1-dist*.123)*(1-smoothstep(.003,.011,span));
        }
        else if(k==11){
            float2 caustic=uv*.152+float2(_Time.y*.025,_Time.y*.061);
            float2 wind=uv*.236+float2(_Time.y*.064,_Time.y*-.02);
            float2 ripple=swatch(8,caustic).slope;
            float2 shortWaves=swatch(5,wind).slope;
            float2 w=tide(uv+value2(uv*.132)*.194,_Time.y,1-smoothstep(69,179,dist));
            detail=ripple*.71+shortWaves*.385+w*.427;
            float crest=.727*abs(detail.x)+.528*abs(detail.y);
            float froth=smoothstep(.69,1.21,crest)*smoothstep(.428,.751,value2(caustic*4.5+shortWaves));
            colour=colour*(.72+.68*value2(wind))+.714*froth*float3(.465,.743,.89);
            rough=.137;
        }
        else if(k>=40&&k<232){
            uint stampId=(uint)(k-40);
            uint id=stampId&63u,segment=stampId>>6;
            float2 address=float2(id&7u,7u-(id>>3));
            float2 st=saturate(i.edge.xy);
            if(segment>0)st.x=.5*(st.x+segment-1);
            float2 printed=(address+.012+.976*st)*.125;
            float3 ink=SAMPLE_TEXTURE2D_GRAD(_Labels,sampler_Labels,printed,ddx(printed)*.88,ddy(printed)*.88).rgb;
            colour=base*ink*(.934+.068*grain);
            detail*=.082;
            rough=.437+.159*rawRough;
            pits*=.03;
        }
        else if(automobile){
            // A broad colour coat and a tighter outer varnish on the body.
            // Use the metre-space chart so rain beads stay on the panel.
            float wash=.88+.09*macro+.052*grain;
            colour*=wash;
            detail*=.038;
            rough=k==28?.218:.128;metal=k==28?.221:.042;
            float detailFade=(1-smoothstep(.0015,.008,span))*_EncoreConditions.x*saturate(open*3);
            [branch] if(detailFade>.001){
                float2 cell=uv*121;
                float seed=hash2(floor(cell));
                float2 droplet=frac(cell)-.5+.46*(frac(seed*float2(117.35,6.41))-.5);
                float bead=(1-smoothstep(.005,.041,dot(droplet,droplet)))*step(.47,seed)*detailFade;
                detail+=droplet*bead*.93;
                rough-=.043*bead;
            }
        }
        else if(k==30){
            colour*=pigment(a,.196)*.936;
            rough=.279+.417*rawRough;metal=.578;
            detail*=.92;
        }
        else if(k==9){
            colour*=clamp(.34+grain*.22+macro*.68,.37,1.06);
            detail*=.31;rough=.703;
        }
        else if(seat||k==8||k==20){
            colour*=clamp(pigment(a,.28)*.56+.427+(macro-.5)*.31,.418,1.523);
            if(k==13||k==232)colour*=clamp(pigment(a,.33)*.768+.253,.361,1.566);
            detail*=k==8?.42:k==13?.64:.879;
            rough=(k==33?.194:.518)+(k==33?.166:.218)*rawRough;
        }
        else if(k==5){
            // Windows have a thin, lightly scuffed film. Long water runs break
            // the reflection without tinting the entire cabin.
            float dropside=_EncoreRainfall*(1-isGround)*saturate(.3+open*2);
            float bead=0;
            [branch] if(dropside>.001)
                bead=smoothstep(.636,.81,value2(uv*float2(59,12)+.19*detail));
            float trail=smoothstep(.716,.81,value2(uv*float2(99,2.6)+.18*detail));
            half3 nGlass=normalize(normal+(T*detail.x+B*detail.y)*(.016+dropside*.141*(bead+trail)));
            float3 r=reflect(-view,nGlass);
            float grazing=pow(1-saturate(dot(nGlass,view)),4);
            float3 glassWorld=environmentLight(r,.986+trail*1.36,_Map);
            if(quality>.5&&dist<38)glassWorld=nearbyRoom(p,r,.158,glassWorld);
            float3 tint=base*(.256+.312*open);
            float transparency=.107+.381*grazing+.039*runoff+.081*dropside*(bead+trail);
            float3 pane=tint+min(glassWorld,3.0)*(.197+grazing+.26*dropside*bead);
            return half4(MixFog(pane+irr.zzy*.051,i.fog),transparency);
        }
        else{
            bool bare=k==15;
            if(coated){
                float stains=saturate((.486-runoff)*1.54);
                float hull=k==31?1:0;
                float rustLevel=smoothstep(.54,.793,macro+.38*stains+.137*(grain-1)+pits*.167);
                float runoffMask=stains*(.378+.59*macro);
                float paint=clamp(.21+.712*grain+.256*macro,.38,1.498);
                float wear=saturate(.6*shoulder+.69*chip*rustLevel+.431*pits);
                float salty=0;
                if(_Map==7){
                    float waterline=1-smoothstep(-2.8,.615,p.y+.671*(macro+runoffMask));
                    salty=waterline*lerp(.169,.728,hull);
                }
                float reflectBare=k==17?.12:k==31?.13:.269;
                float grime=k==17?.106:k==31?.74:.319;
                float stainAmount=saturate(grime*(rustLevel*.73+runoffMask*.37)+salty*.56);
                colour*=paint*(1-stainAmount*.32);
                float3 oxide=half3(.158,.056,.019)*(.56+.487*grain);
                colour=lerp(colour,oxide,stainAmount*saturate(.673*rustLevel+.227*chip));
                colour=lerp(colour,float3(.21,.214,.187)*grain,.489*wear);
                if(k==31){
                    // Weld marks across broad plates at different scales.
                    float2 tile=uv*float2(.164,.482);
                    float seam=seams(tile,.00184);
                    float raised=seams(tile+.0026,.00096);
                    colour*=1-.497*seam+.189*raised;
                }
                rough=saturate(.21+.347*rawRough+.137*stainAmount+.115*runoffMask);
                if(k==17)rough*=.756;
                metal=lerp(reflectBare,.731,wear);
                detail*=k==31?.694:k==17?.138:.481;
            }else{
                colour*=.742+.255*patina;
                metal=bare?.932:.426;rough=bare?.147:.348;detail*=bare?.039:.219;
            }
        }

        // Use the existing height and cavity channels to separate aggregate,
        // exposed metal and pigment in grazing light without another decal.
        // Keep this local to resolved detail on hard surfaces.
        if(concrete||pavement||coated||road||lumber){
            float closeUp=1-smoothstep(.008,.044,span);
            float reliefContrast=clamp(variance*.48-pits*.27,-.21,.14)*closeUp;
            colour*=1+reliefContrast;
            detail*=1+.154*closeUp;
            rough-=reliefContrast*.36;
            if(coated){
                float lip=shoulder*closeUp;
                rough=lerp(rough,.235,lip*.58);
                metal=lerp(metal,.77,lip*.55);
            }
        }

        // Weather controls saturation. Only water collected in shallow
        // depressions forms a reflective surface. Baked sky visibility keeps
        // covered streets, interiors and the lower decks sheltered.
        bool paving=road||pavement||concrete||k==30;
        bool snowCover=k==24||k==25;
        float ground=isGround*(paving||snowCover||lumber||k==3||k==23||k==32?1:0);
        float rainfall=_Map==9?0:rain;
        float exposed=rainfall*smoothstep(.085,.46,open);
        float soaked=exposed*(1-isGround);
        float thin=soaked*(concrete?.31:coated||automobile?.226:.079);
        float wet=exposed*isGround*(paving?1:0);
        float film=0;
        [branch] if(wet>.001){
            // Use world coordinates across traffic paint and paving seams.
            // The smaller basin gets its own continuous, dark damp margin.
            float2 basinUV=p.xz;
            float depth=.53*value2(basinUV*.36+12.4)+.31*value2(basinUV*1.07+3.77)
                      +.16*value2(basinUV*3.86)+.093*pits-.184*sludge;
            float basin=smoothstep(.557,.632,depth);
            float rim=smoothstep(.476,.581,depth)-basin;
            film=wet*basin;
            colour*=1-wet*(.136*rim+.228*basin);
            detail*=1-.79*film;
            if(dist<22&&quality>.5&&film>.01)detail+=drops(basinUV*2.58)*.20*film*_EncoreRainfall;
        }
        float normalMix=road?.713:k==11?.789:.746;
        half3 tangentDelta=(T*detail.x+B*detail.y)*normalMix;
        tangentDelta-=normal*dot(tangentDelta,normal);
        half3 n=normalize(normal+tangentDelta-clamp(bevel,-.75,.75));
        half nv=max(.003,saturate(dot(n,view)));
        float fres=Pow4(1-nv);
        // Frost and dry mineral surfaces have broad highlights only.
        rough=lerp(rough,max(rough,snowCover?.77:k==30?.54:.66),ground);
        rough=lerp(rough,.48,wet*.58);
        rough=lerp(rough,.122,film);
        rough=lerp(rough,.252,thin);
        // Broaden only the sharpest, under-sampled lobes. Dry stone and
        // softly painted panels keep their original highlight width.
        rough=clamp(rough+(.063+.185*saturate(.41-rough))*min(1,length(fwidth(n))),.085,.961);
        Light sun=GetMainLight();
        float shadowFade=GetMainLightShadowFade(p);
        float ndl=saturate(dot(n,sun.direction));
        if(k==9)ndl=abs(dot(n,sun.direction))*.76+.19;
        float shadow=saturate(open*2+.11);
        [branch] if(shadowFade<1 && (ndl>.0 || silica>.0))
            shadow=lerp(MainLightRealtimeShadow(TransformWorldToShadowCoord(p)),shadow,shadowFade);
        // Warm bulbs and neutral strips are kept apart even on wet materials.
        // The short blue skylight comes from outside the cone of every bulb.
        half3 warm=half3(1.08,.493,.167)*irr.b*irr.b;
        half3 white=half3(.906,.964,1)*irr.a*irr.a;
        float3 lamps=(warm+white)*5.26;
        float lampEnergy=grey(lamps);
        lamps=lamps*1.36/(1+.326*lamps);
        float cavity=saturate(1-.444*pits);
        float contact=1;
        #if defined(_SCREEN_SPACE_OCCLUSION)
            if(_Finish<.5)contact=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.p)).indirectAmbientOcclusion;
        #endif
        float shadeAO=clamp(ao*ao*.596+.404*ao,.095,1);
        float occlusion=cavity*lerp(.18,1,contact)*(.23+.77*shadeAO);
        float3 bounce=lerp(float3(.109,.123,.142),float3(.063,.074,.084),natural);
        float3 diffuse=(bounce*(.246+.794*ao)+sky*(.122+open*1.12))*occlusion;
        diffuse+=lamps*cavity*(.436+.564*contact)*(.393+.607*ao);
        diffuse+=sun.color*ndl*shadow*.54*lerp(.47,1,cavity*contact);
        if(_Map==7)diffuse*=lerp(1,.927,dusk);
        if(k==24||k==25)diffuse+=float3(.071,.087,.145)*open*occlusion;
        if(_Map==3)diffuse+=night*float3(.049,.074,.103)*(.29+.71*open)*(.38+.62*occlusion);
        if(_Map==9){
            float fill=saturate(open*1.4);
            diffuse+=float3(.187,.192,.232)*(.69+ao*.31)*occlusion;
            diffuse+=(1-fill)*float3(.196,.157,.113)*(.37+.63*occlusion);
        }
        float3 col=colour*diffuse*(1-.16*wet-.329*metal-.19*thin);
        if(k==0||k==8||seat||k==31)col+=colour*(.073+.112*open)*occlusion;
        float3 F0=lerp(float3(.039,.039,.039),max(float3(.046,.049,.052),colour),metal);
        float3 sunH=SafeNormalize(view+sun.direction);
        float nh=saturate(dot(n,sunH));
        float vh=saturate(dot(sunH,view));
        float3 sunF=F0+(1-F0)*(Pow4(1-vh)*(1-vh));
        col+=sun.color*shadow*luminaire(nv,ndl,nh,rough,.021)*sunF*occlusion*.896;
        float3 reflected=reflect(-view,n);
        // Full planar coverage does not need a second environment query.
        // Water always retains part of the sky, even in the mirror's centre.
        float4 planar=0;
        [branch] if(k==11 || film>.01)
            planar=mirrorLight(p,n,max(.11,(rough-.119)*4.25+.276*macro));
        float3 reflectedLight=planar.rgb;
        // No mirrored room or skyline in powder, tire tracks, dry asphalt
        // or paving. Diffuse bounce and broad direct highlights remain.
        float shine=lerp(1,film,ground);
        [branch] if(!automobile && shine>.001 && (planar.a<1 || k==11))
        {
            // A broad lobe in a second-order reflection only needs the sky
            // irradiance. Keep the actual panorama on glass and polished metal.
            float3 env=sky;
            [branch] if(!inMirror || rough<.38 || metal>.36)
                env=environmentLight(reflected,clamp(8.52*rough+.14,0,9),_Map);
            if(_Map==7)env*=lerp(float3(1,1,1),float3(.69,.68,.634),dusk);
            float visible=lerp(.08,.92,exterior);
            float3 reflection=lerp(sky*.23,env,visible)*(.68+.338*saturate(reflected.y));
            reflection+=(warm+white)*(.331+.39*(1-rough));
            if(dist<47&&quality>.5&&k!=11&&k!=9)
                reflection=nearbyRoom(p,reflected,rough,reflection);
            reflectedLight=lerp(reflection,planar.rgb,planar.a);
            if(k==11)reflectedLight=lerp(reflection,reflectedLight,.893);
        }
        float3 coverage=(F0+(.813-F0)*fres)*(1-.858*rough);
        coverage+=film*(.027+.309*fres);
        if(k==11){
            float glint=saturate(dot(reflected,sun.direction));
            coverage=.061+.718*fres;
            col+=sun.color*(pow(glint,107)*1.19+pow(glint,27)*.049);
            col+=float3(.63,.79,.91)*smoothstep(.536,.887,abs(detail.x)*.617+abs(detail.y)*.61)*(.031+.42*fres);
        }
        if(_Map==9)coverage*=.91;
        if(k==28)coverage*=1.14;
        if(k==33)coverage*=1.73;
        if(_Map==9&&(k==13||k==232))coverage*=.317;
        coverage*=shine;
        col+=reflectedLight*coverage*(.376+.624*occlusion);
        if(dist<41&&quality>.5&&rough<.843&&lampEnergy>.005 && shine>.001){
            float gate=saturate(lampEnergy*3.58)*(.37+.63*occlusion);
            float attenuation=1-smoothstep(26,41,dist);
            float spec=lerp(k==15?1.165:k==33?1.42:.836,k==30?.693:road?.551:.389,film);
            col+=nearestLamps(p,n,view,nv,F0,rough,gate*attenuation,quality)*spec*shine;
        }
        if(k==28||k==29){
            float3 r=reflected;
            float3 envGlass=environmentLight(r,(k==29?.71:1.389),_Map);
            if(_Map==3)envGlass*=.73/(1+grey(envGlass)*.77);
            if(quality>.5)envGlass=nearbyRoom(p,r,k==29?.108:.193,envGlass);
            // Reuse the same room and probe ray for clearcoat and substrate.
            col+=(envGlass*(.55+.24*saturate(r.y))+(warm+white)*.59)*coverage*(.376+.624*occlusion);
            float skyMask=smoothstep(-.14,.14,r.y);
            float mask=lerp(.144,.56,skyMask);
            float3 rim=lerp(sky*.119,min(envGlass,3.65),mask);
            if(k==28){
                float varnish=.021+.269*fres;
                col+=colour*(.091+.102*open+.106*sunup);
                col+=envGlass*varnish*(.56+.44*occlusion);
            }
            else {
                // A dark windscreen carries a gradient from the dashboard,
                // with a much narrower reflection of the street lamps.
                float darkening=smoothstep(.021,.573,sunup);
                col*=.527;
                col+=float3(.010,.021,.026)*(.536+.74*darkening)*occlusion;
                col+=float3(.05,.074,.097)*saturate(.7-.67*nv)*(.57+.43*open);
            }
            col+=rim*((k==29?.432:.164)+.46*fres)*(.39+.61*ao);
            col+=lamps*(.024+.113*fres);
        }
        col+=RailBeam(p,n,colour);
        if(k!=11)col+=lamps*film*(.037+.136*fres)*(.67+.326*macro);
        if(_Map==3){
            float cabin=1;
            float2 local=p.xz-float2(-6.78,-2.175);
            float2 shell=abs(float2(dot(local,float2(.851,-.525)),dot(local,float2(.525,.851))));
            if(p.y>.22&&p.y<3.056&&shell.x<1.719&&shell.y<10.33)cabin=.073;
            col+=incidentLights(p,view,n,colour,film,dist)*cabin;
        }
        if(_Map==9){
            col+=silica*shadow*sun.color*(.066+.062*saturate(n.y));
            if(k==26){
                float mist=saturate((dist-74)*.00218)*saturate(1.068-p.y*.007);
                float crag=value2(p.xz*.037+float2(p.y*.025,p.y*.058));
                float band=(.647+.584*crag)*(.673+.277*sunup);
                float rim=saturate(.214+dot(normal,sun.direction));
                col*=lerp(float3(.741,.838,1.04),float3(1.08,1.016,.935),rim);
                col=lerp(col*band,half3(.316,.398,.621),mist*.513);
                return half4(lerp(col,MixFog(col,i.fog),lerp(1,.663,_EncoreConditions.w)),1);
            }
        }
        if(_Map==3){
            col+=night*float3(.446,.656,1)*(.042+.077*sunup)*colour*occlusion;
            float fade=1-exp(-max(0,dist-19)*.0042);
            col=lerp(col,half3(.029,.049,.072),fade*.418*night);
        }
        return half4(MixFog(col,i.fog),1);
    }
    ENDHLSL
 }
 Pass {
    Name "DepthOnly"
    Tags { "LightMode"="DepthOnly" }
    ZWrite On ColorMask R Cull [_Cull]
    HLSLPROGRAM
    #pragma vertex vert
    #pragma fragment depth
    #pragma shader_feature_local_fragment _ _MASKED_GEOMETRY
    half depth(V i):SV_Target {
        #if defined(_MASKED_GEOMETRY)
        fence(i.w,i.n,i.uv);
        #endif
        return i.p.z;}
    ENDHLSL
 }
 Pass {
    Name "DepthNormals"
    Tags { "LightMode"="DepthNormalsOnly" }
    ZWrite On Cull [_Cull]
    HLSLPROGRAM
    #pragma vertex vert
    #pragma fragment norm
    #pragma shader_feature_local_fragment _ _MASKED_GEOMETRY
    half4 norm(V i):SV_Target {
        #if defined(_MASKED_GEOMETRY)
        fence(i.w,i.n,i.uv);
        #endif
        return half4(normalize(i.n),0);}
    ENDHLSL
 }
 Pass {
    Name "ShadowCaster"
    Tags { "LightMode"="ShadowCaster" }
    ZWrite On ZTest LEqual ColorMask 0 Cull Back
    HLSLPROGRAM
    #pragma vertex shadowVert
    #pragma fragment shadowFrag
    #pragma shader_feature_local_fragment _ _MASKED_GEOMETRY
    #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 _LightDirection,_LightPosition;
    struct ShadeVertex {float4 pos:SV_POSITION;float2 tc:TEXCOORD0;};
    ShadeVertex shadowVert(A i) {
        float3 p=TransformObjectToWorld(i.p);
        float3 n=TransformObjectToWorldNormal(i.n);
        #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
        float3 d=normalize(_LightPosition-p);
        #else
        float3 d=_LightDirection;
        #endif
        ShadeVertex o;
        o.pos=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,n,d)));
        o.tc=i.uv;
        return o;
    }
    half4 shadowFrag(ShadeVertex i):SV_Target {
        #if defined(_MASKED_GEOMETRY)
        if(_Finish>3.9)firShade(i.tc);
        #endif
        return 0;}
    ENDHLSL
 }
}
}

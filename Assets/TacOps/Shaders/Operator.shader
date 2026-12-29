Shader "Encore/Operator"
{
    Properties
    {
        _Weave("Cloth, coating and field pattern", 2D) = "gray" {}
        [HDR] _EmissionColor("Damage", Color)=(0,0,0,1)
        [HideInInspector] _BaseMap("Shadow", 2D)="white"{}
        [HideInInspector] _BaseColor("Base", Color)=(1,1,1,1)
        [HideInInspector] _Cull("Cull", Float)=2
        [HideInInspector] _ZWrite("Depth write", Float)=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Field"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Weave); SAMPLER(sampler_Weave);
            CBUFFER_START(UnityPerMaterial)
                half4 _EmissionColor;
            CBUFFER_END

            struct InData
            {
                float4 vertex:POSITION;
                float3 normal:NORMAL;
                float4 rest:TEXCOORD0;
                half4 dye:COLOR;
            };
            struct Data
            {
                float4 clip:SV_POSITION;
                float3 world:TEXCOORD0;
                float4 rest:TEXCOORD1;
                half3 normal:TEXCOORD2;
                half4 dye:COLOR;
                half4 indirect:TEXCOORD3;
            };
            Data vert(InData v)
            {
                Data o;
                o.world=TransformObjectToWorld(v.vertex.xyz);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.rest=v.rest;
                o.dye=half4(SRGBToLinear(v.dye.rgb),v.dye.a);
                o.indirect=half4(VertexLighting(o.world,o.normal),ComputeFogFactor(o.clip.z));
                return o;
            }
            half4 frag(Data i):SV_Target
            {
                half3 n=normalize(i.normal),v=GetWorldSpaceNormalizeViewDir(i.world);
                // Rest coordinates move with the bones. Independent projections prevent smearing
                // at the armpit or the sides of the helmet and keep the weave to a physical scale.
                float3 p=i.rest.xyz;
                float2 a=p.xy+float2(.65,-.35)*p.z;
                float2 b=p.zy+float2(-.73,.46)*p.x;
                half4 macro=SAMPLE_TEXTURE2D(_Weave,sampler_Weave,a*1.53);
                half4 second=SAMPLE_TEXTURE2D(_Weave,sampler_Weave,b*2.74);
                half4 small=SAMPLE_TEXTURE2D(_Weave,sampler_Weave,(a+float2(b.y,-b.x)*.17)*4.55);
                half k=round(i.rest.w);
                half fabric=k==0 || k==6 || k==7;
                half glass=k==3;
                half metal=k==2 || k==9;
                half3 albedo=i.dye.rgb;
                half grain=(small.b-.5h)*.52h+(second.g-.5h)*.31h;
                half stain=(second.r-.5h)*.46h;
                albedo*=1+grain*(.38h+.62h*fabric)+stain;
                if(k==6 || k==7)
                {
                    half mask=macro.r*.84h+second.g*.16h;
                    half3 dye=lerp(half3(.42,.43,.39),half3(.86,.89,.82),smoothstep(.367,.38,mask));
                    dye=lerp(dye,half3(1.35,1.24,1.08),smoothstep(.488,.504,mask));
                    dye=lerp(dye,half3(.64,.59,.52),smoothstep(.596,.617,mask));
                    dye=lerp(dye,half3(1.8,1.69,1.47),smoothstep(.748,.758,mask));
                    albedo*=lerp(1.h,dye,k==6?.89h:.64h)*(.91h+.18h*second.r);
                }
                // Fine scuffs interrupt hard coatings, with a darker open weave at the cuffs.
                half fleck=smoothstep(.73h,.84h,second.g)*smoothstep(.37h,.7h,small.a);
                half abrasion=smoothstep(.50h,.74h,macro.r)*smoothstep(.57h,.81h,small.g);
                albedo*=1+.30h*fleck+.43h*abrasion;
                albedo+=metal*.027h*fleck;
                half ao=i.dye.a;
                half fresnel=Pow4(1-saturate(dot(n,v)));
                half gloss= k==1?.41h:k==2?.61h:k==3?.79h:k==4?.25h:k==5?.33h:.14h;
                gloss+=.075h*grain;
                // The receiver and its fasteners use the clothing draw's rest-space
                // texture, with a narrower brushed response on exposed metal.
                if(k>=8)
                {
                    half rub=saturate(.46h*fleck+.34h*abrasion);
                    gloss=(k==8?.46h:.55h)+.12h*grain+.07h*rub;
                    albedo*=1+.19h*stain+.21h*grain;
                    albedo+=half3(.014,.015,.016)*rub;
                }
                // Surface gradient perturbs only the detail that survives mip filtering.
                float3 px=ddx(i.world),py=ddy(i.world);
                float3 tx=cross(py,n),ty=cross(n,px);
                float den=dot(px,tx);
                float bump=(small.b*.52+small.a*.32+second.g*.16)*(.00013+.00035*fabric);
                float3 g=clamp((ddx(bump)*tx+ddy(bump)*ty)*sign(den)/max(abs(den),1e-9),-.23,.23);
                n=normalize(n-g*(1-glass));
                InputData input=(InputData)0;
                input.positionWS=i.world;
                input.normalWS=n;
                input.viewDirectionWS=v;
                input.bakedGI=max(SampleSH(n),half3(.067,.072,.080));
                input.vertexLighting=i.indirect.rgb;
                input.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.clip);
                input.shadowCoord=TransformWorldToShadowCoord(i.world);
                input.shadowMask=1;
                SurfaceData surface=(SurfaceData)0;
                surface.albedo=albedo*lerp(.32h,1.h,ao);
                surface.metallic=metal*.56h+glass*.38h+(k==8?.24h:0.h);
                surface.smoothness=gloss;
                surface.occlusion=ao;
                surface.normalTS=half3(0,0,1);
                surface.alpha=1;
                // Keep the protection pulse on silhouettes and leave the vest readable.
                // Short impact flashes still catch the front of the armour.
                half rim=1-saturate(dot(n,v));
                half flash=saturate(max(_EmissionColor.r,_EmissionColor.g)-.9h);
                surface.emission=_EmissionColor.rgb*(.016h+.16h*flash+.92h*rim*rim*rim);
                // Filtered sky/ground split under the anti-reflection coating of curved lenses.
                if(glass)
                {
                    half3 r=reflect(-v,n);
                    half sky=smoothstep(-.56,.41,r.y);
                    half falloff=saturate(1-dot(n,v));
                    // The curved shield gets an angle-dependent dichroic coating.
                    // Put a narrow secondary reflection at the rim, not a light
                    // source. Keep the role tint visible beneath overhangs.
                    half visor=step(1.61,p.y)*step(p.y,1.751);
                    half edge=visor*saturate((p.y-1.667)*14.3);
                    half y=r.y*.71h+edge*.48h;
                    half band=smoothstep(-.066,.04,y)*(1-smoothstep(.051,.108,y));
                    half3 skyTint=half3(.12,.20,.28)*(.34h+.66h*sky);
                    half3 tint=lerp(albedo*.88h,skyTint,falloff*falloff*.93h);
                    half3 light=normalize(_MainLightPosition.xyz+half3(.001h,.001h,.001h));
                    half glint=pow(saturate(dot(r,light)),78);
                    half roll=pow(saturate(.91h*abs(r.x)+.24h*max(0,r.y)),12);
                    surface.albedo*=.11h;
                    surface.metallic=.68h;
                    surface.smoothness=.88h;
                    surface.emission+=tint*(.14h+.67h*sky+.21h*edge)+
                        skyTint*(.16h+.51h*band+.72h*roll+.61h*fresnel)+
                        min(_MainLightColor.rgb,1.25h)*glint*.34h;
                }
                half3 lit=UniversalFragmentPBR(input,surface).rgb;
                lit+=fabric*fresnel*ao*half3(.023,.026,.027);
                // Rough cloth scatters into the shadow on the facing folds.
                lit+=fabric*albedo*(.038h+.081h*ao)*saturate(n.y*.43h+.67h);
                return half4(MixFog(lit,i.indirect.a),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}

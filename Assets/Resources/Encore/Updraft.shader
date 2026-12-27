Shader "Encore/Updraft"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+4" "RenderType"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float3 p:POSITION; float2 uv:TEXCOORD0; float2 props:TEXCOORD1; };
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 props:TEXCOORD1; };
            float4 _EncoreConditions;
            V vert(A a)
            {
                V o;
                float3 p=TransformObjectToWorld(a.p);
                float3 direction=GetWorldSpaceNormalizeViewDir(p);
                float3 right=normalize(cross(float3(0,1,0),direction)+float3(.0001,0,0));
                float seed=frac(p.x*.837+p.z*.368);
                bool flare=a.props.y>1.5&&a.props.y<2.5,steam=a.props.y>2.5;
                float size=flare?1.46:steam?2.92:3.25;
                bool hearth=!flare&&!steam&&a.props.x<.39;
                float u=a.uv.x*2-1;
                float y=a.uv.y;
                float depth=distance(_WorldSpaceCameraPos,p);
                float3 world=p+right*u*size*a.props.x;
                world+=(hearth?float3(.027,1,-.041):float3(.247,1,.097))*y*size*2.42*a.props.x;
                o.pos=TransformWorldToHClip(world);
                o.props=float4(seed,a.props.y,1-smoothstep(42,156,depth),a.props.x);
                o.uv=float2(u,y);
                return o;
            }
            float hash(float2 p){
                float3 a=frac(p.xyx*float3(.1031,.103,.0973));
                a+=dot(a,a.yzx+33.33);
                return frac((a.x+a.y)*a.z);
            }
            float noise(float2 p) {
                float2 b=floor(p),s=frac(p);
                s=s*s*(3-2*s);
                return lerp(lerp(hash(b),hash(b+float2(1,0)),s.x),
                            lerp(hash(b+float2(0,1)),hash(b+1),s.x),s.y);
            }
            float wisps(float2 p){
                float sum=0,k=.55;
                [unroll] for(int j=0;j<5;j++){
                    sum+=k*noise(p);
                    p=mul(float2x2(1.58,-1.31,1.31,1.58),p)+.1;
                    k*=.483;
                }
                return sum;
            }
            half4 frag(V i):SV_Target
            {
                float2 uv=i.uv;
                float y=uv.y,x=uv.x;
                float seed=i.props.x;
                bool flare=i.props.y>1.5&&i.props.y<2.5,steam=i.props.y>2.5;
                float t=_Time.y+14.43*seed;
                float f=wisps(float2(x*2.61,y*6.72-t*.956));
                float g=wisps(float2(x*4.01+f,y*9.62-t*1.836+f*1.813));
                x+=(f-.49)*(.17+y*.53)+y*.164*sin(t*.54+y*7.52);
                float width=.061+y*.59+(steam?.071:flare?0:.16);
                float d=abs(x)/width;
                float edge=(1-smoothstep(.6,.98,abs(uv.x)))*(1-smoothstep(.42,.981,y));
                float density=smoothstep(.094,.739,g*.627+f*.671-.368*d)*edge*smoothstep(0,.069,y);
                float opacity=density*(steam?.43:.77);
                half3 smoke=steam?lerp(half3(.19,.24,.29),half3(.56,.65,.68),g):
                    flare?lerp(half3(.183,.027,.023),half3(.291,.21,.208),y):
                    lerp(half3(.126,.066,.028),half3(.029,.043,.059),smoothstep(.13,.39,y));
                smoke+=steam?0:(flare?half3(1.61,.056,.031):half3(1,.354,.077))*pow(1-y,5)*g*density*1.87;
                half3 flame=0;
                if(!steam&&!flare){
                    float tongue=wisps(float2(uv.x*7.41+1.86*f,uv.y*7.96-4.161*t));
                    float glow=.621*tongue+.45*g+.207-.43*abs(x*3.55)-y*1.609;
                    if(i.props.w<.39){
                        // Curl the tip of each flame as the draft lifts it
                        // above a coal. The low, horizontal front stays hot.
                        float phase=sin(t*2.954+seed*5.71);
                        float height=y*(1.179+.091*phase);
                        float drift=x+.356*(f-.5)+.14*sin(t*3.131+y*9+f*4)*y;
                        float folds=wisps(float2(12*drift+2.54*g,3.69*height-t*1.486));
                        float source=.631*folds+.376*g+.34*tongue;
                        glow=source+.164-abs(drift)*(1.333+height*.559)-1.16*height;
                        glow+=.106*sin(52*drift+f*4.28+height*3.35);
                        opacity*=.523;
                    }
                    float bright=smoothstep(.219,.498,glow);
                    flame=lerp(half3(2.99,.25,.021),half3(5.1,2.9,.119),bright);
                    flame=lerp(flame,half3(7.9,6.14,2.75),smoothstep(.498,.763,glow));
                    float mask=smoothstep(.115,.318,glow)*smoothstep(0,.033,y)*edge;
                    if(i.props.w<.39)flame=lerp(half3(3.16,.239,.009),half3(8.117,4.1,1.09),smoothstep(.287,.82,glow));
                    flame*=mask;
                    opacity=max(opacity,mask);
                    float2 uvSpark=float2(x*46+sin(y*14+t)*.91,y*82-t*18);
                    half speck=step(.981,hash(floor(uvSpark)))*(1-smoothstep(.043,.218,length(frac(uvSpark)-.5)));
                    flame+=half3(2.2,.336,.06)*speck*edge*(1-smoothstep(.24,.72,y))*step(abs(x),.46);
                }
                return half4((smoke*opacity+flame)*i.props.z,opacity*i.props.z);
            }
            ENDHLSL
        }
    }
}

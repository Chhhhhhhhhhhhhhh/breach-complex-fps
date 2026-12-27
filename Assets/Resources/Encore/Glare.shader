Shader "Encore/Glare"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+6" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One One
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float3 pos:POSITION; half4 color:COLOR; float2 xy:TEXCOORD0; float2 props:TEXCOORD1; };
            struct V { float4 pos:SV_POSITION; half3 color:COLOR; float2 uv:TEXCOORD0; };
            float4 _EncoreConditions;
            V vert(A a)
            {
                V o;
                float3 loc=TransformWorldToView(TransformObjectToWorld(a.pos));
                float distance=-loc.z;
                float radius=a.props.x*(.78+.016*clamp(distance,0,80));
                float f=1;
                if(a.props.y>0.1)
                {
                    float t=frac(_Time.y*1.93+.5*step(1.5,a.props.y));
                    f=a.props.y>2.5?.77+.16*sin(_Time.y*10)+.07*sin(_Time.y*37):smoothstep(.13,.28,t)*(1-smoothstep(.34,.48,t));
                }
                o.pos=mul(UNITY_MATRIX_P,float4(loc+float3(radius*a.xy,.074),1));
                o.uv=a.xy;
                o.color=a.color.rgb*a.color.a*f*smoothstep(.45,2.2,distance)*(1-smoothstep(80,180,distance))*
                    (.54+.46*max(_EncoreConditions.x,_EncoreConditions.y));
                if(unity_OrthoParams.w>.5)o.color=0;
                return o;
            }
            half4 frag(V i):SV_Target
            {
                float d=dot(i.uv,i.uv);
                float falloff=saturate(1-d);
                float glare=(.237/(.24+d*8)+.47*exp(-127*d))*falloff*falloff;
                float ghost=exp(-100*abs(i.uv.y)-7*abs(i.uv.x))*falloff;
                return half4(i.color*(glare+.227*ghost),0);
            }
            ENDHLSL
        }
    }
}

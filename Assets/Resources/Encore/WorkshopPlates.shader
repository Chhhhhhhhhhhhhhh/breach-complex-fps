Shader "Encore/WorkshopPlates"
{
    Properties { [PerRendererData] _MainTex ("Image", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct VertIn { float3 pos:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            struct VertOut { float4 pos:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            VertOut Vert(VertIn i)
            {
                VertOut o;
                o.pos=TransformObjectToHClip(i.pos);
                o.color=i.color;
                o.uv=i.uv;
                return o;
            }
            half4 Frag(VertOut i):SV_Target
            {
                half4 tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                // Preserve colour clues while lifting small black-on-black parts.
                half l=dot(tex.rgb,half3(.2126h,.7152h,.0722h));
                half3 ink=half3(.044h,.061h,.078h)+.52h*sqrt(max(l,.0h))+.68h*tex.rgb;
                return half4(ink,tex.a)*i.color;
            }
            ENDHLSL
        }
    }
}

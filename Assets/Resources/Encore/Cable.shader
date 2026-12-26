Shader "Encore/Cable"
{
    SubShader
    {
        Tags { "Queue"="Transparent-90" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings { float4 positionCS:SV_POSITION; float offset:TEXCOORD0; float fog:TEXCOORD1; };
            Varyings Vert(float4 vertex:POSITION, float2 uv:TEXCOORD0)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(vertex.xyz);
                o.offset = (uv.y - .5) * .48;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                // Pixel footprint intersected with a 3.4 cm cable, including subpixel coverage.
                float pixel = max(fwidth(i.offset), .0001);
                float top = min(.017, i.offset + .5 * pixel);
                float bottom = max(-.017, i.offset - .5 * pixel);
                half coverage = saturate((top - bottom) / pixel);
                return half4(MixFog(half3(.010, .014, .018), i.fog), coverage);
            }
            ENDHLSL
        }
    }
}

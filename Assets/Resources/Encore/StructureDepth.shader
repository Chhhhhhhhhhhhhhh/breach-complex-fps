Shader "Encore/StructureDepth" {
SubShader {
    Tags { "RenderType"="Opaque" "Queue"="Geometry-80" "RenderPipeline"="UniversalPipeline" }
    Pass {
        Name "Structure"
        Tags { "LightMode"="UniversalForwardOnly" }
        ZWrite On ZTest LEqual ColorMask 0 Cull Back
        HLSLPROGRAM
        #pragma target 3.5
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // Keep the world and clip transforms bit-for-bit aligned with World.vert.
        float4 vert(float3 p:POSITION):SV_POSITION {
            float3 w=TransformObjectToWorld(p);
            return TransformWorldToHClip(w);
        }
        half4 frag():SV_Target { return 0; }
        ENDHLSL
    }
}
}

#ifndef ENCORE_SURFACE_NOISE
#define ENCORE_SURFACE_NOISE

TEXTURE2D(_EncoreNoiseLattice);
SAMPLER(sampler_EncoreNoiseLattice);
float _EncoreNoiseStep;

float hash2(float2 p)
{
    float3 q=frac(p.xyx*.1031);
    q+=dot(q,q.yzx+33.33);
    return frac((q.x+q.y)*q.z);
}

// Keep the cubic interpolation on each axis, but let the texture unit
// fetch and blend the four decorrelated corners in one filtered read.
// The procedural branch is also used for editor previews before play.
float value2(float2 p)
{
    float2 g=floor(p),t=p-g;
    t=t*t*(3-2*t);
    // On Windows the R8 lattice is bound before scene load. Avoid inlining
    // four additional hashes for every octave of each solid district shader.
    #if defined(SHADER_API_D3D11) && (defined(_SOLID_RIDGE) || defined(_SOLID_FERRY) || defined(_SOLID_BRIDGE))
    return _EncoreNoiseStep > 0
        ? SAMPLE_TEXTURE2D_LOD(_EncoreNoiseLattice,sampler_EncoreNoiseLattice,.5+(g+t+.5)*_EncoreNoiseStep,0).r
        : .5;
    #else
    float sampleValue=.5;
    [branch] if(_EncoreNoiseStep>0)
    {
        sampleValue=SAMPLE_TEXTURE2D_LOD(_EncoreNoiseLattice,sampler_EncoreNoiseLattice,
                                         .5+(g+t+.5)*_EncoreNoiseStep,0).r;
    }
    else
    {
        sampleValue=lerp(lerp(hash2(g),hash2(g+float2(1,0)),t.x),
                         lerp(hash2(g+float2(0,1)),hash2(g+1),t.x),t.y);
    }
    return sampleValue;
    #endif
}
#endif

#ifndef ENCORE_EXPOSURE
#define ENCORE_EXPOSURE
// Radiance sources are latitude/longitude plates with 18 units of headroom.
// A +Z direction faces the centre of the image before the per-site turn.
float2 lookUV(float3 v,float angle)
{
    return float2(atan2(v.x,v.z)*.159154943+.5+angle,asin(clamp(v.y,-1,1))*.318309886+.5);
}
float3 panorama(float3 v,float angle,float level)
{
    float3 raw=SAMPLE_TEXTURE2D_LOD(_Radiance,sampler_Radiance,lookUV(v,angle),level).rgb;
    return raw*raw*raw*18;
}
float bearing(float code) { return code==9?.041:code==7?.239:.71; }
float3 environmentLight(float3 v,float level,float code)
{
    float3 c=panorama(v,bearing(code),level);
    c*=code==7?float3(.62,.83,1.1):code==9?float3(.976,1,1.02):float3(.698,.769,.96);
    return c;
}
#endif

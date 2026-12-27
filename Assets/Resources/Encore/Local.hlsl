#ifndef ENCORE_LOCAL
#define ENCORE_LOCAL
TEXTURE2D_ARRAY(_EncoreLocalImages);
SAMPLER(sampler_EncoreLocalImages);
int _EncoreLocalCount;
float4 _EncoreLocalCenters[12];
float4 _EncoreLocalSizes[12];
float _EncoreLocalBlend;
// The extra scalar at index 576 contains all bits for out-of-grid points.
// See EncoreLightCells. This grid is independent of the lamp texture.
float4 _EncoreLocalCells[145];
int LightCell(float2 xz)
{
    int2 cell=(int2)floor((xz+96.0)*.125);
    return any(cell<0)||any(cell>=24)?576:cell.y*24+cell.x;
}

float3 localRay(float3 v,float c,float s)
{
    return float3(c*v.x+s*v.z,v.y,-s*v.x+c*v.z);
}

// Six slightly wider faces eliminate a dark border on rough surfaces. They
// are captured looking down +X, -X, +Y, -Y, +Z and -Z in that order.
float3 readLocal(int volume,float3 dir,float level)
{
    float3 a=abs(dir);
    float2 st; int face;
    if(a.x>=max(a.y,a.z)){
        st=float2(dir.x>0?-dir.z:dir.z,dir.y)/a.x;
        face=dir.x>0?0:1;
    }else if(a.y>=a.z){
        st=float2(dir.x,dir.y>0?-dir.z:dir.z)/a.y;
        face=dir.y>0?2:3;
    }else{
        st=float2(dir.z>0?dir.x:-dir.x,dir.y)/max(.00001,a.z);
        face=dir.z>0?4:5;
    }
    float2 uv=.5+st*(.5/1.125);
    float3 c=SAMPLE_TEXTURE2D_ARRAY_LOD(_EncoreLocalImages,sampler_EncoreLocalImages,
        uv,volume*6+face,level).rgb;
    return c*c*c*18;
}

float3 nearbyRoom(float3 p,float3 ray,float roughness,float3 fallback)
{
    if(_EncoreLocalCount==0||roughness>.77)return fallback;
    int best=-1;float match=1.16;
    int cell=LightCell(p.xz);
    uint mask=(uint)_EncoreLocalCells[cell>>2][cell&3];
    // Preserve the exact tie-breaking order of overlapping rooms.
    [loop]while(mask!=0u)
    {
        int i=(int)firstbitlow(mask);
        mask&=mask-1u;
        float4 center=_EncoreLocalCenters[i];
        float4 size=_EncoreLocalSizes[i];
        float3 relative=localRay(p-center.xyz,center.w,size.w);
        float3 fraction=abs(relative)/size.xyz;
        float d=max(fraction.y,max(fraction.x,fraction.z));
        if(d<match){best=i;match=d;}
    }
    if(best<0)return fallback;
    float4 place=_EncoreLocalCenters[best];
    float4 span=_EncoreLocalSizes[best];
    float3 v=localRay(ray,place.w,span.w);
    float3 q=localRay(p-place.xyz,place.w,span.w);
    float3 toEdge=(sign(v)*span.xyz-clamp(q,-span.xyz*.973,span.xyz*.973))/(v+1e-7);
    toEdge+=step(abs(v),.00001)*1000;
    float3 landing=p-place.xyz+ray*min(toEdge.x,min(toEdge.y,toEdge.z));
    float level=clamp(.14+3.63*roughness+8.17*roughness*roughness,0,6.1);
    float3 incident=readLocal(best,landing,level);
    float weight=(1-smoothstep(.82,1.16,match))*(1-smoothstep(.53,.77,roughness));
    return lerp(fallback,incident*1.195,weight*_EncoreLocalBlend);
}
#endif

#ifndef ENCORE_BRDF
#define ENCORE_BRDF

struct SampledSurface
{
    float3 reflectance;
    float2 slope;
    float rough;
    float cavity;
    float height;
};
SampledSurface swatchGrad(int layer,float2 q,float2 dx,float2 dy)
{
    // The 2048px BC7 layers already carry a negative mip bias. Preserve
    // crisp near detail, then temper the bias as the short axis minifies.
    float filterScale=.817+.317*saturate(min(dot(dx,dx),dot(dy,dy))*16384);
    dx*=filterScale;
    dy*=filterScale;
    half4 dr=SAMPLE_TEXTURE2D_ARRAY_GRAD(_SurfaceColour,sampler_SurfaceColour,q,layer,dx,dy);
    half4 nm=SAMPLE_TEXTURE2D_ARRAY_GRAD(_SurfaceRelief,sampler_SurfaceColour,q,layer,dx,dy);
    SampledSurface a;
    a.reflectance=clamp(dr.rgb*4.932,.047,3.473);
    a.slope=nm.xy*2-1;
    a.rough=nm.b; a.cavity=nm.a;a.height=dr.a;
    return a;
}
SampledSurface swatch(int layer,float2 q)
{
    return swatchGrad(layer,q,ddx(q),ddy(q));
}
float grey(float3 c) {return dot(c,float3(.241,.667,.092));}
float3 pigment(SampledSurface a,float chroma)
{
    return lerp(grey(a.reflectance).xxx,a.reflectance,chroma);
}

// The same finite-area GGX specular term illuminates polished steel, wet
// stone and painted sheet metal. Integrate the emitter into the lobe width.
float luminaire(float nv,float nl,float nh,float linearRough,float solidAngle)
{
    float a=linearRough*linearRough;
    float alpha=min(1,a+.54*solidAngle);
    float d=(nh*nh*(alpha*alpha-1)+1);
    float ggx=.31830989*alpha*alpha/max(.0000018,d*d);
    float vis=.5/max(.024,nl*(nv*(1-alpha)+alpha)+nv*(nl*(1-alpha)+alpha));
    return min(ggx*vis*nl,27);
}

float3 nearestLamps(float3 at,float3 n,float3 v,float nv,float3 f0,float rough,float visibility,float quality)
{
    int3 sector=int3(floor((at+float3(96,6,96))*.25));
    if(any(sector<0)||any(sector>=int3(48,8,48)))return 0;
    int2 cell=int2(sector.x*12,sector.y*48+sector.z);
    float3 sum=0;
    [loop]for(int j=0;j<(quality>1.5?6:4);++j)
    {
        float4 lamp=LOAD_TEXTURE2D(_LampField,cell+int2(j*2,0));
        if(lamp.w<=.00001)break;
        float3 l=lamp.xyz-at;
        // Cull back-facing lamps before asking for the second texel.
        float facing=dot(l,n);
        if(facing<=0)continue;
        float4 optic=LOAD_TEXTURE2D(_LampField,cell+int2(j*2+1,0));
        float r2=max(.001,dot(l,l));
        float falloff=1-r2*optic.x;
        if(falloff<=0)continue;
        float inv=rsqrt(r2);
        l*=inv;
        float nl=saturate(facing*inv);
        if(nl<=.0001)continue;
        float3 h=SafeNormalize(v+l);
        float nh=saturate(dot(n,h));
        float vh=saturate(dot(v,h));
        float3 fres=f0+(1-f0)*(Pow4(1-vh)*(1-vh));
        float illum=luminaire(nv,nl,nh,rough,optic.z*inv);
        float3 hue=lerp(float3(.805,.919,1.03),float3(1.077,.545,.212),optic.y);
        float light=lamp.w*falloff*falloff/(r2+.37);
        sum+=hue*fres*(illum*light);
    }
    return min(sum,7.7)*visibility;
}

// Screen differentials convert a rounded bevel profile into an object-space
// change of the surface normal. The edge distances are in metres.
float3 bevelSlope(float3 p,float3 n,float height)
{
    float3 a=ddx(p),b=ddy(p);
    float3 r1=cross(b,n),r2=cross(n,a);
    float det=dot(a,r1);
    return sign(det)*(ddx(height)*r1+ddy(height)*r2)/max(1e-9,abs(det));
}
#endif

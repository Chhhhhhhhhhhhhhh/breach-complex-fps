#ifndef ENCORE_FIELD_BEAM
#define ENCORE_FIELD_BEAM
float4 _LS3Position;
float3 _LS3Forward,_LS3Right,_LS3Up;
TEXTURE2D(_LS3Depth);
SAMPLER(sampler_LS3Depth);
half3 RailBeam(float3 p,half3 n,half3 albedo)
{
    half3 result = half3(0,0,0);
    [branch] if(_LS3Position.w>.5)
    {
        float3 diff=p-_LS3Position.xyz;
        float z=dot(diff,_LS3Forward);
        if(z>=.035 && z<=32)
        {
            float2 local=float2(dot(diff,_LS3Right),dot(diff,_LS3Up))/(.3443*z);
            float radius2=dot(local,local);
            [branch] if(radius2<1.)
            {
                float d=max(.01,length(diff));
                float2 uv=.5+local*(7.0/15.0);
                float depth=32*SAMPLE_TEXTURE2D_LOD(_LS3Depth,sampler_LS3Depth,uv,0).r;
                float visible=1-smoothstep(.13+.015*z,.48+.11*z,d-depth);
                float beam=(.32+.68*exp2(-8*radius2))*(1-smoothstep(.28,1.,radius2));
                half power=(94./(18+dot(diff,diff)))*visible*beam*saturate((32.-d)*.10);
                result=half3(.92,.97,1.)*power*(.041+albedo)*saturate(dot(n,-diff/d));
            }
        }
    }
    return result;
}
#endif

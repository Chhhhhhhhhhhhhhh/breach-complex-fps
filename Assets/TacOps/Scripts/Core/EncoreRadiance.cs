using UnityEngine;

namespace TacOps.Core
{
    // A broad phase for static features, rebuilt only when the map or lighting
    // changes. Match LightCell in Local.hlsl. Each float is an exact 16-bit
    // integer mask, four cells per vector. The final entry covers the horizon.
    internal static class EncoreLightCells
    {
        const int Side=24;
        const float Step=8f;
        const float Extent=Step*.5f+.002f;
        const int Cells=Side*Side;
        static readonly Vector4[] incidents=new Vector4[Cells/4+1];
        static readonly Vector4[] rooms=new Vector4[Cells/4+1];

        static float Center(int index)=>(index+.5f-Side*.5f)*Step;

        public static void SetIncidents(Vector4[] sources,int count)
        {
            for(int cell=0;cell<Cells;cell++)
            {
                float x=Center(cell%Side),z=Center(cell/Side);
                int mask=0;
                for(int i=0;i<count;i++)
                {
                    Vector4 source=sources[i];
                    // The vertical component can only increase squared distance.
                    // Use the same squared radii as World.shader incidentLights.
                    float dx=Mathf.Max(0,Mathf.Abs(x-source.x)-Extent);
                    float dz=Mathf.Max(0,Mathf.Abs(z-source.z)-Extent);
                    float reach=source.w<1.5f?142f:source.w>2.5f?74f:22f;
                    if(dx*dx+dz*dz<=reach)mask|=1<<i;
                }
                incidents[cell>>2][cell&3]=mask;
            }
            incidents[Cells/4].x=(1<<count)-1;
            Shader.SetGlobalVectorArray("_EncoreIncidentCells",incidents);
        }

        public static void SetRooms(Vector4[] centers,Vector4[] sizes,int count)
        {
            for(int cell=0;cell<Cells;cell++)
            {
                float x=Center(cell%Side),z=Center(cell/Side);
                int mask=0;
                for(int i=0;i<count;i++)
                {
                    Vector4 center=centers[i],size=sizes[i];
                    float dx=x-center.x,dz=z-center.z;
                    float c=center.w,s=size.w;
                    // Project the entire cell onto both local axes. Include
                    // the full outer fade (1.16), including rotated volumes.
                    float pad=Extent*(Mathf.Abs(c)+Mathf.Abs(s));
                    if(Mathf.Abs(dx*c+dz*s)<=size.x*1.16f+pad &&
                       Mathf.Abs(dz*c-dx*s)<=size.z*1.16f+pad)
                        mask|=1<<i;
                }
                rooms[cell>>2][cell&3]=mask;
            }
            rooms[Cells/4].x=(1<<count)-1;
            Shader.SetGlobalVectorArray("_EncoreLocalCells",rooms);
        }
    }

    // The face images are captured from the real level in the editor. The
    // player's view only needs one parallax-corrected material lookup.
    public sealed class EncoreRadiance : ScriptableObject
    {
        public const int Capacity=12;
        public const float Overscan=1.125f;
        public Texture2DArray faces;
        public Vector4[] centers;
        public Vector4[] halfSizes;
        static readonly int Count=Shader.PropertyToID("_EncoreLocalCount");
        static readonly int Diffuse=Shader.PropertyToID("_EncoreLocalImages");

        public static void Disable()
        {
            Shader.SetGlobalInt(Count,0);
            Shader.SetGlobalTexture(Diffuse,null);
        }

        public static void Set(int id,int quality,int weather)
        {
            if(quality<1){Disable();return;}
            var light=Resources.Load<EncoreRadiance>("Encore/Site"+id.ToString("00"));
            if(!light||!light.faces||light.centers==null||light.halfSizes==null){Disable();return;}
            int count=light.faces.depth/6;
            if(count<=0||count>Capacity||light.centers.Length<Capacity||light.halfSizes.Length<Capacity)
            {
                Disable();
                return;
            }
            EncoreLightCells.SetRooms(light.centers,light.halfSizes,count);
            // Keep the declared array size stable across level changes.
            Shader.SetGlobalVectorArray("_EncoreLocalCenters",light.centers);
            Shader.SetGlobalVectorArray("_EncoreLocalSizes",light.halfSizes);
            Shader.SetGlobalFloat("_EncoreLocalBlend",weather==0?1f:weather==1&&id==3?.29f:.64f);
            Shader.SetGlobalTexture(Diffuse,light.faces);
            Shader.SetGlobalInt(Count,count);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TacOps.Contracts;

namespace TacOps.Core
{
    // Static set dressing. Kept above playable headroom, no new colliders.
    public sealed class EncoreYard : MonoBehaviour
    {
        readonly List<Vector3> pos = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> indices = new List<int>();
        readonly Color iron = new Color(.027f,.036f,.052f,.5f);
        readonly Color cord = new Color(.008f,.011f,.016f,.5f);
        readonly Color lamp = new Color(1,.61f,.175f,1);
        readonly Color beacon = new Color(1,.032f,.004f,1);
        Material yard, wires;
        readonly List<Material> decks=new(5);
        readonly List<Material> fascia = new List<Material>(4);
        Mesh props, cables;
        public void SetWet(float amount,float rain)
        {
            Shader.SetGlobalVector("_EncoreYardWeather",new Vector4(amount,rain,0,0));
            foreach(var m in decks)
            {
                m.SetFloat("_Wet",amount);
                m.SetFloat("_Rainfall",rain);
            }
        }

        void Awake()
        {
            string scene=gameObject.scene.name;
            bool port=TacOpsMapCatalog.IsHarborDepot(scene), compact=TacOpsMapCatalog.IsKillhouse(scene);
            int map=compact ? 2 : port ? 1 : 0;
            float x=compact ? 25.8f : port ? 18 : 15, z=compact ? 21 : port ? 15 : 12;
            float h=compact ? 4.42f : port ? 6.77f : 6.78f;
            yard=new Material(Resources.Load<Shader>("Encore/Yard"));
            yard.mainTexture=Resources.Load<Texture2D>("Encore/Yard"+map);
            Paving(compact,port,x,z);
            var u=Vector3.up;
            if(port)
            {
                Cladding("PIER_CanopyHeaderBeam_", "PIER_CanopyHazardTrim_", Vector3.right,Vector3.forward,x,z);
                Cladding("PIER_SideCanopyBeam_", "PIER_SideHazardTrim_", Vector3.forward,Vector3.right,z,x);
            }
            foreach(int side in new[]{1,-1})
            {
                Vector3 along=Vector3.right*side, outwards=Vector3.forward*side;
                var corner=along*x+outwards*z+u*h;
                Post(corner,6.7f);
                Post(corner-2*x*along,5.45f);
                // Numbered double-sided roof sign with a steel edge and warm lamps.
                var p=compact ? new Vector3(-x*side,h,0) :
                    new Vector3((port ? 7 : 6)*side,h,(z+.13f)*side);
                var right=compact ? -outwards : -along;
                var front=Vector3.Cross(u,right);
                float span=compact ? 7 : 9;
                p+=Vector3.up*.28f;
                foreach(int k in new[]{-1,1})
                {
                    Vector3 end=p+right*(k*span*.48f);
                    Beam(end-u*.44f,end+u*(span*.25f+.05f),.085f,iron);
                }
                var top=p+u*(span*.25f);
                Beam(p-right*span*.51f,p+right*span*.51f,.085f,iron);
                Beam(top-right*span*.51f,top+right*span*.51f,.115f,iron);
                var half=right*(span*.5f);
                foreach(int k in new[]{-1,1})
                {
                    var o=front*(k*.027f);
                    Quad(p-half*k+o,p+half*k+o,top+half*k+o,top-half*k+o,Color.clear);
                }
                for(int j=-1;j<=1;j++)
                {
                    var cap=top+right*(span*j*.33f)+u*.12f;
                    Beam(cap,cap+front*.38f,.044f,iron);
                    cap+=front*.36f;
                    Beam(cap-right*.41f,cap+right*.41f,.11f,iron);
                    cap-=u*.057f;
                    Beam(cap-right*.35f,cap+right*.35f,.054f,lamp);
                }
                for(int k=-2;k<=2;k++)
                {
                    var strip=corner-outwards*z+outwards*k*(z*.39f)+along*.34f-u*.19f;
                    Beam(strip-outwards*1.1f,strip+outwards*1.1f,.14f,iron);
                    strip+=along*.072f-u*.045f;
                    Beam(strip-outwards*.94f,strip+outwards*.94f,.05f,lamp);
                }
            }
            props=Bake(yard,"Roof signage");
            wires=new Material(Resources.Load<Shader>("Encore/Cable"));
            foreach(int side in new[]{1,-1})
            {
                Vector3 along=Vector3.right*side, outwards=Vector3.forward*side;
                var a=along*x+outwards*z+u*(h+4.65f);
                var b=a-2*x*along;
                Cable(a,b,1.42f);
                Cable(a+u*.41f,b+u*.41f,1.2f);
                Cable(a,a-outwards*2*z,1.9f);
                Cable(a-u*.32f,a-outwards*2*z-u*.32f,2.1f);
            }
            cables=Bake(wires,"Cable runs");
        }

        // Shade the original walkable slabs once. The transparent overlay used
        // to run across the entire yard after all opaque surfaces were lit.
        void Paving(bool range,bool port,float halfWidth,float halfDepth)
        {
            if(!range && !port)return;
            var shader=Resources.Load<Shader>("Encore/Pavement");
            if(!shader || !shader.isSupported)return;
            var floor=GameObject.Find(range ? "Environment_Killhouse/AsphaltCourtyard_Floor" :
                "Architecture_Static_L10/Ground_Slabs_112x112");
            if(!floor)return;
            foreach(var r in floor.GetComponentsInChildren<MeshRenderer>())
            {
                var old=r.sharedMaterial;
                if(!old || !old.HasProperty("_BaseMap") || !old.HasProperty("_BumpMap"))continue;
                var m=new Material(shader){ name=old.name };
                m.SetTexture("_BaseMap",old.GetTexture("_BaseMap"));
                m.SetTexture("_BumpMap",old.GetTexture("_BumpMap"));
                m.SetColor("_BaseColor",old.GetColor("_BaseColor"));
                m.SetVector("_Roof",new Vector4(halfWidth,halfDepth,range?1:0,r.name.Contains("WarehouseFloor")?1:0));
                r.sharedMaterial=m;
                decks.Add(m);
            }
        }

        // The four lintels are 30–36 m long cubes with a single UV tile.
        // Give matching faces a common physical paint scale, plus an actual
        // lower lip and splice plates. No extra collider or per-frame update.
        void Cladding(string beamName,string trimName,Vector3 along,Vector3 front,float half,float depth)
        {
            Material Pair(string label,Vector2 repeats)
            {
                Material shared=null;
                for(int i=0;i<2;i++)
                {
                    var node=GameObject.Find(label+i);
                    if(!node || !node.TryGetComponent<MeshRenderer>(out var r) || !r.sharedMaterial ||
                       !r.sharedMaterial.HasProperty("_BaseMap"))continue;
                    if(!shared)
                    {
                        shared=new Material(r.sharedMaterial);
                        shared.SetTextureScale("_BaseMap",repeats);
                        fascia.Add(shared);
                    }
                    r.sharedMaterial=shared;
                }
                return shared;
            }
            if(!Pair(beamName,new Vector2(half, .40f)))return;
            Pair(trimName,new Vector2(half*.66f,.19f));
            var steel=new Color(.071f,.097f,.126f,.5f);
            var zinc=new Color(.29f,.34f,.39f,.5f);
            for(int sign=-1;sign<=1;sign+=2)
            {
                var face=front*sign;
                var middle=face*(depth+.283f)+Vector3.up*6.45f;
                var end=along*(half+.29f);
                foreach(float y in new[]{-.308f,.332f})
                {
                    var rail=middle+Vector3.up*y;
                    Beam(rail-end,rail+end,.077f,iron);
                    Beam(rail-end+Vector3.up*.043f,rail+end+Vector3.up*.043f,.032f,steel);
                }
                int count=Mathf.RoundToInt(half/3);
                for(int j=-count+1;j<count;j++)
                {
                    var seam=middle+along*(j*3)+face*.012f;
                    Beam(seam-Vector3.up*.28f,seam+Vector3.up*.3f,.102f,steel);
                    for(int k=-1;k<=1;k+=2)
                    {
                        var stud=seam+Vector3.up*(k*.212f)+face*.064f;
                        Quad(stud-along*.022f-Vector3.up*.022f,stud+along*.022f-Vector3.up*.022f,
                             stud+along*.022f+Vector3.up*.022f,stud-along*.022f+Vector3.up*.022f,zinc);
                    }
                }
            }
        }

        void Post(Vector3 p,float h)
        {
            Vector3 end=p+Vector3.up*h;
            Beam(p-Vector3.up*.4f,end,.104f,iron);
            Beam(end,end+Vector3.up*.17f,.136f,beacon);
            var arm=p+Vector3.up*4.43f;
            Beam(arm-Vector3.right*.46f,arm+Vector3.right*.46f,.1f,iron);
            Beam(arm-Vector3.forward*.46f,arm+Vector3.forward*.46f,.1f,iron);
            Beam(arm,arm+Vector3.right*.31f+Vector3.up*.68f,.055f,cord);
        }

        void Cable(Vector3 a,Vector3 b,float sag)
        {
            Vector3 last=a;
            for (int i=1;i<=24;i++)
            {
                float t=i/24f;
                var p=Vector3.Lerp(a,b,t)-Vector3.up*(4*sag*t*(1-t));
                var lift=Vector3.up*.24f;
                Quad(last-lift,p-lift,p+lift,last+lift,cord);
                last=p;
            }
        }

        void Beam(Vector3 a,Vector3 b,float width,Color color)
        {
            Vector3 dir=(b-a).normalized;
            var x=Vector3.Cross(dir,Mathf.Abs(dir.y)>.85f?Vector3.right:Vector3.up).normalized*(width*.5f);
            var y=Vector3.Cross(dir,x);
            Quad(a+x+y,b+x+y,b-x+y,a-x+y,color);Quad(a+x-y,b+x-y,b-x-y,a-x-y,color);
            Quad(a+x+y,b+x+y,b+x-y,a+x-y,color);Quad(a-x+y,b-x+y,b-x-y,a-x-y,color);
        }

        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color)
        {
            int n=pos.Count;
            pos.Add(a);pos.Add(b);pos.Add(c);pos.Add(d);
            for(int i=0;i<4;i++) colors.Add(color);
            uv.Add(Vector2.zero);uv.Add(Vector2.right);uv.Add(Vector2.one);uv.Add(Vector2.up);
            indices.Add(n);indices.Add(n+1);indices.Add(n+2);
            indices.Add(n);indices.Add(n+2);indices.Add(n+3);
        }

        Mesh Bake(Material mat,string label)
        {
            var mesh=new Mesh {name=label};
            mesh.SetVertices(pos);mesh.SetColors(colors);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);
            var go=new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(transform,true);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
            var r=go.GetComponent<MeshRenderer>();
            r.sharedMaterial=mat; r.shadowCastingMode=ShadowCastingMode.Off; r.receiveShadows=false;
            pos.Clear();uv.Clear();colors.Clear();indices.Clear();
            return mesh;
        }

        void OnDestroy()
        {
            foreach(var m in fascia)if(m)Destroy(m);
            if(yard) Destroy(yard);
            foreach(var m in decks) if(m) Destroy(m);
            if(props) Destroy(props);
            if(wires) Destroy(wires);
            if(cables) Destroy(cables);
        }
    }
}

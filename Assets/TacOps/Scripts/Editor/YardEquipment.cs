using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TacOps.Editor
{
    // Local-space parts for the two yards. These meshes are made once per
    // source model during a player build and shared by all its instances.
    internal sealed partial class YardEquipment
    {
        const int Enamel=0, Rubber=1, Steel=2, Lens=3, Canvas=4, Screen=5, Stone=6, Grille=7;
        const int Black=0x252831, Tire=0x242429, Rim=0x505761, Bolt=0x9b9c99,
            Ochre=0xd49721, Caution=0xf0af2e, Grey=0x737981, Rust=0x78533b, Olive=0x505a43;
        static readonly Vector3 X=Vector3.right, Y=Vector3.up, Z=Vector3.forward;
        static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        readonly List<Vector3> points=new();
        readonly List<Vector3> normals=new();
        readonly List<Vector4> attributes=new();
        readonly List<Color32> colours=new();
        readonly List<int> faces=new();
        readonly bool close;
        readonly System.Random rng=new(71);
        float Rand(float min,float max)=>Mathf.Lerp(min,max,(float)rng.NextDouble());
        YardEquipment(bool full){close=full;}

        int Vertex(Vector3 p, Vector3 normal, int dye, int family, float u, float v, float ao=1)
        {
            points.Add(p);
            colours.Add(new Color32((byte)(dye>>16),(byte)(dye>>8),(byte)dye,255));
            normals.Add(normal);
            attributes.Add(new Vector4(u,v,family,ao));
            return points.Count-1;
        }
        void Tri(int a,int b,int c,bool flip=false)
        {
            faces.Add(a);faces.Add(flip?c:b);faces.Add(flip?b:c);
        }
        void Pair(int a,int b,int c,int d,Vector3 n)
        {
            bool flip=Vector3.Dot(Vector3.Cross(points[b]-points[a],points[c]-points[a]),n)<0;
            Tri(a,b,c,flip);Tri(a,c,d,flip);
        }
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 n,int colour,int type=Enamel)
        {
            Pair(Vertex(a,n,colour,type,0,0),Vertex(b,n,colour,type,1,0),
                Vertex(c,n,colour,type,1,1),Vertex(d,n,colour,type,0,1),n);
        }
        void Panel(Vector3 p,Vector3 u,Vector3 v,Vector3 n,int col,int type=Enamel)
        {
            u*=.5f;v*=.5f;
            Quad(p-u-v,p+u-v,p+u+v,p-u+v,n,col,type);
        }
        void Box(Vector3 p,Vector3 span,int col,int type=Enamel,Quaternion? turn=null)
        {
            var q=turn??Quaternion.identity;
            var x=q*X*span.x;var y=q*Y*span.y;var z=q*Z*span.z;
            for(int i=-1;i<=1;i+=2)
            {
                Panel(p+i*.5f*x,z,y,q*X*i,col,type);
                Panel(p+i*.5f*y,x,z,q*Y*i,col,type);
                Panel(p+i*.5f*z,x,y,q*Z*i,col,type);
            }
        }
        void Shaft(Vector3 a,Vector3 b,float radius,int col,int type=Steel,int count=8,bool caps=true)
        {
            var axis=(b-a).normalized;
            var u=Vector3.Cross(axis,Mathf.Abs(axis.y)<.92f?Y:X).normalized;
            var v=Vector3.Cross(axis,u);
            int slot=points.Count;
            for(int i=0;i<count;i++)
            {
                float t=2*Mathf.PI*i/count;
                var n=u*Mathf.Cos(t)+v*Mathf.Sin(t);
                Vertex(a+n*radius,n,col,type,0,t);
                Vertex(b+n*radius,n,col,type,1,t);
            }
            for(int i=0;i<count;i++)
            {
                int j=slot+i*2,k=slot+((i+1)%count)*2;
                Pair(j,k,k+1,j+1,normals[j]);
            }
            if(!caps)return;
            for(int side=0;side<=1;side++)
            {
                int first=points.Count;
                for(int i=0;i<count;i++)
                    Vertex(points[slot+i*2+side],axis*(side==0?-1:1),col,type,.5f,.5f);
                for(int i=1;i<count-1;i++)Tri(first,first+i,first+i+1,side==0);
            }
        }
        Mesh Bake(string name)
        {
            var m=new Mesh {name=name,indexFormat=points.Count>65534?IndexFormat.UInt32:IndexFormat.UInt16};
            m.SetVertices(points);m.SetNormals(normals);
            m.SetUVs(0,attributes);m.SetColors(colours);
            m.SetTriangles(faces,0);
            if(m.vertexCount==0 || !(m.bounds.size.sqrMagnitude>0 && m.bounds.size.sqrMagnitude<130f))
                throw new InvalidOperationException("Invalid equipment bounds "+name);
            MeshUtility.Optimize(m);
            m.UploadMeshData(true);
            return m;
        }

        static Mesh Make(string model,bool full)
        {
            var build=new YardEquipment(full);
            switch(model)
            {
                case "HD_Forklift": build.Loader(); break;
                case "HD_TacticalTruck": build.Truck(); break;
                case "HD_HescoBarrier": build.Gabions(); break;
                default:throw new ArgumentException(model);
            }
            return build.Bake(model+(full?" fittings":" profile"));
        }

        internal static void Fit(Scene scene)
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Resources/Encore/Equipment.shader");
            if(!shader)throw new InvalidOperationException("Missing equipment shader");
            var paint=new Material(shader){name="Painted equipment"};
            var cloth=new Material(shader){name="Mat_HD_HescoFabric"};
            var parts=new Dictionary<string,(Mesh near,Mesh far)>();
            var enamel=new Dictionary<Material,Material>();
            int instances=0;
            foreach(var root in scene.GetRootGameObjects())
            {
                if(root.name!="Architecture_Static_L10" && root.name!="Harbor_FreightRoutes")continue;
                foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
                {
                    if(!filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var original) ||
                       !original.enabled || original.GetComponentInParent<LODGroup>())continue;
                    string id=filter.sharedMesh.name;
                    if(id!="HD_Forklift" && id!="HD_TacticalTruck" && id!="HD_HescoBarrier") continue;
                    if(!parts.TryGetValue(id,out var pair)) parts.Add(id,pair=(Make(id,true),Make(id,false)));
                    var mat=id=="HD_HescoBarrier"?cloth:paint;
                    if(id=="HD_Forklift")
                    {
                        var slots=original.sharedMaterials;
                        for(int i=0;i<slots.Length;i++)
                        {
                            var source=slots[i];
                            if(!source || source.name!="Mat_HD_SafetyYellow")continue;
                            if(!enamel.TryGetValue(source,out var panel))
                            {
                                panel=new Material(source){name=source.name};
                                panel.SetColor("_BaseColor",new Color(.934f,.745f,.615f,1));
                                panel.SetFloat("_Metallic",.48f);
                                panel.SetFloat("_Smoothness",.69f);
                                enamel.Add(source,panel);
                            }
                            slots[i]=panel;
                        }
                        original.sharedMaterials=slots;
                    }
                    Renderer Part(Mesh mesh)
                    {
                        var go=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer)) {layer=filter.gameObject.layer};
                        go.transform.SetParent(filter.transform,false);
                        go.GetComponent<MeshFilter>().sharedMesh=mesh;
                        var r=go.GetComponent<MeshRenderer>();
                        r.sharedMaterial=mat;
                        r.lightProbeUsage=LightProbeUsage.Off;
                        r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                        r.shadowCastingMode=ShadowCastingMode.Off;
                        r.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
                        return r;
                    }
                    // All contact geometry remains on the original transform.
                    // The build already assigned its opaque shadow to the yard cell.
                    if(id=="HD_HescoBarrier")original.enabled=false;
                    var lod=filter.gameObject.AddComponent<LODGroup>();
                    lod.SetLODs(new[]{
                        new LOD(id=="HD_TacticalTruck"?.31f:.156f,new[]{Part(pair.near)}),
                        new LOD(0f,new[]{Part(pair.far)})
                    });
                    lod.localReferencePoint=filter.sharedMesh.bounds.center;
                    lod.size=id=="HD_TacticalTruck"?6.93f:id=="HD_Forklift"?3.23f:4;
                    instances++;
                }
            }
            foreach(var pair in parts)
                Debug.Log($"[Fittings] {pair.Key} {pair.Value.near.GetIndexCount(0)/3} / {pair.Value.far.GetIndexCount(0)/3}");
            Debug.Log($"[Fittings] {instances} placements in {scene.name}");
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TacOps.Editor
{
    // Glass shells in the street mesh can straddle two spatial batches. Work in
    // world space and only detach a complete closed shell with the known profile.
    // Gameplay meshes and the independent shadow hulls are never rewritten.
    internal static class VehicleCabins
    {
        sealed class Sheet
        {
            public MeshFilter filter;
            public int[] indices;
            public HashSet<int> detached=new();
        }
        readonly struct Face
        {
            public readonly Sheet sheet;
            public readonly int offset;
            public readonly int a,b,c;
            public readonly Vector3 na,nb,nc;
            public Face(Sheet s,int index,int x,int y,int z,Vector3 u,Vector3 v,Vector3 w)
            {sheet=s;offset=index;a=x;b=y;c=z;na=u;nb=v;nc=w;}
        }

        static bool Identify(List<Vector3> p,out Vector3 origin,out Quaternion rotation,out bool tall)
        {
            origin=Vector3.zero;rotation=Quaternion.identity;tall=false;
            if(p.Count!=204)return false;
            Vector3 mean=Vector3.zero;
            foreach(var v in p)mean+=v;
            mean/=p.Count;
            Vector3 Axis(Vector3 d,Vector3 exclude)
            {
                for(int pass=0;pass<14;pass++)
                {
                    Vector3 sum=Vector3.zero;
                    foreach(var v in p)sum+=(v-mean)*Vector3.Dot(d,v-mean);
                    d=Vector3.ProjectOnPlane(sum,exclude).normalized;
                }
                return d;
            }
            Vector3 f=Axis(p[0]-mean,Vector3.zero);
            Vector3 right=Axis(Vector3.Cross(Vector3.up,f),f);
            Vector3 up=Vector3.Cross(f,right);
            if(up.y<.86f)return false;
            p.Sort((a,b)=>Vector3.Dot(a,up).CompareTo(Vector3.Dot(b,up)));
            // The four outermost corners on the lowest ring give an exact
            // vehicle frame even on the sloping flyover.
            var ring=p.GetRange(0,34);
            ring.Sort((a,b)=>Vector3.Dot(a,right).CompareTo(Vector3.Dot(b,right)));
            var l=(ring[0]+ring[1])*.5f;
            var r=(ring[32]+ring[33])*.5f;
            if(Mathf.Abs(Vector3.Distance(l,r)-1.90f)>.01f)return false;
            origin=(l+r)*.5f;
            var front=ring[0]-ring[1];
            if(front.magnitude<2.9f||front.magnitude>3.38f)return false;
            up=Vector3.Cross(front,r-l).normalized;
            if(up.y<0)up=-up;
            if(up.y<.89f)return false;
            Vector3 upper=Vector3.zero;
            for(int j=0;j<p.Count;j++)upper+=p[j]-origin;
            if(Vector3.Dot(upper,front)>0)front=-front;
            rotation=Quaternion.LookRotation(front,up);
            tall=front.sqrMagnitude>9.8f;
            return true;
        }

        internal static void Install(Scene scene)
        {
            Shader glazing=Resources.Load<Shader>("Encore/Windscreen");
            Shader trim=Resources.Load<Shader>("Encore/Saloon");
            if(!glazing||!trim)return;
            var faces=new List<Face>();
            var points=new List<Vector3>();
            var ids=new Dictionary<Vector3Int,int>();
            var links=new List<int>();
            var sheets=new List<Sheet>();
            int At(Vector3 p)
            {
                var key=Vector3Int.RoundToInt(p*2000f);
                if(ids.TryGetValue(key,out int id))return id;
                id=points.Count;
                ids.Add(key,id);points.Add(p);links.Add(id);
                return id;
            }
            int Root(int n)
            {
                while(links[n]!=n) {links[n]=links[links[n]];n=links[n];}
                return n;
            }
            Material street=null;
            foreach(var root in scene.GetRootGameObjects())
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if(!r.enabled || r.shadowCastingMode==ShadowCastingMode.ShadowsOnly ||
                    !r.name.StartsWith("Section ",StringComparison.Ordinal) ||
                    !r.sharedMaterial || r.sharedMaterial.shader.name!="Encore/World" ||
                    r.sharedMaterial.GetFloat("_Finish")!=0 ||
                    !r.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh || mf.sharedMesh.subMeshCount!=1)continue;
                var mesh=mf.sharedMesh;
                var colours=mesh.colors32;
                static bool Clear(Color32 c)=>c.a==29 && c.r==30 && c.g==55 && c.b==67;
                if(!Array.Exists(colours,Clear))continue;
                if(!street)street=r.sharedMaterial;
                var sheet=new Sheet{filter=mf,indices=mesh.triangles};
                sheets.Add(sheet);
                var pos=mesh.vertices;var normals=mesh.normals;var t=sheet.indices;
                var frame=r.localToWorldMatrix;
                for(int j=0;j<t.Length;j+=3)
                {
                    int x=t[j],y=t[j+1],z=t[j+2];
                    if(!Clear(colours[x])||!Clear(colours[y])||!Clear(colours[z]))continue;
                    int a=At(frame.MultiplyPoint3x4(pos[x])),b=At(frame.MultiplyPoint3x4(pos[y])),c=At(frame.MultiplyPoint3x4(pos[z]));
                    links[Root(b)]=Root(a);links[Root(c)]=Root(a);
                    faces.Add(new Face(sheet,j,a,b,c,frame.MultiplyVector(normals[x]),frame.MultiplyVector(normals[y]),frame.MultiplyVector(normals[z])));
                }
            }
            if(!street)return;
            var cars=new Dictionary<int,List<Face>>();
            foreach(var t in faces)
            {
                int key=Root(t.a);
                if(!cars.TryGetValue(key,out var list))cars.Add(key,list=new());
                list.Add(t);
            }
            var outer=new Material(glazing){name="Laminated windscreens"};
            outer.SetTexture("_Radiance",street.GetTexture("_Radiance"));
            var inner=new Material(trim){name="Driver compartments"};
            var interiors=new Dictionary<bool,Mesh>();
            int count=0;
            foreach(var car in cars)
            {
                var tris=car.Value;
                if(tris.Count!=404)continue;
                var vertices=new HashSet<int>();
                foreach(var t in tris){vertices.Add(t.a);vertices.Add(t.b);vertices.Add(t.c);}
                var samples=new List<Vector3>();
                foreach(int id in vertices)samples.Add(points[id]);
                if(!Identify(samples,out var centre,out var turn,out bool tall))continue;
                var inv=Quaternion.Inverse(turn);
                var vertex=new List<Vector3>();var normal=new List<Vector3>();var indices=new List<int>();
                foreach(var t in tris)
                {
                    t.sheet.detached.Add(t.offset);
                    void Corner(int id,Vector3 n)
                    {
                        indices.Add(vertex.Count);
                        vertex.Add(inv*(points[id]-centre));
                        normal.Add((inv*n).normalized);
                    }
                    Corner(t.a,t.na);Corner(t.b,t.nb);Corner(t.c,t.nc);
                }
                var glass=new Mesh {name="Laminated glass"};
                glass.SetVertices(vertex);glass.SetNormals(normal);glass.SetTriangles(indices,0);
                glass.UploadMeshData(true);
                if(!interiors.TryGetValue(tall,out var detail))
                {
                    detail=YardEquipment.Cabin(vertex,normal,tall);
                    interiors.Add(tall,detail);
                }
                var pivot=new GameObject("Passenger compartment "+(++count));
                SceneManager.MoveGameObjectToScene(pivot,scene);
                pivot.transform.SetPositionAndRotation(centre,turn);
                void Attach(Mesh mesh,Material finish)
                {
                    var go=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer)){layer=tris[0].sheet.filter.gameObject.layer};
                    go.transform.SetParent(pivot.transform,false);
                    go.GetComponent<MeshFilter>().sharedMesh=mesh;
                    var r=go.GetComponent<MeshRenderer>();
                    r.sharedMaterial=finish;
                    r.shadowCastingMode=ShadowCastingMode.Off;
                    r.receiveShadows=false;
                    r.lightProbeUsage=LightProbeUsage.Off;
                    r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                    r.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
                }
                Attach(detail,inner);Attach(glass,outer);
            }
            foreach(var s in sheets)
            {
                if(s.detached.Count==0)continue;
                var copy=UnityEngine.Object.Instantiate(s.filter.sharedMesh);
                copy.name=s.filter.sharedMesh.name;
                var source=s.indices;
                var kept=new List<int>(source.Length-s.detached.Count*3);
                for(int j=0;j<source.Length;j+=3)
                    if(!s.detached.Contains(j)){kept.Add(source[j]);kept.Add(source[j+1]);kept.Add(source[j+2]);}
                copy.SetTriangles(kept,0,false);
                copy.UploadMeshData(true);
                s.filter.sharedMesh=copy;
            }
            Debug.Log($"[MotorPool] {count} enclosed vehicle interiors, {interiors.Count} shared cockpit meshes");
        }
    }
}

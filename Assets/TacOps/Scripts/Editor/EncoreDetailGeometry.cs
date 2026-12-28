using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TacOps.Editor
{
    // Rebuild only isolated, closed rectangular steel parts in the harbour kit.
    // The source meshes retain their submeshes, atlas charts and object bounds.
    // This runs on FBX import, never in the player or on physics geometry.
    public sealed class EncoreDetailGeometry : AssetPostprocessor
    {
        const string Folder = "Assets/TacOps/Models/HarborDepot/";
        // Largest dimension (m), shoulder radius (m), original FBX triangles.
        static readonly Dictionary<string,(float span,float radius,int triangles)> Kit = new()
        {
            ["HD_Forklift"] = (3.226f, .012f, 3404),
            ["HD_TacticalTruck"] = (6.925f, .013f, 6156),
            ["HD_GeneratorUnit"] = (2.825f, .011f, 1744),
            ["HD_CargoContainer_Weathered"] = (6.068f, .011f, 1814),
            ["HD_HescoBarrier"] = (4f, .0055f, 1362),
            ["HD_CableSpool_Stack"] = (2.498f, .006f, 1192)
        };

        public static void Reimport()
        {
            int total=0,parts=0;
            foreach(var pair in Kit)
            {
                string path=Folder+pair.Key+".fbx";
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var mesh=AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<MeshFilter>(true).sharedMesh;
                int count=0;
                for(int i=0;i<mesh.subMeshCount;i++) count+=(int)mesh.GetIndexCount(i)/3;
                int delta=count-pair.Value.triangles;
                Debug.Log($"[Detail] {pair.Key}  {pair.Value.triangles} -> {count} triangles; {delta/32} formed parts, {mesh.subMeshCount} submeshes");
                total+=delta;
                parts+=delta/32;
            }
            Debug.Log($"[Detail] {Kit.Count} assets, {parts} parts; +{total} triangles across unique meshes.");
        }

        void OnPostprocessModel(GameObject model)
        {
            if(!assetPath.StartsWith(Folder,StringComparison.Ordinal) ||
                !Kit.TryGetValue(System.IO.Path.GetFileNameWithoutExtension(assetPath),out var profile))return;

            foreach(var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=filter.sharedMesh;
                if(!mesh || mesh.blendShapeCount!=0 || mesh.HasVertexAttribute(VertexAttribute.TexCoord2) ||
                    mesh.HasVertexAttribute(VertexAttribute.BlendWeight) || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0))continue;
                var size=mesh.bounds.size;
                float scale=Mathf.Max(size.x,Mathf.Max(size.y,size.z))/profile.span;
                new Forming(mesh,scale,profile.radius).Apply(mesh);
            }
        }

        sealed class Forming
        {
            readonly List<Vector3> p,n;
            readonly List<Vector4> t;
            readonly List<Vector2> uv,light;
            readonly List<Color> color;
            readonly float units,limit;
            // Source corner for each of the three projection planes at a box corner.
            readonly int[,] from=new int[8,3], inset=new int[8,3];
            readonly Vector3[] corner=new Vector3[8];
            float radius;
            int parts;

            public Forming(Mesh mesh,float scale,float maxRadius)
            {
                p=new(mesh.vertices);n=new(mesh.normals);t=new(mesh.tangents);
                uv=new(mesh.uv);light=new(mesh.uv2);color=new(mesh.colors);
                units=scale;limit=maxRadius*scale;
            }

            public void Apply(Mesh mesh)
            {
                if(p.Count!=n.Count || p.Count!=uv.Count || units<=0)return;
                var bounds=mesh.bounds;
                var indices=new List<int>[mesh.subMeshCount];
                for(int i=0;i<indices.Length;i++)
                {
                    if(mesh.GetTopology(i)!=MeshTopology.Triangles)return;
                    indices[i]=Shape(mesh.GetTriangles(i));
                }
                if(parts==0 || p.Count>65534)return;
                // Discard source corners that were replaced by the new patches.
                // Remap all channels together without merging coincident seams.
                var remap=new int[p.Count];
                foreach(var group in indices)foreach(int index in group)remap[index]=1;
                int kept=0;
                for(int i=0;i<p.Count;i++)remap[i]=remap[i]!=0?kept++:-1;
                foreach(var group in indices)for(int j=0;j<group.Count;j++)group[j]=remap[group[j]];
                void Pack<T>(List<T> source)
                {
                    if(source.Count==0)return;
                    int head=0;
                    for(int i=0;i<source.Count;i++)
                        if(remap[i]>=0)source[head++]=source[i];
                    source.RemoveRange(head,source.Count-head);
                }
                Pack(p);Pack(n);Pack(t);Pack(uv);Pack(light);Pack(color);
                mesh.SetVertices(p);mesh.SetNormals(n);
                if(t.Count!=0)mesh.SetTangents(t);
                mesh.SetUVs(0,uv);
                if(light.Count!=0)mesh.SetUVs(1,light);
                if(color.Count!=0)mesh.SetColors(color);
                for(int i=0;i<indices.Length;i++)mesh.SetTriangles(indices[i],i,false);
                mesh.bounds=bounds;
            }

            List<int> Shape(int[] triangles)
            {
                // Weld positions only for topology discovery. Authored UV/normal
                // splits remain independent, including at hard material seams.
                var node=new Dictionary<Vector3,int>();
                int[] roots=new int[triangles.Length/3];
                int Root(int i)
                {
                    while(roots[i]!=i) { roots[i]=roots[roots[i]];i=roots[i]; }
                    return i;
                }
                for(int i=0;i<roots.Length;i++)
                {
                    roots[i]=i;
                    for(int j=3*i;j<3*i+3;j++)
                    {
                        Vector3 point=p[triangles[j]];
                        if(node.TryGetValue(point,out var other))roots[Root(other)]=i;
                        else node.Add(point,i);
                    }
                }
                var shells=new Dictionary<int,List<int>>();
                for(int i=0;i<roots.Length;i++)
                {
                    int key=Root(i);
                    if(!shells.TryGetValue(key,out var shell))shells[key]=shell=new List<int>(36);
                    for(int j=3*i;j<3*i+3;j++)shell.Add(triangles[j]);
                }
                var result=new List<int>(triangles.Length);
                foreach(var shell in shells.Values)
                {
                    if(shell.Count==36 && FindBox(shell)) { Form(result);parts++; }
                    else result.AddRange(shell);
                }
                return result;
            }

            bool FindBox(List<int> shell)
            {
                var b=new Bounds(p[shell[0]],Vector3.zero);
                foreach(int j in shell)b.Encapsulate(p[j]);
                float width=Mathf.Min(b.size.x,Mathf.Min(b.size.y,b.size.z));
                float length=Mathf.Max(b.size.x,Mathf.Max(b.size.y,b.size.z));
                // Leave painted markings, paper-thin panels and small fasteners alone.
                if(width<(limit>.01f*units ? .028f : .013f)*units || length<.133f*units)return false;
                radius=Mathf.Min(limit,width*.246f);
                for(int c=0;c<8;c++)for(int a=0;a<3;a++)from[c,a]=-1;
                for(int i=0;i<shell.Count;i+=3)
                {
                    Vector3 v=p[shell[i]];
                    var normal=Vector3.Cross(p[shell[i+1]]-v,p[shell[i+2]]-v).normalized;
                    int axis=Mathf.Abs(normal.x)>.99999f?0:Mathf.Abs(normal.y)>.99999f?1:2;
                    if(Mathf.Abs(normal[axis])<.99999f)return false;
                    for(int j=i;j<i+3;j++)
                    {
                        int index=shell[j], c=0;
                        Vector3 point=p[index];
                        for(int a=0;a<3;a++)
                        {
                            if(Mathf.Abs(point[a]-b.max[a])<units*.00001f)c|=1<<a;
                            else if(Mathf.Abs(point[a]-b.min[a])>=units*.00001f)return false;
                        }
                        if(Sign(c,axis)*normal[axis]<.99999f)return false;
                        int prev=from[c,axis];
                        if(prev>=0 && (uv[prev]!=uv[index] || light.Count!=0 && light[prev]!=light[index]))return false;
                        from[c,axis]=index;corner[c]=point;
                    }
                }
                for(int c=0;c<8;c++)for(int a=0;a<3;a++)if(from[c,a]<0)return false;
                return true;
            }

            static int Sign(int c,int axis)=>(c&(1<<axis))!=0?1:-1;
            static Vector3 Dir(int c,int axis)
            {
                Vector3 v=Vector3.zero;
                v[axis]=Sign(c,axis);
                return v;
            }

            // Project the rolled edge onto its own original UV chart, never
            // across two islands. Keep the UV2 lightmap footprint within it.
            int Vertex(int c,int chart,int face)
            {
                int i=from[c,chart], a=(chart+1)%3, b=(chart+2)%3;
                int ca=c^(1<<a),cb=c^(1<<b),cab=ca^(1<<b);
                float u=face==a?0:radius/Mathf.Abs(corner[c][a]-corner[ca][a]);
                float v=face==b?0:radius/Mathf.Abs(corner[c][b]-corner[cb][b]);
                Vector2 Map(List<Vector2> field)=>Vector2.Lerp(
                    Vector2.Lerp(field[i],field[from[ca,chart]],u),
                    Vector2.Lerp(field[from[cb,chart]],field[from[cab,chart]],u),v);
                int dst=p.Count;
                var normal=Dir(c,face);
                p.Add(corner[c]-radius*(Dir(c,(face+1)%3)+Dir(c,(face+2)%3)));
                n.Add(normal);uv.Add(Map(uv));
                if(light.Count!=0)light.Add(Map(light));
                if(color.Count!=0)color.Add(color[i]);
                if(t.Count!=0)
                {
                    var tangent=t[i];
                    Vector3 rotated=Quaternion.FromToRotation(Dir(c,chart),normal)*(Vector3)tangent;
                    t.Add(new Vector4(rotated.x,rotated.y,rotated.z,tangent.w));
                }
                return dst;
            }

            void Form(List<int> dst)
            {
                void Tri(int a,int b,int c)
                {
                    if(Vector3.Dot(Vector3.Cross(p[b]-p[a],p[c]-p[a]),n[a]+n[b]+n[c])<0)
                        (b,c)=(c,b);
                    dst.Add(a);dst.Add(b);dst.Add(c);
                }
                void Quad(int a,int b,int c,int d) { Tri(a,b,c);Tri(a,c,d); }

                for(int c=0;c<8;c++)for(int a=0;a<3;a++)inset[c,a]=Vertex(c,a,a);
                for(int a=0;a<3;a++)
                {
                    int b=(a+1)%3,d=(a+2)%3;
                    for(int side=0;side<=1;side++)
                    {
                        int c=side<<a,cb=c^(1<<b),cd=c^(1<<d);
                        Quad(inset[c,a],inset[cb,a],inset[cb^(1<<d),a],inset[cd,a]);
                    }
                    for(int c=0;c<8;c++)
                    {
                        if((c&(1<<d))!=0)continue;
                        int cd=c^(1<<d);
                        Quad(inset[c,a],inset[cd,a],Vertex(cd,a,b),Vertex(c,a,b));
                    }
                }
                for(int c=0;c<8;c++)Tri(inset[c,0],Vertex(c,0,1),Vertex(c,0,2));
            }
        }
    }
}

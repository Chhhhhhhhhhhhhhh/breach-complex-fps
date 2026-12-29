using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TacOps.Editor
{
    // Only for opaque shadow casters. The main pass, collision, GI UV charts,
    // glass and alpha-tested surfaces never consume this simplified mesh.
    internal static class EncoreCasterGeometry
    {
        // Compare projected area along all three axes. A thin vertical wall
        // must not disappear just because the same cell has a very large roof.
        static Vector3 Coverage(List<Vector3> points, int[] triangles)
        {
            double x=0, y=0, z=0;
            for (int i=0; i<triangles.Length; i+=3)
            {
                var a=points[triangles[i]];
                var normal=Vector3.Cross(points[triangles[i+1]]-a, points[triangles[i+2]]-a);
                x+=Mathf.Abs(normal.x);
                y+=Mathf.Abs(normal.y);
                z+=Mathf.Abs(normal.z);
            }
            return new Vector3((float)x, (float)y, (float)z);
        }

        static bool Fits(Vector3 original, Vector3 reduced)
        {
            for (int i=0;i<3;i++)
                if (Mathf.Abs(reduced[i]-original[i])>.032f*original[i]+.001f) return false;
            return true;
        }

        // District cells contain thousands of small disconnected brackets.
        // Collapsing a whole section with the FBX simplifier can remove long
        // thin silhouettes. Pin the largest faces and cluster only short edges.
        static int[] Cluster(List<Vector3> points, int[] input)
        {
            var weight=new float[points.Count];
            for(int i=0;i<input.Length;i+=3)
            {
                int a=input[i],b=input[i+1],c=input[i+2];
                float face=Vector3.Cross(points[b]-points[a],points[c]-points[a]).sqrMagnitude;
                weight[a]=Mathf.Max(weight[a],face);
                weight[b]=Mathf.Max(weight[b],face);
                weight[c]=Mathf.Max(weight[c],face);
            }
            var coverage=Coverage(points,input);
            var parent=new int[points.Count];
            int Root(int v)
            {
                while(parent[v]!=v)
                {
                    parent[v]=parent[parent[v]];
                    v=parent[v];
                }
                return v;
            }
            for(float radius=.045f;radius>.018f;radius*=.62f)
            {
                // Group edges, never vertices from two neighbouring props.
                // If an entire rail is thinner than the clustering radius,
                // the coverage test below selects a finer solution.
                for(int j=0;j<points.Count;j++) parent[j]=j;
                float sq=radius*radius;
                var cells=new Vector3Int[points.Count];
                for(int j=0;j<points.Count;j++) cells[j]=Vector3Int.RoundToInt(points[j]/radius);
                void Join(int a,int b)
                {
                    if (cells[a]!=cells[b]) return;
                    a=Root(a); b=Root(b);
                    if (a==b || (points[a]-points[b]).sqrMagnitude>sq ||
                        Mathf.Min(weight[a],weight[b])>.012f) return;
                    if (weight[b]>weight[a]) parent[a]=b;
                    else parent[b]=a;
                }
                for(int i=0;i<input.Length;i+=3)
                {
                    int a=input[i],b=input[i+1],c=input[i+2];
                    Join(a,b); Join(b,c); Join(c,a);
                }
                var result=new List<int>(input.Length);
                for (int i=0;i<input.Length;i+=3)
                {
                    int a=Root(input[i]),b=Root(input[i+1]),c=Root(input[i+2]);
                    if(a==b || b==c || c==a)continue;
                    result.Add(a);result.Add(b);result.Add(c);
                }
                if(result.Count>=input.Length*.94f)return input;
                var reduced=result.ToArray();
                if(Fits(coverage,Coverage(points,reduced)))return reduced;
            }
            return input;
        }

        static int[] Coarser(List<Vector3> points, int[] input, int levels)
        {
            if (input.Length < 768) return input;
            var temp=new Mesh {
                name="Caster topology",
                indexFormat=points.Count>65534 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            try
            {
                temp.SetVertices(points);
                temp.SetTriangles(input,0,true);
                MeshLodUtility.GenerateMeshLods(temp,levels);
                if (temp.lodCount<2) return input;
                var original=Coverage(points,input);
                using var data=Mesh.AcquireReadOnlyMeshData(temp);
                var stream=data[0];
                // The generator can relocate vertices. Read its own buffer,
                // including its LOD ranges, before compacting the chosen level.
                var reordered=new List<Vector3>();
                temp.GetVertices(reordered);
                for (int level=temp.lodCount-1;level>0;--level)
                {
                    var range=temp.GetLod(0,level);
                    int start=(int)range.indexStart, count=(int)range.indexCount;
                    if (count<3 || count%3!=0 || count>=input.Length*.89f) continue;
                    var result=new int[count];
                    if (temp.indexFormat==IndexFormat.UInt16)
                    {
                        var indices=stream.GetIndexData<ushort>();
                        for (int i=0;i<count;i++) result[i]=indices[start+i];
                    }
                    else
                    {
                        var indices=stream.GetIndexData<int>();
                        for (int i=0;i<count;i++) result[i]=indices[start+i];
                    }
                    if (!Fits(original,Coverage(reordered,result))) continue;
                    points.Clear();
                    points.AddRange(reordered);
                    return result;
                }
                return input;
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        internal static Mesh Create(Mesh source, int levels)
        {
            var vertices=source.vertices;
            var triangles=source.triangles;
            var ids=new Dictionary<Vector3Int,int>();
            var unique=new List<Vector3>();
            // Weld UV, material and normal seams for topology only.
            for (int i=0;i<triangles.Length;i++)
            {
                Vector3 p=vertices[triangles[i]];
                Vector3Int key=Vector3Int.RoundToInt(p*10000);
                if (!ids.TryGetValue(key,out int at))
                {
                    ids[key]=at=unique.Count;
                    unique.Add(p);
                }
                triangles[i]=at;
            }
            int[] coarse=levels==0 ? Cluster(unique,triangles) : Coarser(unique,triangles,levels);
            var positions=new List<Vector3>();
            var bias=new List<Vector3>();
            var index=new List<int>(coarse.Length);
            // Separate hard corners after the reduction. A single smoothed
            // normal on both sides of a thin panel produces a biased shadow.
            var corners=new Dictionary<(int,Vector3Int),int>();
            for (int i=0;i<coarse.Length;i+=3)
            {
                Vector3 a=unique[coarse[i]];
                Vector3 n=Vector3.Cross(unique[coarse[i+1]]-a,unique[coarse[i+2]]-a);
                if (n.sqrMagnitude<1e-16f) continue;
                n/=n.magnitude;
                var face=Vector3Int.RoundToInt(n*16);
                for (int j=i;j<i+3;j++)
                {
                    var key=(coarse[j],face);
                    if (!corners.TryGetValue(key,out var dst))
                    {
                        corners.Add(key,dst=positions.Count);
                        positions.Add(unique[coarse[j]]);
                        bias.Add(n);
                    }
                    index.Add(dst);
                }
            }
            if (index.Count==0) return null;
            var result=new Mesh {
                name=source.name+" silhouette",
                indexFormat=positions.Count>65534 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            result.SetVertices(positions);
            result.SetNormals(bias);
            result.SetTriangles(index,0,false);
            result.bounds=source.bounds;
            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TacOps.Editor
{
    // Build-only. Repack the visible, rigid district faces into tight cells.
    // Chart coordinates, bevel distances, normals and even discontinuities at
    // the UV seams survive bit-for-bit. Only the draw boundaries can change.
    internal static class DistrictSurfaces
    {
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Vertex
        {
            public Vector3 p, normal;
            public Color32 tint;
            public Vector2 uv;
            public uint edge0,edge1;
        }

        sealed class Cell
        {
            readonly List<Vertex> points=new();
            readonly List<int> faces=new();
            readonly Dictionary<int,int> table=new();

            public void Add(int id,Vertex v)
            {
                if(!table.TryGetValue(id,out int slot))
                {
                    table.Add(id,slot=points.Count);
                    points.Add(v);
                }
                faces.Add(slot);
            }

            public Mesh Finish(string name,VertexAttributeDescriptor[] layout)
            {
                var mesh=new Mesh{name=name};
                mesh.indexFormat=points.Count<65535?IndexFormat.UInt16:IndexFormat.UInt32;
                mesh.SetVertexBufferParams(points.Count,layout);
                mesh.SetVertexBufferData(points,0,0,points.Count,0,MeshUpdateFlags.DontRecalculateBounds);
                mesh.SetTriangles(faces,0,false);
                // Raw vertex buffers do not provide a position list to
                // SetTriangles' implicit bounds update. Give both render
                // systems the same tight extent, including planar sections.
                var box=new Bounds(points[0].p,Vector3.zero);
                for(int i=1;i<points.Count;++i)box.Encapsulate(points[i].p);
                box.Expand(.012f);
                var sub=mesh.GetSubMesh(0);
                sub.bounds=box;
                sub.firstVertex=0;
                sub.vertexCount=points.Count;
                mesh.SetSubMesh(0,sub,MeshUpdateFlags.DontRecalculateBounds);
                mesh.bounds=box;
                if(mesh.GetVertexBufferStride(0)!=44 || mesh.GetIndexCount(0)!=faces.Count)
                    throw new InvalidOperationException("Incomplete surface "+name);
                return mesh;
            }
        }

        static string Key(int k)
        {
            return k switch {
                0=>"_SKIN_ALLOY", 1=>"_SKIN_CEMENT", 2=>"_SKIN_ROAD",
                8=>"_SKIN_TRIM", 24=>"_SKIN_GRANITE", 25=>"_SKIN_SNOW",
                26=>"_SKIN_ALPINE", _=>null
            };
        }

        internal static void Pack(Scene scene)
        {
            var cells=new Dictionary<(Transform,int,Material,int,int,int),Cell>();
            var materials=new Dictionary<(Material,string),Material>();
            var retired=new List<MeshRenderer>();
            VertexAttributeDescriptor[] layout=null;
            int offset=0,faces=0;
            foreach(var root in scene.GetRootGameObjects())
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                var node=r.transform;
                var parent=node.parent;
                if (!parent || (parent.name!="Play space" && parent.name!="Roof") ||
                    !r.enabled || r.shadowCastingMode!=ShadowCastingMode.Off ||
                    !r.name.StartsWith("Section ",StringComparison.Ordinal) ||
                    node.localPosition!=Vector3.zero || node.localRotation!=Quaternion.identity ||
                    node.localScale!=Vector3.one || !r.TryGetComponent<MeshFilter>(out var f)) continue;
                var mesh=f.sharedMesh;
                var mat=r.sharedMaterial;
                if (!mesh || mesh.subMeshCount!=1 || mesh.vertexBufferCount!=1 ||
                    mesh.GetVertexBufferStride(0)!=44 || mesh.GetVertexAttributeOffset(VertexAttribute.Color)!=24 ||
                    mesh.GetVertexAttributeOffset(VertexAttribute.TexCoord1)!=36 ||
                    !mat || mat.shader.name!="Encore/World" || mat.GetFloat("_Finish")!=0 ||
                    mat.GetFloat("_Cull")!=2 || mat.renderQueue>2450) continue;
                layout??=mesh.GetVertexAttributes();
                var indices=mesh.triangles;
                using var source=MeshUtility.AcquireReadOnlyMeshData(mesh);
                var points=source[0].GetVertexData<Vertex>();
                int layer=node.gameObject.layer;
                for(int j=0;j<indices.Length;j+=3)
                {
                    int a=indices[j],b=indices[j+1],c=indices[j+2];
                    var va=points[a];var vb=points[b];var vc=points[c];
                    var mid=(va.p+vb.p+vc.p)/3f;
                    var span=Mathf.Max((va.p-mid).sqrMagnitude,Mathf.Max((vb.p-mid).sqrMagnitude,(vc.p-mid).sqrMagnitude));
                    int k=va.tint.a;
                    var keyword=Key(k);
                    Material finish=mat;
                    if(keyword!=null && vb.tint.a==k && vc.tint.a==k)
                    {
                        if(!materials.TryGetValue((mat,keyword),out finish))
                        {
                            finish=new Material(mat){name=mat.name+" "+keyword.Substring(6)};
                            finish.EnableKeyword(keyword);
                            materials.Add((mat,keyword),finish);
                        }
                    }
                    // A broad roof must not drag the neighbouring screws and
                    // fasteners through culling when only its far edge is visible.
                    int size=span>64?88:(k==1||k==2||k==25||k==26)?42:16;
                    int x=Mathf.FloorToInt(mid.x/size),z=Mathf.FloorToInt(mid.z/size);
                    var key=(parent,layer,finish,size,x,z);
                    if(!cells.TryGetValue(key,out var cell)) cells.Add(key,cell=new Cell());
                    cell.Add(offset+a,va);
                    cell.Add(offset+b,vb);
                    cell.Add(offset+c,vc);
                }
                retired.Add(r);
                faces+=indices.Length/3;
                offset+=points.Length;
            }
            int total=0,count=0;
            foreach(var pair in cells)
            {
                var (parent,layer,material,size,x,z)=pair.Key;
                var mesh=pair.Value.Finish($"Surface {size} {x} {z}",layout);
                total+=(int)mesh.GetIndexCount(0)/3;
                count+=mesh.vertexCount;
                mesh.UploadMeshData(true);
                var go=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer)){layer=layer};
                go.transform.SetParent(parent,false);
                go.GetComponent<MeshFilter>().sharedMesh=mesh;
                var r=go.GetComponent<MeshRenderer>();
                r.sharedMaterial=material;
                r.shadowCastingMode=ShadowCastingMode.Off;
                r.lightProbeUsage=LightProbeUsage.Off;
                r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
                if(r.bounds.size.sqrMagnitude<.0001f) throw new InvalidOperationException("Empty cell "+mesh.name);
            }
            if(total!=faces)throw new InvalidOperationException("Missing draw in "+scene.name);
            foreach(var r in retired)
            {
                var obj=r.gameObject;
                UnityEngine.Object.DestroyImmediate(r);
                UnityEngine.Object.DestroyImmediate(obj.GetComponent<MeshFilter>());
                if(obj.transform.childCount==0 && obj.GetComponents<Component>().Length==1)
                    UnityEngine.Object.DestroyImmediate(obj);
            }
            Debug.Log($"[Surfaces] {scene.name} {retired.Count} to {cells.Count} cells, {materials.Count} finishes, {offset} to {count} records, {total}/{faces} faces.");
        }
    }
}

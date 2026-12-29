using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TacOps.Editor
{
    // Only broad, existing opaque faces participate. Never approximate a door,
    // fill a gap or use a solid proxy for mesh, glass or a moving fitting.
    static class EncoreStructureDepth
    {
        sealed class Section
        {
            public readonly List<Vector3> points=new List<Vector3>();
            public readonly Dictionary<Vector3,int> ids=new Dictionary<Vector3,int>();
            public readonly List<int> indices=new List<int>();
            public void Corner(Vector3 p)
            {
                if (!ids.TryGetValue(p,out var index))
                {
                    ids.Add(p,index=points.Count);
                    points.Add(p);
                }
                indices.Add(index);
            }
        }

        public static void Bake(Scene scene)
        {
            var shader=Resources.Load<Shader>("Encore/StructureDepth");
            if (!shader) return;
            var cells=new Dictionary<(Transform,int,int,int),Section>();
            var horizons=new Dictionary<Material,Material>();
            var depth=new Material(shader) {name="Structure prefill"};
            int triangles=0;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled || r.shadowCastingMode==ShadowCastingMode.ShadowsOnly ||
                    !r.name.StartsWith("Section ") || !r.TryGetComponent<MeshFilter>(out var filter) ||
                    !filter.sharedMesh || !r.sharedMaterial || r.sharedMaterial.shader.name!="Encore/World" ||
                    r.sharedMaterial.GetFloat("_Finish")!=0 || r.sharedMaterial.GetFloat("_Cull")!=2) continue;
                var t=r.transform;
                if (!t.parent) continue;
                if (t.parent.name=="Horizon")
                {
                    // Draw the backdrop behind the play space, ahead of alpha test.
                    var src=r.sharedMaterial;
                    if (!horizons.TryGetValue(src,out var sky))
                        horizons.Add(src,sky=new Material(src){name=src.name+" skyline",renderQueue=2080});
                    r.sharedMaterial=sky;
                    continue;
                }
                if ((t.parent.name!="Play space" && t.parent.name!="Roof") ||
                    t.localPosition!=Vector3.zero || t.localRotation!=Quaternion.identity ||
                    t.localScale!=Vector3.one) continue;
                var mesh=filter.sharedMesh;
                var p=mesh.vertices;
                var ix=mesh.triangles;
                for (int i=0;i<ix.Length;i+=3)
                {
                    var a=p[ix[i]];var b=p[ix[i+1]];var c=p[ix[i+2]];
                    if (Vector3.Cross(b-a,c-a).sqrMagnitude<.0576f) continue;
                    var centre=(a+b+c)/3f;
                    var key=(t.parent,r.gameObject.layer,Mathf.FloorToInt(centre.x/31f),Mathf.FloorToInt(centre.z/31f));
                    if (!cells.TryGetValue(key,out var cell)) cells.Add(key,cell=new Section());
                    cell.Corner(a); cell.Corner(b); cell.Corner(c);
                    triangles++;
                }
            }
            foreach (var pair in cells)
            {
                var (parent,layer,x,z)=pair.Key;
                var cell=pair.Value;
                var mesh=new Mesh {name=$"Structure {x} {z}",indexFormat=cell.points.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                mesh.SetVertices(cell.points);
                mesh.SetTriangles(cell.indices,0,true);
                mesh.UploadMeshData(true);
                var go=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer)){layer=layer};
                go.transform.SetParent(parent,false);
                go.GetComponent<MeshFilter>().sharedMesh=mesh;
                var r=go.GetComponent<MeshRenderer>();
                r.sharedMaterial=depth;
                r.shadowCastingMode=ShadowCastingMode.Off;
                r.receiveShadows=false;
                r.lightProbeUsage=LightProbeUsage.Off;
                r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
            }
            Debug.Log($"[Structure] {scene.name} {triangles} faces in {cells.Count} cells, {horizons.Count} skyline materials");
        }
    }
}

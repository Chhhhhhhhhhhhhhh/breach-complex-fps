using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TacOps.Editor
{
    // A render batch can include roadside furniture and an entire bridge
    // span. Keep broad faces separate from the thousands of small cast
    // shadows so each cascade can cull the latter using tighter bounds.
    internal static class DistrictShadowCells
    {
        sealed class Cell
        {
            readonly List<Vector3> positions=new();
            readonly List<Vector3> normals=new();
            readonly List<int> indices=new();
            readonly Dictionary<(Vector3,Vector3Int),int> lookup=new();
            public int Count=>indices.Count;

            public void Corner(Vector3 p,Vector3 n)
            {
                // Only weld the bias normals on nearly parallel faces.
                var key=(p,Vector3Int.RoundToInt(n*4));
                if(!lookup.TryGetValue(key,out int id))
                {
                    lookup.Add(key,id=positions.Count);
                    positions.Add(p);normals.Add(n);
                }
                indices.Add(id);
            }

            public Mesh Finish(string name)
            {
                var m=new Mesh {name=name,indexFormat=positions.Count>=65535 ? IndexFormat.UInt32 : IndexFormat.UInt16};
                m.SetVertices(positions);m.SetNormals(normals);m.SetTriangles(indices,0,true);
                MeshUtility.Optimize(m);
                m.UploadMeshData(true);
                return m;
            }
        }

        internal static void Distribute(Scene scene)
        {
            var cells=new Dictionary<(Transform,int,Material,Vector3Int),Cell>();
            var removed=new List<GameObject>();
            int before=0,count=0;
            foreach(var root in scene.GetRootGameObjects())
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if(!r.enabled || r.shadowCastingMode!=ShadowCastingMode.ShadowsOnly ||
                    !r.name.StartsWith("Section ") || !r.name.EndsWith(" shadow") ||
                    !r.sharedMaterial || r.sharedMaterial.shader.name!="Encore/World" ||
                    r.sharedMaterial.GetFloat("_Finish")!=0 ||
                    !r.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh) continue;
                var parent=r.transform.parent.parent;
                if(!parent || (parent.name!="Play space" && parent.name!="Roof")) continue;
                var mesh=mf.sharedMesh;
                var pos=mesh.vertices; var normals=mesh.normals;var indices=mesh.triangles;
                if(normals.Length!=pos.Length || indices.Length<3)continue;
                var frame=parent.worldToLocalMatrix*r.localToWorldMatrix;
                var axes=frame.inverse.transpose;
                for(int j=0;j<pos.Length;j++)
                {
                    pos[j]=frame.MultiplyPoint3x4(pos[j]);
                    normals[j]=axes.MultiplyVector(normals[j]).normalized;
                }
                var mat=r.sharedMaterial;
                var layer=r.gameObject.layer;
                for(int i=0;i<indices.Length;i+=3)
                {
                    var a=pos[indices[i]];var b=pos[indices[i+1]];var c=pos[indices[i+2]];
                    var centroid=(a+b+c)/3f;
                    float extent=Mathf.Max((a-centroid).sqrMagnitude,Mathf.Max((b-centroid).sqrMagnitude,(c-centroid).sqrMagnitude));
                    Vector3Int chunk=extent>18f ? new Vector3Int(0,1,0) :
                        new Vector3Int(Mathf.FloorToInt(centroid.x/13f),0,Mathf.FloorToInt(centroid.z/13f));
                    var key=(parent,layer,mat,chunk);
                    if(!cells.TryGetValue(key,out var cell))cells.Add(key,cell=new Cell());
                    for(int j=i;j<i+3;j++)cell.Corner(pos[indices[j]],normals[indices[j]]);
                }
                before+=pos.Length;
                count+=indices.Length;
                removed.Add(r.gameObject);
            }
            int after=0,indicesPlaced=0;
            foreach(var pair in cells)
            {
                var (parent,layer,mat,key)=pair.Key;
                var cell=pair.Value;
                var m=cell.Finish($"Light cell {key}");
                after+=m.vertexCount;
                indicesPlaced+=cell.Count;
                var go=new GameObject(m.name,typeof(MeshFilter),typeof(MeshRenderer)){layer=layer};
                go.transform.SetParent(parent,false);
                go.GetComponent<MeshFilter>().sharedMesh=m;
                var r=go.GetComponent<MeshRenderer>();
                r.sharedMaterial=mat;
                r.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
                r.receiveShadows=false;
                r.lightProbeUsage=LightProbeUsage.Off;
                r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
            }
            if(count!=indicesPlaced)throw new System.InvalidOperationException("Incomplete shadow cells");
            foreach(var go in removed)Object.DestroyImmediate(go);
            Debug.Log($"[LightCells] {scene.name} {removed.Count} -> {cells.Count} bounds, {before} -> {after} vertices, {indicesPlaced/3} triangles");
        }
    }
}

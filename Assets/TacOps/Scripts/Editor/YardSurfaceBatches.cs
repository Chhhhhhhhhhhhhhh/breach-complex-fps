using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TacOps.Editor
{
    // Merge only fixed, already lightmapped draw surfaces. Retain the
    // source renderers' material metadata for hit resolution and the original
    // GameObjects, colliders, layers and cover transforms for gameplay.
    internal static class YardSurfaceBatches
    {
        sealed class Batch
        {
            internal readonly List<CombineInstance> parts=new();
            internal int vertices;
            internal MeshRenderer first;
        }

        internal static void Prepare(Scene scene)
        {
            var groups=new Dictionary<(Material,int,int,int,int,uint,bool),Batch>();
            var originals=new List<MeshRenderer>();
            int draws=0;
            foreach(var root in scene.GetRootGameObjects())
            {
                bool contact=root.name=="TacOps_V14_ContactShadows";
                if(!contact && root.name!="Architecture_Static_L10" && root.name!="Harbor_FreightRoutes")continue;
                foreach(var r in root.GetComponentsInChildren<MeshRenderer>())
                {
                    if(!r.enabled || r.shadowCastingMode!=ShadowCastingMode.Off || r.HasPropertyBlock() ||
                        r.GetComponentInParent<MonoBehaviour>() || r.GetComponentInParent<LODGroup>() ||
                        r.transform.localToWorldMatrix.determinant<=0 || !r.TryGetComponent<MeshFilter>(out var mf) ||
                        !mf.sharedMesh || mf.sharedMesh.lodCount>1 || r.isPartOfStaticBatch)continue;
                    if(!contact && (!EncoreStaticGeometry.FixedYardPiece(r.transform,root.transform) ||
                        r.lightmapIndex<0 || r.lightmapIndex>=65534 || r.realtimeLightmapIndex>=0 && r.realtimeLightmapIndex<65534 ||
                        r.name.StartsWith("Slab_") || (r.transform.parent && r.transform.parent.name.StartsWith("Ground_Slabs_")))) continue;
                    var mesh=mf.sharedMesh;
                    var mats=r.sharedMaterials;
                    if(contact ? (mats.Length!=1 || !mats[0] || mats[0].shader.name!="TacOps/ContactShadow")
                               : !EncoreStaticGeometry.Solid(mats,mesh.subMeshCount))continue;
                    var center=r.bounds.center;
                    int x=Mathf.FloorToInt(center.x/(contact ? 42f:24f));
                    int z=Mathf.FloorToInt(center.z/(contact ? 42f:24f));
                    int page=contact?-1:r.lightmapIndex;
                    for(int i=0;i<mats.Length;i++)
                    {
                        var key=(mats[i],page,x,z,r.gameObject.layer,r.renderingLayerMask,r.receiveShadows);
                        if(!groups.TryGetValue(key,out var group))groups.Add(key,group=new Batch{first=r});
                        group.parts.Add(new CombineInstance {mesh=mesh,subMeshIndex=i,transform=r.localToWorldMatrix,
                            lightmapScaleOffset=r.lightmapScaleOffset});
                        group.vertices+=mesh.vertexCount;
                    }
                    draws+=mats.Length;
                    originals.Add(r);
                }
            }
            int triangles=0;
            foreach(var pair in groups)
            {
                var (mat,page,x,z,layer,mask,receive)=pair.Key;
                var group=pair.Value;
                var merged=new Mesh {name=$"{mat.name} tile {x} {z}",indexFormat=group.vertices>=65535?IndexFormat.UInt32:IndexFormat.UInt16};
                merged.CombineMeshes(group.parts.ToArray(),true,true,page>=0);
                if(merged.vertexCount==0)throw new System.InvalidOperationException("Empty harbour tile "+merged.name);
                MeshUtility.Optimize(merged);
                triangles+=(int)merged.GetIndexCount(0)/3;
                merged.UploadMeshData(true);
                var go=new GameObject(merged.name,typeof(MeshFilter),typeof(MeshRenderer)){layer=layer};
                SceneManager.MoveGameObjectToScene(go,scene);
                go.GetComponent<MeshFilter>().sharedMesh=merged;
                var r=go.GetComponent<MeshRenderer>();
                r.renderingLayerMask=mask;
                r.shadowCastingMode=ShadowCastingMode.Off;
                r.receiveShadows=receive;
                r.sharedMaterial=mat;
                r.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
                r.lightProbeUsage=LightProbeUsage.Off;
                r.reflectionProbeUsage=group.first.reflectionProbeUsage;
                if(page>=0)
                {
                    r.lightmapIndex=page;
                    r.lightmapScaleOffset=new Vector4(1,1,0,0);
                }
            }
            foreach(var r in originals)r.enabled=false;
            Debug.Log($"[YardBatches] {scene.name} {originals.Count} renderers, {draws} -> {groups.Count} draws, {triangles} triangles");
        }
    }
}

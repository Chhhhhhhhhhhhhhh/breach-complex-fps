using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace TacOps.Editor
{
    // Works on Unity's temporary build scenes only. The source prefabs, mesh
    // colliders, destructibles and baked lightmap records remain untouched.
    public sealed class EncoreStaticGeometry : IProcessSceneWithReport
    {
        public int callbackOrder => 140;
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report==null || report.summary.platform!=BuildTarget.StandaloneWindows64 ||
                !scene.path.StartsWith("Assets/TacOps/Scenes/",StringComparison.Ordinal)) return;
            Prepare(scene);
        }

        internal static bool FixedYardPiece(Transform node, Transform root)
        {
            // Centre lane objects are retired when the practice range opens.
            // Dynamic shop/munition objects live in separate hierarchies.
            if (root.name=="Architecture_Static_L10" || root.name=="Harbor_FreightRoutes")
                return !node.name.Contains("CanopyHeaderBeam") && !node.name.Contains("CanopyHazardTrim") &&
                       !node.name.Contains("SideCanopyBeam") && !node.name.Contains("SideHazardTrim");
            if (root.name!="Environment_Killhouse" || node.name=="SpawnBaffle_CenterForward_Jersey") return false;
            while (node && node!=root)
            {
                if (node.name=="Center_Killbox_Courtyard") return false;
                node=node.parent;
            }
            return true;
        }

        internal static bool Solid(Material[] materials,int count)
        {
            if (materials.Length!=count) return false;
            foreach (var m in materials)
                if (!m || m.shader.name!="Universal Render Pipeline/Lit" ||
                    m.renderQueue>2450 || m.IsKeywordEnabled("_ALPHATEST_ON") ||
                    m.GetFloat("_Cull")!=2 || !m.GetShaderPassEnabled("ShadowCaster")) return false;
            return true;
        }

        internal static void Prepare(Scene scene)
        {
            bool yard=scene.name=="HarborDepot" || scene.name=="Killhouse_Main";
            if (!yard && scene.name!="SummitLine" && scene.name!="LastFerry" && scene.name!="Blackout") return;
            var shapes=new Dictionary<Mesh,Mesh>();
            var groups=new Dictionary<(int,int,int,uint),List<CombineInstance>>();
            var lods=new Dictionary<Mesh,Mesh>();
            Material opaque=null;
            int before=0,after=0,draws=0,saved=0;
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled || !r.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh) continue;
                var mesh=mf.sharedMesh;
                if (!yard)
                {
                    // These are already split into spatial batches by the map
                    // importer. Only replace its independent opaque shadow copy.
                    if (r.shadowCastingMode!=ShadowCastingMode.ShadowsOnly ||
                        !mesh.name.StartsWith("Section ",StringComparison.Ordinal) ||
                        !mesh.name.EndsWith(" shadow",StringComparison.Ordinal) ||
                        mesh.GetIndexCount(0)<1200) continue;
                    int old=(int)mesh.GetIndexCount(0)/3;
                    var caster=EncoreCasterGeometry.Create(mesh,0);
                    if (caster && caster.GetIndexCount(0)<old*2.76f)
                    {
                        mf.sharedMesh=caster;
                        after+=(int)caster.GetIndexCount(0)/3;
                        caster.UploadMeshData(true);
                    }
                    else
                    {
                        if (caster) Object.DestroyImmediate(caster);
                        after+=old;
                    }
                    before+=old;
                    continue;
                }
                if (r.shadowCastingMode!=ShadowCastingMode.On || !FixedYardPiece(r.transform,root.transform) ||
                    r.GetComponentInParent<LODGroup>() || r.GetComponentInParent<MonoBehaviour>() ||
                    r.transform.localToWorldMatrix.determinant<=0 || !Solid(r.sharedMaterials,mesh.subMeshCount)) continue;
                if (!shapes.TryGetValue(mesh,out var shape))
                    shapes.Add(mesh,shape=EncoreCasterGeometry.Create(mesh,2));
                if (!shape) continue;
                for (int i=0;i<mesh.subMeshCount;i++) before+=(int)mesh.GetIndexCount(i)/3;
                after+=(int)shape.GetIndexCount(0)/3;
                draws+=mesh.subMeshCount;
                var p=r.bounds.center;
                var key=(Mathf.FloorToInt(p.x/16),Mathf.FloorToInt(p.z/16),r.gameObject.layer,r.renderingLayerMask);
                if (!groups.TryGetValue(key,out var pieces)) groups.Add(key,pieces=new List<CombineInstance>());
                pieces.Add(new CombineInstance {mesh=shape,transform=r.localToWorldMatrix});
                if (!opaque) opaque=r.sharedMaterial;
                r.shadowCastingMode=ShadowCastingMode.Off;
                if (mesh.vertexCount>3200 && mesh.lodCount<=1)
                {
                    if (!lods.TryGetValue(mesh,out var detailed))
                    {
                        detailed=Object.Instantiate(mesh);
                        detailed.name=mesh.name;
                        MeshLodUtility.GenerateMeshLods(detailed,2);
                        lods.Add(mesh,detailed);
                    }
                    mf.sharedMesh=detailed;
                }
            }
            foreach (var cell in groups)
            {
                var (x,z,layer,mask)=cell.Key;
                int count=0;
                foreach (var piece in cell.Value) count+=piece.mesh.vertexCount;
                var mesh=new Mesh {
                    name="Yard shadow "+x+" "+z,
                    indexFormat=count>65534 ? IndexFormat.UInt32 : IndexFormat.UInt16
                };
                mesh.CombineMeshes(cell.Value.ToArray(),true,true,false);
                mesh.UploadMeshData(true);
                var go=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer)) {layer=layer};
                SceneManager.MoveGameObjectToScene(go,scene);
                go.GetComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=go.GetComponent<MeshRenderer>();
                renderer.renderingLayerMask=mask;
                renderer.sharedMaterial=opaque;
                renderer.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
                renderer.receiveShadows=false;
                renderer.lightProbeUsage=LightProbeUsage.Off;
                renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
                saved+=cell.Value.Count;
            }
            foreach (var mesh in shapes.Values) if(mesh) Object.DestroyImmediate(mesh);
            if (scene.name=="HarborDepot")
            {
                YardEquipment.Fit(scene);
                YardSurfaceBatches.Prepare(scene);
            }
            if (scene.name=="Blackout") VehicleCabins.Install(scene);
            if (!yard)
            {
                EncoreStructureDepth.Bake(scene);
                DistrictShadowCells.Distribute(scene);
                DistrictSurfaces.Pack(scene);
            }
            Debug.Log($"[Geometry] {scene.name} shadow triangles {before} -> {after}, {saved} fixed renderers, {draws} -> {groups.Count} shadow sections, {lods.Count} shared LOD meshes");
        }
    }
}

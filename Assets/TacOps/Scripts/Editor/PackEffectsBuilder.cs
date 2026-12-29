using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using TacOps.VFX;

namespace TacOps.Editor
{
    public static class PackEffectsBuilder
    {
        private const string Root = "Assets/KINEMATION/TacticalShooterPack/";
        private const string Particles = Root + "VFX/Particle Systems/";
        private const string BankPath = "Assets/Resources/TacticalFPS/Ballistics.asset";

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var value = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!value) throw new FileNotFoundException(path);
            return value;
        }

        // Recenter at the mass, align the long axis with +Z and fit to unit
        // diameter/length conventions used by the existing sweep and roll.
        // Do it once, without changing the original importer or its scale.
        private static Mesh Fit(Mesh original, PackBallistics bank, string name)
        {
            if (!original || original.vertexCount < 3 || original.subMeshCount != 1)
                throw new InvalidDataException($"Missing/invalid casing geometry {name}");
            var size = original.bounds.size;
            var axis = size.x > size.y && size.x > size.z ? Vector3.right
                : size.y > size.z ? Vector3.up : Vector3.forward;
            var q = Quaternion.FromToRotation(axis, Vector3.forward);
            var points = original.vertices;
            var normals = original.normals;
            var tangents = original.tangents;
            var box = new Bounds(Vector3.zero, Vector3.zero);
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = q * (points[i] - original.bounds.center);
                if (i == 0) box = new Bounds(points[i], Vector3.zero);
                else box.Encapsulate(points[i]);
            }
            float radius = Mathf.Max(box.extents.x, box.extents.y);
            if (!(radius > 1e-6f) || !(box.size.z > 1e-6f))
                throw new InvalidDataException("Degenerate casing " + name);
            for (int i = 0; i < points.Length; ++i)
            {
                var p = points[i] - box.center;
                points[i] = new Vector3(p.x / radius, p.y / radius, p.z / box.size.z);
                if (normals.Length > i) normals[i] = q * normals[i];
                if (tangents.Length > i)
                {
                    Vector3 dir = q * (Vector3)tangents[i];
                    tangents[i] = new Vector4(dir.x, dir.y, dir.z, tangents[i].w);
                }
            }
            var copy = AssetDatabase.LoadAllAssetsAtPath(BankPath).OfType<Mesh>().FirstOrDefault(m => m.name == name);
            if (!copy)
            {
                copy = new Mesh {name = name};
                AssetDatabase.AddObjectToAsset(copy, bank);
            }
            // Rebuild without skin weights. The rigid cases only need UV0.
            copy.Clear();
            copy.vertices = points;
            copy.uv = original.uv;
            copy.triangles = original.triangles;
            if (normals.Length == points.Length) copy.normals = normals;
            else copy.RecalculateNormals();
            if (tangents.Length == points.Length) copy.tangents = tangents;
            else if (original.uv.Length == points.Length) copy.RecalculateTangents();
            copy.RecalculateBounds();
            if (Mathf.Abs(copy.bounds.size.z - 1f) > .001f ||
                Mathf.Abs(Mathf.Max(copy.bounds.extents.x, copy.bounds.extents.y) - 1f) > .001f)
                throw new InvalidDataException("Invalid casing extent " + name);
            EditorUtility.SetDirty(copy);
            Debug.Log($"[PackEffects] {name} source={original.name} vertices={copy.vertexCount} extent={copy.bounds.size}");
            return copy;
        }

        [MenuItem("TacOps/Weapons/Bake tactical casings and muzzle effects")]
        public static void Bake()
        {
            var bank = AssetDatabase.LoadAssetAtPath<PackBallistics>(BankPath);
            if (!bank)
            {
                Directory.CreateDirectory("Assets/Resources/TacticalFPS");
                bank = ScriptableObject.CreateInstance<PackBallistics>();
                AssetDatabase.CreateAsset(bank, BankPath);
            }
            bank.cases = new Mesh[5];
            bank.finishes = new Material[5];
            string[] casings = { "AR", "Pistol", "Shotgun", "Sniper" };
            for (int i = 0; i < casings.Length; ++i)
            {
                var prefab = Load<GameObject>(Particles + "Casing/P_" + casings[i] + "_Casing.prefab");
                var renderer = prefab.GetComponent<ParticleSystemRenderer>();
                if (!renderer || !renderer.mesh || !renderer.sharedMaterial)
                    throw new InvalidDataException("Unbound casing " + casings[i]);
                bank.cases[i] = Fit(renderer.mesh, bank, "Case " + casings[i]);
                bank.finishes[i] = renderer.sharedMaterial;
            }
            var link = Load<GameObject>(Root + "Meshes/Casings/MX68_Link/SM_MX68_Link.fbx")
                .GetComponentInChildren<MeshFilter>(true);
            bank.cases[4] = Fit(link.sharedMesh, bank, "Belt link MX68");
            bank.finishes[4] = link.GetComponent<Renderer>().sharedMaterial;
            foreach (var finish in bank.finishes)
                if (!finish || !finish.shader || finish.shader.name.Contains("InternalError"))
                    throw new InvalidDataException("Unbound casing finish");
            string[] patterns = {"TR15", "PitViper", "Herrington", "SRM12", "AK105"};
            bank.flashes = new GameObject[9];
            for (int i = 0; i < bank.flashes.Length; ++i)
            {
                string asset = i < 5 ? "Normal/P_" + patterns[i] : "Suppressed/P_" + patterns[i-5] + "_S";
                // Tools/BakePackMuzzle.py clamps UVs for D3D in the local graph.
                string file = asset + "_MuzzleFlash.prefab";
                string bounded = "Assets/Resources/TacticalFPS/Particles/" + Path.GetFileName(file);
                var prefab = Load<GameObject>(File.Exists(bounded) ? bounded : Particles + "Muzzle/" + file);
                if (!prefab.TryGetComponent<ParticleSystem>(out _))
                    throw new InvalidDataException("Muzzle emitter missing " + asset);
                foreach (var renderer in prefab.GetComponentsInChildren<ParticleSystemRenderer>(true))
                    if (!renderer.sharedMaterial || !renderer.sharedMaterial.shader ||
                        renderer.sharedMaterial.shader.name.Contains("InternalError"))
                        throw new InvalidDataException("Muzzle material missing " + asset);
                bank.flashes[i] = prefab;
            }
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            Debug.Log("[PackEffects] 4 casing meshes, 1 link and 9 muzzle presets baked.");
        }
    }
}

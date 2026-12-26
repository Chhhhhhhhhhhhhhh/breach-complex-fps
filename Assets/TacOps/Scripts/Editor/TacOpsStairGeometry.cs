using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using TacOps.Contracts;
using Object = UnityEngine.Object;

namespace TacOps.Editor
{
    // Installed in the saved scenes so the player uses cooked, static colliders even
    // when the imported art is batched and its source vertices are no longer readable.
    internal static class TacOpsStairGeometry
    {
        const int Solid = TacOpsLayers.Environment;
        const int Walk = TacOpsLayers.StairWalk;
        const int Steps = TacOpsLayers.StairTreads;
        const string OpenFlight = "Arch_Staircase_330_Open";

        public static int FitScene()
        {
            int count = 0;
            var parts = new Dictionary<Mesh, (Mesh visual, Mesh frame, Mesh treads)>();
            foreach (Transform t in Object.FindObjectsByType<Transform>())
            {
                if (t.name == "Tower_AccessStaircase_32deg")
                {
                    FitTower(t);
                    count++;
                    continue;
                }
                if (!t.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                Mesh art = filter.sharedMesh;
                bool warehouse = art.name == "Stair_Visual" || art.name == OpenFlight;
                if (!warehouse && art.name != "SteelCatwalk_Stairs") continue;
                var root = warehouse ? t.parent : t;
                if (!root || !(warehouse ? root.Find("Stair_RampCollider") : root.Find("Stairs_WalkableRampCollider")))
                    continue;

                // Dark steel holds the stringers, posts and rail tubes. The other two
                // submeshes are the individual treads and their painted leading edges.
                if (!parts.TryGetValue(art, out var pair))
                {
                    int steel = warehouse ? 1 : 0;
                    if (art.subMeshCount != 3) throw new InvalidOperationException("Unexpected stair mesh " + art.name);
                    string prefix = Path.ChangeExtension(AssetDatabase.GetAssetPath(art), null);
                    if (art.name == OpenFlight) prefix = prefix.Substring(0, prefix.Length - "_Open".Length);
                    Mesh model = warehouse ? OpenWarehouseSteps(art, prefix + "_Open.asset") : art;
                    pair = (model, Part(model, prefix + "_PhysicsFrame.asset", steel),
                        Part(model, prefix + "_PhysicsSteps.asset", 1 - steel, 2));
                    parts.Add(art, pair);
                }
                if (filter.sharedMesh != pair.visual)
                {
                    filter.sharedMesh = pair.visual;
                    if (PrefabUtility.IsPartOfPrefabInstance(filter))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                }
                MeshPart(t, "Stair_SteelFrame", pair.frame, Solid);
                MeshPart(t, "Stair_Grating", pair.treads, Steps);
                if (warehouse)
                {
                    Disable(root, "Stair_RailCollider_L", "Stair_RailCollider_R", "Stair_RampCollider");
                    var slope = Child(root, "Stair_WalkSlope", Walk);
                    float pitch = -Mathf.Atan2(3.3f, 4.8f) * Mathf.Rad2Deg;
                    slope.localRotation = Quaternion.Euler(pitch, 0, 0);
                    slope.localPosition = new Vector3(0, 1.65f, 0) - slope.localRotation * Vector3.up * .03f;
                    GetOrAdd<BoxCollider>(slope).size = new Vector3(2.04f, .06f, new Vector2(3.3f, 4.8f).magnitude);
                    MovementOnly(root.Find("Stair_TopSeamBridge"));
                }
                else
                {
                    Disable(root, "Stairs_SideRail_L", "Stairs_SideRail_R");
                    MovementOnly(root.Find("Stairs_WalkableRampCollider"));
                    MovementOnly(root.Find("Stairs_TopLandingLip"));
                }
                count++;
            }
            Physics.SyncTransforms();
            return count;
        }

        // The original warehouse asset has 16 full-width steel risers. Open the
        // same faces in both the rendered model and the physics frame, retaining
        // the original normals, paint, handrails, stringers and tread surfaces.
        private static Mesh OpenWarehouseSteps(Mesh source, string path)
        {
            if (source.name == OpenFlight) return source;
            var vertices = source.vertices;
            var steel = source.GetTriangles(1);
            var keep = new List<int>(steel.Length);
            int Riser(int index)
            {
                Vector3 v = vertices[index];
                if (Mathf.Abs(Mathf.Abs(v.x) - 1.02f) > .0001f) return -1;
                int step = Mathf.RoundToInt((v.z + 2.4f) / .30f);
                if (step < 0 || step >= 16) return -1;
                float z = v.z + 2.4f - step * .30f;
                float y = v.y - step * (3.3f / 16);
                if (Mathf.Min(Mathf.Abs(z), Mathf.Abs(z - .02f)) > .0001f) return -1;
                return Mathf.Min(Mathf.Abs(y), Mathf.Abs(y - 3.3f / 16)) < .0001f ? step : -1;
            }
            for (int i = 0; i < steel.Length; i += 3)
            {
                int step = Riser(steel[i]);
                if (step >= 0 && Riser(steel[i+1]) == step && Riser(steel[i+2]) == step) continue;
                keep.Add(steel[i]);
                keep.Add(steel[i+1]);
                keep.Add(steel[i+2]);
            }
            if (steel.Length - keep.Count != 16 * 12 * 3)
                throw new InvalidOperationException("Review the risers on the updated warehouse staircase.");
            var open = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (open) EditorUtility.CopySerialized(source, open);
            else open = Object.Instantiate(source);
            open.name = OpenFlight;
            open.SetTriangles(keep, 1);
            PhysicsEditorMeshExtensions.SetPreBakeCollisionMesh(open, false, false);
            SaveMesh(open, path);
            return open;
        }

        private static Mesh Part(Mesh source, string path, params int[] sections)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var original = source.vertices;
            var remap = new Dictionary<int, int>();
            var points = new List<Vector3>();
            var indices = new List<int>();
            foreach (int section in sections)
                foreach (int index in source.GetTriangles(section))
                {
                    if (!remap.TryGetValue(index, out int target))
                    {
                        target = points.Count;
                        remap.Add(index, target);
                        points.Add(original[index]);
                    }
                    indices.Add(target);
                }
            if (indices.Count == 0) throw new InvalidOperationException(path + " has no triangles.");
            if (!mesh) mesh = new Mesh { name = Path.GetFileNameWithoutExtension(path) };
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetTriangles(indices, 0);
            PhysicsEditorMeshExtensions.SetPreBakeCollisionMesh(mesh, false, true);
            SaveMesh(mesh, path);
            return mesh;
        }

        private static void SaveMesh(Mesh mesh, string path)
        {
            if (!AssetDatabase.Contains(mesh)) AssetDatabase.CreateAsset(mesh, path);
            else
            {
                EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssetIfDirty(mesh);
            }
        }

        private static void FitTower(Transform stairs)
        {
            Disable(stairs, "Col_StairRail_L", "Col_StairRail_R");
            MovementOnly(stairs.Find("Col_StairRamp_Walkable"));
            MovementOnly(stairs.Find("Col_StairTopBridge"));
            MovementOnly(stairs.Find("Col_StairBottomLip"));
            foreach (Transform t in stairs)
            {
                if (!t.TryGetComponent<MeshFilter>(out var shape) || !shape.sharedMesh || shape.sharedMesh.name != "Cube")
                    continue;
                bool tread = t.name.StartsWith("Tread_", StringComparison.Ordinal) ||
                    t.name == "TopLandingBridge_Visual" || t.name == "BottomEntryPad_Visual";
                t.gameObject.layer = tread ? Steps : Solid;
                GetOrAdd<BoxCollider>(t).size = Vector3.one;
            }

            // Restrict this to playable towers. Distant scenery has no access stairs.
            Transform tower = stairs.parent;
            foreach (var mf in tower.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                if (!mesh || !(mesh.name.StartsWith("Tower_Parapet_") || mesh.name == "HD_GuardTower_Frame")) continue;
                MeshPart(mf.transform, "Tower_Steel", mesh, Solid);
            }
            Disable(tower, "Col_Parapet_E", "Col_Parapet_W", "Col_Parapet_N", "Col_Parapet_SL", "Col_Parapet_SR",
                "Col_MetalDeck", "Col_Roof", "Col_Leg_FL", "Col_Leg_FR", "Col_Leg_BL", "Col_Leg_BR");
        }

        private static void MovementOnly(Transform t)
        {
            t.gameObject.layer = Walk;
            var box = t.GetComponent<BoxCollider>();
            if (!box) throw new InvalidOperationException("Missing stair support at " + t.name);
            // Keep the top plane at the authored height but free up the underside.
            Vector3 size = box.size;
            if (size.y > .061f)
            {
                t.localPosition += t.localRotation * Vector3.up * ((size.y - .06f) * .5f);
                box.size = new Vector3(size.x, .06f, size.z);
            }
            if (PrefabUtility.IsPartOfPrefabInstance(t))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                PrefabUtility.RecordPrefabInstancePropertyModifications(box);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
            }
        }

        private static void Disable(Transform root, params string[] names)
        {
            foreach (string name in names)
            {
                var t = root.Find(name);
                if (!t || !t.TryGetComponent<Collider>(out var c)) continue;
                c.enabled = false;
                if (PrefabUtility.IsPartOfPrefabInstance(c))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            }
        }

        private static T GetOrAdd<T>(Transform t) where T : Component =>
            t.TryGetComponent<T>(out var component) ? component : t.gameObject.AddComponent<T>();

        private static Transform Child(Transform root, string name, int layer)
        {
            var t = root.Find(name);
            if (!t)
            {
                t = new GameObject(name).transform;
                t.SetParent(root, false);
            }
            t.gameObject.isStatic = true;
            t.gameObject.layer = layer;
            return t;
        }

        private static void MeshPart(Transform root, string name, Mesh mesh, int layer)
        {
            var c = GetOrAdd<MeshCollider>(Child(root, name, layer));
            c.convex = false;
            c.sharedMesh = mesh;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using TacOps.AI;
using TacOps.Contracts;
using Object = UnityEngine.Object;
using Kit = TacOps.Editor.HarborDepotMaterialLibrary;

namespace TacOps.Editor
{
    // Patch the shipped scene in place. A full map rebuild calls Populate before its original bake.
    public static class TacOpsHarborRoutes
    {
        private const string Group = "Harbor_FreightRoutes";
        private static readonly Vector3 Origin = new(0, .1f, -40.5f);

        public static void Install()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use a batch editor to patch the saved map.");
            Scene scene = EditorSceneManager.OpenScene(TacOpsHarborDepotBuilder.ScenePath);
            NavMeshSurface surface = Object.FindAnyObjectByType<NavMeshSurface>();
            var original = surface.navMeshData;
            if (AssetDatabase.GetAssetPath(original) != TacOpsHarborDepotBuilder.NavMeshAssetPath ||
                surface.useGeometry != NavMeshCollectGeometry.PhysicsColliders ||
                surface.agentTypeID != 0 || surface.layerMask.value != TacOpsLayers.NavigationMask)
                throw new InvalidOperationException("Unexpected harbor navigation settings.");
            var coordinator = Object.FindAnyObjectByType<TacOpsSquadCoordinator>();
            var points = coordinator.CoverPoints.Where(p => p && p.transform.root.name != Group).ToList();
            if (points.Count < 60) throw new InvalidOperationException("Missing original cover anchors.");
            var preserved = ReachableLandmarks();
            GameObject old = GameObject.Find(Group);
            if (old != null && old.transform.parent == null) Object.DestroyImmediate(old);
            Populate(points);
            var serialized = new SerializedObject(coordinator);
            var list = serialized.FindProperty("coverPoints");
            list.arraySize = points.Count;
            for (int n = 0; n < points.Count; n++) list.GetArrayElementAtIndex(n).objectReferenceValue = points[n];
            serialized.ApplyModifiedPropertiesWithoutUndo();

            Physics.SyncTransforms();
            surface.BuildNavMesh();
            if (!surface.navMeshData) throw new InvalidOperationException("Harbor bake failed.");
            foreach (var link in Object.FindObjectsByType<NavMeshLink>()) link.UpdateLink();
            Validate(preserved);

            // Retain the GUID used by the existing map. Nothing is saved until validation passes.
            var bake = surface.navMeshData;
            surface.RemoveData();
            EditorUtility.CopySerialized(bake, original);
            original.name = "HarborDepot_NavMesh";
            EditorUtility.SetDirty(original);
            AssetDatabase.SaveAssetIfDirty(original);
            surface.navMeshData = original;
            surface.AddData();
            EditorUtility.SetDirty(surface);
            EditorUtility.SetDirty(coordinator);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Failed to save HarborDepot.");
            Debug.Log($"QUAY installed {points.Count} cover positions with {preserved.Count} existing destinations preserved.");
        }

        internal static void Populate(List<TacOpsCoverPoint> points)
        {
            if (SceneManager.GetActiveScene().path != TacOpsHarborDepotBuilder.ScenePath &&
                SceneManager.GetActiveScene().path != "") throw new InvalidOperationException("Harbor only.");
            var mats = new Dictionary<string, Material>();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { Kit.MaterialsFolder }))
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (material) mats[material.name] = material;
            }
            Transform root = new GameObject(Group).transform;
            Transform south = Kit.CreateGroup(root, "South_Stagger");
            Transform east = Kit.CreateGroup(root, "East_LoadingBridge");
            Transform north = Kit.CreateGroup(root, "North_Customs");
            Transform covers = Kit.CreateGroup(root, "CoverAnchors");
            south.gameObject.layer = east.gameObject.layer = north.gameObject.layer = TacOpsLayers.Environment;

            void Cover(string id, float x, float z, float yaw, bool low = false, float height = 0f)
            {
                var go = new GameObject("CP_Freight_" + id);
                go.tag = TacOpsLayers.TagCoverPoint;
                go.transform.SetParent(covers, false);
                go.transform.SetPositionAndRotation(new Vector3(x, height, z), Quaternion.Euler(0, yaw, 0));
                var cover = go.AddComponent<TacOpsCoverPoint>();
                cover.Configure(low ? CoverType.Crouch : CoverType.Standing, true, true, true, low);
                points.Add(cover);
            }

            // Leave the main view toward BAY 07 open. The two staggered barriers are
            // 5.0 m apart, enough room to land between them or peel out around the blue box.
            Kit.PlaceHdContainer("South_BlueSpine", south, HarborCrossfire.SouthStack, 90, HarborContainerVariant.Navy, mats);
            Kit.PlaceHdHescoBarrier("South_Transfer", south, new Vector3(3.15f, 0, -28.1f), 8, mats);
            Kit.PlaceHdHescoBarrier("South_Receiver", south, new Vector3(.35f, 0, -23.05f), -6, mats);
            Cover("SpineBehind", -4.50f, -30.04f, 0);
            Cover("SpineFront", -3.62f, -22.1f, 180);
            Cover("Transfer", 3.0f, -29.38f, 8, true);
            Cover("Receiver", .22f, -21.76f, 174, true);

            // An existing rail is removed only at the new landing. The walkway underneath stays open.
            Transform rail = GameObject.Find("East_Overpass_Platform_1").transform.Find("Guardrail_South");
            if (!rail || Mathf.Abs(rail.GetComponent<Renderer>().bounds.center.x - 37.96f) > .2f)
                throw new InvalidOperationException("Unexpected eastern catwalk layout.");
            rail.gameObject.SetActive(false);
            if (PrefabUtility.IsPartOfPrefabInstance(rail)) PrefabUtility.RecordPrefabInstancePropertyModifications(rail.gameObject);
            Kit.PlaceHdContainer("East_DropStack", east, HarborCrossfire.EastStack, 90, HarborContainerVariant.OxideRed, mats);
            Kit.PlaceHdHescoBarrier("East_Landing", east, new Vector3(42.75f, 0, .8f), 0, mats);
            // Exclude the hollow below each 2.59 m roof, but leave the linkspan and lid walkable.
            foreach (var center in new[] { HarborCrossfire.EastStack, HarborCrossfire.SouthStack })
            {
                var cargo = Kit.CreateGroup(root, "SealedCargo");
                cargo.gameObject.layer = TacOpsLayers.Environment;
                cargo.position = center;
                var block = cargo.gameObject.AddComponent<NavMeshModifierVolume>();
                block.center = Vector3.up * .76f;
                block.size = new Vector3(2.46f, 2.12f, 6.08f);
                block.area = NavMesh.GetAreaFromName("Not Walkable");
            }
            MoveBarrel("PF_HD_ExplosiveBarrel_13", new Vector3(48.65f, .02f, -3.35f));
            Bridge(east, mats);
            Cover("EastLow", 42.65f, 2.07f, 180, true);
            Cover("EastNear", 40.23f, -10.02f, 0);
            Cover("EastFar", 41.20f, -2.04f, 180);
            Cover("EastRoof", 40.86f, -4.29f, 0, true, 2.59f);

            // Leave both side doors and the window landings clear of explosive props.
            MoveBarrel("PF_HD_ExplosiveBarrel_03", new Vector3(-6.0f, .02f, 35.6f));
            MoveBarrel("PF_HD_ExplosiveBarrel_04", new Vector3(-5.32f, .02f, 36.23f));
            MoveBarrel("PF_HD_ExplosiveBarrel_05", new Vector3(5.8f, .02f, 37.7f));
            Customs(north, mats);
            Cover("WindowIn", 0, 32.04f, 180, true);
            Cover("WindowOut", 0, 34.84f, 180, true);
            Cover("CustomsWest", -2.98f, 30.12f, 0);
            Cover("CustomsEast", 2.98f, 34.83f, 180);
            Physics.SyncTransforms();
        }

        private static void MoveBarrel(string name, Vector3 location)
        {
            var item = GameObject.Find(name).transform;
            item.position = location;
            if (PrefabUtility.IsPartOfPrefabInstance(item)) PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }

        private static void Bridge(Transform parent, Dictionary<string, Material> mats)
        {
            Transform ramp = Kit.CreateGroup(parent, "Linkspan");
            ramp.gameObject.layer = TacOpsLayers.Environment;
            Vector3 start = new(37.95f, 3.205f, -6), end = new(39.55f, 2.595f, -6);
            ramp.position = (start + end) / 2;
            ramp.rotation = Quaternion.FromToRotation(Vector3.right, end - start);
            float span = Vector3.Distance(start, end);
            void Plate(string id, float y, float z, float h, float width, string material) =>
                Kit.CreateVisualBox(id, ramp, new Vector3(0, y, z), Quaternion.identity,
                    new Vector3(span, h, width), mats["Mat_HD_" + material]);
            Plate("Grating", -.06f, 0, .12f, 2.81f, "SteelGrating");
            foreach (int side in new[] { -1, 1 })
            {
                Plate("Girder", -.109f, 1.44f * side, .218f, .16f, "DarkSteel");
                Plate("EdgePaint", -.006f, 1.38f * side, .025f, .25f, "SafetyYellow");
                Kit.CreateVisualBox("DockBumper", parent, new Vector3(37.96f, 3.45f, -6 + side * 1.85f),
                    Quaternion.identity, new Vector3(.16f, .5f, .16f), mats["Mat_HD_SafetyYellow"]);
            }
            Kit.AddSnugBoxColliderChild(ramp.gameObject, "Col_Linkspan", Vector3.down * .07f,
                new Vector3(span, .14f, 3.04f), TacOpsLayers.Environment);
        }

        private static void Customs(Transform parent, Dictionary<string, Material> mats)
        {
            parent.position = HarborCrossfire.Customs;
            void Panel(string name, float x, float y, float z, float w, float h, float d, string material, bool solid = false)
            {
                var part = Kit.CreateVisualBox(name, parent, new Vector3(x, y, z), Quaternion.identity,
                    new Vector3(w, h, d), mats["Mat_HD_" + material]);
                if (solid) part.AddComponent<BoxCollider>();
            }

            Panel("Roof", 0, 3.50f, 0, 7.42f, .20f, 3.65f, "SlateSteel", true);
            Panel("Liner", 0, 3.38f, 0, 6.78f, .04f, 2.78f, "GalvSteel");
            foreach (int sign in new[] { -1, 1 })
            {
                float z = 1.28f * sign;
                Panel("Counter", 0, .445f, z, 2.8f, .89f, .28f, "DockGateSteel", true);
                Panel("Sill", 0, .907f, z, 2.82f, .034f, .40f, "SafetyYellow", true);
                Panel("Lintel", 0, 3.27f, z, 6.80f, .26f, .29f, "DarkSteel", true);
                Panel("DripRail", 0, 3.50f, sign * 1.83f, 7.44f, .14f, .05f, "CraneOrange");
                Panel("TaskLightFrame", 0, 3.32f, sign * 1.59f, 1.54f, .12f, .23f, "DarkSteel");
                Panel("TaskLight", 0, 3.29f, sign * 1.71f, 1.34f, .06f, .04f, "LightEmissive");
                Panel("SideFascia", sign * 3.71f, 3.50f, 0, .06f, .145f, 3.66f, "CraneOrange");
                Panel("SideBrace", sign * 3.30f, 3.24f, 0, .20f, .32f, 2.32f, "DarkSteel", true);
                foreach (int jamb in new[] { -1, 1 })
                {
                    float x = jamb * 2.4f;
                    Panel("Housing", x, 1.57f, z, 2, 3.14f, .28f, "DockGateSteel", true);
                    Panel("KickPlate", x, .23f, sign * 1.429f, 1.86f, .45f, .025f, "DarkSteel");
                    Panel("Reflector", x, 2.71f, sign * 1.451f, 1.88f, .092f, .048f, "OffWhite");
                    Panel("DoorPost", jamb * 3.31f, 1.57f, z, .20f, 3.14f, .38f, "GalvSteel");
                    Panel("PostWrap", jamb * 3.31f, .86f, z, .214f, .42f, .393f, "HazardStripe");
                    Panel("Reveal", jamb * 1.43f, 1.57f, z, .09f, 3.14f, .35f, "CraneOrange");
                    for (int r = -3; r <= 3; ++r)
                        Panel("Pressing", x + r * .22f, 1.545f, sign * 1.435f, .064f, 2.13f, .04f, "SlateSteel");
                }
            }
        }

        private static bool Walk(Vector3 from, Vector3 to, float radius = .8f)
        {
            var path = new NavMeshPath();
            return NavMesh.SamplePosition(from, out var a, radius, NavMesh.AllAreas) &&
                NavMesh.SamplePosition(to, out var b, radius, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) &&
                path.status == NavMeshPathStatus.PathComplete;
        }

        private static Dictionary<string, Vector3> ReachableLandmarks()
        {
            var found = new Dictionary<string, Vector3>();
            foreach (var t in Object.FindObjectsByType<Transform>())
            {
                bool supply = t.name.StartsWith("PF_ResupplyStation_");
                if (!supply && !t.name.StartsWith("Spawn_") && !t.TryGetComponent<TacOpsCoverPoint>(out _)) continue;
                if (t.root.name == Group) continue;
                Vector3 p = t.position + (supply ? t.forward * 1.35f : Vector3.zero);
                if (Walk(Origin, p, 2)) found[t.name] = p;
            }
            return found;
        }

        public static void CheckSaved()
        {
            EditorSceneManager.OpenScene(TacOpsHarborDepotBuilder.ScenePath);
            Physics.SyncTransforms();
            Validate(ReachableLandmarks());
        }

        private static void Validate(Dictionary<string, Vector3> existing)
        {
            var errors = new List<string>();
            var added = GameObject.Find(Group).GetComponentsInChildren<TacOpsCoverPoint>();
            var squad = Object.FindAnyObjectByType<TacOpsSquadCoordinator>();
            foreach (var marker in existing) if (!Walk(Origin, marker.Value, 2f)) errors.Add(marker.Key);
            foreach (var cp in added)
                if (!squad.CoverPoints.Contains(cp) || !Walk(Origin, cp.transform.position, .58f)) errors.Add(cp.name);
            if (added.Length != 12) errors.Add("Cover node count");
            if (!Walk(new Vector3(36, 3.2f, -6), new Vector3(40.7f, 2.59f, -6))) errors.Add("Linkspan");
            if (!Walk(new Vector3(43, 0, -11), new Vector3(43, 0, -.7f))) errors.Add("Alley");
            if (!Walk(new Vector3(-4.8f, 0, 32.4f), new Vector3(4.8f, 0, 32.4f))) errors.Add("Customs doors");
            foreach (var p in new[] { HarborCrossfire.EastStack, HarborCrossfire.SouthStack })
                if (NavMesh.SamplePosition(p, out _, .45f, NavMesh.AllAreas)) errors.Add("Walkable inside stack " + p);
            if (existing.Count < 96) errors.Add("An original destination is unreachable");
            Debug.Log($"QUAY navigation old={existing.Count} spawns={existing.Keys.Count(k => k.StartsWith("Spawn_"))} supply={existing.Keys.Count(k => k.StartsWith("PF_"))} new={added.Length} errors={string.Join(", ", errors)}");
            if (errors.Count != 0) throw new InvalidOperationException("Harbor routes failed validation: " + string.Join(", ", errors));
        }
    }
}

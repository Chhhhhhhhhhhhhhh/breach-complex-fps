using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using TacOps.Contracts;
using TacOps.Weapons;
using Object = UnityEngine.Object;
using Motion = TacOps.Weapons.TacticalViewmodel.Motion;

namespace TacOps.Editor
{
    // Bakes the user's KINEMATION models into TacOps-compatible first-person and world prefabs.
    // This deliberately does not import any of the demo's input, character or gameplay scripts.
    public static class TacticalViewmodelBuilder
    {
        const string Pack = "Assets/KINEMATION/TacticalShooterPack/";
        const string Out = "Assets/Resources/TacticalFPS/";
        const string Display = "Assets/TacOps/TacticalMeshes/";
        const string Character = "Meshes/Character/Operator/";

        static TacticalLocomotion movement;
        static Mesh sleeves;

        static TacticalLocomotion BakeLocomotion()
        {
            // Only the additive weapon bone is needed. Sample it once at import so the
            // game never evaluates an extra full-body skeleton for a breathing cycle.
            const string path = Display + "Locomotion.asset";
            var result = AssetDatabase.LoadAssetAtPath<TacticalLocomotion>(path);
            if (!result) result = ScriptableObject.CreateInstance<TacticalLocomotion>();
            var obj = new GameObject("Locomotion");
            try
            {
                var root = Node(obj.transform, "root");
                var handle = Node(root, "ik_hand_gun_additive");
                TacticalLocomotion.Track Read(string file)
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Pack + "Animations/General/Character/A_FP_" + file);
                    if (!clip || !AnimationUtility.GetCurveBindings(clip).Any(b => b.path == "root/ik_hand_gun_additive"))
                        throw new InvalidDataException("Missing additive motion in " + file);
                    int steps = Mathf.CeilToInt(clip.length * 60);
                    var track = new TacticalLocomotion.Track { seconds = clip.length,
                        positions = new Vector3[steps+1], rotations = new Vector3[steps+1] };
                    root.localRotation = Quaternion.Euler(-90, 0, 0);
                    for (int i = 0; i <= steps; i++)
                    {
                        clip.SampleAnimation(obj, clip.length * i / steps);
                        track.positions[i] = handle.position;
                        var e = (handle.rotation * Quaternion.Euler(90, 0, 0)).eulerAngles;
                        track.rotations[i] = new Vector3(Mathf.DeltaAngle(0, e.x), Mathf.DeltaAngle(0, e.y), Mathf.DeltaAngle(0, e.z));
                    }
                    // The locomotion clips store the captured stage origin in the root.
                    // Keep only the cyclic displacement. Stance angles come from the game.
                    if (file == "Walk_Loop.fbx" || file == "Idle_Sprint_Loop.fbx")
                    {
                        Vector3 meanPos = Vector3.zero, meanEuler = Vector3.zero;
                        for (int i = 0; i < steps; i++)
                        {
                            meanPos += track.positions[i];
                            meanEuler += track.rotations[i];
                        }
                        for (int i = 0; i <= steps; i++)
                        {
                            track.positions[i] -= meanPos / steps;
                            track.rotations[i] -= meanEuler / steps;
                        }
                    }
                    if (track.positions.Any(v => v.magnitude > .1f) || track.rotations.Any(v => v.magnitude > 20f))
                        throw new InvalidDataException("Invalid additive range in " + file);
                    return track;
                }
                result.idle = Read("Idle_Loop.FBX");
                result.walk = Read("Walk_Loop.fbx");
                result.sprint = Read("Idle_Sprint_Loop.fbx");
                result.takeoff = Read("Jump_Start.FBX");
                result.air = Read("Jump_Loop.FBX");
                result.land = Read("Jump_End.FBX");
                if (!AssetDatabase.Contains(result)) AssetDatabase.CreateAsset(result, path);
                else EditorUtility.SetDirty(result);
                return result;
            }
            finally { Object.DestroyImmediate(obj); }
        }


        // The pack ships a mix of linear and sRGB masks. The graph consumes
        // metallic directly and inverts roughness before remapping smoothness.
        public static void EnsureLinearWeaponMasks()
        {
            const string folder = Pack + "Meshes/Weapons";
            if (!AssetDatabase.IsValidFolder(folder)) return;
            int corrected = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string name = Path.GetFileNameWithoutExtension(path);
                if (!name.EndsWith("_Roughness", StringComparison.OrdinalIgnoreCase) &&
                    !name.EndsWith("_Metallic", StringComparison.OrdinalIgnoreCase)) continue;
                if (AssetImporter.GetAtPath(path) is not TextureImporter importer || !importer.sRGBTexture) continue;
                importer.sRGBTexture = false;
                importer.SaveAndReimport();
                corrected++;
            }
            if (corrected != 0) Debug.Log($"[TacticalFPS] Reimported {corrected} weapon masks as linear data.");
        }

        [MenuItem("TacOps/Weapons/Rebuild Tactical FPS viewmodels")]
        public static void Build()
        {
            Directory.CreateDirectory(Out + "Display");
            Directory.CreateDirectory(Out + "Sights");
            Directory.CreateDirectory(Display);
            AssetDatabase.Refresh();
            EnsureLinearWeaponMasks();
            movement = BakeLocomotion();
            sleeves = null;
            foreach (string sight in new[] { "DMCO", "Holograph", "MicroRedDot", "MicroRedDot_Picatinny" })
                Sight(sight);

            Create(WeaponId.M4A1, "TR15", new Vector3(0.149f, -0.134f, 0.389f), new Vector3(0.023f, -0.097f, 0.330f));
            Create(WeaponId.MP7, "MKR9", new Vector3(0.141f, -0.142f, 0.364f), new Vector3(0.026f, -0.098f, 0.315f));
            Create(WeaponId.M1911, "WK-11_Viper", new Vector3(0.116f, -0.102f, 0.340f), new Vector3(0.017f, -0.070f, 0.283f));
            Create(WeaponId.M870, "Herrington_11-87", new Vector3(0.158f, -0.139f, 0.466f), new Vector3(0.026f, -0.098f, 0.425f));
            Create(WeaponId.KR76, "AK105", new Vector3(0.151f, -0.129f, 0.387f), new Vector3(0.026f, -0.090f, 0.349f));
            Create(WeaponId.MG55, "MX68", new Vector3(0.159f, -0.157f, 0.368f), new Vector3(0.034f, -0.113f, 0.300f));
            Create(WeaponId.SR7, "Mk14EBR", new Vector3(0.156f, -0.155f, 0.391f), new Vector3(0.030f, -0.107f, 0.333f));
            Create(WeaponId.HC50, "R08", new Vector3(0.119f, -0.104f, 0.349f), new Vector3(0.019f, -0.073f, 0.301f));
            BuildAdditionalModels();
        }

        public static void BuildAdditionalModels()
        {
            movement = AssetDatabase.LoadAssetAtPath<TacticalLocomotion>(Display + "Locomotion.asset");
            sleeves = AssetDatabase.LoadAssetAtPath<Mesh>(Display + "Sleeves.asset");
            Create(WeaponId.Chigurh, "Herrington_11-87", new Vector3(.158f,-.139f,.466f), new Vector3(.026f,-.098f,.425f));
            Create(WeaponId.Oryx, "SRM-12", new Vector3(.16f,-.155f,.412f), new Vector3(.030f,-.109f,.358f));
            AssetDatabase.SaveAssets();
        }

        static Transform Node(Transform parent, string name, Vector3 pos = default)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        static Transform Find(Transform parent, string name) =>
            parent.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        static GameObject Spawn(string path, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Pack + path);
            if (!prefab) throw new FileNotFoundException(path);
            var go = Object.Instantiate(prefab, parent, false);
            go.name = prefab.name;
            foreach (var animator in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(animator);
            return go;
        }

        static void Save(GameObject root, string path)
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
                if (r is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
                if (r.sharedMaterials.Any(m => !m || !m.shader || m.shader.name.Contains("InternalError")))
                    throw new InvalidDataException(path + " has an unbound material on " + r.name);
            }
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Viewmodel);
            if (!PrefabUtility.SaveAsPrefabAsset(root, Out + path + ".prefab")) throw new IOException(path);
        }

        static void Sight(string name)
        {
            var obj = Spawn("Prefabs/Attachments/Sights/A_" + name + ".prefab", null);
            try
            {
                // Use the original Iron Killhouse scope render texture and eye relief shader.
                if (name == "DMCO")
                {
                    var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Weapons/PF_VM_SR7.prefab");
                    var sourceLens = Find(source.transform, "SR7_PiP_Lens");
                    var lens = obj.transform.Find("Lens");
                    lens.name = "SR7_PiP_Lens";
                    lens.localRotation = sourceLens.localRotation;
                    var mesh = sourceLens.GetComponent<MeshFilter>().sharedMesh;
                    lens.localScale = Vector3.one * (.0277f / Mathf.Max(.001f, mesh.bounds.size.x));
                    lens.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                    lens.gameObject.AddComponent<MeshRenderer>().sharedMaterial = sourceLens.GetComponent<MeshRenderer>().sharedMaterial;
                }
                if (name.StartsWith("MicroRedDot", StringComparison.Ordinal))
                {
                    var glass = AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Weapons/Mat_Wpn_OpticGlass.mat");
                    if (!glass) throw new FileNotFoundException("Missing optic glass");
                    foreach (var renderer in obj.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var materials = renderer.sharedMaterials;
                        if (materials.Length != 2) continue;
                        materials[1] = glass;
                        renderer.sharedMaterials = materials;
                    }
                }
                Save(obj, "Sights/" + name);
            }
            finally { Object.DestroyImmediate(obj); }
        }

        // Only the upper ends of the sleeves follow the shoulders at the camera.
        // Keep the imported skin from the elbow to the fingers and preserve every face.
        static Mesh FirstPersonSleeves(SkinnedMeshRenderer shirt)
        {
            const string path = Display + "Sleeves.asset";
            var src = shirt.sharedMesh;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = !mesh;
            if (create) mesh = Object.Instantiate(src);
            else EditorUtility.CopySerialized(src, mesh);
            mesh.name = "Tactical Sleeves";
            var joints = shirt.bones;
            var left = joints.First(t => t.name == "lowerarm_l");
            var right = joints.First(t => t.name == "lowerarm_r");
            var midpoint = (left.parent.position + right.parent.position) * .5f;
            var bind = Matrix4x4.Translate(-midpoint) * shirt.transform.localToWorldMatrix;
            mesh.bindposes = src.bindposes.Append(bind).ToArray();
            var verts = src.vertices;
            var weights = src.boneWeights;
            for (int i = 0; i < verts.Length; i++)
            {
                var pos = shirt.transform.TransformPoint(verts[i]);
                var elbow = (pos - left.position).sqrMagnitude < (pos - right.position).sqrMagnitude ? left : right;
                var arm = elbow.parent.position - elbow.position;
                float t = Vector3.Dot(pos - elbow.position, arm) / arm.sqrMagnitude;
                float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.10f, .82f, t));
                if (w <= 0f) continue;
                var old = weights[i];
                float amount = (1f - w) / Mathf.Max(.0001f, old.weight0 + old.weight1 + old.weight2);
                var values = new[] { (old.boneIndex0, old.weight0 * amount), (old.boneIndex1, old.weight1 * amount),
                    (old.boneIndex2, old.weight2 * amount), (joints.Length, w) }.OrderByDescending(p => p.Item2).ToArray();
                weights[i] = new BoneWeight
                {
                    boneIndex0 = values[0].Item1, weight0 = values[0].Item2,
                    boneIndex1 = values[1].Item1, weight1 = values[1].Item2,
                    boneIndex2 = values[2].Item1, weight2 = values[2].Item2,
                    boneIndex3 = values[3].Item1, weight3 = values[3].Item2
                };
            }
            mesh.boneWeights = weights;
            if (create) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // Use the firearm skin and its corrective bones for knives with a compatible skeleton.
        public static GameObject MakeKnifeArms(Transform host)
        {
            sleeves = AssetDatabase.LoadAssetAtPath<Mesh>(Display + "Sleeves.asset");
            var arms = MakeArms(host, Node(host, "SleeveAnchor"));
            foreach (var skin in arms.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.shadowCastingMode = ShadowCastingMode.Off;
                skin.receiveShadows = true;
                skin.updateWhenOffscreen = true;
                if (!skin.sharedMesh || !skin.sharedMaterial)
                    throw new InvalidDataException("Unbound knife skin " + skin.name);
            }
            return arms;
        }

        static GameObject MakeArms(Transform space, Transform shoulders)
        {
            var op = Spawn(Character + "SKM_Operator.fbx", space);
            foreach (var mesh in op.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (mesh.name.StartsWith("SK_Glove")) continue;
                Object.DestroyImmediate(mesh.gameObject);
            }
            // Bind the FPP sleeves to the same skeleton as the gloves, without the torso or head.
            var fpp = Spawn(Character + "Modular/SK_Shirt_01a_FPP.FBX", null);
            var shirt = fpp.GetComponentInChildren<SkinnedMeshRenderer>();
            if (!sleeves) sleeves = FirstPersonSleeves(shirt);
            var originalBones = shirt.bones;
            shirt.sharedMesh = sleeves;
            var joints = op.GetComponentsInChildren<Transform>().GroupBy(t => t.name)
                .ToDictionary(g => g.Key, g => g.First());
            var root = joints["root"];
            shirt.bones = originalBones.Select(b => b && joints.TryGetValue(b.name, out var t) ? t : root).Append(shoulders).ToArray();
            shirt.rootBone = root;
            shirt.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Pack + Character + "Materials/M_Shirt.mat");
            shirt.transform.SetParent(op.transform, true);
            Object.DestroyImmediate(fpp);
            return op;
        }

        static void Create(WeaponId id, string code, Vector3 hip, Vector3 canted)
        {
            var model = new GameObject("Tactical_" + id);
            try
            {
                var view = model.AddComponent<TacticalViewmodel>();
                view.id = id;
                view.movement = movement;
                view.hip = hip;
                view.canted = canted;
                var space = Node(model.transform, "GripSpace");
                view.shoulders = Node(view.transform, "SleeveAnchor", new Vector3(0, -.16f, -.12f) - view.hip);
                view.operatorRoot = MakeArms(space, view.shoulders);
                var gunBone = Find(view.operatorRoot.transform, "ik_hand_gun");
                string name = id switch {
                    WeaponId.M870 => code + "_Police",
                    WeaponId.Chigurh => code + "_Chigurh",
                    WeaponId.Oryx => "Oryx_" + code,
                    _ => code
                };
                var receiver = Spawn("Prefabs/Weapons/W_" + name + ".prefab", gunBone).transform;
                receiver.name = "Receiver";
                receiver.localRotation = Quaternion.Euler(90f, 0f, 0f);
                receiver.localPosition = Vector3.zero;
                view.weaponRoot = receiver.Cast<Transform>().First(t => t.name.StartsWith("SKM_")).gameObject;
                view.cameraTrack = Node(Node(model.transform, "CameraMotion"), "root");

                var clips = Directory.GetFiles(Pack + "Animations/" + code, "*", SearchOption.AllDirectories)
                    .Where(x => x.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    .ToDictionary(x => Path.GetFileNameWithoutExtension(x), x => AssetDatabase.LoadAssetAtPath<AnimationClip>(x.Replace('\\', '/')));
                AnimationClip Clip(string track, params string[] suffixes)
                {
                    foreach (string s in suffixes)
                        if (clips.TryGetValue("A_" + track + "_" + code + "_" + s, out var clip)) return clip;
                    return null;
                }
                Motion Pair(params string[] actions)
                {
                    var m = new Motion { hands = Clip("FP", actions), mechanism = Clip("W", actions), camera = Clip("Cam", actions) };
                    if (m.camera)
                    {
                        m.camera.SampleAnimation(view.cameraTrack.parent.gameObject, 0f);
                        m.cameraRest = view.cameraTrack.localRotation;
                    }
                    else m.cameraRest = Quaternion.identity;
                    return m;
                }
                Motion General(string action)
                {
                    var m = new Motion {
                        hands = GeneralClip("Character", "FP", action),
                        camera = GeneralClip("Camera", "Cam", action)
                    };
                    m.camera.SampleAnimation(view.cameraTrack.parent.gameObject, 0f);
                    m.cameraRest = view.cameraTrack.localRotation;
                    return m;
                }
                AnimationClip GeneralClip(string folder, string track, string action)
                {
                    string path = Pack + "Animations/General/" + folder + "/A_" + track + "_" + action + ".FBX";
                    var motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    if (!motion) throw new InvalidDataException("Missing general action " + path);
                    return motion;
                }
                Motion Required(string suffix)
                {
                    var m = Pair(suffix);
                    if (!m.hands || !m.camera || (!m.mechanism && id != WeaponId.M1911))
                        throw new InvalidDataException("Incomplete action " + code + " " + suffix);
                    return m;
                }
                view.pickup = General("Pickup");
                view.pushDoor = General("Push_Door");
                if (id == WeaponId.M1911)
                {
                    view.fastDraw = Required("Quick_Draw");
                    view.fastHolster = Required("Quick_Holster");
                }
                if (id == WeaponId.MP7) view.firstEquip = Required("Equip");
                if (id == WeaponId.M870)
                {
                    view.install = Required("Suppressor_Attach");
                    view.remove = Required("Suppressor_Detach");
                    view.suppressorJoint = Find(view.weaponRoot.transform, "Suppressor");
                    if (!view.suppressorJoint) throw new InvalidDataException("Missing Police silencer joint");
                }
                if (id == WeaponId.Oryx)
                {
                    view.install = Required("Bipod_Deploy");
                    view.remove = Required("Bipod_Stow");
                    view.bipodIdle = Clip("W", "Bipod_Idle");
                    view.bipodArms = new[] { Find(receiver, "BipodArm1"), Find(receiver, "BipodArm2") };
                    if (!view.bipodIdle || view.bipodArms.Any(x => !x))
                        throw new InvalidDataException("Missing Oryx bipod joints");
                }
                view.idle = Pair("Idle", "Idle_Pose", "Idle_Pose_Non_Grip");
                view.draw = Pair("Draw");
                if (!view.idle.mechanism) view.idle.mechanism = view.draw.mechanism;
                view.holster = Pair("Holster");
                if (id == WeaponId.HC50)
                {
                    // A_FP_Pistol_Quick_* is the *other* hand retaining a TR15.
                    // Keep R08's cylinder and hand geometry, use the matching
                    // short camera track and omit the trailing held frames.
                    Motion Rapid(Motion source, string action)
                    {
                        var cam = GeneralClip("Camera","Cam","Pistol_Quick_" + action);
                        cam.SampleAnimation(view.cameraTrack.parent.gameObject,0f);
                        return new Motion { hands=source.hands, mechanism=source.mechanism,
                            camera=cam, cameraRest=view.cameraTrack.localRotation };
                    }
                    view.fastDraw = Rapid(view.draw, "Draw");
                    view.fastHolster = Rapid(view.holster, "Holster");
                }
                view.inspect = Pair("Inspect");
                view.check = Pair("Mag_Check", "MagCheck", "AmmoCheck", "Ammo_Check");
                view.fire = Pair("Fire", "Fire_Belt");
                view.lastShot = Pair("Fire_Out", "Fire_Empty", "Empty");
                view.lastShot.hands = view.fire.hands;
                view.lastShot.camera = view.fire.camera;
                view.lastShot.cameraRest = view.fire.cameraRest;
                view.cartridges = Clip("W", "Fire_Cartridges");
                view.reloads = id switch
                {
                    WeaponId.M870 or WeaponId.Chigurh => new[] { Pair("Reload_Tac_Start"), Pair("Reload_Empty_Start"), Pair("Reload_Loop"), Pair("Reload_End") },
                    WeaponId.MG55 => new[] { Pair("Reload_01"), Pair("Reload_02"), Pair("Reload_03") },
                    WeaponId.HC50 => Enumerable.Range(1, 8).Select(n => Pair("Reload_0" + n)).ToArray(),
                    _ => new[] { Pair("Reload_Tac", "Reload_Tactical"), Pair("Reload_Empty") }
                };
                if (!view.idle.hands || !view.idle.mechanism || !view.fire.mechanism || !view.draw.hands ||
                    !view.holster.hands || !view.inspect.hands || view.reloads.Any(x => !x.hands || !x.mechanism))
                    throw new InvalidDataException("Incomplete animation set for " + code);

                // Player builds require an Animator on each generic clip sampling root.
                foreach (GameObject sampleRoot in new[] { view.operatorRoot, view.weaponRoot, view.cameraTrack.parent.gameObject })
                {
                    var animator = sampleRoot.AddComponent<Animator>();
                    animator.applyRootMotion = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                view.Sample(view.idle, 0f);
                space.localRotation = Quaternion.Inverse(receiver.rotation);
                space.localPosition = -receiver.position;
                AlignMagazines(receiver, id);
                AddSockets(receiver, id, name);
                Save(model, id.ToString());

                // The revolver parks its spare speedloader behind the camera. Keep it
                // in the animated rig, but exclude the offscreen prop from the static bake.
                if (id == WeaponId.HC50)
                {
                    var loader = Find(receiver, "Speedloader");
                    loader.position = Find(receiver, "Cylinder").position;
                    loader.localScale = Vector3.zero;
                }
                BakeDisplay(receiver, id);
                Debug.Log($"[TacticalFPS] {id} <- {code} | {clips.Count} clips, {view.reloads.Length} reload phases/variants");
            }
            finally { Object.DestroyImmediate(model); }
        }

        // The separate magazine FBXs share a modelling axis, but each animated socket
        // has its own rest rotation. Solve in receiver space after sampling the idle clip.
        // Leave the socket curves (including the MKR9's secondary magazine) untouched.
        static void AlignMagazines(Transform receiver, WeaponId id)
        {
            int expected = id switch
            {
                WeaponId.MP7 => 2,
                WeaponId.M4A1 or WeaponId.KR76 or WeaponId.SR7 or WeaponId.M1911 or WeaponId.Oryx => 1,
                _ => 0
            };
            if (expected == 0) return;
            var skins = receiver.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => r.name.StartsWith("SKM_", StringComparison.Ordinal) &&
                            r.name.IndexOf("_Mag", StringComparison.OrdinalIgnoreCase) >= 0)
                .ToArray();
            if (skins.Length != expected)
                throw new InvalidDataException($"{id}: expected {expected} magazine meshes, found {skins.Length}");

            int seated = 0;
            foreach (var skin in skins)
            {
                var mount = skin.transform.parent;
                if (!mount || mount.name != skin.name)
                    throw new InvalidDataException($"{id}: missing magazine instance root {skin.name}");
                mount.rotation = receiver.rotation * Quaternion.Euler(-90f, 0f, 0f);
                if (Quaternion.Angle(mount.localRotation, Quaternion.identity) < .01f)
                    mount.localRotation = Quaternion.identity;
                if (mount.lossyScale.sqrMagnitude < .0001f) continue;
                if (!skin.enabled || !skin.gameObject.activeInHierarchy || !skin.sharedMesh)
                    throw new InvalidDataException($"{id}: disabled magazine {skin.name}");

                // Check actual skinned geometry so a sideways or buried magazine fails
                // the build even when a renderer is present and enabled.
                var mesh = new Mesh();
                try
                {
                    skin.BakeMesh(mesh, false);
                    var toReceiver = receiver.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                    var points = mesh.vertices;
                    if (points.Length == 0) throw new InvalidDataException($"{id}: empty magazine mesh");
                    var bounds = new Bounds(toReceiver.MultiplyPoint3x4(points[0]), Vector3.zero);
                    foreach (var v in points) bounds.Encapsulate(toReceiver.MultiplyPoint3x4(v));
                    // The five-round Oryx magazine is nearly square in profile.
                    float minRatio = id == WeaponId.Oryx ? 1.01f : 1.20f;
                    if (bounds.size.y < minRatio * bounds.size.z || bounds.min.y > -.10f ||
                        Mathf.Abs(bounds.center.x) > .02f || bounds.max.y < -.065f)
                        throw new InvalidDataException($"{id}: magazine outside well {bounds}");
                    seated++;
                }
                finally { Object.DestroyImmediate(mesh); }
            }
            if (seated != 1) throw new InvalidDataException($"{id}: expected one seated magazine, got {seated}");
        }

        static void AddSockets(Transform receiver, WeaponId id, string code)
        {
            Vector3 Mount(string name, Vector3 fallback)
            {
                var mount = Find(receiver, name);
                return mount ? receiver.InverseTransformPoint(mount.position) : fallback;
            }
            var rail = Mount("ScopeMount", Mount("SightSocket", new Vector3(0f, .042f, -.105f)));
            Node(receiver, "TacticalRail", rail);
            var grip = Mount("GripMount", Mount("UnderbarrelSocket", new Vector3(0, -.025f, .154f)));
            Node(receiver, "TacticalGrip", grip);
            var laser = Node(receiver, "TacticalLaser", Mount("UnderbarrelMount", grip + new Vector3(0f, 0f, .075f)));
            // Keep the beam origin stable when the attachment container is recreated.
            float emitterScale = LoadoutSlotRules.IsPistolWeapon(id) ? .80f : 1f;
            Node(laser, "LaserEmitter", new Vector3(.005f * emitterScale, -.009f, .041f * emitterScale));
            var muzzle = id == WeaponId.HC50 ? new Vector3(0, 0, .1887f) : new Vector3(0, .025f, .4872f);
            Node(receiver, "MuzzleSocket", Mount("MuzzleMount", muzzle));
            Node(receiver, "EjectSocket", new Vector3(.021f, rail.y - .016f, rail.z + .038f));
            var eye = Mount("AimPoint", Vector3.zero);
            if (id == WeaponId.M4A1 || id == WeaponId.MP7 || id == WeaponId.MG55 || id == WeaponId.Oryx)
            {
                var iron = Spawn("Prefabs/Attachments/Sights/A_" + code + "_IronSights.prefab", receiver);
                iron.name = "TacticalIron";
                iron.transform.localPosition = rail;
                eye = receiver.InverseTransformPoint(Find(iron.transform, "AimPoint").position);
            }
            eye.z = rail.z;
            Node(receiver, "OpticSightAnchor", eye);
        }

        // The loadout turntable and world pickups use rigid meshes. Freeze the same
        // authored idle pose once in the Editor, leaving no arms or Animator on pickups.
        static void BakeDisplay(Transform receiver, WeaponId id)
        {
            var root = new GameObject("Display_" + id);
            try
            {
                var holder = Node(root.transform, "Receiver");
                foreach (Transform socket in receiver)
                {
                    if (socket.name.StartsWith("SKM_") || socket.name == "TacticalIron") continue;
                    Node(holder, socket.name, socket.localPosition);
                }
                var iron = Node(holder, "TacticalIron");
                int index = 0;
                foreach (Renderer r in receiver.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.transform.lossyScale.sqrMagnitude < .0001f) continue;
                    var parent = receiver.Find("TacticalIron") && r.transform.IsChildOf(receiver.Find("TacticalIron")) ? iron : holder;
                    var part = Node(parent, "Tactical_" + index, receiver.InverseTransformPoint(r.transform.position));
                    part.localRotation = Quaternion.Inverse(receiver.rotation) * r.transform.rotation;
                    part.localScale = r.transform.lossyScale;
                    var filter = part.gameObject.AddComponent<MeshFilter>();
                    if (r is SkinnedMeshRenderer skin)
                    {
                        string path = Display + id + "_" + index + ".asset";
                        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                        bool create = !mesh;
                        if (create) mesh = new Mesh { name = id + "_" + index };
                        skin.BakeMesh(mesh, false);
                        if (create) AssetDatabase.CreateAsset(mesh, path);
                        else EditorUtility.SetDirty(mesh);
                        filter.sharedMesh = mesh;
                    }
                    else filter.sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
                    part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
                    index++;
                }
                if (index == 0) throw new InvalidDataException("No geometry for " + id);
                Save(root, "Display/" + id);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}

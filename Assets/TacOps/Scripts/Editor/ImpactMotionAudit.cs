using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using TacOps.AI;
using TacOps.Contracts;
using Object = UnityEngine.Object;

namespace TacOps.Editor
{
    // Run in batch with -executeMethod TacOps.Editor.ImpactMotionAudit.Check.
    public static class ImpactMotionAudit
    {
        const string Rifleman = "Assets/TacOps/Prefabs/Enemies/PF_Enemy_Rifleman.prefab";
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        static readonly Type Rig = typeof(TacOpsEnemyRagdoll);

        static void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("[Impact] " + name);
        }

        static Vector3 Spin(Vector3 speed, float side = 0f, float support = 1f)
        {
            return (Vector3)Rig.GetMethod("StrideSpin", Static).Invoke(null,
                new object[]{speed, Vector3.right, side, support});
        }

        static (Vector3 speed, Vector3 spin) Contact(Vector3 velocity, Vector3 normal, bool wall,
            Vector3 angular = default)
        {
            object[] args = {velocity, angular, normal, 5f, wall};
            Rig.GetMethod("TransferContact", Static).Invoke(null, args);
            return ((Vector3)args[0],(Vector3)args[1]);
        }

        public static void Check()
        {
            var speed = Vector3.forward * 6f;
            Require(Spin(Vector3.zero) == Vector3.zero, "stationary body");
            Require(Spin(speed, 1f, 0f) == Vector3.zero, "airborne stride");
            Require(Spin(speed).x > 1 && Spin(-speed).x < -1, "reversing stride");
            Require(Spin(Vector3.left*6f).z > 1, "sideways stride");
            Require(Spin(speed,1).x > Spin(speed).x, "trip on running leg");
            Require(Spin(speed,1).z < 0 && Spin(speed,-1).z > 0, "hit side");
            Require(Spin(Vector3.one*16,1).magnitude < 2.66f, "spin bound");
            var wall = Contact(new Vector3(3,-2,-5),Vector3.forward,true);
            Require(wall.speed.x == 3 && wall.speed.y == -2 && wall.speed.z < 0
                && wall.speed.z > -3, "wall slide preserves gravity");
            var ground = Contact(speed,Vector3.up,false);
            Require(ground.speed.z < 6 && ground.spin.x > 1, "slide transfers to roll");
            Require(Contact(Vector3.down*3,Vector3.up,false).spin == Vector3.zero,"vertical fall");
            Require(Contact(speed,Vector3.up,false,Vector3.right*5).spin.x == 5,"existing spin");
            CheckBrace();
            Debug.Log("[Impact] PASS stride, contact response and rifleman support");
        }

        // Play-mode probe. Use the actual prefab's bone lengths and bind pose, without
        // instantiating AI, NavMesh agents or player-facing visuals on the current map.
        public static void Simulate()
        {
            Require(Application.isPlaying, "call Simulate only during Play mode");
            Scene scene = SceneManager.CreateScene("Ragdoll verification",new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var physics = scene.GetPhysicsScene();
            var root = new GameObject("Impact fixtures");
            SceneManager.MoveGameObjectToScene(root, scene);
            void Solid(Vector3 center,Vector3 size)
            {
                var go = new GameObject("Impact obstacle");
                go.transform.SetParent(root.transform, false);
                go.layer = TacOpsLayers.Environment;
                var box = go.AddComponent<BoxCollider>();
                box.center = center;
                box.size = size;
            }
            void CopyBones(Transform original, Transform parent)
            {
                var bone = new GameObject(original.name).transform;
                bone.SetParent(parent,false);
                bone.localPosition = original.localPosition;
                bone.localRotation = original.localRotation;
                bone.localScale = original.localScale;
                foreach (Transform child in original) CopyBones(child,bone);
            }
            try
            {
                Solid(new Vector3(0,-.2f,2),new Vector3(28,.4f,40));
                Solid(new Vector3(4,2,1.95f),new Vector3(6,4,.5f));
                Transform template = AssetDatabase.LoadAssetAtPath<GameObject>(Rifleman).transform;
                var fixedStep = Rig.GetMethod("FixedUpdate",Instance);
                foreach (bool wall in new[]{false,true})
                {
                    var actor = new GameObject("Test rifleman");
                    actor.transform.SetParent(root.transform,false);
                    actor.transform.position = new Vector3(wall?4:-4,.04f,0);
                    foreach (Transform child in template) CopyBones(child,actor.transform);
                    var ragdoll = actor.AddComponent<TacOpsEnemyRagdoll>();
                    var bones = actor.GetComponentsInChildren<Rigidbody>();
                    Require(bones.Length==11,"rifleman body count");
                    var hips = bones.First(b=>b.name=="Hips");
                    var struck = bones.First(b=>b.name==(wall?"Chest":"Shin_L"));
                    Vector3 start = hips.position;
                    ragdoll.ActivateRagdoll(struck.position,Vector3.forward,16, struck.transform,
                        Vector3.forward*6f, fatalHitZone:wall?HitZone.Torso:HitZone.Limb, weaponAlreadyDropped:true);
                    // Suppress the impact one-shot, the physical contact path stays live.
                    Rig.GetField("_landed",Instance).SetValue(ragdoll,true);
                    float furthest = 0f;
                    var contact = new Collider[1];
                    int supported = 0;
                    for (int i=0;i<144;i++)
                    {
                        fixedStep.Invoke(ragdoll,null);
                        physics.Simulate(1f/90f);
                        furthest = Mathf.Max(furthest,hips.position.z);
                        // At the wall a forearm or bent leg can support the torso without a
                        // hard pelvis impact. Check the actual rig against a thin floor slab
                        // over the last half-second, independent of sound and roll thresholds.
                        if (i>=99 && physics.OverlapBox(new Vector3(start.x,0,2),
                            new Vector3(3.8f,.03f,12),contact,Quaternion.identity,
                            TacOpsLayers.RagdollMask,QueryTriggerInteraction.Ignore)>0) supported++;
                    }
                    bool hitWall = (bool)Rig.GetField("_wallContact",Instance).GetValue(ragdoll);
                    bool hitFloor = (bool)Rig.GetField("_floorContact",Instance).GetValue(ragdoll);
                    Debug.Log($"[Impact] play wall={wall} start={start:F3} hips={hips.position:F3} maxZ={furthest:F3} wallContact={hitWall} hardLanding={hitFloor} supported={supported}/45");
                    Require(supported >= 30 && hips.position.y > 0 && hips.position.y < .53f,"ground support");
                    if (!wall) Require(hitFloor,"running fall must reach the torso impact path");
                    Require(wall ? hitWall && furthest < 1.8f : !hitWall && furthest>1.8f,"inertia and wall containment");
                    actor.SetActive(false);
                }
            }
            finally
            {
                root.SetActive(false);
                SceneManager.UnloadSceneAsync(scene);
            }
        }

        static void CheckBrace()
        {
            var root = new GameObject("Impact test");
            root.SetActive(false);
            try
            {
                var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Rifleman),root.transform);
                var pose = go.GetComponent<TacOpsEnemyAnimator>();
                var bones = go.GetComponentsInChildren<Transform>(true);
                Transform Bind(string field,string name)
                {
                    var bone = bones.First(t=>t.name == name);
                    typeof(TacOpsEnemyAnimator).GetField(field,Instance).SetValue(pose,bone);
                    return bone;
                }
                var hips = Bind("_hips","Hips");
                Bind("_thighL","Thigh_L");Bind("_thighR","Thigh_R");
                var shin = Bind("_shinL","Shin_L");Bind("_shinR","Shin_R");
                Bind("_footL","Foot_L");
                var planted = Bind("_footR","Foot_R");
                var before = hips.position;
                var ankle = planted.position;
                pose.TriggerHitReaction(HitZone.Limb, Vector3.back, go.transform.position + Vector3.right*.2f,
                    false,true,false,1f,Vector3.forward*5,shin);
                var brace = typeof(TacOpsEnemyAnimator).GetMethod("BraceOnImpact",Instance);
                typeof(TacOpsEnemyAnimator).GetMethod("SetDuelPose",Instance).Invoke(pose,new object[]{Vector3.forward,1f,0f,0f,0f});
                brace.Invoke(pose,new object[]{1f,0f});
                Require(hips.position == before,"slide ignores standing leg bend");
                typeof(TacOpsEnemyAnimator).GetMethod("SetDuelPose",Instance).Invoke(pose,new object[]{Vector3.zero,0f,0f,0f,0f});
                brace.Invoke(pose,new object[]{1f,0f});
                var change = go.transform.InverseTransformDirection(hips.position - before);
                Require(change.x > .04f && change.y < -.06f,"left shin shifts weight to right");
                Require(Vector3.Distance(ankle,planted.position)<.012f,"support boot position");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace TacOps.AI
{
    // Baked against the shared rest pose. Only the three original character skins are
    // affected. The weapon mount, aim sockets, hit volumes and ragdoll remain independent.
    [PreferBinarySerialization]
    public sealed class OperatorWardrobe : ScriptableObject
    {
        [Serializable]
        public sealed class Outfit
        {
            public string model;
            public string[] joints;
            public Mesh near, far;
            public Mesh fieldWeapon;
        }

        public Material surface;
        public Outfit[] outfits;
        static OperatorWardrobe cache;

        // Grip space on the third-person rig: -Y along the barrel, +Z above the rail.
        // The support socket denotes contact on the gun, not the wrist pivot.
        public static Vector3 WristOffset(float reach)
        {
            if (reach > .32f) return new Vector3(-.081f,.059f,-.043f);
            return new Vector3(-.046f,.072f,reach < .21f ? -.045f : -.023f);
        }

        public static readonly Quaternion SupportBasis = Quaternion.LookRotation(
            new Vector3(-.16f,.36f,.92f),new Vector3(.47f,-.8f,.39f));

        public static LODGroup Fit(GameObject actor, string role)
        {
            if (!cache) cache = Resources.Load<OperatorWardrobe>("Encore/Operators");
            if (!cache || !cache.surface || !cache.surface.shader.isSupported) return null;
            Transform model = actor.transform.Find("Model");
            if (!model) return null;

            SkinnedMeshRenderer gear = null, uniform = null, body = null;
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name.StartsWith("Gear_", StringComparison.Ordinal)) gear = r;
                else if (r.name.StartsWith("Uniform_", StringComparison.Ordinal)) uniform = r;
                else if (r.name.StartsWith("Body_", StringComparison.Ordinal)) body = r;
            }
            if (!gear || !uniform || !body) return null;
            string id = gear.name.Substring(5);
            if (role == "Commander" || actor.name.StartsWith("PF_Enemy_Commander", StringComparison.Ordinal))
                id = "Commander";
            foreach (var outfit in cache.outfits)
            {
                if (outfit.model != id || !outfit.near || !outfit.far) continue;
                var map = new Dictionary<string, Transform>(StringComparer.Ordinal);
                foreach (var t in model.GetComponentsInChildren<Transform>(true)) map.TryAdd(t.name, t);
                var bones = new Transform[outfit.joints.Length];
                for (int i = 0; i < bones.Length; i++)
                    if (!map.TryGetValue(outfit.joints[i], out bones[i])) return null;
                // Reuse both sibling renderers in their identical bind frame. A live mesh
                // swap can invalidate the skinning buffer for an entire rendered frame.
                void Configure(SkinnedMeshRenderer r, Mesh mesh)
                {
                    var bounds = gear.localBounds;
                    r.bones = bones;
                    r.rootBone = gear.rootBone;
                    r.sharedMaterials = new[] { cache.surface };
                    r.sharedMesh = mesh;
                    r.localBounds = bounds;
                    r.enabled = true;
                }
                Configure(gear, outfit.near);
                Configure(uniform, outfit.far);
                body.enabled = false;
                var group = model.gameObject.AddComponent<LODGroup>();
                group.localReferencePoint = new Vector3(0, .99f, 0);
                group.size = 1.93f;
                group.fadeMode = LODFadeMode.None;
                Renderer[] near={gear};
                Renderer[] far={uniform};
                if(outfit.fieldWeapon && map.TryGetValue("WeaponMount_R",out var mount))
                {
                    // The base weapon already follows this socket. Include it only in the
                    // distance group, never underneath the close weapon. Both remain on
                    // the same mount for respawn, hit flashes and weapon drop cleanup.
                    var baseWeapon=mount.GetComponentInChildren<MeshRenderer>(true);
                    if (baseWeapon && baseWeapon.name.StartsWith("Weapon_",StringComparison.Ordinal))
                    {
                        var part=new GameObject("Weapon_Fittings"){layer=baseWeapon.gameObject.layer};
                        part.transform.SetParent(mount,false);
                        part.AddComponent<MeshFilter>().sharedMesh=outfit.fieldWeapon;
                        var finish=part.AddComponent<MeshRenderer>();
                        finish.sharedMaterial=cache.surface;
                        near=new Renderer[]{gear,finish};
                        far=new Renderer[]{uniform,baseWeapon};
                    }
                }
                // Relative screen height also accounts for scope magnification.
                group.SetLODs(new[]
                {
                    new LOD(.071f, near),
                    new LOD(0f, far)
                });
                var animator=actor.GetComponentInChildren<TacOpsEnemyAnimator>(true);
                if (animator) animator.UseFittedGrip=true;
                return group;
            }
            return null;
        }
    }
}

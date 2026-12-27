using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Weapons
{
    /// <summary>
    /// Cookable M67 tactical frag grenade.
    /// Uses ContinuousDynamic Rigidbody on Layer 12 (Projectile), plays velocity-scaled bounce SFX,
    /// and detonates with occlusion-checked radial damage, close-range self-blast reliability,
    /// rb.WakeUp() + AddExplosionForce, VFX, audible AI threat ping, and camera trauma.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TacOpsFragGrenade : MonoBehaviour
    {
        private const float CloseRangeSelfBlastExemptMeters = 2.0f;

        [Header("Blast Tuning")]
        [SerializeField] private float blastRadius = 7.0f;
        [SerializeField] private float maxDamage = 175f;
        [SerializeField] private float minDamage = 25f;
        [SerializeField] private float selfDamageScale = 0.72f;
        [SerializeField] private float explosionForce = 520f;
        [SerializeField] private float upwardsModifier = 1.35f;
        [SerializeField] private float cameraTraumaStrength = 0.95f;

        [Header("Audio")]
        [SerializeField] private float minBounceSpeed = 1.4f;
        [SerializeField] private float bounceAudioCooldown = 0.09f;

        private static readonly Collider[] OverlapBuffer = new Collider[192];
        private static readonly HashSet<IDamageable> UniqueDamageables = new HashSet<IDamageable>();
        private static readonly HashSet<Rigidbody> UniqueRigidbodies = new HashSet<Rigidbody>();
        private static readonly List<TacOpsFragGrenade> ActiveGrenadeList = new List<TacOpsFragGrenade>(8);

        private static PhysicsMaterial s_SharedBounceMaterial;
        private static Material s_FallbackBodyMat;
        private static Material s_FallbackFuseMat;

        private Rigidbody _rb;
        private GameObject _owner;
        private bool _isPlayerOwned = true;
        private float _fuseRemaining = 4.0f;
        private bool _armed;
        int _lanGrenade;
        private bool _detonated;
        private float _lastBounceAudioTime = -10f;

        public static IReadOnlyList<TacOpsFragGrenade> ActiveGrenades => ActiveGrenadeList;
        public float FuseRemaining => _fuseRemaining;
        public float BlastRadius => blastRadius;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ActiveGrenadeList.Clear();
            s_SharedBounceMaterial = null;
            s_FallbackBodyMat = null;
            s_FallbackFuseMat = null;
        }

        private void Awake()
        {
            if (selfDamageScale < 0.70f)
            {
                selfDamageScale = 0.72f;
            }
            _rb = GetComponent<Rigidbody>();
            ConfigurePhysicsBody();
        }

        private void OnEnable()
        {
            if (!ActiveGrenadeList.Contains(this))
            {
                ActiveGrenadeList.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveGrenadeList.Remove(this);
        }

        private void ConfigurePhysicsBody()
        {
            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Projectile);

            if (_rb != null)
            {
                _rb.mass = 0.42f;
                _rb.linearDamping = 0.15f;
                _rb.angularDamping = 0.35f;
                _rb.useGravity = true;
                _rb.isKinematic = false;
                _rb.interpolation = RigidbodyInterpolation.Interpolate;
                _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }

            Collider col = GetComponent<Collider>() ?? GetComponentInChildren<Collider>();
            if (col == null)
            {
                SphereCollider sphere = gameObject.AddComponent<SphereCollider>();
                sphere.radius = 0.065f;
                col = sphere;
            }

            if (col is MeshCollider meshCol)
            {
                meshCol.convex = true;
            }

            col.isTrigger = false;
            if (col.sharedMaterial == null)
            {
                if (s_SharedBounceMaterial == null)
                {
                    s_SharedBounceMaterial = new PhysicsMaterial("TacOps_FragBounce")
                    {
                        bounciness = 0.38f,
                        dynamicFriction = 0.48f,
                        staticFriction = 0.55f,
                        bounceCombine = PhysicsMaterialCombine.Maximum,
                        frictionCombine = PhysicsMaterialCombine.Average
                    };
                }
                col.sharedMaterial = s_SharedBounceMaterial;
            }
        }

        public void Initialize(
            GameObject owner,
            bool isPlayerOwned,
            float remainingFuseSeconds,
            Vector3 initialVelocity,
            Vector3 angularVelocity)
        {
            if (LanRoom.Playing)
            {
                if (LanRoom.Current.Host)
                    _lanGrenade=LanRoom.Current.Launch(owner,transform.position,initialVelocity,remainingFuseSeconds);
                else if (isPlayerOwned)
                {
                    LanRoom.Current.Launch(owner,transform.position,initialVelocity,remainingFuseSeconds);
                    _detonated=true;
                    Destroy(gameObject);
                    return;
                }
            }
            _owner = owner;
            _isPlayerOwned = isPlayerOwned;
            _fuseRemaining = Mathf.Max(0.05f, remainingFuseSeconds);
            _armed = true;
            _detonated = false;

            if (_rb == null)
            {
                _rb = GetComponent<Rigidbody>();
                ConfigurePhysicsBody();
            }

            if (_rb != null)
            {
                _rb.WakeUp();
                _rb.linearVelocity = initialVelocity;
                _rb.angularVelocity = angularVelocity;
            }
        }

        private void Update()
        {
            if (!_armed || _detonated)
            {
                return;
            }

            if (TacOpsServices.GameLoop != null && TacOpsServices.GameLoop.CurrentState != GameState.Playing)
            {
                return;
            }

            _fuseRemaining -= Time.deltaTime;
            if (_fuseRemaining <= 0f)
            {
                Detonate();
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_detonated || collision == null)
            {
                return;
            }

            float impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed < minBounceSpeed || Time.time - _lastBounceAudioTime < bounceAudioCooldown)
            {
                return;
            }

            _lastBounceAudioTime = Time.time;
            float volume = Mathf.Clamp01(Mathf.InverseLerp(minBounceSpeed, 14f, impactSpeed));
            TacOpsServices.Audio?.PlayOneShot(
                SoundEventId.GrenadeBounce,
                transform.position,
                Mathf.Lerp(0.28f, 0.85f, volume),
                Random.Range(0.92f, 1.12f));
        }

        public void Detonate()
        {
            if (_detonated)
            {
                return;
            }

            _detonated = true;
            ActiveGrenadeList.Remove(this);
            Vector3 blastOrigin = transform.position;
            if (LanRoom.Playing && LanRoom.Current.Host) LanRoom.Current.Blast(_lanGrenade,blastOrigin);
            Vector3 rayOrigin = blastOrigin + Vector3.up * 0.22f;

            // Visual, audio, audible AI threat & camera trauma burst
            TacOpsServices.Vfx?.SpawnExplosion(blastOrigin, blastRadius);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.ExplosionFrag, blastOrigin, 1.0f, Random.Range(0.95f, 1.05f));
            TacOpsServices.Audio?.TriggerDuck(1.0f, 0.45f);
            TacOpsEvents.RaiseCameraImpulseRequested(cameraTraumaStrength, blastOrigin);
            TacOpsEvents.RaiseAudibleThreatEmitted(blastOrigin, blastRadius * 4.5f, _isPlayerOwned);
            if (LanRoom.InRound && !LanRoom.Current.Host) { Destroy(gameObject); return; }

            int hitCount = Physics.OverlapSphereNonAlloc(
                blastOrigin,
                blastRadius,
                OverlapBuffer,
                TacOpsLayers.ExplosionTargetMask,
                QueryTriggerInteraction.Ignore);

            UniqueDamageables.Clear();
            UniqueRigidbodies.Clear();

            bool scoredAnyHostileHit = false;
            bool scoredAnyHostileKill = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = OverlapBuffer[i];
                if (col == null) continue;

                // Collect rigidbodies for explosion impulse (ragdolls, props, debris)
                Rigidbody targetRb = col.attachedRigidbody;
                if (targetRb != null && targetRb != _rb && !targetRb.isKinematic)
                {
                    UniqueRigidbodies.Add(targetRb);
                }

                // Resolve root-most IDamageable so multi-hitbox characters receive splash damage ONCE
                IDamageable damageable = ResolveRootDamageable(col, out Transform damageRoot);
                if (damageable == null || !damageable.IsAlive || !UniqueDamageables.Add(damageable))
                {
                    continue;
                }

                Vector3 targetPoint = col.bounds.center;
                if (damageRoot != null)
                {
                    // Aim LOS check toward torso height if collider is on root capsule
                    targetPoint = damageRoot.position + Vector3.up * 0.95f;
                }

                Vector3 toTarget = targetPoint - blastOrigin;
                float distance = toTarget.magnitude;
                bool isSelfHit = _owner != null && damageRoot != null && (damageRoot.gameObject == _owner || damageRoot.IsChildOf(_owner.transform));
                float effectiveDist = isSelfHit && damageRoot != null
                    ? Mathf.Min(distance, Vector3.Distance(damageRoot.position, blastOrigin))
                    : distance;
                if (effectiveDist > blastRadius)
                {
                    continue;
                }

                Vector3 dir = distance > 0.001f ? toTarget / distance : Vector3.up;
                bool exemptCloseSelfBlast = isSelfHit && effectiveDist < CloseRangeSelfBlastExemptMeters;

                // Occlusion check against world geometry (ignores target's own hierarchy; close-range self-blast is exempt)
                if (!exemptCloseSelfBlast && IsOccludedByCover(rayOrigin, targetPoint, damageRoot))
                {
                    continue;
                }

                float t = Mathf.Clamp01(effectiveDist / Mathf.Max(0.1f, blastRadius));
                float damage = Mathf.Lerp(maxDamage, minDamage, t * t);
                if (isSelfHit)
                {
                    damage *= selfDamageScale;
                }

                DamageInfo info = new DamageInfo
                {
                    Amount = damage,
                    Point = targetPoint,
                    Normal = -dir,
                    Direction = dir,
                    Impulse = explosionForce * (1f - t * 0.65f) * 0.06f,
                    HitZone = HitZone.Torso,
                    WeaponId = WeaponId.FragM67,
                    SourcePosition = blastOrigin,
                    Attacker = _owner,
                    IsPlayerSource = _isPlayerOwned,
                    IsExplosive = true,
                    IsMelee = false
                };

                HitResult result = damageable.ApplyDamage(info);
                if (result.Accepted && _isPlayerOwned && !isSelfHit)
                {
                    scoredAnyHostileHit = true;
                    if (result.Killed)
                    {
                        scoredAnyHostileKill = true;
                    }
                    TacOpsEvents.RaiseHitConfirmed(result);
                }
            }

            // Close-range owner/player direct fallback: guarantees standing on your own frag grenade
            // or overcooking it in-hand deals real lethal self-blast damage even if dense destructible
            // wall colliders crowd the overlap sphere or a floor trim clips the LOS ray!
            if (_owner != null)
            {
                IDamageable ownerDamageable = _owner.GetComponent<IDamageable>()
                    ?? _owner.GetComponentInChildren<IDamageable>();
                if (ownerDamageable != null && ownerDamageable.IsAlive && !UniqueDamageables.Contains(ownerDamageable))
                {
                    Vector3 ownerTorso = _owner.transform.position + Vector3.up * 0.95f;
                    Vector3 toOwner = ownerTorso - blastOrigin;
                    float ownerDist = toOwner.magnitude;
                    float feetDist = Vector3.Distance(_owner.transform.position, blastOrigin);
                    float effectiveOwnerDist = Mathf.Min(ownerDist, feetDist);

                    if (effectiveOwnerDist <= blastRadius)
                    {
                        bool exemptClose = effectiveOwnerDist < CloseRangeSelfBlastExemptMeters;
                        if (exemptClose || !IsOccludedByCover(rayOrigin, ownerTorso, _owner.transform))
                        {
                            UniqueDamageables.Add(ownerDamageable);
                            float tSelf = Mathf.Clamp01(effectiveOwnerDist / Mathf.Max(0.1f, blastRadius));
                            float selfDamage = Mathf.Lerp(maxDamage, minDamage, tSelf * tSelf) * selfDamageScale;
                            Vector3 selfDir = ownerDist > 0.001f ? (toOwner / ownerDist) : Vector3.up;
                            DamageInfo selfInfo = new DamageInfo
                            {
                                Amount = selfDamage,
                                Point = ownerTorso,
                                Normal = -selfDir,
                                Direction = selfDir,
                                Impulse = explosionForce * (1f - tSelf * 0.65f) * 0.06f,
                                HitZone = HitZone.Torso,
                                WeaponId = WeaponId.FragM67,
                                SourcePosition = blastOrigin,
                                Attacker = _owner,
                                IsPlayerSource = _isPlayerOwned,
                                IsExplosive = true,
                                IsMelee = false
                            };
                            ownerDamageable.ApplyDamage(selfInfo);
                        }
                    }
                }
            }

            // Re-scan after lethal damage so freshly activated enemy ragdoll Rigidbodies receive full blast launch!
            int postHitCount = Physics.OverlapSphereNonAlloc(
                blastOrigin,
                blastRadius,
                OverlapBuffer,
                TacOpsLayers.ExplosionTargetMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < postHitCount; i++)
            {
                Collider col = OverlapBuffer[i];
                if (col == null) continue;
                Rigidbody targetRb = col.attachedRigidbody;
                if (targetRb != null && targetRb != _rb && !targetRb.isKinematic)
                {
                    UniqueRigidbodies.Add(targetRb);
                }
            }

            foreach (Rigidbody targetRb in UniqueRigidbodies)
            {
                if (targetRb == null) continue;
                // Mandatory WakeUp before AddExplosionForce (fix-3d-physics-collisions Fast-Path 5)
                targetRb.WakeUp();
                targetRb.AddExplosionForce(explosionForce, blastOrigin, blastRadius, upwardsModifier, ForceMode.Impulse);
            }

            if (scoredAnyHostileKill)
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.KillConfirm, 0.95f);
            }
            else if (scoredAnyHostileHit)
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.HitmarkerBody, 0.85f);
            }

            Destroy(gameObject);
        }

        private static IDamageable ResolveRootDamageable(Collider col, out Transform rootTransform)
        {
            IDamageable highest = null;
            rootTransform = null;

            Transform cursor = col.transform;
            while (cursor != null)
            {
                IDamageable candidate = cursor.GetComponent<IDamageable>();
                if (candidate != null)
                {
                    highest = candidate;
                    rootTransform = cursor;
                }
                cursor = cursor.parent;
            }

            return highest;
        }

        private static bool IsOccludedByCover(Vector3 rayOrigin, Vector3 targetPoint, Transform targetRoot)
        {
            Vector3 delta = targetPoint - rayOrigin;
            float dist = delta.magnitude;
            if (dist <= 0.15f)
            {
                return false;
            }

            if (Physics.Raycast(
                rayOrigin,
                delta / dist,
                out RaycastHit blocker,
                dist - 0.08f,
                TacOpsLayers.WorldGeometryMask,
                QueryTriggerInteraction.Ignore))
            {
                if (targetRoot != null && (blocker.transform == targetRoot || blocker.transform.IsChildOf(targetRoot)))
                {
                    return false;
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// Spawns a clean URP-tinted procedural M67 frag grenade if no Blender prefab is assigned.
        /// Never uses Default-Material or untinted white surfaces.
        /// </summary>
        public static TacOpsFragGrenade CreateFallbackGrenade(Vector3 position, Quaternion rotation)
        {
            GameObject root = new GameObject("TacOps_FragGrenade_Runtime");
            root.transform.SetPositionAndRotation(position, rotation);
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.Projectile);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(0.095f, 0.105f, 0.095f);
            Destroy(body.GetComponent<Collider>());

            GameObject fuse = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fuse.name = "FuseCollar";
            fuse.transform.SetParent(root.transform, false);
            fuse.transform.localPosition = new Vector3(0f, 0.062f, 0f);
            fuse.transform.localScale = new Vector3(0.032f, 0.028f, 0.032f);
            Destroy(fuse.GetComponent<Collider>());

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null)
            {
                if (s_FallbackBodyMat == null)
                {
                    s_FallbackBodyMat = new Material(lit) { name = "Mat_TacOps_FragBody_Runtime" };
                    s_FallbackBodyMat.SetColor("_BaseColor", TacOpsPalette.CoverOlive);
                    s_FallbackBodyMat.SetFloat("_Metallic", 0.25f);
                    s_FallbackBodyMat.SetFloat("_Smoothness", 0.35f);
                }

                if (s_FallbackFuseMat == null)
                {
                    s_FallbackFuseMat = new Material(lit) { name = "Mat_TacOps_FragFuse_Runtime" };
                    s_FallbackFuseMat.SetColor("_BaseColor", TacOpsPalette.SteelDark);
                    s_FallbackFuseMat.SetFloat("_Metallic", 0.78f);
                    s_FallbackFuseMat.SetFloat("_Smoothness", 0.55f);
                }

                body.GetComponent<Renderer>().sharedMaterial = s_FallbackBodyMat;
                fuse.GetComponent<Renderer>().sharedMaterial = s_FallbackFuseMat;
            }

            SphereCollider col = root.AddComponent<SphereCollider>();
            col.radius = 0.065f;

            root.AddComponent<Rigidbody>();
            return root.AddComponent<TacOpsFragGrenade>();
        }
    }
}

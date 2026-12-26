using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TacOps.Contracts;

namespace TacOps.AI
{
    /// <summary>
    /// Procedural hit-flinch spring + instant death ragdoll controller aligned to the Blender enemy hierarchy
    /// (Hips/Spine/Chest/Neck/Head, Shoulder/UpperArm/Forearm/Hand, Thigh/Shin/Foot, WeaponMount_R).
    /// Enforces shrunk, non-overlapping bone capsules on Layer 13 (Ragdoll) so frame-1 ragdoll depenetration
    /// explosions NEVER occur, wakes all Rigidbodies before applying ballistic/explosion impulse, and despawns
    /// cleanly after 14 seconds.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsEnemyRagdoll : MonoBehaviour
    {
        private static readonly List<TacOpsEnemyRagdoll> ActiveCorpses = new List<TacOpsEnemyRagdoll>(24);

        [Header("Hit Flinch Spring")]
        [SerializeField] private float flinchStiffness = 155f;
        [SerializeField] private float flinchDamping = 14f;
        [SerializeField] private float maxFlinchAngleDeg = 30f;

        [Header("Ragdoll Physics & Despawn")]
        [Min(2f)] [SerializeField] private float despawnDelaySeconds = 14f;
        [Min(0.2f)] [SerializeField] private float sinkDurationSeconds = 1.25f;
        [SerializeField] private float minBallisticImpulse = 6f;
        [SerializeField] private float maxBallisticImpulse = 24f;
        [SerializeField] private float boneLinearDamping = 0.25f;
        [SerializeField] private float boneAngularDamping = 0.65f;
        [SerializeField] private bool detachWeaponOnDeath = true;

        [Header("Impact safety limits")]
        [SerializeField] private float maxRagdollLinearSpeed = 11.8f;
        [SerializeField] private float maxRagdollAngularSpeed = 16.5f;

        private struct RagdollBoneEntry
        {
            public Transform Bone;
            public Rigidbody Body;
            public Collider Collider;
            public CharacterJoint Joint;
            public Vector3 PreviousOffset, Stride;
        }

        private readonly List<RagdollBoneEntry> _ragdollBones = new List<RagdollBoneEntry>(12);
        private readonly List<SphereCollider> _endContacts = new List<SphereCollider>(6);
        private Transform _hips;
        private Transform _spine;
        private Transform _chest;
        private Transform _head;
        private Transform _weaponMount;

        private Vector3 _torsoFlinchEuler;
        private Vector3 _torsoFlinchVel;
        private Vector3 _headFlinchEuler;
        private Vector3 _headFlinchVel;

        private bool _rigInitialized;
        private bool _isRagdollActive;
        private bool _hasAnimatorConsumer;
        private float _ragdollVelocityClampRemaining;
        private bool _strideReady, _landed;
        private float _settleAfter;
        private Coroutine _despawnCoroutine;
        private GameObject _detachedWeapon;

        public bool IsRagdollActive => _isRagdollActive;
        public Vector3 CurrentTorsoFlinchEuler => _torsoFlinchEuler;
        public Vector3 CurrentHeadFlinchEuler => _headFlinchEuler;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveCorpses.Clear();
        }

        /// <summary>
        /// Immediately removes all lingering enemy corpses (used on clean Redeploy / match reset).
        /// </summary>
        public static void PurgeAllActiveRagdolls()
        {
            for (int i = ActiveCorpses.Count - 1; i >= 0; i--)
            {
                TacOpsEnemyRagdoll corpse = ActiveCorpses[i];
                if (corpse != null)
                {
                    corpse.CleanupDetachedWeapon();
                    Destroy(corpse.gameObject);
                }
            }
            ActiveCorpses.Clear();
        }

        private void Awake()
        {
            // Upgrade legacy serialized ragdoll/flinch defaults on enemy prefabs for crisp directional kill impacts
            if (maxFlinchAngleDeg < 28f) maxFlinchAngleDeg = 30f;
            if (maxRagdollLinearSpeed < 11.0f) maxRagdollLinearSpeed = 11.8f;
            if (maxRagdollAngularSpeed < 15.5f) maxRagdollAngularSpeed = 16.5f;

            _hasAnimatorConsumer = GetComponent<TacOpsEnemyAnimator>() != null;
            EnsureRagdollRig();
        }

        private void OnDestroy()
        {
            ActiveCorpses.Remove(this);
            CleanupDetachedWeapon();
        }

        private void Update()
        {
            if (_isRagdollActive)
            {
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f)
            {
                return;
            }

            // Critically damped spring recovery for procedural upper-body hit flinch.
            StepSpring(ref _torsoFlinchEuler, ref _torsoFlinchVel, dt);
            StepSpring(ref _headFlinchEuler, ref _headFlinchVel, dt);
        }

        internal void BodyLanded(Vector3 point, float speed)
        {
            if (_landed) return;
            _landed = true;
            _settleAfter = Time.time + .38f;
            float weight = Mathf.InverseLerp(1.2f, 7.5f, speed);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.PropImpact, point, .17f + .32f * weight, .73f);
        }

        private void FixedUpdate()
        {
            if (_landed && _settleAfter > 0f && Time.time >= _settleAfter)
            {
                _settleAfter = 0f;
                // Let gravity continue to act if a limb rolls off a stair or a platform.
                foreach (var entry in _ragdollBones)
                    if (entry.Body && !entry.Body.isKinematic)
                        entry.Body.angularDamping = Mathf.Max(1.65f, boneAngularDamping);
            }
            if (!_isRagdollActive || _ragdollVelocityClampRemaining <= 0f)
            {
                return;
            }

            _ragdollVelocityClampRemaining = Mathf.Max(0f, _ragdollVelocityClampRemaining - Time.fixedDeltaTime);
            float maxLin = Mathf.Clamp(maxRagdollLinearSpeed, 2f, 12.5f);
            float maxLinSq = maxLin * maxLin;
            float maxAng = Mathf.Max(4f, maxRagdollAngularSpeed);
            float maxAngSq = maxAng * maxAng;

            for (int i = 0; i < _ragdollBones.Count; i++)
            {
                Rigidbody rb = _ragdollBones[i].Body;
                if (rb == null || rb.isKinematic) continue;

                Vector3 vel = rb.linearVelocity;
                if (vel.sqrMagnitude > maxLinSq)
                {
                    rb.linearVelocity = vel.normalized * maxLin;
                }

                Vector3 angVel = rb.angularVelocity;
                if (angVel.sqrMagnitude > maxAngSq)
                {
                    rb.angularVelocity = angVel.normalized * maxAng;
                }
            }
        }

        private void LateUpdate()
        {
            if (_isRagdollActive) return;
            float dt = Time.deltaTime;
            if (dt > .0001f)
            {
                Vector3 root = transform.position;
                float blend = 1f - Mathf.Exp(-25f * dt);
                for (int i = 0; i < _ragdollBones.Count; i++)
                {
                    var part = _ragdollBones[i];
                    if (!part.Bone) continue;
                    Vector3 offset = part.Bone.position - root;
                    if (_strideReady)
                    {
                        Vector3 localSpeed = Vector3.ClampMagnitude((offset - part.PreviousOffset) / dt, 3.6f);
                        part.Stride = Vector3.Lerp(part.Stride, localSpeed, blend);
                    }
                    part.PreviousOffset = offset;
                    _ragdollBones[i] = part;
                }
                _strideReady = true;
            }
            if (_hasAnimatorConsumer) return;

            if (_torsoFlinchEuler.sqrMagnitude > 0.001f && _chest != null)
            {
                Quaternion delta =
                    Quaternion.AngleAxis(_torsoFlinchEuler.y, transform.up) *
                    Quaternion.AngleAxis(_torsoFlinchEuler.x, transform.right) *
                    Quaternion.AngleAxis(_torsoFlinchEuler.z, transform.forward);
                _chest.rotation = delta * _chest.rotation;
            }
            if (_headFlinchEuler.sqrMagnitude > 0.001f && _head != null)
            {
                Quaternion delta =
                    Quaternion.AngleAxis(_headFlinchEuler.y, transform.up) *
                    Quaternion.AngleAxis(_headFlinchEuler.x, transform.right) *
                    Quaternion.AngleAxis(_headFlinchEuler.z, transform.forward);
                _head.rotation = delta * _head.rotation;
            }
        }

        // Hitboxes usually resolve a bone. Fall back to impact height on alternate rigs.
        internal static bool IsLeg(Transform bone, Vector3 point, Transform root)
        {
            for (Transform t = bone; t != null && t != root; t = t.parent)
            {
                string n = t.name;
                if (n.StartsWith("Thigh") || n.StartsWith("Shin") || n.StartsWith("Foot")) return true;
                if (n.StartsWith("UpperArm") || n.StartsWith("Forearm") || n.StartsWith("Hand")) return false;
            }
            return point != Vector3.zero && root.InverseTransformPoint(point).y < .91f;
        }

        /// <summary>
        /// Triggers an immediate upper-body spring kick away from an incoming bullet impact.
        /// </summary>
        public void TriggerHitFlinch(Vector3 worldHitDirection, HitZone zone, float strength = 1f)
        {
            if (_isRagdollActive)
            {
                return;
            }

            Vector3 localDir = transform.InverseTransformDirection(worldHitDirection.normalized);
            float scale = Mathf.Clamp(strength, 0.35f, 2.6f);

            // Kick upper body away from bullet direction: shot from front (+Z localDir negative) pitches torso backward (-X).
            float pitchKick = Mathf.Clamp(localDir.z * 16f * scale, -maxFlinchAngleDeg, maxFlinchAngleDeg);
            float rollKick = Mathf.Clamp(-localDir.x * 13f * scale, -maxFlinchAngleDeg, maxFlinchAngleDeg);
            float yawTwist = Mathf.Clamp(localDir.x * 11f * scale, -maxFlinchAngleDeg, maxFlinchAngleDeg);

            if (zone == HitZone.Head || zone == HitZone.ArmorVisor)
            {
                // Dramatic crisp head-snap whip on headshots (instant angular pop + high-velocity rebound!)
                _headFlinchEuler = Vector3.ClampMagnitude(
                    _headFlinchEuler + new Vector3(pitchKick * 0.42f, yawTwist * 0.25f, rollKick * 0.30f),
                    maxFlinchAngleDeg * 1.18f);
                _headFlinchVel += new Vector3(pitchKick * 30f, yawTwist * 19f, rollKick * 22f);
                _torsoFlinchVel += new Vector3(pitchKick * 14f, yawTwist * 8f, rollKick * 10f);
            }
            else if (zone == HitZone.Limb)
            {
                _torsoFlinchVel += new Vector3(pitchKick * 7f, yawTwist * 13f, rollKick * 11f);
            }
            else
            {
                _torsoFlinchVel += new Vector3(pitchKick * 16f, yawTwist * 10f, rollKick * 10f);
                _headFlinchVel += new Vector3(-pitchKick * 7f, 0f, rollKick * 5f);
            }
        }

        /// <summary>
        /// Ensures every articulated bone has a shrunk, non-overlapping CapsuleCollider, Rigidbody, and CharacterJoint
        /// prepared in kinematic/dormant state while alive. Safe to call multiple times or from Editor/runtime.
        /// </summary>
        public void EnsureRagdollRig()
        {
            if (_rigInitialized)
            {
                return;
            }

            _rigInitialized = true;
            _ragdollBones.Clear();

            EnsureSkinnedRenderersAlwaysUpdate();

            _hips = FindDeepChild(transform, "Hips");
            _spine = FindDeepChild(transform, "Spine");
            _chest = FindDeepChild(transform, "Chest");
            _head = FindDeepChild(transform, "Head");
            _weaponMount = FindDeepChild(transform, "WeaponMount_R");

            Transform upperArmL = FindDeepChild(transform, "UpperArm_L");
            Transform forearmL = FindDeepChild(transform, "Forearm_L");
            Transform handL = FindDeepChild(transform, "Hand_L");
            Transform upperArmR = FindDeepChild(transform, "UpperArm_R");
            Transform forearmR = FindDeepChild(transform, "Forearm_R");
            Transform handR = FindDeepChild(transform, "Hand_R");
            Transform thighL = FindDeepChild(transform, "Thigh_L");
            Transform shinL = FindDeepChild(transform, "Shin_L");
            Transform footL = FindDeepChild(transform, "Foot_L");
            Transform thighR = FindDeepChild(transform, "Thigh_R");
            Transform shinR = FindDeepChild(transform, "Shin_R");
            Transform footR = FindDeepChild(transform, "Foot_R");

            // Root ragdoll body: Hips (fallback to root if custom test mesh lacks Hips).
            if (_hips == null)
            {
                Rigidbody fallbackRb = EnsureBoneBody(transform, 45f);
                CapsuleCollider fallbackCol = EnsureShrunkCapsule(transform, Vector3.up * 0.9f, 0.24f, 1.35f, 1);
                SetDormant(fallbackRb, fallbackCol);
                _ragdollBones.Add(new RagdollBoneEntry { Bone = transform, Body = fallbackRb, Collider = fallbackCol });
                return;
            }

            Rigidbody hipsRb = RegisterRagdollSegment(_hips, null, null, 18f, .135f, .31f, Vector3.zero,
                GetDominantAxis(_hips.InverseTransformDirection(transform.right)), 0f, 0f, 0f);

            Transform torsoParentBone = _chest != null ? _chest : _spine;
            Rigidbody chestRb = hipsRb;
            if (torsoParentBone != null)
            {
                Vector3 torsoUp = torsoParentBone.InverseTransformDirection(transform.up);
                if (torsoUp.sqrMagnitude < 0.0001f) torsoUp = Vector3.up;
                torsoUp.Normalize();

                chestRb = RegisterRagdollSegment(
                    torsoParentBone,
                    hipsRb,
                    _head,
                    22f,
                    .155f,
                    .39f,
                    torsoUp * .11f,
                    GetDominantAxis(torsoUp),
                    -22f,
                    22f,
                    28f);
            }

            if (_head != null)
            {
                Vector3 headUp = _head.InverseTransformDirection(transform.up);
                if (headUp.sqrMagnitude < 0.0001f) headUp = Vector3.up;
                headUp.Normalize();

                RegisterRagdollSegment(_head, chestRb, null, 5.5f, .112f, .242f, headUp * .075f, GetDominantAxis(headUp), -35f, 35f, 35f);
            }

            // Arms
            Rigidbody upperArmLRb = RegisterLimbSegment(upperArmL, chestRb, forearmL, 3.2f, .055f, -60f, 60f, 75f);
            RegisterLimbSegment(forearmL, upperArmLRb, handL, 2.2f, .046f, -105f, 12f, 23f);

            Rigidbody upperArmRRb = RegisterLimbSegment(upperArmR, chestRb, forearmR, 3.2f, .055f, -60f, 60f, 75f);
            RegisterLimbSegment(forearmR, upperArmRRb, handR, 2.2f, .046f, -105f, 12f, 23f);

            // Legs
            Rigidbody thighLRb = RegisterLimbSegment(thighL, hipsRb, shinL, 7.5f, .078f, -76f, 30f, 32f);
            RegisterLimbSegment(shinL, thighLRb, footL, 5.0f, .061f, -6f, 112f, 12f);

            Rigidbody thighRRb = RegisterLimbSegment(thighR, hipsRb, shinR, 7.5f, .078f, -76f, 30f, 32f);
            RegisterLimbSegment(shinR, thighRRb, footR, 5.0f, .061f, -6f, 112f, 12f);
        }

        // Boots and gloves should slide under the falling body's weight. High-grip
        // extremities otherwise hold a folded body upright against walls.
        private static PhysicsMaterial _cloth;
        private static PhysicsMaterial Cloth
        {
            get
            {
                if (!_cloth)
                    _cloth = new PhysicsMaterial("TacOps fabric")
                    {
                        staticFriction = .29f,
                        dynamicFriction = .22f,
                        frictionCombine = PhysicsMaterialCombine.Minimum,
                        bounceCombine = PhysicsMaterialCombine.Minimum,
                        bounciness = 0f
                    };
                return _cloth;
            }
        }

        private void AddEndContact(Transform link, Transform tip, float along, float radius)
        {
            if (!link || !tip) return;
            var body = link.GetComponentInParent<Rigidbody>();
            if (!body || body.gameObject.layer != TacOpsLayers.Ragdoll) return;
            // Compound contact points stay rigid relative to the forearm or shin.
            // They never participate in live hit detection or drive new joints.
            var contact = body.gameObject.AddComponent<SphereCollider>();
            contact.center = body.transform.InverseTransformPoint(Vector3.Lerp(link.position, tip.position, along));
            contact.radius = radius;
            contact.sharedMaterial = Cloth;
            _endContacts.Add(contact);
        }

        private void FitExtremities(string side)
        {
            Transform foot = FindDeepChild(transform, "Foot_" + side);
            Transform toe = FindDeepChild(transform, "Toe_" + side);
            AddEndContact(foot, toe, .04f, .067f);
            AddEndContact(foot, toe, .93f, .059f);
            AddEndContact(FindDeepChild(transform, "Hand_" + side), FindDeepChild(transform, "Middle_01_" + side),
                .82f, .048f);
        }

        /// <summary>
        /// Transitions immediately from NavMeshAgent/procedural articulation into a dynamic Layer-13 physics ragdoll
        /// with velocity transfer from the moving skeleton and bounded local impulses.
        /// </summary>
        public void ActivateRagdoll(
            Vector3 impactPoint,
            Vector3 impactDirection,
            float impulse,
            Transform struckBone,
            Vector3 inheritedVelocity,
            bool isExplosion = false,
            Vector3 explosionOrigin = default,
            float explosionRadius = 6.5f,
            HitZone fatalHitZone = HitZone.Torso,
            WeaponId fatalWeaponId = WeaponId.None, bool weaponAlreadyDropped = false)
        {
            if (_isRagdollActive)
            {
                return;
            }

            EnsureRagdollRig();
            _isRagdollActive = true;
            _ragdollVelocityClampRemaining = 0.55f;
            _landed = false;
            _settleAfter = 0f;

            // 0. FIRST disable ALL UnityEngine.Animator components (self + children) BEFORE waking any
            //    dynamic Rigidbody so Unity's Animator never fights ragdoll physics!
            Animator[] childAnimators = GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < childAnimators.Length; i++)
            {
                if (childAnimators[i] != null)
                {
                    childAnimators[i].enabled = false;
                }
            }

            // Ensure all SkinnedMeshRenderers keep updating bounds/skinning when ragdoll limbs scatter off-origin.
            EnsureSkinnedRenderersAlwaysUpdate();

            // 1. Disable NavMeshAgent, TacOpsEnemyAnimator, and live hitboxes/body colliders immediately.
            NavMeshAgent agent = GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                if (agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                }
                agent.enabled = false;
            }

            TacOpsEnemyAnimator anim = GetComponent<TacOpsEnemyAnimator>();
            if (anim != null)
            {
                anim.SetDead(true);
                anim.enabled = false;
            }

            TacOpsHitbox[] hitboxes = GetComponentsInChildren<TacOpsHitbox>(true);
            for (int i = 0; i < hitboxes.Length; i++)
            {
                hitboxes[i].SetHitboxEnabled(false);
            }

            // Disable root EnemyBody collider so it cannot block movement or collide with ragdoll parts.
            Collider rootCollider = GetComponent<Collider>();
            if (rootCollider != null && !IsRagdollCollider(rootCollider))
            {
                rootCollider.enabled = false;
            }

            // Belt-and-suspenders guard: disable any non-ragdoll MeshCollider before enabling dynamic Rigidbodies
            // so PhysX can never log a concave-MeshCollider-on-dynamic-Rigidbody error.
            MeshCollider[] meshColliders = GetComponentsInChildren<MeshCollider>(true);
            for (int i = 0; i < meshColliders.Length; i++)
            {
                MeshCollider mc = meshColliders[i];
                if (mc != null && !IsRagdollCollider(mc))
                {
                    mc.enabled = false;
                }
            }

            // 2. Optionally drop enemy weapon cleanly onto Layer 13 (Ragdoll).
            if (!weaponAlreadyDropped && detachWeaponOnDeath && _weaponMount != null)
            {
                DetachWeapon(inheritedVelocity, impactDirection);
            }

            // Preserve running inertia and the relative motion of hands and feet.
            float maxLinearCap = Mathf.Clamp(maxRagdollLinearSpeed, 2f, 12.5f);
            float maxAngularCap = Mathf.Max(4f, maxRagdollAngularSpeed);
            Vector3 clampedInheritedVel = Vector3.ClampMagnitude(inheritedVelocity * .91f, 7.5f);
            for (int i = 0; i < _ragdollBones.Count; i++)
            {
                RagdollBoneEntry entry = _ragdollBones[i];
                if (entry.Bone == null || entry.Body == null)
                {
                    continue;
                }

                entry.Bone.gameObject.layer = TacOpsLayers.Ragdoll;
                if (entry.Collider != null)
                {
                    entry.Collider.isTrigger = false;
                    if (entry.Body.mass < 8f) entry.Collider.sharedMaterial = Cloth;
                    entry.Collider.enabled = true;
                }

                entry.Body.isKinematic = false;
                entry.Body.detectCollisions = true;
                entry.Body.useGravity = true;
                entry.Body.linearDamping = boneLinearDamping;
                entry.Body.angularDamping = boneAngularDamping;
                entry.Body.maxLinearVelocity = maxLinearCap;
                entry.Body.maxAngularVelocity = maxAngularCap;
                entry.Body.interpolation = RigidbodyInterpolation.Interpolate;
                entry.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                entry.Body.maxDepenetrationVelocity = 1.85f;
                entry.Body.solverIterations = 9;
                entry.Body.solverVelocityIterations = 3;
                entry.Body.linearVelocity = clampedInheritedVel + entry.Stride * .68f;
                entry.Body.angularVelocity = Vector3.zero;
                if (entry.Bone == _hips || entry.Bone == (_chest ? _chest : _spine) || entry.Bone == transform
                    || entry.Bone == _head || entry.Bone.name.StartsWith("Thigh_") || entry.Bone.name.StartsWith("UpperArm_"))
                    entry.Bone.gameObject.AddComponent<TacOpsBodyContact>().Owner = this;

                // Mandatory per fix-3d-physics-collisions: wake Rigidbody before applying forces.
                entry.Body.WakeUp();
            }

            FitExtremities("L");
            FitExtremities("R");
            if (isExplosion)
            {
                float blastForce = Mathf.Clamp(impulse > 0f ? impulse : 18f, 12f, 34f);
                for (int i = 0; i < _ragdollBones.Count; i++)
                {
                    Rigidbody rb = _ragdollBones[i].Body;
                    if (rb != null)
                    {
                        rb.WakeUp();
                        // Keep blast acceleration comparable across small and large bones.
                        rb.AddExplosionForce(blastForce * rb.mass * .23f, explosionOrigin,
                            Mathf.Max(2f, explosionRadius), .72f, ForceMode.Impulse);
                    }
                }
            }
            else
            {
                ApplyFatalImpulse(impactPoint, impactDirection, impulse, struckBone, fatalHitZone, fatalWeaponId);
            }

            if (!ActiveCorpses.Contains(this))
            {
                ActiveCorpses.Add(this);
            }

            if (_despawnCoroutine != null)
            {
                StopCoroutine(_despawnCoroutine);
            }
            _despawnCoroutine = StartCoroutine(DespawnRoutine());
        }

        private static void PushAt(Rigidbody body, Vector3 force, Vector3 point, float lever)
        {
            if (!body) return;
            Vector3 center = body.worldCenterOfMass;
            Vector3 offset = Vector3.ClampMagnitude(point - center, lever);
            body.AddForceAtPosition(force, center + offset, ForceMode.Impulse);
        }

        private void ApplyFatalImpulse(Vector3 point, Vector3 direction, float impulse, Transform bone,
            HitZone zone, WeaponId weapon)
        {
            Rigidbody hips = ResolveBoneBody(_hips);
            Rigidbody torso = ResolveBoneBody(_chest) ?? ResolveBoneBody(_spine) ?? hips;
            if (point == Vector3.zero) point = torso ? torso.worldCenterOfMass : transform.position + Vector3.up;
            Rigidbody struck = ResolveNearestRagdollBody(bone, point);
            Vector3 dir = direction.sqrMagnitude > .001f ? direction.normalized : -transform.forward;
            dir.y = Mathf.Clamp(dir.y, -.6f, .12f);
            float intensity = Mathf.InverseLerp(minBallisticImpulse, maxBallisticImpulse * 1.65f, impulse);
            float force = Mathf.Lerp(23f, 47f, intensity) * Mathf.Sqrt(ResolveCaliberImpulseMultiplier(weapon));
            if (!torso)
            {
                PushAt(struck, dir * force, point, .18f);
                return;
            }

            if (zone == HitZone.Head || zone == HitZone.ArmorVisor)
            {
                PushAt(ResolveBoneBody(_head) ?? struck, dir * (force * .39f), point, .052f);
                torso.AddForceAtPosition(dir * (.69f * force), torso.worldCenterOfMass + Vector3.up * .12f, ForceMode.Impulse);
            }
            else if (zone == HitZone.Limb && IsLeg(bone, point, transform))
            {
                PushAt(struck, dir * (.41f * force), point, .085f);
                if (hips) hips.AddForce(dir * (.28f * force) - Vector3.up * 14f, ForceMode.Impulse);
                // Fold the knee of the unsupported leg, letting the chest overrun it.
                bool right = transform.InverseTransformPoint(point).x > 0f;
                Rigidbody knee = ResolveBoneBody(FindDeepChild(transform, right ? "Shin_R" : "Shin_L"));
                if (knee) knee.AddTorque(transform.right * .44f, ForceMode.Impulse);
                torso.AddTorque(transform.right * 1.75f, ForceMode.Impulse);
            }
            else if (zone == HitZone.Limb)
            {
                PushAt(struck, dir * Mathf.Min(10f, force * .26f), point, .045f);
                PushAt(torso, dir * (.65f * force), point, .17f);
            }
            else
            {
                Rigidbody main = struck == hips && hips ? hips : torso;
                PushAt(main, dir * (.86f * force), point, .135f);
                if (hips && hips != torso)
                    (main == hips ? torso : hips).AddForce(dir * (.21f * force), ForceMode.Impulse);
            }
        }

        private static float ResolveCaliberImpulseMultiplier(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.Oryx:  return 1.52f;
                case WeaponId.Chigurh: return 1.32f;
                case WeaponId.SR7:   return 1.48f;
                case WeaponId.M870:  return 1.42f;
                case WeaponId.HC50:  return 1.34f;
                case WeaponId.KR76:  return 1.18f;
                case WeaponId.MG55:  return 1.15f;
                case WeaponId.M4A1:  return 1.06f;
                case WeaponId.Melee: return 1.30f;
                case WeaponId.M1911: return 1.00f;
                case WeaponId.MP7:   return 0.96f;
                default:             return 1.05f;
            }
        }

        private Rigidbody RegisterLimbSegment(
            Transform bone,
            Rigidbody parentBody,
            Transform childBone,
            float mass,
            float radius,
            float lowTwist,
            float highTwist,
            float swingLimit)
        {
            if (bone == null || parentBody == null)
            {
                return parentBody;
            }

            Vector3 localCenter = Vector3.down * 0.16f;
            float height = 0.24f;
            int axis = 1;

            if (childBone != null)
            {
                Vector3 localToChild = bone.InverseTransformPoint(childBone.position);
                float segLen = localToChild.magnitude;
                if (segLen > 0.08f)
                {
                    localCenter = localToChild * .5f;
                    height = Mathf.Max(radius * 2.05f, segLen * .91f);
                    axis = GetDominantAxis(localToChild);
                }
            }

            return RegisterRagdollSegment(bone, parentBody, childBone, mass, radius, height, localCenter, axis, lowTwist, highTwist, swingLimit);
        }

        private Rigidbody RegisterRagdollSegment(
            Transform bone,
            Rigidbody parentBody,
            Transform unusedChild,
            float mass,
            float radius,
            float height,
            Vector3 localCenter,
            int axis,
            float lowTwist,
            float highTwist,
            float swingLimit)
        {
            Rigidbody rb = EnsureBoneBody(bone, mass);
            CapsuleCollider col = EnsureShrunkCapsule(bone, localCenter, radius, height, axis);
            CharacterJoint joint = null;

            if (parentBody != null)
            {
                joint = bone.GetComponent<CharacterJoint>();
                if (joint == null)
                {
                    joint = bone.gameObject.AddComponent<CharacterJoint>();
                }

                joint.connectedBody = parentBody;
                joint.anchor = Vector3.zero;
                // Compute primary hinge/twist axes from root anatomical Right/Forward in bone-local space
                // so ragdoll joint limits are 100% immune to Blender Rigify bone local -X axes.
                Vector3 localRight = bone.InverseTransformDirection(transform.right);
                Vector3 localForward = bone.InverseTransformDirection(transform.forward);
                joint.axis = localRight.sqrMagnitude > 0.0001f ? localRight.normalized : Vector3.right;
                joint.swingAxis = localForward.sqrMagnitude > 0.0001f ? localForward.normalized : Vector3.forward;
                joint.enableProjection = true;
                joint.projectionDistance = .035f;
                joint.projectionAngle = 9f;
                joint.enableCollision = false;
                joint.enablePreprocessing = false;

                SoftJointLimit low = joint.lowTwistLimit;
                low.limit = lowTwist;
                joint.lowTwistLimit = low;

                SoftJointLimit high = joint.highTwistLimit;
                high.limit = highTwist;
                joint.highTwistLimit = high;

                SoftJointLimit swing1 = joint.swing1Limit;
                swing1.limit = swingLimit;
                joint.swing1Limit = swing1;

                SoftJointLimit swing2 = joint.swing2Limit;
                swing2.limit = swingLimit * 0.75f;
                joint.swing2Limit = swing2;
            }

            SetDormant(rb, col);
            _ragdollBones.Add(new RagdollBoneEntry
            {
                Bone = bone,
                Body = rb,
                Collider = col,
                Joint = joint
            });

            return rb;
        }

        private Rigidbody EnsureBoneBody(Transform bone, float mass)
        {
            Rigidbody rb = bone.GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = bone.gameObject.AddComponent<Rigidbody>();
            }
            rb.mass = mass;
            rb.linearDamping = boneLinearDamping;
            rb.angularDamping = boneAngularDamping;
            return rb;
        }

        private static CapsuleCollider EnsureShrunkCapsule(Transform bone, Vector3 center, float radius, float height, int direction)
        {
            CapsuleCollider col = bone.GetComponent<CapsuleCollider>();
            if (col == null)
            {
                col = bone.gameObject.AddComponent<CapsuleCollider>();
            }

            col.center = center;
            col.radius = Mathf.Max(0.035f, radius);
            col.height = Mathf.Max(col.radius * 2.02f, height);
            col.direction = direction;
            return col;
        }

        private static void SetDormant(Rigidbody rb, Collider col)
        {
            if (rb != null)
            {
                rb.isKinematic = true;
                // Keep detectCollisions = true on kinematic bone Rigidbodies so child Layer-9 TacOpsHitbox
                // colliders remain registered in PhysX raycast queries! Bone ragdoll colliders stay disabled
                // below until ActivateRagdoll(), and Layer 9 collides with nothing in DynamicsManager.
                rb.detectCollisions = true;
                rb.useGravity = false;
            }

            if (col != null)
            {
                col.enabled = false;
            }
        }

        private void DetachWeapon(Vector3 inheritedVelocity, Vector3 impactDirection)
        {
            if (_weaponMount == null)
            {
                return;
            }

            // Guard against detaching if weapon mesh is unexpectedly skinned or empty.
            if (_weaponMount.GetComponentInChildren<SkinnedMeshRenderer>(true) != null ||
                _weaponMount.GetComponentInChildren<MeshRenderer>(true) == null)
            {
                return;
            }

            _weaponMount.SetParent(null, true);
            _detachedWeapon = _weaponMount.gameObject;
            TacOpsLayers.SetLayerRecursively(_detachedWeapon, TacOpsLayers.Ragdoll);

            BoxCollider box = _detachedWeapon.GetComponent<BoxCollider>();
            if (box == null)
            {
                box = _detachedWeapon.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.02f, 0.18f);
                box.size = new Vector3(0.08f, 0.16f, 0.62f);
            }
            box.enabled = true;

            Rigidbody weaponRb = _detachedWeapon.GetComponent<Rigidbody>();
            if (weaponRb == null)
            {
                weaponRb = _detachedWeapon.AddComponent<Rigidbody>();
            }
            weaponRb.mass = 3.4f;
            weaponRb.linearDamping = 0.2f;
            weaponRb.angularDamping = 0.5f;
            weaponRb.isKinematic = false;
            weaponRb.detectCollisions = true;
            weaponRb.useGravity = true;
            weaponRb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            weaponRb.linearVelocity = Vector3.ClampMagnitude(inheritedVelocity * 0.5f, 4f);
            weaponRb.WakeUp();

            Vector3 toss = (impactDirection.normalized * 1.8f + Vector3.up * 2.2f + Random.insideUnitSphere * 0.8f);
            weaponRb.AddForce(toss, ForceMode.Impulse);
            weaponRb.AddTorque(Random.insideUnitSphere * 3.5f, ForceMode.Impulse);
        }

        private void CleanupDetachedWeapon()
        {
            if (_detachedWeapon != null)
            {
                Destroy(_detachedWeapon);
                _detachedWeapon = null;
            }
        }

        private Rigidbody ResolveBoneBody(Transform targetBone)
        {
            if (targetBone == null) return null;
            for (int i = 0; i < _ragdollBones.Count; i++)
            {
                if (_ragdollBones[i].Bone == targetBone && _ragdollBones[i].Body != null)
                {
                    return _ragdollBones[i].Body;
                }
            }
            return null;
        }

        private Rigidbody ResolveNearestRagdollBody(Transform struckBone, Vector3 impactPoint)
        {
            if (struckBone != null)
            {
                Transform cursor = struckBone;
                while (cursor != null && cursor != transform.parent)
                {
                    for (int i = 0; i < _ragdollBones.Count; i++)
                    {
                        if (_ragdollBones[i].Bone == cursor && _ragdollBones[i].Body != null)
                        {
                            return _ragdollBones[i].Body;
                        }
                    }
                    cursor = cursor.parent;
                }
            }

            Rigidbody nearest = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _ragdollBones.Count; i++)
            {
                Rigidbody rb = _ragdollBones[i].Body;
                if (rb == null) continue;
                float dSq = (rb.worldCenterOfMass - impactPoint).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    nearest = rb;
                }
            }
            return nearest;
        }

        private bool IsRagdollCollider(Collider col)
        {
            for (int i = 0; i < _ragdollBones.Count; i++)
            {
                if (_ragdollBones[i].Collider == col)
                {
                    return true;
                }
            }
            return false;
        }

        private IEnumerator DespawnRoutine()
        {
            float waitBeforeSink = Mathf.Max(1f, despawnDelaySeconds - sinkDurationSeconds);
            yield return new WaitForSeconds(waitBeforeSink);
            foreach (var contact in _endContacts)
                if (contact) contact.enabled = false;

            // Freeze bodies and disable colliders before sinking smoothly beneath the Killhouse floor.
            for (int i = 0; i < _ragdollBones.Count; i++)
            {
                if (_ragdollBones[i].Collider != null)
                {
                    _ragdollBones[i].Collider.enabled = false;
                }
                if (_ragdollBones[i].Body != null)
                {
                    _ragdollBones[i].Body.isKinematic = true;
                }
            }

            if (_detachedWeapon != null)
            {
                Collider wCol = _detachedWeapon.GetComponent<Collider>();
                if (wCol != null) wCol.enabled = false;
                Rigidbody wRb = _detachedWeapon.GetComponent<Rigidbody>();
                if (wRb != null) wRb.isKinematic = true;
            }

            float elapsed = 0f;
            float sinkSpeed = 0.65f / Mathf.Max(0.1f, sinkDurationSeconds);
            while (elapsed < sinkDurationSeconds)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                Vector3 delta = Vector3.down * (sinkSpeed * dt);
                transform.position += delta;
                if (_detachedWeapon != null)
                {
                    _detachedWeapon.transform.position += delta;
                }
                yield return null;
            }

            CleanupDetachedWeapon();
            ActiveCorpses.Remove(this);
            Destroy(gameObject);
        }

        private void StepSpring(ref Vector3 value, ref Vector3 velocity, float dt)
        {
            Vector3 accel = (-flinchStiffness * value) - (flinchDamping * velocity);
            velocity += accel * dt;
            value += velocity * dt;

            value.x = Mathf.Clamp(value.x, -maxFlinchAngleDeg, maxFlinchAngleDeg);
            value.y = Mathf.Clamp(value.y, -maxFlinchAngleDeg, maxFlinchAngleDeg);
            value.z = Mathf.Clamp(value.z, -maxFlinchAngleDeg, maxFlinchAngleDeg);

            if (value.sqrMagnitude < 0.0001f && velocity.sqrMagnitude < 0.0001f)
            {
                value = Vector3.zero;
                velocity = Vector3.zero;
            }
        }

        private void EnsureSkinnedRenderersAlwaysUpdate()
        {
            SkinnedMeshRenderer[] skinnedRenderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinnedRenderers.Length; i++)
            {
                if (skinnedRenderers[i] != null)
                {
                    skinnedRenderers[i].updateWhenOffscreen = true;
                }
            }
        }

        private static int GetDominantAxis(Vector3 v)
        {
            float ax = Mathf.Abs(v.x);
            float ay = Mathf.Abs(v.y);
            float az = Mathf.Abs(v.z);
            if (ax >= ay && ax >= az) return 0;
            if (ay >= ax && ay >= az) return 1;
            return 2;
        }

        private static Transform FindDeepChild(Transform root, string exactName)
        {
            if (root == null) return null;
            if (root.name == exactName) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeepChild(root.GetChild(i), exactName);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }
    }
}

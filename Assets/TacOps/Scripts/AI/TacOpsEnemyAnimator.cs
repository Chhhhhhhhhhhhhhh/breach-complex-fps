using UnityEngine;
using UnityEngine.AI;
using TacOps.Contracts;

namespace TacOps.AI
{
    /// <summary>
    /// Full-body enemy animation controller driving the v3 skinned 53-bone Unity AnimatorController
    /// (<c>TacOps_Enemy.controller</c>: Base_Locomotion + UpperBody_Rifle arms-only + Additive_Combat)
    /// with post-Animator world-space additive aim tracking, dynamic turn-bank torso lean,
    /// runtime 2-bone analytical Left-Hand IK onto <c>LeftHandGripSocket</c>, additive hit-flinch spring,
    /// and the collider-free 0.35s Visor Glint / Targeting Laser telegraph.
    /// Retains an upgraded full-body procedural fallback when no AnimatorController is bound.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsEnemyAnimator : MonoBehaviour
    {
        private static Texture2D s_SharedGlintTexture;
        private static Mesh s_SharedQuadMesh;
        private static Material s_SharedGlintMaterial;
        private static Material s_SharedLaserMaterial;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        // Pre-hashed TacOps_Enemy.controller parameter IDs
        private static readonly int SpeedNormHash = Animator.StringToHash("SpeedNorm");
        private static readonly int MoveSpeedMultiplierHash = Animator.StringToHash("MoveSpeedMultiplier");
        private static readonly int IsCrouchingHash = Animator.StringToHash("IsCrouching");
        private static readonly int IsSprintingHash = Animator.StringToHash("IsSprinting");
        private static readonly int AimWeightHash = Animator.StringToHash("AimWeight");
        private static readonly int IsReloadingHash = Animator.StringToHash("IsReloading");
        private static readonly int FireTriggerHash = Animator.StringToHash("FireTrigger");
        private static readonly int HitChestTriggerHash = Animator.StringToHash("HitChestTrigger");
        private static readonly int HitHeadTriggerHash = Animator.StringToHash("HitHeadTrigger");

        [Header("Animator & Locomotion Tuning")]
        [SerializeField] private float defaultWalkSpeed = 3.4f;
        [SerializeField] private float defaultSprintSpeed = 5.4f;
        [SerializeField] private float speedDampTime = 0.14f;
        [SerializeField] private float aimBlendSpeed = 8.5f;
        [SerializeField] private float crouchBlendSpeed = 7.5f;
        [SerializeField] private float maxTurnBankDeg = 10f;
        [Range(0f, 1f)] [SerializeField] private float leftHandIkWeight = 1f;

        [Header("Procedural Fallback Tuning")]
        [SerializeField] private float strideFrequency = 2.65f;
        [SerializeField] private float maxLegSwingDeg = 34f;
        [SerializeField] private float maxKneeBendDeg = 46f;
        [SerializeField] private float crouchHipsDrop = 0.38f;

        [Header("Telegraph Visor Glint & Laser")]
        [SerializeField] private bool enableTelegraphLaser = true;
        [SerializeField] private float maxGlintScale = 0.105f;
        [SerializeField] private float laserMaxWidth = 0.006f;

        private NavMeshAgent _agent;
        private Animator _animator;
        private RuntimeAnimatorController _cachedController;
        private bool _animatorParamsCached;

        // Cached Animator parameter availability flags (avoids Unity Console spam on partial/test rigs)
        private bool _hasSpeedNormParam;
        private bool _hasMoveSpeedMultParam;
        private bool _hasIsCrouchingParam;
        private bool _hasIsSprintingParam;
        private bool _hasAimWeightParam;
        private bool _hasIsReloadingParam;
        private bool _hasFireTriggerParam;
        private bool _hasHitChestTriggerParam;
        private bool _hasHitHeadTriggerParam;

        // Cached bone hierarchy references
        private Transform _rootBone;
        private Transform _hips;
        private Transform _spine;
        private Transform _chest;
        private Transform _upperChest;
        private Transform _neck;
        private Transform _head;
        private Transform _visorGlintSocket;
        private Transform _shoulderL;
        private Transform _upperArmL;
        private Transform _forearmL;
        private Transform _handL;
        private Transform _shoulderR;
        private Transform _upperArmR;
        private Transform _forearmR;
        private Transform _handR;
        private Transform _weaponMountR;
        private Transform _leftHandGripSocket;
        private Transform _muzzleSocket;
        private Transform _thighL;
        private Transform _shinL;
        private Transform _footL;
        private Transform _thighR;
        private Transform _shinR;
        private Transform _footR;

        // Rest pose snapshots for procedural fallback mode
        private Vector3 _hipsRestPos;
        private Quaternion _hipsRestRot = Quaternion.identity;
        private Quaternion _spineRestRot = Quaternion.identity;
        private Quaternion _chestRestRot = Quaternion.identity;
        private Quaternion _upperChestRestRot = Quaternion.identity;
        private Quaternion _neckRestRot = Quaternion.identity;
        private Quaternion _headRestRot = Quaternion.identity;
        private Quaternion _shoulderLRestRot = Quaternion.identity;
        private Quaternion _upperArmLRestRot = Quaternion.identity;
        private Quaternion _forearmLRestRot = Quaternion.identity;
        private Quaternion _shoulderRRestRot = Quaternion.identity;
        private Quaternion _upperArmRRestRot = Quaternion.identity;
        private Quaternion _forearmRRestRot = Quaternion.identity;
        private Quaternion _weaponMountRRestRot = Quaternion.identity;
        private Quaternion _thighLRestRot = Quaternion.identity;
        private Quaternion _shinLRestRot = Quaternion.identity;
        private Quaternion _footLRestRot = Quaternion.identity;
        private Quaternion _thighRRestRot = Quaternion.identity;
        private Quaternion _shinRRestRot = Quaternion.identity;
        private Quaternion _footRRestRot = Quaternion.identity;

        // Procedural telegraph visual nodes
        private Transform _glintQuadTransform;
        private MeshRenderer _glintRenderer;
        private LineRenderer _telegraphLaser;
        private MaterialPropertyBlock _glintPropBlock;
        private MaterialPropertyBlock _laserPropBlock;

        // Driven locomotion / combat state
        private bool _isDead;
        private bool _targetCrouch;
        private bool _isAiming;
        private bool _isReloading;
        private bool _isSprinting;
        private Vector3 _aimTargetWorldPos;
        private float _referenceWalkSpeed = 3.4f;
        private float _referenceSprintSpeed = 5.4f;
        private float _crouchWeight;
        private float _aimWeight;
        private float _reloadWeight;
        private float _stridePhase;
        private float _smoothedSpeedNorm;
        private float _speedNormVel;
        private float _moveSpeedMultiplier = 1f;
        private float _recoilKick;
        private float _recoilVel;
        private float _smoothedAimYawDeg;
        private float _smoothedAimPitchDeg;
        private float _smoothedTurnRateDegPerSec;
        private float _smoothedTurnBankDeg;
        private float _prevYawDeg;
        private Vector3 _prevWorldPos;
        private bool _hasPrevTransformSample;

        // Pending Animator one-shot triggers flushed cleanly before Animator evaluation
        private bool _pendingFireTrigger;
        private bool _pendingHitChestTrigger;
        private bool _pendingHitHeadTrigger;

        // Phase 8A high-energy directional procedural hit-flinch springs (~0.18s organic recovery)
        private Vector3 _localTorsoFlinchEuler;
        private Vector3 _localTorsoFlinchVel;
        private Vector3 _localHeadFlinchEuler;
        private Vector3 _localHeadFlinchVel;
        private Vector3 _localShoulderRFlinchEuler;
        private Vector3 _localShoulderRFlinchVel;
        private Vector3 _localShoulderLFlinchEuler;
        private Vector3 _localShoulderLFlinchVel;
        private float _microStaggerTimer;

        // Telegraph state
        private float _telegraphProgress;
        private Color _telegraphColor = TacOpsPalette.AccentAmber;
        private Vector3 _telegraphTargetPos;

        // Shared cached main camera across enemy animators (0.5s retry when null/inactive)
        private static Camera s_CachedMainCamera;
        private static float s_NextMainCameraResolveTime;

        public Transform RootBone => _rootBone != null ? _rootBone : transform;
        public Transform HeadTransform => _head != null ? _head : transform;
        public Transform VisorGlintTransform => _visorGlintSocket != null ? _visorGlintSocket : HeadTransform;
        public Transform MuzzleTransform => _muzzleSocket != null ? _muzzleSocket : (_weaponMountR != null ? _weaponMountR : HeadTransform);
        public Transform LeftHandTransform => _handL;
        public Transform RightHandTransform => _handR != null ? _handR : _weaponMountR;
        public bool IsAnimatorDriven => _animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSharedStatics()
        {
            s_SharedGlintTexture = null;
            s_SharedQuadMesh = null;
            s_SharedGlintMaterial = null;
            s_SharedLaserMaterial = null;
            s_CachedMainCamera = null;
            s_NextMainCameraResolveTime = 0f;
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _glintPropBlock = new MaterialPropertyBlock();
            _laserPropBlock = new MaterialPropertyBlock();

            _referenceWalkSpeed = Mathf.Max(1.0f, defaultWalkSpeed);
            _referenceSprintSpeed = Mathf.Max(_referenceWalkSpeed + 0.5f, defaultSprintSpeed);

            DiscoverAnimatorAndRenderers();
            BindBoneHierarchy();
            BuildTelegraphVisuals();

            _prevYawDeg = transform.eulerAngles.y;
            _prevWorldPos = transform.position;
            _hasPrevTransformSample = true;
        }

        private void OnDisable()
        {
            HideTelegraphVisuals();
        }

        /// <summary>
        /// Calibrates SpeedNorm and MoveSpeedMultiplier to the enemy archetype's actual walk and sprint speeds.
        /// </summary>
        public void SetLocomotionReferenceSpeeds(float walkSpeed, float sprintSpeed)
        {
            _referenceWalkSpeed = Mathf.Max(1.0f, walkSpeed);
            _referenceSprintSpeed = Mathf.Max(_referenceWalkSpeed + 0.25f, sprintSpeed);
        }

        public void SetCrouch(bool crouched)
        {
            _targetCrouch = crouched;
        }

        public void SetSprinting(bool sprinting)
        {
            _isSprinting = sprinting;
        }

        public void SetAiming(bool aiming, Vector3 targetWorldPos)
        {
            _isAiming = aiming;
            _aimTargetWorldPos = targetWorldPos;
        }

        public void SetReloading(bool reloading)
        {
            _isReloading = reloading;
        }

        /// <summary>
        /// Drives the fair 0.35s pre-fire Visor Glint and optional laser telegraph toward the player.
        /// Pass progress &lt;= 0 to turn telegraph off immediately.
        /// </summary>
        public void SetTelegraph(float normalizedProgress01, Vector3 targetWorldPos, Color visorColor)
        {
            _telegraphProgress = Mathf.Clamp01(normalizedProgress01);
            _telegraphTargetPos = targetWorldPos;
            _telegraphColor = visorColor;
        }

        public void TriggerFireRecoil(float strength = 1f)
        {
            _recoilKick = Mathf.Clamp(_recoilKick + 0.75f * strength, 0f, 1.35f);
            _recoilVel = 0f;
            _pendingFireTrigger = true;
        }

        /// <summary>
        /// Alias for <see cref="TriggerFireRecoil"/> matching the v3 combat animation API.
        /// </summary>
        public void TriggerShotRecoil(float strength = 1f)
        {
            TriggerFireRecoil(strength);
        }

        /// <summary>
        /// Triggers an additive Animator hit stagger (<c>Hit_Head</c> or <c>Hit_Chest</c>) plus strong directional
        /// Spine/Chest/Head/Shoulder procedural snap-back impulse and brief aim micro-stagger.
        /// </summary>
        public void TriggerHitReaction(HitZone zone, Vector3 impulseDir)
        {
            TriggerHitReaction(zone, impulseDir, Vector3.zero, false);
        }

        /// <summary>
        /// Phase 8A rich hit reaction with exact world hit point and heavy/armor hit weighting:
        /// headshots violently jerk head/upper chest backward 18-26 deg; torso hits snap chest &amp; struck shoulder
        /// back 10-16 deg with fast organic 0.18s recovery plus brief 0.14s aim micro-stagger on headshots/heavy hits.
        /// </summary>
        public void TriggerHitReaction(HitZone zone, Vector3 impulseDir, Vector3 worldHitPoint, bool isHeavyOrArmorHit)
        {
            if (_isDead)
            {
                return;
            }

            bool isHeadZone = zone == HitZone.Head || zone == HitZone.ArmorVisor;
            if (isHeadZone)
            {
                _pendingHitHeadTrigger = true;
            }
            else
            {
                _pendingHitChestTrigger = true;
            }

            Vector3 dir = impulseDir.sqrMagnitude > 0.001f ? impulseDir.normalized : -transform.forward;
            Vector3 localDir = transform.InverseTransformDirection(dir);

            // Determine left vs right hit side in character local space for directional shoulder snap & torso twist
            float hitSideX = 0f;
            if (worldHitPoint.sqrMagnitude > 0.0001f)
            {
                Vector3 localHitPos = transform.InverseTransformPoint(worldHitPoint);
                hitSideX = Mathf.Clamp(localHitPos.x / 0.22f, -1f, 1f);
            }
            else
            {
                hitSideX = Mathf.Clamp(-localDir.x * 1.15f, -1f, 1f);
            }

            // Bullet from front has localDir.z < 0 -> negative pitch snaps head/chest BACKWARD away from shot.
            float zSign = Mathf.Abs(localDir.z) > 0.18f ? Mathf.Sign(localDir.z) : -1f;
            float frontFactor = Mathf.Clamp(Mathf.Abs(localDir.z), 0.55f, 1.0f);
            float sideBias = Mathf.Abs(hitSideX) > 0.12f ? hitSideX : (Random.value > 0.5f ? 0.45f : -0.45f);

            if (isHeadZone)
            {
                // Violent 18-26 deg backward head whip + upper chest snap-back + 0.14s aim stagger
                float targetHeadPitch = zSign * Random.Range(21f, 26f) * frontFactor;
                float targetHeadYaw = (sideBias * 11f) + Random.Range(-5.5f, 5.5f);
                float targetHeadRoll = (-localDir.x * 13f) + Random.Range(-4.5f, 4.5f);

                float targetTorsoPitch = zSign * Random.Range(11f, 15f) * frontFactor;
                float targetTorsoYaw = sideBias * 7.5f;
                float targetTorsoRoll = -localDir.x * 7.5f;

                // Instant frame-0 snap (52%) + high-energy spring impulse -> peaks cleanly at 18-26 deg in ~26ms!
                _localHeadFlinchEuler = ClampVec3(_localHeadFlinchEuler * 0.35f + new Vector3(targetHeadPitch, targetHeadYaw, targetHeadRoll) * 0.54f, 28f);
                _localHeadFlinchVel = ClampVec3(_localHeadFlinchVel * 0.25f + new Vector3(targetHeadPitch, targetHeadYaw, targetHeadRoll) * 19.5f, 560f);

                _localTorsoFlinchEuler = ClampVec3(_localTorsoFlinchEuler * 0.40f + new Vector3(targetTorsoPitch, targetTorsoYaw, targetTorsoRoll) * 0.48f, 22f);
                _localTorsoFlinchVel = ClampVec3(_localTorsoFlinchVel * 0.25f + new Vector3(targetTorsoPitch, targetTorsoYaw, targetTorsoRoll) * 17.5f, 420f);

                _localShoulderRFlinchEuler = ClampVec3(_localShoulderRFlinchEuler + new Vector3(zSign * 9f, 5f, -4f) * 0.45f, 22f);
                _localShoulderRFlinchVel += new Vector3(zSign * 140f, 80f, -65f);

                _microStaggerTimer = Mathf.Max(_microStaggerTimer, 0.14f);
                _recoilKick = Mathf.Clamp(_recoilKick + 0.65f, 0f, 1.35f);
            }
            else if (zone == HitZone.Limb)
            {
                float targetTorsoPitch = zSign * Random.Range(7.5f, 11.5f) * frontFactor;
                float targetTorsoYaw = sideBias * Random.Range(9f, 13f);
                float targetTorsoRoll = -sideBias * Random.Range(7f, 11f);

                _localTorsoFlinchEuler = ClampVec3(_localTorsoFlinchEuler * 0.40f + new Vector3(targetTorsoPitch, targetTorsoYaw, targetTorsoRoll) * 0.46f, 20f);
                _localTorsoFlinchVel = ClampVec3(_localTorsoFlinchVel * 0.25f + new Vector3(targetTorsoPitch, targetTorsoYaw, targetTorsoRoll) * 16.5f, 380f);

                if (sideBias >= 0f)
                {
                    _localShoulderRFlinchVel += new Vector3(zSign * 210f, 160f, -110f);
                }
                else
                {
                    _localShoulderLFlinchVel += new Vector3(zSign * 210f, -160f, 110f);
                }

                if (isHeavyOrArmorHit)
                {
                    _microStaggerTimer = Mathf.Max(_microStaggerTimer, 0.14f);
                }
            }
            else
            {
                // Torso hit: crisp 10-16 deg chest & shoulder snap-back + inertial head counter-whip!
                float torsoScale = isHeavyOrArmorHit ? 0.85f : 1.0f;
                float targetTorsoPitch = zSign * Random.Range(12.5f, 16.0f) * frontFactor * torsoScale;
                float targetTorsoYaw = sideBias * Random.Range(7.5f, 11.5f) * torsoScale;
                float targetTorsoRoll = (-localDir.x * 7.0f - sideBias * 4.5f) * torsoScale;

                _localTorsoFlinchEuler = ClampVec3(_localTorsoFlinchEuler * 0.35f + new Vector3(targetTorsoPitch, targetTorsoYaw, targetTorsoRoll) * 0.50f, 22f);
                _localTorsoFlinchVel = ClampVec3(_localTorsoFlinchVel * 0.25f + new Vector3(targetTorsoPitch, targetTorsoYaw, targetTorsoRoll) * 18.0f, 420f);

                // Subtle inertial head whip accompanying chest impact
                Vector3 headWhip = new Vector3(targetTorsoPitch * 0.55f, -targetTorsoYaw * 0.35f, targetTorsoRoll * 0.5f);
                _localHeadFlinchVel = ClampVec3(_localHeadFlinchVel + headWhip * 12f, 440f);

                // Kick struck shoulder noticeably back so rifle & upper silhouette snap visibly
                float shoulderKick = Random.Range(12f, 16.5f) * torsoScale;
                if (sideBias >= 0f)
                {
                    _localShoulderRFlinchEuler = ClampVec3(_localShoulderRFlinchEuler + new Vector3(zSign * shoulderKick, shoulderKick * 0.55f, -5f) * 0.45f, 24f);
                    _localShoulderRFlinchVel = ClampVec3(_localShoulderRFlinchVel + new Vector3(zSign * shoulderKick * 16f, shoulderKick * 9f, -80f), 420f);
                }
                else
                {
                    _localShoulderLFlinchEuler = ClampVec3(_localShoulderLFlinchEuler + new Vector3(zSign * shoulderKick, -shoulderKick * 0.55f, 5f) * 0.45f, 24f);
                    _localShoulderLFlinchVel = ClampVec3(_localShoulderLFlinchVel + new Vector3(zSign * shoulderKick * 16f, -shoulderKick * 9f, 80f), 420f);
                }

                _microStaggerTimer = Mathf.Max(_microStaggerTimer, isHeavyOrArmorHit ? 0.14f : 0.08f);
                _recoilKick = Mathf.Clamp(_recoilKick + 0.45f, 0f, 1.35f);
            }
        }

        public void SetDead(bool dead)
        {
            _isDead = dead;
            if (dead)
            {
                _telegraphProgress = 0f;
                _pendingFireTrigger = false;
                _pendingHitChestTrigger = false;
                _pendingHitHeadTrigger = false;
                HideTelegraphVisuals();

                if (_animator != null)
                {
                    _animator.enabled = false;
                }
            }
        }

        private void Update()
        {
            if (_isDead)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0.00001f)
            {
                return;
            }

            EnsureAnimatorBindingsCurrent();

            // 1. Sample horizontal ground velocity & yaw angular turn velocity.
            Vector3 flatVel;
            if (_agent != null && _agent.enabled)
            {
                Vector3 v = _agent.velocity;
                flatVel = new Vector3(v.x, 0f, v.z);
            }
            else if (_hasPrevTransformSample)
            {
                Vector3 delta = transform.position - _prevWorldPos;
                flatVel = new Vector3(delta.x, 0f, delta.z) / dt;
            }
            else
            {
                flatVel = Vector3.zero;
            }

            float currentYaw = transform.eulerAngles.y;
            float rawTurnRate = _hasPrevTransformSample ? Mathf.DeltaAngle(_prevYawDeg, currentYaw) / dt : 0f;
            _prevYawDeg = currentYaw;
            _prevWorldPos = transform.position;
            _hasPrevTransformSample = true;

            float turnLerp = 1f - Mathf.Exp(-10f * dt);
            _smoothedTurnRateDegPerSec = Mathf.Lerp(_smoothedTurnRateDegPerSec, Mathf.Clamp(rawTurnRate, -320f, 320f), turnLerp);

            // 2. Smooth SpeedNorm (0..1 relative to sprintSpeed) + anti-foot-sliding MoveSpeedMultiplier.
            float speed = flatVel.magnitude;
            float sprintRef = Mathf.Max(_referenceSprintSpeed, _referenceWalkSpeed + 0.5f, _agent != null ? _agent.speed : 0f, 2.5f);
            float targetSpeedNorm = speed < 0.07f ? 0f : Mathf.Clamp01(speed / sprintRef);
            _smoothedSpeedNorm = Mathf.SmoothDamp(_smoothedSpeedNorm, targetSpeedNorm, ref _speedNormVel, speedDampTime, 12f, dt);
            if (targetSpeedNorm <= 0f && _smoothedSpeedNorm < 0.005f)
            {
                _smoothedSpeedNorm = 0f;
            }

            float expectedClipSpeed = EvaluateExpectedClipSpeed(_smoothedSpeedNorm, _crouchWeight);
            float targetSpeedMult = (speed > 0.22f && expectedClipSpeed > 0.22f)
                ? Mathf.Clamp(speed / expectedClipSpeed, 0.72f, 1.42f)
                : 1.0f;
            _moveSpeedMultiplier = Mathf.Lerp(_moveSpeedMultiplier, targetSpeedMult, 1f - Mathf.Exp(-8f * dt));

            // 3. Smooth combat posture weights & recoil recovery.
            _crouchWeight = Mathf.MoveTowards(_crouchWeight, _targetCrouch ? 1f : 0f, dt * crouchBlendSpeed);
            _aimWeight = Mathf.MoveTowards(_aimWeight, (_isAiming && !_isReloading) ? 1f : 0f, dt * aimBlendSpeed);
            _reloadWeight = Mathf.MoveTowards(_reloadWeight, _isReloading ? 1f : 0f, dt * 7f);
            _recoilKick = Mathf.SmoothDamp(_recoilKick, 0f, ref _recoilVel, 0.075f, 30f, dt);

            if (_microStaggerTimer > 0f)
            {
                _microStaggerTimer = Mathf.Max(0f, _microStaggerTimer - dt);
            }

            float clampedDt = Mathf.Min(dt, 0.033f);
            int substeps = clampedDt > 0.016f ? 2 : 1;
            float subDt = clampedDt / substeps;
            for (int s = 0; s < substeps; s++)
            {
                StepLocalSpring(ref _localTorsoFlinchEuler, ref _localTorsoFlinchVel, subDt, 380f, 26f, 22f);
                StepLocalSpring(ref _localHeadFlinchEuler, ref _localHeadFlinchVel, subDt, 440f, 25f, 28f);
                StepLocalSpring(ref _localShoulderRFlinchEuler, ref _localShoulderRFlinchVel, subDt, 360f, 24f, 24f);
                StepLocalSpring(ref _localShoulderLFlinchEuler, ref _localShoulderLFlinchVel, subDt, 360f, 24f, 24f);
            }

            // 4. Advance procedural stride phase for fallback mode.
            if (speed > 0.15f)
            {
                float cadenceScale = _isSprinting ? 1.25f : 1f;
                _stridePhase += dt * strideFrequency * Mathf.Lerp(0.6f, 1.35f, _smoothedSpeedNorm) * cadenceScale * Mathf.PI * 2f;
            }
            else
            {
                _stridePhase = Mathf.MoveTowardsAngle(_stridePhase * Mathf.Rad2Deg, 0f, dt * 240f) * Mathf.Deg2Rad;
            }

            // 5. Feed Animator parameters BEFORE Unity evaluates the 3-layer Animator graph.
            if (IsAnimatorDriven)
            {
                PushAnimatorParameters();
            }
        }

        private void LateUpdate()
        {
            if (_isDead)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0.00001f)
            {
                return;
            }

            if (IsAnimatorDriven)
            {
                ApplyPostAnimatorUpperBodyTracking(dt, resetUnanimatedWeaponMount: true);
                ApplyLeftHandTwoBoneIK();
            }
            else
            {
                ApplyProceduralFallbackPose(dt);
                ApplyLeftHandTwoBoneIK();
            }

            UpdateTelegraphVisuals();
        }

        private void PushAnimatorParameters()
        {
            if (_hasSpeedNormParam)
            {
                _animator.SetFloat(SpeedNormHash, _smoothedSpeedNorm);
            }
            if (_hasMoveSpeedMultParam)
            {
                _animator.SetFloat(MoveSpeedMultiplierHash, _moveSpeedMultiplier);
            }
            if (_hasIsCrouchingParam)
            {
                _animator.SetBool(IsCrouchingHash, _targetCrouch);
            }
            if (_hasIsSprintingParam)
            {
                bool activeSprint = _isSprinting && !_targetCrouch && _smoothedSpeedNorm > 0.42f;
                _animator.SetBool(IsSprintingHash, activeSprint);
            }
            if (_hasAimWeightParam)
            {
                _animator.SetFloat(AimWeightHash, _aimWeight);
            }
            if (_hasIsReloadingParam)
            {
                _animator.SetBool(IsReloadingHash, _isReloading);
            }

            if (_pendingFireTrigger)
            {
                _pendingFireTrigger = false;
                if (_hasFireTriggerParam)
                {
                    _animator.SetTrigger(FireTriggerHash);
                }
            }
            if (_pendingHitChestTrigger)
            {
                _pendingHitChestTrigger = false;
                if (_hasHitChestTriggerParam)
                {
                    _animator.SetTrigger(HitChestTriggerHash);
                }
            }
            if (_pendingHitHeadTrigger)
            {
                _pendingHitHeadTrigger = false;
                if (_hasHitHeadTriggerParam)
                {
                    _animator.SetTrigger(HitHeadTriggerHash);
                }
            }
        }

        /// <summary>
        /// Post-Animator world-space additive aim tracking, dynamic turn-bank lean, and hit-flinch/recoil overlay.
        /// Uses <see cref="Quaternion.AngleAxis"/> around character world axes (<c>transform.up</c>/<c>right</c>/<c>forward</c>)
        /// so bone orientations remain 100% immune to Blender's Rigify bone local -X axis.
        /// </summary>
        private void ApplyPostAnimatorUpperBodyTracking(float dt, bool resetUnanimatedWeaponMount)
        {
            float targetAimYaw = 0f;
            float targetAimPitch = 0f;
            if (_aimWeight > 0.01f)
            {
                Vector3 origin = HeadTransform.position;
                Vector3 toTarget = _aimTargetWorldPos - origin;
                if (toTarget.sqrMagnitude > 0.25f)
                {
                    Vector3 localToTarget = transform.InverseTransformDirection(toTarget.normalized);
                    targetAimYaw = Mathf.Clamp(Mathf.Atan2(localToTarget.x, localToTarget.z) * Mathf.Rad2Deg, -48f, 48f);
                    targetAimPitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(localToTarget.y, -0.85f, 0.85f)) * Mathf.Rad2Deg, -34f, 34f);
                }
            }

            float effectiveAimWeight = _microStaggerTimer > 0f ? _aimWeight * 0.35f : _aimWeight;
            float aimLerp = 1f - Mathf.Exp(-14f * dt);
            _smoothedAimYawDeg = Mathf.Lerp(_smoothedAimYawDeg, targetAimYaw * effectiveAimWeight, aimLerp);
            _smoothedAimPitchDeg = Mathf.Lerp(_smoothedAimPitchDeg, targetAimPitch * effectiveAimWeight, aimLerp);

            // Subtle natural torso lean INTO turn direction while running (e.g. negative Z-roll leans right on a right turn).
            float moveLeanMask = Mathf.InverseLerp(0.18f, 0.78f, _smoothedSpeedNorm) * (1f - _crouchWeight * 0.55f);
            float targetBankDeg = Mathf.Clamp(-_smoothedTurnRateDegPerSec * 0.042f * moveLeanMask, -maxTurnBankDeg, maxTurnBankDeg);
            _smoothedTurnBankDeg = Mathf.Lerp(_smoothedTurnBankDeg, targetBankDeg, 1f - Mathf.Exp(-9f * dt));

            Vector3 flinchTorso = _localTorsoFlinchEuler;
            Vector3 flinchHead = _localHeadFlinchEuler;

            float recoilPitch = -_recoilKick * 3.6f;

            Vector3 up = transform.up;
            Vector3 right = transform.right;
            Vector3 forward = transform.forward;

            bool hasUpperChest = _upperChest != null;
            float spineAimShare = 0.15f;
            float chestAimShare = hasUpperChest ? 0.25f : 0.45f;
            float upperChestAimShare = hasUpperChest ? 0.20f : 0f;
            float neckAimShare = 0.15f;
            float headAimShare = 0.25f;

            // Compose parent -> child so cumulative world deltas preserve exact 15/25/20/15/25% aim distribution
            // while layering unmistakable Phase 8A directional hit-flinch snap-back across Spine/Chest/Neck/Head/Shoulders!
            ApplyWorldAdditiveEuler(
                _spine,
                _smoothedAimPitchDeg * spineAimShare + flinchTorso.x * 0.30f,
                _smoothedAimYawDeg * spineAimShare + flinchTorso.y * 0.30f,
                _smoothedTurnBankDeg * 0.45f + flinchTorso.z * 0.30f,
                right,
                up,
                forward);

            ApplyWorldAdditiveEuler(
                _chest,
                _smoothedAimPitchDeg * chestAimShare + recoilPitch * 0.45f + flinchTorso.x * (hasUpperChest ? 0.42f : 0.70f),
                _smoothedAimYawDeg * chestAimShare + flinchTorso.y * (hasUpperChest ? 0.42f : 0.70f),
                _smoothedTurnBankDeg * 0.35f + flinchTorso.z * (hasUpperChest ? 0.42f : 0.70f),
                right,
                up,
                forward);

            if (hasUpperChest)
            {
                ApplyWorldAdditiveEuler(
                    _upperChest,
                    _smoothedAimPitchDeg * upperChestAimShare + recoilPitch * 0.55f + flinchTorso.x * 0.28f,
                    _smoothedAimYawDeg * upperChestAimShare + flinchTorso.y * 0.28f,
                    _smoothedTurnBankDeg * 0.20f + flinchTorso.z * 0.28f,
                    right,
                    up,
                    forward);
            }

            ApplyWorldAdditiveEuler(
                _neck,
                _smoothedAimPitchDeg * neckAimShare + flinchHead.x * 0.35f,
                _smoothedAimYawDeg * neckAimShare + flinchHead.y * 0.35f,
                -_smoothedTurnBankDeg * 0.20f + flinchHead.z * 0.35f,
                right,
                up,
                forward);

            ApplyWorldAdditiveEuler(
                _head,
                _smoothedAimPitchDeg * headAimShare + flinchHead.x * 0.65f,
                _smoothedAimYawDeg * headAimShare + flinchHead.y * 0.65f,
                -_smoothedTurnBankDeg * 0.45f + flinchHead.z * 0.65f,
                right,
                up,
                forward);

            // Directional shoulder snap-back on chest/arm impacts
            if (_localShoulderRFlinchEuler.sqrMagnitude > 0.01f)
            {
                ApplyWorldAdditiveEuler(
                    _shoulderR != null ? _shoulderR : _upperArmR,
                    _localShoulderRFlinchEuler.x,
                    _localShoulderRFlinchEuler.y,
                    _localShoulderRFlinchEuler.z,
                    right,
                    up,
                    forward);
            }
            if (_localShoulderLFlinchEuler.sqrMagnitude > 0.01f)
            {
                ApplyWorldAdditiveEuler(
                    _shoulderL != null ? _shoulderL : _upperArmL,
                    _localShoulderLFlinchEuler.x,
                    _localShoulderLFlinchEuler.y,
                    _localShoulderLFlinchEuler.z,
                    right,
                    up,
                    forward);
            }

            // Track elevated/depressed targets cleanly with the rifle arm while keeping shoulders natural.
            if (_aimWeight > 0.05f && _upperArmR != null && Mathf.Abs(_smoothedAimPitchDeg) > 0.25f)
            {
                float armPitchTrack = Mathf.Clamp(_smoothedAimPitchDeg * 0.25f, -10f, 10f);
                _upperArmR.rotation = Quaternion.AngleAxis(armPitchTrack, right) * _upperArmR.rotation;
            }

            // WeaponMount_R carries no FBX animation curves, so ALWAYS reset to authored rest localRotation
            // every frame before applying the bounded single-frame recoil kick (prevents cumulative skyward pitch).
            if (resetUnanimatedWeaponMount && _weaponMountR != null)
            {
                _weaponMountR.localRotation = _weaponMountRRestRot;
                if (_recoilKick > 0.005f)
                {
                    _weaponMountR.rotation = Quaternion.AngleAxis(-_recoilKick * 4.5f, right) * _weaponMountR.rotation;
                }
            }
        }

        /// <summary>
        /// Runtime 2-bone analytical IK locking <c>UpperArm_L -&gt; Forearm_L -&gt; Hand_L</c> cleanly onto the rifle's
        /// <c>LeftHandGripSocket</c> with a natural outward-down elbow pole vector, smoothly blended out during reloads.
        /// Pure world-space <see cref="Quaternion.FromToRotation"/> math makes it completely invariant to bone local axes.
        /// </summary>
        private void ApplyLeftHandTwoBoneIK()
        {
            if (_upperArmL == null || _forearmL == null || _handL == null || _leftHandGripSocket == null)
            {
                return;
            }

            float weight = Mathf.Clamp01((1f - _reloadWeight) * leftHandIkWeight);
            if (weight <= 0.01f)
            {
                return;
            }

            Vector3 aPos = _upperArmL.position;
            Vector3 bPos = _forearmL.position;
            Vector3 cPos = _handL.position;

            float lenAB = Vector3.Distance(aPos, bPos);
            float lenBC = Vector3.Distance(bPos, cPos);
            if (lenAB < 0.05f || lenBC < 0.05f)
            {
                return;
            }

            Vector3 gripPos = _leftHandGripSocket.position;
            float maxReach = lenAB + lenBC;

            // Fade IK gracefully if weapon grip socket is unreasonably far (e.g. detached or uninitialized rig).
            float rawTargetDist = Vector3.Distance(aPos, gripPos);
            if (rawTargetDist > maxReach * 1.45f || rawTargetDist < 0.04f)
            {
                return;
            }

            Vector3 targetPos = Vector3.Lerp(cPos, gripPos, weight);
            Vector3 toTarget = targetPos - aPos;
            float distAT = toTarget.magnitude;
            if (distAT < 0.001f)
            {
                return;
            }

            float minReach = Mathf.Abs(lenAB - lenBC) + 0.01f;
            float clampedDist = Mathf.Clamp(distAT, minReach, maxReach * 0.996f);
            Vector3 dirAT = toTarget / distAT;

            // Natural anatomical left-elbow pole: outward-left, downward, slightly back relative to torso.
            Vector3 poleOffset = (-transform.right * 0.45f) + (-transform.up * 0.58f) + (-transform.forward * 0.22f);
            Vector3 bendDir = poleOffset - dirAT * Vector3.Dot(poleOffset, dirAT);
            if (bendDir.sqrMagnitude < 0.0001f)
            {
                Vector3 currentElbowHint = (bPos - aPos) - dirAT * Vector3.Dot(bPos - aPos, dirAT);
                bendDir = currentElbowHint.sqrMagnitude > 0.0001f ? currentElbowHint : -transform.up;
            }
            bendDir.Normalize();

            float cosAlpha = Mathf.Clamp(
                (lenAB * lenAB + clampedDist * clampedDist - lenBC * lenBC) / (2f * lenAB * clampedDist),
                -1f,
                1f);
            float sinAlpha = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAlpha * cosAlpha));

            Vector3 desiredBPos = aPos + (dirAT * cosAlpha + bendDir * sinAlpha) * lenAB;

            // 1. Swing UpperArm_L so elbow moves to desiredBPos.
            Vector3 curAB = bPos - aPos;
            Vector3 newAB = desiredBPos - aPos;
            if (curAB.sqrMagnitude > 0.00001f && newAB.sqrMagnitude > 0.00001f)
            {
                Quaternion deltaUpper = Quaternion.FromToRotation(curAB.normalized, newAB.normalized);
                _upperArmL.rotation = deltaUpper * _upperArmL.rotation;
            }

            // 2. Swing Forearm_L from updated elbow position so Hand_L locks directly onto targetPos.
            Vector3 updatedBPos = _forearmL.position;
            Vector3 curBC = _handL.position - updatedBPos;
            Vector3 newBC = targetPos - updatedBPos;
            if (curBC.sqrMagnitude > 0.00001f && newBC.sqrMagnitude > 0.00001f)
            {
                Quaternion deltaForearm = Quaternion.FromToRotation(curBC.normalized, newBC.normalized);
                _forearmL.rotation = deltaForearm * _forearmL.rotation;
            }
        }

        /// <summary>
        /// Upgraded natural full-body procedural fallback used ONLY when no Unity AnimatorController is assigned.
        /// Includes double-frequency pelvis bounce, lateral weight shift, forward run lean, chest counter-twist,
        /// foot heel-toe roll, and world-space aim tracking.
        /// </summary>
        private void ApplyProceduralFallbackPose(float dt)
        {
            float moveAmp = _smoothedSpeedNorm;
            float sinStride = Mathf.Sin(_stridePhase);
            float cosStride = Mathf.Cos(_stridePhase);
            float doubleBounce = -Mathf.Cos(_stridePhase * 2f);

            // 1. Hips: double-step vertical bounce + lateral weight shift onto stance leg + pelvic roll & yaw.
            if (_hips != null)
            {
                float strideBob = (0.5f + 0.5f * doubleBounce) * 0.048f * moveAmp * (1f - _crouchWeight * 0.55f);
                float lateralShift = sinStride * 0.032f * moveAmp * (1f - _crouchWeight * 0.4f);
                Vector3 pos = _hipsRestPos;
                pos.x += lateralShift;
                pos.y += strideBob - (_crouchWeight * crouchHipsDrop);
                _hips.localPosition = pos;

                float hipsYaw = sinStride * 8.5f * moveAmp;
                float hipsRoll = cosStride * 3.4f * moveAmp;
                float hipsPitch = _crouchWeight * 8f + (_isSprinting ? 4.5f * moveAmp : 2f * moveAmp);
                _hips.localRotation = _hipsRestRot * Quaternion.Euler(hipsPitch, hipsYaw, hipsRoll);
            }

            // 2. Legs: alternating thigh swing, knee flexion on lift phase, and heel-toe foot roll.
            float legSwing = sinStride * maxLegSwingDeg * moveAmp * (_isSprinting ? 1.18f : 1f);
            float leftKneeLift = Mathf.Max(0f, -cosStride) * maxKneeBendDeg * moveAmp;
            float rightKneeLift = Mathf.Max(0f, cosStride) * maxKneeBendDeg * moveAmp;
            float crouchThighAngle = -42f * _crouchWeight;
            float crouchKneeAngle = 78f * _crouchWeight;
            float footRollL = -cosStride * 14f * moveAmp;
            float footRollR = cosStride * 14f * moveAmp;

            if (_thighL != null) _thighL.localRotation = _thighLRestRot * Quaternion.Euler(crouchThighAngle + legSwing, 0f, 0f);
            if (_shinL != null) _shinL.localRotation = _shinLRestRot * Quaternion.Euler(crouchKneeAngle + leftKneeLift, 0f, 0f);
            if (_footL != null) _footL.localRotation = _footLRestRot * Quaternion.Euler(-(crouchThighAngle + crouchKneeAngle) * 0.35f + footRollL, 0f, 0f);

            if (_thighR != null) _thighR.localRotation = _thighRRestRot * Quaternion.Euler(crouchThighAngle - legSwing, 0f, 0f);
            if (_shinR != null) _shinR.localRotation = _shinRRestRot * Quaternion.Euler(crouchKneeAngle + rightKneeLift, 0f, 0f);
            if (_footR != null) _footR.localRotation = _footRRestRot * Quaternion.Euler(-(crouchThighAngle + crouchKneeAngle) * 0.35f + footRollR, 0f, 0f);

            // 3. Full-body forward run lean + natural chest counter-twist opposing hips.
            float runForwardLean = Mathf.Lerp(0f, _isSprinting ? 14f : 7f, moveAmp);
            float crouchLean = 14f * _crouchWeight;
            float counterTwist = -sinStride * 11f * moveAmp * (1f - _aimWeight * 0.45f);
            float breathing = Mathf.Sin(Time.time * 2.1f) * 1.1f;

            if (_spine != null)
            {
                _spine.localRotation = _spineRestRot * Quaternion.Euler((crouchLean + runForwardLean) * 0.45f, counterTwist * 0.45f, -cosStride * 1.8f * moveAmp);
            }
            if (_chest != null)
            {
                _chest.localRotation = _chestRestRot * Quaternion.Euler((crouchLean + runForwardLean) * 0.35f + breathing, counterTwist * 0.55f, 0f);
            }
            if (_upperChest != null)
            {
                _upperChest.localRotation = _upperChestRestRot * Quaternion.Euler((crouchLean + runForwardLean) * 0.20f, counterTwist * 0.25f, 0f);
            }
            if (_neck != null)
            {
                _neck.localRotation = _neckRestRot * Quaternion.Euler(-runForwardLean * 0.35f, -counterTwist * 0.35f, 0f);
            }
            if (_head != null)
            {
                _head.localRotation = _headRestRot * Quaternion.Euler(-crouchLean * 0.5f - runForwardLean * 0.4f, -counterTwist * 0.45f, 0f);
            }

            // 4. Arms & weapon posture.
            float armSway = sinStride * 6.5f * moveAmp * (1f - _aimWeight * 0.65f);
            float lowReadyPitch = Mathf.Lerp(12f, 0f, _aimWeight) + (_isSprinting ? 9f * moveAmp : 0f);
            float reloadCant = _reloadWeight * 18f;
            float recoilPitch = -_recoilKick * 8.5f;

            if (_shoulderR != null) _shoulderR.localRotation = _shoulderRRestRot * Quaternion.Euler(recoilPitch * 0.35f, 0f, 0f);
            if (_upperArmR != null) _upperArmR.localRotation = _upperArmRRestRot * Quaternion.Euler(lowReadyPitch + armSway + recoilPitch * 0.65f + reloadCant * 0.45f, 0f, 0f);
            if (_forearmR != null) _forearmR.localRotation = _forearmRRestRot * Quaternion.Euler(-_reloadWeight * 12f, 0f, 0f);

            if (_shoulderL != null) _shoulderL.localRotation = _shoulderLRestRot;
            if (_upperArmL != null) _upperArmL.localRotation = _upperArmLRestRot * Quaternion.Euler(lowReadyPitch + armSway * 0.8f + reloadCant, _reloadWeight * 14f, 0f);
            if (_forearmL != null)
            {
                float reloadMagCycle = _reloadWeight > 0.05f ? Mathf.Sin(Time.time * 9f) * 16f * _reloadWeight : 0f;
                _forearmL.localRotation = _forearmLRestRot * Quaternion.Euler(-18f * _reloadWeight + reloadMagCycle, 0f, 0f);
            }
            if (_weaponMountR != null)
            {
                _weaponMountR.localRotation = _weaponMountRRestRot * Quaternion.Euler(-_recoilKick * 8.5f + reloadCant * 0.5f, 0f, _reloadWeight * -20f);
            }

            // 5. Layer the same world-space additive aim tracking, turn-bank lean, and flinch spring on top!
            ApplyPostAnimatorUpperBodyTracking(dt, resetUnanimatedWeaponMount: false);
        }

        private static Camera ResolveMainCamera()
        {
            if (s_CachedMainCamera != null && s_CachedMainCamera.isActiveAndEnabled)
            {
                return s_CachedMainCamera;
            }
            if (Time.unscaledTime < s_NextMainCameraResolveTime)
            {
                return s_CachedMainCamera;
            }
            s_NextMainCameraResolveTime = Time.unscaledTime + 0.5f;
            s_CachedMainCamera = Camera.main;
            return s_CachedMainCamera;
        }

        private void UpdateTelegraphVisuals()
        {
            bool active = !_isDead && _telegraphProgress > 0.01f;
            if (!active)
            {
                HideTelegraphVisuals();
                return;
            }

            float pulse = Mathf.Sin(_telegraphProgress * Mathf.PI);
            float intensity = Mathf.Clamp01(0.35f + pulse * 0.95f);

            if (_glintRenderer != null && _glintQuadTransform != null)
            {
                _glintRenderer.enabled = true;

                Camera cam = ResolveMainCamera();
                if (cam != null)
                {
                    _glintQuadTransform.rotation = Quaternion.LookRotation(_glintQuadTransform.position - cam.transform.position, cam.transform.up);
                }

                float scale = Mathf.Lerp(0.032f, maxGlintScale, intensity);
                _glintQuadTransform.localScale = new Vector3(scale, scale, scale);

                Color hdrTint = new Color(
                    _telegraphColor.r * 1.65f * intensity,
                    _telegraphColor.g * 1.65f * intensity,
                    _telegraphColor.b * 1.65f * intensity,
                    Mathf.Clamp01(0.85f * intensity));
                _glintPropBlock.SetColor(BaseColorId, hdrTint);
                _glintPropBlock.SetColor(ColorId, hdrTint);
                _glintRenderer.SetPropertyBlock(_glintPropBlock);
            }

            if (enableTelegraphLaser && _telegraphLaser != null)
            {
                Vector3 origin = MuzzleTransform.position;
                Vector3 dir = _telegraphTargetPos - origin;
                float dist = Mathf.Min(45f, dir.magnitude);
                if (dist > 0.4f)
                {
                    Vector3 endPos = _telegraphTargetPos;
                    if (Physics.Raycast(origin, dir / dist, out RaycastHit hit, dist, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                    {
                        endPos = hit.point;
                    }

                    _telegraphLaser.enabled = true;
                    _telegraphLaser.SetPosition(0, origin);
                    _telegraphLaser.SetPosition(1, endPos);

                    float width = Mathf.Lerp(0.002f, laserMaxWidth, intensity);
                    _telegraphLaser.startWidth = width;
                    _telegraphLaser.endWidth = width * 0.25f;

                    Color laserColor = new Color(
                        _telegraphColor.r * 1.45f,
                        _telegraphColor.g * 1.45f,
                        _telegraphColor.b * 1.45f,
                        0.26f * intensity);
                    _laserPropBlock.SetColor(BaseColorId, laserColor);
                    _laserPropBlock.SetColor(ColorId, laserColor);
                    _telegraphLaser.SetPropertyBlock(_laserPropBlock);
                }
                else
                {
                    _telegraphLaser.enabled = false;
                }
            }
        }

        private void HideTelegraphVisuals()
        {
            if (_glintRenderer != null)
            {
                _glintRenderer.enabled = false;
            }
            if (_telegraphLaser != null)
            {
                _telegraphLaser.enabled = false;
            }
        }

        private void DiscoverAnimatorAndRenderers()
        {
            _animator = GetComponentInChildren<Animator>(true);
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                CacheAnimatorParameters();
            }

            SkinnedMeshRenderer[] skinned = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinned.Length; i++)
            {
                if (skinned[i] != null)
                {
                    skinned[i].updateWhenOffscreen = true;
                }
            }
        }

        private void EnsureAnimatorBindingsCurrent()
        {
            if (_animator == null)
            {
                _animator = GetComponentInChildren<Animator>(true);
                if (_animator != null)
                {
                    _animator.applyRootMotion = false;
                    _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
            }

            if (_animator != null && (!_animatorParamsCached || _animator.runtimeAnimatorController != _cachedController))
            {
                CacheAnimatorParameters();
            }
        }

        private void CacheAnimatorParameters()
        {
            _animatorParamsCached = false;
            _hasSpeedNormParam = false;
            _hasMoveSpeedMultParam = false;
            _hasIsCrouchingParam = false;
            _hasIsSprintingParam = false;
            _hasAimWeightParam = false;
            _hasIsReloadingParam = false;
            _hasFireTriggerParam = false;
            _hasHitChestTriggerParam = false;
            _hasHitHeadTriggerParam = false;

            _cachedController = _animator != null ? _animator.runtimeAnimatorController : null;
            if (_animator == null || _cachedController == null || !_animator.isInitialized)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                if (hash == SpeedNormHash) _hasSpeedNormParam = true;
                else if (hash == MoveSpeedMultiplierHash) _hasMoveSpeedMultParam = true;
                else if (hash == IsCrouchingHash) _hasIsCrouchingParam = true;
                else if (hash == IsSprintingHash) _hasIsSprintingParam = true;
                else if (hash == AimWeightHash) _hasAimWeightParam = true;
                else if (hash == IsReloadingHash) _hasIsReloadingParam = true;
                else if (hash == FireTriggerHash) _hasFireTriggerParam = true;
                else if (hash == HitChestTriggerHash) _hasHitChestTriggerParam = true;
                else if (hash == HitHeadTriggerHash) _hasHitHeadTriggerParam = true;
            }

            _animatorParamsCached = true;
        }

        private void BindBoneHierarchy()
        {
            _rootBone = FindDeepChild(transform, "Root");
            _hips = FindDeepChild(transform, "Hips");
            _spine = FindDeepChild(transform, "Spine");
            _chest = FindDeepChild(transform, "Chest");
            _upperChest = FindDeepChild(transform, "UpperChest");
            _neck = FindDeepChild(transform, "Neck");
            _head = FindDeepChild(transform, "Head");
            _visorGlintSocket = FindDeepChild(transform, "VisorGlintSocket");
            _shoulderL = FindDeepChild(transform, "Shoulder_L");
            _upperArmL = FindDeepChild(transform, "UpperArm_L");
            _forearmL = FindDeepChild(transform, "Forearm_L");
            _handL = FindDeepChild(transform, "Hand_L");
            _shoulderR = FindDeepChild(transform, "Shoulder_R");
            _upperArmR = FindDeepChild(transform, "UpperArm_R");
            _forearmR = FindDeepChild(transform, "Forearm_R");
            _handR = FindDeepChild(transform, "Hand_R");
            _weaponMountR = FindDeepChild(transform, "WeaponMount_R");
            _leftHandGripSocket = FindDeepChild(transform, "LeftHandGripSocket");
            _muzzleSocket = FindDeepChild(transform, "MuzzleSocket");
            _thighL = FindDeepChild(transform, "Thigh_L");
            _shinL = FindDeepChild(transform, "Shin_L");
            _footL = FindDeepChild(transform, "Foot_L");
            _thighR = FindDeepChild(transform, "Thigh_R");
            _shinR = FindDeepChild(transform, "Shin_R");
            _footR = FindDeepChild(transform, "Foot_R");

            if (_hips != null)
            {
                _hipsRestPos = _hips.localPosition;
                _hipsRestRot = _hips.localRotation;
            }
            if (_spine != null) _spineRestRot = _spine.localRotation;
            if (_chest != null) _chestRestRot = _chest.localRotation;
            if (_upperChest != null) _upperChestRestRot = _upperChest.localRotation;
            if (_neck != null) _neckRestRot = _neck.localRotation;
            if (_head != null) _headRestRot = _head.localRotation;
            if (_shoulderL != null) _shoulderLRestRot = _shoulderL.localRotation;
            if (_upperArmL != null) _upperArmLRestRot = _upperArmL.localRotation;
            if (_forearmL != null) _forearmLRestRot = _forearmL.localRotation;
            if (_shoulderR != null) _shoulderRRestRot = _shoulderR.localRotation;
            if (_upperArmR != null) _upperArmRRestRot = _upperArmR.localRotation;
            if (_forearmR != null) _forearmRRestRot = _forearmR.localRotation;
            if (_weaponMountR != null) _weaponMountRRestRot = _weaponMountR.localRotation;
            if (_thighL != null) _thighLRestRot = _thighL.localRotation;
            if (_shinL != null) _shinLRestRot = _shinL.localRotation;
            if (_footL != null) _footLRestRot = _footL.localRotation;
            if (_thighR != null) _thighRRestRot = _thighR.localRotation;
            if (_shinR != null) _shinRRestRot = _shinR.localRotation;
            if (_footR != null) _footRRestRot = _footR.localRotation;
        }

        private void BuildTelegraphVisuals()
        {
            EnsureSharedTelegraphMaterials();

            Transform anchor = _visorGlintSocket;
            if (anchor == null)
            {
                GameObject socketGo = new GameObject("VisorGlintSocket");
                socketGo.transform.SetParent(HeadTransform, false);
                socketGo.transform.localPosition = _head != null ? new Vector3(0f, 0.06f, 0.14f) : new Vector3(0f, 1.62f, 0.18f);
                anchor = socketGo.transform;
                _visorGlintSocket = anchor;
            }

            // Collider-free shared quad mesh (never creates a MeshCollider on enemy hierarchy).
            GameObject glintGo = new GameObject("VisorGlintQuad", typeof(MeshFilter), typeof(MeshRenderer));
            glintGo.layer = TacOpsLayers.EnemyBody;
            MeshFilter glintFilter = glintGo.GetComponent<MeshFilter>();
            if (glintFilter != null)
            {
                glintFilter.sharedMesh = s_SharedQuadMesh;
            }

            glintGo.transform.SetParent(anchor, false);
            glintGo.transform.localPosition = Vector3.zero;
            glintGo.transform.localScale = Vector3.one * 0.15f;
            _glintQuadTransform = glintGo.transform;

            _glintRenderer = glintGo.GetComponent<MeshRenderer>();
            if (_glintRenderer != null)
            {
                _glintRenderer.sharedMaterial = s_SharedGlintMaterial;
                _glintRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _glintRenderer.receiveShadows = false;
                _glintRenderer.enabled = false;
            }

            if (enableTelegraphLaser)
            {
                GameObject laserGo = new GameObject("TelegraphLaser");
                laserGo.layer = TacOpsLayers.EnemyBody;
                laserGo.transform.SetParent(transform, false);
                _telegraphLaser = laserGo.AddComponent<LineRenderer>();
                _telegraphLaser.positionCount = 2;
                _telegraphLaser.useWorldSpace = true;
                _telegraphLaser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _telegraphLaser.receiveShadows = false;
                _telegraphLaser.sharedMaterial = s_SharedLaserMaterial;
                _telegraphLaser.startWidth = 0.01f;
                _telegraphLaser.endWidth = 0.004f;
                _telegraphLaser.enabled = false;
            }
        }

        private static float EvaluateExpectedClipSpeed(float speedNorm, float crouchWeight)
        {
            float standSpeed;
            if (speedNorm <= 0.35f)
            {
                standSpeed = Mathf.Lerp(0f, 1.55f, speedNorm / 0.35f);
            }
            else if (speedNorm <= 0.72f)
            {
                standSpeed = Mathf.Lerp(1.55f, 3.45f, (speedNorm - 0.35f) / 0.37f);
            }
            else
            {
                standSpeed = Mathf.Lerp(3.45f, 5.55f, (speedNorm - 0.72f) / 0.28f);
            }

            float crouchSpeed = Mathf.Lerp(0f, 1.65f, Mathf.Clamp01(speedNorm / 0.45f));
            return Mathf.Lerp(standSpeed, crouchSpeed, crouchWeight);
        }

        private static void ApplyWorldAdditiveEuler(
            Transform bone,
            float pitchDeg,
            float yawDeg,
            float rollDeg,
            Vector3 rightAxis,
            Vector3 upAxis,
            Vector3 forwardAxis)
        {
            if (bone == null)
            {
                return;
            }
            if (Mathf.Abs(pitchDeg) < 0.01f && Mathf.Abs(yawDeg) < 0.01f && Mathf.Abs(rollDeg) < 0.01f)
            {
                return;
            }

            Quaternion worldDelta =
                Quaternion.AngleAxis(yawDeg, upAxis) *
                Quaternion.AngleAxis(pitchDeg, rightAxis) *
                Quaternion.AngleAxis(rollDeg, forwardAxis);

            bone.rotation = worldDelta * bone.rotation;
        }

        private static Vector3 ClampVec3(Vector3 v, float maxAbs)
        {
            return new Vector3(
                Mathf.Clamp(v.x, -maxAbs, maxAbs),
                Mathf.Clamp(v.y, -maxAbs, maxAbs),
                Mathf.Clamp(v.z, -maxAbs, maxAbs));
        }

        private static void StepLocalSpring(
            ref Vector3 value,
            ref Vector3 velocity,
            float dt,
            float stiffness,
            float damping,
            float maxAngle)
        {
            Vector3 accel = (-stiffness * value) - (damping * velocity);
            velocity += accel * dt;
            value += velocity * dt;

            value.x = Mathf.Clamp(value.x, -maxAngle, maxAngle);
            value.y = Mathf.Clamp(value.y, -maxAngle, maxAngle);
            value.z = Mathf.Clamp(value.z, -maxAngle, maxAngle);

            if (value.sqrMagnitude < 0.0001f && velocity.sqrMagnitude < 0.0001f)
            {
                value = Vector3.zero;
                velocity = Vector3.zero;
            }
        }

        private static void EnsureSharedTelegraphMaterials()
        {
            if (s_SharedQuadMesh == null)
            {
                s_SharedQuadMesh = new Mesh { name = "TacOps_VisorGlint_QuadMesh" };
                s_SharedQuadMesh.vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f),
                    new Vector3( 0.5f, -0.5f, 0f),
                    new Vector3(-0.5f,  0.5f, 0f),
                    new Vector3( 0.5f,  0.5f, 0f)
                };
                s_SharedQuadMesh.uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f)
                };
                s_SharedQuadMesh.normals = new[]
                {
                    Vector3.back,
                    Vector3.back,
                    Vector3.back,
                    Vector3.back
                };
                s_SharedQuadMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                s_SharedQuadMesh.RecalculateBounds();
            }

            if (s_SharedGlintTexture == null)
            {
                const int size = 64;
                s_SharedGlintTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "TacOps_VisorGlint_Tex",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };

                Color[] pixels = new Color[size * size];
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);

                        float core = Mathf.Exp(-r * r * 18f);
                        float horizontalFlare = Mathf.Exp(-dy * dy * 105f) * Mathf.Exp(-dx * dx * 3.8f) * 0.72f;
                        float verticalFlare = Mathf.Exp(-dx * dx * 115f) * Mathf.Exp(-dy * dy * 11f) * 0.28f;
                        float alpha = Mathf.Clamp01(core + horizontalFlare + verticalFlare) * Mathf.Clamp01(1f - r);

                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                    }
                }

                s_SharedGlintTexture.SetPixels(pixels);
                s_SharedGlintTexture.Apply(false, true);
            }

            if (s_SharedGlintMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader != null)
                {
                    s_SharedGlintMaterial = new Material(shader)
                    {
                        name = "TacOps_VisorGlint_Mat"
                    };
                    s_SharedGlintMaterial.SetTexture("_BaseMap", s_SharedGlintTexture);
                    ConfigureAdditiveUnlitMaterial(s_SharedGlintMaterial, TacOpsPalette.AccentAmber);
                }
            }

            if (s_SharedLaserMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader != null)
                {
                    s_SharedLaserMaterial = new Material(shader)
                    {
                        name = "TacOps_TelegraphLaser_Mat"
                    };
                    ConfigureAdditiveUnlitMaterial(s_SharedLaserMaterial, TacOpsPalette.ThreatCrimson);
                }
            }
        }

        private static void ConfigureAdditiveUnlitMaterial(Material mat, Color baseTint)
        {
            if (mat == null) return;
            mat.SetColor(BaseColorId, baseTint);
            mat.SetColor(ColorId, baseTint);
            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 2f);   // Additive
            mat.SetFloat("_ZWrite", 0f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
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

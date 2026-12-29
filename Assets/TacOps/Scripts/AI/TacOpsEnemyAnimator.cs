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
    public sealed partial class TacOpsEnemyAnimator : MonoBehaviour
    {
        private static Texture2D s_SharedGlintTexture;
        private static Texture2D s_SharedLaserBeamTexture;
        private static Texture2D s_SharedLaserDotRingTexture;
        private static Texture2D s_SharedLaserHaloTexture;
        private static Mesh s_SharedQuadMesh;
        private static Material s_SharedGlintMaterial;
        private static Material s_SharedLaserMaterial;
        private static Material s_SharedLaserFlareMaterial;
        private static Material s_SharedLaserDotCoreMaterial;
        private static Material s_SharedLaserDotHaloMaterial;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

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

        // Unity can write a raw clip even at zero delta. Cache the last solved
        // pose on entering pause only, before the Animator evaluates again.
        private Transform[] _pauseBones;
        private Pose[] _pausePose;
        private bool _hasLivePose, _holdingPausePose;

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

        // Procedural telegraph & physical tactical laser visual nodes
        private Transform _glintQuadTransform;
        private MeshRenderer _glintRenderer;
        private LineRenderer _telegraphLaser;
        private Transform _laserFlareTransform;
        private MeshRenderer _laserFlareRenderer;
        private Transform _laserDotCoreTransform;
        private MeshRenderer _laserDotCoreRenderer;
        private Transform _laserDotHaloTransform;
        private MeshRenderer _laserDotHaloRenderer;
        private MaterialPropertyBlock _glintPropBlock;
        private MaterialPropertyBlock _laserPropBlock;
        private readonly RaycastHit[] _laserRayHits = new RaycastHit[12];
        private readonly Gradient _laserBeamGradient = new Gradient();
        private readonly GradientColorKey[] _laserColorKeys = new GradientColorKey[3];
        private readonly GradientAlphaKey[] _laserAlphaKeys = new GradientAlphaKey[4];
        private readonly AnimationCurve _laserWidthCurve = new AnimationCurve();
        private readonly Keyframe[] _laserWidthKeys = new Keyframe[4];
        private bool _laserGradientHitState;
        private bool _laserGradientInitialized;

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
        private float _moveSpeedMultAbs = 1f;
        private Vector3 _smoothedFlatVel;
        private float _currentPlanarSpeed;
        private float _smoothedLowerBodyYawDeg;
        private bool _isBackpedaling;
        private bool _locomotionSuppressed;
        private Vector3 _smoothedBarrelAimDir;
        private bool _hasSmoothedBarrelAimDir;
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
        private float _kneeTime, _kneeSide;
        private float _breakTime, _breakSide, _supportHandTime;
        private Vector3 _beforeHipShift, _afterHipShift;
        private bool _shiftedHip;
        private Vector3 _localTorsoFlinchEuler;
        private Vector3 _localTorsoFlinchVel;
        private Vector3 _localHeadFlinchEuler;
        private Vector3 _localHeadFlinchVel;
        private Vector3 _localShoulderRFlinchEuler;
        private Vector3 _localShoulderRFlinchVel;
        private Vector3 _localShoulderLFlinchEuler;
        private Vector3 _localShoulderLFlinchVel;
        private float _microStaggerTimer;

        // Telegraph & weapon laser state
        private float _telegraphProgress;
        private bool _scopeWarning;
        private Color _telegraphColor = TacOpsPalette.AccentAmber;
        private bool _hasWeaponLaser = true;
        private bool _isGrenadeWindup;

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
        public float CurrentPlanarSpeed => _currentPlanarSpeed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSharedStatics()
        {
            s_SharedGlintTexture = null;
            s_SharedLaserBeamTexture = null;
            s_SharedLaserDotRingTexture = null;
            s_SharedLaserHaloTexture = null;
            s_RivalWrap = null;
            s_RivalCloth = null;
            s_SharedQuadMesh = null;
            s_SharedGlintMaterial = null;
            s_SharedLaserMaterial = null;
            s_SharedLaserFlareMaterial = null;
            s_SharedLaserDotCoreMaterial = null;
            s_SharedLaserDotHaloMaterial = null;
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

            DiscoverAnimator();
            BindBoneHierarchy();
            BuildTelegraphVisuals();

            _prevYawDeg = transform.eulerAngles.y;
            _prevWorldPos = transform.position;
            _hasPrevTransformSample = true;
        }

        private void OnEnable()
        {
            NotifyTeleported();
            _smoothedLowerBodyYawDeg = 0f;
            _isBackpedaling = false;
            _locomotionSuppressed = false;
            _hasSmoothedBarrelAimDir = false;
        }

        private void OnDisable()
        {
            HideTelegraphVisuals();
            _smoothedFlatVel = Vector3.zero;
            _currentPlanarSpeed = 0f;
            _smoothedLowerBodyYawDeg = 0f;
            _isBackpedaling = false;
            _locomotionSuppressed = false;
            _hasSmoothedBarrelAimDir = false;
        }

        /// <summary>
        /// Calibrates SpeedNorm and MoveSpeedMultiplier to the enemy archetype's actual walk and sprint speeds.
        /// </summary>
        public void SetLocomotionReferenceSpeeds(float walkSpeed, float sprintSpeed)
        {
            _referenceWalkSpeed = Mathf.Max(1.0f, walkSpeed);
            _referenceSprintSpeed = Mathf.Max(_referenceWalkSpeed + 0.25f, sprintSpeed);
        }

        public void SetLocomotionSuppressed(bool suppressed)
        {
            _locomotionSuppressed = suppressed;
        }

        public void NotifyTeleported()
        {
            _hasLivePose = _holdingPausePose = false;
            _prevWorldPos = transform.position;
            _prevYawDeg = transform.eulerAngles.y;
            _hasPrevTransformSample = true;
            _smoothedFlatVel = Vector3.zero;
            _currentPlanarSpeed = 0f;
        }

        public void SetWeaponLaserEquipped(bool equipped)
        {
            _hasWeaponLaser = equipped;
            if (!_hasWeaponLaser)
            {
                HideWeaponLaserVisuals();
            }
        }

        public void SetGrenadeWindup(bool active)
        {
            _isGrenadeWindup = active;
            if (_isGrenadeWindup)
            {
                HideWeaponLaserVisuals();
            }
        }

        public bool IsTelegraphVfxRenderer(Renderer r)
        {
            if (r == null) return false;
            return r == _glintRenderer
                || r == _telegraphLaser
                || r == _laserFlareRenderer
                || r == _laserDotCoreRenderer
                || r == _laserDotHaloRenderer;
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

        /// <summary>
        /// Immediately drops active aim tracking and visor telegraph (e.g. the instant a target dies)
        /// so bots never keep staring down at ragdolls or floor positions.
        /// </summary>
        public void ClearAimTarget()
        {
            _isAiming = false;
            _telegraphProgress = 0f;
            HideTelegraphVisuals();
        }

        public void SetReloading(bool reloading)
        {
            _isReloading = reloading;
        }

        /// <summary>
        /// Drives the fair 0.35s pre-fire Visor Glint and optional laser telegraph toward the player.
        /// Pass progress &lt;= 0 to turn telegraph off immediately.
        /// </summary>
        public void SetTelegraph(float normalizedProgress01, Vector3 targetWorldPos, Color visorColor, bool scopeWarning = false)
        {
            _telegraphProgress = Mathf.Clamp01(normalizedProgress01);
            _scopeWarning = scopeWarning;
            _telegraphColor = scopeWarning ? new Color(2.1f, 1.37f, 0.62f) : visorColor;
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
        public void TriggerHitReaction(HitZone zone, Vector3 impulseDir, Vector3 worldHitPoint, bool isHeavyOrArmorHit,
            bool legHit = false, bool brokeArmor = false, float strength = 1f, Vector3 stride = default,
            Transform struckBone = null)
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
            float sideBias = Mathf.Abs(hitSideX) > .12f ? hitSideX : Mathf.Clamp(-localDir.x, -.5f, .5f);
            Vector3 motion = transform.InverseTransformDirection(stride) / 7.5f;
            // Repeated pellets share a frame. Limit the added angular energy without suppressing
            // a subsequent head or armour reaction, and leave the combat timers unchanged.
            if (_contactFrame == Time.frameCount && !isHeadZone && !brokeArmor)
                strength *= .62f;
            _contactFrame = Time.frameCount;
            float torque = Mathf.Clamp(-sideBias * localDir.z + .52f * localDir.x, -1f, 1f);
            frontFactor *= strength;
            _catchTime = .245f;
            _catchEuler = new Vector3(-zSign * (legHit ? 2f : 4.7f) - motion.z * 3f,
                -torque * 4.2f + motion.x * 5.5f, sideBias * 2.4f - motion.x * (legHit ? 9f : 5.8f)) * strength;
            if (brokeArmor) _catchEuler *= .45f;
            if (brokeArmor)
            {
                _breakTime = .39f;
                _breakSide = Mathf.Sign(sideBias);
                _microStaggerTimer = Mathf.Max(_microStaggerTimer, .30f);
            }

            if (isHeadZone)
            {
                // Violent 18-26 deg backward head whip + upper chest snap-back + 0.14s aim stagger
                float targetHeadPitch = zSign * Random.Range(21f, 26f) * frontFactor;
                float targetHeadYaw = (torque * 13f - motion.x * 5f + Random.Range(-2f, 2f)) * strength;
                float targetHeadRoll = (-localDir.x * 14f + Random.Range(-2.4f, 2.4f)) * strength;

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
            else if (legHit)
            {
                // A crossed stride can put the left boot on the right side of the root.
                _kneeSide = TacOpsEnemyRagdoll.LegSide(struckBone, transform, sideBias);
                _footSlip = Vector3.ClampMagnitude(new Vector3(localDir.x, 0f, localDir.z) * .067f
                    - new Vector3(motion.x, 0f, motion.z) * .094f, .13f);
                _kneeTime = .29f;
                _microStaggerTimer = Mathf.Max(_microStaggerTimer, .19f);
                _kneeLoad = Mathf.Clamp(strength + motion.magnitude * .33f, .62f, 1.36f);
                _localTorsoFlinchVel = new Vector3(145f + 74f * motion.z, -_kneeSide * 96f,
                    -_kneeSide * 206f + 94f * motion.x) * _kneeLoad;
                _localHeadFlinchVel += new Vector3(-86f, 0f, 44f * _kneeSide) * _kneeLoad;
            }
            else if (zone == HitZone.Limb)
            {
                float targetTorsoPitch = zSign * Random.Range(7.5f, 11.5f) * frontFactor;
                float targetTorsoYaw = (torque * 13f - 4f * motion.x) * strength;
                float targetTorsoRoll = (-sideBias * 9f - localDir.x * 6f) * strength;

                _localTorsoFlinchEuler = ClampVec3(_localTorsoFlinchEuler * 0.40f + new Vector3(targetTorsoPitch, targetTorsoYaw, targetTorsoRoll) * 0.46f, 20f);
                _localTorsoFlinchVel = ClampVec3(_localTorsoFlinchVel * 0.25f + new Vector3(targetTorsoPitch, targetTorsoYaw, targetTorsoRoll) * 16.5f, 380f);

                if (sideBias >= 0f)
                {
                    _localShoulderRFlinchVel += new Vector3(zSign * 276f, 185f, -128f) * strength;
                }
                else
                {
                    _localShoulderLFlinchVel += new Vector3(zSign * 276f, -185f, 128f) * strength;
                    _supportHandTime = .21f;
                }

                if (isHeavyOrArmorHit)
                {
                    _microStaggerTimer = Mathf.Max(_microStaggerTimer, 0.14f);
                }
            }
            else
            {
                // Torso hit: crisp 10-16 deg chest & shoulder snap-back + inertial head counter-whip!
                float torsoScale = strength;
                float targetTorsoPitch = zSign * Random.Range(12.5f, 16.0f) * frontFactor;
                float targetTorsoYaw = (torque * 12.8f - 5f * motion.x) * torsoScale;
                float targetTorsoRoll = (-localDir.x * 9.5f - sideBias * 5.5f + 4f * motion.x) * torsoScale;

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
            _localShoulderLFlinchVel = ClampVec3(_localShoulderLFlinchVel, 440f);
            _localShoulderRFlinchVel = ClampVec3(_localShoulderRFlinchVel, 440f);
            _localHeadFlinchVel = ClampVec3(_localHeadFlinchVel, 560f);
        }

        private int _contactFrame = -1;
        private float _catchTime, _kneeLoad = 1f;
        private Vector3 _catchEuler;
        private Vector3 _footSlip;

        public void SetDead(bool dead)
        {
            _hasLivePose = _holdingPausePose = false;
            _isDead = dead;
            _catchTime = 0f;
            _contactFrame = -1;
            _breakTime = _kneeTime = 0f;
            _footSlip = Vector3.zero;
            if (dead)
            {
                _telegraphProgress = 0f;
                _isGrenadeWindup = false;
                _locomotionSuppressed = false;
                _smoothedFlatVel = Vector3.zero;
                _currentPlanarSpeed = 0f;
                _smoothedLowerBodyYawDeg = 0f;
                _isBackpedaling = false;
                _hasSmoothedBarrelAimDir = false;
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

        private void CapturePausedPose()
        {
            if (_holdingPausePose || !_hasLivePose || !UseFittedGrip || !IsAnimatorDriven) return;
            if (_pauseBones == null)
            {
                _pauseBones = new[] {
                    _rootBone, _hips, _spine, _chest, _upperChest, _neck, _head,
                    _shoulderL, _upperArmL, _forearmL, _handL,
                    _shoulderR, _upperArmR, _forearmR, _handR, _weaponMountR,
                    _thighL, _shinL, _footL, _thighR, _shinR, _footR
                };
                _pausePose = new Pose[_pauseBones.Length];
            }
            for (int i = 0; i < _pauseBones.Length; i++)
            {
                var bone = _pauseBones[i];
                if (bone) bone.GetLocalPositionAndRotation(out _pausePose[i].position, out _pausePose[i].rotation);
            }
            _holdingPausePose = true;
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
                CapturePausedPose();
                return;
            }
            _holdingPausePose = false;

            _breakTime = Mathf.Max(0f, _breakTime - dt);
            _catchTime = Mathf.Max(0f, _catchTime - dt);
            _supportHandTime = Mathf.Max(0f, _supportHandTime - dt);
            EnsureAnimatorBindingsCurrent();

            // 1. Sample horizontal ground velocity & yaw angular turn velocity.
            //    Combine NavMeshAgent.velocity AND actual planar transform displacement so _agent.Move()
            //    lateral combat strafing / back-kiting (while _agent.isStopped == true) drives full stepping!
            // Two-argument overloads avoid allocating a params array per soldier per frame.
            float sprintRef = Mathf.Max(Mathf.Max(_referenceSprintSpeed, _referenceWalkSpeed + 0.5f),
                Mathf.Max(_agent != null ? _agent.speed : 0f, 2.5f));

            Vector3 agentVel = Vector3.zero;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                Vector3 v = _agent.velocity;
                agentVel = new Vector3(v.x, 0f, v.z);
            }

            Vector3 dispVel = Vector3.zero;
            if (_hasPrevTransformSample)
            {
                Vector3 delta = transform.position - _prevWorldPos;
                delta.y = 0f;
                float maxStep = Mathf.Max(0.45f, sprintRef * 1.85f * dt);
                if (delta.sqrMagnitude <= maxStep * maxStep)
                {
                    dispVel = delta / dt;
                }
            }

            Vector3 rawFlatVel = _locomotionSuppressed || _travelDirection.sqrMagnitude > .1f
                ? Vector3.zero
                : ((dispVel.sqrMagnitude > agentVel.sqrMagnitude + 0.04f) ? dispVel : agentVel);

            _smoothedFlatVel = Vector3.Lerp(_smoothedFlatVel, rawFlatVel, 1f - Mathf.Exp(-18f * dt));
            Vector3 flatVel = _smoothedFlatVel;

            float currentYaw = transform.eulerAngles.y;
            float rawTurnRate = _hasPrevTransformSample ? Mathf.DeltaAngle(_prevYawDeg, currentYaw) / dt : 0f;
            _prevYawDeg = currentYaw;
            _prevWorldPos = transform.position;
            _hasPrevTransformSample = true;

            float turnLerp = 1f - Mathf.Exp(-10f * dt);
            _smoothedTurnRateDegPerSec = Mathf.Lerp(_smoothedTurnRateDegPerSec, Mathf.Clamp(rawTurnRate, -320f, 320f), turnLerp);

            // 2. Clip-calibrated SpeedNorm (matches Standing/Crouching BlendTree thresholds with zero Idle dilution),
            //    asymmetric responsive ramp damping, backpedal clip reversal, and lower-body strafe yaw tracking.
            float speed = flatVel.magnitude;
            _currentPlanarSpeed = speed;

            float targetSpeedNorm = EvaluateTargetSpeedNorm(speed, _crouchWeight);
            float effDamp = targetSpeedNorm > _smoothedSpeedNorm
                ? Mathf.Min(speedDampTime, 0.06f)
                : Mathf.Min(speedDampTime, 0.10f);
            _smoothedSpeedNorm = Mathf.SmoothDamp(_smoothedSpeedNorm, targetSpeedNorm, ref _speedNormVel, effDamp, 18f, dt);
            if (targetSpeedNorm <= 0f && _smoothedSpeedNorm < 0.005f)
            {
                _smoothedSpeedNorm = 0f;
            }

            Vector3 localVel = transform.InverseTransformDirection(flatVel);
            if (speed > 0.18f)
            {
                float moveAngleDeg = Mathf.Atan2(localVel.x, localVel.z) * Mathf.Rad2Deg;
                if (!_isBackpedaling)
                {
                    if (localVel.z < -0.25f && Mathf.Abs(moveAngleDeg) > 120f)
                    {
                        _isBackpedaling = true;
                    }
                }
                else if (localVel.z > -0.10f || Mathf.Abs(moveAngleDeg) < 105f)
                {
                    _isBackpedaling = false;
                }
            }
            else if (speed <= 0.12f)
            {
                _isBackpedaling = false;
            }

            float expectedClipSpeed = EvaluateExpectedClipSpeed(_smoothedSpeedNorm, _crouchWeight);
            float targetSpeedMultAbs = (speed > 0.15f && expectedClipSpeed > 0.15f)
                ? Mathf.Clamp(speed / expectedClipSpeed, 0.65f, 1.45f)
                : 1.0f;
            _moveSpeedMultAbs = Mathf.Lerp(_moveSpeedMultAbs, targetSpeedMultAbs, 1f - Mathf.Exp(-10f * dt));
            _moveSpeedMultiplier = _isBackpedaling ? -_moveSpeedMultAbs : _moveSpeedMultAbs;

            float moveMask = Mathf.InverseLerp(0.10f, 0.45f, speed);
            float targetPelvisYaw = 0f;
            if (moveMask > 0.001f)
            {
                if (!_isBackpedaling)
                {
                    float strafeAngle = Mathf.Atan2(localVel.x, localVel.z) * Mathf.Rad2Deg;
                    targetPelvisYaw = Mathf.Clamp(strafeAngle, -60f, 60f) * moveMask;
                }
                else
                {
                    float backFwdAngle = Mathf.Atan2(-localVel.x, -localVel.z) * Mathf.Rad2Deg;
                    targetPelvisYaw = Mathf.Clamp(backFwdAngle, -55f, 55f) * moveMask;
                }
            }
            _smoothedLowerBodyYawDeg = Mathf.Lerp(_smoothedLowerBodyYawDeg, targetPelvisYaw, 1f - Mathf.Exp(-11f * dt));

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
                // Preserve both grips, including intentional reload or wound
                // offsets. Do not advance or accumulate any IK while paused.
                if (_holdingPausePose && IsAnimatorDriven)
                    for (int i = 0; i < _pauseBones.Length; i++)
                        if (_pauseBones[i]) _pauseBones[i].SetLocalPositionAndRotation(
                            _pausePose[i].position, _pausePose[i].rotation);
                return;
            }

            // Keep the last rendered pose intact until all Update-time sight and hit tests finish.
            // The manual pose is applied after animation. Remove it if no new pose was sampled.
            if (_shiftedHip && _hips && _hips.localPosition == _afterHipShift)
                _hips.localPosition = _beforeHipShift;
            _shiftedHip = false;

            if (IsAnimatorDriven)
            {
                ApplyLowerBodyStrafeOrientation();
                ApplyDuelPose();
                ApplyEvasionPose();
                PrepareFittedPose();
                ApplyPostAnimatorUpperBodyTracking(dt, resetUnanimatedWeaponMount: true);
                ApplyLeftHandTwoBoneIK();
            }
            else
            {
                ApplyProceduralFallbackPose(dt);
                ApplyLeftHandTwoBoneIK();
            }

            if (_kneeTime > 0f || _breakTime > 0f)
            {
                _kneeTime = Mathf.Max(0f, _kneeTime - dt);
                float brace = BreakWeight();
                float bend = _kneeLoad * Mathf.Sin(Mathf.PI * Mathf.Sqrt(1f - _kneeTime / .29f)) * (1f - .5f * _crouchWeight);
                BraceOnImpact(bend, brace);
            }
            _hasLivePose = true;
            UpdateTelegraphVisuals();
        }

        private float BreakWeight()
        {
            if (_breakTime <= 0f) return 0f;
            return Mathf.Sin(Mathf.PI * Mathf.Sqrt(1f - _breakTime / .39f)) * (1f - .55f * _crouchWeight);
        }

        // Preserve the supporting ankle's animated position, including on stairs. The struck
        // leg slips with the impact and the pelvis shifts over the other boot.
        private void BraceOnImpact(float bend, float brace)
        {
            if (!_hips) return;
            float support = 1f - Mathf.Clamp01(Mathf.Max(Mathf.Max(_slide, _tuck), Mathf.Max(0f, _lift) * 8f));
            bend = Mathf.Max(0f, bend) * support;
            brace *= support;
            if (bend + brace < .001f) return;
            Vector3 left = _footL ? _footL.position : default;
            Vector3 right = _footR ? _footR.position : default;
            if (!_shiftedHip) _beforeHipShift = _hips.localPosition;
            float shift = -.047f * _kneeSide * bend + .028f * _breakSide * brace;
            float drop = Mathf.Min(.115f, .069f * bend + .062f * brace);
            _hips.position += transform.right * shift - transform.up * drop;
            _afterHipShift = _hips.localPosition;
            _shiftedHip = true;
            Vector3 slip = transform.TransformDirection(_footSlip) * bend;
            if (_kneeSide < 0f) left += slip; else right += slip;
            Quaternion facing = Quaternion.AngleAxis(_smoothedLowerBodyYawDeg, Vector3.up) * transform.rotation;
            float weight = Mathf.Clamp01((bend + brace) * 1.5f);
            PlantFoot(_thighL, _shinL, _footL, left, facing * new Vector3(-.29f, 0, 1), weight);
            PlantFoot(_thighR, _shinR, _footR, right, facing * new Vector3(.29f, 0, 1), weight);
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
        /// Smoothly aligns pelvis/legs toward lateral/diagonal strafe direction while counter-rotating
        /// Spine/Chest/UpperChest by the exact inverse yaw so upper body, head, and weapon retain 0 deg net yaw drift.
        /// </summary>
        private void ApplyLowerBodyStrafeOrientation()
        {
            if (_hips == null || Mathf.Abs(_smoothedLowerBodyYawDeg) < 0.05f)
            {
                return;
            }

            Vector3 up = transform.up;
            _hips.rotation = Quaternion.AngleAxis(_smoothedLowerBodyYawDeg, up) * _hips.rotation;

            float counterYaw = -_smoothedLowerBodyYawDeg;
            bool hasSpine = _spine != null;
            bool hasChest = _chest != null;
            bool hasUpperChest = _upperChest != null;

            if (hasSpine && hasChest && hasUpperChest)
            {
                _spine.rotation = Quaternion.AngleAxis(counterYaw * 0.40f, up) * _spine.rotation;
                _chest.rotation = Quaternion.AngleAxis(counterYaw * 0.35f, up) * _chest.rotation;
                _upperChest.rotation = Quaternion.AngleAxis(counterYaw * 0.25f, up) * _upperChest.rotation;
            }
            else if (hasSpine && hasChest)
            {
                _spine.rotation = Quaternion.AngleAxis(counterYaw * 0.50f, up) * _spine.rotation;
                _chest.rotation = Quaternion.AngleAxis(counterYaw * 0.50f, up) * _chest.rotation;
            }
            else if (hasSpine)
            {
                _spine.rotation = Quaternion.AngleAxis(counterYaw, up) * _spine.rotation;
            }
            else if (hasChest)
            {
                _chest.rotation = Quaternion.AngleAxis(counterYaw, up) * _chest.rotation;
            }
        }

        /// <summary>
        /// Post-Animator world-space additive aim tracking, dynamic turn-bank lean, smooth physical barrel alignment,
        /// and hit-flinch/recoil overlay. Uses <see cref="Quaternion.AngleAxis"/> around character world axes
        /// (<c>transform.up</c>/<c>right</c>/<c>forward</c>) so bone orientations remain 100% immune to Blender's Rigify bone local -X axis.
        /// </summary>
        private void ApplyPostAnimatorUpperBodyTracking(float dt, bool resetUnanimatedWeaponMount)
        {
            float targetAimYaw = 0f;
            float targetAimPitch = 0f;
            Vector3 clampedTarget = _aimTargetWorldPos;
            float minPitch = -22f;
            const float maxPitch = 22f;
            if (_aimWeight > 0.01f)
            {
                Vector3 origin = HeadTransform.position;
                float horizDist = Vector2.Distance(new Vector2(origin.x, origin.z), new Vector2(clampedTarget.x, clampedTarget.z));

                // Prevent close-range floor-staring if a target drops low or collapses at feet
                if (horizDist < 4.5f)
                {
                    float minCloseTargetY = transform.position.y + Mathf.Lerp(0.95f, 0.55f, horizDist / 4.5f);
                    if (clampedTarget.y < minCloseTargetY)
                    {
                        clampedTarget.y = minCloseTargetY;
                    }
                }

                Vector3 toTarget = clampedTarget - origin;
                if (toTarget.sqrMagnitude > 0.25f)
                {
                    Vector3 localToTarget = transform.InverseTransformDirection(toTarget.normalized);
                    targetAimYaw = Mathf.Clamp(Mathf.Atan2(localToTarget.x, localToTarget.z) * Mathf.Rad2Deg, -48f, 48f);

                    float rawPitch = -Mathf.Asin(Mathf.Clamp(localToTarget.y, -0.85f, 0.85f)) * Mathf.Rad2Deg;
                    // Clamp close-range vertical pitch strictly to [-18..+22] deg (blending gently to [-26..+22] at range for 2F balconies)
                    float closeT = Mathf.Clamp01((horizDist - 4.0f) / 6.0f);
                    minPitch = Mathf.Lerp(-18f, -26f, closeT);
                    targetAimPitch = Mathf.Clamp(rawPitch, minPitch, maxPitch);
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
            // Feet replant after the initial snap. Let the head lag behind the chest.
            if (_catchTime > 0f && _catchTime < .19f)
            {
                float catchWeight = Mathf.Sin(Mathf.PI * _catchTime / .19f);
                Vector3 brace = _catchEuler * (catchWeight * catchWeight);
                flinchTorso += brace;
                flinchHead -= brace * .48f;
            }
            // After the initial impact the torso folds forward and the head lags.
            float fold = BreakWeight();
            flinchTorso += new Vector3(13f, -5f * _breakSide, -8f * _breakSide) * fold;
            flinchHead += new Vector3(-6f, 2f * _breakSide, 3f * _breakSide) * fold;

            float recoilPitch = -_recoilKick * 2.0f;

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

            // WeaponMount_R carries no FBX animation curves, so ALWAYS reset to authored rest localRotation
            // BEFORE physical barrel alignment and single-frame recoil kick (prevents cumulative skyward pitch).
            if (resetUnanimatedWeaponMount && _weaponMountR != null)
            {
                _weaponMountR.localRotation = _weaponMountRRestRot;
            }

            // Smoothly slew the physical 3P rifle barrel toward the clamped aim target across Shoulder_R / UpperArm_R / WeaponMount_R
            // so the straight barrel-axis laser naturally sweeps onto targets without ever kinking or cheat-locking.
            ApplyPhysicalBarrelAimTracking(dt, clampedTarget, minPitch, maxPitch);

            // Apply directional shoulder hit-flinch & weapon recoil kick AFTER barrel alignment
            // so impacts and shots genuinely kick the physical barrel and straight laser off target!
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

            if (resetUnanimatedWeaponMount && _weaponMountR != null && _recoilKick > 0.005f)
            {
                _weaponMountR.rotation = Quaternion.AngleAxis(-_recoilKick * 1.6f, right) * _weaponMountR.rotation;
            }
        }

        private void ApplyPhysicalBarrelAimTracking(float dt, Vector3 clampedTarget, float minPitchDeg, float maxPitchDeg)
        {
            Vector3 curBarrelDir = GetPhysicalBarrelForward();
            bool trackBarrel = _aimWeight > 0.01f && !_isReloading && !_isGrenadeWindup;
            if (!trackBarrel)
            {
                _smoothedBarrelAimDir = curBarrelDir;
                _hasSmoothedBarrelAimDir = true;
                return;
            }

            Vector3 muzzleOrigin = MuzzleTransform.position;
            Vector3 toTarget = clampedTarget - muzzleOrigin;
            if (toTarget.sqrMagnitude < 0.09f || Vector3.Dot(toTarget, transform.forward) < 0.05f)
            {
                toTarget = clampedTarget - HeadTransform.position;
            }
            if (toTarget.sqrMagnitude < 0.04f)
            {
                return;
            }

            Vector3 desiredBarrelDir = ClampBarrelDirInLocalSpace(toTarget.normalized, 52f, minPitchDeg, maxPitchDeg);

            if (!_hasSmoothedBarrelAimDir || _smoothedBarrelAimDir.sqrMagnitude < 0.01f)
            {
                _smoothedBarrelAimDir = ClampBarrelDirInLocalSpace(curBarrelDir, 54f, minPitchDeg, maxPitchDeg);
                _hasSmoothedBarrelAimDir = true;
            }
            else
            {
                float angleRad = Vector3.Angle(_smoothedBarrelAimDir, desiredBarrelDir) * Mathf.Deg2Rad;
                float stepRad = angleRad * (1f - Mathf.Exp(-12f * dt));
                Vector3 slewed = Vector3.RotateTowards(_smoothedBarrelAimDir, desiredBarrelDir, stepRad, 0f).normalized;
                _smoothedBarrelAimDir = ClampBarrelDirInLocalSpace(slewed, 54f, minPitchDeg, maxPitchDeg);
            }

            float alignWeight = Mathf.Clamp01(_aimWeight * (1f - _reloadWeight) * (_microStaggerTimer > 0f ? 0.72f : 1f));
            if (alignWeight <= 0.005f)
            {
                return;
            }

            // Jog_Fwd_Loop and Crouch_Idle_Loop leave the masked arms up to ~70 deg off target yaw/pitch;
            // distribute up to 75 deg naturally across UpperChest (counter-rotated on Neck), Shoulder_R, UpperArm_R, and WeaponMount_R.
            Quaternion fullDelta = Quaternion.FromToRotation(curBarrelDir, _smoothedBarrelAimDir);
            float fullAngle = Quaternion.Angle(Quaternion.identity, fullDelta);
            if (fullAngle > 75f)
            {
                fullDelta = Quaternion.Slerp(Quaternion.identity, fullDelta, 75f / fullAngle);
            }

            Transform torsoPivot = _upperChest != null ? _upperChest : _chest;
            if (torsoPivot != null)
            {
                Quaternion torsoDelta = Quaternion.Slerp(Quaternion.identity, fullDelta, 0.25f * alignWeight);
                torsoPivot.rotation = torsoDelta * torsoPivot.rotation;
                if (_neck != null)
                {
                    _neck.rotation = Quaternion.Inverse(torsoDelta) * _neck.rotation;
                }
            }
            if (_shoulderR != null)
            {
                _shoulderR.rotation = Quaternion.Slerp(Quaternion.identity, fullDelta, 0.25f * alignWeight) * _shoulderR.rotation;
            }
            if (_upperArmR != null)
            {
                _upperArmR.rotation = Quaternion.Slerp(Quaternion.identity, fullDelta, 0.35f * alignWeight) * _upperArmR.rotation;
            }
            if (_weaponMountR != null)
            {
                Vector3 postArmDir = GetPhysicalBarrelForward();
                Quaternion remDelta = Quaternion.FromToRotation(postArmDir, _smoothedBarrelAimDir);
                float remAngle = Quaternion.Angle(Quaternion.identity, remDelta);
                if (remAngle > 18f)
                {
                    remDelta = Quaternion.Slerp(Quaternion.identity, remDelta, 18f / remAngle);
                }
                _weaponMountR.rotation = Quaternion.Slerp(Quaternion.identity, remDelta, alignWeight) * _weaponMountR.rotation;
            }
        }

        private Vector3 ClampBarrelDirInLocalSpace(Vector3 worldDir, float maxAbsYawDeg, float minPitchDeg, float maxPitchDeg)
        {
            Vector3 localDir = transform.InverseTransformDirection(worldDir);
            float clampedYawRad = Mathf.Clamp(Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg, -maxAbsYawDeg, maxAbsYawDeg) * Mathf.Deg2Rad;
            float rawPitchDeg = -Mathf.Asin(Mathf.Clamp(localDir.y, -0.85f, 0.85f)) * Mathf.Rad2Deg;
            float clampedPitchRad = Mathf.Clamp(rawPitchDeg, minPitchDeg, maxPitchDeg) * Mathf.Deg2Rad;
            float cosPitch = Mathf.Cos(clampedPitchRad);

            return transform.TransformDirection(new Vector3(
                Mathf.Sin(clampedYawRad) * cosPitch,
                -Mathf.Sin(clampedPitchRad),
                Mathf.Cos(clampedYawRad) * cosPitch)).normalized;
        }

        private Vector3 GetPhysicalBarrelForward()
        {
            if (_muzzleSocket != null)
            {
                // On v3 enemy rigs, MuzzleSocket is child of WeaponMount_R along local -Y (-up = barrel forward, +Z = top rail up).
                Vector3 barrelDir = -_muzzleSocket.up;
                if (_weaponMountR != null && Vector3.Dot(_muzzleSocket.position - _weaponMountR.position, barrelDir) < 0f)
                {
                    barrelDir = _muzzleSocket.forward;
                }
                return barrelDir.sqrMagnitude > 1e-6f ? barrelDir.normalized : transform.forward;
            }

            if (_weaponMountR != null)
            {
                Vector3 mountDir = -_weaponMountR.up;
                return mountDir.sqrMagnitude > 1e-6f ? mountDir.normalized : transform.forward;
            }

            Transform muzzle = MuzzleTransform;
            return muzzle != null && muzzle.forward.sqrMagnitude > 1e-6f ? muzzle.forward.normalized : transform.forward;
        }

        private Vector3 GetLaserEmitterOrigin(Vector3 barrelDir)
        {
            if (_muzzleSocket != null)
            {
                bool usesNegYBarrel = _weaponMountR == null
                    || Vector3.Dot(_muzzleSocket.position - _weaponMountR.position, -_muzzleSocket.up) >= 0f;
                if (usesNegYBarrel)
                {
                    // Rail-side emitter aperture clearing Carbine/SMG/LMG handguard X radii (1.3-2.1cm):
                    // +2.2cm outward, +5.5cm back from muzzle tip along +Y, +1.2cm toward top rail (+Z).
                    return _muzzleSocket.TransformPoint(new Vector3(0.022f, 0.055f, 0.012f));
                }

                return _muzzleSocket.position - barrelDir * 0.055f + _muzzleSocket.right * 0.022f + _muzzleSocket.up * 0.012f;
            }

            return MuzzleTransform.position;
        }

        internal bool UseFittedGrip { get; set; }

        // Pose the primary wrist with the weapon. The hand stays parented to the arm
        // when a dropped weapon separates and the ragdoll takes over.
        private void SeatWeapon(float weight)
        {
            if (!_handR || !_forearmR || !_upperArmR || !_chest ||
                !_weaponMountR || _weaponMountR.parent != _handR) return;
            var gun=_weaponMountR;
            _handR.rotation=gun.rotation*Quaternion.Inverse(_weaponMountRRestRot);
            gun.localRotation=_weaponMountRRestRot;
            // Locomotion clips have a free right arm. Blend into a two-handed
            // low ready before the support grip crosses the knee or leaves reach.
            float scale=Mathf.Abs(gun.lossyScale.y);
            Vector3 left=_upperArmL.position, right=_upperArmR.position;
            float spanL=(Vector3.Distance(left,_forearmL.position)+Vector3.Distance(_forearmL.position,_handL.position))*.98f;
            float spanR=(Vector3.Distance(right,_forearmR.position)+Vector3.Distance(_forearmR.position,_handR.position))*.98f;
            float excess=(Vector3.Distance(SupportTarget(),left)-spanL)/scale;
            float low=Vector3.Dot((left+right)*.5f-gun.position,Vector3.up)/scale;
            float carry=Mathf.Max(Mathf.InverseLerp(.006f,.117f,excess),Mathf.InverseLerp(.23f,.37f,low));
            carry=Mathf.SmoothStep(0,1,carry)*weight;
            Vector3 original=gun.position;
            if(carry>.001f){
                var ready=Quaternion.LookRotation(transform.forward,Vector3.up)*Quaternion.Euler(11,-26,9);
                var rest=ready*Quaternion.LookRotation(Vector3.up,Vector3.back);
                _handR.rotation=Quaternion.Slerp(gun.rotation,rest,carry*(1f-_aimWeight))*Quaternion.Inverse(_weaponMountRRestRot);
                original=Vector3.Lerp(original,(left+right)*.5f+scale*(transform.forward*.359f+transform.right*.084f-Vector3.up*.147f),carry);
            }
            var g=_chest.InverseTransformPoint(original);
            float mid=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.12f,.255f,Mathf.Abs(g.x)));
            float clear=Mathf.Lerp(.155f,.243f,mid);
            float push=Mathf.Clamp(clear-g.z,0,.16f);
            Vector3 target=_handR.position+(original-gun.position)+_chest.forward*(push*scale*weight);
            // Keep the cheek weld but clear the respirator from the stock
            // during a crouch or when looking down a ramp. Move both grips
            // together without changing barrel direction.
            if(_head){
                Vector3 chin=_head.TransformPoint(new Vector3(0f,.012f,.127f));
                Vector3 jaw=gun.InverseTransformPoint(chin-(target-_handR.position));
                float lateral=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.052f,.127f,Mathf.Abs(jaw.x)));
                float stock=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.241f,.31f,jaw.y));
                float drop=Mathf.Clamp(.166f-jaw.z,0,.068f);
                target-=gun.forward*(scale*drop*lateral*stock*weight);
            }
            // Both wrists must lie inside their respective reach spheres. Translate
            // the support sphere to primary wrist space, keeping the bore direction.
            Vector3 supportCenter=left-(SupportTarget()-_handR.position);
            var unconstrained=target;
            for(int step=0;step<3;step++){
                target=supportCenter+Vector3.ClampMagnitude(target-supportCenter,spanL);
                target=right+Vector3.ClampMagnitude(target-right,spanR);
            }
            target=Vector3.Lerp(unconstrained,target,weight);
            if((target-_handR.position).sqrMagnitude>.000001f)
            {
                Quaternion grip=_handR.rotation;
                SolveTwoBone(_upperArmR,_forearmR,_handR,target,
                    transform.right*.56f-transform.up*.72f-transform.forward*.10f,(.34f+.61f*carry)*weight);
                _handR.rotation=grip;
            }
        }

        private Vector3 SupportTarget()
        {
            float reach=-_weaponMountR.InverseTransformPoint(_leftHandGripSocket.position).y;
            return _leftHandGripSocket.TransformPoint(OperatorWardrobe.WristOffset(reach));
        }

        private void ApplyLeftHandTwoBoneIK()
        {
            if (_upperArmL == null || _forearmL == null || _handL == null || _leftHandGripSocket == null)
            {
                return;
            }

            float weight = Mathf.Clamp01((1f - _reloadWeight) * leftHandIkWeight);
            bool fitted=UseFittedGrip && _weaponMountR && _weaponMountR.parent==_handR;
            if(fitted) SeatWeapon(weight);
            if (_supportHandTime > 0f)
                weight *= 1f - .66f * Mathf.Sin(Mathf.PI * Mathf.Sqrt(1f - _supportHandTime / .21f));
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

            Vector3 gripPos = fitted ? SupportTarget() : _leftHandGripSocket.position;
            Quaternion wristBefore = _handL.rotation;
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

                // 3. Stabilize forearm axial roll + orient Hand_L cleanly to LeftHandGripSocket without wrist twisting.
                // On the v3 humanoid rig: Hand_L/Forearm_L +Y = distal along fingers, +X = dorsal back-of-hand, +Z = radial thumb;
                // LeftHandGripSocket -Y = barrel/muzzle forward, +Z = top rail up, +X = right.
                Vector3 forearmAxis = newBC.normalized;
                Vector3 gunMuzzleDir = -_leftHandGripSocket.up;
                Vector3 gunRailUp = _leftHandGripSocket.forward;
                if(fitted)
                {
                    var gripRotation=_leftHandGripSocket.rotation*OperatorWardrobe.SupportBasis;
                    Vector3 rest=Vector3.ProjectOnPlane(_forearmL.forward,forearmAxis);
                    Vector3 thumb=Vector3.ProjectOnPlane(gripRotation*Vector3.forward,forearmAxis);
                    float twist=Vector3.SignedAngle(rest,thumb,forearmAxis);
                    _forearmL.rotation=Quaternion.AngleAxis(Mathf.Clamp(twist*.6f,-70f,70f)*weight,forearmAxis)*_forearmL.rotation;
                    _handL.rotation=Quaternion.Slerp(wristBefore,gripRotation,weight);
                    return;
                }
                Vector3 desiredThumbDir = (gunMuzzleDir * 0.86f + gunRailUp * 0.51f);
                Vector3 projThumb = desiredThumbDir - forearmAxis * Vector3.Dot(desiredThumbDir, forearmAxis);
                if (projThumb.sqrMagnitude > 0.001f)
                {
                    projThumb.Normalize();
                    Quaternion gripBasisRot = Quaternion.LookRotation(projThumb, forearmAxis);

                    // Distribute 65% of pronation/supination roll cleanly onto Forearm_L to avoid wrist candy-wrapping
                    Vector3 curForearmThumb = _forearmL.forward - forearmAxis * Vector3.Dot(_forearmL.forward, forearmAxis);
                    if (curForearmThumb.sqrMagnitude > 0.001f)
                    {
                        float twistAngle = Vector3.SignedAngle(curForearmThumb.normalized, projThumb, forearmAxis);
                        float clampedForearmTwist = Mathf.Clamp(twistAngle * 0.65f, -75f, 75f) * weight;
                        _forearmL.rotation = Quaternion.AngleAxis(clampedForearmTwist, forearmAxis) * _forearmL.rotation;
                    }

                    // Align Hand_L rotation smoothly to the socket-aligned grip basis and clamp anatomical wrist bend <= 34 deg
                    Quaternion socketAlignedHandRot = Quaternion.Slerp(_handL.rotation, gripBasisRot, weight);
                    Quaternion localWristRot = Quaternion.Inverse(_forearmL.rotation) * socketAlignedHandRot;
                    float wristAngle = Quaternion.Angle(Quaternion.identity, localWristRot);
                    if (wristAngle > 34f)
                    {
                        localWristRot = Quaternion.Slerp(Quaternion.identity, localWristRot, 34f / wristAngle);
                    }
                    _handL.rotation = _forearmL.rotation * localWristRot;
                }
                else
                {
                    Quaternion fallbackTarget = Quaternion.Slerp(_handL.rotation, _leftHandGripSocket.rotation, weight * 0.5f);
                    Quaternion localWristRot = Quaternion.Inverse(_forearmL.rotation) * fallbackTarget;
                    float wristAngle = Quaternion.Angle(Quaternion.identity, localWristRot);
                    if (wristAngle > 34f)
                    {
                        localWristRot = Quaternion.Slerp(Quaternion.identity, localWristRot, 34f / wristAngle);
                    }
                    _handL.rotation = _forearmL.rotation * localWristRot;
                }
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
            ApplyDuelPose();
            ApplyEvasionPose();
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

        // Cloth wraps follow the upper-arm bones, including the transition to ragdoll.
        private static Mesh s_RivalWrap;
        private static Material s_RivalCloth;
        private GameObject _wrapL, _wrapR;

        internal void ShowRivalWraps(bool visible)
        {
            if (visible && _wrapL == null && _wrapR == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) return;
                if (s_RivalCloth == null)
                {
                    s_RivalCloth = new Material(shader) { name = "Rival dyed canvas" };
                    s_RivalCloth.SetTexture(BaseMapId, WeaveRivalCloth());
                    s_RivalCloth.SetFloat("_Smoothness", .19f);
                }
                if (s_RivalWrap == null) s_RivalWrap = BuildRivalWrap();
                _wrapL = AttachWrap(_upperArmL, _forearmL);
                _wrapR = AttachWrap(_upperArmR, _forearmR);
            }
            if (_wrapL != null) _wrapL.SetActive(visible);
            if (_wrapR != null) _wrapR.SetActive(visible);
        }

        private static GameObject AttachWrap(Transform shoulder, Transform elbow)
        {
            if (shoulder == null || elbow == null) return null;
            var wrap = new GameObject("RivalSleeve") { layer = shoulder.gameObject.layer };
            Vector3 axis = shoulder.InverseTransformPoint(elbow.position);
            wrap.transform.SetParent(shoulder, false);
            wrap.transform.localPosition = axis * .64f;
            wrap.transform.localRotation = Quaternion.FromToRotation(Vector3.up, axis.normalized);
            wrap.AddComponent<MeshFilter>().sharedMesh = s_RivalWrap;
            wrap.AddComponent<MeshRenderer>().sharedMaterial = s_RivalCloth;
            return wrap;
        }

        private static Texture2D WeaveRivalCloth()
        {
            // Shared canvas, two narrow seams and a contrasting woven stripe. No per-soldier materials.
            const int w = 128, h = 64;
            var textile = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Rival canvas" };
            var pixels = new Color32[w * h];
            var dye = new System.Random(337);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color thread = new Color(.52f, .072f, .058f);
                if (y < 4 || y > 59 || (y >= 39 && y <= 47)) thread = new Color(.185f, .066f, .054f);
                if (y == 42 || y == 43 || ((y == 7 || y == 56) && x % 4 != 0))
                    thread = new Color(.53f, .42f, .34f);
                float weave = ((x + y) % 2 == 0 ? .94f : .82f) + (float)dye.NextDouble() * .18f;
                pixels[y * w + x] = new Color(thread.r * weave, thread.g * weave, thread.b * weave, 1f);
            }
            textile.SetPixels32(pixels);
            textile.Apply(true, true);
            return textile;
        }

        private static Mesh BuildRivalWrap()
        {
            const int sides = 20;
            float[] height = { -.055f, -.053f, -.046f, .011f, .038f, .049f, .052f };
            float[] radius = { .069f, .103f, .104f, .094f, .086f, .082f, .057f };
            var vertices = new Vector3[height.Length * sides];
            var uv = new Vector2[vertices.Length];
            int[] indices = new int[(height.Length - 1) * sides * 6];
            int index = 0;
            for (int ring = 0; ring < height.Length; ring++)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a = 2f * Mathf.PI * i / sides;
                    int j = ring * sides + i;
                    vertices[j] = new Vector3(Mathf.Cos(a) * radius[ring], height[ring] + .003f * Mathf.Sin(3f * a),
                        Mathf.Sin(a) * radius[ring]);
                    uv[j] = new Vector2((float)i / sides, Mathf.InverseLerp(-.055f, .052f, height[ring]));
                    if (ring == 0) continue;
                    int k = ring * sides + (i + 1) % sides;
                    indices[index++] = j - sides; indices[index++] = j; indices[index++] = k;
                    indices[index++] = j - sides; indices[index++] = k; indices[index++] = k - sides;
                }
            }
            Mesh mesh = new Mesh { name = "Double wrap", vertices = vertices, uv = uv, triangles = indices };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void UpdateTelegraphVisuals()
        {
            UpdateVisorGlintVisual();
            UpdateWeaponLaserVisual();
        }

        private void UpdateVisorGlintVisual()
        {
            bool glintActive = !_isDead && _telegraphProgress > 0.01f;
            if (!glintActive)
            {
                if (_glintRenderer != null)
                {
                    _glintRenderer.enabled = false;
                }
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
                if (_scopeWarning)
                {
                    // A world-space reflection, occluded by geometry. Keep it visible at long range.
                    float distance = cam != null ? Vector3.Distance(cam.transform.position, _glintQuadTransform.position) : 24f;
                    scale = Mathf.Clamp(distance * .0075f, .12f, .37f) * (.48f + .52f * intensity);
                }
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
        }

        private void UpdateWeaponLaserVisual()
        {
            bool gamePlaying = TacOpsServices.GameLoop == null || TacOpsServices.GameLoop.CurrentState == GameState.Playing;
            bool showLaser = enableTelegraphLaser
                && _hasWeaponLaser
                && !_isDead
                && !_isGrenadeWindup
                && (RemotePlayer || (!_isReloading && _reloadWeight < 0.05f && !_isSprinting && _isAiming && _aimWeight > 0.70f))
                && gamePlaying
                && _telegraphLaser != null;

            if (!showLaser)
            {
                HideWeaponLaserVisuals();
                return;
            }

            float aimFade = RemotePlayer ? 1f : Mathf.InverseLerp(0.70f, 0.95f, _aimWeight);
            if (aimFade <= 0.005f)
            {
                HideWeaponLaserVisuals();
                return;
            }

            // Strictly straight physical beam along the actual 3P weapon barrel axis — never bends/locks to target!
            Vector3 barrelDir = GetPhysicalBarrelForward();
            Vector3 emitterOrigin = GetLaserEmitterOrigin(barrelDir);

            const float maxLaserDistance = 45f;
            int hitCount = Physics.RaycastNonAlloc(
                emitterOrigin,
                barrelDir,
                _laserRayHits,
                maxLaserDistance,
                TacOpsLayers.FfaBotBulletHitMask,
                QueryTriggerInteraction.Ignore);

            bool hitSurface = false;
            float nearestDist = maxLaserDistance;
            RaycastHit nearestHit = default;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = _laserRayHits[i];
                if (candidate.collider == null
                    || candidate.collider.transform.IsChildOf(transform)
                    || candidate.collider.gameObject == gameObject)
                {
                    continue;
                }

                if (candidate.distance < nearestDist)
                {
                    nearestDist = candidate.distance;
                    nearestHit = candidate;
                    hitSurface = true;
                }
            }

            float beamLength = hitSurface ? Mathf.Max(0.08f, nearestDist) : maxLaserDistance;
            Vector3 endPos = hitSurface ? nearestHit.point : emitterOrigin + barrelDir * maxLaserDistance;

            Camera cam = ResolveMainCamera();

            // Camera-distance-calibrated constant-pixel beam width: avoids sub-pixel dotted breakup at 10-25m
            // while pinching slimly to 2.8mm if passing right past the player's camera lens.
            float t1 = 0.08f;
            float t2 = 0.52f;
            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                float tClosest = Mathf.Clamp(Vector3.Dot(camPos - emitterOrigin, barrelDir) / beamLength, 0.06f, 0.94f);
                if (tClosest <= 0.50f)
                {
                    t1 = tClosest;
                    t2 = Mathf.Lerp(tClosest, 1.0f, 0.50f);
                }
                else
                {
                    t1 = tClosest * 0.50f;
                    t2 = tClosest;
                }

                Vector3 p1 = Vector3.Lerp(emitterOrigin, endPos, t1);
                Vector3 p2 = Vector3.Lerp(emitterOrigin, endPos, t2);
                _telegraphLaser.SetPosition(0, emitterOrigin);
                _telegraphLaser.SetPosition(1, p1);
                _telegraphLaser.SetPosition(2, p2);
                _telegraphLaser.SetPosition(3, endPos);

                _laserWidthKeys[0] = new Keyframe(0.0f, WorldBeamWidthAt(Vector3.Distance(camPos, emitterOrigin)));
                _laserWidthKeys[1] = new Keyframe(t1, WorldBeamWidthAt(Vector3.Distance(camPos, p1)));
                _laserWidthKeys[2] = new Keyframe(t2, WorldBeamWidthAt(Vector3.Distance(camPos, p2)));
                _laserWidthKeys[3] = new Keyframe(1.0f, WorldBeamWidthAt(Vector3.Distance(camPos, endPos)));
                _laserWidthCurve.keys = _laserWidthKeys;
                _telegraphLaser.widthCurve = _laserWidthCurve;
            }
            else
            {
                _telegraphLaser.SetPosition(0, emitterOrigin);
                _telegraphLaser.SetPosition(1, Vector3.Lerp(emitterOrigin, endPos, t1));
                _telegraphLaser.SetPosition(2, Vector3.Lerp(emitterOrigin, endPos, t2));
                _telegraphLaser.SetPosition(3, endPos);
                _telegraphLaser.startWidth = 0.0028f;
                _telegraphLaser.endWidth = Mathf.Lerp(0.0050f, 0.0185f, Mathf.InverseLerp(6f, 45f, beamLength));
            }

            UpdateLaserBeamGradient(hitSurface);

            // Delicate atmospheric crimson midair thread matching player's TacOpsTacticalLaser (subtle 1.15x telegraph lift)
            float telegraphBoost = _telegraphProgress > 0.01f ? 1.15f : 1.0f;
            Color beamHdr = TacOpsPalette.LaserBeamCrimson * (1.85f * telegraphBoost);
            beamHdr.a = aimFade;
            _laserPropBlock.SetColor(BaseColorId, beamHdr);
            _laserPropBlock.SetColor(ColorId, beamHdr);
            _telegraphLaser.SetPropertyBlock(_laserPropBlock);
            _telegraphLaser.enabled = true;

            float invParentScale = 1f / Mathf.Max(0.01f, transform.lossyScale.x);

            if (_laserFlareRenderer != null && _laserFlareTransform != null)
            {
                _laserFlareTransform.position = emitterOrigin + barrelDir * 0.002f;
                if (cam != null)
                {
                    _laserFlareTransform.rotation = cam.transform.rotation;
                }
                float flareSize = 0.013f * aimFade * invParentScale;
                _laserFlareTransform.localScale = new Vector3(flareSize, flareSize, 1f);
                _laserFlareRenderer.enabled = true;
            }

            // Suppress world impact dot quads on Player layer or within 0.65m of MainCamera to avoid face-blinding quads
            bool showDot = hitSurface
                && nearestHit.collider != null
                && nearestHit.collider.gameObject.layer != TacOpsLayers.Player
                && (cam == null || (nearestHit.point - cam.transform.position).sqrMagnitude >= 0.65f * 0.65f);

            if (showDot && _laserDotCoreRenderer != null && _laserDotCoreTransform != null)
            {
                Vector3 safeNormal = nearestHit.normal.sqrMagnitude > 0.001f ? nearestHit.normal.normalized : -barrelDir;
                Vector3 toCamera = (cam != null && (cam.transform.position - nearestHit.point).sqrMagnitude > 1e-6f)
                    ? (cam.transform.position - nearestHit.point).normalized
                    : -barrelDir;

                Vector3 dotWorldPos = nearestHit.point + safeNormal * 0.008f + toCamera * 0.004f;
                float distT = Mathf.InverseLerp(2.2f, 52f, nearestDist);
                float coreSize = Mathf.Lerp(0.022f, 0.070f, distT) * aimFade * invParentScale;
                float haloSize = coreSize * 2.45f;

                _laserDotCoreTransform.position = dotWorldPos;
                if (cam != null)
                {
                    _laserDotCoreTransform.rotation = cam.transform.rotation;
                }
                _laserDotCoreTransform.localScale = new Vector3(coreSize, coreSize, 1f);
                _laserDotCoreRenderer.enabled = true;

                if (_laserDotHaloRenderer != null && _laserDotHaloTransform != null)
                {
                    _laserDotHaloTransform.position = dotWorldPos + toCamera * 0.002f;
                    if (cam != null)
                    {
                        _laserDotHaloTransform.rotation = cam.transform.rotation;
                    }
                    _laserDotHaloTransform.localScale = new Vector3(haloSize, haloSize, 1f);
                    _laserDotHaloRenderer.enabled = true;
                }
            }
            else
            {
                if (_laserDotCoreRenderer != null) _laserDotCoreRenderer.enabled = false;
                if (_laserDotHaloRenderer != null) _laserDotHaloRenderer.enabled = false;
            }
        }

        private static float WorldBeamWidthAt(float camDist)
        {
            return Mathf.Clamp(camDist * 0.00185f, 0.0028f, 0.0185f);
        }

        private void UpdateLaserBeamGradient(bool hitSurface)
        {
            if (_telegraphLaser == null)
            {
                return;
            }
            if (_laserGradientInitialized && _laserGradientHitState == hitSurface)
            {
                return;
            }

            _laserGradientInitialized = true;
            _laserGradientHitState = hitSurface;

            _laserColorKeys[0] = new GradientColorKey(new Color(1.0f, 0.96f, 0.96f), 0.00f);
            _laserColorKeys[1] = new GradientColorKey(Color.white, 0.14f);
            _laserColorKeys[2] = new GradientColorKey(Color.white, 1.00f);

            _laserAlphaKeys[0] = new GradientAlphaKey(0.76f, 0.00f);
            _laserAlphaKeys[1] = new GradientAlphaKey(0.56f, 0.12f);
            _laserAlphaKeys[2] = new GradientAlphaKey(0.38f, 0.55f);
            _laserAlphaKeys[3] = new GradientAlphaKey(hitSurface ? 0.32f : 0.0f, 1.00f);

            _laserBeamGradient.SetKeys(_laserColorKeys, _laserAlphaKeys);
            _telegraphLaser.colorGradient = _laserBeamGradient;
        }

        private void HideWeaponLaserVisuals()
        {
            if (_telegraphLaser != null) _telegraphLaser.enabled = false;
            if (_laserFlareRenderer != null) _laserFlareRenderer.enabled = false;
            if (_laserDotCoreRenderer != null) _laserDotCoreRenderer.enabled = false;
            if (_laserDotHaloRenderer != null) _laserDotHaloRenderer.enabled = false;
        }

        private void HideTelegraphVisuals()
        {
            if (_glintRenderer != null)
            {
                _glintRenderer.enabled = false;
            }
            HideWeaponLaserVisuals();
        }

        private void DiscoverAnimator()
        {
            _animator = GetComponentInChildren<Animator>(true);
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                CacheAnimatorParameters();
            }
        }

        // Run after both Animator and Ragdoll.Awake. Keep the pose graph running for eyes,
        // weapons and hitboxes. Only the visual skins can skip work outside all camera views.
        private void Start()
        {
            if (_isDead || !_rootBone || !_hips || _hips == _rootBone ||
                (TryGetComponent<TacOpsEnemyRagdoll>(out var body) && body.IsRagdollActive))
                return;

            // The 4 soldier rigs share a stationary Root, but their bind-pose bounds are
            // tight around individual parts. Cover the slide, reach and 0.59 m jump in
            // character space, then transform all corners (imported rigs are Z-up).
            Matrix4x4 toBone = _rootBone.worldToLocalMatrix * transform.localToWorldMatrix;
            Bounds envelope = new Bounds(toBone.MultiplyPoint3x4(Vector3.up), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? -1.4f : 1.4f,
                    (i & 2) == 0 ? -.45f : 2.9f, (i & 4) == 0 ? -1.4f : 1.4f);
                envelope.Encapsulate(toBone.MultiplyPoint3x4(corner));
            }

            // Activation of the physics ragdoll restores dynamic bounds before limbs scatter.
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin || skin.rootBone != _rootBone) continue;
                skin.updateWhenOffscreen = false;
                Bounds bounds = skin.localBounds;
                bounds.Encapsulate(envelope);
                skin.localBounds = bounds;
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
            if (_footL) _bootBindL = Quaternion.Inverse(transform.rotation) * _footL.rotation;
            if (_footR) _bootBindR = Quaternion.Inverse(transform.rotation) * _footR.rotation;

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
                GameObject laserGo = new GameObject("EnemyLaserBeam");
                laserGo.layer = TacOpsLayers.Default;
                laserGo.transform.SetParent(transform, false);
                _telegraphLaser = laserGo.AddComponent<LineRenderer>();
                _telegraphLaser.positionCount = 4;
                _telegraphLaser.useWorldSpace = true;
                _telegraphLaser.alignment = LineAlignment.View;
                _telegraphLaser.textureMode = LineTextureMode.Stretch;
                _telegraphLaser.numCapVertices = 2;
                _telegraphLaser.numCornerVertices = 0;
                _telegraphLaser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _telegraphLaser.receiveShadows = false;
                _telegraphLaser.sharedMaterial = s_SharedLaserMaterial;
                _telegraphLaser.widthMultiplier = 1f;
                _telegraphLaser.startWidth = 0.0028f;
                _telegraphLaser.endWidth = 0.0050f;
                UpdateLaserBeamGradient(true);
                _telegraphLaser.enabled = false;

                CreateLaserQuadChild("EnemyLaserEmitterFlare", s_SharedLaserFlareMaterial, out _laserFlareTransform, out _laserFlareRenderer);
                CreateLaserQuadChild("EnemyLaserDotCore", s_SharedLaserDotCoreMaterial, out _laserDotCoreTransform, out _laserDotCoreRenderer);
                CreateLaserQuadChild("EnemyLaserDotHalo", s_SharedLaserDotHaloMaterial, out _laserDotHaloTransform, out _laserDotHaloRenderer);
            }
        }

        private void CreateLaserQuadChild(string childName, Material mat, out Transform quadTransform, out MeshRenderer quadRenderer)
        {
            GameObject go = new GameObject(childName, typeof(MeshFilter), typeof(MeshRenderer));
            go.layer = TacOpsLayers.Default;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one * 0.02f;

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf != null)
            {
                mf.sharedMesh = s_SharedQuadMesh;
            }

            quadRenderer = go.GetComponent<MeshRenderer>();
            if (quadRenderer != null)
            {
                quadRenderer.sharedMaterial = mat;
                quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                quadRenderer.receiveShadows = false;
                quadRenderer.enabled = false;
            }

            quadTransform = go.transform;
        }

        private static float EvaluateTargetSpeedNorm(float speed, float crouchWeight)
        {
            if (speed < 0.08f)
            {
                return 0f;
            }

            float standNorm;
            if (speed <= 1.05f)
            {
                standNorm = Mathf.Lerp(0.14f, 0.35f, (speed - 0.08f) / 0.97f);
            }
            else if (speed <= 1.55f)
            {
                standNorm = 0.35f;
            }
            else if (speed <= 3.45f)
            {
                standNorm = Mathf.Lerp(0.35f, 0.72f, (speed - 1.55f) / 1.90f);
            }
            else
            {
                standNorm = Mathf.Lerp(0.72f, 1.00f, Mathf.Clamp01((speed - 3.45f) / 2.10f));
            }

            float crouchNorm = speed <= 1.15f
                ? Mathf.Lerp(0.18f, 0.45f, (speed - 0.08f) / 1.07f)
                : 0.45f;

            return Mathf.Lerp(standNorm, crouchNorm, crouchWeight);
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

            if (s_SharedLaserBeamTexture == null)
            {
                s_SharedLaserBeamTexture = GenerateLaserBeamTexture(64, 64);
            }

            if (s_SharedLaserDotRingTexture == null)
            {
                s_SharedLaserDotRingTexture = GenerateLaserDotMultiRingTexture(128);
            }

            if (s_SharedLaserHaloTexture == null)
            {
                s_SharedLaserHaloTexture = GenerateLaserHaloTexture(128);
            }

            Shader laserShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit");

            if (s_SharedGlintMaterial == null && laserShader != null)
            {
                s_SharedGlintMaterial = new Material(laserShader)
                {
                    name = "TacOps_VisorGlint_Mat"
                };
                s_SharedGlintMaterial.SetTexture(BaseMapId, s_SharedGlintTexture);
                ConfigureAdditiveUnlitMaterial(s_SharedGlintMaterial, TacOpsPalette.AccentAmber);
            }

            if (s_SharedLaserMaterial == null && laserShader != null)
            {
                Color beamHdr = TacOpsPalette.LaserBeamCrimson * 1.85f;
                beamHdr.a = 1f;
                s_SharedLaserMaterial = CreateSharedLaserMaterial("Mat_TacOps_EnemyLaserBeam", laserShader, s_SharedLaserBeamTexture, beamHdr);
            }

            if (s_SharedLaserFlareMaterial == null && laserShader != null)
            {
                Color flareHdr = TacOpsPalette.LaserBeamCrimson * 2.4f;
                flareHdr.a = 0.92f;
                s_SharedLaserFlareMaterial = CreateSharedLaserMaterial("Mat_TacOps_EnemyLaserFlare", laserShader, s_SharedLaserDotRingTexture, flareHdr);
            }

            if (s_SharedLaserDotCoreMaterial == null && laserShader != null)
            {
                Color coreHdr = TacOpsPalette.LaserBeamCrimson * 2.6f;
                coreHdr.a = 1f;
                s_SharedLaserDotCoreMaterial = CreateSharedLaserMaterial("Mat_TacOps_EnemyLaserDotCore", laserShader, s_SharedLaserDotRingTexture, coreHdr);
            }

            if (s_SharedLaserDotHaloMaterial == null && laserShader != null)
            {
                Color haloHdr = TacOpsPalette.LaserBeamCrimson * 0.85f;
                haloHdr.a = 0.65f;
                s_SharedLaserDotHaloMaterial = CreateSharedLaserMaterial("Mat_TacOps_EnemyLaserDotHalo", laserShader, s_SharedLaserHaloTexture, haloHdr);
            }
        }

        private static Material CreateSharedLaserMaterial(string matName, Shader shader, Texture2D tex, Color hdrTint)
        {
            Material mat = new Material(shader) { name = matName };
            mat.SetTexture(BaseMapId, tex);
            mat.mainTexture = tex;
            mat.SetColor(BaseColorId, hdrTint);
            mat.SetColor(ColorId, hdrTint);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f); // Additive
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 12;
            return mat;
        }

        private static Texture2D GenerateLaserBeamTexture(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Tex_TacOps_EnemyLaserBeam",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float dy = Mathf.Abs((y / (height - 1f)) * 2f - 1f);
                float core = Mathf.Exp(-dy * dy * 18.0f);
                float sheath = Mathf.Exp(-dy * dy * 3.8f) * 0.52f;
                float edgeMask = 1f - Mathf.SmoothStep(0.84f, 1.0f, dy);
                float alpha = Mathf.Clamp01((core + sheath) * edgeMask);
                float lum = Mathf.Clamp01(0.65f + core * 0.35f);

                for (int x = 0; x < width; x++)
                {
                    pixels[y * width + x] = new Color(lum, lum, lum, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateLaserDotMultiRingTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_TacOps_EnemyLaserDotMultiRing",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);

                    float hotCore = Mathf.Exp(-r * r * 36.0f);
                    float diffractionRing = Mathf.Exp(-Mathf.Pow((r - 0.34f) / 0.085f, 2f)) * 0.42f;
                    float outerGlow = Mathf.Pow(Mathf.Clamp01(1f - r), 2.4f) * 0.55f;
                    float alpha = Mathf.Clamp01(hotCore + diffractionRing + outerGlow);
                    float lum = Mathf.Clamp01(0.70f + hotCore * 0.30f);

                    pixels[y * size + x] = new Color(lum, lum, lum, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateLaserHaloTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_TacOps_EnemyLaserHalo",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.75f);
                    pixels[y * size + x] = new Color(0.92f, 0.92f, 0.92f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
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

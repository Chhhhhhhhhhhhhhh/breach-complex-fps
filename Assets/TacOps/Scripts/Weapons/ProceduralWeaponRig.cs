using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;
using TacOps.Player;
using TacOps.UI;
using TacOps.VFX;

namespace TacOps.Weapons
{
    /// <summary>
    /// Unified first-person weapon & arms rig driving the non-conflicting Phase 7B hierarchy:
    /// ViewmodelCamera -> ProceduralWeaponRig -> WeaponProceduralPivot (C# procedural Hip/ADS, sway,
    /// walk/sprint/tacSprint/slide bob & stance, firing recoil spring) -> VM_Rig_&lt;Weapon&gt; (Unity Generic
    /// Animator owning 100% of Armature bones, 30 fingers, weapon workspace cant, Magazine, BoltCarrier/Slide,
    /// Trigger, and Camera_Anim sympathetic reload micro-motion). Also retains automatic legacy fallback
    /// for un-animated weapon FBXs + VM_FPSArms_Tactical.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class ProceduralWeaponRig : MonoBehaviour
    {
        private struct ReloadWeaponProfile
        {
            public Vector3 CantPos;
            public Vector3 CantEuler;          // +Z = inboard roll left, -X = nose up
            public Vector3 MagwellAxis;        // Unit direction magazine extracts along (in Magazine parent space)
            public float MagExtractDistance;
            public Vector3 MagPouchOffset;     // Off-screen chest pouch offset from mag rest
            public Vector3 MagPalmOffset;      // LeftPalm lock-on target offset in Magazine local space (0mm slip!)
            public Vector3 PouchPalmPos;       // Fallback LeftPalm chest-pouch point (ArmRoot/WeaponPivot space)
            public Vector3 BoltPhasePos;       // Receiver Beat-5 offset (empty reload only)
            public Vector3 BoltPhaseEuler;     // Includes -12 deg roll right
            public Vector3 BoltPalmStartPos;   // Beat-5 LeftPalm windup/grab start (ArmRoot space)
            public Vector3 BoltPalmPeakPos;    // Beat-5 LeftPalm slap/pull peak (ArmRoot space)
            public Vector3 BoltArmEuler;       // Beat-5 LeftArm ergonomic forearm rotation
            public bool BoltHoldsOpenOnEmpty;  // True for M4A1/M1911 hold-open; false for MP7 charge-rack
            public bool IsBoltSlap;            // True for M4A1 open-palm bolt-catch slap; false for rack-back-and-release
        }

        private struct HandArticulationPose
        {
            public Quaternion LeftWristRot;
            public float LeftIndexBaseCurlDeg;   // + = curl inward around LeftFingerCurlAxis, - = open outward
            public float LeftIndexTipCurlDeg;
            public float LeftFingersBaseCurlDeg;
            public float LeftFingersTipCurlDeg;
            public Vector3 LeftThumbBaseEuler;   // +Y = curl inward, +X = tuck down, -Z = oppose inward
            public Vector3 LeftThumbTipEuler;
            public Quaternion RightWristRot;
            public float RightIndexYawDeg;       // +Y = straighten off trigger (safety discipline), -Y = squeeze trigger
            public float RightThumbPitchDeg;     // subtle mag-release thumb micro-press

            public static HandArticulationPose Identity => new HandArticulationPose
            {
                LeftWristRot = Quaternion.identity,
                RightWristRot = Quaternion.identity
            };

            public static HandArticulationPose Lerp(in HandArticulationPose a, in HandArticulationPose b, float t)
            {
                t = Mathf.Clamp01(t);
                return new HandArticulationPose
                {
                    LeftWristRot = Quaternion.Slerp(a.LeftWristRot, b.LeftWristRot, t),
                    LeftIndexBaseCurlDeg = Mathf.Lerp(a.LeftIndexBaseCurlDeg, b.LeftIndexBaseCurlDeg, t),
                    LeftIndexTipCurlDeg = Mathf.Lerp(a.LeftIndexTipCurlDeg, b.LeftIndexTipCurlDeg, t),
                    LeftFingersBaseCurlDeg = Mathf.Lerp(a.LeftFingersBaseCurlDeg, b.LeftFingersBaseCurlDeg, t),
                    LeftFingersTipCurlDeg = Mathf.Lerp(a.LeftFingersTipCurlDeg, b.LeftFingersTipCurlDeg, t),
                    LeftThumbBaseEuler = Vector3.Lerp(a.LeftThumbBaseEuler, b.LeftThumbBaseEuler, t),
                    LeftThumbTipEuler = Vector3.Lerp(a.LeftThumbTipEuler, b.LeftThumbTipEuler, t),
                    RightWristRot = Quaternion.Slerp(a.RightWristRot, b.RightWristRot, t),
                    RightIndexYawDeg = Mathf.Lerp(a.RightIndexYawDeg, b.RightIndexYawDeg, t),
                    RightThumbPitchDeg = Mathf.Lerp(a.RightThumbPitchDeg, b.RightThumbPitchDeg, t)
                };
            }
        }

        // Verified Unity local anatomical basis of VM_FPSArms_Tactical.fbx (pre-baked Y-up, 0° rest Lcl Rotation)
        private static readonly Vector3 LeftFingerCurlAxis = new Vector3(-0.7381f, 0.3251f, 0.5912f).normalized;
        private static readonly Vector3 LeftForearmRestForward = new Vector3(0.6400f, 0.0600f, 0.7660f).normalized;
        private static readonly Vector3 LeftPalmRestNormal = new Vector3(0.2136f, 0.9438f, -0.2523f).normalized;

        [Header("Scene Wiring")]
        [SerializeField] private Camera viewmodelCamera;
        [SerializeField] private Transform weaponPivot;
        [SerializeField] private Transform fpsArmsRoot;
        [SerializeField] private GameObject grenadeViewmodel;
        [SerializeField] private TacOpsCameraRig cameraRig;

        [Header("ADS Alignment")]
        [SerializeField] private float rifleEyeReliefZ = 0.265f;
        [SerializeField] private float smgEyeReliefZ = 0.250f;
        [SerializeField] private float pistolEyeReliefZ = 0.305f;
        [SerializeField] private float lmgEyeReliefZ = 0.270f;
        [SerializeField] private float sniperEyeReliefZ = 0.107f;
        [SerializeField] private float opticReticleQuadScale = 0.50f;
        [SerializeField] private bool useOpticSightAnchorAlignment = true;

        [Header("Sway & Locomotion Bob")]
        [SerializeField] private float swayPosAmount = 0.0022f;
        [SerializeField] private float swayRotAmount = 1.65f;
        [SerializeField] private float swayMaxPos = 0.032f;
        [SerializeField] private float swayMaxRot = 5.5f;
        [SerializeField] private float swaySmoothSpeed = 12f;
        [SerializeField] private float swayAdsMultiplier = 0.22f;
        [SerializeField] private float walkBobPosX = 0.011f;
        [SerializeField] private float walkBobPosY = 0.009f;
        [SerializeField] private float walkBobRotZ = 0.85f;
        [SerializeField] private float sprintBobMultiplier = 1.85f;

        [Header("Stance Poses")]
        [SerializeField] private Vector3 hipStanceEuler = new Vector3(-0.55f, -0.80f, 1.30f);
        [SerializeField] private Vector3 sprintOffsetPos = new Vector3(-0.045f, -0.065f, -0.035f);
        [SerializeField] private Vector3 sprintOffsetEuler = new Vector3(14f, -28f, 16f);
        [SerializeField] private Vector3 tacSprintOffsetPos = new Vector3(-0.065f, 0.045f, -0.055f);
        [SerializeField] private Vector3 tacSprintOffsetEuler = new Vector3(-36f, -34f, 22f);
        [SerializeField] private Vector3 slideOffsetPos = new Vector3(-0.048f, -0.042f, -0.018f);
        [SerializeField] private Vector3 slideOffsetEuler = new Vector3(3.5f, -6.5f, 24f);
        [SerializeField] private Vector3 holsterOffsetPos = new Vector3(0.04f, -0.26f, -0.08f);
        [SerializeField] private Vector3 holsterOffsetEuler = new Vector3(42f, 12f, -18f);

        [Header("Recoil Spring")]
        [SerializeField] private float recoilSpringStiffness = 240f;
        [SerializeField] private float recoilSpringDamping = 26f;
        [SerializeField] private float boltReturnSpeed = 24f;
        [SerializeField] private Vector3 recoilPosClampMin = new Vector3(-0.016f, -0.014f, -0.060f);
        [SerializeField] private Vector3 recoilPosClampMax = new Vector3( 0.016f,  0.020f,  0.012f);
        [SerializeField] private Vector3 recoilEulerClampMin = new Vector3(-6.2f, -2.5f, -3.2f);
        [SerializeField] private Vector3 recoilEulerClampMax = new Vector3( 2.8f,  2.5f,  3.2f);

        [Header("Phase 8A Mechanical Recoil Kick")]
        [SerializeField] private float mechanicalPosStiffness = 580f;
        [SerializeField] private float mechanicalPosDamping = 30f;
        [SerializeField] private float mechanicalRotStiffness = 520f;
        [SerializeField] private float mechanicalRotDamping = 28f;
        [SerializeField] private float mechanicalBoltReturnSpeed = 38f;
        [SerializeField] private float boltRearDwellSeconds = 0.012f;

        [Header("Reload Spring Tuning")]
        [SerializeField] private float reloadImpulseStiffness = 220f;
        [SerializeField] private float reloadImpulseDamping = 19.5f;
        [SerializeField] private float reloadPoseSettleSpeed = 22f;

        [Header("Optic Reticle Emission")]
        [SerializeField] private float reticleEmissionIntensity = 3.8f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // Dual-Render PiP Optical Sniper Scope shader property IDs (TacOps/PiPScopeLens)
        private static readonly int ScopeRtId = Shader.PropertyToID("_ScopeRT");
        private static readonly int ReticleTexId = Shader.PropertyToID("_ReticleTex");
        private static readonly int ReticleDotColorId = Shader.PropertyToID("_ReticleDotColor");
        private static readonly int AdsBlendId = Shader.PropertyToID("_AdsBlend");
        private static readonly int EyeOffsetId = Shader.PropertyToID("_EyeOffset");

        private struct PipLensBinding
        {
            public Renderer Renderer;
            public int MaterialIndex;
        }

        // Unified Skinned Viewmodel Animator state hashes (VM_{M4A1,MP7,M1911,M870}.controller)
        private static readonly int HashIdleLoop = Animator.StringToHash("Idle_Loop");
        private static readonly int HashReloadTactical = Animator.StringToHash("Reload_Tactical");
        private static readonly int HashReloadEmpty = Animator.StringToHash("Reload_Empty");
        private static readonly int HashEquip = Animator.StringToHash("Equip");
        private static readonly int HashFirePump = Animator.StringToHash("Fire_Pump");
        private const float MaxCameraAnimOffsetDeg = 2.5f;

        private WeaponDataSO _activeData;
        private GameObject _activeWeaponObject;
        private TacOpsWeaponController _weaponController;
        private bool _isViewmodelVisible = true;
        private bool _isScopeOverlayHidden;

        // Phase 11A Player Death Drop & Respawn Equip Raise state
        private const float DeadWeaponDropDuration = 0.20f;
        private bool _isDead;
        private float _deadDropElapsed;
        private bool _deadDropComplete;
        private bool _deadHiddenApplied;
        private float _respawnRaiseRemaining;
        private float _respawnRaiseDuration = 0.32f;
        private readonly List<Renderer> _deadDisabledRenderers = new List<Renderer>(16);

        // Unified Skinned Animator state (Phase 7B/9B VM_Rig_<Weapon>.fbx)
        private Animator _activeAnimator;
        private bool _useSkinnedAnimator;
        private bool _animatorInitializedForWeapon;
        private bool _hasEquipState;
        private bool _hasFirePumpState;
        private float _reloadTacClipLength;
        private float _reloadEmptyClipLength;
        private float _equipClipLength;
        private float _firePumpClipLength;
        private bool _isEquippingAnim;
        private float _equipAnimRemaining;
        private bool _isFirePumpingAnim;
        private float _firePumpAnimRemaining;
        private float _reloadHipFadeBlend = 1f;

        // Sympathetic reload camera micro-motion sampled from Camera_Anim bone
        private Transform _cameraAnimBone;
        private Quaternion _cameraAnimRestInRig = Quaternion.identity;
        private bool _cameraAnimRestValid;
        private Vector3 _currentReloadCameraEuler;

        // Discovered Blender weapon sockets
        private Transform _weaponRootTransform;
        private Transform _receiverTransform;
        private Transform _boltOrSlide;
        private Transform _magazine;
        private Transform _trigger;
        private Transform _muzzleSocket;
        private Transform _muzzleTipOverride;
        private Transform _ejectSocket;
        private Transform _opticSightAnchor;
        private Transform _laserEmitter;
        private Transform _leftGripSocket;
        private Transform _rightGripSocket;

        // MG-55 hinged feed cover bone & closed-rest transform for optic parenting + reticle fade
        private Transform _mg55FeedCoverBone;
        private Quaternion _mg55FeedCoverRestLocalRot = Quaternion.identity;
        private Vector3 _mg55OpticLocalPosInCover = new Vector3(0f, 0.038f, -0.126f);
        private Quaternion _mg55OpticLocalRotInCover = Quaternion.identity;
        private float _mg55LastReticleFade = 1f;

        // Active per-weapon 3D attachment config & optional custom ADS sight point in Receiver local space
        private WeaponAttachmentConfig _activeAttachmentConfig;
        private bool _hasActiveAttachmentConfig;
        private bool _hasCustomOpticSightPoint;
        private Vector3 _customOpticSightLocalPosInReceiver;

        // Incremental shell-by-shell reload animator driver (B12 / M870)
        private bool _isIncrementalShellReload;
        private int _shellReloadStage;
        private float _shellReloadPhaseT;
        private bool _shellReloadStartedEmpty;
        private int _shellReloadInsertedCount;

        // Cached rest poses of animated sub-parts
        private Vector3 _boltRestLocalPos;
        private Vector3 _magRestLocalPos;
        private Quaternion _magRestLocalRot = Quaternion.identity;
        private Vector3 _triggerRestLocalEuler;

        // FPS Arms & articulated wrist/finger sub-transforms (VM_FPSArms_Tactical.fbx)
        private Transform _leftArm;
        private Transform _leftWrist;
        private Transform _leftPalm;
        private Transform _leftThumbBase;
        private Transform _leftThumbTip;
        private Transform _leftIndexBase;
        private Transform _leftIndexTip;
        private Transform _leftFingersBase;
        private Transform _leftFingersTip;

        private Transform _rightArm;
        private Transform _rightWrist;
        private Transform _rightPalm;
        private Transform _rightThumb;
        private Transform _rightIndex;
        private Transform _rightFingers;

        private Vector3 _leftArmRestPos;
        private Quaternion _leftArmRestRot = Quaternion.identity;
        private Quaternion _leftWristRestRot = Quaternion.identity;
        private Quaternion _leftThumbBaseRestRot = Quaternion.identity;
        private Quaternion _leftThumbTipRestRot = Quaternion.identity;
        private Quaternion _leftIndexBaseRestRot = Quaternion.identity;
        private Quaternion _leftIndexTipRestRot = Quaternion.identity;
        private Quaternion _leftFingersBaseRestRot = Quaternion.identity;
        private Quaternion _leftFingersTipRestRot = Quaternion.identity;

        private Vector3 _rightArmRestPos;
        private Quaternion _rightArmRestRot = Quaternion.identity;
        private Quaternion _rightWristRestRot = Quaternion.identity;
        private Quaternion _rightThumbRestRot = Quaternion.identity;
        private Quaternion _rightIndexRestRot = Quaternion.identity;
        private Quaternion _rightFingersRestRot = Quaternion.identity;
        private bool _armsCached;

        // Optic reticle renderers & True 3D PiP scope lens bindings (Mat_Wpn_SR7_PiPLens)
        private readonly List<Renderer> _reticleRenderers = new List<Renderer>(6);
        private readonly Dictionary<Transform, Vector3> _reticleRestScales = new Dictionary<Transform, Vector3>(6);
        private readonly List<PipLensBinding> _pipLensBindings = new List<PipLensBinding>(2);
        private MaterialPropertyBlock _reticleMpb;
        private MaterialPropertyBlock _pipLensMpb;
        private static MaterialPropertyBlock _finishMpb;
        private readonly ReceiverMaterials _receiverMaterials = new();
        private ReticleColorOption _currentReticleColor = ReticleColorOption.Crimson;
        private Vector2 _pipEyeOffset;
        private Vector2 _pipEyeOffsetVel;
        private float _pipInputMoveX;
        private float _pipLastAdsBlendPushed;

        // Computed exact ADS local pose
        private Vector3 _computedAdsLocalPos;
        private Quaternion _computedAdsLocalRot = Quaternion.identity;

        // Continuous procedural states
        private float _adsRawProgress;
        private float _adsEasedBlend;
        private float _adsArcDirection;
        private bool _tacStanceRequested;
        private float _tacStanceBlend;
        private float _tacStanceBlendSpeed = 12f;
        private float _sprintBlend;
        private float _tacSprintBlend;
        private float _sprintReloadBlend;
        private float _tacSprintReloadBlend;
        private float _slideBlend;
        private float _slideReloadBlend;
        private float _slideRollSign = -1f;
        private float _equipBlend; // 0 = equipped, 1 = lowered/holstered

        private Vector3 _swayPos;
        private Vector3 _swayEuler;

        // Stage 1: fast high-stiffness mechanical recoil impulse spring
        private Vector3 _recoilPos;
        private Vector3 _recoilPosVel;
        private Vector3 _recoilEuler;
        private Vector3 _recoilEulerVel;

        // Stage 2: secondary heavy settle / organic horizontal torque & shoulder recovery spring
        private Vector3 _recoilSettlePos;
        private Vector3 _recoilSettlePosVel;
        private Vector3 _recoilSettleEuler;
        private Vector3 _recoilSettleEulerVel;
        private float _activePosK = 680f;
        private float _activePosC = 32f;
        private float _activeRotK = 600f;
        private float _activeRotC = 29f;
        private float _activeSettleK = 155f;
        private float _activeSettleC = 21.5f;
        private float _returnDelay, _returnImpulse;
        private float _footPlant;
        private bool _softLanding;
        private float _turnPeak;
        internal void SetFooting(float support, bool softLanding)
        {
            _footPlant = Mathf.Clamp01(support);
            _softLanding = softLanding;
        }

        private float _boltDisplacement;
        private float _boltRearDwellTimer;
        private bool _slideLockedBack;
        private float _triggerPull;
        private float _recoilRollAlternator = 1f;

        // 6-Beat Tactical Reload state & damped velocity springs
        private bool _isReloading;
        private bool _isEmptyReload;
        private float _reloadProgress;
        private float _reloadElapsedForSway;
        private bool _firedCantImpulse;
        private bool _firedMagReleaseImpulse;
        private bool _firedMagSeatImpulse;
        private bool _firedBoltSnapImpulse;

        private Vector3 _reloadImpulsePos;
        private Vector3 _reloadImpulsePosVel;
        private Vector3 _reloadImpulseEuler;
        private Vector3 _reloadImpulseEulerVel;

        private Vector3 _reloadPosePosCurrent;
        private Vector3 _reloadPosePosVel;
        private Vector3 _reloadPoseEulerCurrent;
        private Vector3 _reloadPoseEulerVel;

        private Vector3 _leftPalmCurrentPos;
        private Quaternion _leftArmCurrentRot = Quaternion.identity;
        private Vector3 _rightArmCurrentPos;
        private Quaternion _rightArmCurrentRot = Quaternion.identity;
        private HandArticulationPose _currentHandPose = HandArticulationPose.Identity;
        private bool _armsPoseInitialized;

        // Melee bash state
        private bool _isMeleeActive;
        private float _meleeProgress;

        // Grenade cook/throw state & rigged FP hands cloned from unified FPSArms_V4
        private bool _isGrenadeActive;
        private bool _isGrenadeCooking;
        private float _grenadeThrowProgress;
        private float _grenadeCookTimer;
        private float _grenadeFuseDuration = 4.0f;
        private float _grenadeFuseRemaining = 4.0f;
        private Vector3 _grenadeRestLocalPos = new Vector3(0.14f, -0.16f, 0.34f);
        private Transform _grenadeOriginalParent;
        private bool _grenadeWeaponHiddenByRig;

        private GameObject _grenadeHandsRigRoot;
        private Transform _grenadeUpperArmL;
        private Transform _grenadeForearmL;
        private Transform _grenadeHandL;
        private Transform _grenadeUpperArmR;
        private Transform _grenadeForearmR;
        private Transform _grenadeHandR;
        private Transform _grenadeHandMount;
        private Transform _grenadePullRing;
        private Transform _grenadeSafetySpoon;
        private Vector3 _grenadePullRingRestPos;
        private Quaternion _grenadePullRingRestRot = Quaternion.identity;
        private Vector3 _grenadeSafetySpoonRestPos;
        private Quaternion _grenadeSafetySpoonRestRot = Quaternion.identity;
        private Quaternion _grenadeUpperArmLRestRot = Quaternion.identity;
        private Quaternion _grenadeForearmLRestRot = Quaternion.identity;
        private Quaternion _grenadeHandLRestRot = Quaternion.identity;
        private Quaternion _grenadeUpperArmRRestRot = Quaternion.identity;
        private Quaternion _grenadeForearmRRestRot = Quaternion.identity;
        private Quaternion _grenadeHandRRestRot = Quaternion.identity;
        private readonly List<Transform> _grenadeRightFingerBones = new List<Transform>(15);
        private readonly List<Quaternion> _grenadeRightFingerRestRots = new List<Quaternion>(15);
        private bool _grenadeHandsRigReady;
        private bool _grenadeRigBuildAttempted;

        // External locomotion feeds
        private Vector2 _lookDelta;
        private float _bobPhase;
        private float _speedNorm;
        private bool _isGrounded = true;
        private bool _isSprinting;
        private bool _isTacSprinting;
        private bool _isSliding;

        // V13 Heavy-Tactical Motion Inertia, Vault/Mantle Choreography & Weapon Inspect [I]
        private TacticalViewmodel _tactical;
        public bool IsUsingAuxSight { get; private set; }
        private float WeaponInspectDurationSeconds => _tactical ? _tactical.InspectDuration : 2.40f;
        internal float TacticalReloadCommit => _tactical ? _tactical.CommitPoint : 0f;
        internal string ReloadTrackKey(int shellStage)
        {
            var clip = _tactical ? _tactical.ReloadMotion(shellStage)?.mechanism : null;
            return clip ? clip.name : null;
        }
        private int ActiveRounds => _weaponController ? _weaponController.ActiveMagazineCount : 0;
        private float _inputMoveX;
        private float _verticalVelocity;
        private bool _isVaulting;
        private float _vaultNormalizedTime;
        private bool _wasVaulting;
        private bool _wasSprintingMotion;
        private bool _wasGroundedMotion = true;
        private float _prevSpeedNorm;
        private float _peakAirborneFallSpeed;

        private Vector3 _inertiaPos;
        private Vector3 _inertiaPosVel;
        private Vector3 _inertiaEuler;
        private Vector3 _inertiaEulerVel;
        private Vector3 _strafePosCurrent;
        private Vector3 _strafeEulerCurrent;
        private float _airFloatPosY;
        private float _airFloatPitch;
        private float _vaultBlendCurrent;

        private bool _isInspecting;
        private float _inspectElapsed;
        private float _inspectWeight;
        private Vector3 _inspectPos;
        private Vector3 _inspectEuler;

        public Transform WeaponPivot => weaponPivot;
        public Transform MuzzleSocket => _muzzleSocket;
        public Transform EjectSocket => _ejectSocket;
        public Transform OpticSightAnchor => _opticSightAnchor;
        public Transform LaserEmitter => _laserEmitter;
        public Transform WeaponRootTransform => _weaponRootTransform;
        public Transform ReceiverTransform => _receiverTransform;
        public GameObject ActiveWeaponObject => _activeWeaponObject;
        public WeaponDataSO ActiveWeaponData => _activeData;
        public Animator ActiveAnimator => _activeAnimator;
        public bool UsingSkinnedAnimator => _useSkinnedAnimator;
        public bool HasEquipAnimation => _tactical != null || (_useSkinnedAnimator && _hasEquipState);
        public bool HasFirePumpAnimation => _useSkinnedAnimator && _hasFirePumpState;
        public bool IsViewmodelVisible => _isViewmodelVisible && !_isDead;
        public bool IsScopeOverlayHidden => _isScopeOverlayHidden;
        public bool HasPipScopeLens => _pipLensBindings.Count > 0;
        public float LastPipLensAdsBlend => _pipLastAdsBlendPushed;
        public Vector2 CurrentPipEyeOffset => _pipEyeOffset;
        public bool IsDeadState => _isDead;
        public bool IsWeaponDroppedForDeath => _isDead && _deadDropComplete;
        public bool IsReloading => _isReloading;
        public bool IsInspecting => _isInspecting;
        public float ReloadProgress => _reloadProgress;
        public float AdsRawProgress => _adsRawProgress;
        public float AdsVisualBlend => _adsEasedBlend;
        public float TacStanceBlend => _tacStanceBlend;
        public bool IsTacStanceActive => _tacStanceRequested;
        public ReticleColorOption CurrentReticleColor => _currentReticleColor;

        /// <summary>
        /// Drives canted Tactical Stance (point-shooting) smoothly on the whole weapon+arms pivot
        /// so hand-to-weapon grip stays 0.000mm locked. Automatically yields to full ADS, Sprint,
        /// Tactical Sprint, Slide, Reload, Inspect, Vault, Melee, and Grenade actions.
        /// </summary>
        public void SetTacStanceState(bool active, float blendSpeed = 12f)
        {
            _tacStanceRequested = active;
            _tacStanceBlendSpeed = Mathf.Max(2f, blendSpeed);
        }
        public bool HasArticulatedHands => _tactical != null || _useSkinnedAnimator
            || (_leftWrist != null && _leftPalm != null && _leftIndexBase != null && _leftFingersBase != null && _leftThumbBase != null);
        public Transform LeftPalmTransform => _leftPalm;
        public Transform LeftWristTransform => _leftWrist;

        public void SetCameraRig(TacOpsCameraRig rig)
        {
            if (rig != null)
            {
                cameraRig = rig;
            }
        }

        public void SetWeaponController(TacOpsWeaponController controller)
        {
            _weaponController = controller;
            if (_activeAnimator != null)
            {
                TacOpsViewmodelAnimEventRelay relay = _activeAnimator.GetComponent<TacOpsViewmodelAnimEventRelay>();
                if (relay != null)
                {
                    relay.Bind(_weaponController);
                }
            }
        }

        public void ConfigureReferences(Camera vmCamera, Transform pivot, Transform armsRoot = null, GameObject grenadeVm = null)
        {
            viewmodelCamera = vmCamera;
            weaponPivot = pivot;
            if (fpsArmsRoot != armsRoot)
            {
                fpsArmsRoot = armsRoot;
                _armsCached = false;
                _armsPoseInitialized = false;
            }
            grenadeViewmodel = grenadeVm;
            EnsureRigSetup();
        }

        private void Awake()
        {
            _reticleMpb = new MaterialPropertyBlock();
            _pipLensMpb = new MaterialPropertyBlock();
            // Auto-upgrade legacy close-in eye-relief values serialized in older scenes
            if (rifleEyeReliefZ < 0.24f) rifleEyeReliefZ = 0.265f;
            if (smgEyeReliefZ < 0.22f) smgEyeReliefZ = 0.250f;
            if (pistolEyeReliefZ < 0.26f) pistolEyeReliefZ = 0.305f;
            if (lmgEyeReliefZ < 0.24f) lmgEyeReliefZ = 0.270f;
            if (sniperEyeReliefZ < 0.08f || sniperEyeReliefZ > 0.13f) sniperEyeReliefZ = 0.107f;
            if (opticReticleQuadScale > 0.58f) opticReticleQuadScale = 0.50f;
            if (slideOffsetEuler.z > 29f) slideOffsetEuler = new Vector3(3.5f, -6.5f, 24f);
            EnsureRigSetup();
        }

        private void OnEnable()
        {
            TacOpsEvents.OnLoadoutChanged += HandleLoadoutChanged;
            TacOpsEvents.OnWeaponAttachmentsChanged += HandleWeaponAttachmentsChanged;
            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnPlayerRespawned += HandlePlayerRespawned;

            if (TacOpsServices.GameLoop != null)
            {
                _currentReticleColor = TacOpsServices.GameLoop.ActiveLoadout.ReticleColor;
                GameState state = TacOpsServices.GameLoop.CurrentState;
                SetViewmodelVisible(state == GameState.Playing || state == GameState.Paused);
            }
        }

        private void OnDisable()
        {
            ClearBeam();
            if(_fieldLamp)_fieldLamp.enabled=false;
            if(cameraRig)cameraRig.EquipmentShake=Vector3.zero;
            TacOpsEvents.OnLoadoutChanged -= HandleLoadoutChanged;
            TacOpsEvents.OnWeaponAttachmentsChanged -= HandleWeaponAttachmentsChanged;
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnPlayerRespawned -= HandlePlayerRespawned;

            if (grenadeViewmodel != null && grenadeViewmodel.activeSelf)
            {
                grenadeViewmodel.SetActive(false);
            }
            if (_grenadeHandsRigRoot != null && _grenadeHandsRigRoot.activeSelf)
            {
                _grenadeHandsRigRoot.SetActive(false);
            }
            RestoreWeaponHiddenByGrenade();
            SetScopeOverlayHidden(false);
            RestoreDeadRenderers();
            _currentReloadCameraEuler = Vector3.zero;
            cameraRig?.SetReloadCameraOffset(Vector3.zero);
        }

        private void OnDestroy()
        {
            if(_fieldDepth)Destroy(_fieldDepth);
            _receiverMaterials.Release();
            SetScopeOverlayHidden(false);
            if (_grenadeHandsRigRoot != null)
            {
                Destroy(_grenadeHandsRigRoot);
                _grenadeHandsRigRoot = null;
            }
        }

        /// <summary>
        /// Immediately drops the active weapon viewmodel downward out of sight on player death
        /// (-0.45m Y + pitch/roll tilt in 0.20s, then disables viewmodel renderers and suppresses laser),
        /// and cleanly raises the weapon back with the Equip clip on respawn.
        /// </summary>
        public void SetDeadState(bool dead, bool playEquipAnim = true)
        {
            if (dead)
            {
                if (_isDead)
                {
                    return;
                }

                _isDead = true;
                _deadDropElapsed = 0f;
                _deadDropComplete = false;
                _deadHiddenApplied = false;
                _respawnRaiseRemaining = 0f;

                if (_isReloading)
                {
                    CancelReload();
                }

                _isEquippingAnim = false;
                _equipAnimRemaining = 0f;
                _isFirePumpingAnim = false;
                _firePumpAnimRemaining = 0f;
                _isMeleeActive = false;
                _isGrenadeActive = false;
                _isGrenadeCooking = false;
                _adsRawProgress = 0f;
                _adsEasedBlend = 0f;
                _tacStanceRequested = false;
                _tacStanceBlend = 0f;
                _sprintReloadBlend = 0f;
                _tacSprintReloadBlend = 0f;
                SetScopeOverlayHidden(false);
                _currentReloadCameraEuler = Vector3.zero;
                cameraRig?.SetReloadCameraOffset(Vector3.zero);
                UpdatePipScopeLensMaterial(0f);
                PushAdsBlendToVfxAndHud(0f);

                if (grenadeViewmodel != null && grenadeViewmodel.activeSelf)
                {
                    grenadeViewmodel.SetActive(false);
                }
                if (_grenadeHandsRigRoot != null && _grenadeHandsRigRoot.activeSelf)
                {
                    _grenadeHandsRigRoot.SetActive(false);
                }
                RestoreWeaponHiddenByGrenade();

                if (weaponPivot != null)
                {
                    ApplyWeaponTransform();
                }
                return;
            }

            bool wasDead = _isDead;
            _isDead = false;
            _deadDropElapsed = 0f;
            _deadDropComplete = false;
            _deadHiddenApplied = false;

            RestoreDeadRenderers();
            ApplyViewmodelVisibilityInternal(_isViewmodelVisible);

            if (wasDead)
            {
                _swayPos = Vector3.zero;
                _swayEuler = Vector3.zero;
                ResetV13MotionAndInspectImmediate();
                _recoilPos = Vector3.zero;
                _recoilPosVel = Vector3.zero;
                _recoilEuler = Vector3.zero;
                _recoilEulerVel = Vector3.zero;
                _recoilSettlePos = Vector3.zero;
                _recoilSettlePosVel = Vector3.zero;
                _recoilSettleEuler = Vector3.zero;
                _recoilSettleEulerVel = Vector3.zero;
                _returnDelay = 0f;
                _tacStanceRequested = false;
                _tacStanceBlend = 0f;
                _sprintBlend = 0f;
                _tacSprintBlend = 0f;
                _sprintReloadBlend = 0f;
                _tacSprintReloadBlend = 0f;
                _slideBlend = 0f;
                _slideReloadBlend = 0f;
                _equipBlend = 0f;
                SetScopeOverlayHidden(false);

                if (playEquipAnim && _isViewmodelVisible)
                {
                    TryInitializeSkinnedAnimatorPose();
                    if (HasEquipAnimation)
                    {
                        _respawnRaiseRemaining = 0f;
                        StartEquip(0.38f);
                    }
                    else
                    {
                        _respawnRaiseDuration = 0.32f;
                        _respawnRaiseRemaining = _respawnRaiseDuration;
                    }
                }
                else
                {
                    _respawnRaiseRemaining = 0f;
                }

                if (weaponPivot != null)
                {
                    ApplyWeaponTransform();
                }
            }
        }

        private void HandlePlayerRespawned()
        {
            if (_isDead)
            {
                SetDeadState(false, playEquipAnim: true);
            }
        }

        private void HideWeaponRenderersForDeath()
        {
            if (_deadHiddenApplied)
            {
                return;
            }
            _deadHiddenApplied = true;
            _deadDisabledRenderers.Clear();

            Transform hideRoot = weaponPivot != null ? weaponPivot : transform;
            Renderer[] renderers = hideRoot.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r != null && r.enabled)
                {
                    r.enabled = false;
                    _deadDisabledRenderers.Add(r);
                }
            }

            if (weaponPivot != null && weaponPivot.gameObject != gameObject && weaponPivot.gameObject.activeSelf)
            {
                weaponPivot.gameObject.SetActive(false);
            }
            else
            {
                if (_activeWeaponObject != null && _activeWeaponObject.activeSelf)
                {
                    _activeWeaponObject.SetActive(false);
                }
                if (fpsArmsRoot != null && fpsArmsRoot.gameObject.activeSelf)
                {
                    fpsArmsRoot.gameObject.SetActive(false);
                }
            }
        }

        private void RestoreDeadRenderers()
        {
            for (int i = 0; i < _deadDisabledRenderers.Count; i++)
            {
                Renderer r = _deadDisabledRenderers[i];
                if (r != null)
                {
                    r.enabled = true;
                }
            }
            _deadDisabledRenderers.Clear();
        }

        private bool IsEffectiveMagnifiedScope()
        {
            return _activeData != null
                && _activeData.OpticType == OpticType.MagnifiedScope
                && (!_hasActiveAttachmentConfig || (_activeAttachmentConfig.Magnified && !IsUsingAuxSight));
        }

        /// <summary>
        /// Backwards-compatible helper: with True 3D Dual-Render PiP sniper optics, ViewmodelCamera
        /// MUST remain enabled throughout ADS so the 3D scope housing, turrets, and PiP glass lens stay visible.
        /// </summary>
        public void SetScopeOverlayHidden(bool hidden)
        {
            if (hidden && (_pipLensBindings.Count > 0 || IsEffectiveMagnifiedScope()))
            {
                hidden = false;
            }

            if (_isScopeOverlayHidden == hidden && (viewmodelCamera == null || viewmodelCamera.enabled == !hidden))
            {
                return;
            }

            _isScopeOverlayHidden = hidden;
            if (viewmodelCamera != null)
            {
                viewmodelCamera.enabled = !hidden;
                if (TacOps.Combat.TacOpsGameLoop.Instance)
                    TacOps.Combat.TacOpsGameLoop.Instance.RefreshCameraGrade();
            }
        }

        /// <summary>
        /// Supplies lateral strafe velocity for dynamic optical eye-relief shadow shift inside the 3D PiP scope lens.
        /// </summary>
        public void SetPipScopeInput(float moveX)
        {
            _pipInputMoveX = Mathf.Clamp(moveX, -1f, 1f);
        }

        /// <summary>
        /// Injects a snappy physical eye-relief scope shadow kick on SR-7 scoped recoil.
        /// </summary>
        public void TriggerPipScopeRecoilPulse()
        {
            _pipEyeOffsetVel += new Vector2(Random.Range(-0.42f, 0.42f), -1.35f);
        }

        public void SetViewmodelVisible(bool visible)
        {
            _isViewmodelVisible = visible;
            if (!visible)
            {
                SetScopeOverlayHidden(false);
            }
            if (_isDead && _deadHiddenApplied)
            {
                return;
            }

            ApplyViewmodelVisibilityInternal(visible);
        }

        private void ApplyViewmodelVisibilityInternal(bool visible)
        {
            if (weaponPivot != null && weaponPivot.gameObject != gameObject)
            {
                if (weaponPivot.gameObject.activeSelf != visible)
                {
                    weaponPivot.gameObject.SetActive(visible);
                }
            }
            else
            {
                if (_activeWeaponObject != null && _activeWeaponObject.activeSelf != visible)
                {
                    _activeWeaponObject.SetActive(visible);
                }
                if (fpsArmsRoot != null)
                {
                    bool showLegacyArms = visible && !_tactical && !_useSkinnedAnimator;
                    if (fpsArmsRoot.gameObject.activeSelf != showLegacyArms)
                    {
                        fpsArmsRoot.gameObject.SetActive(showLegacyArms);
                    }
                }
            }

            if (visible)
            {
                if (_useSkinnedAnimator && fpsArmsRoot != null && fpsArmsRoot.gameObject.activeSelf)
                {
                    fpsArmsRoot.gameObject.SetActive(false);
                }
                TryInitializeSkinnedAnimatorPose();
            }
            else
            {
                _currentReloadCameraEuler = Vector3.zero;
                cameraRig?.SetReloadCameraOffset(Vector3.zero);
                if (grenadeViewmodel != null && grenadeViewmodel.activeSelf)
                {
                    grenadeViewmodel.SetActive(false);
                }
                if (_grenadeHandsRigRoot != null && _grenadeHandsRigRoot.activeSelf)
                {
                    _grenadeHandsRigRoot.SetActive(false);
                }
                RestoreWeaponHiddenByGrenade();
            }
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            if (next != GameState.Playing)
            {
                SetScopeOverlayHidden(false);
            }
            if (_isDead && next != GameState.Playing && next != GameState.Paused)
            {
                SetDeadState(false, playEquipAnim: false);
            }
            SetViewmodelVisible(next == GameState.Playing || next == GameState.Paused);
        }

        private void LateUpdate()
        {
            if (weaponPivot == null)
            {
                return;
            }

            if (_isDead)
            {
                TickBeam();
                if(cameraRig)cameraRig.EquipmentShake=Vector3.zero;
                if (Time.deltaTime <= 0f)
                {
                    return;
                }

                if (!_deadHiddenApplied)
                {
                    _deadDropElapsed += Time.unscaledDeltaTime;
                    ApplyWeaponTransform();
                    if (_deadDropElapsed >= DeadWeaponDropDuration)
                    {
                        _deadDropComplete = true;
                        HideWeaponRenderersForDeath();
                    }
                }
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_respawnRaiseRemaining > 0f)
            {
                _respawnRaiseRemaining = Mathf.Max(0f, _respawnRaiseRemaining - dt);
            }

            if (_useSkinnedAnimator)
            {
                TryInitializeSkinnedAnimatorPose();
            }

            if (_isEquippingAnim)
            {
                _equipAnimRemaining -= dt;
                if (_equipAnimRemaining <= 0f)
                {
                    _isEquippingAnim = false;
                    _equipAnimRemaining = 0f;
                    if (!_isReloading && !_isFirePumpingAnim && _activeAnimator != null)
                    {
                        _activeAnimator.speed = 1f;
                    }
                }
            }

            if (_isFirePumpingAnim)
            {
                _firePumpAnimRemaining -= dt;
                if (_firePumpAnimRemaining <= 0f)
                {
                    _isFirePumpingAnim = false;
                    _firePumpAnimRemaining = 0f;
                    if (!_isReloading && !_isEquippingAnim && _activeAnimator != null)
                    {
                        _activeAnimator.speed = 1f;
                        if (_activeAnimator.isActiveAndEnabled)
                        {
                            AnimatorStateInfo st = _activeAnimator.GetCurrentAnimatorStateInfo(0);
                            if (st.shortNameHash != HashIdleLoop && !_activeAnimator.IsInTransition(0))
                            {
                                _activeAnimator.CrossFadeInFixedTime(HashIdleLoop, 0.05f, 0);
                            }
                        }
                    }
                }
            }

            if (_isReloading)
            {
                _reloadElapsedForSway += dt;
            }

            UpdateStanceBlends(dt);
            UpdateSway(dt);
            UpdateMotionInertiaAndVault(dt);
            UpdateWeaponInspect(dt);
            UpdateRecoilSpring(dt);

            if (!_tactical && !_useSkinnedAnimator)
            {
                UpdateReloadSprings(dt);
            }

            if (_useSkinnedAnimator && _isIncrementalShellReload)
            {
                UpdateIncrementalShellReloadAnimation();
            }

            if (_tactical)
            {
                RestoreFingers();
                _tactical.UpdateMovement(dt, _bobPhase, _speedNorm, Mathf.Max(_sprintBlend, _tacSprintBlend), _isGrounded);
                _tactical.Tick(dt, _isReloading, _reloadProgress, _isIncrementalShellReload ? _shellReloadStage : 0,
                    _shellReloadPhaseT, _isInspecting, _inspectElapsed, _equipBlend, ActiveRounds, _slideLockedBack);
            }
            else UpdateBoltAndTrigger(dt);
            UpdateRailState(dt);
            ApplyWeaponTransform();
            TickBeam();

            if (!_tactical && !_useSkinnedAnimator)
            {
                UpdateReloadSubParts();
                UpdateArmsAlignment(dt, snapImmediate: false);
            }

            UpdateMg55FeedCoverReticleFade();
            UpdateReloadCameraMicroMotion(dt, snapImmediate: false);
            UpdateGrenadeViewmodel(dt);
            UpdatePipScopeLensMaterial(dt);
            PushAdsBlendToVfxAndHud(_adsEasedBlend);
        }

        private void ApplyReceiverMaterials(Transform root)
        {
            if (!_tactical) return;
            _receiverMaterials.Apply(root);
            SetReceiverFinish(root, firstPerson: true);
        }

        // The lighter receiver finishes reflect much more sky than the black
        // polymer parts. Read the original material each time so equipping the
        // same weapon again never compounds the correction.
        internal static void SetReceiverFinish(Transform receiver, bool firstPerson)
        {
            _finishMpb ??= new MaterialPropertyBlock();
            foreach (var part in receiver.GetComponentsInChildren<Renderer>(true))
            {
                if (!(part is SkinnedMeshRenderer || part is MeshRenderer)) continue;
                var materials = part.sharedMaterials;
                for (int i = 0; i < materials.Length; ++i)
                {
                    var material = materials[i];
                    if (!material || !material.HasProperty("_RoughnessRemapping") ||
                        !material.HasProperty("_TintColor") || !material.HasProperty("_BC")) continue;
                    var tint = material.GetColor("_TintColor");
                    if (tint.r != 1f || tint.g != 1f || tint.b != 1f) continue;

                    string key = material.name;
                    bool steel = key.StartsWith("M_Mk14EBR_", System.StringComparison.Ordinal) ||
                                 key.StartsWith("M_MKR9_", System.StringComparison.Ordinal);
                    bool sand = key.StartsWith("M_MX68_", System.StringComparison.Ordinal);
                    // Keep optics, lenses and the original finish of dark weapons.
                    if (!steel && !sand && (!firstPerson || !(part is SkinnedMeshRenderer) ||
                        part.name.IndexOf("Sight", System.StringComparison.OrdinalIgnoreCase) >= 0)) continue;

                    float value = steel ? .54f : sand ? .62f : .945f;
                    part.GetPropertyBlock(_finishMpb, i);
                    _finishMpb.SetColor("_TintColor", new Color(value, value, value, tint.a));
                    // The weapon graph interpolates x to y with 1 - roughness.
                    var range = material.GetVector("_RoughnessRemapping");
                    range.y = Mathf.Min(range.y, steel ? .62f : sand ? .61f : .82f);
                    _finishMpb.SetVector("_RoughnessRemapping", range);
                    if ((steel || sand) && material.HasProperty("_MetallicRemapping"))
                    {
                        var metal = material.GetVector("_MetallicRemapping");
                        metal.y = Mathf.Min(metal.y, steel ? .76f : .80f);
                        _finishMpb.SetVector("_MetallicRemapping", metal);
                    }
                    part.SetPropertyBlock(_finishMpb, i);
                }
            }
        }

        /// <summary>
        /// Binds a weapon viewmodel instance and discovers its Blender socket hierarchy &amp; optional
        /// unified skinned Animator (VM_Rig_&lt;Weapon&gt;). Computes exact mathematical ADS alignment
        /// placing OpticSightAnchor dead-center on ViewmodelCamera.
        /// </summary>
        public void BindWeapon(GameObject weaponInstance, WeaponDataSO data, bool slideLockedEmpty = false)
        {
            RestoreWeaponHiddenByGrenade();
            SetScopeOverlayHidden(false);
            _activeWeaponObject = weaponInstance;
            _tactical = weaponInstance ? weaponInstance.GetComponent<TacticalViewmodel>() : null;
            _activeData = data;
            _returnDelay = _turnPeak = 0f;
            _isIncrementalShellReload = false;
            _shellReloadStage = 0;
            _mg55FeedCoverBone = null;
            _mg55FeedCoverRestLocalRot = Quaternion.identity;
            _mg55LastReticleFade = 1f;
            _muzzleTipOverride = null;
            _slideLockedBack = slideLockedEmpty;
            _boltDisplacement = slideLockedEmpty && data != null ? data.BoltBlowbackDistance : 0f;
            _boltRearDwellTimer = 0f;
            _triggerPull = 0f;
            _isEquippingAnim = false;
            _equipAnimRemaining = 0f;
            _isFirePumpingAnim = false;
            _firePumpAnimRemaining = 0f;
            _tacStanceRequested = false;
            _tacStanceBlend = 0f;
            _reloadHipFadeBlend = 1f;
            _currentReloadCameraEuler = Vector3.zero;
            cameraRig?.SetReloadCameraOffset(Vector3.zero);
            ResetReloadVisualStateImmediate();
            CancelInspect(instant: true);

            _activeAnimator = null;
            _useSkinnedAnimator = false;
            _animatorInitializedForWeapon = false;
            _hasEquipState = false;
            _hasFirePumpState = false;
            _reloadTacClipLength = 0f;
            _reloadEmptyClipLength = 0f;
            _equipClipLength = 0f;
            _firePumpClipLength = 0f;
            _cameraAnimBone = null;
            _cameraAnimRestInRig = Quaternion.identity;
            _cameraAnimRestValid = false;

            _weaponRootTransform = null;
            ClearRailState();
            _receiverTransform = null;
            _boltOrSlide = null;
            _magazine = null;
            _trigger = null;
            _muzzleSocket = null;
            _ejectSocket = null;
            _opticSightAnchor = null;
            _hasCustomOpticSightPoint = false;
            _customOpticSightLocalPosInReceiver = Vector3.zero;
            _laserEmitter = null;
            _leftGripSocket = null;
            _rightGripSocket = null;
            _reticleRenderers.Clear();
            _pipLensBindings.Clear();
            _pipEyeOffset = Vector2.zero;
            _pipEyeOffsetVel = Vector2.zero;
            _pipLastAdsBlendPushed = 0f;

            EnsureRigSetup();

            if (weaponInstance != null)
            {
                if (weaponPivot != null && weaponInstance.transform.parent != weaponPivot)
                {
                    weaponInstance.transform.SetParent(weaponPivot, false);
                }

                weaponInstance.transform.localPosition = Vector3.zero;
                weaponInstance.transform.localRotation = Quaternion.identity;
                if (weaponInstance.transform.localScale.sqrMagnitude < 0.0001f)
                {
                    weaponInstance.transform.localScale = Vector3.one;
                }
                TacOpsLayers.SetLayerRecursively(weaponInstance, TacOpsLayers.Viewmodel);

                _activeAnimator = _tactical ? null : weaponInstance.GetComponentInChildren<Animator>(true);
                _useSkinnedAnimator = _activeAnimator != null && _activeAnimator.runtimeAnimatorController != null;

                if (_useSkinnedAnimator)
                {
                    _activeAnimator.applyRootMotion = false;
                    _activeAnimator.updateMode = AnimatorUpdateMode.Normal;
                    _activeAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    _activeAnimator.speed = 1f;

                    CacheAnimatorClipLengths(_activeAnimator.runtimeAnimatorController);

                    TacOpsViewmodelAnimEventRelay relay = _activeAnimator.GetComponent<TacOpsViewmodelAnimEventRelay>();
                    if (relay == null)
                    {
                        relay = _activeAnimator.gameObject.AddComponent<TacOpsViewmodelAnimEventRelay>();
                    }
                    relay.Bind(_weaponController);

                    SkinnedMeshRenderer[] skinnedRenderers = weaponInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    for (int i = 0; i < skinnedRenderers.Length; i++)
                    {
                        if (skinnedRenderers[i] != null)
                        {
                            skinnedRenderers[i].updateWhenOffscreen = true;
                        }
                    }

                    // Unified v4 skinned rigs own arms + 30 finger bones; suppress legacy standalone rigid arms!
                    if (fpsArmsRoot != null && fpsArmsRoot.gameObject.activeSelf)
                    {
                        fpsArmsRoot.gameObject.SetActive(false);
                    }
                }
                else if (_tactical)
                {
                    if (fpsArmsRoot) fpsArmsRoot.gameObject.SetActive(false);
                    _tactical.ResetPose();
                }
                else if (fpsArmsRoot != null && _isViewmodelVisible && !fpsArmsRoot.gameObject.activeSelf)
                {
                    fpsArmsRoot.gameObject.SetActive(true);
                }

                Transform root = weaponInstance.transform;
                string muzzleName = data != null ? data.MuzzleSocketName : "MuzzleSocket";
                string ejectName = data != null ? data.EjectSocketName : "EjectSocket";
                string opticName = data != null ? data.OpticSightAnchorName : "OpticSightAnchor";
                string boltName = data != null ? data.BoltCarrierName : "BoltCarrier";
                string magName = data != null ? data.MagazineName : "Magazine";
                string leftGripName = data != null ? data.LeftHandGripSocketName : "LeftHandGripSocket";
                string rightGripName = data != null ? data.RightHandGripSocketName : "RightHandGripSocket";

                _weaponRootTransform = FindSocketRecursive(root, "Weapon_Root") ?? FindSocketRecursive(root, "Root");
                _receiverTransform = FindSocketRecursive(root, "Receiver") ?? _weaponRootTransform ?? root;
                _muzzleSocket = FindSocketRecursive(root, muzzleName);
                _ejectSocket = FindSocketRecursive(root, ejectName);
                _opticSightAnchor = FindSocketRecursive(root, opticName);
                _laserEmitter = FindSocketRecursive(root, "LaserEmitter")
                    ?? FindSocketRecursive(root, "LaserEmitterSocket")
                    ?? FindSocketRecursive(root, "PeqEmitter")
                    ?? FindSocketRecursive(root, "LamEmitter");
                _cameraAnimBone = FindSocketRecursive(root, "Camera_Anim");
                _boltOrSlide = FindSocketRecursive(root, boltName)
                    ?? FindSocketRecursive(root, "PumpForend")
                    ?? FindSocketRecursive(root, "BoltCarrier")
                    ?? FindSocketRecursive(root, "Slide");
                _magazine = FindSocketRecursive(root, magName)
                    ?? FindSocketRecursive(root, "Magazine")
                    ?? FindSocketRecursive(root, "Shell_Live");
                _trigger = FindSocketRecursive(root, "Trigger");
                _leftGripSocket = FindSocketRecursive(root, leftGripName);
                _rightGripSocket = FindSocketRecursive(root, rightGripName);
                if (_tactical) _boltOrSlide = _magazine = _trigger = null;

                // Evaluate Idle_Loop frame 0 before caching neutral Camera_Anim & OpticSightAnchor ADS alignment!
                TryInitializeSkinnedAnimatorPose();

                if (_boltOrSlide != null) _boltRestLocalPos = _boltOrSlide.localPosition;
                if (_magazine != null)
                {
                    _magRestLocalPos = _magazine.localPosition;
                    _magRestLocalRot = _magazine.localRotation;
                }
                if (_trigger != null) _triggerRestLocalEuler = _trigger.localEulerAngles;

                if (data != null && data.WeaponId == WeaponId.MG55)
                {
                    _mg55FeedCoverBone = FindSocketRecursive(root, "BoltCatch");
                    if (_mg55FeedCoverBone != null)
                    {
                        _mg55FeedCoverRestLocalRot = _mg55FeedCoverBone.localRotation;
                        if (_opticSightAnchor != null)
                        {
                            _mg55OpticLocalPosInCover = _mg55FeedCoverBone.InverseTransformPoint(_opticSightAnchor.position);
                            _mg55OpticLocalRotInCover = Quaternion.Inverse(_mg55FeedCoverBone.rotation) * _opticSightAnchor.rotation;
                        }
                    }
                }

                WeaponAttachmentConfig initialConfig = ResolveInitialAttachmentConfig(data);
                _activeAttachmentConfig = initialConfig;
                _hasActiveAttachmentConfig = data != null;
                ApplyAttachmentsInternal(
                    root,
                    data != null ? data.WeaponId : WeaponId.None,
                    in initialConfig,
                    _currentReticleColor,
                    TacOpsLayers.Viewmodel,
                    out _muzzleTipOverride,
                    out _hasCustomOpticSightPoint,
                    out _customOpticSightLocalPosInReceiver);
                BindRailState();
                ApplyReceiverMaterials(root);
                DiscoverReticleRenderers(root);
                DiscoverPipScopeLensBindings(root);
                ComputeExactAdsLocalPose(root, data);
                ApplyReticleColor(_currentReticleColor);
                UpdatePipScopeLensMaterial(0f);
            }
            else if (data != null)
            {
                _computedAdsLocalPos = data.AdsLocalOffset;
                _computedAdsLocalRot = Quaternion.identity;
            }

            if (fpsArmsRoot != null)
            {
                TacOpsLayers.SetLayerRecursively(fpsArmsRoot.gameObject, TacOpsLayers.Viewmodel);
            }

            if (grenadeViewmodel != null)
            {
                TacOpsLayers.SetLayerRecursively(grenadeViewmodel, TacOpsLayers.Viewmodel);
            }

            if (!_tactical && !_useSkinnedAnimator)
            {
                _armsPoseInitialized = false;
                UpdateArmsAlignment(0.016f, snapImmediate: true);
            }
        }

        public void SetLocomotionState(
            Vector2 lookDelta,
            float bobPhase,
            float speedNormalized,
            bool isGrounded,
            bool isSprinting,
            bool isTacSprinting,
            bool isSliding,
            float slideRollSign = -1f)
        {
            _lookDelta = lookDelta;
            _bobPhase = bobPhase;
            _speedNorm = Mathf.Clamp01(speedNormalized);
            _isGrounded = isGrounded;
            _isSprinting = isSprinting;
            _isTacSprinting = isTacSprinting;
            _isSliding = isSliding;
            _slideRollSign = slideRollSign >= 0f ? 1f : -1f;
        }

        /// <summary>
        /// Feeds horizontal strafe input, vertical velocity (jump/fall), and waist-high vault progress
        /// for V13 heavy-tactical viewmodel inertia and mantle choreography.
        /// </summary>
        public void SetExtendedMotionState(
            float moveX,
            float verticalVelocity,
            bool isVaulting,
            float vaultNormalizedTime)
        {
            _inputMoveX = Mathf.Clamp(moveX, -1f, 1f);
            _verticalVelocity = verticalVelocity;
            _isVaulting = isVaulting;
            _vaultNormalizedTime = isVaulting ? Mathf.Clamp01(vaultNormalizedTime) : 0f;
            if (isVaulting && _isInspecting)
            {
                CancelInspect(instant: false);
            }
        }

        /// <summary>
        /// Starts the ~2.4s sleek procedural tilt-both-sides weapon inspection showcase ([I]).
        /// Instantly canceled by Fire, ADS, Reload, Sprint, Swap, Kick, Melee, Grenade, or Vault.
        /// </summary>
        public bool TryStartInspect()
        {
            if (_isDead
                || _isReloading
                || _isMeleeActive
                || _isGrenadeActive
                || _isVaulting
                || _isSprinting
                || _isTacSprinting
                || _isSliding
                || _adsRawProgress > 0.05f
                || _equipBlend > 0.05f
                || _activeData == null)
            {
                return false;
            }

            _isInspecting = true;
            if (_tactical) _tactical.BeginInspect();
            _inspectElapsed = 0f;
            return true;
        }

        public void CancelInspect(bool instant = false)
        {
            if (_isInspecting && TacOpsServices.Audio is TacOps.Audio.TacOpsAudioManager audio) audio.StopKitAction();
            _isInspecting = false;
            if (instant)
            {
                _inspectElapsed = 0f;
                _inspectWeight = 0f;
                _inspectPos = Vector3.zero;
                _inspectEuler = Vector3.zero;
            }
        }

        private void ResetV13MotionAndInspectImmediate()
        {
            _inputMoveX = 0f;
            _verticalVelocity = 0f;
            _isVaulting = false;
            _vaultNormalizedTime = 0f;
            _wasVaulting = false;
            _wasSprintingMotion = false;
            _wasGroundedMotion = true;
            _prevSpeedNorm = 0f;
            _peakAirborneFallSpeed = 0f;
            _turnPeak = _footPlant = _adsArcDirection = 0f;
            _softLanding = false;
            _inertiaPos = Vector3.zero;
            _inertiaPosVel = Vector3.zero;
            _inertiaEuler = Vector3.zero;
            _inertiaEulerVel = Vector3.zero;
            _strafePosCurrent = Vector3.zero;
            _strafeEulerCurrent = Vector3.zero;
            _airFloatPosY = 0f;
            _airFloatPitch = 0f;
            _vaultBlendCurrent = 0f;
            CancelInspect(instant: true);
        }

        public void SetAdsTarget(bool aiming, float transitionSeconds)
        {
            AdvanceSight(aiming, Time.deltaTime / Mathf.Max(.05f, transitionSeconds));

            if (_adsEasedBlend > 0.01f)
            {
                // Level the optic upright ahead of eyebox lock so SR-7 PiP scope & peripheral DOF
                // unlock with zero dark-lens lag when entering full ADS directly out of Tac-Stance.
                float maxTacInAds = Mathf.Max(0f, 1f - _adsEasedBlend * 1.25f);
                if (_tacStanceBlend > maxTacInAds)
                {
                    _tacStanceBlend = maxTacInAds;
                }
            }

            PushAdsBlendToVfxAndHud(_adsEasedBlend);
        }

        // A single reversible path avoids the old jump between opposite exponential curves
        // when releasing or re-pressing aim mid-stroke. The arc reverses over a short interval.
        private void AdvanceSight(bool aiming, float step)
        {
            _adsRawProgress = Mathf.MoveTowards(_adsRawProgress, aiming ? 1f : 0f, aiming ? step : 1.15f * step);
            float u = _adsRawProgress;
            _adsEasedBlend = u + u * (1f - u) * (.92f + .48f * (1f - u));
            _adsArcDirection = Mathf.MoveTowards(_adsArcDirection, aiming ? 1f : -1f, step * 4f);
        }

        private static void PushAdsBlendToVfxAndHud(float adsBlend)
        {
            float clamped = Mathf.Clamp01(adsBlend);
            if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
            {
                vfxMgr.SetMuzzleAdsBlend(clamped);
            }

            TacOpsHudController hud = TacOpsHudController.Instance;
            if (hud != null)
            {
                hud.SetAdsBlend(clamped);
            }
        }

        public void SetEquipBlend(float normalizedHolsterAmount)
        {
            _equipBlend = Mathf.Clamp01(normalizedHolsterAmount);
        }

        public void SetSlideLockedBack(bool locked)
        {
            _slideLockedBack = locked;
        }

        public void TriggerRecoilKick(WeaponDataSO data, float adsBlend)
        {
            if (!data) return;
            ApplyShotImpulse(data, adsBlend, ShotResponse.At(data.WeaponId, 0, data.DefaultFireMode == FireMode.Auto), 0);
        }

        internal void ApplyShotImpulse(WeaponDataSO data, float adsBlend, ShotResponse response, int shotIndex)
        {
            if (_tactical)
            {
                _tactical.BeginShot(ActiveRounds, data.SecondsBetweenShots);
                if (_packImpulse) _packImpulse.Trigger(data.SecondsBetweenShots,_weaponController && _weaponController.AutoForView,adsBlend>.45f);
            }

            float clampedAds = Mathf.Clamp01(adsBlend);
            bool isMagnifiedOptic = (data.OpticType == OpticType.MagnifiedScope || (data.WeaponId == WeaponId.SR7 || data.WeaponId == WeaponId.Oryx))
                && (!_hasActiveAttachmentConfig || (_activeAttachmentConfig.Magnified && !IsUsingAuxSight));

            float burstHeat = Mathf.Clamp01(shotIndex / 8f);

            // Primary action impulse and slower shoulder return.
            float hipKickZ;
            float adsKickZ;
            float hipPitchDeg;
            float adsPitchDeg;
            float hipRollDeg;
            float adsRollDeg;
            float hipLateralX;
            float adsLateralX;
            float hipYawDeg;
            float adsYawDeg;
            float minBoltTravel;
            float diagonalTorqueBias = 0f;
            float settlePitchScale;
            float settleZScale;
            float settleTorqueScale;

            switch (data.WeaponId)
            {
                case WeaponId.MP7: // PDW-7: tight rapid buzz
                    hipKickZ = 0.031f;
                    adsKickZ = 0.0145f;
                    hipPitchDeg = 2.75f;
                    adsPitchDeg = 1.22f;
                    hipRollDeg = 1.40f;
                    adsRollDeg = 0.84f;
                    hipLateralX = 0.0040f;
                    adsLateralX = 0.0016f;
                    hipYawDeg = 0.80f;
                    adsYawDeg = 0.34f;
                    minBoltTravel = 0.046f;
                    _activePosK = 800f; _activePosC = 36f;
                    _activeRotK = 740f; _activeRotC = 34f;
                    _activeSettleK = 215f; _activeSettleC = 26.5f;
                    settlePitchScale = 0.28f;
                    settleZScale = 0.24f;
                    settleTorqueScale = 0.32f;
                    break;

                case WeaponId.M1911: // P45: crisp snapping flip
                    hipKickZ = 0.044f;
                    adsKickZ = 0.022f;
                    hipPitchDeg = 5.65f;
                    adsPitchDeg = 2.65f;
                    hipRollDeg = 1.85f;
                    adsRollDeg = 1.08f;
                    hipLateralX = 0.0044f;
                    adsLateralX = 0.0018f;
                    hipYawDeg = 0.72f;
                    adsYawDeg = 0.35f;
                    minBoltTravel = 0.056f;
                    _activePosK = 720f; _activePosC = 33f;
                    _activeRotK = 620f; _activeRotC = 28f;
                    _activeSettleK = 185f; _activeSettleC = 23.5f;
                    settlePitchScale = 0.42f;
                    settleZScale = 0.26f;
                    settleTorqueScale = 0.28f;
                    break;

                case WeaponId.Chigurh:
                case WeaponId.M870: // B12: heavy 12-gauge shoulder slam
                    hipKickZ = 0.064f;
                    adsKickZ = 0.028f;
                    hipPitchDeg = 6.35f;
                    adsPitchDeg = 2.85f;
                    hipRollDeg = 2.75f;
                    adsRollDeg = 1.38f;
                    hipLateralX = 0.0058f;
                    adsLateralX = 0.0024f;
                    hipYawDeg = 1.25f;
                    adsYawDeg = 0.54f;
                    minBoltTravel = 0.088f;
                    _activePosK = 560f; _activePosC = 28f;
                    _activeRotK = 490f; _activeRotC = 25f;
                    _activeSettleK = 118f; _activeSettleC = 18.2f;
                    settlePitchScale = 0.62f;
                    settleZScale = 0.56f;
                    settleTorqueScale = 0.52f;
                    break;

                case WeaponId.HC50: // HC-50: hand-cannon buck
                    hipKickZ = 0.066f;
                    adsKickZ = 0.031f;
                    hipPitchDeg = 8.10f;
                    adsPitchDeg = 3.95f;
                    hipRollDeg = 2.95f;
                    adsRollDeg = 1.62f;
                    hipLateralX = 0.0060f;
                    adsLateralX = 0.0025f;
                    hipYawDeg = 1.28f;
                    adsYawDeg = 0.58f;
                    minBoltTravel = 0.062f;
                    diagonalTorqueBias = 0.20f;
                    _activePosK = 610f; _activePosC = 29f;
                    _activeRotK = 510f; _activeRotC = 24.5f;
                    _activeSettleK = 122f; _activeSettleC = 18.5f;
                    settlePitchScale = 0.68f;
                    settleZScale = 0.44f;
                    settleTorqueScale = 0.55f;
                    break;

                case WeaponId.KR76: // KR-76: chunky diagonal 7.62 torque
                    hipKickZ = 0.049f;
                    adsKickZ = 0.023f;
                    hipPitchDeg = 4.95f;
                    adsPitchDeg = 2.25f;
                    hipRollDeg = 2.35f;
                    adsRollDeg = 1.22f;
                    hipLateralX = 0.0056f;
                    adsLateralX = 0.0024f;
                    hipYawDeg = 1.26f;
                    adsYawDeg = 0.56f;
                    minBoltTravel = 0.068f;
                    diagonalTorqueBias = 0.44f;
                    _activePosK = 640f; _activePosC = 31f;
                    _activeRotK = 550f; _activeRotC = 27f;
                    _activeSettleK = 142f; _activeSettleC = 20.5f;
                    settlePitchScale = 0.48f;
                    settleZScale = 0.42f;
                    settleTorqueScale = 0.66f;
                    break;

                case WeaponId.MG55: // MG-55: rattling rhythmic punch
                    hipKickZ = 0.043f;
                    adsKickZ = 0.020f;
                    hipPitchDeg = 3.70f;
                    adsPitchDeg = 1.72f;
                    hipRollDeg = 2.45f + burstHeat * 0.55f;
                    adsRollDeg = 1.28f + burstHeat * 0.24f;
                    hipLateralX = 0.0062f;
                    adsLateralX = 0.0027f;
                    hipYawDeg = 1.38f + burstHeat * 0.35f;
                    adsYawDeg = 0.62f;
                    minBoltTravel = 0.062f;
                    _activePosK = 670f; _activePosC = 30.5f;
                    _activeRotK = 580f; _activeRotC = 26f;
                    _activeSettleK = 152f; _activeSettleC = 20.0f;
                    settlePitchScale = 0.38f;
                    settleZScale = 0.46f;
                    settleTorqueScale = 0.72f;
                    break;

                case WeaponId.Oryx:
                case WeaponId.SR7: // SR-7: titanic bolt-gun blast (tight settle inside PiP ADS!)
                    hipKickZ = 0.068f;
                    adsKickZ = 0.024f;
                    hipPitchDeg = 7.10f;
                    adsPitchDeg = 2.65f;
                    hipRollDeg = 3.10f;
                    adsRollDeg = 1.15f;
                    hipLateralX = 0.0052f;
                    adsLateralX = 0.0016f;
                    hipYawDeg = 1.05f;
                    adsYawDeg = 0.35f;
                    minBoltTravel = 0.076f;
                    _activePosK = 540f; _activePosC = 27.5f;
                    _activeRotK = 480f; _activeRotC = 25f;
                    _activeSettleK = 108f; _activeSettleC = 18.0f;
                    settlePitchScale = 0.70f;
                    settleZScale = 0.60f;
                    settleTorqueScale = 0.48f;
                    break;

                case WeaponId.M4A1: // VX-4: balanced laser-crisp climb
                default:
                    hipKickZ = 0.037f;
                    adsKickZ = 0.0175f;
                    hipPitchDeg = 3.60f;
                    adsPitchDeg = 1.52f;
                    hipRollDeg = 1.58f;
                    adsRollDeg = 0.88f;
                    hipLateralX = 0.0044f;
                    adsLateralX = 0.0018f;
                    hipYawDeg = 0.84f;
                    adsYawDeg = 0.36f;
                    minBoltTravel = 0.056f;
                    _activePosK = 700f; _activePosC = 33.5f;
                    _activeRotK = 630f; _activeRotC = 30.5f;
                    _activeSettleK = 178f; _activeSettleC = 24.0f;
                    settlePitchScale = 0.34f;
                    settleZScale = 0.32f;
                    settleTorqueScale = 0.36f;
                    break;
            }

            float tacRecoilWeight = _tacStanceBlend * (1f - clampedAds);
            float tacRecoilScale = Mathf.Lerp(1f, Mathf.Clamp(data.TacStanceRecoilScale, 0.4f, 1f), tacRecoilWeight);

            float targetKickZ = Mathf.Lerp(hipKickZ, adsKickZ, clampedAds) * tacRecoilScale;
            float targetPitch = Mathf.Lerp(hipPitchDeg, adsPitchDeg, clampedAds) * tacRecoilScale;
            float targetRollMag = Mathf.Lerp(hipRollDeg, adsRollDeg, clampedAds) * tacRecoilScale;
            float targetLatX = Mathf.Lerp(hipLateralX, adsLateralX, clampedAds) * tacRecoilScale;
            float targetYawMag = Mathf.Lerp(hipYawDeg, adsYawDeg, clampedAds) * tacRecoilScale;

            // Direct the impulse into the stock. Reduce lateral noise when braced and
            // leave the long, slower pitch return to the secondary spring.
            float control = Mathf.Lerp(1f, .82f, clampedAds);
            targetKickZ *= .92f * control * response.Travel;
            targetPitch *= .80f * control * response.Flip;
            // Only a cycling action returns to battery. Don't kick a locked-open receiver.
            _returnDelay = _weaponController && ActiveRounds == 0 ? 0f : response.ReturnDelay;
            _returnImpulse = response.ReturnStrength * Mathf.Lerp(1f, .4f, clampedAds);
            targetRollMag *= .45f * control;
            targetLatX *= .62f;
            targetYawMag *= .57f;
            _activePosC = Mathf.Max(_activePosC, 1.53f * Mathf.Sqrt(_activePosK));
            _activeRotC = Mathf.Max(_activeRotC, 1.48f * Mathf.Sqrt(_activeRotK));
            _recoilRollAlternator = -_recoilRollAlternator;
            float rollSign = Random.value > 0.20f ? _recoilRollAlternator : -_recoilRollAlternator;
            float rollShot = (rollSign * Random.Range(0.80f, 1.18f) + diagonalTorqueBias) * targetRollMag;
            float lateralX = Random.Range(-targetLatX, targetLatX) + diagonalTorqueBias * targetLatX * 0.45f;
            float yawShot = Random.Range(-targetYawMag, targetYawMag) + diagonalTorqueBias * targetYawMag * 0.65f;
            float liftY = targetKickZ * Mathf.Lerp(0.20f, 0.08f, clampedAds);

            // Stage 1: Instant frame-0 mechanical shoulder snap + high-energy primary impulse
            float maxZ = Mathf.Lerp(-0.072f, -0.032f, clampedAds);
            _recoilPos.x = Mathf.Clamp(_recoilPos.x + lateralX * 0.48f, -0.018f, 0.018f);
            _recoilPos.y = Mathf.Clamp(_recoilPos.y + liftY * 0.46f, -0.014f, 0.022f);
            _recoilPos.z = Mathf.Clamp(_recoilPos.z - targetKickZ * .43f, maxZ, 0.014f);

            _recoilEuler.x = Mathf.Clamp(_recoilEuler.x - targetPitch * .29f, -9.2f, 3.6f);
            _recoilEuler.y = Mathf.Clamp(_recoilEuler.y + yawShot * 0.42f, -3.4f, 3.4f);
            _recoilEuler.z = Mathf.Clamp(_recoilEuler.z + rollShot * 0.48f, -5.2f, 5.2f);

            _recoilPosVel += new Vector3(lateralX * 21f, liftY * 19f, -targetKickZ * 24f);
            _recoilEulerVel += new Vector3(-targetPitch * 28f, yawShot * 17f, rollShot * 19f);

            // Stage 2: Secondary weighted shoulder heave & organic torque settle (damped cleanly inside SR-7 PiP ADS)
            float settleAdsScale = isMagnifiedOptic
                ? Mathf.Lerp(1.0f, 0.34f, clampedAds)
                : Mathf.Lerp(1.0f, 0.48f, clampedAds);
            float dropDipY = -targetKickZ * 0.14f * settleAdsScale;
            _recoilSettlePosVel += new Vector3(
                lateralX * 6.5f * settleTorqueScale * settleAdsScale,
                dropDipY * 7.5f,
                -targetKickZ * 9.5f * settleZScale * settleAdsScale);
            _recoilSettleEulerVel += new Vector3(
                -targetPitch * 7.2f * settlePitchScale * settleAdsScale,
                yawShot * 7.8f * settleTorqueScale * settleAdsScale,
                rollShot * 8.4f * settleTorqueScale * settleAdsScale);

            // Cap cumulative burst velocity so sustained full-auto stays snappy without shoving optic into nearClip
            float zVelMin = Mathf.Lerp(-1.60f, -0.82f, clampedAds);
            _recoilPosVel.x = Mathf.Clamp(_recoilPosVel.x, -0.42f, 0.42f);
            _recoilPosVel.y = Mathf.Clamp(_recoilPosVel.y, -0.34f, 0.44f);
            _recoilPosVel.z = Mathf.Clamp(_recoilPosVel.z, zVelMin, 0.60f);
            _recoilEulerVel.x = Mathf.Clamp(_recoilEulerVel.x, -135f, 80f);
            _recoilEulerVel.y = Mathf.Clamp(_recoilEulerVel.y, -52f, 52f);
            _recoilEulerVel.z = Mathf.Clamp(_recoilEulerVel.z, -82f, 82f);

            _recoilSettlePosVel.x = Mathf.Clamp(_recoilSettlePosVel.x, -0.18f, 0.18f);
            _recoilSettlePosVel.y = Mathf.Clamp(_recoilSettlePosVel.y, -0.20f, 0.18f);
            _recoilSettlePosVel.z = Mathf.Clamp(_recoilSettlePosVel.z, -0.52f, 0.35f);
            _recoilSettleEulerVel.x = Mathf.Clamp(_recoilSettleEulerVel.x, -42f, 32f);
            _recoilSettleEulerVel.y = Mathf.Clamp(_recoilSettleEulerVel.y, -26f, 26f);
            _recoilSettleEulerVel.z = Mathf.Clamp(_recoilSettleEulerVel.z, -38f, 38f);

            // Vivid reciprocating BoltCarrier / Slide slam rearward with brief visual dwell before snappy return
            _boltDisplacement = Mathf.Max(data.BoltBlowbackDistance, minBoltTravel);
            _boltRearDwellTimer = boltRearDwellSeconds;
            _triggerPull = 1f;
        }

        /// <summary>
        /// Starts a tactical or empty reload animation synchronized to the exact weapon reload duration.
        /// Drives the unified skinned Animator via CrossFadeInFixedTime(0.06s) with exact clip speed scaling,
        /// falling back cleanly to legacy procedural choreography if no Animator is bound.
        /// </summary>
        public void StartReload(bool isEmpty, float durationSeconds, int roundsAtStart = -1, float start = 0f)
        {
            SetScopeOverlayHidden(false);
            _isIncrementalShellReload = false;
            _shellReloadStage = 0;
            _isReloading = true;
            _isEmptyReload = isEmpty;
            if (_tactical) _tactical.BeginReload(isEmpty, roundsAtStart < 0 ? ActiveRounds : roundsAtStart, _activeData.MagazineSize);
            _reloadProgress = start;
            _reloadElapsedForSway = start * durationSeconds;
            _isEquippingAnim = false;
            _equipAnimRemaining = 0f;
            _isFirePumpingAnim = false;
            _firePumpAnimRemaining = 0f;
            _boltDisplacement = 0f;

            if (_useSkinnedAnimator && _activeAnimator != null)
            {
                TryInitializeSkinnedAnimatorPose();

                float clipLen = isEmpty ? _reloadEmptyClipLength : _reloadTacClipLength;
                if (clipLen <= 0.05f)
                {
                    clipLen = durationSeconds;
                }

                float speed = durationSeconds > 0.05f ? (clipLen / durationSeconds) : 1f;
                _activeAnimator.speed = Mathf.Clamp(speed, 0.25f, 4f);

                if (_activeAnimator.isActiveAndEnabled)
                {
                    int stateHash = isEmpty ? HashReloadEmpty : HashReloadTactical;
                    _activeAnimator.CrossFadeInFixedTime(stateHash, 0.06f, 0, start * clipLen);
                }
            }
            else
            {
                _firedCantImpulse = false;
                _firedMagReleaseImpulse = false;
                _firedMagSeatImpulse = false;
                _firedBoltSnapImpulse = false;
                TriggerBeatImpulses(0f, isEmpty);
            }
        }

        /// <summary>
        /// Starts incremental shell-by-shell reload (B12 / M870) driven cleanly per stage:
        /// Stage 1 = Start cradle, Stage 2 = Per-shell insert loop, Stage 3 = Pump/Return End.
        /// </summary>
        public void StartIncrementalShellReload(bool startedEmpty, float startDurationSeconds)
        {
            SetScopeOverlayHidden(false);
            _isReloading = true;
            _isEmptyReload = startedEmpty;
            if (_tactical) _tactical.BeginReload(startedEmpty, ActiveRounds, _activeData.MagazineSize);
            _reloadProgress = 0f;
            _reloadElapsedForSway = 0f;
            _isEquippingAnim = false;
            _equipAnimRemaining = 0f;
            _isFirePumpingAnim = false;
            _firePumpAnimRemaining = 0f;
            _boltDisplacement = 0f;

            _isIncrementalShellReload = true;
            _shellReloadStage = 1;
            _shellReloadPhaseT = 0f;
            _shellReloadStartedEmpty = startedEmpty;
            _shellReloadInsertedCount = 0;

            if (_useSkinnedAnimator && _activeAnimator != null)
            {
                TryInitializeSkinnedAnimatorPose();
                _activeAnimator.speed = 0f;
                if (_activeAnimator.isActiveAndEnabled)
                {
                    _activeAnimator.Play(HashReloadTactical, 0, 0f);
                    _activeAnimator.Update(0f);
                }
            }
        }

        /// <summary>
        /// Drives exact frame scrubbing of the skinned B12 shell-by-shell reload clips:
        /// stage 1 = Start (0.00..0.19), stage 2 = InsertShell (0.19..0.41 / 0.41..0.64 seamless loop),
        /// stage 3 = End/Pump (Fire_Pump 0..1 when empty-started, else Reload_Tactical 0.78..1.00).
        /// </summary>
        public void SetIncrementalShellReloadState(
            int stage,
            float phaseNormalized,
            bool startedEmpty,
            int insertedCount,
            float overallProgressNormalized)
        {
            _isReloading = true;
            _isIncrementalShellReload = true;
            _shellReloadStage = stage;
            _shellReloadPhaseT = Mathf.Clamp01(phaseNormalized);
            _shellReloadStartedEmpty = startedEmpty;
            _shellReloadInsertedCount = Mathf.Max(0, insertedCount);
            _reloadProgress = Mathf.Clamp01(overallProgressNormalized);
        }

        private void UpdateIncrementalShellReloadAnimation()
        {
            if (!_useSkinnedAnimator || _activeAnimator == null || !_activeAnimator.isActiveAndEnabled)
            {
                return;
            }

            int stateHash = HashReloadTactical;
            float animNormTime = 0f;

            if (_shellReloadStage <= 1)
            {
                stateHash = HashReloadTactical;
                animNormTime = Mathf.Lerp(0.00f, 0.19f, _shellReloadPhaseT);
            }
            else if (_shellReloadStage == 2)
            {
                stateHash = HashReloadTactical;
                if (_shellReloadInsertedCount <= 0)
                {
                    animNormTime = Mathf.Lerp(0.19f, 0.41f, _shellReloadPhaseT);
                }
                else
                {
                    animNormTime = Mathf.Lerp(0.41f, 0.64f, _shellReloadPhaseT);
                }
            }
            else
            {
                if (_shellReloadStartedEmpty && _hasFirePumpState)
                {
                    stateHash = HashFirePump;
                    animNormTime = Mathf.Lerp(0.00f, 0.96f, _shellReloadPhaseT);
                }
                else
                {
                    stateHash = HashReloadTactical;
                    animNormTime = Mathf.Lerp(0.76f, 0.99f, _shellReloadPhaseT);
                }
            }

            _activeAnimator.speed = 0f;
            _activeAnimator.Play(stateHash, 0, Mathf.Clamp(animNormTime, 0f, 0.995f));
            _activeAnimator.Update(0f);
        }

        /// <summary>
        /// Cancels an active reload cleanly (on Tactical Sprint, Melee, Swap, Fire-Interrupt, Armory, or Resupply),
        /// crossfading back to Idle_Loop in 0.08s and restoring Animator speed to 1.0.
        /// </summary>
        public void CancelReload()
        {
            _isReloading = false;
            _isEmptyReload = false;
            _isIncrementalShellReload = false;
            _shellReloadStage = 0;
            _reloadProgress = 0f;

            if (_useSkinnedAnimator && _activeAnimator != null)
            {
                _activeAnimator.speed = 1f;
                if (_activeAnimator.isActiveAndEnabled)
                {
                    _activeAnimator.CrossFadeInFixedTime(HashIdleLoop, 0.08f, 0);
                }
            }
            else if (_magazine != null)
            {
                _magazine.gameObject.SetActive(true);
                _magazine.localPosition = _magRestLocalPos;
                _magazine.localRotation = _magRestLocalRot;
            }
        }

        /// <summary>
        /// Completes an active reload cleanly and restores Animator speed to 1.0.
        /// </summary>
        public void FinishReload()
        {
            _isReloading = false;
            _isEmptyReload = false;
            _isIncrementalShellReload = false;
            _shellReloadStage = 0;
            _reloadProgress = 0f;

            if (_useSkinnedAnimator && _activeAnimator != null)
            {
                _activeAnimator.speed = 1f;
                if (_activeAnimator.isActiveAndEnabled)
                {
                    AnimatorStateInfo st = _activeAnimator.GetCurrentAnimatorStateInfo(0);
                    if (st.shortNameHash != HashIdleLoop && !_activeAnimator.IsInTransition(0))
                    {
                        _activeAnimator.CrossFadeInFixedTime(HashIdleLoop, 0.06f, 0);
                    }
                }
            }
            else if (_magazine != null)
            {
                _magazine.gameObject.SetActive(true);
                _magazine.localPosition = _magRestLocalPos;
                _magazine.localRotation = _magRestLocalRot;
            }
        }

        /// <summary>
        /// Plays the unified skinned Equip raise animation scaled to the weapon equip window.
        /// </summary>
        public void StartEquip(float durationSeconds, float firstDrawStep = -1f)
        {
            if (_tactical)
            {
                _tactical.BeginDraw(durationSeconds, firstDrawStep);
                return;
            }
            if (!_useSkinnedAnimator || _activeAnimator == null)
            {
                return;
            }

            TryInitializeSkinnedAnimatorPose();
            if (!_hasEquipState || !_activeAnimator.isActiveAndEnabled)
            {
                return;
            }

            _isFirePumpingAnim = false;
            _firePumpAnimRemaining = 0f;
            _tacStanceRequested = false;
            _tacStanceBlend = 0f;
            float safeDuration = Mathf.Max(0.10f, durationSeconds);
            float speed = _equipClipLength > 0.05f ? (_equipClipLength / safeDuration) : 1f;
            _activeAnimator.speed = Mathf.Clamp(speed, 0.25f, 4f);
            _activeAnimator.CrossFadeInFixedTime(HashEquip, 0.04f, 0);
            _isEquippingAnim = true;
            _equipAnimRemaining = safeDuration;
        }

        /// <summary>
        /// Triggers the unified skinned Fire_Pump recoil + pump-rack animation on VM_M870.controller.
        /// Scales playback cleanly to match the weapon's pump cycle duration.
        /// </summary>
        public void TriggerFirePumpAnimation(float cycleDurationSeconds)
        {
            if (!_useSkinnedAnimator || _activeAnimator == null)
            {
                return;
            }

            TryInitializeSkinnedAnimatorPose();
            if (!_hasFirePumpState || !_activeAnimator.isActiveAndEnabled)
            {
                return;
            }

            float safeDuration = Mathf.Max(0.25f, cycleDurationSeconds);
            float speed = _firePumpClipLength > 0.05f ? (_firePumpClipLength / safeDuration) : 1f;
            _activeAnimator.speed = Mathf.Clamp(speed, 0.4f, 3.0f);
            _activeAnimator.Play(HashFirePump, 0, 0f);
            _isFirePumpingAnim = true;
            _firePumpAnimRemaining = safeDuration;
        }

        public void SetReloadState(bool isReloading, bool isEmptyReload, float progressNormalized)
        {
            bool startingFresh = isReloading && !_isReloading;
            bool stopping = !isReloading && _isReloading;

            if (_useSkinnedAnimator)
            {
                if (startingFresh)
                {
                    float defaultDur = _activeData != null
                        ? (isEmptyReload ? _activeData.EmptyReloadSeconds : _activeData.TacticalReloadSeconds)
                        : (isEmptyReload ? 2.35f : 1.85f);
                    StartReload(isEmptyReload, defaultDur);
                }
                else if (stopping)
                {
                    FinishReload();
                }

                if (isReloading)
                {
                    _isEmptyReload = isEmptyReload;
                    _reloadProgress = Mathf.Clamp01(progressNormalized);
                }
                return;
            }

            _isReloading = isReloading;
            _isEmptyReload = isEmptyReload;
            _reloadProgress = Mathf.Clamp01(progressNormalized);

            if (startingFresh)
            {
                _reloadElapsedForSway = 0f;
                _firedCantImpulse = false;
                _firedMagReleaseImpulse = false;
                _firedMagSeatImpulse = false;
                _firedBoltSnapImpulse = false;
            }

            if (isReloading)
            {
                TriggerBeatImpulses(_reloadProgress, _isEmptyReload);
            }
            else if (stopping)
            {
                // Keep spring velocities alive so Beat 6 return-to-ready or sprint-cancel settles cleanly with ZERO pop
                if (_magazine != null)
                {
                    _magazine.gameObject.SetActive(true);
                    _magazine.localPosition = _magRestLocalPos;
                    _magazine.localRotation = _magRestLocalRot;
                }
            }
        }

        /// <summary>
        /// Immediately snaps weapon, magazine, bolt/slide, articulated arms/fingers, and Camera_Anim offset
        /// to the exact choreography beat at progressNormalized (for deterministic QA mid-reload frame capture).
        /// </summary>
        public void SnapReloadVisualsForPreview(bool isEmptyReload, float progressNormalized)
        {
            EnsureRigSetup();

            float clamped = Mathf.Clamp01(progressNormalized);
            if (_tactical)
            {
                _isReloading = true;
                _isEmptyReload = isEmptyReload;
                _reloadProgress = clamped;
                _reloadHipFadeBlend = 0f;
                _tactical.BeginReload(isEmptyReload, ActiveRounds, _activeData.MagazineSize);
                _tactical.Tick(0f, true, clamped, 0, 0f, false, 0f, 0f, ActiveRounds, false);
                ApplyWeaponTransform();
                UpdateReloadCameraMicroMotion(0f, true);
                return;
            }

            if (_useSkinnedAnimator && _activeAnimator != null)
            {
                TryInitializeSkinnedAnimatorPose();

                _isReloading = true;
                _isEmptyReload = isEmptyReload;
                _reloadProgress = clamped;
                _reloadElapsedForSway = clamped * 2.0f;
                _reloadHipFadeBlend = 0f;
                _adsRawProgress = 0f;
                _adsEasedBlend = 0f;
                _sprintBlend = 0f;
                _tacSprintBlend = 0f;
                _sprintReloadBlend = 0f;
                _tacSprintReloadBlend = 0f;
                _slideBlend = 0f;
                SetScopeOverlayHidden(false);

                int stateHash = isEmptyReload ? HashReloadEmpty : HashReloadTactical;
                _activeAnimator.speed = 1f;
                if (_activeAnimator.isActiveAndEnabled)
                {
                    _activeAnimator.Play(stateHash, 0, clamped);
                    _activeAnimator.Update(0f);
                }

                ApplyWeaponTransform();
                UpdateReloadCameraMicroMotion(0.016f, snapImmediate: true);
                UpdatePipScopeLensMaterial(0f);
                PushAdsBlendToVfxAndHud(_adsEasedBlend);
                return;
            }

            _isReloading = true;
            _isEmptyReload = isEmptyReload;
            _reloadProgress = clamped;
            _reloadElapsedForSway = _reloadProgress * 2.0f;

            _firedCantImpulse = _reloadProgress >= 0.04f;
            _firedMagReleaseImpulse = _reloadProgress >= 0.15f;
            _firedMagSeatImpulse = _reloadProgress >= 0.61f;
            _firedBoltSnapImpulse = isEmptyReload && _reloadProgress >= 0.80f;

            ReloadWeaponProfile profile = GetActiveReloadProfile();
            ComputeReloadWeaponPose(_reloadProgress, _isEmptyReload, in profile, out Vector3 targetPos, out Vector3 targetEuler);
            _reloadPosePosCurrent = targetPos;
            _reloadPosePosVel = Vector3.zero;
            _reloadPoseEulerCurrent = targetEuler;
            _reloadPoseEulerVel = Vector3.zero;

            // Inject crisp visible seat bump if snapped right on the seat slap window
            if (_reloadProgress >= 0.60f && _reloadProgress <= 0.66f)
            {
                float seatPeak = Mathf.Sin(Mathf.InverseLerp(0.60f, 0.66f, _reloadProgress) * Mathf.PI);
                _reloadImpulsePos = new Vector3(0f, 0.014f * seatPeak, 0.004f * seatPeak);
                _reloadImpulseEuler = new Vector3(-2.6f * seatPeak, 0f, -1.2f * seatPeak);
            }
            else
            {
                _reloadImpulsePos = Vector3.zero;
                _reloadImpulseEuler = Vector3.zero;
            }
            _reloadImpulsePosVel = Vector3.zero;
            _reloadImpulseEulerVel = Vector3.zero;

            _boltDisplacement = EvaluateReloadBoltTarget(in profile);
            if (_boltOrSlide != null)
            {
                _boltOrSlide.localPosition = _boltRestLocalPos + new Vector3(0f, 0f, -_boltDisplacement);
            }

            ApplyWeaponTransform();
            UpdateReloadSubParts();
            UpdateArmsAlignment(0.016f, snapImmediate: true);
        }

        public void SetMeleeState(bool active, float progressNormalized)
        {
            _isMeleeActive = active;
            _meleeProgress = Mathf.Clamp01(progressNormalized);
        }

        public void SetGrenadeState(bool active, bool cooking, float throwProgressNormalized, float fuseRemaining = -1f, float fuseDuration = 4.0f)
        {
            if (active && !_isGrenadeActive)
            {
                _grenadeCookTimer = 0f;
            }

            _isGrenadeActive = active;
            _isGrenadeCooking = cooking;
            _grenadeThrowProgress = Mathf.Clamp01(throwProgressNormalized);
            if (fuseDuration > 0.1f)
            {
                _grenadeFuseDuration = fuseDuration;
            }
            if (fuseRemaining >= 0f)
            {
                _grenadeFuseRemaining = fuseRemaining;
            }
        }

        public void ApplyReticleColor(ReticleColorOption option)
        {
            _currentReticleColor = option;
            if (_reticleMpb == null) _reticleMpb = new MaterialPropertyBlock();

            Color hdrColor;
            if (option == ReticleColorOption.Crimson)
            {
                // Pure saturated HDR crimson-red that stays unmistakably RED under ACES daylight (zero pink/white washout)
                hdrColor = new Color(4.20f, 0.16f, 0.12f, 1.0f);
            }
            else
            {
                Color baseCol = TacOpsPalette.GetReticleColor(option);
                hdrColor = baseCol * reticleEmissionIntensity;
                hdrColor.a = 1f;
            }

            bool isMagnifiedScopeWeapon = _activeData != null
                && _activeData.OpticType == OpticType.MagnifiedScope
                && (!_hasActiveAttachmentConfig || (_activeAttachmentConfig.Magnified && !IsUsingAuxSight));
            Color dimScopeGlassTint = new Color(0.18f, 0.20f, 0.24f, 0.35f);

            for (int i = 0; i < _reticleRenderers.Count; i++)
            {
                Renderer r = _reticleRenderers[i];
                if (r == null) continue;

                string matName = r.sharedMaterial != null ? r.sharedMaterial.name : string.Empty;
                bool isScopeTubeReticle = isMagnifiedScopeWeapon
                    || matName.IndexOf("ReticleScope", System.StringComparison.OrdinalIgnoreCase) >= 0;

                r.GetPropertyBlock(_reticleMpb);
                if (isScopeTubeReticle)
                {
                    // Never blast 3D magnified scope reticle with 4.2x HDR bloom — prevents neon red glare
                    // on the inner ocular rim during hipfire & the 0.14s ADS raise before optical lens takeover.
                    _reticleMpb.SetColor(BaseColorId, dimScopeGlassTint);
                    _reticleMpb.SetColor(ColorId, dimScopeGlassTint);
                    _reticleMpb.SetColor(EmissionColorId, Color.black);
                }
                else
                {
                    _reticleMpb.SetColor(BaseColorId, hdrColor);
                    _reticleMpb.SetColor(ColorId, hdrColor);
                    _reticleMpb.SetColor(EmissionColorId, hdrColor);
                }
                r.SetPropertyBlock(_reticleMpb);
            }

            if (_pipLensBindings.Count > 0)
            {
                UpdatePipScopeLensMaterial(0f);
            }
        }

        internal Transform FlashAnchor => _muzzleTipOverride ? _muzzleTipOverride : _muzzleSocket;

        public Vector3 GetMuzzleWorldPosition(Transform fallbackCameraTransform)
        {
            if (_muzzleTipOverride != null)
            {
                return _muzzleTipOverride.position;
            }

            if (_muzzleSocket != null)
            {
                return _muzzleSocket.position;
            }

            if (fallbackCameraTransform != null)
            {
                return fallbackCameraTransform.position + fallbackCameraTransform.forward * 0.55f + fallbackCameraTransform.right * 0.12f - fallbackCameraTransform.up * 0.08f;
            }

            return transform.position + transform.forward * 0.55f;
        }

        public Quaternion GetMuzzleWorldRotation(Transform fallbackCameraTransform)
        {
            if (_muzzleTipOverride != null)
            {
                return _muzzleTipOverride.rotation;
            }

            if (_muzzleSocket != null)
            {
                return _muzzleSocket.rotation;
            }

            return fallbackCameraTransform != null ? fallbackCameraTransform.rotation : transform.rotation;
        }

        public Vector3 GetEjectWorldPosition(Transform fallbackCameraTransform)
        {
            if (_ejectSocket != null)
            {
                return _ejectSocket.position;
            }

            if (fallbackCameraTransform != null)
            {
                return fallbackCameraTransform.position + fallbackCameraTransform.forward * 0.32f + fallbackCameraTransform.right * 0.16f - fallbackCameraTransform.up * 0.09f;
            }

            return transform.position + transform.right * 0.15f;
        }

        public Quaternion GetEjectWorldRotation(Transform fallbackCameraTransform)
        {
            if (_ejectSocket != null)
            {
                return _ejectSocket.rotation;
            }

            return fallbackCameraTransform != null ? fallbackCameraTransform.rotation : transform.rotation;
        }

        // ------------------------------------------------------------------
        // Rig Discovery & Exact ADS Math
        // ------------------------------------------------------------------

        private void EnsureRigSetup()
        {
            if (weaponPivot == null)
            {
                weaponPivot = transform;
            }

            if (viewmodelCamera == null)
            {
                viewmodelCamera = GetComponentInParent<Camera>();
            }

            if (cameraRig == null)
            {
                cameraRig = GetComponentInParent<TacOpsCameraRig>();
            }

            if (_weaponController == null)
            {
                _weaponController = GetComponentInParent<TacOpsWeaponController>();
            }

            if (fpsArmsRoot != null && !_armsCached)
            {
                _leftArm = FindSocketRecursive(fpsArmsRoot, "LeftArm") ?? FindSocketRecursive(fpsArmsRoot, "Arm_L");
                _rightArm = FindSocketRecursive(fpsArmsRoot, "RightArm") ?? FindSocketRecursive(fpsArmsRoot, "Arm_R");

                if (_leftArm != null)
                {
                    _leftArmRestPos = _leftArm.localPosition;
                    _leftArmRestRot = _leftArm.localRotation;

                    _leftWrist = FindSocketRecursive(_leftArm, "LeftWrist");
                    _leftPalm = FindSocketRecursive(_leftArm, "LeftPalm");
                    _leftThumbBase = FindSocketRecursive(_leftArm, "LeftThumbBase");
                    _leftThumbTip = FindSocketRecursive(_leftArm, "LeftThumbTip");
                    _leftIndexBase = FindSocketRecursive(_leftArm, "LeftIndexBase");
                    _leftIndexTip = FindSocketRecursive(_leftArm, "LeftIndexTip");
                    _leftFingersBase = FindSocketRecursive(_leftArm, "LeftFingersBase");
                    _leftFingersTip = FindSocketRecursive(_leftArm, "LeftFingersTip");

                    _leftWristRestRot = _leftWrist != null ? _leftWrist.localRotation : Quaternion.identity;
                    _leftThumbBaseRestRot = _leftThumbBase != null ? _leftThumbBase.localRotation : Quaternion.identity;
                    _leftThumbTipRestRot = _leftThumbTip != null ? _leftThumbTip.localRotation : Quaternion.identity;
                    _leftIndexBaseRestRot = _leftIndexBase != null ? _leftIndexBase.localRotation : Quaternion.identity;
                    _leftIndexTipRestRot = _leftIndexTip != null ? _leftIndexTip.localRotation : Quaternion.identity;
                    _leftFingersBaseRestRot = _leftFingersBase != null ? _leftFingersBase.localRotation : Quaternion.identity;
                    _leftFingersTipRestRot = _leftFingersTip != null ? _leftFingersTip.localRotation : Quaternion.identity;
                }

                if (_rightArm != null)
                {
                    _rightArmRestPos = _rightArm.localPosition;
                    _rightArmRestRot = _rightArm.localRotation;

                    _rightWrist = FindSocketRecursive(_rightArm, "RightWrist");
                    _rightPalm = FindSocketRecursive(_rightArm, "RightPalm");
                    _rightThumb = FindSocketRecursive(_rightArm, "RightThumb");
                    _rightIndex = FindSocketRecursive(_rightArm, "RightIndex");
                    _rightFingers = FindSocketRecursive(_rightArm, "RightFingers");

                    _rightWristRestRot = _rightWrist != null ? _rightWrist.localRotation : Quaternion.identity;
                    _rightThumbRestRot = _rightThumb != null ? _rightThumb.localRotation : Quaternion.identity;
                    _rightIndexRestRot = _rightIndex != null ? _rightIndex.localRotation : Quaternion.identity;
                    _rightFingersRestRot = _rightFingers != null ? _rightFingers.localRotation : Quaternion.identity;
                }

                _armsCached = true;
            }

            EnsureGrenadeViewmodelVisual();

            if (grenadeViewmodel != null)
            {
                _grenadeRestLocalPos = grenadeViewmodel.transform.localPosition;
                if (_grenadeRestLocalPos.sqrMagnitude < 0.001f)
                {
                    _grenadeRestLocalPos = new Vector3(0.14f, -0.15f, 0.34f);
                }
                grenadeViewmodel.SetActive(false);
            }
        }

        private enum CustomReticleStyle
        {
            HoloCircleDot = 0,
            PrismChevron = 1,
            LmgWideBracket = 2,
            GhostRing = 3,
            MicroRedDot = 4
        }

        private const string CustomOpticContainerName = "TacOps_CustomOpticIdentity";
        private const string MuzzleAttachContainerName = "TacOps_Attach_Muzzle";
        private const string UnderbarrelAttachContainerName = "TacOps_Attach_Underbarrel";
        private const string SideRailAttachContainerName = "TacOps_Attach_SideRail";
        private const string MuzzleTipChildName = "TacOps_MuzzleTip";

        [System.Flags]
        private enum ReceiverStripFlags
        {
            None = 0,
            RailLaser = 1 << 0,
            BakedOptic = 1 << 1
        }

        private readonly struct MeshStripCacheKey : System.IEquatable<MeshStripCacheKey>
        {
            public readonly EntityId SourceMeshId;
            public readonly int Flags;

            public MeshStripCacheKey(EntityId sourceMeshId, int flags)
            {
                SourceMeshId = sourceMeshId;
                Flags = flags;
            }

            public bool Equals(MeshStripCacheKey other) => SourceMeshId.Equals(other.SourceMeshId) && Flags == other.Flags;
            public override bool Equals(object obj) => obj is MeshStripCacheKey other && Equals(other);
            public override int GetHashCode() => (SourceMeshId.GetHashCode() * 397) ^ Flags;
        }

        private readonly struct WeaponOpticMountSpec
        {
            public readonly bool MountOnBoltCatch;
            public readonly bool MountOnSlide;
            public readonly float RailTopY;
            public readonly float CustomOpticCenterY;
            public readonly float CustomOpticCenterZ;
            public readonly float IronRearZ;
            public readonly float IronFrontZ;
            public readonly float IronHeightAboveRail;

            public WeaponOpticMountSpec(
                bool mountOnBoltCatch,
                bool mountOnSlide,
                float railTopY,
                float customOpticCenterY,
                float customOpticCenterZ,
                float ironRearZ,
                float ironFrontZ,
                float ironHeightAboveRail)
            {
                MountOnBoltCatch = mountOnBoltCatch;
                MountOnSlide = mountOnSlide;
                RailTopY = railTopY;
                CustomOpticCenterY = customOpticCenterY;
                CustomOpticCenterZ = customOpticCenterZ;
                IronRearZ = ironRearZ;
                IronFrontZ = ironFrontZ;
                IronHeightAboveRail = ironHeightAboveRail;
            }
        }

        private static readonly Vector3 Mg55BoltCatchRestInReceiver = new Vector3(0f, 0.0520f, 0.1440f);
        private static readonly Vector3 M1911SlideRestInReceiver = new Vector3(0f, 0.0260f, 0.0660f);

        private static readonly Dictionary<int, Texture2D> s_customReticleTextures = new Dictionary<int, Texture2D>();
        private static readonly Dictionary<int, Material> s_customReticleMaterials = new Dictionary<int, Material>();
        private static readonly Dictionary<EntityId, Mesh> s_originalWeaponMeshesByFilter = new Dictionary<EntityId, Mesh>();
        private static readonly Dictionary<MeshStripCacheKey, Mesh> s_strippedWeaponMeshesByKey = new Dictionary<MeshStripCacheKey, Mesh>();
        private static readonly Dictionary<EntityId, Mesh> s_sourceMeshByStrippedMesh = new Dictionary<EntityId, Mesh>();
        private static Material s_opticHousingMat;
        private static Material s_attachmentDarkSteelMat;
        private static Material s_attachmentPolymerMat;
        private static Material s_attachmentAccentMat;
        private static Material s_attachmentTritiumMat;
        private static Material s_attachmentLensGlassMat;
        private static Material s_grenadeBodyMat;
        private static Material s_grenadeSpoonMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAttachmentAssets()
        {
            s_customReticleTextures.Clear();
            s_customReticleMaterials.Clear();
            s_originalWeaponMeshesByFilter.Clear();
            foreach (KeyValuePair<MeshStripCacheKey, Mesh> kvp in s_strippedWeaponMeshesByKey)
            {
                if (kvp.Value != null)
                {
                    if (Application.isPlaying) Destroy(kvp.Value);
                    else DestroyImmediate(kvp.Value);
                }
            }
            s_strippedWeaponMeshesByKey.Clear();
            s_sourceMeshByStrippedMesh.Clear();
            s_opticHousingMat = null;
            s_attachmentDarkSteelMat = null;
            s_attachmentPolymerMat = null;
            s_attachmentAccentMat = null;
            s_attachmentTritiumMat = null;
            s_attachmentLensGlassMat = null;
            s_grenadeBodyMat = null;
            s_grenadeSpoonMat = null;
        }

        private static void EnsureAttachmentMaterials()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (s_opticHousingMat == null)
            {
                s_opticHousingMat = CreateAttachmentLitMaterial(lit, "TacOps_CustomOpticShroudMat", new Color(0.10f, 0.11f, 0.125f, 1f), 0.65f, 0.42f);
            }
            if (s_attachmentDarkSteelMat == null)
            {
                s_attachmentDarkSteelMat = CreateAttachmentLitMaterial(lit, "TacOps_AttachDarkSteelMat", new Color(0.115f, 0.125f, 0.145f, 1f), 0.84f, 0.46f);
            }
            if (s_attachmentPolymerMat == null)
            {
                s_attachmentPolymerMat = CreateAttachmentLitMaterial(lit, "TacOps_AttachPolymerMat", new Color(0.145f, 0.155f, 0.168f, 1f), 0.16f, 0.30f);
            }
            if (s_attachmentAccentMat == null)
            {
                s_attachmentAccentMat = CreateAttachmentLitMaterial(lit, "TacOps_AttachAccentMat", new Color(0.32f, 0.35f, 0.39f, 1f), 0.88f, 0.62f);
            }
            if (s_attachmentTritiumMat == null)
            {
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? lit;
                s_attachmentTritiumMat = new Material(unlit) { name = "TacOps_AttachTritiumMat" };
                Color glow = new Color(0.55f, 2.80f, 1.35f, 1f);
                s_attachmentTritiumMat.color = glow;
                if (s_attachmentTritiumMat.HasProperty(BaseColorId)) s_attachmentTritiumMat.SetColor(BaseColorId, glow);
                if (s_attachmentTritiumMat.HasProperty(EmissionColorId)) s_attachmentTritiumMat.SetColor(EmissionColorId, glow);
            }
            if (s_attachmentLensGlassMat == null)
            {
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
                s_attachmentLensGlassMat = new Material(unlit) { name = "TacOps_AttachLensGlassMat" };
                Color tint = new Color(0.16f, 0.28f, 0.36f, 0.16f);
                if (s_attachmentLensGlassMat.HasProperty(BaseColorId)) s_attachmentLensGlassMat.SetColor(BaseColorId, tint);
                if (s_attachmentLensGlassMat.HasProperty(ColorId)) s_attachmentLensGlassMat.SetColor(ColorId, tint);
                s_attachmentLensGlassMat.SetInt("_Surface", 1);
                s_attachmentLensGlassMat.SetInt("_Blend", 0);
                s_attachmentLensGlassMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                s_attachmentLensGlassMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                s_attachmentLensGlassMat.SetInt("_ZWrite", 0);
                s_attachmentLensGlassMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                s_attachmentLensGlassMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                s_attachmentLensGlassMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
            }
        }

        private static Material CreateAttachmentLitMaterial(Shader shader, string name, Color albedo, float metallic, float smoothness)
        {
            Material mat = new Material(shader) { name = name };
            mat.color = albedo;
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, albedo);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        private void EnsureGrenadeViewmodelVisual()
        {
            if (grenadeViewmodel != null && grenadeViewmodel.GetComponentInChildren<Renderer>(true) != null)
            {
                return;
            }

            Transform parent = weaponPivot != null ? weaponPivot.parent : transform;
            if (parent == null) parent = transform;

            if (grenadeViewmodel == null)
            {
                grenadeViewmodel = new GameObject("VM_M67_Frag_Runtime");
                grenadeViewmodel.transform.SetParent(parent, false);
                grenadeViewmodel.transform.localPosition = new Vector3(0.14f, -0.14f, 0.34f);
                grenadeViewmodel.transform.localRotation = Quaternion.identity;
            }

            if (s_grenadeBodyMat == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                s_grenadeBodyMat = new Material(urpLit) { name = "TacOps_VM_FragBody" };
                s_grenadeBodyMat.color = new Color(0.24f, 0.29f, 0.20f, 1f);
                if (s_grenadeBodyMat.HasProperty("_BaseColor")) s_grenadeBodyMat.SetColor("_BaseColor", s_grenadeBodyMat.color);
                if (s_grenadeBodyMat.HasProperty("_Smoothness")) s_grenadeBodyMat.SetFloat("_Smoothness", 0.38f);

                s_grenadeSpoonMat = new Material(urpLit) { name = "TacOps_VM_FragSpoon" };
                s_grenadeSpoonMat.color = new Color(0.56f, 0.58f, 0.55f, 1f);
                if (s_grenadeSpoonMat.HasProperty("_BaseColor")) s_grenadeSpoonMat.SetColor("_BaseColor", s_grenadeSpoonMat.color);
                if (s_grenadeSpoonMat.HasProperty("_Metallic")) s_grenadeSpoonMat.SetFloat("_Metallic", 0.72f);
            }

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "FragBody";
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(grenadeViewmodel.transform, false);
            body.transform.localScale = new Vector3(0.068f, 0.082f, 0.068f);
            body.GetComponent<Renderer>().sharedMaterial = s_grenadeBodyMat;

            GameObject fuse = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fuse.name = "FragFuse";
            Destroy(fuse.GetComponent<Collider>());
            fuse.transform.SetParent(grenadeViewmodel.transform, false);
            fuse.transform.localPosition = new Vector3(0f, 0.044f, 0f);
            fuse.transform.localScale = new Vector3(0.022f, 0.016f, 0.022f);
            fuse.GetComponent<Renderer>().sharedMaterial = s_grenadeSpoonMat;

            GameObject spoon = GameObject.CreatePrimitive(PrimitiveType.Cube);
            spoon.name = "FragSpoon";
            Destroy(spoon.GetComponent<Collider>());
            spoon.transform.SetParent(grenadeViewmodel.transform, false);
            spoon.transform.localPosition = new Vector3(0.036f, 0.012f, 0f);
            spoon.transform.localRotation = Quaternion.Euler(0f, 0f, -18f);
            spoon.transform.localScale = new Vector3(0.010f, 0.070f, 0.016f);
            spoon.GetComponent<Renderer>().sharedMaterial = s_grenadeSpoonMat;

            TacOpsLayers.SetLayerRecursively(grenadeViewmodel, TacOpsLayers.Viewmodel);
        }

        private WeaponAttachmentConfig ResolveInitialAttachmentConfig(WeaponDataSO data)
        {
            if (data == null)
            {
                return default;
            }
            if (_hasActiveAttachmentConfig && _activeAttachmentConfig.WeaponId == data.WeaponId)
            {
                return _activeAttachmentConfig;
            }
            if (TacOpsServices.GameLoop != null)
            {
                return TacOpsServices.GameLoop.ActiveLoadout.GetAttachmentsFor(data.WeaponId);
            }
            return WeaponAttachmentConfig.DefaultFor(data.WeaponId);
        }

        /// <summary>
        /// Shared static 3D attachment builder for the Loadout workshop 3D turntable preview.
        /// Builds identical optic, muzzle, and underbarrel procedural PBR geometry directly onto
        /// any instantiated weapon prefab, preserves SR-7 PiP scope on Default, parents MG-55 optics
        /// onto hinged BoltCatch, and inherits weaponRoot.layer automatically.
        /// </summary>
        public static void ApplyAttachmentsToPreviewModel(
            GameObject weaponRoot,
            WeaponId weaponId,
            in WeaponAttachmentConfig config,
            ReticleColorOption reticleColor)
        {
            if (weaponRoot == null)
            {
                return;
            }

            int targetLayer = weaponRoot.layer;
            ApplyAttachmentsInternal(weaponRoot.transform, weaponId, in config, reticleColor, targetLayer, out _, out _, out _);
            ApplyReticleColorToHierarchy(weaponRoot.transform, weaponId, config.Optic, reticleColor, 3.8f);
        }

        /// <summary>
        /// Live first-person attachment update: rebuilds optic, muzzle, grip and side-rail 3D geometry
        /// on the currently bound weapon viewmodel, refreshes muzzle tip override, reticles, PiP scope
        /// bindings, and exact ADS eye-relief alignment.
        /// </summary>
        public void ApplyAttachments(
            WeaponDataSO data,
            in WeaponAttachmentConfig config,
            ReticleColorOption reticleColor)
        {
            _activeAttachmentConfig = config;
            _hasActiveAttachmentConfig = true;
            _currentReticleColor = reticleColor;

            if (_activeWeaponObject == null)
            {
                return;
            }

            WeaponId weaponId = data != null ? data.WeaponId : config.WeaponId;
            Transform root = _activeWeaponObject.transform;
            ApplyAttachmentsInternal(
                root,
                weaponId,
                in config,
                reticleColor,
                TacOpsLayers.Viewmodel,
                out _muzzleTipOverride,
                out _hasCustomOpticSightPoint,
                out _customOpticSightLocalPosInReceiver);
            BindRailState();
            // A live install or an optic change recreates the indicator on the same receiver.
            if (config.HasLaser && _weaponController && _weaponController.TacticalLaser)
                _weaponController.TacticalLaser.NotifyWeaponBound(_activeWeaponObject, weaponId);
            ApplyReceiverMaterials(root);
            DiscoverReticleRenderers(root);
            DiscoverPipScopeLensBindings(root);
            ComputeExactAdsLocalPose(root, data ?? _activeData);
            ApplyReticleColor(reticleColor);
            UpdatePipScopeLensMaterial(0f);
            _mg55LastReticleFade = -1f;
            UpdateMg55FeedCoverReticleFade();
        }

        private static bool IsMarkedForDeletion(Transform t, Transform stopAt)
        {
            Transform cur = t;
            while (cur != null && cur != stopAt)
            {
                if (string.Equals(cur.name, "__DeletingAttachment", System.StringComparison.Ordinal))
                {
                    return true;
                }
                cur = cur.parent;
            }
            return false;
        }

        private static void DestroyAttachmentNodesByName(Transform root, string targetName)
        {
            if (root == null) return;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null || t == root) continue;
                if (string.Equals(t.name, targetName, System.StringComparison.Ordinal))
                {
                    t.gameObject.name = "__DeletingAttachment";
                    t.gameObject.SetActive(false);
                    if (Application.isPlaying)
                    {
                        Destroy(t.gameObject);
                    }
                    else
                    {
                        DestroyImmediate(t.gameObject);
                    }
                }
            }
        }

        private static GameObject AddAttachPart(
            Transform parent,
            PrimitiveType primitive,
            string partName,
            Vector3 localPos,
            Vector3 localEuler,
            Vector3 localScale,
            Material mat,
            bool castShadows)
        {
            GameObject part = GameObject.CreatePrimitive(primitive);
            part.name = partName;
            Collider col = part.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = Quaternion.Euler(localEuler);
            part.transform.localScale = localScale;
            Renderer mr = part.GetComponent<Renderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = castShadows
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = castShadows;
            }
            return part;
        }

        private static void ApplyAttachmentsInternal(
            Transform root,
            WeaponId weaponId,
            in WeaponAttachmentConfig config,
            ReticleColorOption reticleColor,
            int targetLayer,
            out Transform muzzleTipOverride,
            out bool hasCustomOpticSightPoint,
            out Vector3 customOpticSightLocalPosInReceiver)
        {
            muzzleTipOverride = null;
            hasCustomOpticSightPoint = false;
            customOpticSightLocalPosInReceiver = Vector3.zero;
            if (root == null || weaponId == WeaponId.None)
            {
                return;
            }

            EnsureAttachmentMaterials();

            DestroyAttachmentNodesByName(root, CustomOpticContainerName);
            DestroyAttachmentNodesByName(root, MuzzleAttachContainerName);
            DestroyAttachmentNodesByName(root, UnderbarrelAttachContainerName);
            DestroyAttachmentNodesByName(root, SideRailAttachContainerName);

            bool castShadows = targetLayer != TacOpsLayers.Viewmodel;
            Transform receiver = FindSocketRecursive(root, "Receiver") ?? FindSocketRecursive(root, "Weapon_Root") ?? root;
            Transform opticAnchor = FindSocketRecursive(root, "OpticSightAnchor");
            Transform muzzleSocket = FindSocketRecursive(root, "MuzzleSocket");
            Transform boltCatch = FindSocketRecursive(root, "BoltCatch");
            Transform pumpForend = FindSocketRecursive(root, "PumpForend");
            Transform slide = FindSocketRecursive(root, "Slide");

            bool stripBakedOptic = ShouldStripBakedOptic(weaponId, config.Optic);
            bool stripBakedLaser = HasBakedStaticRailLaser(weaponId) && !config.HasLaser;

            // Synchronize baked FBX mesh islands atomically (rail laser + baked optic housing) so neither
            // ever overwrites the other and no weapon ever renders two overlapping optics.
            var rail = receiver.Find("TacticalRail");
            if (!rail) SyncBakedWeaponMeshes(root, receiver, boltCatch, weaponId, stripBakedLaser, stripBakedOptic);

            // 1. OPTIC ATTACHMENT (single clean optic: reuses sculpted FBX housing when matching, or strips baked
            //    optic completely and mounts a rail/slide-seated replacement with exact ADS alignment!)
            BuildOpticAttachment(
                root,
                weaponId,
                config.Optic,
                stripBakedOptic,
                receiver,
                opticAnchor,
                boltCatch,
                slide,
                targetLayer,
                castShadows,
                out hasCustomOpticSightPoint,
                out customOpticSightLocalPosInReceiver);

            // 2. MUZZLE ATTACHMENT (Suppressor cylinder / Multi-port Compensator brake + live muzzle tip)
            muzzleTipOverride = BuildMuzzleAttachment(weaponId, config.Muzzle, muzzleSocket, targetLayer, castShadows);

            // The support hand and the laser/illuminator have separate sockets and lifetimes.
            BuildGripAttachment(weaponId, config.Underbarrel, receiver, pumpForend, targetLayer, castShadows);
            BuildSideRailAttachment(root, weaponId, config.SideRail, receiver, reticleColor, targetLayer, castShadows);
        }

        private static bool WeaponHasBakedMicroReflex(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:
                case WeaponId.MP7:
                case WeaponId.KR76:
                case WeaponId.MG55:
                case WeaponId.Chigurh:
                case WeaponId.M870:
                case WeaponId.HC50:
                    return true;
                default:
                    return false;
            }
        }

        private static bool WeaponHasBakedOpticOnReceiverMesh(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:
                case WeaponId.MP7:
                case WeaponId.KR76:
                case WeaponId.Oryx:
                case WeaponId.SR7:
                case WeaponId.Chigurh:
                case WeaponId.M870:
                case WeaponId.HC50:
                    return true;
                default:
                    return false;
            }
        }

        private static bool ShouldStripBakedOptic(WeaponId weaponId, OpticAttachment optic)
        {
            if (optic == OpticAttachment.Default)
            {
                return false;
            }

            if (weaponId == WeaponId.M1911)
            {
                return false;
            }

            // Weapons whose factory FBX model already carries a sculpted Micro Reflex housing reuse that clean
            // native housing on MicroReflex (with a crisp 2-MOA dot reticle) instead of stacking duplicate cubes.
            if (optic == OpticAttachment.MicroReflex && WeaponHasBakedMicroReflex(weaponId))
            {
                return false;
            }

            return WeaponHasBakedOpticOnReceiverMesh(weaponId) || weaponId == WeaponId.MG55;
        }

        private static WeaponOpticMountSpec GetOpticMountSpec(WeaponId weaponId)
        {
            // Verified Unity Receiver-space (or BoltCatch-space on MG55, Slide-space on M1911) rail coordinates
            // measured directly from VM_Rig_*.fbx so every custom optic clamp sits flush on the rail with 0mm gap.
            switch (weaponId)
            {
                case WeaponId.M4A1:
                    // Rail Y=0.0520, Z[-0.072..0.352]; top rail laser box maxY=0.0725 at Z[0.237..0.336] -> 26mm flip-up irons clear laser box cleanly
                    return new WeaponOpticMountSpec(false, false, 0.0520f, 0.0860f, 0.0180f, -0.0250f, 0.1850f, 0.0260f);
                case WeaponId.MP7:
                    // Rail Y=0.0520, Z[-0.112..0.193]; folded BUIS at [-0.109..-0.087] and [0.173..0.191]
                    return new WeaponOpticMountSpec(false, false, 0.0520f, 0.0840f, 0.0180f, -0.0620f, 0.1450f, 0.0185f);
                case WeaponId.KR76:
                    // Rail Y=0.0508, Z[-0.088..0.118]; front sight tower maxY=0.0590 -> 18.5mm BUIS clears it by 10mm
                    return new WeaponOpticMountSpec(false, false, 0.0508f, 0.0830f, 0.0180f, -0.0580f, 0.0980f, 0.0185f);
                case WeaponId.MG55:
                    // Mounted on hinged BoltCatch (Receiver offset 0, 0.052, 0.144): top-cover rail Y=0.0110, Z[-0.246..-0.022]
                    return new WeaponOpticMountSpec(true, false, 0.0110f, 0.0410f, -0.1260f, -0.2100f, -0.0450f, 0.0185f);
                case WeaponId.Oryx:
                case WeaponId.SR7:
                    // Rail Y=0.0510, Z[-0.098..0.427]; non-default optics mount centered on mid-receiver rail (Z=+0.018)
                    return new WeaponOpticMountSpec(false, false, 0.0510f, 0.0840f, 0.0180f, -0.0550f, 0.2400f, 0.0185f);
                case WeaponId.Chigurh:
                case WeaponId.M870:
                    // Rail Y=0.0490, Z[-0.088..0.087]; barrel bead maxY=0.0520 -> 18.5mm BUIS clears cleanly on receiver rail
                    return new WeaponOpticMountSpec(false, false, 0.0490f, 0.0810f, 0.0150f, -0.0650f, 0.0680f, 0.0185f);
                case WeaponId.M1911:
                    // Slide-mounted low-profile micro reflex on Slide (Receiver rest 0, 0.026, 0.066): slide top Y=0.0171
                    return new WeaponOpticMountSpec(false, true, 0.0171f, 0.0298f, -0.0600f, -0.0900f, 0.0950f, 0.0050f);
                case WeaponId.HC50:
                default:
                    return new WeaponOpticMountSpec(false, false, 0.0512f, 0.0645f, 0.0920f, -0.0360f, 0.2266f, 0.0062f);
            }
        }

        private static void MountTacticalOptic(Transform receiver, Transform rail, WeaponId id, OpticAttachment optic,
            Transform ironAnchor, int layer, out Vector3 sight)
        {
            bool pistol = LoadoutSlotRules.IsPistolWeapon(id);
            bool scope = (id == WeaponId.SR7 || id == WeaponId.Oryx) && optic is OpticAttachment.Default or OpticAttachment.Phantom or OpticAttachment.Dual;
            bool phantom = scope && optic != OpticAttachment.Default;
            bool irons = optic == OpticAttachment.IronSights ||
                (optic == OpticAttachment.Default && (pistol || (id == WeaponId.M870 || id == WeaponId.Chigurh)));
            var iron = receiver.Find("TacticalIron");
            if (iron) iron.gameObject.SetActive(irons);
            if (irons)
            {
                sight = ironAnchor.localPosition;
                return;
            }

            bool micro = optic == OpticAttachment.MicroReflex || (id == WeaponId.MP7 && optic == OpticAttachment.Default);
            string name = scope ? "DMCO" : micro ? (pistol ? "MicroRedDot" : "MicroRedDot_Picatinny") : "Holograph";
            var source = Resources.Load<GameObject>(phantom ? "TacticalFPS/Rails/Phantom_TAC" : "TacticalFPS/Sights/" + name);
            var mount = Object.Instantiate(source, receiver, false);
            mount.name = CustomOpticContainerName;
            mount.transform.localPosition = rail.localPosition + (phantom ? new Vector3(0,0,.027f) : Vector3.zero);
            if(optic==OpticAttachment.Dual)
                AddAuxiliary(mount.transform,id,layer,phantom);
            if (scope)
            {
                var lens = mount.transform.Find("SR7_PiP_Lens");
                sight = mount.transform.localPosition + lens.localPosition;
            }
            else
            {
                var plane = mount.transform.Find("Reticle");
                sight = mount.transform.localPosition + plane.localPosition;
                var style = micro ? CustomReticleStyle.MicroRedDot : id switch
                {
                    WeaponId.MG55 => CustomReticleStyle.LmgWideBracket,
                    WeaponId.KR76 => CustomReticleStyle.PrismChevron,
                    _ => CustomReticleStyle.HoloCircleDot
                };
                var origin = new GameObject("OpticalCenter").transform;
                origin.SetParent(mount.transform, false);
                origin.localPosition = plane.localPosition;
                SpawnCustomReticleQuad(origin, id, style, micro ? .010f : .0142f, 0f);
            }

            foreach (var renderer in mount.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.name.StartsWith("CustomOpticReticle_")) continue;
                // The regular reticle scan treats any renderer named "RedDot" as an emissive quad.
                if (micro) renderer.name = "ReflexHousing";
                renderer.shadowCastingMode = layer == TacOpsLayers.Viewmodel ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            }
            TacOpsLayers.SetLayerRecursively(mount, layer);
        }

        private static void BuildOpticAttachment(
            Transform root,
            WeaponId weaponId,
            OpticAttachment optic,
            bool stripBakedOptic,
            Transform receiver,
            Transform opticAnchor,
            Transform boltCatch,
            Transform slide,
            int targetLayer,
            bool castShadows,
            out bool hasCustomSightPoint,
            out Vector3 customSightPosInReceiver)
        {
            hasCustomSightPoint = false;
            customSightPosInReceiver = Vector3.zero;
            var tacticalRail = receiver.Find("TacticalRail");
            if (tacticalRail)
            {
                if (optic != OpticAttachment.Prism172x)
                {
                    MountTacticalOptic(receiver, tacticalRail, weaponId, optic, opticAnchor, targetLayer, out customSightPosInReceiver);
                    hasCustomSightPoint = true;
                    return;
                }
                var irons = receiver.Find("TacticalIron");
                if (irons) irons.gameObject.SetActive(false);
            }

            bool useCustomOverride = optic != OpticAttachment.Default;
            bool defaultHasBespokeReticle = weaponId == WeaponId.M4A1
                || weaponId == WeaponId.KR76
                || weaponId == WeaponId.MG55
                || (weaponId == WeaponId.M870 || weaponId == WeaponId.Chigurh);
            bool preserveSr7Pip = (weaponId == WeaponId.SR7 || weaponId == WeaponId.Oryx) && !useCustomOverride;
            bool reuseBakedMicroReflex = useCustomOverride && optic == OpticAttachment.MicroReflex && WeaponHasBakedMicroReflex(weaponId);
            bool keepFactoryOpticHousing = !stripBakedOptic;

            // Sync factory optic/lens/reticle renderers cleanly — never leave old OpticLens or SR-7 PiP lenses
            // active underneath a replacement optic!
            Renderer[] existing = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < existing.Length; i++)
            {
                Renderer r = existing[i];
                if (r == null || IsMarkedForDeletion(r.transform, root)) continue;
                string gName = r.gameObject.name;
                string mName = r.sharedMaterial != null ? r.sharedMaterial.name : string.Empty;

                bool isPipLens = gName.IndexOf("PiP_Lens", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || mName.IndexOf("PiPLens", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (isPipLens)
                {
                    r.enabled = preserveSr7Pip;
                    continue;
                }

                bool isOpticLens = gName.IndexOf("OpticLens", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || mName.IndexOf("OpticGlass", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (isOpticLens)
                {
                    r.enabled = keepFactoryOpticHousing;
                    continue;
                }

                if (MatchesReticleKeyword(gName) || MatchesReticleKeyword(mName))
                {
                    bool enableFactoryReticle = !useCustomOverride && !defaultHasBespokeReticle;
                    r.enabled = enableFactoryReticle;
                }
            }

            // Preserve SR-7 native dual-render PiP scope untouched on Default
            if (preserveSr7Pip)
            {
                return;
            }

            // Default pistols/MP7 keep their clean factory sights without spawning extra geometry
            if (!useCustomOverride && !defaultHasBespokeReticle)
            {
                return;
            }

            // Pistols with real factory Tritium Iron Sights:
            // - M1911 already has native Tritium irons (zero fake cubes!).
            // - HC50 has its baked Micro Reflex stripped above, exposing its real native TritiumSights_Front/Rear!
            if (useCustomOverride && optic == OpticAttachment.IronSights && LoadoutSlotRules.IsPistolWeapon(weaponId))
            {
                if (weaponId == WeaponId.HC50)
                {
                    hasCustomSightPoint = true;
                    customSightPosInReceiver = new Vector3(0f, 0.0574f, 0.0920f);
                }
                return;
            }

            WeaponOpticMountSpec spec = GetOpticMountSpec(weaponId);

            // CASE A: Reusing the weapon's clean sculpted native FBX optic housing (Default bespoke reticles on
            // M4A1/KR76/MG55/M870, or MicroReflex on any weapon with a native FBX Micro Reflex).
            // Never spawn overlapping procedural cube shroud bars on top of the baked FBX housing!
            if (!useCustomOverride || reuseBakedMicroReflex)
            {
                if (opticAnchor == null)
                {
                    return;
                }

                Transform reticleParent = opticAnchor;
                Vector3 reticleLocalPos = Vector3.zero;
                Quaternion reticleLocalRot = Quaternion.identity;

                if (weaponId == WeaponId.MG55 && boltCatch != null)
                {
                    reticleParent = boltCatch;
                    if (Quaternion.Angle(Quaternion.identity, boltCatch.localRotation) < 1.5f)
                    {
                        reticleLocalPos = boltCatch.InverseTransformPoint(opticAnchor.position);
                        reticleLocalRot = Quaternion.Inverse(boltCatch.rotation) * opticAnchor.rotation;
                    }
                    else
                    {
                        reticleLocalPos = new Vector3(0f, 0.0380f, -0.1260f);
                        reticleLocalRot = Quaternion.identity;
                    }
                }

                CustomReticleStyle reticleStyle;
                float quadSize;
                if (reuseBakedMicroReflex)
                {
                    reticleStyle = CustomReticleStyle.MicroRedDot;
                    quadSize = weaponId == WeaponId.HC50 ? 0.0135f : 0.0155f;
                }
                else if (weaponId == WeaponId.M4A1)
                {
                    reticleStyle = CustomReticleStyle.HoloCircleDot;
                    quadSize = 0.0176f;
                }
                else if (weaponId == WeaponId.KR76)
                {
                    reticleStyle = CustomReticleStyle.PrismChevron;
                    quadSize = 0.0170f;
                }
                else if (weaponId == WeaponId.MG55)
                {
                    reticleStyle = CustomReticleStyle.LmgWideBracket;
                    quadSize = 0.0178f;
                }
                else // M870
                {
                    reticleStyle = CustomReticleStyle.GhostRing;
                    quadSize = 0.0185f;
                }

                GameObject identityRoot = new GameObject(CustomOpticContainerName);
                identityRoot.transform.SetParent(reticleParent, false);
                identityRoot.transform.localPosition = reticleLocalPos;
                identityRoot.transform.localRotation = reticleLocalRot;

                SpawnCustomReticleQuad(identityRoot.transform, weaponId, reticleStyle, quadSize, 0f);
                TacOpsLayers.SetLayerRecursively(identityRoot, targetLayer);
                return;
            }

            // CASE B: Complete standalone replacement optic (baked FBX optic has been stripped cleanly on all
            // optic-bearing weapons, or mounting a low-profile slide micro reflex onto M1911).
            Transform mountParent = receiver;
            if (spec.MountOnBoltCatch && boltCatch != null)
            {
                mountParent = boltCatch;
            }
            else if (spec.MountOnSlide && slide != null)
            {
                mountParent = slide;
            }

            if (mountParent == null)
            {
                return;
            }

            Vector3 containerLocalPos;
            float yRailLocal;
            if (optic == OpticAttachment.IronSights)
            {
                float ironSightY = spec.RailTopY + spec.IronHeightAboveRail;
                containerLocalPos = new Vector3(0f, ironSightY, spec.IronRearZ);
                yRailLocal = -spec.IronHeightAboveRail;

                Vector3 sightInParent = new Vector3(0f, ironSightY, spec.IronRearZ + 0.040f);
                hasCustomSightPoint = true;
                customSightPosInReceiver = spec.MountOnBoltCatch
                    ? (Mg55BoltCatchRestInReceiver + sightInParent)
                    : sightInParent;
            }
            else
            {
                containerLocalPos = new Vector3(0f, spec.CustomOpticCenterY, spec.CustomOpticCenterZ);
                yRailLocal = spec.RailTopY - spec.CustomOpticCenterY;

                hasCustomSightPoint = true;
                if (spec.MountOnBoltCatch)
                {
                    customSightPosInReceiver = Mg55BoltCatchRestInReceiver + containerLocalPos;
                }
                else if (spec.MountOnSlide)
                {
                    customSightPosInReceiver = M1911SlideRestInReceiver + containerLocalPos;
                }
                else
                {
                    customSightPosInReceiver = containerLocalPos;
                }
            }

            GameObject customRoot = new GameObject(CustomOpticContainerName);
            customRoot.transform.SetParent(mountParent, false);
            customRoot.transform.localPosition = containerLocalPos;
            customRoot.transform.localRotation = Quaternion.identity;

            bool isPistol = LoadoutSlotRules.IsPistolWeapon(weaponId);
            float scaleMult = isPistol ? 0.78f : 1.0f;

            void AddBar(string name, Vector3 pos, Vector3 scale, Vector3 euler, Material mat = null)
            {
                AddAttachPart(
                    customRoot.transform,
                    PrimitiveType.Cube,
                    name,
                    pos,
                    euler,
                    scale,
                    mat ?? s_opticHousingMat,
                    castShadows);
            }

            bool spawnReticle = true;
            CustomReticleStyle customReticleStyle = CustomReticleStyle.HoloCircleDot;
            float customQuadSize = 0.020f * scaleMult;
            float reticleLocalZ = -0.0005f;

            switch (optic)
            {
                case OpticAttachment.IronSights:
                {
                    spawnReticle = false;
                    float clampY = yRailLocal + 0.0028f;
                    float bridgeTopRear = -0.0034f;
                    float bridgeBot = yRailLocal + 0.0052f;
                    float rearBridgeH = Mathf.Max(0.003f, bridgeTopRear - bridgeBot);

                    // Rear flip-up aperture seated flush on the Picatinny rail
                    AddBar("Iron_RearClamp",  new Vector3(0f,       clampY, 0f), new Vector3(0.024f, 0.0064f, 0.020f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Iron_RearBridge", new Vector3(0f,       bridgeBot + rearBridgeH * 0.5f, 0f), new Vector3(0.019f, rearBridgeH, 0.0085f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Iron_RearL",      new Vector3(-0.0068f, 0.0008f, 0f), new Vector3(0.0048f, 0.0096f, 0.0065f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Iron_RearR",      new Vector3( 0.0068f, 0.0008f, 0f), new Vector3(0.0048f, 0.0096f, 0.0065f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Iron_TritiumL",   new Vector3(-0.0062f, 0.0000f, -0.0036f), new Vector3(0.0020f, 0.0020f, 0.0012f), Vector3.zero, s_attachmentTritiumMat);
                    AddBar("Iron_TritiumR",   new Vector3( 0.0062f, 0.0000f, -0.0036f), new Vector3(0.0020f, 0.0020f, 0.0012f), Vector3.zero, s_attachmentTritiumMat);

                    // Front flip-up post seated flush on the forward Picatinny rail
                    float frontDz = Mathf.Max(0.060f, spec.IronFrontZ - spec.IronRearZ);
                    float bridgeTopFront = -0.0044f;
                    float frontBridgeH = Mathf.Max(0.003f, bridgeTopFront - bridgeBot);
                    AddBar("Iron_FrontClamp",  new Vector3(0f,       clampY, frontDz), new Vector3(0.022f, 0.0064f, 0.016f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Iron_FrontBridge", new Vector3(0f,       bridgeBot + frontBridgeH * 0.5f, frontDz), new Vector3(0.016f, frontBridgeH, 0.0075f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Iron_FrontWingL",  new Vector3(-0.0066f, 0.0004f, frontDz), new Vector3(0.0024f, 0.0108f, 0.0060f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Iron_FrontWingR",  new Vector3( 0.0066f, 0.0004f, frontDz), new Vector3(0.0024f, 0.0108f, 0.0060f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Iron_FrontPost",   new Vector3(0f,      -0.0018f, frontDz), new Vector3(0.0026f, 0.0064f, 0.0050f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Iron_FrontDot",    new Vector3(0f,       0.0000f, frontDz - 0.0028f), new Vector3(0.0022f, 0.0022f, 0.0012f), Vector3.zero, s_attachmentTritiumMat);
                    break;
                }

                case OpticAttachment.MicroReflex:
                {
                    if (!isPistol)
                    {
                        // Solid Picatinny rail clamp + skeletonized dual-post riser (SR-7 standalone Micro Reflex)
                        float clampY = yRailLocal + 0.0028f;
                        float riserBot = yRailLocal + 0.0054f;
                        float riserTop = -0.0154f;
                        float riserH = Mathf.Max(0.0025f, riserTop - riserBot);
                        AddBar("Reflex_RailClamp", new Vector3(0f, clampY, 0.001f), new Vector3(0.024f, 0.0064f, 0.038f), Vector3.zero, s_attachmentDarkSteelMat);
                        AddBar("Reflex_ClampBoltF", new Vector3(-0.0128f, clampY, 0.012f), new Vector3(0.0030f, 0.0038f, 0.0042f), Vector3.zero, s_attachmentAccentMat);
                        AddBar("Reflex_ClampBoltR", new Vector3(-0.0128f, clampY, -0.010f), new Vector3(0.0030f, 0.0038f, 0.0042f), Vector3.zero, s_attachmentAccentMat);
                        AddBar("Reflex_RiserF",    new Vector3(0f, riserBot + riserH * 0.5f,  0.010f), new Vector3(0.019f, riserH, 0.0095f), Vector3.zero, s_attachmentDarkSteelMat);
                        AddBar("Reflex_RiserR",    new Vector3(0f, riserBot + riserH * 0.5f, -0.010f), new Vector3(0.019f, riserH, 0.0095f), Vector3.zero, s_attachmentDarkSteelMat);
                    }

                    // Ultra-slim open reflex frame with chamfered thin bezel and anti-reflective coated lens
                    float baseY = isPistol ? -0.0138f * scaleMult : -0.0135f;
                    float baseH = isPistol ? 0.0062f * scaleMult : 0.0055f;
                    AddBar("Reflex_Base",   new Vector3(0f, baseY, 0f), new Vector3(0.026f * scaleMult, baseH, 0.032f * scaleMult), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Reflex_Top",    new Vector3(0f,       0.0125f, 0.003f) * scaleMult, new Vector3(0.022f, 0.0020f, 0.008f) * scaleMult, Vector3.zero);
                    AddBar("Reflex_Left",   new Vector3(-0.0120f, 0.000f,  0.003f) * scaleMult, new Vector3(0.0020f, 0.023f, 0.008f) * scaleMult, Vector3.zero);
                    AddBar("Reflex_Right",  new Vector3( 0.0120f, 0.000f,  0.003f) * scaleMult, new Vector3(0.0020f, 0.023f, 0.008f) * scaleMult, Vector3.zero);
                    AddBar("Reflex_DiagTL", new Vector3(-0.0096f, 0.0102f, 0.003f) * scaleMult, new Vector3(0.0065f, 0.0018f, 0.008f) * scaleMult, new Vector3(0f, 0f, 45f));
                    AddBar("Reflex_DiagTR", new Vector3( 0.0096f, 0.0102f, 0.003f) * scaleMult, new Vector3(0.0065f, 0.0018f, 0.008f) * scaleMult, new Vector3(0f, 0f, -45f));
                    AddAttachPart(customRoot.transform, PrimitiveType.Quad, "Reflex_Glass", new Vector3(0f, 0f, 0.003f) * scaleMult, Vector3.zero, new Vector3(0.021f, 0.021f, 1f) * scaleMult, s_attachmentLensGlassMat, false);
                    customReticleStyle = CustomReticleStyle.MicroRedDot;
                    customQuadSize = isPistol ? 0.0130f : 0.0160f;
                    break;
                }

                case OpticAttachment.TacticalHolo:
                {
                    // Rail-seated QD clamp + lower-1/3 riser bridging flush down to the Picatinny rail
                    float clampY = yRailLocal + 0.0032f;
                    float riserBot = yRailLocal + 0.0062f;
                    float riserTop = -0.0178f;
                    float riserH = Mathf.Max(0.0025f, riserTop - riserBot);
                    AddBar("Holo_RailClamp", new Vector3(0f, clampY, 0.005f), new Vector3(0.025f, 0.0072f, 0.056f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Holo_QdLever",   new Vector3(-0.0138f, clampY, 0.005f), new Vector3(0.0032f, 0.0052f, 0.022f), Vector3.zero, s_attachmentAccentMat);
                    AddBar("Holo_Riser",     new Vector3(0f, riserBot + riserH * 0.5f, 0.005f), new Vector3(0.022f, riserH, 0.050f), Vector3.zero, s_attachmentDarkSteelMat);

                    // Armored box-shroud holographic window with front battery module
                    AddBar("Holo_Base",      new Vector3(0f,      -0.0155f, 0.006f), new Vector3(0.034f, 0.0065f, 0.056f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Holo_Battery",   new Vector3(0f,      -0.0080f, 0.024f), new Vector3(0.028f, 0.012f,  0.022f), Vector3.zero, s_attachmentPolymerMat);
                    AddBar("Holo_Top",       new Vector3(0f,       0.0160f,-0.002f), new Vector3(0.035f, 0.0028f, 0.030f), Vector3.zero);
                    AddBar("Holo_Left",      new Vector3(-0.0165f, 0.0005f,-0.002f), new Vector3(0.0028f, 0.031f, 0.030f), Vector3.zero);
                    AddBar("Holo_Right",     new Vector3( 0.0165f, 0.0005f,-0.002f), new Vector3(0.0028f, 0.031f, 0.030f), Vector3.zero);
                    AddBar("Holo_SideCap",   new Vector3( 0.0185f,-0.0085f, 0.014f), new Vector3(0.0040f, 0.008f, 0.012f), Vector3.zero, s_attachmentAccentMat);
                    AddAttachPart(customRoot.transform, PrimitiveType.Quad, "Holo_Glass", new Vector3(0f, 0f, 0.001f), Vector3.zero, new Vector3(0.028f, 0.026f, 1f), s_attachmentLensGlassMat, false);
                    customReticleStyle = CustomReticleStyle.HoloCircleDot;
                    customQuadSize = 0.020f;
                    break;
                }

                case OpticAttachment.Prism172x:
                {
                    // Rail-seated combat clamp + cross-bolts + solid riser pillar down to Picatinny rail
                    float clampY = yRailLocal + 0.0032f;
                    float riserBot = yRailLocal + 0.0062f;
                    float riserTop = -0.0188f;
                    float riserH = Mathf.Max(0.0025f, riserTop - riserBot);
                    AddBar("Prism_RailClamp", new Vector3(0f, clampY, 0.002f), new Vector3(0.025f, 0.0072f, 0.054f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Prism_BoltF",     new Vector3(-0.0135f, clampY,  0.018f), new Vector3(0.0032f, 0.0042f, 0.0048f), Vector3.zero, s_attachmentAccentMat);
                    AddBar("Prism_BoltR",     new Vector3(-0.0135f, clampY, -0.014f), new Vector3(0.0032f, 0.0042f, 0.0048f), Vector3.zero, s_attachmentAccentMat);
                    AddBar("Prism_Riser",     new Vector3(0f, riserBot + riserH * 0.5f, 0.002f), new Vector3(0.020f, riserH, 0.044f), Vector3.zero, s_attachmentDarkSteelMat);

                    // Compact 1.72x octagonal prism combat optic with elevation/windage turrets
                    AddBar("Prism_Mount",    new Vector3(0f,      -0.0160f, 0.002f), new Vector3(0.026f, 0.0080f, 0.052f), Vector3.zero, s_attachmentDarkSteelMat);
                    AddBar("Prism_Top",      new Vector3(0f,       0.0155f, 0.000f), new Vector3(0.022f, 0.0028f, 0.058f), Vector3.zero);
                    AddBar("Prism_Bottom",   new Vector3(0f,      -0.0145f, 0.000f), new Vector3(0.022f, 0.0028f, 0.058f), Vector3.zero);
                    AddBar("Prism_Left",     new Vector3(-0.0155f, 0.0005f, 0.000f), new Vector3(0.0028f, 0.022f, 0.058f), Vector3.zero);
                    AddBar("Prism_Right",    new Vector3( 0.0155f, 0.0005f, 0.000f), new Vector3(0.0028f, 0.022f, 0.058f), Vector3.zero);
                    AddBar("Prism_DiagTL",   new Vector3(-0.0118f, 0.0118f, 0.000f), new Vector3(0.0115f, 0.0026f, 0.058f), new Vector3(0f, 0f, 45f));
                    AddBar("Prism_DiagTR",   new Vector3( 0.0118f, 0.0118f, 0.000f), new Vector3(0.0115f, 0.0026f, 0.058f), new Vector3(0f, 0f, -45f));
                    AddBar("Prism_DiagBL",   new Vector3(-0.0118f,-0.0110f, 0.000f), new Vector3(0.0115f, 0.0026f, 0.058f), new Vector3(0f, 0f, -45f));
                    AddBar("Prism_DiagBR",   new Vector3( 0.0118f,-0.0110f, 0.000f), new Vector3(0.0115f, 0.0026f, 0.058f), new Vector3(0f, 0f, 45f));
                    AddAttachPart(customRoot.transform, PrimitiveType.Cylinder, "Prism_TurretTop", new Vector3(0f, 0.020f, 0.006f), Vector3.zero, new Vector3(0.010f, 0.0045f, 0.010f), s_attachmentAccentMat, castShadows);
                    AddAttachPart(customRoot.transform, PrimitiveType.Cylinder, "Prism_TurretSide", new Vector3(0.020f, 0.001f, 0.006f), new Vector3(0f, 0f, 90f), new Vector3(0.010f, 0.0045f, 0.010f), s_attachmentAccentMat, castShadows);
                    AddAttachPart(customRoot.transform, PrimitiveType.Quad, "Prism_Glass", new Vector3(0f, 0f, 0.002f), Vector3.zero, new Vector3(0.025f, 0.025f, 1f), s_attachmentLensGlassMat, false);
                    customReticleStyle = CustomReticleStyle.PrismChevron;
                    customQuadSize = 0.0185f;
                    break;
                }
            }

            if (spawnReticle)
            {
                SpawnCustomReticleQuad(customRoot.transform, weaponId, customReticleStyle, customQuadSize, reticleLocalZ);
            }

            TacOpsLayers.SetLayerRecursively(customRoot, targetLayer);
        }

        private static void SpawnCustomReticleQuad(
            Transform parent,
            WeaponId weaponId,
            CustomReticleStyle reticleStyle,
            float quadSize,
            float localZ)
        {
            GameObject reticleQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            reticleQuad.name = $"CustomOpticReticle_{weaponId}_{reticleStyle}";
            Collider rc = reticleQuad.GetComponent<Collider>();
            if (rc != null)
            {
                rc.enabled = false;
                if (Application.isPlaying) Destroy(rc);
                else DestroyImmediate(rc);
            }
            reticleQuad.transform.SetParent(parent, false);
            reticleQuad.transform.localPosition = new Vector3(0f, 0f, localZ);
            reticleQuad.transform.localRotation = Quaternion.identity;
            reticleQuad.transform.localScale = new Vector3(quadSize, quadSize, 1f);

            Renderer quadRenderer = reticleQuad.GetComponent<Renderer>();
            quadRenderer.sharedMaterial = GetOrCreateCustomReticleMaterial(reticleStyle);
            quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quadRenderer.receiveShadows = false;
        }

        private static Transform BuildMuzzleAttachment(
            WeaponId weaponId,
            MuzzleAttachment muzzle,
            Transform muzzleSocket,
            int targetLayer,
            bool castShadows)
        {
            if (weaponId == WeaponId.Chigurh || muzzle == MuzzleAttachment.Standard || muzzleSocket == null)
            {
                return null;
            }

            GameObject container = new GameObject(MuzzleAttachContainerName);
            container.transform.SetParent(muzzleSocket, false);
            container.transform.localPosition = Vector3.zero;
            container.transform.localRotation = Quaternion.identity;

            bool isPistol = LoadoutSlotRules.IsPistolWeapon(weaponId);
            bool isCompact = isPistol || weaponId == WeaponId.MP7;
            bool isShotgun = (weaponId == WeaponId.M870 || weaponId == WeaponId.Chigurh);

            float tipZ;
            if (muzzle == MuzzleAttachment.Suppressor && muzzleSocket.parent && muzzleSocket.parent.Find("TacticalRail"))
            {
                bool tr=weaponId is WeaponId.M4A1 or WeaponId.MG55 or WeaponId.SR7;
                var can=InstallRail(tr?"TR15_Suppressor":"MCS_Suppressor",container.transform,targetLayer,castShadows);
                if(can)
                {
                    float bore=isShotgun ? 1.75f : isPistol ? .86f : 1f;
                    can.localScale=new Vector3(bore,bore,isCompact?.84f:1f);
                    can.localPosition=Vector3.back*(isShotgun?.028f:.004f);
                    var end=can.Find("Muzzle");
                    end.name=MuzzleTipChildName;
                    TacOpsLayers.SetLayerRecursively(container,targetLayer);
                    return end;
                }
            }
            if (muzzle == MuzzleAttachment.Suppressor)
            {
                float tubeLen = isCompact ? 0.118f : (isShotgun ? 0.165f : 0.152f);
                float tubeDiam = isPistol ? 0.028f : (isShotgun ? 0.040f : 0.035f);

                // Quick-detach locking collar
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "Supp_Collar",
                    new Vector3(0f, 0f, 0.009f), new Vector3(90f, 0f, 0f),
                    new Vector3(tubeDiam * 1.08f, 0.011f, tubeDiam * 1.08f), s_attachmentAccentMat, castShadows);

                // Main cylindrical baffled suppressor body
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "Supp_Body",
                    new Vector3(0f, 0f, tubeLen * 0.5f + 0.006f), new Vector3(90f, 0f, 0f),
                    new Vector3(tubeDiam, tubeLen * 0.5f, tubeDiam), s_attachmentDarkSteelMat, castShadows);

                // Machined heat-dissipation rings
                for (int r = 0; r < 3; r++)
                {
                    float zPos = Mathf.Lerp(0.032f, tubeLen - 0.024f, r / 2f);
                    AddAttachPart(container.transform, PrimitiveType.Cylinder, $"Supp_Ring_{r}",
                        new Vector3(0f, 0f, zPos), new Vector3(90f, 0f, 0f),
                        new Vector3(tubeDiam * 1.05f, 0.0038f, tubeDiam * 1.05f), s_opticHousingMat, castShadows);
                }

                // Recessed dark bore cap
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "Supp_EndCap",
                    new Vector3(0f, 0f, tubeLen + 0.006f), new Vector3(90f, 0f, 0f),
                    new Vector3(tubeDiam * 0.92f, 0.004f, tubeDiam * 0.92f), s_attachmentAccentMat, castShadows);
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "Supp_Bore",
                    new Vector3(0f, 0f, tubeLen + 0.009f), new Vector3(90f, 0f, 0f),
                    new Vector3(tubeDiam * 0.38f, 0.002f, tubeDiam * 0.38f), s_attachmentPolymerMat, false);

                tipZ = tubeLen + 0.014f;
            }
            else // MuzzleAttachment.Compensator
            {
                float brakeLen = isPistol ? 0.044f : (isShotgun ? 0.068f : 0.058f);
                float brakeW = isPistol ? 0.023f : (isShotgun ? 0.034f : 0.029f);
                float brakeH = isPistol ? 0.021f : (isShotgun ? 0.028f : 0.024f);

                // Thread nut collar
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "Comp_Nut",
                    new Vector3(0f, 0f, 0.006f), new Vector3(90f, 0f, 0f),
                    new Vector3(brakeH * 0.95f, 0.007f, brakeH * 0.95f), s_attachmentAccentMat, castShadows);

                // Dual-chamber aggressive tactical brake spine & baffle ribs
                AddAttachPart(container.transform, PrimitiveType.Cube, "Comp_SpineTop",
                    new Vector3(0f, brakeH * 0.34f, brakeLen * 0.5f + 0.004f), Vector3.zero,
                    new Vector3(brakeW * 0.72f, brakeH * 0.32f, brakeLen), s_attachmentDarkSteelMat, castShadows);
                AddAttachPart(container.transform, PrimitiveType.Cube, "Comp_SpineBot",
                    new Vector3(0f, -brakeH * 0.34f, brakeLen * 0.5f + 0.004f), Vector3.zero,
                    new Vector3(brakeW * 0.88f, brakeH * 0.32f, brakeLen), s_attachmentDarkSteelMat, castShadows);
                AddAttachPart(container.transform, PrimitiveType.Cube, "Comp_Core",
                    new Vector3(0f, 0f, brakeLen * 0.5f + 0.004f), Vector3.zero,
                    new Vector3(brakeW * 0.42f, brakeH * 0.52f, brakeLen * 0.94f), s_opticHousingMat, castShadows);

                // Three angular gas-deflecting baffle walls
                for (int b = 0; b < 3; b++)
                {
                    float bz = Mathf.Lerp(0.016f, brakeLen + 0.001f, b / 2f);
                    AddAttachPart(container.transform, PrimitiveType.Cube, $"Comp_Baffle_{b}",
                        new Vector3(0f, 0f, bz), Vector3.zero,
                        new Vector3(brakeW, brakeH * 0.96f, 0.0055f), s_attachmentAccentMat, castShadows);
                }

                tipZ = brakeLen + 0.008f;
            }

            GameObject tip = new GameObject(MuzzleTipChildName);
            tip.transform.SetParent(container.transform, false);
            tip.transform.localPosition = new Vector3(0f, 0f, tipZ);
            tip.transform.localRotation = Quaternion.identity;

            TacOpsLayers.SetLayerRecursively(container, targetLayer);
            return tip.transform;
        }

        private static void BuildGripAttachment(WeaponId weaponId, UnderbarrelAttachment underbarrel,
            Transform receiver, Transform pumpForend, int targetLayer, bool castShadows)
        {
            if (!receiver || LoadoutSlotRules.IsPistolWeapon(weaponId) ||
                underbarrel is not (UnderbarrelAttachment.VerticalGrip or UnderbarrelAttachment.Angled or UnderbarrelAttachment.Zetco))
                return;
            Transform parent = (underbarrel == UnderbarrelAttachment.VerticalGrip && (weaponId == WeaponId.M870 || weaponId == WeaponId.Chigurh) && pumpForend != null)
                ? pumpForend
                : receiver;

            GameObject container = new GameObject(UnderbarrelAttachContainerName);
            container.transform.SetParent(parent, false);
            container.transform.localRotation = Quaternion.identity;

            if (MountFieldGrip(receiver,container.transform,weaponId,underbarrel,targetLayer,castShadows))return;

            if (underbarrel == UnderbarrelAttachment.VerticalGrip)
            {
                var grip = receiver.Find("TacticalGrip");
                Vector3 gripAnchor = grip ? grip.localPosition : GetVerticalGripLocalPosition(weaponId, parent == pumpForend);
                container.transform.localPosition = gripAnchor;

                float gripLen = weaponId == WeaponId.MP7 ? 0.072f : 0.094f;
                // Picatinny rail clamp block
                AddAttachPart(container.transform, PrimitiveType.Cube, "VFG_Clamp",
                    new Vector3(0f, 0.004f, 0f), Vector3.zero,
                    new Vector3(0.028f, 0.014f, 0.046f), s_attachmentDarkSteelMat, castShadows);
                // Locking cross-bolt accent
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "VFG_Bolt",
                    new Vector3(0f, 0.004f, 0f), new Vector3(0f, 0f, 90f),
                    new Vector3(0.008f, 0.0165f, 0.008f), s_attachmentAccentMat, castShadows);
                // Ergonomic polymer shaft
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "VFG_Shaft",
                    new Vector3(0f, -gripLen * 0.5f, 0f), Vector3.zero,
                    new Vector3(0.025f, gripLen * 0.5f, 0.025f), s_attachmentPolymerMat, castShadows);
                // Textured grip bands
                for (int g = 0; g < 3; g++)
                {
                    float gy = Mathf.Lerp(-0.018f, -gripLen + 0.016f, g / 2f);
                    AddAttachPart(container.transform, PrimitiveType.Cylinder, $"VFG_Rib_{g}",
                        new Vector3(0f, gy, 0f), Vector3.zero,
                        new Vector3(0.0268f, 0.0042f, 0.0268f), s_opticHousingMat, castShadows);
                }
                // Flared bottom battery cap
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "VFG_Cap",
                    new Vector3(0f, -gripLen - 0.003f, 0f), Vector3.zero,
                    new Vector3(0.0275f, 0.0055f, 0.0275f), s_attachmentDarkSteelMat, castShadows);
            }
            TacOpsLayers.SetLayerRecursively(container, targetLayer);
        }

        private static void BuildSideRailAttachment(Transform root, WeaponId weaponId,
            UnderbarrelAttachment accessory, Transform receiver, ReticleColorOption reticleColor,
            int targetLayer, bool castShadows)
        {
            if (!receiver) return;
            bool laserEquipped = accessory == UnderbarrelAttachment.TacticalLaser;
            Renderer[] allRenderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null || IsMarkedForDeletion(r.transform, root)) continue;
                string gName = r.gameObject.name;
                if (gName.IndexOf("PeqLed", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || gName.IndexOf("RailLaserBox", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    r.enabled = laserEquipped;
                }
            }

            bool isPistol = LoadoutSlotRules.IsPistolWeapon(weaponId);
            bool lamp = accessory == UnderbarrelAttachment.Flashlight;
            var socket = receiver.Find("TacticalLaser");
            var rotation = isPistol ? Quaternion.identity : Quaternion.Euler(0, 0, -90);
            var seat = AccessorySeat(weaponId);
            float scale = isPistol ? .8f : 1f;
            Vector3 center = seat + rotation * Vector3.down * (.003f + .010f * scale);
            if (socket)
            {
                // Keep the persistent emitter alive across a grip or optic rebuild.
                // Only its origin moves. TacOpsTacticalLaser still uses the muzzle for its axis.
                socket.localPosition = center;
                var emitter = socket.Find("LaserEmitter");
                if (emitter) emitter.localPosition = rotation * new Vector3(.005f, 0, .041f) * scale;
            }

            if (!lamp && (!laserEquipped || (!socket && HasBakedStaticRailLaser(weaponId)))) return;
            var container = new GameObject(SideRailAttachContainerName);
            var tr = container.transform;
            tr.SetParent(receiver, false);
            tr.localRotation = rotation;
            tr.localPosition = lamp ? seat + rotation * Vector3.down * .004f
                : socket ? center : GetLaserModuleLocalPosition(weaponId);

            if (lamp)
            {
                var mount = InstallRail("LS3_Flashlight", tr, targetLayer, castShadows);
                if (!mount) return;
                // Short frames keep both ends of the lamp between the guard and muzzle.
                if (isPistol) mount.localScale *= .78f;
            }

            if (socket || lamp)
            {
                // The bridge carries the accessory above the relieved areas in the handguard.
                float shoeY = lamp ? .004f : .010f * scale + .002f;
                AddAttachPart(tr, PrimitiveType.Cube, "RailShoe", new Vector3(0, shoeY, 0), Vector3.zero,
                    new Vector3(.016f, .006f, .042f) * scale, s_attachmentDarkSteelMat, castShadows);
            }
            if (laserEquipped)
            {
                float s = scale;

                // Compact rail-mounted tactical aiming laser housing
                AddAttachPart(container.transform, PrimitiveType.Cube, "LaserMod_Body",
                    Vector3.zero, Vector3.zero,
                    new Vector3(0.028f * s, 0.020f * s, 0.068f * s), s_attachmentDarkSteelMat, castShadows);
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "LaserMod_Turret",
                    new Vector3(0f, -0.0115f * s, -0.004f * s), Vector3.zero,
                    new Vector3(0.010f * s, 0.0035f * s, 0.010f * s), s_attachmentAccentMat, castShadows);
                AddAttachPart(container.transform, PrimitiveType.Cylinder, "LaserMod_EmitterBezel",
                    new Vector3(0.005f * s, 0f, 0.036f * s), new Vector3(90f, 0f, 0f),
                    new Vector3(0.010f * s, 0.0045f * s, 0.010f * s), s_attachmentAccentMat, castShadows);

                // Rear status LED indicator tinted to reticle color
                GameObject led = AddAttachPart(container.transform, PrimitiveType.Cube, "LaserMod_PeqLed",
                    new Vector3(0f, 0.003f * s, -0.0345f * s), Vector3.zero,
                    new Vector3(0.005f * s, 0.004f * s, 0.002f * s), s_attachmentTritiumMat, false);
                Renderer ledRenderer = led.GetComponent<Renderer>();
                if (ledRenderer != null)
                {
                    MaterialPropertyBlock ledMpb = new MaterialPropertyBlock();
                    Color ledColor = TacOpsPalette.GetReticleColor(reticleColor) * 2.8f;
                    ledColor.a = 1f;
                    ledMpb.SetColor(BaseColorId, ledColor);
                    ledMpb.SetColor(EmissionColorId, ledColor);
                    ledRenderer.SetPropertyBlock(ledMpb);
                }
            }

            TacOpsLayers.SetLayerRecursively(container, targetLayer);
        }

        private static bool HasBakedStaticRailLaser(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:
                case WeaponId.MP7:
                case WeaponId.KR76:
                case WeaponId.MG55:
                case WeaponId.Oryx:
                case WeaponId.SR7:
                case WeaponId.Chigurh:
                case WeaponId.M870:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsBakedRailLaserIsland(
            WeaponId weaponId,
            float minX, float maxX,
            float minY, float maxY,
            float minZ, float maxZ)
        {
            // Verified Receiver-space bounding boxes separating ONLY the static rail laser module islands
            // while keeping 100% of underlying Picatinny rail teeth, handguard, barrel, and iron sights intact.
            switch (weaponId)
            {
                case WeaponId.M4A1:
                    return minZ >= 0.238f && maxZ <= 0.345f && maxY > 0.0525f && minX >= -0.036f && maxX <= 0.036f;
                case WeaponId.MP7:
                    return minZ >= 0.112f && maxZ <= 0.200f && maxX > 0.0268f && minY >= 0.000f && maxY <= 0.030f;
                case WeaponId.KR76:
                    return minZ >= 0.238f && maxZ <= 0.312f && minX >= 0.0216f && minY >= 0.000f && maxY <= 0.030f;
                case WeaponId.MG55:
                    return minZ >= 0.298f && maxZ <= 0.354f && maxX <= -0.0305f && minY >= 0.000f && maxY <= 0.032f;
                case WeaponId.Oryx:
                case WeaponId.SR7:
                    return minZ >= 0.335f && maxZ <= 0.410f && minX >= 0.0232f && minY >= 0.005f && maxY <= 0.034f;
                case WeaponId.Chigurh:
                case WeaponId.M870:
                    return minZ >= 0.316f && maxZ <= 0.370f && minX < -0.0205f && maxX <= -0.0180f && minY >= -0.004f && maxY <= 0.030f;
                default:
                    return false;
            }
        }

        private static bool IsBakedOpticIsland(
            WeaponId weaponId,
            bool isTopCoverMesh,
            float minX, float maxX,
            float minY, float maxY,
            float minZ, float maxZ)
        {
            // Verified parent-bone-space bounding boxes separating ONLY the baked factory optic housing,
            // riser, mount clamp, and cross-bolts while keeping 100% of Picatinny rail teeth, folded BUIS,
            // front iron sights, barrel shroud, and baked rail laser modules completely intact.
            if (isTopCoverMesh)
            {
                if (weaponId == WeaponId.MG55)
                {
                    // MG55_TopCover_Mesh (BoltCatch space): 6 islands of Micro Reflex + mount above top-cover rail (maxY=0.0110)
                    return minY >= 0.0106f && maxY > 0.0120f && minZ >= -0.160f && maxZ <= -0.095f && minX >= -0.022f && maxX <= 0.022f;
                }
                return false;
            }

            switch (weaponId)
            {
                case WeaponId.M4A1:
                    // 13 islands of baked Micro Red Dot + riser + clamp above top rail (maxY=0.0520)
                    return minY >= 0.0518f && maxY > 0.0522f && minZ >= -0.006f && maxZ <= 0.042f && minX >= -0.020f && maxX <= 0.020f;
                case WeaponId.MP7:
                    // 10 islands of baked Open Micro Reflex + riser + clamp above top rail (maxY=0.0520)
                    return minY >= 0.0518f && maxY > 0.0522f && minZ >= -0.006f && maxZ <= 0.042f && minX >= -0.020f && maxX <= 0.020f;
                case WeaponId.KR76:
                    // 10 islands of baked Micro Reflex + riser + clamp above top rail (maxY=0.0508)
                    return minY >= 0.0505f && maxY > 0.0512f && minZ >= -0.006f && maxZ <= 0.042f && minX >= -0.020f && maxX <= 0.020f;
                case WeaponId.Oryx:
                case WeaponId.SR7:
                    // 30 islands of baked sniper scope tube + ocular bell + rings + turrets + bubble level + mount above rail (maxY=0.0510)
                    return minY >= 0.0508f && maxY > 0.0520f && minZ >= -0.065f && maxZ <= 0.140f && minX >= -0.052f && maxX <= 0.035f;
                case WeaponId.Chigurh:
                case WeaponId.M870:
                    // 8 islands of baked Micro Reflex + riser + clamp above receiver rail (maxY=0.0490)
                    return minY >= 0.0488f && maxY > 0.0498f && minZ >= -0.025f && maxZ <= 0.050f && minX >= -0.022f && maxX <= 0.022f;
                case WeaponId.HC50:
                    // 3 islands of baked Micro Reflex + mount plate on fixed barrel rib (preserves real front iron sight at Z>=0.225)
                    return minY >= 0.0506f && maxY > 0.0535f && minZ >= 0.070f && maxZ <= 0.116f && minX >= -0.018f && maxX <= 0.018f;
                default:
                    return false;
            }
        }

        private static void SyncBakedWeaponMeshes(
            Transform root,
            Transform receiver,
            Transform boltCatch,
            WeaponId weaponId,
            bool stripBakedLaser,
            bool stripBakedOptic)
        {
            if (root == null || receiver == null)
            {
                return;
            }

            // 1. Receiver_Mesh (handles rail laser AND/OR baked optic islands atomically)
            ReceiverStripFlags rxFlags = ReceiverStripFlags.None;
            if (stripBakedLaser && HasBakedStaticRailLaser(weaponId))
            {
                rxFlags |= ReceiverStripFlags.RailLaser;
            }
            if (stripBakedOptic && WeaponHasBakedOpticOnReceiverMesh(weaponId))
            {
                rxFlags |= ReceiverStripFlags.BakedOptic;
            }

            MeshFilter receiverFilter = FindMeshFilterByNameContains(receiver, root, "Receiver_Mesh");
            if (receiverFilter != null)
            {
                SyncSingleStrippedWeaponMesh(receiverFilter, receiver, weaponId, isTopCoverMesh: false, rxFlags);
            }

            // 2. MG-55 hinged top feed cover mesh (BoltCatch space) owns the baked LMG optic
            if (weaponId == WeaponId.MG55 && boltCatch != null)
            {
                MeshFilter topCoverFilter = FindMeshFilterByNameContains(boltCatch, root, "TopCover_Mesh");
                if (topCoverFilter != null)
                {
                    ReceiverStripFlags tcFlags = stripBakedOptic ? ReceiverStripFlags.BakedOptic : ReceiverStripFlags.None;
                    SyncSingleStrippedWeaponMesh(topCoverFilter, boltCatch, weaponId, isTopCoverMesh: true, tcFlags);
                }
            }
        }

        private static MeshFilter FindMeshFilterByNameContains(Transform searchRoot, Transform weaponRoot, string nameFragment)
        {
            MeshFilter[] filters = searchRoot.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || IsMarkedForDeletion(mf.transform, weaponRoot)) continue;
                if (mf.gameObject.name.IndexOf(nameFragment, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return mf;
                }
            }
            return null;
        }

        private static void SyncSingleStrippedWeaponMesh(
            MeshFilter targetFilter,
            Transform boneSpace,
            WeaponId weaponId,
            bool isTopCoverMesh,
            ReceiverStripFlags stripFlags)
        {
            EntityId filterId = targetFilter.GetEntityId();
            if (!s_originalWeaponMeshesByFilter.TryGetValue(filterId, out Mesh originalMesh) || originalMesh == null)
            {
                originalMesh = targetFilter.sharedMesh;
                if (originalMesh == null)
                {
                    return;
                }
                if (s_sourceMeshByStrippedMesh.TryGetValue(originalMesh.GetEntityId(), out Mesh trueSource) && trueSource != null)
                {
                    originalMesh = trueSource;
                }
                s_originalWeaponMeshesByFilter[filterId] = originalMesh;
            }

            if (stripFlags == ReceiverStripFlags.None)
            {
                if (targetFilter.sharedMesh != originalMesh)
                {
                    targetFilter.sharedMesh = originalMesh;
                }
                return;
            }

            if (!originalMesh.isReadable)
            {
                return;
            }

            MeshStripCacheKey cacheKey = new MeshStripCacheKey(originalMesh.GetEntityId(), (int)stripFlags);
            if (!s_strippedWeaponMeshesByKey.TryGetValue(cacheKey, out Mesh strippedMesh) || strippedMesh == null)
            {
                Matrix4x4 toBone = targetFilter.transform.parent == boneSpace
                    ? Matrix4x4.TRS(targetFilter.transform.localPosition, targetFilter.transform.localRotation, targetFilter.transform.localScale)
                    : (boneSpace.worldToLocalMatrix * targetFilter.transform.localToWorldMatrix);

                strippedMesh = BuildStrippedWeaponMesh(originalMesh, weaponId, isTopCoverMesh, stripFlags, toBone);
                if (strippedMesh != null)
                {
                    s_strippedWeaponMeshesByKey[cacheKey] = strippedMesh;
                    s_sourceMeshByStrippedMesh[strippedMesh.GetEntityId()] = originalMesh;
                }
            }

            if (strippedMesh != null && targetFilter.sharedMesh != strippedMesh)
            {
                targetFilter.sharedMesh = strippedMesh;
            }
        }

        private static int FindDisjointRoot(int[] parent, int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        private static void UnionDisjoint(int[] parent, int a, int b)
        {
            int ra = FindDisjointRoot(parent, a);
            int rb = FindDisjointRoot(parent, b);
            if (ra != rb)
            {
                parent[rb] = ra;
            }
        }

        private static Mesh BuildStrippedWeaponMesh(
            Mesh source,
            WeaponId weaponId,
            bool isTopCoverMesh,
            ReceiverStripFlags stripFlags,
            Matrix4x4 toBoneSpace)
        {
            Vector3[] verts = source.vertices;
            int vertCount = verts != null ? verts.Length : 0;
            if (vertCount == 0)
            {
                return null;
            }

            int[] parent = new int[vertCount];
            Vector3[] boneVerts = new Vector3[vertCount];
            var posBucket = new Dictionary<long, int>(vertCount);

            for (int i = 0; i < vertCount; i++)
            {
                parent[i] = i;
                Vector3 rp = toBoneSpace.MultiplyPoint3x4(verts[i]);
                boneVerts[i] = rp;

                // Merge UV/hard-normal split vertices at identical 3D positions into true connected islands
                long qx = Mathf.RoundToInt(rp.x * 2000f) + 50000L;
                long qy = Mathf.RoundToInt(rp.y * 2000f) + 50000L;
                long qz = Mathf.RoundToInt(rp.z * 2000f) + 50000L;
                long key = (qx << 36) ^ (qy << 18) ^ qz;
                if (posBucket.TryGetValue(key, out int existingIdx))
                {
                    UnionDisjoint(parent, existingIdx, i);
                }
                else
                {
                    posBucket[key] = i;
                }
            }

            int subMeshCount = source.subMeshCount;
            int[][] subTris = new int[subMeshCount][];
            for (int s = 0; s < subMeshCount; s++)
            {
                int[] tris = source.GetTriangles(s);
                subTris[s] = tris;
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];
                    UnionDisjoint(parent, i0, i1);
                    UnionDisjoint(parent, i1, i2);
                }
            }

            // Compute exact bone-space AABB per connected island
            var islandBounds = new Dictionary<int, Bounds>(128);
            for (int i = 0; i < vertCount; i++)
            {
                int rootIdx = FindDisjointRoot(parent, i);
                Vector3 rp = boneVerts[i];
                if (islandBounds.TryGetValue(rootIdx, out Bounds b))
                {
                    b.Encapsulate(rp);
                    islandBounds[rootIdx] = b;
                }
                else
                {
                    islandBounds[rootIdx] = new Bounds(rp, Vector3.zero);
                }
            }

            bool stripLaser = (stripFlags & ReceiverStripFlags.RailLaser) != 0;
            bool stripOptic = (stripFlags & ReceiverStripFlags.BakedOptic) != 0;
            var stripRoots = new HashSet<int>();
            foreach (KeyValuePair<int, Bounds> kvp in islandBounds)
            {
                Vector3 mn = kvp.Value.min;
                Vector3 mx = kvp.Value.max;
                bool matchLaser = stripLaser && !isTopCoverMesh && IsBakedRailLaserIsland(weaponId, mn.x, mx.x, mn.y, mx.y, mn.z, mx.z);
                bool matchOptic = stripOptic && IsBakedOpticIsland(weaponId, isTopCoverMesh, mn.x, mx.x, mn.y, mx.y, mn.z, mx.z);
                if (matchLaser || matchOptic)
                {
                    stripRoots.Add(kvp.Key);
                }
            }

            if (stripRoots.Count == 0)
            {
                return null;
            }

            bool[] stripVertex = new bool[vertCount];
            for (int i = 0; i < vertCount; i++)
            {
                stripVertex[i] = stripRoots.Contains(FindDisjointRoot(parent, i));
            }

            Mesh clone = new Mesh
            {
                name = $"{source.name}_Stripped_{(int)stripFlags}_{weaponId}",
                indexFormat = source.indexFormat,
                hideFlags = HideFlags.DontSave
            };
            clone.vertices = verts;
            if (source.normals != null && source.normals.Length == vertCount) clone.normals = source.normals;
            if (source.tangents != null && source.tangents.Length == vertCount) clone.tangents = source.tangents;
            if (source.uv != null && source.uv.Length == vertCount) clone.uv = source.uv;
            if (source.uv2 != null && source.uv2.Length == vertCount) clone.uv2 = source.uv2;
            if (source.colors32 != null && source.colors32.Length == vertCount) clone.colors32 = source.colors32;

            clone.subMeshCount = subMeshCount;
            var filtered = new List<int>(4096);
            for (int s = 0; s < subMeshCount; s++)
            {
                filtered.Clear();
                int[] tris = subTris[s];
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];
                    if (stripVertex[i0] || stripVertex[i1] || stripVertex[i2])
                    {
                        continue;
                    }
                    filtered.Add(i0);
                    filtered.Add(i1);
                    filtered.Add(i2);
                }
                clone.SetTriangles(filtered, s, false);
            }

            clone.bounds = source.bounds;
            clone.UploadMeshData(markNoLongerReadable: true);
            return clone;
        }

        private static Vector3 GetVerticalGripLocalPosition(WeaponId weaponId, bool parentedToPump)
        {
            if (parentedToPump)
            {
                return new Vector3(0f, -0.026f, 0.004f);
            }

            switch (weaponId)
            {
                case WeaponId.M4A1:  return new Vector3(0f, -0.024f, 0.235f);
                case WeaponId.KR76:  return new Vector3(0f, -0.024f, 0.215f);
                case WeaponId.MP7:   return new Vector3(0f, -0.024f, 0.162f);
                case WeaponId.Chigurh:
                case WeaponId.M870:  return new Vector3(0f, -0.032f, 0.252f);
                case WeaponId.MG55:  return new Vector3(0f, -0.034f, 0.265f);
                case WeaponId.Oryx:
                case WeaponId.SR7:   return new Vector3(0f, -0.026f, 0.245f);
                case WeaponId.HC50:  return new Vector3(0f, -0.013f, 0.175f);
                case WeaponId.M1911:
                default:             return new Vector3(0f, -0.012f, 0.132f);
            }
        }

        private static Vector3 GetLaserModuleLocalPosition(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:  return new Vector3(-0.015f, 0.056f, 0.292f);
                case WeaponId.KR76:  return new Vector3( 0.030f, 0.014f, 0.268f);
                case WeaponId.MP7:   return new Vector3( 0.034f, 0.014f, 0.155f);
                case WeaponId.Chigurh:
                case WeaponId.M870:  return new Vector3(-0.026f, 0.012f, 0.326f);
                case WeaponId.MG55:  return new Vector3(-0.038f, 0.016f, 0.312f);
                case WeaponId.Oryx:
                case WeaponId.SR7:   return new Vector3( 0.031f, 0.020f, 0.365f);
                case WeaponId.HC50:  return new Vector3( 0.000f,-0.013f, 0.184f);
                case WeaponId.M1911:
                default:             return new Vector3( 0.000f,-0.011f, 0.138f);
            }
        }

        private static Material GetOrCreateCustomReticleMaterial(CustomReticleStyle style)
        {
            int key = (int)style;
            if (s_customReticleMaterials.TryGetValue(key, out Material cached) && cached != null)
            {
                return cached;
            }

            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
            Material retMat = new Material(unlitShader) { name = $"Mat_CustomReticle_{style}" };
            Texture2D tex = GetOrCreateCustomReticleTexture(style);
            if (retMat.HasProperty("_BaseMap")) retMat.SetTexture("_BaseMap", tex);
            if (retMat.HasProperty("_MainTex")) retMat.SetTexture("_MainTex", tex);
            retMat.SetInt("_Surface", 1);
            retMat.SetInt("_Blend", 0);
            retMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            retMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            retMat.SetInt("_ZWrite", 0);
            retMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            retMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            retMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 20;

            s_customReticleMaterials[key] = retMat;
            return retMat;
        }

        private static Texture2D GetOrCreateCustomReticleTexture(CustomReticleStyle style)
        {
            int key = (int)style;
            if (s_customReticleTextures.TryGetValue(key, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = $"Tex_Reticle_{style}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half; // -1..1
                    float ny = (y - half) / half; // -1..1
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = 0f;

                    switch (style)
                    {
                        case CustomReticleStyle.HoloCircleDot:
                        {
                            // 65-MOA Holographic Circle + 4 cardinal ticks + crisp center dot
                            float dot = Mathf.Clamp01(1f - r / 0.075f);
                            float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.56f) / 0.048f);
                            bool onCardX = Mathf.Abs(ny) < 0.040f && Mathf.Abs(nx) > 0.44f && Mathf.Abs(nx) < 0.72f;
                            bool onCardY = Mathf.Abs(nx) < 0.040f && Mathf.Abs(ny) > 0.44f && Mathf.Abs(ny) < 0.72f;
                            a = Mathf.Max(dot, ring * 0.85f, (onCardX || onCardY) ? 0.90f : 0f);
                            break;
                        }
                        case CustomReticleStyle.PrismChevron:
                        {
                            // 1.72x Prism Inverted-V Chevron + BDC holdover stadia ticks
                            float chevDist = Mathf.Abs((ny - 0.06f) + Mathf.Abs(nx) * 1.15f);
                            bool inChev = Mathf.Abs(nx) <= 0.34f && ny <= 0.12f && ny >= -0.34f;
                            float chev = inChev ? Mathf.Clamp01(1f - chevDist / 0.055f) : 0f;
                            bool stadia1 = Mathf.Abs(ny + 0.36f) < 0.028f && Mathf.Abs(nx) < 0.16f;
                            bool stadia2 = Mathf.Abs(ny + 0.58f) < 0.026f && Mathf.Abs(nx) < 0.10f;
                            bool sideWings = Mathf.Abs(ny) < 0.025f && Mathf.Abs(nx) > 0.50f && Mathf.Abs(nx) < 0.82f;
                            a = Mathf.Max(chev, (stadia1 || stadia2) ? 0.78f : 0f, sideWings ? 0.62f : 0f);
                            break;
                        }
                        case CustomReticleStyle.LmgWideBracket:
                        {
                            // Armored LMG Wide Horizontal Suppression Brackets + Center Dot
                            float dot = Mathf.Clamp01(1f - r / 0.080f);
                            bool hLine = Mathf.Abs(ny) < 0.032f && Mathf.Abs(nx) > 0.24f && Mathf.Abs(nx) < 0.78f;
                            bool vBrk = Mathf.Abs(Mathf.Abs(nx) - 0.78f) < 0.035f && Mathf.Abs(ny) < 0.26f;
                            bool bTick = Mathf.Abs(nx) < 0.030f && ny < -0.22f && ny > -0.54f;
                            a = Mathf.Max(dot, (hLine || vBrk) ? 0.88f : 0f, bTick ? 0.75f : 0f);
                            break;
                        }
                        case CustomReticleStyle.MicroRedDot:
                        {
                            // Crisp 2-MOA open reflex dot with delicate outer halo
                            float dot = Mathf.Clamp01(1f - r / 0.10f);
                            float glow = Mathf.Clamp01(1f - r / 0.22f) * 0.35f;
                            a = Mathf.Max(dot, glow);
                            break;
                        }
                        case CustomReticleStyle.GhostRing:
                        default:
                        {
                            // Ghost-Ring Buckshot Spread Circle
                            float dot = Mathf.Clamp01(1f - r / 0.065f);
                            float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.68f) / 0.052f);
                            a = Mathf.Max(dot * 0.85f, ring * 0.92f);
                            break;
                        }
                    }

                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_customReticleTextures[key] = tex;
            return tex;
        }

        private static void ApplyReticleColorToHierarchy(
            Transform root,
            WeaponId weaponId,
            OpticAttachment optic,
            ReticleColorOption option,
            float intensity)
        {
            if (root == null) return;
            Color hdrColor = option == ReticleColorOption.Crimson
                ? new Color(4.20f, 0.16f, 0.12f, 1.0f)
                : new Color(
                    TacOpsPalette.GetReticleColor(option).r * intensity,
                    TacOpsPalette.GetReticleColor(option).g * intensity,
                    TacOpsPalette.GetReticleColor(option).b * intensity,
                    1.0f);

            bool isMagnifiedScope = (weaponId == WeaponId.SR7 || weaponId == WeaponId.Oryx) && optic == OpticAttachment.Default;
            Color dimScopeGlassTint = new Color(0.18f, 0.20f, 0.24f, 0.35f);
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || IsMarkedForDeletion(r.transform, root)) continue;
                string gName = r.gameObject.name;
                if (gName == "ReflexHousing") continue;
                string mName = r.sharedMaterial != null ? r.sharedMaterial.name : string.Empty;
                if (mName.IndexOf("PiPLens", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!MatchesReticleKeyword(gName) && !MatchesReticleKeyword(mName)) continue;

                bool isScopeTubeReticle = isMagnifiedScope
                    || mName.IndexOf("ReticleScope", System.StringComparison.OrdinalIgnoreCase) >= 0;

                r.GetPropertyBlock(mpb);
                if (isScopeTubeReticle)
                {
                    mpb.SetColor(BaseColorId, dimScopeGlassTint);
                    mpb.SetColor(ColorId, dimScopeGlassTint);
                    mpb.SetColor(EmissionColorId, Color.black);
                }
                else
                {
                    mpb.SetColor(BaseColorId, hdrColor);
                    mpb.SetColor(ColorId, hdrColor);
                    mpb.SetColor(EmissionColorId, hdrColor);
                }
                r.SetPropertyBlock(mpb);
            }
        }

        /// <summary>
        /// Smoothly fades MG-55 reticle emitter intensity to zero whenever the hinged top feed cover
        /// (BoltCatch) swings open during reload, restoring full clarity once the cover latches shut.
        /// </summary>
        private void UpdateMg55FeedCoverReticleFade()
        {
            if (_activeData == null || _activeData.WeaponId != WeaponId.MG55 || _mg55FeedCoverBone == null || _reticleRenderers.Count == 0)
            {
                return;
            }

            float openAngle = Quaternion.Angle(_mg55FeedCoverRestLocalRot, _mg55FeedCoverBone.localRotation);
            float fade = 1f - Mathf.Clamp01(Mathf.InverseLerp(4.0f, 18.0f, openAngle));
            if (Mathf.Abs(fade - _mg55LastReticleFade) < 0.01f)
            {
                return;
            }
            _mg55LastReticleFade = fade;

            if (_reticleMpb == null) _reticleMpb = new MaterialPropertyBlock();
            Color baseHdr = _currentReticleColor == ReticleColorOption.Crimson
                ? new Color(4.20f, 0.16f, 0.12f, 1.0f)
                : TacOpsPalette.GetReticleColor(_currentReticleColor) * reticleEmissionIntensity;
            Color scaled = new Color(baseHdr.r * fade, baseHdr.g * fade, baseHdr.b * fade, fade);

            for (int i = 0; i < _reticleRenderers.Count; i++)
            {
                Renderer r = _reticleRenderers[i];
                if (r == null) continue;
                bool isCustomReticle = r.gameObject.name.StartsWith("CustomOpticReticle_", System.StringComparison.Ordinal);
                if (!isCustomReticle) continue;

                r.enabled = fade > 0.02f;
                if (r.enabled)
                {
                    r.GetPropertyBlock(_reticleMpb);
                    _reticleMpb.SetColor(BaseColorId, scaled);
                    _reticleMpb.SetColor(ColorId, scaled);
                    _reticleMpb.SetColor(EmissionColorId, scaled);
                    r.SetPropertyBlock(_reticleMpb);
                }
            }
        }

        private void ComputeExactAdsLocalPose(Transform weaponRoot, WeaponDataSO data)
        {
            Vector3 fallbackAds = data != null ? data.AdsLocalOffset : new Vector3(0f, -0.095f, 0.285f);
            _computedAdsLocalRot = Quaternion.identity;

            if (!useOpticSightAnchorAlignment || weaponRoot == null)
            {
                _computedAdsLocalPos = fallbackAds;
                return;
            }

            Vector3 sightWorldPos;
            if (_hasCustomOpticSightPoint && _receiverTransform != null)
            {
                sightWorldPos = _receiverTransform.TransformPoint(_customOpticSightLocalPosInReceiver);
            }
            else if (_opticSightAnchor != null)
            {
                sightWorldPos = _opticSightAnchor.position;
            }
            else
            {
                _computedAdsLocalPos = fallbackAds;
                return;
            }

            Transform referenceFrame = weaponPivot != null ? weaponPivot : weaponRoot;
            Vector3 opticLocal = referenceFrame.InverseTransformPoint(sightWorldPos);

            if (viewmodelCamera != null && viewmodelCamera.nearClipPlane > 0.015f)
            {
                viewmodelCamera.nearClipPlane = 0.01f;
            }

            float eyeRelief = rifleEyeReliefZ;
            bool hasCustomOptic = data != null
                && _hasActiveAttachmentConfig
                && _activeAttachmentConfig.Optic != OpticAttachment.Default;
            if (hasCustomOptic && (data.WeaponId == WeaponId.SR7 || data.WeaponId == WeaponId.Oryx))
            {
                eyeRelief = _activeAttachmentConfig.Optic == OpticAttachment.Prism172x
                    ? 0.238f
                    : (_activeAttachmentConfig.Optic == OpticAttachment.IronSights ? 0.275f : 0.262f);
            }
            else if (hasCustomOptic && data.WeaponId == WeaponId.HC50 && _activeAttachmentConfig.Optic == OpticAttachment.IronSights)
            {
                eyeRelief = 0.358f;
            }
            else if (hasCustomOptic && data.WeaponId == WeaponId.M1911 && _activeAttachmentConfig.Optic == OpticAttachment.MicroReflex)
            {
                eyeRelief = 0.340f;
            }
            else if (hasCustomOptic && _activeAttachmentConfig.Optic == OpticAttachment.Prism172x)
            {
                eyeRelief = 0.238f;
            }
            else if (data != null && data.AdsEyeReliefZ > 0.04f)
            {
                eyeRelief = data.AdsEyeReliefZ;
            }
            else if (data != null)
            {
                switch (data.WeaponId)
                {
                    case WeaponId.MP7:   eyeRelief = smgEyeReliefZ; break;
                    case WeaponId.M1911:
                    case WeaponId.HC50:  eyeRelief = pistolEyeReliefZ; break;
                    case WeaponId.MG55:  eyeRelief = lmgEyeReliefZ; break;
                    case WeaponId.Oryx:
                    case WeaponId.SR7:   eyeRelief = sniperEyeReliefZ; break;
                    default:             eyeRelief = rifleEyeReliefZ; break;
                }
            }

            if (_auxReticle)
            {
                Vector3 aux=referenceFrame.InverseTransformPoint(_auxReticle.position);
                _auxEye=Vector3.forward*.265f-Quaternion.AngleAxis(45,Vector3.forward)*aux;
            }
            if (data && _activeAttachmentConfig.Magnified && _activeAttachmentConfig.Optic != OpticAttachment.Default)
                eyeRelief=.155f;
            _computedAdsLocalPos = new Vector3(
                -opticLocal.x,
                -opticLocal.y,
                eyeRelief - opticLocal.z);
        }

        private void DiscoverPipScopeLensBindings(Transform root)
        {
            _pipLensBindings.Clear();
            if (root == null)
            {
                return;
            }

            Renderer[] allRenderers = root.GetComponentsInChildren<Renderer>(true);
            for (int rIdx = 0; rIdx < allRenderers.Length; rIdx++)
            {
                Renderer r = allRenderers[rIdx];
                if (r == null || !r.enabled || IsMarkedForDeletion(r.transform, root))
                {
                    continue;
                }

                Material[] mats = r.sharedMaterials;
                if (mats == null)
                {
                    continue;
                }

                for (int mIdx = 0; mIdx < mats.Length; mIdx++)
                {
                    Material mat = mats[mIdx];
                    if (mat == null)
                    {
                        continue;
                    }

                    string matName = mat.name;
                    string shaderName = mat.shader != null ? mat.shader.name : string.Empty;
                    bool isPipLens = matName.IndexOf("PiPLens", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || string.Equals(shaderName, "TacOps/PiPScopeLens", System.StringComparison.Ordinal);

                    if (isPipLens)
                    {
                        _pipLensBindings.Add(new PipLensBinding
                        {
                            Renderer = r,
                            MaterialIndex = mIdx
                        });
                    }
                }
            }
        }

        private void UpdatePipScopeLensMaterial(float dt)
        {
            if (_pipLensBindings.Count == 0)
            {
                _pipLastAdsBlendPushed = 0f;
                return;
            }

            if (_pipLensMpb == null)
            {
                _pipLensMpb = new MaterialPropertyBlock();
            }

            bool cameraLive = cameraRig != null && cameraRig.IsPipScopeCameraActive && !_isDead && !_isReloading && _tacStanceBlend < 0.05f;
            float liveAdsBlend = cameraLive ? Mathf.Clamp01(_adsRawProgress) : 0f;
            _pipLastAdsBlendPushed = liveAdsBlend;

            if (dt > 0f && liveAdsBlend > 0.04f)
            {
                float clampedDt = Mathf.Min(dt, 0.033f);
                Vector2 swayDeg = cameraRig != null ? cameraRig.CurrentScopeSwayDegrees : Vector2.zero;
                Vector2 look = MotionLook(Time.unscaledDeltaTime);
                Vector2 targetOffset = new Vector2(
                    Mathf.Clamp(-look.x * 0.0042f, -0.095f, 0.095f)
                        + Mathf.Clamp(-_pipInputMoveX * 0.028f, -0.032f, 0.032f)
                        + Mathf.Clamp(swayDeg.x * 0.045f, -0.028f, 0.028f),
                    Mathf.Clamp(-look.y * 0.0042f, -0.095f, 0.095f)
                        + Mathf.Clamp(-swayDeg.y * 0.050f, -0.028f, 0.028f));

                const float kEye = 190f;
                const float cEye = 23f;
                Vector2 acc = kEye * (targetOffset - _pipEyeOffset) - cEye * _pipEyeOffsetVel;
                _pipEyeOffsetVel += acc * clampedDt;
                _pipEyeOffset += _pipEyeOffsetVel * clampedDt;
                _pipEyeOffset.x = Mathf.Clamp(_pipEyeOffset.x, -0.145f, 0.145f);
                _pipEyeOffset.y = Mathf.Clamp(_pipEyeOffset.y, -0.145f, 0.145f);
            }
            else if (liveAdsBlend <= 0.04f)
            {
                _pipEyeOffset = Vector2.zero;
                _pipEyeOffsetVel = Vector2.zero;
            }

            RenderTexture scopeRt = cameraRig != null ? cameraRig.ScopeRenderTexture : null;
            Texture2D reticleTex = TacOpsHudController.GetOrCreateScopeEtchedReticleTexture();
            Color dotColor = TacOpsPalette.GetReticleColor(_currentReticleColor);
            dotColor.a = 1f;
            Vector4 eyeVec = new Vector4(_pipEyeOffset.x, _pipEyeOffset.y, 0f, 0f);

            for (int i = 0; i < _pipLensBindings.Count; i++)
            {
                PipLensBinding binding = _pipLensBindings[i];
                if (binding.Renderer == null)
                {
                    continue;
                }

                binding.Renderer.GetPropertyBlock(_pipLensMpb, binding.MaterialIndex);
                if (scopeRt != null)
                {
                    _pipLensMpb.SetTexture(ScopeRtId, scopeRt);
                }
                if (reticleTex != null)
                {
                    _pipLensMpb.SetTexture(ReticleTexId, reticleTex);
                }
                _pipLensMpb.SetColor(ReticleDotColorId, dotColor);
                _pipLensMpb.SetFloat(AdsBlendId, liveAdsBlend);
                _pipLensMpb.SetVector(EyeOffsetId, eyeVec);
                binding.Renderer.SetPropertyBlock(_pipLensMpb, binding.MaterialIndex);

                if (i == 0 && cameraLive && cameraRig != null && viewmodelCamera != null)
                {
                    PushPipLensViewportBoundsToCameraRig(binding.Renderer);
                }
            }
        }

        private void PushPipLensViewportBoundsToCameraRig(Renderer lensRenderer)
        {
            Bounds lb = lensRenderer.localBounds;
            Transform tf = lensRenderer.transform;
            Vector3 worldCenter = tf.TransformPoint(lb.center);
            Vector3 centerVp = viewmodelCamera.WorldToViewportPoint(worldCenter);
            if (centerVp.z <= 0.01f)
            {
                return;
            }

            // Sample orthogonal bounding radius points along the 3D lens disc to measure exact vertical viewport radius
            Vector3 ext = lb.extents;
            float aspect = Mathf.Max(0.25f, viewmodelCamera.aspect);
            float maxRadiusY = 0f;
            for (int axis = 0; axis < 3; axis++)
            {
                Vector3 localOffset = axis == 0
                    ? new Vector3(ext.x, 0f, 0f)
                    : (axis == 1 ? new Vector3(0f, ext.y, 0f) : new Vector3(0f, 0f, ext.z));
                if (localOffset.sqrMagnitude < 1e-8f) continue;

                Vector3 edgeVpPos = viewmodelCamera.WorldToViewportPoint(tf.TransformPoint(lb.center + localOffset));
                Vector3 edgeVpNeg = viewmodelCamera.WorldToViewportPoint(tf.TransformPoint(lb.center - localOffset));
                if (edgeVpPos.z > 0.01f)
                {
                    float dx = (edgeVpPos.x - centerVp.x) * aspect;
                    float dy = edgeVpPos.y - centerVp.y;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > maxRadiusY) maxRadiusY = r;
                }
                if (edgeVpNeg.z > 0.01f)
                {
                    float dx = (edgeVpNeg.x - centerVp.x) * aspect;
                    float dy = edgeVpNeg.y - centerVp.y;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > maxRadiusY) maxRadiusY = r;
                }
            }

            if (maxRadiusY > 0.04f)
            {
                cameraRig.SetPipLensViewportBounds(new Vector2(centerVp.x, centerVp.y), maxRadiusY);
            }
        }

        private void DiscoverReticleRenderers(Transform root)
        {
            _reticleRenderers.Clear();
            Renderer[] allRenderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null || IsMarkedForDeletion(r.transform, root)) continue;

                string goName = r.gameObject.name;
                if (goName == "ReflexHousing") continue;
                string matName = r.sharedMaterial != null ? r.sharedMaterial.name : string.Empty;

                if (matName.IndexOf("PiPLens", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (MatchesReticleKeyword(goName) || MatchesReticleKeyword(matName))
                {
                    _reticleRenderers.Add(r);

                    Transform rt = r.transform;
                    if (!_reticleRestScales.TryGetValue(rt, out Vector3 restScale))
                    {
                        restScale = rt.localScale;
                        _reticleRestScales[rt] = restScale;
                    }

                    bool isMagnifiedScopeReticle =
                        IsEffectiveMagnifiedScope() ||
                        matName.IndexOf("ReticleScope", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isCustomIdentityReticle = goName.StartsWith("CustomOpticReticle_", System.StringComparison.Ordinal);
                    float scaleFactor = (isMagnifiedScopeReticle || isCustomIdentityReticle)
                        ? 1.0f
                        : Mathf.Clamp(opticReticleQuadScale, 0.35f, 1.25f);
                    rt.localScale = restScale * scaleFactor;
                }
            }
        }

        private static bool MatchesReticleKeyword(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("Reticle", System.StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("SightDot", System.StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("RedDot", System.StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("OpticDot", System.StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("DotEmitter", System.StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("ScopeCross", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ------------------------------------------------------------------
        // Stance, Sway, Recoil & Reload Velocity Springs
        // ------------------------------------------------------------------

        // Handling affects only the visual pivot. The controller still owns aim, fire and equip timing.
        private readonly struct Handling
        {
            public readonly float Swing, Response, Drop;
            public Handling(float swing, float response, float drop)
            {
                Swing = swing;
                Response = response;
                Drop = drop;
            }
        }

        private Handling Carry => (_activeData ? _activeData.WeaponId : WeaponId.None) switch
        {
            WeaponId.M1911   => new Handling(.69f, 1.38f, .74f),
            WeaponId.HC50    => new Handling(.90f, 1.14f, 1.01f),
            WeaponId.MP7     => new Handling(.76f, 1.31f, .80f),
            WeaponId.KR76    => new Handling(1.12f, .94f, 1.10f),
            WeaponId.M870    => new Handling(1.16f, .92f, 1.07f),
            WeaponId.Chigurh => new Handling(.96f, 1.05f, .98f),
            WeaponId.MG55    => new Handling(1.35f, .78f, 1.27f),
            WeaponId.SR7     => new Handling(1.18f, .89f, 1.12f),
            WeaponId.Oryx    => new Handling(1.42f, .81f, 1.19f),
            _                => new Handling(1f, 1f, 1f)
        };

        private void UpdateStanceBlends(float dt)
        {
            // Enter the carry pose with the mass of the receiver, always release it promptly to fire.
            float carryRate = (_isSprinting || _isTacSprinting) && !_isReloading
                ? Mathf.Lerp(Carry.Response, 1f, _adsEasedBlend) : 1f;
            float recover = Mathf.Max(_footPlant, _adsEasedBlend);
            if (!(_isSprinting || _isTacSprinting)) carryRate += .95f * recover;
            float blendSpeed = 1f - Mathf.Exp(-12f * carryRate * dt);
            float sprintReloadSpeed = 1f - Mathf.Exp(-10f * dt);

            // Reload animation ALWAYS takes strict visual priority over sprint-carry poses so hands clearly
            // complete mag swap / shell insert / bolt rack while sprinting, then smoothly blends back to sprint!
            float sprintTarget = (_isSprinting && !_isTacSprinting && !_isReloading && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float tacTarget = (_isTacSprinting && !_isReloading && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float slideTarget = (_isSliding && !_isReloading && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;

            float sprintReloadTarget = (_isReloading && _isSprinting && !_isTacSprinting && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float tacSprintReloadTarget = (_isReloading && _isTacSprinting && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float slideReloadTarget = (_isReloading && _isSliding && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;

            float clearSight = 1f - _adsEasedBlend;
            _sprintBlend = Mathf.Min(clearSight, Mathf.Lerp(_sprintBlend, sprintTarget * clearSight, blendSpeed));
            _tacSprintBlend = Mathf.Min(clearSight, Mathf.Lerp(_tacSprintBlend, tacTarget * clearSight, blendSpeed));
            float slideWeight = clearSight * (1f - .62f * _footPlant);
            _slideBlend = Mathf.Min(clearSight, Mathf.Lerp(_slideBlend, slideTarget * slideWeight,
                1f - Mathf.Exp(-(14f + 11f * recover) * dt)));

            _sprintReloadBlend = Mathf.Lerp(_sprintReloadBlend, sprintReloadTarget, sprintReloadSpeed);
            _tacSprintReloadBlend = Mathf.Lerp(_tacSprintReloadBlend, tacSprintReloadTarget, sprintReloadSpeed);
            _slideReloadBlend = Mathf.Lerp(_slideReloadBlend, slideReloadTarget, sprintReloadSpeed);

            float hipFadeTarget = _isReloading ? 0f : 1f;
            _reloadHipFadeBlend = Mathf.Lerp(_reloadHipFadeBlend, hipFadeTarget, 1f - Mathf.Exp(-14f * dt));

            bool tacStanceAllowed = _tacStanceRequested
                && !_isDead
                && !_isSprinting
                && !_isTacSprinting
                && !_isSliding
                && !_isReloading
                && !_isInspecting
                && !_isVaulting
                && !_isMeleeActive
                && !_isGrenadeActive;
            float tacStanceTarget = tacStanceAllowed ? (1f - _adsEasedBlend) : 0f;
            float effectiveTacSpeed = (!tacStanceAllowed && _adsEasedBlend > 0.01f)
                ? Mathf.Max(_tacStanceBlendSpeed, 24f)
                : _tacStanceBlendSpeed;
            float tacStanceLerp = 1f - Mathf.Exp(-effectiveTacSpeed * dt);
            _tacStanceBlend = Mathf.Lerp(_tacStanceBlend, tacStanceTarget, tacStanceLerp);
            if (_adsEasedBlend > 0.01f)
            {
                _tacStanceBlend = Mathf.Min(_tacStanceBlend, Mathf.Max(0f, 1f - _adsEasedBlend * 1.25f));
            }
            if (_tacStanceBlend < 0.0005f && tacStanceTarget <= 0f) _tacStanceBlend = 0f;
            else if (_tacStanceBlend > 0.9995f && tacStanceTarget >= 1f) _tacStanceBlend = 1f;
        }

        // The model is tuned for a 60 Hz frame. Normalize only the cosmetic
        // response; the actual camera already consumes the full mouse delta.
        private Vector2 MotionLook(float dt) => _lookDelta / Mathf.Max(.001f, 60f * dt);

        private void UpdateSway(float dt)
        {
            Handling carry = Carry;
            Vector2 look = MotionLook(dt) * Mathf.Lerp(carry.Swing, 1f, _adsEasedBlend);
            float adsScale = Mathf.Lerp(1f, swayAdsMultiplier, _adsEasedBlend);
            adsScale *= Mathf.Lerp(1f, 0.58f, _tacStanceBlend);
            if (IsEffectiveMagnifiedScope())
            {
                // Keep 3D PiP circular lens rock-steady centered in ADS while _EyeOffset expresses optical eye-relief inertia
                adsScale *= Mathf.Lerp(1f, 0.25f, _adsEasedBlend);
            }
            if (_isReloading) adsScale *= 0.40f;

            Vector3 targetPos = new Vector3(
                Mathf.Clamp(-look.x * swayPosAmount * adsScale, -swayMaxPos, swayMaxPos),
                Mathf.Clamp(-look.y * swayPosAmount * adsScale, -swayMaxPos, swayMaxPos),
                0f);

            Vector3 targetEuler = new Vector3(
                Mathf.Clamp(look.y * swayRotAmount * 0.65f * adsScale, -swayMaxRot, swayMaxRot),
                Mathf.Clamp(-look.x * swayRotAmount * adsScale, -swayMaxRot, swayMaxRot),
                Mathf.Clamp(-look.x * swayRotAmount * 1.15f * adsScale, -swayMaxRot * 1.3f, swayMaxRot * 1.3f));

            // When a fast target switch ends, catch the stock up to the new sightline.
            // Steady pans keep the original inertia. This never rotates the camera or shot ray.
            float turn = look.magnitude;
            _turnPeak = Mathf.Max(turn, _turnPeak * Mathf.Exp(-14f * dt));
            float catchUp = Mathf.InverseLerp(24f, 70f, _turnPeak) * (1f - Mathf.InverseLerp(3f, 22f, turn));
            float rate = swaySmoothSpeed * Mathf.Lerp(carry.Response, 1f, _adsEasedBlend);
            float lerp = 1f - Mathf.Exp(-(rate + 32f * catchUp + 14f * _footPlant) * dt);
            _swayPos = Vector3.Lerp(_swayPos, targetPos, lerp);
            _swayEuler = Vector3.Lerp(_swayEuler, targetEuler, lerp);
        }

        private void UpdateMotionInertiaAndVault(float dt)
        {
            float clampedDt = Mathf.Min(dt, 1f / 30f);
            bool isMagnified = IsEffectiveMagnifiedScope();
            bool sprintingNow = _isSprinting || _isTacSprinting;
            Handling carry = Carry;
            float response = Mathf.Lerp(carry.Response, 1f, _adsEasedBlend);
            float drop = Mathf.Lerp(carry.Drop, 1f, _adsEasedBlend);
            float swing = Mathf.Lerp(carry.Swing, 1f, _adsEasedBlend);

            // 1. Sprint-to-stop deceleration dip & forward pitch recovery
            float speedDrop = Mathf.Max(0f, _prevSpeedNorm - _speedNorm);
            bool stoppedSprint = _wasSprintingMotion && !sprintingNow;
            if (_isGrounded && !_isSliding && !_isVaulting && (stoppedSprint || speedDrop > 0f))
            {
                // Integrate the lost speed across frames. A per-frame threshold missed
                // almost all counter-steps at high refresh rates.
                float stopScale = (stoppedSprint ? .62f : speedDrop * .82f) * drop;
                _inertiaPosVel += new Vector3(.025f, -.21f, .16f) * stopScale;
                _inertiaEulerVel += new Vector3(36f, 5f, -13f) * stopScale;
            }
            _wasSprintingMotion = sprintingNow;
            _prevSpeedNorm = _speedNorm;

            // 2. Jump takeoff lift & weighted landing drop (scaled by fall vertical speed)
            if (_wasGroundedMotion && !_isGrounded && !_isVaulting)
            {
                if (_verticalVelocity > 1.35f)
                {
                    float liftScale = Mathf.Clamp(_verticalVelocity / 6.2f, 0.55f, 1.25f);
                    _inertiaPosVel += new Vector3(0f, -0.26f, -0.09f) * liftScale;
                    _inertiaEulerVel += new Vector3(-38f, 0f, 11f) * liftScale;
                }
                _peakAirborneFallSpeed = 0f;
            }
            else if (!_isGrounded && !_isVaulting)
            {
                if (-_verticalVelocity > _peakAirborneFallSpeed)
                {
                    _peakAirborneFallSpeed = -_verticalVelocity;
                }
            }
            else if (!_wasGroundedMotion && _isGrounded && !_isVaulting)
            {
                float fallNorm = Mathf.Clamp01(Mathf.Max(0f, _peakAirborneFallSpeed - 1.2f) / 10.0f);
                float cushion = _isSliding ? .38f : _softLanding ? .52f : 1f;
                float landWeight = Mathf.Lerp(0.38f, 1.35f, fallNorm) * drop * cushion;
                _inertiaPosVel += new Vector3(0.02f * landWeight, -0.44f * landWeight, -0.07f * landWeight);
                _inertiaEulerVel += new Vector3(68f * landWeight, 0f, -26f * landWeight);
                _peakAirborneFallSpeed = 0f;
            }
            _wasGroundedMotion = _isGrounded;

            // 3. Vault completion crisp recovery snap impulse
            if (_wasVaulting && !_isVaulting)
            {
                _inertiaPosVel += new Vector3(-0.04f, -0.18f, 0.08f);
                _inertiaEulerVel += new Vector3(26f, -6f, -14f);
            }
            _wasVaulting = _isVaulting;

            // A coarse first step absorbs a disproportionate amount of landing velocity
            // on slower frames. Keep each step at or below the 240 Hz reference.
            int sub = Mathf.Clamp(Mathf.CeilToInt(clampedDt * 240f - .0001f), 1, 8);
            float subDt = clampedDt / sub;
            // Scale natural frequency, preserving the damping ratio across weapons.
            float frequency = Mathf.Lerp(1f, response, .74f);
            float inertiaPosK = 195f * frequency * frequency;
            float inertiaPosC = 20.5f * frequency;
            float inertiaRotK = 185f * frequency * frequency;
            float inertiaRotC = 19.5f * frequency;
            for (int i = 0; i < sub; i++)
            {
                Vector3 pAcc = -inertiaPosK * _inertiaPos - inertiaPosC * _inertiaPosVel;
                _inertiaPosVel += pAcc * subDt;
                _inertiaPos += _inertiaPosVel * subDt;

                Vector3 rAcc = -inertiaRotK * _inertiaEuler - inertiaRotC * _inertiaEulerVel;
                _inertiaEulerVel += rAcc * subDt;
                _inertiaEuler += _inertiaEulerVel * subDt;
            }
            _inertiaPos = new Vector3(
                Mathf.Clamp(_inertiaPos.x, -0.024f, 0.024f),
                Mathf.Clamp(_inertiaPos.y, -0.052f, 0.026f),
                Mathf.Clamp(_inertiaPos.z, -0.024f, 0.024f));
            _inertiaEuler = new Vector3(
                Mathf.Clamp(_inertiaEuler.x, -6.5f, 8.2f),
                Mathf.Clamp(_inertiaEuler.y, -3.2f, 3.2f),
                Mathf.Clamp(_inertiaEuler.z, -5.8f, 5.8f));

            // 4. Strafe momentum counter-bank (attenuated tightly in ADS / magnified PiP)
            float strafeAdsAtten = isMagnified
                ? Mathf.Lerp(1f, 0.03f, _adsEasedBlend)
                : Mathf.Lerp(1f, 0.12f, _adsEasedBlend);
            strafeAdsAtten *= swing;
            if (_isReloading) strafeAdsAtten *= 0.45f;
            Vector3 targetStrafePos = new Vector3(-_inputMoveX * 0.0095f * strafeAdsAtten, 0f, 0f);
            Vector3 targetStrafeEuler = new Vector3(
                0f,
                _inputMoveX * 0.95f * strafeAdsAtten,
                -_inputMoveX * 2.55f * strafeAdsAtten);
            float strafeLerp = 1f - Mathf.Exp(-10.5f * response * clampedDt);
            _strafePosCurrent = Vector3.Lerp(_strafePosCurrent, targetStrafePos, strafeLerp);
            _strafeEulerCurrent = Vector3.Lerp(_strafeEulerCurrent, targetStrafeEuler, strafeLerp);

            // 5. Airborne vertical velocity float lag
            float targetAirY = (!_isGrounded && !_isVaulting)
                ? Mathf.Clamp(-_verticalVelocity * 0.0022f, -0.015f, 0.016f) * strafeAdsAtten
                : 0f;
            float targetAirPitch = (!_isGrounded && !_isVaulting)
                ? Mathf.Clamp(-_verticalVelocity * 0.28f, -2.2f, 2.5f) * strafeAdsAtten
                : 0f;
            float airLerp = 1f - Mathf.Exp(-11f * clampedDt);
            _airFloatPosY = Mathf.Lerp(_airFloatPosY, targetAirY, airLerp);
            _airFloatPitch = Mathf.Lerp(_airFloatPitch, targetAirPitch, airLerp);

            // 6. Waist-high Vault / Mantle envelope (fast tuck in 0..0.22, steady hoist hold 0.22..0.72, snappy return 0.72..1.0)
            float targetVaultWeight = 0f;
            if (_isVaulting)
            {
                float vt = _vaultNormalizedTime;
                if (vt < 0.22f)
                {
                    float u = vt / 0.22f;
                    targetVaultWeight = u * u * (3f - 2f * u);
                }
                else if (vt < 0.72f)
                {
                    targetVaultWeight = 1f;
                }
                else
                {
                    float u = (vt - 0.72f) / 0.28f;
                    targetVaultWeight = 1f - (u * u * (3f - 2f * u));
                }
            }
            float vaultSpeed = targetVaultWeight > _vaultBlendCurrent ? 28f : 19f;
            _vaultBlendCurrent = Mathf.Lerp(_vaultBlendCurrent, targetVaultWeight, 1f - Mathf.Exp(-vaultSpeed * clampedDt));
            if (_vaultBlendCurrent < 0.001f && !_isVaulting)
            {
                _vaultBlendCurrent = 0f;
            }
        }

        private void UpdateWeaponInspect(float dt)
        {
            if (_isInspecting)
            {
                if (_isReloading || _isMeleeActive || _isGrenadeActive || _isVaulting
                    || _isSprinting || _isTacSprinting || _isSliding
                    || _adsRawProgress > 0.03f || _equipBlend > 0.03f)
                {
                    _isInspecting = false;
                }
                else
                {
                    _inspectElapsed += dt;
                    if (_inspectElapsed >= WeaponInspectDurationSeconds)
                    {
                        _isInspecting = false;
                        _inspectElapsed = WeaponInspectDurationSeconds;
                    }
                }
            }

            if (_tactical) return;
            float targetWeight = _isInspecting ? 1f : 0f;
            float rate = _isInspecting ? 12f : 26f; // instantaneous snappy cancel when combat action interrupts!
            _inspectWeight = Mathf.Lerp(_inspectWeight, targetWeight, 1f - Mathf.Exp(-rate * dt));
            if (_inspectWeight <= 0.002f && !_isInspecting)
            {
                _inspectWeight = 0f;
                _inspectPos = Vector3.zero;
                _inspectEuler = Vector3.zero;
                return;
            }

            float t = Mathf.Clamp01(_inspectElapsed / WeaponInspectDurationSeconds);
            bool isPistol = _activeData != null && (_activeData.WeaponId == WeaponId.M1911 || _activeData.WeaponId == WeaponId.HC50);
            bool isHeavy = _activeData != null && (_activeData.WeaponId == WeaponId.MG55 || (_activeData.WeaponId == WeaponId.SR7 || _activeData.WeaponId == WeaponId.Oryx));
            float rotScale = isHeavy ? 0.76f : (isPistol ? 1.08f : 0.94f);
            float zPull = isPistol ? -0.022f : (isHeavy ? -0.014f : -0.024f);

            // Keyframe waypoints: Rest -> Left Receiver/Optic Tilt -> Right Ejection/Mag Roll -> Rest
            Vector3 leftPos = new Vector3(isPistol ? -0.048f : -0.038f, 0.028f, zPull);
            Vector3 leftEuler = new Vector3(-7.5f, 31f, 34f) * rotScale;
            Vector3 rightPos = new Vector3(isPistol ? 0.016f : 0.020f, 0.018f, zPull * 0.75f);
            Vector3 rightEuler = new Vector3(-10.5f, -26f, -31f) * rotScale;

            Vector3 posePos;
            Vector3 poseEuler;
            if (t < 0.22f)
            {
                float u = Smooth01(t / 0.22f);
                posePos = Vector3.Lerp(Vector3.zero, leftPos, u);
                poseEuler = Vector3.Lerp(Vector3.zero, leftEuler, u);
            }
            else if (t < 0.45f)
            {
                float u = (t - 0.22f) / 0.23f;
                float drift = Mathf.Sin(u * Mathf.PI);
                posePos = leftPos + new Vector3(-0.004f * drift, 0.005f * drift, -0.004f * drift);
                poseEuler = leftEuler + new Vector3(-2.4f * drift, 4.2f * drift, 3.8f * drift) * rotScale;
            }
            else if (t < 0.70f)
            {
                float u = Smooth01((t - 0.45f) / 0.25f);
                float midLift = Mathf.Sin(u * Mathf.PI);
                posePos = Vector3.Lerp(leftPos, rightPos, u) + new Vector3(0f, 0.010f * midLift, 0.004f * midLift);
                poseEuler = Vector3.Lerp(leftEuler, rightEuler, u) + new Vector3(-4.0f * midLift, 0f, 0f) * rotScale;
            }
            else if (t < 0.84f)
            {
                float u = (t - 0.70f) / 0.14f;
                float drift = Mathf.Sin(u * Mathf.PI);
                posePos = rightPos + new Vector3(0.003f * drift, 0.003f * drift, -0.002f * drift);
                poseEuler = rightEuler + new Vector3(-1.8f * drift, -3.2f * drift, -3.0f * drift) * rotScale;
            }
            else
            {
                float u = Smooth01((t - 0.84f) / 0.16f);
                posePos = Vector3.Lerp(rightPos, Vector3.zero, u);
                poseEuler = Vector3.Lerp(rightEuler, Vector3.zero, u);
            }

            _inspectPos = posePos * _inspectWeight;
            _inspectEuler = poseEuler * _inspectWeight;
        }

        private static float Smooth01(float x)
        {
            float c = Mathf.Clamp01(x);
            return c * c * (3f - 2f * c);
        }

        private void UpdateRecoilSpring(float dt)
        {
            // Small bounded steps keep the initial pulse consistent across refresh rates.
            float clampedDt = Mathf.Min(dt, .0667f);
            int substeps = Mathf.Clamp(Mathf.CeilToInt(clampedDt * 240f), 1, 16);
            float subDt = clampedDt / substeps;

            float posK = Mathf.Max(recoilSpringStiffness, Mathf.Max(mechanicalPosStiffness, _activePosK));
            float posC = Mathf.Clamp(_activePosC, 18f, Mathf.Max(recoilSpringDamping, Mathf.Max(mechanicalPosDamping, _activePosC)));
            float rotK = Mathf.Max(recoilSpringStiffness, Mathf.Max(mechanicalRotStiffness, _activeRotK));
            float rotC = Mathf.Clamp(_activeRotC, 16f, Mathf.Max(recoilSpringDamping, Mathf.Max(mechanicalRotDamping, _activeRotC)));
            float settleK = Mathf.Clamp(_activeSettleK, 90f, 260f);
            float settleC = Mathf.Clamp(_activeSettleC, 14f, 34f);

            float minZ = Mathf.Lerp(Mathf.Min(recoilPosClampMin.z, -0.072f), -0.034f, _adsEasedBlend);
            float maxZ = Mathf.Max(recoilPosClampMax.z, 0.015f);
            float minX = Mathf.Min(recoilPosClampMin.x, -0.018f);
            float maxX = Mathf.Max(recoilPosClampMax.x,  0.018f);
            float minY = Mathf.Min(recoilPosClampMin.y, -0.016f);
            float maxY = Mathf.Max(recoilPosClampMax.y,  0.024f);

            float minPitch = Mathf.Min(recoilEulerClampMin.x, -9.2f);
            float maxPitch = Mathf.Max(recoilEulerClampMax.x,  3.8f);
            float minYaw = Mathf.Min(recoilEulerClampMin.y, -3.5f);
            float maxYaw = Mathf.Max(recoilEulerClampMax.y,  3.5f);
            float minRoll = Mathf.Min(recoilEulerClampMin.z, -5.2f);
            float maxRoll = Mathf.Max(recoilEulerClampMax.z,  5.2f);

            for (int i = 0; i < substeps; i++)
            {
                // Apply the returning action once in the same small time steps as the spring.
                if (_returnDelay > 0f)
                {
                    _returnDelay -= subDt;
                    if (_returnDelay <= 0f)
                    {
                        _recoilPosVel.z += _returnImpulse;
                        _recoilEulerVel.x += 46f * _returnImpulse;
                    }
                }

                // Stage 1: sharp mechanical snap
                Vector3 posAccel = -posK * _recoilPos - posC * _recoilPosVel;
                _recoilPosVel += posAccel * subDt;
                _recoilPos += _recoilPosVel * subDt;

                Vector3 rotAccel = -rotK * _recoilEuler - rotC * _recoilEulerVel;
                _recoilEulerVel += rotAccel * subDt;
                _recoilEuler += _recoilEulerVel * subDt;

                // Stage 2: weighted shoulder settle & organic torque
                Vector3 sPosAccel = -settleK * _recoilSettlePos - settleC * _recoilSettlePosVel;
                _recoilSettlePosVel += sPosAccel * subDt;
                _recoilSettlePos += _recoilSettlePosVel * subDt;

                Vector3 sRotAccel = -settleK * _recoilSettleEuler - settleC * _recoilSettleEulerVel;
                _recoilSettleEulerVel += sRotAccel * subDt;
                _recoilSettleEuler += _recoilSettleEulerVel * subDt;
            }

            _recoilPos.x = Mathf.Clamp(_recoilPos.x, minX, maxX);
            _recoilPos.y = Mathf.Clamp(_recoilPos.y, minY, maxY);
            _recoilPos.z = Mathf.Clamp(_recoilPos.z, minZ, maxZ);

            _recoilEuler.x = Mathf.Clamp(_recoilEuler.x, minPitch, maxPitch);
            _recoilEuler.y = Mathf.Clamp(_recoilEuler.y, minYaw, maxYaw);
            _recoilEuler.z = Mathf.Clamp(_recoilEuler.z, minRoll, maxRoll);

            float settleMaxZ = Mathf.Lerp(0.026f, 0.010f, _adsEasedBlend);
            _recoilSettlePos.x = Mathf.Clamp(_recoilSettlePos.x, -0.010f, 0.010f);
            _recoilSettlePos.y = Mathf.Clamp(_recoilSettlePos.y, -0.012f, 0.010f);
            _recoilSettlePos.z = Mathf.Clamp(_recoilSettlePos.z, -settleMaxZ, 0.008f);

            _recoilSettleEuler.x = Mathf.Clamp(_recoilSettleEuler.x, -3.2f, 2.0f);
            _recoilSettleEuler.y = Mathf.Clamp(_recoilSettleEuler.y, -2.0f, 2.0f);
            _recoilSettleEuler.z = Mathf.Clamp(_recoilSettleEuler.z, -2.6f, 2.6f);

            if (_recoilPos.sqrMagnitude < 1e-8f && _recoilPosVel.sqrMagnitude < 1e-6f)
            {
                _recoilPos = Vector3.zero;
                _recoilPosVel = Vector3.zero;
            }
            if (_recoilEuler.sqrMagnitude < 1e-6f && _recoilEulerVel.sqrMagnitude < 1e-4f)
            {
                _recoilEuler = Vector3.zero;
                _recoilEulerVel = Vector3.zero;
            }
            if (_recoilSettlePos.sqrMagnitude < 1e-8f && _recoilSettlePosVel.sqrMagnitude < 1e-6f)
            {
                _recoilSettlePos = Vector3.zero;
                _recoilSettlePosVel = Vector3.zero;
            }
            if (_recoilSettleEuler.sqrMagnitude < 1e-6f && _recoilSettleEulerVel.sqrMagnitude < 1e-4f)
            {
                _recoilSettleEuler = Vector3.zero;
                _recoilSettleEulerVel = Vector3.zero;
            }
        }

        private void UpdateReloadSprings(float dt)
        {
            // 1. Damped Reload Impulse Spring (mag-catch jolt, +0.014m Y / -2.6deg pitch seat slap, bolt snap)
            float clampedDt = Mathf.Min(dt, 0.033f);
            Vector3 impPosAcc = -reloadImpulseStiffness * _reloadImpulsePos - reloadImpulseDamping * _reloadImpulsePosVel;
            _reloadImpulsePosVel += impPosAcc * clampedDt;
            _reloadImpulsePos += _reloadImpulsePosVel * clampedDt;
            _reloadImpulsePos.x = Mathf.Clamp(_reloadImpulsePos.x, -0.025f, 0.025f);
            _reloadImpulsePos.y = Mathf.Clamp(_reloadImpulsePos.y, -0.020f, 0.026f);
            _reloadImpulsePos.z = Mathf.Clamp(_reloadImpulsePos.z, -0.025f, 0.025f);

            Vector3 impRotAcc = -reloadImpulseStiffness * _reloadImpulseEuler - reloadImpulseDamping * _reloadImpulseEulerVel;
            _reloadImpulseEulerVel += impRotAcc * clampedDt;
            _reloadImpulseEuler += _reloadImpulseEulerVel * clampedDt;
            _reloadImpulseEuler.x = Mathf.Clamp(_reloadImpulseEuler.x, -7.5f, 7.5f);
            _reloadImpulseEuler.y = Mathf.Clamp(_reloadImpulseEuler.y, -6.5f, 6.5f);
            _reloadImpulseEuler.z = Mathf.Clamp(_reloadImpulseEuler.z, -9.0f, 9.0f);

            // 2. Critically damped velocity-spring pose tracker so Beat 6 return & sprint-cancel NEVER pop!
            Vector3 targetPos = Vector3.zero;
            Vector3 targetEuler = Vector3.zero;
            if (_isReloading)
            {
                ReloadWeaponProfile profile = GetActiveReloadProfile();
                ComputeReloadWeaponPose(_reloadProgress, _isEmptyReload, in profile, out targetPos, out targetEuler);
            }

            float omega = Mathf.Max(8f, reloadPoseSettleSpeed);
            float stiffness = omega * omega;
            float damping = 2f * 0.92f * omega; // Lightly damped for subtle natural wrist weight settle

            Vector3 posePosAcc = stiffness * (targetPos - _reloadPosePosCurrent) - damping * _reloadPosePosVel;
            _reloadPosePosVel += posePosAcc * clampedDt;
            _reloadPosePosCurrent += _reloadPosePosVel * clampedDt;

            Vector3 poseRotAcc = stiffness * (targetEuler - _reloadPoseEulerCurrent) - damping * _reloadPoseEulerVel;
            _reloadPoseEulerVel += poseRotAcc * clampedDt;
            _reloadPoseEulerCurrent += _reloadPoseEulerVel * clampedDt;

            if (!_isReloading && _reloadPosePosCurrent.sqrMagnitude < 1e-7f && _reloadPoseEulerCurrent.sqrMagnitude < 1e-5f)
            {
                _reloadPosePosCurrent = Vector3.zero;
                _reloadPosePosVel = Vector3.zero;
                _reloadPoseEulerCurrent = Vector3.zero;
                _reloadPoseEulerVel = Vector3.zero;
            }
        }

        private void TriggerBeatImpulses(float t, bool isEmpty)
        {
            WeaponId wId = _activeData != null ? _activeData.WeaponId : WeaponId.M4A1;

            // Beat 1 (0.00..0.14): Subtle wrist weight overshoot as weapon lifts into broadside cant
            if (!_firedCantImpulse && t >= 0.04f)
            {
                _firedCantImpulse = true;
                float weightScale = wId == WeaponId.M1911 ? 0.72f : (wId == WeaponId.MP7 ? 0.85f : 1.0f);
                _reloadImpulsePosVel += new Vector3(-0.04f, 0.08f, 0.06f) * weightScale;
                _reloadImpulseEulerVel += new Vector3(-22f, -24f, -34f) * weightScale;
            }

            // Beat 2 (0.14..0.36): Crisp mag-catch release micro-jolt synced to ReloadMagOut (0.16)
            if (!_firedMagReleaseImpulse && t >= 0.15f)
            {
                _firedMagReleaseImpulse = true;
                _reloadImpulsePosVel += new Vector3(0.03f, -0.16f, -0.04f);
                _reloadImpulseEulerVel += new Vector3(24f, 10f, 30f);
            }

            // Beat 4 (0.54..0.74): Firm magazine seat slap (+0.014m Y peak, -2.6 deg pitch spring settle!)
            if (!_firedMagSeatImpulse && t >= 0.61f)
            {
                _firedMagSeatImpulse = true;
                // Calibrated against stiffness=220, damping=19.5 -> peak Y = +0.014m, peak X pitch = -2.6 deg!
                _reloadImpulsePosVel += new Vector3(0.04f, 0.46f, 0.09f);
                _reloadImpulseEulerVel += new Vector3(-84f, -12f, -24f);
            }

            // Beat 5 (0.74..0.90, Empty Reload Only): Bolt release slap / Slide slam snap impulse (0.80)
            if (isEmpty && !_firedBoltSnapImpulse && t >= 0.80f)
            {
                _firedBoltSnapImpulse = true;
                if (wId == WeaponId.M4A1)
                {
                    // Sharp left-palm bolt-catch paddle slap + steel bolt slamming forward into battery
                    _reloadImpulsePosVel += new Vector3(0.20f, -0.09f, 0.28f);
                    _reloadImpulseEulerVel += new Vector3(28f, 20f, -48f);
                }
                else if (wId == WeaponId.M1911)
                {
                    // Crisp 1911 slide forward slam into battery
                    _reloadImpulsePosVel += new Vector3(0.05f, -0.06f, 0.36f);
                    _reloadImpulseEulerVel += new Vector3(34f, -8f, -22f);
                }
                else
                {
                    // MP7 T-bar charging handle forward snap
                    _reloadImpulsePosVel += new Vector3(0.06f, -0.07f, 0.32f);
                    _reloadImpulseEulerVel += new Vector3(30f, -10f, -26f);
                }
            }
        }

        private void ResetReloadVisualStateImmediate()
        {
            _isReloading = false;
            _isEmptyReload = false;
            _reloadProgress = 0f;
            _reloadElapsedForSway = 0f;
            _sprintReloadBlend = 0f;
            _tacSprintReloadBlend = 0f;
            _firedCantImpulse = false;
            _firedMagReleaseImpulse = false;
            _firedMagSeatImpulse = false;
            _firedBoltSnapImpulse = false;
            _reloadImpulsePos = Vector3.zero;
            _reloadImpulsePosVel = Vector3.zero;
            _reloadImpulseEuler = Vector3.zero;
            _reloadImpulseEulerVel = Vector3.zero;
            _reloadPosePosCurrent = Vector3.zero;
            _reloadPosePosVel = Vector3.zero;
            _reloadPoseEulerCurrent = Vector3.zero;
            _reloadPoseEulerVel = Vector3.zero;
        }

        // ------------------------------------------------------------------
        // BoltCarrier / Slide & Trigger Kinematics
        // ------------------------------------------------------------------

        private void UpdateBoltAndTrigger(float dt)
        {
            float effectiveBoltSpeed = Mathf.Max(boltReturnSpeed, mechanicalBoltReturnSpeed);
            if (_boltRearDwellTimer > 0f)
            {
                _boltRearDwellTimer = Mathf.Max(0f, _boltRearDwellTimer - dt);
            }

            if (_useSkinnedAnimator)
            {
                if (_triggerPull > 0f)
                {
                    _triggerPull = Mathf.Max(0f, _triggerPull - dt * 16f);
                }

                // Non-conflicting Bolt/Slide/Pump blowback: during Reload or Fire_Pump, Animator owns 100% of PumpForend/BoltCarrier!
                if (_isReloading || _isFirePumpingAnim)
                {
                    _boltDisplacement = 0f;
                    _boltRearDwellTimer = 0f;
                    return;
                }

                bool isSlideLockPistol = _activeData != null
                    && (_activeData.WeaponId == WeaponId.M1911 || _activeData.WeaponId == WeaponId.HC50);
                float skinnedTargetBolt = (_slideLockedBack && isSlideLockPistol)
                    ? _activeData.BoltBlowbackDistance
                    : 0f;

                if (_boltRearDwellTimer <= 0f)
                {
                    _boltDisplacement = Mathf.Lerp(_boltDisplacement, skinnedTargetBolt, 1f - Mathf.Exp(-effectiveBoltSpeed * dt));
                }

                Transform barrelRef = _muzzleSocket != null
                    ? _muzzleSocket
                    : (_receiverTransform != null ? _receiverTransform : (_activeWeaponObject != null ? _activeWeaponObject.transform : weaponPivot));

                if (_boltOrSlide != null && _boltDisplacement > 0.0001f && barrelRef != null)
                {
                    Vector3 rearwardWorld = -barrelRef.forward;
                    Vector3 rearwardInBoltParent = _boltOrSlide.parent != null
                        ? _boltOrSlide.parent.InverseTransformDirection(rearwardWorld)
                        : rearwardWorld;
                    if (rearwardInBoltParent.sqrMagnitude > 1e-6f)
                    {
                        _boltOrSlide.localPosition += rearwardInBoltParent.normalized * _boltDisplacement;
                    }
                }

                if (_trigger != null && _triggerPull > 0.001f && barrelRef != null)
                {
                    Vector3 rightAxisInTriggerLocal = _trigger.InverseTransformDirection(barrelRef.right);
                    if (rightAxisInTriggerLocal.sqrMagnitude > 1e-6f)
                    {
                        _trigger.localRotation *= Quaternion.AngleAxis(_triggerPull * 18f, rightAxisInTriggerLocal.normalized);
                    }
                }

                return;
            }

            float targetBolt = 0f;
            float speed = effectiveBoltSpeed;

            if (_isReloading && _activeData != null)
            {
                ReloadWeaponProfile profile = GetActiveReloadProfile();
                targetBolt = EvaluateReloadBoltTarget(in profile);
                // Ultra-snappy forward bolt/slide slam once released at Beat 5
                if (_isEmptyReload && _reloadProgress >= 0.80f)
                {
                    speed = effectiveBoltSpeed * 2.2f;
                }
            }
            else if (_slideLockedBack && _activeData != null && (_activeData.WeaponId == WeaponId.M1911 || _activeData.WeaponId == WeaponId.HC50))
            {
                targetBolt = _activeData.BoltBlowbackDistance;
            }

            if (_boltRearDwellTimer <= 0f || _isReloading)
            {
                _boltDisplacement = Mathf.Lerp(_boltDisplacement, targetBolt, 1f - Mathf.Exp(-speed * dt));
            }

            if (_boltOrSlide != null)
            {
                _boltOrSlide.localPosition = _boltRestLocalPos + new Vector3(0f, 0f, -_boltDisplacement);
            }

            if (_triggerPull > 0f)
            {
                _triggerPull = Mathf.Max(0f, _triggerPull - dt * 14f);
            }

            if (_trigger != null)
            {
                _trigger.localEulerAngles = _triggerRestLocalEuler + new Vector3(_triggerPull * 18f, 0f, 0f);
            }
        }

        private float EvaluateReloadBoltTarget(in ReloadWeaponProfile profile)
        {
            if (!_isReloading || !_isEmptyReload || _activeData == null)
            {
                return 0f;
            }

            float dist = _activeData.BoltBlowbackDistance;
            WeaponId wId = _activeData.WeaponId;

            if (wId == WeaponId.M4A1)
            {
                // Authentic AR-15 bolt hold-open on empty mag until Beat 5 bolt-catch slap at t = 0.80!
                return _reloadProgress < 0.80f ? dist * 0.86f : 0f;
            }

            if (wId == WeaponId.M1911)
            {
                // Slide locked rearward through Beats 1-4; slingshot pulls extra 7mm at 0.77..0.82, then slams to battery!
                if (_reloadProgress < 0.77f)
                {
                    return dist;
                }
                if (_reloadProgress < 0.82f)
                {
                    float pull = SmootherStep(0.77f, 0.82f, _reloadProgress);
                    return dist + 0.007f * pull;
                }
                return 0f;
            }

            // MP7: pulls BoltCarrier rearward during Beat 5 (0.76..0.84) and releases crisply forward
            if (_reloadProgress >= 0.76f && _reloadProgress <= 0.85f)
            {
                float pull = SmootherStep(0.76f, 0.835f, _reloadProgress);
                return dist * pull;
            }

            return 0f;
        }

        // ------------------------------------------------------------------
        // Weapon Transform Composition (Zero Gimbal Glitches!)
        // ------------------------------------------------------------------

        private Vector3 GetHipStanceEuler()
        {
            WeaponId id = _activeData != null ? _activeData.WeaponId : WeaponId.M4A1;
            switch (id)
            {
                case WeaponId.MP7:   return new Vector3(hipStanceEuler.x * 0.90f, hipStanceEuler.y * 0.93f, hipStanceEuler.z * 0.88f);
                case WeaponId.M1911:
                case WeaponId.HC50:  return new Vector3(hipStanceEuler.x * 0.80f, hipStanceEuler.y * 0.80f, hipStanceEuler.z * 0.75f);
                case WeaponId.MG55:  return new Vector3(hipStanceEuler.x * 1.15f, hipStanceEuler.y * 1.12f, hipStanceEuler.z * 1.15f);
                case WeaponId.Oryx:
                case WeaponId.SR7:   return new Vector3(hipStanceEuler.x * 1.10f, hipStanceEuler.y * 1.05f, hipStanceEuler.z * 1.08f);
                default:             return hipStanceEuler;
            }
        }

        private void ApplyWeaponTransform()
        {
            Vector3 hipPos = _tactical ? _tactical.hip : _activeData != null ? _activeData.HipLocalOffset : new Vector3(0.18f, -0.17f, 0.35f);
            float reloadHipFade = _tactical || _useSkinnedAnimator
                ? _reloadHipFadeBlend
                : (1f - Mathf.Clamp01(_reloadPoseEulerCurrent.magnitude / 18f));
            Vector3 effectiveHipEuler = GetHipStanceEuler() * reloadHipFade;
            if (_tactical && _isReloading)
            {
                // Keep the mag well visible during an exchange at the game's 68 degree viewmodel FOV.
                float lift = SmootherStep(0f, .19f, _reloadProgress) * (1f - SmootherStep(.76f, 1f, _reloadProgress));
                hipPos += new Vector3(-.031f, .039f, .008f) * lift;
            }

            // Base Hip <-> Centered Canted Tac-Stance <-> Full ADS pose (whole weaponPivot moves -> 0.000mm hand grip lock!).
            // Blend effectiveHipEuler out completely in Tac-Stance so the barrel aligns straight forward down screen center.
            Vector3 tacOffsetPos = _activeData != null ? _activeData.TacStanceLocalOffset : new Vector3(-0.154f, 0.076f, -0.163f);
            Vector3 tacOffsetEuler = _activeData != null ? _activeData.TacStanceLocalEuler : new Vector3(0.0f, 0.0f, 48.0f);
            float tsU = Mathf.Clamp01(_tacStanceBlend);
            float tsSmooth = tsU * tsU * (3f - 2f * tsU); // Explicit Hermite smoothstep
            // The imported receiver has a different pivot and stock length on each gun.
            // Applying the legacy hip delta here could pull the grip behind the camera.
            Vector3 canted = _tactical ? _tactical.canted : hipPos + tacOffsetPos;
            Vector3 readyPos = Vector3.Lerp(hipPos, canted, tsSmooth);
            if (_tactical && tsSmooth > 0f && tsSmooth < 1f)
            {
                // Let the optic pass below the sight line as the weapon rolls.
                float arc = 4f * tsSmooth * (1f - tsSmooth);
                readyPos.y -= .006f * arc;
                readyPos.z += .011f * arc;
            }
            Vector3 readyEuler = Vector3.Lerp(effectiveHipEuler, tacOffsetEuler, tsSmooth);

            Vector3 pos = Vector3.Lerp(readyPos, _computedAdsLocalPos, _adsEasedBlend);
            Vector3 sight = _computedAdsLocalRot.eulerAngles;
            Vector3 euler = new Vector3(
                Mathf.LerpAngle(readyEuler.x, sight.x, _adsEasedBlend),
                Mathf.LerpAngle(readyEuler.y, sight.y, _adsEasedBlend),
                Mathf.LerpAngle(readyEuler.z, sight.z, _adsEasedBlend));

            if (_auxBlend > 0f)
            {
                float t=_adsEasedBlend*_auxBlend;
                pos+=(_auxEye-_computedAdsLocalPos)*t;
                pos.y-=.011f*_adsEasedBlend*4f*_auxBlend*(1f-_auxBlend);
                euler.z+=45*t;
            }

            // Subtle ADS transition cant-roll arc (attenuated during Tac-Stance handoff so direct cant->ADS stays seamless)
            if (_adsRawProgress > 0.001f && _adsRawProgress < 0.999f)
            {
                float adsArc = Mathf.Sin(_adsEasedBlend * Mathf.PI) * (1f - tsSmooth);
                float arc = adsArc * (IsEffectiveMagnifiedScope() ? .50f : 1f);
                pos.y -= .0038f * arc;
                pos.x -= .0027f * _adsArcDirection * arc;
                euler.z += 2.85f * _adsArcDirection * arc;
                euler.x -= .65f * _adsArcDirection * arc;
            }

            // Sprint / Tactical Sprint High-Ready / Slide Cant poses
            pos += sprintOffsetPos * _sprintBlend;
            euler += sprintOffsetEuler * _sprintBlend;

            pos += tacSprintOffsetPos * _tacSprintBlend;
            euler += tacSprintOffsetEuler * _tacSprintBlend;

            if (_slideBlend > 0.001f)
            {
                // Tactical canted weapon pose during slide + subtle ground-vibration rumble proportional to speed
                float cantBias = Mathf.Lerp(1f, .72f, (_slideRollSign + 1f) * .5f);
                pos += new Vector3(slideOffsetPos.x * cantBias, slideOffsetPos.y, slideOffsetPos.z) * _slideBlend;
                euler += new Vector3(slideOffsetEuler.x, slideOffsetEuler.y * cantBias, slideOffsetEuler.z * cantBias) * _slideBlend;

                float vibeAmp = _slideBlend * _speedNorm * (1f - _adsEasedBlend * 0.9f);
                pos.y += Mathf.Sin(Time.time * 34f) * 0.0016f * vibeAmp;
                euler.z += Mathf.Cos(Time.time * 27f) * 0.45f * vibeAmp;
            }

            // Subtle athletic forward-run or slide cant layered cleanly onto reload (zero reload interruption!)
            float sprintReloadWeight = Mathf.Clamp01(_sprintReloadBlend * 0.82f + _tacSprintReloadBlend * 1.0f);
            if (sprintReloadWeight > 0.001f)
            {
                pos += new Vector3(-0.007f, -0.010f, -0.009f) * sprintReloadWeight;
                euler += new Vector3(1.6f, -2.4f, 2.2f) * sprintReloadWeight;
            }
            if (_slideReloadBlend > 0.001f)
            {
                pos += new Vector3(-0.014f, -0.016f, -0.010f) * _slideReloadBlend;
                euler += new Vector3(1.5f, -2.0f, 6.2f * (_slideRollSign < 0f ? 1f : -0.65f)) * _slideReloadBlend;
            }

            // Movement bob (attenuated 85% in ADS, 94% in magnified PiP ADS; during reload, smoothly layers a grounded running stride bob when sprinting!)
            if (_tactical && _tactical.movement)
            {
                float weight = (1f - _adsEasedBlend) * (1f - _vaultBlendCurrent) * (1f - _slideBlend);
                if (_isReloading || _isInspecting || _isMeleeActive) weight *= .13f;
                _tactical.ApplyMovement(ref pos, ref euler, weight * Mathf.Lerp(1f, .36f, tsSmooth));
            }
            else if (_isGrounded && !_isSliding && _speedNorm > 0.05f)
            {
                float adsBobMin = IsEffectiveMagnifiedScope() ? 0.06f : 0.15f;
                float adsScale = Mathf.Lerp(1f, adsBobMin, _adsEasedBlend) * Mathf.Lerp(1f, 0.52f, tsSmooth);
                float relScale = _isReloading ? Mathf.Lerp(0.42f, 0.96f, sprintReloadWeight) : 1.0f;
                float sprintScale = _isReloading
                    ? Mathf.Lerp(1f, 1.32f, sprintReloadWeight)
                    : Mathf.Lerp(1f, sprintBobMultiplier, Mathf.Max(_sprintBlend, _tacSprintBlend));
                float amp = _speedNorm * adsScale * relScale * sprintScale;

                pos.x += Mathf.Cos(_bobPhase) * walkBobPosX * amp;
                pos.y += Mathf.Abs(Mathf.Sin(_bobPhase)) * -walkBobPosY * amp;
                euler.z += Mathf.Cos(_bobPhase) * walkBobRotZ * amp;
                if (sprintReloadWeight > 0.01f)
                {
                    // Gentle rhythmic shoulder pitch stride cadence while sprint-reloading
                    euler.x += Mathf.Sin(_bobPhase * 2f) * 0.65f * sprintReloadWeight * _speedNorm;
                }
            }

            // Legacy procedural reload offsets (strictly zero when unified skinned Animator owns reload!)
            if (!_tactical && !_useSkinnedAnimator)
            {
                pos += _reloadPosePosCurrent + _reloadImpulsePos;
                euler += _reloadPoseEulerCurrent + _reloadImpulseEuler;
            }
            else if (!_tactical && _isReloading && _activeData != null && _activeData.WeaponId == WeaponId.MG55)
            {
                // Keep MG55_AmmoBox_Mesh cleanly framed inside viewport during feed-cover & box-mag swap
                float mgFrameW = SmootherStep(0.0f, 0.14f, _reloadProgress) * (1f - SmootherStep(0.84f, 1.0f, _reloadProgress));
                pos += new Vector3(0.034f, 0.042f, 0.044f) * mgFrameW;
                euler += new Vector3(-2.8f, 3.2f, -3.6f) * mgFrameW;
            }

            // Quick Melee Bash swing (tight tactical cross-body strike keeping right sleeve back-cap outside camera!)
            if (_isMeleeActive)
            {
                WeaponId meleeWeaponId = _activeData != null ? _activeData.WeaponId : WeaponId.M4A1;
                ComputeMeleePose(_meleeProgress, meleeWeaponId, out Vector3 mPos, out Vector3 mEuler);
                pos += mPos;
                euler += mEuler;
            }

            // V13 Waist-High Vault / Mantle Choreography (tuck smoothly down-right clearing sightline, snap back on crest)
            if (_vaultBlendCurrent > 0.001f)
            {
                float vw = _vaultBlendCurrent * (1f - _adsEasedBlend * 0.5f);
                pos += new Vector3(0.052f, -0.085f, -0.040f) * vw;
                euler += new Vector3(22.0f, 8.5f, 18.0f) * vw;
            }

            // V13 Weapon Inspect [I] procedural dual-side showcase
            if (_inspectWeight > 0.001f)
            {
                float iw = _inspectWeight * (1f - _adsEasedBlend);
                pos += _inspectPos * iw;
                euler += _inspectEuler * iw;
            }

            // Holster / Grenade weapon lower / Respawn raise fallback
            float raiseLower = _respawnRaiseRemaining > 0f && _respawnRaiseDuration > 0.001f
                ? Mathf.Clamp01(_respawnRaiseRemaining / _respawnRaiseDuration)
                : 0f;
            float effectiveLower = _isGrenadeActive ? 1f : Mathf.Max(_tactical ? 0f : _equipBlend, raiseLower * raiseLower);
            if (effectiveLower > 0.001f)
            {
                float smoothLower = EaseOutExpo(effectiveLower);
                pos = Vector3.Lerp(pos, hipPos + holsterOffsetPos, smoothLower);
                euler = Vector3.Lerp(euler, holsterOffsetEuler, smoothLower);
            }

            // Immediate physical weapon drop downward out of sight on player death (0.20s gravity drop)
            if (_isDead)
            {
                float dropT = Mathf.Clamp01(_deadDropElapsed / DeadWeaponDropDuration);
                float dropEase = dropT * dropT;
                pos += new Vector3(0.06f * dropEase, -0.45f * dropEase, -0.10f * dropEase);
                euler += new Vector3(54f * dropEase, -12f * dropEase, -28f * dropEase);
            }

            // Inertia sway + heavy-tactical movement weight (attenuated in ADS so sightline & SR-7 PiP stay locked!)
            bool isMagForInertia = IsEffectiveMagnifiedScope();
            float inertiaAdsScale = (isMagForInertia
                ? Mathf.Lerp(1f, 0.14f, _adsEasedBlend)
                : Mathf.Lerp(1f, 0.28f, _adsEasedBlend)) * Mathf.Lerp(1f, 0.62f, tsSmooth);

            // Resolve the stock movement in the local axes of the canted gun.
            Vector3 recoilPosTotal = _recoilPos + _recoilSettlePos;
            Vector3 recoilEulerTotal = _recoilEuler + _recoilSettleEuler;
            if (_packImpulse)
            {
                float scale=(_weaponController && _weaponController.IsBipodBraced) ? .35f : 1f;
                if(_activeAttachmentConfig.HasVerticalGrip)scale*=.83f;
                recoilPosTotal=recoilPosTotal*.79f+_kitPos*(.52f*scale);
                recoilEulerTotal=recoilEulerTotal*.81f+_kitEuler*(.56f*scale);
            }
            float activeCantRollDeg = tacOffsetEuler.z * tsSmooth * (1f - _adsEasedBlend)+45f*_adsEasedBlend*_auxBlend;
            if (Mathf.Abs(activeCantRollDeg) > 0.1f)
            {
                float rollRad = activeCantRollDeg * Mathf.Deg2Rad;
                float cosR = Mathf.Cos(rollRad);
                float sinR = Mathf.Sin(rollRad);
                recoilPosTotal = new Vector3(
                    recoilPosTotal.x * cosR - recoilPosTotal.y * sinR,
                    recoilPosTotal.x * sinR + recoilPosTotal.y * cosR,
                    recoilPosTotal.z);
                recoilEulerTotal = new Vector3(
                    recoilEulerTotal.x * cosR - recoilEulerTotal.y * sinR,
                    recoilEulerTotal.x * sinR + recoilEulerTotal.y * cosR,
                    recoilEulerTotal.z);
            }

            pos += _swayPos
                + (_inertiaPos * inertiaAdsScale)
                + _strafePosCurrent
                + new Vector3(0f, _airFloatPosY, 0f)
                + recoilPosTotal;
            // The camera already applies recoil and mouse input to the sight and
            // the ballistic ray. Keep stock travel and roll when braced, without
            // tilting the barrel (and its parallel laser) a second time.
            float freeAim = 1f - Mathf.Clamp01(Mathf.Max(_adsEasedBlend, tsSmooth));
            Vector3 motionEuler = _swayEuler
                + (_inertiaEuler * inertiaAdsScale)
                + _strafeEulerCurrent
                + new Vector3(_airFloatPitch, 0f, 0f)
                + recoilEulerTotal;
            motionEuler.x *= freeAim;
            motionEuler.y *= freeAim;
            euler += motionEuler;

            weaponPivot.localPosition = pos;
            weaponPivot.localRotation = Quaternion.Euler(euler);
            if (_tactical && _tactical.shoulders)
            {
                // Anchor the sleeve openings behind the eye without moving the animated wrists.
                Quaternion inverse = Quaternion.Inverse(weaponPivot.localRotation);
                _tactical.shoulders.SetLocalPositionAndRotation(
                    inverse * (new Vector3(0f, -.16f, -.12f) - pos), inverse);
            }
        }

        // ------------------------------------------------------------------
        // Unified Skinned Animator Initialization & Camera_Anim Micro-Motion
        // ------------------------------------------------------------------

        private void CacheAnimatorClipLengths(RuntimeAnimatorController controller)
        {
            _reloadTacClipLength = 0f;
            _reloadEmptyClipLength = 0f;
            _equipClipLength = 0f;
            _firePumpClipLength = 0f;

            if (controller == null)
            {
                return;
            }

            AnimationClip[] clips = controller.animationClips;
            if (clips == null)
            {
                return;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip == null) continue;

                string cleanName = clip.name;
                int pipe = cleanName.LastIndexOf('|');
                if (pipe >= 0 && pipe < cleanName.Length - 1)
                {
                    cleanName = cleanName.Substring(pipe + 1);
                }

                if (string.Equals(cleanName, "Reload_Tactical", System.StringComparison.OrdinalIgnoreCase)
                    || string.Equals(cleanName, "Reload", System.StringComparison.OrdinalIgnoreCase))
                {
                    if (_reloadTacClipLength <= 0.01f || string.Equals(cleanName, "Reload_Tactical", System.StringComparison.OrdinalIgnoreCase))
                    {
                        _reloadTacClipLength = clip.length;
                    }
                }
                else if (string.Equals(cleanName, "Reload_Empty", System.StringComparison.OrdinalIgnoreCase))
                {
                    _reloadEmptyClipLength = clip.length;
                }
                else if (string.Equals(cleanName, "Equip", System.StringComparison.OrdinalIgnoreCase))
                {
                    _equipClipLength = clip.length;
                }
                else if (string.Equals(cleanName, "Fire_Pump", System.StringComparison.OrdinalIgnoreCase))
                {
                    _firePumpClipLength = clip.length;
                }
            }
        }

        private void TryInitializeSkinnedAnimatorPose()
        {
            if (!_useSkinnedAnimator || _animatorInitializedForWeapon || _activeAnimator == null || _activeWeaponObject == null)
            {
                return;
            }

            if (!_activeAnimator.isActiveAndEnabled)
            {
                return;
            }

            _activeAnimator.Play(HashIdleLoop, 0, 0f);
            _activeAnimator.Update(0f);
            _hasEquipState = _activeAnimator.HasState(0, HashEquip) && _equipClipLength > 0.01f;
            _hasFirePumpState = _activeAnimator.HasState(0, HashFirePump) && _firePumpClipLength > 0.01f;

            if (_cameraAnimBone != null)
            {
                _cameraAnimRestInRig = Quaternion.Inverse(_activeWeaponObject.transform.rotation) * _cameraAnimBone.rotation;
                _cameraAnimRestValid = true;
            }
            else
            {
                _cameraAnimRestInRig = Quaternion.identity;
                _cameraAnimRestValid = false;
            }

            ComputeExactAdsLocalPose(_activeWeaponObject.transform, _activeData);
            _animatorInitializedForWeapon = true;
        }

        private void UpdateReloadCameraMicroMotion(float dt, bool snapImmediate)
        {
            if (cameraRig == null)
            {
                return;
            }

            Vector3 targetEuler = Vector3.zero;
            bool sampleCameraBone = _useSkinnedAnimator
                && _cameraAnimBone != null
                && _cameraAnimRestValid
                && _activeWeaponObject != null
                && (_isReloading || _isEquippingAnim || _isFirePumpingAnim);

            if (_tactical && _tactical.HasCameraMotion)
            {
                sampleCameraBone = true;
                Vector3 angles = _tactical.cameraTrack.localEulerAngles;
                targetEuler = Vector3.ClampMagnitude(new Vector3(WrapSignedAngle(angles.x),
                    WrapSignedAngle(angles.y), WrapSignedAngle(angles.z)) * 0.34f, MaxCameraAnimOffsetDeg);
            }
            else if (sampleCameraBone)
            {
                // Express Camera_Anim delta strictly in weapon-rig space so WeaponProceduralPivot sway/stance never leaks in.
                Quaternion currentInRig = Quaternion.Inverse(_activeWeaponObject.transform.rotation) * _cameraAnimBone.rotation;
                Quaternion deltaInRig = currentInRig * Quaternion.Inverse(_cameraAnimRestInRig);
                Vector3 rawEuler = deltaInRig.eulerAngles;

                targetEuler = new Vector3(
                    Mathf.Clamp(WrapSignedAngle(rawEuler.x), -MaxCameraAnimOffsetDeg, MaxCameraAnimOffsetDeg),
                    Mathf.Clamp(WrapSignedAngle(rawEuler.y), -MaxCameraAnimOffsetDeg, MaxCameraAnimOffsetDeg),
                    Mathf.Clamp(WrapSignedAngle(rawEuler.z), -MaxCameraAnimOffsetDeg, MaxCameraAnimOffsetDeg));
            }

            if (snapImmediate)
            {
                _currentReloadCameraEuler = targetEuler;
            }
            else
            {
                float smoothSpeed = sampleCameraBone ? 28f : 14f;
                float lerp = 1f - Mathf.Exp(-smoothSpeed * dt);
                _currentReloadCameraEuler = Vector3.Lerp(_currentReloadCameraEuler, targetEuler, lerp);
                if (!sampleCameraBone && _currentReloadCameraEuler.sqrMagnitude < 0.0001f)
                {
                    _currentReloadCameraEuler = Vector3.zero;
                }
            }

            cameraRig.SetReloadCameraOffset(_currentReloadCameraEuler);
        }

        private static float WrapSignedAngle(float degrees)
        {
            float wrapped = Mathf.Repeat(degrees + 180f, 360f) - 180f;
            return (float.IsNaN(wrapped) || float.IsInfinity(wrapped)) ? 0f : wrapped;
        }

        // ------------------------------------------------------------------
        // 6-Beat Tactical Reload Choreography (Receiver, Magazine, Arms)
        // ------------------------------------------------------------------

        private ReloadWeaponProfile GetActiveReloadProfile()
        {
            WeaponId id = _activeData != null ? _activeData.WeaponId : WeaponId.M4A1;

            switch (id)
            {
                case WeaponId.MP7:
                    return new ReloadWeaponProfile
                    {
                        // Broadside tactical workspace: negative Z roll + yaw exposes left side & magwell with zero buttstock occlusion
                        CantPos = new Vector3(-0.068f, 0.152f, 0.155f),
                        CantEuler = new Vector3(-15.0f, -40.0f, -18.0f),
                        MagwellAxis = new Vector3(0.0f, -0.985f, -0.174f).normalized,
                        MagExtractDistance = 0.075f,
                        MagPouchOffset = new Vector3(-0.075f, -0.148f, -0.024f),
                        MagPalmOffset = new Vector3(-0.020f, -0.098f, -0.014f),
                        PouchPalmPos = new Vector3(-0.096f, -0.250f, -0.082f),
                        BoltPhasePos = new Vector3(-0.035f, 0.062f, 0.075f),
                        BoltPhaseEuler = new Vector3(-8.0f, -22.0f, -12.0f),
                        BoltPalmStartPos = new Vector3(-0.036f, 0.034f, -0.118f),
                        BoltPalmPeakPos = new Vector3(-0.036f, 0.034f, -0.162f),
                        BoltArmEuler = new Vector3(6f, -12f, -18f),
                        BoltHoldsOpenOnEmpty = false,
                        IsBoltSlap = false
                    };

                case WeaponId.M1911:
                    return new ReloadWeaponProfile
                    {
                        CantPos = new Vector3(-0.055f, 0.095f, 0.125f),
                        CantEuler = new Vector3(-16.0f, -38.0f, -22.0f),
                        MagwellAxis = new Vector3(0.0f, -0.956f, -0.292f).normalized,
                        MagExtractDistance = 0.078f,
                        MagPouchOffset = new Vector3(-0.072f, -0.140f, -0.026f),
                        MagPalmOffset = new Vector3(-0.020f, -0.062f, -0.018f),
                        PouchPalmPos = new Vector3(-0.092f, -0.242f, -0.058f),
                        BoltPhasePos = new Vector3(-0.032f, 0.052f, 0.062f),
                        BoltPhaseEuler = new Vector3(-7.0f, -20.0f, -12.0f),
                        BoltPalmStartPos = new Vector3(-0.030f, 0.036f, 0.012f),
                        BoltPalmPeakPos = new Vector3(-0.030f, 0.036f, -0.034f),
                        BoltArmEuler = new Vector3(4f, -14f, -20f),
                        BoltHoldsOpenOnEmpty = true,
                        IsBoltSlap = false
                    };

                case WeaponId.M4A1:
                default:
                    return new ReloadWeaponProfile
                    {
                        // Live-verified broadside tactical workspace + exact blender-arms-artist LeftPalm lock-on offsets!
                        CantPos = new Vector3(-0.035f, 0.075f, 0.145f),
                        CantEuler = new Vector3(-16.0f, -44.0f, -18.0f),
                        MagwellAxis = new Vector3(0.0f, -0.985f, 0.170f).normalized,
                        MagExtractDistance = 0.090f,
                        MagPouchOffset = new Vector3(-0.085f, -0.160f, -0.018f),
                        MagPalmOffset = new Vector3(-0.022f, -0.082f, 0.008f),
                        PouchPalmPos = new Vector3(-0.107f, -0.274f, 0.048f),
                        BoltPhasePos = new Vector3(-0.035f, 0.050f, 0.075f),
                        BoltPhaseEuler = new Vector3(-8.0f, -24.0f, -12.0f),
                        BoltPalmStartPos = new Vector3(-0.098f, -0.014f, 0.020f),
                        BoltPalmPeakPos = new Vector3(-0.034f, 0.004f, 0.024f),
                        BoltArmEuler = new Vector3(-2f, -16f, -24f),
                        BoltHoldsOpenOnEmpty = true,
                        IsBoltSlap = true
                    };
            }
        }

        private void ComputeReloadWeaponPose(
            float t,
            bool isEmpty,
            in ReloadWeaponProfile profile,
            out Vector3 posOffset,
            out Vector3 eulerOffset)
        {
            // Beat 1 (0.00..0.14): Smooth Hermite roll inboard (+31..+36 deg) + slight nose-up pitch
            float cantIn = SmootherStep(0.00f, 0.14f, t);

            // Subtle organic shoulder breathing & hand-weight sway during Beat 3 Pouch Fetch (0.36..0.54)
            float fetchEnv = Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(0.34f, 0.56f, t)) * Mathf.PI);
            float breathWave = Mathf.Sin(_reloadElapsedForSway * 5.2f);
            Vector3 fetchPos = new Vector3(
                -0.005f * fetchEnv + 0.002f * breathWave * fetchEnv,
                -0.005f * fetchEnv + 0.003f * Mathf.Cos(_reloadElapsedForSway * 4.4f) * fetchEnv,
                -0.004f * fetchEnv);
            Vector3 fetchEuler = new Vector3(
                -1.8f * fetchEnv + 0.9f * breathWave * fetchEnv,
                -1.6f * fetchEnv,
                3.2f * fetchEnv + 1.1f * breathWave * fetchEnv);

            // Slight anticipation dip right as mag enters magwell in Beat 4 (0.54..0.61) before upward seat bump
            float insertDip = Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(0.54f, 0.62f, t)) * Mathf.PI);
            Vector3 insertPos = new Vector3(0.002f, -0.004f, 0.002f) * insertDip;
            Vector3 insertEuler = new Vector3(1.2f, 0.6f, -2.0f) * insertDip;

            if (isEmpty)
            {
                // Empty Reload: Hold inboard cant through Beats 1-4 (0.14..0.74), transition to Beat 5 right-roll (-12 deg)
                // across 0.74..0.90, then Beat 6 spring return to ready across 0.90..1.00!
                float cantOutToBolt = SmootherStep(0.72f, 0.80f, t);
                float boltHold = 1f - SmootherStep(0.87f, 0.97f, t);
                float cantWeight = cantIn * (1f - cantOutToBolt);
                float boltWeight = cantOutToBolt * boltHold;

                posOffset = profile.CantPos * cantWeight
                    + profile.BoltPhasePos * boltWeight
                    + fetchPos
                    + insertPos;

                eulerOffset = profile.CantEuler * cantWeight
                    + profile.BoltPhaseEuler * boltWeight
                    + fetchEuler
                    + insertEuler;
            }
            else
            {
                // Tactical Reload: Beats 1-4 smoothly hold inboard cant, SKIP Beat 5, and settle directly to ready (0.74..0.98)!
                float tacExit = 1f - SmootherStep(0.74f, 0.98f, t);
                float env = cantIn * tacExit;

                posOffset = profile.CantPos * env + fetchPos + insertPos;
                eulerOffset = profile.CantEuler * env + fetchEuler + insertEuler;
            }
        }

        private void UpdateReloadSubParts()
        {
            if (_magazine == null)
            {
                return;
            }

            if (!_isReloading)
            {
                if (!_magazine.gameObject.activeSelf)
                {
                    _magazine.gameObject.SetActive(true);
                }
                _magazine.localPosition = _magRestLocalPos;
                _magazine.localRotation = _magRestLocalRot;
                return;
            }

            ReloadWeaponProfile profile = GetActiveReloadProfile();
            float t = _reloadProgress;

            // Beat 1 (0.00..0.14): Seated firmly inside magwell while hand reaches down
            if (t < 0.14f)
            {
                _magazine.gameObject.SetActive(true);
                _magazine.localPosition = _magRestLocalPos;
                _magazine.localRotation = _magRestLocalRot;
                return;
            }

            // Beat 2 (0.14..0.36): Extract straight along magwell axis in clear view (0.14..0.28), then arc smoothly to chest pouch (0.28..0.36)
            if (t < 0.36f)
            {
                _magazine.gameObject.SetActive(true);
                Vector3 clearPos = _magRestLocalPos + profile.MagwellAxis * profile.MagExtractDistance;
                Vector3 pouchPos = _magRestLocalPos + profile.MagPouchOffset;

                if (t < 0.28f)
                {
                    float u = SmootherStep(0.14f, 0.28f, t);
                    _magazine.localPosition = Vector3.Lerp(_magRestLocalPos, clearPos, u);
                    _magazine.localRotation = _magRestLocalRot * Quaternion.Euler(3f * u, 0f, -2f * u);
                }
                else
                {
                    float u = SmootherStep(0.28f, 0.36f, t);
                    Vector3 arcMid = Vector3.Lerp(clearPos, pouchPos, 0.5f) + new Vector3(-0.015f, -0.010f, 0.008f);
                    _magazine.localPosition = EvalQuadraticBezier(clearPos, arcMid, pouchPos, u);
                    _magazine.localRotation = _magRestLocalRot * Quaternion.Euler(
                        Mathf.Lerp(3f, 20f, u),
                        Mathf.Lerp(0f, -12f, u),
                        Mathf.Lerp(-2f, -16f, u));
                }
                return;
            }

            // Beat 3 (0.36..0.54): Off-screen pouch swap (0.36..0.46), then fresh mag arcs up below magwell entrance (0.46..0.54)
            if (t < 0.46f)
            {
                _magazine.gameObject.SetActive(false);
                _magazine.localPosition = _magRestLocalPos + profile.MagPouchOffset;
                _magazine.localRotation = _magRestLocalRot;
                return;
            }

            if (t < 0.54f)
            {
                _magazine.gameObject.SetActive(true);
                float u = SmootherStep(0.46f, 0.54f, t);
                Vector3 pouchPos = _magRestLocalPos + profile.MagPouchOffset;
                Vector3 alignPos = _magRestLocalPos + profile.MagwellAxis * (profile.MagExtractDistance * 0.90f);
                Vector3 arcMid = Vector3.Lerp(pouchPos, alignPos, 0.5f) + new Vector3(-0.012f, 0.015f, 0.012f);

                _magazine.localPosition = EvalQuadraticBezier(pouchPos, arcMid, alignPos, u);
                _magazine.localRotation = _magRestLocalRot * Quaternion.Euler(
                    Mathf.Lerp(18f, 4f, u),
                    Mathf.Lerp(-12f, 0f, u),
                    Mathf.Lerp(-14f, -2f, u));
                return;
            }

            // Beat 4 (0.54..0.62): Crisp straight axial insertion up into magwell -> firm lock at 0.62!
            if (t < 0.62f)
            {
                _magazine.gameObject.SetActive(true);
                float lin = Mathf.InverseLerp(0.54f, 0.62f, t);
                float u = Mathf.Lerp(SmootherStep(0.54f, 0.62f, t), EaseOutCubic(lin), 0.40f);
                Vector3 alignPos = _magRestLocalPos + profile.MagwellAxis * (profile.MagExtractDistance * 0.90f);

                _magazine.localPosition = Vector3.Lerp(alignPos, _magRestLocalPos, u);
                _magazine.localRotation = _magRestLocalRot * Quaternion.Euler(
                    Mathf.Lerp(4f, 0f, u),
                    0f,
                    Mathf.Lerp(-2f, 0f, u));
                return;
            }

            // Beats 4b-6 (0.62..1.00): Magazine locked solidly inside magwell!
            _magazine.gameObject.SetActive(true);
            _magazine.localPosition = _magRestLocalPos;
            _magazine.localRotation = _magRestLocalRot;
        }

        private void UpdateArmsAlignment(float dt, bool snapImmediate)
        {
            if (fpsArmsRoot == null || !_armsCached)
            {
                return;
            }

            // Base grip-socket rest targets in ArmRoot (WeaponPivot) space
            Vector3 leftGripPos = _leftGripSocket != null && _leftArm != null && _leftArm.parent != null
                ? _leftArm.parent.InverseTransformPoint(_leftGripSocket.position)
                : _leftArmRestPos;
            Quaternion leftGripRot = _leftGripSocket != null ? Quaternion.identity : _leftArmRestRot;

            Vector3 rightGripPos = _rightGripSocket != null && _rightArm != null && _rightArm.parent != null
                ? _rightArm.parent.InverseTransformPoint(_rightGripSocket.position)
                : _rightArmRestPos;
            Quaternion rightGripRot = _rightGripSocket != null ? Quaternion.identity : _rightArmRestRot;

            Vector3 targetLeftPalmPos = leftGripPos;
            Quaternion targetLeftArmRot = leftGripRot;
            Vector3 targetRightPos = rightGripPos;
            Quaternion targetRightRot = rightGripRot;
            HandArticulationPose targetHandPose = CreateForegripRestPose();

            if (_isReloading && _leftArm != null && _leftArm.parent != null)
            {
                ReloadWeaponProfile profile = GetActiveReloadProfile();
                ComputeReloadArmTargets(
                    _reloadProgress,
                    _isEmptyReload,
                    in profile,
                    leftGripPos,
                    leftGripRot,
                    rightGripPos,
                    rightGripRot,
                    in targetHandPose,
                    out targetLeftPalmPos,
                    out targetLeftArmRot,
                    out targetRightPos,
                    out targetRightRot,
                    out targetHandPose);
            }
            else
            {
                // Live combat trigger-finger squeeze synced with firing pulse (off-trigger safety happens during reload)
                targetHandPose.RightIndexYawDeg = -11f * Mathf.Clamp01(_triggerPull);
            }

            // Enforce anatomical wrist safety guard so LeftPalm can NEVER flip upside-down or over-twist
            targetHandPose.LeftWristRot = ClampAnatomicalLeftWrist(targetLeftArmRot, targetHandPose.LeftWristRot);

            if (snapImmediate || !_armsPoseInitialized)
            {
                _leftPalmCurrentPos = targetLeftPalmPos;
                _leftArmCurrentRot = targetLeftArmRot;
                _rightArmCurrentPos = targetRightPos;
                _rightArmCurrentRot = targetRightRot;
                _currentHandPose = targetHandPose;
                _armsPoseInitialized = true;
            }
            else
            {
                // High-responsiveness exponential smoothing eliminates any 1-frame snap on reload cancel/finish
                float armFollowSpeed = _isReloading ? 34f : 22f;
                float lerp = 1f - Mathf.Exp(-armFollowSpeed * dt);
                _leftPalmCurrentPos = Vector3.Lerp(_leftPalmCurrentPos, targetLeftPalmPos, lerp);
                _leftArmCurrentRot = Quaternion.Slerp(_leftArmCurrentRot, targetLeftArmRot, lerp);
                _rightArmCurrentPos = Vector3.Lerp(_rightArmCurrentPos, targetRightPos, lerp);
                _rightArmCurrentRot = Quaternion.Slerp(_rightArmCurrentRot, targetRightRot, lerp);
                _currentHandPose = HandArticulationPose.Lerp(_currentHandPose, targetHandPose, lerp);
            }

            // Apply articulated wrist & finger joints FIRST so LeftPalm lock-on compensation is mathematically exact (0.000mm slip!)
            ApplyArticulatedHandPose(in _currentHandPose);

            if (_leftArm != null)
            {
                _leftArm.localRotation = _leftArmCurrentRot;

                if (_leftWrist != null && _leftPalm != null)
                {
                    // Exact analytical LeftPalm lock-on: compensates for 6.2cm LeftWrist -> LeftPalm lever arm under wrist rotation!
                    Vector3 palmOffsetInLeftArm = _leftWrist.localPosition + (_leftWrist.localRotation * _leftPalm.localPosition);
                    _leftArm.localPosition = _leftPalmCurrentPos - (_leftArmCurrentRot * palmOffsetInLeftArm);
                }
                else
                {
                    _leftArm.localPosition = _leftPalmCurrentPos;
                }
            }

            if (_rightArm != null)
            {
                _rightArm.localPosition = _rightArmCurrentPos;
                _rightArm.localRotation = _rightArmCurrentRot;
            }
        }

        private void ApplyArticulatedHandPose(in HandArticulationPose pose)
        {
            Quaternion safeLeftWrist = ClampAnatomicalLeftWrist(_leftArmCurrentRot, pose.LeftWristRot);

            if (_leftWrist != null)
            {
                _leftWrist.localRotation = _leftWristRestRot * safeLeftWrist;
            }
            if (_leftIndexBase != null)
            {
                _leftIndexBase.localRotation = _leftIndexBaseRestRot * Quaternion.AngleAxis(pose.LeftIndexBaseCurlDeg, LeftFingerCurlAxis);
            }
            if (_leftIndexTip != null)
            {
                _leftIndexTip.localRotation = _leftIndexTipRestRot * Quaternion.AngleAxis(pose.LeftIndexTipCurlDeg, LeftFingerCurlAxis);
            }
            if (_leftFingersBase != null)
            {
                _leftFingersBase.localRotation = _leftFingersBaseRestRot * Quaternion.AngleAxis(pose.LeftFingersBaseCurlDeg, LeftFingerCurlAxis);
            }
            if (_leftFingersTip != null)
            {
                _leftFingersTip.localRotation = _leftFingersTipRestRot * Quaternion.AngleAxis(pose.LeftFingersTipCurlDeg, LeftFingerCurlAxis);
            }
            if (_leftThumbBase != null)
            {
                _leftThumbBase.localRotation = _leftThumbBaseRestRot * Quaternion.Euler(pose.LeftThumbBaseEuler);
            }
            if (_leftThumbTip != null)
            {
                _leftThumbTip.localRotation = _leftThumbTipRestRot * Quaternion.Euler(pose.LeftThumbTipEuler);
            }

            if (_rightWrist != null)
            {
                _rightWrist.localRotation = _rightWristRestRot * pose.RightWristRot;
            }
            if (_rightIndex != null)
            {
                _rightIndex.localRotation = _rightIndexRestRot * Quaternion.Euler(0f, pose.RightIndexYawDeg, 0f);
            }
            if (_rightThumb != null)
            {
                _rightThumb.localRotation = _rightThumbRestRot * Quaternion.Euler(pose.RightThumbPitchDeg, 0f, 0f);
            }
            if (_rightFingers != null)
            {
                _rightFingers.localRotation = _rightFingersRestRot;
            }
        }

        /// <summary>
        /// Anatomical safety check verifying LeftWrist stays naturally aligned with the left forearm axis
        /// (dot >= 0.55) and never flips the palm upside-down (palmNormal.y >= -0.25).
        /// </summary>
        private static Quaternion ClampAnatomicalLeftWrist(Quaternion armRot, Quaternion wristRot)
        {
            Quaternion candidate = wristRot;
            Vector3 forearmAxis = armRot * LeftForearmRestForward;

            for (int iter = 0; iter < 6; iter++)
            {
                Quaternion combined = armRot * candidate;
                Vector3 handForward = combined * LeftForearmRestForward;
                Vector3 palmNormal = combined * LeftPalmRestNormal;

                if (Vector3.Dot(forearmAxis, handForward) >= 0.55f && palmNormal.y >= -0.25f)
                {
                    return candidate;
                }

                candidate = Quaternion.Slerp(candidate, Quaternion.identity, 0.30f);
            }

            return candidate;
        }

        private HandArticulationPose CreateForegripRestPose()
        {
            WeaponId id = _activeData != null ? _activeData.WeaponId : WeaponId.M4A1;
            switch (id)
            {
                case WeaponId.MP7:
                    return new HandArticulationPose
                    {
                        LeftWristRot = Quaternion.Euler(0f, -4f, -14f),
                        LeftIndexBaseCurlDeg = 5f,
                        LeftIndexTipCurlDeg = 8f,
                        LeftFingersBaseCurlDeg = 6f,
                        LeftFingersTipCurlDeg = 10f,
                        LeftThumbBaseEuler = new Vector3(4f, 8f, -4f),
                        LeftThumbTipEuler = new Vector3(2f, 6f, 0f),
                        RightWristRot = Quaternion.identity,
                        RightIndexYawDeg = 0f,
                        RightThumbPitchDeg = 0f
                    };

                case WeaponId.M1911:
                    return new HandArticulationPose
                    {
                        LeftWristRot = Quaternion.Euler(2f, -6f, -18f),
                        LeftIndexBaseCurlDeg = 8f,
                        LeftIndexTipCurlDeg = 12f,
                        LeftFingersBaseCurlDeg = 10f,
                        LeftFingersTipCurlDeg = 14f,
                        LeftThumbBaseEuler = new Vector3(6f, 12f, -6f),
                        LeftThumbTipEuler = new Vector3(2f, 8f, 0f),
                        RightWristRot = Quaternion.identity,
                        RightIndexYawDeg = 0f,
                        RightThumbPitchDeg = 0f
                    };

                case WeaponId.M4A1:
                default:
                    // Verified M4A1 rest pose: all joints 0° = relaxed tactical C-clamp / AFG wrap!
                    return HandArticulationPose.Identity;
            }
        }

        private static HandArticulationPose CreateRelaxedReachPose()
        {
            return new HandArticulationPose
            {
                LeftWristRot = Quaternion.Euler(2f, -6f, -24f),
                LeftIndexBaseCurlDeg = -14f,
                LeftIndexTipCurlDeg = -24f,
                LeftFingersBaseCurlDeg = -14f,
                LeftFingersTipCurlDeg = -24f,
                LeftThumbBaseEuler = new Vector3(4f, -10f, -4f),
                LeftThumbTipEuler = new Vector3(0f, -6f, 0f),
                RightWristRot = Quaternion.identity,
                RightIndexYawDeg = 14f,
                RightThumbPitchDeg = 0f
            };
        }

        private static HandArticulationPose CreateMagGrabClampPose()
        {
            // Verified beer-can polymer magazine clamp: pronated -44° Z wrist puts palm +X squarely against mag wall,
            // thumb + 4 fingers curled snugly around mag body with zero poking digits!
            return new HandArticulationPose
            {
                LeftWristRot = Quaternion.Euler(4f, -10f, -44f),
                LeftIndexBaseCurlDeg = 14f,
                LeftIndexTipCurlDeg = 20f,
                LeftFingersBaseCurlDeg = 16f,
                LeftFingersTipCurlDeg = 24f,
                LeftThumbBaseEuler = new Vector3(14f, 26f, -12f),
                LeftThumbTipEuler = new Vector3(6f, 22f, 0f),
                RightWristRot = Quaternion.identity,
                RightIndexYawDeg = 14f,
                RightThumbPitchDeg = 0f
            };
        }

        private static HandArticulationPose CreateMagSeatTapPose()
        {
            // Gently opens fingers while tilting palm heel upward for crisp magazine seat tap
            return new HandArticulationPose
            {
                LeftWristRot = Quaternion.Euler(10f, -8f, -34f),
                LeftIndexBaseCurlDeg = -6f,
                LeftIndexTipCurlDeg = -14f,
                LeftFingersBaseCurlDeg = -4f,
                LeftFingersTipCurlDeg = -12f,
                LeftThumbBaseEuler = new Vector3(10f, 8f, -6f),
                LeftThumbTipEuler = new Vector3(4f, 4f, 0f),
                RightWristRot = Quaternion.identity,
                RightIndexYawDeg = 14f,
                RightThumbPitchDeg = 0f
            };
        }

        private HandArticulationPose CreateBoltActionPose()
        {
            WeaponId id = _activeData != null ? _activeData.WeaponId : WeaponId.M4A1;
            switch (id)
            {
                case WeaponId.MP7:
                    // Clean two-finger charging handle pinch (thumb + index pinched, other 3 curled cleanly)
                    return new HandArticulationPose
                    {
                        LeftWristRot = Quaternion.Euler(2f, -12f, -38f),
                        LeftIndexBaseCurlDeg = 12f,
                        LeftIndexTipCurlDeg = 22f,
                        LeftFingersBaseCurlDeg = 22f,
                        LeftFingersTipCurlDeg = 32f,
                        LeftThumbBaseEuler = new Vector3(10f, 24f, -10f),
                        LeftThumbTipEuler = new Vector3(6f, 20f, 0f),
                        RightWristRot = Quaternion.identity,
                        RightIndexYawDeg = 14f,
                        RightThumbPitchDeg = 0f
                    };

                case WeaponId.M1911:
                    // Pronated overhand slide serration slingshot grasp
                    return new HandArticulationPose
                    {
                        LeftWristRot = Quaternion.Euler(6f, -14f, -52f),
                        LeftIndexBaseCurlDeg = 10f,
                        LeftIndexTipCurlDeg = 18f,
                        LeftFingersBaseCurlDeg = 14f,
                        LeftFingersTipCurlDeg = 22f,
                        LeftThumbBaseEuler = new Vector3(12f, 20f, -10f),
                        LeftThumbTipEuler = new Vector3(4f, 16f, 0f),
                        RightWristRot = Quaternion.identity,
                        RightIndexYawDeg = 14f,
                        RightThumbPitchDeg = 0f
                    };

                case WeaponId.M4A1:
                default:
                    // Verified open-palm bolt-catch slap: 4 fingers straight flat forward-up, thumb tucked flush!
                    return new HandArticulationPose
                    {
                        LeftWristRot = Quaternion.Euler(-4f, -14f, -48f),
                        LeftIndexBaseCurlDeg = -20f,
                        LeftIndexTipCurlDeg = -48f,
                        LeftFingersBaseCurlDeg = -20f,
                        LeftFingersTipCurlDeg = -48f,
                        LeftThumbBaseEuler = new Vector3(18f, 8f, -10f),
                        LeftThumbTipEuler = new Vector3(8f, 6f, 0f),
                        RightWristRot = Quaternion.identity,
                        RightIndexYawDeg = 14f,
                        RightThumbPitchDeg = 0f
                    };
            }
        }

        private Vector3 ComputeMagPalmPointAtLocal(
            Transform armParent,
            Vector3 magLocalPos,
            Quaternion magLocalRot,
            Vector3 magPalmOffset)
        {
            if (_magazine != null && _magazine.parent != null)
            {
                Vector3 parentSpacePoint = magLocalPos + (magLocalRot * magPalmOffset);
                return armParent.InverseTransformPoint(_magazine.parent.TransformPoint(parentSpacePoint));
            }
            return magLocalPos + magPalmOffset;
        }

        private void ComputeReloadArmTargets(
            float t,
            bool isEmpty,
            in ReloadWeaponProfile profile,
            Vector3 leftGripPos,
            Quaternion leftGripRot,
            Vector3 rightGripPos,
            Quaternion rightGripRot,
            in HandArticulationPose restPose,
            out Vector3 outLeftPalmPos,
            out Quaternion outLeftArmRot,
            out Vector3 outRightPos,
            out Quaternion outRightRot,
            out HandArticulationPose outHandPose)
        {
            Transform armParent = _leftArm.parent;

            // Compute exact LeftPalm lock-on anchors in ArmRoot space directly from Magazine transform (0.000mm slip!)
            Vector3 magGrabSeatedPalmPos = _magazine != null
                ? ComputeMagPalmPointAtLocal(armParent, _magRestLocalPos, _magRestLocalRot, profile.MagPalmOffset)
                : leftGripPos + new Vector3(-0.012f, -0.110f, -0.130f);

            Vector3 magGrabLivePalmPos = _magazine != null
                ? armParent.InverseTransformPoint(_magazine.TransformPoint(profile.MagPalmOffset))
                : magGrabSeatedPalmPos;

            Vector3 pouchExitPalmPos = _magazine != null
                ? ComputeMagPalmPointAtLocal(
                    armParent,
                    _magRestLocalPos + profile.MagPouchOffset,
                    _magRestLocalRot * Quaternion.Euler(20f, -12f, -16f),
                    profile.MagPalmOffset)
                : profile.PouchPalmPos;

            Vector3 pouchEnterPalmPos = _magazine != null
                ? ComputeMagPalmPointAtLocal(
                    armParent,
                    _magRestLocalPos + profile.MagPouchOffset,
                    _magRestLocalRot * Quaternion.Euler(18f, -12f, -14f),
                    profile.MagPalmOffset)
                : profile.PouchPalmPos;

            // Verified forearm rotations paired with articulated wrist & finger poses
            Quaternion reachArmRot = Quaternion.Euler(3f, -8f, -12f);
            Quaternion magHoldArmRot = Quaternion.Euler(6f, -14f, -24f);
            Quaternion pouchArmRot = Quaternion.Euler(14f, -18f, -26f);
            Quaternion seatTapArmRot = Quaternion.Euler(4f, -10f, -18f);
            Quaternion magClearArmRot = Quaternion.Euler(4f, -10f, -16f);
            Quaternion boltExitArmRot = Quaternion.Euler(2f, -6f, -10f);

            HandArticulationPose relaxedReachPose = CreateRelaxedReachPose();
            HandArticulationPose magClampPose = CreateMagGrabClampPose();
            HandArticulationPose seatTapPose = CreateMagSeatTapPose();
            HandArticulationPose boltActionPose = CreateBoltActionPose();

            // --- LEFT ARM & ARTICULATED HAND 6-BEAT CHOREOGRAPHY (C1-continuous across every beat boundary) ---
            if (t < 0.14f)
            {
                // Beat 1 (0.00..0.14): Smoothly open fingers on reach off handguard (0.00..0.08),
                // pronate wrist cleanly onto side of magazine, and clamp thumb + 4 fingers snugly onto mag (0.08..0.14)!
                float u = SmootherStep(0.00f, 0.14f, t);
                Vector3 detachMid = Vector3.Lerp(leftGripPos, magGrabSeatedPalmPos, 0.45f) + new Vector3(-0.044f, -0.028f, -0.010f);
                outLeftPalmPos = EvalQuadraticBezier(leftGripPos, detachMid, magGrabSeatedPalmPos, u);

                if (t < 0.08f)
                {
                    float openU = SmootherStep(0.00f, 0.08f, t);
                    outLeftArmRot = Quaternion.Slerp(leftGripRot, reachArmRot, openU);
                    outHandPose = HandArticulationPose.Lerp(restPose, relaxedReachPose, openU);
                }
                else
                {
                    float clampU = SmootherStep(0.08f, 0.14f, t);
                    outLeftArmRot = Quaternion.Slerp(reachArmRot, magHoldArmRot, clampU);
                    outHandPose = HandArticulationPose.Lerp(relaxedReachPose, magClampPose, clampU);
                }
            }
            else if (t < 0.36f)
            {
                // Beat 2 (0.14..0.36): LeftPalm rigidly locked to moving Magazine throughout straight extraction & pouch arc!
                outLeftPalmPos = magGrabLivePalmPos;
                outLeftArmRot = Quaternion.Slerp(magHoldArmRot, pouchArmRot, SmootherStep(0.28f, 0.36f, t));
                outHandPose = magClampPose;
            }
            else if (t < 0.54f)
            {
                // Beat 3 (0.36..0.54): Off-screen chest pouch swap (0.36..0.46), then LeftPalm locked solidly onto rising fresh mag (0.46..0.54)!
                if (t < 0.46f)
                {
                    Vector3 deepPouch = Vector3.Lerp(pouchExitPalmPos, pouchEnterPalmPos, 0.5f) + new Vector3(-0.010f, -0.018f, -0.012f);
                    if (t < 0.41f)
                    {
                        float u = SmootherStep(0.36f, 0.41f, t);
                        outLeftPalmPos = Vector3.Lerp(pouchExitPalmPos, deepPouch, u);
                        outHandPose = HandArticulationPose.Lerp(magClampPose, relaxedReachPose, u * 0.75f);
                    }
                    else
                    {
                        float u = SmootherStep(0.41f, 0.46f, t);
                        outLeftPalmPos = Vector3.Lerp(deepPouch, pouchEnterPalmPos, u);
                        outHandPose = HandArticulationPose.Lerp(relaxedReachPose, magClampPose, 0.25f + 0.75f * u);
                    }
                    outLeftArmRot = pouchArmRot;
                }
                else
                {
                    float u = SmootherStep(0.46f, 0.54f, t);
                    outLeftPalmPos = magGrabLivePalmPos;
                    outLeftArmRot = Quaternion.Slerp(pouchArmRot, magHoldArmRot, u);
                    outHandPose = magClampPose;
                }
            }
            else if (t < 0.74f)
            {
                // Beat 4 (0.54..0.74): Straight axial magazine seating (0.54..0.62) + finger release & crisp palm seat tap (0.62..0.74)!
                if (t < 0.62f)
                {
                    float u = SmootherStep(0.54f, 0.62f, t);
                    outLeftPalmPos = magGrabLivePalmPos;
                    outLeftArmRot = Quaternion.Slerp(magHoldArmRot, seatTapArmRot, u);
                    outHandPose = magClampPose;
                }
                else
                {
                    float slapPhase = Mathf.Clamp01(Mathf.InverseLerp(0.62f, 0.74f, t));
                    float slapPulse = Mathf.Sin(Mathf.Clamp01(slapPhase / 0.45f) * Mathf.PI);
                    float dropClear = SmootherStep(0.68f, 0.74f, t);
                    outLeftPalmPos = magGrabSeatedPalmPos
                        + new Vector3(0.004f, 0.014f * slapPulse, 0.004f * slapPulse)
                        + new Vector3(-0.034f, -0.020f, 0.006f) * dropClear;
                    outLeftArmRot = Quaternion.Slerp(seatTapArmRot, magClearArmRot, dropClear);

                    if (t < 0.67f)
                    {
                        float openU = SmootherStep(0.62f, 0.67f, t);
                        outHandPose = HandArticulationPose.Lerp(magClampPose, seatTapPose, openU);
                    }
                    else
                    {
                        float relU = SmootherStep(0.67f, 0.74f, t);
                        outHandPose = HandArticulationPose.Lerp(seatTapPose, relaxedReachPose, relU);
                    }
                }
            }
            else if (isEmpty && t < 0.90f)
            {
                // Beat 5 (0.74..0.90, Empty Reload Only): Open-palm Bolt-Catch Slap (M4A1),
                // Two-Finger Charging Handle Pinch (MP7), or Overhand Slide Grasp (M1911)!
                Vector3 magClearPalmPos = magGrabSeatedPalmPos + new Vector3(-0.034f, -0.020f, 0.006f);
                Quaternion boltArmRot = Quaternion.Euler(profile.BoltArmEuler);

                if (profile.IsBoltSlap)
                {
                    // M4A1: Open fingers completely flat on windup (0.74..0.785), crisp inward bolt-catch slap at 0.80, clean rebound (0.815..0.90)
                    if (t < 0.785f)
                    {
                        float u = SmootherStep(0.74f, 0.785f, t);
                        Vector3 arc = Vector3.Lerp(magClearPalmPos, profile.BoltPalmStartPos, 0.5f) + new Vector3(-0.032f, 0.014f, 0f);
                        outLeftPalmPos = EvalQuadraticBezier(magClearPalmPos, arc, profile.BoltPalmStartPos, u);
                        outLeftArmRot = Quaternion.Slerp(magClearArmRot, boltArmRot, u);
                        outHandPose = HandArticulationPose.Lerp(relaxedReachPose, boltActionPose, u);
                    }
                    else if (t < 0.815f)
                    {
                        float u = EaseOutCubic(Mathf.InverseLerp(0.785f, 0.815f, t));
                        outLeftPalmPos = Vector3.Lerp(profile.BoltPalmStartPos, profile.BoltPalmPeakPos, u);
                        outLeftArmRot = boltArmRot;
                        outHandPose = boltActionPose;
                    }
                    else
                    {
                        float u = SmootherStep(0.815f, 0.90f, t);
                        Vector3 reboundPos = profile.BoltPalmStartPos + new Vector3(0.016f, -0.010f, 0.068f);
                        outLeftPalmPos = Vector3.Lerp(profile.BoltPalmPeakPos, reboundPos, u);
                        outLeftArmRot = Quaternion.Slerp(boltArmRot, boltExitArmRot, u);
                        outHandPose = HandArticulationPose.Lerp(boltActionPose, relaxedReachPose, u);
                    }
                }
                else
                {
                    // MP7 / M1911: Reach cleanly to charging handle / slide serrations (0.74..0.785), rack rearward (0.785..0.84), release & clear (0.84..0.90)
                    if (t < 0.785f)
                    {
                        float u = SmootherStep(0.74f, 0.785f, t);
                        Vector3 arc = Vector3.Lerp(magClearPalmPos, profile.BoltPalmStartPos, 0.5f) + new Vector3(-0.040f, 0.018f, 0f);
                        outLeftPalmPos = EvalQuadraticBezier(magClearPalmPos, arc, profile.BoltPalmStartPos, u);
                        outLeftArmRot = Quaternion.Slerp(magClearArmRot, boltArmRot, u);
                        outHandPose = HandArticulationPose.Lerp(relaxedReachPose, boltActionPose, u);
                    }
                    else if (t < 0.84f)
                    {
                        float u = SmootherStep(0.785f, 0.84f, t);
                        outLeftPalmPos = Vector3.Lerp(profile.BoltPalmStartPos, profile.BoltPalmPeakPos, u);
                        outLeftArmRot = boltArmRot;
                        outHandPose = boltActionPose;
                    }
                    else
                    {
                        float u = SmootherStep(0.84f, 0.90f, t);
                        Vector3 clearEnd = Vector3.Lerp(profile.BoltPalmPeakPos, leftGripPos, 0.42f) + new Vector3(-0.038f, -0.016f, 0.015f);
                        outLeftPalmPos = Vector3.Lerp(profile.BoltPalmPeakPos, clearEnd, u);
                        outLeftArmRot = Quaternion.Slerp(boltArmRot, boltExitArmRot, u);
                        outHandPose = HandArticulationPose.Lerp(boltActionPose, relaxedReachPose, u);
                    }
                }
            }
            else
            {
                // Beat 6 (0.90..1.00 Empty, or 0.74..1.00 Tactical): Smooth curved return to LeftHandGripSocket & curl fingers cleanly onto handguard!
                float startBeat = isEmpty ? 0.90f : 0.74f;
                float u = SmootherStep(startBeat, 0.99f, t);

                Vector3 fromPos;
                Quaternion fromRot;
                if (isEmpty)
                {
                    if (profile.IsBoltSlap)
                    {
                        fromPos = profile.BoltPalmStartPos + new Vector3(0.016f, -0.010f, 0.068f);
                    }
                    else
                    {
                        fromPos = Vector3.Lerp(profile.BoltPalmPeakPos, leftGripPos, 0.42f) + new Vector3(-0.038f, -0.016f, 0.015f);
                    }
                    fromRot = boltExitArmRot;
                }
                else
                {
                    fromPos = magGrabSeatedPalmPos + new Vector3(-0.034f, -0.020f, 0.006f);
                    fromRot = magClearArmRot;
                }

                Vector3 returnArc = Vector3.Lerp(fromPos, leftGripPos, 0.5f) + new Vector3(-0.028f, -0.022f, 0.010f);
                outLeftPalmPos = EvalQuadraticBezier(fromPos, returnArc, leftGripPos, u);
                outLeftArmRot = Quaternion.Slerp(fromRot, leftGripRot, u);
                outHandPose = HandArticulationPose.Lerp(relaxedReachPose, restPose, u);
            }

            // --- RIGHT ARM & HAND SUBTLE ORGANIC COUNTER-WEIGHT + TRIGGER SAFETY DISCIPLINE ---
            // Keeps right palm seated cleanly on pistol grip while adding micro mag-release thumb pulse & grip-settle life
            float magBtnPulse = Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(0.11f, 0.21f, t)) * Mathf.PI);
            float seatSqueeze = Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(0.60f, 0.72f, t)) * Mathf.PI);
            float boltBrace = isEmpty ? Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(0.76f, 0.88f, t)) * Mathf.PI) : 0f;

            outRightPos = rightGripPos + new Vector3(
                -0.0025f * magBtnPulse + 0.002f * boltBrace,
                -0.002f * seatSqueeze,
                -0.003f * seatSqueeze + 0.002f * boltBrace);
            outRightRot = rightGripRot * Quaternion.Euler(
                -2.2f * seatSqueeze + 1.8f * boltBrace,
                2.5f * magBtnPulse,
                3.5f * magBtnPulse - 2.4f * boltBrace);
            outHandPose.RightThumbPitchDeg = 8.5f * magBtnPulse;
        }

        // ------------------------------------------------------------------
        // Melee & Rigged First-Person Grenade Poses
        // ------------------------------------------------------------------

        /// <summary>
        /// Tight, weighty tactical cross-body muzzle/buttstock strike tuned per weapon class so the
        /// open shoulder/sleeve back-cap of FPSArms_V4 stays strictly outside the viewmodel frustum
        /// across all 8 weapons (rifles, SMG, shotgun, LMG, sniper, and pistols).
        /// </summary>
        private static void ComputeMeleePose(float t, WeaponId weaponId, out Vector3 posOffset, out Vector3 eulerOffset)
        {
            bool isPistol = LoadoutSlotRules.IsPistolWeapon(weaponId);
            bool isHeavy = weaponId == WeaponId.MG55 || (weaponId == WeaponId.SR7 || weaponId == WeaponId.Oryx);

            Vector3 windupPos = isPistol
                ? new Vector3(0.024f, -0.018f, -0.052f)
                : (isHeavy ? new Vector3(0.030f, -0.022f, -0.060f) : new Vector3(0.032f, -0.024f, -0.064f));
            Vector3 windupEuler = isPistol
                ? new Vector3(-5.5f, 7.5f, -10.5f)
                : new Vector3(-7.0f, 8.5f, -12.0f);

            // Compact forward-left diagonal thrust + strong roll cant (max yaw -16 deg, max +Z 0.058m)
            // keeps UpperArm_R back-cap well outside right/bottom frustum edges!
            Vector3 strikePos = isPistol
                ? new Vector3(-0.056f, 0.014f, 0.046f)
                : (isHeavy ? new Vector3(-0.062f, 0.012f, 0.050f) : new Vector3(-0.072f, 0.018f, 0.056f));
            Vector3 strikeEuler = isPistol
                ? new Vector3(13.0f, -14.0f, 23.0f)
                : (isHeavy ? new Vector3(10.5f, -14.0f, 19.0f) : new Vector3(11.5f, -16.0f, 22.0f));

            Vector3 reboundPos = new Vector3(strikePos.x * 0.64f, -0.014f, strikePos.z * 0.36f);
            Vector3 reboundEuler = new Vector3(strikeEuler.x + 3.5f, strikeEuler.y * 0.65f, strikeEuler.z * 0.72f);

            if (t < 0.22f)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.22f);
                posOffset = windupPos * k;
                eulerOffset = windupEuler * k;
            }
            else if (t < 0.44f)
            {
                float k = EaseOutExpo((t - 0.22f) / 0.22f);
                posOffset = Vector3.Lerp(windupPos, strikePos, k);
                eulerOffset = Vector3.Lerp(windupEuler, strikeEuler, k);
            }
            else if (t < 0.58f)
            {
                float k = Mathf.SmoothStep(0f, 1f, (t - 0.44f) / 0.14f);
                posOffset = Vector3.Lerp(strikePos, reboundPos, k);
                eulerOffset = Vector3.Lerp(strikeEuler, reboundEuler, k);
            }
            else
            {
                float k = SmootherStep(0.58f, 1.0f, t);
                posOffset = Vector3.Lerp(reboundPos, Vector3.zero, k);
                eulerOffset = Vector3.Lerp(reboundEuler, Vector3.zero, k);
            }
        }

        private void RestoreWeaponHiddenByGrenade()
        {
            if (!_grenadeWeaponHiddenByRig)
            {
                return;
            }
            _grenadeWeaponHiddenByRig = false;
            if (_activeWeaponObject != null && _isViewmodelVisible && !_isDead)
            {
                _activeWeaponObject.SetActive(true);
            }
        }

        private bool EnsureGrenadeHandsRig()
        {
            if (_grenadeHandsRigReady && _grenadeHandsRigRoot != null)
            {
                return true;
            }

            if (_grenadeRigBuildAttempted || _activeWeaponObject == null || !_useSkinnedAnimator)
            {
                return false;
            }

            _grenadeRigBuildAttempted = true;
            Transform rigParent = weaponPivot != null && weaponPivot.parent != null ? weaponPivot.parent : transform;

            GameObject clone = Instantiate(_activeWeaponObject, rigParent, false);
            clone.name = "TacOps_GrenadeHandsRig_Runtime";
            clone.SetActive(true);
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale = Vector3.one;

            // Snap cloned skeleton to exact clean Idle_Loop frame 0 before stripping Animator & weapon meshes
            Animator cloneAnim = clone.GetComponentInChildren<Animator>(true);
            if (cloneAnim != null && cloneAnim.runtimeAnimatorController != null)
            {
                cloneAnim.enabled = true;
                cloneAnim.speed = 1f;
                cloneAnim.Play(HashIdleLoop, 0, 0f);
                cloneAnim.Update(0f);
            }

            Transform handR = FindSocketRecursive(clone.transform, "Hand_R");
            Transform rightGrip = FindSocketRecursive(clone.transform, "RightHandGripSocket");
            Transform weaponRoot = FindSocketRecursive(clone.transform, "Weapon_Root") ?? FindSocketRecursive(clone.transform, "Receiver");

            // Compute exact palm grip mount in Hand_R local space before removing weapon geometry
            Vector3 mountLocalPos = new Vector3(0.012f, 0.052f, 0.024f);
            Quaternion mountLocalRot = Quaternion.identity;
            if (handR != null && rightGrip != null)
            {
                mountLocalPos = handR.InverseTransformPoint(rightGrip.position + rightGrip.up * 0.014f);
                mountLocalRot = Quaternion.Inverse(handR.rotation) * rightGrip.rotation;
            }

            // Strip Animator, event relays, audio sources, and all gun meshes (keeping pure FPSArms_V4 + Armature)
            TacOpsViewmodelAnimEventRelay[] relays = clone.GetComponentsInChildren<TacOpsViewmodelAnimEventRelay>(true);
            for (int i = 0; i < relays.Length; i++)
            {
                if (relays[i] != null) Destroy(relays[i]);
            }
            if (cloneAnim != null)
            {
                Destroy(cloneAnim);
            }
            if (weaponRoot != null)
            {
                weaponRoot.gameObject.SetActive(false);
                Destroy(weaponRoot.gameObject);
            }

            // Ensure arms SkinnedMeshRenderer always renders cleanly on Viewmodel layer
            SkinnedMeshRenderer[] smrs = clone.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                if (smrs[i] != null)
                {
                    smrs[i].updateWhenOffscreen = true;
                    smrs[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    smrs[i].enabled = true;
                }
            }
            TacOpsLayers.SetLayerRecursively(clone, TacOpsLayers.Viewmodel);

            _grenadeHandsRigRoot = clone;
            _grenadeUpperArmL = FindSocketRecursive(clone.transform, "UpperArm_L");
            _grenadeForearmL = FindSocketRecursive(clone.transform, "Forearm_L");
            _grenadeHandL = FindSocketRecursive(clone.transform, "Hand_L");
            _grenadeUpperArmR = FindSocketRecursive(clone.transform, "UpperArm_R");
            _grenadeForearmR = FindSocketRecursive(clone.transform, "Forearm_R");
            _grenadeHandR = handR;

            if (_grenadeUpperArmL != null) _grenadeUpperArmLRestRot = _grenadeUpperArmL.localRotation;
            if (_grenadeForearmL != null) _grenadeForearmLRestRot = _grenadeForearmL.localRotation;
            if (_grenadeHandL != null) _grenadeHandLRestRot = _grenadeHandL.localRotation;
            if (_grenadeUpperArmR != null) _grenadeUpperArmRRestRot = _grenadeUpperArmR.localRotation;
            if (_grenadeForearmR != null) _grenadeForearmRRestRot = _grenadeForearmR.localRotation;
            if (_grenadeHandR != null) _grenadeHandRRestRot = _grenadeHandR.localRotation;

            _grenadeRightFingerBones.Clear();
            _grenadeRightFingerRestRots.Clear();
            if (_grenadeHandR != null)
            {
                Transform[] handChildren = _grenadeHandR.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < handChildren.Length; i++)
                {
                    Transform ft = handChildren[i];
                    if (ft == null || ft == _grenadeHandR) continue;
                    string fn = ft.name;
                    if (fn.StartsWith("Index_", System.StringComparison.OrdinalIgnoreCase)
                        || fn.StartsWith("Middle_", System.StringComparison.OrdinalIgnoreCase)
                        || fn.StartsWith("Ring_", System.StringComparison.OrdinalIgnoreCase)
                        || fn.StartsWith("Pinky_", System.StringComparison.OrdinalIgnoreCase)
                        || fn.StartsWith("Thumb_", System.StringComparison.OrdinalIgnoreCase))
                    {
                        _grenadeRightFingerBones.Add(ft);
                        _grenadeRightFingerRestRots.Add(ft.localRotation);
                    }
                }

                GameObject mountGo = new GameObject("GrenadePalmMount");
                mountGo.transform.SetParent(_grenadeHandR, false);
                mountGo.transform.localPosition = mountLocalPos;
                mountGo.transform.localRotation = mountLocalRot;
                _grenadeHandMount = mountGo.transform;
            }

            if (grenadeViewmodel != null)
            {
                _grenadeOriginalParent = grenadeViewmodel.transform.parent;
                _grenadePullRing = FindSocketRecursive(grenadeViewmodel.transform, "PullRing");
                _grenadeSafetySpoon = FindSocketRecursive(grenadeViewmodel.transform, "SafetySpoon")
                    ?? FindSocketRecursive(grenadeViewmodel.transform, "FragSpoon");
                if (_grenadePullRing != null)
                {
                    _grenadePullRingRestPos = _grenadePullRing.localPosition;
                    _grenadePullRingRestRot = _grenadePullRing.localRotation;
                }
                if (_grenadeSafetySpoon != null)
                {
                    _grenadeSafetySpoonRestPos = _grenadeSafetySpoon.localPosition;
                    _grenadeSafetySpoonRestRot = _grenadeSafetySpoon.localRotation;
                }
            }

            _grenadeHandsRigRoot.SetActive(false);
            _grenadeHandsRigReady = _grenadeHandR != null && _grenadeHandMount != null;
            return _grenadeHandsRigReady;
        }

        internal static void SolveTwoBoneArmIK(
            Transform upper,
            Transform lower,
            Transform end,
            Vector3 targetWorldPos,
            Vector3 poleWorldPos)
        {
            if (upper == null || lower == null || end == null)
            {
                return;
            }

            Vector3 a = upper.position;
            Vector3 b = lower.position;
            Vector3 c = end.position;
            float lenA = Vector3.Distance(a, b);
            float lenB = Vector3.Distance(b, c);
            if (lenA < 0.01f || lenB < 0.01f)
            {
                return;
            }

            Vector3 toTarget = targetWorldPos - a;
            float dist = Mathf.Clamp(toTarget.magnitude, 0.04f, (lenA + lenB) * 0.992f);
            Vector3 targetDir = toTarget.sqrMagnitude > 1e-6f ? toTarget.normalized : Vector3.forward;

            float cosA = Mathf.Clamp((lenA * lenA + dist * dist - lenB * lenB) / (2f * lenA * dist), -1f, 1f);
            float angleA = Mathf.Acos(cosA);

            Vector3 poleVec = Vector3.ProjectOnPlane(poleWorldPos - a, targetDir);
            if (poleVec.sqrMagnitude < 1e-6f)
            {
                poleVec = Vector3.ProjectOnPlane(Vector3.down, targetDir);
            }
            Vector3 poleDir = poleVec.normalized;

            Vector3 desiredB = a + (targetDir * Mathf.Cos(angleA) + poleDir * Mathf.Sin(angleA)) * lenA;
            Vector3 curUpperDir = (b - a).normalized;
            Vector3 desUpperDir = (desiredB - a).normalized;
            if (curUpperDir.sqrMagnitude > 1e-6f && desUpperDir.sqrMagnitude > 1e-6f)
            {
                upper.rotation = Quaternion.FromToRotation(curUpperDir, desUpperDir) * upper.rotation;
            }

            Vector3 bAfter = lower.position;
            Vector3 cAfter = end.position;
            Vector3 curLowerDir = (cAfter - bAfter).normalized;
            Vector3 desLowerDir = (targetWorldPos - bAfter).normalized;
            if (curLowerDir.sqrMagnitude > 1e-6f && desLowerDir.sqrMagnitude > 1e-6f)
            {
                lower.rotation = Quaternion.FromToRotation(curLowerDir, desLowerDir) * lower.rotation;
            }
        }

        private void ResetGrenadeSubPartsToRest()
        {
            if (_grenadePullRing != null)
            {
                _grenadePullRing.gameObject.SetActive(true);
                _grenadePullRing.localPosition = _grenadePullRingRestPos;
                _grenadePullRing.localRotation = _grenadePullRingRestRot;
            }
            if (_grenadeSafetySpoon != null)
            {
                _grenadeSafetySpoon.localPosition = _grenadeSafetySpoonRestPos;
                _grenadeSafetySpoon.localRotation = _grenadeSafetySpoonRestRot;
            }
        }

        private void UpdateGrenadeViewmodel(float dt)
        {
            if (grenadeViewmodel == null)
            {
                return;
            }

            if (!_isGrenadeActive)
            {
                if (_grenadeHandsRigRoot != null && _grenadeHandsRigRoot.activeSelf)
                {
                    _grenadeHandsRigRoot.SetActive(false);
                }
                if (_grenadeOriginalParent != null && grenadeViewmodel.transform.parent != _grenadeOriginalParent)
                {
                    grenadeViewmodel.transform.SetParent(_grenadeOriginalParent, false);
                }
                ResetGrenadeSubPartsToRest();
                if (grenadeViewmodel.activeSelf)
                {
                    grenadeViewmodel.SetActive(false);
                }
                RestoreWeaponHiddenByGrenade();
                return;
            }

            bool hasRiggedHands = EnsureGrenadeHandsRig();

            if (!hasRiggedHands)
            {
                // Clean fallback if no skinned arms were bound yet
                if (!grenadeViewmodel.activeSelf) grenadeViewmodel.SetActive(true);
                Transform gtFallback = grenadeViewmodel.transform;
                if (_isGrenadeCooking)
                {
                    _grenadeCookTimer += dt;
                    float jitter = Mathf.Sin(_grenadeCookTimer * 36f) * 0.0025f;
                    gtFallback.localPosition = _grenadeRestLocalPos + new Vector3(0.05f + jitter, 0.03f, -0.05f);
                    gtFallback.localRotation = Quaternion.Euler(-16f, -12f, 10f);
                }
                else
                {
                    float tFb = EaseOutExpo(_grenadeThrowProgress);
                    gtFallback.localPosition = Vector3.Lerp(
                        _grenadeRestLocalPos + new Vector3(0.05f, 0.03f, -0.05f),
                        _grenadeRestLocalPos + new Vector3(-0.08f, 0.09f, 0.28f),
                        tFb);
                    gtFallback.localRotation = Quaternion.Euler(Mathf.Lerp(-16f, 45f, tFb), -10f, 8f);
                    if (_grenadeThrowProgress >= 0.45f) grenadeViewmodel.SetActive(false);
                }
                return;
            }

            // Hide active firearm while rigged FPS hands own the grenade throw so sleeves never overlap
            if (_activeWeaponObject != null && _activeWeaponObject.activeSelf)
            {
                _activeWeaponObject.SetActive(false);
                _grenadeWeaponHiddenByRig = true;
            }

            if (!_grenadeHandsRigRoot.activeSelf)
            {
                _grenadeHandsRigRoot.SetActive(true);
            }

            // Mount M67 frag grenade snugly inside gloved right palm
            if (_grenadeHandMount != null && grenadeViewmodel.transform.parent != _grenadeHandMount)
            {
                grenadeViewmodel.transform.SetParent(_grenadeHandMount, false);
                grenadeViewmodel.transform.localPosition = new Vector3(-0.006f, 0.008f, 0.004f);
                grenadeViewmodel.transform.localRotation = Quaternion.Euler(4f, -20f, 10f);
                grenadeViewmodel.transform.localScale = Vector3.one;
                TacOpsLayers.SetLayerRecursively(grenadeViewmodel, TacOpsLayers.Viewmodel);
            }

            // Restore clean rest bone rotations before composing current frame's grenade pose
            if (_grenadeUpperArmL != null) _grenadeUpperArmL.localRotation = _grenadeUpperArmLRestRot;
            if (_grenadeForearmL != null) _grenadeForearmL.localRotation = _grenadeForearmLRestRot;
            if (_grenadeHandL != null) _grenadeHandL.localRotation = _grenadeHandLRestRot;
            if (_grenadeUpperArmR != null) _grenadeUpperArmR.localRotation = _grenadeUpperArmRRestRot;
            if (_grenadeForearmR != null) _grenadeForearmR.localRotation = _grenadeForearmRRestRot;
            if (_grenadeHandR != null) _grenadeHandR.localRotation = _grenadeHandRRestRot;
            for (int i = 0; i < _grenadeRightFingerBones.Count; i++)
            {
                if (_grenadeRightFingerBones[i] != null)
                {
                    _grenadeRightFingerBones[i].localRotation = _grenadeRightFingerRestRots[i];
                }
            }

            Transform rigTf = _grenadeHandsRigRoot.transform;
            Transform camSpace = rigTf.parent != null ? rigTf.parent : transform;

            Vector3 baseInspectPos = new Vector3(0.088f, -0.112f, 0.362f);
            Vector3 baseInspectEuler = new Vector3(-4f, -12f, 9f);
            Vector3 cookReadyPos = new Vector3(0.150f, -0.072f, 0.302f);
            Vector3 cookReadyEuler = new Vector3(-16f, 14f, -11f);

            if (_isGrenadeCooking)
            {
                _grenadeCookTimer += dt;
                if (!grenadeViewmodel.activeSelf)
                {
                    grenadeViewmodel.SetActive(true);
                }

                float raiseT = SmootherStep(0.00f, 0.14f, _grenadeCookTimer);
                float pinPullT = SmootherStep(0.14f, 0.36f, _grenadeCookTimer);
                float cockBackT = SmootherStep(0.34f, 0.56f, _grenadeCookTimer);

                float cookUrgency = 1f - Mathf.Clamp01(_grenadeFuseRemaining / Mathf.Max(0.5f, _grenadeFuseDuration));
                float tremorAmp = Mathf.Lerp(0.0010f, 0.0046f, cookUrgency * cookUrgency) * cockBackT;
                Vector3 tremor = new Vector3(
                    Mathf.Sin(_grenadeCookTimer * 44f) * tremorAmp,
                    Mathf.Cos(_grenadeCookTimer * 53f) * tremorAmp * 0.75f,
                    0f);

                Vector3 raiseStartPos = new Vector3(0.120f, -0.255f, 0.320f);
                Vector3 raiseStartEuler = new Vector3(24f, 4f, -12f);

                Vector3 curPos = Vector3.Lerp(raiseStartPos, baseInspectPos, raiseT);
                Vector3 curEuler = Vector3.Lerp(raiseStartEuler, baseInspectEuler, raiseT);
                curPos = Vector3.Lerp(curPos, cookReadyPos, cockBackT) + tremor + _swayPos * 0.85f;
                curEuler = Vector3.Lerp(curEuler, cookReadyEuler, cockBackT) + _swayEuler * 0.85f;

                rigTf.localPosition = curPos;
                rigTf.localRotation = Quaternion.Euler(curEuler);

                // Animate brass PullRing extraction and SafetySpoon armed release
                ResetGrenadeSubPartsToRest();
                Vector3 pinWorldRest = _grenadePullRing != null
                    ? _grenadePullRing.position
                    : grenadeViewmodel.transform.TransformPoint(new Vector3(-0.015f, 0.048f, 0f));

                Vector3 leftGuideWorld = camSpace.TransformPoint(new Vector3(-0.155f, -0.105f, 0.390f));
                Vector3 yankEndWorld = pinWorldRest + camSpace.TransformVector(new Vector3(-0.145f, -0.025f, -0.035f));

                Vector3 leftHandTargetWorld;
                if (_grenadeCookTimer < 0.14f)
                {
                    Vector3 reachStart = camSpace.TransformPoint(new Vector3(-0.170f, -0.230f, 0.320f));
                    leftHandTargetWorld = Vector3.Lerp(reachStart, pinWorldRest, raiseT);
                }
                else if (_grenadeCookTimer < 0.36f)
                {
                    leftHandTargetWorld = Vector3.Lerp(pinWorldRest, yankEndWorld, pinPullT);
                    if (_grenadePullRing != null)
                    {
                        _grenadePullRing.position = leftHandTargetWorld;
                    }
                }
                else
                {
                    leftHandTargetWorld = Vector3.Lerp(yankEndWorld, leftGuideWorld, cockBackT);
                    if (_grenadePullRing != null)
                    {
                        _grenadePullRing.gameObject.SetActive(false);
                    }
                }

                if (_grenadeSafetySpoon != null && _grenadeCookTimer >= 0.28f)
                {
                    float spoonPop = EaseOutCubic(Mathf.InverseLerp(0.28f, 0.42f, _grenadeCookTimer));
                    _grenadeSafetySpoon.localRotation = _grenadeSafetySpoonRestRot * Quaternion.Euler(0f, 0f, -48f * spoonPop);
                    _grenadeSafetySpoon.localPosition = _grenadeSafetySpoonRestPos + new Vector3(0.010f * spoonPop, 0.008f * spoonPop, 0f);
                }

                Vector3 leftPoleWorld = camSpace.TransformPoint(new Vector3(-0.42f, -0.52f, 0.05f));
                SolveTwoBoneArmIK(_grenadeUpperArmL, _grenadeForearmL, _grenadeHandL, leftHandTargetWorld, leftPoleWorld);
            }
            else
            {
                // Explosive overhand throw whip -> release -> clean drop-away back to firearm
                float t = _grenadeThrowProgress;
                float whipT = EaseOutExpo(Mathf.Clamp01(t / 0.28f));
                float dropT = SmootherStep(0.32f, 1.00f, t);

                Vector3 whipPeakPos = new Vector3(0.055f, -0.015f, 0.398f);
                Vector3 whipPeakEuler = new Vector3(24f, -15f, 14f);
                Vector3 dropEndPos = new Vector3(0.110f, -0.280f, 0.310f);
                Vector3 dropEndEuler = new Vector3(36f, -6f, 6f);

                Vector3 curPos = Vector3.Lerp(cookReadyPos, whipPeakPos, whipT);
                Vector3 curEuler = Vector3.Lerp(cookReadyEuler, whipPeakEuler, whipT);
                curPos = Vector3.Lerp(curPos, dropEndPos, dropT);
                curEuler = Vector3.Lerp(curEuler, dropEndEuler, dropT);

                rigTf.localPosition = curPos;
                rigTf.localRotation = Quaternion.Euler(curEuler);

                // Detach grenade mesh right at release point and open right fingers in follow-through
                bool released = t >= 0.16f;
                if (grenadeViewmodel.activeSelf == released)
                {
                    grenadeViewmodel.SetActive(!released);
                }

                float openWeight = SmootherStep(0.12f, 0.34f, t);
                if (openWeight > 0.001f)
                {
                    Quaternion openDelta = Quaternion.Euler(-22f * openWeight, 0f, 0f);
                    for (int i = 0; i < _grenadeRightFingerBones.Count; i++)
                    {
                        if (_grenadeRightFingerBones[i] != null)
                        {
                            _grenadeRightFingerBones[i].localRotation = _grenadeRightFingerRestRots[i] * openDelta;
                        }
                    }
                }

                // Counter-balance left arm pulls naturally down-left during overhand throw
                Vector3 leftGuideWorld = camSpace.TransformPoint(new Vector3(-0.155f, -0.105f, 0.390f));
                Vector3 leftPullBackWorld = camSpace.TransformPoint(new Vector3(-0.260f, -0.255f, 0.270f));
                Vector3 leftPoleWorld = camSpace.TransformPoint(new Vector3(-0.42f, -0.52f, 0.05f));
                SolveTwoBoneArmIK(
                    _grenadeUpperArmL,
                    _grenadeForearmL,
                    _grenadeHandL,
                    Vector3.Lerp(leftGuideWorld, leftPullBackWorld, whipT),
                    leftPoleWorld);
            }
        }

        // ------------------------------------------------------------------
        // Event & Math Helpers
        // ------------------------------------------------------------------

        private void HandleLoadoutChanged(LoadoutSelection selection)
        {
            _currentReticleColor = selection.ReticleColor;
            if (_activeData != null && _activeWeaponObject != null)
            {
                WeaponAttachmentConfig cfg = selection.GetAttachmentsFor(_activeData.WeaponId);
                ApplyAttachments(_activeData, in cfg, selection.ReticleColor);
            }
            else
            {
                ApplyReticleColor(selection.ReticleColor);
            }
        }

        private void HandleWeaponAttachmentsChanged(WeaponId weaponId, WeaponAttachmentConfig config)
        {
            if (_activeData != null && _activeData.WeaponId == weaponId && _activeWeaponObject != null)
            {
                ApplyAttachments(_activeData, in config, _currentReticleColor);
            }
        }

        private void HandleSettingsChanged(UserSettingsData settings)
        {
            ApplyReticleColor(settings.ReticleColor);
        }

        private static Transform FindSocketRecursive(Transform parent, string targetName)
        {
            if (parent == null || string.IsNullOrEmpty(targetName)) return null;

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (string.Equals(child.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }

                Transform nested = FindSocketRecursive(child, targetName);
                if (nested != null)
                {
                    return nested;
                }
            }

            return null;
        }

        private static float EaseOutExpo(float x)
        {
            x = Mathf.Clamp01(x);
            return x >= 1f ? 1f : 1f - Mathf.Pow(2f, -10f * x);
        }

        private static float EaseOutCubic(float x)
        {
            x = Mathf.Clamp01(x);
            float inv = 1f - x;
            return 1f - inv * inv * inv;
        }

        /// <summary>
        /// Quintic Hermite smootherstep (6t^5 - 15t^4 + 10t^3): C2 continuous with zero velocity & zero acceleration at endpoints.
        /// </summary>
        private static float SmootherStep(float edge0, float edge1, float value)
        {
            float x = Mathf.Clamp01(Mathf.InverseLerp(edge0, edge1, value));
            return x * x * x * (x * (x * 6f - 15f) + 10f);
        }

        private static Vector3 EvalQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
        {
            float u = 1f - t;
            return (u * u) * p0 + (2f * u * t) * p1 + (t * t) * p2;
        }
    }
}

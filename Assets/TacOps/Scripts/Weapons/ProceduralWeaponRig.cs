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
    public sealed class ProceduralWeaponRig : MonoBehaviour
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
        private Transform _ejectSocket;
        private Transform _opticSightAnchor;
        private Transform _laserEmitter;
        private Transform _leftGripSocket;
        private Transform _rightGripSocket;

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
        private bool _adsEntering;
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
        private float _recoilLastShotTime = -10f;
        private int _recoilBurstCounter;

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

        // Grenade cook/throw state
        private bool _isGrenadeActive;
        private bool _isGrenadeCooking;
        private float _grenadeThrowProgress;
        private float _grenadeCookTimer;
        private Vector3 _grenadeRestLocalPos = new Vector3(0.14f, -0.16f, 0.34f);

        // External locomotion feeds
        private Vector2 _lookDelta;
        private float _bobPhase;
        private float _speedNorm;
        private bool _isGrounded = true;
        private bool _isSprinting;
        private bool _isTacSprinting;
        private bool _isSliding;

        // V13 Heavy-Tactical Motion Inertia, Vault/Mantle Choreography & Weapon Inspect [I]
        private const float WeaponInspectDurationSeconds = 2.40f;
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
        public bool HasEquipAnimation => _useSkinnedAnimator && _hasEquipState;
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
        public bool HasArticulatedHands => _useSkinnedAnimator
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
            TacOpsEvents.OnLoadoutChanged -= HandleLoadoutChanged;
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnPlayerRespawned -= HandlePlayerRespawned;

            SetScopeOverlayHidden(false);
            RestoreDeadRenderers();
            _currentReloadCameraEuler = Vector3.zero;
            cameraRig?.SetReloadCameraOffset(Vector3.zero);
        }

        private void OnDestroy()
        {
            SetScopeOverlayHidden(false);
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
                _recoilBurstCounter = 0;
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

        /// <summary>
        /// Backwards-compatible helper: with True 3D Dual-Render PiP sniper optics, ViewmodelCamera
        /// MUST remain enabled throughout ADS so the 3D scope housing, turrets, and PiP glass lens stay visible.
        /// </summary>
        public void SetScopeOverlayHidden(bool hidden)
        {
            if (hidden && (_pipLensBindings.Count > 0 || (_activeData != null && _activeData.OpticType == OpticType.MagnifiedScope)))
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
                    bool showLegacyArms = visible && !_useSkinnedAnimator;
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

            if (!_useSkinnedAnimator)
            {
                UpdateReloadSprings(dt);
            }

            UpdateBoltAndTrigger(dt);
            ApplyWeaponTransform();

            if (!_useSkinnedAnimator)
            {
                UpdateReloadSubParts();
                UpdateArmsAlignment(dt, snapImmediate: false);
            }

            UpdateReloadCameraMicroMotion(dt, snapImmediate: false);
            UpdateGrenadeViewmodel(dt);
            UpdatePipScopeLensMaterial(dt);
            PushAdsBlendToVfxAndHud(_adsEasedBlend);
        }

        /// <summary>
        /// Binds a weapon viewmodel instance and discovers its Blender socket hierarchy &amp; optional
        /// unified skinned Animator (VM_Rig_&lt;Weapon&gt;). Computes exact mathematical ADS alignment
        /// placing OpticSightAnchor dead-center on ViewmodelCamera.
        /// </summary>
        public void BindWeapon(GameObject weaponInstance, WeaponDataSO data, bool slideLockedEmpty = false)
        {
            SetScopeOverlayHidden(false);
            _activeWeaponObject = weaponInstance;
            _activeData = data;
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
            _receiverTransform = null;
            _boltOrSlide = null;
            _magazine = null;
            _trigger = null;
            _muzzleSocket = null;
            _ejectSocket = null;
            _opticSightAnchor = null;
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

                _activeAnimator = weaponInstance.GetComponentInChildren<Animator>(true);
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

                // Evaluate Idle_Loop frame 0 before caching neutral Camera_Anim & OpticSightAnchor ADS alignment!
                TryInitializeSkinnedAnimatorPose();

                if (_boltOrSlide != null) _boltRestLocalPos = _boltOrSlide.localPosition;
                if (_magazine != null)
                {
                    _magRestLocalPos = _magazine.localPosition;
                    _magRestLocalRot = _magazine.localRotation;
                }
                if (_trigger != null) _triggerRestLocalEuler = _trigger.localEulerAngles;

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

            if (!_useSkinnedAnimator)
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
            _inspectElapsed = 0f;
            return true;
        }

        public void CancelInspect(bool instant = false)
        {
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
            float duration = Mathf.Max(0.05f, transitionSeconds);
            float dt = Time.deltaTime;
            _adsEntering = aiming;

            float step = dt / duration;
            _adsRawProgress = aiming
                ? Mathf.Min(1f, _adsRawProgress + step)
                : Mathf.Max(0f, _adsRawProgress - step * 1.15f);

            // Snappy EaseOutExpo for ADS entry & exit
            _adsEasedBlend = _adsEntering
                ? EaseOutExpo(_adsRawProgress)
                : 1f - EaseOutExpo(1f - _adsRawProgress);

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
            if (data == null) return;

            float clampedAds = Mathf.Clamp01(adsBlend);
            bool isMagnifiedOptic = data.OpticType == OpticType.MagnifiedScope || data.WeaponId == WeaponId.SR7;

            if (Time.time - _recoilLastShotTime > 0.28f)
            {
                _recoilBurstCounter = 0;
            }
            _recoilLastShotTime = Time.time;
            _recoilBurstCounter++;
            float burstHeat = Mathf.Clamp01((_recoilBurstCounter - 1) / 8f);

            // Distinct 8-weapon dual-stage spring-damper mechanical signatures:
            // Stage 1 (sharp chamber/bolt snap) + Stage 2 (weighted shoulder settle & organic torque).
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

            // Alternating-biased micro axial roll (+/-1.2..3.2 deg) + organic horizontal torque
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
            _recoilPos.z = Mathf.Clamp(_recoilPos.z * 0.44f - targetKickZ * 0.54f, maxZ, 0.014f);

            _recoilEuler.x = Mathf.Clamp(_recoilEuler.x * 0.48f - targetPitch * 0.44f, -9.2f, 3.6f);
            _recoilEuler.y = Mathf.Clamp(_recoilEuler.y + yawShot * 0.42f, -3.4f, 3.4f);
            _recoilEuler.z = Mathf.Clamp(_recoilEuler.z * 0.44f + rollShot * 0.48f, -5.2f, 5.2f);

            _recoilPosVel += new Vector3(lateralX * 21f, liftY * 19f, -targetKickZ * 24f);
            _recoilEulerVel += new Vector3(-targetPitch * 22f, yawShot * 19f, rollShot * 25f);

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
        public void StartReload(bool isEmpty, float durationSeconds)
        {
            SetScopeOverlayHidden(false);
            _isReloading = true;
            _isEmptyReload = isEmpty;
            _reloadProgress = 0f;
            _reloadElapsedForSway = 0f;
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
                    _activeAnimator.CrossFadeInFixedTime(stateHash, 0.06f, 0);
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
        /// Cancels an active reload cleanly (on Tactical Sprint, Melee, Swap, or Resupply),
        /// crossfading back to Idle_Loop in 0.08s and restoring Animator speed to 1.0.
        /// </summary>
        public void CancelReload()
        {
            _isReloading = false;
            _isEmptyReload = false;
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
        public void StartEquip(float durationSeconds)
        {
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

        public void SetGrenadeState(bool active, bool cooking, float throwProgressNormalized)
        {
            if (active && !_isGrenadeActive)
            {
                _grenadeCookTimer = 0f;
            }

            _isGrenadeActive = active;
            _isGrenadeCooking = cooking;
            _grenadeThrowProgress = Mathf.Clamp01(throwProgressNormalized);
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

            bool isMagnifiedScopeWeapon = _activeData != null && _activeData.OpticType == OpticType.MagnifiedScope;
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

        public Vector3 GetMuzzleWorldPosition(Transform fallbackCameraTransform)
        {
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

        private void ComputeExactAdsLocalPose(Transform weaponRoot, WeaponDataSO data)
        {
            Vector3 fallbackAds = data != null ? data.AdsLocalOffset : new Vector3(0f, -0.095f, 0.285f);
            _computedAdsLocalRot = Quaternion.identity;

            if (!useOpticSightAnchorAlignment || _opticSightAnchor == null || weaponRoot == null)
            {
                _computedAdsLocalPos = fallbackAds;
                return;
            }

            Transform referenceFrame = weaponPivot != null ? weaponPivot : weaponRoot;
            Vector3 opticLocal = referenceFrame.InverseTransformPoint(_opticSightAnchor.position);

            if (viewmodelCamera != null && viewmodelCamera.nearClipPlane > 0.015f)
            {
                viewmodelCamera.nearClipPlane = 0.01f;
            }

            float eyeRelief = rifleEyeReliefZ;
            if (data != null && data.AdsEyeReliefZ > 0.04f)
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
                    case WeaponId.SR7:   eyeRelief = sniperEyeReliefZ; break;
                    default:             eyeRelief = rifleEyeReliefZ; break;
                }
            }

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
                if (r == null)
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
                Vector2 targetOffset = new Vector2(
                    Mathf.Clamp(-_lookDelta.x * 0.0042f, -0.095f, 0.095f)
                        + Mathf.Clamp(-_pipInputMoveX * 0.028f, -0.032f, 0.032f)
                        + Mathf.Clamp(swayDeg.x * 0.045f, -0.028f, 0.028f),
                    Mathf.Clamp(-_lookDelta.y * 0.0042f, -0.095f, 0.095f)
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
                if (r == null) continue;

                string goName = r.gameObject.name;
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
                        (_activeData != null && _activeData.OpticType == OpticType.MagnifiedScope) ||
                        matName.IndexOf("ReticleScope", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    float scaleFactor = isMagnifiedScopeReticle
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

        private void UpdateStanceBlends(float dt)
        {
            float blendSpeed = 1f - Mathf.Exp(-12f * dt);
            float sprintReloadSpeed = 1f - Mathf.Exp(-10f * dt);

            // Reload animation ALWAYS takes strict visual priority over sprint-carry poses so hands clearly
            // complete mag swap / shell insert / bolt rack while sprinting, then smoothly blends back to sprint!
            float sprintTarget = (_isSprinting && !_isTacSprinting && !_isReloading && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float tacTarget = (_isTacSprinting && !_isReloading && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float slideTarget = (_isSliding && !_isReloading && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;

            float sprintReloadTarget = (_isReloading && _isSprinting && !_isTacSprinting && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float tacSprintReloadTarget = (_isReloading && _isTacSprinting && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float slideReloadTarget = (_isReloading && _isSliding && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;

            bool isMagnified = _activeData != null && _activeData.OpticType == OpticType.MagnifiedScope;
            float slideAdsAtten = isMagnified ? 0.99f : 0.88f;

            _sprintBlend = Mathf.Lerp(_sprintBlend, sprintTarget * (1f - _adsEasedBlend), blendSpeed);
            _tacSprintBlend = Mathf.Lerp(_tacSprintBlend, tacTarget * (1f - _adsEasedBlend), blendSpeed);
            _slideBlend = Mathf.Lerp(_slideBlend, slideTarget * (1f - _adsEasedBlend * slideAdsAtten), 1f - Mathf.Exp(-14f * dt));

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

        private void UpdateSway(float dt)
        {
            float adsScale = Mathf.Lerp(1f, swayAdsMultiplier, _adsEasedBlend);
            adsScale *= Mathf.Lerp(1f, 0.58f, _tacStanceBlend);
            if (_activeData != null && _activeData.OpticType == OpticType.MagnifiedScope)
            {
                // Keep 3D PiP circular lens rock-steady centered in ADS while _EyeOffset expresses optical eye-relief inertia
                adsScale *= Mathf.Lerp(1f, 0.25f, _adsEasedBlend);
            }
            if (_isReloading) adsScale *= 0.40f;

            Vector3 targetPos = new Vector3(
                Mathf.Clamp(-_lookDelta.x * swayPosAmount * adsScale, -swayMaxPos, swayMaxPos),
                Mathf.Clamp(-_lookDelta.y * swayPosAmount * adsScale, -swayMaxPos, swayMaxPos),
                0f);

            Vector3 targetEuler = new Vector3(
                Mathf.Clamp(_lookDelta.y * swayRotAmount * 0.65f * adsScale, -swayMaxRot, swayMaxRot),
                Mathf.Clamp(-_lookDelta.x * swayRotAmount * adsScale, -swayMaxRot, swayMaxRot),
                Mathf.Clamp(-_lookDelta.x * swayRotAmount * 1.15f * adsScale, -swayMaxRot * 1.3f, swayMaxRot * 1.3f));

            float lerp = 1f - Mathf.Exp(-swaySmoothSpeed * dt);
            _swayPos = Vector3.Lerp(_swayPos, targetPos, lerp);
            _swayEuler = Vector3.Lerp(_swayEuler, targetEuler, lerp);
        }

        private void UpdateMotionInertiaAndVault(float dt)
        {
            float clampedDt = Mathf.Min(dt, 0.033f);
            bool isMagnified = _activeData != null && _activeData.OpticType == OpticType.MagnifiedScope;
            bool sprintingNow = _isSprinting || _isTacSprinting;

            // 1. Sprint-to-stop deceleration dip & forward pitch recovery
            float speedDrop = _prevSpeedNorm - _speedNorm;
            if ((_wasSprintingMotion && !sprintingNow && !_isSliding && !_isVaulting)
                || (_isGrounded && speedDrop > 0.28f && _prevSpeedNorm > 0.55f && !_isSliding))
            {
                float stopScale = _wasSprintingMotion ? 1.0f : Mathf.Clamp01(speedDrop * 2.2f);
                _inertiaPosVel += new Vector3(0.025f, -0.24f, 0.16f) * stopScale;
                _inertiaEulerVel += new Vector3(44f, 8f, -18f) * stopScale;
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
                float landWeight = Mathf.Lerp(0.38f, 1.35f, fallNorm);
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

            // Integrate critically-ish damped inertia spring (substepped for frame-rate stability)
            int sub = clampedDt > 0.016f ? 2 : 1;
            float subDt = clampedDt / sub;
            const float inertiaPosK = 195f;
            const float inertiaPosC = 20.5f;
            const float inertiaRotK = 185f;
            const float inertiaRotC = 19.5f;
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
            if (_isReloading) strafeAdsAtten *= 0.45f;
            Vector3 targetStrafePos = new Vector3(-_inputMoveX * 0.0095f * strafeAdsAtten, 0f, 0f);
            Vector3 targetStrafeEuler = new Vector3(
                0f,
                _inputMoveX * 0.95f * strafeAdsAtten,
                -_inputMoveX * 2.55f * strafeAdsAtten);
            float strafeLerp = 1f - Mathf.Exp(-10.5f * clampedDt);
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
            bool isHeavy = _activeData != null && (_activeData.WeaponId == WeaponId.MG55 || _activeData.WeaponId == WeaponId.SR7);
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
            // High-stiffness under-damped tactical mechanical spring (fast punch out, weighty crisp settle),
            // substepped cleanly so high stiffness remains 100% stable across 30-240 FPS.
            float clampedDt = Mathf.Min(dt, 0.033f);
            int substeps = clampedDt > 0.016f ? 2 : 1;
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
                case WeaponId.SR7:   return new Vector3(hipStanceEuler.x * 1.10f, hipStanceEuler.y * 1.05f, hipStanceEuler.z * 1.08f);
                default:             return hipStanceEuler;
            }
        }

        private void ApplyWeaponTransform()
        {
            Vector3 hipPos = _activeData != null ? _activeData.HipLocalOffset : new Vector3(0.18f, -0.17f, 0.35f);
            float reloadHipFade = _useSkinnedAnimator
                ? _reloadHipFadeBlend
                : (1f - Mathf.Clamp01(_reloadPoseEulerCurrent.magnitude / 18f));
            Vector3 effectiveHipEuler = GetHipStanceEuler() * reloadHipFade;

            // Base Hip <-> Centered Canted Tac-Stance <-> Full ADS pose (whole weaponPivot moves -> 0.000mm hand grip lock!).
            // Blend effectiveHipEuler out completely in Tac-Stance so the barrel aligns straight forward down screen center.
            Vector3 tacOffsetPos = _activeData != null ? _activeData.TacStanceLocalOffset : new Vector3(-0.154f, 0.076f, -0.163f);
            Vector3 tacOffsetEuler = _activeData != null ? _activeData.TacStanceLocalEuler : new Vector3(0.0f, 0.0f, 48.0f);
            float tsU = Mathf.Clamp01(_tacStanceBlend);
            float tsSmooth = tsU * tsU * (3f - 2f * tsU); // Explicit Hermite smoothstep
            Vector3 readyPos = hipPos + tacOffsetPos * tsSmooth;
            Vector3 readyEuler = Vector3.Lerp(effectiveHipEuler, tacOffsetEuler, tsSmooth);

            Vector3 pos = Vector3.Lerp(readyPos, _computedAdsLocalPos, _adsEasedBlend);
            Vector3 euler = Vector3.Lerp(readyEuler, _computedAdsLocalRot.eulerAngles, _adsEasedBlend);

            // Subtle ADS transition cant-roll arc (attenuated during Tac-Stance handoff so direct cant->ADS stays seamless)
            if (_adsRawProgress > 0.001f && _adsRawProgress < 0.999f)
            {
                float adsArc = Mathf.Sin(_adsRawProgress * Mathf.PI) * (1f - tsSmooth);
                bool isMagnifiedOptic = _activeData != null && _activeData.OpticType == OpticType.MagnifiedScope;
                float opticDamp = isMagnifiedOptic ? 0.50f : 1.0f;
                float cantDeg = (_adsEntering ? 3.5f : -2.2f) * adsArc * opticDamp;
                pos.y -= 0.0038f * adsArc * opticDamp;
                pos.x -= (_adsEntering ? 0.0032f : -0.0020f) * adsArc * opticDamp;
                euler.z += cantDeg;
                euler.x += (_adsEntering ? -0.75f : 0.55f) * adsArc * opticDamp;
            }

            // Sprint / Tactical Sprint High-Ready / Slide Cant poses
            pos += sprintOffsetPos * _sprintBlend;
            euler += sprintOffsetEuler * _sprintBlend;

            pos += tacSprintOffsetPos * _tacSprintBlend;
            euler += tacSprintOffsetEuler * _tacSprintBlend;

            if (_slideBlend > 0.001f)
            {
                // Tactical canted weapon pose during slide + subtle ground-vibration rumble proportional to speed
                float cantBias = _slideRollSign < 0f ? 1.0f : 0.72f;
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
            if (_isGrounded && !_isSliding && _speedNorm > 0.05f)
            {
                float adsBobMin = (_activeData != null && _activeData.OpticType == OpticType.MagnifiedScope) ? 0.06f : 0.15f;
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
            if (!_useSkinnedAnimator)
            {
                pos += _reloadPosePosCurrent + _reloadImpulsePos;
                euler += _reloadPoseEulerCurrent + _reloadImpulseEuler;
            }

            // Quick Melee Bash swing
            if (_isMeleeActive)
            {
                ComputeMeleePose(_meleeProgress, out Vector3 mPos, out Vector3 mEuler);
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
            float effectiveLower = _isGrenadeActive ? 1f : Mathf.Max(_equipBlend, raiseLower * raiseLower);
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
            bool isMagForInertia = _activeData != null && _activeData.OpticType == OpticType.MagnifiedScope;
            float inertiaAdsScale = (isMagForInertia
                ? Mathf.Lerp(1f, 0.14f, _adsEasedBlend)
                : Mathf.Lerp(1f, 0.28f, _adsEasedBlend)) * Mathf.Lerp(1f, 0.62f, tsSmooth);

            // Rotate subtle recoil kick along canted roll angle in Tactical Stance for authentic diagonal bore-axis climb
            Vector3 recoilPosTotal = _recoilPos + _recoilSettlePos;
            Vector3 recoilEulerTotal = _recoilEuler + _recoilSettleEuler;
            float activeCantRollDeg = tacOffsetEuler.z * tsSmooth * (1f - _adsEasedBlend);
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
            euler += _swayEuler
                + (_inertiaEuler * inertiaAdsScale)
                + _strafeEulerCurrent
                + new Vector3(_airFloatPitch, 0f, 0f)
                + recoilEulerTotal;

            weaponPivot.localPosition = pos;
            weaponPivot.localRotation = Quaternion.Euler(euler);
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

            if (sampleCameraBone)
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
        // Melee & Grenade Viewmodel Poses
        // ------------------------------------------------------------------

        private static void ComputeMeleePose(float t, out Vector3 posOffset, out Vector3 eulerOffset)
        {
            if (t < 0.24f)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.24f);
                posOffset = new Vector3(0.09f, -0.03f, -0.06f) * k;
                eulerOffset = new Vector3(-8f, 22f, -24f) * k;
            }
            else if (t < 0.52f)
            {
                float k = EaseOutExpo((t - 0.24f) / 0.28f);
                posOffset = Vector3.Lerp(new Vector3(0.09f, -0.03f, -0.06f), new Vector3(-0.22f, 0.04f, 0.16f), k);
                eulerOffset = Vector3.Lerp(new Vector3(-8f, 22f, -24f), new Vector3(14f, -48f, 34f), k);
            }
            else
            {
                float k = Mathf.SmoothStep(0f, 1f, (t - 0.52f) / 0.48f);
                posOffset = Vector3.Lerp(new Vector3(-0.22f, 0.04f, 0.16f), Vector3.zero, k);
                eulerOffset = Vector3.Lerp(new Vector3(14f, -48f, 34f), Vector3.zero, k);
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
                if (grenadeViewmodel.activeSelf)
                {
                    grenadeViewmodel.SetActive(false);
                }
                return;
            }

            if (!grenadeViewmodel.activeSelf)
            {
                grenadeViewmodel.SetActive(true);
            }

            Transform gt = grenadeViewmodel.transform;
            if (_isGrenadeCooking)
            {
                _grenadeCookTimer += dt;
                float jitter = Mathf.Sin(_grenadeCookTimer * 36f) * 0.0025f;
                gt.localPosition = _grenadeRestLocalPos + new Vector3(0.05f + jitter, 0.03f, -0.05f);
                gt.localRotation = Quaternion.Euler(-16f, -12f, 10f);
            }
            else
            {
                float t = EaseOutExpo(_grenadeThrowProgress);
                gt.localPosition = Vector3.Lerp(
                    _grenadeRestLocalPos + new Vector3(0.05f, 0.03f, -0.05f),
                    _grenadeRestLocalPos + new Vector3(-0.08f, 0.09f, 0.28f),
                    t);
                gt.localRotation = Quaternion.Euler(Mathf.Lerp(-16f, 45f, t), -10f, 8f);
                if (_grenadeThrowProgress >= 0.65f)
                {
                    grenadeViewmodel.SetActive(false);
                }
            }
        }

        // ------------------------------------------------------------------
        // Event & Math Helpers
        // ------------------------------------------------------------------

        private void HandleLoadoutChanged(LoadoutSelection selection)
        {
            ApplyReticleColor(selection.ReticleColor);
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

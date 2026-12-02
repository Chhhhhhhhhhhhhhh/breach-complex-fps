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
        [SerializeField] private float sniperEyeReliefZ = 0.125f;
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
        [SerializeField] private Vector3 hipStanceEuler = new Vector3(1.0f, 3.0f, 1.6f);
        [SerializeField] private Vector3 sprintOffsetPos = new Vector3(-0.045f, -0.065f, -0.035f);
        [SerializeField] private Vector3 sprintOffsetEuler = new Vector3(14f, -28f, 16f);
        [SerializeField] private Vector3 tacSprintOffsetPos = new Vector3(-0.065f, 0.045f, -0.055f);
        [SerializeField] private Vector3 tacSprintOffsetEuler = new Vector3(-36f, -34f, 22f);
        [SerializeField] private Vector3 slideOffsetPos = new Vector3(-0.055f, -0.045f, -0.02f);
        [SerializeField] private Vector3 slideOffsetEuler = new Vector3(4f, -8f, 32f);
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

        // Optic reticle renderers
        private readonly List<Renderer> _reticleRenderers = new List<Renderer>(6);
        private readonly Dictionary<Transform, Vector3> _reticleRestScales = new Dictionary<Transform, Vector3>(6);
        private MaterialPropertyBlock _reticleMpb;
        private ReticleColorOption _currentReticleColor = ReticleColorOption.Crimson;

        // Computed exact ADS local pose
        private Vector3 _computedAdsLocalPos;
        private Quaternion _computedAdsLocalRot = Quaternion.identity;

        // Continuous procedural states
        private float _adsRawProgress;
        private float _adsEasedBlend;
        private bool _adsEntering;
        private float _sprintBlend;
        private float _tacSprintBlend;
        private float _slideBlend;
        private float _equipBlend; // 0 = equipped, 1 = lowered/holstered

        private Vector3 _swayPos;
        private Vector3 _swayEuler;

        private Vector3 _recoilPos;
        private Vector3 _recoilPosVel;
        private Vector3 _recoilEuler;
        private Vector3 _recoilEulerVel;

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
        public bool IsDeadState => _isDead;
        public bool IsWeaponDroppedForDeath => _isDead && _deadDropComplete;
        public bool IsReloading => _isReloading;
        public float ReloadProgress => _reloadProgress;
        public float AdsVisualBlend => _adsEasedBlend;
        public ReticleColorOption CurrentReticleColor => _currentReticleColor;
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
            // Auto-upgrade legacy close-in eye-relief values serialized in older scenes
            if (rifleEyeReliefZ < 0.24f) rifleEyeReliefZ = 0.265f;
            if (smgEyeReliefZ < 0.22f) smgEyeReliefZ = 0.250f;
            if (pistolEyeReliefZ < 0.26f) pistolEyeReliefZ = 0.305f;
            if (lmgEyeReliefZ < 0.24f) lmgEyeReliefZ = 0.270f;
            if (sniperEyeReliefZ < 0.09f || sniperEyeReliefZ > 0.17f) sniperEyeReliefZ = 0.125f;
            if (opticReticleQuadScale > 0.58f) opticReticleQuadScale = 0.50f;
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

            RestoreDeadRenderers();
            _currentReloadCameraEuler = Vector3.zero;
            cameraRig?.SetReloadCameraOffset(Vector3.zero);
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
                _currentReloadCameraEuler = Vector3.zero;
                cameraRig?.SetReloadCameraOffset(Vector3.zero);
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
                _recoilPos = Vector3.zero;
                _recoilPosVel = Vector3.zero;
                _recoilEuler = Vector3.zero;
                _recoilEulerVel = Vector3.zero;
                _sprintBlend = 0f;
                _tacSprintBlend = 0f;
                _slideBlend = 0f;
                _equipBlend = 0f;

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

        public void SetViewmodelVisible(bool visible)
        {
            _isViewmodelVisible = visible;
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
            PushAdsBlendToVfxAndHud(_adsEasedBlend);
        }

        /// <summary>
        /// Binds a weapon viewmodel instance and discovers its Blender socket hierarchy &amp; optional
        /// unified skinned Animator (VM_Rig_&lt;Weapon&gt;). Computes exact mathematical ADS alignment
        /// placing OpticSightAnchor dead-center on ViewmodelCamera.
        /// </summary>
        public void BindWeapon(GameObject weaponInstance, WeaponDataSO data, bool slideLockedEmpty = false)
        {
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
            _reloadHipFadeBlend = 1f;
            _currentReloadCameraEuler = Vector3.zero;
            cameraRig?.SetReloadCameraOffset(Vector3.zero);
            ResetReloadVisualStateImmediate();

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
                ComputeExactAdsLocalPose(root, data);
                ApplyReticleColor(_currentReticleColor);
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
            bool isSliding)
        {
            _lookDelta = lookDelta;
            _bobPhase = bobPhase;
            _speedNorm = Mathf.Clamp01(speedNormalized);
            _isGrounded = isGrounded;
            _isSprinting = isSprinting;
            _isTacSprinting = isTacSprinting;
            _isSliding = isSliding;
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

            // Weapon-tuned mechanical shoulder kick:
            // Hipfire Z-kick -0.029..-0.042m, tight crisp ADS Z-kick -0.0145..-0.022m so optic stays crystal readable!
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

            switch (data.WeaponId)
            {
                case WeaponId.MP7:
                    hipKickZ = 0.029f;
                    adsKickZ = 0.0145f;
                    hipPitchDeg = 2.65f;
                    adsPitchDeg = 1.25f;
                    hipRollDeg = 1.25f;
                    adsRollDeg = 0.78f;
                    hipLateralX = 0.0038f;
                    adsLateralX = 0.0016f;
                    hipYawDeg = 0.75f;
                    adsYawDeg = 0.35f;
                    minBoltTravel = 0.044f;
                    break;

                case WeaponId.M1911:
                    hipKickZ = 0.042f;
                    adsKickZ = 0.022f;
                    hipPitchDeg = 5.20f;
                    adsPitchDeg = 2.55f;
                    hipRollDeg = 1.75f;
                    adsRollDeg = 1.05f;
                    hipLateralX = 0.0042f;
                    adsLateralX = 0.0018f;
                    hipYawDeg = 0.70f;
                    adsYawDeg = 0.35f;
                    minBoltTravel = 0.052f;
                    break;

                case WeaponId.M870:
                    hipKickZ = 0.056f;
                    adsKickZ = 0.026f;
                    hipPitchDeg = 5.60f;
                    adsPitchDeg = 2.65f;
                    hipRollDeg = 2.20f;
                    adsRollDeg = 1.20f;
                    hipLateralX = 0.0052f;
                    adsLateralX = 0.0022f;
                    hipYawDeg = 1.10f;
                    adsYawDeg = 0.50f;
                    minBoltTravel = 0.085f;
                    break;

                case WeaponId.HC50:
                    hipKickZ = 0.062f;
                    adsKickZ = 0.030f;
                    hipPitchDeg = 7.40f;
                    adsPitchDeg = 3.80f;
                    hipRollDeg = 2.40f;
                    adsRollDeg = 1.45f;
                    hipLateralX = 0.0056f;
                    adsLateralX = 0.0024f;
                    hipYawDeg = 1.15f;
                    adsYawDeg = 0.55f;
                    minBoltTravel = 0.058f;
                    break;

                case WeaponId.KR76:
                    hipKickZ = 0.044f;
                    adsKickZ = 0.022f;
                    hipPitchDeg = 4.45f;
                    adsPitchDeg = 2.15f;
                    hipRollDeg = 1.80f;
                    adsRollDeg = 1.05f;
                    hipLateralX = 0.0050f;
                    adsLateralX = 0.0022f;
                    hipYawDeg = 1.05f;
                    adsYawDeg = 0.48f;
                    minBoltTravel = 0.064f;
                    break;

                case WeaponId.MG55:
                    hipKickZ = 0.038f;
                    adsKickZ = 0.019f;
                    hipPitchDeg = 3.30f;
                    adsPitchDeg = 1.65f;
                    hipRollDeg = 1.85f;
                    adsRollDeg = 1.10f;
                    hipLateralX = 0.0054f;
                    adsLateralX = 0.0025f;
                    hipYawDeg = 1.15f;
                    adsYawDeg = 0.55f;
                    minBoltTravel = 0.058f;
                    break;

                case WeaponId.SR7:
                    hipKickZ = 0.062f;
                    adsKickZ = 0.028f;
                    hipPitchDeg = 6.20f;
                    adsPitchDeg = 2.85f;
                    hipRollDeg = 2.10f;
                    adsRollDeg = 1.15f;
                    hipLateralX = 0.0046f;
                    adsLateralX = 0.0018f;
                    hipYawDeg = 0.90f;
                    adsYawDeg = 0.40f;
                    minBoltTravel = 0.072f;
                    break;

                case WeaponId.M4A1:
                default:
                    hipKickZ = 0.034f;
                    adsKickZ = 0.0170f;
                    hipPitchDeg = 3.35f;
                    adsPitchDeg = 1.50f;
                    hipRollDeg = 1.40f;
                    adsRollDeg = 0.84f;
                    hipLateralX = 0.0042f;
                    adsLateralX = 0.0018f;
                    hipYawDeg = 0.80f;
                    adsYawDeg = 0.36f;
                    minBoltTravel = 0.054f;
                    break;
            }

            float targetKickZ = Mathf.Lerp(hipKickZ, adsKickZ, clampedAds);
            float targetPitch = Mathf.Lerp(hipPitchDeg, adsPitchDeg, clampedAds);
            float targetRollMag = Mathf.Lerp(hipRollDeg, adsRollDeg, clampedAds);
            float targetLatX = Mathf.Lerp(hipLateralX, adsLateralX, clampedAds);
            float targetYawMag = Mathf.Lerp(hipYawDeg, adsYawDeg, clampedAds);

            // Alternating-biased micro roll jitter + lateral snap gives every shot alive steel-machinery energy
            _recoilRollAlternator = -_recoilRollAlternator;
            float rollSign = Random.value > 0.22f ? _recoilRollAlternator : -_recoilRollAlternator;
            float rollShot = rollSign * Random.Range(0.78f, 1.18f) * targetRollMag;
            float lateralX = Random.Range(-targetLatX, targetLatX);
            float yawShot = Random.Range(-targetYawMag, targetYawMag);
            float liftY = targetKickZ * Mathf.Lerp(0.18f, 0.08f, clampedAds);

            // Instant frame-0 mechanical shoulder snap (prevents soft slow ramp) + high-energy spring impulse
            float maxZ = Mathf.Lerp(-0.066f, -0.032f, clampedAds);
            _recoilPos.x = Mathf.Clamp(_recoilPos.x + lateralX * 0.48f, -0.018f, 0.018f);
            _recoilPos.y = Mathf.Clamp(_recoilPos.y + liftY * 0.45f, -0.014f, 0.022f);
            _recoilPos.z = Mathf.Clamp(_recoilPos.z * 0.45f - targetKickZ * 0.52f, maxZ, 0.014f);

            _recoilEuler.x = Mathf.Clamp(_recoilEuler.x * 0.50f - targetPitch * 0.42f, -8.5f, 3.5f);
            _recoilEuler.y = Mathf.Clamp(_recoilEuler.y + yawShot * 0.42f, -3.2f, 3.2f);
            _recoilEuler.z = Mathf.Clamp(_recoilEuler.z * 0.45f + rollShot * 0.45f, -4.8f, 4.8f);

            _recoilPosVel += new Vector3(lateralX * 19f, liftY * 18f, -targetKickZ * 21.5f);
            _recoilEulerVel += new Vector3(-targetPitch * 20f, yawShot * 18f, rollShot * 22f);

            // Cap cumulative burst velocity so sustained full-auto stays snappy without shoving optic into nearClip
            float zVelMin = Mathf.Lerp(-1.45f, -0.78f, clampedAds);
            _recoilPosVel.x = Mathf.Clamp(_recoilPosVel.x, -0.38f, 0.38f);
            _recoilPosVel.y = Mathf.Clamp(_recoilPosVel.y, -0.32f, 0.42f);
            _recoilPosVel.z = Mathf.Clamp(_recoilPosVel.z, zVelMin, 0.55f);
            _recoilEulerVel.x = Mathf.Clamp(_recoilEulerVel.x, -120f, 75f);
            _recoilEulerVel.y = Mathf.Clamp(_recoilEulerVel.y, -48f, 48f);
            _recoilEulerVel.z = Mathf.Clamp(_recoilEulerVel.z, -72f, 72f);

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
                _slideBlend = 0f;

                int stateHash = isEmptyReload ? HashReloadEmpty : HashReloadTactical;
                _activeAnimator.speed = 1f;
                if (_activeAnimator.isActiveAndEnabled)
                {
                    _activeAnimator.Play(stateHash, 0, clamped);
                    _activeAnimator.Update(0f);
                }

                ApplyWeaponTransform();
                UpdateReloadCameraMicroMotion(0.016f, snapImmediate: true);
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

            for (int i = 0; i < _reticleRenderers.Count; i++)
            {
                Renderer r = _reticleRenderers[i];
                if (r == null) continue;

                r.GetPropertyBlock(_reticleMpb);
                _reticleMpb.SetColor(BaseColorId, hdrColor);
                _reticleMpb.SetColor(ColorId, hdrColor);
                _reticleMpb.SetColor(EmissionColorId, hdrColor);
                r.SetPropertyBlock(_reticleMpb);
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

            float eyeRelief = rifleEyeReliefZ;
            if (data != null && data.AdsEyeReliefZ > 0.12f)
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
            float sprintTarget = (_isSprinting && !_isTacSprinting && !_isReloading && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float tacTarget = (_isTacSprinting && !_isReloading && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;
            float slideTarget = (_isSliding && !_isReloading && !_isMeleeActive && !_isGrenadeActive) ? 1f : 0f;

            _sprintBlend = Mathf.Lerp(_sprintBlend, sprintTarget * (1f - _adsEasedBlend), blendSpeed);
            _tacSprintBlend = Mathf.Lerp(_tacSprintBlend, tacTarget * (1f - _adsEasedBlend), blendSpeed);
            _slideBlend = Mathf.Lerp(_slideBlend, slideTarget * (1f - _adsEasedBlend * 0.65f), blendSpeed);

            float hipFadeTarget = _isReloading ? 0f : 1f;
            _reloadHipFadeBlend = Mathf.Lerp(_reloadHipFadeBlend, hipFadeTarget, 1f - Mathf.Exp(-14f * dt));
        }

        private void UpdateSway(float dt)
        {
            float adsScale = Mathf.Lerp(1f, swayAdsMultiplier, _adsEasedBlend);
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

        private void UpdateRecoilSpring(float dt)
        {
            // High-stiffness under-damped tactical mechanical spring (fast punch out, weighty crisp settle),
            // substepped cleanly so high stiffness remains 100% stable across 30-240 FPS.
            float clampedDt = Mathf.Min(dt, 0.033f);
            int substeps = clampedDt > 0.016f ? 2 : 1;
            float subDt = clampedDt / substeps;

            float posK = Mathf.Max(recoilSpringStiffness, mechanicalPosStiffness);
            float posC = Mathf.Clamp(mechanicalPosDamping, 16f, Mathf.Max(recoilSpringDamping, mechanicalPosDamping));
            float rotK = Mathf.Max(recoilSpringStiffness, mechanicalRotStiffness);
            float rotC = Mathf.Clamp(mechanicalRotDamping, 15f, Mathf.Max(recoilSpringDamping, mechanicalRotDamping));

            float minZ = Mathf.Lerp(Mathf.Min(recoilPosClampMin.z, -0.068f), -0.034f, _adsEasedBlend);
            float maxZ = Mathf.Max(recoilPosClampMax.z, 0.015f);
            float minX = Mathf.Min(recoilPosClampMin.x, -0.018f);
            float maxX = Mathf.Max(recoilPosClampMax.x,  0.018f);
            float minY = Mathf.Min(recoilPosClampMin.y, -0.016f);
            float maxY = Mathf.Max(recoilPosClampMax.y,  0.024f);

            float minPitch = Mathf.Min(recoilEulerClampMin.x, -8.5f);
            float maxPitch = Mathf.Max(recoilEulerClampMax.x,  3.5f);
            float minYaw = Mathf.Min(recoilEulerClampMin.y, -3.2f);
            float maxYaw = Mathf.Max(recoilEulerClampMax.y,  3.2f);
            float minRoll = Mathf.Min(recoilEulerClampMin.z, -4.8f);
            float maxRoll = Mathf.Max(recoilEulerClampMax.z,  4.8f);

            for (int i = 0; i < substeps; i++)
            {
                Vector3 posAccel = -posK * _recoilPos - posC * _recoilPosVel;
                _recoilPosVel += posAccel * subDt;
                _recoilPos += _recoilPosVel * subDt;

                Vector3 rotAccel = -rotK * _recoilEuler - rotC * _recoilEulerVel;
                _recoilEulerVel += rotAccel * subDt;
                _recoilEuler += _recoilEulerVel * subDt;
            }

            _recoilPos.x = Mathf.Clamp(_recoilPos.x, minX, maxX);
            _recoilPos.y = Mathf.Clamp(_recoilPos.y, minY, maxY);
            _recoilPos.z = Mathf.Clamp(_recoilPos.z, minZ, maxZ);

            _recoilEuler.x = Mathf.Clamp(_recoilEuler.x, minPitch, maxPitch);
            _recoilEuler.y = Mathf.Clamp(_recoilEuler.y, minYaw, maxYaw);
            _recoilEuler.z = Mathf.Clamp(_recoilEuler.z, minRoll, maxRoll);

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

            // Base Hip <-> ADS pose (authentic shoulder-carry hipfire angle snaps cleanly to exact 0° ADS sightline)
            Vector3 pos = Vector3.Lerp(hipPos, _computedAdsLocalPos, _adsEasedBlend);
            Vector3 euler = Vector3.Lerp(effectiveHipEuler, _computedAdsLocalRot.eulerAngles, _adsEasedBlend);

            // Sprint / Tactical Sprint High-Ready / Slide Cant poses
            pos += sprintOffsetPos * _sprintBlend;
            euler += sprintOffsetEuler * _sprintBlend;

            pos += tacSprintOffsetPos * _tacSprintBlend;
            euler += tacSprintOffsetEuler * _tacSprintBlend;

            pos += slideOffsetPos * _slideBlend;
            euler += slideOffsetEuler * _slideBlend;

            // Movement bob (attenuated 85% in ADS and 60% during reload -> keeps 40% subtle life!)
            if (_isGrounded && !_isSliding && _speedNorm > 0.05f)
            {
                float adsScale = Mathf.Lerp(1f, 0.15f, _adsEasedBlend);
                float relScale = _isReloading ? 0.40f : 1.0f;
                float sprintScale = Mathf.Lerp(1f, sprintBobMultiplier, Mathf.Max(_sprintBlend, _tacSprintBlend));
                float amp = _speedNorm * adsScale * relScale * sprintScale;

                pos.x += Mathf.Cos(_bobPhase) * walkBobPosX * amp;
                pos.y += Mathf.Abs(Mathf.Sin(_bobPhase)) * -walkBobPosY * amp;
                euler.z += Mathf.Cos(_bobPhase) * walkBobRotZ * amp;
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

            // Inertia sway + recoil spring
            pos += _swayPos + _recoilPos;
            euler += _swayEuler + _recoilEuler;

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

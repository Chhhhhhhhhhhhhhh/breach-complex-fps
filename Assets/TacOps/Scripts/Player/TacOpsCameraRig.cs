using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.Cinemachine;
using TacOps.Contracts;
using TacOps.Core;

namespace TacOps.Player
{
    /// <summary>
    /// 1-frame raw FPS camera rig supporting dynamic FOV, spring-damper camera recoil that yields
    /// cleanly to player mouse counter-pull, explosion trauma shake (Cinemachine + procedural fallback),
    /// landing/damage dips, lean/strafe/slide roll, and pause-safe unscaled micro-hitstop.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-120)]
    public sealed class TacOpsCameraRig : MonoBehaviour
    {
        [Header("Scene Wiring")]
        [SerializeField] private TacOpsPlayerInput playerInput;
        [SerializeField] private Transform playerYawRoot;
        [SerializeField] private Transform cameraPitchPivot;
        [SerializeField] private Transform cameraEffectsHolder;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Camera viewmodelCamera;
        [SerializeField] private CinemachineImpulseSource cinemachineImpulseSource;

        [Header("Look Tuning")]
        [SerializeField] private float mouseDegreesPerPixel = 0.12f;
        [SerializeField] private float gamepadDegreesPerSecond = 175f;
        [SerializeField] private float minPitchDegrees = -86f;
        [SerializeField] private float maxPitchDegrees = 86f;

        [Header("Dynamic FOV")]
        [SerializeField] private float sprintFovBonus = 2.0f;
        [SerializeField] private float tacSprintFovBonus = 4.0f;
        [SerializeField] private float slideFovBonus = 6.5f;
        [SerializeField] private float fovSmoothSpeed = 20f;
        [SerializeField] private float viewmodelHipFov = 68f;
        [SerializeField] private float viewmodelAdsFov = 63f;
        internal float ViewmodelLensScale { get; set; } = 1f;
        [SerializeField] private float fovPunchDecaySpeed = 22f;

        [Header("Camera Recoil")]
        [SerializeField] private float maxRecoilPitchDegrees = 24f;
        [SerializeField] private float maxRecoilYawDegrees = 16f;
        [SerializeField] private float recoilRecoveryDelay = 0.095f;
        [SerializeField, Min(1f)] private float maxRecoilReturnDegreesPerSecond = 62f;

        [Header("Trauma Shake & Impacts")]
        [SerializeField] private float traumaDecayPerSecond = 1.65f;
        [SerializeField] private float maxShakeAngleDegrees = 4.2f;
        [SerializeField] private float maxShakePositionMeters = 0.08f;
        [SerializeField] private float shakeNoiseFrequency = 22f;
        [SerializeField] private float impulseFalloffDistance = 26f;

        [Header("Micro-Hitstop")]
        [SerializeField] private float hitstopTimeScale = 0.08f;

        [Header("SR-7 PiP Scope Peripheral DOF")]
        [SerializeField] private VolumeProfile scopeDofProfileAsset;

        [Header("Tactical Stance Camera")]
        [SerializeField] private float tacStanceCameraRollDeg = -1.6f;
        [SerializeField] private float tacStanceRollSmoothSpeed = 12f;
        [SerializeField] private float tacStanceViewmodelFovTightenDeg = 4.0f;

        [Header("Phase 8A Firing & Kill-Confirm Punch")]
        [SerializeField] private float microFovPunchM4A1 = 0.85f;
        [SerializeField] private float microFovPunchMP7 = 0.55f;
        [SerializeField] private float microFovPunchM1911 = 1.25f;
        [SerializeField] private float microFovPunchSnapReturnSpeed = 28f;
        [SerializeField] private float fireShakeSpringStiffness = 620f;
        [SerializeField] private float fireShakeSpringDamping = 30f;

        private UserSettingsData _settings = UserSettingsData.Default;
        private GameState _currentGameState = GameState.Playing;

        private float _baseYaw;
        private float _basePitch;

        // Recoil state (pitch positive = upward kick; yaw positive = kick right)
        private Vector2 _recoilTarget;
        private Vector2 _recoilCurrent;
        private float _recoilSnappiness = 18f;
        private float _recoilRecoverySpeed = 9f;
        private float _recoilRecoveryHoldTimer;

        // Movement-driven pose targets
        private float _targetEyeHeight = 1.65f;
        private float _currentEyeHeight = 1.65f;
        private float _targetLeanOffsetX;
        private float _currentLeanOffsetX;
        private float _targetRollDegrees;
        private float _currentRollDegrees;
        private Vector3 _headbobLocalOffset;

        // ADS & mobility FOV state
        private float _adsBlend;
        private float _worldFovBlend;
        private float _adsTargetFov = 66f;
        private float _adsTargetVmFov = 63f;
        private float _tacStanceBlend;
        private float _tacStanceZoomFovDeg = 8f;
        private float _currentTacStanceRollDeg;
        private float _mobilityFovOffset;
        private float _fovPunchCurrent;
        private float _killFovPulse;
        private float _killFovPulseVel;
        private float _smoothedBaseMainFov = 78f;
        private float _smoothedBaseVmFov = 68f;
        private bool _baseFovInitialized;

        // Precision sniper scope breathing sway & Hold-Breath micro-focus (additive aim-true, never mutates _baseYaw/_basePitch)
        private float _scopeActiveBlend;
        private bool _scopeHoldingBreath;
        private bool _scopeBreathExhausted;
        private bool _scopeIsCrouching;
        private float _scopeSpeedNorm;
        private float _scopeBreathPhase;
        private float _scopeBreathAmpMult = 1f;
        private float _breathFocusFovOffset;
        private float _scopeSwayYaw;
        private float _scopeSwayPitch;

        // Dual-Render Picture-in-Picture (PiP) Optical Sniper Scope Camera + 1024x1024 RT + MainCamera-only peripheral DOF
#if !UNITY_WEBGL
        private const int PipScopeRenderTextureSize = 1024;
#endif
        private const float PipScopeDofMaxRadius = 1.25f;
        private const float PipScopeDofGaussianStart = 1.6f;
        private const float PipScopeDofGaussianEnd = 16.0f;

        private Camera _scopeRenderCamera;
        private RenderTexture _scopeRenderTexture;
        private bool _scopeRtIsHdr;
        private bool _pipScopeRequestedActive;
        private float _pipScopeTargetFov = 19.5f;
        private float _pipScopeSmoothedFov = 19.5f;
        private float _pipScopeActiveBlend;
        private float _pipScopeDofWeight;
        private bool _pipScopeFovInitialized;
        private Vector2 _pipLensViewportCenter = new Vector2(0.5f, 0.5f);
        private float _pipLensViewportRadiusY = 0.34f;

        // V13 Vault / Mantle additive camera head-heave (complements PlayerMotor eye dip & roll)
        private bool _isVaultingCam;
        private float _vaultCamNormTime;
        private float _vaultCamRollSign = 1f;
        private float _vaultCamPitchDeg;
        private float _vaultCamRollDeg;
        private float _vaultCamOffsetY;

        private GameObject _scopeDofVolumeGo;
        private Volume _scopeDofVolume;
        private VolumeProfile _scopeDofVolumeProfile;
        private DepthOfField _scopeDofOverride;
        private bool _mainCameraDofLayerWired;

        // Landing dip, damage punch & firing/kill micro-shake springs (additive on cameraEffectsHolder)
        private float _landingDipPos;
        private float _landingDipVel;
        private Vector3 _damagePunchRot;
        private Vector3 _damagePunchVel;
        private Vector3 _fireShakeEuler;
        private Vector3 _fireShakeVel;
        private float _fireShakePosZ;
        private float _fireShakePosZVel;
        private float _fireRollSign = 1f;

        // Trauma shake & sympathetic reload camera micro-motion (purely additive on cameraEffectsHolder)
        private const float MaxReloadCameraOffsetDegrees = 2.5f;
        private float _trauma;
        private float _shakeSeed;
        private Vector3 _reloadCameraOffsetEuler;
        private Vector3 _lastEffectsBaseEuler;
        private float _lastAppliedPitch;
        private float _lastAppliedRoll;

        // Unscaled micro-hitstop state (NEVER corrupts pause Time.timeScale)
        private bool _hitstopActive;
        private float _hitstopRemainingUnscaled;

        // Phase 11A Physical Floor-Collapse Death Camera + Micro-Slow-Mo + URP Death Post-Processing
        private const float DeathMinFloorClearance = 0.22f;
        private const float DeathCollapseDropDuration = 0.42f;
        private const float DeathCollapseRollDuration = 0.44f;
        private const float DeathBounceStart = 0.42f;
        private const float DeathBounceEnd = 0.58f;
        private const float DeathKillerPanStart = 0.50f;
        private const float DeathSlowMoScale = 0.42f;
        private const float DeathSlowMoHoldDuration = 0.24f;
        private const float DeathSlowMoRecoverDuration = 0.20f;
        private const float DeathPostRecoverDuration = 0.30f;
        private const float DeathTargetSaturation = -76f;
        private const float DeathTargetExposureDelta = -0.16f;
        private const float DeathTargetVignetteIntensity = 0.40f;
        private static readonly Color DeathTargetVignetteColor = new Color(0.2902f, 0.0235f, 0.0392f, 1f); // #4A060A

        private bool _isDeathCamActive;
        private float _deathElapsed;
        private float _deathStartEyeLocalY = 1.65f;
        private float _deathFloorLocalY = DeathMinFloorClearance;
        private float _deathStartLeanX;
        private float _deathTargetSlumpX;
        private float _deathStartRollDeg;
        private float _deathTargetRollDeg = 66f;
        private float _deathRollSign = 1f;
        private float _deathStartPitch;
        private float _currentDeathRollDeg;
        private bool _deathFloorImpactTriggered;
        private Vector3 _deathKillerWorldPos;
        private bool _deathHasKillerPos;
        private Transform _deathKillerTransform;
        private bool _deathSlowMoActive;

        // Dedicated runtime global URP Volume override (NEVER dirties scene VolumeProfile .asset on disk)
        private GameObject _deathVolumeGo;
        private Volume _deathVolume;
        private VolumeProfile _deathVolumeProfile;
        private ColorAdjustments _deathColorAdj;
        private Vignette _deathVignette;
        private ChromaticAberration _deathChromatic;
        private bool _deathPostBaselineCached;
        private float _baseSaturation;
        private float _basePostExposure;
        private float _baseVignetteIntensity = 0.16f;
        private Color _baseVignetteColor = new Color(0.0706f, 0.0941f, 0.1333f, 1f);
        private float _baseVignetteSmoothness = 0.45f;
        private float _baseChromaticIntensity;

        private bool _deathPostVolumeActive;
        private bool _deathPostRecovering;
        private float _deathPostRecoverElapsed;
        private float _currentDeathSaturation;
        private float _currentDeathExposure;
        private float _currentDeathVigIntensity;
        private Color _currentDeathVigColor;
        private float _currentDeathVigSmoothness;
        private float _currentDeathChromatic;
        private float _recoverStartSaturation;
        private float _recoverStartExposure;
        private float _recoverStartVigIntensity;
        private Color _recoverStartVigColor;
        private float _recoverStartVigSmoothness;
        private float _recoverStartChromatic;

        public static TacOpsCameraRig Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            Instance = null;
        }

        public Camera MainCamera => mainCamera;
        public Camera ViewmodelCamera => viewmodelCamera;
        public Camera ScopeRenderCamera => _scopeRenderCamera;
        public Camera ScopeCamera => _scopeRenderCamera;
        public RenderTexture ScopeRenderTexture => _scopeRenderTexture;
        public bool IsPipScopeCameraActive => _scopeRenderCamera != null && _scopeRenderCamera.enabled && _scopeRenderTexture != null;
        public bool IsPipScopeActive => IsPipScopeCameraActive && _pipScopeActiveBlend > 0.12f;
        public Vector2 PipLensViewportCenter => _pipLensViewportCenter;
        public float PipLensViewportRadiusY => _pipLensViewportRadiusY;
        public float CurrentPipScopeFov => _scopeRenderCamera != null ? _scopeRenderCamera.fieldOfView : _pipScopeSmoothedFov;
        public float CurrentPipScopeBlend => _pipScopeActiveBlend;
        public VolumeProfile ScopeDofProfileAsset => scopeDofProfileAsset;

        public void SetScopeDofProfileAsset(VolumeProfile profile)
        {
            scopeDofProfileAsset = profile;
        }

        public void SetPipLensViewportBounds(Vector2 viewportCenter, float viewportRadiusY)
        {
            _pipLensViewportCenter = new Vector2(
                Mathf.Clamp(viewportCenter.x, 0.05f, 0.95f),
                Mathf.Clamp(viewportCenter.y, 0.05f, 0.95f));
            _pipLensViewportRadiusY = Mathf.Clamp(viewportRadiusY, 0.06f, 0.65f);
        }

        /// <summary>
        /// Drives subtle tactile head-heave dip/crest pitch &amp; micro side cant during waist-high vaults.
        /// </summary>
        public void SetVaultState(bool isVaulting, float normalizedTime, float rollSign = 1f)
        {
            _isVaultingCam = isVaulting && !_isDeathCamActive;
            _vaultCamNormTime = Mathf.Clamp01(normalizedTime);
            _vaultCamRollSign = rollSign >= 0f ? 1f : -1f;
        }
        public Transform CameraPitchPivot => cameraPitchPivot;
        public float YawDegrees => _baseYaw;
        public float PitchDegrees => _basePitch;
        public float CurrentAdsBlend => _adsBlend;
        public float CurrentTacStanceBlend => _tacStanceBlend;
        public float BaseHipFov => Mathf.Clamp(_settings.FieldOfView, 70f, 100f);
        public Vector2 CurrentRecoilDegrees => _recoilCurrent;
        public Vector2 CurrentScopeSwayDegrees => new Vector2(_scopeSwayYaw, _scopeSwayPitch);
        internal Vector3 EquipmentShake;
        private float ShakeGain => _settings.ShakeReduction >= 2 ? 0f : _settings.ShakeReduction == 1 ? .38f : 1f;

        // The eye follows movement, lean, landing, breath and aim recoil. The holder below
        // the pitch pivot can animate independently without steering a shot or a LAN request.
        public Ray ShotRay(Transform eye)
        {
            if (!cameraPitchPivot || !playerYawRoot) return new Ray(eye.position, eye.forward);
            Vector3 origin = playerYawRoot.TransformPoint(_currentLeanOffsetX, _currentEyeHeight + _landingDipPos, 0f);
            return new Ray(origin, playerYawRoot.rotation * Quaternion.Euler(_lastAppliedPitch, 0f, 0f) * Vector3.forward);
        }
        public Vector3 CurrentReloadCameraOffsetEuler => _reloadCameraOffsetEuler;

        // Read-only QA telemetry properties (Phase 11A)
        public bool IsDeathCamActive => _isDeathCamActive;
        public float CurrentDeathRollDeg => _isDeathCamActive ? _currentDeathRollDeg : _currentRollDegrees;
        public float CurrentEyeLocalY => cameraPitchPivot != null ? cameraPitchPivot.localPosition.y : _currentEyeHeight;
        public float DeathSaturation => (_deathPostVolumeActive || _deathPostRecovering)
            ? (_currentDeathSaturation - _baseSaturation)
            : 0f;

        public void ConfigureReferences(
            TacOpsPlayerInput input,
            Transform yawRoot,
            Transform pitchPivot,
            Transform effectsHolder,
            Camera worldCam,
            Camera vmCam,
            CinemachineImpulseSource impulseSource = null)
        {
            playerInput = input;
            playerYawRoot = yawRoot;
            cameraPitchPivot = pitchPivot;
            cameraEffectsHolder = effectsHolder;
            mainCamera = worldCam;
            viewmodelCamera = vmCam;
            cinemachineImpulseSource = impulseSource;
            EnsureRigDefaults();
        }

        private void Awake()
        {
            Instance = this;
            _shakeSeed = Random.Range(10f, 999f);
            // Upgrade legacy close-in viewmodel FOV & slide FOV defaults serialized in older scenes/prefabs
            if (viewmodelHipFov <= 61f) viewmodelHipFov = 68f;
            if (viewmodelAdsFov <= 55f) viewmodelAdsFov = 63f;
            if (fovSmoothSpeed < 18f) fovSmoothSpeed = 20f;
            if (slideFovBonus < 6.0f) slideFovBonus = 6.5f;
            if (tacStanceViewmodelFovTightenDeg < 3.5f) tacStanceViewmodelFovTightenDeg = 4.0f;
            if (maxRecoilYawDegrees < 15.5f) maxRecoilYawDegrees = 16f;
            _adsTargetVmFov = viewmodelAdsFov;
            EnsureRigDefaults();
            SyncAnglesFromTransforms();
        }

        private void OnEnable()
        {
            Instance = this;
            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnCameraImpulseRequested += HandleCameraImpulseRequested;
            TacOpsEvents.OnHitstopRequested += HandleHitstopRequested;
            TacOpsGraphicsSettings.OnQualityPresetChanged += HandleGraphicsQualityPresetChanged;

            if (TacOpsServices.GameLoop != null)
            {
                _settings = TacOpsServices.GameLoop.CurrentSettings;
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
            }
            else
            {
                _settings = UserSettingsData.Default;
                _currentGameState = GameState.Playing;
            }

            if (mainCamera != null)
            {
                mainCamera.fieldOfView = Mathf.Clamp(_settings.FieldOfView, 70f, 100f);
            }
        }

        private void OnDisable()
        {
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnCameraImpulseRequested -= HandleCameraImpulseRequested;
            TacOpsEvents.OnHitstopRequested -= HandleHitstopRequested;
            TacOpsGraphicsSettings.OnQualityPresetChanged -= HandleGraphicsQualityPresetChanged;

            CancelHitstopSafely();
            CancelDeathSlowMoSafely();
            ClearDeathPostProcessingImmediate();
            DisablePipScopeImmediate();
            _tacStanceBlend = 0f;
            _currentTacStanceRollDeg = 0f;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(Instance, this))
            {
                Instance = null;
            }
            CancelHitstopSafely();
            CancelDeathSlowMoSafely();
            ClearDeathPostProcessingImmediate();
            DestroyDeathPostProcessVolume();
            DestroyPipScopeResources();
        }

        private void Update()
        {
            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
            }

            TickHitstopUnscaled();

            if (_currentGameState != GameState.Playing)
            {
                return;
            }

            float udt = Time.unscaledDeltaTime;
            if (_isDeathCamActive)
            {
                if (udt > 0f)
                {
                    UpdateDeathFall(udt);
                }
                return;
            }

            if (_deathPostRecovering && udt > 0f)
            {
                UpdateDeathPostProcessingRecovery(udt);
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            UpdateLookAndRecoil(dt);
            UpdatePoseSprings(dt);
            UpdateVaultCameraHeave(dt);
            UpdateDynamicFov(dt);
            ApplyCameraTransforms();
        }

        private void UpdateVaultCameraHeave(float dt)
        {
            float targetPitch = 0f;
            float targetRoll = 0f;
            float targetY = 0f;

            if (_isVaultingCam)
            {
                float t = _vaultCamNormTime;
                // Hoist dip (0..0.40) -> athletic crest lift (0.40..0.78) -> crisp settle (0.78..1.0)
                float hoistDip = Mathf.Sin(Mathf.Clamp01(t / 0.42f) * Mathf.PI);
                float crestLift = t > 0.34f ? Mathf.Sin(Mathf.Clamp01((t - 0.34f) / 0.56f) * Mathf.PI) : 0f;
                float env = Mathf.Sin(t * Mathf.PI);
                targetPitch = hoistDip * 2.9f - crestLift * 2.1f;
                targetRoll = _vaultCamRollSign * 1.65f * env;
                targetY = -0.028f * hoistDip + 0.036f * crestLift;
            }

            float speed = _isVaultingCam ? 22f : 14f;
            float k = 1f - Mathf.Exp(-speed * dt);
            _vaultCamPitchDeg = Mathf.Lerp(_vaultCamPitchDeg, targetPitch, k);
            _vaultCamRollDeg = Mathf.Lerp(_vaultCamRollDeg, targetRoll, k);
            _vaultCamOffsetY = Mathf.Lerp(_vaultCamOffsetY, targetY, k);
        }

        /// <summary>
        /// Sets movement-driven eye height, horizontal lean offset, camera roll, and stride headbob.
        /// Called every frame by TacOpsPlayerMotor.
        /// </summary>
        public void SetMotorCameraState(
            float targetEyeHeight,
            float targetLeanOffsetX,
            float targetRollDegrees,
            Vector3 headbobLocalOffset,
            bool isSprinting,
            bool isTacSprinting,
            bool isSliding,
            float slideFovWeight = 1f)
        {
            if (_isDeathCamActive)
            {
                return;
            }
            _targetEyeHeight = targetEyeHeight;
            _targetLeanOffsetX = targetLeanOffsetX;
            _targetRollDegrees = targetRollDegrees;
            _headbobLocalOffset = headbobLocalOffset;

            if (isSliding)
            {
                _mobilityFovOffset = slideFovBonus * Mathf.Clamp01(slideFovWeight);
            }
            else if (isTacSprinting)
            {
                _mobilityFovOffset = tacSprintFovBonus;
            }
            else if (isSprinting)
            {
                _mobilityFovOffset = sprintFovBonus;
            }
            else
            {
                _mobilityFovOffset = 0f;
            }
        }

        /// <summary>
        /// Updates ADS blend and target weapon ADS FOV. Called every frame by TacOpsWeaponController.
        /// </summary>
        public void SetAdsState(float adsBlend, float weaponAdsFov)
        {
            SetAdsState(adsBlend, weaponAdsFov, viewmodelAdsFov);
        }

        /// <summary>
        /// Updates ADS blend, main world camera zoom FOV, per-weapon viewmodel camera ADS FOV,
        /// and optional staged world FOV zoom blend (used by magnified sniper optics during 3D-to-optical seal).
        /// </summary>
        public void SetAdsState(float adsBlend, float weaponAdsFov, float weaponVmAdsFov, float worldFovBlend = -1f)
        {
            _adsBlend = Mathf.Clamp01(adsBlend);
            _worldFovBlend = worldFovBlend >= 0f ? Mathf.Clamp01(worldFovBlend) : _adsBlend;
            _adsTargetFov = Mathf.Clamp(weaponAdsFov, 10.0f, 85f);
            _adsTargetVmFov = Mathf.Clamp(weaponVmAdsFov > 10f ? weaponVmAdsFov : viewmodelAdsFov, 42f, 78f);
        }

        /// <summary>
        /// Smoothly tightens MainCamera FOV (~7-9 deg, wider than full ADS) and applies a gentle,
        /// eye-comfortable micro-roll (~ -1.6 deg) during canted Tactical Stance. Guarantees SR-7 PiP
        /// ScopeRenderCamera and peripheral DOF stay strictly OFF while in Tac-Stance.
        /// </summary>
        public void SetTacStanceBlend(float blend, float zoomFovDeg = 8f)
        {
            _tacStanceBlend = Mathf.Clamp01(blend);
            _tacStanceZoomFovDeg = Mathf.Clamp(zoomFovDeg, 0f, 18f);

            if (_tacStanceBlend > 0.05f && (_pipScopeRequestedActive || (_scopeRenderCamera != null && _scopeRenderCamera.enabled)))
            {
                DisablePipScopeImmediate();
            }
        }

        /// <summary>
        /// Drives additive aim-true Lissajous Figure-8 sniper breathing sway and [Shift] Hold-Breath micro-focus.
        /// </summary>
        public void SetScopeSwayState(
            float scopeActiveBlend,
            bool isHoldingBreath,
            bool isBreathExhausted,
            bool isCrouching,
            float speedNormalized)
        {
            _scopeActiveBlend = Mathf.Clamp01(scopeActiveBlend);
            _scopeHoldingBreath = isHoldingBreath && _scopeActiveBlend > 0.05f;
            _scopeBreathExhausted = isBreathExhausted;
            _scopeIsCrouching = isCrouching;
            _scopeSpeedNorm = Mathf.Clamp01(speedNormalized);
        }

        /// <summary>
        /// Controls the dedicated Dual-Render Picture-in-Picture (PiP) ScopeRenderCamera (1024x1024 RT)
        /// and MainCamera-only subtle peripheral Gaussian Depth-of-Field blur when aiming SR-7.
        /// ScopeRenderCamera is strictly disabled (0 extra draw calls) whenever active is false.
        /// </summary>
        public void SetPipScopeState(
            bool active,
            float targetScopeFov,
            float activeBlend,
            float peripheralDofWeight)
        {
            bool allowActive = active
                && _tacStanceBlend <= 0.05f
                && !_isDeathCamActive
                && _currentGameState == GameState.Playing
                && mainCamera != null;

            if (!allowActive)
            {
                DisablePipScopeImmediate();
                return;
            }

            bool wasActive = _pipScopeRequestedActive;
            _pipScopeRequestedActive = true;
            _pipScopeTargetFov = Mathf.Clamp(targetScopeFov, 7.5f, 34f);
            _pipScopeActiveBlend = Mathf.Clamp01(activeBlend);
            _pipScopeDofWeight = Mathf.Clamp01(peripheralDofWeight);

            EnsurePipScopeCameraAndRenderTexture();

            if (!wasActive || !_pipScopeFovInitialized)
            {
                _pipScopeSmoothedFov = _pipScopeTargetFov;
                _pipScopeFovInitialized = true;
            }

            if (_scopeRenderCamera != null)
            {
                _scopeRenderCamera.fieldOfView = Mathf.Clamp(_pipScopeSmoothedFov + _breathFocusFovOffset, 7.0f, 36f);
                if (!_scopeRenderCamera.enabled)
                {
                    _scopeRenderCamera.enabled = true;
                }
            }

            UpdateScopePeripheralDof(_pipScopeDofWeight);
        }

        /// <summary>
        /// Adds spring-damper camera recoil kick plus optional permanent climb fraction (positive pitch kicks upward;
        /// yaw kicks right/left). Scaling recovery hold by fireIntervalSeconds ensures sustained auto fire genuinely
        /// climbs and rewards manual mouse pull-down instead of resetting to zero between every round.
        /// </summary>
        public void AddRecoil(
            float pitchKickDeg,
            float yawKickDeg,
            float snappiness,
            float recoverySpeed,
            float fireIntervalSeconds = 0f,
            float permanentClimbFraction = 0.34f)
        {
            _recoilSnappiness = Mathf.Max(2f, snappiness);
            _recoilRecoverySpeed = Mathf.Max(1f, recoverySpeed);
            float scaledHold = fireIntervalSeconds > 0.001f
                ? Mathf.Max(recoilRecoveryDelay, fireIntervalSeconds * 1.08f)
                : recoilRecoveryDelay;
            _recoilRecoveryHoldTimer = Mathf.Clamp(scaledHold, .07f, .146f);

            float permFrac = Mathf.Clamp(permanentClimbFraction, 0f, 0.65f);
            float springFrac = 1f - permFrac;

            // Commit part of vertical & horizontal kick into base aim orientation so full-auto sprays climb
            // along authentic organic weapon curves and reward real horizontal + vertical mouse tracking.
            if (permFrac > 0.001f)
            {
                _basePitch = Mathf.Clamp(_basePitch - pitchKickDeg * permFrac, minPitchDegrees, maxPitchDegrees);
                _baseYaw += yawKickDeg * permFrac * 0.95f;
                if (_baseYaw >= 360f || _baseYaw <= -360f)
                {
                    _baseYaw = Mathf.Repeat(_baseYaw, 360f);
                }
            }

            Vector2 previous = _recoilTarget;
            _recoilTarget.x = Mathf.Clamp(_recoilTarget.x + pitchKickDeg * springFrac, -4f, Mathf.Min(maxRecoilPitchDegrees, _basePitch - minPitchDegrees));
            _recoilTarget.y = Mathf.Clamp(_recoilTarget.y + yawKickDeg * springFrac, -maxRecoilYawDegrees, maxRecoilYawDegrees);
            // Start fast without sacrificing the remaining motion from the last round.
            _recoilCurrent += (_recoilTarget - previous) * .24f;
        }

        /// <summary>
        /// Adds a crisp forward-dip and shoulder-roll camera punch when releasing a frag grenade.
        /// </summary>
        public void AddGrenadeThrowPunch()
        {
            if (_currentGameState != GameState.Playing)
            {
                return;
            }

            _fireShakeVel.x = Mathf.Clamp(_fireShakeVel.x + 18f, -55f, 55f);
            _fireShakeVel.z = Mathf.Clamp(_fireShakeVel.z - 16f, -55f, 55f);
            _fireShakePosZVel = Mathf.Clamp(_fireShakePosZVel + 0.14f, -0.65f, 0.40f);
            AddTrauma(0.085f);
        }

        /// <summary>
        /// Adds a weighty tactical shoulder-lunge camera roll/pitch impulse on melee swing and impact.
        /// </summary>
        public void AddMeleeSwingPunch(bool isImpact)
        {
            if (_currentGameState != GameState.Playing)
            {
                return;
            }

            if (isImpact)
            {
                _fireShakeVel.x = Mathf.Clamp(_fireShakeVel.x + 28f, -65f, 65f);
                _fireShakeVel.y = Mathf.Clamp(_fireShakeVel.y - 16f, -45f, 45f);
                _fireShakeVel.z = Mathf.Clamp(_fireShakeVel.z + 24f, -65f, 65f);
                _fireShakePosZVel = Mathf.Clamp(_fireShakePosZVel - 0.24f, -0.65f, 0.40f);
                AddTrauma(0.24f);
            }
            else
            {
                _fireShakeVel.x = Mathf.Clamp(_fireShakeVel.x + 12f, -55f, 55f);
                _fireShakeVel.y = Mathf.Clamp(_fireShakeVel.y - 10f, -35f, 35f);
                _fireShakeVel.z = Mathf.Clamp(_fireShakeVel.z + 14f, -55f, 55f);
                _fireShakePosZVel = Mathf.Clamp(_fireShakePosZVel + 0.12f, -0.65f, 0.40f);
            }
        }

        /// <summary>
        /// Applies per-shot instantaneous Micro-FOV Punch (+0.85 deg M4A1, +0.55 deg MP7, +1.25 deg M1911;
        /// cleanly halved during ADS) plus crisp high-stiffness camera pitch/roll/Z micro-shake on cameraEffectsHolder.
        /// Never mutates _baseYaw or _basePitch aim orientation.
        /// </summary>
        public void AddFiringPunch(WeaponId weaponId, float adsBlend)
        {
            float clampedAds = Mathf.Clamp01(adsBlend);
            float pipDamp = Mathf.Lerp(1f, 0.48f, _pipScopeActiveBlend);
            float adsScale = Mathf.Lerp(.78f, .18f, clampedAds) * pipDamp;

            float baseFovKick;
            float pitchKick;
            float rollKick;
            float yawKick;
            float zJolt;
            float microTrauma;

            switch (weaponId)
            {
                case WeaponId.MP7: // PDW-7: tight rapid buzz
                    baseFovKick = microFovPunchMP7 * 1.12f;
                    pitchKick = 0.34f;
                    rollKick = 0.56f;
                    yawKick = 0.20f;
                    zJolt = 0.0068f;
                    microTrauma = 0.042f;
                    break;
                case WeaponId.M1911: // P45: crisp snapping flip
                    baseFovKick = microFovPunchM1911 * 1.10f;
                    pitchKick = 0.72f;
                    rollKick = 0.84f;
                    yawKick = 0.25f;
                    zJolt = 0.0118f;
                    microTrauma = 0.068f;
                    break;
                case WeaponId.HC50: // HC-50: hand-cannon buck
                    baseFovKick = 2.30f;
                    pitchKick = 1.38f;
                    rollKick = 1.42f;
                    yawKick = 0.42f;
                    zJolt = 0.0195f;
                    microTrauma = 0.145f;
                    break;
                case WeaponId.Chigurh:
                case WeaponId.M870: // B12: heavy 12ga shoulder slam
                    baseFovKick = 2.25f;
                    pitchKick = 1.32f;
                    rollKick = 1.48f;
                    yawKick = 0.44f;
                    zJolt = 0.0205f;
                    microTrauma = 0.165f;
                    break;
                case WeaponId.KR76: // KR-76: chunky 7.62 diagonal torque
                    baseFovKick = 1.34f;
                    pitchKick = 0.76f;
                    rollKick = 0.98f;
                    yawKick = 0.36f;
                    zJolt = 0.0132f;
                    microTrauma = 0.088f;
                    break;
                case WeaponId.MG55: // MG-55: rattling rhythmic squad-LMG punch
                    baseFovKick = 1.18f;
                    pitchKick = 0.66f;
                    rollKick = 1.14f;
                    yawKick = 0.38f;
                    zJolt = 0.0118f;
                    microTrauma = 0.082f;
                    break;
                case WeaponId.Oryx:
                case WeaponId.SR7: // SR-7: titanic bolt-gun blast (gently damped in PiP ADS!)
                    baseFovKick = 2.45f;
                    pitchKick = 1.30f;
                    rollKick = 1.18f;
                    yawKick = 0.34f;
                    zJolt = 0.0215f;
                    microTrauma = 0.155f;
                    break;
                case WeaponId.M4A1: // VX-4: balanced laser-crisp climb
                default:
                    baseFovKick = microFovPunchM4A1 * 1.10f;
                    pitchKick = 0.50f;
                    rollKick = 0.66f;
                    yawKick = 0.21f;
                    zJolt = 0.0092f;
                    microTrauma = 0.056f;
                    break;
            }

            // Preserve crisp fresh transient on every shot in full-auto without saturating flat;
            // cap high-magnification scoped FOV kick proportionally so 4x/8x shots feel weighty without exploding FOV.
            float currentMainFov = mainCamera != null ? mainCamera.fieldOfView : _smoothedBaseMainFov;
            // The camera already follows the aim recoil. Keep separate lens motion subtle.
            float shotFov = baseFovKick * adsScale * Mathf.Lerp(.30f, .10f, clampedAds);
            if (currentMainFov < 45f)
            {
                shotFov = Mathf.Min(shotFov, Mathf.Max(0.45f, currentMainFov * 0.08f));
            }
            float maxPunch = currentMainFov < 45f ? Mathf.Max(0.75f, currentMainFov * 0.11f) : 4.8f;
            _fovPunchCurrent = Mathf.Clamp(_fovPunchCurrent * 0.42f + shotFov, -maxPunch, maxPunch);

            // Subtle rotational micro-trauma proportional to caliber (clamped so sustained sprays never obscure sight picture)
            float traumaCap = Mathf.Lerp(.17f, .075f, clampedAds) * pipDamp;
            if (_trauma < traumaCap)
            {
                _trauma = Mathf.Min(traumaCap, _trauma + microTrauma * Mathf.Lerp(.55f, .24f, clampedAds) * pipDamp);
            }

            // Alternating-biased random micro roll creates authentic chamber combustion vibration
            _fireRollSign = -_fireRollSign;
            float rollBias = weaponId == WeaponId.KR76 ? 0.26f : 0f; // Subtle right-up diagonal torque on 7.62
            float rollJitter = (_fireRollSign * Random.Range(0.78f, 1.25f) + rollBias) * rollKick * adsScale * .34f;
            float pitchSnap = -pitchKick * adsScale * .66f;
            float yawJitter = (Random.Range(-yawKick, yawKick) + rollBias * yawKick * 0.65f) * adsScale * .49f;

            _fireShakeEuler.x = Mathf.Clamp(_fireShakeEuler.x + pitchSnap * 0.38f, -3.1f, 2.4f);
            _fireShakeEuler.z = Mathf.Clamp(_fireShakeEuler.z + rollJitter * 0.38f, -2.8f, 2.8f);

            _fireShakeVel.x = Mathf.Clamp(_fireShakeVel.x + pitchSnap * 26f, -54f, 46f);
            _fireShakeVel.y = Mathf.Clamp(_fireShakeVel.y + yawJitter * 24f, -28f, 28f);
            _fireShakeVel.z = Mathf.Clamp(_fireShakeVel.z + rollJitter * 28f, -58f, 58f);

            _fireShakePosZ = Mathf.Clamp(_fireShakePosZ - zJolt * .21f * adsScale, -0.026f, 0.010f);
            _fireShakePosZVel = Mathf.Clamp(_fireShakePosZVel - zJolt * 16f * adsScale, -0.60f, 0.35f);
        }

        /// <summary>
        /// A short axial impulse only. No second rotation on top of the actual shot recoil.
        /// </summary>
        public void AddKillConfirmPunch(bool isHeadshot)
        {
            if (_currentGameState != GameState.Playing) return;
            float weight = Mathf.Lerp(1f, .48f, _adsBlend) * Mathf.Lerp(1f, .15f, _pipScopeActiveBlend);
            float dip = (isHeadshot ? -1.08f : -.74f) * weight;
            _killFovPulse = Mathf.Min(_killFovPulse, dip);
            _killFovPulseVel = dip * 8f;
            _fireShakePosZVel = Mathf.Clamp(_fireShakePosZVel - (isHeadshot ? .14f : .09f)*weight, -.65f, .35f);
        }

        /// <summary>
        /// Triggers a damped downward camera dip proportional to fall impact speed.
        /// </summary>
        public void TriggerLandingDip(float fallSpeedMetersPerSec, float weight = 1f)
        {
            float normalized = Mathf.Clamp01((fallSpeedMetersPerSec - 1.9f) / 9.2f);
            if (normalized <= 0.01f)
            {
                return;
            }

            _landingDipVel -= Mathf.Lerp(1.05f, 3.65f, normalized) * weight;
            AddTrauma(normalized * 0.22f * weight);
        }

        /// <summary>
        /// Triggers directional hit flinch rotation when player takes damage.
        /// </summary>
        public void TriggerDamagePunch(Vector3 attackerWorldPos, float damageAmount)
        {
            float strength = Mathf.Clamp01(damageAmount / 35f);
            Vector3 toSource = attackerWorldPos - (playerYawRoot != null ? playerYawRoot.position : transform.position);
            toSource.y = 0f;

            float sideSign = 1f;
            if (toSource.sqrMagnitude > 0.01f && playerYawRoot != null)
            {
                float rightDot = Vector3.Dot(playerYawRoot.right, toSource.normalized);
                sideSign = rightDot >= 0f ? 1f : -1f;
            }

            _damagePunchVel.x += Mathf.Lerp(14f, 34f, strength);
            _damagePunchVel.z += -sideSign * Mathf.Lerp(16f, 40f, strength);
            AddTrauma(Mathf.Lerp(0.18f, 0.42f, strength));
        }

        /// <summary>
        /// Adds trauma directly (0..1) for explosions, melee impacts, or heavy blasts.
        /// </summary>
        public void AddTrauma(float amount)
        {
            _trauma = Mathf.Clamp01(_trauma + Mathf.Max(0f, amount));
        }

        /// <summary>
        /// Sets subtle sympathetic reload/equip camera micro-motion in degrees (driven by Camera_Anim bone).
        /// Applied purely as an additive rotation on cameraEffectsHolder, strictly clamped to +/-2.5 deg per axis,
        /// and NEVER mutating _baseYaw or _basePitch aim orientation.
        /// </summary>
        public void SetReloadCameraOffset(Vector3 eulerDeg)
        {
            float rx = (float.IsNaN(eulerDeg.x) || float.IsInfinity(eulerDeg.x))
                ? 0f
                : Mathf.Clamp(eulerDeg.x, -MaxReloadCameraOffsetDegrees, MaxReloadCameraOffsetDegrees);
            float ry = (float.IsNaN(eulerDeg.y) || float.IsInfinity(eulerDeg.y))
                ? 0f
                : Mathf.Clamp(eulerDeg.y, -MaxReloadCameraOffsetDegrees, MaxReloadCameraOffsetDegrees);
            float rz = (float.IsNaN(eulerDeg.z) || float.IsInfinity(eulerDeg.z))
                ? 0f
                : Mathf.Clamp(eulerDeg.z, -MaxReloadCameraOffsetDegrees, MaxReloadCameraOffsetDegrees);

            _reloadCameraOffsetEuler = new Vector3(rx, ry, rz);
            ApplyEffectsHolderReloadOffset();
        }

        /// <summary>
        /// Triggers the 3-phase physical floor-collapse death camera (heavy gravity drop to floor +0.22m,
        /// directional +/-62..74 deg Dutch roll, 0.42s concrete head-bounce thud, fallen killer pan),
        /// brief 0.42x micro-slow-mo accent, and URP desaturated crimson post-processing mood.
        /// </summary>
        public void TriggerDeathFall(Vector3 hitDirection, Vector3 killerPos, bool hasKillerPos)
        {
            TriggerDeathFall(hitDirection, killerPos, hasKillerPos, null);
        }

        /// <summary>
        /// Overload supporting live killer Transform tracking during Phase 3 fallen killer pan.
        /// </summary>
        public void TriggerDeathFall(Vector3 hitDirection, Vector3 killerPos, bool hasKillerPos, Transform killerTransform)
        {
            EnsureRigDefaults();
            CancelHitstopSafely();

            _isDeathCamActive = true;
            _deathElapsed = 0f;
            _deathFloorImpactTriggered = false;
            _deathPostRecovering = false;

            _deathKillerWorldPos = killerPos;
            _deathHasKillerPos = hasKillerPos;
            _deathKillerTransform = killerTransform;

            // Clear combat recoil/ads/bob overlays so the physical body collapse reads crisply
            _recoilTarget = Vector2.zero;
            _recoilCurrent = Vector2.zero;
            _recoilRecoveryHoldTimer = 0f;
            _reloadCameraOffsetEuler = Vector3.zero;
            _adsBlend = 0f;
            _worldFovBlend = 0f;
            _tacStanceBlend = 0f;
            _currentTacStanceRollDeg = 0f;
            _scopeActiveBlend = 0f;
            _scopeHoldingBreath = false;
            _scopeBreathExhausted = false;
            _scopeBreathAmpMult = 1f;
            _breathFocusFovOffset = 0f;
            _scopeSwayYaw = 0f;
            _scopeSwayPitch = 0f;
            DisablePipScopeImmediate();
            _mobilityFovOffset = 0f;
            _headbobLocalOffset = Vector3.zero;
            _landingDipPos = 0f;
            _landingDipVel = 0f;
            _fireShakeEuler = Vector3.zero;
            _fireShakeVel = Vector3.zero;
            _fireShakePosZ = 0f;
            _fireShakePosZVel = 0f;
            _killFovPulse = 0f;
            _killFovPulseVel = 0f;
            _damagePunchRot = Vector3.zero;
            _damagePunchVel = Vector3.zero;
            _isVaultingCam = false;
            _vaultCamPitchDeg = 0f;
            _vaultCamRollDeg = 0f;
            _vaultCamOffsetY = 0f;

            _deathStartEyeLocalY = Mathf.Max(0.45f, _currentEyeHeight);
            _deathStartLeanX = _currentLeanOffsetX;
            _deathStartRollDeg = _currentRollDegrees;
            _deathStartPitch = _basePitch;
            _currentDeathRollDeg = _deathStartRollDeg;

            // Raycast downward onto EnvironmentMask (Layer 10) for exact floor height (default playerRoot.y + 0.22m)
            Vector3 rootPos = playerYawRoot != null ? playerYawRoot.position : transform.position;
            float floorWorldY = rootPos.y;
            Vector3 rayOrigin = rootPos + Vector3.up * Mathf.Max(0.85f, _deathStartEyeLocalY);
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit envHit, 6.0f, TacOpsLayers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                floorWorldY = envHit.point.y;
            }
            else if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit worldHit, 6.0f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                floorWorldY = worldHit.point.y;
            }

            float targetEyeWorldY = floorWorldY + DeathMinFloorClearance;
            _deathFloorLocalY = targetEyeWorldY - rootPos.y;
            if (_deathFloorLocalY > _deathStartEyeLocalY - 0.15f)
            {
                _deathFloorLocalY = Mathf.Max(DeathMinFloorClearance, _deathStartEyeLocalY - 0.15f);
            }
            if (rootPos.y + _deathFloorLocalY < targetEyeWorldY)
            {
                _deathFloorLocalY = targetEyeWorldY - rootPos.y;
            }

            // Determine fall roll side (+/-62..74 deg Dutch roll) from hitDirection relative to player's right vector
            Vector3 flatHit = new Vector3(hitDirection.x, 0f, hitDirection.z);
            float rightDot = 0f;
            if (flatHit.sqrMagnitude > 0.0001f && playerYawRoot != null)
            {
                rightDot = Vector3.Dot(flatHit.normalized, playerYawRoot.right);
            }

            if (Mathf.Abs(rightDot) >= 0.08f)
            {
                // Hit pushing rightward drops head to right (negative Z roll in Unity); hit pushing leftward rolls left (+Z)
                _deathRollSign = rightDot > 0f ? -1f : 1f;
            }
            else
            {
                _deathRollSign = Random.value >= 0.5f ? 1f : -1f;
            }

            _deathTargetRollDeg = _deathRollSign * Random.Range(64f, 72f);

            // Wall-safe slight lateral head slump along collapse side (zero wall clipping)
            float desiredSlumpX = -_deathRollSign * 0.12f;
            _deathTargetSlumpX = desiredSlumpX;
            if (playerYawRoot != null && Mathf.Abs(desiredSlumpX) > 0.01f)
            {
                Vector3 slumpOrigin = rootPos + Vector3.up * Mathf.Max(0.28f, _deathFloorLocalY + 0.06f);
                Vector3 slumpDir = playerYawRoot.right * Mathf.Sign(desiredSlumpX);
                if (Physics.SphereCast(slumpOrigin, 0.20f, slumpDir, out RaycastHit wallHit, Mathf.Abs(desiredSlumpX) + 0.12f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    float safeDist = Mathf.Max(0f, wallHit.distance - 0.12f);
                    _deathTargetSlumpX = Mathf.Sign(desiredSlumpX) * Mathf.Min(Mathf.Abs(desiredSlumpX), safeDist);
                }
            }

            // Dramatic micro-slow-mo accent (0.42x for 0.24s unscaled -> smooth lerp back to 1.0 over 0.20s)
            if (!LanRoom.Playing && _currentGameState == GameState.Playing)
            {
                _deathSlowMoActive = true;
                Time.timeScale = DeathSlowMoScale;
            }

            EnsureDeathPostProcessVolume();
            InitializeDeathPostProcessStartValues();
            AddTrauma(0.42f);

            ApplyDeathFallPoseAtTime(0f, 0f);
            ApplyDeathPostProcessAtTime(0f);
            ApplyCameraTransforms();
        }

        /// <summary>
        /// Snap-restores upright eye height, roll=0, and Time.timeScale=1.0 on respawn, and smoothly clears
        /// URP desaturation/vignette/chromatic aberration over 0.30s (or immediately when returning to menus).
        /// </summary>
        public void ResetFromDeath(bool immediatePostProcessClear = false)
        {
            CancelDeathSlowMoSafely();

            bool wasDead = _isDeathCamActive;
            _isDeathCamActive = false;
            _deathElapsed = 0f;
            _deathFloorImpactTriggered = false;
            _deathKillerTransform = null;
            _deathHasKillerPos = false;
            _currentDeathRollDeg = 0f;

            _currentEyeHeight = 1.65f;
            _targetEyeHeight = 1.65f;
            _currentLeanOffsetX = 0f;
            _targetLeanOffsetX = 0f;
            _currentRollDegrees = 0f;
            _targetRollDegrees = 0f;
            _landingDipPos = 0f;
            _landingDipVel = 0f;
            _trauma = 0f;

            if (immediatePostProcessClear)
            {
                ClearDeathPostProcessingImmediate();
            }
            else if (wasDead || _deathPostVolumeActive)
            {
                BeginDeathPostProcessRecovery();
            }

            ApplyCameraTransforms();
        }

        /// <summary>
        /// Cleanly resets camera orientation, recoil, trauma, and pose for spawn/redeploy.
        /// </summary>
        public void ResetOrientation(float yawDegrees, float pitchDegrees = 0f, float eyeHeight = 1.65f)
        {
            CancelHitstopSafely();
            CancelDeathSlowMoSafely();
            if (_isDeathCamActive)
            {
                _isDeathCamActive = false;
                _deathElapsed = 0f;
                _deathFloorImpactTriggered = false;
                _deathKillerTransform = null;
                _deathHasKillerPos = false;
                _currentDeathRollDeg = 0f;
                if (_deathPostVolumeActive)
                {
                    BeginDeathPostProcessRecovery();
                }
            }
            _baseYaw = yawDegrees;
            _basePitch = Mathf.Clamp(pitchDegrees, minPitchDegrees, maxPitchDegrees);
            _recoilTarget = Vector2.zero;
            _recoilCurrent = Vector2.zero;
            _recoilRecoveryHoldTimer = 0f;
            _trauma = 0f;
            _reloadCameraOffsetEuler = Vector3.zero;
            _lastEffectsBaseEuler = Vector3.zero;
            _landingDipPos = 0f;
            _landingDipVel = 0f;
            _damagePunchRot = Vector3.zero;
            _damagePunchVel = Vector3.zero;
            _isVaultingCam = false;
            _vaultCamPitchDeg = 0f;
            _vaultCamRollDeg = 0f;
            _vaultCamOffsetY = 0f;
            _fireShakeEuler = Vector3.zero;
            _fireShakeVel = Vector3.zero;
            _fireShakePosZ = 0f;
            _fireShakePosZVel = 0f;
            _fovPunchCurrent = 0f;
            _killFovPulse = 0f;
            _killFovPulseVel = 0f;
            _baseFovInitialized = false;
            _worldFovBlend = 0f;
            _scopeActiveBlend = 0f;
            _scopeHoldingBreath = false;
            _scopeBreathExhausted = false;
            _scopeBreathAmpMult = 1f;
            _breathFocusFovOffset = 0f;
            _scopeSwayYaw = 0f;
            _scopeSwayPitch = 0f;
            DisablePipScopeImmediate();
            _targetEyeHeight = eyeHeight;
            _currentEyeHeight = eyeHeight;
            _targetLeanOffsetX = 0f;
            _currentLeanOffsetX = 0f;
            _targetRollDegrees = 0f;
            _currentRollDegrees = 0f;
            _headbobLocalOffset = Vector3.zero;
            ApplyCameraTransforms();
        }

        private void EnsureRigDefaults()
        {
            if (playerInput == null)
            {
                playerInput = GetComponent<TacOpsPlayerInput>() ?? GetComponentInParent<TacOpsPlayerInput>();
            }

            if (playerYawRoot == null)
            {
                playerYawRoot = transform;
            }

            if (mainCamera == null)
            {
                mainCamera = GetComponentInChildren<Camera>();
            }

            if (cameraPitchPivot == null && mainCamera != null)
            {
                cameraPitchPivot = mainCamera.transform.parent != null && mainCamera.transform.parent != playerYawRoot
                    ? mainCamera.transform.parent
                    : mainCamera.transform;
            }

            if (cameraEffectsHolder == null && mainCamera != null)
            {
                cameraEffectsHolder = mainCamera.transform != cameraPitchPivot ? mainCamera.transform : null;
            }

            if (cinemachineImpulseSource == null)
            {
                cinemachineImpulseSource = GetComponent<CinemachineImpulseSource>()
                    ?? GetComponentInChildren<CinemachineImpulseSource>();
            }
        }

        private void SyncAnglesFromTransforms()
        {
            if (playerYawRoot != null)
            {
                _baseYaw = playerYawRoot.eulerAngles.y;
            }

            if (cameraPitchPivot != null)
            {
                float x = cameraPitchPivot.localEulerAngles.x;
                if (x > 180f) x -= 360f;
                _basePitch = Mathf.Clamp(x, minPitchDegrees, maxPitchDegrees);
            }
        }

        // Spend the correction on visible recoil first, then on the underlying angle.
        // Subtract the same amount from the spring goal so the next tick cannot undo input.
        private static float CounterRecoil(float input, ref float current, ref float target)
        {
            if (input * current >= 0f) return input;
            float amount = Mathf.Min(Mathf.Abs(input), Mathf.Abs(current));
            float offset = Mathf.Sign(input) * amount;
            if (current * target > 0f)
                target = Mathf.MoveTowards(target, 0f, amount);
            current += offset;
            return input - offset;
        }

        private void UpdateLookAndRecoil(float dt)
        {
            Vector2 rawLook = playerInput != null ? playerInput.Look : Vector2.zero;
            float sens = Mathf.Clamp(_settings.MouseSensitivity, 0.1f, 5f);
            float hipFov = Mathf.Clamp(_settings.FieldOfView, 70f, 100f);
            float mainFov = _baseFovInitialized ? _smoothedBaseMainFov : Mathf.Lerp(hipFov, _adsTargetFov, _worldFovBlend);
            float activeFov = _pipScopeActiveBlend > 0.01f
                ? Mathf.Lerp(mainFov, Mathf.Clamp(_pipScopeSmoothedFov, 7.5f, hipFov), _pipScopeActiveBlend)
                : mainFov;
            float zoomRatio = Mathf.Clamp(
                Mathf.Tan(activeFov * 0.5f * Mathf.Deg2Rad) / Mathf.Max(0.05f, Mathf.Tan(hipFov * 0.5f * Mathf.Deg2Rad)),
                0.12f,
                1.0f);
            float effectiveAdsMult = Mathf.Clamp(_settings.AdsSensitivityMultiplier, 0.15f, 1.5f)
                * Mathf.Lerp(1f, zoomRatio, Mathf.Lerp(.90f, .25f, SmoothStep(.56f, .84f, zoomRatio)));
            float adsMult = Mathf.Lerp(1f, effectiveAdsMult, _adsBlend);

            float deltaYaw;
            float deltaPitchUp;

            if (playerInput != null && playerInput.UsingGamepadLook)
            {
                float scale = gamepadDegreesPerSecond * sens * adsMult * dt;
                deltaYaw = rawLook.x * scale;
                deltaPitchUp = rawLook.y * scale;
            }
            else
            {
                // 1-frame raw mouse look — zero artificial smoothing lag
                float scale = mouseDegreesPerPixel * sens * adsMult;
                deltaYaw = rawLook.x * scale;
                deltaPitchUp = rawLook.y * scale;
            }

            if (_settings.InvertY)
            {
                deltaPitchUp = -deltaPitchUp;
            }

            if (_recoilCurrent.sqrMagnitude + _recoilTarget.sqrMagnitude > .0000001f)
            {
                // Split the hold boundary and cap only automatic return. Mouse motion
                // still uses the entire frame delta, even during a long spray.
                int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 240f), 1, 16);
                float step = dt / steps;
                float follow = 1f - Mathf.Exp(-_recoilSnappiness * step);
                float decay = Mathf.Exp(-_recoilRecoverySpeed * step);
                for (int i = 0; i < steps; i++)
                {
                    float recover = Mathf.Max(0f, step - _recoilRecoveryHoldTimer);
                    _recoilRecoveryHoldTimer = Mathf.Max(0f, _recoilRecoveryHoldTimer - step);
                    if (recover > 0f)
                    {
                        float factor = recover < step ? Mathf.Exp(-_recoilRecoverySpeed * recover) : decay;
                        _recoilTarget = Vector2.MoveTowards(_recoilTarget, _recoilTarget * factor,
                            maxRecoilReturnDegreesPerSecond * recover);
                    }
                    _recoilCurrent = Vector2.Lerp(_recoilCurrent, _recoilTarget, follow);
                }
            }
            else
            {
                _recoilCurrent = _recoilTarget = Vector2.zero;
                _recoilRecoveryHoldTimer = 0f;
            }
            deltaPitchUp = CounterRecoil(deltaPitchUp, ref _recoilCurrent.x, ref _recoilTarget.x);
            deltaYaw = CounterRecoil(deltaYaw, ref _recoilCurrent.y, ref _recoilTarget.y);
            _baseYaw += deltaYaw;
            if (Mathf.Abs(_baseYaw) >= 360f) _baseYaw = Mathf.Repeat(_baseYaw, 360f);
            _basePitch = Mathf.Clamp(_basePitch - deltaPitchUp, minPitchDegrees, maxPitchDegrees);
            float pitchRoom = _basePitch - minPitchDegrees;
            _recoilCurrent.x = Mathf.Min(_recoilCurrent.x, pitchRoom);
            _recoilTarget.x = Mathf.Min(_recoilTarget.x, pitchRoom);
        }

        private void UpdatePoseSprings(float dt)
        {
            float poseLerp = 1f - Mathf.Exp(-14f * dt);
            _currentEyeHeight = Mathf.Lerp(_currentEyeHeight, _targetEyeHeight, poseLerp);
            _currentLeanOffsetX = _targetLeanOffsetX;
            _currentRollDegrees = Mathf.Lerp(_currentRollDegrees, _targetRollDegrees, 1f - Mathf.Exp(-12f * dt));
            float targetTacRoll = tacStanceCameraRollDeg * _tacStanceBlend * (1f - _adsBlend);
            _currentTacStanceRollDeg = Mathf.Lerp(_currentTacStanceRollDeg, targetTacRoll, 1f - Mathf.Exp(-tacStanceRollSmoothSpeed * dt));
            if (Mathf.Abs(_currentTacStanceRollDeg) < 0.001f && Mathf.Abs(targetTacRoll) < 0.001f)
            {
                _currentTacStanceRollDeg = 0f;
            }

            // Critically damped spring for landing camera dip
            const float dipStiffness = 140f;
            const float dipDamping = 19f;
            float dipAccel = -dipStiffness * _landingDipPos - dipDamping * _landingDipVel;
            _landingDipVel += dipAccel * dt;
            _landingDipPos = Mathf.Clamp(_landingDipPos + _landingDipVel * dt, -0.22f, 0.06f);

            // Critically damped spring for damage flinch rotation
            const float dmgStiffness = 165f;
            const float dmgDamping = 21f;
            Vector3 dmgAccel = -dmgStiffness * _damagePunchRot - dmgDamping * _damagePunchVel;
            _damagePunchVel += dmgAccel * dt;
            _damagePunchRot += _damagePunchVel * dt;

            // High-stiffness substepped spring for crisp firing micro-shake & kill-confirm thump (~0.085s snap)
            float clampedDt = Mathf.Min(dt, 0.033f);
            int substeps = clampedDt > 0.016f ? 2 : 1;
            float subDt = clampedDt / substeps;
            float k = Mathf.Max(260f, fireShakeSpringStiffness);
            float c = Mathf.Max(16f, fireShakeSpringDamping);

            for (int s = 0; s < substeps; s++)
            {
                Vector3 shakeAcc = -k * _fireShakeEuler - c * _fireShakeVel;
                _fireShakeVel += shakeAcc * subDt;
                _fireShakeEuler += _fireShakeVel * subDt;

                float zAcc = -k * _fireShakePosZ - c * _fireShakePosZVel;
                _fireShakePosZVel += zAcc * subDt;
                _fireShakePosZ += _fireShakePosZVel * subDt;
            }

            _fireShakeEuler.x = Mathf.Clamp(_fireShakeEuler.x, -3.2f, 3.0f);
            _fireShakeEuler.y = Mathf.Clamp(_fireShakeEuler.y, -2.0f, 2.0f);
            _fireShakeEuler.z = Mathf.Clamp(_fireShakeEuler.z, -3.2f, 3.2f);
            _fireShakePosZ = Mathf.Clamp(_fireShakePosZ, -0.028f, 0.012f);

            if (_fireShakeEuler.sqrMagnitude < 1e-6f && _fireShakeVel.sqrMagnitude < 1e-4f)
            {
                _fireShakeEuler = Vector3.zero;
                _fireShakeVel = Vector3.zero;
            }
            if (Mathf.Abs(_fireShakePosZ) < 1e-5f && Mathf.Abs(_fireShakePosZVel) < 1e-4f)
            {
                _fireShakePosZ = 0f;
                _fireShakePosZVel = 0f;
            }

            // Trauma decay
            if (_trauma > 0f)
            {
                _trauma = Mathf.Max(0f, _trauma - traumaDecayPerSecond * dt);
            }

            // Aim-true Lissajous Figure-8 sniper breathing sway & Hold-Breath micro-focus
            float targetBreathMult = _scopeHoldingBreath ? 0.06f : (_scopeBreathExhausted ? 1.55f : 1.0f);
            float breathLerp = 1f - Mathf.Exp(-(_scopeHoldingBreath ? 14f : 7f) * dt);
            _scopeBreathAmpMult = Mathf.Lerp(_scopeBreathAmpMult, targetBreathMult, breathLerp);

            float focusDelta = _pipScopeRequestedActive ? -0.8f : -1.2f;
            float targetFocusFov = (_scopeActiveBlend > 0.5f && _scopeHoldingBreath) ? focusDelta : 0f;
            _breathFocusFovOffset = Mathf.Lerp(_breathFocusFovOffset, targetFocusFov, 1f - Mathf.Exp(-11f * dt));

            if (_scopeActiveBlend > 0.001f)
            {
                _scopeBreathPhase += dt * 1.25f * (_scopeBreathExhausted ? 1.45f : 1.0f);
                float swayAmp = _scopeActiveBlend
                    * (_scopeIsCrouching ? 0.55f : 1.0f)
                    * (1f + _scopeSpeedNorm * 0.85f)
                    * _scopeBreathAmpMult;

                float targetYaw = (Mathf.Sin(_scopeBreathPhase) * 0.42f + Mathf.Sin(_scopeBreathPhase * 2.13f + 0.7f) * 0.10f) * swayAmp;
                float targetPitch = (Mathf.Sin(_scopeBreathPhase * 2.0f) * 0.28f + Mathf.Cos(_scopeBreathPhase * 0.87f) * 0.08f) * swayAmp;
                float swayLerp = 1f - Mathf.Exp(-14f * dt);
                _scopeSwayYaw = Mathf.Lerp(_scopeSwayYaw, targetYaw, swayLerp);
                _scopeSwayPitch = Mathf.Lerp(_scopeSwayPitch, targetPitch, swayLerp);
            }
            else if (Mathf.Abs(_scopeSwayYaw) > 0.0001f || Mathf.Abs(_scopeSwayPitch) > 0.0001f)
            {
                float clearLerp = 1f - Mathf.Exp(-18f * dt);
                _scopeSwayYaw = Mathf.Lerp(_scopeSwayYaw, 0f, clearLerp);
                _scopeSwayPitch = Mathf.Lerp(_scopeSwayPitch, 0f, clearLerp);
                if (Mathf.Abs(_scopeSwayYaw) < 0.0005f) _scopeSwayYaw = 0f;
                if (Mathf.Abs(_scopeSwayPitch) < 0.0005f) _scopeSwayPitch = 0f;
            }
        }

        private void UpdateDynamicFov(float dt)
        {
            // Fast crisp ~0.085s spring-back for per-shot micro-FOV punch
            float punchDecay = Mathf.Max(fovPunchDecaySpeed, microFovPunchSnapReturnSpeed);
            if (Mathf.Abs(_fovPunchCurrent) > 0.001f)
            {
                _fovPunchCurrent = Mathf.Lerp(_fovPunchCurrent, 0f, 1f - Mathf.Exp(-punchDecay * dt));
            }
            else
            {
                _fovPunchCurrent = 0f;
            }

            // Dedicated rapid critically-damped spring for inward Kill-Confirm FOV pulse (-1.6 deg rebound, zero input freeze)
            if (Mathf.Abs(_killFovPulse) > 0.001f || Mathf.Abs(_killFovPulseVel) > 0.01f)
            {
                float kDt = Mathf.Min(dt, 0.033f);
                int kSub = kDt > 0.016f ? 2 : 1;
                float subDt = kDt / kSub;
                const float killFovK = 460f;
                const float killFovC = 34f;
                for (int s = 0; s < kSub; s++)
                {
                    float acc = -killFovK * _killFovPulse - killFovC * _killFovPulseVel;
                    _killFovPulseVel += acc * subDt;
                    _killFovPulse += _killFovPulseVel * subDt;
                }
                _killFovPulse = Mathf.Clamp(_killFovPulse, -3.5f, 1.2f);
                if (Mathf.Abs(_killFovPulse) < 0.002f && Mathf.Abs(_killFovPulseVel) < 0.02f)
                {
                    _killFovPulse = 0f;
                    _killFovPulseVel = 0f;
                }
            }

            float hipFov = Mathf.Clamp(_settings.FieldOfView, 70f, 100f);
            float mobilityAdd = _mobilityFovOffset * (1f - Mathf.Max(_adsBlend, _tacStanceBlend * 0.65f));
            float mainBreathDelta = _pipScopeRequestedActive ? 0f : _breathFocusFovOffset;
            float readyMainFov = Mathf.Max(52f, hipFov + mobilityAdd - (_tacStanceZoomFovDeg * _tacStanceBlend));
            float targetBaseMainFov = Mathf.Lerp(readyMainFov, _adsTargetFov + mainBreathDelta, _worldFovBlend);
            float readyVmFov = viewmodelHipFov - (tacStanceViewmodelFovTightenDeg * _tacStanceBlend);
            float targetBaseVmFov = Mathf.Lerp(readyVmFov, _adsTargetVmFov, _adsBlend);

            if (!_baseFovInitialized)
            {
                _smoothedBaseMainFov = mainCamera != null ? mainCamera.fieldOfView : targetBaseMainFov;
                _smoothedBaseVmFov = viewmodelCamera != null ? viewmodelCamera.fieldOfView : targetBaseVmFov;
                _baseFovInitialized = true;
            }

            float smooth = 1f - Mathf.Exp(-fovSmoothSpeed * dt);
            _smoothedBaseMainFov = Mathf.Lerp(_smoothedBaseMainFov, targetBaseMainFov, smooth);
            _smoothedBaseVmFov = Mathf.Lerp(_smoothedBaseVmFov, targetBaseVmFov, smooth);

            // Apply _fovPunchCurrent + _killFovPulse DIRECTLY on top of smoothed base FOV for instant frame-0 feel!
            float totalFovDelta = (_fovPunchCurrent + _killFovPulse) * ShakeGain;
            if (mainCamera != null)
            {
                mainCamera.fieldOfView = Mathf.Clamp(_smoothedBaseMainFov + totalFovDelta, 9.5f, 114f);
            }

            if (viewmodelCamera != null)
            {
                float fov = Mathf.Clamp(_smoothedBaseVmFov + (_fovPunchCurrent * 0.40f + _killFovPulse * 0.25f) * ShakeGain, 40f, 80f);
                // A shared lens projects fingers and weapon together, independent of the world view.
                if (ViewmodelLensScale > 1f)
                    fov = 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(.5f * Mathf.Deg2Rad * fov) / ViewmodelLensScale);
                viewmodelCamera.fieldOfView = fov;
            }

            if (_pipScopeRequestedActive && _scopeRenderCamera != null && _scopeRenderCamera.enabled)
            {
                float scopeSmooth = 1f - Mathf.Exp(-18f * dt);
                _pipScopeSmoothedFov = Mathf.Lerp(_pipScopeSmoothedFov, _pipScopeTargetFov, scopeSmooth);
                float scopePunch = ShakeGain * Mathf.Clamp(_fovPunchCurrent * 0.20f + _killFovPulse * 0.28f, -1.1f, 1.0f);
                _scopeRenderCamera.fieldOfView = Mathf.Clamp(_pipScopeSmoothedFov + _breathFocusFovOffset + scopePunch, 7.0f, 36f);
            }
        }

        private void ApplyCameraTransforms()
        {
            float shakePower = _trauma * _trauma;
            Vector3 shakeEuler = Vector3.zero;
            Vector3 shakePos = Vector3.zero;

            if (shakePower > 0.0001f)
            {
                float t = Time.unscaledTime * shakeNoiseFrequency;
                float nx = (Mathf.PerlinNoise(_shakeSeed + 1.1f, t) - 0.5f) * 2f;
                float ny = (Mathf.PerlinNoise(_shakeSeed + 7.3f, t) - 0.5f) * 2f;
                float nz = (Mathf.PerlinNoise(_shakeSeed + 19.7f, t) - 0.5f) * 2f;

                // Gently damp rotational micro-trauma inside SR-7 3D PiP scope ADS so aiming stays razor sharp
                float pipTraumaScale = Mathf.Lerp(1f, 0.36f, _pipScopeActiveBlend);
                shakeEuler = new Vector3(nx, ny, nz * 1.25f) * (maxShakeAngleDegrees * shakePower * pipTraumaScale);
                shakePos = new Vector3(nx * 0.6f, ny * 0.8f, 0f) * (maxShakePositionMeters * shakePower * pipTraumaScale);
            }

            if (playerYawRoot != null)
            {
                playerYawRoot.rotation = Quaternion.Euler(0f, _baseYaw + _recoilCurrent.y + _scopeSwayYaw, 0f);
            }

            float finalPitch = Mathf.Clamp(_basePitch - _recoilCurrent.x + _scopeSwayPitch, minPitchDegrees, maxPitchDegrees);
            _lastAppliedPitch = finalPitch;
            _lastAppliedRoll = _currentRollDegrees + _vaultCamRollDeg + _currentTacStanceRollDeg;
            _lastEffectsBaseEuler = (shakeEuler + _damagePunchRot + _fireShakeEuler + EquipmentShake) * ShakeGain
                + new Vector3(_vaultCamPitchDeg, 0f, 0f);
            Vector3 totalEffectsPos = _headbobLocalOffset + shakePos * ShakeGain
                + new Vector3(0f, _vaultCamOffsetY, _fireShakePosZ * ShakeGain);

            if (cameraPitchPivot != null)
            {
                Vector3 pivotLocalPos = new Vector3(
                    _currentLeanOffsetX,
                    _currentEyeHeight + _landingDipPos,
                    0f);

                if (cameraEffectsHolder == null || cameraEffectsHolder == cameraPitchPivot)
                {
                    cameraPitchPivot.localPosition = pivotLocalPos + totalEffectsPos;
                    cameraPitchPivot.localRotation = Quaternion.Euler(
                        finalPitch + _lastEffectsBaseEuler.x + _reloadCameraOffsetEuler.x,
                        _lastEffectsBaseEuler.y + _reloadCameraOffsetEuler.y,
                        _lastAppliedRoll + _lastEffectsBaseEuler.z + _reloadCameraOffsetEuler.z);
                }
                else
                {
                    cameraPitchPivot.localPosition = pivotLocalPos;
                    cameraPitchPivot.localRotation = Quaternion.Euler(finalPitch, 0f, _lastAppliedRoll);

                    cameraEffectsHolder.localPosition = totalEffectsPos;
                    cameraEffectsHolder.localRotation = Quaternion.Euler(_lastEffectsBaseEuler + _reloadCameraOffsetEuler);
                }
            }
        }

        private void ApplyEffectsHolderReloadOffset()
        {
            if (cameraEffectsHolder != null && cameraEffectsHolder != cameraPitchPivot)
            {
                cameraEffectsHolder.localRotation = Quaternion.Euler(_lastEffectsBaseEuler + _reloadCameraOffsetEuler);
            }
            else if (cameraPitchPivot != null)
            {
                cameraPitchPivot.localRotation = Quaternion.Euler(
                    _lastAppliedPitch + _lastEffectsBaseEuler.x + _reloadCameraOffsetEuler.x,
                    _lastEffectsBaseEuler.y + _reloadCameraOffsetEuler.y,
                    _lastAppliedRoll + _lastEffectsBaseEuler.z + _reloadCameraOffsetEuler.z);
            }
        }

        private void HandleSettingsChanged(UserSettingsData updated)
        {
            _settings = updated;
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next != GameState.Playing)
            {
                _scopeActiveBlend = 0f;
                _scopeHoldingBreath = false;
                _scopeBreathExhausted = false;
                _breathFocusFovOffset = 0f;
                _scopeSwayYaw = 0f;
                _scopeSwayPitch = 0f;
                DisablePipScopeImmediate();
                if (_hitstopActive)
                {
                    // Release ownership immediately WITHOUT modifying Time.timeScale (GameLoop owns pause timeScale).
                    _hitstopActive = false;
                    _hitstopRemainingUnscaled = 0f;
                }
                if (_deathSlowMoActive)
                {
                    _deathSlowMoActive = false;
                }
                if (next != GameState.Paused)
                {
                    _tacStanceBlend = 0f;
                    _currentTacStanceRollDeg = 0f;
                    _isDeathCamActive = false;
                    _deathKillerTransform = null;
                    _currentDeathRollDeg = 0f;
                    ClearDeathPostProcessingImmediate();
                }
            }
        }

        private void HandleCameraImpulseRequested(float traumaStrength, Vector3 worldOrigin)
        {
            if (_currentGameState != GameState.Playing)
            {
                return;
            }

            float attenuation = 1f;
            if (worldOrigin != Vector3.zero && cameraPitchPivot != null)
            {
                float dist = Vector3.Distance(cameraPitchPivot.position, worldOrigin);
                attenuation = Mathf.Clamp01(1f - (dist / Mathf.Max(1f, impulseFalloffDistance)));
                attenuation = Mathf.Lerp(0.12f, 1f, attenuation * attenuation);
            }

            float scaledTrauma = Mathf.Clamp01(traumaStrength * attenuation);
            AddTrauma(scaledTrauma);

            if (ShakeGain > 0f && cinemachineImpulseSource != null && scaledTrauma > 0.02f)
            {
                Vector3 velocity = Vector3.down * ShakeGain * Mathf.Clamp(scaledTrauma * 1.35f, 0.1f, 2f);
                if (worldOrigin != Vector3.zero)
                {
                    cinemachineImpulseSource.GenerateImpulseAtPositionWithVelocity(worldOrigin, velocity);
                }
                else
                {
                    cinemachineImpulseSource.GenerateImpulseWithVelocity(velocity);
                }
            }
        }

        private void HandleHitstopRequested(float durationSeconds, float fovPunchDegrees)
        {
            if (_currentGameState != GameState.Playing || _isDeathCamActive)
            {
                return;
            }

            if (Mathf.Abs(fovPunchDegrees) > 0.01f)
            {
                _fovPunchCurrent = Mathf.Clamp(_fovPunchCurrent + fovPunchDegrees, -6f, 6f);
            }

            if (LanRoom.Playing || durationSeconds <= 0.001f)
            {
                return;
            }

            // Never override a paused or externally frozen clock
            if (!_hitstopActive && Time.timeScale <= 0.05f)
            {
                return;
            }

            _hitstopActive = true;
            _hitstopRemainingUnscaled = Mathf.Max(_hitstopRemainingUnscaled, Mathf.Clamp(durationSeconds, 0.01f, 0.08f));
            Time.timeScale = Mathf.Clamp(hitstopTimeScale, 0.02f, 0.5f);
        }

        private void TickHitstopUnscaled()
        {
            if (!_hitstopActive)
            {
                return;
            }

            if (_currentGameState != GameState.Playing)
            {
                _hitstopActive = false;
                _hitstopRemainingUnscaled = 0f;
                return;
            }

            _hitstopRemainingUnscaled -= Time.unscaledDeltaTime;
            if (_hitstopRemainingUnscaled <= 0f)
            {
                _hitstopActive = false;
                _hitstopRemainingUnscaled = 0f;
                Time.timeScale = 1f;
            }
        }

        private void CancelHitstopSafely()
        {
            if (!_hitstopActive)
            {
                return;
            }

            _hitstopActive = false;
            _hitstopRemainingUnscaled = 0f;

            // Only restore timeScale if game is still Playing (never fight GameLoop's Paused timeScale=0)
            bool isPlaying = TacOpsServices.GameLoop == null || TacOpsServices.GameLoop.CurrentState == GameState.Playing;
            if (isPlaying)
            {
                Time.timeScale = 1f;
            }
        }

        // =========================================================================
        // Phase 11A Death Fall Physics, Micro-Slow-Mo & URP Post-Processing Mood
        // =========================================================================

        private void UpdateDeathFall(float udt)
        {
            _deathElapsed += udt;

            // 1. Dramatic micro-slow-mo accent: 0.42x for 0.24s unscaled -> smooth lerp back to 1.0 over 0.20s
            if (_deathSlowMoActive)
            {
                if (_deathElapsed < DeathSlowMoHoldDuration)
                {
                    Time.timeScale = DeathSlowMoScale;
                }
                else if (_deathElapsed < DeathSlowMoHoldDuration + DeathSlowMoRecoverDuration)
                {
                    float s = Mathf.InverseLerp(
                        DeathSlowMoHoldDuration,
                        DeathSlowMoHoldDuration + DeathSlowMoRecoverDuration,
                        _deathElapsed);
                    float smoothS = s * s * (3f - 2f * s);
                    Time.timeScale = Mathf.Lerp(DeathSlowMoScale, 1f, smoothS);
                }
                else
                {
                    Time.timeScale = 1f;
                    _deathSlowMoActive = false;
                }
            }

            // 2. Concrete floor-hit thud trauma synced to 0.42s impact
            if (!_deathFloorImpactTriggered && _deathElapsed >= DeathBounceStart)
            {
                _deathFloorImpactTriggered = true;
                AddTrauma(0.32f);
            }

            // 3. Decay camera trauma on unscaled time so impacts feel crisp during slow-mo
            if (_trauma > 0f)
            {
                _trauma = Mathf.Max(0f, _trauma - traumaDecayPerSecond * udt);
            }

            ApplyDeathFallPoseAtTime(_deathElapsed, udt);
            UpdateDynamicFov(udt);
            ApplyDeathPostProcessAtTime(_deathElapsed);
            ApplyCameraTransforms();
        }

        private void ApplyDeathFallPoseAtTime(float t, float udt)
        {
            // Phase 1 (0.00s -> 0.44s): Heavy gravity-accelerated collapse to ground floor (+0.22m) & +/-62..74 deg roll
            float dropT = Mathf.Clamp01(t / DeathCollapseDropDuration);
            float gravityEase = Mathf.Pow(dropT, 2.25f);
            float baseEyeY = Mathf.Lerp(_deathStartEyeLocalY, _deathFloorLocalY, gravityEase);

            float rollT = Mathf.Clamp01(t / DeathCollapseRollDuration);
            float rollEase = rollT < 0.22f
                ? (rollT / 0.22f) * 0.20f
                : 0.20f + 0.80f * Mathf.Pow((rollT - 0.22f) / 0.78f, 1.85f);
            float baseRoll = Mathf.Lerp(_deathStartRollDeg, _deathTargetRollDeg, Mathf.Clamp01(rollEase));

            // Instant impact head-whip jolt (-10 deg pitch kick + knockback roll pulse) over initial 0.00s..0.34s
            float whipUp = SmoothStep(0.00f, 0.055f, t);
            float whipDecay = 1f - SmoothStep(0.07f, 0.36f, t);
            float headWhipPitch = -10.5f * whipUp * whipDecay;
            float headWhipRoll = 11.5f * _deathRollSign * whipUp * (1f - SmoothStep(0.06f, 0.24f, t));

            // Phase 2 (0.42s -> 0.58s): Concrete head-bounce thud (+0.055m -> 0m vertical rebound + +/-5 deg roll rattle)
            float bounceY = 0f;
            float bounceRoll = 0f;
            float bouncePitch = 0f;
            if (t >= DeathBounceStart && t <= DeathBounceEnd)
            {
                float b = Mathf.InverseLerp(DeathBounceStart, DeathBounceEnd, t);
                bounceY = Mathf.Sin(b * Mathf.PI) * (1f - b * 0.35f) * 0.055f;
                bounceRoll = Mathf.Sin(b * Mathf.PI * 2f) * (1f - b) * 5.0f * _deathRollSign;
                bouncePitch = -Mathf.Sin(b * Mathf.PI) * (1f - b) * 3.5f;
            }

            _currentEyeHeight = baseEyeY + bounceY;
            _currentLeanOffsetX = Mathf.Lerp(_deathStartLeanX, _deathTargetSlumpX, gravityEase);
            _currentDeathRollDeg = baseRoll + headWhipRoll + bounceRoll;
            _currentRollDegrees = _currentDeathRollDeg;

            // Phase 3 (0.50s -> 3.00s): Fallen killer pan — smoothly rotate yaw & pitch toward killer from floor height!
            if (t < DeathKillerPanStart)
            {
                float slumpPitchTarget = Mathf.Clamp(_deathStartPitch - 5f, -45f, 22f);
                _basePitch = Mathf.Clamp(
                    Mathf.Lerp(_deathStartPitch, slumpPitchTarget, dropT) + headWhipPitch + bouncePitch,
                    minPitchDegrees,
                    maxPitchDegrees);
            }
            else if (udt > 0f)
            {
                bool hasTarget = false;
                Vector3 targetWorldPos = Vector3.zero;
                if (_deathKillerTransform != null && _deathKillerTransform.gameObject.activeInHierarchy)
                {
                    targetWorldPos = _deathKillerTransform.position + Vector3.up * 1.32f;
                    hasTarget = true;
                }
                else if (_deathHasKillerPos)
                {
                    targetWorldPos = _deathKillerWorldPos;
                    hasTarget = true;
                }

                float panRamp = SmoothStep(DeathKillerPanStart, DeathKillerPanStart + 0.42f, t);
                if (hasTarget)
                {
                    Vector3 eyeWorldPos = cameraPitchPivot != null
                        ? cameraPitchPivot.position
                        : ((playerYawRoot != null ? playerYawRoot.position : transform.position) + Vector3.up * _deathFloorLocalY);
                    Vector3 toKiller = targetWorldPos - eyeWorldPos;
                    if (toKiller.sqrMagnitude > 0.04f)
                    {
                        float targetYaw = Mathf.Atan2(toKiller.x, toKiller.z) * Mathf.Rad2Deg;
                        float horizDist = Mathf.Sqrt(toKiller.x * toKiller.x + toKiller.z * toKiller.z);
                        float targetPitch = Mathf.Clamp(-Mathf.Atan2(toKiller.y, Mathf.Max(0.25f, horizDist)) * Mathf.Rad2Deg, -48f, 22f);

                        float yawLerp = 1f - Mathf.Exp(-2.35f * panRamp * udt);
                        float pitchLerp = 1f - Mathf.Exp(-1.95f * panRamp * udt);
                        _baseYaw = Mathf.LerpAngle(_baseYaw, targetYaw, yawLerp);
                        _basePitch = Mathf.Clamp(Mathf.Lerp(_basePitch, targetPitch + bouncePitch, pitchLerp), minPitchDegrees, maxPitchDegrees);
                    }
                }
                else
                {
                    float driftLerp = 1f - Mathf.Exp(-1.2f * panRamp * udt);
                    _basePitch = Mathf.Clamp(Mathf.Lerp(_basePitch, -8f + bouncePitch, driftLerp), minPitchDegrees, maxPitchDegrees);
                }
            }
        }

        private void CancelDeathSlowMoSafely()
        {
            if (!_deathSlowMoActive)
            {
                return;
            }

            _deathSlowMoActive = false;
            bool isPlaying = TacOpsServices.GameLoop == null || TacOpsServices.GameLoop.CurrentState == GameState.Playing;
            if (isPlaying)
            {
                Time.timeScale = 1f;
            }
        }

        private void EnsureDeathPostProcessVolume()
        {
            if (!_deathPostBaselineCached)
            {
                CacheScenePostProcessBaseline();
            }

            if (_deathVolume != null && _deathVolumeProfile != null)
            {
                return;
            }

            _deathVolumeGo = new GameObject("DeathPostProcessVolume");
            _deathVolumeGo.layer = TacOpsLayers.Default;
            _deathVolumeGo.transform.SetParent(transform, false);

            _deathVolume = _deathVolumeGo.AddComponent<Volume>();
            _deathVolume.isGlobal = true;
            _deathVolume.priority = 100f;
            _deathVolume.weight = 0f;
            _deathVolume.enabled = false;

            _deathVolumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _deathVolumeProfile.name = "TacOps_DeathMood_RuntimeProfile";

            _deathColorAdj = _deathVolumeProfile.Add<ColorAdjustments>(true);
            _deathColorAdj.active = true;
            _deathColorAdj.saturation.overrideState = true;
            _deathColorAdj.saturation.value = _baseSaturation;
            _deathColorAdj.postExposure.overrideState = true;
            _deathColorAdj.postExposure.value = _basePostExposure;

            _deathVignette = _deathVolumeProfile.Add<Vignette>(true);
            _deathVignette.active = true;
            _deathVignette.intensity.overrideState = true;
            _deathVignette.intensity.value = _baseVignetteIntensity;
            _deathVignette.color.overrideState = true;
            _deathVignette.color.value = _baseVignetteColor;
            _deathVignette.smoothness.overrideState = true;
            _deathVignette.smoothness.value = _baseVignetteSmoothness;

            _deathChromatic = _deathVolumeProfile.Add<ChromaticAberration>(true);
            _deathChromatic.active = true;
            _deathChromatic.intensity.overrideState = true;
            _deathChromatic.intensity.value = _baseChromaticIntensity;

            _deathVolume.sharedProfile = _deathVolumeProfile;
        }

        private void CacheScenePostProcessBaseline()
        {
            _deathPostBaselineCached = true;
            _baseSaturation = 0f;
            _basePostExposure = 0f;
            _baseVignetteIntensity = 0.16f;
            _baseVignetteColor = new Color(0.0706f, 0.0941f, 0.1333f, 1f);
            _baseVignetteSmoothness = 0.45f;
            _baseChromaticIntensity = 0f;

            Volume[] volumes = FindObjectsByType<Volume>();
            Volume best = null;
            float bestPriority = float.NegativeInfinity;
            for (int i = 0; i < volumes.Length; i++)
            {
                Volume v = volumes[i];
                if (v == null || v == _deathVolume || v == _scopeDofVolume || !v.isActiveAndEnabled || !v.isGlobal)
                {
                    continue;
                }
                if (v.sharedProfile == null)
                {
                    continue;
                }
                if (v.priority >= bestPriority)
                {
                    bestPriority = v.priority;
                    best = v;
                }
            }

            if (best != null && best.sharedProfile != null)
            {
                if (best.sharedProfile.TryGet(out ColorAdjustments ca) && ca != null)
                {
                    if (ca.saturation.overrideState) _baseSaturation = ca.saturation.value;
                    if (ca.postExposure.overrideState) _basePostExposure = ca.postExposure.value;
                }
                if (best.sharedProfile.TryGet(out Vignette vig) && vig != null)
                {
                    if (vig.intensity.overrideState) _baseVignetteIntensity = vig.intensity.value;
                    if (vig.color.overrideState) _baseVignetteColor = vig.color.value;
                    if (vig.smoothness.overrideState) _baseVignetteSmoothness = vig.smoothness.value;
                }
                if (best.sharedProfile.TryGet(out ChromaticAberration chrom) && chrom != null)
                {
                    if (chrom.intensity.overrideState) _baseChromaticIntensity = chrom.intensity.value;
                }
            }

            _currentDeathSaturation = _baseSaturation;
            _currentDeathExposure = _basePostExposure;
            _currentDeathVigIntensity = _baseVignetteIntensity;
            _currentDeathVigColor = _baseVignetteColor;
            _currentDeathVigSmoothness = _baseVignetteSmoothness;
            _currentDeathChromatic = _baseChromaticIntensity;
        }

        private void InitializeDeathPostProcessStartValues()
        {
            _currentDeathSaturation = _baseSaturation;
            _currentDeathExposure = _basePostExposure;
            _currentDeathVigIntensity = _baseVignetteIntensity;
            _currentDeathVigColor = _baseVignetteColor;
            _currentDeathVigSmoothness = _baseVignetteSmoothness;
            _currentDeathChromatic = _baseChromaticIntensity;
            _deathPostVolumeActive = true;
            _deathPostRecovering = false;

            if (_deathVolume != null)
            {
                _deathVolume.enabled = true;
                _deathVolume.weight = 1f;
            }
        }

        private void ApplyDeathPostProcessAtTime(float t)
        {
            if (_deathVolume == null)
            {
                return;
            }

            float desatT = SmoothStep(0.00f, 0.55f, t);
            float vigT = SmoothStep(0.00f, 0.38f, t);
            float vigColorT = SmoothStep(0.00f, 0.26f, t);

            float chromVal;
            if (t < 0.06f)
            {
                chromVal = Mathf.Lerp(_baseChromaticIntensity, 0.55f, Mathf.Clamp01(t / 0.06f));
            }
            else if (t < 0.48f)
            {
                float settle = SmoothStep(0.06f, 0.48f, t);
                chromVal = Mathf.Lerp(0.55f, 0.22f, settle);
            }
            else
            {
                chromVal = 0.22f;
            }

            float targetAbsSaturation = Mathf.Clamp(_baseSaturation + DeathTargetSaturation, -100f, 0f);
            _currentDeathSaturation = Mathf.Lerp(_baseSaturation, targetAbsSaturation, desatT);
            _currentDeathExposure = Mathf.Lerp(_basePostExposure, _basePostExposure + DeathTargetExposureDelta, desatT);
            _currentDeathVigIntensity = Mathf.Lerp(_baseVignetteIntensity, DeathTargetVignetteIntensity, vigT);
            _currentDeathVigColor = Color.Lerp(_baseVignetteColor, DeathTargetVignetteColor, vigColorT);
            _currentDeathVigSmoothness = Mathf.Lerp(_baseVignetteSmoothness, 0.50f, vigT);
            _currentDeathChromatic = chromVal;

            WriteDeathVolumeOverrides();
        }

        private void BeginDeathPostProcessRecovery()
        {
            _recoverStartSaturation = _currentDeathSaturation;
            _recoverStartExposure = _currentDeathExposure;
            _recoverStartVigIntensity = _currentDeathVigIntensity;
            _recoverStartVigColor = _currentDeathVigColor;
            _recoverStartVigSmoothness = _currentDeathVigSmoothness;
            _recoverStartChromatic = _currentDeathChromatic;
            _deathPostRecoverElapsed = 0f;
            _deathPostRecovering = true;
        }

        private void UpdateDeathPostProcessingRecovery(float udt)
        {
            _deathPostRecoverElapsed += udt;
            float r = Mathf.Clamp01(_deathPostRecoverElapsed / DeathPostRecoverDuration);
            float ease = 1f - Mathf.Pow(1f - r, 2.5f);

            _currentDeathSaturation = Mathf.Lerp(_recoverStartSaturation, _baseSaturation, ease);
            _currentDeathExposure = Mathf.Lerp(_recoverStartExposure, _basePostExposure, ease);
            _currentDeathVigIntensity = Mathf.Lerp(_recoverStartVigIntensity, _baseVignetteIntensity, ease);
            _currentDeathVigColor = Color.Lerp(_recoverStartVigColor, _baseVignetteColor, ease);
            _currentDeathVigSmoothness = Mathf.Lerp(_recoverStartVigSmoothness, _baseVignetteSmoothness, ease);
            _currentDeathChromatic = Mathf.Lerp(_recoverStartChromatic, _baseChromaticIntensity, ease);

            WriteDeathVolumeOverrides();

            if (r >= 0.999f)
            {
                ClearDeathPostProcessingImmediate();
            }
        }

        private void WriteDeathVolumeOverrides()
        {
            if (_deathVolume == null)
            {
                return;
            }

            if (!_deathVolume.enabled) _deathVolume.enabled = true;
            _deathVolume.weight = 1f;

            if (_deathColorAdj != null)
            {
                _deathColorAdj.saturation.value = _currentDeathSaturation;
                _deathColorAdj.postExposure.value = _currentDeathExposure;
            }
            if (_deathVignette != null)
            {
                _deathVignette.intensity.value = _currentDeathVigIntensity;
                _deathVignette.color.value = _currentDeathVigColor;
                _deathVignette.smoothness.value = _currentDeathVigSmoothness;
            }
            if (_deathChromatic != null)
            {
                _deathChromatic.intensity.value = _currentDeathChromatic;
            }
        }

        private void ClearDeathPostProcessingImmediate()
        {
            _deathPostRecovering = false;
            _deathPostVolumeActive = false;
            _currentDeathSaturation = _baseSaturation;
            _currentDeathExposure = _basePostExposure;
            _currentDeathVigIntensity = _baseVignetteIntensity;
            _currentDeathVigColor = _baseVignetteColor;
            _currentDeathVigSmoothness = _baseVignetteSmoothness;
            _currentDeathChromatic = _baseChromaticIntensity;

            if (_deathVolume != null)
            {
                _deathVolume.weight = 0f;
                _deathVolume.enabled = false;
            }
        }

        private void DestroyDeathPostProcessVolume()
        {
            if (_deathVolumeProfile != null)
            {
                Destroy(_deathVolumeProfile);
                _deathVolumeProfile = null;
            }
            if (_deathVolumeGo != null)
            {
                Destroy(_deathVolumeGo);
                _deathVolumeGo = null;
            }
            _deathVolume = null;
            _deathColorAdj = null;
            _deathVignette = null;
            _deathChromatic = null;
        }

        // =========================================================================
        // Dual-Render Picture-in-Picture (PiP) Optical Sniper Scope Camera & DOF
        // =========================================================================

        private void EnsurePipScopeCameraAndRenderTexture()
        {
            if (mainCamera == null)
            {
                return;
            }

            if (_scopeRenderTexture == null)
            {
#if UNITY_WEBGL
                // Cap WebGL PiP RT to 512x512 ARGB32 LDR with no MSAA to avoid stalling browser GPUs on dual HDR passes.
                const int rtSize = 512;
                RenderTextureFormat rtFormat = RenderTextureFormat.ARGB32;
                _scopeRtIsHdr = false;
                var desc = new RenderTextureDescriptor(rtSize, rtSize, rtFormat, 24)
                {
                    msaaSamples = 1,
                    useMipMap = false,
                    autoGenerateMips = false,
                    sRGB = true
                };
#else
                TacOpsGraphicsSettings.GetPipScopeConfig(out int presetRtSize, out int desiredMsaa, out _);
                int rtSize = Mathf.Clamp(presetRtSize, 512, PipScopeRenderTextureSize);
                RenderTextureFormat rtFormat;
                if (mainCamera.allowHDR && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR))
                {
                    rtFormat = RenderTextureFormat.DefaultHDR;
                }
                else if (mainCamera.allowHDR && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
                {
                    rtFormat = RenderTextureFormat.ARGBHalf;
                }
                else
                {
                    rtFormat = RenderTextureFormat.ARGB32;
                }
                _scopeRtIsHdr = rtFormat != RenderTextureFormat.ARGB32;

                var desc = new RenderTextureDescriptor(rtSize, rtSize, rtFormat, 24)
                {
                    msaaSamples = desiredMsaa,
                    useMipMap = false,
                    autoGenerateMips = false,
                    sRGB = rtFormat == RenderTextureFormat.ARGB32
                };

                int supportedMsaa = SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc);
                desc.msaaSamples = supportedMsaa >= 1 ? Mathf.Min(desiredMsaa, supportedMsaa) : 1;
#endif

                _scopeRenderTexture = new RenderTexture(desc)
                {
                    name = "RT_SR7_PiPScope",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    anisoLevel = 1
                };
#if UNITY_WEBGL
                _scopeRenderTexture.antiAliasing = 1;
#endif
                _scopeRenderTexture.Create();
            }

            if (_scopeRenderCamera == null)
            {
                Transform existing = mainCamera.transform.Find("ScopeRenderCamera");
                GameObject camGo = existing != null ? existing.gameObject : new GameObject("ScopeRenderCamera");
                camGo.layer = TacOpsLayers.Player;
                camGo.transform.SetParent(mainCamera.transform, false);
                camGo.transform.localPosition = Vector3.zero;
                camGo.transform.localRotation = Quaternion.identity;
                camGo.transform.localScale = Vector3.one;

                if (!camGo.TryGetComponent(out _scopeRenderCamera))
                    _scopeRenderCamera = camGo.AddComponent<Camera>();
                _scopeRenderCamera.enabled = false;
                _scopeRenderCamera.clearFlags = mainCamera.clearFlags;
                _scopeRenderCamera.backgroundColor = mainCamera.backgroundColor;
                _scopeRenderCamera.nearClipPlane = Mathf.Max(0.15f, mainCamera.nearClipPlane);
                _scopeRenderCamera.farClipPlane = Mathf.Max(260f, mainCamera.farClipPlane);
                _scopeRenderCamera.cullingMask = mainCamera.cullingMask & ~(TacOpsLayers.ViewmodelMask | TacOpsLayers.UIMask | TacOpsLayers.PlayerMask);
                _scopeRenderCamera.depth = mainCamera.depth - 2f;
                _scopeRenderCamera.allowHDR = mainCamera.allowHDR && _scopeRtIsHdr;
                _scopeRenderCamera.allowMSAA = _scopeRenderTexture.antiAliasing > 1;
                _scopeRenderCamera.useOcclusionCulling = mainCamera.useOcclusionCulling;
                _scopeRenderCamera.targetTexture = _scopeRenderTexture;
                _scopeRenderCamera.aspect = 1.0f;
                _scopeRenderCamera.fieldOfView = _pipScopeTargetFov;

                if (!camGo.TryGetComponent(out UniversalAdditionalCameraData scopeUacd))
                    scopeUacd = camGo.AddComponent<UniversalAdditionalCameraData>();
                scopeUacd.renderType = CameraRenderType.Base;
                // Raw linear HDR into RT_SR7_PiPScope so ViewmodelCamera's post-process grades lens ONCE
                // (zero double-tonemapping, zero double-vignette, and zero peripheral DOF bleed into the glass!)
                scopeUacd.renderPostProcessing = false;
#if UNITY_WEBGL
                scopeUacd.renderShadows = false;
#else
                TacOpsGraphicsSettings.GetPipScopeConfig(out _, out _, out bool scopeShadows);
                scopeUacd.renderShadows = scopeShadows;
#endif
                scopeUacd.antialiasing = AntialiasingMode.None;
                scopeUacd.requiresColorOption = CameraOverrideOption.UsePipelineSettings;
                scopeUacd.requiresDepthOption = CameraOverrideOption.UsePipelineSettings;
                scopeUacd.volumeLayerMask = TacOpsLayers.DefaultMask;
            }
            else if (_scopeRenderCamera.targetTexture != _scopeRenderTexture)
            {
                _scopeRenderCamera.targetTexture = _scopeRenderTexture;
                _scopeRenderCamera.allowMSAA = _scopeRenderTexture.antiAliasing > 1;
                _scopeRenderCamera.aspect = 1.0f;
            }
        }

        private void HandleGraphicsQualityPresetChanged(int preset)
        {
            _ = preset;
#if !UNITY_WEBGL
            if (_scopeRenderCamera != null && _scopeRenderCamera.TryGetComponent<UniversalAdditionalCameraData>(out UniversalAdditionalCameraData scopeUacd))
            {
                TacOpsGraphicsSettings.GetPipScopeConfig(out _, out _, out bool scopeShadows);
                scopeUacd.renderShadows = scopeShadows;
            }

            if (_scopeRenderTexture != null)
            {
                TacOpsGraphicsSettings.GetPipScopeConfig(out int desiredSize, out int desiredMsaa, out _);
                int clampedSize = Mathf.Clamp(desiredSize, 512, PipScopeRenderTextureSize);
                if (_scopeRenderTexture.width != clampedSize || _scopeRenderTexture.antiAliasing != Mathf.Max(1, desiredMsaa))
                {
                    if (_scopeRenderCamera != null)
                    {
                        _scopeRenderCamera.targetTexture = null;
                    }
                    _scopeRenderTexture.Release();
                    Destroy(_scopeRenderTexture);
                    _scopeRenderTexture = null;
                    if (_pipScopeRequestedActive)
                    {
                        EnsurePipScopeCameraAndRenderTexture();
                    }
                }
            }
#endif
        }

        private void EnsureScopePeripheralDofVolume()
        {
            if (mainCamera != null && !_mainCameraDofLayerWired)
            {
                _mainCameraDofLayerWired = true;
                if (mainCamera.TryGetComponent<UniversalAdditionalCameraData>(out UniversalAdditionalCameraData mainUacd))
                {
                    mainUacd.volumeLayerMask |= TacOpsLayers.PlayerMask;
                }
                if (viewmodelCamera != null
                    && viewmodelCamera.TryGetComponent<UniversalAdditionalCameraData>(out UniversalAdditionalCameraData vmUacd))
                {
                    // Guarantee ViewmodelCamera never samples the peripheral DOF layer so the 3D scope housing,
                    // white turret markings, green bubble level, and magnified PiP lens stay 100% tack-sharp.
                    vmUacd.volumeLayerMask &= ~TacOpsLayers.PlayerMask;
                }
            }

            if (_scopeDofVolume != null && _scopeDofVolumeProfile != null && _scopeDofOverride != null)
            {
                return;
            }

            _scopeDofVolumeGo = new GameObject("ScopePeripheralDofVolume");
            _scopeDofVolumeGo.layer = TacOpsLayers.Player;
            _scopeDofVolumeGo.transform.SetParent(transform, false);

            _scopeDofVolume = _scopeDofVolumeGo.AddComponent<Volume>();
            _scopeDofVolume.isGlobal = true;
            _scopeDofVolume.priority = 50f;
            _scopeDofVolume.weight = 0f;
            _scopeDofVolume.enabled = false;

            if (scopeDofProfileAsset != null)
            {
                // Clone the saved TacOps_ScopeDofProfile.asset at runtime so URP never strips GaussianDepthOfField
                // in PC Standalone builds while keeping the serialized project asset untouched on disk.
                _scopeDofVolumeProfile = Instantiate(scopeDofProfileAsset);
                _scopeDofVolumeProfile.name = "TacOps_ScopePeripheralDof_RuntimeProfile";
            }
            else
            {
                _scopeDofVolumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                _scopeDofVolumeProfile.name = "TacOps_ScopePeripheralDof_RuntimeProfile";
            }

            if (!_scopeDofVolumeProfile.TryGet(out _scopeDofOverride) || _scopeDofOverride == null)
            {
                _scopeDofOverride = _scopeDofVolumeProfile.Add<DepthOfField>(true);
            }
            _scopeDofOverride.active = true;
            _scopeDofOverride.mode.overrideState = true;
            _scopeDofOverride.mode.value = DepthOfFieldMode.Gaussian;
            _scopeDofOverride.gaussianStart.overrideState = true;
            _scopeDofOverride.gaussianStart.value = PipScopeDofGaussianStart;
            _scopeDofOverride.gaussianEnd.overrideState = true;
            _scopeDofOverride.gaussianEnd.value = PipScopeDofGaussianEnd;
            _scopeDofOverride.gaussianMaxRadius.overrideState = true;
            _scopeDofOverride.gaussianMaxRadius.value = 0f;
            _scopeDofOverride.highQualitySampling.overrideState = true;
            _scopeDofOverride.highQualitySampling.value = false;

            _scopeDofVolume.sharedProfile = _scopeDofVolumeProfile;
        }

        private void UpdateScopePeripheralDof(float weight)
        {
            float clamped = Mathf.Clamp01(weight);
            if (clamped <= 0.005f)
            {
                if (_scopeDofVolume != null)
                {
                    _scopeDofVolume.weight = 0f;
                    if (_scopeDofVolume.enabled)
                    {
                        _scopeDofVolume.enabled = false;
                    }
                }
                if (_scopeDofOverride != null)
                {
                    _scopeDofOverride.gaussianMaxRadius.value = 0f;
                }
                return;
            }

            EnsureScopePeripheralDofVolume();
            if (_scopeDofVolume != null && _scopeDofOverride != null)
            {
                _scopeDofOverride.gaussianMaxRadius.value = Mathf.Lerp(0.0f, PipScopeDofMaxRadius, clamped);
                _scopeDofVolume.weight = clamped;
                if (!_scopeDofVolume.enabled)
                {
                    _scopeDofVolume.enabled = true;
                }
            }
        }

        private void DisablePipScopeImmediate()
        {
            _pipScopeRequestedActive = false;
            _pipScopeActiveBlend = 0f;
            _pipScopeDofWeight = 0f;
            _pipLensViewportCenter = new Vector2(0.5f, 0.5f);
            _pipLensViewportRadiusY = 0.34f;

            if (_scopeRenderCamera != null && _scopeRenderCamera.enabled)
            {
                _scopeRenderCamera.enabled = false;
            }

            if (_scopeDofVolume != null)
            {
                _scopeDofVolume.weight = 0f;
                if (_scopeDofVolume.enabled)
                {
                    _scopeDofVolume.enabled = false;
                }
            }

            if (_scopeDofOverride != null)
            {
                _scopeDofOverride.gaussianMaxRadius.value = 0f;
            }
        }

        private void DestroyPipScopeResources()
        {
            DisablePipScopeImmediate();

            if (_scopeRenderCamera != null)
            {
                _scopeRenderCamera.targetTexture = null;
                Destroy(_scopeRenderCamera.gameObject);
                _scopeRenderCamera = null;
            }

            if (_scopeRenderTexture != null)
            {
                _scopeRenderTexture.Release();
                Destroy(_scopeRenderTexture);
                _scopeRenderTexture = null;
            }

            if (_scopeDofVolumeProfile != null)
            {
                Destroy(_scopeDofVolumeProfile);
                _scopeDofVolumeProfile = null;
            }

            if (_scopeDofVolumeGo != null)
            {
                Destroy(_scopeDofVolumeGo);
                _scopeDofVolumeGo = null;
            }

            _scopeDofVolume = null;
            _scopeDofOverride = null;
            _pipScopeFovInitialized = false;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}

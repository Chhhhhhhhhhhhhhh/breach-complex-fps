using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.Cinemachine;
using TacOps.Contracts;

namespace TacOps.Player
{
    /// <summary>
    /// 1-frame raw FPS camera rig supporting dynamic FOV, spring-damper camera recoil that yields
    /// cleanly to player mouse counter-pull, explosion trauma shake (Cinemachine + procedural fallback),
    /// landing/damage dips, lean/strafe/slide roll, and pause-safe unscaled micro-hitstop.
    /// </summary>
    [DisallowMultipleComponent]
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
        [SerializeField] private float slideFovBonus = 5.0f;
        [SerializeField] private float fovSmoothSpeed = 20f;
        [SerializeField] private float viewmodelHipFov = 68f;
        [SerializeField] private float viewmodelAdsFov = 63f;
        [SerializeField] private float fovPunchDecaySpeed = 22f;

        [Header("Camera Recoil")]
        [SerializeField] private float maxRecoilPitchDegrees = 14f;
        [SerializeField] private float maxRecoilYawDegrees = 6f;
        [SerializeField] private float recoilRecoveryDelay = 0.055f;

        [Header("Trauma Shake & Impacts")]
        [SerializeField] private float traumaDecayPerSecond = 1.65f;
        [SerializeField] private float maxShakeAngleDegrees = 4.2f;
        [SerializeField] private float maxShakePositionMeters = 0.08f;
        [SerializeField] private float shakeNoiseFrequency = 22f;
        [SerializeField] private float impulseFalloffDistance = 26f;

        [Header("Micro-Hitstop")]
        [SerializeField] private float hitstopTimeScale = 0.08f;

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
        private float _adsTargetFov = 66f;
        private float _adsTargetVmFov = 63f;
        private float _mobilityFovOffset;
        private float _fovPunchCurrent;
        private float _smoothedBaseMainFov = 78f;
        private float _smoothedBaseVmFov = 68f;
        private bool _baseFovInitialized;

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

        public Camera MainCamera => mainCamera;
        public Camera ViewmodelCamera => viewmodelCamera;
        public Transform CameraPitchPivot => cameraPitchPivot;
        public float YawDegrees => _baseYaw;
        public float PitchDegrees => _basePitch;
        public float CurrentAdsBlend => _adsBlend;
        public float BaseHipFov => Mathf.Clamp(_settings.FieldOfView, 70f, 100f);
        public Vector2 CurrentRecoilDegrees => _recoilCurrent;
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
            _shakeSeed = Random.Range(10f, 999f);
            // Upgrade legacy close-in viewmodel FOV defaults serialized in older scenes to sleek tactical eye-relief framing
            if (viewmodelHipFov <= 61f) viewmodelHipFov = 68f;
            if (viewmodelAdsFov <= 55f) viewmodelAdsFov = 63f;
            if (fovSmoothSpeed < 18f) fovSmoothSpeed = 20f;
            _adsTargetVmFov = viewmodelAdsFov;
            EnsureRigDefaults();
            SyncAnglesFromTransforms();
        }

        private void OnEnable()
        {
            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnCameraImpulseRequested += HandleCameraImpulseRequested;
            TacOpsEvents.OnHitstopRequested += HandleHitstopRequested;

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

            CancelHitstopSafely();
            CancelDeathSlowMoSafely();
            ClearDeathPostProcessingImmediate();
        }

        private void OnDestroy()
        {
            CancelHitstopSafely();
            CancelDeathSlowMoSafely();
            ClearDeathPostProcessingImmediate();
            DestroyDeathPostProcessVolume();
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
            UpdateDynamicFov(dt);
            ApplyCameraTransforms();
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
            bool isSliding)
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
                _mobilityFovOffset = slideFovBonus;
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
        /// Updates ADS blend, main world camera zoom FOV, and per-weapon viewmodel camera ADS FOV.
        /// </summary>
        public void SetAdsState(float adsBlend, float weaponAdsFov, float weaponVmAdsFov)
        {
            _adsBlend = Mathf.Clamp01(adsBlend);
            _adsTargetFov = Mathf.Clamp(weaponAdsFov, 22f, 85f);
            _adsTargetVmFov = Mathf.Clamp(weaponVmAdsFov > 10f ? weaponVmAdsFov : viewmodelAdsFov, 46f, 78f);
        }

        /// <summary>
        /// Adds spring-damper camera recoil kick (positive pitch kicks upward; yaw kicks right/left).
        /// </summary>
        public void AddRecoil(float pitchKickDeg, float yawKickDeg, float snappiness, float recoverySpeed)
        {
            _recoilSnappiness = Mathf.Max(2f, snappiness);
            _recoilRecoverySpeed = Mathf.Max(1f, recoverySpeed);
            _recoilRecoveryHoldTimer = recoilRecoveryDelay;

            _recoilTarget.x = Mathf.Clamp(_recoilTarget.x + pitchKickDeg, -4f, maxRecoilPitchDegrees);
            _recoilTarget.y = Mathf.Clamp(_recoilTarget.y + yawKickDeg, -maxRecoilYawDegrees, maxRecoilYawDegrees);
        }

        /// <summary>
        /// Applies per-shot instantaneous Micro-FOV Punch (+0.85 deg M4A1, +0.55 deg MP7, +1.25 deg M1911;
        /// cleanly halved during ADS) plus crisp high-stiffness camera pitch/roll/Z micro-shake on cameraEffectsHolder.
        /// Never mutates _baseYaw or _basePitch aim orientation.
        /// </summary>
        public void AddFiringPunch(WeaponId weaponId, float adsBlend)
        {
            float clampedAds = Mathf.Clamp01(adsBlend);
            float adsScale = Mathf.Lerp(1f, 0.50f, clampedAds);

            float baseFovKick;
            float pitchKick;
            float rollKick;
            float yawKick;
            float zJolt;

            switch (weaponId)
            {
                case WeaponId.MP7:
                    baseFovKick = microFovPunchMP7;
                    pitchKick = 0.28f;
                    rollKick = 0.44f;
                    yawKick = 0.16f;
                    zJolt = 0.0055f;
                    break;
                case WeaponId.M1911:
                    baseFovKick = microFovPunchM1911;
                    pitchKick = 0.62f;
                    rollKick = 0.72f;
                    yawKick = 0.22f;
                    zJolt = 0.0105f;
                    break;
                case WeaponId.HC50:
                    baseFovKick = 2.05f;
                    pitchKick = 1.15f;
                    rollKick = 1.15f;
                    yawKick = 0.34f;
                    zJolt = 0.0165f;
                    break;
                case WeaponId.M870:
                    baseFovKick = 1.95f;
                    pitchKick = 1.10f;
                    rollKick = 1.20f;
                    yawKick = 0.36f;
                    zJolt = 0.0170f;
                    break;
                case WeaponId.KR76:
                    baseFovKick = 1.18f;
                    pitchKick = 0.62f;
                    rollKick = 0.78f;
                    yawKick = 0.26f;
                    zJolt = 0.0110f;
                    break;
                case WeaponId.MG55:
                    baseFovKick = 1.05f;
                    pitchKick = 0.56f;
                    rollKick = 0.86f;
                    yawKick = 0.30f;
                    zJolt = 0.0100f;
                    break;
                case WeaponId.SR7:
                    baseFovKick = 2.15f;
                    pitchKick = 1.05f;
                    rollKick = 0.95f;
                    yawKick = 0.28f;
                    zJolt = 0.0180f;
                    break;
                case WeaponId.M4A1:
                default:
                    baseFovKick = microFovPunchM4A1;
                    pitchKick = 0.44f;
                    rollKick = 0.58f;
                    yawKick = 0.19f;
                    zJolt = 0.0080f;
                    break;
            }

            // Preserve crisp fresh transient on every shot in full-auto without saturating flat
            float shotFov = baseFovKick * adsScale;
            _fovPunchCurrent = Mathf.Clamp(_fovPunchCurrent * 0.42f + shotFov, -4.5f, 4.5f);

            // Alternating-biased random micro roll creates authentic chamber combustion vibration
            _fireRollSign = -_fireRollSign;
            float rollJitter = _fireRollSign * Random.Range(0.75f, 1.25f) * rollKick * adsScale;
            float pitchSnap = -pitchKick * adsScale;
            float yawJitter = Random.Range(-yawKick, yawKick) * adsScale;

            _fireShakeEuler.x = Mathf.Clamp(_fireShakeEuler.x + pitchSnap * 0.35f, -2.8f, 2.2f);
            _fireShakeEuler.z = Mathf.Clamp(_fireShakeEuler.z + rollJitter * 0.35f, -2.4f, 2.4f);

            _fireShakeVel.x = Mathf.Clamp(_fireShakeVel.x + pitchSnap * 24f, -48f, 42f);
            _fireShakeVel.y = Mathf.Clamp(_fireShakeVel.y + yawJitter * 22f, -24f, 24f);
            _fireShakeVel.z = Mathf.Clamp(_fireShakeVel.z + rollJitter * 26f, -52f, 52f);

            _fireShakePosZ = Mathf.Clamp(_fireShakePosZ - zJolt * 0.35f * adsScale, -0.024f, 0.010f);
            _fireShakePosZVel = Mathf.Clamp(_fireShakePosZVel - zJolt * 24f * adsScale, -0.55f, 0.35f);
        }

        /// <summary>
        /// Delivers a crisp physical Kill-Confirm Camera Micro-Thump (FOV punch + tight pitch/roll/Z thump)
        /// so every elimination carries unmistakable kinetic weight without disturbing ADS aim.
        /// </summary>
        public void AddKillConfirmPunch(bool isHeadshot)
        {
            if (_currentGameState != GameState.Playing)
            {
                return;
            }

            float adsScale = Mathf.Lerp(1f, 0.56f, _adsBlend);
            float fovBoost = (isHeadshot ? 1.95f : 1.15f) * adsScale;
            _fovPunchCurrent = Mathf.Clamp(Mathf.Max(_fovPunchCurrent * 0.5f + fovBoost, fovBoost), -5.0f, 5.0f);

            float rollDir = Random.value > 0.5f ? 1f : -1f;
            float thumpPitch = (isHeadshot ? 18f : 11f) * adsScale;
            float thumpRoll = rollDir * (isHeadshot ? 16f : 9.5f) * adsScale;
            float thumpZ = -(isHeadshot ? 0.24f : 0.15f) * adsScale;

            _fireShakeVel.x = Mathf.Clamp(_fireShakeVel.x + thumpPitch, -55f, 55f);
            _fireShakeVel.z = Mathf.Clamp(_fireShakeVel.z + thumpRoll, -55f, 55f);
            _fireShakePosZVel = Mathf.Clamp(_fireShakePosZVel + thumpZ, -0.65f, 0.35f);

            AddTrauma((isHeadshot ? 0.12f : 0.065f) * adsScale);
        }

        /// <summary>
        /// Triggers a damped downward camera dip proportional to fall impact speed.
        /// </summary>
        public void TriggerLandingDip(float fallSpeedMetersPerSec)
        {
            float normalized = Mathf.Clamp01((fallSpeedMetersPerSec - 2.2f) / 10f);
            if (normalized <= 0.01f)
            {
                return;
            }

            _landingDipVel -= Mathf.Lerp(0.85f, 3.1f, normalized);
            AddTrauma(normalized * 0.16f);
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
            _mobilityFovOffset = 0f;
            _headbobLocalOffset = Vector3.zero;
            _landingDipPos = 0f;
            _landingDipVel = 0f;
            _fireShakeEuler = Vector3.zero;
            _fireShakeVel = Vector3.zero;
            _fireShakePosZ = 0f;
            _fireShakePosZVel = 0f;
            _damagePunchRot = Vector3.zero;
            _damagePunchVel = Vector3.zero;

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
            if (_currentGameState == GameState.Playing)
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
            _fireShakeEuler = Vector3.zero;
            _fireShakeVel = Vector3.zero;
            _fireShakePosZ = 0f;
            _fireShakePosZVel = 0f;
            _fovPunchCurrent = 0f;
            _baseFovInitialized = false;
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

        private void UpdateLookAndRecoil(float dt)
        {
            Vector2 rawLook = playerInput != null ? playerInput.Look : Vector2.zero;
            float sens = Mathf.Clamp(_settings.MouseSensitivity, 0.1f, 5f);
            float hipFov = Mathf.Clamp(_settings.FieldOfView, 70f, 100f);
            float zoomRatio = Mathf.Clamp(_adsTargetFov / Mathf.Max(45f, hipFov), 0.32f, 1.0f);
            float effectiveAdsMult = Mathf.Clamp(_settings.AdsSensitivityMultiplier, 0.15f, 1.5f) * Mathf.Lerp(1f, zoomRatio, zoomRatio < 0.70f ? 0.75f : 0.25f);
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

            // Counter-pull recoil yield:
            // Pulling mouse downward while recoil pitch is elevated absorbs recoilTarget first,
            // so auto-recovery NEVER snaps the crosshair below where the player pulled.
            if (deltaPitchUp < 0f && _recoilTarget.x > 0.001f)
            {
                float pullDown = -deltaPitchUp;
                float absorbed = Mathf.Min(pullDown, _recoilTarget.x);
                _recoilTarget.x -= absorbed;
                _recoilCurrent.x = Mathf.Max(0f, _recoilCurrent.x - absorbed * 0.65f);
                deltaPitchUp += absorbed;
            }

            // Same horizontal yield when player actively steers opposite to yaw recoil kick
            if (Mathf.Sign(deltaYaw) != Mathf.Sign(_recoilTarget.y) && Mathf.Abs(_recoilTarget.y) > 0.001f && Mathf.Abs(deltaYaw) > 0.0001f)
            {
                float absorbedYaw = Mathf.Min(Mathf.Abs(deltaYaw), Mathf.Abs(_recoilTarget.y));
                _recoilTarget.y -= Mathf.Sign(_recoilTarget.y) * absorbedYaw;
                deltaYaw -= Mathf.Sign(deltaYaw) * absorbedYaw;
            }

            _baseYaw += deltaYaw;
            if (_baseYaw >= 360f || _baseYaw <= -360f)
            {
                _baseYaw = Mathf.Repeat(_baseYaw, 360f);
            }

            // Positive pitchUp reduces Unity X Euler rotation (looking up is negative X)
            _basePitch = Mathf.Clamp(_basePitch - deltaPitchUp, minPitchDegrees, maxPitchDegrees);

            // Auto-recover recoil target after brief shot hold window
            if (_recoilRecoveryHoldTimer > 0f)
            {
                _recoilRecoveryHoldTimer -= dt;
            }
            else
            {
                float recLerp = 1f - Mathf.Exp(-_recoilRecoverySpeed * dt);
                _recoilTarget = Vector2.Lerp(_recoilTarget, Vector2.zero, recLerp);
                if (_recoilTarget.sqrMagnitude < 0.00001f)
                {
                    _recoilTarget = Vector2.zero;
                }
            }

            float snapLerp = 1f - Mathf.Exp(-_recoilSnappiness * dt);
            _recoilCurrent = Vector2.Lerp(_recoilCurrent, _recoilTarget, snapLerp);
        }

        private void UpdatePoseSprings(float dt)
        {
            float poseLerp = 1f - Mathf.Exp(-14f * dt);
            _currentEyeHeight = Mathf.Lerp(_currentEyeHeight, _targetEyeHeight, poseLerp);
            _currentLeanOffsetX = Mathf.Lerp(_currentLeanOffsetX, _targetLeanOffsetX, poseLerp);
            _currentRollDegrees = Mathf.Lerp(_currentRollDegrees, _targetRollDegrees, 1f - Mathf.Exp(-12f * dt));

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
        }

        private void UpdateDynamicFov(float dt)
        {
            // Fast crisp ~0.085s spring-back for per-shot micro-FOV punch & kill-confirm thump
            float punchDecay = Mathf.Max(fovPunchDecaySpeed, microFovPunchSnapReturnSpeed);
            if (Mathf.Abs(_fovPunchCurrent) > 0.001f)
            {
                _fovPunchCurrent = Mathf.Lerp(_fovPunchCurrent, 0f, 1f - Mathf.Exp(-punchDecay * dt));
            }
            else
            {
                _fovPunchCurrent = 0f;
            }

            float hipFov = Mathf.Clamp(_settings.FieldOfView, 70f, 100f);
            float mobilityAdd = _mobilityFovOffset * (1f - _adsBlend);
            float targetBaseMainFov = Mathf.Lerp(hipFov + mobilityAdd, _adsTargetFov, _adsBlend);
            float targetBaseVmFov = Mathf.Lerp(viewmodelHipFov, _adsTargetVmFov, _adsBlend);

            if (!_baseFovInitialized)
            {
                _smoothedBaseMainFov = mainCamera != null ? mainCamera.fieldOfView : targetBaseMainFov;
                _smoothedBaseVmFov = viewmodelCamera != null ? viewmodelCamera.fieldOfView : targetBaseVmFov;
                _baseFovInitialized = true;
            }

            float smooth = 1f - Mathf.Exp(-fovSmoothSpeed * dt);
            _smoothedBaseMainFov = Mathf.Lerp(_smoothedBaseMainFov, targetBaseMainFov, smooth);
            _smoothedBaseVmFov = Mathf.Lerp(_smoothedBaseVmFov, targetBaseVmFov, smooth);

            // Apply _fovPunchCurrent DIRECTLY on top of smoothed base FOV so every trigger pull snaps instantaneously!
            if (mainCamera != null)
            {
                mainCamera.fieldOfView = Mathf.Clamp(_smoothedBaseMainFov + _fovPunchCurrent, 20f, 112f);
            }

            if (viewmodelCamera != null)
            {
                viewmodelCamera.fieldOfView = Mathf.Clamp(_smoothedBaseVmFov + _fovPunchCurrent * 0.40f, 42f, 80f);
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

                shakeEuler = new Vector3(nx, ny, nz * 1.25f) * (maxShakeAngleDegrees * shakePower);
                shakePos = new Vector3(nx * 0.6f, ny * 0.8f, 0f) * (maxShakePositionMeters * shakePower);
            }

            if (playerYawRoot != null)
            {
                playerYawRoot.rotation = Quaternion.Euler(0f, _baseYaw + _recoilCurrent.y, 0f);
            }

            float finalPitch = Mathf.Clamp(_basePitch - _recoilCurrent.x, minPitchDegrees, maxPitchDegrees);
            _lastAppliedPitch = finalPitch;
            _lastAppliedRoll = _currentRollDegrees;
            _lastEffectsBaseEuler = shakeEuler + _damagePunchRot + _fireShakeEuler;
            Vector3 totalEffectsPos = _headbobLocalOffset + shakePos + new Vector3(0f, 0f, _fireShakePosZ);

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
                        _currentRollDegrees + _lastEffectsBaseEuler.z + _reloadCameraOffsetEuler.z);
                }
                else
                {
                    cameraPitchPivot.localPosition = pivotLocalPos;
                    cameraPitchPivot.localRotation = Quaternion.Euler(finalPitch, 0f, _currentRollDegrees);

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

            if (cinemachineImpulseSource != null && scaledTrauma > 0.02f)
            {
                Vector3 velocity = Vector3.down * Mathf.Clamp(scaledTrauma * 1.35f, 0.1f, 2f);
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

            if (durationSeconds <= 0.001f)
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
                if (v == null || v == _deathVolume || !v.isActiveAndEnabled || !v.isGlobal)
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

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}

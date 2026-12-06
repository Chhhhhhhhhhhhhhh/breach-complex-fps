using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using TacOps.AI;
using TacOps.Audio;
using TacOps.Contracts;
using TacOps.Destruction;
using TacOps.Player;
using TacOps.UI;
using TacOps.VFX;

namespace TacOps.Weapons
{
    /// <summary>
    /// Tactical FPS weapon controller and combat state machine supporting the full 8-gun arsenal:
    /// [1] P45 Pistol (Starter), [2] HC-50 Hand Cannon, [3] PDW-7 SMG, [4] B12 Breacher Shotgun,
    /// [5] VX-4 5.56 Assault Rifle (Micro Red Dot), [6] KR-76 7.62 Heavy AR,
    /// [7] MG-55 Squad LMG, [8] SR-7 Precision Sniper (Magnified Optical Scope),
    /// plus cookable Frag Grenades (G), quick Melee Bash (V), [X] Quick-Switch, and B Fire-Mode Toggle.
    /// Features ultra-snappy Sprint-to-Fire, semi-auto trigger buffering, drift-free auto cadence,
    /// high-velocity weapon-calibrated tracers, and live Economy vs Full-Arsenal mode switching.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsWeaponController : MonoBehaviour
    {
        public static TacOpsWeaponController Instance { get; private set; }
        [Header("Scene Wiring")]
        [SerializeField] private TacOpsPlayerInput playerInput;
        [SerializeField] private TacOpsPlayerMotor playerMotor;
        [SerializeField] private TacOpsCameraRig cameraRig;
        [SerializeField] private ProceduralWeaponRig weaponRig;
        [SerializeField] private TacOpsTacticalLaser tacticalLaser;
        [SerializeField] private Transform aimOrigin;

        [Header("Weapon Data Assets (Auto-Fallback to Presets if Null)")]
        [SerializeField] private WeaponDataSO m4a1Data;
        [SerializeField] private WeaponDataSO mp7Data;
        [SerializeField] private WeaponDataSO m1911Data;
        [SerializeField] private WeaponDataSO m870Data;
        [SerializeField] private WeaponDataSO hc50Data;
        [SerializeField] private WeaponDataSO kr76Data;
        [SerializeField] private WeaponDataSO mg55Data;
        [SerializeField] private WeaponDataSO sr7Data;

        [Header("Optional Pre-Instantiated Viewmodels (Else Spawned from WeaponDataSO.ViewmodelPrefab)")]
        [SerializeField] private GameObject m4a1ViewmodelInstance;
        [SerializeField] private GameObject mp7ViewmodelInstance;
        [SerializeField] private GameObject m1911ViewmodelInstance;
        [SerializeField] private GameObject m870ViewmodelInstance;
        [SerializeField] private GameObject hc50ViewmodelInstance;
        [SerializeField] private GameObject kr76ViewmodelInstance;
        [SerializeField] private GameObject mg55ViewmodelInstance;
        [SerializeField] private GameObject sr7ViewmodelInstance;

        [Header("Frag Grenade (G)")]
        [SerializeField] private GameObject fragGrenadePrefab;
        [SerializeField] private int startingFrags = 2;
        [SerializeField] private int maxFrags = 3;
        [SerializeField] private float fragFuseSeconds = 4.0f;
        [SerializeField] private float fragThrowSpeed = 17.5f;
        [SerializeField] private float fragThrowUpwardBoost = 3.2f;
        [SerializeField] private float fragThrowRecoverySeconds = 0.28f;

        [Header("Quick Melee Bash (V)")]
        [SerializeField] private float meleeDamage = 65f;
        [SerializeField] private float meleeRange = 2.2f;
        [SerializeField] private float meleeSphereRadius = 0.42f;
        [SerializeField] private float meleeDuration = 0.42f;
        [SerializeField] private float meleeHitTimeNormalized = 0.34f;
        [SerializeField] private float meleeCooldown = 0.58f;
        [SerializeField] private float meleeLungeSpeed = 7.4f;

        [Header("Auto-Reload")]
        [SerializeField, Min(0f)] private float emptyAutoReloadDelaySeconds = 0.22f;

        [Header("Headshot Kill Hitstop (0 = zero input freeze; uses spring FOV pulse)")]
        [SerializeField] private float headshotKillHitstopSeconds = 0.0f;
        [SerializeField] private float headshotKillFovPunchDegrees = -2.15f;

        private sealed class RuntimeWeaponSlot
        {
            public WeaponDataSO Data;
            public GameObject ViewmodelInstance;
            public int AmmoInMag;
            public int ReserveAmmo;
            public FireMode CurrentFireMode;
            public bool Unlocked;
        }

        private readonly RuntimeWeaponSlot _pistolSlot = new RuntimeWeaponSlot();
        private readonly RuntimeWeaponSlot _hc50Slot = new RuntimeWeaponSlot();
        private readonly RuntimeWeaponSlot _smgSlot = new RuntimeWeaponSlot();
        private readonly RuntimeWeaponSlot _shotgunSlot = new RuntimeWeaponSlot();
        private readonly RuntimeWeaponSlot _carbineSlot = new RuntimeWeaponSlot();
        private readonly RuntimeWeaponSlot _kr76Slot = new RuntimeWeaponSlot();
        private readonly RuntimeWeaponSlot _mg55Slot = new RuntimeWeaponSlot();
        private readonly RuntimeWeaponSlot _sr7Slot = new RuntimeWeaponSlot();
        private RuntimeWeaponSlot[] _allSlots;
        private RuntimeWeaponSlot _activeSlot;
        private RuntimeWeaponSlot _lastUsedSlot;
        private RuntimeWeaponSlot _pendingSwapSlot;
        private int _suppressFireUntilFrame = -10;

        private readonly RaycastHit[] _ballisticHitBuffer = new RaycastHit[24];
        private readonly HashSet<EntityId> _rayStruckEnemiesScratch = new HashSet<EntityId>();
        private TacOpsPhysicsGrabAndKick _physicsGrabAndKick;
        private bool _wasHoldingProp;
        private float _pendingPumpRackTimer;
        private float _lastPumpRackSfxTime = -10f;
        private float _lastShellInsertSfxTime = -10f;
        private int _shotgunReloadShellCuesPlayed;
        private int _lastShotgunStaggerFrame = -10;

        private LoadoutSelection _activeLoadout = LoadoutSelection.Default;
        private GameState _currentGameState = GameState.Playing;

        // Combat timers & state
        private float _nextFireTime;
        private float _sprintOutTimer;
        private float _fireBufferTimer;
        private int _burstShotIndex;
        private float _lastShotTime = -10f;
        private float _bloomSpreadDegrees;
        private float _currentSpreadDegrees;

        // ADS & Magnified Optical Sniper Scope state
        private bool _isAiming;
        private bool _wasAiming;
        private bool _sr7HighZoomActive;
        private bool _isScopeOverlayActive;
        private float _scopeOverlayAlpha;
        private float _scopeBreathStamina = 1f;
        private float _scopeBreathRegenDelayTimer;
        private bool _scopeBreathExhausted;
        private bool _isHoldingBreath;

        // Equip / Swap state
        private bool _isSwapping;
        private float _swapTimer;
        private float _swapHalfDuration;
        private bool _swapMidpointReached;

        // Reload & Auto-Reload state
        private bool _isReloading;
        private bool _isEmptyReload;
        private float _reloadTimer;
        private float _reloadDuration;
        private bool _reloadAmmoCommitted;
        private bool _playedMagOutSfx;
        private bool _playedMagInSfx;
        private bool _playedBoltRackSfx;
        private bool _autoReloadEnabled = true;
        private bool _autoReloadPending;
        private float _autoReloadTimer;

        // Melee state
        private bool _isMeleeActive;
        private float _meleeTimer;
        private bool _meleeHitEvaluated;
        private float _meleeCooldownTimer;

        // Grenade state
        private int _fragCount;
        private bool _isCookingGrenade;
        private bool _isThrowingGrenade;
        private float _grenadeFuseRemaining;
        private float _grenadeThrowTimer;

        // Rapid consecutive kill tracking fallback (synchronized with HUD 5.0s multi-kill window)
        private const float MultiKillWindowSeconds = 5.0f;
        private int _localMultiKillCount;
        private float _lastPlayerKillUnscaledTime = -99f;

        // Resupply deduplication
        private int _lastDirectRefillFrame = -1;

        // Created runtime preset SOs tracked for clean disposal
        private WeaponDataSO _runtimeM4A1;
        private WeaponDataSO _runtimeMP7;
        private WeaponDataSO _runtimeM1911;
        private WeaponDataSO _runtimeM870;
        private WeaponDataSO _runtimeHC50;
        private WeaponDataSO _runtimeKR76;
        private WeaponDataSO _runtimeMG55;
        private WeaponDataSO _runtimeSR7;

        public WeaponId ActiveWeaponId => _activeSlot?.Data != null ? _activeSlot.Data.WeaponId : WeaponId.None;
        public WeaponDataSO ActiveWeaponData => _activeSlot?.Data;
        public int FragCount => _fragCount;
        public bool IsAiming => _isAiming;
        public bool IsScopeOverlayActive => _isScopeOverlayActive;
        public float ScopeOverlayAlpha => _scopeOverlayAlpha;
        public float ActiveScopeZoomFactor => _activeSlot?.Data != null && (_activeSlot.Data.OpticType == OpticType.MagnifiedScope || _activeSlot.Data.WeaponId == WeaponId.SR7)
            ? (_sr7HighZoomActive ? 8.0f : 4.0f)
            : (_activeSlot?.Data != null ? _activeSlot.Data.OpticZoomFactor : 1f);
        public bool IsSniperHighZoom => _sr7HighZoomActive;
        public bool IsHoldingBreath => _isHoldingBreath;
        public float BreathStaminaNormalized => _scopeBreathStamina;
        public bool IsBreathExhausted => _scopeBreathExhausted;
        public bool IsReloading => _isReloading;
        public bool IsSwapping => _isSwapping;
        public bool IsMeleeActive => _isMeleeActive;
        public bool IsGrenadeActive => _isCookingGrenade || _isThrowingGrenade;
        public bool IsLaserEnabled => tacticalLaser != null && tacticalLaser.IsLaserEnabled;
        public TacOpsTacticalLaser TacticalLaser => tacticalLaser;
        public float CurrentSpreadDegrees => _currentSpreadDegrees;

        public bool HasCarbine => _carbineSlot.Unlocked;
        public bool HasSmg => _smgSlot.Unlocked;
        public bool HasShotgun => _shotgunSlot.Unlocked;
        public bool HasPistol => _pistolSlot.Unlocked;
        public bool HasHc50 => _hc50Slot.Unlocked;
        public bool HasKr76 => _kr76Slot.Unlocked;
        public bool HasMg55 => _mg55Slot.Unlocked;
        public bool HasSr7 => _sr7Slot.Unlocked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        public void SuppressFireForFrames(int frames = 2)
        {
            _suppressFireUntilFrame = Mathf.Max(_suppressFireUntilFrame, Time.frameCount + Mathf.Max(1, frames));
            _fireBufferTimer = 0f;
        }

        public int GetOwnedWeaponMask()
        {
            int mask = 0;
            if (_allSlots == null)
            {
                return mask;
            }

            for (int i = 0; i < _allSlots.Length; i++)
            {
                RuntimeWeaponSlot slot = _allSlots[i];
                if (slot != null && slot.Unlocked && slot.Data != null && slot.Data.WeaponId != WeaponId.None)
                {
                    mask |= 1 << (int)slot.Data.WeaponId;
                }
            }
            return mask;
        }

        public bool HasWeapon(WeaponId weaponId)
        {
            RuntimeWeaponSlot slot = GetSlotForWeaponId(weaponId);
            return slot != null && slot.Unlocked;
        }

        public bool UnlockAndEquipWeapon(WeaponId weaponId)
        {
            EnsureWeaponDataDefaults();
            RuntimeWeaponSlot slot = GetSlotForWeaponId(weaponId);
            if (slot == null)
            {
                return false;
            }

            if (slot.Data == null)
            {
                WeaponDataSO data = GetWeaponDataForId(weaponId);
                SetupSlot(slot, data, GetOrCreateViewmodel(data), resetAmmo: true);
            }

            if (slot.Unlocked)
            {
                return false;
            }

            slot.Unlocked = true;
            if (slot.Data != null)
            {
                slot.AmmoInMag = slot.Data.MagazineSize;
                slot.ReserveAmmo = slot.Data.MaxReserveAmmo;
            }

            CancelPendingAutoReload();
            if (_isReloading)
            {
                CancelReload();
            }
            ClearSniperScopeState(resetZoom: true);

            EquipSlotImmediate(slot);
            PlayWeaponEquipSfx(slot.Data, 0.85f);
            PublishWeaponHud();
            return true;
        }

        /// <summary>
        /// Immediately equips an already-unlocked weapon (used by Armory Shop [2]-[8] quick-buy/equip hotkeys).
        /// </summary>
        public bool TryEquipOwnedWeapon(WeaponId weaponId)
        {
            EnsureWeaponDataDefaults();
            RuntimeWeaponSlot slot = GetSlotForWeaponId(weaponId);
            if (slot == null || !slot.Unlocked)
            {
                return false;
            }
            if (slot == _activeSlot && slot.Data != null)
            {
                return true;
            }
            if (slot.Data == null)
            {
                WeaponDataSO data = GetWeaponDataForId(weaponId);
                SetupSlot(slot, data, GetOrCreateViewmodel(data), resetAmmo: false);
            }

            CancelPendingAutoReload();
            if (_isReloading)
            {
                CancelReload();
            }
            weaponRig?.CancelInspect(instant: true);
            ClearSniperScopeState(resetZoom: true);
            EquipSlotImmediate(slot);
            PlayWeaponEquipSfx(slot.Data, 0.80f);
            PublishWeaponHud();
            return true;
        }

        /// <summary>
        /// Unlocks all 8 arsenal weapons with full ammo immediately (used by Full Arsenal mode).
        /// </summary>
        public void UnlockAllArsenalWeapons(bool equipPrimaryIfStarter = true)
        {
            EnsureWeaponDataDefaults();
            EnsureSlotArray();

            for (int i = 0; i < _allSlots.Length; i++)
            {
                RuntimeWeaponSlot slot = _allSlots[i];
                WeaponId id = TacOpsWeaponPresets.ArsenalSlotOrder[i];
                if (slot.Data == null)
                {
                    WeaponDataSO data = GetWeaponDataForId(id);
                    SetupSlot(slot, data, GetOrCreateViewmodel(data), resetAmmo: true);
                }

                if (!slot.Unlocked && slot.Data != null)
                {
                    slot.Unlocked = true;
                    slot.AmmoInMag = slot.Data.MagazineSize;
                    slot.ReserveAmmo = slot.Data.MaxReserveAmmo;
                }
            }

            if (equipPrimaryIfStarter && (_activeSlot == null || _activeSlot == _pistolSlot) && _carbineSlot.Data != null)
            {
                CancelPendingAutoReload();
                if (_isReloading) CancelReload();
                _lastUsedSlot = _pistolSlot;
                EquipSlotImmediate(_carbineSlot);
                PlayWeaponEquipSfx(_carbineSlot.Data, 0.85f);
            }

            PublishWeaponHud();
        }

        public bool NeedsAmmoOrGrenadeRefill()
        {
            if (_fragCount < maxFrags)
            {
                return true;
            }

            if (_allSlots != null)
            {
                for (int i = 0; i < _allSlots.Length; i++)
                {
                    RuntimeWeaponSlot slot = _allSlots[i];
                    if (slot != null && slot.Unlocked && slot.Data != null)
                    {
                        if (slot.AmmoInMag < slot.Data.MagazineSize || slot.ReserveAmmo < slot.Data.MaxReserveAmmo)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        public void EnsureMinimumRespawnAmmo()
        {
            if (_pistolSlot.Data != null && _pistolSlot.Unlocked)
            {
                if (_pistolSlot.AmmoInMag < _pistolSlot.Data.MagazineSize)
                {
                    _pistolSlot.AmmoInMag = _pistolSlot.Data.MagazineSize;
                }
                int minPistolReserve = Mathf.Min(_pistolSlot.Data.MaxReserveAmmo, 36);
                if (_pistolSlot.ReserveAmmo < minPistolReserve)
                {
                    _pistolSlot.ReserveAmmo = minPistolReserve;
                }
            }

            if (_activeSlot != null && _activeSlot.Data != null && _activeSlot.AmmoInMag <= 0 && _activeSlot.ReserveAmmo > 0)
            {
                int load = Mathf.Min(_activeSlot.Data.MagazineSize, _activeSlot.ReserveAmmo);
                _activeSlot.AmmoInMag = load;
                _activeSlot.ReserveAmmo -= load;
            }

            CancelPendingAutoReload();
            if (_isReloading)
            {
                CancelReload();
            }
            ClearSniperScopeState(resetZoom: true);
            _isAiming = false;
            _isCookingGrenade = false;
            _isThrowingGrenade = false;
            _isMeleeActive = false;
            ClearSniperScopeState(resetZoom: true);
            UpdateSlideLockVisual();
            PublishWeaponHud();
        }

        private void EnsureSlotArray()
        {
            if (_allSlots == null || _allSlots.Length != 8)
            {
                _allSlots = new[]
                {
                    _pistolSlot,  // [1] P45
                    _hc50Slot,    // [2] HC-50
                    _smgSlot,     // [3] PDW-7
                    _shotgunSlot, // [4] B12
                    _carbineSlot, // [5] VX-4 (Micro Red Dot)
                    _kr76Slot,    // [6] KR-76
                    _mg55Slot,    // [7] MG-55
                    _sr7Slot      // [8] SR-7 (2.6x Scope)
                };
            }
        }

        private RuntimeWeaponSlot GetSlotForWeaponId(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return _pistolSlot;
                case WeaponId.HC50:  return _hc50Slot;
                case WeaponId.MP7:   return _smgSlot;
                case WeaponId.M870:  return _shotgunSlot;
                case WeaponId.M4A1:  return _carbineSlot;
                case WeaponId.KR76:  return _kr76Slot;
                case WeaponId.MG55:  return _mg55Slot;
                case WeaponId.SR7:   return _sr7Slot;
                default:             return null;
            }
        }

        private WeaponDataSO GetWeaponDataForId(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return m1911Data;
                case WeaponId.HC50:  return hc50Data;
                case WeaponId.MP7:   return mp7Data;
                case WeaponId.M870:  return m870Data;
                case WeaponId.M4A1:  return m4a1Data;
                case WeaponId.KR76:  return kr76Data;
                case WeaponId.MG55:  return mg55Data;
                case WeaponId.SR7:   return sr7Data;
                default:             return null;
            }
        }

        public void SetTacticalLaser(TacOpsTacticalLaser laser)
        {
            if (laser != null)
            {
                tacticalLaser = laser;
            }
        }

        public void ConfigureReferences(
            TacOpsPlayerInput input,
            TacOpsPlayerMotor motor,
            TacOpsCameraRig rig,
            ProceduralWeaponRig procRig,
            Transform aimTransform)
        {
            playerInput = input;
            playerMotor = motor;
            cameraRig = rig;
            weaponRig = procRig;
            aimOrigin = aimTransform;

            if (weaponRig != null)
            {
                weaponRig.SetCameraRig(cameraRig);
                weaponRig.SetWeaponController(this);
            }
        }

        public void SetWeaponDataAssets(WeaponDataSO m4a1, WeaponDataSO mp7, WeaponDataSO m1911, GameObject fragPrefab = null)
        {
            if (m4a1 != null) m4a1Data = m4a1;
            if (mp7 != null) mp7Data = mp7;
            if (m1911 != null) m1911Data = m1911;
            if (fragPrefab != null) fragGrenadePrefab = fragPrefab;
        }

        public void SetBreacherWeaponData(WeaponDataSO m870, GameObject m870Viewmodel = null)
        {
            if (m870 != null) m870Data = m870;
            if (m870Viewmodel != null) m870ViewmodelInstance = m870Viewmodel;
        }

        public void SetExtendedArsenalAssets(
            WeaponDataSO hc50,
            WeaponDataSO kr76,
            WeaponDataSO mg55,
            WeaponDataSO sr7,
            GameObject hc50Viewmodel = null,
            GameObject kr76Viewmodel = null,
            GameObject mg55Viewmodel = null,
            GameObject sr7Viewmodel = null)
        {
            if (hc50 != null) hc50Data = hc50;
            if (kr76 != null) kr76Data = kr76;
            if (mg55 != null) mg55Data = mg55;
            if (sr7 != null) sr7Data = sr7;
            if (hc50Viewmodel != null) hc50ViewmodelInstance = hc50Viewmodel;
            if (kr76Viewmodel != null) kr76ViewmodelInstance = kr76Viewmodel;
            if (mg55Viewmodel != null) mg55ViewmodelInstance = mg55Viewmodel;
            if (sr7Viewmodel != null) sr7ViewmodelInstance = sr7Viewmodel;
        }

        public void SetWeaponAsset(WeaponId weaponId, WeaponDataSO data, GameObject viewmodelInstance = null)
        {
            switch (weaponId)
            {
                case WeaponId.M1911:
                    if (data != null) m1911Data = data;
                    if (viewmodelInstance != null) m1911ViewmodelInstance = viewmodelInstance;
                    break;
                case WeaponId.HC50:
                    if (data != null) hc50Data = data;
                    if (viewmodelInstance != null) hc50ViewmodelInstance = viewmodelInstance;
                    break;
                case WeaponId.MP7:
                    if (data != null) mp7Data = data;
                    if (viewmodelInstance != null) mp7ViewmodelInstance = viewmodelInstance;
                    break;
                case WeaponId.M870:
                    if (data != null) m870Data = data;
                    if (viewmodelInstance != null) m870ViewmodelInstance = viewmodelInstance;
                    break;
                case WeaponId.M4A1:
                    if (data != null) m4a1Data = data;
                    if (viewmodelInstance != null) m4a1ViewmodelInstance = viewmodelInstance;
                    break;
                case WeaponId.KR76:
                    if (data != null) kr76Data = data;
                    if (viewmodelInstance != null) kr76ViewmodelInstance = viewmodelInstance;
                    break;
                case WeaponId.MG55:
                    if (data != null) mg55Data = data;
                    if (viewmodelInstance != null) mg55ViewmodelInstance = viewmodelInstance;
                    break;
                case WeaponId.SR7:
                    if (data != null) sr7Data = data;
                    if (viewmodelInstance != null) sr7ViewmodelInstance = viewmodelInstance;
                    break;
            }
        }

        private void Awake()
        {
            Instance = this;
            EnsureSlotArray();

            if (playerInput == null) playerInput = GetComponent<TacOpsPlayerInput>();
            if (playerMotor == null) playerMotor = GetComponent<TacOpsPlayerMotor>();
            if (cameraRig == null) cameraRig = GetComponent<TacOpsCameraRig>();
            if (weaponRig == null) weaponRig = GetComponentInChildren<ProceduralWeaponRig>();
            if (aimOrigin == null && cameraRig != null && cameraRig.MainCamera != null)
            {
                aimOrigin = cameraRig.MainCamera.transform;
            }

            if (weaponRig != null)
            {
                weaponRig.SetCameraRig(cameraRig);
                weaponRig.SetWeaponController(this);
            }

            EnsurePhysicsGrabAndKick();
            EnsureTacticalLaser();
            EnsureWeaponDataDefaults();
        }

        private void EnsurePhysicsGrabAndKick()
        {
            if (_physicsGrabAndKick == null)
            {
                _physicsGrabAndKick = GetComponent<TacOpsPhysicsGrabAndKick>()
                    ?? GetComponentInChildren<TacOpsPhysicsGrabAndKick>(true);
            }
            if (_physicsGrabAndKick == null)
            {
                _physicsGrabAndKick = gameObject.AddComponent<TacOpsPhysicsGrabAndKick>();
            }
            _physicsGrabAndKick.ConfigureReferences(
                playerInput,
                playerMotor,
                cameraRig,
                GetComponent<CharacterController>(),
                aimOrigin);
        }

        private void EnsureTacticalLaser()
        {
            if (tacticalLaser == null)
            {
                tacticalLaser = GetComponent<TacOpsTacticalLaser>() ?? GetComponentInChildren<TacOpsTacticalLaser>(true);
            }

            if (tacticalLaser == null)
            {
                tacticalLaser = gameObject.AddComponent<TacOpsTacticalLaser>();
            }

            if (tacticalLaser != null)
            {
                tacticalLaser.ConfigureReferences(
                    cameraRig != null ? cameraRig.MainCamera : null,
                    cameraRig != null ? cameraRig.ViewmodelCamera : null,
                    weaponRig,
                    this,
                    playerInput,
                    playerMotor);
            }
        }

        private void OnEnable()
        {
            TacOpsEvents.OnLoadoutChanged += HandleLoadoutChanged;
            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnResupplyCompleted += HandleResupplyCompleted;
            TacOpsMatchSettings.OnMatchSettingsChanged += HandleMatchSettingsChanged;

            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
                _activeLoadout = TacOpsServices.GameLoop.ActiveLoadout;
                _autoReloadEnabled = TacOpsServices.GameLoop.CurrentSettings.AutoReload;
            }
            else
            {
                _currentGameState = GameState.Playing;
                _activeLoadout = LoadoutSelection.Default;
                _autoReloadEnabled = UserSettingsData.Default.AutoReload;
            }

            EnsureTacticalLaser();
            ApplyLoadoutInternal(_activeLoadout, true);
        }

        private void OnDisable()
        {
            TacOpsEvents.OnLoadoutChanged -= HandleLoadoutChanged;
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnResupplyCompleted -= HandleResupplyCompleted;
            TacOpsMatchSettings.OnMatchSettingsChanged -= HandleMatchSettingsChanged;
            CancelPendingAutoReload();
            ClearSniperScopeState(resetZoom: true);
        }

        private void OnDestroy()
        {
            ClearSniperScopeState(resetZoom: true);
            if (Instance == this)
            {
                Instance = null;
            }
            if (_runtimeM4A1 != null) Destroy(_runtimeM4A1);
            if (_runtimeMP7 != null) Destroy(_runtimeMP7);
            if (_runtimeM1911 != null) Destroy(_runtimeM1911);
            if (_runtimeM870 != null) Destroy(_runtimeM870);
            if (_runtimeHC50 != null) Destroy(_runtimeHC50);
            if (_runtimeKR76 != null) Destroy(_runtimeKR76);
            if (_runtimeMG55 != null) Destroy(_runtimeMG55);
            if (_runtimeSR7 != null) Destroy(_runtimeSR7);
        }

        private void Update()
        {
            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
            }

            if (aimOrigin == null && cameraRig != null && cameraRig.MainCamera != null)
            {
                aimOrigin = cameraRig.MainCamera.transform;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            bool shopOpen = TacOpsServices.ArmoryShop != null && TacOpsServices.ArmoryShop.IsShopOpen;
            if (_currentGameState != GameState.Playing || shopOpen || (playerMotor != null && !playerMotor.IsAlive))
            {
                _isAiming = false;
                _isCookingGrenade = false;
                CancelPendingAutoReload();
                ClearSniperScopeState(resetZoom: _currentGameState != GameState.Paused && !shopOpen);
                if (weaponRig != null)
                {
                    weaponRig.SetAdsTarget(false, 0.12f);
                    weaponRig.CancelInspect(instant: _currentGameState != GameState.Playing);
                }
                if (cameraRig != null)
                {
                    cameraRig.SetAdsState(0f, 66f, 63f);
                    cameraRig.SetVaultState(false, 0f);
                }
                return;
            }

            UpdateTimers(dt);
            UpdateCombatActions(dt);
            UpdateAdsAndSpread(dt);
            PushRigLocomotionAndHud();
        }

        /// <summary>
        /// Refills all currently unlocked weapon magazines + reserves and frag grenades to full capacity.
        /// Called by Armory Shop ammo purchase or resupply events.
        /// </summary>
        public void RefillAllAmmoAndEquipment()
        {
            _lastDirectRefillFrame = Time.frameCount;

            if (_allSlots != null)
            {
                for (int i = 0; i < _allSlots.Length; i++)
                {
                    RuntimeWeaponSlot slot = _allSlots[i];
                    if (slot != null && slot.Unlocked && slot.Data != null)
                    {
                        slot.AmmoInMag = slot.Data.MagazineSize;
                        slot.ReserveAmmo = slot.Data.MaxReserveAmmo;
                    }
                }
            }

            _fragCount = maxFrags;

            CancelPendingAutoReload();

            if (_isReloading)
            {
                CancelReload();
            }

            UpdateSlideLockVisual();
            PublishWeaponHud();
        }

        /// <summary>
        /// Resets active loadout, ammo, frags, and combat timers cleanly for match start / redeploy.
        /// </summary>
        public void ResetForMatch(in LoadoutSelection loadout)
        {
            _activeLoadout = loadout;
            ApplyLoadoutInternal(loadout, true);
            tacticalLaser?.ResetForMatch();
            PublishWeaponHud();
        }

        /// <summary>
        /// Debug/QA helper allowing automated Play Mode verification to deterministically trigger
        /// either a Tactical Reload (empty == false) or Empty Reload (empty == true) on the active weapon.
        /// </summary>
        public void ForceStartReloadForPreview(bool empty)
        {
            if (_activeSlot == null || _activeSlot.Data == null)
            {
                return;
            }

            CancelPendingAutoReload();
            if (_isReloading) CancelReload();
            _isSwapping = false;
            _isMeleeActive = false;
            _isCookingGrenade = false;
            _isThrowingGrenade = false;

            WeaponDataSO data = _activeSlot.Data;
            if (empty)
            {
                _activeSlot.AmmoInMag = 0;
            }
            else
            {
                int partial = Mathf.Max(1, data.MagazineSize / 2);
                _activeSlot.AmmoInMag = Mathf.Min(partial, Mathf.Max(1, data.MagazineSize - 1));
            }

            if (_activeSlot.ReserveAmmo < data.MagazineSize)
            {
                _activeSlot.ReserveAmmo = data.MagazineSize;
            }

            UpdateSlideLockVisual();
            StartReload();
        }

        /// <summary>
        /// Debug/QA helper that scrubs an active reload to an exact normalized choreography beat (0..1)
        /// and snaps ProceduralWeaponRig immediately for deterministic mid-reload screenshot capture.
        /// </summary>
        public void SetReloadProgressForPreview(float normalizedProgress)
        {
            if (!_isReloading || _activeSlot == null || _activeSlot.Data == null)
            {
                return;
            }

            float clamped = Mathf.Clamp01(normalizedProgress);
            _reloadTimer = clamped * Mathf.Max(0.1f, _reloadDuration);
            weaponRig?.SnapReloadVisualsForPreview(_isEmptyReload, clamped);
            PublishWeaponHud();
        }

        private void EnsureWeaponDataDefaults()
        {
            m1911Data = TacOpsWeaponPresets.EnsureV9Calibrated(m1911Data, WeaponId.M1911, ref _runtimeM1911);
            hc50Data  = TacOpsWeaponPresets.EnsureV9Calibrated(hc50Data,  WeaponId.HC50,  ref _runtimeHC50);
            mp7Data   = TacOpsWeaponPresets.EnsureV9Calibrated(mp7Data,   WeaponId.MP7,   ref _runtimeMP7);
            m870Data  = TacOpsWeaponPresets.EnsureV9Calibrated(m870Data,  WeaponId.M870,  ref _runtimeM870);
            m4a1Data  = TacOpsWeaponPresets.EnsureV9Calibrated(m4a1Data,  WeaponId.M4A1,  ref _runtimeM4A1);
            kr76Data  = TacOpsWeaponPresets.EnsureV9Calibrated(kr76Data,  WeaponId.KR76,  ref _runtimeKR76);
            mg55Data  = TacOpsWeaponPresets.EnsureV9Calibrated(mg55Data,  WeaponId.MG55,  ref _runtimeMG55);
            sr7Data   = TacOpsWeaponPresets.EnsureV9Calibrated(sr7Data,   WeaponId.SR7,   ref _runtimeSR7);
        }

        private void ApplyLoadoutInternal(in LoadoutSelection loadout, bool resetAmmo)
        {
            EnsureWeaponDataDefaults();
            EnsureSlotArray();

            SetupSlot(_pistolSlot,  m1911Data, GetOrCreateViewmodel(m1911Data), resetAmmo);
            SetupSlot(_hc50Slot,    hc50Data,  GetOrCreateViewmodel(hc50Data),  resetAmmo);
            SetupSlot(_smgSlot,     mp7Data,   GetOrCreateViewmodel(mp7Data),   resetAmmo);
            SetupSlot(_shotgunSlot, m870Data,  GetOrCreateViewmodel(m870Data),  resetAmmo);
            SetupSlot(_carbineSlot, m4a1Data,  GetOrCreateViewmodel(m4a1Data),  resetAmmo);
            SetupSlot(_kr76Slot,    kr76Data,  GetOrCreateViewmodel(kr76Data),  resetAmmo);
            SetupSlot(_mg55Slot,    mg55Data,  GetOrCreateViewmodel(mg55Data),  resetAmmo);
            SetupSlot(_sr7Slot,     sr7Data,   GetOrCreateViewmodel(sr7Data),   resetAmmo);

            if (resetAmmo)
            {
                bool fullArsenal = TacOpsMatchSettings.IsFullArsenalUnlocked;
                for (int i = 0; i < _allSlots.Length; i++)
                {
                    RuntimeWeaponSlot s = _allSlots[i];
                    s.Unlocked = fullArsenal || s == _pistolSlot;
                    if (s.Unlocked && s.Data != null)
                    {
                        s.AmmoInMag = s.Data.MagazineSize;
                        s.ReserveAmmo = fullArsenal ? s.Data.MaxReserveAmmo : s.Data.StartingReserveAmmo;
                    }
                }

                _fragCount = Mathf.Clamp(loadout.StartingFrags > 0 ? loadout.StartingFrags : startingFrags, 0, maxFrags);
                _isSwapping = false;
                _isReloading = false;
                _isMeleeActive = false;
                _isCookingGrenade = false;
                _isThrowingGrenade = false;
                _isAiming = false;
                _sprintOutTimer = 0f;
                _fireBufferTimer = 0f;
                _bloomSpreadDegrees = 0f;
                _burstShotIndex = 0;
                CancelPendingAutoReload();

                if (fullArsenal && _carbineSlot.Data != null)
                {
                    _lastUsedSlot = _pistolSlot;
                    EquipSlotImmediate(_carbineSlot);
                }
                else
                {
                    _lastUsedSlot = null;
                    EquipSlotImmediate(_pistolSlot);
                }
            }
            else if (_activeSlot == null || !_activeSlot.Unlocked)
            {
                _pistolSlot.Unlocked = true;
                EquipSlotImmediate(_pistolSlot);
            }

            weaponRig?.ApplyReticleColor(loadout.ReticleColor);
            PublishWeaponHud();
        }

        private void SetupSlot(RuntimeWeaponSlot slot, WeaponDataSO data, GameObject vmInstance, bool resetAmmo)
        {
            bool weaponChanged = slot.Data != data;
            slot.Data = data;
            slot.ViewmodelInstance = vmInstance;
            slot.CurrentFireMode = data != null ? data.DefaultFireMode : FireMode.Auto;

            if (resetAmmo || weaponChanged)
            {
                slot.AmmoInMag = data != null ? data.MagazineSize : 0;
                slot.ReserveAmmo = data != null ? data.StartingReserveAmmo : 0;
            }
        }

        private GameObject GetOrCreateViewmodel(WeaponDataSO data)
        {
            if (data == null) return null;

            GameObject existing = null;
            switch (data.WeaponId)
            {
                case WeaponId.M1911: existing = m1911ViewmodelInstance; break;
                case WeaponId.HC50:  existing = hc50ViewmodelInstance; break;
                case WeaponId.MP7:   existing = mp7ViewmodelInstance; break;
                case WeaponId.M870:  existing = m870ViewmodelInstance; break;
                case WeaponId.M4A1:  existing = m4a1ViewmodelInstance; break;
                case WeaponId.KR76:  existing = kr76ViewmodelInstance; break;
                case WeaponId.MG55:  existing = mg55ViewmodelInstance; break;
                case WeaponId.SR7:   existing = sr7ViewmodelInstance; break;
            }

            if (existing != null)
            {
                existing.SetActive(false);
                return existing;
            }

            if (data.ViewmodelPrefab != null && weaponRig != null && weaponRig.WeaponPivot != null)
            {
                GameObject spawned = Instantiate(data.ViewmodelPrefab, weaponRig.WeaponPivot, false);
                spawned.name = $"VM_{data.WeaponId}_Instance";
                spawned.transform.localPosition = Vector3.zero;
                spawned.transform.localRotation = Quaternion.identity;
                TacOpsLayers.SetLayerRecursively(spawned, TacOpsLayers.Viewmodel);
                spawned.SetActive(false);

                switch (data.WeaponId)
                {
                    case WeaponId.M1911: m1911ViewmodelInstance = spawned; break;
                    case WeaponId.HC50:  hc50ViewmodelInstance = spawned; break;
                    case WeaponId.MP7:   mp7ViewmodelInstance = spawned; break;
                    case WeaponId.M870:  m870ViewmodelInstance = spawned; break;
                    case WeaponId.M4A1:  m4a1ViewmodelInstance = spawned; break;
                    case WeaponId.KR76:  kr76ViewmodelInstance = spawned; break;
                    case WeaponId.MG55:  mg55ViewmodelInstance = spawned; break;
                    case WeaponId.SR7:   sr7ViewmodelInstance = spawned; break;
                }

                return spawned;
            }

            return null;
        }

        private void EquipSlotImmediate(RuntimeWeaponSlot slot)
        {
            ClearSniperScopeState(resetZoom: true);
            if (_activeSlot != null && _activeSlot != slot && _activeSlot.Unlocked)
            {
                _lastUsedSlot = _activeSlot;
            }

            DeactivateAllWeaponViewmodels();
            _activeSlot = slot;
            _pendingSwapSlot = null;
            _isSwapping = false;
            _bloomSpreadDegrees = 0f;
            _burstShotIndex = 0;
            CancelPendingAutoReload();

            if (_activeSlot != null && _activeSlot.ViewmodelInstance != null)
            {
                _activeSlot.ViewmodelInstance.SetActive(true);
            }

            if (weaponRig != null && _activeSlot != null)
            {
                bool slideLocked = _activeSlot.Data != null
                    && (_activeSlot.Data.WeaponId == WeaponId.M1911 || _activeSlot.Data.WeaponId == WeaponId.HC50)
                    && _activeSlot.AmmoInMag <= 0;

                weaponRig.SetCameraRig(cameraRig);
                weaponRig.SetWeaponController(this);
                weaponRig.BindWeapon(_activeSlot.ViewmodelInstance, _activeSlot.Data, slideLocked);
                weaponRig.SetEquipBlend(0f);
                weaponRig.ApplyReticleColor(_activeLoadout.ReticleColor);
                weaponRig.SetViewmodelVisible(_currentGameState == GameState.Playing || _currentGameState == GameState.Paused);
            }

            if (_activeSlot != null)
            {
                tacticalLaser?.NotifyWeaponBound(
                    _activeSlot.ViewmodelInstance,
                    _activeSlot.Data != null ? _activeSlot.Data.WeaponId : WeaponId.None);
            }
        }

        private void DeactivateAllWeaponViewmodels()
        {
            if (m1911ViewmodelInstance != null) m1911ViewmodelInstance.SetActive(false);
            if (hc50ViewmodelInstance != null)  hc50ViewmodelInstance.SetActive(false);
            if (mp7ViewmodelInstance != null)   mp7ViewmodelInstance.SetActive(false);
            if (m870ViewmodelInstance != null)  m870ViewmodelInstance.SetActive(false);
            if (m4a1ViewmodelInstance != null)  m4a1ViewmodelInstance.SetActive(false);
            if (kr76ViewmodelInstance != null)  kr76ViewmodelInstance.SetActive(false);
            if (mg55ViewmodelInstance != null)  mg55ViewmodelInstance.SetActive(false);
            if (sr7ViewmodelInstance != null)   sr7ViewmodelInstance.SetActive(false);
        }

        private void UpdateTimers(float dt)
        {
            if (_sprintOutTimer > 0f) _sprintOutTimer = Mathf.Max(0f, _sprintOutTimer - dt);
            if (_fireBufferTimer > 0f) _fireBufferTimer = Mathf.Max(0f, _fireBufferTimer - dt);
            if (_meleeCooldownTimer > 0f) _meleeCooldownTimer = Mathf.Max(0f, _meleeCooldownTimer - dt);

            if (_pendingPumpRackTimer > 0f)
            {
                _pendingPumpRackTimer -= dt;
                if (_pendingPumpRackTimer <= 0f)
                {
                    _pendingPumpRackTimer = 0f;
                    if (_activeSlot != null && _activeSlot.Data != null && _activeSlot.Data.WeaponId == WeaponId.M870 && !_isReloading)
                    {
                        PlayPumpRackDeduplicated(0.92f);
                    }
                }
            }

            if (Time.time - _lastShotTime > 0.35f)
            {
                _burstShotIndex = 0;
            }
        }

        private void UpdateCombatActions(float dt)
        {
            if (playerInput == null || _activeSlot == null || _activeSlot.Data == null)
            {
                return;
            }

            // 0. Physics Prop Carry: cleanly lower viewmodel & suppress firing while holding a prop;
            // releasing or throwing immediately restores the weapon!
            bool holdingProp = _physicsGrabAndKick != null && _physicsGrabAndKick.IsHoldingProp;
            if (holdingProp)
            {
                if (!_wasHoldingProp)
                {
                    _wasHoldingProp = true;
                    CancelPendingAutoReload();
                    if (_isReloading) CancelReload();
                    weaponRig?.CancelInspect(instant: false);
                    _isAiming = false;
                    _fireBufferTimer = 0f;
                    ClearSniperScopeState(resetZoom: false);
                }
                weaponRig?.SetEquipBlend(0.76f);
                return;
            }
            else if (_wasHoldingProp)
            {
                _wasHoldingProp = false;
                if (!_isSwapping)
                {
                    weaponRig?.SetEquipBlend(0f);
                }
            }

            // 1. Active Quick Melee Bash
            if (_isMeleeActive)
            {
                TickMelee(dt);
                return;
            }

            // 2. Active Frag Grenade Cooking / Throw
            if (_isCookingGrenade || _isThrowingGrenade)
            {
                TickGrenade(dt);
                return;
            }

            // 3. Quick Melee Trigger (V) — interrupts reload/swap/inspect for instant CQB defense
            if (playerInput.MeleePressedThisFrame && _meleeCooldownTimer <= 0f)
            {
                weaponRig?.CancelInspect(instant: false);
                StartMeleeBash();
                return;
            }

            // 4. Dedicated Frag Grenade Trigger ([G]) — Slot [3] belongs exclusively to M870 Breacher Shotgun!
            if (playerInput.GrenadePressedThisFrame && _fragCount > 0)
            {
                weaponRig?.CancelInspect(instant: false);
                StartCookingGrenade();
                return;
            }

            // 4b. Instant Weapon Inspect [I] cancel on any combat/mobility trigger
            if (weaponRig != null && weaponRig.IsInspecting)
            {
                bool sprintingInput = playerMotor != null && (playerMotor.IsSprinting || playerMotor.IsTacticalSprinting || playerMotor.IsSliding || playerMotor.IsVaulting);
                bool swapInput = playerInput.WeaponSlotPressedIndex > 0
                    || playerInput.QuickSwitchPressedThisFrame
                    || Mathf.Abs(playerInput.WeaponScrollDelta) > 0.01f;
                if (playerInput.FirePressedThisFrame
                    || playerInput.FireHeld
                    || playerInput.AimHeld
                    || playerInput.AimPressedThisFrame
                    || playerInput.ReloadPressedThisFrame
                    || playerInput.KickPressedThisFrame
                    || playerInput.FireModeTogglePressedThisFrame
                    || sprintingInput
                    || swapInput
                    || (playerInput.SprintHeld && playerInput.Move.y > 0.20f))
                {
                    weaponRig.CancelInspect(instant: false);
                }
            }

            // 5. Weapon Switching ([1]-[8] direct select owned, [X] Quick-Switch, Mouse Scroll owned-only; Q/E are pure lean)
            HandleWeaponSwitchInput();
            if (_isSwapping)
            {
                TickWeaponSwap(dt);
                return;
            }

            // 5b. [B] Dual Role: Variable Sniper Magnification (4.0x <-> 8.0x while SR-7 scoped)
            //     OR Fire-Mode Toggle (Full-Auto <-> Semi on supported rifles & SMG)
            if (playerInput.FireModeTogglePressedThisFrame && !_isReloading)
            {
                bool isMagnifiedOptic = _activeSlot.Data.OpticType == OpticType.MagnifiedScope
                    || _activeSlot.Data.WeaponId == WeaponId.SR7;
                if (isMagnifiedOptic && (_isScopeOverlayActive || _isAiming))
                {
                    _sr7HighZoomActive = !_sr7HighZoomActive;
                    TacOpsServices.Audio?.PlayOneShot(
                        SoundEventId.AdsToggle,
                        transform.position,
                        0.36f,
                        _sr7HighZoomActive ? 1.32f : 1.12f);
                    PublishWeaponHud();
                }
                else if (_activeSlot.Data.SupportsAutoToggle)
                {
                    _activeSlot.CurrentFireMode = _activeSlot.CurrentFireMode == FireMode.Auto
                        ? FireMode.Semi
                        : FireMode.Auto;
                    _burstShotIndex = 0;
                    TacOpsServices.Audio?.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.48f, _activeSlot.CurrentFireMode == FireMode.Auto ? 1.24f : 1.06f);
                    PublishWeaponHud();
                }
            }

            // 6. Reload Trigger (R), Pending 0-Ammo Auto-Reload Grace Timer & Reload Progress
            // Sprint & Tactical Sprint NEVER cancel or block reload — player keeps full sprint speed while reloading!
            if (playerInput.ReloadPressedThisFrame)
            {
                CancelPendingAutoReload();
                if (CanStartReload())
                {
                    StartReload();
                }
            }

            if (!_isReloading && _autoReloadPending)
            {
                if (!_autoReloadEnabled || _activeSlot.AmmoInMag > 0 || _activeSlot.ReserveAmmo <= 0)
                {
                    CancelPendingAutoReload();
                }
                else
                {
                    _autoReloadTimer -= dt;
                    if (_autoReloadTimer <= 0f)
                    {
                        CancelPendingAutoReload();
                        if (CanStartReload())
                        {
                            StartReload();
                        }
                    }
                }
            }

            if (_isReloading)
            {
                // Buffer a late fire click right as ammo commits so firing on reload completion feels instant
                if (playerInput.FirePressedThisFrame && (_reloadAmmoCommitted || (_reloadDuration > 0.05f && _reloadTimer / _reloadDuration >= 0.85f)))
                {
                    _fireBufferTimer = 0.16f;
                }
                TickReload(dt);
                return;
            }

            // 7. Firing & Snappy Sprint-to-Fire (NEVER hard-blocks firing!)
            HandleFireInput();

            // 8. Tactical Weapon Inspect ([I]) while idle/walking (canceled instantly by any combat action)
            Keyboard kb = Keyboard.current;
            if (kb != null
                && kb.iKey.wasPressedThisFrame
                && weaponRig != null
                && !weaponRig.IsInspecting
                && !_isAiming
                && !playerInput.FireHeld
                && !playerInput.AimHeld
                && !playerInput.ScoreboardHeld
                && !playerInput.KickPressedThisFrame
                && (playerMotor == null || (playerMotor.IsGrounded && !playerMotor.IsSprinting && !playerMotor.IsTacticalSprinting && !playerMotor.IsSliding && !playerMotor.IsVaulting)))
            {
                if (weaponRig.TryStartInspect() && TacOpsServices.Audio is TacOpsAudioManager spatialAudio)
                {
                    spatialAudio.PlayWeaponInspectFoley(transform.position);
                }
            }
        }

        private void HandleWeaponSwitchInput()
        {
            EnsureSlotArray();
            RuntimeWeaponSlot desired = null;

            int pressedSlot = playerInput.WeaponSlotPressedIndex;
            if (pressedSlot >= 1 && pressedSlot <= _allSlots.Length)
            {
                desired = _allSlots[pressedSlot - 1];
            }
            else if (playerInput.QuickSwitchPressedThisFrame)
            {
                if (_lastUsedSlot != null && _lastUsedSlot.Unlocked && _lastUsedSlot != _activeSlot && _lastUsedSlot.Data != null)
                {
                    desired = _lastUsedSlot;
                }
                else
                {
                    // Fallback: swap between starter pistol and highest owned weapon
                    if (_activeSlot != _pistolSlot && _pistolSlot.Unlocked && _pistolSlot.Data != null)
                    {
                        desired = _pistolSlot;
                    }
                    else
                    {
                        for (int i = _allSlots.Length - 1; i >= 0; i--)
                        {
                            RuntimeWeaponSlot candidate = _allSlots[i];
                            if (candidate != null && candidate.Unlocked && candidate != _activeSlot && candidate.Data != null)
                            {
                                desired = candidate;
                                break;
                            }
                        }
                    }
                }
            }
            else if (Mathf.Abs(playerInput.WeaponScrollDelta) > 0.05f && _allSlots.Length > 0)
            {
                int currentIdx = System.Array.IndexOf(_allSlots, _activeSlot);
                if (currentIdx < 0) currentIdx = 0;
                int step = playerInput.WeaponScrollDelta > 0f ? 1 : -1;
                for (int offset = 1; offset <= _allSlots.Length; offset++)
                {
                    int candidateIdx = (currentIdx + step * offset + _allSlots.Length * 4) % _allSlots.Length;
                    RuntimeWeaponSlot candidate = _allSlots[candidateIdx];
                    if (candidate != null && candidate.Unlocked && candidate.Data != null)
                    {
                        desired = candidate;
                        break;
                    }
                }
            }

            if (desired == null || !desired.Unlocked || desired == _activeSlot || desired == _pendingSwapSlot || desired.Data == null)
            {
                return;
            }

            CancelPendingAutoReload();
            if (_isReloading)
            {
                CancelReload();
            }
            ClearSniperScopeState(resetZoom: true);

            _pendingSwapSlot = desired;
            _isSwapping = true;
            _swapTimer = 0f;
            _swapHalfDuration = Mathf.Max(0.065f, desired.Data.EquipSeconds * 0.48f);
            _swapMidpointReached = false;
            _isAiming = false;
        }

        private void TickWeaponSwap(float dt)
        {
            _swapTimer += dt;
            float total = _swapHalfDuration * 2f;

            if (!_swapMidpointReached && _swapTimer >= _swapHalfDuration)
            {
                _swapMidpointReached = true;
                EquipSlotImmediate(_pendingSwapSlot);
                _isSwapping = true;
                if (weaponRig != null && weaponRig.HasEquipAnimation)
                {
                    weaponRig.StartEquip(_swapHalfDuration);
                }
                PlayWeaponEquipSfx(_activeSlot?.Data, 0.78f);
            }

            if (weaponRig != null)
            {
                float holsterBlend;
                if (_swapTimer < _swapHalfDuration)
                {
                    holsterBlend = Mathf.Clamp01(_swapTimer / _swapHalfDuration);
                }
                else if (weaponRig.HasEquipAnimation)
                {
                    // Unified skinned Equip clip drives the raise animation without double-lowering pivot
                    holsterBlend = 0f;
                }
                else
                {
                    holsterBlend = 1f - Mathf.Clamp01((_swapTimer - _swapHalfDuration) / _swapHalfDuration);
                }
                weaponRig.SetEquipBlend(holsterBlend);
            }

            if (_swapTimer >= total)
            {
                _isSwapping = false;
                _pendingSwapSlot = null;
                weaponRig?.SetEquipBlend(0f);
            }
        }

        private void HandleFireInput()
        {
            if (Time.frameCount <= _suppressFireUntilFrame
                || (TacOpsServices.ArmoryShop != null && TacOpsServices.ArmoryShop.IsShopOpen)
                || (_physicsGrabAndKick != null && _physicsGrabAndKick.SuppressWeaponFireThisFrame))
            {
                _fireBufferTimer = 0f;
                return;
            }

            WeaponDataSO data = _activeSlot.Data;
            bool triggerPulled = playerInput.FirePressedThisFrame;
            bool triggerHeld = playerInput.FireHeld;

            // Generous 180ms semi-auto trigger buffer so rapid clicking on P45/HC-50/SR-7/B12 never drops a shot
            if (triggerPulled)
            {
                _fireBufferTimer = _activeSlot.CurrentFireMode == FireMode.Semi ? 0.18f : 0.14f;
            }

            bool wantsToFire = _activeSlot.CurrentFireMode == FireMode.Auto
                ? (triggerHeld || _fireBufferTimer > 0f)
                : (triggerPulled || _fireBufferTimer > 0f);

            // When magazine is empty and reserve ammo remains, pressing OR holding Fire (even on semi-auto)
            // triggers reload cleanly without forcing manual R!
            if (_activeSlot.AmmoInMag <= 0)
            {
                if (_activeSlot.ReserveAmmo > 0)
                {
                    if (triggerPulled || (triggerHeld && !_autoReloadPending))
                    {
                        CancelPendingAutoReload();
                        _fireBufferTimer = 0f;
                        if (CanStartReload())
                        {
                            StartReload();
                        }
                    }
                }
                else if (triggerPulled)
                {
                    // Play DryFire ONLY when BOTH magazine and reserve ammo are completely depleted
                    _fireBufferTimer = 0f;
                    TacOpsServices.Audio?.PlayOneShot(SoundEventId.DryFire, transform.position, 0.8f, 1f);
                }
                return;
            }

            if (!wantsToFire)
            {
                return;
            }

            // Ultra-snappy Sprint-to-Fire: immediately breaks sprint with tight 55-95ms sprint-out window
            if (playerMotor != null && (playerMotor.IsSprinting || playerMotor.IsTacticalSprinting))
            {
                playerMotor.CancelSprintForCombat();
                _sprintOutTimer = Mathf.Max(_sprintOutTimer, data.SprintToFireSeconds);
            }

            if (_sprintOutTimer > 0f || Time.time < _nextFireTime)
            {
                return;
            }

            _fireBufferTimer = 0f;
            FireRound(data);
        }

        private void FireRound(WeaponDataSO data)
        {
            _activeSlot.AmmoInMag = Mathf.Max(0, _activeSlot.AmmoInMag - 1);

            // Drift-free cadence scheduling so 750-900 RPM auto weapons stay razor-snappy at 60 FPS
            float shotInterval = data.SecondsBetweenShots;
            if (_activeSlot.CurrentFireMode == FireMode.Auto
                && _nextFireTime > 0f
                && Time.time >= _nextFireTime
                && (Time.time - _nextFireTime) < shotInterval * 0.45f)
            {
                _nextFireTime += shotInterval;
            }
            else
            {
                _nextFireTime = Time.time + shotInterval;
            }
            _lastShotTime = Time.time;

            Transform eye = aimOrigin != null ? aimOrigin : transform;
            Vector3 muzzlePos = weaponRig != null ? weaponRig.GetMuzzleWorldPosition(eye) : eye.position + eye.forward * 0.5f;
            Quaternion muzzleRot = weaponRig != null ? weaponRig.GetMuzzleWorldRotation(eye) : eye.rotation;

            float adsBlend = weaponRig != null ? weaponRig.AdsVisualBlend : (_isAiming ? 1f : 0f);
            int pellets = Mathf.Max(1, data.PelletsPerShot);
            Vector3 lastDir = eye.forward;

            for (int p = 0; p < pellets; p++)
            {
                Vector3 shotDir = pellets > 1
                    ? ApplyBuckshotPelletDirection(eye.forward, _currentSpreadDegrees, p, pellets)
                    : ApplySpreadToDirection(eye.forward, _currentSpreadDegrees);
                lastDir = shotDir;
                ExecuteBallisticRay(eye.position, muzzlePos, shotDir, data);
            }

            // Weapon bloom & separated Camera + Viewmodel recoil + per-shot Micro-FOV punch & micro-shake
            _bloomSpreadDegrees = Mathf.Min(data.MaxSpreadDegrees, _bloomSpreadDegrees + data.SpreadPerShotDegrees);
            ApplyShotRecoil(data, adsBlend);
            cameraRig?.AddFiringPunch(data.WeaponId, adsBlend);
            weaponRig?.TriggerRecoilKick(data, adsBlend);
            if (data.WeaponId == WeaponId.M870)
            {
                cameraRig?.AddTrauma(Mathf.Lerp(0.14f, 0.08f, adsBlend));
                weaponRig?.TriggerFirePumpAnimation(data.SecondsBetweenShots);
                _pendingPumpRackTimer = 0.24f;
            }
            else if (data.WeaponId == WeaponId.SR7)
            {
                cameraRig?.AddTrauma(_isScopeOverlayActive ? 0.055f : Mathf.Lerp(0.14f, 0.07f, adsBlend));
                if (_isScopeOverlayActive || adsBlend > 0.35f)
                {
                    weaponRig?.TriggerPipScopeRecoilPulse();
                    TacOpsHudController.Instance?.TriggerScopeRecoilPulse();
                }
            }
            else if (data.WeaponId == WeaponId.HC50)
            {
                cameraRig?.AddTrauma(Mathf.Lerp(0.11f, 0.06f, adsBlend));
            }
            UpdateSlideLockVisual();

            // VFX: Sync exact ADS blend for clear-sightline muzzle smoke, then spawn flash & brass shell casing
            if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
            {
                vfxMgr.SetMuzzleAdsBlend(adsBlend);
            }
            TacOpsServices.Vfx?.SpawnMuzzleFlash(muzzlePos, muzzleRot, data.WeaponId, true);

            Vector3 ejectPos = weaponRig != null ? weaponRig.GetEjectWorldPosition(eye) : muzzlePos;
            Quaternion ejectRot = weaponRig != null ? weaponRig.GetEjectWorldRotation(eye) : eye.rotation;
            // Keep ejected casings safely forward of the ADS near-plane so spinning brass arcs cleanly into right mid-field
            ejectPos += eye.forward * Mathf.Lerp(0.06f, 0.22f, adsBlend) + eye.right * Mathf.Lerp(0.02f, 0.06f, adsBlend);
            Vector3 playerVel = playerMotor != null ? playerMotor.Velocity : Vector3.zero;
            float ejectEnergy = (data.WeaponId == WeaponId.M870 || data.WeaponId == WeaponId.SR7 || data.WeaponId == WeaponId.HC50)
                ? 1.24f
                : ((data.WeaponId == WeaponId.KR76 || data.WeaponId == WeaponId.MG55) ? 1.14f : 1.04f);
            Vector3 ejectVel = eye.right * (Random.Range(2.45f, 3.35f) * ejectEnergy)
                + eye.up * (Random.Range(1.20f, 1.88f) * ejectEnergy)
                + eye.forward * Random.Range(0.75f, 1.28f)
                + playerVel * 0.42f;
            TacOpsServices.Vfx?.SpawnShellCasing(ejectPos, ejectRot, ejectVel);

            // Audio & Events — route through 8-weapon code bank + V10 low-ammo tactile follower cue (<= 25% mag)
            PlayWeaponFireSfx(data, muzzlePos);
            float magRemainRatio = data.MagazineSize > 0
                ? (float)_activeSlot.AmmoInMag / data.MagazineSize
                : 1f;
            ResolveAudioManager()?.PlayLowAmmoLayerV10(magRemainRatio);
            TacOpsEvents.RaiseWeaponFired(data.WeaponId, muzzlePos, lastDir);
            PublishWeaponHud();

            // Smooth 0-Ammo Auto-Reload: arm crisp 0.22s grace timer so final shot recoil & slide lock-back read naturally
            if (_activeSlot.AmmoInMag == 0 && _activeSlot.ReserveAmmo > 0 && _autoReloadEnabled)
            {
                _autoReloadPending = true;
                _autoReloadTimer = Mathf.Max(0.01f, emptyAutoReloadDelaySeconds);
            }
        }

        private void ExecuteBallisticRay(Vector3 rayOrigin, Vector3 tracerStart, Vector3 shotDir, WeaponDataSO data)
        {
            Vector3 tracerEnd = rayOrigin + shotDir * Mathf.Min(data.EffectiveRange, 115f);

            int rawHitCount = Physics.RaycastNonAlloc(
                rayOrigin,
                shotDir,
                _ballisticHitBuffer,
                data.EffectiveRange,
                TacOpsLayers.PlayerBulletHitMask,
                QueryTriggerInteraction.Ignore);

            if (rawHitCount > 0)
            {
                // Insertion-sort hits by ascending distance (zero GC, handles multi-hit penetration cleanly)
                for (int i = 1; i < rawHitCount; i++)
                {
                    RaycastHit key = _ballisticHitBuffer[i];
                    int j = i - 1;
                    while (j >= 0 && _ballisticHitBuffer[j].distance > key.distance)
                    {
                        _ballisticHitBuffer[j + 1] = _ballisticHitBuffer[j];
                        j--;
                    }
                    _ballisticHitBuffer[j + 1] = key;
                }

                _rayStruckEnemiesScratch.Clear();
                float remainingDamageScale = 1.0f;
                int penetrationsUsed = 0;
                int maxPenetrations = Mathf.Max(1, data.MaxPenetrations);

                for (int i = 0; i < rawHitCount; i++)
                {
                    RaycastHit hit = _ballisticHitBuffer[i];
                    if (hit.collider == null)
                    {
                        continue;
                    }

                    tracerEnd = hit.point;

                    TacOpsHitbox hitbox = hit.collider.GetComponent<TacOpsHitbox>();
                    TacOpsEnemyAI enemyAi = hitbox != null ? hitbox.Owner : hit.collider.GetComponentInParent<TacOpsEnemyAI>();

                    // Prevent a single bullet ray from striking multiple hitboxes on the same enemy
                    if (enemyAi != null && !_rayStruckEnemiesScratch.Add(enemyAi.EntityKey))
                    {
                        continue;
                    }

                    IDamageable damageable = hitbox != null
                        ? (IDamageable)hitbox
                        : (hit.collider.GetComponent<IDamageable>() ?? hit.collider.GetComponentInParent<IDamageable>());

                    ITacOpsPenetrable penetrable = hit.collider.GetComponent<ITacOpsPenetrable>()
                        ?? hit.collider.GetComponentInParent<ITacOpsPenetrable>();

                    SurfaceType surface = ResolveSurfaceType(hit.collider);
                    bool spawnedDedicatedEnemyHitVfx = false;
                    TacOpsDestructibleCell preHitCell = hit.collider != null
                        ? hit.collider.GetComponent<TacOpsDestructibleCell>()
                        : null;
                    bool shatteredDestructibleCell = preHitCell != null && preHitCell.IsBroken;

                    if (damageable != null && damageable.IsAlive)
                    {
                        // Pass distance-falloff base damage (HitZone.Torso = 1.0x) so TacOpsHitbox applies its
                        // locational multiplier (Head 2.0x / Visor 2.5x / Limb 0.75x) once, then calibrate for
                        // weapon-specific headshot multipliers (HC-50 2.2x, SR-7 2.5x) and armor penetration!
                        float falloffBaseDamage = data.EvaluateDamage(hit.distance, HitZone.Torso) * remainingDamageScale;
                        HitZone struckZone = hitbox != null ? hitbox.HitZone : HitZone.Torso;

                        if (enemyAi != null)
                        {
                            if (struckZone == HitZone.Head || struckZone == HitZone.ArmorVisor)
                            {
                                falloffBaseDamage *= Mathf.Clamp(data.HeadshotMultiplier / 2.0f, 0.85f, 1.65f);
                            }
                            else if (enemyAi.HasHeavyArmor && struckZone == HitZone.Torso && data.ArmorPenetration > 0.5f)
                            {
                                falloffBaseDamage *= 1f + (data.ArmorPenetration - 0.5f) * 0.48f;
                            }
                        }
                        else
                        {
                            falloffBaseDamage *= Mathf.Max(0.25f, data.DestructibleDamageMultiplier);
                        }

                        float closeRangeScale = hit.distance < 12f ? 1.24f : 1.0f;
                        float zoneImpulseScale = (struckZone == HitZone.Head || struckZone == HitZone.ArmorVisor) ? 1.42f : 1.0f;
                        float caliberImpulseScale = GetWeaponRagdollImpulseScale(data.WeaponId);

                        DamageInfo dmgInfo = new DamageInfo
                        {
                            Amount = falloffBaseDamage,
                            Point = hit.point,
                            Normal = hit.normal,
                            Direction = shotDir,
                            Impulse = data.HitImpulse * closeRangeScale * zoneImpulseScale * caliberImpulseScale * remainingDamageScale,
                            HitZone = struckZone,
                            WeaponId = data.WeaponId,
                            SourcePosition = rayOrigin,
                            Attacker = gameObject,
                            IsPlayerSource = true,
                            IsExplosive = false,
                            IsMelee = false
                        };

                        HitResult result = damageable.ApplyDamage(dmgInfo);
                        if (preHitCell != null && (result.Killed || preHitCell.IsBroken))
                        {
                            // Prevent stamping orphan floating bullet-hole decals on the frame a destructible cell shatters!
                            shatteredDestructibleCell = true;
                        }
                        if (result.Accepted)
                        {
                            surface = result.SurfaceType;
                            bool isEnemyHit = enemyAi != null;
                            bool isHeadshot = result.IsHeadshot || result.HitZone == HitZone.Head || result.HitZone == HitZone.ArmorVisor;
                            bool hasFreshEnemyArmor = isEnemyHit && enemyAi.LastHitFrame == Time.frameCount;
                            bool isArmorBreak = hasFreshEnemyArmor && enemyAi.LastHitBrokeArmor;
                            bool isHelmetBreak = hasFreshEnemyArmor && enemyAi.LastHitBrokeHelmet;
                            bool isArmorHit = hasFreshEnemyArmor
                                ? enemyAi.LastHitWasArmor
                                : ((hitbox != null && hitbox.IsArmorZone)
                                    || result.HitZone == HitZone.ArmorVisor
                                    || (enemyAi != null && enemyAi.HasHeavyArmor && result.HitZone == HitZone.Torso)
                                    || (!isEnemyHit && (surface == SurfaceType.Metal || surface == SurfaceType.Explosive)));

                            spawnedDedicatedEnemyHitVfx = TriggerHitConfirmationFeedback(
                                in result,
                                hit.point,
                                hit.normal,
                                isEnemyHit,
                                isHeadshot,
                                isArmorHit,
                                isArmorBreak,
                                isHelmetBreak,
                                isEnemyHit ? enemyAi.Callsign : result.TargetName);

                            // M870 close-range heavy buckshot flinch/knockback push on surviving enemies (once per shot)
                            if (data.WeaponId == WeaponId.M870 && isEnemyHit && enemyAi.IsAlive && hit.distance <= 8.5f && _lastShotgunStaggerFrame != Time.frameCount)
                            {
                                _lastShotgunStaggerFrame = Time.frameCount;
                                enemyAi.ApplyKineticKnockback(shotDir, 0f, 8.2f, 2.0f, 0.55f, gameObject, true, WeaponId.M870, isMelee: false);
                            }

                            if (isEnemyHit)
                            {
                                TacOpsEvents.RaiseHitConfirmed(result);
                            }
                        }
                    }

                    if (!spawnedDedicatedEnemyHitVfx)
                    {
                        if (TacOpsServices.Vfx is TacOpsVfxManager impactVfxMgr)
                        {
                            impactVfxMgr.SpawnImpact(hit.point, hit.normal, surface, isPlayerShot: true, spawnDecal: !shatteredDestructibleCell);
                        }
                        else if (!shatteredDestructibleCell)
                        {
                            TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, surface);
                        }
                    }

                    // Play punchy spatial bullet impact / ricochet audio on concrete, metal, wood, dirt, or barrel cover
                    if (enemyAi == null && TacOpsServices.Audio is TacOpsAudioManager impactAudio)
                    {
                        impactAudio.PlaySurfaceImpact(surface, hit.point, 0.90f);
                    }

                    // Soft-wall / wood door / tempered glass bullet penetration!
                    if (enemyAi == null
                        && penetrable != null
                        && penetrationsUsed < maxPenetrations
                        && penetrable.CanPenetrate(data.WeaponId, remainingDamageScale))
                    {
                        float penMult = Mathf.Clamp(penetrable.PenetrationDamageMultiplier, 0.25f, 0.95f);
                        remainingDamageScale *= penMult;
                        penetrationsUsed++;

                        // Spawn exit-side spark/splinter burst cleanly beyond the penetrated soft surface (no orphan decal if cell shattered!)
                        Vector3 exitPoint = hit.point + shotDir * Mathf.Clamp(penetrable.MaxPenetrationThickness, 0.08f, 0.22f);
                        if (TacOpsServices.Vfx is TacOpsVfxManager exitVfxMgr)
                        {
                            exitVfxMgr.SpawnImpact(exitPoint, shotDir, surface, isPlayerShot: true, spawnDecal: !shatteredDestructibleCell);
                        }
                        else if (!shatteredDestructibleCell)
                        {
                            TacOpsServices.Vfx?.SpawnImpact(exitPoint, shotDir, surface);
                        }
                        continue;
                    }

                    // Solid cover or enemy body terminates the ballistic ray
                    break;
                }
            }

            if (TacOpsServices.Vfx is TacOpsVfxManager tracerVfxMgr)
            {
                tracerVfxMgr.SpawnWeaponTracer(
                    tracerStart,
                    tracerEnd,
                    data.WeaponId,
                    true,
                    data.TracerVelocityMetersPerSec,
                    data.TracerStreakLengthMeters);
            }
            else
            {
                TacOpsServices.Vfx?.SpawnTracer(tracerStart, tracerEnd, true);
            }
        }

        private bool TriggerHitConfirmationFeedback(
            in HitResult result,
            Vector3 hitPoint,
            Vector3 hitNormal,
            bool isEnemyHit,
            bool isHeadshot,
            bool isArmorHit,
            bool isArmorBreak = false,
            bool isHelmetBreak = false,
            string targetName = null)
        {
            if (!isEnemyHit)
            {
                // Non-enemy destructibles (drywall, glass, doors, crates, propane/extinguishers) must NEVER
                // pop an enemy "KILL +100" badge, red kill hitmarker, or enemy kill-confirm chime!
                if (result.SurfaceType == SurfaceType.Explosive)
                {
                    TacOpsHudController.Instance?.ShowHitmarker(false, true, false, 0);
                }
                return false;
            }

            // Compute synchronized rapid multi-kill streak count (5.0s window) for escalating chime & banner
            int multiKillCount = 0;
            if (result.Killed)
            {
                float now = Time.unscaledTime;
                if (now - _lastPlayerKillUnscaledTime <= MultiKillWindowSeconds)
                {
                    _localMultiKillCount++;
                }
                else
                {
                    _localMultiKillCount = 1;
                }
                _lastPlayerKillUnscaledTime = now;
                multiKillCount = _localMultiKillCount;
            }

            // 1. Kinetic spring-animated Hitmarker + Armor Shield / Cracked Shield + Lower-Center Kill Banner
            string labelName = !string.IsNullOrEmpty(targetName) ? targetName : result.TargetName;
            TacOpsHudController.Instance?.ShowHitmarker(
                isHeadshot,
                isArmorHit,
                result.Killed,
                result.ScoreAwarded,
                isArmorBreak,
                isHelmetBreak,
                labelName,
                multiKillCount);

            // 2. Differentiated daylight-readable Enemy Hit VFX (crimson micro-mist, cyan ceramic armor sparks, shattering armor break, gold-crimson headshot)
            bool spawnedEnemyVfx = false;
            if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
            {
                vfxMgr.SpawnEnemyHitFeedback(hitPoint, hitNormal, isHeadshot, isArmorHit, result.Killed, isArmorBreak);
                spawnedEnemyVfx = true;
            }

            // 3. Dedicated non-starved V10 2D tactile audio feedback + pitch escalation + armor shatter + multi-kill chime
            TacOpsAudioManager audioMgr = ResolveAudioManager();
            if (audioMgr != null)
            {
                audioMgr.PlayHitFeedbackV10(isHeadshot, isArmorHit, result.Killed, -1, multiKillCount);
                if (isArmorBreak)
                {
                    audioMgr.PlayArmorBreakV10(isHelmetBreak);
                }
            }
            else if (result.Killed)
            {
                if (isHeadshot)
                {
                    TacOpsServices.Audio?.PlayUI(SoundEventId.HitmarkerHeadshot, 1.0f);
                    TacOpsServices.Audio?.PlayUI(SoundEventId.KillConfirm, 0.95f);
                }
                else
                {
                    TacOpsServices.Audio?.PlayUI(SoundEventId.KillConfirm, 0.92f);
                }
            }
            else if (isHeadshot)
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.HitmarkerHeadshot, 0.95f);
            }
            else
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.HitmarkerBody, 0.85f);
            }

            // 4. Instant Kill-Confirm inward FOV pulse (-1.6 / -2.15 deg spring rebound — zero input freeze!)
            if (result.Killed)
            {
                if (cameraRig != null)
                {
                    cameraRig.AddKillConfirmPunch(isHeadshot);
                }
                else if (isHeadshot)
                {
                    TacOpsEvents.RaiseHitstopRequested(0f, headshotKillFovPunchDegrees);
                }

                if (isHeadshot && headshotKillHitstopSeconds > 0.001f)
                {
                    // Legacy serialized prefab guard: suppress Time.timeScale freeze in favor of zero-freeze spring pulse
                    headshotKillHitstopSeconds = 0f;
                }
            }

            return spawnedEnemyVfx;
        }

        private static float GetWeaponRagdollImpulseScale(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M870:  return 1.55f;
                case WeaponId.SR7:   return 1.68f;
                case WeaponId.HC50:  return 1.48f;
                case WeaponId.KR76:  return 1.24f;
                case WeaponId.MG55:  return 1.22f;
                case WeaponId.M4A1:  return 1.10f;
                case WeaponId.M1911: return 1.02f;
                case WeaponId.MP7:   return 0.98f;
                default:             return 1.05f;
            }
        }

        private void ApplyShotRecoil(WeaponDataSO data, float adsBlend)
        {
            if (cameraRig == null) return;

            float pitchKick;
            float yawKick;

            if (data.RecoilPattern != null && data.RecoilPattern.Length > 0)
            {
                Vector2 sample = data.RecoilPattern[_burstShotIndex % data.RecoilPattern.Length];
                pitchKick = sample.x * Random.Range(0.92f, 1.08f);
                yawKick = sample.y + Random.Range(-0.10f, 0.10f);
            }
            else
            {
                pitchKick = Random.Range(data.RecoilPitchMin, data.RecoilPitchMax);
                yawKick = Random.Range(data.RecoilYawMin, data.RecoilYawMax);
            }

            _burstShotIndex++;

            float stanceScale = Mathf.Lerp(1f, data.AdsRecoilMultiplier, adsBlend);
            if (playerMotor != null && playerMotor.IsCrouching)
            {
                stanceScale *= 0.82f;
            }

            cameraRig.AddRecoil(
                pitchKick * stanceScale,
                yawKick * stanceScale,
                data.RecoilSnappiness,
                data.RecoilRecoverySpeed);
        }

        private bool CanStartReload()
        {
            if (_isReloading || _activeSlot == null || _activeSlot.Data == null) return false;
            return _activeSlot.AmmoInMag < _activeSlot.Data.MagazineSize && _activeSlot.ReserveAmmo > 0;
        }

        private void StartReload()
        {
            CancelPendingAutoReload();
            WeaponDataSO data = _activeSlot.Data;
            _isReloading = true;
            _isEmptyReload = _activeSlot.AmmoInMag <= 0;
            _reloadDuration = _isEmptyReload ? data.EmptyReloadSeconds : data.TacticalReloadSeconds;
            _reloadTimer = 0f;
            _reloadAmmoCommitted = false;
            _playedMagOutSfx = false;
            _playedMagInSfx = false;
            _playedBoltRackSfx = false;
            _shotgunReloadShellCuesPlayed = 0;
            _pendingPumpRackTimer = 0f;
            _isAiming = false;
            _fireBufferTimer = 0f;
            ClearSniperScopeState(resetZoom: false);

            // Keep full sprint momentum while reloading (clear any lingering post-shot sprint lockout)
            playerMotor?.AllowSprintDuringReload();
            weaponRig?.StartReload(_isEmptyReload, _reloadDuration);
            PublishWeaponHud();
        }

        /// <summary>
        /// Called by <see cref="TacOpsViewmodelAnimEventRelay"/> when a baked AnimationEvent fires on a reload or Fire_Pump clip.
        /// Deduplicated against the timer fallback so every foley cue plays once at exact mechanical timing.
        /// </summary>
        public void HandleReloadFoleyEvent(string foleyTag)
        {
            if (_activeSlot == null || _activeSlot.Data == null || string.IsNullOrEmpty(foleyTag))
            {
                return;
            }

            // M870 Fire_Pump & Empty-Reload pump-rack events can fire both during Fire_Pump and Reload!
            if (string.Equals(foleyTag, "PumpBack", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "PumpForward", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "PumpRack", System.StringComparison.OrdinalIgnoreCase))
            {
                _pendingPumpRackTimer = 0f;
                if (_isReloading) _playedBoltRackSfx = true;
                PlayPumpRackDeduplicated(0.92f);
                return;
            }

            if (!_isReloading)
            {
                return;
            }

            WeaponDataSO data = _activeSlot.Data;
            if (string.Equals(foleyTag, "ShellIn", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "ShellInsert", System.StringComparison.OrdinalIgnoreCase))
            {
                PlayShellInsertDeduplicated(0.90f);
                _shotgunReloadShellCuesPlayed++;
                _playedMagInSfx = true;
                return;
            }

            if (string.Equals(foleyTag, "MagOut", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "CoverOpen", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "BoxOut", System.StringComparison.OrdinalIgnoreCase))
            {
                if (!_playedMagOutSfx)
                {
                    _playedMagOutSfx = true;
                    PlayWeaponReloadPhaseSfx(data, "MagOut", data.ReloadMagOutSound, 0.86f);
                }
            }
            else if (string.Equals(foleyTag, "MagIn", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "BoxIn", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "BeltLoad", System.StringComparison.OrdinalIgnoreCase))
            {
                if (!_playedMagInSfx)
                {
                    _playedMagInSfx = true;
                    PlayWeaponReloadPhaseSfx(data, "MagIn", data.ReloadMagInSound, 0.90f);
                }
            }
            else if (string.Equals(foleyTag, "BoltSlap", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "BoltRack", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "SlideRelease", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "Bolt", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(foleyTag, "CoverClose", System.StringComparison.OrdinalIgnoreCase))
            {
                if (_isEmptyReload && !_playedBoltRackSfx)
                {
                    _playedBoltRackSfx = true;
                    PlayBoltOrSlideReleaseSfx(data);
                }
            }
        }

        private static TacOpsAudioManager ResolveAudioManager()
        {
            return (TacOpsServices.Audio as TacOpsAudioManager) ?? TacOpsAudioManager.Instance;
        }

        private static string ResolveWeaponCode(WeaponDataSO data)
        {
            if (data == null)
            {
                return "VX4";
            }

            if (!string.IsNullOrEmpty(data.WeaponCode))
            {
                return data.WeaponCode;
            }

            return TacOpsWeaponPresets.GetWeaponCode(data.WeaponId);
        }

        private void PlayWeaponFireSfx(WeaponDataSO data, Vector3 muzzlePos)
        {
            if (data == null)
            {
                return;
            }

            string code = ResolveWeaponCode(data);
            TacOpsAudioManager audioMgr = ResolveAudioManager();
            if (audioMgr != null)
            {
                audioMgr.PlayWeaponFireByCode(code, muzzlePos, true, 1.0f);
                return;
            }

            if (data.WeaponId == WeaponId.M870)
            {
                TacOpsBreachAudio.Play(TacOpsBreachAudio.ShotM870, muzzlePos, 1.0f);
            }
            else
            {
                TacOpsServices.Audio?.PlayWeaponShot(data.WeaponId, muzzlePos, true);
            }
        }

        private void PlayWeaponEquipSfx(WeaponDataSO data, float volumeScale)
        {
            TacOpsAudioManager audioMgr = ResolveAudioManager();
            if (audioMgr != null && data != null)
            {
                audioMgr.PlayWeaponEquipByCode(ResolveWeaponCode(data), transform.position, true, volumeScale);
                return;
            }

            TacOpsServices.Audio?.PlayOneShot(SoundEventId.WeaponEquip, transform.position, volumeScale, Random.Range(0.96f, 1.04f));
        }

        private void PlayWeaponReloadPhaseSfx(WeaponDataSO data, string phase, SoundEventId fallbackEvent, float volumeScale)
        {
            TacOpsAudioManager audioMgr = ResolveAudioManager();
            if (audioMgr != null && data != null)
            {
                audioMgr.PlayWeaponReloadByCode(ResolveWeaponCode(data), phase, transform.position, true, volumeScale);
                return;
            }

            TacOpsServices.Audio?.PlayOneShot(fallbackEvent, transform.position, volumeScale, Random.Range(0.97f, 1.03f));
        }

        private void PlayPumpRackDeduplicated(float volumeScale)
        {
            if (Time.time - _lastPumpRackSfxTime < 0.34f)
            {
                return;
            }
            _lastPumpRackSfxTime = Time.time;
            TacOpsAudioManager audioMgr = ResolveAudioManager();
            if (audioMgr != null && audioMgr.HasWeaponBank("B12"))
            {
                audioMgr.PlayWeaponReloadByCode("B12", "PumpRack", transform.position, true, volumeScale);
                return;
            }
            TacOpsBreachAudio.Play(TacOpsBreachAudio.PumpRack, transform.position, volumeScale);
        }

        private void PlayShellInsertDeduplicated(float volumeScale)
        {
            if (Time.time - _lastShellInsertSfxTime < 0.08f)
            {
                return;
            }
            _lastShellInsertSfxTime = Time.time;
            TacOpsAudioManager audioMgr = ResolveAudioManager();
            if (audioMgr != null && audioMgr.HasWeaponBank("B12"))
            {
                audioMgr.PlayWeaponReloadByCode("B12", "ShellInsert", transform.position, true, volumeScale);
                return;
            }
            TacOpsBreachAudio.Play(TacOpsBreachAudio.ShellInsert, transform.position, volumeScale);
        }

        /// <summary>
        /// Called by <see cref="TacOpsViewmodelAnimEventRelay"/> at the exact mid-reload mechanical commit beat.
        /// Commits magazine ammo immediately (while settle animation finishes cleanly) with full end-of-timer fallback.
        /// </summary>
        public void HandleReloadAmmoCommittedEvent()
        {
            if (!_isReloading || _reloadAmmoCommitted || _activeSlot == null || _activeSlot.Data == null)
            {
                return;
            }

            CommitReloadAmmo();
            PublishWeaponHud();
        }

        private void CommitReloadAmmo()
        {
            if (_reloadAmmoCommitted || _activeSlot == null || _activeSlot.Data == null)
            {
                return;
            }

            WeaponDataSO data = _activeSlot.Data;
            int needed = data.MagazineSize - _activeSlot.AmmoInMag;
            int loaded = Mathf.Min(needed, _activeSlot.ReserveAmmo);
            _activeSlot.AmmoInMag += loaded;
            _activeSlot.ReserveAmmo -= loaded;
            _reloadAmmoCommitted = true;
            UpdateSlideLockVisual();
        }

        private void TickReload(float dt)
        {
            WeaponDataSO data = _activeSlot.Data;
            _reloadTimer += dt;
            float t = Mathf.Clamp01(_reloadTimer / Mathf.Max(0.1f, _reloadDuration));

            weaponRig?.SetReloadState(true, _isEmptyReload, t);

            // Timer fallback thresholds (with a slight grace offset when skinned Animator events drive exact beats)
            bool usingSkinnedAnim = weaponRig != null && weaponRig.UsingSkinnedAnimator;
            float magOutFallback = usingSkinnedAnim ? (_isEmptyReload ? 0.16f : 0.19f) : 0.16f;
            float magInFallback = usingSkinnedAnim ? (_isEmptyReload ? 0.50f : 0.63f) : 0.58f;
            float boltFallback = usingSkinnedAnim ? 0.78f : 0.80f;

            if (data.WeaponId == WeaponId.M870)
            {
                // M870 tube shell-insert & empty combat-load rack fallbacks when clip events aren't present
                if (_shotgunReloadShellCuesPlayed == 0 && t >= 0.24f)
                {
                    _shotgunReloadShellCuesPlayed = 1;
                    PlayShellInsertDeduplicated(0.88f);
                }
                else if (_shotgunReloadShellCuesPlayed == 1 && t >= 0.56f)
                {
                    _shotgunReloadShellCuesPlayed = 2;
                    PlayShellInsertDeduplicated(0.90f);
                }
                if (_isEmptyReload && !_playedBoltRackSfx && t >= 0.42f)
                {
                    _playedBoltRackSfx = true;
                    PlayPumpRackDeduplicated(0.94f);
                }
            }
            else
            {
                if (!_playedMagOutSfx && t >= magOutFallback)
                {
                    _playedMagOutSfx = true;
                    PlayWeaponReloadPhaseSfx(data, "MagOut", data.ReloadMagOutSound, 0.86f);
                }

                if (!_playedMagInSfx && t >= magInFallback)
                {
                    _playedMagInSfx = true;
                    PlayWeaponReloadPhaseSfx(data, "MagIn", data.ReloadMagInSound, 0.90f);
                }

                if (_isEmptyReload && !_playedBoltRackSfx && t >= boltFallback)
                {
                    _playedBoltRackSfx = true;
                    PlayBoltOrSlideReleaseSfx(data);
                }
            }

            // Full timer fallback ensures reload can NEVER soft-lock even if an AnimationEvent was skipped!
            if (t >= 1f)
            {
                CommitReloadAmmo();
                _isReloading = false;
                _isEmptyReload = false;
                _reloadTimer = 0f;
                weaponRig?.FinishReload();
                UpdateSlideLockVisual();
            }

            PublishWeaponHud();
        }

        private void PlayBoltOrSlideReleaseSfx(WeaponDataSO data)
        {
            TacOpsAudioManager audioMgr = ResolveAudioManager();
            if (audioMgr != null && data != null)
            {
                string phase = (data.WeaponId == WeaponId.M1911 || data.WeaponId == WeaponId.HC50)
                    ? "SlideRelease"
                    : "Bolt";
                audioMgr.PlayWeaponReloadByCode(ResolveWeaponCode(data), phase, transform.position, true, 0.92f);
                return;
            }

            TacOpsServices.Audio?.PlayOneShot(data.ReloadBoltSound, transform.position, 0.90f, Random.Range(0.98f, 1.02f));
        }

        private void CancelPendingAutoReload()
        {
            _autoReloadPending = false;
            _autoReloadTimer = 0f;
        }

        private void CancelReload()
        {
            CancelPendingAutoReload();
            _isReloading = false;
            _isEmptyReload = false;
            _reloadTimer = 0f;
            _reloadAmmoCommitted = false;
            weaponRig?.CancelReload();
        }

        private void StartMeleeBash()
        {
            CancelPendingAutoReload();
            if (_isReloading) CancelReload();
            ClearSniperScopeState(resetZoom: false);
            _isSwapping = false;
            _isAiming = false;
            _isMeleeActive = true;
            _meleeTimer = 0f;
            _meleeHitEvaluated = false;
            _meleeCooldownTimer = meleeCooldown;

            Transform eye = aimOrigin != null ? aimOrigin : transform;
            playerMotor?.ApplyMeleeLunge(eye.forward, meleeLungeSpeed);
            weaponRig?.SetMeleeState(true, 0f);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.MeleeSwing, transform.position, 0.9f, Random.Range(0.95f, 1.06f));
        }

        private void TickMelee(float dt)
        {
            _meleeTimer += dt;
            float t = Mathf.Clamp01(_meleeTimer / Mathf.Max(0.15f, meleeDuration));
            weaponRig?.SetMeleeState(true, t);

            if (!_meleeHitEvaluated && t >= meleeHitTimeNormalized)
            {
                _meleeHitEvaluated = true;
                EvaluateMeleeImpact();
            }

            if (t >= 1f)
            {
                _isMeleeActive = false;
                weaponRig?.SetMeleeState(false, 0f);
            }
        }

        private void EvaluateMeleeImpact()
        {
            Transform eye = aimOrigin != null ? aimOrigin : transform;
            if (!Physics.SphereCast(
                eye.position,
                meleeSphereRadius,
                eye.forward,
                out RaycastHit hit,
                meleeRange,
                TacOpsLayers.PlayerBulletHitMask,
                QueryTriggerInteraction.Ignore))
            {
                return;
            }

            TacOpsHitbox hitbox = hit.collider.GetComponent<TacOpsHitbox>();
            TacOpsEnemyAI enemyAi = hitbox != null ? hitbox.Owner : hit.collider.GetComponentInParent<TacOpsEnemyAI>();
            IDamageable damageable = hitbox != null
                ? (IDamageable)hitbox
                : (hit.collider.GetComponent<IDamageable>() ?? hit.collider.GetComponentInParent<IDamageable>());

            SurfaceType surface = ResolveSurfaceType(hit.collider);
            bool spawnedEnemyVfx = false;
            TacOpsDestructibleCell meleeCell = hit.collider != null
                ? hit.collider.GetComponent<TacOpsDestructibleCell>()
                : null;
            bool meleeShatteredCell = meleeCell != null && meleeCell.IsBroken;

            if (damageable != null && damageable.IsAlive)
            {
                DamageInfo info = new DamageInfo
                {
                    Amount = meleeDamage,
                    Point = hit.point,
                    Normal = hit.normal,
                    Direction = eye.forward,
                    Impulse = 26f,
                    HitZone = hitbox != null ? hitbox.HitZone : HitZone.Torso,
                    WeaponId = WeaponId.Melee,
                    SourcePosition = eye.position,
                    Attacker = gameObject,
                    IsPlayerSource = true,
                    IsExplosive = false,
                    IsMelee = true
                };

                HitResult result = damageable.ApplyDamage(info);
                if (meleeCell != null && (result.Killed || meleeCell.IsBroken))
                {
                    meleeShatteredCell = true;
                }
                if (result.Accepted)
                {
                    surface = result.SurfaceType;
                    bool isEnemyHit = enemyAi != null;
                    bool isHeadshot = result.IsHeadshot || result.HitZone == HitZone.Head || result.HitZone == HitZone.ArmorVisor;
                    bool hasFreshEnemyArmor = isEnemyHit && enemyAi.LastHitFrame == Time.frameCount;
                    bool isArmorBreak = hasFreshEnemyArmor && enemyAi.LastHitBrokeArmor;
                    bool isHelmetBreak = hasFreshEnemyArmor && enemyAi.LastHitBrokeHelmet;
                    bool isArmorHit = hasFreshEnemyArmor
                        ? enemyAi.LastHitWasArmor
                        : ((hitbox != null && hitbox.IsArmorZone)
                            || result.HitZone == HitZone.ArmorVisor
                            || (enemyAi != null && enemyAi.HasHeavyArmor && result.HitZone == HitZone.Torso));

                    spawnedEnemyVfx = TriggerHitConfirmationFeedback(
                        in result,
                        hit.point,
                        hit.normal,
                        isEnemyHit,
                        isHeadshot,
                        isArmorHit,
                        isArmorBreak,
                        isHelmetBreak,
                        isEnemyHit ? enemyAi.Callsign : result.TargetName);
                    if (isEnemyHit)
                    {
                        TacOpsEvents.RaiseHitConfirmed(result);
                    }
                }
            }

            TacOpsServices.Audio?.PlayOneShot(SoundEventId.MeleeHit, hit.point, 0.95f, Random.Range(0.95f, 1.05f));
            if (!spawnedEnemyVfx)
            {
                if (TacOpsServices.Vfx is TacOpsVfxManager meleeVfxMgr)
                {
                    meleeVfxMgr.SpawnImpact(hit.point, hit.normal, surface, isPlayerShot: true, spawnDecal: !meleeShatteredCell);
                }
                else if (!meleeShatteredCell)
                {
                    TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, surface);
                }
            }
            cameraRig?.AddTrauma(0.24f);
        }

        private void StartCookingGrenade()
        {
            CancelPendingAutoReload();
            if (_isReloading) CancelReload();
            ClearSniperScopeState(resetZoom: false);
            _isSwapping = false;
            _isAiming = false;
            _isCookingGrenade = true;
            _isThrowingGrenade = false;
            _grenadeFuseRemaining = fragFuseSeconds;
            _grenadeThrowTimer = 0f;

            playerMotor?.CancelSprintForCombat();
            weaponRig?.SetGrenadeState(true, true, 0f);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.GrenadePin, transform.position, 0.85f, 1f);
        }

        private void TickGrenade(float dt)
        {
            if (_isCookingGrenade)
            {
                _grenadeFuseRemaining -= dt;
                weaponRig?.SetGrenadeState(true, true, 0f);

                bool released = playerInput.GrenadeReleasedThisFrame
                    || (!playerInput.GrenadeHeld && _grenadeFuseRemaining < fragFuseSeconds - 0.12f);

                if (released || _grenadeFuseRemaining <= 0.12f)
                {
                    ReleaseCookedGrenade();
                }
            }
            else if (_isThrowingGrenade)
            {
                _grenadeThrowTimer += dt;
                float t = Mathf.Clamp01(_grenadeThrowTimer / Mathf.Max(0.12f, fragThrowRecoverySeconds));
                weaponRig?.SetGrenadeState(true, false, t);

                if (t >= 1f)
                {
                    _isThrowingGrenade = false;
                    weaponRig?.SetGrenadeState(false, false, 0f);
                }
            }
        }

        private void ReleaseCookedGrenade()
        {
            _isCookingGrenade = false;
            _isThrowingGrenade = true;
            _grenadeThrowTimer = 0f;
            _fragCount = Mathf.Max(0, _fragCount - 1);

            Transform eye = aimOrigin != null ? aimOrigin : transform;
            Vector3 spawnPos = eye.position + eye.forward * 0.55f - eye.up * 0.08f + eye.right * 0.10f;
            Quaternion spawnRot = eye.rotation;

            TacOpsFragGrenade grenade;
            if (fragGrenadePrefab != null)
            {
                GameObject go = Instantiate(fragGrenadePrefab, spawnPos, spawnRot);
                grenade = go.GetComponent<TacOpsFragGrenade>() ?? go.AddComponent<TacOpsFragGrenade>();
            }
            else
            {
                grenade = TacOpsFragGrenade.CreateFallbackGrenade(spawnPos, spawnRot);
            }

            Vector3 playerVel = playerMotor != null ? playerMotor.Velocity : Vector3.zero;
            Vector3 throwVelocity = eye.forward * fragThrowSpeed
                + Vector3.up * fragThrowUpwardBoost
                + playerVel * 0.35f;
            Vector3 spin = eye.right * 8.5f + Vector3.up * 3.2f;

            grenade.Initialize(gameObject, true, Mathf.Max(0.1f, _grenadeFuseRemaining), throwVelocity, spin);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.MeleeSwing, transform.position, 0.55f, 1.15f);
            PublishWeaponHud();
        }

        private void UpdateAdsAndSpread(float dt)
        {
            WeaponDataSO data = _activeSlot != null ? _activeSlot.Data : null;
            if (data == null) return;

            bool canAim = !_isReloading
                && !_isSwapping
                && !_isMeleeActive
                && !_isCookingGrenade
                && !_isThrowingGrenade
                && (playerMotor == null || !playerMotor.IsVaulting)
                && (_physicsGrabAndKick == null || !_physicsGrabAndKick.IsHoldingProp);

            _wasAiming = _isAiming;
            _isAiming = canAim && playerInput != null && playerInput.AimHeld;

            if (_isAiming && !_wasAiming)
            {
                playerMotor?.CancelSprintForCombat();
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.42f, 1.05f);
            }
            else if (!_isAiming && _wasAiming)
            {
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.30f, 0.90f);
            }

            weaponRig?.SetAdsTarget(_isAiming, data.AdsTransitionSeconds);
            float adsBlend = weaponRig != null ? weaponRig.AdsVisualBlend : (_isAiming ? 1f : 0f);
            float rawAds = weaponRig != null ? weaponRig.AdsRawProgress : (_isAiming ? 1f : 0f);

            if (weaponRig == null)
            {
                if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
                {
                    vfxMgr.SetMuzzleAdsBlend(adsBlend);
                }
                TacOpsHudController.Instance?.SetAdsBlend(adsBlend);
            }

            playerMotor?.SetCombatStance(_isAiming, adsBlend, data.AdsMoveSpeedMultiplier);
            float baseHipFov = cameraRig != null ? cameraRig.BaseHipFov : 78f;

            bool isMagnifiedScope = data.OpticType == OpticType.MagnifiedScope || data.WeaponId == WeaponId.SR7;
            if (isMagnifiedScope)
            {
                // True 3D Dual-Render PiP Optical Scope:
                // - ViewmodelCamera ALWAYS stays enabled (3D scope housing, turrets & bubble level stay visible!).
                // - ScopeRenderCamera activates ONLY while rawAds > 0.04 (0 GPU cost in hipfire) and renders true 4x/8x zoom into RT_SR7_PiPScope.
                // - MainCamera stays un-zoomed 1x daylight world (gentle focus pull 78 -> 66 deg + subtle peripheral Gaussian DOF).
                float scopeAlpha = _isAiming
                    ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.68f, rawAds))
                    : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.26f, 0.60f, rawAds));
                _scopeOverlayAlpha = scopeAlpha;

                if (!_isScopeOverlayActive && _isAiming && rawAds >= 0.42f)
                {
                    _isScopeOverlayActive = true;
                }
                else if (_isScopeOverlayActive && ((!_isAiming && rawAds < 0.38f) || rawAds < 0.25f))
                {
                    _isScopeOverlayActive = false;
                }

                // NEVER hide 3D viewmodel during PiP sniper ADS
                weaponRig?.SetScopeOverlayHidden(false);
                weaponRig?.SetPipScopeInput(playerInput != null ? playerInput.Move.x : 0f);

                float activeZoom = _sr7HighZoomActive ? 8.0f : 4.0f;
                float scopeZoomFov = Mathf.Clamp(baseHipFov / activeZoom, 8.5f, 26f);
                float unzoomedFocusFov = Mathf.Clamp(baseHipFov - 12f, 58f, 74f);
                float peripheralDofWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.92f, adsBlend));
                bool pipCamActive = rawAds > 0.04f && canAim;

                cameraRig?.SetAdsState(adsBlend, unzoomedFocusFov, data.ViewmodelAdsFov, adsBlend);
                cameraRig?.SetPipScopeState(pipCamActive, scopeZoomFov, adsBlend, peripheralDofWeight);

                // [Shift] Hold Breath steady aim while scoped (0 conflict with Sprint-While-Reloading because motor disables sprint in ADS)
                bool wantsHoldBreath = _isScopeOverlayActive && _isAiming && playerInput != null && playerInput.SprintHeld;
                if (wantsHoldBreath && !_scopeBreathExhausted && _scopeBreathStamina > 0.01f)
                {
                    _isHoldingBreath = true;
                    _scopeBreathStamina = Mathf.Max(0f, _scopeBreathStamina - 0.25f * dt);
                    _scopeBreathRegenDelayTimer = 0.45f;
                    if (_scopeBreathStamina <= 0.005f)
                    {
                        _scopeBreathExhausted = true;
                        _isHoldingBreath = false;
                    }
                }
                else
                {
                    _isHoldingBreath = false;
                    if (_scopeBreathRegenDelayTimer > 0f)
                    {
                        _scopeBreathRegenDelayTimer = Mathf.Max(0f, _scopeBreathRegenDelayTimer - dt);
                    }
                    else if (_scopeBreathStamina < 1f)
                    {
                        _scopeBreathStamina = Mathf.Min(1f, _scopeBreathStamina + 0.33f * dt);
                        if (_scopeBreathExhausted && _scopeBreathStamina >= 0.30f)
                        {
                            _scopeBreathExhausted = false;
                        }
                    }
                }

                cameraRig?.SetScopeSwayState(
                    scopeAlpha,
                    _isHoldingBreath,
                    _scopeBreathExhausted,
                    playerMotor != null && playerMotor.IsCrouching,
                    playerMotor != null ? playerMotor.PlanarSpeedNormalized : 0f);

                TacOpsHudController.Instance?.SetSniperScopeState(
                    active: scopeAlpha > 0.002f,
                    alpha: scopeAlpha,
                    rawAdsProgress: rawAds,
                    isEntering: _isAiming,
                    zoomFactor: activeZoom,
                    breathStamina: _scopeBreathStamina,
                    isHoldingBreath: _isHoldingBreath,
                    isBreathExhausted: _scopeBreathExhausted,
                    lookDelta: playerInput != null ? playerInput.Look : Vector2.zero,
                    moveX: playerInput != null ? playerInput.Move.x : 0f,
                    swayDeg: cameraRig != null ? cameraRig.CurrentScopeSwayDegrees : Vector2.zero);
            }
            else
            {
                if (_isScopeOverlayActive || _scopeOverlayAlpha > 0.001f || _isHoldingBreath)
                {
                    ClearSniperScopeState(resetZoom: false);
                }
                else
                {
                    weaponRig?.SetScopeOverlayHidden(false);
                    cameraRig?.SetScopeSwayState(0f, false, false, false, 0f);
                    cameraRig?.SetPipScopeState(false, 19.5f, 0f, 0f);
                }

                // Recover sniper breath stamina smoothly while using other weapons
                if (_scopeBreathRegenDelayTimer > 0f)
                {
                    _scopeBreathRegenDelayTimer = Mathf.Max(0f, _scopeBreathRegenDelayTimer - dt);
                }
                else if (_scopeBreathStamina < 1f)
                {
                    _scopeBreathStamina = Mathf.Min(1f, _scopeBreathStamina + 0.33f * dt);
                    if (_scopeBreathExhausted && _scopeBreathStamina >= 0.30f)
                    {
                        _scopeBreathExhausted = false;
                    }
                }

                float computedAdsWorldFov = TacOpsWeaponPresets.ComputeAdsWorldFov(baseHipFov, data);
                cameraRig?.SetAdsState(adsBlend, computedAdsWorldFov, data.ViewmodelAdsFov);
            }

            // Bloom decay
            if (_bloomSpreadDegrees > 0f)
            {
                _bloomSpreadDegrees = Mathf.Max(0f, _bloomSpreadDegrees - data.SpreadRecoveryPerSecond * dt);
            }

            // Dynamic spread calculation (tactical laser grants 25% hipfire spread reduction while active)
            float laserHipMult = (tacticalLaser != null && tacticalLaser.IsLaserVisuallyActive)
                ? Mathf.Lerp(tacticalLaser.HipfireSpreadMultiplier, 1f, adsBlend)
                : 1f;
            float baseSpread = Mathf.Lerp(data.HipSpreadDegrees * laserHipMult, data.AdsSpreadDegrees, adsBlend);
            float moveBonus = 0f;
            float stanceMult = 1f;

            if (playerMotor != null)
            {
                moveBonus += data.MoveSpreadDegrees * playerMotor.PlanarSpeedNormalized * Mathf.Lerp(1f, 0.25f, adsBlend) * laserHipMult;
                if (playerMotor.IsSprinting || playerMotor.IsTacticalSprinting || _sprintOutTimer > 0f)
                {
                    moveBonus += data.SprintSpreadDegrees * (1f - adsBlend);
                }
                if (!playerMotor.IsGrounded)
                {
                    moveBonus += data.AirSpreadDegrees * Mathf.Lerp(1f, 0.45f, adsBlend);
                }
                if (playerMotor.IsCrouching)
                {
                    stanceMult = 0.78f;
                }
            }

            _currentSpreadDegrees = Mathf.Clamp(
                (baseSpread + moveBonus) * stanceMult + _bloomSpreadDegrees * Mathf.Lerp(1f, 0.45f, adsBlend),
                0.05f,
                data.MaxSpreadDegrees);
        }

        /// <summary>
        /// Programmatically sets SR-7 secondary magnification (4.0x vs 8.0x) while preserving clean HUD sync.
        /// </summary>
        public void SetSniperHighZoom(bool highZoom)
        {
            _sr7HighZoomActive = highZoom;
            PublishWeaponHud();
        }

        private void ClearSniperScopeState(bool resetZoom)
        {
            _isScopeOverlayActive = false;
            _scopeOverlayAlpha = 0f;
            _isHoldingBreath = false;

            if (resetZoom)
            {
                _sr7HighZoomActive = false;
                _scopeBreathStamina = 1f;
                _scopeBreathRegenDelayTimer = 0f;
                _scopeBreathExhausted = false;
            }

            weaponRig?.SetScopeOverlayHidden(false);
            weaponRig?.SetPipScopeInput(0f);
            cameraRig?.SetScopeSwayState(0f, false, false, false, 0f);
            cameraRig?.SetPipScopeState(false, 19.5f, 0f, 0f);
            TacOpsHudController.Instance?.ClearSniperScopeImmediate();
        }

        private void PushRigLocomotionAndHud()
        {
            if (weaponRig != null && playerMotor != null && playerInput != null)
            {
                weaponRig.SetLocomotionState(
                    playerInput.Look,
                    playerMotor.BobPhase,
                    playerMotor.PlanarSpeedNormalized,
                    playerMotor.IsGrounded,
                    playerMotor.IsSprinting,
                    playerMotor.IsTacticalSprinting,
                    playerMotor.IsSliding,
                    playerMotor.SlideRollSign);

                weaponRig.SetExtendedMotionState(
                    playerInput.Move.x,
                    playerMotor.Velocity.y,
                    playerMotor.IsVaulting,
                    playerMotor.VaultNormalizedTime);

                cameraRig?.SetVaultState(
                    playerMotor.IsVaulting,
                    playerMotor.VaultNormalizedTime,
                    playerMotor.SlideRollSign);
            }

            PublishWeaponHud();
        }

        private void UpdateSlideLockVisual()
        {
            if (weaponRig == null || _activeSlot == null || _activeSlot.Data == null) return;
            WeaponId id = _activeSlot.Data.WeaponId;
            bool lockBack = (id == WeaponId.M1911 || id == WeaponId.HC50) && _activeSlot.AmmoInMag <= 0;
            weaponRig.SetSlideLockedBack(lockBack);
        }

        private void PublishWeaponHud()
        {
            if (_activeSlot == null || _activeSlot.Data == null)
            {
                return;
            }

            WeaponDataSO data = _activeSlot.Data;
            float adsBlend = weaponRig != null ? weaponRig.AdsVisualBlend : (_isAiming ? 1f : 0f);
            float reloadProgress = _isReloading && _reloadDuration > 0.01f
                ? Mathf.Clamp01(_reloadTimer / _reloadDuration)
                : 0f;

            int lowThreshold = Mathf.Max(1, Mathf.CeilToInt(data.MagazineSize * 0.25f));
            WeaponHudState hud = new WeaponHudState
            {
                WeaponId = data.WeaponId,
                WeaponName = TacOpsWeaponPresets.GetCleanDisplayName(data.WeaponId),
                WeaponCode = ResolveWeaponCode(data),
                Category = data.Category,
                OpticType = data.OpticType,
                OpticZoomFactor = ActiveScopeZoomFactor,
                Slot = data.Slot,
                SlotIndex = data.ArmorySlotNumber > 0 ? data.ArmorySlotNumber : TacOpsWeaponPresets.GetSlotNumber(data.WeaponId),
                FireMode = _activeSlot.CurrentFireMode,
                SupportsAutoToggle = data.SupportsAutoToggle,
                AmmoInMag = _activeSlot.AmmoInMag,
                MagCapacity = data.MagazineSize,
                ReserveAmmo = _activeSlot.ReserveAmmo,
                MaxReserveAmmo = data.MaxReserveAmmo,
                FragCount = _fragCount,
                MaxFrags = maxFrags,
                IsReloading = _isReloading,
                ReloadProgress = reloadProgress,
                IsAiming = _isAiming,
                AdsBlend = adsBlend,
                SpreadDegrees = _currentSpreadDegrees,
                LowAmmo = _activeSlot.AmmoInMag > 0 && _activeSlot.AmmoInMag <= lowThreshold,
                EmptyAmmo = _activeSlot.AmmoInMag <= 0,
                LaserEnabled = tacticalLaser != null && tacticalLaser.IsLaserEnabled
            };

            TacOpsEvents.RaiseWeaponHudUpdated(hud);
        }

        private void HandleMatchSettingsChanged()
        {
            if (TacOpsMatchSettings.IsFullArsenalUnlocked)
            {
                UnlockAllArsenalWeapons(equipPrimaryIfStarter: _activeSlot == null || _activeSlot == _pistolSlot);
            }
        }

        private void HandleSettingsChanged(UserSettingsData settings)
        {
            _autoReloadEnabled = settings.AutoReload;
            if (!_autoReloadEnabled)
            {
                CancelPendingAutoReload();
            }
        }

        private void HandleLoadoutChanged(LoadoutSelection selection)
        {
            bool primaryChanged = _activeLoadout.PrimaryWeapon != selection.PrimaryWeapon;
            _activeLoadout = selection;
            if (primaryChanged)
            {
                ApplyLoadoutInternal(selection, _currentGameState != GameState.Playing);
            }
            else
            {
                weaponRig?.ApplyReticleColor(selection.ReticleColor);
            }
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next != GameState.Playing)
            {
                ClearSniperScopeState(resetZoom: next != GameState.Paused);
            }
            if (next == GameState.Playing && (previous == GameState.Title || previous == GameState.Loadout || previous == GameState.Victory || previous == GameState.Defeat))
            {
                if (TacOpsServices.GameLoop != null)
                {
                    _activeLoadout = TacOpsServices.GameLoop.ActiveLoadout;
                    _autoReloadEnabled = TacOpsServices.GameLoop.CurrentSettings.AutoReload;
                }
                _localMultiKillCount = 0;
                _lastPlayerKillUnscaledTime = -99f;
                ApplyLoadoutInternal(_activeLoadout, true);
                tacticalLaser?.ResetForMatch();
                PublishWeaponHud();
            }
        }

        private void HandleResupplyCompleted()
        {
            if (_lastDirectRefillFrame != Time.frameCount)
            {
                RefillAllAmmoAndEquipment();
            }
        }

        private static Vector3 ApplyBuckshotPelletDirection(Vector3 forward, float spreadDegrees, int pelletIndex, int totalPellets)
        {
            if (spreadDegrees <= 0.001f)
            {
                return forward.normalized;
            }

            float maxTan = Mathf.Tan(spreadDegrees * Mathf.Deg2Rad);
            Vector2 disk;
            if (pelletIndex == 0)
            {
                // Tight core pellet near center of spread circle
                disk = Random.insideUnitCircle * (maxTan * 0.24f);
            }
            else
            {
                // Stratified angular ring so all 8 buckshot tracers fan out evenly with organic scatter
                int ringCount = Mathf.Max(1, totalPellets - 1);
                float baseAngle = ((pelletIndex - 1) / (float)ringCount) * Mathf.PI * 2f;
                float angleJitter = Random.Range(-0.22f, 0.22f);
                float radius = maxTan * Random.Range(0.46f, 0.98f);
                disk = new Vector2(Mathf.Cos(baseAngle + angleJitter), Mathf.Sin(baseAngle + angleJitter)) * radius;
            }

            Quaternion basis = Quaternion.LookRotation(forward);
            Vector3 localDir = new Vector3(disk.x, disk.y, 1f).normalized;
            return (basis * localDir).normalized;
        }

        private static Vector3 ApplySpreadToDirection(Vector3 forward, float spreadDegrees)
        {
            if (spreadDegrees <= 0.001f)
            {
                return forward.normalized;
            }

            float angleRad = spreadDegrees * Mathf.Deg2Rad;
            Vector2 disk = Random.insideUnitCircle * Mathf.Tan(angleRad);
            Quaternion basis = Quaternion.LookRotation(forward);
            Vector3 localDir = new Vector3(disk.x, disk.y, 1f).normalized;
            return (basis * localDir).normalized;
        }

        private static SurfaceType ResolveSurfaceType(Collider col)
        {
            if (col == null) return SurfaceType.Concrete;

            int layer = col.gameObject.layer;
            if (layer == TacOpsLayers.EnemyHitbox || layer == TacOpsLayers.EnemyBody || layer == TacOpsLayers.Ragdoll)
            {
                return SurfaceType.Flesh;
            }

            string colName = col.name;
            Renderer rend = col.GetComponent<Renderer>();
            string matName = rend != null && rend.sharedMaterial != null ? rend.sharedMaterial.name : string.Empty;

            if (ContainsKeyword(colName, matName, "drywall", "plaster", "gypsum", "cell_r")) return SurfaceType.Drywall;
            if (ContainsKeyword(colName, matName, "glass", "window", "lens")) return SurfaceType.Glass;
            if (ContainsKeyword(colName, matName, "wood", "crate", "pallet", "plywood", "plank", "door", "stud")) return SurfaceType.Wood;
            if (ContainsKeyword(colName, matName, "barrel", "explosive", "hazard", "fuel", "propane")) return SurfaceType.Explosive;
            if (ContainsKeyword(colName, matName, "metal", "steel", "container", "catwalk", "rail", "stair", "iron", "grate", "extinguisher", "shelf")) return SurfaceType.Metal;
            if (ContainsKeyword(colName, matName, "dirt", "sand", "gravel", "sandbag", "earth")) return SurfaceType.Dirt;

            if (layer == TacOpsLayers.Destructible || col.CompareTag(TacOpsLayers.TagDestructible))
            {
                return SurfaceType.Wood;
            }

            return SurfaceType.Concrete;
        }

        private static bool ContainsKeyword(string a, string b, params string[] keywords)
        {
            for (int i = 0; i < keywords.Length; i++)
            {
                string kw = keywords[i];
                if (!string.IsNullOrEmpty(a) && a.IndexOf(kw, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (!string.IsNullOrEmpty(b) && b.IndexOf(kw, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }
    }
}

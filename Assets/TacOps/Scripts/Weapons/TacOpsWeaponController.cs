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
    /// [7] MG-55 Squad LMG, [8] SR-7 Precision Sniper (2.6x Magnified Tactical Scope),
    /// plus cookable Frag Grenades (G), quick Melee Bash (V), Q Quick-Switch, and B Fire-Mode Toggle.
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

        [Header("Headshot Kill Hitstop")]
        [SerializeField] private float headshotKillHitstopSeconds = 0.025f;
        [SerializeField] private float headshotKillFovPunchDegrees = 2.2f;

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

        // ADS state
        private bool _isAiming;
        private bool _wasAiming;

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

            EquipSlotImmediate(slot);
            PlayWeaponEquipSfx(slot.Data, 0.85f);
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
            _isAiming = false;
            _isCookingGrenade = false;
            _isThrowingGrenade = false;
            _isMeleeActive = false;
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
        }

        private void OnDestroy()
        {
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
                if (weaponRig != null)
                {
                    weaponRig.SetAdsTarget(false, 0.12f);
                }
                if (cameraRig != null)
                {
                    cameraRig.SetAdsState(0f, 66f, 63f);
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
                    _isAiming = false;
                    _fireBufferTimer = 0f;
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

            // 3. Quick Melee Trigger (V) — interrupts reload/swap for instant CQB defense
            if (playerInput.MeleePressedThisFrame && _meleeCooldownTimer <= 0f)
            {
                StartMeleeBash();
                return;
            }

            // 4. Dedicated Frag Grenade Trigger ([G]) — Slot [3] belongs exclusively to M870 Breacher Shotgun!
            if (playerInput.GrenadePressedThisFrame && _fragCount > 0)
            {
                StartCookingGrenade();
                return;
            }

            // 5. Weapon Switching ([1]-[8] direct select owned, Q Quick-Switch, Mouse Scroll owned-only)
            HandleWeaponSwitchInput();
            if (_isSwapping)
            {
                TickWeaponSwap(dt);
                return;
            }

            // 5b. Fire-Mode Toggle ([B] Full-Auto <-> Semi on supported rifles & SMG)
            if (playerInput.FireModeTogglePressedThisFrame
                && _activeSlot.Data.SupportsAutoToggle
                && !_isReloading)
            {
                _activeSlot.CurrentFireMode = _activeSlot.CurrentFireMode == FireMode.Auto
                    ? FireMode.Semi
                    : FireMode.Auto;
                _burstShotIndex = 0;
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.48f, _activeSlot.CurrentFireMode == FireMode.Auto ? 1.24f : 1.06f);
                PublishWeaponHud();
            }

            // 6. Reload Trigger (R), Pending 0-Ammo Auto-Reload Grace Timer & Reload Progress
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
                bool sprintInterrupted = playerMotor != null && (playerMotor.IsSprinting || playerMotor.IsTacticalSprinting);
                if (!_autoReloadEnabled || sprintInterrupted || _activeSlot.AmmoInMag > 0 || _activeSlot.ReserveAmmo <= 0)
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
                // Tactical sprint cancels reload for emergency repositioning; walking/crouching continues cleanly
                if (playerMotor != null && playerMotor.IsTacticalSprinting)
                {
                    CancelReload();
                }
                else
                {
                    TickReload(dt);
                    return;
                }
            }

            // 7. Firing & Snappy Sprint-to-Fire (NEVER hard-blocks firing!)
            HandleFireInput();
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
                cameraRig?.AddTrauma(Mathf.Lerp(0.24f, 0.14f, adsBlend));
                weaponRig?.TriggerFirePumpAnimation(data.SecondsBetweenShots);
                _pendingPumpRackTimer = 0.24f;
            }
            else if (data.WeaponId == WeaponId.SR7)
            {
                cameraRig?.AddTrauma(Mathf.Lerp(0.22f, 0.12f, adsBlend));
            }
            else if (data.WeaponId == WeaponId.HC50)
            {
                cameraRig?.AddTrauma(Mathf.Lerp(0.18f, 0.11f, adsBlend));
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
            Vector3 ejectVel = eye.right * Random.Range(2.1f, 2.9f)
                + eye.up * Random.Range(0.95f, 1.55f)
                + eye.forward * Random.Range(0.65f, 1.15f)
                + playerVel * 0.4f;
            TacOpsServices.Vfx?.SpawnShellCasing(ejectPos, ejectRot, ejectVel);

            // Audio & Events — route through 8-weapon code bank with graceful fallback
            PlayWeaponFireSfx(data, muzzlePos);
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

                        float closeRangeScale = hit.distance < 12f ? 1.18f : 1.0f;
                        float zoneImpulseScale = (struckZone == HitZone.Head || struckZone == HitZone.ArmorVisor) ? 1.32f : 1.0f;

                        DamageInfo dmgInfo = new DamageInfo
                        {
                            Amount = falloffBaseDamage,
                            Point = hit.point,
                            Normal = hit.normal,
                            Direction = shotDir,
                            Impulse = data.HitImpulse * closeRangeScale * zoneImpulseScale * remainingDamageScale,
                            HitZone = struckZone,
                            WeaponId = data.WeaponId,
                            SourcePosition = rayOrigin,
                            Attacker = gameObject,
                            IsPlayerSource = true,
                            IsExplosive = false,
                            IsMelee = false
                        };

                        HitResult result = damageable.ApplyDamage(dmgInfo);
                        if (result.Accepted)
                        {
                            surface = result.SurfaceType;
                            bool isEnemyHit = enemyAi != null;
                            bool isHeadshot = result.IsHeadshot || result.HitZone == HitZone.Head || result.HitZone == HitZone.ArmorVisor;
                            bool isArmorHit = (hitbox != null && hitbox.IsArmorZone)
                                || result.HitZone == HitZone.ArmorVisor
                                || (enemyAi != null && enemyAi.HasHeavyArmor && result.HitZone == HitZone.Torso)
                                || (!isEnemyHit && (surface == SurfaceType.Metal || surface == SurfaceType.Explosive));

                            spawnedDedicatedEnemyHitVfx = TriggerHitConfirmationFeedback(
                                in result,
                                hit.point,
                                hit.normal,
                                isEnemyHit,
                                isHeadshot,
                                isArmorHit);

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
                        TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, surface);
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

                        // Spawn exit-side spark/splinter burst cleanly beyond the penetrated soft surface
                        Vector3 exitPoint = hit.point + shotDir * Mathf.Clamp(penetrable.MaxPenetrationThickness, 0.08f, 0.22f);
                        TacOpsServices.Vfx?.SpawnImpact(exitPoint, shotDir, surface);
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
            bool isArmorHit)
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

            // 1. Kinetic color-coded Hitmarker + Double-X + below-reticle Kill Pop Badge
            TacOpsHudController.Instance?.ShowHitmarker(isHeadshot, isArmorHit, result.Killed, result.ScoreAwarded);

            // 2. Daylight-readable Enemy Hit VFX (crimson mist, ceramic/metal armor sparks, headshot flash)
            bool spawnedEnemyVfx = false;
            if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
            {
                vfxMgr.SpawnEnemyHitFeedback(hitPoint, hitNormal, isHeadshot, isArmorHit, result.Killed);
                spawnedEnemyVfx = true;
            }

            // 3. Punchy 2D tactile audio feedback (Body crunch / Armor crack / Headshot dink / Kill Confirm)
            if (TacOpsServices.Audio is TacOpsAudioManager audioMgr)
            {
                audioMgr.PlayHitImpactFeedback(isHeadshot, isArmorHit, result.Killed);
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

            // 4. Physical Kill-Confirm Camera Micro-Thump + signature 25ms Headshot Kill micro-hitstop
            if (result.Killed)
            {
                if (cameraRig != null)
                {
                    cameraRig.AddKillConfirmPunch(isHeadshot);
                }

                if (isHeadshot)
                {
                    float fallbackFovPunch = cameraRig != null ? 0f : headshotKillFovPunchDegrees;
                    TacOpsEvents.RaiseHitstopRequested(headshotKillHitstopSeconds, fallbackFovPunch);
                }
            }

            return spawnedEnemyVfx;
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
                if (result.Accepted)
                {
                    surface = result.SurfaceType;
                    bool isEnemyHit = enemyAi != null;
                    bool isHeadshot = result.IsHeadshot || result.HitZone == HitZone.Head || result.HitZone == HitZone.ArmorVisor;
                    bool isArmorHit = (hitbox != null && hitbox.IsArmorZone)
                        || result.HitZone == HitZone.ArmorVisor
                        || (enemyAi != null && enemyAi.HasHeavyArmor && result.HitZone == HitZone.Torso);

                    spawnedEnemyVfx = TriggerHitConfirmationFeedback(
                        in result,
                        hit.point,
                        hit.normal,
                        isEnemyHit,
                        isHeadshot,
                        isArmorHit);
                    if (isEnemyHit)
                    {
                        TacOpsEvents.RaiseHitConfirmed(result);
                    }
                }
            }

            TacOpsServices.Audio?.PlayOneShot(SoundEventId.MeleeHit, hit.point, 0.95f, Random.Range(0.95f, 1.05f));
            if (!spawnedEnemyVfx)
            {
                TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, surface);
            }
            cameraRig?.AddTrauma(0.24f);
        }

        private void StartCookingGrenade()
        {
            CancelPendingAutoReload();
            if (_isReloading) CancelReload();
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
            float computedAdsWorldFov = TacOpsWeaponPresets.ComputeAdsWorldFov(baseHipFov, data);
            cameraRig?.SetAdsState(adsBlend, computedAdsWorldFov, data.ViewmodelAdsFov);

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
                    playerMotor.IsSliding);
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
                OpticZoomFactor = data.OpticZoomFactor,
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
            if (next == GameState.Playing && (previous == GameState.Title || previous == GameState.Loadout || previous == GameState.Victory || previous == GameState.Defeat))
            {
                if (TacOpsServices.GameLoop != null)
                {
                    _activeLoadout = TacOpsServices.GameLoop.ActiveLoadout;
                    _autoReloadEnabled = TacOpsServices.GameLoop.CurrentSettings.AutoReload;
                }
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

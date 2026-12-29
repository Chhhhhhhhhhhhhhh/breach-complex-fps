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
    /// Tactical FPS weapon controller and combat state machine with a 3-slot carry system:
    /// [1] Primary (any long gun), [2] Secondary (any 2nd long gun), [3] Pistol (P45 / HC-50),
    /// supporting the full 8-gun arsenal (P45, HC-50, PDW-7, B12, VX-4, KR-76, MG-55, SR-7),
    /// physical [T]/[Backspace] weapon drop &amp; [F] ground pickup/swap, laser-gated canted
    /// Tactical Stance ([N] or short RMB tap in Hold-to-ADS), cookable Frag Grenades (G),
    /// quick Melee Bash (V), [X] Quick-Switch, and [B] Fire-Mode / SR-7 4x-8x Zoom Toggle.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class TacOpsWeaponController : MonoBehaviour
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
        private WeaponDataSO oryxData;
        private WeaponDataSO chigurhData;

        [Header("Optional Pre-Instantiated Viewmodels (Else Spawned from WeaponDataSO.ViewmodelPrefab)")]
        [SerializeField] private GameObject m4a1ViewmodelInstance;
        [SerializeField] private GameObject mp7ViewmodelInstance;
        [SerializeField] private GameObject m1911ViewmodelInstance;
        [SerializeField] private GameObject m870ViewmodelInstance;
        [SerializeField] private GameObject hc50ViewmodelInstance;
        [SerializeField] private GameObject kr76ViewmodelInstance;
        [SerializeField] private GameObject mg55ViewmodelInstance;
        [SerializeField] private GameObject sr7ViewmodelInstance;
        private GameObject oryxViewmodelInstance;
        private GameObject chigurhViewmodelInstance;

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

        private enum IncrementalReloadPhase
        {
            None = 0,
            Start = 1,
            InsertShell = 2,
            End = 3
        }

        private sealed class LoadoutSlotState
        {
            public bool Occupied;
            public WeaponId WeaponId;
            public WeaponDataSO Data;
            public GameObject ViewmodelInstance;
            public int AmmoInMag;
            public int ReserveAmmo;
            public bool HasLaserInstalled;
            public FireMode CurrentFireMode;
            public WeaponAttachmentConfig Attachments;
            public float NextShot;
            public ReloadCheckpoint Resume;

            public bool IsSemiAuto => CurrentFireMode == FireMode.Semi;

            public void Clear()
            {
                Occupied = false;
                WeaponId = WeaponId.None;
                Data = null;
                ViewmodelInstance = null;
                AmmoInMag = 0;
                ReserveAmmo = 0;
                HasLaserInstalled = false;
                CurrentFireMode = FireMode.Semi;
                Attachments = default;
                NextShot = 0f;
                Resume = default;
            }

            public LoadoutSlotHudEntry ToHudEntry(bool isActive)
            {
                bool valid = Occupied && WeaponId != WeaponId.None;
                return new LoadoutSlotHudEntry
                {
                    Occupied = valid,
                    WeaponId = valid ? WeaponId : WeaponId.None,
                    AmmoInMag = valid ? AmmoInMag : 0,
                    ReserveAmmo = valid ? ReserveAmmo : 0,
                    HasLaserInstalled = valid && HasLaserInstalled,
                    IsActive = valid && isActive
                };
            }
        }

        private readonly LoadoutSlotState[] _loadoutSlots =
        {
            new LoadoutSlotState(), // [1] Primary (Long Gun)
            new LoadoutSlotState(), // [2] Secondary (Any 2nd Long Gun)
            new LoadoutSlotState()  // [3] Pistol (M1911 / HC50)
        };
        private int _activeSlotIndex = LoadoutSlotRules.PistolIndex;
        private int _lastUsedSlotIndex = -1;
        private int _pendingSwapSlotIndex = -1;
        private LoadoutSlotState _activeSlot;
        private int _suppressFireUntilFrame = -10;
        private bool _pickupTemplatesRegistered;

        // Ground weapon pickup targeting & [F] interaction state
        private TacOpsWeaponPickup _hoveredPickup;
        private int _lastPickupQueryFrame = -10;
        private int _pickupConsumedInteractFrame = -10;
        private WeaponPickupPromptSnapshot _lastPublishedPickupPrompt;
        private bool _hasPublishedPickupPrompt;
        private CharacterController _playerCharacterController;

        // Combat toast spam guard
        private LocKey _lastToastKey;
        private float _lastToastUnscaledTime = -10f;

        private readonly RaycastHit[] _ballisticHitBuffer = new RaycastHit[24];
        private readonly HashSet<EntityId> _rayStruckEnemiesScratch = new HashSet<EntityId>();
        private float _pendingPumpRackTimer;
        private float _lastPumpRackSfxTime = -10f;
        private float _lastShellInsertSfxTime = -10f;
        private int _shotgunReloadShellCuesPlayed;
        private int _lastShotgunStaggerFrame = -10;

        private LoadoutSelection _activeLoadout = LoadoutSelection.Default;
        private GameState _currentGameState = GameState.Playing;

        // Combat timers & state
        private float _sprintOutTimer;
        private float _fireBufferTimer;
        private int _burstShotIndex;
        private float _lastShotTime = -10f;
        private float _bloomSpreadDegrees;
        private float _currentSpreadDegrees;

        // ADS, Canted Tactical Stance & Magnified Optical Sniper Scope state
        private bool _isAiming;
        private bool _wasAiming;
        private bool _isTacStanceActive;
        private bool _wasTacStanceActive;
        private bool _tacStanceToggledFromHip;
        private bool _aimModePrefersTacStance;
        private bool _wasAimHeldInput;
        private float _aimHoldElapsedSeconds;
        private bool _rmbHoldConfirmedThisPress;
        private bool _adsEntryCompensated;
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
        private float _holsterDuration, _drawDuration;
        private float SwapDuration => _holsterDuration + _drawDuration;
        private bool _swapDrawing;

        // Reload & Auto-Reload state
        private bool _isReloading;
        private bool _isEmptyReload;
        private float _reloadTimer;
        private float _reloadDuration;
        private bool _reloadAmmoCommitted;
        private bool _playedMagOutSfx;
        private bool _playedMagInSfx;
        private bool _playedBoltRackSfx;
        private bool _hasReloadTrack;
        private bool _autoReloadEnabled = true;
        private bool _autoReloadPending;
        private float _autoReloadTimer;
        private float _recoilBurstSeed;

        // Incremental shell-by-shell reload state (B12 / M870)
        private IncrementalReloadPhase _shellReloadPhase;
        private float _shellPhaseTimer;
        private float _shellPhaseDuration;
        private bool _shellInsertCommittedThisCycle;
        private bool _shellReloadInterruptRequested;
        private bool _shellReloadFireAfterInterrupt;
        private bool _shellReloadStartedEmpty;
        private int _shellReloadTargetCount;
        private int _shellReloadInsertedCount;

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
        private WeaponDataSO _runtimeOryx;
        private WeaponDataSO _runtimeChigurh;

        public WeaponId ActiveWeaponId => (_activeSlot != null && _activeSlot.Occupied && _activeSlot.Data != null) ? _activeSlot.Data.WeaponId : WeaponId.None;
        public WeaponDataSO ActiveWeaponData => (_activeSlot != null && _activeSlot.Occupied) ? _activeSlot.Data : null;
        internal int ActiveMagazineCount => _activeSlot?.AmmoInMag ?? 0;
        public int ActiveLoadoutSlotIndex => _activeSlotIndex;
        public bool ActiveWeaponHasLaser => _activeSlot != null && _activeSlot.Occupied && _activeSlot.HasLaserInstalled;
        public int OccupiedSlotCount => CountOccupiedSlots();
        public int FragCount => _fragCount;
        public bool IsAiming => _isAiming;
        internal bool AutoForView => _activeSlot != null && _activeSlot.CurrentFireMode == FireMode.Auto;
        public bool IsTacStanceActive => _isTacStanceActive;
        public float TacStanceBlend => weaponRig != null ? weaponRig.TacStanceBlend : (_isTacStanceActive ? 1f : 0f);
        public TacOpsWeaponPickup HoveredPickup => (_hoveredPickup != null && !_hoveredPickup.IsConsumed) ? _hoveredPickup : null;
        public bool HasHoveredPickup => HoveredPickup != null;
        public bool IsScopeOverlayActive => _isScopeOverlayActive;
        public float ScopeOverlayAlpha => _scopeOverlayAlpha;
        public float ActiveScopeZoomFactor => _activeSlot?.Data != null
            ? TacOpsWeaponPresets.ResolveEffectiveOpticZoom(_activeSlot.Data, _activeSlot.Attachments.Optic, _sr7HighZoomActive)
            : 1f;
        public WeaponAttachmentConfig ActiveWeaponAttachments => (_activeSlot != null && _activeSlot.Occupied)
            ? _activeSlot.Attachments
            : default;
        public bool IsSniperHighZoom => _sr7HighZoomActive;
        public bool IsHoldingBreath => _isHoldingBreath;
        public float BreathStaminaNormalized => _scopeBreathStamina;
        public bool IsBreathExhausted => _scopeBreathExhausted;
        public bool IsReloading => _isReloading;
        public bool IsSwapping => _isSwapping;
        public bool IsMeleeActive => _isMeleeActive;
        public bool IsGrenadeActive => _isCookingGrenade || _isThrowingGrenade;
        public bool IsLaserEnabled => ActiveWeaponHasLaser && tacticalLaser != null && tacticalLaser.IsLaserEnabled;
        public TacOpsTacticalLaser TacticalLaser => tacticalLaser;
        public float CurrentSpreadDegrees => _currentSpreadDegrees;

        public bool HasCarbine => HasWeapon(WeaponId.M4A1);
        public bool HasSmg => HasWeapon(WeaponId.MP7);
        public bool HasShotgun => HasWeapon(WeaponId.M870);
        public bool HasPistol => HasWeapon(WeaponId.M1911);
        public bool HasHc50 => HasWeapon(WeaponId.HC50);
        public bool HasKr76 => HasWeapon(WeaponId.KR76);
        public bool HasMg55 => HasWeapon(WeaponId.MG55);
        public bool HasSr7 => HasWeapon(WeaponId.SR7);
        public bool HasOryx => HasWeapon(WeaponId.Oryx);
        public bool HasChigurh => HasWeapon(WeaponId.Chigurh);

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
            for (int i = 0; i < _loadoutSlots.Length; i++)
            {
                LoadoutSlotState slot = _loadoutSlots[i];
                if (slot != null && slot.Occupied && slot.WeaponId != WeaponId.None)
                {
                    mask |= 1 << (int)slot.WeaponId;
                }
            }
            return mask;
        }

        public bool HasWeapon(WeaponId weaponId)
        {
            return GetSlotIndexForWeapon(weaponId) >= 0;
        }

        public int GetSlotIndexForWeapon(WeaponId weaponId)
        {
            if (weaponId == WeaponId.None)
            {
                return -1;
            }

            for (int i = 0; i < _loadoutSlots.Length; i++)
            {
                LoadoutSlotState slot = _loadoutSlots[i];
                if (slot != null && slot.Occupied && slot.WeaponId == weaponId)
                {
                    return i;
                }
            }
            return -1;
        }

        public LoadoutSlotHudEntry GetSlotHudEntry(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _loadoutSlots.Length)
            {
                return default;
            }
            return _loadoutSlots[slotIndex].ToHudEntry(slotIndex == _activeSlotIndex);
        }

        /// <summary>
        /// Checks whether a currently carried weapon has less than full magazine + max reserve ammo.
        /// </summary>
        public bool NeedsAmmoRefillForWeapon(WeaponId weaponId)
        {
            int idx = GetSlotIndexForWeapon(weaponId);
            if (idx < 0)
            {
                return false;
            }

            LoadoutSlotState slot = _loadoutSlots[idx];
            return slot.Data != null && (slot.AmmoInMag < slot.Data.MagazineSize || slot.ReserveAmmo < slot.Data.MaxReserveAmmo);
        }

        /// <summary>
        /// Resolves which of the 3 loadout slots ([1] Primary, [2] Secondary, [3] Pistol) an incoming
        /// firearm enters, whether it replaces an occupied slot, and whether it matches an already-carried weapon.
        /// </summary>
        public void ResolvePickupSlot(
            WeaponId incomingWeaponId,
            out int targetSlotIndex,
            out bool willSwap,
            out WeaponId replacedWeaponId,
            out bool isSameWeapon)
        {
            targetSlotIndex = LoadoutSlotRules.PrimaryIndex;
            willSwap = false;
            replacedWeaponId = WeaponId.None;
            isSameWeapon = false;

            if (!LoadoutSlotRules.IsFirearm(incomingWeaponId))
            {
                return;
            }

            // Duplicate guard: if player already carries the exact same WeaponId, swap that exact slot
            int existingIdx = GetSlotIndexForWeapon(incomingWeaponId);
            if (existingIdx >= 0)
            {
                targetSlotIndex = existingIdx;
                willSwap = true;
                replacedWeaponId = _loadoutSlots[existingIdx].WeaponId;
                isSameWeapon = true;
                return;
            }

            if (LoadoutSlotRules.IsPistolWeapon(incomingWeaponId))
            {
                targetSlotIndex = LoadoutSlotRules.PistolIndex;
                LoadoutSlotState pistol = _loadoutSlots[targetSlotIndex];
                willSwap = pistol.Occupied && pistol.WeaponId != WeaponId.None;
                replacedWeaponId = willSwap ? pistol.WeaponId : WeaponId.None;
                return;
            }

            // Long gun: fill empty [1] Primary first, then empty [2] Secondary;
            // if both are occupied, replace active slot if holding [1] or [2], otherwise replace [1].
            if (!_loadoutSlots[LoadoutSlotRules.PrimaryIndex].Occupied)
            {
                targetSlotIndex = LoadoutSlotRules.PrimaryIndex;
                return;
            }

            if (!_loadoutSlots[LoadoutSlotRules.SecondaryIndex].Occupied)
            {
                targetSlotIndex = LoadoutSlotRules.SecondaryIndex;
                return;
            }

            targetSlotIndex = (_activeSlotIndex == LoadoutSlotRules.PrimaryIndex || _activeSlotIndex == LoadoutSlotRules.SecondaryIndex)
                ? _activeSlotIndex
                : LoadoutSlotRules.PrimaryIndex;
            willSwap = true;
            replacedWeaponId = _loadoutSlots[targetSlotIndex].WeaponId;
        }

        /// <summary>
        /// Installs the Tactical Laser Attachment onto the player's currently active weapon,
        /// immediately enabling the laser beam and unlocking canted Tactical Stance.
        /// </summary>
        public bool TryInstallLaserOnActiveWeapon()
        {
            if (_activeSlot == null || !_activeSlot.Occupied || _activeSlot.Data == null)
            {
                return false;
            }

            if (_activeSlot.HasLaserInstalled)
            {
                return false;
            }

            _activeSlot.HasLaserInstalled = true;
            _activeSlot.Attachments.WeaponId = _activeSlot.WeaponId;
            _activeSlot.Attachments.SideRail = UnderbarrelAttachment.TacticalLaser;
            _activeLoadout.SetAttachmentsFor(in _activeSlot.Attachments);
            if (tacticalLaser != null)
            {
                tacticalLaser.SetWeaponHasLaserAttachment(true);
                tacticalLaser.SetLaserEnabled(true, playSfx: false);
            }
            weaponRig?.ApplyAttachments(_activeSlot.Data, in _activeSlot.Attachments, _activeLoadout.ReticleColor);

            ShowCombatToast(LocKey.ToastLaserInstalled, 1.8f);
            PublishWeaponHud();
            TacOps.Combat.TacOpsGameLoop.Instance?.BroadcastFfaHudNow();
            return true;
        }

        /// <summary>
        /// Acquires or swaps a firearm from the Armory [F] station into the 3-slot loadout.
        /// If the weapon is already actively equipped, refills its ammo to full.
        /// If the target slot holds a different weapon, drops the replaced weapon neatly in front of the player.
        /// </summary>
        public bool AcquireOrSwapWeaponFromArmory(WeaponId weaponId, out bool refilledAmmo)
        {
            refilledAmmo = false;
            if (!LoadoutSlotRules.IsFirearm(weaponId))
            {
                return false;
            }

            EnsureWeaponDataDefaults();
            EnsurePickupTemplatesRegistered();
            WeaponDataSO data = GetWeaponDataForId(weaponId);
            if (data == null)
            {
                return false;
            }

            ResolvePickupSlot(weaponId, out int targetSlotIdx, out bool willSwap, out _, out bool isSameWeapon);
            LoadoutSlotState targetSlot = _loadoutSlots[targetSlotIdx];

            if (isSameWeapon)
            {
                bool isAlreadyActive = targetSlotIdx == _activeSlotIndex;
                bool needsRefill = targetSlot.AmmoInMag < data.MagazineSize || targetSlot.ReserveAmmo < data.MaxReserveAmmo;

                if (isAlreadyActive)
                {
                    if (!needsRefill)
                    {
                        return false;
                    }

                    targetSlot.Resume = default;
                    targetSlot.AmmoInMag = data.MagazineSize;
                    targetSlot.ReserveAmmo = data.MaxReserveAmmo;
                    refilledAmmo = true;
                    QueueSupplies();
                    CancelPendingAutoReload();
                    if (_isReloading) CancelReload();
                    UpdateSlideLockVisual();
                    PublishWeaponHud();
                    return true;
                }

                // Carried in an inactive slot: equip it (and top up ammo in Full-Arsenal free mode)
                if (TacOpsMatchSettings.IsFullArsenalUnlocked && needsRefill)
                {
                    targetSlot.Resume = default;
                    targetSlot.AmmoInMag = data.MagazineSize;
                    targetSlot.ReserveAmmo = data.MaxReserveAmmo;
                    refilledAmmo = true;
                }

                CancelPendingAutoReload();
                if (_isReloading) InterruptReload();
                weaponRig?.CancelInspect(instant: true);
                ClearTacStanceState(immediateRigSync: false);
                ClearSniperScopeState(resetZoom: false);
                EquipSlotImmediate(targetSlotIdx);
                PlayWeaponEquipSfx(targetSlot.Data, 0.82f);
                PublishWeaponHud();
                return true;
            }

            // Drop replaced weapon cleanly at the player's feet/front before installing the new one
            if (willSwap && targetSlot.Occupied && targetSlot.WeaponId != WeaponId.None)
            {
                SpawnPickupFromSlot(targetSlot, gentleDrop: true);
            }

            CancelPendingAutoReload();
            if (_isReloading) InterruptReload();
            bool hasDefaultLaser = _activeLoadout.GetAttachmentsFor(weaponId).HasLaser;
            PopulateSlot(
                targetSlot,
                data,
                data.MagazineSize,
                data.MaxReserveAmmo,
                hasDefaultLaser,
                data.DefaultFireMode);

            weaponRig?.CancelInspect(instant: true);
            ClearTacStanceState(immediateRigSync: false);
            ClearSniperScopeState(resetZoom: false);

            EquipSlotImmediate(targetSlotIdx);
            if (!QueueAcquisition()) PlayWeaponEquipSfx(targetSlot.Data, 0.85f);
            PublishWeaponHud();
            TacOps.Combat.TacOpsGameLoop.Instance?.BroadcastFfaHudNow();
            return true;
        }

        public bool UnlockAndEquipWeapon(WeaponId weaponId)
        {
            return AcquireOrSwapWeaponFromArmory(weaponId, out _);
        }

        /// <summary>
        /// Immediately equips an already-carried weapon (used by Armory Shop quick-equip hotkeys).
        /// </summary>
        public bool TryEquipOwnedWeapon(WeaponId weaponId)
        {
            EnsureWeaponDataDefaults();
            int slotIdx = GetSlotIndexForWeapon(weaponId);
            if (slotIdx < 0)
            {
                return false;
            }

            LoadoutSlotState slot = _loadoutSlots[slotIdx];
            if (slotIdx == _activeSlotIndex && slot.Data != null)
            {
                return true;
            }

            if (slot.Data == null)
            {
                WeaponDataSO data = GetWeaponDataForId(weaponId);
                PopulateSlot(slot, data, slot.AmmoInMag, slot.ReserveAmmo, slot.HasLaserInstalled, slot.CurrentFireMode);
            }

            CancelPendingAutoReload();
            if (_isReloading)
            {
                InterruptReload();
            }
            weaponRig?.CancelInspect(instant: true);
            ClearTacStanceState(immediateRigSync: false);
            ClearSniperScopeState(resetZoom: false);
            EquipSlotImmediate(slotIdx);
            PlayWeaponEquipSfx(slot.Data, 0.80f);
            PublishWeaponHud();
            return true;
        }

        /// <summary>
        /// Populates empty loadout slots with the Full-Arsenal starter kit ([1] VX-4 w/ laser,
        /// [2] B12 bare, [3] P45 bare — honoring Loadout selection) without discarding weapons the
        /// player already picked up or bought. All 8 guns &amp; Laser Attachment become $0 at any [F] Armory.
        /// </summary>
        public void UnlockAllArsenalWeapons(bool equipPrimaryIfStarter = true)
        {
            EnsureWeaponDataDefaults();
            EnsurePickupTemplatesRegistered();

            ResolveFullArsenalDefaultWeapons(_activeLoadout, out WeaponId defaultPrimary, out WeaponId defaultSecondary, out WeaponId defaultPistol);

            if (!_loadoutSlots[LoadoutSlotRules.PrimaryIndex].Occupied)
            {
                WeaponId pick = HasWeapon(defaultPrimary)
                    ? (HasWeapon(WeaponId.M4A1) ? WeaponId.KR76 : WeaponId.M4A1)
                    : defaultPrimary;
                WeaponDataSO data = GetWeaponDataForId(pick);
                if (data != null)
                {
                    bool laser = _activeLoadout.GetAttachmentsFor(pick).HasLaser;
                    PopulateSlot(_loadoutSlots[LoadoutSlotRules.PrimaryIndex], data, data.MagazineSize, data.MaxReserveAmmo, laser, data.DefaultFireMode);
                }
            }

            if (!_loadoutSlots[LoadoutSlotRules.SecondaryIndex].Occupied)
            {
                WeaponId pick = HasWeapon(defaultSecondary)
                    ? (HasWeapon(WeaponId.M870) ? WeaponId.MP7 : WeaponId.M870)
                    : defaultSecondary;
                if (!HasWeapon(pick))
                {
                    WeaponDataSO data = GetWeaponDataForId(pick);
                    if (data != null)
                    {
                        bool laser = _activeLoadout.GetAttachmentsFor(pick).HasLaser;
                        PopulateSlot(_loadoutSlots[LoadoutSlotRules.SecondaryIndex], data, data.MagazineSize, data.MaxReserveAmmo, laser, data.DefaultFireMode);
                    }
                }
            }

            if (!_loadoutSlots[LoadoutSlotRules.PistolIndex].Occupied)
            {
                WeaponDataSO data = GetWeaponDataForId(defaultPistol);
                if (data != null)
                {
                    PopulateSlot(_loadoutSlots[LoadoutSlotRules.PistolIndex], data, data.MagazineSize, data.MaxReserveAmmo,
                        _activeLoadout.GetAttachmentsFor(data.WeaponId).HasLaser, data.DefaultFireMode);
                }
            }

            // Top up reserve ammo on carried slots when enabling Full-Arsenal mode
            for (int i = 0; i < _loadoutSlots.Length; i++)
            {
                LoadoutSlotState s = _loadoutSlots[i];
                if (s.Occupied && s.Data != null)
                {
                    s.Resume = default;
                    s.AmmoInMag = Mathf.Max(s.AmmoInMag, s.Data.MagazineSize);
                    s.ReserveAmmo = Mathf.Max(s.ReserveAmmo, s.Data.MaxReserveAmmo);
                }
            }

            if (equipPrimaryIfStarter
                && (_activeSlot == null || !_activeSlot.Occupied || _activeSlotIndex == LoadoutSlotRules.PistolIndex)
                && _loadoutSlots[LoadoutSlotRules.PrimaryIndex].Occupied)
            {
                CancelPendingAutoReload();
                if (_isReloading) CancelReload();
                ClearTacStanceState(immediateRigSync: false);
                ClearSniperScopeState(resetZoom: false);
                _lastUsedSlotIndex = _loadoutSlots[LoadoutSlotRules.SecondaryIndex].Occupied
                    ? LoadoutSlotRules.SecondaryIndex
                    : LoadoutSlotRules.PistolIndex;
                EquipSlotImmediate(LoadoutSlotRules.PrimaryIndex);
                PlayWeaponEquipSfx(_activeSlot?.Data, 0.85f);
            }

            PublishWeaponHud();
            TacOps.Combat.TacOpsGameLoop.Instance?.BroadcastFfaHudNow();
        }

        /// <summary>
        /// Drops the currently held weapon into the world as a physical TacOpsWeaponPickup carrying
        /// exact ammo, laser attachment, and fire-mode state. Refuses with a localized toast if only 1 weapon remains.
        /// </summary>
        public bool TryDropActiveWeapon()
        {
            if (_activeSlot == null || !_activeSlot.Occupied || _activeSlot.Data == null)
            {
                return false;
            }

            if (CountOccupiedSlots() <= 1)
            {
                ShowCombatToast(LocKey.ToastKeepOneWeapon, 2.0f);
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.DryFire, transform.position, 0.36f, 0.94f);
                return false;
            }

            CancelPendingAutoReload();
            if (_isReloading) CancelReload();
            weaponRig?.CancelInspect(instant: true);
            ClearTacStanceState(immediateRigSync: false);
            ClearSniperScopeState(resetZoom: false);
            _isAiming = false;
            _isSwapping = false;
            _pendingSwapSlotIndex = -1;
            _fireBufferTimer = 0f;

            int droppedIdx = _activeSlotIndex;
            SpawnPickupFromSlot(_activeSlot, gentleDrop: false);
            _activeSlot.Clear();

            if (_lastUsedSlotIndex == droppedIdx)
            {
                _lastUsedSlotIndex = -1;
            }

            TacOpsServices.Audio?.PlayOneShot(SoundEventId.PropThrow, transform.position, 0.42f, Random.Range(0.92f, 1.04f));

            int nextIdx = FindBestOccupiedSlotIndex(excludeSlotIndex: droppedIdx);
            if (nextIdx >= 0)
            {
                EquipSlotImmediate(nextIdx);
                PlayWeaponEquipSfx(_activeSlot?.Data, 0.72f);
            }

            _lastPickupQueryFrame = -10;
            PublishWeaponHud();
            TacOps.Combat.TacOpsGameLoop.Instance?.BroadcastFfaHudNow();
            return true;
        }

        /// <summary>
        /// Picks up the currently hovered world weapon pickup (or swaps into its target loadout slot).
        /// </summary>
        public bool TryPickupHoveredWeapon()
        {
            RefreshHoveredPickupQuery();
            return TryPickupWeapon(HoveredPickup);
        }

        /// <summary>
        /// Picks up a specific physical weapon pickup, storing it in an empty slot or swapping and
        /// dropping the replaced weapon with its exact live state.
        /// </summary>
        public bool TryPickupWeapon(TacOpsWeaponPickup pickup)
        {
            if (pickup == null || pickup.IsConsumed || !LoadoutSlotRules.IsFirearm(pickup.WeaponId))
            {
                return false;
            }

            EnsureWeaponDataDefaults();
            EnsurePickupTemplatesRegistered();

            WeaponDataSO incomingData = GetWeaponDataForId(pickup.WeaponId);
            if (incomingData == null)
            {
                return false;
            }

            WeaponId incomingId = pickup.WeaponId;
            int incomingMag = Mathf.Clamp(pickup.AmmoInMag, 0, incomingData.MagazineSize);
            int incomingReserve = Mathf.Clamp(pickup.ReserveAmmo, 0, Mathf.Max(incomingData.MaxReserveAmmo, pickup.ReserveAmmo));
            bool incomingLaser = pickup.HasLaserInstalled;
            FireMode incomingFireMode = incomingData.SupportsAutoToggle
                ? (pickup.IsSemiAuto ? FireMode.Semi : FireMode.Auto)
                : incomingData.DefaultFireMode;

            Vector3 pickupPos = pickup.transform.position;
            pickup.Consume();
            if (_hoveredPickup == pickup)
            {
                _hoveredPickup = null;
            }

            ResolvePickupSlot(incomingId, out int targetSlotIdx, out bool willSwap, out _, out _);
            LoadoutSlotState targetSlot = _loadoutSlots[targetSlotIdx];

            if (willSwap && targetSlot.Occupied && targetSlot.WeaponId != WeaponId.None)
            {
                SpawnPickupFromSlot(targetSlot, gentleDrop: true, preferredDropAnchor: pickupPos + Vector3.up * 0.25f);
            }

            CancelPendingAutoReload();
            if (_isReloading) InterruptReload();
            PopulateSlot(targetSlot, incomingData, incomingMag, incomingReserve, incomingLaser, incomingFireMode);

            weaponRig?.CancelInspect(instant: true);
            ClearTacStanceState(immediateRigSync: false);
            ClearSniperScopeState(resetZoom: false);
            _isAiming = false;
            _isSwapping = false;
            _pendingSwapSlotIndex = -1;
            _fireBufferTimer = 0f;
            _pickupConsumedInteractFrame = Time.frameCount;

            EquipSlotImmediate(targetSlotIdx);
            if (!QueueAcquisition())
            {
                if (weaponRig && weaponRig.HasEquipAnimation)
                    weaponRig.StartEquip(Mathf.Max(0.14f, incomingData.EquipSeconds * 0.55f));
                PlayWeaponEquipSfx(incomingData, 0.88f);
            }

            _lastPickupQueryFrame = -10;
            ClearPickupPromptIfVisible();
            PublishWeaponHud();
            TacOps.Combat.TacOpsGameLoop.Instance?.BroadcastFfaHudNow();
            return true;
        }

        /// <summary>
        /// Refreshes the crosshair-cone ground pickup query once per frame (execution-order safe for
        /// TacOpsBreachKick to check [F] priority before kicking).
        /// </summary>
        public void RefreshHoveredPickupQuery()
        {
            if (_lastPickupQueryFrame == Time.frameCount)
            {
                return;
            }
            _lastPickupQueryFrame = Time.frameCount;

            bool shopOpen = TacOpsServices.ArmoryShop != null && TacOpsServices.ArmoryShop.IsShopOpen;
            if (_currentGameState != GameState.Playing
                || shopOpen
                || (playerMotor != null && !playerMotor.IsAlive))
            {
                SetHoveredPickup(null);
                return;
            }

            // Priority 1: Armory Resupply Station ([F] interactable) always takes precedence over nearby dropped guns
            Transform eye = GetEyeTransform();
            if (IsAimingAtReadyInteractable(eye))
            {
                SetHoveredPickup(null);
                return;
            }

            TacOpsWeaponPickup best = TacOpsWeaponPickup.FindBestPickupTarget(
                eye.position,
                eye.forward,
                TacOpsWeaponPickup.DefaultPickupRange);
            SetHoveredPickup(best);
        }

        /// <summary>
        /// Returns true when [F] kick in TacOpsBreachKick must defer to weapon pickup.
        /// </summary>
        public bool ShouldSuppressKickForPickup(bool isInteractKeyPressed)
        {
            RefreshHoveredPickupQuery();
            if (_pickupConsumedInteractFrame == Time.frameCount)
            {
                return true;
            }
            return isInteractKeyPressed && HasHoveredPickup;
        }

        /// <summary>
        /// Returns a registered serialized prefab or viewmodel instance template for 3D pickup cloning.
        /// </summary>
        public GameObject GetPickupVisualTemplate(WeaponId weaponId)
        {
            var display = Resources.Load<GameObject>("TacticalFPS/Display/" + weaponId);
            if (display) return display;
            WeaponDataSO data = GetWeaponDataForId(weaponId);
            if (data != null && data.ViewmodelPrefab != null)
            {
                return data.ViewmodelPrefab;
            }
            return GetExistingViewmodelInstance(weaponId);
        }

        /// <summary>
        /// Returns calibrated WeaponDataSO for any firearm in the 8-gun arsenal.
        /// </summary>
        public WeaponDataSO GetWeaponDataAsset(WeaponId weaponId)
        {
            EnsureWeaponDataDefaults();
            return GetWeaponDataForId(weaponId);
        }

        /// <summary>
        /// Registers all 8 serialized weapon prefab / viewmodel templates into TacOpsWeaponPickup.
        /// </summary>
        public void EnsurePickupTemplatesRegistered()
        {
            if (_pickupTemplatesRegistered)
            {
                return;
            }

            EnsureWeaponDataDefaults();
            RegisterSinglePickupTemplate(WeaponId.M1911, m1911Data, m1911ViewmodelInstance);
            RegisterSinglePickupTemplate(WeaponId.HC50,  hc50Data,  hc50ViewmodelInstance);
            RegisterSinglePickupTemplate(WeaponId.MP7,   mp7Data,   mp7ViewmodelInstance);
            RegisterSinglePickupTemplate(WeaponId.M870,  m870Data,  m870ViewmodelInstance);
            RegisterSinglePickupTemplate(WeaponId.M4A1,  m4a1Data,  m4a1ViewmodelInstance);
            RegisterSinglePickupTemplate(WeaponId.KR76,  kr76Data,  kr76ViewmodelInstance);
            RegisterSinglePickupTemplate(WeaponId.MG55,  mg55Data,  mg55ViewmodelInstance);
            RegisterSinglePickupTemplate(WeaponId.SR7,   sr7Data,   sr7ViewmodelInstance);
            RegisterSinglePickupTemplate(WeaponId.Oryx,   oryxData,   oryxViewmodelInstance);
            RegisterSinglePickupTemplate(WeaponId.Chigurh,   chigurhData,   chigurhViewmodelInstance);
            _pickupTemplatesRegistered = true;
        }

        private static void RegisterSinglePickupTemplate(WeaponId id, WeaponDataSO data, GameObject vmInstance)
        {
            GameObject prefab = Resources.Load<GameObject>("TacticalFPS/Display/" + id);
            if (!prefab && data) prefab = data.ViewmodelPrefab;
            if (prefab != null || vmInstance != null || data != null)
            {
                TacOpsWeaponPickup.RegisterTemplate(id, prefab, vmInstance, data);
            }
        }

        /// <summary>
        /// Debug/QA helper allowing deterministic toggling of Tactical Stance (honors laser gate).
        /// </summary>
        public bool SetTacStanceForPreview(bool active)
        {
            if (active && !ActiveWeaponHasLaser)
            {
                ShowCombatToast(LocKey.ToastTacStanceNeedsLaser, 1.8f);
                return false;
            }

            _tacStanceToggledFromHip = active;
            _aimModePrefersTacStance = active;
            _isTacStanceActive = active;
            if (active && tacticalLaser != null)
            {
                tacticalLaser.SetWeaponHasLaserAttachment(true);
                tacticalLaser.SetLaserEnabled(true, playSfx: false);
            }
            weaponRig?.SetTacStanceState(active, 12f);
            PublishWeaponHud();
            return true;
        }

        public bool NeedsAmmoOrGrenadeRefill()
        {
            if (_fragCount < maxFrags)
            {
                return true;
            }

            for (int i = 0; i < _loadoutSlots.Length; i++)
            {
                LoadoutSlotState slot = _loadoutSlots[i];
                if (slot != null && slot.Occupied && slot.Data != null)
                {
                    if (slot.AmmoInMag < slot.Data.MagazineSize || slot.ReserveAmmo < slot.Data.MaxReserveAmmo)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public void EnsureMinimumRespawnAmmo()
        {
            EnsureWeaponDataDefaults();

            // Guarantee player can never respawn unarmed
            if (CountOccupiedSlots() == 0 && m1911Data != null)
            {
                PopulateSlot(
                    _loadoutSlots[LoadoutSlotRules.PistolIndex],
                    m1911Data,
                    m1911Data.MagazineSize,
                    m1911Data.StartingReserveAmmo,
                    _activeLoadout.GetAttachmentsFor(WeaponId.M1911).HasLaser,
                    m1911Data.DefaultFireMode);
                EquipSlotImmediate(LoadoutSlotRules.PistolIndex);
            }

            // Refill ALL occupied loadout slots to fresh combat mags + baseline reserves on respawn
            // so dying never leaves the player stranded on dry magazines or zero frags.
            for (int i = 0; i < _loadoutSlots.Length; i++)
            {
                LoadoutSlotState slot = _loadoutSlots[i];
                if (slot != null && slot.Occupied && slot.Data != null)
                {
                    slot.NextShot = 0f;
                    slot.Resume = default;
                    slot.AmmoInMag = slot.Data.MagazineSize;
                    int baselineReserve = Mathf.Clamp(
                        slot.Data.StartingReserveAmmo,
                        slot.Data.MagazineSize * 2,
                        slot.Data.MaxReserveAmmo);
                    if (slot.ReserveAmmo < baselineReserve)
                    {
                        slot.ReserveAmmo = baselineReserve;
                    }
                }
            }

            int baselineFrags = Mathf.Clamp(_activeLoadout.StartingFrags > 0 ? _activeLoadout.StartingFrags : startingFrags, 1, maxFrags);
            if (_fragCount < baselineFrags)
            {
                _fragCount = baselineFrags;
            }

            CancelPendingAutoReload();
            if (_isReloading)
            {
                CancelReload();
            }
            ClearTacStanceState(immediateRigSync: true);
            ClearSniperScopeState(resetZoom: false);
            _isAiming = false;
            _wasAiming = false;
            _wasAimHeldInput = false;
            _aimHoldElapsedSeconds = 0f;
            _rmbHoldConfirmedThisPress = false;
            _adsEntryCompensated = false;
            _isCookingGrenade = false;
            _isThrowingGrenade = false;
            _isMeleeActive = false;
            _isSwapping = false;
            _pendingSwapSlotIndex = -1;
            _fireBufferTimer = _sprintOutTimer = 0f;
            weaponRig?.SetEquipBlend(0f);
            ClearPickupPromptIfVisible();
            SyncActiveLaserAttachment();
            UpdateSlideLockVisual();
            PublishWeaponHud();
        }

        private int CountOccupiedSlots()
        {
            int count = 0;
            for (int i = 0; i < _loadoutSlots.Length; i++)
            {
                if (_loadoutSlots[i] != null && _loadoutSlots[i].Occupied && _loadoutSlots[i].WeaponId != WeaponId.None)
                {
                    count++;
                }
            }
            return count;
        }

        private int FindBestOccupiedSlotIndex(int excludeSlotIndex = -1)
        {
            // Preferred fallback order: Primary [1] -> Secondary [2] -> Pistol [3]
            for (int i = 0; i < _loadoutSlots.Length; i++)
            {
                if (i == excludeSlotIndex) continue;
                LoadoutSlotState slot = _loadoutSlots[i];
                if (slot != null && slot.Occupied && slot.WeaponId != WeaponId.None && slot.Data != null)
                {
                    return i;
                }
            }
            return -1;
        }

        private static void ResolveFullArsenalDefaultWeapons(
            in LoadoutSelection loadout,
            out WeaponId primaryId,
            out WeaponId secondaryId,
            out WeaponId pistolId)
        {
            primaryId = LoadoutSlotRules.IsLongGunWeapon(loadout.PrimaryWeapon)
                ? loadout.PrimaryWeapon
                : WeaponId.M4A1;

            if (LoadoutSlotRules.IsLongGunWeapon(loadout.SecondaryWeapon) && loadout.SecondaryWeapon != primaryId)
            {
                secondaryId = loadout.SecondaryWeapon;
            }
            else
            {
                secondaryId = (primaryId == WeaponId.M870 || primaryId == WeaponId.Chigurh) ? WeaponId.M4A1 : WeaponId.M870;
            }

            pistolId = LoadoutSlotRules.IsPistolWeapon(loadout.SecondaryWeapon)
                ? loadout.SecondaryWeapon
                : WeaponId.M1911;
        }

        private GameObject GetExistingViewmodelInstance(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return m1911ViewmodelInstance;
                case WeaponId.HC50:  return hc50ViewmodelInstance;
                case WeaponId.MP7:   return mp7ViewmodelInstance;
                case WeaponId.M870:  return m870ViewmodelInstance;
                case WeaponId.M4A1:  return m4a1ViewmodelInstance;
                case WeaponId.KR76:  return kr76ViewmodelInstance;
                case WeaponId.MG55:  return mg55ViewmodelInstance;
                case WeaponId.SR7:   return sr7ViewmodelInstance;
                case WeaponId.Oryx:   return oryxViewmodelInstance;
                case WeaponId.Chigurh:   return chigurhViewmodelInstance;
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
                case WeaponId.Oryx:   return oryxData;
                case WeaponId.Chigurh:   return chigurhData;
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
            _pickupTemplatesRegistered = false;
        }

        public void SetBreacherWeaponData(WeaponDataSO m870, GameObject m870Viewmodel = null)
        {
            if (m870 != null) m870Data = m870;
            if (m870Viewmodel != null) m870ViewmodelInstance = m870Viewmodel;
            _pickupTemplatesRegistered = false;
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
            _pickupTemplatesRegistered = false;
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
                case WeaponId.Chigurh:
                    if (data != null) chigurhData = data;
                    if (viewmodelInstance != null) chigurhViewmodelInstance = viewmodelInstance;
                    break;
                case WeaponId.Oryx:
                    if (data != null) oryxData = data;
                    if (viewmodelInstance != null) oryxViewmodelInstance = viewmodelInstance;
                    break;
                case WeaponId.SR7:
                    if (data != null) sr7Data = data;
                    if (viewmodelInstance != null) sr7ViewmodelInstance = viewmodelInstance;
                    break;
            }
            _pickupTemplatesRegistered = false;
        }

        private void Awake()
        {
            Instance = this;
            _playerCharacterController = GetComponent<CharacterController>();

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

            EnsureBreachKick();
            EnsureTacticalLaser();
            EnsureWeaponDataDefaults();
            EnsurePickupTemplatesRegistered();
        }

        private void EnsureBreachKick()
        {
            var kick = GetComponentInChildren<TacOpsBreachKick>(true);
            if (!kick) kick = gameObject.AddComponent<TacOpsBreachKick>();
            kick.ConfigureReferences(playerInput, playerMotor, cameraRig, aimOrigin);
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
            TacOpsEvents.OnWeaponAttachmentsChanged += HandleWeaponAttachmentsChanged;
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
            LeaveKnife();
            FinishFieldAction();
            ResolveAudioManager()?.StopPlayerAction();
            TacOpsEvents.OnLoadoutChanged -= HandleLoadoutChanged;
            TacOpsEvents.OnWeaponAttachmentsChanged -= HandleWeaponAttachmentsChanged;
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnResupplyCompleted -= HandleResupplyCompleted;
            TacOpsMatchSettings.OnMatchSettingsChanged -= HandleMatchSettingsChanged;
            CancelPendingAutoReload();
            ClearTacStanceState(immediateRigSync: true);
            ClearSniperScopeState(resetZoom: true);
            ClearPickupPromptIfVisible();
        }

        private void OnDestroy()
        {
            ReleaseKnife();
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
            if (_runtimeOryx != null) Destroy(_runtimeOryx);
            if (_runtimeChigurh != null) Destroy(_runtimeChigurh);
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
                if (_currentGameState != GameState.Paused) LeaveKnife();
                FinishFieldAction();
                _fireBufferTimer = _sprintOutTimer = 0f;
                _isAiming = false;
                _wasAiming = false;
                _wasAimHeldInput = false;
                _aimHoldElapsedSeconds = 0f;
                _rmbHoldConfirmedThisPress = false;
                _adsEntryCompensated = false;
                _isCookingGrenade = false;
                ClearTacStanceState(immediateRigSync: true);
                ClearPickupPromptIfVisible();
                CancelPendingAutoReload();
                ClearSniperScopeState(resetZoom: _currentGameState == GameState.Title || _currentGameState == GameState.Victory || _currentGameState == GameState.Defeat);
                if (weaponRig != null)
                {
                    weaponRig.SetAdsTarget(false, 0.12f);
                    weaponRig.SetTacStanceState(false, 12f);
                    weaponRig.CancelInspect(instant: _currentGameState != GameState.Playing);
                }
                if (cameraRig != null)
                {
                    cameraRig.SetAdsState(0f, 66f, 63f);
                    cameraRig.SetTacStanceBlend(0f, 8f);
                    cameraRig.SetVaultState(false, 0f);
                }
                playerMotor?.SetCombatStance(false, 0f, 1f, false, 0f, 1f);
                return;
            }

            UpdateTimers(dt);
            RefreshHoveredPickupQuery();
            UpdateCombatActions(dt);
            UpdateAdsAndSpread(dt);
            PushRigLocomotionAndHud();
        }

        /// <summary>
        /// Cleanly aborts any active reload (magazine or incremental shell-by-shell) and pending auto-reload,
        /// resetting ProceduralWeaponRig pose immediately so interactions like [F] Armory open safely mid-reload.
        /// </summary>
        public bool CancelReloadForInteraction()
        {
            bool hadReload = _isReloading || _autoReloadPending || _shellReloadPhase != IncrementalReloadPhase.None;
            if (!hadReload)
            {
                return false;
            }

            InterruptReload();
            UpdateSlideLockVisual();
            PublishWeaponHud();
            return true;
        }

        private WeaponAttachmentConfig GetActiveAttachmentConfig()
        {
            if (_activeSlot != null && _activeSlot.Occupied && _activeSlot.Data != null)
            {
                if (_activeSlot.Attachments.WeaponId == _activeSlot.WeaponId)
                {
                    return _activeSlot.Attachments;
                }
                return _activeLoadout.GetAttachmentsFor(_activeSlot.WeaponId);
            }
            return default;
        }

        private WeaponAttachmentModifiers GetActiveAttachmentModifiers()
        {
            WeaponAttachmentConfig cfg = GetActiveAttachmentConfig();
            if (cfg.WeaponId == WeaponId.None)
            {
                WeaponAttachmentConfig emptyCfg = default;
                return WeaponAttachmentModifiers.Evaluate(in emptyCfg);
            }
            return WeaponAttachmentModifiers.Evaluate(in cfg);
        }

        private bool IsActiveWeaponMagnifiedPipScope(WeaponDataSO data)
        {
            if (data == null) return false;
            WeaponAttachmentConfig cfg = GetActiveAttachmentConfig();
            return cfg.Magnified && !(weaponRig && weaponRig.IsUsingAuxSight);
        }

        private static float GetWeaponBaseAudibleRadius(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return 26f;
                case WeaponId.MP7:   return 28f;
                case WeaponId.M4A1:  return 34f;
                case WeaponId.HC50:  return 36f;
                case WeaponId.M870:  return 38f;
                case WeaponId.KR76:  return 38f;
                case WeaponId.MG55:  return 42f;
                case WeaponId.SR7:   return 48f;
                default:             return 32f;
            }
        }

        /// <summary>
        /// Refills all currently carried weapon magazines + reserves and frag grenades to full capacity.
        /// Called by Armory Shop ammo purchase or resupply events.
        /// </summary>
        public void RefillAllAmmoAndEquipment()
        {
            _lastDirectRefillFrame = Time.frameCount;
            QueueSupplies();

            for (int i = 0; i < _loadoutSlots.Length; i++)
            {
                LoadoutSlotState slot = _loadoutSlots[i];
                if (slot != null && slot.Occupied && slot.Data != null)
                {
                    slot.AmmoInMag = slot.Data.MagazineSize;
                    slot.ReserveAmmo = slot.Data.MaxReserveAmmo;
                    slot.Resume = default;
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
            if (_knife != null && MatchKnife.UseKarambit != (_knife is KarambitView)) ReleaseKnife();
            else LeaveKnife();
            FinishFieldAction();
            bipodOut = false;
            bareMuzzle = MuzzleAttachment.Standard;
            _activeLoadout = loadout;
            ClearPickupPromptIfVisible();
            ApplyLoadoutInternal(loadout, true);
            tacticalLaser?.ResetForMatch();
            SyncActiveLaserAttachment();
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
            _activeSlot.Resume = default;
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
            oryxData   = TacOpsWeaponPresets.EnsureV9Calibrated(oryxData,   WeaponId.Oryx,   ref _runtimeOryx);
            chigurhData   = TacOpsWeaponPresets.EnsureV9Calibrated(chigurhData,   WeaponId.Chigurh,   ref _runtimeChigurh);
        }

        private void ApplyLoadoutInternal(in LoadoutSelection loadout, bool resetAmmo)
        {
            EnsureWeaponDataDefaults();
            EnsurePickupTemplatesRegistered();

            if (resetAmmo || CountOccupiedSlots() == 0)
            {
                for (int i = 0; i < _loadoutSlots.Length; i++)
                {
                    _loadoutSlots[i].Clear();
                }

                bool fullArsenal = TacOpsMatchSettings.IsFullArsenalUnlocked;
                if (fullArsenal)
                {
                    ResolveFullArsenalDefaultWeapons(in loadout, out WeaponId primaryId, out WeaponId secondaryId, out WeaponId pistolId);

                    WeaponDataSO pData = GetWeaponDataForId(primaryId);
                    if (pData != null)
                    {
                        WeaponAttachmentConfig pCfg = loadout.GetAttachmentsFor(primaryId);
                        PopulateSlot(_loadoutSlots[LoadoutSlotRules.PrimaryIndex], pData, pData.MagazineSize, pData.MaxReserveAmmo, pCfg.HasLaser, pData.DefaultFireMode);
                    }

                    WeaponDataSO sData = GetWeaponDataForId(secondaryId);
                    if (sData != null)
                    {
                        WeaponAttachmentConfig sCfg = loadout.GetAttachmentsFor(secondaryId);
                        PopulateSlot(_loadoutSlots[LoadoutSlotRules.SecondaryIndex], sData, sData.MagazineSize, sData.MaxReserveAmmo, sCfg.HasLaser, sData.DefaultFireMode);
                    }

                    WeaponDataSO sidearmData = GetWeaponDataForId(pistolId);
                    if (sidearmData != null)
                    {
                        WeaponAttachmentConfig sideCfg = loadout.GetAttachmentsFor(pistolId);
                        PopulateSlot(_loadoutSlots[LoadoutSlotRules.PistolIndex], sidearmData, sidearmData.MagazineSize, sidearmData.MaxReserveAmmo, sideCfg.HasLaser, sidearmData.DefaultFireMode);
                    }
                }
                else
                {
                    // Economy mode: bare [3] P45 starter pistol, [1] & [2] empty for Armory purchase or bot loot drops
                    WeaponId starterPistol = LoadoutSlotRules.IsPistolWeapon(loadout.SecondaryWeapon)
                        ? loadout.SecondaryWeapon
                        : WeaponId.M1911;
                    WeaponDataSO pistolData = GetWeaponDataForId(starterPistol) ?? m1911Data;
                    if (pistolData != null)
                    {
                        WeaponAttachmentConfig starterCfg = loadout.GetAttachmentsFor(pistolData.WeaponId);
                        PopulateSlot(_loadoutSlots[LoadoutSlotRules.PistolIndex], pistolData, pistolData.MagazineSize, pistolData.StartingReserveAmmo, starterCfg.HasLaser, pistolData.DefaultFireMode);
                    }
                }

                _fragCount = Mathf.Clamp(loadout.StartingFrags > 0 ? loadout.StartingFrags : startingFrags, 0, maxFrags);
                _isSwapping = false;
                _pendingSwapSlotIndex = -1;
                _isReloading = false;
                _shellReloadPhase = IncrementalReloadPhase.None;
                _shellReloadInterruptRequested = false;
                _shellReloadFireAfterInterrupt = false;
                _isMeleeActive = false;
                _isCookingGrenade = false;
                _isThrowingGrenade = false;
                _isAiming = false;
                _wasAiming = false;
                _wasAimHeldInput = false;
                _aimHoldElapsedSeconds = 0f;
                _rmbHoldConfirmedThisPress = false;
                _adsEntryCompensated = false;
                ClearTacStanceState(immediateRigSync: true);
                _sprintOutTimer = 0f;
                _fireBufferTimer = 0f;
                _bloomSpreadDegrees = 0f;
                _burstShotIndex = 0;
                CancelPendingAutoReload();

                if (fullArsenal && _loadoutSlots[LoadoutSlotRules.PrimaryIndex].Occupied)
                {
                    _lastUsedSlotIndex = _loadoutSlots[LoadoutSlotRules.SecondaryIndex].Occupied
                        ? LoadoutSlotRules.SecondaryIndex
                        : LoadoutSlotRules.PistolIndex;
                    EquipSlotImmediate(LoadoutSlotRules.PrimaryIndex);
                }
                else
                {
                    _lastUsedSlotIndex = -1;
                    int initialIdx = FindBestOccupiedSlotIndex();
                    EquipSlotImmediate(initialIdx >= 0 ? initialIdx : LoadoutSlotRules.PistolIndex);
                }
            }
            else if (_activeSlot == null || !_activeSlot.Occupied)
            {
                int fallbackIdx = FindBestOccupiedSlotIndex();
                if (fallbackIdx < 0 && m1911Data != null)
                {
                    PopulateSlot(_loadoutSlots[LoadoutSlotRules.PistolIndex], m1911Data, m1911Data.MagazineSize, m1911Data.StartingReserveAmmo,
                        _activeLoadout.GetAttachmentsFor(WeaponId.M1911).HasLaser, m1911Data.DefaultFireMode);
                    fallbackIdx = LoadoutSlotRules.PistolIndex;
                }
                if (fallbackIdx >= 0)
                {
                    EquipSlotImmediate(fallbackIdx);
                }
            }

            weaponRig?.ApplyReticleColor(loadout.ReticleColor);
            PublishWeaponHud();
        }

        private void PopulateSlot(
            LoadoutSlotState slot,
            WeaponDataSO data,
            int ammoInMag,
            int reserveAmmo,
            bool hasLaserInstalled,
            FireMode fireMode)
        {
            if (slot == null || data == null)
            {
                slot?.Clear();
                return;
            }

            slot.Occupied = true;
            slot.WeaponId = data.WeaponId;
            slot.Data = data;
            slot.NextShot = 0f;
            slot.Resume = default;
            slot.ViewmodelInstance = GetOrCreateViewmodel(data);
            slot.AmmoInMag = Mathf.Clamp(ammoInMag, 0, data.MagazineSize);
            slot.ReserveAmmo = Mathf.Max(0, reserveAmmo);
            WeaponAttachmentConfig cfg = _activeLoadout.GetAttachmentsFor(data.WeaponId);
            cfg.WeaponId = data.WeaponId;
            if (hasLaserInstalled && !cfg.HasLaser)
            {
                cfg.SideRail = UnderbarrelAttachment.TacticalLaser;
            }
            else if (!hasLaserInstalled && cfg.HasLaser)
            {
                cfg.SideRail = UnderbarrelAttachment.None;
            }
            slot.Attachments = cfg;
            slot.HasLaserInstalled = cfg.HasLaser;
            slot.CurrentFireMode = data.SupportsAutoToggle ? fireMode : data.DefaultFireMode;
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
                case WeaponId.Oryx:   existing = oryxViewmodelInstance; break;
                case WeaponId.Chigurh:   existing = chigurhViewmodelInstance; break;
            }

            if (existing != null)
            {
                existing.SetActive(false);
                if (existing.TryGetComponent<TacticalViewmodel>(out _)) return existing;
            }
            var template = Resources.Load<GameObject>("TacticalFPS/" + data.WeaponId);
            if (!template)
            {
                if (existing) return existing;
                template = data.ViewmodelPrefab;
            }
            if (template && weaponRig != null && weaponRig.WeaponPivot != null)
            {
                GameObject spawned = Instantiate(template, weaponRig.WeaponPivot, false);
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
                    case WeaponId.Oryx:   oryxViewmodelInstance = spawned; break;
                    case WeaponId.Chigurh:   chigurhViewmodelInstance = spawned; break;
                }

                return spawned;
            }

            return null;
        }

        private void EquipSlotImmediate(int slotIndex)
        {
            LeaveKnife();
            FinishFieldAction();
            if (slotIndex < 0 || slotIndex >= _loadoutSlots.Length)
            {
                return;
            }

            LoadoutSlotState slot = _loadoutSlots[slotIndex];
            if (slot == null || !slot.Occupied || slot.Data == null)
            {
                return;
            }

            ClearSniperScopeState(resetZoom: false);
            ClearTacStanceState(immediateRigSync: true);

            if (_activeSlotIndex >= 0
                && _activeSlotIndex < _loadoutSlots.Length
                && _activeSlotIndex != slotIndex
                && _loadoutSlots[_activeSlotIndex].Occupied)
            {
                _lastUsedSlotIndex = _activeSlotIndex;
            }

            ResolveAudioManager()?.StopPlayerAction();
            _pendingPumpRackTimer = 0f;
            DeactivateAllWeaponViewmodels();
            _activeSlotIndex = slotIndex;
            _activeSlot = slot;
            _pendingSwapSlotIndex = -1;
            _isSwapping = false;
            _bloomSpreadDegrees = 0f;
            _burstShotIndex = 0;
            CancelPendingAutoReload();

            if (_activeSlot.ViewmodelInstance == null && _activeSlot.Data != null)
            {
                _activeSlot.ViewmodelInstance = GetOrCreateViewmodel(_activeSlot.Data);
            }

            if (_activeSlot.ViewmodelInstance != null)
            {
                _activeSlot.ViewmodelInstance.SetActive(true);
            }

            if (weaponRig != null)
            {
                bool slideLocked = _activeSlot.Data != null
                    && (_activeSlot.Data.WeaponId == WeaponId.M1911 || _activeSlot.Data.WeaponId == WeaponId.HC50)
                    && _activeSlot.AmmoInMag <= 0;

                weaponRig.SetCameraRig(cameraRig);
                weaponRig.SetWeaponController(this);
                weaponRig.BindWeapon(_activeSlot.ViewmodelInstance, _activeSlot.Data, slideLocked);
                weaponRig.ApplyAttachments(_activeSlot.Data, in _activeSlot.Attachments, _activeLoadout.ReticleColor);
                weaponRig.SetEquipBlend(0f);
                weaponRig.SetTacStanceState(false, 18f);
                weaponRig.SetViewmodelVisible(_currentGameState == GameState.Playing || _currentGameState == GameState.Paused);
            }

            BindFieldView(_activeSlot.ViewmodelInstance);
            if (tacticalLaser != null)
            {
                tacticalLaser.NotifyWeaponBound(
                    _activeSlot.ViewmodelInstance,
                    _activeSlot.Data != null ? _activeSlot.Data.WeaponId : WeaponId.None);
                tacticalLaser.SetWeaponHasLaserAttachment(_activeSlot.HasLaserInstalled);
            }
        }

        private void SyncActiveLaserAttachment()
        {
            if (tacticalLaser == null)
            {
                return;
            }

            bool installed = _activeSlot != null && _activeSlot.Occupied && _activeSlot.HasLaserInstalled;
            tacticalLaser.SetWeaponHasLaserAttachment(installed);
        }

        private void ClearTacStanceState(bool immediateRigSync)
        {
            _isTacStanceActive = false;
            _wasTacStanceActive = false;
            _tacStanceToggledFromHip = false;
            _aimModePrefersTacStance = false;
            if (immediateRigSync)
            {
                weaponRig?.SetTacStanceState(false, 18f);
                cameraRig?.SetTacStanceBlend(0f, 8f);
            }
        }

        private void SpawnPickupFromSlot(LoadoutSlotState slot, bool gentleDrop, Vector3? preferredDropAnchor = null)
        {
            if (slot == null || !slot.Occupied || slot.WeaponId == WeaponId.None)
            {
                return;
            }

            EnsurePickupTemplatesRegistered();
            Transform eye = GetEyeTransform();
            Vector3 flatFwd = eye.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = transform.forward;
            flatFwd.Normalize();

            Vector3 spawnPos;
            Vector3 throwVel;
            Vector3 spinVel;

            if (preferredDropAnchor.HasValue)
            {
                spawnPos = preferredDropAnchor.Value;
                Vector3 toEye = eye.position - spawnPos;
                toEye.y = 0f;
                Vector3 nudge = toEye.sqrMagnitude > 0.001f ? -toEye.normalized : flatFwd;
                throwVel = nudge * 1.15f + Vector3.up * 1.10f + eye.right * Random.Range(-0.45f, 0.45f);
                spinVel = new Vector3(Random.Range(-1.8f, 1.8f), Random.Range(-2.4f, 2.4f), Random.Range(-2.5f, 2.5f));
            }
            else
            {
                float targetDist = gentleDrop ? 0.72f : 0.65f;
                Vector3 origin = eye.position - Vector3.up * 0.16f;
                Vector3 dir = gentleDrop ? (flatFwd * 0.92f - Vector3.up * 0.25f).normalized : eye.forward;

                if (Physics.SphereCast(origin, 0.14f, dir, out RaycastHit wallHit, targetDist + 0.12f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    targetDist = Mathf.Max(0.26f, wallHit.distance - 0.16f);
                }

                spawnPos = origin + dir * targetDist;
                Vector3 playerVel = playerMotor != null ? playerMotor.Velocity : Vector3.zero;
                if (gentleDrop)
                {
                    throwVel = flatFwd * 1.85f + eye.right * Random.Range(-0.55f, 0.55f) + Vector3.up * 0.85f;
                    spinVel = new Vector3(Random.Range(-1.4f, 1.4f), Random.Range(-2.0f, 2.0f), Random.Range(-2.2f, 2.2f));
                }
                else
                {
                    throwVel = eye.forward * 4.15f + Vector3.up * 1.50f + playerVel * 0.42f;
                    spinVel = eye.forward * Random.Range(2.4f, 4.2f) + eye.right * Random.Range(1.2f, 2.6f) + Vector3.up * Random.Range(-1.6f, 1.6f);
                }
            }

            // Cant sideways (~82 deg roll) so the dropped weapon settles naturally flat on its broad silhouette
            float sideSign = Random.value > 0.5f ? 1f : -1f;
            Quaternion spawnRot = Quaternion.LookRotation(flatFwd, Vector3.up)
                * Quaternion.Euler(Random.Range(-6f, 8f), Random.Range(-22f, 22f), sideSign * 82f);

            if (_playerCharacterController == null)
            {
                _playerCharacterController = GetComponent<CharacterController>();
            }

            TacOpsWeaponPickup.Spawn(
                slot.WeaponId,
                slot.AmmoInMag,
                slot.ReserveAmmo,
                slot.HasLaserInstalled,
                slot.IsSemiAuto,
                spawnPos,
                spawnRot,
                throwVel,
                spinVel,
                _playerCharacterController);
        }

        private void SetHoveredPickup(TacOpsWeaponPickup pickup)
        {
            if (pickup != null && pickup.IsConsumed)
            {
                pickup = null;
            }

            _hoveredPickup = pickup;
            TacOpsWeaponPickup.SetExclusiveHovered(pickup);

            WeaponPickupPromptSnapshot snapshot;
            if (pickup != null)
            {
                ResolvePickupSlot(
                    pickup.WeaponId,
                    out int targetSlotIdx,
                    out bool willSwap,
                    out WeaponId replacedId,
                    out bool isSameWeapon);

                snapshot = new WeaponPickupPromptSnapshot
                {
                    Visible = true,
                    WeaponId = pickup.WeaponId,
                    AmmoInMag = pickup.AmmoInMag,
                    ReserveAmmo = pickup.ReserveAmmo,
                    HasLaserInstalled = pickup.HasLaserInstalled,
                    TargetSlotIndex = targetSlotIdx,
                    WillSwap = willSwap,
                    ReplacedWeaponId = replacedId,
                    IsSameWeapon = isSameWeapon
                };
            }
            else
            {
                snapshot = default;
            }

            if (!_hasPublishedPickupPrompt || !snapshot.EqualsSnapshot(in _lastPublishedPickupPrompt))
            {
                _lastPublishedPickupPrompt = snapshot;
                _hasPublishedPickupPrompt = true;
                TacOpsEvents.RaiseWeaponPickupPromptChanged(in snapshot);
            }
        }

        private void ClearPickupPromptIfVisible()
        {
            if (_hoveredPickup != null)
            {
                _hoveredPickup.IsHovered = false;
                _hoveredPickup = null;
            }
            TacOpsWeaponPickup.SetExclusiveHovered(null);

            if (!_hasPublishedPickupPrompt || _lastPublishedPickupPrompt.Visible)
            {
                _lastPublishedPickupPrompt = default;
                _hasPublishedPickupPrompt = true;
                TacOpsEvents.RaiseWeaponPickupPromptChanged(in _lastPublishedPickupPrompt);
            }
        }

        private bool IsAimingAtReadyInteractable(Transform eye)
        {
            if (playerMotor != null && playerMotor.HasReadyInteractable)
            {
                return true;
            }

            if (Physics.Raycast(
                eye.position,
                eye.forward,
                out RaycastHit hit,
                3.0f,
                TacOpsLayers.InteractQueryMask,
                QueryTriggerInteraction.Collide))
            {
                IInteractable interactable = hit.collider.GetComponent<IInteractable>()
                    ?? hit.collider.GetComponentInParent<IInteractable>();
                return interactable != null && interactable.CanInteract(gameObject);
            }
            return false;
        }

        private Transform GetEyeTransform()
        {
            if (aimOrigin != null) return aimOrigin;
            if (cameraRig != null && cameraRig.MainCamera != null) return cameraRig.MainCamera.transform;
            return transform;
        }

        private void ShowCombatToast(LocKey key, float durationSeconds = 1.8f)
        {
            float now = Time.unscaledTime;
            if (key == _lastToastKey && now - _lastToastUnscaledTime < 0.45f)
            {
                return;
            }
            _lastToastKey = key;
            _lastToastUnscaledTime = now;
            TacOpsEvents.RaiseCombatToast(TacOpsLoc.Get(key), durationSeconds);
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
            if (oryxViewmodelInstance != null)   oryxViewmodelInstance.SetActive(false);
            if (chigurhViewmodelInstance != null)   chigurhViewmodelInstance.SetActive(false);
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
                    if (_activeSlot != null && _activeSlot.Data != null && (_activeSlot.Data.WeaponId == WeaponId.M870 || _activeSlot.Data.WeaponId == WeaponId.Chigurh) && !_isReloading)
                    {
                        PlayPumpRackDeduplicated(0.92f);
                    }
                }
            }

            if (_burstShotIndex > 0 && (_activeSlot?.Data == null ||
                Time.time - _lastShotTime > ShotResponse.BurstWindow(_activeSlot.Data.SecondsBetweenShots)))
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

            if (TickKnife(dt)) return;
            if (TickFieldAction(dt)) return;

            // [L] laser toggle feedback when holding a bare weapon without a laser attachment
            if (playerInput.ToggleLaserPressed && !ActiveWeaponHasLaser)
            {
                ShowCombatToast(LocKey.ToastLaserNotInstalled, 1.8f);
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.DryFire, transform.position, 0.34f, 1.32f);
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

            // 2b. [F] Ground Weapon Pickup / Swap (deferred automatically when facing an Armory station)
            if (playerInput.InteractPressedThisFrame && HasHoveredPickup)
            {
                if (TryPickupWeapon(_hoveredPickup))
                {
                    return;
                }
            }

            // 2c. [T] / [Backspace] Drop active weapon (protected against dropping the last remaining weapon)
            if (playerInput.DropWeaponPressedThisFrame)
            {
                if (TryDropActiveWeapon())
                {
                    return;
                }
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
                    || playerInput.TacStanceTogglePressedThisFrame
                    || playerInput.ShortRightClickTacStancePressedThisFrame
                    || playerInput.DropWeaponPressedThisFrame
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

            // 5. Weapon Switching ([1] Primary, [2] Secondary, [3] Pistol, [X] Quick-Switch, Mouse Scroll occupied-only; Q/E are pure lean)
            HandleWeaponSwitchInput();
            if (_isSwapping)
            {
                if (playerInput.FirePressedThisFrame && Time.frameCount > _suppressFireUntilFrame &&
                    SwapDuration - _swapTimer <= .13f + dt)
                    _fireBufferTimer = .16f;
                TickWeaponSwap(dt);
                if (_isSwapping) return;
                dt = Mathf.Max(0f, _swapTimer - SwapDuration);
            }

            // 5b. [B] Dual Role: Variable Sniper Magnification (4.0x <-> 8.0x while SR-7 PiP scoped, NOT in canted Tac-Stance)
            //     OR Fire-Mode Toggle (Full-Auto <-> Semi on supported rifles & SMG)
            if (playerInput.FireModeTogglePressedThisFrame && !_isReloading)
            {
                bool isMagnifiedOptic = IsActiveWeaponMagnifiedPipScope(_activeSlot.Data);
                if (isMagnifiedOptic && !_isTacStanceActive && (_isScopeOverlayActive || _isAiming))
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
                    if (ResolveAudioManager()?.PlayKitAction(_activeSlot.Data.WeaponId, "FireMode") != true)
                        TacOpsServices.Audio?.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.48f, _activeSlot.CurrentFireMode == FireMode.Auto ? 1.24f : 1.06f);
                    PublishWeaponHud();
                }
            }

            // 6. Reload Trigger (R), Pending 0-Ammo Auto-Reload Grace Timer & Reload Progress
            // Sprint & Tactical Sprint NEVER cancel or block reload — player keeps full sprint speed while reloading!
            if (!_isReloading && _activeSlot.Resume.Progress > 0f)
            {
                StartReload();
            }
            else if (playerInput.ReloadPressedThisFrame)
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
                if (_shellReloadPhase != IncrementalReloadPhase.None)
                {
                    // True B12 incremental shell reload: LMB with >= 1 shell in tube immediately interrupts & fires!
                    if ((playerInput.FirePressedThisFrame || playerInput.FireHeld) && _activeSlot.AmmoInMag > 0)
                    {
                        _shellReloadInterruptRequested = true;
                        _shellReloadFireAfterInterrupt = true;
                        _fireBufferTimer = 0.25f;

                        if (_shellReloadPhase == IncrementalReloadPhase.Start)
                        {
                            // Haven't started feeding a shell yet — abort instantaneously and fire this frame!
                            CancelReload();
                            PublishWeaponHud();
                            HandleFireInput();
                            return;
                        }
                        else if (_shellReloadPhase == IncrementalReloadPhase.InsertShell
                            && (_shellInsertCommittedThisCycle || _shellPhaseTimer < _shellPhaseDuration * 0.22f))
                        {
                            BeginIncrementalShellEndPhase(fastInterrupt: true);
                        }
                    }

                    bool readyToFireImmediately = TickIncrementalShellReload(dt);
                    if (readyToFireImmediately)
                    {
                        HandleFireInput();
                    }
                    return;
                }

                TickMagazineTransition(dt);
                return;
            }

            // 7. Firing & Snappy Sprint-to-Fire (NEVER hard-blocks firing!)
            HandleFireInput();

            // 8. Tactical Weapon Inspect ([I]) while idle/walking (canceled instantly by any combat action)
            if (playerInput.InspectPressedThisFrame
                && weaponRig != null
                && !weaponRig.IsInspecting
                && !_isAiming
                && !_isTacStanceActive
                && !playerInput.FireHeld
                && !playerInput.AimHeld
                && !playerInput.ScoreboardHeld
                && !playerInput.KickPressedThisFrame
                && (playerMotor == null || (playerMotor.IsGrounded && !playerMotor.IsSprinting && !playerMotor.IsTacticalSprinting && !playerMotor.IsSliding && !playerMotor.IsVaulting)))
            {
                if (weaponRig.TryStartInspect() && TacOpsServices.Audio is TacOpsAudioManager spatialAudio)
                {
                    if (!fieldView || !spatialAudio.PlayKitAction(ActiveWeaponId,
                        fieldView.CheckingAmmo ? "Check" : "Inspect", fieldView.InspectDuration))
                        spatialAudio.PlayWeaponInspectFoley(transform.position);
                }
            }
        }

        private void HandleWeaponSwitchInput()
        {
            int desiredIdx = -1;

            int pressedSlot = playerInput.WeaponSlotPressedIndex;
            if (pressedSlot >= 1 && pressedSlot <= LoadoutSlotRules.SlotCount)
            {
                desiredIdx = pressedSlot - 1;
            }
            else if (playerInput.QuickSwitchPressedThisFrame)
            {
                var pistol = _loadoutSlots[LoadoutSlotRules.PistolIndex];
                if (_activeSlotIndex != LoadoutSlotRules.PistolIndex && NeedsEmergencySidearm &&
                    pistol.Occupied && pistol.Data != null && pistol.AmmoInMag > 0 && pistol.Resume.Progress == 0f)
                    desiredIdx = LoadoutSlotRules.PistolIndex;
                else if (_lastUsedSlotIndex >= 0
                    && _lastUsedSlotIndex < _loadoutSlots.Length
                    && _lastUsedSlotIndex != _activeSlotIndex
                    && _loadoutSlots[_lastUsedSlotIndex].Occupied
                    && _loadoutSlots[_lastUsedSlotIndex].Data != null)
                {
                    desiredIdx = _lastUsedSlotIndex;
                }
                else
                {
                    desiredIdx = FindBestOccupiedSlotIndex(excludeSlotIndex: _activeSlotIndex);
                }
            }
            else if (Mathf.Abs(playerInput.WeaponScrollDelta) > 0.05f)
            {
                int currentIdx = (_activeSlotIndex >= 0 && _activeSlotIndex < _loadoutSlots.Length) ? _activeSlotIndex : 0;
                int step = playerInput.WeaponScrollDelta > 0f ? 1 : -1;
                for (int offset = 1; offset <= _loadoutSlots.Length; offset++)
                {
                    int candidateIdx = (currentIdx + step * offset + _loadoutSlots.Length * 4) % _loadoutSlots.Length;
                    LoadoutSlotState candidate = _loadoutSlots[candidateIdx];
                    if (candidate != null && candidate.Occupied && candidate.Data != null)
                    {
                        desiredIdx = candidateIdx;
                        break;
                    }
                }
            }

            BeginWeaponSwap(desiredIdx);
        }

        // Weight affects the gun leaving the hands as well as the one coming up.
        // Empty-mag sidearm draws stay quicker than voluntary switches.
        private static (float stow, float draw) SwapPhases(float outgoing, float incoming, bool sidearm, bool emergency)
        {
            float stow = Mathf.Clamp(.100f + .33f * outgoing, .155f, .235f);
            if (!sidearm)
                return (stow, Mathf.Clamp(.065f + .68f * incoming, .19f, .345f));

            float draw = Mathf.Clamp(.085f + .5f * incoming, .17f, .215f);
            return emergency ? (stow * .68f, draw * .88f) : (stow * .89f, draw);
        }

        private void BeginWeaponSwap(int desiredIdx)
        {
            if (desiredIdx < 0 || desiredIdx >= _loadoutSlots.Length)
            {
                return;
            }

            LoadoutSlotState desired = _loadoutSlots[desiredIdx];
            if (desired == null || !desired.Occupied || desiredIdx == _activeSlotIndex || desiredIdx == _pendingSwapSlotIndex || desired.Data == null)
            {
                return;
            }

            bool emergencyDraw = NeedsEmergencySidearm;
            rapidSwap = emergencyDraw || (playerInput && playerInput.QuickSwitchPressedThisFrame);
            if (fieldView) fieldView.SetRapid(rapidSwap);
            CancelPendingAutoReload();
            if (_isReloading)
            {
                InterruptReload();
            }
            ClearTacStanceState(immediateRigSync: false);
            ClearSniperScopeState(resetZoom: false);

            // Scrolling past a slot during holstering redirects the draw without
            // restarting the lowering clip from the shoulder.
            float lowered = _isSwapping && !_swapDrawing ? Mathf.Clamp01(_swapTimer / _holsterDuration) : 0f;
            _pendingSwapSlotIndex = desiredIdx;
            _isSwapping = true;
            _fireBufferTimer = _sprintOutTimer = 0f;
            (_holsterDuration, _drawDuration) = SwapPhases(_activeSlot.Data.EquipSeconds,
                desired.Data.EquipSeconds, desiredIdx == LoadoutSlotRules.PistolIndex, emergencyDraw);
            if (rapidSwap && _activeSlotIndex == LoadoutSlotRules.PistolIndex) _holsterDuration *= .86f;
            if (lowered == 0f && fieldView)
                ResolveAudioManager()?.PlayKitAction(ActiveWeaponId,
                    rapidSwap && fieldView.HasRapid ? "QuickHolster" : "Holster", _holsterDuration);
            _swapTimer = lowered * _holsterDuration;
            _swapDrawing = false;
            _isAiming = false;
        }

        private void TickWeaponSwap(float dt)
        {
            _swapTimer += dt;
            if (!_swapDrawing && _swapTimer >= _holsterDuration)
            {
                _swapDrawing = true;
                int swapTarget = _pendingSwapSlotIndex;
                EquipSlotImmediate(swapTarget);
                _isSwapping = true;
                if (fieldView) fieldView.SetRapid(rapidSwap);
                if (weaponRig != null && weaponRig.HasEquipAnimation)
                {
                    weaponRig.StartEquip(_drawDuration, _swapTimer - _holsterDuration);
                }
                if (!fieldView || ResolveAudioManager()?.PlayKitAction(ActiveWeaponId,
                    rapidSwap && fieldView.HasRapid ? "QuickDraw" : "Draw", _drawDuration) != true)
                    PlayWeaponEquipSfx(_activeSlot?.Data, 0.78f);
            }

            if (weaponRig != null)
            {
                float holsterBlend;
                if (!_swapDrawing)
                {
                    holsterBlend = Mathf.Clamp01(_swapTimer / _holsterDuration);
                }
                else if (weaponRig.HasEquipAnimation)
                {
                    // Unified skinned Equip clip drives the raise animation without double-lowering pivot
                    holsterBlend = 0f;
                }
                else
                {
                    holsterBlend = 1f - Mathf.Clamp01((_swapTimer - _holsterDuration) / _drawDuration);
                }
                weaponRig.SetEquipBlend(holsterBlend);
            }

            if (_swapTimer >= SwapDuration)
            {
                _isSwapping = false;
                _pendingSwapSlotIndex = -1;
                weaponRig?.SetEquipBlend(0f);
            }
        }

        private void HandleFireInput()
        {
            if (Time.frameCount <= _suppressFireUntilFrame
                || (TacOpsServices.ArmoryShop != null && TacOpsServices.ArmoryShop.IsShopOpen))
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

            // One sprint exit per burst. Held sprint must not re-arm a fresh delay mid-magazine.
            if (playerMotor)
            {
                bool leavingSprint = playerMotor.IsSprinting || playerMotor.IsTacticalSprinting;
                playerMotor.CancelSprintForCombat();
                if (leavingSprint)
                {
                    _sprintOutTimer = Mathf.Max(_sprintOutTimer, data.SprintToFireSeconds);
                    if (_fireBufferTimer > 0f)
                        _fireBufferTimer = Mathf.Max(_fireBufferTimer, _sprintOutTimer + .05f);
                }
                if (playerMotor.IsSettled || playerMotor.SlideSupport > .4f) _sprintOutTimer = 0f;
            }
            if (_sprintOutTimer > 0f || Time.time < _activeSlot.NextShot)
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
                && _activeSlot.NextShot > 0f
                && Time.time >= _activeSlot.NextShot
                && (Time.time - _activeSlot.NextShot) < shotInterval * 0.45f)
            {
                _activeSlot.NextShot += shotInterval;
            }
            else
            {
                _activeSlot.NextShot = Time.time + shotInterval;
            }
            _lastShotTime = Time.time;

            Transform eye = aimOrigin != null ? aimOrigin : transform;
            Vector3 muzzlePos = weaponRig != null ? weaponRig.GetMuzzleWorldPosition(eye) : eye.position + eye.forward * 0.5f;
            Quaternion muzzleRot = weaponRig != null ? weaponRig.GetMuzzleWorldRotation(eye) : eye.rotation;

            float adsBlend = weaponRig != null ? weaponRig.AdsVisualBlend : (_isAiming ? 1f : 0f);
            float stance = weaponRig != null ? weaponRig.TacStanceBlend : (_isTacStanceActive ? 1f : 0f);
            // HandleFireInput runs before the end-of-frame HUD pass. Use the current stance even on
            // the exact frame of lift-off, braking or landing.
            RefreshShotSpread(data, adsBlend, stance, GetActiveAttachmentModifiers());
            int pellets = Mathf.Max(1, data.PelletsPerShot);
            int audibleSurfaces = 0;
            Ray aim = cameraRig ? cameraRig.ShotRay(eye) : new Ray(eye.position, eye.forward);
            Vector3 lastDir = aim.direction;

            for (int p = 0; p < pellets; p++)
            {
                Vector3 shotDir = pellets > 1
                    ? ApplyBuckshotPelletDirection(aim.direction, _currentSpreadDegrees, p, pellets)
                    : ApplySpreadToDirection(aim.direction, _currentSpreadDegrees);
                lastDir = shotDir;
                if (LanRoom.Playing && !LanRoom.Current.Host)
                    LanRoom.Current.Shoot(aim.origin, shotDir, data.WeaponId, p,
                        suppressed: GetActiveAttachmentConfig().IsSuppressed);
                else ExecuteBallisticRay(aim.origin, muzzlePos, shotDir, data, ref audibleSurfaces, null, p);
            }

            // Weapon bloom & separated Camera + Viewmodel recoil + per-shot Micro-FOV punch & micro-shake
            _bloomSpreadDegrees = Mathf.Min(data.MaxSpreadDegrees, _bloomSpreadDegrees + data.SpreadPerShotDegrees);
            var response = ShotResponse.At(data.WeaponId, _burstShotIndex, _activeSlot.CurrentFireMode == FireMode.Auto);
            ApplyShotRecoil(data, adsBlend, response);
            cameraRig?.AddFiringPunch(data.WeaponId, adsBlend);
            weaponRig?.ApplyShotImpulse(data, adsBlend, response, _burstShotIndex);
            _burstShotIndex++;
            if ((data.WeaponId == WeaponId.M870 || data.WeaponId == WeaponId.Chigurh))
            {
                cameraRig?.AddTrauma(Mathf.Lerp(.075f, .035f, adsBlend));
                weaponRig?.TriggerFirePumpAnimation(data.SecondsBetweenShots);
                _pendingPumpRackTimer = 0.24f;
            }
            else if ((data.WeaponId == WeaponId.SR7 || data.WeaponId == WeaponId.Oryx))
            {
                cameraRig?.AddTrauma(_isScopeOverlayActive ? .025f : Mathf.Lerp(.075f, .035f, adsBlend));
                if (_isScopeOverlayActive || adsBlend > 0.35f)
                {
                    weaponRig?.TriggerPipScopeRecoilPulse();
                    TacOpsHudController.Instance?.TriggerScopeRecoilPulse();
                }
            }
            else if (data.WeaponId == WeaponId.HC50)
            {
                cameraRig?.AddTrauma(Mathf.Lerp(.055f, .03f, adsBlend));
            }
            UpdateSlideLockVisual();

            // VFX: Sync exact ADS blend for clear-sightline muzzle smoke, then spawn flash & brass shell casing
            if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
            {
                vfxMgr.SetMuzzleAdsBlend(adsBlend);
                vfxMgr.SpawnMuzzleFlash(muzzlePos, muzzleRot, data.WeaponId, true,
                    weaponRig ? weaponRig.FlashAnchor : null, GetActiveAttachmentModifiers().IsSuppressed);
            }
            else
            {
                TacOpsServices.Vfx?.SpawnMuzzleFlash(muzzlePos, muzzleRot, data.WeaponId, true);
            }

            Vector3 ejectPos = weaponRig != null ? weaponRig.GetEjectWorldPosition(eye) : muzzlePos;
            Quaternion ejectRot = weaponRig != null ? weaponRig.GetEjectWorldRotation(eye) : eye.rotation;
            // Keep ejected casings safely forward of the ADS near-plane so spinning brass arcs cleanly into right mid-field
            ejectPos += eye.forward * Mathf.Lerp(0.06f, 0.22f, adsBlend) + eye.right * Mathf.Lerp(0.02f, 0.06f, adsBlend);
            Vector3 playerVel = playerMotor != null ? playerMotor.Velocity : Vector3.zero;
            float ejectEnergy = ((data.WeaponId == WeaponId.M870 || data.WeaponId == WeaponId.Chigurh) || (data.WeaponId == WeaponId.SR7 || data.WeaponId == WeaponId.Oryx) || data.WeaponId == WeaponId.HC50)
                ? 1.24f
                : ((data.WeaponId == WeaponId.KR76 || data.WeaponId == WeaponId.MG55) ? 1.14f : 1.04f);
            Vector3 ejectVel = eye.right * (Random.Range(2.45f, 3.35f) * ejectEnergy)
                + eye.up * (Random.Range(1.20f, 1.88f) * ejectEnergy)
                + eye.forward * Random.Range(0.75f, 1.28f)
                + playerVel * 0.42f;
            if (TacOpsServices.Vfx is TacOpsVfxManager brass)
                brass.SpawnShellCasing(ejectPos, ejectRot, ejectVel, data.WeaponId);
            else
                TacOpsServices.Vfx?.SpawnShellCasing(ejectPos, ejectRot, ejectVel);

            // Audio, Audible AI Threat & Events — honors Suppressor audio + scaled AI hearing radius!
            WeaponAttachmentModifiers fireMods = GetActiveAttachmentModifiers();
            PlayWeaponFireSfx(data, muzzlePos);
            float audibleRadius = GetWeaponBaseAudibleRadius(data.WeaponId) * fireMods.AudibleRadiusMultiplier;
            TacOpsEvents.RaiseAudibleThreatEmitted(muzzlePos, audibleRadius, true);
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

        internal void ExecuteBallisticRay(Vector3 rayOrigin, Vector3 tracerStart, Vector3 shotDir, WeaponDataSO data, ref int audibleSurfaces,
            TacOpsEnemyAI remote, int pellet, bool remoteQuiet = false)
        {
            // The previous frame's LateUpdate may have moved the head between physics steps.
            // Sync once per shot, including host-side resolution of remote fire.
            if (pellet == 0)
            {
                Physics.SyncTransforms();
                TacOpsEnemyAI.ObserveDischarge(remote ? remote.LanId : 0, rayOrigin);
            }
            WeaponAttachmentModifiers mods = remote ? WeaponAttachmentModifiers.Evaluate(default) : GetActiveAttachmentModifiers();
            float effectiveRange = Mathf.Max(10f, data.EffectiveRange * mods.DamageRangeMultiplier);
            float falloffRangeScale = Mathf.Max(0.5f, mods.DamageRangeMultiplier);
            Vector3 tracerEnd = rayOrigin + shotDir * Mathf.Min(effectiveRange, 115f);
            int lanSurface = 0;
            Vector3 lanNormal = Vector3.zero;

            int rawHitCount = Physics.RaycastNonAlloc(
                rayOrigin,
                shotDir,
                _ballisticHitBuffer,
                effectiveRange,
                TacOpsLayers.PlayerBulletHitMask | (remote ? TacOpsLayers.PlayerMask : 0),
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

                    TacOpsHitbox hitbox = hit.collider.GetComponent<TacOpsHitbox>();
                    TacOpsEnemyAI enemyAi = hitbox != null ? hitbox.Owner : hit.collider.GetComponentInParent<TacOpsEnemyAI>();
                    if (remote && enemyAi == remote) continue;
                    tracerEnd = hit.point;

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

                    SurfaceType surface = TacOps.Core.EncoreGround.TryRead(in hit, out var terrain) ? terrain : ResolveSurfaceType(hit.collider);
                    bool spawnedDedicatedEnemyHitVfx = false;
                    bool confirmedEnemyDamage = false;
                    TacOpsDestructibleCell preHitCell = hit.collider != null
                        ? hit.collider.GetComponent<TacOpsDestructibleCell>()
                        : null;
                    bool shatteredDestructibleCell = preHitCell != null && preHitCell.IsBroken;

                    if (damageable != null && damageable.IsAlive)
                    {
                        // Pass distance-falloff base damage (HitZone.Torso = 1.0x) so TacOpsHitbox applies its
                        // locational multiplier (Head 2.0x / Visor 2.5x / Limb 0.75x) once, then calibrate for
                        // weapon-specific headshot multipliers (HC-50 2.2x, SR-7 2.5x) and armor penetration!
                        float falloffBaseDamage = data.EvaluateDamage(hit.distance / falloffRangeScale, HitZone.Torso) * remainingDamageScale;
                        HitZone struckZone = hitbox != null ? hitbox.HitZone : HitZone.Torso;
                        bool struckHost = remote && damageable is TacOpsPlayerMotor;
                        if (struckHost && hit.point.y > hit.collider.bounds.max.y-.32f)
                        {
                            struckZone=HitZone.Head;
                            falloffBaseDamage*=data.HeadshotMultiplier;
                        }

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
                        else if (!struckHost)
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
                            Attacker = remote ? remote.gameObject : gameObject,
                            AttackerSlotId = remote ? remote.BotSlotId : 0,
                            IsPlayerSource = !remote,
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
                            bool isEnemyHit = enemyAi != null || struckHost;
                            confirmedEnemyDamage = enemyAi != null && result.DamageDealt > 0f;
                            bool isHeadshot = result.IsHeadshot || result.HitZone == HitZone.Head || result.HitZone == HitZone.ArmorVisor;
                            bool hasFreshEnemyArmor = enemyAi != null && enemyAi.LastHitFrame == Time.frameCount;
                            bool isArmorBreak = hasFreshEnemyArmor && enemyAi.LastHitBrokeArmor;
                            bool isHelmetBreak = hasFreshEnemyArmor && enemyAi.LastHitBrokeHelmet;
                            bool isArmorHit = hasFreshEnemyArmor
                                ? enemyAi.LastHitWasArmor
                                : ((hitbox != null && hitbox.IsArmorZone)
                                    || result.HitZone == HitZone.ArmorVisor
                                    || (enemyAi != null && enemyAi.HasHeavyArmor && result.HitZone == HitZone.Torso)
                                    || (!isEnemyHit && (surface == SurfaceType.Metal || surface == SurfaceType.Explosive)));

                            if (remote)
                            {
                                if (isEnemyHit) LanRoom.Current.Confirm(remote.LanId, result, hit.normal, isArmorHit, isArmorBreak, isHelmetBreak);
                            }
                            else
                            {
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
                            }

                            // M870 close-range heavy buckshot flinch/knockback push on surviving enemies (once per shot)
                            if ((data.WeaponId == WeaponId.M870 || data.WeaponId == WeaponId.Chigurh) && enemyAi && enemyAi.LanId < 0 && !remote && enemyAi.IsAlive && hit.distance <= 8.5f && _lastShotgunStaggerFrame != Time.frameCount)
                            {
                                _lastShotgunStaggerFrame = Time.frameCount;
                                enemyAi.ApplyKineticKnockback(shotDir, 0f, 8.2f, 2.0f, 0.55f, gameObject, true, data.WeaponId, isMelee: false);
                            }

                            if (isEnemyHit && !remote)
                            {
                                TacOpsEvents.RaiseHitConfirmed(result);
                            }
                        }
                    }

                    // A collider layer alone also identifies corpses, protected spawns
                    // and LAN teammates. Only render a secondary spray on confirmed damage.
                    if (!spawnedDedicatedEnemyHitVfx && (surface != SurfaceType.Flesh || confirmedEnemyDamage))
                    {
                        if (TacOpsServices.Vfx is TacOpsVfxManager impactVfxMgr)
                        {
                            impactVfxMgr.SpawnImpact(hit.point, hit.normal, surface, isPlayerShot: !remote,
                                spawnDecal: !shatteredDestructibleCell && !(damageable is TacOps.Combat.RangePlate), incoming: shotDir);
                        }
                        else if (!shatteredDestructibleCell)
                        {
                            TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, surface);
                        }
                    }

                    // Play punchy spatial bullet impact / ricochet audio on concrete, metal, wood, dirt, or barrel cover
                    if (enemyAi == null && TacOpsServices.Audio is TacOpsAudioManager impactAudio)
                    {
                        // A pellet group can strike one surface many times in the same frame.
                        // Keep each physical hit, with one spatial report per material.
                        int bit = 1 << (int)surface;
                        if (data.PelletsPerShot <= 1 || (audibleSurfaces & bit) == 0)
                        {
                            if (remote) impactAudio.PlaySurfaceImpact(surface, hit.point, .90f);
                            else impactAudio.PlayRoundImpact(surface, hit.point);
                            audibleSurfaces |= bit;
                        }
                    }

                    // Soft-wall / wood door / tempered glass bullet penetration!
                    if (LanRoom.Playing && pellet==0)
                    {
                        lanSurface = enemyAi || damageable is TacOpsPlayerMotor || shatteredDestructibleCell ? 0 : 1+(int)surface;
                        lanNormal = hit.normal;
                    }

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
                            exitVfxMgr.SpawnImpact(exitPoint, shotDir, surface, isPlayerShot: true, spawnDecal: !shatteredDestructibleCell && !(damageable is TacOps.Combat.RangePlate));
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

            if (LanRoom.Playing)
            {
                if (pellet==0) LanRoom.Current.GunShot(remote ? remote.LanId : 0, data.WeaponId,
                    tracerStart, tracerEnd, lanSurface, lanNormal, remote ? remoteQuiet : mods.IsSuppressed);
                if (remote) return;
            }
            if (TacOpsServices.Vfx is TacOpsVfxManager tracerVfxMgr)
            {
                // The model has a different field of view. Transfer just the visible
                // muzzle into the world camera; the ballistic hit stays authoritative.
                if (cameraRig && cameraRig.ViewmodelCamera && cameraRig.MainCamera)
                {
                    Vector3 uv = cameraRig.ViewmodelCamera.WorldToViewportPoint(tracerStart);
                    if (uv.z > .01f)
                        tracerStart = cameraRig.MainCamera.ViewportToWorldPoint(uv);
                }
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

        internal void LanConfirm(HitResult result, Vector3 normal, bool armor, bool broke, bool helmet)
        {
            TriggerHitConfirmationFeedback(in result,result.HitPoint,normal,true,result.IsHeadshot,armor,broke,helmet,result.TargetName);
            TacOpsEvents.RaiseHitConfirmed(result);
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

            // Fallback streak count for standalone hits without an enemy event.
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

            // 2. Confirmed flesh and ceramic hits only. A LAN interaction with
            // a wooden or metal prop can also return a successful damage result.
            bool spawnedEnemyVfx = false;
            if ((isArmorHit || isArmorBreak || (result.SurfaceType == SurfaceType.Flesh && result.DamageDealt > 0f))
                && TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
            {
                vfxMgr.SpawnEnemyHitFeedback(hitPoint, hitNormal, isHeadshot, isArmorHit, result.Killed, isArmorBreak);
                spawnedEnemyVfx = true;
            }

            // 3. The audio manager merges this contact with any confirmed elimination.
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

            // 4. Brief kill confirmation without extra aim rotation.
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
                case WeaponId.Chigurh:
                case WeaponId.M870:  return 1.55f;
                case WeaponId.Oryx:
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

        private void ApplyShotRecoil(WeaponDataSO data, float adsBlend, ShotResponse response)
        {
            if (cameraRig == null) return;

            if (_burstShotIndex == 0)
            {
                _recoilBurstSeed = Random.Range(0f, Mathf.PI * 2f);
            }

            WeaponAttachmentModifiers mods = GetActiveAttachmentModifiers();
            float driftScale = Mathf.Clamp(data.RecoilHorizontalDriftScale > 0.05f ? data.RecoilHorizontalDriftScale : 1.0f, 0.25f, 2.5f);

            float pitchKick;
            float yawKick;

            if (data.RecoilPattern != null && data.RecoilPattern.Length > 0)
            {
                Vector2 sample = data.RecoilPattern[_burstShotIndex % data.RecoilPattern.Length];
                // Keep the authored pattern learnable through a burst.
                float wander = Mathf.SmoothStep(.22f, 1f, _burstShotIndex / 7f);
                pitchKick = sample.x * (1f + Random.Range(-.035f, .035f) * wander);
                // Layer subtle organic sinusoidal sway + micro-jitter onto the learnable weapon S-curve
                float organicSway = data.DefaultFireMode == FireMode.Auto
                    ? Mathf.Sin(_burstShotIndex * 0.58f + _recoilBurstSeed) * .105f * driftScale
                    : 0f;
                yawKick = (sample.y * driftScale) + (organicSway + Random.Range(-.055f, .055f) * driftScale) * wander;
            }
            else
            {
                pitchKick = Random.Range(data.RecoilPitchMin, data.RecoilPitchMax);
                yawKick = Random.Range(data.RecoilYawMin, data.RecoilYawMax) * driftScale;
            }

            bool isCrouching = playerMotor != null && playerMotor.IsCrouching;
            float tacStanceBlend = weaponRig != null ? weaponRig.TacStanceBlend : (_isTacStanceActive ? 1f : 0f);
            float tacRecoilMult = Mathf.Lerp(1f, Mathf.Clamp(data.TacStanceRecoilScale, 0.4f, 1f), tacStanceBlend * (1f - adsBlend));

            float verticalStanceScale = Mathf.Lerp(1f, data.AdsRecoilMultiplier, adsBlend) * tacRecoilMult;
            float horizontalStanceScale = Mathf.Lerp(1f, data.AdsRecoilMultiplier * 0.88f, adsBlend) * tacRecoilMult;
            if (playerMotor && playerMotor.IsGrounded && playerMotor.PlanarSpeed < .65f)
            {
                float brace = adsBlend * Mathf.Abs(playerMotor.LeanNormalized);
                horizontalStanceScale *= 1f - .16f * brace;
                verticalStanceScale *= 1f - .08f * brace;
            }
            if (isCrouching)
            {
                // Strong crouch bracing (especially rewarding on MG-55 LMG!)
                verticalStanceScale *= data.Category == WeaponCategory.LMG ? 0.50f : 0.68f;
                horizontalStanceScale *= data.Category == WeaponCategory.LMG ? 0.42f : 0.62f;
            }

            float support = playerMotor ? playerMotor.FootPlant : 0f;
            float rest = Supported;
            verticalStanceScale *= 1f - .48f * rest;
            horizontalStanceScale *= 1f - .60f * rest;
            cameraRig.AddRecoil(
                pitchKick * verticalStanceScale * response.Lift * mods.VerticalRecoilMultiplier,
                yawKick * horizontalStanceScale * response.Drift * mods.HorizontalRecoilMultiplier * (1f - .12f * support),
                data.RecoilSnappiness * response.Attack,
                data.RecoilRecoverySpeed * response.Recovery,
                data.SecondsBetweenShots,
                permanentClimbFraction: 0f);
        }

        private bool CanStartReload()
        {
            if (_isReloading || _activeSlot == null || _activeSlot.Data == null) return false;
            return _activeSlot.AmmoInMag < _activeSlot.Data.MagazineSize && _activeSlot.ReserveAmmo > 0;
        }

        private void StartReloadTrack(float seconds, float start = 0f)
        {
            string key = weaponRig ? weaponRig.ReloadTrackKey((int)_shellReloadPhase) : null;
            _hasReloadTrack = ResolveAudioManager()?.PlayPlayerAction(key, seconds, start) == true;
        }

        private void StartReload()
        {
            CancelPendingAutoReload();
            WeaponDataSO data = _activeSlot.Data;
            _isReloading = true;
            _hasReloadTrack = false;
            var checkpoint = _activeSlot.Resume;
            _activeSlot.Resume = default;
            _reloadInitialRounds = checkpoint.Progress > 0f ? checkpoint.InitialRounds : _activeSlot.AmmoInMag;
            _isEmptyReload = _reloadInitialRounds <= 0;
            _reloadTimer = 0f;
            _reloadAmmoCommitted = false;
            _playedMagOutSfx = false;
            _playedMagInSfx = false;
            _playedBoltRackSfx = false;
            _shotgunReloadShellCuesPlayed = 0;
            _pendingPumpRackTimer = 0f;
            _isAiming = false;
            ClearTacStanceState(immediateRigSync: false);
            _fireBufferTimer = 0f;
            ClearSniperScopeState(resetZoom: false);

            // Keep full sprint & tactical-sprint momentum while reloading across all weapons (including B12 shells)
            playerMotor?.AllowSprintDuringReload();

            bool useIncrementalShells = data.SupportsIncrementalShellReload || (data.WeaponId == WeaponId.M870 || data.WeaponId == WeaponId.Chigurh);
            if (useIncrementalShells)
            {
                _shellReloadStartedEmpty = _isEmptyReload;
                _shellReloadTargetCount = Mathf.Max(1, Mathf.Min(data.MagazineSize - _activeSlot.AmmoInMag, _activeSlot.ReserveAmmo));
                _shellReloadInsertedCount = 0;
                _shellReloadInterruptRequested = false;
                _shellReloadFireAfterInterrupt = false;
                _shellInsertCommittedThisCycle = false;

                _shellReloadPhase = IncrementalReloadPhase.Start;
                _shellPhaseTimer = 0f;
                _shellPhaseDuration = Mathf.Max(0.12f, data.ShellReloadStartSeconds);
                _reloadDuration = _shellPhaseDuration
                    + _shellReloadTargetCount * Mathf.Max(0.15f, data.ShellInsertSeconds)
                    + Mathf.Max(0.14f, data.ShellReloadEndSeconds);

                weaponRig?.StartIncrementalShellReload(_isEmptyReload, _shellPhaseDuration);
                StartReloadTrack(_shellPhaseDuration);
                // On the 11-87 the bolt closes during the empty start, before the tube loop.
                _playedBoltRackSfx = _isEmptyReload && _hasReloadTrack;
                PublishWeaponHud();
                return;
            }

            _shellReloadPhase = IncrementalReloadPhase.None;
            _reloadDuration = _isEmptyReload ? data.EmptyReloadSeconds : data.TacticalReloadSeconds;

            _reloadTimer = _reloadDuration * checkpoint.Progress;
            _playedMagOutSfx = checkpoint.Progress > 0f;
            _playedMagInSfx = _reloadAmmoCommitted = checkpoint.Seated;
            weaponRig?.StartReload(_isEmptyReload, _reloadDuration, _reloadInitialRounds, checkpoint.Progress);
            StartReloadTrack(_reloadDuration, checkpoint.Progress);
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

            if (_isReloading && _hasReloadTrack) return;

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
            if (_shellReloadPhase != IncrementalReloadPhase.None)
            {
                // Incremental shell reload state machine owns per-shell audio & +1 ammo commits deterministically
                return;
            }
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

            bool suppressed = GetActiveAttachmentModifiers().IsSuppressed;
            TacOpsAudioManager audioMgr = ResolveAudioManager();
            audioMgr?.PlayActionCycle(data.WeaponId, data.SecondsBetweenShots, suppressed);
            if (audioMgr && audioMgr.TryPlayFieldShot(data.WeaponId, muzzlePos, suppressed)) return;
            if (suppressed)
            {
                ITacOpsAudio suppAudio = TacOpsServices.Audio ?? ResolveAudioManager();
                if (suppAudio != null)
                {
                    suppAudio.PlayWeaponShotSuppressed(data.WeaponId, muzzlePos, true);
                    return;
                }
            }

            string code = ResolveWeaponCode(data);
            if (audioMgr != null)
            {
                if (data.WeaponId == WeaponId.Oryx && audioMgr.TryPlayOryx(muzzlePos)) return;
                audioMgr.PlayWeaponFireByCode(code, muzzlePos, true, 1.0f);
                return;
            }

            if ((data.WeaponId == WeaponId.M870 || data.WeaponId == WeaponId.Chigurh))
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
            if (!_isReloading && audioMgr && audioMgr.PlayPlayerAction("A_W_Herrington_11-87_Cycle"))
                return;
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
            if (!_isReloading || _reloadAmmoCommitted || _shellReloadPhase != IncrementalReloadPhase.None || _activeSlot == null || _activeSlot.Data == null)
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
            if (!TacOpsMatchSettings.InRange) _activeSlot.ReserveAmmo -= loaded;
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
            if (weaponRig && weaponRig.TacticalReloadCommit > 0f)
            {
                magInFallback = weaponRig.TacticalReloadCommit;
                if (data.WeaponId == WeaponId.SR7 || data.WeaponId == WeaponId.MG55)
                {
                    magOutFallback = MagazineOut;
                    // Empty MX68 starts by cocking the gun, Mk14 cycles after seating.
                    boltFallback = data.WeaponId == WeaponId.MG55 ? 35f / 265f : 117f / 175f;
                }
            }
            if (t >= magInFallback && !_reloadAmmoCommitted) HandleReloadAmmoCommittedEvent();

            if (!_hasReloadTrack && (data.WeaponId == WeaponId.M870 || data.WeaponId == WeaponId.Chigurh))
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
            else if (!_hasReloadTrack)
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

        private void BeginIncrementalShellEndPhase(bool fastInterrupt)
        {
            WeaponDataSO data = _activeSlot != null ? _activeSlot.Data : null;
            float baseEnd = data != null ? Mathf.Max(0.14f, data.ShellReloadEndSeconds) : 0.32f;
            _shellReloadPhase = IncrementalReloadPhase.End;
            _shellPhaseTimer = 0f;
            _shellPhaseDuration = fastInterrupt
                ? (_shellReloadStartedEmpty ? Mathf.Min(baseEnd, 0.24f) : 0.11f)
                : baseEnd;
            StartReloadTrack(_shellPhaseDuration);
            if (_shellReloadStartedEmpty && !_playedBoltRackSfx)
            {
                _playedBoltRackSfx = true;
                PlayPumpRackDeduplicated(0.94f);
            }
        }

        private bool TickIncrementalShellReload(float dt)
        {
            WeaponDataSO data = _activeSlot != null ? _activeSlot.Data : null;
            if (data == null)
            {
                CancelReload();
                return false;
            }

            _reloadTimer += dt;
            _shellPhaseTimer += dt;
            float phaseT = Mathf.Clamp01(_shellPhaseTimer / Mathf.Max(0.05f, _shellPhaseDuration));
            float overallT = Mathf.Clamp01(_reloadTimer / Mathf.Max(0.1f, _reloadDuration));

            weaponRig?.SetIncrementalShellReloadState(
                (int)_shellReloadPhase,
                phaseT,
                _shellReloadStartedEmpty,
                _shellReloadInsertedCount,
                overallT);

            if (_shellReloadPhase == IncrementalReloadPhase.Start)
            {
                if (phaseT >= 1f)
                {
                    if (_activeSlot.AmmoInMag < data.MagazineSize && _activeSlot.ReserveAmmo > 0 && !_shellReloadInterruptRequested)
                    {
                        _shellReloadPhase = IncrementalReloadPhase.InsertShell;
                        _shellPhaseTimer = 0f;
                        _shellPhaseDuration = Mathf.Max(0.15f, data.ShellInsertSeconds);
                        _shellInsertCommittedThisCycle = false;
                        StartReloadTrack(_shellPhaseDuration);
                    }
                    else
                    {
                        BeginIncrementalShellEndPhase(fastInterrupt: _shellReloadInterruptRequested);
                    }
                }
            }
            else if (_shellReloadPhase == IncrementalReloadPhase.InsertShell)
            {
                // Commit +1 shell right as the thumb seats the shell into the magazine tube (updating HUD immediately!)
                if (!_shellInsertCommittedThisCycle && phaseT >= 0.55f)
                {
                    _shellInsertCommittedThisCycle = true;
                    if (_activeSlot.AmmoInMag < data.MagazineSize && _activeSlot.ReserveAmmo > 0)
                    {
                        _activeSlot.AmmoInMag += 1;
                        if (!TacOpsMatchSettings.InRange) _activeSlot.ReserveAmmo -= 1;
                        _shellReloadInsertedCount += 1;
                        if (!_hasReloadTrack) PlayShellInsertDeduplicated(0.90f);
                        UpdateSlideLockVisual();
                        PublishWeaponHud();
                    }
                }

                if (phaseT >= 1f)
                {
                    bool tubeFull = _activeSlot.AmmoInMag >= data.MagazineSize || _activeSlot.ReserveAmmo <= 0;
                    if (tubeFull || (_shellReloadInterruptRequested && _activeSlot.AmmoInMag > 0))
                    {
                        BeginIncrementalShellEndPhase(fastInterrupt: _shellReloadInterruptRequested);
                    }
                    else
                    {
                        // Seamless next shell cycle
                        _shellPhaseTimer = 0f;
                        _shellPhaseDuration = Mathf.Max(0.15f, data.ShellInsertSeconds);
                        _shellInsertCommittedThisCycle = false;
                        StartReloadTrack(_shellPhaseDuration);
                    }
                }
            }
            else if (_shellReloadPhase == IncrementalReloadPhase.End)
            {
                if (phaseT >= 1f)
                {
                    bool fireNow = _shellReloadFireAfterInterrupt && _activeSlot.AmmoInMag > 0;
                    _isReloading = false;
                    _isEmptyReload = false;
                    _reloadTimer = 0f;
                    _shellReloadPhase = IncrementalReloadPhase.None;
                    _shellReloadInterruptRequested = false;
                    _shellReloadFireAfterInterrupt = false;
                    weaponRig?.FinishReload();
                    UpdateSlideLockVisual();
                    if (fireNow)
                    {
                        _fireBufferTimer = 0.22f;
                    }
                    PublishWeaponHud();
                    return fireNow;
                }
            }

            PublishWeaponHud();
            return false;
        }

        private void CancelReload()
        {
            ResolveAudioManager()?.StopPlayerAction();
            _hasReloadTrack = false;
            CancelPendingAutoReload();
            _isReloading = false;
            _isEmptyReload = false;
            _reloadTimer = 0f;
            _reloadAmmoCommitted = false;
            _shellReloadPhase = IncrementalReloadPhase.None;
            _shellPhaseTimer = 0f;
            _shellInsertCommittedThisCycle = false;
            _shellReloadInterruptRequested = false;
            _shellReloadFireAfterInterrupt = false;
            weaponRig?.CancelReload();
        }

        private void StartMeleeBash()
        {
            CancelPendingAutoReload();
            if (_isReloading) InterruptReload();
            ClearTacStanceState(immediateRigSync: false);
            ClearSniperScopeState(resetZoom: false);
            _isSwapping = false;
            _pendingSwapSlotIndex = -1;
            _isAiming = false;
            _isMeleeActive = true;
            _meleeTimer = 0f;
            _meleeHitEvaluated = false;
            _meleeCooldownTimer = meleeCooldown;

            Transform eye = aimOrigin != null ? aimOrigin : transform;
            playerMotor?.ApplyMeleeLunge(eye.forward, meleeLungeSpeed);
            cameraRig?.AddMeleeSwingPunch(isImpact: false);
            weaponRig?.SetMeleeState(true, 0f);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.MeleeSwing, transform.position, 0.9f, Random.Range(0.95f, 1.06f));
        }

        private void TickMelee(float dt)
        {
            _meleeTimer += dt;
            float t = Mathf.Clamp01(_meleeTimer / Mathf.Max(0.15f, meleeDuration));
            weaponRig?.SetMeleeState(true, t);

            float impactAt = IsKarambitEquipped && _knife is KarambitView claw ? claw.ContactFraction : meleeHitTimeNormalized;
            if (!_meleeHitEvaluated && t >= impactAt)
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
            Physics.SyncTransforms();
            Transform eye = aimOrigin != null ? aimOrigin : transform;
            if (LanRoom.Playing)
            {
                LanRoom.Current.Shoot(eye.position, eye.forward, WeaponId.Melee, 0);
                // The host owns damage. Predict only a cosmetic scrape on an
                // inert surface, never on a player, a target or a breakable.
                if (IsKnifeEquipped && Physics.Raycast(eye.position, eye.forward, out var wallHit,
                    meleeRange, TacOpsLayers.PlayerBulletHitMask, QueryTriggerInteraction.Ignore)
                    && !wallHit.rigidbody && !wallHit.collider.GetComponentInParent<TacOpsHitbox>()
                    && wallHit.collider.GetComponentInParent<IDamageable>() == null
                    && !wallHit.collider.GetComponentInParent<TacOpsDestructibleWall>())
                {
                    var material = TacOps.Core.EncoreGround.TryRead(in wallHit, out var ground)
                        ? ground : ResolveSurfaceType(wallHit.collider);
                    KnifeSurfaceContact(eye, wallHit, material, true);
                }
                return;
            }
            RaycastHit hit = default;
            bool hasHit = false;

            // Priority 1: Crisp center-aim raycast so aiming straight at a soft wood/drywall panel or enemy
            // never snags on an adjacent wall frame or floor edge!
            if (Physics.Raycast(
                eye.position,
                eye.forward,
                out RaycastHit directHit,
                meleeRange,
                TacOpsLayers.PlayerBulletHitMask,
                QueryTriggerInteraction.Ignore))
            {
                bool directIsPriorityTarget = directHit.collider.GetComponent<TacOpsHitbox>() != null
                    || directHit.collider.GetComponent<TacOpsDestructibleCell>() != null
                    || directHit.collider.GetComponent<IDamageable>() != null
                    || directHit.collider.GetComponentInParent<IDamageable>() != null;
                if (directIsPriorityTarget)
                {
                    hit = directHit;
                    hasHit = true;
                }
            }

            // Priority 2: Forgiving melee arc SphereCast (origin backed up 12cm to avoid flush-wall start-overlap miss!)
            if (!hasHit)
            {
                Vector3 castOrigin = eye.position - eye.forward * 0.12f;
                float castDist = meleeRange + 0.12f;
                float safeRadius = Mathf.Min(meleeSphereRadius, 0.34f);
                if (Physics.SphereCast(
                    castOrigin,
                    safeRadius,
                    eye.forward,
                    out RaycastHit sphereHit,
                    castDist,
                    TacOpsLayers.PlayerBulletHitMask,
                    QueryTriggerInteraction.Ignore))
                {
                    hit = sphereHit;
                    hasHit = true;
                }
                else if (directHit.collider != null)
                {
                    hit = directHit;
                    hasHit = true;
                }
            }

            if (!hasHit || hit.collider == null)
            {
                return;
            }

            TacOpsHitbox hitbox = hit.collider.GetComponent<TacOpsHitbox>();
            TacOpsEnemyAI enemyAi = hitbox != null ? hitbox.Owner : hit.collider.GetComponentInParent<TacOpsEnemyAI>();
            IDamageable damageable = hitbox != null
                ? (IDamageable)hitbox
                : (hit.collider.GetComponent<IDamageable>() ?? hit.collider.GetComponentInParent<IDamageable>());

            SurfaceType surface = TacOps.Core.EncoreGround.TryRead(in hit, out var terrain) ? terrain : ResolveSurfaceType(hit.collider);
            bool spawnedEnemyVfx = false;
            TacOpsDestructibleCell meleeCell = hit.collider.GetComponent<TacOpsDestructibleCell>()
                ?? hit.collider.GetComponentInParent<TacOpsDestructibleCell>();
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
            else if (meleeCell == null)
            {
                // Fallback if outer wall collider was struck: route melee breach onto the nearest soft-wall cell
                TacOpsDestructibleWall wall = hit.collider.GetComponent<TacOpsDestructibleWall>()
                    ?? hit.collider.GetComponentInParent<TacOpsDestructibleWall>();
                if (wall != null)
                {
                    wall.OnKicked(eye.position, eye.forward, 26f, gameObject);
                    meleeShatteredCell = true;
                    surface = wall.WallSurfaceType;
                }
            }

            if (IsKnifeEquipped && surface == SurfaceType.Flesh) _knife.Impact();
            else TacOpsServices.Audio?.PlayOneShot(SoundEventId.MeleeHit, hit.point, 0.95f, Random.Range(0.95f, 1.05f));
            TacOpsEvents.RaiseAudibleThreatEmitted(hit.point, meleeShatteredCell ? 16f : 7f, true);
            if (!spawnedEnemyVfx && surface != SurfaceType.Flesh)
            {
                if (IsKnifeEquipped)
                {
                    // A sphere cast reports rounded normals at corners. Use the
                    // true wall face when both casts struck the same collider.
                    if (!enemyAi && !hitbox)
                    {
                        if (directHit.collider && directHit.collider == hit.collider) hit = directHit;
                        KnifeSurfaceContact(eye, hit, surface, !meleeShatteredCell &&
                            damageable is not TacOps.Combat.RangePlate);
                    }
                }
                else if (TacOpsServices.Vfx is TacOpsVfxManager meleeVfxMgr)
                {
                    meleeVfxMgr.SpawnImpact(hit.point, hit.normal, surface, isPlayerShot: true, spawnDecal: !meleeShatteredCell);
                }
                else if (!meleeShatteredCell)
                {
                    TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, surface);
                }
            }
            cameraRig?.AddMeleeSwingPunch(isImpact: true);
        }

        private void StartCookingGrenade()
        {
            CancelPendingAutoReload();
            if (_isReloading) InterruptReload();
            ClearTacStanceState(immediateRigSync: false);
            ClearSniperScopeState(resetZoom: false);
            _isSwapping = false;
            _pendingSwapSlotIndex = -1;
            _isAiming = false;
            _isCookingGrenade = true;
            _isThrowingGrenade = false;
            _grenadeFuseRemaining = fragFuseSeconds;
            _grenadeThrowTimer = 0f;

            playerMotor?.CancelSprintForCombat();
            weaponRig?.SetGrenadeState(true, true, 0f, _grenadeFuseRemaining, fragFuseSeconds);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.GrenadePin, transform.position, 0.85f, 1f);
        }

        private void TickGrenade(float dt)
        {
            if (_isCookingGrenade)
            {
                _grenadeFuseRemaining -= dt;
                weaponRig?.SetGrenadeState(true, true, 0f, Mathf.Max(0f, _grenadeFuseRemaining), fragFuseSeconds);

                // Real overcook detonation: holding G past 0s detonates right in the player's hand!
                if (_grenadeFuseRemaining <= 0f)
                {
                    DetonateOvercookedGrenadeInHand();
                    return;
                }

                bool released = playerInput.GrenadeReleasedThisFrame
                    || (!playerInput.GrenadeHeld && _grenadeFuseRemaining < fragFuseSeconds - 0.12f);

                if (released)
                {
                    ReleaseCookedGrenade();
                }
            }
            else if (_isThrowingGrenade)
            {
                _grenadeThrowTimer += dt;
                float t = Mathf.Clamp01(_grenadeThrowTimer / Mathf.Max(0.26f, fragThrowRecoverySeconds));
                weaponRig?.SetGrenadeState(true, false, t, 0f, fragFuseSeconds);

                if (t >= 1f)
                {
                    _isThrowingGrenade = false;
                    weaponRig?.SetGrenadeState(false, false, 0f, fragFuseSeconds, fragFuseSeconds);
                }
            }
        }

        private void DetonateOvercookedGrenadeInHand()
        {
            _isCookingGrenade = false;
            _isThrowingGrenade = false;
            _grenadeThrowTimer = 0f;
            _fragCount = Mathf.Max(0, _fragCount - 1);
            weaponRig?.SetGrenadeState(false, false, 0f, fragFuseSeconds, fragFuseSeconds);

            Transform eye = aimOrigin != null ? aimOrigin : transform;
            Vector3 handPos = eye.position + eye.forward * 0.28f - eye.up * 0.10f + eye.right * 0.08f;
            TacOpsFragGrenade grenade;
            if (fragGrenadePrefab != null)
            {
                GameObject go = Instantiate(fragGrenadePrefab, handPos, eye.rotation);
                grenade = go.GetComponent<TacOpsFragGrenade>() ?? go.AddComponent<TacOpsFragGrenade>();
            }
            else
            {
                grenade = TacOpsFragGrenade.CreateFallbackGrenade(handPos, eye.rotation);
            }

            grenade.Initialize(gameObject, true, 0.001f, Vector3.zero, Vector3.zero);
            grenade.Detonate();
            PublishWeaponHud();
        }

        private void ReleaseCookedGrenade()
        {
            _isCookingGrenade = false;
            _isThrowingGrenade = true;
            _grenadeThrowTimer = 0f;
            _fragCount = Mathf.Max(0, _fragCount - 1);

            Transform eye = aimOrigin != null ? aimOrigin : transform;

            // Steep downward aim (> 40 deg pitch): soften velocity & shorten spawn distance so dropping a grenade
            // at your feet drops cleanly instead of ricocheting away across the room!
            float downAngleDeg = Mathf.Asin(Mathf.Clamp(-eye.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float dropFactor = downAngleDeg > 40f
                ? Mathf.Clamp01(Mathf.InverseLerp(40f, 75f, downAngleDeg))
                : 0f;

            float forwardDist = Mathf.Lerp(0.52f, 0.26f, dropFactor);
            Vector3 desiredOffset = eye.forward * forwardDist - eye.up * 0.08f + eye.right * Mathf.Lerp(0.10f, 0.04f, dropFactor);
            Vector3 spawnPos = eye.position + desiredOffset;
            float offsetLen = desiredOffset.magnitude;
            if (offsetLen > 0.05f && Physics.Raycast(
                eye.position,
                desiredOffset / offsetLen,
                out RaycastHit wallHit,
                offsetLen + 0.08f,
                TacOpsLayers.WorldGeometryMask,
                QueryTriggerInteraction.Ignore))
            {
                spawnPos = eye.position + (desiredOffset / offsetLen) * Mathf.Max(0.12f, wallHit.distance - 0.10f);
            }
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

            float effectiveThrowSpeed = Mathf.Lerp(fragThrowSpeed, 2.0f, dropFactor);
            float effectiveUpBoost = Mathf.Lerp(fragThrowUpwardBoost, 0.20f, dropFactor);
            Vector3 playerVel = playerMotor != null ? playerMotor.Velocity : Vector3.zero;
            Vector3 throwVelocity = eye.forward * effectiveThrowSpeed
                + Vector3.up * effectiveUpBoost
                + playerVel * Mathf.Lerp(0.35f, 0.15f, dropFactor);
            Vector3 spin = eye.right * Mathf.Lerp(8.5f, 2.8f, dropFactor) + Vector3.up * Mathf.Lerp(3.2f, 1.2f, dropFactor);

            grenade.Initialize(gameObject, true, Mathf.Max(0.05f, _grenadeFuseRemaining), throwVelocity, spin);
            cameraRig?.AddGrenadeThrowPunch();
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.MeleeSwing, transform.position, 0.55f, 1.15f);
            PublishWeaponHud();
        }

        private void UpdateAdsAndSpread(float dt)
        {
            WeaponDataSO data = _activeSlot != null ? _activeSlot.Data : null;
            if (data == null) return;

            bool canAim = !IsKnifeEquipped && !_isReloading
                && !IsHandlingKit
                && !_isSwapping
                && !_isMeleeActive
                && !_isCookingGrenade
                && !_isThrowingGrenade
                && (playerMotor == null || !playerMotor.IsVaulting);

            bool hasLaser = ActiveWeaponHasLaser;
            bool toggleAdsMode = playerInput != null && playerInput.IsToggleAdsEnabled;
            bool aimHeldInput = canAim && playerInput != null && playerInput.AimHeld;
            bool tacTogglePressed = canAim && playerInput != null && playerInput.TacStanceTogglePressedThisFrame;
            bool shortRmbTap = canAim && !toggleAdsMode && playerInput != null && playerInput.ShortRightClickTacStancePressedThisFrame;
            bool isActivelySprinting = playerMotor != null && (playerMotor.IsSprinting || playerMotor.IsTacticalSprinting);
            float holdThreshold = playerInput != null ? playerInput.ShortRightClickMaxSeconds : 0.14f;
            bool effectiveAimHeld = false;
            bool enterCompensatedAds = false;

            if (!canAim || !hasLaser)
            {
                if (canAim && (tacTogglePressed || shortRmbTap) && !hasLaser)
                {
                    ShowCombatToast(LocKey.ToastTacStanceNeedsLaser, 2.0f);
                    if (tacTogglePressed)
                    {
                        TacOpsServices.Audio?.PlayOneShot(SoundEventId.DryFire, transform.position, 0.34f, 1.28f);
                    }
                }
                _tacStanceToggledFromHip = false;
                _aimModePrefersTacStance = false;
                _rmbHoldConfirmedThisPress = false;
                _adsEntryCompensated = false;
                effectiveAimHeld = aimHeldInput; // Bare guns have no Tac-Stance -> pure 0ms instant ADS
                if (!canAim)
                {
                    _wasAimHeldInput = false;
                    _aimHoldElapsedSeconds = 0f;
                }
            }
            else
            {
                if (toggleAdsMode)
                {
                    // Toggle-ADS mode: RMB toggles ADS with 0ms delay; [N] flips full ADS <-> Tac-Stance (or toggles from hipfire)
                    _rmbHoldConfirmedThisPress = false;
                    _adsEntryCompensated = false;
                    if (aimHeldInput && !_wasAimHeldInput)
                    {
                        _tacStanceToggledFromHip = false;
                        _aimModePrefersTacStance = false;
                    }
                    else if (!aimHeldInput && _wasAimHeldInput)
                    {
                        _aimModePrefersTacStance = false;
                        _tacStanceToggledFromHip = false;
                    }

                    if (tacTogglePressed)
                    {
                        if (aimHeldInput)
                        {
                            _aimModePrefersTacStance = !_aimModePrefersTacStance;
                        }
                        else
                        {
                            _tacStanceToggledFromHip = !_tacStanceToggledFromHip;
                        }
                    }

                    effectiveAimHeld = aimHeldInput;
                }
                else if (playerInput == null || !playerInput.IsShortRightClickTacStanceEnabled)
                {
                    // Default Hold-to-ADS mode (short RMB Tac-Stance OFF): pure 0ms instant straight ADS on RMB;
                    // [N] toggles Tactical Stance from hipfire OR swaps live Full ADS <-> Tac-Stance while holding RMB.
                    _rmbHoldConfirmedThisPress = aimHeldInput;
                    _adsEntryCompensated = false;
                    if (aimHeldInput && !_wasAimHeldInput)
                    {
                        _tacStanceToggledFromHip = false;
                        _aimModePrefersTacStance = false;
                    }
                    else if (!aimHeldInput && _wasAimHeldInput)
                    {
                        _aimHoldElapsedSeconds = 0f;
                        _aimModePrefersTacStance = false;
                    }

                    if (tacTogglePressed)
                    {
                        if (aimHeldInput)
                        {
                            _aimModePrefersTacStance = !_aimModePrefersTacStance;
                        }
                        else
                        {
                            _tacStanceToggledFromHip = !_tacStanceToggledFromHip;
                        }
                    }

                    effectiveAimHeld = aimHeldInput;
                }
                else
                {
                    // Optional Hold-to-ADS + Short RMB Tac-Stance enabled in Settings: hold current stance steady inside the
                    // brief shortRightClickMaxSeconds (0.14s) tap/hold disambiguation window so short RMB taps produce a
                    // single smooth Hipfire <-> Tac-Stance arc with zero premature ADS jerk or double sound.
                    // Once held >= threshold, confirm Full ADS with a faster compensated rise curve.
                    if (aimHeldInput)
                    {
                        _aimHoldElapsedSeconds = _wasAimHeldInput ? (_aimHoldElapsedSeconds + dt) : 0f;
                        bool isTrackingFreshPress = playerInput != null && playerInput.IsRmbHoldTracking;
                        float trackedHeldSeconds = isTrackingFreshPress
                            ? playerInput.CurrentAimHoldSeconds
                            : _aimHoldElapsedSeconds;

                        if (!isTrackingFreshPress || trackedHeldSeconds >= holdThreshold)
                        {
                            if (!_rmbHoldConfirmedThisPress && isTrackingFreshPress)
                            {
                                enterCompensatedAds = true;
                            }
                            _rmbHoldConfirmedThisPress = true;
                            _tacStanceToggledFromHip = false;
                        }
                    }
                    else if (_wasAimHeldInput)
                    {
                        _aimHoldElapsedSeconds = 0f;
                        _aimModePrefersTacStance = false;
                        _rmbHoldConfirmedThisPress = false;
                        _adsEntryCompensated = false;
                    }

                    if (shortRmbTap)
                    {
                        _tacStanceToggledFromHip = !_tacStanceToggledFromHip;
                        _aimModePrefersTacStance = false;
                        _rmbHoldConfirmedThisPress = false;
                        _adsEntryCompensated = false;
                    }
                    else if (tacTogglePressed)
                    {
                        if (aimHeldInput)
                        {
                            if (!_rmbHoldConfirmedThisPress)
                            {
                                // Pressing [N] inside the 0.14s window commits immediately without double-toggle on release
                                _rmbHoldConfirmedThisPress = true;
                                _aimModePrefersTacStance = !_tacStanceToggledFromHip;
                                _tacStanceToggledFromHip = false;
                            }
                            else
                            {
                                _aimModePrefersTacStance = !_aimModePrefersTacStance;
                            }
                            _adsEntryCompensated = false;
                        }
                        else
                        {
                            _tacStanceToggledFromHip = !_tacStanceToggledFromHip;
                        }
                    }

                    effectiveAimHeld = aimHeldInput && _rmbHoldConfirmedThisPress;
                }

                // Starting to sprint cancels hipfire-toggled Tac-Stance cleanly (unless player JUST triggered it this frame!)
                if (isActivelySprinting && !tacTogglePressed && !shortRmbTap && !effectiveAimHeld)
                {
                    _tacStanceToggledFromHip = false;
                }
            }

            _wasAimHeldInput = aimHeldInput;

            bool wantsTacStance = canAim && hasLaser && (effectiveAimHeld ? _aimModePrefersTacStance : _tacStanceToggledFromHip);
            bool wantsFullAds = canAim && effectiveAimHeld && !wantsTacStance;

            _wasAiming = _isAiming;
            _wasTacStanceActive = _isTacStanceActive;
            _isAiming = wantsFullAds;
            _isTacStanceActive = wantsTacStance;

            if (_isAiming && !_wasAiming)
            {
                _adsEntryCompensated = enterCompensatedAds;
                playerMotor?.CancelSprintForCombat();
                if (ResolveAudioManager()?.PlayKitAction(data.WeaponId, "AimIn") != true)
                    TacOpsServices.Audio?.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.42f, 1.05f);
            }
            else if (!_isAiming)
            {
                _adsEntryCompensated = false;
                if (_wasAiming && !_isTacStanceActive)
                {
                    if (ResolveAudioManager()?.PlayKitAction(data.WeaponId, "AimOut") != true)
                        TacOpsServices.Audio?.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.30f, 0.90f);
                }
            }

            if (_isTacStanceActive && !_wasTacStanceActive)
            {
                playerMotor?.CancelSprintForCombat();
                if (tacticalLaser != null && !tacticalLaser.IsLaserEnabled)
                {
                    tacticalLaser.SetLaserEnabled(true, playSfx: false);
                }
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.34f, 1.20f);
            }
            else if (!_isTacStanceActive && _wasTacStanceActive && !_isAiming)
            {
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.24f, 0.96f);
            }

            WeaponAttachmentModifiers attachMods = GetActiveAttachmentModifiers();
            float baseAdsTime = Mathf.Max(0.06f, data.AdsTransitionSeconds * attachMods.AdsTimeMultiplier);
            float adsTransitionSeconds = (_isAiming && _adsEntryCompensated)
                ? Mathf.Max(0.065f, baseAdsTime * 0.68f)
                : baseAdsTime;
            if (playerMotor && _isAiming)
                adsTransitionSeconds *= 1f - .16f * playerMotor.FootPlant;
            weaponRig?.SetAdsTarget(_isAiming, adsTransitionSeconds);
            weaponRig?.SetTacStanceState(_isTacStanceActive, 12f);
            float adsBlend = weaponRig != null ? weaponRig.AdsVisualBlend : (_isAiming ? 1f : 0f);
            float rawAds = weaponRig != null ? weaponRig.AdsRawProgress : (_isAiming ? 1f : 0f);
            float tacStanceBlend = weaponRig != null ? weaponRig.TacStanceBlend : (_isTacStanceActive ? 1f : 0f);
            cameraRig?.SetTacStanceBlend(tacStanceBlend, data.TacStanceFovZoomDeg);

            if (weaponRig == null)
            {
                if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
                {
                    vfxMgr.SetMuzzleAdsBlend(adsBlend);
                }
                TacOpsHudController.Instance?.SetAdsBlend(adsBlend);
            }

            playerMotor?.SetCombatStance(
                _isAiming,
                adsBlend,
                data.AdsMoveSpeedMultiplier,
                _isTacStanceActive,
                tacStanceBlend,
                data.TacStanceMoveSpeedMultiplier);
            float baseHipFov = cameraRig != null ? cameraRig.BaseHipFov : 78f;

            bool isMagnifiedScope = IsActiveWeaponMagnifiedPipScope(data);
            if (isMagnifiedScope)
            {
                if (_isTacStanceActive || tacStanceBlend > 0.25f)
                {
                    // Entering Tac-Stance on SR-7 hides the magnified PiP scope & DOF immediately for fast canted CQB!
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
                    cameraRig?.SetAdsState(0f, baseHipFov, data.ViewmodelAdsFov, 0f);
                }
                else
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
                        scopeAlpha * (1f - .72f * Supported),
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

                float activeOpticZoom = weaponRig && weaponRig.IsUsingAuxSight ? 1.12f : TacOpsWeaponPresets.ResolveEffectiveOpticZoom(data, _activeSlot.Attachments.Optic, false);
                float computedAdsWorldFov = TacOpsWeaponPresets.ComputeAdsWorldFov(baseHipFov, data, activeOpticZoom);
                float effectiveVmAdsFov = ((data.WeaponId == WeaponId.SR7 || data.WeaponId == WeaponId.Oryx) && _activeSlot.Attachments.Optic != OpticAttachment.Default)
                    ? 60f
                    : data.ViewmodelAdsFov;
                cameraRig?.SetAdsState(adsBlend, computedAdsWorldFov, effectiveVmAdsFov);
            }

            // Bloom decay
            if (_bloomSpreadDegrees > 0f)
            {
                _bloomSpreadDegrees = Mathf.Max(0f, _bloomSpreadDegrees - data.SpreadRecoveryPerSecond * dt);
            }

            RefreshShotSpread(data, adsBlend, tacStanceBlend, attachMods);
        }

        private void RefreshShotSpread(WeaponDataSO data, float adsBlend, float tacStanceBlend, WeaponAttachmentModifiers attachMods)
        {
            bool hasLaser = ActiveWeaponHasLaser;
            float laserHipMult = (hasLaser && tacticalLaser != null && tacticalLaser.IsLaserVisuallyActive)
                ? Mathf.Lerp(Mathf.Min(tacticalLaser.HipfireSpreadMultiplier, attachMods.HipSpreadMultiplier), 1f, adsBlend)
                : (attachMods.HasLaser ? 1f : Mathf.Lerp(attachMods.HipSpreadMultiplier, 1f, adsBlend));
            float tacSpreadMult = Mathf.Lerp(1f, Mathf.Clamp(data.TacStanceSpreadMultiplier, 0.25f, 1f), tacStanceBlend * (1f - adsBlend));
            float baseSpread = Mathf.Lerp(
                data.HipSpreadDegrees * laserHipMult * tacSpreadMult,
                data.AdsSpreadDegrees * attachMods.AdsSpreadMultiplier,
                adsBlend);
            float moveBonus = 0f;
            float stanceMult = 1f;

            if (playerMotor != null)
            {
                float tacMoveSpreadScale = Mathf.Lerp(1f, 0.58f, tacStanceBlend);
                float movement = playerMotor.IsSettled ? 0f : playerMotor.PlanarSpeedNormalized;
                moveBonus += data.MoveSpreadDegrees * movement * Mathf.Lerp(1f, 0.25f, adsBlend) * laserHipMult * tacMoveSpreadScale;
                if (playerMotor.IsSprinting || playerMotor.IsTacticalSprinting || _sprintOutTimer > 0f)
                {
                    moveBonus += data.SprintSpreadDegrees * (1f - adsBlend);
                }
                if (!playerMotor.IsGrounded)
                {
                    float speed = Mathf.Abs(playerMotor.Velocity.y);
                    float apex = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 4.3f, speed));
                    float control = apex * (_burstShotIndex <= 1 ? 1f : .52f);
                    moveBonus += data.AirSpreadDegrees * Mathf.Lerp(1f, .45f, adsBlend)
                        * Mathf.Lerp(1f, Mathf.Lerp(.58f, .32f, adsBlend), control);
                }
                else if (playerMotor.IsSliding)
                {
                    // A straight, established slide steadies the stock. Turning across it costs support.
                    moveBonus *= Mathf.Lerp(1f, .62f, playerMotor.SlideSupport);
                }
                else if (playerMotor.IsSideStepping)
                {
                    moveBonus += .32f * data.MoveSpreadDegrees;
                }
                else if (playerMotor.HasSoftLanding)
                {
                    moveBonus *= .62f;
                }
                if (playerMotor.IsCrouching)
                {
                    stanceMult = 0.78f;
                }
            }

            float bloomScale = Mathf.Lerp(Mathf.Lerp(1f, 0.68f, tacStanceBlend), 0.45f, adsBlend);
            float braced = Supported * adsBlend;
            _currentSpreadDegrees = Mathf.Clamp(
                ((baseSpread + moveBonus) * stanceMult + _bloomSpreadDegrees * bloomScale) * (1f - .42f * braced),
                Mathf.Lerp(.05f,.018f,braced),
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
                weaponRig.SetFooting(playerMotor.FootPlant, playerMotor.HasSoftLanding);
                weaponRig.SetLocomotionState(
                    playerInput.UsingGamepadLook
                        ? playerInput.Look * (Time.unscaledDeltaTime * 175f / .12f)
                        : playerInput.Look,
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
            float tacStanceBlend = weaponRig != null ? weaponRig.TacStanceBlend : (_isTacStanceActive ? 1f : 0f);
            float reloadProgress = _isReloading && _reloadDuration > 0.01f
                ? Mathf.Clamp01(_reloadTimer / _reloadDuration)
                : 0f;

            int lowThreshold = Mathf.Max(1, Mathf.CeilToInt(data.MagazineSize * 0.25f));
            bool hasLaser = _activeSlot.Occupied && _activeSlot.HasLaserInstalled;
            WeaponAttachmentConfig activeAttach = GetActiveAttachmentConfig();
            OpticType effectiveOpticType = TacOpsWeaponPresets.ResolveEffectiveOpticType(data, activeAttach.Optic);
            WeaponHudState hud = new WeaponHudState
            {
                WeaponId = data.WeaponId,
                WeaponName = TacOpsWeaponPresets.GetCleanDisplayName(data.WeaponId),
                WeaponCode = ResolveWeaponCode(data),
                Category = data.Category,
                OpticType = effectiveOpticType,
                OpticZoomFactor = ActiveScopeZoomFactor,
                Slot = data.Slot,
                SlotIndex = _activeSlotIndex + 1,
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
                LaserEnabled = hasLaser && tacticalLaser != null && tacticalLaser.IsLaserEnabled,
                IsTacStanceActive = _isTacStanceActive,
                TacStanceBlend = tacStanceBlend,
                HasLaserInstalled = hasLaser,
                ActiveOpticAttachment = activeAttach.Optic,
                ActiveMuzzleAttachment = activeAttach.Muzzle,
                ActiveUnderbarrelAttachment = activeAttach.Underbarrel,
                ActiveSideRailAttachment = activeAttach.SideRail,
                IsSuppressed = activeAttach.IsSuppressed,
                ActiveLoadoutSlot = _activeSlotIndex,
                SlotPrimary = _loadoutSlots[LoadoutSlotRules.PrimaryIndex].ToHudEntry(_activeSlotIndex == LoadoutSlotRules.PrimaryIndex),
                SlotSecondary = _loadoutSlots[LoadoutSlotRules.SecondaryIndex].ToHudEntry(_activeSlotIndex == LoadoutSlotRules.SecondaryIndex),
                SlotPistol = _loadoutSlots[LoadoutSlotRules.PistolIndex].ToHudEntry(_activeSlotIndex == LoadoutSlotRules.PistolIndex)
            };

            TacOpsEvents.RaiseWeaponHudUpdated(hud);
        }

        private void HandleMatchSettingsChanged()
        {
            if (TacOpsMatchSettings.IsFullArsenalUnlocked)
            {
                UnlockAllArsenalWeapons(equipPrimaryIfStarter: _activeSlot == null || !_activeSlot.Occupied || _activeSlotIndex == LoadoutSlotRules.PistolIndex);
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
            bool weaponsChanged = _activeLoadout.PrimaryWeapon != selection.PrimaryWeapon
                || _activeLoadout.SecondaryWeapon != selection.SecondaryWeapon;
            _activeLoadout = selection;
            if (weaponsChanged)
            {
                ApplyLoadoutInternal(selection, _currentGameState != GameState.Playing);
            }
            else
            {
                for (int i = 0; i < _loadoutSlots.Length; i++)
                {
                    LoadoutSlotState slot = _loadoutSlots[i];
                    if (slot != null && slot.Occupied && slot.Data != null)
                    {
                        WeaponAttachmentConfig cfg = selection.GetAttachmentsFor(slot.WeaponId);
                        cfg.WeaponId = slot.WeaponId;
                        slot.Attachments = cfg;
                        slot.HasLaserInstalled = cfg.HasLaser;
                    }
                }
                if (_activeSlot != null && _activeSlot.Occupied && _activeSlot.Data != null)
                {
                    SyncActiveLaserAttachment();
                    weaponRig?.ApplyAttachments(_activeSlot.Data, in _activeSlot.Attachments, selection.ReticleColor);
                    PublishWeaponHud();
                }
                else
                {
                    weaponRig?.ApplyReticleColor(selection.ReticleColor);
                }
            }
        }

        private void HandleWeaponAttachmentsChanged(WeaponId weaponId, WeaponAttachmentConfig config)
        {
            if (weaponId == ActiveWeaponId) FinishFieldAction();
            config.WeaponId = weaponId;
            _activeLoadout.SetAttachmentsFor(in config);

            bool affectedActive = false;
            for (int i = 0; i < _loadoutSlots.Length; i++)
            {
                LoadoutSlotState slot = _loadoutSlots[i];
                if (slot != null && slot.Occupied && slot.WeaponId == weaponId)
                {
                    slot.Attachments = config;
                    slot.HasLaserInstalled = config.HasLaser;
                    if (slot == _activeSlot)
                    {
                        affectedActive = true;
                    }
                }
            }

            if (affectedActive && _activeSlot != null && _activeSlot.Data != null)
            {
                if (!_activeSlot.HasLaserInstalled && _isTacStanceActive)
                {
                    ClearTacStanceState(immediateRigSync: false);
                }
                SyncActiveLaserAttachment();
                weaponRig?.ApplyAttachments(_activeSlot.Data, in _activeSlot.Attachments, _activeLoadout.ReticleColor);
                PublishWeaponHud();
            }
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next != GameState.Playing && next != GameState.Paused) ReleaseKnife();
            if (next != GameState.Playing)
            {
                ClearTacStanceState(immediateRigSync: true);
                ClearSniperScopeState(resetZoom: next != GameState.Paused);
                ClearPickupPromptIfVisible();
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
                SyncActiveLaserAttachment();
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

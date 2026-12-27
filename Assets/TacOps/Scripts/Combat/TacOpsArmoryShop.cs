using UnityEngine;
using UnityEngine.InputSystem;
using TacOps.Contracts;
using TacOps.Player;
using TacOps.Weapons;

namespace TacOps.Combat
{
    /// <summary>
    /// Tactical field Armory Shop controller opened via [F] at any TacOpsResupplyStation.
    /// Manages player match Credits, 8-gun arsenal unlocks (HC-50, PDW-7, B12, VX-4, KR-76, MG-55, SR-7),
    /// ammo/grenade refills, independent Body Armor (Light +50 / Heavy +100) and Helmet Armor (+60),
    /// live Full-Arsenal mode unlocking, cursor unlock, and clean input isolation while shopping.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsArmoryShop : MonoBehaviour, IArmoryShopController
    {
        public const int StartingMatchCredits = 300;
        public const int CostAmmoAndGrenades = 150;
        public const int CostLaserAttachment = LoadoutSlotRules.LaserAttachmentCost;
        public const int CostBodyArmorLight = 300;
        public const int CostHelmetArmor = 400;
        public const int CostBodyArmorHeavy = 500;

        public const int CostHandCannonHc50 = 650;
        public const int CostSmgPdw7 = 900;
        public const int CostShotgunB12 = 1100;
        public const int CostCarbineVx4 = 1400;
        public const int CostHeavyRifleKr76 = 1600;
        public const int CostLmgMg55 = 2100;
        public const int CostSniperSr7 = 2400;
        public const int CostChigurh = 1350;
        public const int CostOryx = 2700;

        public const string FeedbackPurchased = "armory_purchased";
        public const string FeedbackInsufficientCredits = "armory_insufficient_credits";
        public const string FeedbackAlreadyOwned = "armory_already_owned";
        public const string FeedbackAlreadyFull = "armory_already_full";
        public const string FeedbackUnavailable = "armory_unavailable";
        public const string FeedbackLaserInstalled = "armory_laser_installed";
        public const string FeedbackLaserAlreadyInstalled = "armory_laser_already_installed";

        public static TacOpsArmoryShop Instance { get; private set; }

        private int _credits;
        private bool _isShopOpen;
        private bool _pausedSimulationByArmory;
        private int _openedFrame = -10;
        private int _closedFrame = -10;

        private TacOpsGameLoop _gameLoop;
        private TacOpsPlayerInput _disabledPlayerInput;
        private TacOpsPlayerMotor _playerMotor;
        private TacOpsPlayerHealth _playerHealth;
        private TacOpsWeaponController _weaponController;

        public bool IsShopOpen => _isShopOpen;
        public int Credits => _credits;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            Instance = this;
            _gameLoop = GetComponent<TacOpsGameLoop>();
            TacOpsServices.Register<IArmoryShopController>(this);
        }

        private void OnEnable()
        {
            Instance = this;
            TacOpsServices.Register<IArmoryShopController>(this);
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
        }

        private void OnDisable()
        {
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            if (_isShopOpen)
            {
                CloseShopInternal(restoreCursorForPlaying: false);
            }
        }

        private void OnDestroy()
        {
            if (_isShopOpen)
            {
                CloseShopInternal(restoreCursorForPlaying: false);
            }
            TacOpsServices.Unregister<IArmoryShopController>(this);
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (!_isShopOpen)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                CloseShop();
                return;
            }

            ResolvePlayerComponents();
            if (_playerMotor != null && !_playerMotor.IsAlive)
            {
                CloseShop();
                return;
            }

            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (Time.frameCount <= _openedFrame)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.fKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
            {
                CloseShop();
            }
        }

        public void ResetForMatch()
        {
            if (_isShopOpen)
            {
                CloseShopInternal(restoreCursorForPlaying: false);
            }

            _credits = StartingMatchCredits;
            _openedFrame = -10;
            _closedFrame = -10;
            NotifyGameLoopChanged();
        }

        public void UnlockFullArsenalLive()
        {
            // Competitive integrity: never allow free mid-match Full-Arsenal unlock during an Economy Buy FFA match.
            if (!TacOpsMatchSettings.IsFullArsenalUnlocked && !TacOpsMatchSettings.IsKillhouseClearMode)
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                return;
            }

            ResolvePlayerComponents();
            _weaponController?.UnlockAllArsenalWeapons(equipPrimaryIfStarter: true);
            TacOpsServices.Audio?.PlayUI(SoundEventId.ResupplyPickup, 0.92f);
            NotifyGameLoopChanged();
        }

        public void AddCredits(int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            _credits += amount;
            NotifyGameLoopChanged();
        }

        public void OpenShop()
        {
            if (LanRoom.Playing) return;
            if (TacOpsMatchSettings.IsCircuit) return;
            if (_isShopOpen || Time.frameCount <= _closedFrame + 1)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                return;
            }

            ResolvePlayerComponents();
            if (_playerMotor != null && !_playerMotor.IsAlive)
            {
                return;
            }

            _isShopOpen = true;
            _openedFrame = Time.frameCount;

            // Cancel any in-progress reload cleanly so [F] Armory works seamlessly mid-reload
            _weaponController?.CancelReloadForInteraction();

            // Pause single-player simulation cleanly while shopping so players never get gunned down in the menu!
            Time.timeScale = 0f;
            _pausedSimulationByArmory = true;
            TacOpsServices.Audio?.SetPaused(true);

            TacOpsPlayerInput input = _playerMotor != null
                ? _playerMotor.GetComponent<TacOpsPlayerInput>()
                : FindAnyObjectByType<TacOpsPlayerInput>();
            if (input != null && input.enabled)
            {
                _disabledPlayerInput = input;
                _disabledPlayerInput.enabled = false;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            TacOpsEvents.RaiseArmoryOpenChanged(true);
            NotifyGameLoopChanged();
        }

        public void CloseShop()
        {
            if (!_isShopOpen)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            bool playing = loop == null || loop.CurrentState == GameState.Playing;
            CloseShopInternal(restoreCursorForPlaying: playing);
        }

        public int GetItemCost(ArmoryItemId itemId)
        {
            bool fullArsenal = TacOpsMatchSettings.IsFullArsenalUnlocked || TacOpsMatchSettings.IsKillhouseClearMode;
            switch (itemId)
            {
                case ArmoryItemId.AmmoAndGrenades: return CostAmmoAndGrenades;
                case ArmoryItemId.LaserAttachment: return fullArsenal ? 0 : CostLaserAttachment;
                case ArmoryItemId.HandCannonHc50:  return fullArsenal ? 0 : CostHandCannonHc50;
                case ArmoryItemId.SmgPdw7:         return fullArsenal ? 0 : CostSmgPdw7;
                case ArmoryItemId.ShotgunB12:      return fullArsenal ? 0 : CostShotgunB12;
                case ArmoryItemId.CarbineVx4:      return fullArsenal ? 0 : CostCarbineVx4;
                case ArmoryItemId.HeavyRifleKr76:  return fullArsenal ? 0 : CostHeavyRifleKr76;
                case ArmoryItemId.LmgMg55:         return fullArsenal ? 0 : CostLmgMg55;
                case ArmoryItemId.ShotgunChigurh: return fullArsenal ? 0 : CostChigurh;
                case ArmoryItemId.SniperOryx: return fullArsenal ? 0 : CostOryx;
                case ArmoryItemId.SniperSr7:       return fullArsenal ? 0 : CostSniperSr7;
                case ArmoryItemId.BodyArmorLight:  return CostBodyArmorLight;
                case ArmoryItemId.BodyArmorHeavy:  return CostBodyArmorHeavy;
                case ArmoryItemId.HelmetArmor:     return CostHelmetArmor;
                default:                           return 0;
            }
        }

        public bool IsItemOwned(ArmoryItemId itemId)
        {
            ResolvePlayerComponents();

            switch (itemId)
            {
                case ArmoryItemId.LaserAttachment:
                    return _weaponController != null && _weaponController.ActiveWeaponHasLaser;
                case ArmoryItemId.HandCannonHc50:
                    return _weaponController != null && _weaponController.HasHc50;
                case ArmoryItemId.SmgPdw7:
                    return _weaponController != null && _weaponController.HasSmg;
                case ArmoryItemId.ShotgunB12:
                    return _weaponController != null && _weaponController.HasShotgun;
                case ArmoryItemId.CarbineVx4:
                    return _weaponController != null && _weaponController.HasCarbine;
                case ArmoryItemId.HeavyRifleKr76:
                    return _weaponController != null && _weaponController.HasKr76;
                case ArmoryItemId.LmgMg55:
                    return _weaponController != null && _weaponController.HasMg55;
                case ArmoryItemId.ShotgunChigurh: return _weaponController != null && _weaponController.HasChigurh;
                case ArmoryItemId.SniperOryx: return _weaponController != null && _weaponController.HasOryx;
                case ArmoryItemId.SniperSr7:
                    return _weaponController != null && _weaponController.HasSr7;
                case ArmoryItemId.BodyArmorLight:
                    // Light Armor adds +50 stacking up to 100 cap — only maxed once body armor >= 100!
                    return _playerHealth != null && !_playerHealth.CanGrantBodyArmor(TacOpsPlayerHealth.HeavyBodyArmorTarget);
                case ArmoryItemId.BodyArmorHeavy:
                    return _playerHealth != null && !_playerHealth.CanGrantBodyArmor(TacOpsPlayerHealth.HeavyBodyArmorTarget);
                case ArmoryItemId.HelmetArmor:
                    return _playerHealth != null && !_playerHealth.CanGrantHelmetArmor(TacOpsPlayerHealth.HelmetArmorTarget);
                case ArmoryItemId.AmmoAndGrenades:
                default:
                    return false;
            }
        }

        public bool TryPurchase(ArmoryItemId itemId, out string feedbackKey)
        {
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                feedbackKey = FeedbackUnavailable;
                return false;
            }

            ResolvePlayerComponents();
            if (_playerMotor != null && !_playerMotor.IsAlive)
            {
                feedbackKey = FeedbackUnavailable;
                return false;
            }

            // 1. Validate availability / ownership & resolve effective cost
            int cost = GetItemCost(itemId);
            WeaponId mappedWeapon = WeaponId.None;
            bool isWeaponItem = TryMapArmoryWeapon(itemId, out mappedWeapon);

            if (isWeaponItem)
            {
                if (_weaponController == null)
                {
                    feedbackKey = FeedbackUnavailable;
                    return false;
                }

                if (_weaponController.HasWeapon(mappedWeapon))
                {
                    bool isActiveWeapon = _weaponController.ActiveWeaponId == mappedWeapon;
                    if (isActiveWeapon)
                    {
                        if (!_weaponController.NeedsAmmoRefillForWeapon(mappedWeapon))
                        {
                            feedbackKey = FeedbackAlreadyOwned;
                            TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                            return false;
                        }

                        // Clicking your already-equipped active weapon refills its ammo instead of duplicating it
                        cost = (TacOpsMatchSettings.IsFullArsenalUnlocked || TacOpsMatchSettings.IsKillhouseClearMode)
                            ? 0
                            : CostAmmoAndGrenades;
                    }
                    else
                    {
                        // Carried in an inactive slot: equip cleanly at zero extra cost
                        cost = 0;
                    }
                }
            }
            else
            {
                switch (itemId)
                {
                    case ArmoryItemId.LaserAttachment:
                        if (_weaponController == null || _weaponController.ActiveWeaponId == WeaponId.None)
                        {
                            feedbackKey = FeedbackUnavailable;
                            return false;
                        }
                        if (_weaponController.ActiveWeaponHasLaser)
                        {
                            feedbackKey = FeedbackLaserAlreadyInstalled;
                            TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                            return false;
                        }
                        break;

                    case ArmoryItemId.BodyArmorLight:
                        if (_playerHealth == null)
                        {
                            feedbackKey = FeedbackUnavailable;
                            return false;
                        }
                        if (!_playerHealth.CanGrantBodyArmor(TacOpsPlayerHealth.HeavyBodyArmorTarget))
                        {
                            feedbackKey = FeedbackAlreadyFull;
                            TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                            return false;
                        }
                        break;

                    case ArmoryItemId.BodyArmorHeavy:
                        if (_playerHealth == null)
                        {
                            feedbackKey = FeedbackUnavailable;
                            return false;
                        }
                        if (!_playerHealth.CanGrantBodyArmor(TacOpsPlayerHealth.HeavyBodyArmorTarget))
                        {
                            feedbackKey = FeedbackAlreadyFull;
                            TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                            return false;
                        }
                        break;

                    case ArmoryItemId.HelmetArmor:
                        if (_playerHealth == null)
                        {
                            feedbackKey = FeedbackUnavailable;
                            return false;
                        }
                        if (!_playerHealth.CanGrantHelmetArmor(TacOpsPlayerHealth.HelmetArmorTarget))
                        {
                            feedbackKey = FeedbackAlreadyFull;
                            TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                            return false;
                        }
                        break;

                    case ArmoryItemId.AmmoAndGrenades:
                        if (_weaponController == null)
                        {
                            feedbackKey = FeedbackUnavailable;
                            return false;
                        }
                        if (!_weaponController.NeedsAmmoOrGrenadeRefill())
                        {
                            feedbackKey = FeedbackAlreadyFull;
                            TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                            return false;
                        }
                        break;

                    default:
                        feedbackKey = FeedbackUnavailable;
                        return false;
                }
            }

            // 2. Validate Credits balance
            if (_credits < cost)
            {
                feedbackKey = FeedbackInsufficientCredits;
                TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.78f);
                return false;
            }

            // 3. Deduct Credits and grant purchased item
            _credits -= cost;
            feedbackKey = FeedbackPurchased;

            if (isWeaponItem)
            {
                _weaponController.AcquireOrSwapWeaponFromArmory(mappedWeapon, out _);
            }
            else
            {
                switch (itemId)
                {
                    case ArmoryItemId.AmmoAndGrenades:
                        _weaponController.RefillAllAmmoAndEquipment();
                        TacOpsEvents.RaiseResupplyCompleted();
                        break;

                    case ArmoryItemId.LaserAttachment:
                        if (!_weaponController.TryInstallLaserOnActiveWeapon())
                        {
                            _credits += cost;
                            feedbackKey = FeedbackLaserAlreadyInstalled;
                            TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                            return false;
                        }
                        feedbackKey = FeedbackLaserInstalled;
                        break;

                    case ArmoryItemId.BodyArmorLight:
                        if (!_playerHealth.AddArmor(TacOpsPlayerHealth.LightBodyArmorTarget, TacOpsPlayerHealth.HeavyBodyArmorTarget))
                        {
                            _credits += cost;
                            feedbackKey = FeedbackAlreadyFull;
                            TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                            return false;
                        }
                        break;

                    case ArmoryItemId.BodyArmorHeavy:
                        _playerHealth.TryGrantBodyArmor(TacOpsPlayerHealth.HeavyBodyArmorTarget);
                        break;

                    case ArmoryItemId.HelmetArmor:
                        _playerHealth.TryGrantHelmetArmor(TacOpsPlayerHealth.HelmetArmorTarget);
                        break;
                }
            }

            TacOpsServices.Audio?.PlayUI(SoundEventId.ResupplyPickup, 0.92f);
            NotifyGameLoopChanged();
            return true;
        }

        private static bool TryMapArmoryWeapon(ArmoryItemId itemId, out WeaponId weaponId)
        {
            switch (itemId)
            {
                case ArmoryItemId.HandCannonHc50: weaponId = WeaponId.HC50; return true;
                case ArmoryItemId.SmgPdw7:        weaponId = WeaponId.MP7;  return true;
                case ArmoryItemId.ShotgunB12:     weaponId = WeaponId.M870; return true;
                case ArmoryItemId.CarbineVx4:     weaponId = WeaponId.M4A1; return true;
                case ArmoryItemId.HeavyRifleKr76: weaponId = WeaponId.KR76; return true;
                case ArmoryItemId.LmgMg55:        weaponId = WeaponId.MG55; return true;
                case ArmoryItemId.ShotgunChigurh: weaponId = WeaponId.Chigurh; return true;
                case ArmoryItemId.SniperOryx: weaponId = WeaponId.Oryx; return true;
                case ArmoryItemId.SniperSr7:      weaponId = WeaponId.SR7;  return true;
                default:                          weaponId = WeaponId.None; return false;
            }
        }

        private void CloseShopInternal(bool restoreCursorForPlaying)
        {
            _isShopOpen = false;
            _closedFrame = Time.frameCount;

            if (_pausedSimulationByArmory)
            {
                _pausedSimulationByArmory = false;
                IGameLoopController loop = TacOpsServices.GameLoop;
                bool keepPaused = loop != null && loop.CurrentState == GameState.Paused;
                Time.timeScale = keepPaused ? 0f : 1f;
                TacOpsServices.Audio?.SetPaused(keepPaused);
            }

            if (_disabledPlayerInput != null)
            {
                _disabledPlayerInput.enabled = true;
                _disabledPlayerInput = null;
            }

            if (_weaponController == null)
            {
                _weaponController = TacOpsWeaponController.Instance;
            }
            _weaponController?.SuppressFireForFrames(3);

            if (restoreCursorForPlaying)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.72f);
            TacOpsEvents.RaiseArmoryOpenChanged(false);
            NotifyGameLoopChanged();
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            if (next != GameState.Playing && _isShopOpen)
            {
                CloseShopInternal(restoreCursorForPlaying: false);
            }
        }

        private void ResolvePlayerComponents()
        {
            if (_weaponController == null)
            {
                _weaponController = TacOpsWeaponController.Instance ?? FindAnyObjectByType<TacOpsWeaponController>();
            }
            if (_playerHealth == null)
            {
                _playerHealth = TacOpsPlayerHealth.Instance ?? FindAnyObjectByType<TacOpsPlayerHealth>();
            }
            if (_playerMotor == null)
            {
                _playerMotor = FindAnyObjectByType<TacOpsPlayerMotor>();
            }
        }

        private void NotifyGameLoopChanged()
        {
            if (_gameLoop == null)
            {
                _gameLoop = GetComponent<TacOpsGameLoop>() ?? FindAnyObjectByType<TacOpsGameLoop>();
            }
            _gameLoop?.BroadcastFfaHudNow();
        }
    }
}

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
        public const int CostBodyArmorLight = 300;
        public const int CostHelmetArmor = 400;
        public const int CostBodyArmorHeavy = 600;

        public const int CostHandCannonHc50 = 650;
        public const int CostSmgPdw7 = 900;
        public const int CostShotgunB12 = 1100;
        public const int CostCarbineVx4 = 1400;
        public const int CostHeavyRifleKr76 = 1600;
        public const int CostLmgMg55 = 2100;
        public const int CostSniperSr7 = 2400;

        public const string FeedbackPurchased = "armory_purchased";
        public const string FeedbackInsufficientCredits = "armory_insufficient_credits";
        public const string FeedbackAlreadyOwned = "armory_already_owned";
        public const string FeedbackAlreadyFull = "armory_already_full";
        public const string FeedbackUnavailable = "armory_unavailable";

        public static TacOpsArmoryShop Instance { get; private set; }

        private int _credits;
        private bool _isShopOpen;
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
            ResolvePlayerComponents();
            TacOpsMatchSettings.SetWeaponMode(WeaponProgressionMode.FullArsenalUnlocked);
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
            switch (itemId)
            {
                case ArmoryItemId.AmmoAndGrenades: return CostAmmoAndGrenades;
                case ArmoryItemId.HandCannonHc50:  return CostHandCannonHc50;
                case ArmoryItemId.SmgPdw7:         return CostSmgPdw7;
                case ArmoryItemId.ShotgunB12:      return CostShotgunB12;
                case ArmoryItemId.CarbineVx4:      return CostCarbineVx4;
                case ArmoryItemId.HeavyRifleKr76:  return CostHeavyRifleKr76;
                case ArmoryItemId.LmgMg55:         return CostLmgMg55;
                case ArmoryItemId.SniperSr7:       return CostSniperSr7;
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
                case ArmoryItemId.SniperSr7:
                    return _weaponController != null && _weaponController.HasSr7;
                case ArmoryItemId.BodyArmorLight:
                    return _playerHealth != null && !_playerHealth.CanGrantBodyArmor(TacOpsPlayerHealth.LightBodyArmorTarget);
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

            // 1. Validate availability / ownership before checking Credits
            switch (itemId)
            {
                case ArmoryItemId.HandCannonHc50:
                case ArmoryItemId.SmgPdw7:
                case ArmoryItemId.ShotgunB12:
                case ArmoryItemId.CarbineVx4:
                case ArmoryItemId.HeavyRifleKr76:
                case ArmoryItemId.LmgMg55:
                case ArmoryItemId.SniperSr7:
                    if (_weaponController == null)
                    {
                        feedbackKey = FeedbackUnavailable;
                        return false;
                    }
                    if (IsItemOwned(itemId))
                    {
                        feedbackKey = FeedbackAlreadyOwned;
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
                    if (!_playerHealth.CanGrantBodyArmor(TacOpsPlayerHealth.LightBodyArmorTarget))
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

            // 2. Validate Credits balance
            int cost = GetItemCost(itemId);
            if (_credits < cost)
            {
                feedbackKey = FeedbackInsufficientCredits;
                TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.78f);
                return false;
            }

            // 3. Deduct Credits and grant purchased item
            _credits -= cost;

            switch (itemId)
            {
                case ArmoryItemId.AmmoAndGrenades:
                    _weaponController.RefillAllAmmoAndEquipment();
                    TacOpsEvents.RaiseResupplyCompleted();
                    break;

                case ArmoryItemId.HandCannonHc50:
                    _weaponController.UnlockAndEquipWeapon(WeaponId.HC50);
                    break;

                case ArmoryItemId.SmgPdw7:
                    _weaponController.UnlockAndEquipWeapon(WeaponId.MP7);
                    break;

                case ArmoryItemId.ShotgunB12:
                    _weaponController.UnlockAndEquipWeapon(WeaponId.M870);
                    break;

                case ArmoryItemId.CarbineVx4:
                    _weaponController.UnlockAndEquipWeapon(WeaponId.M4A1);
                    break;

                case ArmoryItemId.HeavyRifleKr76:
                    _weaponController.UnlockAndEquipWeapon(WeaponId.KR76);
                    break;

                case ArmoryItemId.LmgMg55:
                    _weaponController.UnlockAndEquipWeapon(WeaponId.MG55);
                    break;

                case ArmoryItemId.SniperSr7:
                    _weaponController.UnlockAndEquipWeapon(WeaponId.SR7);
                    break;

                case ArmoryItemId.BodyArmorLight:
                    _playerHealth.TryGrantBodyArmor(TacOpsPlayerHealth.LightBodyArmorTarget);
                    break;

                case ArmoryItemId.BodyArmorHeavy:
                    _playerHealth.TryGrantBodyArmor(TacOpsPlayerHealth.HeavyBodyArmorTarget);
                    break;

                case ArmoryItemId.HelmetArmor:
                    _playerHealth.TryGrantHelmetArmor(TacOpsPlayerHealth.HelmetArmorTarget);
                    break;
            }

            TacOpsServices.Audio?.PlayUI(SoundEventId.ResupplyPickup, 0.92f);
            NotifyGameLoopChanged();

            feedbackKey = FeedbackPurchased;
            return true;
        }

        private void CloseShopInternal(bool restoreCursorForPlaying)
        {
            _isShopOpen = false;
            _closedFrame = Time.frameCount;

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

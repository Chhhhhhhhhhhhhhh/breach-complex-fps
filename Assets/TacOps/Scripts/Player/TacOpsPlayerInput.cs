using System;
using UnityEngine;
using UnityEngine.InputSystem;
using TacOps.Contracts;

namespace TacOps.Player
{
    /// <summary>
    /// New Input System wrapper over TacOpsControls.inputactions.
    /// Clones the assigned InputActionAsset at runtime so enabling/disabling Gameplay actions
    /// never disrupts InputSystemUIInputModule's UI action map.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-140)]
    public sealed class TacOpsPlayerInput : MonoBehaviour
    {
        [Header("Input Asset")]
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField] private float pauseToggleDebounceSeconds = 0.12f;
        [SerializeField] private float shortRightClickMaxSeconds = 0.14f;

        private InputActionAsset _runtimeActions;
        private InputActionMap _gameplayMap;
        private bool _ownsFallbackMap;

        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _fireAction;
        private InputAction _aimAction;
        private InputAction _reloadAction;
        private InputAction _sprintAction;
        private InputAction _crouchAction;
        private InputAction _jumpAction;
        private InputAction _leanLeftAction;
        private InputAction _leanRightAction;
        private InputAction _weapon1Action;
        private InputAction _weapon2Action;
        private InputAction _weapon3Action;
        private InputAction _weaponScrollAction;
        private InputAction _grenadeAction;
        private InputAction _meleeAction;
        private InputAction _interactAction;
        private InputAction _pauseAction;
        private InputAction _toggleLaserAction;
        private InputAction _grabAction;
        private InputAction _kickAction;
        private InputAction _weaponSlot3Action;
        private InputAction _weaponSlot4Action;
        public const string PrefKeyBindingOverrides = "TacOps_KeyOverrides_v1";

        private InputAction _fireModeToggleAction;
        private InputAction _tacStanceToggleAction;
        private InputAction _dropWeaponAction;
        private InputAction _quickSwitchAction;
        private InputAction _scoreboardAction;
        private InputActionRebindingExtensions.RebindingOperation _activeRebindOp;

        public static event Action OnBindingsChanged;
        public bool IsRebinding => _activeRebindOp != null;

        private GameState _currentGameState = GameState.Playing;
        private float _lastPauseToggleUnscaledTime = -10f;
        private int _suppressActionsOnFrame = -10;
        private int _focusSuppressFramesRemaining;
        private bool _wasCursorLockedLastFrame;
        private bool _usingGamepadLook;
        private float _leanRightSuppressUntilTime;
        private bool _grabSuppressesLeanRight;

        // Toggle-vs-Hold input preference state (all default false = Hold)
        private bool _toggleAds;
        private bool _toggleCrouch;
        private bool _toggleLean;
        private bool _shortRmbTacStanceEnabled;
        private bool _adsToggledOn;
        private bool _crouchToggledOn;
        private int _leanToggleState; // -1 = Left, 0 = Center, +1 = Right

        // Short RMB tap tracking for Hold-to-ADS Tactical Stance toggle (disambiguated cleanly in weapon controller)
        private bool _rmbHoldTracking;
        private bool _wasRawAimHeld;
        private float _rmbPressUnscaledTime;
        private bool _tacStanceKeyPressedDuringRmbHold;

        public event Action OnPausePressed;

        public InputActionAsset InputActionsAsset => inputActions;
        public GameState CurrentGameState => _currentGameState;
        public bool IsGameplayInputAllowed => !LanRoom.Menu && _currentGameState == GameState.Playing;
        public bool UsingGamepadLook => _usingGamepadLook;
        public bool IsToggleAdsEnabled => _toggleAds;
        public bool IsToggleCrouchEnabled => _toggleCrouch;
        public bool IsToggleLeanEnabled => _toggleLean;
        public bool IsShortRightClickTacStanceEnabled => _shortRmbTacStanceEnabled;
        public bool RawCrouchHeld { get; private set; }
        public bool ScoreboardHeld { get; private set; }

        public Vector2 Move { get; private set; }
        public Vector2 Look { get; private set; }

        public bool FireHeld { get; private set; }
        public bool FirePressedThisFrame { get; private set; }
        public bool FireReleasedThisFrame { get; private set; }

        public bool AimHeld { get; private set; }
        public bool AimPressedThisFrame { get; private set; }
        public bool AimReleasedThisFrame { get; private set; }
        public bool TacStanceTogglePressedThisFrame { get; private set; }
        public bool ShortRightClickTacStancePressedThisFrame { get; private set; }
        public float ShortRightClickMaxSeconds => Mathf.Max(0.05f, shortRightClickMaxSeconds);
        public bool IsRmbHoldTracking => !_toggleAds && _shortRmbTacStanceEnabled && _rmbHoldTracking && AimHeld;
        public float CurrentAimHoldSeconds => IsRmbHoldTracking ? Mathf.Max(0f, Time.unscaledTime - _rmbPressUnscaledTime) : 0f;
        public bool DropWeaponPressedThisFrame { get; private set; }

        public bool ReloadPressedThisFrame { get; private set; }

        public bool SprintHeld { get; private set; }
        public bool SprintPressedThisFrame { get; private set; }

        public bool CrouchHeld { get; private set; }
        public bool CrouchPressedThisFrame { get; private set; }

        public bool JumpHeld { get; private set; }
        public bool JumpPressedThisFrame { get; private set; }

        public bool LeanLeftHeld { get; private set; }
        public bool LeanRightHeld { get; private set; }

        public bool Weapon1PressedThisFrame { get; private set; }
        public bool Weapon2PressedThisFrame { get; private set; }
        public bool Weapon3PressedThisFrame { get; private set; }
        public bool WeaponSlot3PressedThisFrame { get; private set; }
        public bool WeaponSlot4PressedThisFrame { get; private set; }
        public bool Weapon4PressedThisFrame => WeaponSlot4PressedThisFrame;
        public int WeaponSlotPressedIndex { get; private set; } // 0 = none, 1..3 = combat loadout slot hotkey

        /// <summary>
        /// Reads numeric digit/numpad slot hotkeys (1..maxSlot) directly from Keyboard.current.
        /// Available even while Armory Shop modal is open and gameplay actions are suppressed.
        /// </summary>
        public static int ReadNumericSlotHotkeyPressed(int maxSlot = 8)
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || maxSlot < 1) return 0;
            if (maxSlot >= 1 && (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)) return 1;
            if (maxSlot >= 2 && (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)) return 2;
            if (maxSlot >= 3 && (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)) return 3;
            if (maxSlot >= 4 && (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame)) return 4;
            if (maxSlot >= 5 && (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame)) return 5;
            if (maxSlot >= 6 && (kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame)) return 6;
            if (maxSlot >= 7 && (kb.digit7Key.wasPressedThisFrame || kb.numpad7Key.wasPressedThisFrame)) return 7;
            if (maxSlot >= 8 && (kb.digit8Key.wasPressedThisFrame || kb.numpad8Key.wasPressedThisFrame)) return 8;
            return 0;
        }
        public bool QuickSwitchPressedThisFrame { get; private set; }
        public bool FireModeTogglePressedThisFrame { get; private set; }
        public float WeaponScrollDelta { get; private set; }

        public bool GrenadeHeld { get; private set; }
        public bool GrenadePressedThisFrame { get; private set; }
        public bool GrenadeReleasedThisFrame { get; private set; }

        public bool MeleePressedThisFrame { get; private set; }
        public bool InteractPressedThisFrame { get; private set; }
        public bool GrabPressedThisFrame { get; private set; }
        public bool GrabHeld { get; private set; }
        public bool KickPressedThisFrame { get; private set; }
        public bool PausePressedThisFrame { get; private set; }
        public bool ToggleLaserPressed { get; private set; }

        /// <summary>
        /// Briefly suppresses LeanRight (shared on E) when the player grabs/drops a physics prop
        /// so prop manipulation never causes an accidental lean twitch while preserving Q/E leaning everywhere else.
        /// </summary>
        public void SuppressLeanRightForGrab(float durationSeconds = 0.22f)
        {
            _leanRightSuppressUntilTime = Mathf.Max(_leanRightSuppressUntilTime, Time.unscaledTime + Mathf.Max(0.05f, durationSeconds));
        }

        /// <summary>
        /// Suppresses LeanRight while looking directly at a grabbable prop or holding one.
        /// </summary>
        public void SetGrabPromptSuppressesLeanRight(bool suppress)
        {
            _grabSuppressesLeanRight = suppress;
            if (suppress && _leanToggleState > 0)
            {
                _leanToggleState = 0;
            }
        }

        /// <summary>
        /// Clears all latched ADS, Crouch, and Lean toggle states (e.g. on pause, death, respawn, or shop open).
        /// </summary>
        public void ResetToggles()
        {
            _adsToggledOn = false;
            _crouchToggledOn = false;
            _leanToggleState = 0;
            _rmbHoldTracking = false;
            _tacStanceKeyPressedDuringRmbHold = false;
        }

        /// <summary>
        /// Synchronizes the internal toggle-crouch latch with TacOpsPlayerMotor stance transitions
        /// (slide launch, jump-to-stand, sprint-to-stand, or ceiling-blocked auto-stand).
        /// </summary>
        public void SetCrouchToggleState(bool crouched)
        {
            _crouchToggledOn = crouched;
        }

        public void ClearCrouchToggle()
        {
            _crouchToggledOn = false;
        }

        public void SetInputActionsAsset(InputActionAsset asset)
        {
            if (asset == inputActions && _gameplayMap != null)
            {
                return;
            }

            ReleaseActions();
            inputActions = asset;
            BindActions();
            if (isActiveAndEnabled)
            {
                EnableBoundActions();
            }
        }

        private void Awake()
        {
            // Upgrade legacy cached 0.18s default from pre-disambiguation prefab/scene artifacts to 0.14s
            if (Mathf.Abs(shortRightClickMaxSeconds - 0.18f) < 0.0005f)
            {
                shortRightClickMaxSeconds = 0.14f;
            }
            BindActions();
        }

        private void OnEnable()
        {
            if (_gameplayMap == null)
            {
                BindActions();
            }

            _suppressActionsOnFrame = Time.frameCount;
            EnableBoundActions();
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
            TacOpsEvents.OnPlayerDied += HandlePlayerLifecycleReset;
            TacOpsEvents.OnPlayerRespawned += HandlePlayerLifecycleReset;
            TacOpsEvents.OnArmoryOpenChanged += HandleArmoryOpenChanged;

            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
                ApplyToggleSettings(TacOpsServices.GameLoop.CurrentSettings);
            }
            else
            {
                _currentGameState = GameState.Playing;
            }
        }

        private void OnDisable()
        {
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnPlayerDied -= HandlePlayerLifecycleReset;
            TacOpsEvents.OnPlayerRespawned -= HandlePlayerLifecycleReset;
            TacOpsEvents.OnArmoryOpenChanged -= HandleArmoryOpenChanged;
            CancelActiveRebind();
            DisableBoundActions();
            ResetToggles();
            ClearAllGameplayOutputs();
            PausePressedThisFrame = false;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                _wasCursorLockedLastFrame = false;
                _focusSuppressFramesRemaining = 2;
                ResetToggles();
                ClearAllGameplayOutputs();
                return;
            }

            // 2-frame click + mouse-delta suppression window on focus regain prevents both
            // click-to-refocus live shots and OS cursor-warp pitch/yaw spikes.
            _focusSuppressFramesRemaining = 2;
            _suppressActionsOnFrame = Time.frameCount;
            ClearAllGameplayOutputs();

            bool shopOpen = TacOpsServices.ArmoryShop != null && TacOpsServices.ArmoryShop.IsShopOpen;
            if (IsGameplayInputAllowed && !shopOpen && _activeRebindOp == null)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                _wasCursorLockedLastFrame = true;
            }
            else
            {
                _wasCursorLockedLastFrame = Cursor.lockState == CursorLockMode.Locked;
            }
        }

        private void OnDestroy()
        {
            ReleaseActions();
        }

        private void Update()
        {
            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
            }

            // Guard against same-frame keypress bleed when re-enabled right after closing Armory Shop ([F]/[ESC]).
            if (Time.frameCount == _suppressActionsOnFrame
                || _activeRebindOp != null
                || (TacOpsServices.ArmoryShop != null && TacOpsServices.ArmoryShop.IsShopOpen))
            {
                PausePressedThisFrame = false;
                ClearAllGameplayOutputs();
                return;
            }

            // Pause (Esc / Start; plus P on WebGL because browsers reserve Esc for Pointer Lock exit;
            // Tab stays dedicated to the live FFA Scoreboard on all platforms!).
            PausePressedThisFrame = _pauseAction != null && _pauseAction.WasPressedThisFrame();
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!PausePressedThisFrame)
            {
                Keyboard webGlKb = Keyboard.current;
                if (webGlKb != null && webGlKb.pKey.wasPressedThisFrame)
                {
                    PausePressedThisFrame = true;
                }
            }
#endif
            if (PausePressedThisFrame && Time.unscaledTime - _lastPauseToggleUnscaledTime >= pauseToggleDebounceSeconds)
            {
                if (_currentGameState == GameState.Playing || _currentGameState == GameState.Paused)
                {
                    _lastPauseToggleUnscaledTime = Time.unscaledTime;
                    OnPausePressed?.Invoke();

                    IGameLoopController loop = TacOpsServices.GameLoop;
                    if (loop != null)
                    {
                        if (_currentGameState == GameState.Playing)
                        {
                            loop.PauseGame();
                        }
                        else if (_currentGameState == GameState.Paused)
                        {
                            loop.ResumeGame();
                        }
                    }
                }
            }

            if (!IsGameplayInputAllowed || _gameplayMap == null)
            {
                _wasCursorLockedLastFrame = false;
                ClearAllGameplayOutputs();
                return;
            }

            // Guard ALL platforms (Standalone Windows, Editor, WebGL): while unfocused or while cursor is unlocked,
            // never leak clicks as live shots or mouse deltas as camera spikes.
            if (!Application.isFocused)
            {
                _wasCursorLockedLastFrame = false;
                ClearAllGameplayOutputs();
                return;
            }

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                _wasCursorLockedLastFrame = false;
                Mouse mouse = Mouse.current;
                if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    _focusSuppressFramesRemaining = Mathf.Max(_focusSuppressFramesRemaining, 2);
                }
                ClearAllGameplayOutputs();
                return;
            }

            if (!_wasCursorLockedLastFrame)
            {
                _wasCursorLockedLastFrame = true;
                _focusSuppressFramesRemaining = Mathf.Max(_focusSuppressFramesRemaining, 2);
            }

            if (_focusSuppressFramesRemaining > 0)
            {
                _focusSuppressFramesRemaining--;
                ClearAllGameplayOutputs();
                return;
            }

            if (TacOpsMatchSettings.IsCircuit) ClearAllGameplayOutputs();
            Move = ReadVector2(_moveAction);
            if (Move.sqrMagnitude > 1f)
            {
                Move = Move.normalized;
            }

            Look = ReadVector2(_lookAction);
            if (_lookAction != null && _lookAction.activeControl != null)
            {
                _usingGamepadLook = _lookAction.activeControl.device is Gamepad;
            }

            Keyboard kb = Keyboard.current;
            ScoreboardHeld = _scoreboardAction != null
                ? IsPressed(_scoreboardAction)
                : (kb != null && kb.tabKey.isPressed);

            FireHeld = IsPressed(_fireAction);
            FirePressedThisFrame = WasPressed(_fireAction);
            FireReleasedThisFrame = WasReleased(_fireAction);

            ReloadPressedThisFrame = WasPressed(_reloadAction);

            SprintHeld = IsPressed(_sprintAction);
            SprintPressedThisFrame = WasPressed(_sprintAction);

            bool rawCrouchHeld = IsPressed(_crouchAction);
            bool rawCrouchPressed = WasPressed(_crouchAction);
            RawCrouchHeld = rawCrouchHeld;
            CrouchPressedThisFrame = rawCrouchPressed;
            if (_toggleCrouch)
            {
                if (rawCrouchPressed)
                {
                    _crouchToggledOn = !_crouchToggledOn;
                }
                CrouchHeld = _crouchToggledOn;
            }
            else
            {
                _crouchToggledOn = false;
                CrouchHeld = rawCrouchHeld;
            }

            JumpHeld = IsPressed(_jumpAction);
            JumpPressedThisFrame = WasPressed(_jumpAction);

            if (TacOpsMatchSettings.IsCircuit)
            {
                ScoreboardHeld = FireHeld = FirePressedThisFrame = FireReleasedThisFrame = ReloadPressedThisFrame = false;
                return;
            }
            GrabPressedThisFrame = WasPressed(_grabAction);
            GrabHeld = IsPressed(_grabAction);
            KickPressedThisFrame = WasPressed(_kickAction);

            bool suppressLeanRight = _grabSuppressesLeanRight || Time.unscaledTime < _leanRightSuppressUntilTime;

            // Pure instant Q/E leaning (0ms delay): Q/E NEVER trigger weapon switching so rapid
            // alternating Q/E jiggle-peeks stay 100% responsive and conflict-free.
            // Supports both default Hold and optional Toggle modes via UserSettingsData.ToggleLean.
            // Optional last-weapon quick-switch lives on dedicated non-conflicting [X].
            if (_toggleLean)
            {
                bool leanLeftPressed = _leanLeftAction != null ? WasPressed(_leanLeftAction) : (kb != null && kb.qKey.wasPressedThisFrame);
                bool leanRightPressed = !suppressLeanRight && (_leanRightAction != null ? WasPressed(_leanRightAction) : (kb != null && kb.eKey.wasPressedThisFrame));
                if (leanLeftPressed)
                {
                    _leanToggleState = _leanToggleState == -1 ? 0 : -1;
                }
                else if (leanRightPressed)
                {
                    _leanToggleState = _leanToggleState == 1 ? 0 : 1;
                }
                if (SprintHeld && Move.y > 0.55f)
                {
                    _leanToggleState = 0;
                }
                LeanLeftHeld = _leanToggleState == -1;
                LeanRightHeld = !suppressLeanRight && _leanToggleState == 1;
            }
            else
            {
                _leanToggleState = 0;
                LeanLeftHeld = _leanLeftAction != null ? IsPressed(_leanLeftAction) : (kb != null && kb.qKey.isPressed);
                LeanRightHeld = !suppressLeanRight && (_leanRightAction != null ? IsPressed(_leanRightAction) : (kb != null && kb.eKey.isPressed));
            }

            QuickSwitchPressedThisFrame = _quickSwitchAction != null
                ? WasPressed(_quickSwitchAction)
                : (kb != null && kb.xKey.wasPressedThisFrame);

            Weapon1PressedThisFrame = WasPressed(_weapon1Action);
            Weapon2PressedThisFrame = WasPressed(_weapon2Action);
            WeaponSlot3PressedThisFrame = WasPressed(_weaponSlot3Action) || WasPressed(_weapon3Action);
            Weapon3PressedThisFrame = WeaponSlot3PressedThisFrame;
            WeaponSlot4PressedThisFrame = WasPressed(_weaponSlot4Action);

            int slotPressed = 0;
            if (Weapon1PressedThisFrame || (kb != null && kb.numpad1Key.wasPressedThisFrame)) slotPressed = 1;
            else if (Weapon2PressedThisFrame || (kb != null && kb.numpad2Key.wasPressedThisFrame)) slotPressed = 2;
            else if (WeaponSlot3PressedThisFrame || (kb != null && kb.numpad3Key.wasPressedThisFrame)) slotPressed = 3;
            WeaponSlotPressedIndex = slotPressed;

            TacStanceTogglePressedThisFrame = _tacStanceToggleAction != null
                ? WasPressed(_tacStanceToggleAction)
                : (kb != null && (kb.hKey.wasPressedThisFrame || kb.nKey.wasPressedThisFrame));
            DropWeaponPressedThisFrame = _dropWeaponAction != null
                ? WasPressed(_dropWeaponAction)
                : (kb != null && (kb.tKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame));

            FireModeTogglePressedThisFrame = _fireModeToggleAction != null
                ? WasPressed(_fireModeToggleAction)
                : (kb != null && kb.bKey.wasPressedThisFrame);
            WeaponScrollDelta = _weaponScrollAction != null ? _weaponScrollAction.ReadValue<float>() : 0f;

            GrenadeHeld = IsPressed(_grenadeAction);
            GrenadePressedThisFrame = WasPressed(_grenadeAction);
            GrenadeReleasedThisFrame = WasReleased(_grenadeAction);

            MeleePressedThisFrame = WasPressed(_meleeAction);
            InteractPressedThisFrame = WasPressed(_interactAction);
            ToggleLaserPressed = WasPressed(_toggleLaserAction);

            // ADS: default Hold, optional Toggle (auto-releases on forward sprint tap, reload, weapon switch, drop, melee, or frag
            // while keeping stationary sniper Shift hold-breath 100% intact!).
            // Short RMB tap (< shortRightClickMaxSeconds, default 0.14s in Hold-to-ADS mode, without [N] pressed during hold)
            // toggles Tactical Stance. Weapon controller reads IsRmbHoldTracking / CurrentAimHoldSeconds on this same clock so
            // laser-equipped guns hold steady during the brief disambiguation window instead of jerking into ADS and aborting.
            bool rawAimHeld = IsPressed(_aimAction);
            bool rawAimPressed = WasPressed(_aimAction);
            bool rawAimReleased = WasReleased(_aimAction);
            ShortRightClickTacStancePressedThisFrame = false;

            bool interruptsAim = (SprintPressedThisFrame && Move.y > 0.55f)
                || ReloadPressedThisFrame
                || slotPressed > 0
                || QuickSwitchPressedThisFrame
                || DropWeaponPressedThisFrame
                || MeleePressedThisFrame
                || GrenadePressedThisFrame;

            if (_toggleAds)
            {
                _rmbHoldTracking = false;
                _wasRawAimHeld = rawAimHeld;
                _tacStanceKeyPressedDuringRmbHold = false;
                bool wasToggledOn = _adsToggledOn;
                if (rawAimPressed)
                {
                    _adsToggledOn = !_adsToggledOn;
                }
                if (interruptsAim)
                {
                    _adsToggledOn = false;
                }
                AimHeld = _adsToggledOn;
                AimPressedThisFrame = rawAimPressed && _adsToggledOn;
                AimReleasedThisFrame = wasToggledOn && !_adsToggledOn;
            }
            else
            {
                _adsToggledOn = false;
                bool aimRisingEdge = rawAimPressed || (rawAimHeld && !_wasRawAimHeld);
                bool aimFallingEdge = rawAimReleased || (!rawAimHeld && _wasRawAimHeld);
                AimHeld = rawAimHeld;
                AimPressedThisFrame = aimRisingEdge;
                AimReleasedThisFrame = aimFallingEdge;

                if (!_shortRmbTacStanceEnabled)
                {
                    _rmbHoldTracking = false;
                    _tacStanceKeyPressedDuringRmbHold = false;
                }
                else
                {
                    if (aimRisingEdge)
                    {
                        _rmbHoldTracking = true;
                        _rmbPressUnscaledTime = Time.unscaledTime;
                        _tacStanceKeyPressedDuringRmbHold = TacStanceTogglePressedThisFrame;
                    }
                    else if (_rmbHoldTracking && TacStanceTogglePressedThisFrame)
                    {
                        _tacStanceKeyPressedDuringRmbHold = true;
                    }

                    if (_rmbHoldTracking && interruptsAim)
                    {
                        _rmbHoldTracking = false;
                        _tacStanceKeyPressedDuringRmbHold = false;
                    }

                    if (_rmbHoldTracking && (aimFallingEdge || !rawAimHeld))
                    {
                        float heldSeconds = Time.unscaledTime - _rmbPressUnscaledTime;
                        float threshold = Mathf.Max(0.05f, shortRightClickMaxSeconds);
                        if (!_tacStanceKeyPressedDuringRmbHold && heldSeconds < threshold)
                        {
                            ShortRightClickTacStancePressedThisFrame = true;
                        }
                        _rmbHoldTracking = false;
                        _tacStanceKeyPressedDuringRmbHold = false;
                    }
                }

                _wasRawAimHeld = rawAimHeld;
            }
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next != GameState.Playing)
            {
                ResetToggles();
                ClearAllGameplayOutputs();
            }
        }

        private void HandleSettingsChanged(UserSettingsData settings)
        {
            ApplyToggleSettings(in settings);
        }

        private void ApplyToggleSettings(in UserSettingsData settings)
        {
            if (_toggleAds && !settings.ToggleAds) _adsToggledOn = false;
            if (_toggleCrouch && !settings.ToggleCrouch) _crouchToggledOn = false;
            if (_toggleLean && !settings.ToggleLean) _leanToggleState = 0;
            if (_shortRmbTacStanceEnabled && !settings.ShortRightClickTacStance)
            {
                _rmbHoldTracking = false;
                _tacStanceKeyPressedDuringRmbHold = false;
            }

            _toggleAds = settings.ToggleAds;
            _toggleCrouch = settings.ToggleCrouch;
            _toggleLean = settings.ToggleLean;
            _shortRmbTacStanceEnabled = settings.ShortRightClickTacStance;
        }

        private void HandlePlayerLifecycleReset()
        {
            ResetToggles();
        }

        private void HandleArmoryOpenChanged(bool isOpen)
        {
            if (isOpen)
            {
                ResetToggles();
                ClearAllGameplayOutputs();
            }
        }

        private void BindActions()
        {
            if (inputActions != null)
            {
                _runtimeActions = Instantiate(inputActions);
                _gameplayMap = _runtimeActions.FindActionMap("Gameplay", false);
                _ownsFallbackMap = false;
            }

            if (_gameplayMap == null)
            {
                _gameplayMap = BuildFallbackGameplayMap();
                _ownsFallbackMap = true;
            }

            _moveAction = _gameplayMap.FindAction("Move", false);
            _lookAction = _gameplayMap.FindAction("Look", false);
            _fireAction = _gameplayMap.FindAction("Fire", false);
            _aimAction = _gameplayMap.FindAction("Aim", false);
            _reloadAction = _gameplayMap.FindAction("Reload", false);
            _sprintAction = _gameplayMap.FindAction("Sprint", false);
            _crouchAction = _gameplayMap.FindAction("Crouch", false);
            _jumpAction = _gameplayMap.FindAction("Jump", false);
            _leanLeftAction = _gameplayMap.FindAction("LeanLeft", false);
            _leanRightAction = _gameplayMap.FindAction("LeanRight", false);
            _weapon1Action = _gameplayMap.FindAction("Weapon1", false);
            _weapon2Action = _gameplayMap.FindAction("Weapon2", false);
            _weapon3Action = _gameplayMap.FindAction("Weapon3", false);
            _weaponScrollAction = _gameplayMap.FindAction("WeaponScroll", false);
            _grenadeAction = _gameplayMap.FindAction("Grenade", false);
            _meleeAction = _gameplayMap.FindAction("Melee", false);
            _interactAction = _gameplayMap.FindAction("Interact", false);
            _pauseAction = _gameplayMap.FindAction("Pause", false);
            _toggleLaserAction = _gameplayMap.FindAction("ToggleLaser", false);
            _grabAction = _gameplayMap.FindAction("Grab", false);
            _kickAction = _gameplayMap.FindAction("Kick", false);
            _weaponSlot3Action = _gameplayMap.FindAction("WeaponSlot3", false);
            _weaponSlot4Action = _gameplayMap.FindAction("WeaponSlot4", false);
            _fireModeToggleAction = _gameplayMap.FindAction("FireModeToggle", false);
            _tacStanceToggleAction = _gameplayMap.FindAction("TacStanceToggle", false);
            _dropWeaponAction = _gameplayMap.FindAction("DropWeapon", false);
            _quickSwitchAction = _gameplayMap.FindAction("QuickSwitch", false);
            _scoreboardAction = _gameplayMap.FindAction("Scoreboard", false);

            if (_gameplayMap != null && (_toggleLaserAction == null || _grabAction == null || _kickAction == null || _weaponSlot3Action == null || _weaponSlot4Action == null || _fireModeToggleAction == null || _tacStanceToggleAction == null || _dropWeaponAction == null || _quickSwitchAction == null || _scoreboardAction == null))
            {
                // Defensive fallbacks if an older InputActionAsset lacks newly added actions
                bool wasEnabled = _gameplayMap.enabled;
                if (wasEnabled) _gameplayMap.Disable();

                if (_toggleLaserAction == null)
                {
                    _toggleLaserAction = _gameplayMap.AddAction("ToggleLaser", InputActionType.Button, "<Keyboard>/l");
                    _toggleLaserAction.AddBinding("<Gamepad>/dpad/right");
                }
                if (_grabAction == null)
                {
                    _grabAction = _gameplayMap.AddAction("Grab", InputActionType.Button, "<Keyboard>/e");
                }
                if (_kickAction == null)
                {
                    _kickAction = _gameplayMap.AddAction("Kick", InputActionType.Button, "<Keyboard>/f");
                    _kickAction.AddBinding("<Mouse>/middleButton");
                }
                if (_weaponSlot3Action == null)
                {
                    _weaponSlot3Action = _gameplayMap.AddAction("WeaponSlot3", InputActionType.Button, "<Keyboard>/3");
                }
                if (_weaponSlot4Action == null)
                {
                    _weaponSlot4Action = _gameplayMap.AddAction("WeaponSlot4", InputActionType.Button, "<Keyboard>/4");
                }
                if (_fireModeToggleAction == null)
                {
                    _fireModeToggleAction = _gameplayMap.AddAction("FireModeToggle", InputActionType.Button, "<Keyboard>/b");
                    _fireModeToggleAction.AddBinding("<Gamepad>/dpad/down");
                }
                if (_tacStanceToggleAction == null)
                {
                    _tacStanceToggleAction = _gameplayMap.AddAction("TacStanceToggle", InputActionType.Button, "<Keyboard>/h");
                    _tacStanceToggleAction.AddBinding("<Keyboard>/n");
                    _tacStanceToggleAction.AddBinding("<Gamepad>/dpad/left");
                }
                if (_dropWeaponAction == null)
                {
                    _dropWeaponAction = _gameplayMap.AddAction("DropWeapon", InputActionType.Button, "<Keyboard>/t");
                    _dropWeaponAction.AddBinding("<Keyboard>/backspace");
                }
                if (_quickSwitchAction == null)
                {
                    _quickSwitchAction = _gameplayMap.AddAction("QuickSwitch", InputActionType.Button, "<Keyboard>/x");
                }
                if (_scoreboardAction == null)
                {
                    _scoreboardAction = _gameplayMap.AddAction("Scoreboard", InputActionType.Button, "<Keyboard>/tab");
                }

                if (wasEnabled) _gameplayMap.Enable();
            }

            LoadPersistedBindingOverrides();
            SyncMirroredSlot3Override();
        }

        public void LoadPersistedBindingOverrides()
        {
            if (_gameplayMap == null) return;
            string json = PlayerPrefs.GetString(PrefKeyBindingOverrides, string.Empty);
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    _gameplayMap.LoadBindingOverridesFromJson(json);
                }
                catch
                {
                    _gameplayMap.RemoveAllBindingOverrides();
                }
            }
            SyncMirroredSlot3Override();
        }

        public void SavePersistedBindingOverrides()
        {
            if (_gameplayMap == null) return;
            SyncMirroredSlot3Override();
            string json = _gameplayMap.SaveBindingOverridesAsJson();
            PlayerPrefs.SetString(PrefKeyBindingOverrides, json ?? string.Empty);
            PlayerPrefs.Save();
            OnBindingsChanged?.Invoke();
        }

        private void SyncMirroredSlot3Override()
        {
            if (_weapon3Action == null || _weaponSlot3Action == null) return;
            int w3Idx = FindPrimaryKeyboardOrMouseBindingIndex(_weapon3Action, preferMouse: false, preferLeftCtrl: false);
            int ws3Idx = FindPrimaryKeyboardOrMouseBindingIndex(_weaponSlot3Action, preferMouse: false, preferLeftCtrl: false);
            if (w3Idx < 0 || ws3Idx < 0) return;

            string w3Override = _weapon3Action.bindings[w3Idx].overridePath;
            if (!string.IsNullOrEmpty(w3Override))
            {
                _weaponSlot3Action.ApplyBindingOverride(ws3Idx, w3Override);
            }
            else if (!string.IsNullOrEmpty(_weaponSlot3Action.bindings[ws3Idx].overridePath))
            {
                _weaponSlot3Action.RemoveBindingOverride(ws3Idx);
            }
        }

        public void ResetAllBindingOverrides()
        {
            CancelActiveRebind();
            if (_gameplayMap != null)
            {
                _gameplayMap.RemoveAllBindingOverrides();
            }
            PlayerPrefs.DeleteKey(PrefKeyBindingOverrides);
            PlayerPrefs.Save();
            OnBindingsChanged?.Invoke();
        }

        public void CancelActiveRebind()
        {
            if (_activeRebindOp != null)
            {
                _activeRebindOp.Cancel();
                _activeRebindOp.Dispose();
                _activeRebindOp = null;
            }
        }

        private bool TryResolveRebindTarget(string actionKey, out InputAction action, out int bindingIndex)
        {
            action = null;
            bindingIndex = -1;
            if (_gameplayMap == null || string.IsNullOrEmpty(actionKey)) return false;

            // Virtual composite keys for core WASD movement
            string movePart = null;
            switch (actionKey)
            {
                case "MoveForward": movePart = "up"; break;
                case "MoveBack":    movePart = "down"; break;
                case "MoveLeft":    movePart = "left"; break;
                case "MoveRight":   movePart = "right"; break;
            }

            if (movePart != null)
            {
                action = _gameplayMap.FindAction("Move", false);
                if (action == null) return false;
                bindingIndex = FindMoveCompositePartIndex(action, movePart);
                return bindingIndex >= 0;
            }

            // Friendly aliases for weapon slots
            string mappedName = actionKey;
            bool preferMouse = false;
            bool preferLeftCtrl = false;
            switch (actionKey)
            {
                case "Slot1":  mappedName = "Weapon1"; break;
                case "Slot2":  mappedName = "Weapon2"; break;
                case "Slot3":  mappedName = "Weapon3"; break;
                case "Fire":   mappedName = "Fire"; preferMouse = true; break;
                case "Aim":    mappedName = "Aim"; preferMouse = true; break;
                case "Crouch": mappedName = "Crouch"; preferLeftCtrl = true; break;
            }

            action = _gameplayMap.FindAction(mappedName, false);
            if (action == null) return false;

            bindingIndex = FindPrimaryKeyboardOrMouseBindingIndex(action, preferMouse, preferLeftCtrl);
            return bindingIndex >= 0;
        }

        private static int FindMoveCompositePartIndex(InputAction moveAction, string partName)
        {
            if (moveAction == null || string.IsNullOrEmpty(partName)) return -1;

            // Prefer the primary "WASD" composite (or the first 2DVector composite containing keyboard parts)
            int fallbackIdx = -1;
            bool insideWasd = false;
            for (int i = 0; i < moveAction.bindings.Count; i++)
            {
                InputBinding b = moveAction.bindings[i];
                if (b.isComposite)
                {
                    insideWasd = string.Equals(b.name, "WASD", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!b.isPartOfComposite)
                {
                    insideWasd = false;
                    continue;
                }
                if (!string.Equals(b.name, partName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (insideWasd)
                {
                    return i;
                }
                if (fallbackIdx < 0)
                {
                    fallbackIdx = i;
                }
            }

            return fallbackIdx;
        }

        private static int FindPrimaryKeyboardOrMouseBindingIndex(InputAction action, bool preferMouse, bool preferLeftCtrl)
        {
            if (action == null) return -1;

            if (preferLeftCtrl)
            {
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    InputBinding b = action.bindings[i];
                    if (b.isComposite || b.isPartOfComposite) continue;
                    string raw = b.path ?? string.Empty;
                    if (raw.IndexOf("leftCtrl", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return i;
                    }
                }
            }

            if (preferMouse)
            {
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    InputBinding b = action.bindings[i];
                    if (b.isComposite || b.isPartOfComposite) continue;
                    string raw = b.path ?? string.Empty;
                    string eff = b.effectivePath ?? raw;
                    if (raw.IndexOf("<Mouse>", StringComparison.OrdinalIgnoreCase) >= 0
                        || eff.IndexOf("<Mouse>", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return i;
                    }
                }
            }

            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.isComposite || b.isPartOfComposite) continue;
                string raw = b.path ?? string.Empty;
                string eff = b.effectivePath ?? raw;
                if (raw.IndexOf("<Keyboard>", StringComparison.OrdinalIgnoreCase) >= 0
                    || eff.IndexOf("<Keyboard>", StringComparison.OrdinalIgnoreCase) >= 0
                    || eff.IndexOf("<Mouse>", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return i;
                }
            }

            return action.bindings.Count > 0 ? 0 : -1;
        }

        public int FindPrimaryKeyboardBindingIndex(string actionName)
        {
            return TryResolveRebindTarget(actionName, out _, out int idx) ? idx : -1;
        }

        public string GetBindingDisplayString(string actionName, string fallback = "?")
        {
            if (!TryResolveRebindTarget(actionName, out InputAction action, out int idx)
                || idx < 0
                || idx >= action.bindings.Count)
            {
                return fallback;
            }

            string effPath = action.bindings[idx].effectivePath ?? action.bindings[idx].path ?? string.Empty;
            string pretty = FormatKnownBindingPath(effPath);
            if (!string.IsNullOrEmpty(pretty))
            {
                return pretty;
            }

            string display = action.GetBindingDisplayString(idx, InputBinding.DisplayStringOptions.DontIncludeInteractions);
            return string.IsNullOrWhiteSpace(display) ? fallback : display.ToUpperInvariant();
        }

        private static string FormatKnownBindingPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (path.IndexOf("leftButton", StringComparison.OrdinalIgnoreCase) >= 0) return "LMB";
            if (path.IndexOf("rightButton", StringComparison.OrdinalIgnoreCase) >= 0) return "RMB";
            if (path.IndexOf("middleButton", StringComparison.OrdinalIgnoreCase) >= 0) return "MMB";
            if (path.IndexOf("forwardButton", StringComparison.OrdinalIgnoreCase) >= 0) return "MB5";
            if (path.IndexOf("backButton", StringComparison.OrdinalIgnoreCase) >= 0) return "MB4";
            if (path.IndexOf("leftShift", StringComparison.OrdinalIgnoreCase) >= 0) return "L-SHIFT";
            if (path.IndexOf("rightShift", StringComparison.OrdinalIgnoreCase) >= 0) return "R-SHIFT";
            if (path.IndexOf("leftCtrl", StringComparison.OrdinalIgnoreCase) >= 0) return "L-CTRL";
            if (path.IndexOf("rightCtrl", StringComparison.OrdinalIgnoreCase) >= 0) return "R-CTRL";
            if (path.IndexOf("leftAlt", StringComparison.OrdinalIgnoreCase) >= 0) return "L-ALT";
            if (path.IndexOf("rightAlt", StringComparison.OrdinalIgnoreCase) >= 0) return "R-ALT";
            if (path.IndexOf("space", StringComparison.OrdinalIgnoreCase) >= 0) return "SPACE";
            if (path.IndexOf("tab", StringComparison.OrdinalIgnoreCase) >= 0) return "TAB";
            return null;
        }

        public bool StartInteractiveRebind(string actionName, Action<bool, string> onComplete)
        {
            CancelActiveRebind();
            if (!TryResolveRebindTarget(actionName, out InputAction action, out int bindingIndex))
            {
                onComplete?.Invoke(false, string.Empty);
                return false;
            }

            bool wasEnabled = action.enabled;
            if (wasEnabled) action.Disable();

            _activeRebindOp = action.PerformInteractiveRebinding(bindingIndex)
                .WithExpectedControlType("Button")
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithControlsExcluding("<Mouse>/radius")
                .WithControlsExcluding("<Mouse>/pressure")
                .WithControlsExcluding("<Pointer>")
                .WithControlsExcluding("<Gamepad>")
                .WithControlsExcluding("<Keyboard>/escape")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnCancel(op =>
                {
                    op.Dispose();
                    _activeRebindOp = null;
                    _suppressActionsOnFrame = Time.frameCount;
                    if (wasEnabled) action.Enable();
                    onComplete?.Invoke(false, GetBindingDisplayString(actionName));
                })
                .OnComplete(op =>
                {
                    op.Dispose();
                    _activeRebindOp = null;
                    _suppressActionsOnFrame = Time.frameCount;
                    if (wasEnabled) action.Enable();
                    SavePersistedBindingOverrides();
                    onComplete?.Invoke(true, GetBindingDisplayString(actionName));
                });

            _activeRebindOp.Start();
            return true;
        }

        private void EnableBoundActions()
        {
            _gameplayMap?.Enable();
        }

        private void DisableBoundActions()
        {
            _gameplayMap?.Disable();
        }

        private void ReleaseActions()
        {
            CancelActiveRebind();
            DisableBoundActions();

            if (_ownsFallbackMap && _gameplayMap != null)
            {
                _gameplayMap.Dispose();
            }

            if (_runtimeActions != null)
            {
                Destroy(_runtimeActions);
                _runtimeActions = null;
            }

            _gameplayMap = null;
            _ownsFallbackMap = false;
        }

        private void ClearAllGameplayOutputs()
        {
            Move = Vector2.zero;
            Look = Vector2.zero;
            FireHeld = false;
            FirePressedThisFrame = false;
            FireReleasedThisFrame = false;
            AimHeld = false;
            AimPressedThisFrame = false;
            AimReleasedThisFrame = false;
            _wasRawAimHeld = false;
            TacStanceTogglePressedThisFrame = false;
            ShortRightClickTacStancePressedThisFrame = false;
            DropWeaponPressedThisFrame = false;
            ReloadPressedThisFrame = false;
            SprintHeld = false;
            SprintPressedThisFrame = false;
            CrouchHeld = false;
            CrouchPressedThisFrame = false;
            RawCrouchHeld = false;
            ScoreboardHeld = false;
            JumpHeld = false;
            JumpPressedThisFrame = false;
            LeanLeftHeld = false;
            LeanRightHeld = false;
            Weapon1PressedThisFrame = false;
            Weapon2PressedThisFrame = false;
            Weapon3PressedThisFrame = false;
            WeaponSlot3PressedThisFrame = false;
            WeaponSlot4PressedThisFrame = false;
            WeaponSlotPressedIndex = 0;
            QuickSwitchPressedThisFrame = false;
            FireModeTogglePressedThisFrame = false;
            WeaponScrollDelta = 0f;
            GrenadeHeld = false;
            GrenadePressedThisFrame = false;
            GrenadeReleasedThisFrame = false;
            MeleePressedThisFrame = false;
            InteractPressedThisFrame = false;
            GrabPressedThisFrame = false;
            GrabHeld = false;
            KickPressedThisFrame = false;
            ToggleLaserPressed = false;
        }

        private static InputActionMap BuildFallbackGameplayMap()
        {
            InputActionMap map = new InputActionMap("Gameplay");

            InputAction move = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick");

            InputAction look = map.AddAction("Look", InputActionType.Value, expectedControlLayout: "Vector2");
            look.AddBinding("<Mouse>/delta");
            look.AddBinding("<Gamepad>/rightStick");

            map.AddAction("Fire", InputActionType.Button, "<Mouse>/leftButton").AddBinding("<Gamepad>/rightTrigger");
            map.AddAction("Aim", InputActionType.Button, "<Mouse>/rightButton").AddBinding("<Gamepad>/leftTrigger");
            map.AddAction("Reload", InputActionType.Button, "<Keyboard>/r").AddBinding("<Gamepad>/buttonWest");
            map.AddAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift").AddBinding("<Gamepad>/leftStickPress");

            InputAction crouch = map.AddAction("Crouch", InputActionType.Button, "<Keyboard>/c");
            crouch.AddBinding("<Keyboard>/leftCtrl");
            crouch.AddBinding("<Gamepad>/buttonEast");

            map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space").AddBinding("<Gamepad>/buttonSouth");
            map.AddAction("LeanLeft", InputActionType.Button, "<Keyboard>/q").AddBinding("<Gamepad>/leftShoulder");
            map.AddAction("LeanRight", InputActionType.Button, "<Keyboard>/e").AddBinding("<Gamepad>/rightShoulder");
            map.AddAction("Weapon1", InputActionType.Button, "<Keyboard>/1");
            map.AddAction("Weapon2", InputActionType.Button, "<Keyboard>/2");
            map.AddAction("Weapon3", InputActionType.Button, "<Keyboard>/3");
            map.AddAction("WeaponScroll", InputActionType.Value, "<Mouse>/scroll/y");
            map.AddAction("Grenade", InputActionType.Button, "<Keyboard>/g");
            map.AddAction("Melee", InputActionType.Button, "<Keyboard>/v");
            map.AddAction("Interact", InputActionType.Button, "<Keyboard>/f").AddBinding("<Gamepad>/buttonNorth");
            map.AddAction("Pause", InputActionType.Button, "<Keyboard>/escape").AddBinding("<Gamepad>/start");
            map.AddAction("ToggleLaser", InputActionType.Button, "<Keyboard>/l").AddBinding("<Gamepad>/dpad/right");
            map.AddAction("Grab", InputActionType.Button, "<Keyboard>/e");
            map.AddAction("Kick", InputActionType.Button, "<Keyboard>/f").AddBinding("<Mouse>/middleButton");
            map.AddAction("WeaponSlot3", InputActionType.Button, "<Keyboard>/3");
            map.AddAction("WeaponSlot4", InputActionType.Button, "<Keyboard>/4");
            InputAction tacStance = map.AddAction("TacStanceToggle", InputActionType.Button, "<Keyboard>/h");
            tacStance.AddBinding("<Keyboard>/n");
            tacStance.AddBinding("<Gamepad>/dpad/left");
            InputAction dropWeapon = map.AddAction("DropWeapon", InputActionType.Button, "<Keyboard>/t");
            dropWeapon.AddBinding("<Keyboard>/backspace");
            map.AddAction("FireModeToggle", InputActionType.Button, "<Keyboard>/b").AddBinding("<Gamepad>/dpad/down");
            map.AddAction("QuickSwitch", InputActionType.Button, "<Keyboard>/x");
            map.AddAction("Scoreboard", InputActionType.Button, "<Keyboard>/tab");

            return map;
        }

        private static Vector2 ReadVector2(InputAction action)
        {
            return action != null ? action.ReadValue<Vector2>() : Vector2.zero;
        }

        private static bool IsPressed(InputAction action)
        {
            return action != null && action.IsPressed();
        }

        private static bool WasPressed(InputAction action)
        {
            return action != null && action.WasPressedThisFrame();
        }

        private static bool WasReleased(InputAction action)
        {
            return action != null && action.WasReleasedThisFrame();
        }
    }
}

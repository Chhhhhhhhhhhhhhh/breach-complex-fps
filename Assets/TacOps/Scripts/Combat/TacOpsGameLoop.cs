using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using TacOps.AI;
using TacOps.Audio;
using TacOps.Contracts;
using TacOps.Destruction;
using TacOps.Player;
using TacOps.UI;
using TacOps.Weapons;

namespace TacOps.Combat
{
    /// <summary>
    /// Single authoritative owner of GameState (Title -> Loadout -> Playing <-> Paused)
    /// and continuous Free-For-All (FFA) arena loop. Implements IGameLoopController and registers
    /// in TacOpsServices.GameLoop. Manages Time.timeScale, cursor lock/visibility, Title Cinemachine orbit
    /// vs FPS camera, 3.0s gunfire-aware safe player respawn, kill Credits -> ArmoryShop wiring,
    /// MatchStats tracking, live radar blip aggregation, PlayerPrefs persistence, and clean Redeploy reload.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsGameLoop : MonoBehaviour, IGameLoopController
    {
        public static TacOpsGameLoop Instance { get; private set; }
        private const string PrefKeySettings = "TacOps_UserSettings_v1";
        private const string PrefKeyLanguage = "TacOps_Language_v1";
        private const string PrefKeyAutoReload = "TacOps_AutoReload_v1";
        private const string PrefKeyReticleV2 = "TacOps_ReticleColor_v2";
        private const string PrefKeyLoadout = "TacOps_Loadout_v1";
        private const string PrefKeyBestScore = "TacOps_BestScore_v1";
        private const string PrefKeyBestTime = "TacOps_BestClearTime_v1";

        // Cross-reload flags so Redeploy drops cleanly straight into Playing Wave 1 without bouncing through Title.
        private static bool s_StartDirectlyIntoMatch;
        private static bool s_HasPendingLoadout;
        private static LoadoutSelection s_PendingLoadout;

        [Header("Core Combat Systems")]
        [SerializeField] private TacOpsWaveDirector waveDirector;
        [SerializeField] private TacOpsSquadCoordinator squadCoordinator;
        [SerializeField] private Transform playerRoot;
        [SerializeField] private Transform playerSpawnPoint;

        [Header("3-Camera Stack & Cinemachine Orbit Wiring")]
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Camera viewmodelCamera;
        [SerializeField] private Transform playerCameraMount;
        [SerializeField] private CinemachineBrain mainCameraBrain;
        [SerializeField] private CinemachineCamera titleOrbitCamera;
        [SerializeField] private CinemachineCamera gameplayCinemachineCamera;

        [Header("Title / End-Screen Live Orbit")]
        [SerializeField] private Transform orbitCenterPoint;
        [SerializeField] private Vector3 fallbackOrbitCenter = new Vector3(0f, 1.8f, 0f);
        [Min(5f)] [SerializeField] private float orbitRadius = 21.5f;
        [Min(2f)] [SerializeField] private float orbitHeight = 9.5f;
        [SerializeField] private float orbitDegreesPerSecond = 4.5f;
        [SerializeField] private bool driveOrbitCameraTransform = true;

        [Header("Input & Redeploy Behavior")]
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField] private bool useSceneReloadOnRedeploy = true;
        [SerializeField] private float radarBroadcastInterval = 0.10f;
        [SerializeField] private float statsBroadcastInterval = 0.25f;

        private GameState _currentState = GameState.Title;
        private LoadoutSelection _activeLoadout = LoadoutSelection.Default;
        private UserSettingsData _currentSettings = UserSettingsData.Default;
        private MatchStats _currentStats;
        private WaveStatus _currentWave;

        private int _bestScore;
        private float _bestClearTimeSeconds;
        private float _orbitAngleDeg = 28f;
        private float _nextRadarBroadcastTime;
        private float _nextStatsBroadcastTime;
        private float _nextFfaHudBroadcastTime;
        private int _lastPauseToggleFrame = -10;
        private bool _isReloadingScene;

        // Continuous FFA runtime state
        private TacOpsArmoryShop _armoryShop;
        private TacOpsPlayerMotor _playerMotor;
        private TacOpsPlayerHealth _playerHealth;
        private TacOpsCameraRig _cameraRig;
        private ProceduralWeaponRig _weaponRig;
        private TacOpsWeaponController _weaponController;
        private int _ffaKills;
        private int _ffaDeaths;
        private bool _isPlayerRespawning;
        private float _playerRespawnRemaining;
        private PlayerDeathEvent _activeDeathEvent;

        private InputAction _uiCancelAction;
        private readonly List<RadarBlip> _radarBlipsBuffer = new List<RadarBlip>(32);

#if UNITY_WEBGL && !UNITY_EDITOR
        private bool _webGlWasCursorLockedInPlay;
        private float _webGlLockGraceUntil;
#endif

        public GameState CurrentState => _currentState;
        public LoadoutSelection ActiveLoadout => _activeLoadout;
        public UserSettingsData CurrentSettings => _currentSettings;
        public MatchStats CurrentStats => _currentStats;
        public WaveStatus CurrentWave => _currentWave;
        public string CurrentMapSceneName => SceneManager.GetActiveScene().name;
        public int BestScore => _bestScore;
        public float BestClearTimeSeconds => _bestClearTimeSeconds;
        public TacOpsArmoryShop ArmoryShop => _armoryShop;
        public bool IsPlayerRespawning => _isPlayerRespawning;
        public float PlayerRespawnRemaining => _playerRespawnRemaining;
        public PlayerDeathEvent LastPlayerDeathEvent => _activeDeathEvent;
        public FfaHudSnapshot CurrentFfaSnapshot => BuildFfaHudSnapshot();
        public ArmorSnapshot CurrentArmorSnapshot => _playerHealth != null ? _playerHealth.CurrentSnapshot : default;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRedeployState()
        {
            Instance = null;
            s_StartDirectlyIntoMatch = false;
            s_HasPendingLoadout = false;
            s_PendingLoadout = LoadoutSelection.Default;
        }

        private void Awake()
        {
            Instance = this;

            // Ensure Time.timeScale is always healthy at scene boot.
            Time.timeScale = 1f;

            TacOpsServices.Register<IGameLoopController>(this);
            EnsureArmoryShopComponent();
            LoadPersistentData();

            if (s_HasPendingLoadout)
            {
                _activeLoadout = SanitizeLoadout(s_PendingLoadout);
                s_HasPendingLoadout = false;
            }

            AutoDiscoverSceneReferences();
            ResetMatchStatsStruct();
            BindFallbackPauseCancelAction();
        }

        private void OnEnable()
        {
            TacOpsEvents.OnWeaponFired += HandleWeaponFired;
            TacOpsEvents.OnHitConfirmed += HandleHitConfirmed;
            TacOpsEvents.OnPlayerDamaged += HandlePlayerDamaged;
            TacOpsEvents.OnPlayerDied += HandlePlayerDiedEvent;
            TacOpsEvents.OnEnemyKilled += HandleEnemyKilled;
            TacOpsEvents.OnScoreAwarded += HandleScoreAwarded;
            TacOpsEvents.OnWaveStatusChanged += HandleWaveStatusChanged;
#if UNITY_WEBGL && !UNITY_EDITOR
            TacOpsEvents.OnArmoryOpenChanged += HandleWebGlArmoryOpenChanged;
#endif

            if (_uiCancelAction != null)
            {
                _uiCancelAction.performed += HandleUiCancelPerformed;
                _uiCancelAction.Enable();
            }
        }

        private void OnDisable()
        {
            TacOpsEvents.OnWeaponFired -= HandleWeaponFired;
            TacOpsEvents.OnHitConfirmed -= HandleHitConfirmed;
            TacOpsEvents.OnPlayerDamaged -= HandlePlayerDamaged;
            TacOpsEvents.OnPlayerDied -= HandlePlayerDiedEvent;
            TacOpsEvents.OnEnemyKilled -= HandleEnemyKilled;
            TacOpsEvents.OnScoreAwarded -= HandleScoreAwarded;
            TacOpsEvents.OnWaveStatusChanged -= HandleWaveStatusChanged;
#if UNITY_WEBGL && !UNITY_EDITOR
            TacOpsEvents.OnArmoryOpenChanged -= HandleWebGlArmoryOpenChanged;
#endif

            if (_uiCancelAction != null)
            {
                _uiCancelAction.performed -= HandleUiCancelPerformed;
            }
        }

        private void Start()
        {
            // Push persisted settings & loadout to all listening Audio/Player/Camera/UI modules.
            TacOpsServices.Audio?.ApplySettings(in _currentSettings);
            TacOpsEvents.RaiseSettingsChanged(in _currentSettings);
            TacOpsEvents.RaiseLoadoutChanged(in _activeLoadout);

            if (s_StartDirectlyIntoMatch)
            {
                s_StartDirectlyIntoMatch = false;
                StartMatch();
            }
            else
            {
                ApplyStateTransition(GameState.Title, forceBroadcast: true);
            }
        }

        private void OnDestroy()
        {
            // Critical safety invariant: NEVER leave Time.timeScale frozen or death audio muffled on scene unload!
            Time.timeScale = 1f;
            ResolveAudioManager()?.SetPlayerDeadMuffle(false);
            TacOpsServices.Unregister<IGameLoopController>(this);
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (_currentState == GameState.Playing)
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                UpdateWebGlPointerLock();
                if (_currentState != GameState.Playing)
                {
                    return;
                }
#endif
                _currentStats.ElapsedSeconds += Time.deltaTime;

                if (_isPlayerRespawning)
                {
                    // Use unscaledDeltaTime while Playing so death slow-mo never delays the 3.0s respawn clock or floor-thud audio sync,
                    // while pausing (_currentState == GameState.Paused) cleanly freezes the countdown.
                    _playerRespawnRemaining = Mathf.Max(0f, _playerRespawnRemaining - Time.unscaledDeltaTime);
                    if (_playerRespawnRemaining <= 0.001f)
                    {
                        CompletePlayerRespawn();
                    }
                    else if (Time.unscaledTime >= _nextFfaHudBroadcastTime)
                    {
                        _nextFfaHudBroadcastTime = Time.unscaledTime + 0.07f;
                        BroadcastFfaHudNow();
                    }
                }

                if (Time.time >= _nextRadarBroadcastTime)
                {
                    _nextRadarBroadcastTime = Time.time + radarBroadcastInterval;
                    BroadcastRadarBlips();
                }

                if (Time.time >= _nextStatsBroadcastTime)
                {
                    _nextStatsBroadcastTime = Time.time + statsBroadcastInterval;
                    TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
                    if (!_isPlayerRespawning)
                    {
                        BroadcastFfaHudNow();
                    }
                }
            }
            else if (IsOrbitCameraState(_currentState))
            {
                UpdateOrbitCamera(Time.unscaledDeltaTime);
            }
        }

        public void BroadcastFfaHudNow()
        {
            FfaHudSnapshot snapshot = BuildFfaHudSnapshot();
            TacOpsEvents.RaiseFfaHudChanged(in snapshot);
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void HandleWebGlArmoryOpenChanged(bool isOpen)
        {
            _webGlWasCursorLockedInPlay = false;
            _webGlLockGraceUntil = Time.unscaledTime + 0.35f;
        }

        private void UpdateWebGlPointerLock()
        {
            bool shopOpen = _armoryShop != null && _armoryShop.IsShopOpen;
            if (shopOpen)
            {
                _webGlWasCursorLockedInPlay = false;
                _webGlLockGraceUntil = Time.unscaledTime + 0.35f;
                return;
            }

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                _webGlWasCursorLockedInPlay = true;
                if (Cursor.visible)
                {
                    Cursor.visible = false;
                }
                return;
            }

            // If pointer lock was actively held and then lost unexpectedly (browser intercepted ESC or tab lost focus),
            // pause cleanly so the player enters the Pause overlay instead of getting stuck with an unlocked cursor.
            if (_webGlWasCursorLockedInPlay && Time.unscaledTime >= _webGlLockGraceUntil)
            {
                _webGlWasCursorLockedInPlay = false;
                PauseGame();
                return;
            }

            // Clicking the canvas during active Playing immediately re-locks Pointer Lock inside the user gesture.
            Mouse mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                _webGlLockGraceUntil = Time.unscaledTime + 0.25f;
                ResolvePlayerModulesIfNeeded();
                _weaponController?.SuppressFireForFrames(2);
            }
        }
#endif

        private FfaHudSnapshot BuildFfaHudSnapshot()
        {
            ResolvePlayerModulesIfNeeded();
            return new FfaHudSnapshot
            {
                Kills = _ffaKills,
                Deaths = _ffaDeaths,
                Credits = _armoryShop != null ? _armoryShop.Credits : 0,
                AliveBots = waveDirector != null ? waveDirector.AliveEnemyCount : 0,
                TargetBotCount = TacOpsMatchSettings.BotCount,
                Difficulty = TacOpsMatchSettings.Difficulty,
                IsRespawning = _isPlayerRespawning,
                RespawnRemaining = _playerRespawnRemaining,
                IsArmoryOpen = _armoryShop != null && _armoryShop.IsShopOpen,
                HasSmg = _weaponController != null && _weaponController.HasSmg,
                HasShotgun = _weaponController != null && _weaponController.HasShotgun,
                HasCarbine = _weaponController != null && _weaponController.HasCarbine,
                HasHc50 = _weaponController != null && _weaponController.HasHc50,
                HasKr76 = _weaponController != null && _weaponController.HasKr76,
                HasMg55 = _weaponController != null && _weaponController.HasMg55,
                HasSr7 = _weaponController != null && _weaponController.HasSr7,
                OwnedWeaponMask = _weaponController != null ? _weaponController.GetOwnedWeaponMask() : (1 << (int)WeaponId.M1911),
                WeaponMode = TacOpsMatchSettings.WeaponMode,
                KillerName = _isPlayerRespawning ? _activeDeathEvent.KillerName : string.Empty,
                KillerWorldPosition = _isPlayerRespawning ? _activeDeathEvent.KillerWorldPosition : Vector3.zero,
                HasKillerPosition = _isPlayerRespawning && _activeDeathEvent.HasKillerPosition,
                LethalHitDirection = _isPlayerRespawning ? _activeDeathEvent.LethalHitDirection : Vector3.zero,
                KilledByHeadshot = _isPlayerRespawning && _activeDeathEvent.KilledByHeadshot
            };
        }

        private void EnsureArmoryShopComponent()
        {
            if (_armoryShop == null)
            {
                _armoryShop = GetComponent<TacOpsArmoryShop>();
                if (_armoryShop == null)
                {
                    _armoryShop = FindAnyObjectByType<TacOpsArmoryShop>();
                }
            }
            if (_armoryShop == null)
            {
                _armoryShop = gameObject.AddComponent<TacOpsArmoryShop>();
            }
        }

        /// <summary>
        /// Deterministic wiring helper callable by scene-integrator.
        /// </summary>
        public void ConfigureWiring(
            TacOpsWaveDirector director,
            TacOpsSquadCoordinator coordinator,
            Transform player,
            Transform spawnPoint,
            Camera mainCam,
            Camera vmCam,
            Transform camMount,
            CinemachineBrain brain,
            CinemachineCamera orbitCam,
            Transform orbitCenter,
            InputActionAsset actions)
        {
            waveDirector = director;
            squadCoordinator = coordinator;
            playerRoot = player;
            playerSpawnPoint = spawnPoint;
            mainCamera = mainCam;
            viewmodelCamera = vmCam;
            playerCameraMount = camMount;
            mainCameraBrain = brain;
            titleOrbitCamera = orbitCam;
            orbitCenterPoint = orbitCenter;
            inputActions = actions;
            if (waveDirector != null && playerSpawnPoint != null)
            {
                waveDirector.SetPlayerSpawnPoint(playerSpawnPoint);
            }
        }

        // =========================================================================
        // IGameLoopController Implementation
        // =========================================================================

        public void SetLoadout(in LoadoutSelection loadout)
        {
            _activeLoadout = SanitizeLoadout(loadout);
            SaveLoadout(_activeLoadout);
            TacOpsEvents.RaiseLoadoutChanged(in _activeLoadout);
        }

        public void ApplySettings(in UserSettingsData settings)
        {
            _currentSettings = SanitizeSettings(settings);
            SaveSettings(_currentSettings);
            TacOpsLoc.SetLanguage(_currentSettings.Language);
            TacOpsServices.Audio?.ApplySettings(in _currentSettings);
            TacOpsEvents.RaiseSettingsChanged(in _currentSettings);
        }

        public void OpenLoadout()
        {
            if (_currentState == GameState.Playing || _currentState == GameState.Paused)
            {
                return;
            }
            ApplyStateTransition(GameState.Loadout, forceBroadcast: false);
        }

        public void StartMatch()
        {
            Time.timeScale = 1f;
            ResetMatchStatsStruct();
            _ffaKills = 0;
            _ffaDeaths = 0;
            _isPlayerRespawning = false;
            _playerRespawnRemaining = 0f;
            _activeDeathEvent = default;

            EnsureArmoryShopComponent();
            ResolvePlayerModulesIfNeeded();
            _armoryShop?.ResetForMatch();
            _cameraRig?.ResetFromDeath(immediatePostProcessClear: true);
            _weaponRig?.SetDeadState(false, playEquipAnim: false);
            ResolveAudioManager()?.SetPlayerDeadMuffle(false);

            if (waveDirector != null && playerSpawnPoint != null)
            {
                waveDirector.SetPlayerSpawnPoint(playerSpawnPoint);
            }

            if (_playerMotor != null)
            {
                Vector3 spawnPos = playerSpawnPoint != null ? playerSpawnPoint.position : _playerMotor.transform.position;
                Quaternion spawnRot = playerSpawnPoint != null ? playerSpawnPoint.rotation : _playerMotor.transform.rotation;
                _playerMotor.ResetForMatch(spawnPos, spawnRot);
            }
            else if (_playerHealth != null)
            {
                _playerHealth.ResetForMatch();
            }

            TacOpsServices.Audio?.SetPaused(false);
            TacOpsServices.Audio?.SetLowHealthFactor(0f);
            TacOpsServices.Audio?.SetCombatIntensity(0.45f);
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiDeploy, 1.0f);

            // Re-broadcast active loadout & settings right before combat begins so player rig initializes cleanly (Pistol-only start).
            _weaponController?.ResetForMatch(in _activeLoadout);
            TacOpsEvents.RaiseLoadoutChanged(in _activeLoadout);
            TacOpsEvents.RaiseSettingsChanged(in _currentSettings);

            ApplyStateTransition(GameState.Playing, forceBroadcast: true);

            TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
            _playerHealth?.PublishSnapshot();
            BroadcastFfaHudNow();

            if (waveDirector != null)
            {
                waveDirector.StartCampaign();
            }
        }

        public void PauseGame()
        {
            if (_currentState != GameState.Playing || Time.frameCount == _lastPauseToggleFrame)
            {
                return;
            }

            if (_armoryShop != null && _armoryShop.IsShopOpen)
            {
                _armoryShop.CloseShop();
                return;
            }

            _lastPauseToggleFrame = Time.frameCount;
            ApplyStateTransition(GameState.Paused, forceBroadcast: false);
        }

        public void ResumeGame()
        {
            if (_currentState != GameState.Paused || Time.frameCount == _lastPauseToggleFrame)
            {
                return;
            }

            _lastPauseToggleFrame = Time.frameCount;
            Time.timeScale = 1f;
            ApplyStateTransition(GameState.Playing, forceBroadcast: false);
        }

        public void TogglePause()
        {
            if (_currentState == GameState.Playing)
            {
                PauseGame();
            }
            else if (_currentState == GameState.Paused)
            {
                ResumeGame();
            }
        }

        public void Redeploy()
        {
            if (_isReloadingScene)
            {
                return;
            }

            Time.timeScale = 1f;
            ResolveAudioManager()?.SetPlayerDeadMuffle(false);
            TacOpsServices.Audio?.SetPaused(false);
            TacOpsServices.Audio?.SetLowHealthFactor(0f);
            TacOpsServices.Audio?.SetCombatIntensity(0f);

            if (useSceneReloadOnRedeploy)
            {
                ReloadActiveScene(startDirectlyIntoMatch: true);
            }
            else
            {
                ResetInSceneAndStartMatch();
            }
        }

        public void ReturnToTitle()
        {
            if (_isReloadingScene)
            {
                return;
            }

            Time.timeScale = 1f;
            ResolveAudioManager()?.SetPlayerDeadMuffle(false);
            TacOpsServices.Audio?.SetPaused(false);
            TacOpsServices.Audio?.SetLowHealthFactor(0f);
            TacOpsServices.Audio?.SetCombatIntensity(0f);

            // Returning from Loadout needs zero reload; returning from an active/completed match reloads cleanly.
            if (_currentState == GameState.Title || _currentState == GameState.Loadout)
            {
                ApplyStateTransition(GameState.Title, forceBroadcast: false);
                return;
            }

            if (useSceneReloadOnRedeploy)
            {
                ReloadActiveScene(startDirectlyIntoMatch: false);
            }
            else
            {
                ResetSceneEntitiesInPlace();
                ApplyStateTransition(GameState.Title, forceBroadcast: true);
            }
        }

        public void LoadMap(string sceneName, bool startDirectlyIntoMatch)
        {
            if (_isReloadingScene || string.IsNullOrEmpty(sceneName))
            {
                return;
            }

            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                if (startDirectlyIntoMatch)
                {
                    StartMatch();
                }
                return;
            }

            _isReloadingScene = true;
            Time.timeScale = 1f;
            ResolveAudioManager()?.SetPlayerDeadMuffle(false);
            TacOpsServices.Audio?.SetPaused(false);
            TacOpsServices.Audio?.SetLowHealthFactor(0f);
            TacOpsServices.Audio?.SetCombatIntensity(0f);

            s_StartDirectlyIntoMatch = startDirectlyIntoMatch;
            s_PendingLoadout = _activeLoadout;
            s_HasPendingLoadout = true;

            if (waveDirector != null)
            {
                waveDirector.StopCampaignAndCleanup();
            }
            TacOpsEnemyRagdoll.PurgeAllActiveRagdolls();
            TacOpsDebrisPool.ResetAll();
            TacOpsSmokeVolumeRegistry.ResetAll();

            TacOpsEvents.ResetAll();
            TacOpsServices.ResetAll();

            SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        }

        public void QuitApplication()
        {
            Time.timeScale = 1f;
            SaveSettings(_currentSettings);
            SaveLoadout(_activeLoadout);

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void NotifyPlayerDied()
        {
            NotifyPlayerDiedInternal(hasExplicitEvent: false, explicitEvent: default);
        }

        public void NotifyPlayerDied(in PlayerDeathEvent explicitDeathEvent)
        {
            NotifyPlayerDiedInternal(hasExplicitEvent: true, explicitEvent: explicitDeathEvent);
        }

        private void NotifyPlayerDiedInternal(bool hasExplicitEvent, PlayerDeathEvent explicitEvent)
        {
            if (_currentState != GameState.Playing || _isPlayerRespawning)
            {
                return;
            }

            ResolvePlayerModulesIfNeeded();

            if (_armoryShop != null && _armoryShop.IsShopOpen)
            {
                _armoryShop.CloseShop();
            }

            // Resolve rich killer attribution (Bot callsign, live killer transform, lethal hit direction, headshot flag)
            Transform killerTransform = null;
            PlayerDeathEvent resolvedDeath;

            if (hasExplicitEvent && !string.IsNullOrEmpty(explicitEvent.KillerName))
            {
                resolvedDeath = explicitEvent;
                if (resolvedDeath.LethalHitDirection.sqrMagnitude < 0.0001f)
                {
                    Vector3 refPos = playerRoot != null ? playerRoot.position : transform.position;
                    resolvedDeath.LethalHitDirection = resolvedDeath.HasKillerPosition
                        ? (refPos - resolvedDeath.KillerWorldPosition).normalized
                        : (playerRoot != null ? -playerRoot.forward : Vector3.back);
                }
            }
            else if (_playerHealth != null && _playerHealth.TryGetLatestIncomingHitContext(out PlayerDeathEvent capturedHit, out Transform capturedTf))
            {
                resolvedDeath = capturedHit;
                killerTransform = capturedTf;
            }
            else
            {
                Vector3 playerPos = playerRoot != null ? playerRoot.position : transform.position;
                if (waveDirector != null && waveDirector.TryGetNearestLivingBot(playerPos, out TacOpsEnemyAI nearestBot))
                {
                    Vector3 kPos = nearestBot.transform.position + Vector3.up * 1.32f;
                    Vector3 hitDir = (playerPos + Vector3.up * 1.2f) - kPos;
                    if (hitDir.sqrMagnitude < 0.0001f) hitDir = playerRoot != null ? -playerRoot.forward : Vector3.back;
                    resolvedDeath = new PlayerDeathEvent
                    {
                        KillerName = nearestBot.Callsign,
                        KillerWorldPosition = kPos,
                        HasKillerPosition = true,
                        LethalHitDirection = hitDir.normalized,
                        KilledByHeadshot = false,
                        KilledByExplosion = false,
                        KillerWeaponId = nearestBot.EquippedWeaponId
                    };
                    killerTransform = nearestBot.transform;
                }
                else
                {
                    resolvedDeath = new PlayerDeathEvent
                    {
                        KillerName = TacOpsLoc.Get(LocKey.EnemyHostile),
                        KillerWorldPosition = Vector3.zero,
                        HasKillerPosition = false,
                        LethalHitDirection = playerRoot != null ? -playerRoot.forward : Vector3.back,
                        KilledByHeadshot = false,
                        KilledByExplosion = false,
                        KillerWeaponId = WeaponId.None
                    };
                }
            }

            // Continuous FFA Brawl: enter 3.0s physical death collapse & respawn countdown without freezing gameplay!
            Time.timeScale = 1f;
            _ffaDeaths++;
            _currentStats.CurrentStreak = 0;
            RecordBestScores(victory: false);

            _activeDeathEvent = resolvedDeath;
            _isPlayerRespawning = true;
            _playerRespawnRemaining = TacOpsMatchSettings.RespawnSeconds;
            _nextFfaHudBroadcastTime = Time.unscaledTime;

            _playerHealth?.MarkPlayerDead(in _activeDeathEvent, killerTransform);

            // Drop weapon viewmodel immediately (suppresses laser & firing) and trigger physical floor-collapse death camera
            _weaponRig?.SetDeadState(true);
            _cameraRig?.TriggerDeathFall(
                _activeDeathEvent.LethalHitDirection,
                _activeDeathEvent.KillerWorldPosition,
                _activeDeathEvent.HasKillerPosition,
                killerTransform);

            TacOpsServices.Audio?.SetLowHealthFactor(0f);
            Vector3 deathPos = playerRoot != null ? playerRoot.position : transform.position;
            TacOpsAudioManager audioMgr = ResolveAudioManager();
            if (audioMgr != null)
            {
                audioMgr.PlayBreachSfx("PlayerDeath", deathPos, 1f);
                audioMgr.SetPlayerDeadMuffle(true);
            }
            else
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.DefeatSting, 0.55f);
            }

            TacOpsEvents.RaisePlayerDeathDetailed(in _activeDeathEvent);
            TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
            BroadcastFfaHudNow();
        }

        private void CompletePlayerRespawn()
        {
            _isPlayerRespawning = false;
            _playerRespawnRemaining = 0f;
            _activeDeathEvent = default;

            // Guarantee timeScale is 1.0f before respawn completes
            Time.timeScale = 1f;

            ResolvePlayerModulesIfNeeded();

            Vector3 safePos = playerSpawnPoint != null
                ? playerSpawnPoint.position
                : (playerRoot != null ? playerRoot.position : Vector3.zero);
            Quaternion safeRot = playerSpawnPoint != null
                ? playerSpawnPoint.rotation
                : Quaternion.identity;

            if (waveDirector != null)
            {
                waveDirector.TrySelectSafestSpawn(forPlayer: true, excludeActor: playerRoot, out safePos, out safeRot);
            }

            // Restore camera upright cleanly and start smooth 0.30s URP post-processing recovery
            _cameraRig?.ResetFromDeath();

            if (_playerMotor != null)
            {
                _playerMotor.RespawnAt(safePos, safeRot);
            }
            else if (playerRoot != null)
            {
                CharacterController cc = playerRoot.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                playerRoot.SetPositionAndRotation(safePos, safeRot);
                if (cc != null) cc.enabled = true;
                _playerHealth?.OnPlayerRespawned();
            }

            // Raise weapon back smoothly with Equip clip & preserve earned Credits/weapons
            _weaponRig?.SetDeadState(false, playEquipAnim: true);
            _weaponController?.EnsureMinimumRespawnAmmo();

            TacOpsAudioManager audioMgr = ResolveAudioManager();
            if (audioMgr != null)
            {
                audioMgr.SetPlayerDeadMuffle(false);
                audioMgr.PlayBreachSfx("PlayerRespawn", safePos, 1f);
            }
            else
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.UiDeploy, 0.65f);
            }

            TacOpsEvents.RaisePlayerRespawned();
            _playerHealth?.PublishSnapshot();
            BroadcastFfaHudNow();
        }

        public void NotifyAllWavesCleared()
        {
            // Continuous Free-For-All brawl never interrupts active play with a Wave-Clear Victory screen.
        }

        // =========================================================================
        // State Transition, Camera Stack & Cursor Control
        // =========================================================================

        private void ApplyStateTransition(GameState nextState, bool forceBroadcast)
        {
            GameState previous = _currentState;
            if (!forceBroadcast && previous == nextState)
            {
                return;
            }

            _currentState = nextState;

            // 1. Safe Time.timeScale control
            Time.timeScale = nextState == GameState.Paused ? 0f : 1f;

            // 2. Audio pause bus control
            TacOpsServices.Audio?.SetPaused(nextState == GameState.Paused);

            // 3. Cursor lock & visibility
            bool shopOpen = _armoryShop != null && _armoryShop.IsShopOpen;
            bool lockCursor = nextState == GameState.Playing && !shopOpen;
            Cursor.lockState = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !lockCursor;

#if UNITY_WEBGL && !UNITY_EDITOR
            _webGlWasCursorLockedInPlay = false;
            if (lockCursor)
            {
                _webGlLockGraceUntil = Time.unscaledTime + 0.35f;
            }
#endif

            // 4. Camera stack toggle (Title/End-Screen Cinemachine orbit vs FPS 1-frame raw camera)
            ApplyCameraRigForState(nextState);

            // 5. Broadcast frozen contract event
            TacOpsEvents.RaiseGameStateChanged(previous, nextState);
        }

        private void ApplyCameraRigForState(GameState state)
        {
            // Keep URP Post-Processing active on the Base MainCamera across ALL states (Title/Loadout/Victory/Defeat
            // orbits when ViewmodelCamera is disabled, as well as Playing/Paused) so TacOps_VolumeProfile always executes.
            EnsureMainCameraPostProcessingEnabled();

            bool useOrbit = IsOrbitCameraState(state);

            if (useOrbit)
            {
                if (viewmodelCamera != null)
                {
                    viewmodelCamera.enabled = false;
                }

                if (gameplayCinemachineCamera != null)
                {
                    gameplayCinemachineCamera.enabled = false;
                }

                if (titleOrbitCamera != null)
                {
                    titleOrbitCamera.enabled = true;
                    UpdateOrbitCamera(0f);
                }

                if (mainCameraBrain != null)
                {
                    mainCameraBrain.enabled = true;
                }
            }
            else
            {
                // Playing or Paused: keep Gameplay FPS camera active and Viewmodel visible.
                if (titleOrbitCamera != null)
                {
                    titleOrbitCamera.enabled = false;
                }

                if (gameplayCinemachineCamera != null)
                {
                    gameplayCinemachineCamera.enabled = true;
                    if (mainCameraBrain != null) mainCameraBrain.enabled = true;
                }
                else
                {
                    // Zero-lag raw FPS mode: disable CinemachineBrain so TacOpsCameraRig drives MainCamera directly.
                    if (mainCameraBrain != null)
                    {
                        mainCameraBrain.enabled = false;
                    }

                    if (mainCamera != null && playerCameraMount != null)
                    {
                        if (mainCamera.transform.parent == playerCameraMount)
                        {
                            mainCamera.transform.localPosition = Vector3.zero;
                            mainCamera.transform.localRotation = Quaternion.identity;
                        }
                        else
                        {
                            mainCamera.transform.SetPositionAndRotation(playerCameraMount.position, playerCameraMount.rotation);
                        }
                    }
                }

                if (viewmodelCamera != null)
                {
                    viewmodelCamera.enabled = true;
                }
            }
        }

        private void EnsureMainCameraPostProcessingEnabled()
        {
            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }
            if (mainCamera == null)
            {
                return;
            }

            UniversalAdditionalCameraData uacd = mainCamera.GetUniversalAdditionalCameraData();
            if (uacd != null && !uacd.renderPostProcessing)
            {
                uacd.renderPostProcessing = true;
            }
        }

        private void UpdateOrbitCamera(float unscaledDt)
        {
            if (!driveOrbitCameraTransform)
            {
                return;
            }

            Transform targetCamTransform = titleOrbitCamera != null
                ? titleOrbitCamera.transform
                : (mainCamera != null ? mainCamera.transform : null);

            if (targetCamTransform == null)
            {
                return;
            }

            _orbitAngleDeg = (_orbitAngleDeg + orbitDegreesPerSecond * unscaledDt) % 360f;
            float rad = _orbitAngleDeg * Mathf.Deg2Rad;
            Vector3 center = orbitCenterPoint != null ? orbitCenterPoint.position : fallbackOrbitCenter;

            Vector3 desiredPos = center + new Vector3(
                Mathf.Cos(rad) * orbitRadius,
                orbitHeight,
                Mathf.Sin(rad) * orbitRadius);

            targetCamTransform.position = desiredPos;
            targetCamTransform.LookAt(center + Vector3.up * 0.8f, Vector3.up);
        }

        private static bool IsOrbitCameraState(GameState state)
        {
            return state == GameState.Title
                || state == GameState.Loadout
                || state == GameState.Victory
                || state == GameState.Defeat;
        }

        // =========================================================================
        // Clean Scene Reload & In-Place Fallback
        // =========================================================================

        private void ReloadActiveScene(bool startDirectlyIntoMatch)
        {
            _isReloadingScene = true;
            Time.timeScale = 1f;

            s_StartDirectlyIntoMatch = startDirectlyIntoMatch;
            s_PendingLoadout = _activeLoadout;
            s_HasPendingLoadout = true;

            if (waveDirector != null)
            {
                waveDirector.StopCampaignAndCleanup();
            }
            TacOpsEnemyRagdoll.PurgeAllActiveRagdolls();
            TacOpsDebrisPool.ResetAll();
            TacOpsSmokeVolumeRegistry.ResetAll();

            int activeBuildIndex = SceneManager.GetActiveScene().buildIndex;
            string activeSceneName = SceneManager.GetActiveScene().name;

            // Cleanly reset global static bus & service registry right before reloading the scene.
            TacOpsEvents.ResetAll();
            TacOpsServices.ResetAll();

            if (activeBuildIndex >= 0)
            {
                SceneManager.LoadScene(activeBuildIndex, LoadSceneMode.Single);
            }
            else
            {
                SceneManager.LoadScene(activeSceneName, LoadSceneMode.Single);
            }
        }

        private void ResetInSceneAndStartMatch()
        {
            ResetSceneEntitiesInPlace();
            StartMatch();
        }

        private void ResetSceneEntitiesInPlace()
        {
            if (waveDirector != null)
            {
                waveDirector.StopCampaignAndCleanup();
            }

            TacOpsEnemyRagdoll.PurgeAllActiveRagdolls();
            TacOpsDebrisPool.ResetAll();
            TacOpsSmokeVolumeRegistry.ResetAll();
            TacOpsExplosiveBarrel.ResetAllBarrels();
            TacOpsDestructibleWall.ResetAllWalls();
            TacOpsDestructibleDoor.ResetAllDoors();
            TacOpsBreakableGlass.ResetAllGlass();
            TacOpsPropaneTank.ResetAllTanks();
            TacOpsFireExtinguisher.ResetAllExtinguishers();
            TacOpsBreakableCrate.ResetAllCrates();
            TacOpsPhysicsProp.ResetAllProps();

            TacOpsResupplyStation[] stations = FindObjectsByType<TacOpsResupplyStation>();
            for (int i = 0; i < stations.Length; i++)
            {
                stations[i].ResetStation();
            }

            if (playerRoot != null && playerSpawnPoint != null)
            {
                CharacterController cc = playerRoot.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                playerRoot.SetPositionAndRotation(playerSpawnPoint.position, playerSpawnPoint.rotation);
                if (cc != null) cc.enabled = true;

                playerRoot.BroadcastMessage("ResetPlayerState", SendMessageOptions.DontRequireReceiver);
                playerRoot.BroadcastMessage("RefillAllAmmoAndEquipment", SendMessageOptions.DontRequireReceiver);
            }

            _isPlayerRespawning = false;
            _playerRespawnRemaining = 0f;
            _activeDeathEvent = default;
            _cameraRig?.ResetFromDeath(immediatePostProcessClear: true);
            _weaponRig?.SetDeadState(false, playEquipAnim: false);
            ResolveAudioManager()?.SetPlayerDeadMuffle(false);
            _armoryShop?.ResetForMatch();
            ResetMatchStatsStruct();
        }

        // =========================================================================
        // MatchStats & Live Radar Blip Feed
        // =========================================================================

        private void ResetMatchStatsStruct()
        {
            _currentStats = new MatchStats
            {
                Kills = 0,
                Headshots = 0,
                ShotsFired = 0,
                ShotsHit = 0,
                DamageDealt = 0f,
                DamageTaken = 0f,
                BestStreak = 0,
                CurrentStreak = 0,
                Score = 0,
                ElapsedSeconds = 0f,
                WavesCleared = 0,
                TotalWaves = TacOpsWaveDirector.TotalWaveCount,
                Victory = false
            };
        }

        private void HandleWeaponFired(WeaponId weapon, Vector3 muzzlePos, Vector3 dir)
        {
            if (_currentState != GameState.Playing)
            {
                return;
            }

            if (weapon == WeaponId.M4A1
                || weapon == WeaponId.MP7
                || weapon == WeaponId.M1911
                || weapon == WeaponId.M870
                || weapon == WeaponId.HC50
                || weapon == WeaponId.KR76
                || weapon == WeaponId.MG55
                || weapon == WeaponId.SR7)
            {
                _currentStats.ShotsFired++;
            }
        }

        private void HandleHitConfirmed(HitResult result)
        {
            if (_currentState != GameState.Playing || !result.Accepted)
            {
                return;
            }

            _currentStats.ShotsHit++;
            _currentStats.DamageDealt += Mathf.Max(0f, result.DamageDealt);
        }

        private void HandlePlayerDamaged(float damage, Vector3 attackerPos, float remainingHealthNormalized)
        {
            if (_currentState != GameState.Playing)
            {
                return;
            }

            _currentStats.DamageTaken += Mathf.Max(0f, damage);
        }

        private void HandlePlayerDiedEvent()
        {
            NotifyPlayerDied();
        }

        private void HandleEnemyKilled(KillFeedEntry entry)
        {
            if (_currentState != GameState.Playing)
            {
                return;
            }

            // Bot-vs-Bot kills carry ScoreAwarded == 0 and appear in the kill feed without inflating player Kills/Credits!
            if (entry.ScoreAwarded <= 0)
            {
                BroadcastFfaHudNow();
                return;
            }

            _ffaKills++;
            _currentStats.Kills++;
            if (entry.IsHeadshot)
            {
                _currentStats.Headshots++;
            }

            _currentStats.CurrentStreak++;
            if (_currentStats.CurrentStreak > _currentStats.BestStreak)
            {
                _currentStats.BestStreak = _currentStats.CurrentStreak;
            }

            _armoryShop?.AddCredits(entry.ScoreAwarded);

            TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
            BroadcastFfaHudNow();
        }

        private void HandleScoreAwarded(int points, string reason)
        {
            if (_currentState != GameState.Playing)
            {
                return;
            }

            _currentStats.Score += Mathf.Max(0, points);
            TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
        }

        private void HandleWaveStatusChanged(WaveStatus status)
        {
            _currentWave = status;
            if (status.TotalWaves > 0)
            {
                _currentStats.TotalWaves = status.TotalWaves;
            }

            if (status.IsIntermission && status.WaveNumber > 1)
            {
                _currentStats.WavesCleared = Mathf.Max(_currentStats.WavesCleared, status.WaveNumber - 1);
            }
            else if (!status.IsActive && status.EnemiesRemaining == 0 && status.WaveNumber >= status.TotalWaves && status.TotalWaves > 0)
            {
                _currentStats.WavesCleared = status.TotalWaves;
            }
        }

        private void BroadcastRadarBlips()
        {
            IReadOnlyList<IRadarTrackable> trackables = TacOpsServices.RadarTrackables;
            _radarBlipsBuffer.Clear();
            float now = Time.time;

            for (int i = 0; i < trackables.Count; i++)
            {
                IRadarTrackable item = trackables[i];
                if (item == null || !item.IsActiveOnRadar)
                {
                    continue;
                }

                _radarBlipsBuffer.Add(new RadarBlip
                {
                    Id = item.TrackId,
                    WorldPosition = item.WorldPosition,
                    Forward = item.WorldForward,
                    IsHostile = item.IsHostile,
                    IsFiring = item.IsFiringRecently,
                    IsObjective = item.IsObjective,
                    Role = item.Role,
                    LastSeenTime = now
                });
            }

            TacOpsEvents.RaiseRadarBlipsUpdated(_radarBlipsBuffer);
        }

        // =========================================================================
        // Input Fallback & Scene Auto-Discovery
        // =========================================================================

        private void BindFallbackPauseCancelAction()
        {
            if (inputActions == null)
            {
                return;
            }

            InputActionMap uiMap = inputActions.FindActionMap("UI", false);
            if (uiMap != null)
            {
                _uiCancelAction = uiMap.FindAction("Cancel", false);
            }
        }

        private void HandleUiCancelPerformed(InputAction.CallbackContext ctx)
        {
            if (_currentState == GameState.Paused)
            {
                ResumeGame();
            }
            else if (_currentState == GameState.Loadout)
            {
                ApplyStateTransition(GameState.Title, forceBroadcast: false);
            }
        }

        private void AutoDiscoverSceneReferences()
        {
            if (waveDirector == null)
            {
                waveDirector = FindAnyObjectByType<TacOpsWaveDirector>();
            }
            if (squadCoordinator == null)
            {
                squadCoordinator = TacOpsSquadCoordinator.Instance != null
                    ? TacOpsSquadCoordinator.Instance
                    : FindAnyObjectByType<TacOpsSquadCoordinator>();
            }
            if (playerRoot == null)
            {
                GameObject tagged = GameObject.FindWithTag(TacOpsLayers.TagPlayer);
                if (tagged != null) playerRoot = tagged.transform;
            }
            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }
            if (mainCameraBrain == null && mainCamera != null)
            {
                mainCameraBrain = mainCamera.GetComponent<CinemachineBrain>();
            }
            if (titleOrbitCamera == null)
            {
                titleOrbitCamera = FindAnyObjectByType<CinemachineCamera>(FindObjectsInactive.Include);
            }
            if (playerCameraMount == null && mainCamera != null && mainCamera.transform.parent != null)
            {
                playerCameraMount = mainCamera.transform.parent;
            }

            if (waveDirector != null && playerSpawnPoint != null)
            {
                waveDirector.SetPlayerSpawnPoint(playerSpawnPoint);
            }

            ResolvePlayerModulesIfNeeded();
        }

        private void ResolvePlayerModulesIfNeeded()
        {
            if (playerRoot == null)
            {
                GameObject tagged = GameObject.FindWithTag(TacOpsLayers.TagPlayer);
                if (tagged != null) playerRoot = tagged.transform;
            }

            if (_playerMotor == null)
            {
                _playerMotor = playerRoot != null
                    ? playerRoot.GetComponent<TacOpsPlayerMotor>()
                    : FindAnyObjectByType<TacOpsPlayerMotor>();
            }

            if (_playerHealth == null)
            {
                _playerHealth = TacOpsPlayerHealth.Instance;
                if (_playerHealth == null && playerRoot != null)
                {
                    _playerHealth = playerRoot.GetComponent<TacOpsPlayerHealth>();
                }
                if (_playerHealth == null)
                {
                    _playerHealth = FindAnyObjectByType<TacOpsPlayerHealth>();
                }
            }

            if (_cameraRig == null)
            {
                if (playerRoot != null)
                {
                    _cameraRig = playerRoot.GetComponent<TacOpsCameraRig>();
                    if (_cameraRig == null)
                    {
                        _cameraRig = playerRoot.GetComponentInChildren<TacOpsCameraRig>(true);
                    }
                }
                if (_cameraRig == null)
                {
                    _cameraRig = FindAnyObjectByType<TacOpsCameraRig>();
                }
            }

            if (_weaponRig == null)
            {
                if (playerRoot != null)
                {
                    _weaponRig = playerRoot.GetComponentInChildren<ProceduralWeaponRig>(true);
                }
                if (_weaponRig == null)
                {
                    _weaponRig = FindAnyObjectByType<ProceduralWeaponRig>();
                }
            }

            if (_weaponController == null)
            {
                _weaponController = TacOpsWeaponController.Instance;
                if (_weaponController == null && playerRoot != null)
                {
                    _weaponController = playerRoot.GetComponent<TacOpsWeaponController>();
                }
                if (_weaponController == null)
                {
                    _weaponController = FindAnyObjectByType<TacOpsWeaponController>();
                }
            }
        }

        private static TacOpsAudioManager ResolveAudioManager()
        {
            if (TacOpsAudioManager.Instance != null)
            {
                return TacOpsAudioManager.Instance;
            }
            return TacOpsServices.Audio as TacOpsAudioManager;
        }

        // =========================================================================
        // PlayerPrefs Persistence
        // =========================================================================

        private void LoadPersistentData()
        {
            _currentSettings = UserSettingsData.Default;
            if (PlayerPrefs.HasKey(PrefKeySettings))
            {
                string json = PlayerPrefs.GetString(PrefKeySettings, string.Empty);
                if (!string.IsNullOrEmpty(json))
                {
                    try
                    {
                        UserSettingsData parsed = JsonUtility.FromJson<UserSettingsData>(json);
                        // Preserve Phase 5 defaults when upgrading from pre-Phase-5 PlayerPrefs JSON
                        if (json.IndexOf("\"Language\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.Language = GameLanguage.ZhCn;
                        }
                        if (json.IndexOf("\"AutoReload\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.AutoReload = true;
                        }
                        _currentSettings = SanitizeSettings(parsed);
                    }
                    catch
                    {
                        _currentSettings = UserSettingsData.Default;
                    }
                }
            }

            if (PlayerPrefs.HasKey(PrefKeyLanguage))
            {
                int savedLang = PlayerPrefs.GetInt(PrefKeyLanguage, (int)GameLanguage.ZhCn);
                _currentSettings.Language = savedLang == (int)GameLanguage.EnUs ? GameLanguage.EnUs : GameLanguage.ZhCn;
            }

            if (PlayerPrefs.HasKey(PrefKeyAutoReload))
            {
                _currentSettings.AutoReload = PlayerPrefs.GetInt(PrefKeyAutoReload, 1) == 1;
            }

            // Apply persisted language immediately on Awake so all UI and combat text initializes cleanly
            TacOpsLoc.SetLanguage(_currentSettings.Language, forceNotify: true);

            _activeLoadout = LoadoutSelection.Default;
            if (PlayerPrefs.HasKey(PrefKeyLoadout))
            {
                string json = PlayerPrefs.GetString(PrefKeyLoadout, string.Empty);
                if (!string.IsNullOrEmpty(json))
                {
                    try
                    {
                        _activeLoadout = SanitizeLoadout(JsonUtility.FromJson<LoadoutSelection>(json));
                    }
                    catch
                    {
                        _activeLoadout = LoadoutSelection.Default;
                    }
                }
            }

            // One-time v9 optic default migration: upgrade pre-v9 Amber default to vivid Red Dot (Crimson)
            // while respecting any explicit player choice saved under TacOps_ReticleColor_v2.
            if (!PlayerPrefs.HasKey(PrefKeyReticleV2))
            {
                _currentSettings.ReticleColor = ReticleColorOption.Crimson;
                _activeLoadout.ReticleColor = ReticleColorOption.Crimson;
                PlayerPrefs.SetInt(PrefKeyReticleV2, (int)ReticleColorOption.Crimson);
                PlayerPrefs.Save();
            }
            else
            {
                ReticleColorOption savedReticle = (ReticleColorOption)Mathf.Clamp(
                    PlayerPrefs.GetInt(PrefKeyReticleV2, (int)ReticleColorOption.Crimson), 0, 3);
                _currentSettings.ReticleColor = savedReticle;
                _activeLoadout.ReticleColor = savedReticle;
            }

            _bestScore = Mathf.Max(0, PlayerPrefs.GetInt(PrefKeyBestScore, 0));
            _bestClearTimeSeconds = Mathf.Max(0f, PlayerPrefs.GetFloat(PrefKeyBestTime, 0f));
        }

        private void RecordBestScores(bool victory)
        {
            bool changed = false;

            if (_currentStats.Score > _bestScore)
            {
                _bestScore = _currentStats.Score;
                PlayerPrefs.SetInt(PrefKeyBestScore, _bestScore);
                changed = true;
            }

            if (victory && _currentStats.ElapsedSeconds > 1f &&
                (_bestClearTimeSeconds <= 0.1f || _currentStats.ElapsedSeconds < _bestClearTimeSeconds))
            {
                _bestClearTimeSeconds = _currentStats.ElapsedSeconds;
                PlayerPrefs.SetFloat(PrefKeyBestTime, _bestClearTimeSeconds);
                changed = true;
            }

            if (changed)
            {
                PlayerPrefs.Save();
            }
        }

        private static void SaveSettings(in UserSettingsData settings)
        {
            PlayerPrefs.SetString(PrefKeySettings, JsonUtility.ToJson(settings));
            PlayerPrefs.SetInt(PrefKeyLanguage, (int)settings.Language);
            PlayerPrefs.SetInt(PrefKeyAutoReload, settings.AutoReload ? 1 : 0);
            PlayerPrefs.SetInt(PrefKeyReticleV2, (int)settings.ReticleColor);
            PlayerPrefs.Save();
        }

        private static void SaveLoadout(in LoadoutSelection loadout)
        {
            PlayerPrefs.SetString(PrefKeyLoadout, JsonUtility.ToJson(loadout));
            PlayerPrefs.SetInt(PrefKeyReticleV2, (int)loadout.ReticleColor);
            PlayerPrefs.Save();
        }

        private static UserSettingsData SanitizeSettings(UserSettingsData s)
        {
            s.MouseSensitivity = Mathf.Clamp(s.MouseSensitivity <= 0.01f ? 1.0f : s.MouseSensitivity, 0.15f, 5.0f);
            s.AdsSensitivityMultiplier = Mathf.Clamp(s.AdsSensitivityMultiplier <= 0.01f ? 0.65f : s.AdsSensitivityMultiplier, 0.2f, 1.25f);
            s.FieldOfView = Mathf.Clamp(s.FieldOfView < 50f ? 78f : s.FieldOfView, 70f, 100f);
            s.MasterVolume = Mathf.Clamp01(s.MasterVolume);
            s.SfxVolume = Mathf.Clamp01(s.SfxVolume);
            s.MusicVolume = Mathf.Clamp01(s.MusicVolume);
            s.Language = s.Language == GameLanguage.EnUs ? GameLanguage.EnUs : GameLanguage.ZhCn;
            return s;
        }

        private static LoadoutSelection SanitizeLoadout(LoadoutSelection l)
        {
            if (l.PrimaryWeapon != WeaponId.M4A1
                && l.PrimaryWeapon != WeaponId.MP7
                && l.PrimaryWeapon != WeaponId.M870
                && l.PrimaryWeapon != WeaponId.KR76
                && l.PrimaryWeapon != WeaponId.MG55
                && l.PrimaryWeapon != WeaponId.SR7)
            {
                l.PrimaryWeapon = WeaponId.M4A1;
            }
            if (l.SecondaryWeapon == WeaponId.None)
            {
                l.SecondaryWeapon = WeaponId.M1911;
            }
            if (l.StartingFrags <= 0)
            {
                l.StartingFrags = 2;
            }
            return l;
        }
    }
}

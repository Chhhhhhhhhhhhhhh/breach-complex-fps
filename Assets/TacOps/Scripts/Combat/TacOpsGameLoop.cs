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
using TacOps.Core;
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
        private const string PrefKeyToggleAds = "TacOps_ToggleAds_v1";
        private const string PrefKeyToggleCrouch = "TacOps_ToggleCrouch_v1";
        private const string PrefKeyToggleLean = "TacOps_ToggleLean_v1";
        private const string PrefKeyShortRmbTacStance = "TacOps_ShortRmbTacStance_v1";
        private const string PrefKeyShowDamageNumbers = "TacOps_ShowDamageNumbers_v1";
        private const string PrefKeyShowRadialReloadArc = "TacOps_ShowRadialReloadArc_v1";
        private const string PrefKeyCrosshairStyle = "TacOps_CrosshairStyle_v1";
        private const string PrefKeyCrosshairThickness = "TacOps_CrosshairThickness_v1";
        private const string PrefKeyCrosshairOpacity = "TacOps_CrosshairOpacity_v1";
        private const string PrefKeyAmbienceVolume = "TacOps_AmbienceVolume_v1";
        private const string PrefKeyLegacyAmbienceVol = "TacOps_AmbienceVol_v1";
        private const string PrefKeyGraphicsQuality = TacOpsGraphicsSettings.PrefKeyGraphicsQuality;
        private const string PrefKeyTargetFpsLimit = TacOpsGraphicsSettings.PrefKeyTargetFpsLimit;
        private const string PrefKeyLoadout = "TacOps_Loadout_v1";
        private const string PrefKeyBestScore = "TacOps_BestScore_v1";
        private const string PrefKeyBestTime = "TacOps_BestClearTime_v1";
        private const string PrefKeyLegacyShellScore = "TacOps_BestScore";
        private const string PrefKeyLegacyShellGrade = "TacOps_BestGrade";
        private const string PrefKeyLegacyShellTime = "TacOps_BestTime";
        private const string PrefKeyLegacyShellWave = "TacOps_BestWave";
        private const string PrefKeyLegacyWaveBestRetired = "TacOps_LegacyWaveBestRetired_v2";
        private const string PrefPrefixFfaBestAtomic = "TacOps_FfaBestAtomic_v3_";
        private const string PrefPrefixFfaBestScore = "TacOps_FfaBestScore_v2_";
        private const string PrefPrefixFfaBestKills = "TacOps_FfaBestKills_v2_";
        private const string PrefPrefixFfaBestTime = "TacOps_FfaBestTime_v2_";
        private const string PrefPrefixFfaBestRank = "TacOps_FfaBestRank_v2_";
        private const string PrefPrefixFfaBestGrade = "TacOps_FfaBestGrade_v2_";
        private const string PrefPrefixFfaHasWinTime = "TacOps_FfaHasWinTime_v2_";

        // Cross-reload flags so Redeploy drops cleanly straight into Playing Wave 1 without bouncing through Title.
        private static bool s_StartDirectlyIntoMatch;
        private static bool s_HasPendingLoadout;
        private static LoadoutSelection s_PendingLoadout;
        // Preserves the player's FFA Economy/Full-Arsenal choice while Killhouse Clear enforces Full Kit Deploy.
        private static bool s_HasSavedFfaWeaponMode;
        private static WeaponProgressionMode s_SavedFfaWeaponMode = TacOpsMatchSettings.DefaultWeaponMode;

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
        private int _bestKills;
        private int _bestRank;
        private string _bestGrade = "--";
        private float _bestClearTimeSeconds;
        private float _orbitAngleDeg = 28f;
        private float _nextRadarBroadcastTime;
        private float _nextStatsBroadcastTime;
        private float _nextFfaHudBroadcastTime;
        private int _lastPauseToggleFrame = -10;
        private bool _isReloadingScene;
        public EncoreCircuit Circuit { get; private set; }
        private TacOpsShellController _shell;

        private bool ModalConsumesEscape()
        {
            if (!_shell) _shell = FindAnyObjectByType<TacOpsShellController>();
            return _shell && _shell.BlocksPause;
        }

#if UNITY_STANDALONE && !UNITY_EDITOR
        private void OnApplicationFocus(bool focused)
        {
            if (!LanRoom.InRound && !focused && _currentState == GameState.Playing && !_isReloadingScene && !IsArmoryPaused)
                PauseGame();
        }
#endif
        private bool _hasCompletedFfaMatch;
        private FfaMatchCompletedEvent _lastFfaMatchResult;
        private int _cachedPlayerRank = 1;
        private int _cachedTotalParticipants = 1;
        private int _cachedLeaderKills;
        private string _cachedLeaderCallsign = "OPERATOR";

        // Continuous FFA & Killhouse Tactical Clear runtime state
        private TacOpsArmoryShop _armoryShop;
        private TacOpsKillhouseClearDirector _killhouseClearDirector;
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
        private bool _hasCompletedClearRun;
        private KillhouseClearCompletedEvent _lastClearRunResult;
        private float _lastCombatActivityTime = -99f;
        private MusicState _activeMusicState = MusicState.Menu;
        private bool _isSyncingGameModeWeaponMode;

        private InputAction _uiCancelAction;
        private readonly List<RadarBlip> _radarBlipsBuffer = new List<RadarBlip>(32);
        private readonly List<FfaStandingEntry> _leaderboardScratch = new List<FfaStandingEntry>(20);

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
        public GameModeType CurrentGameMode => TacOpsMatchSettings.GameMode;
        public bool IsArmoryPaused => _armoryShop != null && _armoryShop.IsShopOpen;
        public TacOpsKillhouseClearDirector KillhouseClearDirector => _killhouseClearDirector;
        public bool HasCompletedClearRun => _hasCompletedClearRun;
        public KillhouseClearCompletedEvent LastClearRunResult => _lastClearRunResult;
        public KillhouseClearBest CurrentMapKillhouseClearBest => GetKillhouseClearBest(CurrentMapSceneName);
        public int BestScore => _bestScore;
        public int BestKills => _bestKills;
        public int BestRank => _bestRank;
        public string BestGrade => _bestGrade;
        public float BestClearTimeSeconds => _bestClearTimeSeconds;

        public void SetGameMode(GameModeType mode)
        {
            TacOpsMatchSettings.SetGameMode(mode);
            SyncWeaponModeForActiveGameMode();
        }

        public static KillhouseClearBest GetKillhouseClearBest(string sceneName)
        {
            return TacOpsKillhouseClearDirector.LoadPersonalBest(sceneName);
        }
        public int PlayerRank
        {
            get
            {
                RefreshStandingsCache();
                return _cachedPlayerRank;
            }
        }
        public int TotalParticipants
        {
            get
            {
                RefreshStandingsCache();
                return _cachedTotalParticipants;
            }
        }
        public float MatchTimeRemainingSeconds
        {
            get
            {
                int limit = TacOpsMatchSettings.FfaTimeLimitSeconds;
                return limit <= 0 ? -1f : Mathf.Max(0f, limit - _currentStats.ElapsedSeconds);
            }
        }
        public bool HasCompletedFfaMatch => _hasCompletedFfaMatch;
        public FfaMatchCompletedEvent LastFfaMatchResult => _lastFfaMatchResult;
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
            s_HasSavedFfaWeaponMode = false;
            s_SavedFfaWeaponMode = TacOpsMatchSettings.DefaultWeaponMode;
        }

        private void Awake()
        {
            Instance = this;
            TacOpsMatchSettings.InRange = false;

            // Ensure Time.timeScale is always healthy at scene boot.
            Time.timeScale = 1f;

            // Keep Killhouse Clear mode synchronized with Full Arsenal before weapon initialization runs.
            SyncWeaponModeForActiveGameMode();

            TacOpsServices.Register<IGameLoopController>(this);
            EnsureArmoryShopComponent();
            EnsureKillhouseClearDirectorComponent();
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
            TacOpsEvents.OnWeaponAttachmentsChanged += HandleWeaponAttachmentsChanged;
            TacOpsEvents.OnHostileShotFired += HandleHostileShotActivity;
            TacOpsMatchSettings.OnMatchSettingsChanged += HandleMatchSettingsChanged;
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
            TacOpsEvents.OnWeaponAttachmentsChanged -= HandleWeaponAttachmentsChanged;
            TacOpsEvents.OnHostileShotFired -= HandleHostileShotActivity;
            TacOpsMatchSettings.OnMatchSettingsChanged -= HandleMatchSettingsChanged;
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
            gameObject.AddComponent<EncoreAtmosphere>();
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
                if (TacOpsMatchSettings.IsCircuit)
                {
                    if (Circuit) _currentStats.ElapsedSeconds = Circuit.Elapsed;
                    return;
                }
            if (LanRoom.Playing) _currentStats.ElapsedSeconds = LanRoom.Current.Elapsed;
            else _currentStats.ElapsedSeconds += Time.deltaTime;
                UpdateDynamicCombatMusicState();

                if (!LanRoom.InRound && !TacOpsMatchSettings.IsKillhouseClearMode)
                {
                    int timeLimitSec = TacOpsMatchSettings.FfaTimeLimitSeconds;
                    if (!_hasCompletedFfaMatch && timeLimitSec > 0 && _currentStats.ElapsedSeconds >= timeLimitSec)
                    {
                        CompleteFfaMatch(FfaMatchEndReason.TimeLimitExpired);
                        return;
                    }
                }

                if (_isPlayerRespawning)
                {
                    // Use unscaledDeltaTime while Playing so death slow-mo never delays the 3.0s respawn clock or floor-thud audio sync,
                    // while pausing (_currentState == GameState.Paused) cleanly freezes the countdown.
                    _playerRespawnRemaining = Mathf.Max(0f, _playerRespawnRemaining - Time.unscaledDeltaTime);
                    if (!LanRoom.Playing && _playerRespawnRemaining <= 0.001f)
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
            RefreshStandingsCache();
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
                HasChigurh = _weaponController != null && _weaponController.HasChigurh,
                HasOryx = _weaponController != null && _weaponController.HasOryx,
                HasSr7 = _weaponController != null && _weaponController.HasSr7,
                OwnedWeaponMask = _weaponController != null ? _weaponController.GetOwnedWeaponMask() : (1 << (int)WeaponId.M1911),
                WeaponMode = TacOpsMatchSettings.IsKillhouseClearMode
                    ? WeaponProgressionMode.FullArsenalUnlocked
                    : TacOpsMatchSettings.WeaponMode,
                KillerName = _isPlayerRespawning ? _activeDeathEvent.KillerName : string.Empty,
                KillerWorldPosition = _isPlayerRespawning ? _activeDeathEvent.KillerWorldPosition : Vector3.zero,
                HasKillerPosition = _isPlayerRespawning && _activeDeathEvent.HasKillerPosition,
                LethalHitDirection = _isPlayerRespawning ? _activeDeathEvent.LethalHitDirection : Vector3.zero,
                KilledByHeadshot = _isPlayerRespawning && _activeDeathEvent.KilledByHeadshot,
                PlayerRank = _cachedPlayerRank,
                TotalParticipants = _cachedTotalParticipants,
                LeaderKills = _cachedLeaderKills,
                LeaderCallsign = _cachedLeaderCallsign,
                KillTarget = TacOpsMatchSettings.FfaKillTarget,
                TimeLimitSeconds = TacOpsMatchSettings.FfaTimeLimitSeconds,
                MatchTimeRemainingSeconds = MatchTimeRemainingSeconds
            };
        }

        /// <summary>
        /// Populates <paramref name="output"/> with the live FFA standings sorted by
        /// Kills desc -> Score desc -> Deaths asc -> IsPlayer desc -> SlotId asc, assigning 1-based Rank.
        /// Zero-GC when caller reuses its List buffer.
        /// </summary>
        public int GetFfaLeaderboard(List<FfaStandingEntry> output)
        {
            if (output == null)
            {
                return 0;
            }

            ResolvePlayerModulesIfNeeded();
            output.Clear();

            WeaponId playerWeapon = _weaponController != null && _weaponController.ActiveWeaponId != WeaponId.None
                ? _weaponController.ActiveWeaponId
                : WeaponId.M1911;
            bool playerAlive = !_isPlayerRespawning && (_playerMotor == null || _playerMotor.IsAlive);

            if (LanRoom.InRound) LanRoom.Current.AppendStandings(output);
            else
            {
                output.Add(new FfaStandingEntry
                {
                    SlotId = 0,
                    Callsign = "OPERATOR",
                    IsPlayer = true,
                    IsAlive = playerAlive,
                    Role = EnemyRole.Commander,
                    CurrentWeaponId = playerWeapon,
                    Kills = _ffaKills,
                    Deaths = _ffaDeaths,
                    Score = _currentStats.Score,
                    Rank = 1
                });

                if (waveDirector != null)
                {
                    waveDirector.CopyBotStandings(output);
                }
            }

            // Deterministic zero-GC insertion sort
            for (int i = 1; i < output.Count; i++)
            {
                FfaStandingEntry key = output[i];
                int j = i - 1;
                while (j >= 0 && CompareStandingEntries(output[j], key) > 0)
                {
                    output[j + 1] = output[j];
                    j--;
                }
                output[j + 1] = key;
            }

            int pRank = 1;
            for (int i = 0; i < output.Count; i++)
            {
                FfaStandingEntry row = output[i];
                row.Rank = i + 1;
                output[i] = row;
                if (row.IsPlayer)
                {
                    pRank = row.Rank;
                }
            }

            _cachedPlayerRank = pRank;
            _cachedTotalParticipants = Mathf.Max(1, output.Count);
            if (output.Count > 0)
            {
                _cachedLeaderKills = output[0].Kills;
                _cachedLeaderCallsign = output[0].Callsign ?? "OPERATOR";
            }
            else
            {
                _cachedLeaderKills = 0;
                _cachedLeaderCallsign = "OPERATOR";
            }

            return output.Count;
        }

        private void RefreshStandingsCache()
        {
            GetFfaLeaderboard(_leaderboardScratch);
        }

        private static int CompareStandingEntries(in FfaStandingEntry a, in FfaStandingEntry b)
        {
            if (a.Kills != b.Kills) return b.Kills.CompareTo(a.Kills);
            if (a.Score != b.Score) return b.Score.CompareTo(a.Score);
            if (a.Deaths != b.Deaths) return a.Deaths.CompareTo(b.Deaths);
            if (LanRoom.InRound) return string.CompareOrdinal(a.Callsign,b.Callsign);
            if (a.IsPlayer != b.IsPlayer) return a.IsPlayer ? -1 : 1;
            return a.SlotId.CompareTo(b.SlotId);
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

        private void EnsureKillhouseClearDirectorComponent()
        {
            if (_killhouseClearDirector == null)
            {
                _killhouseClearDirector = GetComponent<TacOpsKillhouseClearDirector>();
                if (_killhouseClearDirector == null)
                {
                    _killhouseClearDirector = FindAnyObjectByType<TacOpsKillhouseClearDirector>();
                }
            }
            if (_killhouseClearDirector == null)
            {
                _killhouseClearDirector = gameObject.AddComponent<TacOpsKillhouseClearDirector>();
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
            if (_currentSettings.ReticleColor != _activeLoadout.ReticleColor)
            {
                _currentSettings.ReticleColor = _activeLoadout.ReticleColor;
                SaveSettings(_currentSettings);
            }
            TacOpsEvents.RaiseLoadoutChanged(in _activeLoadout);
        }

        public void ApplySettings(in UserSettingsData settings)
        {
            int prevDisplayMode = _currentSettings.DisplayMode;
            int prevResW = _currentSettings.ResolutionWidth;
            int prevResH = _currentSettings.ResolutionHeight;

            _currentSettings = SanitizeSettings(settings);
            SaveSettings(_currentSettings);
            if (_activeLoadout.ReticleColor != _currentSettings.ReticleColor)
            {
                _activeLoadout.ReticleColor = _currentSettings.ReticleColor;
                SaveLoadout(_activeLoadout);
            }
            TacOpsGraphicsSettings.Apply(_currentSettings.GraphicsQuality, _currentSettings.TargetFpsLimit);
            if (prevDisplayMode != _currentSettings.DisplayMode
                || prevResW != _currentSettings.ResolutionWidth
                || prevResH != _currentSettings.ResolutionHeight)
            {
                TacOpsGraphicsSettings.ApplyDisplay(
                    _currentSettings.DisplayMode,
                    _currentSettings.ResolutionWidth,
                    _currentSettings.ResolutionHeight);
            }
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
            // Freeze the chosen knife for the entire match, including respawns.
            MatchKnife.Lock(KnifeSelection.SelectedKarambit);
            TacOpsMatchSettings.InRange = TacOpsMapCatalog.IsRange(CurrentMapSceneName);
            GetComponent<EncoreAtmosphere>()?.BeginMatch();
            Time.timeScale = 1f;
            ResetMatchStatsStruct();
            _ffaKills = 0;
            _ffaDeaths = 0;
            _isPlayerRespawning = false;
            _playerRespawnRemaining = 0f;
            _activeDeathEvent = default;
            _hasCompletedFfaMatch = false;
            _lastFfaMatchResult = default;
            _hasCompletedClearRun = false;
            _lastClearRunResult = default;
            _lastCombatActivityTime = -99f;
            _cachedPlayerRank = 1;
            _cachedTotalParticipants = 1 + TacOpsMatchSettings.BotCount;
            _cachedLeaderKills = 0;
            _cachedLeaderCallsign = "OPERATOR";

            bool isClearMode = TacOpsMatchSettings.IsKillhouseClearMode;
            SyncWeaponModeForActiveGameMode();
            _currentStats.Mode = TacOpsMatchSettings.GameMode;

            EnsureArmoryShopComponent();
            EnsureKillhouseClearDirectorComponent();
            ResolvePlayerModulesIfNeeded();
            TacOpsWeaponPickup.ClearAllPickups();
            _armoryShop?.ResetForMatch();
            _cameraRig?.ResetFromDeath(immediatePostProcessClear: true);
            _weaponRig?.SetDeadState(false, playEquipAnim: false);
            ResolveAudioManager()?.SetPlayerDeadMuffle(false);

            if (waveDirector != null)
            {
                waveDirector.StopCampaignAndCleanup();
                if (playerSpawnPoint != null)
                {
                    waveDirector.SetPlayerSpawnPoint(playerSpawnPoint);
                }
            }
            _killhouseClearDirector?.StopAndCleanup();

            if (_playerMotor != null)
            {
                Vector3 spawnPos = playerSpawnPoint != null ? playerSpawnPoint.position : _playerMotor.transform.position;
                Quaternion spawnRot = playerSpawnPoint != null ? playerSpawnPoint.rotation : _playerMotor.transform.rotation;
                if (TacOpsMatchSettings.IsCircuit)
                    spawnRot = EncoreCircuit.InitialHeading(CurrentMapSceneName,spawnPos,spawnRot);
                if (LanRoom.Playing) { spawnPos=LanRoom.Current.LocalSpawn; spawnRot=LanRoom.Current.LocalFacing; }
                _playerMotor.ResetForMatch(spawnPos, spawnRot);
            }
            else if (_playerHealth != null)
            {
                _playerHealth.ResetForMatch();
            }

            if (isClearMode && _playerHealth != null)
            {
                // Full Kit Deploy in Killhouse Tactical Clear: body armor + ballistic helmet ready for CQB breaching.
                _playerHealth.TryGrantBodyArmor(TacOpsPlayerHealth.HeavyBodyArmorTarget);
                _playerHealth.TryGrantHelmetArmor(TacOpsPlayerHealth.HelmetArmorTarget);
            }

            TacOpsServices.Audio?.SetPaused(false);
            TacOpsServices.Audio?.SetLowHealthFactor(0f);
            TacOpsServices.Audio?.SetCombatIntensity(0.45f);
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiDeploy, 1.0f);

            // Re-broadcast active loadout & settings right before combat begins.
            // In KillhouseClear mode, SyncWeaponModeForActiveGameMode() has already enabled FullArsenalUnlocked
            // so ResetForMatch, HandleLoadoutChanged, and HandleGameStateChanged all populate custom Primary +
            // Secondary + Sidearm with exact user attachments instead of reverting to Economy pistol-only.
            _weaponController?.ResetForMatch(in _activeLoadout);
            TacOpsEvents.RaiseLoadoutChanged(in _activeLoadout);
            TacOpsEvents.RaiseSettingsChanged(in _currentSettings);

            ApplyStateTransition(GameState.Playing, forceBroadcast: true);

            // Belt-and-suspenders guard: never allow Killhouse Clear to start stuck on a starter sidearm.
            if (isClearMode
                && _weaponController != null
                && (_weaponController.ActiveWeaponId == WeaponId.None || LoadoutSlotRules.IsPistolWeapon(_weaponController.ActiveWeaponId)))
            {
                _weaponController.UnlockAllArsenalWeapons(equipPrimaryIfStarter: true);
            }

            TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
            _playerHealth?.PublishSnapshot();
            BroadcastFfaHudNow();

            if (TacOpsMatchSettings.InRange)
            {
                var range = GetComponent<FiringRange>();
                if (!range) range = gameObject.AddComponent<FiringRange>();
                range.Begin();
            }
            else if (TacOpsMatchSettings.IsCircuit)
            {
                if (Circuit) Destroy(Circuit);
                Circuit = gameObject.AddComponent<EncoreCircuit>();
                Circuit.Begin(playerRoot, FinishCircuit);
            }
            else if (isClearMode)
            {
                _killhouseClearDirector.StartClearRun(waveDirector, squadCoordinator, playerRoot, HandleKillhouseClearCompleted);
            }
            else if (waveDirector != null)
            {
                if (!LanRoom.Playing || (LanRoom.Current.Host && LanRoom.Current.Bots>0)) waveDirector.StartCampaign();
            }
        }

        private void FinishCircuit(float time)
        {
            _currentStats.ElapsedSeconds = time;
            _currentStats.Victory = true;
            _currentStats.Mode = GameModeType.Circuit;
            TacOpsServices.Audio?.PlayMusicStinger(MusicState.Victory,.84f);
            ApplyStateTransition(GameState.Victory, forceBroadcast: false);
        }

        public void PauseGame()
        {
            if (LanRoom.Playing) { LanRoom.Current.ToggleMenu(); return; }
            if (Application.isFocused && ModalConsumesEscape()) return;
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
            if (ModalConsumesEscape()) return;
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
            if (LanRoom.InRound) { LanRoom.Current.Leave(); return; }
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
            if (LanRoom.InRound) { LanRoom.Current.Leave(); return; }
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

            // Resolve removed maps in old profiles to the first playable map.
            string targetScene = TacOpsMapCatalog.ResolveLoadableSceneName(sceneName);
            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                if (startDirectlyIntoMatch)
                {
                    StartMatch();
                }
                return;
            }

            bool usedFallback = !string.Equals(targetScene, sceneName, StringComparison.OrdinalIgnoreCase);
            if (usedFallback && string.Equals(targetScene, SceneManager.GetActiveScene().name, StringComparison.OrdinalIgnoreCase))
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
            _killhouseClearDirector?.StopAndCleanup();
            TacOpsEnemyRagdoll.PurgeAllActiveRagdolls();
            TacOpsWeaponPickup.ClearAllPickups();
            TacOpsDebrisPool.ResetAll();
            TacOpsSmokeVolumeRegistry.ResetAll();

            TacOpsEvents.ResetAll();
            TacOpsServices.ResetAll();

            SceneManager.LoadScene(targetScene, LoadSceneMode.Single);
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
                        KillerSlotId = nearestBot.BotSlotId,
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
                        KillerSlotId = -1,
                        KillerWorldPosition = Vector3.zero,
                        HasKillerPosition = false,
                        LethalHitDirection = playerRoot != null ? -playerRoot.forward : Vector3.back,
                        KilledByHeadshot = false,
                        KilledByExplosion = false,
                        KillerWeaponId = WeaponId.None
                    };
                }
            }

            if (resolvedDeath.KillerSlotId <= 0 && killerTransform != null)
            {
                TacOpsEnemyAI killerAi = killerTransform.GetComponent<TacOpsEnemyAI>()
                    ?? killerTransform.GetComponentInParent<TacOpsEnemyAI>();
                if (killerAi != null)
                {
                    resolvedDeath.KillerSlotId = killerAi.BotSlotId;
                }
            }

            Time.timeScale = 1f;
            _ffaDeaths++;
            _currentStats.Deaths = _ffaDeaths;
            _currentStats.CurrentStreak = 0;

            // Killhouse Tactical Clear mode: player death cleanly aborts the timed clear for immediate retry!
            if (TacOpsMatchSettings.IsKillhouseClearMode && _killhouseClearDirector != null && !_hasCompletedClearRun)
            {
                _hasCompletedClearRun = true;
                _weaponRig?.SetDeadState(true);
                _cameraRig?.TriggerDeathFall(
                    resolvedDeath.LethalHitDirection,
                    resolvedDeath.KillerWorldPosition,
                    resolvedDeath.HasKillerPosition,
                    killerTransform);

                KillhouseClearCompletedEvent abortEvt = _killhouseClearDirector.AbortRunOnPlayerDeath(in _currentStats);
                _lastClearRunResult = abortEvt;
                _currentStats = abortEvt.PlayerStats;

                SetMusicStateSafe(MusicState.Defeat);
                TacOpsServices.Audio?.PlayMusicStinger(MusicState.Defeat, 0.90f);
                TacOpsServices.Audio?.PlayUI(SoundEventId.DefeatSting, 0.85f);

                TacOpsEvents.RaisePlayerDeathDetailed(in resolvedDeath);
                TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
                TacOpsEvents.RaiseKillhouseClearCompleted(in abortEvt);
                ApplyStateTransition(GameState.Defeat, forceBroadcast: true);
                return;
            }

            int killerBotKills = !LanRoom.Playing && waveDirector != null
                ? waveDirector.RecordBotKilledPlayer(
                    resolvedDeath.KillerSlotId,
                    resolvedDeath.KillerName,
                    resolvedDeath.KilledByHeadshot,
                    resolvedDeath.KilledByExplosion)
                : 0;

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

            int killTarget = TacOpsMatchSettings.FfaKillTarget;
            if (!_hasCompletedFfaMatch && killTarget > 0 && killerBotKills >= killTarget)
            {
                CompleteFfaMatch(FfaMatchEndReason.KillTargetReached);
            }
        }

        internal void LanRespawn() => CompletePlayerRespawn();
        internal void LanFinish(FfaMatchEndReason reason) => CompleteFfaMatch(reason);
        internal void LanScore(int kills, int deaths, bool headshot)
        {
            if (kills > _ffaKills)
            {
                _currentStats.CurrentStreak++;
                _currentStats.BestStreak = Mathf.Max(_currentStats.BestStreak, _currentStats.CurrentStreak);
                if (headshot) _currentStats.Headshots++;
            }
            _ffaKills = _currentStats.Kills = kills;
            _ffaDeaths = _currentStats.Deaths = deaths;
            _currentStats.Score = kills * 250;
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
            if (LanRoom.Playing) { safePos=LanRoom.Current.LocalSpawn; safeRot=LanRoom.Current.LocalFacing; }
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
            // Continuous Free-For-All brawl ends strictly via FfaKillTarget or FfaTimeLimitSeconds.
        }

        private void HandleKillhouseClearCompleted(KillhouseClearCompletedEvent completedEvent)
        {
            if (_hasCompletedClearRun || _currentState != GameState.Playing)
            {
                return;
            }

            _hasCompletedClearRun = true;
            _lastClearRunResult = completedEvent;
            _isPlayerRespawning = false;
            _playerRespawnRemaining = 0f;
            Time.timeScale = 1f;

            if (_armoryShop != null && _armoryShop.IsShopOpen)
            {
                _armoryShop.CloseShop();
            }

            ResolveAudioManager()?.SetPlayerDeadMuffle(false);
            TacOpsServices.Audio?.SetLowHealthFactor(0f);
            TacOpsServices.Audio?.SetCombatIntensity(0.15f);

            _currentStats = completedEvent.PlayerStats;
            _currentStats.Mode = GameModeType.KillhouseClear;
            _currentStats.Victory = completedEvent.Completed;
            _currentStats.IsDraw = false;

            MusicState stingerState = completedEvent.Completed ? MusicState.Victory : MusicState.Defeat;
            SetMusicStateSafe(stingerState);
            TacOpsServices.Audio?.PlayMusicStinger(stingerState, 0.95f);
            TacOpsServices.Audio?.PlayUI(completedEvent.Completed ? SoundEventId.VictorySting : SoundEventId.DefeatSting, 0.90f);

            TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
            TacOpsEvents.RaiseKillhouseClearCompleted(in completedEvent);
            ApplyStateTransition(completedEvent.Completed ? GameState.Victory : GameState.Defeat, forceBroadcast: true);
        }

        private void CompleteFfaMatch(FfaMatchEndReason reason)
        {
            if (_hasCompletedFfaMatch || _currentState != GameState.Playing)
            {
                return;
            }

            _hasCompletedFfaMatch = true;
            _isPlayerRespawning = false;
            _playerRespawnRemaining = 0f;
            Time.timeScale = 1f;

            if (_armoryShop != null && _armoryShop.IsShopOpen)
            {
                _armoryShop.CloseShop();
            }

            ResolveAudioManager()?.SetPlayerDeadMuffle(false);
            TacOpsServices.Audio?.SetLowHealthFactor(0f);
            TacOpsServices.Audio?.SetCombatIntensity(0.15f);

            waveDirector?.HaltSpawnsForMatchEnd();

            GetFfaLeaderboard(_leaderboardScratch);
            int total = Mathf.Max(1, _leaderboardScratch.Count);
            int playerRank = Mathf.Clamp(_cachedPlayerRank, 1, total);
            FfaStandingEntry winner = _leaderboardScratch.Count > 0
                ? _leaderboardScratch[0]
                : new FfaStandingEntry { Callsign = "OPERATOR", Kills = _ffaKills, Score = _currentStats.Score, IsPlayer = true, Rank = 1 };

            // Root-fix 0-0 / tied-top tiebreaker: NEVER crown a 0-kill player Champion!
            bool zeroKillsAtTop = winner.Kills <= 0;
            bool tiedAtTop = _leaderboardScratch.Count >= 2
                && _leaderboardScratch[0].Kills == _leaderboardScratch[1].Kills
                && _leaderboardScratch[0].Score == _leaderboardScratch[1].Score;
            bool isDraw = zeroKillsAtTop || (reason == FfaMatchEndReason.TimeLimitExpired && tiedAtTop);
            bool playerWon = !isDraw && playerRank == 1 && winner.IsPlayer && winner.Kills > 0;
            if (LanRoom.Teams)
            {
                var room = LanRoom.Current;
                playerWon = room.PlayersScore > room.BotsScore;
                isDraw = room.PlayersScore == room.BotsScore;
                winner.Callsign = playerWon ? "P1–P" + room.Count : "AI";
                winner.Kills = Mathf.Max(room.PlayersScore, room.BotsScore);
                winner.Score = winner.Kills * 250;
            }

            _currentStats.Mode = GameModeType.FreeForAll;
            _currentStats.Deaths = _ffaDeaths;
            _currentStats.FinalRank = playerRank;
            _currentStats.TotalParticipants = total;
            _currentStats.EndReason = reason;
            _currentStats.IsDraw = isDraw;
            _currentStats.Victory = playerWon;

            string grade = zeroKillsAtTop
                ? "D"
                : ComputeFfaRatingGrade(in _currentStats, playerRank, total, playerWon);

            bool isNewBest = !LanRoom.InRound && TryRecordAtomicFfaPersonalBest(playerWon, playerRank, total, grade);

            _lastFfaMatchResult = new FfaMatchCompletedEvent
            {
                EndReason = reason,
                PlayerWon = playerWon,
                IsDraw = isDraw,
                PlayerRank = playerRank,
                TotalParticipants = total,
                WinnerCallsign = winner.Callsign ?? "OPERATOR",
                WinnerKills = winner.Kills,
                WinnerScore = winner.Score,
                KillTarget = TacOpsMatchSettings.FfaKillTarget,
                TimeLimitSeconds = TacOpsMatchSettings.FfaTimeLimitSeconds,
                ElapsedSeconds = _currentStats.ElapsedSeconds,
                RatingGrade = grade,
                IsNewBestScore = isNewBest,
                PlayerStats = _currentStats
            };

            if (playerWon)
            {
                SetMusicStateSafe(MusicState.Victory);
                TacOpsServices.Audio?.PlayMusicStinger(MusicState.Victory, 0.95f);
                TacOpsServices.Audio?.PlayUI(SoundEventId.VictorySting, 0.90f);
            }
            else if (isDraw)
            {
                SetMusicStateSafe(MusicState.Menu);
                TacOpsServices.Audio?.PlayUI(SoundEventId.DrawSting, 0.90f);
            }
            else
            {
                SetMusicStateSafe(MusicState.Defeat);
                TacOpsServices.Audio?.PlayMusicStinger(MusicState.Defeat, 0.90f);
                TacOpsServices.Audio?.PlayUI(SoundEventId.DefeatSting, 0.90f);
            }

            TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
            BroadcastFfaHudNow();
            TacOpsEvents.RaiseFfaMatchCompleted(in _lastFfaMatchResult);

            ApplyStateTransition(playerWon ? GameState.Victory : GameState.Defeat, forceBroadcast: true);
        }

        // =========================================================================
        // State Transition, Camera Stack & Cursor Control
        // =========================================================================

        private void ApplyStateTransition(GameState nextState, bool forceBroadcast)
        {
            if (nextState == GameState.Title) TacOpsMatchSettings.InRange = false;
            GameState previous = _currentState;
            if (!forceBroadcast && previous == nextState)
            {
                return;
            }

            _currentState = nextState;

            // 1. Safe Time.timeScale control (preserving single-player Armory pause cleanly)
            bool shopOpen = _armoryShop != null && _armoryShop.IsShopOpen;
            Time.timeScale = (nextState == GameState.Paused || (nextState == GameState.Playing && shopOpen)) ? 0f : 1f;

            // 2. Audio pause bus & dynamic MusicState control
            TacOpsServices.Audio?.SetPaused(nextState == GameState.Paused || (nextState == GameState.Playing && shopOpen));
            if (nextState == GameState.Title || nextState == GameState.Loadout)
            {
                SetMusicStateSafe(MusicState.Menu);
            }
            else if (nextState == GameState.Playing && previous != GameState.Paused)
            {
                SetMusicStateSafe(MusicState.Tension);
            }

            // 3. Cursor lock & visibility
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
                    if (TacOpsMatchSettings.IsCircuit) viewmodelCamera.cullingMask = 0;
                    viewmodelCamera.enabled = !TacOpsMatchSettings.IsCircuit;
                }
            }
            RefreshCameraGrade();
        }

        // URP post effects operate on the entire color buffer accumulated so far.
        // Grade the composite once, before the HUD. Orbit/hidden weapons use the base camera.
        internal void RefreshCameraGrade()
        {
            if (!mainCamera) mainCamera = Camera.main;
            if (!mainCamera) return;
            var world = mainCamera.GetUniversalAdditionalCameraData();
            bool stacked = viewmodelCamera && viewmodelCamera.isActiveAndEnabled &&
                world.cameraStack != null && world.cameraStack.Contains(viewmodelCamera);
            world.renderPostProcessing = !stacked;
            if (stacked)
            {
                var hands = viewmodelCamera.GetUniversalAdditionalCameraData();
                hands.renderPostProcessing = true;
                // At 4x native MSAA, a second full-screen edge search blurs
                // texture detail, iron sights and already resolved railings.
                var pipeline = UniversalRenderPipeline.asset;
                bool multisampled = pipeline && pipeline.msaaSampleCount >= 4 &&
                    mainCamera.allowMSAA && pipeline.renderScale >= 1f &&
                    SystemInfo.supportsMultisampledTextures != 0;
                hands.antialiasing = multisampled ? AntialiasingMode.None :
                    AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                hands.antialiasingQuality = AntialiasingQuality.High;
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
            _killhouseClearDirector?.StopAndCleanup();
            TacOpsEnemyRagdoll.PurgeAllActiveRagdolls();
            TacOpsWeaponPickup.ClearAllPickups();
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
            _killhouseClearDirector?.StopAndCleanup();

            TacOpsEnemyRagdoll.PurgeAllActiveRagdolls();
            TacOpsWeaponPickup.ClearAllPickups();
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
                TotalWaves = 1,
                Victory = false,
                IsDraw = false,
                Mode = TacOpsMatchSettings.GameMode,
                Deaths = 0,
                FinalRank = 1,
                TotalParticipants = 1 + TacOpsMatchSettings.BotCount,
                EndReason = FfaMatchEndReason.None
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
                || weapon == WeaponId.Oryx || weapon == WeaponId.Chigurh
                || weapon == WeaponId.SR7)
            {
                _currentStats.ShotsFired++;
                _lastCombatActivityTime = Time.time;
            }
        }

        private void HandleHostileShotActivity(Vector3 _)
        {
            if (_currentState == GameState.Playing)
            {
                _lastCombatActivityTime = Time.time;
            }
        }

        private void HandleWeaponAttachmentsChanged(WeaponId weaponId, WeaponAttachmentConfig config)
        {
            _activeLoadout.SetAttachmentsFor(in config);
            SaveLoadout(_activeLoadout);
        }

        private void SetMusicStateSafe(MusicState nextMusic)
        {
            _activeMusicState = nextMusic;
            TacOpsServices.Audio?.SetMusicState(nextMusic);
        }

        private void UpdateDynamicCombatMusicState()
        {
            float sinceCombat = Time.time - _lastCombatActivityTime;
            if (sinceCombat <= 8.5f)
            {
                if (_activeMusicState != MusicState.Combat)
                {
                    SetMusicStateSafe(MusicState.Combat);
                    TacOpsServices.Audio?.SetCombatIntensity(0.85f);
                }
            }
            else if (sinceCombat >= 11.5f)
            {
                if (_activeMusicState != MusicState.Tension)
                {
                    SetMusicStateSafe(MusicState.Tension);
                    TacOpsServices.Audio?.SetCombatIntensity(0.32f);
                }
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

        private void HandleMatchSettingsChanged()
        {
            SyncWeaponModeForActiveGameMode();
        }

        /// <summary>
        /// Ensures Killhouse Clear always runs with Full Arsenal semantics (custom Primary + Secondary + Sidearm
        /// + user attachments + free Armory refills) while preserving and restoring the user's FFA WeaponMode
        /// preference whenever switching back to Free-For-All.
        /// </summary>
        private void SyncWeaponModeForActiveGameMode()
        {
            if (_isSyncingGameModeWeaponMode || TacOpsMatchSettings.InRange)
            {
                return;
            }

            if (TacOpsMatchSettings.IsKillhouseClearMode)
            {
                if (!s_HasSavedFfaWeaponMode)
                {
                    s_SavedFfaWeaponMode = TacOpsMatchSettings.WeaponMode;
                    s_HasSavedFfaWeaponMode = true;
                }

                if (TacOpsMatchSettings.WeaponMode != WeaponProgressionMode.FullArsenalUnlocked)
                {
                    _isSyncingGameModeWeaponMode = true;
                    try
                    {
                        TacOpsMatchSettings.SetWeaponMode(WeaponProgressionMode.FullArsenalUnlocked);
                    }
                    finally
                    {
                        _isSyncingGameModeWeaponMode = false;
                    }
                }
            }
            else if (s_HasSavedFfaWeaponMode)
            {
                WeaponProgressionMode restoreMode = s_SavedFfaWeaponMode;
                s_HasSavedFfaWeaponMode = false;

                if (TacOpsMatchSettings.WeaponMode != restoreMode)
                {
                    _isSyncingGameModeWeaponMode = true;
                    try
                    {
                        TacOpsMatchSettings.SetWeaponMode(restoreMode);
                    }
                    finally
                    {
                        _isSyncingGameModeWeaponMode = false;
                    }
                }
            }
        }

        private void HandlePlayerDamaged(float damage, Vector3 attackerPos, float remainingHealthNormalized)
        {
            if (_currentState != GameState.Playing)
            {
                return;
            }

            _currentStats.DamageTaken += Mathf.Max(0f, damage);
            _lastCombatActivityTime = Time.time;
        }

        private void HandlePlayerDiedEvent()
        {
            NotifyPlayerDied();
        }

        private void HandleEnemyKilled(KillFeedEntry entry)
        {
            if (LanRoom.InRound) return;
            if (_currentState != GameState.Playing || _hasCompletedFfaMatch || _hasCompletedClearRun)
            {
                return;
            }

            _lastCombatActivityTime = Time.time;

            // Killhouse Tactical Clear mode updates player stats cleanly while KillhouseClearDirector handles completion
            if (TacOpsMatchSettings.IsKillhouseClearMode)
            {
                if (entry.ScoreAwarded > 0)
                {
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
                    TacOpsEvents.RaiseMatchStatsUpdated(in _currentStats);
                }
                return;
            }

            int killerBotKills = waveDirector != null
                ? waveDirector.RecordBotKillFromFeed(in entry)
                : 0;

            int killTarget = TacOpsMatchSettings.FfaKillTarget;

            // Bot-vs-Bot kills carry ScoreAwarded == 0 and appear in the kill feed without inflating player Kills/Credits!
            if (entry.ScoreAwarded <= 0)
            {
                if (killTarget > 0 && killerBotKills >= killTarget)
                {
                    CompleteFfaMatch(FfaMatchEndReason.KillTargetReached);
                    return;
                }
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

            if (killTarget > 0 && _ffaKills >= killTarget)
            {
                CompleteFfaMatch(FfaMatchEndReason.KillTargetReached);
                return;
            }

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
            if (ModalConsumesEscape()) return;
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
            bool hasCanonicalSettingsJson = false;
            string settingsJson = string.Empty;

            if (PlayerPrefs.HasKey(PrefKeySettings))
            {
                settingsJson = PlayerPrefs.GetString(PrefKeySettings, string.Empty);
                if (!string.IsNullOrEmpty(settingsJson))
                {
                    try
                    {
                        UserSettingsData parsed = JsonUtility.FromJson<UserSettingsData>(settingsJson);
                        hasCanonicalSettingsJson = true;
                        // Preserve modern defaults when upgrading from pre-overhaul PlayerPrefs JSON
                        if (settingsJson.IndexOf("\"Language\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.Language = GameLanguage.ZhCn;
                        }
                        if (settingsJson.IndexOf("\"AutoReload\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.AutoReload = true;
                        }
                        if (settingsJson.IndexOf("\"ShowDamageNumbers\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.ShowDamageNumbers = true;
                        }
                        if (settingsJson.IndexOf("\"ShowRadialReloadArc\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.ShowRadialReloadArc = true;
                        }
                        if (settingsJson.IndexOf("\"CrosshairStyle\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.CrosshairStyle = UserSettingsData.CrosshairStyleClassic;
                        }
                        if (settingsJson.IndexOf("\"CrosshairThickness\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.CrosshairThickness = 1.0f;
                        }
                        if (settingsJson.IndexOf("\"CrosshairOpacity\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.CrosshairOpacity = 0.90f;
                        }
                        if (settingsJson.IndexOf("\"AmbienceVolume\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.AmbienceVolume = 0.45f;
                        }
                        _currentSettings = SanitizeSettings(parsed);
                    }
                    catch
                    {
                        _currentSettings = UserSettingsData.Default;
                        hasCanonicalSettingsJson = false;
                    }
                }
            }

            // Backward-compatible read fallback for legacy flat keys ONLY when canonical JSON is missing
            // (or lacks that field on first upgrade from pre-1.0 saves); SaveSettings no longer mirrors flat duplicates.
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"Language\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyLanguage))
                {
                    int savedLang = PlayerPrefs.GetInt(PrefKeyLanguage, (int)GameLanguage.ZhCn);
                    _currentSettings.Language = savedLang == (int)GameLanguage.EnUs ? GameLanguage.EnUs : GameLanguage.ZhCn;
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"AutoReload\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyAutoReload))
                {
                    _currentSettings.AutoReload = PlayerPrefs.GetInt(PrefKeyAutoReload, 1) == 1;
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"ToggleAds\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyToggleAds))
                {
                    _currentSettings.ToggleAds = PlayerPrefs.GetInt(PrefKeyToggleAds, 0) == 1;
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"ToggleCrouch\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyToggleCrouch))
                {
                    _currentSettings.ToggleCrouch = PlayerPrefs.GetInt(PrefKeyToggleCrouch, 0) == 1;
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"ToggleLean\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyToggleLean))
                {
                    _currentSettings.ToggleLean = PlayerPrefs.GetInt(PrefKeyToggleLean, 0) == 1;
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"ShortRightClickTacStance\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyShortRmbTacStance))
                {
                    _currentSettings.ShortRightClickTacStance = PlayerPrefs.GetInt(PrefKeyShortRmbTacStance, 0) == 1;
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"ShowDamageNumbers\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyShowDamageNumbers))
                {
                    _currentSettings.ShowDamageNumbers = PlayerPrefs.GetInt(PrefKeyShowDamageNumbers, 1) == 1;
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"ShowRadialReloadArc\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyShowRadialReloadArc))
                {
                    _currentSettings.ShowRadialReloadArc = PlayerPrefs.GetInt(PrefKeyShowRadialReloadArc, 1) == 1;
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"CrosshairStyle\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyCrosshairStyle))
                {
                    _currentSettings.CrosshairStyle = PlayerPrefs.GetInt(PrefKeyCrosshairStyle, UserSettingsData.CrosshairStyleClassic);
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"CrosshairThickness\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyCrosshairThickness))
                {
                    _currentSettings.CrosshairThickness = PlayerPrefs.GetFloat(PrefKeyCrosshairThickness, 1.0f);
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"CrosshairOpacity\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyCrosshairOpacity))
                {
                    _currentSettings.CrosshairOpacity = PlayerPrefs.GetFloat(PrefKeyCrosshairOpacity, 0.90f);
                }
            }
            if (!hasCanonicalSettingsJson || settingsJson.IndexOf("\"AmbienceVolume\"", StringComparison.Ordinal) < 0)
            {
                if (PlayerPrefs.HasKey(PrefKeyAmbienceVolume))
                {
                    _currentSettings.AmbienceVolume = PlayerPrefs.GetFloat(PrefKeyAmbienceVolume, 0.45f);
                }
                else if (PlayerPrefs.HasKey(PrefKeyLegacyAmbienceVol))
                {
                    _currentSettings.AmbienceVolume = PlayerPrefs.GetFloat(PrefKeyLegacyAmbienceVol, 0.45f);
                }
            }

            // Graphics/display startup keys shared with TacOpsGraphicsSettings (BeforeSceneLoad).
            _currentSettings.GraphicsQuality = PlayerPrefs.HasKey(PrefKeyGraphicsQuality)
                ? PlayerPrefs.GetInt(PrefKeyGraphicsQuality, UserSettingsData.GraphicsPresetBalanced)
                : UserSettingsData.GraphicsPresetBalanced;
            _currentSettings.TargetFpsLimit = PlayerPrefs.HasKey(PrefKeyTargetFpsLimit)
                ? PlayerPrefs.GetInt(PrefKeyTargetFpsLimit, UserSettingsData.DefaultFpsLimitValue)
                : UserSettingsData.DefaultFpsLimitValue;
            _currentSettings.DisplayMode = PlayerPrefs.HasKey(TacOpsGraphicsSettings.PrefKeyDisplayMode)
                ? PlayerPrefs.GetInt(TacOpsGraphicsSettings.PrefKeyDisplayMode, UserSettingsData.DisplayModeBorderless)
                : TacOpsGraphicsSettings.CurrentDisplayMode;
            _currentSettings.ResolutionWidth = PlayerPrefs.HasKey(TacOpsGraphicsSettings.PrefKeyResWidth)
                ? PlayerPrefs.GetInt(TacOpsGraphicsSettings.PrefKeyResWidth, 0)
                : TacOpsGraphicsSettings.CurrentResWidth;
            _currentSettings.ResolutionHeight = PlayerPrefs.HasKey(TacOpsGraphicsSettings.PrefKeyResHeight)
                ? PlayerPrefs.GetInt(TacOpsGraphicsSettings.PrefKeyResHeight, 0)
                : TacOpsGraphicsSettings.CurrentResHeight;
            _currentSettings = SanitizeSettings(_currentSettings);

            // Apply persisted graphics preset, FPS cap, and language immediately on Awake.
            // Never overwrite user display prefs on startup when launched with CLI test/window flags.
            TacOpsGraphicsSettings.Apply(_currentSettings.GraphicsQuality, _currentSettings.TargetFpsLimit);
            if (!TacOpsGraphicsSettings.HasCommandLineDisplayOverride())
            {
                TacOpsGraphicsSettings.ApplyDisplay(
                    _currentSettings.DisplayMode,
                    _currentSettings.ResolutionWidth,
                    _currentSettings.ResolutionHeight,
                    persist: false);
                _currentSettings.ResolutionWidth = TacOpsGraphicsSettings.CurrentResWidth;
                _currentSettings.ResolutionHeight = TacOpsGraphicsSettings.CurrentResHeight;
            }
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

            // Backward-compatible optic reticle sync without re-creating redundant flat keys when canonical JSON exists.
            if (!hasCanonicalSettingsJson && PlayerPrefs.HasKey(PrefKeyReticleV2))
            {
                ReticleColorOption savedReticle = (ReticleColorOption)Mathf.Clamp(
                    PlayerPrefs.GetInt(PrefKeyReticleV2, (int)ReticleColorOption.Crimson), 0, 3);
                _currentSettings.ReticleColor = savedReticle;
                _activeLoadout.ReticleColor = savedReticle;
            }
            else if (!hasCanonicalSettingsJson && !PlayerPrefs.HasKey(PrefKeyReticleV2))
            {
                _currentSettings.ReticleColor = ReticleColorOption.Crimson;
                _activeLoadout.ReticleColor = ReticleColorOption.Crimson;
            }
            else
            {
                _activeLoadout.ReticleColor = _currentSettings.ReticleColor;
            }

            EnsureLegacyWaveBestRetired();
            string activeMap = SceneManager.GetActiveScene().name;
            MapPersonalBest mapBest = GetMapPersonalBest(activeMap);
            _bestScore = mapBest.BestScore;
            _bestKills = mapBest.BestKills;
            _bestRank = mapBest.BestRank;
            _bestGrade = mapBest.BestGrade;
            _bestClearTimeSeconds = mapBest.BestTimeSeconds;
        }

        /// <summary>
        /// One-time migration retiring stale legacy Wave-era best keys (e.g. legacy 06:16 Wave clear time)
        /// in favor of clean per-map FFA personal bests under v2 keys.
        /// </summary>
        private static void EnsureLegacyWaveBestRetired()
        {
            if (PlayerPrefs.GetInt(PrefKeyLegacyWaveBestRetired, 0) == 1)
            {
                return;
            }

            PlayerPrefs.DeleteKey(PrefKeyBestScore);
            PlayerPrefs.DeleteKey(PrefKeyBestTime);
            PlayerPrefs.DeleteKey(PrefKeyLegacyShellScore);
            PlayerPrefs.DeleteKey(PrefKeyLegacyShellGrade);
            PlayerPrefs.DeleteKey(PrefKeyLegacyShellTime);
            PlayerPrefs.DeleteKey(PrefKeyLegacyShellWave);
            PlayerPrefs.SetInt(PrefKeyLegacyWaveBestRetired, 1);
            PlayerPrefs.Save();
        }

        private static string NormalizeMapPrefKey(string sceneName)
        {
            int index = TacOpsMapCatalog.IndexOf(sceneName);
            if (index >= 0) return TacOpsMapCatalog.AllMaps[index].SceneName;
            return string.IsNullOrEmpty(sceneName) ? TacOpsMapCatalog.HarborDepotSceneName : sceneName.Trim();
        }

        /// <summary>
        /// Reads the persisted atomic single-run per-map FFA Personal Best record (never mixing fields across runs).
        /// </summary>
        public static MapPersonalBest GetMapPersonalBest(string sceneName)
        {
            EnsureLegacyWaveBestRetired();
            string key = NormalizeMapPrefKey(sceneName);
            string atomicKey = PrefPrefixFfaBestAtomic + key;

            if (PlayerPrefs.HasKey(atomicKey))
            {
                string json = PlayerPrefs.GetString(atomicKey, string.Empty);
                if (!string.IsNullOrEmpty(json))
                {
                    try
                    {
                        MapPersonalBest parsed = JsonUtility.FromJson<MapPersonalBest>(json);
                        parsed.SceneName = key;
                        if (string.IsNullOrEmpty(parsed.BestGrade) || (parsed.BestScore <= 0 && parsed.BestKills <= 0))
                        {
                            parsed.BestGrade = "--";
                        }
                        return parsed;
                    }
                    catch
                    {
                        // Fall through to clean empty record on malformed JSON
                    }
                }
            }

            // Read-only backward-compatibility fallback for pre-v3 flat per-map records (never mirror-written again).
            int legacyScore = Mathf.Max(0, PlayerPrefs.GetInt(PrefPrefixFfaBestScore + key, 0));
            int legacyKills = Mathf.Max(0, PlayerPrefs.GetInt(PrefPrefixFfaBestKills + key, 0));
            if (legacyScore > 0 || legacyKills > 0)
            {
                float legacyTime = Mathf.Max(0f, PlayerPrefs.GetFloat(PrefPrefixFfaBestTime + key, 0f));
                int legacyRank = Mathf.Max(0, PlayerPrefs.GetInt(PrefPrefixFfaBestRank + key, 0));
                string legacyGrade = PlayerPrefs.GetString(PrefPrefixFfaBestGrade + key, "--");
                bool legacyWin = PlayerPrefs.GetInt(PrefPrefixFfaHasWinTime + key, 0) == 1;
                return new MapPersonalBest
                {
                    SceneName = key,
                    BestScore = legacyScore,
                    BestKills = legacyKills,
                    BestDeaths = 0,
                    BestTimeSeconds = legacyTime,
                    BestRank = legacyRank,
                    BestGrade = string.IsNullOrEmpty(legacyGrade) ? "--" : legacyGrade,
                    IsVictoryRun = legacyWin
                };
            }

            return new MapPersonalBest
            {
                SceneName = key,
                BestScore = 0,
                BestKills = 0,
                BestDeaths = 0,
                BestTimeSeconds = 0f,
                BestRank = 0,
                BestGrade = "--",
                IsVictoryRun = false
            };
        }

        /// <summary>
        /// Computes a fair FFA tactical rating grade (S / A / B / C / D) factoring rank placement,
        /// K/D efficiency, headshot rate, accuracy, and streak.
        /// </summary>
        public static string ComputeFfaRatingGrade(in MatchStats stats, int playerRank, int totalParticipants, bool playerWon)
        {
            if (stats.Kills <= 0 && stats.Score <= 0)
            {
                return "D";
            }

            int safeTotal = Mathf.Max(1, totalParticipants);
            int safeRank = Mathf.Clamp(playerRank <= 0 ? safeTotal : playerRank, 1, safeTotal);
            float placementNorm = safeTotal > 1 ? 1f - ((safeRank - 1f) / (safeTotal - 1f)) : 1f;
            float kd = stats.Deaths > 0 ? (float)stats.Kills / stats.Deaths : stats.Kills;
            float hsRatio = stats.Kills > 0 ? (float)stats.Headshots / stats.Kills : 0f;

            float composite = 0f;
            composite += placementNorm * 34f;
            composite += Mathf.Clamp01(kd / 3.0f) * 24f;
            composite += Mathf.Clamp(stats.AccuracyPercent, 0f, 60f) * 0.35f;
            composite += Mathf.Clamp01(hsRatio) * 14f;
            composite += Mathf.Clamp01(stats.BestStreak / 8f) * 10f;
            if (playerWon) composite += 10f;

            if (composite >= 78f) return "S";
            if (composite >= 60f) return "A";
            if (composite >= 42f) return "B";
            if (composite >= 24f) return "C";
            return "D";
        }

        private static int GetGradeOrder(string grade)
        {
            switch (grade)
            {
                case "S": return 5;
                case "A": return 4;
                case "B": return 3;
                case "C": return 2;
                case "D": return 1;
                default:  return 0;
            }
        }

        /// <summary>
        /// Saves a completed FFA match as an atomic single-run Personal Best record ONLY when the entire
        /// new run beats the previous best (never mixing Score from Run A with Time/Rank/Grade from Run B).
        /// </summary>
        private bool TryRecordAtomicFfaPersonalBest(bool victory, int explicitRank, int explicitTotal, string explicitGrade)
        {
            // Solo 0-bot range/breach practice should never overwrite competitive personal bests.
            if (TacOpsMatchSettings.BotCount <= 0)
            {
                return false;
            }
            if (_currentStats.Score <= 0 && _currentStats.Kills <= 0 && !victory)
            {
                return false;
            }

            EnsureLegacyWaveBestRetired();
            string key = NormalizeMapPrefKey(SceneManager.GetActiveScene().name);
            MapPersonalBest existing = GetMapPersonalBest(key);

            int safeRank = explicitRank > 0 ? Mathf.Clamp(explicitRank, 1, Mathf.Max(1, explicitTotal)) : 0;
            string candidateGrade = string.IsNullOrEmpty(explicitGrade)
                ? ComputeFfaRatingGrade(in _currentStats, safeRank, explicitTotal, victory)
                : explicitGrade;

            MapPersonalBest candidate = new MapPersonalBest
            {
                SceneName = key,
                BestScore = Mathf.Max(0, _currentStats.Score),
                BestKills = Mathf.Max(0, _currentStats.Kills),
                BestDeaths = Mathf.Max(0, _currentStats.Deaths),
                BestTimeSeconds = Mathf.Max(0f, _currentStats.ElapsedSeconds),
                BestRank = safeRank,
                BestGrade = candidateGrade,
                IsVictoryRun = victory
            };

            if (!IsBetterAtomicFfaBest(in candidate, in existing))
            {
                return false;
            }

            // Write ONLY the canonical atomic single-run JSON record and purge any stale duplicate v2/legacy keys.
            PlayerPrefs.SetString(PrefPrefixFfaBestAtomic + key, JsonUtility.ToJson(candidate));
            DeleteLegacyFlatBestKeysForMap(key);

            _bestScore = candidate.BestScore;
            _bestKills = candidate.BestKills;
            _bestRank = candidate.BestRank;
            _bestGrade = candidate.BestGrade;
            _bestClearTimeSeconds = candidate.BestTimeSeconds;

            PlayerPrefs.Save();
            return true;
        }

        private static void DeleteLegacyFlatBestKeysForMap(string mapKey)
        {
            PlayerPrefs.DeleteKey(PrefPrefixFfaBestScore + mapKey);
            PlayerPrefs.DeleteKey(PrefPrefixFfaBestKills + mapKey);
            PlayerPrefs.DeleteKey(PrefPrefixFfaBestTime + mapKey);
            PlayerPrefs.DeleteKey(PrefPrefixFfaBestRank + mapKey);
            PlayerPrefs.DeleteKey(PrefPrefixFfaBestGrade + mapKey);
            PlayerPrefs.DeleteKey(PrefPrefixFfaHasWinTime + mapKey);
            PlayerPrefs.DeleteKey(PrefKeyBestScore);
            PlayerPrefs.DeleteKey(PrefKeyBestTime);
            PlayerPrefs.DeleteKey(PrefKeyLegacyShellScore);
            PlayerPrefs.DeleteKey(PrefKeyLegacyShellGrade);
            PlayerPrefs.DeleteKey(PrefKeyLegacyShellTime);
            PlayerPrefs.DeleteKey(PrefKeyLegacyShellWave);
        }

        private static bool IsBetterAtomicFfaBest(in MapPersonalBest candidate, in MapPersonalBest existing)
        {
            if (!existing.HasRecord)
            {
                return true;
            }
            if (candidate.IsVictoryRun != existing.IsVictoryRun)
            {
                return candidate.IsVictoryRun;
            }
            if (candidate.BestScore != existing.BestScore)
            {
                return candidate.BestScore > existing.BestScore;
            }
            if (candidate.BestKills != existing.BestKills)
            {
                return candidate.BestKills > existing.BestKills;
            }
            if (candidate.IsVictoryRun && candidate.BestTimeSeconds > 0.1f && existing.BestTimeSeconds > 0.1f)
            {
                return candidate.BestTimeSeconds < existing.BestTimeSeconds;
            }
            return GetGradeOrder(candidate.BestGrade) > GetGradeOrder(existing.BestGrade);
        }

        private static void SaveSettings(in UserSettingsData settings)
        {
            // Write ONLY canonical UserSettings JSON + startup graphics/display keys read by TacOpsGraphicsSettings.
            PlayerPrefs.SetString(PrefKeySettings, JsonUtility.ToJson(settings));
            PlayerPrefs.SetInt(PrefKeyGraphicsQuality, TacOpsGraphicsSettings.NormalizeQualityPreset(settings.GraphicsQuality));
            PlayerPrefs.SetInt(PrefKeyTargetFpsLimit, TacOpsGraphicsSettings.NormalizeFpsLimit(settings.TargetFpsLimit));
            if (!TacOpsGraphicsSettings.HasCommandLineDisplayOverride())
            {
                PlayerPrefs.SetInt(TacOpsGraphicsSettings.PrefKeyDisplayMode, TacOpsGraphicsSettings.NormalizeDisplayMode(settings.DisplayMode));
                PlayerPrefs.SetInt(TacOpsGraphicsSettings.PrefKeyResWidth, Mathf.Max(0, settings.ResolutionWidth));
                PlayerPrefs.SetInt(TacOpsGraphicsSettings.PrefKeyResHeight, Mathf.Max(0, settings.ResolutionHeight));
            }

            // Clean up redundant mirrored flat settings keys once canonical JSON is persisted.
            PlayerPrefs.DeleteKey(PrefKeyLanguage);
            PlayerPrefs.DeleteKey(PrefKeyAutoReload);
            PlayerPrefs.DeleteKey(PrefKeyReticleV2);
            PlayerPrefs.DeleteKey(PrefKeyToggleAds);
            PlayerPrefs.DeleteKey(PrefKeyToggleCrouch);
            PlayerPrefs.DeleteKey(PrefKeyToggleLean);
            PlayerPrefs.DeleteKey(PrefKeyShortRmbTacStance);
            PlayerPrefs.DeleteKey(PrefKeyShowDamageNumbers);
            PlayerPrefs.DeleteKey(PrefKeyShowRadialReloadArc);
            PlayerPrefs.DeleteKey(PrefKeyCrosshairStyle);
            PlayerPrefs.DeleteKey(PrefKeyCrosshairThickness);
            PlayerPrefs.DeleteKey(PrefKeyCrosshairOpacity);
            PlayerPrefs.DeleteKey(PrefKeyAmbienceVolume);
            PlayerPrefs.DeleteKey(PrefKeyLegacyAmbienceVol);
            PlayerPrefs.Save();
        }

        private static void SaveLoadout(in LoadoutSelection loadout)
        {
            PlayerPrefs.SetString(PrefKeyLoadout, JsonUtility.ToJson(loadout));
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
            s.AmbienceVolume = Mathf.Clamp01(s.AmbienceVolume);
            s.Language = s.Language == GameLanguage.EnUs ? GameLanguage.EnUs : GameLanguage.ZhCn;
            s.CrosshairStyle = Mathf.Clamp(s.CrosshairStyle, UserSettingsData.CrosshairStyleClassic, UserSettingsData.CrosshairStyleCompact);
            s.CrosshairThickness = Mathf.Clamp(s.CrosshairThickness <= 0.01f ? 1.0f : s.CrosshairThickness, 0.6f, 1.8f);
            s.CrosshairOpacity = Mathf.Clamp(s.CrosshairOpacity <= 0.01f ? 0.90f : s.CrosshairOpacity, 0.25f, 1.0f);
            s.GraphicsQuality = TacOpsGraphicsSettings.NormalizeQualityPreset(s.GraphicsQuality);
            s.TargetFpsLimit = TacOpsGraphicsSettings.NormalizeFpsLimit(s.TargetFpsLimit);
            s.DisplayMode = TacOpsGraphicsSettings.NormalizeDisplayMode(s.DisplayMode);
            if (s.ResolutionWidth < 640 || s.ResolutionHeight < 360)
            {
                s.ResolutionWidth = 0;
                s.ResolutionHeight = 0;
            }
            return s;
        }

        private static LoadoutSelection SanitizeLoadout(LoadoutSelection l)
        {
            if (l.PrimaryWeapon != WeaponId.M4A1
                && l.PrimaryWeapon != WeaponId.MP7
                && l.PrimaryWeapon != WeaponId.M870
                && l.PrimaryWeapon != WeaponId.KR76
                && l.PrimaryWeapon != WeaponId.MG55
                && l.PrimaryWeapon != WeaponId.Chigurh && l.PrimaryWeapon != WeaponId.Oryx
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

            WeaponId[] arsenal = TacOps.Weapons.TacOpsWeaponPresets.ArsenalSlotOrder;
            WeaponAttachmentConfig[] normalized = new WeaponAttachmentConfig[arsenal.Length];
            for (int i = 0; i < arsenal.Length; i++)
            {
                WeaponAttachmentConfig cfg = l.GetAttachmentsFor(arsenal[i]);
                cfg.WeaponId = arsenal[i];
                if (cfg.WeaponId == WeaponId.Chigurh) cfg.Muzzle = MuzzleAttachment.Suppressor;
                normalized[i] = cfg;
            }
            l.WeaponAttachments = normalized;
            return l;
        }
    }
}

using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TacOps.Contracts;

namespace TacOps.UI
{
    /// <summary>
    /// Drives the complete Game Shell using unscaled time (0.22s fades):
    /// Title Screen (left tactical rail with Map Selector, Bot Count stepper &amp; AI Difficulty selector),
    /// Loadout Screen (VX-4 vs PDW-7 preview + stat bars + 4 optic reticle colors),
    /// Interactive Tactical Armory Shop Popup ([F] at Supply Stations, clickable cards + 1-7 hotkeys),
    /// Pause Overlay, live Settings Panel (bound to UserSettingsData), and After-Action Report.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsShellController : MonoBehaviour
    {
        [Serializable]
        public sealed class ArmoryCardSlot
        {
            public ArmoryItemId ItemId;
            public UnityEngine.UI.Button Button;
            public TacOpsTactileButton Tactile;
            public TMP_Text CategoryTagText;
            public TMP_Text TitleText;
            public TMP_Text DescText;
            public TMP_Text PriceText;
            public GameObject OwnedBadge;
            public TMP_Text OwnedBadgeText;
        }

        private const float FadeDuration = 0.22f;

        private const string PrefBestScore = "TacOps_BestScore";
        private const string PrefBestGrade = "TacOps_BestGrade";
        private const string PrefBestTime = "TacOps_BestTime";
        private const string PrefBestWave = "TacOps_BestWave";

        private const string PrefSens = "TacOps_MouseSens";
        private const string PrefAdsMult = "TacOps_AdsMult";
        private const string PrefFov = "TacOps_Fov";
        private const string PrefInvertY = "TacOps_InvertY";
        private const string PrefMasterVol = "TacOps_MasterVol";
        private const string PrefSfxVol = "TacOps_SfxVol";
        private const string PrefMusicVol = "TacOps_MusicVol";
        private const string PrefReticle = "TacOps_ReticleColor_v2";
        private const string PrefLanguage = "TacOps_Language_v1";
        private const string PrefAutoReload = "TacOps_AutoReload_v1";
        private const string PrefGameLoopSettings = "TacOps_UserSettings_v1";

        [Serializable]
        public sealed class ScreenPanel
        {
            public GameObject Root;
            public CanvasGroup Group;
            public RectTransform SlideRect;
            public Vector2 RestingPosition;
            public Vector2 HiddenOffset;
            [NonSerialized] public float Alpha;
        }

        [Header("Backdrop Scrim")]
        [SerializeField] private CanvasGroup _modalScrimGroup;

        [Header("Screen Panels")]
        [SerializeField] private ScreenPanel _titleScreen;
        [SerializeField] private ScreenPanel _loadoutScreen;
        [SerializeField] private ScreenPanel _pauseScreen;
        [SerializeField] private ScreenPanel _settingsScreen;
        [SerializeField] private ScreenPanel _afterActionScreen;

        [Header("Title Screen Controls")]
        [SerializeField] private UnityEngine.UI.Button _titleDeployButton;
        [SerializeField] private UnityEngine.UI.Button _titleLoadoutButton;
        [SerializeField] private UnityEngine.UI.Button _titleSettingsButton;
        [SerializeField] private UnityEngine.UI.Button _titleQuitButton;
        [SerializeField] private TMP_Text _bestScoreValueText;
        [SerializeField] private TMP_Text _bestGradeValueText;
        [SerializeField] private TMP_Text _bestTimeValueText;

        [Header("Loadout Screen Controls")]
        [SerializeField] private UnityEngine.UI.Button _loadoutM4Button;
        [SerializeField] private UnityEngine.UI.Button _loadoutMp7Button;
        [SerializeField] private TacOpsTactileButton _loadoutM4Tactile;
        [SerializeField] private TacOpsTactileButton _loadoutMp7Tactile;
        [SerializeField] private GameObject _loadoutM4EquippedBadge;
        [SerializeField] private GameObject _loadoutMp7EquippedBadge;
        [SerializeField] private UnityEngine.UI.Button _reticleAmberButton;
        [SerializeField] private UnityEngine.UI.Button _reticleCrimsonButton;
        [SerializeField] private UnityEngine.UI.Button _reticleCyanButton;
        [SerializeField] private UnityEngine.UI.Button _reticleGreenButton;
        [SerializeField] private TacOpsTactileButton _reticleAmberTactile;
        [SerializeField] private TacOpsTactileButton _reticleCrimsonTactile;
        [SerializeField] private TacOpsTactileButton _reticleCyanTactile;
        [SerializeField] private TacOpsTactileButton _reticleGreenTactile;
        [SerializeField] private UnityEngine.UI.Image _reticlePreviewDot;
        [SerializeField] private UnityEngine.UI.Image[] _reticlePreviewProngs = Array.Empty<UnityEngine.UI.Image>();
        [SerializeField] private TMP_Text _reticleSelectedLabel;
        [SerializeField] private UnityEngine.UI.Button _loadoutDeployButton;
        [SerializeField] private UnityEngine.UI.Button _loadoutBackButton;

        [Header("Pause Overlay Controls")]
        [SerializeField] private TMP_Text _pauseTelemetryText;
        [SerializeField] private UnityEngine.UI.Button _pauseResumeButton;
        [SerializeField] private UnityEngine.UI.Button _pauseSettingsButton;
        [SerializeField] private UnityEngine.UI.Button _pauseRedeployButton;
        [SerializeField] private UnityEngine.UI.Button _pauseMainMenuButton;

        [Header("Settings Panel Controls")]
        [SerializeField] private UnityEngine.UI.Button _languageToggleButton;
        [SerializeField] private TMP_Text _languageValueText;
        [SerializeField] private UnityEngine.UI.Toggle _autoReloadToggle;
        [SerializeField] private TMP_Text _autoReloadStateText;
        [SerializeField] private UnityEngine.UI.Image _autoReloadCheckBg;
        [SerializeField] private UnityEngine.UI.Slider _sensSlider;
        [SerializeField] private TMP_Text _sensValueText;
        [SerializeField] private UnityEngine.UI.Slider _adsSlider;
        [SerializeField] private TMP_Text _adsValueText;
        [SerializeField] private UnityEngine.UI.Slider _fovSlider;
        [SerializeField] private TMP_Text _fovValueText;
        [SerializeField] private UnityEngine.UI.Toggle _invertYToggle;
        [SerializeField] private TMP_Text _invertYStateText;
        [SerializeField] private UnityEngine.UI.Image _invertYCheckBg;
        [SerializeField] private UnityEngine.UI.Slider _masterVolSlider;
        [SerializeField] private TMP_Text _masterVolValueText;
        [SerializeField] private UnityEngine.UI.Slider _sfxVolSlider;
        [SerializeField] private TMP_Text _sfxVolValueText;
        [SerializeField] private UnityEngine.UI.Slider _musicVolSlider;
        [SerializeField] private TMP_Text _musicVolValueText;
        [SerializeField] private UnityEngine.UI.Button _settingsResetButton;
        [SerializeField] private UnityEngine.UI.Button _settingsApplyButton;

        [Header("After-Action Report Controls")]
        [SerializeField] private TMP_Text _aarVerdictText;
        [SerializeField] private TMP_Text _aarSubtitleText;
        [SerializeField] private UnityEngine.UI.Image _aarHeaderAccent;
        [SerializeField] private TMP_Text _aarGradeText;
        [SerializeField] private UnityEngine.UI.Image _aarGradeFrame;
        [SerializeField] private TMP_Text _aarWavesValueText;
        [SerializeField] private TMP_Text _aarKillsValueText;
        [SerializeField] private TMP_Text _aarHeadshotsValueText;
        [SerializeField] private TMP_Text _aarAccuracyValueText;
        [SerializeField] private TMP_Text _aarStreakValueText;
        [SerializeField] private TMP_Text _aarTimeValueText;
        [SerializeField] private TMP_Text _aarScoreValueText;
        [SerializeField] private GameObject _aarNewBestBadge;
        [SerializeField] private UnityEngine.UI.Button _aarRedeployButton;
        [SerializeField] private UnityEngine.UI.Button _aarMainMenuButton;

        [Header("Localization Bindings")]
        [SerializeField] private LocalizedTextBinding[] _localizedTexts = Array.Empty<LocalizedTextBinding>();

        [Header("Phase 9B 2-Map Selector (Title & Pause)")]
        [SerializeField] private TMP_Text _titleSectorTagText;
        [SerializeField] private TMP_Text _titleMainText;
        [SerializeField] private TMP_Text _titleSubtitleText;
        [SerializeField] private UnityEngine.UI.Button _titleMapBreachButton;
        [SerializeField] private UnityEngine.UI.Button _titleMapKillhouseButton;
        [SerializeField] private TacOpsTactileButton _titleMapBreachTactile;
        [SerializeField] private TacOpsTactileButton _titleMapKillhouseTactile;
        [SerializeField] private UnityEngine.UI.Button _pauseMapBreachButton;
        [SerializeField] private UnityEngine.UI.Button _pauseMapKillhouseButton;
        [SerializeField] private TacOpsTactileButton _pauseMapBreachTactile;
        [SerializeField] private TacOpsTactileButton _pauseMapKillhouseTactile;

        [Header("Phase 10A Match Config (Title Screen)")]
        [SerializeField] private UnityEngine.UI.Button _botCountMinusButton;
        [SerializeField] private UnityEngine.UI.Button _botCountPlusButton;
        [SerializeField] private TMP_Text _botCountValueText;
        [SerializeField] private UnityEngine.UI.Button _diffRecruitButton;
        [SerializeField] private UnityEngine.UI.Button _diffVeteranButton;
        [SerializeField] private UnityEngine.UI.Button _diffEliteButton;
        [SerializeField] private UnityEngine.UI.Button _diffMasterButton;
        [SerializeField] private TacOpsTactileButton _diffRecruitTactile;
        [SerializeField] private TacOpsTactileButton _diffVeteranTactile;
        [SerializeField] private TacOpsTactileButton _diffEliteTactile;
        [SerializeField] private TacOpsTactileButton _diffMasterTactile;

        [Header("Phase 10A Interactive Tactical Armory Shop")]
        [SerializeField] private ScreenPanel _armoryScreen;
        [SerializeField] private TMP_Text _armoryCreditsText;
        [SerializeField] private UnityEngine.UI.Button _armoryCloseButton;
        [SerializeField] private CanvasGroup _armoryFeedbackGroup;
        [SerializeField] private UnityEngine.UI.Image _armoryFeedbackBg;
        [SerializeField] private TMP_Text _armoryFeedbackText;
        [SerializeField] private ArmoryCardSlot[] _armoryCards = Array.Empty<ArmoryCardSlot>();

        [Header("Phase 12 / v9 Weapon Mode Toggle & Full Arsenal Unlock")]
        [SerializeField] private UnityEngine.UI.Button _weaponModeEconomyButton;
        [SerializeField] private UnityEngine.UI.Button _weaponModeFullButton;
        [SerializeField] private TacOpsTactileButton _weaponModeEconomyTactile;
        [SerializeField] private TacOpsTactileButton _weaponModeFullTactile;
        [SerializeField] private UnityEngine.UI.Button _pauseWeaponModeButton;
        [SerializeField] private TacOpsTactileButton _pauseWeaponModeTactile;
        [SerializeField] private TMP_Text _pauseWeaponModeLabel;
        [SerializeField] private UnityEngine.UI.Button _armoryUnlockAllButton;
        [SerializeField] private TacOpsTactileButton _armoryUnlockAllTactile;
        [SerializeField] private TMP_Text _armoryUnlockAllLabel;

        private static bool s_UserSelectedMap;

        // Runtime state
        private GameState _currentState = GameState.Title;
        private string _selectedMapScene = TacOpsMapCatalog.BreachHouseSceneName;
        private bool _isSettingsOpen;
        private bool _isArmoryOpen;
        private GameState _settingsReturnState = GameState.Title;
        private LoadoutSelection _loadout = LoadoutSelection.Default;
        private UserSettingsData _settings = UserSettingsData.Default;
        private MatchStats _latestStats;
        private WaveStatus _latestWave;
        private FfaHudSnapshot _latestFfa;
        private ArmorSnapshot _latestArmor;
        private bool _hasFfaState;
        private float _armoryFeedbackTimer;
        private bool _suppressUiCallbacks;
        private float _scrimAlpha;
        private bool _listenersWired;

#if UNITY_WEBGL && !UNITY_EDITOR
        private GameObject _webGlLockHintRoot;
        private CanvasGroup _webGlLockHintGroup;
        private TMP_Text _webGlLockHintText;
        private float _webGlUnlockedDuration;
#endif

        public void WireReferences(
            CanvasGroup modalScrimGroup,
            ScreenPanel titleScreen,
            ScreenPanel loadoutScreen,
            ScreenPanel pauseScreen,
            ScreenPanel settingsScreen,
            ScreenPanel afterActionScreen,
            UnityEngine.UI.Button titleDeployBtn, UnityEngine.UI.Button titleLoadoutBtn,
            UnityEngine.UI.Button titleSettingsBtn, UnityEngine.UI.Button titleQuitBtn,
            TMP_Text bestScoreVal, TMP_Text bestGradeVal, TMP_Text bestTimeVal,
            UnityEngine.UI.Button loadoutM4Btn, UnityEngine.UI.Button loadoutMp7Btn,
            TacOpsTactileButton loadoutM4Tac, TacOpsTactileButton loadoutMp7Tac,
            GameObject loadoutM4Badge, GameObject loadoutMp7Badge,
            UnityEngine.UI.Button retAmberBtn, UnityEngine.UI.Button retCrimsonBtn,
            UnityEngine.UI.Button retCyanBtn, UnityEngine.UI.Button retGreenBtn,
            TacOpsTactileButton retAmberTac, TacOpsTactileButton retCrimsonTac,
            TacOpsTactileButton retCyanTac, TacOpsTactileButton retGreenTac,
            UnityEngine.UI.Image reticlePreviewDot, UnityEngine.UI.Image[] reticlePreviewProngs, TMP_Text reticleSelectedLabel,
            UnityEngine.UI.Button loadoutDeployBtn, UnityEngine.UI.Button loadoutBackBtn,
            TMP_Text pauseTelemetryText,
            UnityEngine.UI.Button pauseResumeBtn, UnityEngine.UI.Button pauseSettingsBtn,
            UnityEngine.UI.Button pauseRedeployBtn, UnityEngine.UI.Button pauseMainMenuBtn,
            UnityEngine.UI.Button languageToggleBtn, TMP_Text languageValueText,
            UnityEngine.UI.Toggle autoReloadToggle, TMP_Text autoReloadStateText, UnityEngine.UI.Image autoReloadCheckBg,
            UnityEngine.UI.Slider sensSlider, TMP_Text sensVal,
            UnityEngine.UI.Slider adsSlider, TMP_Text adsVal,
            UnityEngine.UI.Slider fovSlider, TMP_Text fovVal,
            UnityEngine.UI.Toggle invertYToggle, TMP_Text invertYStateText, UnityEngine.UI.Image invertYCheckBg,
            UnityEngine.UI.Slider masterSlider, TMP_Text masterVal,
            UnityEngine.UI.Slider sfxSlider, TMP_Text sfxVal,
            UnityEngine.UI.Slider musicSlider, TMP_Text musicVal,
            UnityEngine.UI.Button settingsResetBtn, UnityEngine.UI.Button settingsApplyBtn,
            TMP_Text aarVerdict, TMP_Text aarSubtitle, UnityEngine.UI.Image aarHeaderAccent,
            TMP_Text aarGrade, UnityEngine.UI.Image aarGradeFrame, TMP_Text aarWaves,
            TMP_Text aarKills, TMP_Text aarHeadshots, TMP_Text aarAccuracy,
            TMP_Text aarStreak, TMP_Text aarTime, TMP_Text aarScore, GameObject aarNewBestBadge,
            UnityEngine.UI.Button aarRedeployBtn, UnityEngine.UI.Button aarMainMenuBtn,
            LocalizedTextBinding[] localizedTexts)
        {
            _modalScrimGroup = modalScrimGroup;
            _titleScreen = titleScreen;
            _loadoutScreen = loadoutScreen;
            _pauseScreen = pauseScreen;
            _settingsScreen = settingsScreen;
            _afterActionScreen = afterActionScreen;

            _titleDeployButton = titleDeployBtn;
            _titleLoadoutButton = titleLoadoutBtn;
            _titleSettingsButton = titleSettingsBtn;
            _titleQuitButton = titleQuitBtn;
            _bestScoreValueText = bestScoreVal;
            _bestGradeValueText = bestGradeVal;
            _bestTimeValueText = bestTimeVal;

            _loadoutM4Button = loadoutM4Btn;
            _loadoutMp7Button = loadoutMp7Btn;
            _loadoutM4Tactile = loadoutM4Tac;
            _loadoutMp7Tactile = loadoutMp7Tac;
            _loadoutM4EquippedBadge = loadoutM4Badge;
            _loadoutMp7EquippedBadge = loadoutMp7Badge;
            _reticleAmberButton = retAmberBtn;
            _reticleCrimsonButton = retCrimsonBtn;
            _reticleCyanButton = retCyanBtn;
            _reticleGreenButton = retGreenBtn;
            _reticleAmberTactile = retAmberTac;
            _reticleCrimsonTactile = retCrimsonTac;
            _reticleCyanTactile = retCyanTac;
            _reticleGreenTactile = retGreenTac;
            _reticlePreviewDot = reticlePreviewDot;
            _reticlePreviewProngs = reticlePreviewProngs ?? Array.Empty<UnityEngine.UI.Image>();
            _reticleSelectedLabel = reticleSelectedLabel;
            _loadoutDeployButton = loadoutDeployBtn;
            _loadoutBackButton = loadoutBackBtn;

            _pauseTelemetryText = pauseTelemetryText;
            _pauseResumeButton = pauseResumeBtn;
            _pauseSettingsButton = pauseSettingsBtn;
            _pauseRedeployButton = pauseRedeployBtn;
            _pauseMainMenuButton = pauseMainMenuBtn;

            _languageToggleButton = languageToggleBtn;
            _languageValueText = languageValueText;
            _autoReloadToggle = autoReloadToggle;
            _autoReloadStateText = autoReloadStateText;
            _autoReloadCheckBg = autoReloadCheckBg;
            _sensSlider = sensSlider;
            _sensValueText = sensVal;
            _adsSlider = adsSlider;
            _adsValueText = adsVal;
            _fovSlider = fovSlider;
            _fovValueText = fovVal;
            _invertYToggle = invertYToggle;
            _invertYStateText = invertYStateText;
            _invertYCheckBg = invertYCheckBg;
            _masterVolSlider = masterSlider;
            _masterVolValueText = masterVal;
            _sfxVolSlider = sfxSlider;
            _sfxVolValueText = sfxVal;
            _musicVolSlider = musicSlider;
            _musicVolValueText = musicVal;
            _settingsResetButton = settingsResetBtn;
            _settingsApplyButton = settingsApplyBtn;

            _aarVerdictText = aarVerdict;
            _aarSubtitleText = aarSubtitle;
            _aarHeaderAccent = aarHeaderAccent;
            _aarGradeText = aarGrade;
            _aarGradeFrame = aarGradeFrame;
            _aarWavesValueText = aarWaves;
            _aarKillsValueText = aarKills;
            _aarHeadshotsValueText = aarHeadshots;
            _aarAccuracyValueText = aarAccuracy;
            _aarStreakValueText = aarStreak;
            _aarTimeValueText = aarTime;
            _aarScoreValueText = aarScore;
            _aarNewBestBadge = aarNewBestBadge;
            _aarRedeployButton = aarRedeployBtn;
            _aarMainMenuButton = aarMainMenuBtn;
            _localizedTexts = localizedTexts ?? Array.Empty<LocalizedTextBinding>();
        }

        public void WireMapSelector(
            TMP_Text titleSectorTag,
            TMP_Text titleMain,
            TMP_Text titleSubtitle,
            UnityEngine.UI.Button titleMapBreachBtn,
            UnityEngine.UI.Button titleMapKillhouseBtn,
            TacOpsTactileButton titleMapBreachTac,
            TacOpsTactileButton titleMapKillhouseTac,
            UnityEngine.UI.Button pauseMapBreachBtn,
            UnityEngine.UI.Button pauseMapKillhouseBtn,
            TacOpsTactileButton pauseMapBreachTac,
            TacOpsTactileButton pauseMapKillhouseTac)
        {
            _titleSectorTagText = titleSectorTag;
            _titleMainText = titleMain;
            _titleSubtitleText = titleSubtitle;
            _titleMapBreachButton = titleMapBreachBtn;
            _titleMapKillhouseButton = titleMapKillhouseBtn;
            _titleMapBreachTactile = titleMapBreachTac;
            _titleMapKillhouseTactile = titleMapKillhouseTac;
            _pauseMapBreachButton = pauseMapBreachBtn;
            _pauseMapKillhouseButton = pauseMapKillhouseBtn;
            _pauseMapBreachTactile = pauseMapBreachTac;
            _pauseMapKillhouseTactile = pauseMapKillhouseTac;
        }

        public void WirePhase10Shell(
            UnityEngine.UI.Button botCountMinusBtn,
            UnityEngine.UI.Button botCountPlusBtn,
            TMP_Text botCountValueText,
            UnityEngine.UI.Button diffRecruitBtn,
            UnityEngine.UI.Button diffVeteranBtn,
            UnityEngine.UI.Button diffEliteBtn,
            UnityEngine.UI.Button diffMasterBtn,
            TacOpsTactileButton diffRecruitTac,
            TacOpsTactileButton diffVeteranTac,
            TacOpsTactileButton diffEliteTac,
            TacOpsTactileButton diffMasterTac,
            ScreenPanel armoryScreen,
            TMP_Text armoryCreditsText,
            UnityEngine.UI.Button armoryCloseBtn,
            CanvasGroup armoryFeedbackGroup,
            UnityEngine.UI.Image armoryFeedbackBg,
            TMP_Text armoryFeedbackText,
            ArmoryCardSlot[] armoryCards)
        {
            _botCountMinusButton = botCountMinusBtn;
            _botCountPlusButton = botCountPlusBtn;
            _botCountValueText = botCountValueText;
            _diffRecruitButton = diffRecruitBtn;
            _diffVeteranButton = diffVeteranBtn;
            _diffEliteButton = diffEliteBtn;
            _diffMasterButton = diffMasterBtn;
            _diffRecruitTactile = diffRecruitTac;
            _diffVeteranTactile = diffVeteranTac;
            _diffEliteTactile = diffEliteTac;
            _diffMasterTactile = diffMasterTac;
            _armoryScreen = armoryScreen;
            _armoryCreditsText = armoryCreditsText;
            _armoryCloseButton = armoryCloseBtn;
            _armoryFeedbackGroup = armoryFeedbackGroup;
            _armoryFeedbackBg = armoryFeedbackBg;
            _armoryFeedbackText = armoryFeedbackText;
            _armoryCards = armoryCards ?? Array.Empty<ArmoryCardSlot>();
        }

        public void WireArsenalV9Shell(
            UnityEngine.UI.Button weaponModeEconomyBtn,
            UnityEngine.UI.Button weaponModeFullBtn,
            TacOpsTactileButton weaponModeEconomyTac,
            TacOpsTactileButton weaponModeFullTac,
            UnityEngine.UI.Button pauseWeaponModeBtn,
            TacOpsTactileButton pauseWeaponModeTac,
            TMP_Text pauseWeaponModeLabel,
            UnityEngine.UI.Button armoryUnlockAllBtn,
            TacOpsTactileButton armoryUnlockAllTac,
            TMP_Text armoryUnlockAllLabel)
        {
            _weaponModeEconomyButton = weaponModeEconomyBtn;
            _weaponModeFullButton = weaponModeFullBtn;
            _weaponModeEconomyTactile = weaponModeEconomyTac;
            _weaponModeFullTactile = weaponModeFullTac;
            _pauseWeaponModeButton = pauseWeaponModeBtn;
            _pauseWeaponModeTactile = pauseWeaponModeTac;
            _pauseWeaponModeLabel = pauseWeaponModeLabel;
            _armoryUnlockAllButton = armoryUnlockAllBtn;
            _armoryUnlockAllTactile = armoryUnlockAllTac;
            _armoryUnlockAllLabel = armoryUnlockAllLabel;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticMapChoice()
        {
            s_UserSelectedMap = false;
        }

        private void Awake()
        {
            WireButtonListeners();
            LoadPersistedSettings();
        }

        private void OnEnable()
        {
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnLoadoutChanged += HandleLoadoutChanged;
            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
            TacOpsEvents.OnMatchStatsUpdated += HandleMatchStatsUpdated;
            TacOpsEvents.OnWaveStatusChanged += HandleWaveStatusChanged;
            TacOpsEvents.OnFfaHudChanged += HandleFfaHudChanged;
            TacOpsEvents.OnArmorChanged += HandleArmorChanged;
            TacOpsEvents.OnArmoryOpenChanged += HandleArmoryOpenChanged;
            TacOpsMatchSettings.OnMatchSettingsChanged += HandleMatchSettingsChanged;
            TacOpsLoc.OnLanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnLoadoutChanged -= HandleLoadoutChanged;
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnMatchStatsUpdated -= HandleMatchStatsUpdated;
            TacOpsEvents.OnWaveStatusChanged -= HandleWaveStatusChanged;
            TacOpsEvents.OnFfaHudChanged -= HandleFfaHudChanged;
            TacOpsEvents.OnArmorChanged -= HandleArmorChanged;
            TacOpsEvents.OnArmoryOpenChanged -= HandleArmoryOpenChanged;
            TacOpsMatchSettings.OnMatchSettingsChanged -= HandleMatchSettingsChanged;
            TacOpsLoc.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void Start()
        {
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                _currentState = loop.CurrentState;
                _loadout = loop.ActiveLoadout;
                _latestStats = loop.CurrentStats;
                _latestWave = loop.CurrentWave;

                // Prefer authoritative GameLoop persisted settings; only migrate legacy individual keys if JSON is absent
                if (PlayerPrefs.HasKey(PrefSens) && !PlayerPrefs.HasKey(PrefGameLoopSettings))
                {
                    loop.ApplySettings(_settings);
                }
                else
                {
                    _settings = loop.CurrentSettings;
                }
            }
            else
            {
                _currentState = GameState.Title;
            }

            TacOpsLoc.SetLanguage(_settings.Language);
            _loadout.ReticleColor = _settings.ReticleColor;

            string activeScene = SceneManager.GetActiveScene().name;
            if (TacOpsMapCatalog.IsBreachHouse(activeScene)
                || (!s_UserSelectedMap && Application.CanStreamedLevelBeLoaded(TacOpsMapCatalog.BreachHouseSceneName)))
            {
                _selectedMapScene = TacOpsMapCatalog.BreachHouseSceneName;
            }
            else if (!string.IsNullOrEmpty(activeScene))
            {
                _selectedMapScene = activeScene;
            }

            ApplyLocalizedTexts();
            RefreshMapSelectorVisuals();
            RefreshMatchConfigVisuals();
            RefreshTitlePersonalBest();
            RefreshLoadoutVisuals();
            RefreshSettingsControls();
            RefreshPauseTelemetry();
            RefreshArmoryVisuals();
            if (_armoryFeedbackGroup != null) _armoryFeedbackGroup.alpha = 0f;
            SnapPanelStates();
            SyncCursorLock();
        }

        private void WireButtonListeners()
        {
            if (_listenersWired) return;
            _listenersWired = true;

            if (_titleDeployButton != null) _titleDeployButton.onClick.AddListener(OnDeployClicked);
            if (_titleLoadoutButton != null) _titleLoadoutButton.onClick.AddListener(OnOpenLoadoutClicked);
            if (_titleSettingsButton != null) _titleSettingsButton.onClick.AddListener(OnOpenSettingsClicked);
            if (_titleQuitButton != null) _titleQuitButton.onClick.AddListener(OnQuitClicked);
            if (_titleMapBreachButton != null) _titleMapBreachButton.onClick.AddListener(() => SelectMapFromTitle(TacOpsMapCatalog.BreachHouseSceneName));
            if (_titleMapKillhouseButton != null) _titleMapKillhouseButton.onClick.AddListener(() => SelectMapFromTitle(TacOpsMapCatalog.KillhouseSceneName));

            if (_loadoutM4Button != null) _loadoutM4Button.onClick.AddListener(() => SelectPrimaryWeapon(WeaponId.M4A1));
            if (_loadoutMp7Button != null) _loadoutMp7Button.onClick.AddListener(() => SelectPrimaryWeapon(WeaponId.MP7));
            if (_reticleAmberButton != null) _reticleAmberButton.onClick.AddListener(() => SelectReticleColor(ReticleColorOption.Amber));
            if (_reticleCrimsonButton != null) _reticleCrimsonButton.onClick.AddListener(() => SelectReticleColor(ReticleColorOption.Crimson));
            if (_reticleCyanButton != null) _reticleCyanButton.onClick.AddListener(() => SelectReticleColor(ReticleColorOption.Cyan));
            if (_reticleGreenButton != null) _reticleGreenButton.onClick.AddListener(() => SelectReticleColor(ReticleColorOption.Green));
            if (_loadoutDeployButton != null) _loadoutDeployButton.onClick.AddListener(OnDeployClicked);
            if (_loadoutBackButton != null) _loadoutBackButton.onClick.AddListener(OnReturnToTitleClicked);

            if (_pauseResumeButton != null) _pauseResumeButton.onClick.AddListener(OnResumeClicked);
            if (_pauseSettingsButton != null) _pauseSettingsButton.onClick.AddListener(OnOpenSettingsClicked);
            if (_pauseRedeployButton != null) _pauseRedeployButton.onClick.AddListener(OnRedeployClicked);
            if (_pauseMainMenuButton != null) _pauseMainMenuButton.onClick.AddListener(OnReturnToTitleClicked);
            if (_pauseMapBreachButton != null) _pauseMapBreachButton.onClick.AddListener(() => SelectMapFromPause(TacOpsMapCatalog.BreachHouseSceneName));
            if (_pauseMapKillhouseButton != null) _pauseMapKillhouseButton.onClick.AddListener(() => SelectMapFromPause(TacOpsMapCatalog.KillhouseSceneName));

            if (_languageToggleButton != null) _languageToggleButton.onClick.AddListener(OnLanguageToggleClicked);
            if (_autoReloadToggle != null) _autoReloadToggle.onValueChanged.AddListener(OnAutoReloadChanged);
            if (_sensSlider != null) _sensSlider.onValueChanged.AddListener(OnSensChanged);
            if (_adsSlider != null) _adsSlider.onValueChanged.AddListener(OnAdsChanged);
            if (_fovSlider != null) _fovSlider.onValueChanged.AddListener(OnFovChanged);
            if (_invertYToggle != null) _invertYToggle.onValueChanged.AddListener(OnInvertYChanged);
            if (_masterVolSlider != null) _masterVolSlider.onValueChanged.AddListener(OnMasterVolChanged);
            if (_sfxVolSlider != null) _sfxVolSlider.onValueChanged.AddListener(OnSfxVolChanged);
            if (_musicVolSlider != null) _musicVolSlider.onValueChanged.AddListener(OnMusicVolChanged);
            if (_settingsResetButton != null) _settingsResetButton.onClick.AddListener(OnResetSettingsClicked);
            if (_settingsApplyButton != null) _settingsApplyButton.onClick.AddListener(OnApplyAndCloseSettingsClicked);

            if (_aarRedeployButton != null) _aarRedeployButton.onClick.AddListener(OnRedeployClicked);
            if (_aarMainMenuButton != null) _aarMainMenuButton.onClick.AddListener(OnReturnToTitleClicked);

            // Phase 10A Title Match Config controls
            if (_botCountMinusButton != null) _botCountMinusButton.onClick.AddListener(() => StepBotCount(-1));
            if (_botCountPlusButton != null) _botCountPlusButton.onClick.AddListener(() => StepBotCount(1));
            if (_diffRecruitButton != null) _diffRecruitButton.onClick.AddListener(() => SelectBotDifficulty(BotDifficulty.Recruit));
            if (_diffVeteranButton != null) _diffVeteranButton.onClick.AddListener(() => SelectBotDifficulty(BotDifficulty.Veteran));
            if (_diffEliteButton != null) _diffEliteButton.onClick.AddListener(() => SelectBotDifficulty(BotDifficulty.Elite));
            if (_diffMasterButton != null) _diffMasterButton.onClick.AddListener(() => SelectBotDifficulty(BotDifficulty.Master));

            // Phase 12 / v9 Weapon Mode Toggle & Live Full Arsenal Unlock
            if (_weaponModeEconomyButton != null) _weaponModeEconomyButton.onClick.AddListener(() => SelectWeaponMode(WeaponProgressionMode.EconomyBuy));
            if (_weaponModeFullButton != null) _weaponModeFullButton.onClick.AddListener(() => SelectWeaponMode(WeaponProgressionMode.FullArsenalUnlocked));
            if (_pauseWeaponModeButton != null) _pauseWeaponModeButton.onClick.AddListener(OnPauseWeaponModeClicked);
            if (_armoryUnlockAllButton != null) _armoryUnlockAllButton.onClick.AddListener(OnArmoryUnlockAllClicked);

            // Phase 10A Interactive Armory Shop controls
            if (_armoryCloseButton != null) _armoryCloseButton.onClick.AddListener(OnArmoryCloseClicked);
            if (_armoryCards != null)
            {
                for (int i = 0; i < _armoryCards.Length; i++)
                {
                    ArmoryCardSlot card = _armoryCards[i];
                    if (card != null && card.Button != null)
                    {
                        ArmoryItemId capturedId = card.ItemId;
                        card.Button.onClick.AddListener(() => OnArmoryItemClicked(capturedId));
                    }
                }
            }
        }

        // --- Event Handlers ---

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentState = next;
            if (next != GameState.Title && next != GameState.Paused)
            {
                _isSettingsOpen = false;
            }
            if (next != GameState.Playing)
            {
                _isArmoryOpen = false;
            }

            if (next == GameState.Paused)
            {
                RefreshPauseTelemetry();
                RefreshMapSelectorVisuals();
                RefreshMatchConfigVisuals();
            }
            else if (next == GameState.Victory || next == GameState.Defeat)
            {
                IGameLoopController loop = TacOpsServices.GameLoop;
                if (loop != null)
                {
                    _latestStats = loop.CurrentStats;
                }
                _latestStats.Victory = next == GameState.Victory;
                PopulateAfterActionReport(_latestStats);
            }
            else if (next == GameState.Title)
            {
                RefreshTitlePersonalBest();
                RefreshMapSelectorVisuals();
                RefreshMatchConfigVisuals();
            }

            SyncCursorLock();
        }

        private void HandleMatchSettingsChanged()
        {
            RefreshMatchConfigVisuals();
            if (_isArmoryOpen)
            {
                RefreshArmoryVisuals();
            }
        }

        private void HandleFfaHudChanged(FfaHudSnapshot snapshot)
        {
            _latestFfa = snapshot;
            _hasFfaState = true;
            _isArmoryOpen = snapshot.IsArmoryOpen && _currentState == GameState.Playing;
            if (_isArmoryOpen)
            {
                RefreshArmoryVisuals();
            }
            if (_currentState == GameState.Paused)
            {
                RefreshPauseTelemetry();
            }
        }

        private void HandleArmorChanged(ArmorSnapshot snapshot)
        {
            _latestArmor = snapshot;
            if (_isArmoryOpen)
            {
                RefreshArmoryVisuals();
            }
        }

        private void HandleArmoryOpenChanged(bool isOpen)
        {
            _isArmoryOpen = isOpen && _currentState == GameState.Playing;
            if (_isArmoryOpen)
            {
                _armoryFeedbackTimer = 0f;
                if (_armoryFeedbackGroup != null) _armoryFeedbackGroup.alpha = 0f;
                RefreshArmoryVisuals();
            }
            SyncCursorLock();
        }

        private void HandleLoadoutChanged(LoadoutSelection loadout)
        {
            _loadout = loadout;
            RefreshLoadoutVisuals();
        }

        private void HandleSettingsChanged(UserSettingsData settings)
        {
            _settings = settings;
            TacOpsLoc.SetLanguage(_settings.Language);
            RefreshSettingsControls();
        }

        private void HandleLanguageChanged(GameLanguage _)
        {
            ApplyLocalizedTexts();
            RefreshMapSelectorVisuals();
            RefreshMatchConfigVisuals();
            RefreshTitlePersonalBest();
            RefreshLoadoutVisuals();
            RefreshPauseTelemetry();
            RefreshArmoryVisuals();
            UpdateSettingsValueLabels();
            if (_currentState == GameState.Victory || _currentState == GameState.Defeat)
            {
                PopulateAfterActionReport(_latestStats, recordBest: false);
            }
        }

        private void ApplyLocalizedTexts()
        {
            if (_localizedTexts == null) return;
            GameLanguage lang = TacOpsLoc.CurrentLanguage;
            for (int i = 0; i < _localizedTexts.Length; i++)
            {
                _localizedTexts[i].Apply(lang);
            }
        }

        private void HandleMatchStatsUpdated(MatchStats stats)
        {
            _latestStats = stats;
            if (_currentState == GameState.Paused)
            {
                RefreshPauseTelemetry();
            }
            else if (_currentState == GameState.Victory || _currentState == GameState.Defeat)
            {
                PopulateAfterActionReport(stats);
            }
        }

        private void HandleWaveStatusChanged(WaveStatus status)
        {
            _latestWave = status;
            if (_currentState == GameState.Paused)
            {
                RefreshPauseTelemetry();
            }
        }

        // --- Public Direct Screen Controls (for QA / Inspector / External Callers) ---

        public void ShowStatePreview(GameState state, bool instant = false)
        {
            _isSettingsOpen = false;
            _currentState = state;
            if (state == GameState.Victory || state == GameState.Defeat)
            {
                _latestStats.Victory = state == GameState.Victory;
                PopulateAfterActionReport(_latestStats);
            }
            else if (state == GameState.Paused)
            {
                RefreshPauseTelemetry();
            }
            if (instant) SnapPanelStates();
            SyncCursorLock();
        }

        public void OpenSettings()
        {
            _settingsReturnState = _currentState == GameState.Paused ? GameState.Paused : GameState.Title;
            _isSettingsOpen = true;
            RefreshSettingsControls();
            SyncCursorLock();
        }

        public void CloseSettings()
        {
            SavePersistedSettings();
            _isSettingsOpen = false;
            SyncCursorLock();
        }

        public void ApplyAfterActionStats(in MatchStats stats)
        {
            _latestStats = stats;
            PopulateAfterActionReport(stats);
        }

        // --- Button Actions ---

        private void OnDeployClicked()
        {
            _isSettingsOpen = false;
#if UNITY_WEBGL && !UNITY_EDITOR
            RequestWebGlPointerLockImmediate();
#endif
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
                string activeScene = SceneManager.GetActiveScene().name;
                if (!string.IsNullOrEmpty(_selectedMapScene)
                    && !string.Equals(activeScene, _selectedMapScene, StringComparison.OrdinalIgnoreCase)
                    && Application.CanStreamedLevelBeLoaded(_selectedMapScene))
                {
                    loop.LoadMap(_selectedMapScene, startDirectlyIntoMatch: true);
                    return;
                }
                loop.StartMatch();
            }
            else
            {
                TransitionLocalFallback(GameState.Playing);
            }
        }

        private void SelectMapFromTitle(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
            {
                return;
            }

            s_UserSelectedMap = true;
            _selectedMapScene = sceneName;
            RefreshMapSelectorVisuals();

            string activeScene = SceneManager.GetActiveScene().name;
            if (!string.Equals(activeScene, sceneName, StringComparison.OrdinalIgnoreCase)
                && Application.CanStreamedLevelBeLoaded(sceneName))
            {
                IGameLoopController loop = TacOpsServices.GameLoop;
                if (loop != null)
                {
                    loop.SetLoadout(_loadout);
                    loop.LoadMap(sceneName, startDirectlyIntoMatch: false);
                }
                else
                {
                    SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
                }
            }
        }

        private void SelectMapFromPause(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
            {
                return;
            }

            s_UserSelectedMap = true;
            _selectedMapScene = sceneName;
            _isSettingsOpen = false;

            string activeScene = SceneManager.GetActiveScene().name;
            if (string.Equals(activeScene, sceneName, StringComparison.OrdinalIgnoreCase))
            {
                OnResumeClicked();
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
                loop.LoadMap(sceneName, startDirectlyIntoMatch: true);
            }
            else if (Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            }
        }

        private void RefreshMapSelectorVisuals()
        {
            bool breachSelected = TacOpsMapCatalog.IsBreachHouse(_selectedMapScene);
            string activeScene = SceneManager.GetActiveScene().name;
            bool pauseBreachActive = TacOpsMapCatalog.IsBreachHouse(activeScene);

            if (_titleMapBreachTactile != null) _titleMapBreachTactile.SetActiveChoice(breachSelected);
            if (_titleMapKillhouseTactile != null) _titleMapKillhouseTactile.SetActiveChoice(!breachSelected);

            if (_pauseMapBreachTactile != null) _pauseMapBreachTactile.SetActiveChoice(pauseBreachActive);
            if (_pauseMapKillhouseTactile != null) _pauseMapKillhouseTactile.SetActiveChoice(!pauseBreachActive);

            if (_titleSectorTagText != null)
            {
                _titleSectorTagText.text = TacOpsLoc.Get(breachSelected ? LocKey.TitleSectorTagBreach : LocKey.TitleSectorTag);
            }
            if (_titleMainText != null)
            {
                _titleMainText.text = TacOpsLoc.Get(breachSelected ? LocKey.TitleMainBreach : LocKey.TitleMain);
            }
            if (_titleSubtitleText != null)
            {
                _titleSubtitleText.text = TacOpsLoc.Get(breachSelected ? LocKey.TitleSubtitleBreach : LocKey.TitleSubtitle);
            }
        }

        private void OnOpenLoadoutClicked()
        {
            _isSettingsOpen = false;
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.OpenLoadout();
            }
            else
            {
                TransitionLocalFallback(GameState.Loadout);
            }
            RefreshLoadoutVisuals();
        }

        private void OnOpenSettingsClicked()
        {
            OpenSettings();
        }

        private void OnApplyAndCloseSettingsClicked()
        {
            PushSettingsLive();
            CloseSettings();
            if (_settingsReturnState == GameState.Title && _currentState != GameState.Title)
            {
                OnReturnToTitleClicked();
            }
        }

        private void OnResetSettingsClicked()
        {
            _settings = UserSettingsData.Default;
            TacOpsLoc.SetLanguage(_settings.Language);
            RefreshSettingsControls();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void OnResumeClicked()
        {
            _isSettingsOpen = false;
#if UNITY_WEBGL && !UNITY_EDITOR
            RequestWebGlPointerLockImmediate();
#endif
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.ResumeGame();
            }
            else
            {
                TransitionLocalFallback(GameState.Playing);
            }
        }

        private void OnRedeployClicked()
        {
            _isSettingsOpen = false;
#if UNITY_WEBGL && !UNITY_EDITOR
            RequestWebGlPointerLockImmediate();
#endif
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
                loop.Redeploy();
            }
            else
            {
                TransitionLocalFallback(GameState.Playing);
            }
        }

        private void OnReturnToTitleClicked()
        {
            _isSettingsOpen = false;
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.ReturnToTitle();
            }
            else
            {
                TransitionLocalFallback(GameState.Title);
            }
            RefreshTitlePersonalBest();
        }

        private void OnQuitClicked()
        {
            SavePersistedSettings();
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.QuitApplication();
            }
            else
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private void SelectPrimaryWeapon(WeaponId weapon)
        {
            _loadout.PrimaryWeapon = weapon;
            _loadout.SecondaryWeapon = WeaponId.M1911;
            _loadout.StartingFrags = 2;

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
            }
            else
            {
                TacOpsEvents.RaiseLoadoutChanged(_loadout);
            }

            RefreshLoadoutVisuals();
        }

        private void SelectReticleColor(ReticleColorOption colorOpt)
        {
            _loadout.ReticleColor = colorOpt;
            _settings.ReticleColor = colorOpt;

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
                loop.ApplySettings(_settings);
            }
            else
            {
                TacOpsEvents.RaiseLoadoutChanged(_loadout);
                TacOpsEvents.RaiseSettingsChanged(_settings);
            }

            SavePersistedSettings();
            RefreshLoadoutVisuals();
        }

        // --- Settings Slider & Toggle Callbacks ---

        private void OnLanguageToggleClicked()
        {
            _settings.Language = _settings.Language == GameLanguage.ZhCn ? GameLanguage.EnUs : GameLanguage.ZhCn;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            TacOpsLoc.SetLanguage(_settings.Language);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void OnAutoReloadChanged(bool enabled)
        {
            if (_suppressUiCallbacks) return;
            _settings.AutoReload = enabled;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void OnSensChanged(float val)
        {
            if (_suppressUiCallbacks) return;
            _settings.MouseSensitivity = Mathf.Clamp(val, 0.2f, 3.0f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void OnAdsChanged(float val)
        {
            if (_suppressUiCallbacks) return;
            _settings.AdsSensitivityMultiplier = Mathf.Clamp(val, 0.25f, 1.25f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void OnFovChanged(float val)
        {
            if (_suppressUiCallbacks) return;
            _settings.FieldOfView = Mathf.Clamp(Mathf.Round(val), 70f, 100f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void OnInvertYChanged(bool inverted)
        {
            if (_suppressUiCallbacks) return;
            _settings.InvertY = inverted;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void OnMasterVolChanged(float val)
        {
            if (_suppressUiCallbacks) return;
            _settings.MasterVolume = Mathf.Clamp01(val);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void OnSfxVolChanged(float val)
        {
            if (_suppressUiCallbacks) return;
            _settings.SfxVolume = Mathf.Clamp01(val);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void OnMusicVolChanged(float val)
        {
            if (_suppressUiCallbacks) return;
            _settings.MusicVolume = Mathf.Clamp01(val);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void PushSettingsLive()
        {
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.ApplySettings(_settings);
            }
            else
            {
                TacOpsEvents.RaiseSettingsChanged(_settings);
            }
            TacOpsServices.Audio?.ApplySettings(_settings);
        }

        // --- Phase 10A Match Config & Armory Shop Actions ---

        private void StepBotCount(int delta)
        {
            TacOpsMatchSettings.StepBotCount(delta);
            RefreshMatchConfigVisuals();
        }

        private void SelectBotDifficulty(BotDifficulty difficulty)
        {
            TacOpsMatchSettings.SetDifficulty(difficulty);
            RefreshMatchConfigVisuals();
        }

        private void SelectWeaponMode(WeaponProgressionMode mode)
        {
            TacOpsMatchSettings.SetWeaponMode(mode);
            RefreshMatchConfigVisuals();
        }

        private void OnPauseWeaponModeClicked()
        {
            if (TacOpsMatchSettings.IsFullArsenalUnlocked)
            {
                // In Pause menu, allow switching back to Economy for next match, or keep full arsenal unlocked cleanly
                TacOpsMatchSettings.SetWeaponMode(WeaponProgressionMode.EconomyBuy);
                RefreshMatchConfigVisuals();
                return;
            }

            IArmoryShopController shop = TacOpsServices.ArmoryShop;
            if (shop != null)
            {
                shop.UnlockFullArsenalLive();
            }
            else
            {
                TacOpsMatchSettings.SetWeaponMode(WeaponProgressionMode.FullArsenalUnlocked);
            }
            RefreshMatchConfigVisuals();
        }

        private void OnArmoryUnlockAllClicked()
        {
            if (!_isArmoryOpen)
            {
                return;
            }

            if (TacOpsMatchSettings.IsFullArsenalUnlocked)
            {
                ShowArmoryFeedback(TacOpsLoc.Get(LocKey.ArmoryUnlockAllActive), isSuccess: true);
                return;
            }

            IArmoryShopController shop = TacOpsServices.ArmoryShop;
            if (shop != null)
            {
                shop.UnlockFullArsenalLive();
            }
            else
            {
                TacOpsMatchSettings.SetWeaponMode(WeaponProgressionMode.FullArsenalUnlocked);
            }

            ShowArmoryFeedback(TacOpsLoc.Get(LocKey.ArmoryUnlockAllActive), isSuccess: true);
            RefreshMatchConfigVisuals();
            RefreshArmoryVisuals();
        }

        private void RefreshMatchConfigVisuals()
        {
            int bots = TacOpsMatchSettings.BotCount;
            if (_botCountValueText != null)
            {
                _botCountValueText.text = TacOpsLoc.Format(LocKey.MatchBotCountValueFormat, bots);
            }
            if (_botCountMinusButton != null)
            {
                _botCountMinusButton.interactable = bots > TacOpsMatchSettings.MinBotCount;
            }
            if (_botCountPlusButton != null)
            {
                _botCountPlusButton.interactable = bots < TacOpsMatchSettings.MaxBotCount;
            }

            BotDifficulty diff = TacOpsMatchSettings.Difficulty;
            if (_diffRecruitTactile != null) _diffRecruitTactile.SetActiveChoice(diff == BotDifficulty.Recruit);
            if (_diffVeteranTactile != null) _diffVeteranTactile.SetActiveChoice(diff == BotDifficulty.Veteran);
            if (_diffEliteTactile != null) _diffEliteTactile.SetActiveChoice(diff == BotDifficulty.Elite);
            if (_diffMasterTactile != null) _diffMasterTactile.SetActiveChoice(diff == BotDifficulty.Master);

            bool fullArsenal = TacOpsMatchSettings.IsFullArsenalUnlocked;
            if (_weaponModeEconomyTactile != null) _weaponModeEconomyTactile.SetActiveChoice(!fullArsenal);
            if (_weaponModeFullTactile != null) _weaponModeFullTactile.SetActiveChoice(fullArsenal);

            if (_pauseWeaponModeLabel != null)
            {
                _pauseWeaponModeLabel.text = TacOpsLoc.Get(fullArsenal ? LocKey.PauseFullArsenalActive : LocKey.PauseToggleWeaponMode);
            }
            if (_pauseWeaponModeTactile != null)
            {
                _pauseWeaponModeTactile.SetActiveChoice(fullArsenal);
            }

            if (_armoryUnlockAllLabel != null)
            {
                _armoryUnlockAllLabel.text = TacOpsLoc.Get(fullArsenal ? LocKey.ArmoryUnlockAllActive : LocKey.ArmoryUnlockAllBtn);
            }
            if (_armoryUnlockAllTactile != null)
            {
                _armoryUnlockAllTactile.SetActiveChoice(fullArsenal);
            }
        }

        private void OnArmoryCloseClicked()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            RequestWebGlPointerLockImmediate();
#endif
            IArmoryShopController shop = TacOpsServices.ArmoryShop;
            if (shop != null)
            {
                shop.CloseShop();
            }
            else
            {
                _isArmoryOpen = false;
                TacOpsEvents.RaiseArmoryOpenChanged(false);
                SyncCursorLock();
            }
        }

        private void OnArmoryItemClicked(ArmoryItemId itemId)
        {
            if (!_isArmoryOpen)
            {
                return;
            }

            IArmoryShopController shop = TacOpsServices.ArmoryShop;
            if (shop == null)
            {
                ShowArmoryFeedback(TacOpsLoc.Get(LocKey.ArmoryFeedbackUnavailable), isSuccess: false);
                return;
            }

            bool purchased = shop.TryPurchase(itemId, out string feedbackKey);
            string msg = TacOpsLoc.GetArmoryFeedback(feedbackKey, out bool isSuccess);
            bool ok = purchased || isSuccess;

            if (ok)
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.ResupplyPickup, 0.92f);
            }
            else
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.75f);
            }

            ShowArmoryFeedback(msg, ok);
            RefreshArmoryVisuals();
        }

        private void ShowArmoryFeedback(string message, bool isSuccess)
        {
            _armoryFeedbackTimer = 1.85f;
            if (_armoryFeedbackText != null)
            {
                _armoryFeedbackText.text = message;
                _armoryFeedbackText.color = isSuccess
                    ? new Color(0.28f, 0.94f, 0.52f, 1f)
                    : TacOpsPalette.AccentAmber;
            }
            if (_armoryFeedbackBg != null)
            {
                _armoryFeedbackBg.color = isSuccess
                    ? new Color(0.055f, 0.185f, 0.105f, 0.94f)
                    : new Color(0.210f, 0.115f, 0.045f, 0.94f);
            }
            if (_armoryFeedbackGroup != null)
            {
                _armoryFeedbackGroup.alpha = 1f;
            }
        }

        private void RefreshArmoryVisuals()
        {
            IArmoryShopController shop = TacOpsServices.ArmoryShop;
            int credits = shop != null ? shop.Credits : _latestFfa.Credits;

            if (_armoryCreditsText != null)
            {
                _armoryCreditsText.text = TacOpsLoc.Format(LocKey.ArmoryCreditsLabelFormat, credits);
            }

            bool fullArsenal = TacOpsMatchSettings.IsFullArsenalUnlocked;
            if (_armoryUnlockAllLabel != null)
            {
                _armoryUnlockAllLabel.text = TacOpsLoc.Get(fullArsenal ? LocKey.ArmoryUnlockAllActive : LocKey.ArmoryUnlockAllBtn);
            }
            if (_armoryUnlockAllTactile != null)
            {
                _armoryUnlockAllTactile.SetActiveChoice(fullArsenal);
            }

            if (_armoryCards == null)
            {
                return;
            }

            for (int i = 0; i < _armoryCards.Length; i++)
            {
                ArmoryCardSlot card = _armoryCards[i];
                if (card == null) continue;

                int cost = shop != null ? shop.GetItemCost(card.ItemId) : GetDefaultArmoryCost(card.ItemId);
                bool ownedWeapon = IsArmoryWeaponOwned(card.ItemId, shop);
                bool armorFull = IsArmoryArmorFull(card.ItemId, shop);
                bool affordable = credits >= cost;

                if (card.CategoryTagText != null)
                {
                    card.CategoryTagText.text = GetArmoryCategoryLabel(card.ItemId);
                }

                if (card.TitleText != null)
                {
                    int slotNum = GetArmoryWeaponSlotNumber(card.ItemId);
                    card.TitleText.text = slotNum > 0
                        ? $"[{slotNum}] {GetArmoryItemTitle(card.ItemId)}"
                        : GetArmoryItemTitle(card.ItemId);
                }
                if (card.DescText != null)
                {
                    card.DescText.text = GetArmoryItemDesc(card.ItemId);
                }

                bool showBadge = ownedWeapon || armorFull;
                if (card.OwnedBadge != null)
                {
                    card.OwnedBadge.SetActive(showBadge);
                    if (showBadge && card.OwnedBadgeText != null)
                    {
                        card.OwnedBadgeText.text = ownedWeapon
                            ? TacOpsLoc.Get(LocKey.ArmoryOwnedTag)
                            : TacOpsLoc.Get(LocKey.ArmoryFullTag);
                    }
                }

                if (card.PriceText != null)
                {
                    if (showBadge && card.OwnedBadge != null)
                    {
                        // Avoid duplicate "已拥有 / 已满级" label alongside the cyan OwnedBadge pill
                        card.PriceText.text = string.Empty;
                    }
                    else if (ownedWeapon)
                    {
                        card.PriceText.text = TacOpsLoc.Get(LocKey.ArmoryOwnedTag);
                        card.PriceText.color = TacOpsPalette.FriendlyCyan;
                    }
                    else if (armorFull)
                    {
                        card.PriceText.text = TacOpsLoc.Get(LocKey.ArmoryFullTag);
                        card.PriceText.color = TacOpsPalette.FriendlyCyan;
                    }
                    else
                    {
                        card.PriceText.text = TacOpsLoc.Format(LocKey.ArmoryCostFormat, cost);
                        card.PriceText.color = affordable ? TacOpsPalette.AccentAmber : TacOpsPalette.ThreatCrimson;
                    }
                }

                if (card.Tactile != null)
                {
                    card.Tactile.SetActiveChoice(ownedWeapon);
                }
            }
        }

        private bool IsArmoryWeaponOwned(ArmoryItemId itemId, IArmoryShopController shop)
        {
            if (itemId != ArmoryItemId.HandCannonHc50
                && itemId != ArmoryItemId.SmgPdw7
                && itemId != ArmoryItemId.ShotgunB12
                && itemId != ArmoryItemId.CarbineVx4
                && itemId != ArmoryItemId.HeavyRifleKr76
                && itemId != ArmoryItemId.LmgMg55
                && itemId != ArmoryItemId.SniperSr7)
            {
                return false;
            }
            if (TacOpsMatchSettings.IsFullArsenalUnlocked)
            {
                return true;
            }
            if (shop != null)
            {
                return shop.IsItemOwned(itemId);
            }
            switch (itemId)
            {
                case ArmoryItemId.HandCannonHc50: return _latestFfa.HasHc50;
                case ArmoryItemId.SmgPdw7:        return _latestFfa.HasSmg;
                case ArmoryItemId.ShotgunB12:     return _latestFfa.HasShotgun;
                case ArmoryItemId.CarbineVx4:     return _latestFfa.HasCarbine;
                case ArmoryItemId.HeavyRifleKr76: return _latestFfa.HasKr76;
                case ArmoryItemId.LmgMg55:        return _latestFfa.HasMg55;
                case ArmoryItemId.SniperSr7:      return _latestFfa.HasSr7;
                default:                          return false;
            }
        }

        private bool IsArmoryArmorFull(ArmoryItemId itemId, IArmoryShopController shop)
        {
            if (itemId != ArmoryItemId.BodyArmorLight && itemId != ArmoryItemId.BodyArmorHeavy && itemId != ArmoryItemId.HelmetArmor)
            {
                return false;
            }
            if (shop != null)
            {
                return shop.IsItemOwned(itemId);
            }
            switch (itemId)
            {
                case ArmoryItemId.BodyArmorLight:
                    return _latestArmor.BodyArmor >= 49.5f;
                case ArmoryItemId.BodyArmorHeavy:
                    return _latestArmor.MaxBodyArmor > 0.1f && _latestArmor.BodyArmor >= _latestArmor.MaxBodyArmor - 0.5f;
                case ArmoryItemId.HelmetArmor:
                    return _latestArmor.MaxHelmetArmor > 0.1f && _latestArmor.HelmetArmor >= _latestArmor.MaxHelmetArmor - 0.5f;
                default:
                    return false;
            }
        }

        private static int GetDefaultArmoryCost(ArmoryItemId itemId)
        {
            switch (itemId)
            {
                case ArmoryItemId.AmmoAndGrenades: return 150;
                case ArmoryItemId.BodyArmorLight:  return 300;
                case ArmoryItemId.HelmetArmor:     return 400;
                case ArmoryItemId.BodyArmorHeavy:  return 600;
                case ArmoryItemId.HandCannonHc50:  return 650;
                case ArmoryItemId.SmgPdw7:         return 900;
                case ArmoryItemId.ShotgunB12:      return 1100;
                case ArmoryItemId.CarbineVx4:      return 1400;
                case ArmoryItemId.HeavyRifleKr76:  return 1600;
                case ArmoryItemId.LmgMg55:         return 2100;
                case ArmoryItemId.SniperSr7:       return 2400;
                default:                           return 300;
            }
        }

        private static int GetArmoryWeaponSlotNumber(ArmoryItemId itemId)
        {
            switch (itemId)
            {
                case ArmoryItemId.HandCannonHc50: return 2;
                case ArmoryItemId.SmgPdw7:        return 3;
                case ArmoryItemId.ShotgunB12:     return 4;
                case ArmoryItemId.CarbineVx4:     return 5;
                case ArmoryItemId.HeavyRifleKr76: return 6;
                case ArmoryItemId.LmgMg55:        return 7;
                case ArmoryItemId.SniperSr7:      return 8;
                default:                          return 0;
            }
        }

        private static string GetArmoryCategoryLabel(ArmoryItemId itemId)
        {
            switch (itemId)
            {
                case ArmoryItemId.HandCannonHc50: return TacOpsLoc.Get(LocKey.CatPistol);
                case ArmoryItemId.SmgPdw7:        return TacOpsLoc.Get(LocKey.CatSmg);
                case ArmoryItemId.ShotgunB12:     return TacOpsLoc.Get(LocKey.CatShotgun);
                case ArmoryItemId.CarbineVx4:
                case ArmoryItemId.HeavyRifleKr76: return TacOpsLoc.Get(LocKey.CatAssaultRifle);
                case ArmoryItemId.LmgMg55:        return TacOpsLoc.Get(LocKey.CatLmg);
                case ArmoryItemId.SniperSr7:      return TacOpsLoc.Get(LocKey.CatSniper);
                default:                          return string.Empty;
            }
        }

        private static string GetArmoryItemTitle(ArmoryItemId itemId)
        {
            switch (itemId)
            {
                case ArmoryItemId.AmmoAndGrenades: return TacOpsLoc.Get(LocKey.ArmoryItemAmmoName);
                case ArmoryItemId.HandCannonHc50:  return TacOpsLoc.Get(LocKey.ArmoryItemHc50Name);
                case ArmoryItemId.SmgPdw7:         return TacOpsLoc.Get(LocKey.ArmoryItemSmgName);
                case ArmoryItemId.ShotgunB12:      return TacOpsLoc.Get(LocKey.ArmoryItemShotgunName);
                case ArmoryItemId.CarbineVx4:      return TacOpsLoc.Get(LocKey.ArmoryItemCarbineName);
                case ArmoryItemId.HeavyRifleKr76:  return TacOpsLoc.Get(LocKey.ArmoryItemKr76Name);
                case ArmoryItemId.LmgMg55:         return TacOpsLoc.Get(LocKey.ArmoryItemMg55Name);
                case ArmoryItemId.SniperSr7:       return TacOpsLoc.Get(LocKey.ArmoryItemSr7Name);
                case ArmoryItemId.BodyArmorLight:  return TacOpsLoc.Get(LocKey.ArmoryItemLightArmorName);
                case ArmoryItemId.BodyArmorHeavy:  return TacOpsLoc.Get(LocKey.ArmoryItemHeavyArmorName);
                case ArmoryItemId.HelmetArmor:     return TacOpsLoc.Get(LocKey.ArmoryItemHelmetName);
                default:                           return itemId.ToString();
            }
        }

        private static string GetArmoryItemDesc(ArmoryItemId itemId)
        {
            switch (itemId)
            {
                case ArmoryItemId.AmmoAndGrenades: return TacOpsLoc.Get(LocKey.ArmoryItemAmmoDesc);
                case ArmoryItemId.HandCannonHc50:  return TacOpsLoc.Get(LocKey.ArmoryItemHc50Desc);
                case ArmoryItemId.SmgPdw7:         return TacOpsLoc.Get(LocKey.ArmoryItemSmgDesc);
                case ArmoryItemId.ShotgunB12:      return TacOpsLoc.Get(LocKey.ArmoryItemShotgunDesc);
                case ArmoryItemId.CarbineVx4:      return TacOpsLoc.Get(LocKey.ArmoryItemCarbineDesc);
                case ArmoryItemId.HeavyRifleKr76:  return TacOpsLoc.Get(LocKey.ArmoryItemKr76Desc);
                case ArmoryItemId.LmgMg55:         return TacOpsLoc.Get(LocKey.ArmoryItemMg55Desc);
                case ArmoryItemId.SniperSr7:       return TacOpsLoc.Get(LocKey.ArmoryItemSr7Desc);
                case ArmoryItemId.BodyArmorLight:  return TacOpsLoc.Get(LocKey.ArmoryItemLightArmorDesc);
                case ArmoryItemId.BodyArmorHeavy:  return TacOpsLoc.Get(LocKey.ArmoryItemHeavyArmorDesc);
                case ArmoryItemId.HelmetArmor:     return TacOpsLoc.Get(LocKey.ArmoryItemHelmetDesc);
                default:                           return string.Empty;
            }
        }

        // --- Per-Frame Unscaled Fade & Slide Loop ---

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (_isArmoryOpen && _currentState == GameState.Playing && !_isSettingsOpen)
                {
                    if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.HandCannonHc50);
                    else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.SmgPdw7);
                    else if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.ShotgunB12);
                    else if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.CarbineVx4);
                    else if (kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.HeavyRifleKr76);
                    else if (kb.digit7Key.wasPressedThisFrame || kb.numpad7Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.LmgMg55);
                    else if (kb.digit8Key.wasPressedThisFrame || kb.numpad8Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.SniperSr7);
                    else if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.AmmoAndGrenades);
                    else if (TacOpsServices.ArmoryShop == null && (kb.escapeKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame))
                    {
                        OnArmoryCloseClicked();
                    }
                }
                else if (kb.escapeKey.wasPressedThisFrame)
                {
                    if (_isSettingsOpen)
                    {
                        TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
                        OnApplyAndCloseSettingsClicked();
                    }
                    else if (_currentState == GameState.Loadout)
                    {
                        TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
                        OnReturnToTitleClicked();
                    }
                }
#if UNITY_WEBGL && !UNITY_EDITOR
                else if (_isSettingsOpen && (kb.pKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
                {
                    TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
                    OnApplyAndCloseSettingsClicked();
                }
#endif
            }

            float udt = Time.unscaledDeltaTime;
            float rate = 1f / FadeDuration;

#if UNITY_WEBGL && !UNITY_EDITOR
            UpdateWebGlPointerLockHint(udt);
#endif

            if (_armoryFeedbackTimer > 0f)
            {
                _armoryFeedbackTimer = Mathf.Max(0f, _armoryFeedbackTimer - udt);
                if (_armoryFeedbackGroup != null)
                {
                    _armoryFeedbackGroup.alpha = _armoryFeedbackTimer < 0.35f
                        ? Mathf.Clamp01(_armoryFeedbackTimer / 0.35f)
                        : 1f;
                }
            }
            else if (_armoryFeedbackGroup != null && _armoryFeedbackGroup.alpha > 0f)
            {
                _armoryFeedbackGroup.alpha = 0f;
            }

            bool showTitle = !_isSettingsOpen && _currentState == GameState.Title;
            bool showLoadout = !_isSettingsOpen && _currentState == GameState.Loadout;
            bool showPause = !_isSettingsOpen && _currentState == GameState.Paused;
            bool showSettings = _isSettingsOpen;
            bool showAfterAction = !_isSettingsOpen && (_currentState == GameState.Victory || _currentState == GameState.Defeat);
            bool showArmory = !_isSettingsOpen && _isArmoryOpen && _currentState == GameState.Playing;

            TickPanel(_titleScreen, showTitle, udt, rate);
            TickPanel(_loadoutScreen, showLoadout, udt, rate);
            TickPanel(_pauseScreen, showPause, udt, rate);
            TickPanel(_settingsScreen, showSettings, udt, rate);
            TickPanel(_afterActionScreen, showAfterAction, udt, rate);
            TickPanel(_armoryScreen, showArmory, udt, rate);

            float targetScrim = 0f;
            if (showPause || showSettings || showAfterAction) targetScrim = 0.72f;
            else if (showArmory) targetScrim = 0.54f;
            else if (showLoadout) targetScrim = 0.44f;

            _scrimAlpha = Mathf.MoveTowards(_scrimAlpha, targetScrim, udt * rate);
            if (_modalScrimGroup != null)
            {
                bool scrimActive = _scrimAlpha > 0.002f;
                if (_modalScrimGroup.gameObject.activeSelf != scrimActive)
                {
                    _modalScrimGroup.gameObject.SetActive(scrimActive);
                }
                _modalScrimGroup.alpha = _scrimAlpha;
                _modalScrimGroup.blocksRaycasts = scrimActive;
                _modalScrimGroup.interactable = false;
            }
        }

        private static void TickPanel(ScreenPanel panel, bool visible, float udt, float rate)
        {
            if (panel == null || panel.Root == null || panel.Group == null) return;

            if (visible && !panel.Root.activeSelf)
            {
                panel.Root.SetActive(true);
            }

            float target = visible ? 1f : 0f;
            panel.Alpha = Mathf.MoveTowards(panel.Alpha, target, udt * rate);
            float eased = 1f - Mathf.Pow(1f - panel.Alpha, 3f);

            panel.Group.alpha = panel.Alpha;
            panel.Group.interactable = visible && panel.Alpha > 0.55f;
            panel.Group.blocksRaycasts = visible && panel.Alpha > 0.1f;

            if (panel.SlideRect != null)
            {
                panel.SlideRect.anchoredPosition = Vector2.Lerp(
                    panel.RestingPosition + panel.HiddenOffset,
                    panel.RestingPosition,
                    eased);
            }

            if (!visible && panel.Alpha <= 0.001f && panel.Root.activeSelf)
            {
                panel.Root.SetActive(false);
            }
        }

        private void SnapPanelStates()
        {
            bool showTitle = !_isSettingsOpen && _currentState == GameState.Title;
            bool showLoadout = !_isSettingsOpen && _currentState == GameState.Loadout;
            bool showPause = !_isSettingsOpen && _currentState == GameState.Paused;
            bool showSettings = _isSettingsOpen;
            bool showAfterAction = !_isSettingsOpen && (_currentState == GameState.Victory || _currentState == GameState.Defeat);
            bool showArmory = !_isSettingsOpen && _isArmoryOpen && _currentState == GameState.Playing;

            SnapPanel(_titleScreen, showTitle);
            SnapPanel(_loadoutScreen, showLoadout);
            SnapPanel(_pauseScreen, showPause);
            SnapPanel(_settingsScreen, showSettings);
            SnapPanel(_afterActionScreen, showAfterAction);
            SnapPanel(_armoryScreen, showArmory);

            _scrimAlpha = (showPause || showSettings || showAfterAction) ? 0.72f
                : (showArmory ? 0.54f : (showLoadout ? 0.44f : 0f));
            if (_modalScrimGroup != null)
            {
                bool active = _scrimAlpha > 0.002f;
                _modalScrimGroup.gameObject.SetActive(active);
                _modalScrimGroup.alpha = _scrimAlpha;
                _modalScrimGroup.blocksRaycasts = active;
            }
        }

        private static void SnapPanel(ScreenPanel panel, bool visible)
        {
            if (panel == null || panel.Root == null || panel.Group == null) return;
            panel.Alpha = visible ? 1f : 0f;
            panel.Root.SetActive(visible);
            panel.Group.alpha = panel.Alpha;
            panel.Group.interactable = visible;
            panel.Group.blocksRaycasts = visible;
            if (panel.SlideRect != null)
            {
                panel.SlideRect.anchoredPosition = visible
                    ? panel.RestingPosition
                    : panel.RestingPosition + panel.HiddenOffset;
            }
        }

        private void SyncCursorLock()
        {
            bool menuOpen = _isSettingsOpen || _isArmoryOpen || _currentState != GameState.Playing;
            if (menuOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private static void RequestWebGlPointerLockImmediate()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void EnsureWebGlPointerLockHintBuilt()
        {
            if (_webGlLockHintRoot != null)
            {
                return;
            }

            Canvas hostCanvas = GetComponentInParent<Canvas>();
            if (hostCanvas == null)
            {
                hostCanvas = FindAnyObjectByType<Canvas>();
            }
            if (hostCanvas == null)
            {
                return;
            }

            _webGlLockHintRoot = new GameObject("WebGL_PointerLockHint", typeof(RectTransform), typeof(CanvasGroup), typeof(UnityEngine.UI.Image));
            RectTransform rt = _webGlLockHintRoot.GetComponent<RectTransform>();
            rt.SetParent(hostCanvas.transform, false);
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -108f);
            rt.sizeDelta = new Vector2(460f, 38f);

            UnityEngine.UI.Image bg = _webGlLockHintRoot.GetComponent<UnityEngine.UI.Image>();
            bg.color = new Color(0.05f, 0.07f, 0.10f, 0.84f);
            bg.raycastTarget = false;

            _webGlLockHintGroup = _webGlLockHintRoot.GetComponent<CanvasGroup>();
            _webGlLockHintGroup.alpha = 0f;
            _webGlLockHintGroup.interactable = false;
            _webGlLockHintGroup.blocksRaycasts = false;

            GameObject textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            RectTransform textRt = textGo.GetComponent<RectTransform>();
            textRt.SetParent(rt, false);
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(14f, 4f);
            textRt.offsetMax = new Vector2(-14f, -4f);

            TextMeshProUGUI tmp = textGo.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset sharedFont = _pauseTelemetryText != null ? _pauseTelemetryText.font : TMP_Settings.defaultFontAsset;
            if (sharedFont != null)
            {
                tmp.font = sharedFont;
            }
            tmp.fontSize = 16f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = TacOpsPalette.AccentAmber;
            tmp.raycastTarget = false;
            _webGlLockHintText = tmp;

            _webGlLockHintRoot.SetActive(false);
        }

        private void UpdateWebGlPointerLockHint(float udt)
        {
            bool waitingForLock = _currentState == GameState.Playing
                && !_isArmoryOpen
                && !_isSettingsOpen
                && Cursor.lockState != CursorLockMode.Locked;

            if (waitingForLock)
            {
                _webGlUnlockedDuration += udt;
            }
            else
            {
                _webGlUnlockedDuration = 0f;
            }

            bool showHint = waitingForLock && _webGlUnlockedDuration >= 0.25f;
            if (showHint && _webGlLockHintRoot == null)
            {
                EnsureWebGlPointerLockHintBuilt();
            }

            if (_webGlLockHintRoot == null || _webGlLockHintGroup == null)
            {
                return;
            }

            if (showHint)
            {
                if (!_webGlLockHintRoot.activeSelf)
                {
                    _webGlLockHintRoot.SetActive(true);
                }

                if (_webGlLockHintText != null)
                {
                    _webGlLockHintText.text = TacOpsLoc.CurrentLanguage == GameLanguage.EnUs
                        ? "CLICK TO LOCK AIM  |  [P] PAUSE"
                        : "点击继续行动  |  [P] 暂停";
                }

                _webGlLockHintGroup.alpha = Mathf.MoveTowards(_webGlLockHintGroup.alpha, 1f, udt * 6f);
            }
            else
            {
                _webGlLockHintGroup.alpha = 0f;
                if (_webGlLockHintRoot.activeSelf)
                {
                    _webGlLockHintRoot.SetActive(false);
                }
            }
        }
#endif

        private void TransitionLocalFallback(GameState next)
        {
            GameState prev = _currentState;
            _currentState = next;
            TacOpsEvents.RaiseGameStateChanged(prev, next);
            SyncCursorLock();
        }

        // --- Visual Refresh Helpers ---

        private void RefreshTitlePersonalBest()
        {
            int bestScore = PlayerPrefs.GetInt(PrefBestScore, 0);
            string bestGrade = PlayerPrefs.GetString(PrefBestGrade, "--");
            float bestTime = PlayerPrefs.GetFloat(PrefBestTime, 0f);

            if (_bestScoreValueText != null)
            {
                _bestScoreValueText.text = bestScore > 0 ? bestScore.ToString("N0") : TacOpsLoc.Get(LocKey.NoRecord);
            }
            if (_bestGradeValueText != null)
            {
                _bestGradeValueText.text = bestScore > 0 ? bestGrade : "--";
                _bestGradeValueText.color = GetGradeColor(bestGrade);
            }
            if (_bestTimeValueText != null)
            {
                _bestTimeValueText.text = bestTime > 0.5f ? FormatTime(bestTime) : "--:--";
            }
        }

        private void RefreshLoadoutVisuals()
        {
            bool m4Selected = _loadout.PrimaryWeapon != WeaponId.MP7;
            if (_loadoutM4Tactile != null) _loadoutM4Tactile.SetActiveChoice(m4Selected);
            if (_loadoutMp7Tactile != null) _loadoutMp7Tactile.SetActiveChoice(!m4Selected);
            if (_loadoutM4EquippedBadge != null) _loadoutM4EquippedBadge.SetActive(m4Selected);
            if (_loadoutMp7EquippedBadge != null) _loadoutMp7EquippedBadge.SetActive(!m4Selected);

            ReticleColorOption rc = _loadout.ReticleColor;
            if (_reticleAmberTactile != null) _reticleAmberTactile.SetActiveChoice(rc == ReticleColorOption.Amber);
            if (_reticleCrimsonTactile != null) _reticleCrimsonTactile.SetActiveChoice(rc == ReticleColorOption.Crimson);
            if (_reticleCyanTactile != null) _reticleCyanTactile.SetActiveChoice(rc == ReticleColorOption.Cyan);
            if (_reticleGreenTactile != null) _reticleGreenTactile.SetActiveChoice(rc == ReticleColorOption.Green);

            Color reticleCol = TacOpsPalette.GetReticleColor(rc);
            if (_reticlePreviewDot != null) _reticlePreviewDot.color = reticleCol;
            Color prongCol = Color.Lerp(TacOpsPalette.HudTextPrimary, reticleCol, 0.45f);
            for (int i = 0; i < _reticlePreviewProngs.Length; i++)
            {
                if (_reticlePreviewProngs[i] != null) _reticlePreviewProngs[i].color = prongCol;
            }
            if (_reticleSelectedLabel != null)
            {
                _reticleSelectedLabel.text = TacOpsLoc.Format(LocKey.ActiveOpticFormat, TacOpsLoc.GetReticleColorName(rc));
                _reticleSelectedLabel.color = reticleCol;
            }
        }

        private void RefreshPauseTelemetry()
        {
            if (_pauseTelemetryText == null) return;
            if (_hasFfaState)
            {
                _pauseTelemetryText.text = TacOpsLoc.Format(
                    LocKey.PauseFfaTelemetryFormat,
                    _latestFfa.Credits,
                    _latestFfa.Kills,
                    _latestFfa.Deaths,
                    TacOpsLoc.GetDifficultyName(_latestFfa.Difficulty));
                return;
            }
            int w = Mathf.Max(1, _latestWave.WaveNumber);
            int tw = Mathf.Max(w, _latestWave.TotalWaves > 0 ? _latestWave.TotalWaves : 5);
            _pauseTelemetryText.text = TacOpsLoc.Format(LocKey.PauseTelemetryFormat, w, tw, _latestStats.Score, _latestStats.AccuracyPercent);
        }

        private void RefreshSettingsControls()
        {
            _suppressUiCallbacks = true;
            if (_autoReloadToggle != null) _autoReloadToggle.SetIsOnWithoutNotify(_settings.AutoReload);
            if (_sensSlider != null) _sensSlider.SetValueWithoutNotify(_settings.MouseSensitivity);
            if (_adsSlider != null) _adsSlider.SetValueWithoutNotify(_settings.AdsSensitivityMultiplier);
            if (_fovSlider != null) _fovSlider.SetValueWithoutNotify(_settings.FieldOfView);
            if (_invertYToggle != null) _invertYToggle.SetIsOnWithoutNotify(_settings.InvertY);
            if (_masterVolSlider != null) _masterVolSlider.SetValueWithoutNotify(_settings.MasterVolume);
            if (_sfxVolSlider != null) _sfxVolSlider.SetValueWithoutNotify(_settings.SfxVolume);
            if (_musicVolSlider != null) _musicVolSlider.SetValueWithoutNotify(_settings.MusicVolume);
            _suppressUiCallbacks = false;

            UpdateSettingsValueLabels();
        }

        private void UpdateSettingsValueLabels()
        {
            if (_languageValueText != null)
            {
                bool isZh = _settings.Language == GameLanguage.ZhCn;
                _languageValueText.text = isZh ? TacOpsLoc.Get(LocKey.LanguageZhCnName) : TacOpsLoc.Get(LocKey.LanguageEnUsName);
                _languageValueText.color = isZh ? TacOpsPalette.AccentAmber : TacOpsPalette.FriendlyCyan;
            }
            if (_autoReloadStateText != null)
            {
                _autoReloadStateText.text = _settings.AutoReload ? TacOpsLoc.Get(LocKey.StateOn) : TacOpsLoc.Get(LocKey.StateOff);
                _autoReloadStateText.color = _settings.AutoReload ? TacOpsPalette.AccentAmber : TacOpsPalette.HudTextMuted;
            }
            if (_autoReloadCheckBg != null)
            {
                _autoReloadCheckBg.color = _settings.AutoReload
                    ? TacOpsPalette.AccentAmber
                    : new Color(0.18f, 0.24f, 0.31f, 0.92f);
            }
            if (_sensValueText != null) _sensValueText.text = _settings.MouseSensitivity.ToString("0.00");
            if (_adsValueText != null) _adsValueText.text = _settings.AdsSensitivityMultiplier.ToString("0.00") + "x";
            if (_fovValueText != null) _fovValueText.text = Mathf.RoundToInt(_settings.FieldOfView) + "\u00B0";
            if (_invertYStateText != null)
            {
                _invertYStateText.text = _settings.InvertY ? TacOpsLoc.Get(LocKey.StateOn) : TacOpsLoc.Get(LocKey.StateOff);
                _invertYStateText.color = _settings.InvertY ? TacOpsPalette.AccentAmber : TacOpsPalette.HudTextMuted;
            }
            if (_invertYCheckBg != null)
            {
                _invertYCheckBg.color = _settings.InvertY
                    ? TacOpsPalette.AccentAmber
                    : new Color(0.18f, 0.24f, 0.31f, 0.92f);
            }
            if (_masterVolValueText != null) _masterVolValueText.text = Mathf.RoundToInt(_settings.MasterVolume * 100f) + "%";
            if (_sfxVolValueText != null) _sfxVolValueText.text = Mathf.RoundToInt(_settings.SfxVolume * 100f) + "%";
            if (_musicVolValueText != null) _musicVolValueText.text = Mathf.RoundToInt(_settings.MusicVolume * 100f) + "%";
        }

        private void PopulateAfterActionReport(MatchStats stats, bool recordBest = true)
        {
            bool victory = stats.Victory || _currentState == GameState.Victory;
            Color accent = victory ? TacOpsPalette.FriendlyCyan : TacOpsPalette.ThreatCrimson;

            if (_aarVerdictText != null)
            {
                _aarVerdictText.text = victory
                    ? TacOpsLoc.Get(LocKey.AarVerdictVictory)
                    : TacOpsLoc.Get(LocKey.AarVerdictDefeat);
                _aarVerdictText.color = accent;
            }
            if (_aarSubtitleText != null)
            {
                _aarSubtitleText.text = victory
                    ? TacOpsLoc.Get(LocKey.AarSubVictory)
                    : TacOpsLoc.Format(LocKey.AarSubDefeatFormat, Mathf.Max(1, stats.WavesCleared + 1));
            }
            if (_aarHeaderAccent != null) _aarHeaderAccent.color = accent;

            string grade = ComputePerformanceGrade(stats, victory);
            Color gradeCol = GetGradeColor(grade);
            if (_aarGradeText != null)
            {
                _aarGradeText.text = grade;
                _aarGradeText.color = gradeCol;
            }
            if (_aarGradeFrame != null)
            {
                _aarGradeFrame.color = Color.Lerp(TacOpsPalette.SteelDark, gradeCol, 0.28f);
            }

            if (_aarWavesValueText != null)
            {
                int totalWaves = Mathf.Max(1, stats.TotalWaves > 0 ? stats.TotalWaves : 5);
                int cleared = Mathf.Clamp(stats.WavesCleared, 0, totalWaves);
                _aarWavesValueText.text = TacOpsLoc.Format(LocKey.AarWavesClearedFormat, cleared, totalWaves);
            }

            int hsPct = stats.Kills > 0 ? Mathf.RoundToInt((stats.Headshots * 100f) / stats.Kills) : 0;
            if (_aarKillsValueText != null) _aarKillsValueText.text = stats.Kills.ToString();
            if (_aarHeadshotsValueText != null) _aarHeadshotsValueText.text = $"{stats.Headshots} ({hsPct}%)";
            if (_aarAccuracyValueText != null) _aarAccuracyValueText.text = $"{stats.AccuracyPercent:0.0}%";
            if (_aarStreakValueText != null) _aarStreakValueText.text = (TacOpsLoc.IsChinese ? "\u00D7" : "x") + stats.BestStreak;
            if (_aarTimeValueText != null) _aarTimeValueText.text = FormatTime(stats.ElapsedSeconds);
            if (_aarScoreValueText != null) _aarScoreValueText.text = stats.Score.ToString("N0");

            // Check & persist personal best
            int prevBest = PlayerPrefs.GetInt(PrefBestScore, 0);
            bool isNewBest = recordBest
                ? (stats.Score > prevBest && stats.Score > 0)
                : (stats.Score >= prevBest && stats.Score > 0);
            if (recordBest && isNewBest)
            {
                PlayerPrefs.SetInt(PrefBestScore, stats.Score);
                PlayerPrefs.SetString(PrefBestGrade, grade);
                PlayerPrefs.SetFloat(PrefBestTime, stats.ElapsedSeconds);
                PlayerPrefs.SetInt(PrefBestWave, stats.WavesCleared);
                PlayerPrefs.Save();
            }

            if (_aarNewBestBadge != null) _aarNewBestBadge.SetActive(isNewBest);
        }

        private static string ComputePerformanceGrade(in MatchStats stats, bool victory)
        {
            float hsRatio = stats.Kills > 0 ? (float)stats.Headshots / stats.Kills : 0f;
            float acc = stats.AccuracyPercent;

            if (!victory)
            {
                if (stats.WavesCleared == 0 && stats.Kills == 0) return "F";
                if (stats.Kills == 0 || stats.Score < 300) return "D";
                if (stats.WavesCleared >= 3 && acc >= 32f) return "B";
                return "C";
            }

            if (stats.Kills == 0 && stats.Score <= 0)
            {
                return "D";
            }

            float composite = 0f;
            composite += Mathf.Clamp(acc, 0f, 65f) * 0.65f;                       // up to ~42 pts
            composite += Mathf.Clamp01(hsRatio) * 28f;                             // up to 28 pts
            composite += Mathf.Clamp01(stats.BestStreak / 10f) * 15f;              // up to 15 pts
            composite += Mathf.Clamp01(stats.Score / 4500f) * 15f;                 // up to 15 pts
            if (stats.ElapsedSeconds > 1f && stats.ElapsedSeconds < 240f) composite += 8f;

            if (composite >= 76f) return "S";
            if (composite >= 56f) return "A";
            if (composite >= 38f) return "B";
            if (composite >= 18f) return "C";
            return "D";
        }

        private static Color GetGradeColor(string grade)
        {
            switch (grade)
            {
                case "S": return TacOpsPalette.AccentAmber;
                case "A": return TacOpsPalette.FriendlyCyan;
                case "B": return TacOpsPalette.HudTextPrimary;
                case "C": return TacOpsPalette.HudTextMuted;
                case "D": return new Color(0.92f, 0.48f, 0.24f, 1f);
                case "F": return TacOpsPalette.ThreatCrimson;
                default:  return TacOpsPalette.HudTextMuted;
            }
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int mins = total / 60;
            int secs = total % 60;
            return $"{mins:00}:{secs:00}";
        }

        // --- PlayerPrefs Settings Persistence ---

        private void LoadPersistedSettings()
        {
            UserSettingsData def = UserSettingsData.Default;
            int savedLang = PlayerPrefs.GetInt(PrefLanguage, (int)GameLanguage.ZhCn);
            _settings = new UserSettingsData
            {
                MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(PrefSens, def.MouseSensitivity), 0.2f, 3.0f),
                AdsSensitivityMultiplier = Mathf.Clamp(PlayerPrefs.GetFloat(PrefAdsMult, def.AdsSensitivityMultiplier), 0.25f, 1.25f),
                FieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat(PrefFov, def.FieldOfView), 70f, 100f),
                InvertY = PlayerPrefs.GetInt(PrefInvertY, def.InvertY ? 1 : 0) == 1,
                MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMasterVol, def.MasterVolume)),
                SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfxVol, def.SfxVolume)),
                MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMusicVol, def.MusicVolume)),
                ReticleColor = (ReticleColorOption)Mathf.Clamp(PlayerPrefs.GetInt(PrefReticle, (int)def.ReticleColor), 0, 3),
                Language = savedLang == (int)GameLanguage.EnUs ? GameLanguage.EnUs : GameLanguage.ZhCn,
                AutoReload = PlayerPrefs.GetInt(PrefAutoReload, def.AutoReload ? 1 : 0) == 1
            };
        }

        private void SavePersistedSettings()
        {
            PlayerPrefs.SetFloat(PrefSens, _settings.MouseSensitivity);
            PlayerPrefs.SetFloat(PrefAdsMult, _settings.AdsSensitivityMultiplier);
            PlayerPrefs.SetFloat(PrefFov, _settings.FieldOfView);
            PlayerPrefs.SetInt(PrefInvertY, _settings.InvertY ? 1 : 0);
            PlayerPrefs.SetFloat(PrefMasterVol, _settings.MasterVolume);
            PlayerPrefs.SetFloat(PrefSfxVol, _settings.SfxVolume);
            PlayerPrefs.SetFloat(PrefMusicVol, _settings.MusicVolume);
            PlayerPrefs.SetInt(PrefReticle, (int)_settings.ReticleColor);
            PlayerPrefs.SetInt(PrefLanguage, (int)_settings.Language);
            PlayerPrefs.SetInt(PrefAutoReload, _settings.AutoReload ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TacOps.Combat;
using TacOps.Contracts;
using TacOps.Core;
using TacOps.Player;
using TacOps.Weapons;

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
    public sealed partial class TacOpsShellController : MonoBehaviour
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
            public TMP_Text KeycapText;
            public UnityEngine.UI.Image WeaponIconImage;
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
        private const string PrefAmbienceVol = "TacOps_AmbienceVolume_v1";
        private const string PrefLegacyAmbienceVol = "TacOps_AmbienceVol_v1";
        private const string PrefWeaponAttachments = "TacOps_WeaponAttachments_v1";
        private const string PrefReticle = "TacOps_ReticleColor_v2";
        private const string PrefLanguage = "TacOps_Language_v1";
        private const string PrefAutoReload = "TacOps_AutoReload_v1";
        private const string PrefToggleAds = "TacOps_ToggleAds_v1";
        private const string PrefToggleCrouch = "TacOps_ToggleCrouch_v1";
        private const string PrefToggleLean = "TacOps_ToggleLean_v1";
        private const string PrefShortRmbTacStance = "TacOps_ShortRmbTacStance_v1";
        private const string PrefShowDamageNumbers = "TacOps_ShowDamageNumbers_v1";
        private const string PrefShowRadialReloadArc = "TacOps_ShowRadialReloadArc_v1";
        private const string PrefCrosshairStyle = "TacOps_CrosshairStyle_v1";
        private const string PrefCrosshairThickness = "TacOps_CrosshairThickness_v1";
        private const string PrefCrosshairOpacity = "TacOps_CrosshairOpacity_v1";
        private const string PrefGraphicsQuality = TacOpsGraphicsSettings.PrefKeyGraphicsQuality;
        private const string PrefTargetFpsLimit = TacOpsGraphicsSettings.PrefKeyTargetFpsLimit;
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
        [SerializeField] private TMP_Text _aarTagText;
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

        [Header("Phase 17 / v13 3rd Map, Match Limits & Expanded Settings")]
        [SerializeField] private UnityEngine.UI.Button _titleMapHarborButton;
        [SerializeField] private TacOpsTactileButton _titleMapHarborTactile;
        [SerializeField] private UnityEngine.UI.Button _pauseMapHarborButton;
        [SerializeField] private TacOpsTactileButton _pauseMapHarborTactile;
        [SerializeField] private UnityEngine.UI.Button[] _killTargetButtons = Array.Empty<UnityEngine.UI.Button>();
        [SerializeField] private TacOpsTactileButton[] _killTargetTactiles = Array.Empty<TacOpsTactileButton>();
        [SerializeField] private UnityEngine.UI.Button[] _timeLimitButtons = Array.Empty<UnityEngine.UI.Button>();
        [SerializeField] private TacOpsTactileButton[] _timeLimitTactiles = Array.Empty<TacOpsTactileButton>();
        [SerializeField] private UnityEngine.UI.Toggle _toggleAdsToggle;
        [SerializeField] private TMP_Text _toggleAdsStateText;
        [SerializeField] private UnityEngine.UI.Image _toggleAdsCheckBg;
        [SerializeField] private UnityEngine.UI.Toggle _toggleCrouchToggle;
        [SerializeField] private TMP_Text _toggleCrouchStateText;
        [SerializeField] private UnityEngine.UI.Image _toggleCrouchCheckBg;
        [SerializeField] private UnityEngine.UI.Toggle _toggleLeanToggle;
        [SerializeField] private TMP_Text _toggleLeanStateText;
        [SerializeField] private UnityEngine.UI.Image _toggleLeanCheckBg;
        [SerializeField] private UnityEngine.UI.Toggle _shortRmbTacStanceToggle;
        [SerializeField] private TMP_Text _shortRmbTacStanceStateText;
        [SerializeField] private UnityEngine.UI.Image _shortRmbTacStanceCheckBg;
        [SerializeField] private UnityEngine.UI.Button _crosshairClassicButton;
        [SerializeField] private UnityEngine.UI.Button _crosshairDotButton;
        [SerializeField] private UnityEngine.UI.Button _crosshairCompactButton;
        [SerializeField] private TacOpsTactileButton _crosshairClassicTactile;
        [SerializeField] private TacOpsTactileButton _crosshairDotTactile;
        [SerializeField] private TacOpsTactileButton _crosshairCompactTactile;
        [SerializeField] private UnityEngine.UI.Slider _crosshairThicknessSlider;
        [SerializeField] private TMP_Text _crosshairThicknessValueText;
        [SerializeField] private UnityEngine.UI.Slider _crosshairOpacitySlider;
        [SerializeField] private TMP_Text _crosshairOpacityValueText;
        [SerializeField] private UnityEngine.UI.Toggle _showDamageNumbersToggle;
        [SerializeField] private TMP_Text _showDamageNumbersStateText;
        [SerializeField] private UnityEngine.UI.Image _showDamageNumbersCheckBg;
        [SerializeField] private UnityEngine.UI.Toggle _showRadialReloadToggle;
        [SerializeField] private TMP_Text _showRadialReloadStateText;
        [SerializeField] private UnityEngine.UI.Image _showRadialReloadCheckBg;
        [SerializeField] private UnityEngine.UI.Image _settingsCrosshairPreviewDot;
        [SerializeField] private UnityEngine.UI.Image[] _settingsCrosshairPreviewProngs = Array.Empty<UnityEngine.UI.Image>();
        [SerializeField] private TMP_Text _settingsCrosshairPreviewLabel;
        [SerializeField] private bool _hasEmbeddedArmoryBackdrop;
        [SerializeField] private UnityEngine.UI.Button[] _qualityPresetButtons = Array.Empty<UnityEngine.UI.Button>();
        [SerializeField] private TacOpsTactileButton[] _qualityPresetTactiles = Array.Empty<TacOpsTactileButton>();
        [SerializeField] private UnityEngine.UI.Button[] _fpsLimitButtons = Array.Empty<UnityEngine.UI.Button>();
        [SerializeField] private TacOpsTactileButton[] _fpsLimitTactiles = Array.Empty<TacOpsTactileButton>();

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
        private WeaponHudState _latestWeaponState;
        private FfaMatchCompletedEvent _latestFfaCompleted;
        private KillhouseClearCompletedEvent _latestClearCompleted;
        private bool _hasFfaState;
        private bool _hasWeaponHudState;
        private bool _hasFfaCompleted;
        private bool _hasKillhouseClearCompleted;
        private bool _isControlsGuideOpen;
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

        public void WirePhase17V13Shell(
            UnityEngine.UI.Button titleMapHarborBtn,
            TacOpsTactileButton titleMapHarborTac,
            UnityEngine.UI.Button pauseMapHarborBtn,
            TacOpsTactileButton pauseMapHarborTac,
            UnityEngine.UI.Button[] killTargetBtns,
            TacOpsTactileButton[] killTargetTacs,
            UnityEngine.UI.Button[] timeLimitBtns,
            TacOpsTactileButton[] timeLimitTacs,
            UnityEngine.UI.Toggle toggleAdsToggle, TMP_Text toggleAdsStateText, UnityEngine.UI.Image toggleAdsCheckBg,
            UnityEngine.UI.Toggle toggleCrouchToggle, TMP_Text toggleCrouchStateText, UnityEngine.UI.Image toggleCrouchCheckBg,
            UnityEngine.UI.Toggle toggleLeanToggle, TMP_Text toggleLeanStateText, UnityEngine.UI.Image toggleLeanCheckBg,
            UnityEngine.UI.Button crosshairClassicBtn, TacOpsTactileButton crosshairClassicTac,
            UnityEngine.UI.Button crosshairDotBtn, TacOpsTactileButton crosshairDotTac,
            UnityEngine.UI.Button crosshairCompactBtn, TacOpsTactileButton crosshairCompactTac,
            UnityEngine.UI.Slider crosshairThicknessSlider, TMP_Text crosshairThicknessVal,
            UnityEngine.UI.Slider crosshairOpacitySlider, TMP_Text crosshairOpacityVal,
            UnityEngine.UI.Toggle showDamageNumbersToggle, TMP_Text showDamageNumbersStateText, UnityEngine.UI.Image showDamageNumbersCheckBg,
            UnityEngine.UI.Toggle showRadialReloadToggle, TMP_Text showRadialReloadStateText, UnityEngine.UI.Image showRadialReloadCheckBg,
            UnityEngine.UI.Image settingsCrosshairPreviewDot, UnityEngine.UI.Image[] settingsCrosshairPreviewProngs, TMP_Text settingsCrosshairPreviewLabel,
            bool hasEmbeddedArmoryBackdrop = true)
        {
            _titleMapHarborButton = titleMapHarborBtn;
            _titleMapHarborTactile = titleMapHarborTac;
            _pauseMapHarborButton = pauseMapHarborBtn;
            _pauseMapHarborTactile = pauseMapHarborTac;
            _killTargetButtons = killTargetBtns ?? Array.Empty<UnityEngine.UI.Button>();
            _killTargetTactiles = killTargetTacs ?? Array.Empty<TacOpsTactileButton>();
            _timeLimitButtons = timeLimitBtns ?? Array.Empty<UnityEngine.UI.Button>();
            _timeLimitTactiles = timeLimitTacs ?? Array.Empty<TacOpsTactileButton>();
            _toggleAdsToggle = toggleAdsToggle;
            _toggleAdsStateText = toggleAdsStateText;
            _toggleAdsCheckBg = toggleAdsCheckBg;
            _toggleCrouchToggle = toggleCrouchToggle;
            _toggleCrouchStateText = toggleCrouchStateText;
            _toggleCrouchCheckBg = toggleCrouchCheckBg;
            _toggleLeanToggle = toggleLeanToggle;
            _toggleLeanStateText = toggleLeanStateText;
            _toggleLeanCheckBg = toggleLeanCheckBg;
            _crosshairClassicButton = crosshairClassicBtn;
            _crosshairClassicTactile = crosshairClassicTac;
            _crosshairDotButton = crosshairDotBtn;
            _crosshairDotTactile = crosshairDotTac;
            _crosshairCompactButton = crosshairCompactBtn;
            _crosshairCompactTactile = crosshairCompactTac;
            _crosshairThicknessSlider = crosshairThicknessSlider;
            _crosshairThicknessValueText = crosshairThicknessVal;
            _crosshairOpacitySlider = crosshairOpacitySlider;
            _crosshairOpacityValueText = crosshairOpacityVal;
            _showDamageNumbersToggle = showDamageNumbersToggle;
            _showDamageNumbersStateText = showDamageNumbersStateText;
            _showDamageNumbersCheckBg = showDamageNumbersCheckBg;
            _showRadialReloadToggle = showRadialReloadToggle;
            _showRadialReloadStateText = showRadialReloadStateText;
            _showRadialReloadCheckBg = showRadialReloadCheckBg;
            _settingsCrosshairPreviewDot = settingsCrosshairPreviewDot;
            _settingsCrosshairPreviewProngs = settingsCrosshairPreviewProngs ?? Array.Empty<UnityEngine.UI.Image>();
            _settingsCrosshairPreviewLabel = settingsCrosshairPreviewLabel;
            _hasEmbeddedArmoryBackdrop = hasEmbeddedArmoryBackdrop;
        }

        public void WirePhase18GraphicsSettings(
            UnityEngine.UI.Button[] qualityPresetButtons,
            TacOpsTactileButton[] qualityPresetTactiles,
            UnityEngine.UI.Button[] fpsLimitButtons,
            TacOpsTactileButton[] fpsLimitTactiles)
        {
            _qualityPresetButtons = qualityPresetButtons ?? Array.Empty<UnityEngine.UI.Button>();
            _qualityPresetTactiles = qualityPresetTactiles ?? Array.Empty<TacOpsTactileButton>();
            _fpsLimitButtons = fpsLimitButtons ?? Array.Empty<UnityEngine.UI.Button>();
            _fpsLimitTactiles = fpsLimitTactiles ?? Array.Empty<TacOpsTactileButton>();
        }

        public ArmoryCardSlot[] GetArmoryCards()
        {
            return _armoryCards ?? Array.Empty<ArmoryCardSlot>();
        }

        public void WirePhase19ArmoryCards(ArmoryCardSlot[] updatedArmoryCards)
        {
            _armoryCards = updatedArmoryCards ?? Array.Empty<ArmoryCardSlot>();
        }

        public void WirePhase19ShortRmbTacStanceToggle(
            UnityEngine.UI.Toggle toggle,
            TMP_Text stateText,
            UnityEngine.UI.Image checkBg)
        {
            _shortRmbTacStanceToggle = toggle;
            _shortRmbTacStanceStateText = stateText;
            _shortRmbTacStanceCheckBg = checkBg;
        }

        public void AppendLocalizedBindings(System.Collections.Generic.IList<LocalizedTextBinding> extraBindings)
        {
            if (extraBindings == null || extraBindings.Count == 0) return;
            var merged = new System.Collections.Generic.List<LocalizedTextBinding>((_localizedTexts?.Length ?? 0) + extraBindings.Count);
            if (_localizedTexts != null)
            {
                for (int i = 0; i < _localizedTexts.Length; i++)
                {
                    if (_localizedTexts[i].Target != null)
                    {
                        merged.Add(_localizedTexts[i]);
                    }
                }
            }
            for (int i = 0; i < extraBindings.Count; i++)
            {
                LocalizedTextBinding b = extraBindings[i];
                if (b.Target == null) continue;
                bool exists = false;
                for (int j = 0; j < merged.Count; j++)
                {
                    if (ReferenceEquals(merged[j].Target, b.Target))
                    {
                        merged[j] = b;
                        exists = true;
                        break;
                    }
                }
                if (!exists) merged.Add(b);
            }
            _localizedTexts = merged.ToArray();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticMapChoice()
        {
            s_UserSelectedMap = false;
        }

        private void Awake()
        {
            ExtendArmory();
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
            TacOpsEvents.OnWeaponHudUpdated += HandleWeaponHudUpdated;
            TacOpsEvents.OnArmoryOpenChanged += HandleArmoryOpenChanged;
            TacOpsEvents.OnFfaMatchCompleted += HandleFfaMatchCompleted;
            TacOpsEvents.OnKillhouseClearCompleted += HandleKillhouseClearCompleted;
            TacOpsMatchSettings.OnMatchSettingsChanged += HandleMatchSettingsChanged;
            TacOpsLoc.OnLanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            RestoreWorld();
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnLoadoutChanged -= HandleLoadoutChanged;
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnMatchStatsUpdated -= HandleMatchStatsUpdated;
            TacOpsEvents.OnWaveStatusChanged -= HandleWaveStatusChanged;
            TacOpsEvents.OnFfaHudChanged -= HandleFfaHudChanged;
            TacOpsEvents.OnArmorChanged -= HandleArmorChanged;
            TacOpsEvents.OnWeaponHudUpdated -= HandleWeaponHudUpdated;
            TacOpsEvents.OnArmoryOpenChanged -= HandleArmoryOpenChanged;
            TacOpsEvents.OnFfaMatchCompleted -= HandleFfaMatchCompleted;
            TacOpsEvents.OnKillhouseClearCompleted -= HandleKillhouseClearCompleted;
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
                if (HasAnyLegacyFlatSettingsKey() && !PlayerPrefs.HasKey(PrefGameLoopSettings))
                {
                    loop.ApplySettings(_settings);
                    PurgeLegacyFlatSettingsKeys();
                    PlayerPrefs.Save();
                }
                else
                {
                    _settings = loop.CurrentSettings;
                    if (PlayerPrefs.HasKey(PrefGameLoopSettings) && HasAnyLegacyFlatSettingsKey())
                    {
                        PurgeLegacyFlatSettingsKeys();
                        PlayerPrefs.Save();
                    }
                }
            }
            else
            {
                _currentState = GameState.Title;
            }

            TacOpsLoc.SetLanguage(_settings.Language);
            _loadout.ReticleColor = _settings.ReticleColor;
            LoadPersistedWeaponAttachments(ref _loadout);
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
            }

            string activeScene = SceneManager.GetActiveScene().name;
            if (TacOpsMapCatalog.IsHarborDepot(activeScene))
            {
                _selectedMapScene = TacOpsMapCatalog.HarborDepotSceneName;
            }
            else if (TacOpsMapCatalog.IsBreachHouse(activeScene)
                || (!s_UserSelectedMap && TacOpsMapCatalog.IsSceneLoadable(TacOpsMapCatalog.BreachHouseSceneName)))
            {
                _selectedMapScene = TacOpsMapCatalog.BreachHouseSceneName;
            }
            else if (!string.IsNullOrEmpty(activeScene))
            {
                _selectedMapScene = activeScene;
            }

            EnsureTitleHeaderMetrics();
            ResolveDynamicAarTag();
            EnsureSettingsDisplayAndKeybindsUi();
            EnsureV30ShellUpgrades();
            EnsureEightWeaponLoadoutUi();
            BuildEncoreHome();
            DressRooms();
            ApplyLocalizedTexts();
            RefreshMapSelectorVisuals();
            RefreshMatchConfigVisuals();
            RefreshTitlePersonalBest();
            RefreshLoadoutVisuals();
            RefreshSettingsControls();
            RefreshPauseTelemetry();
            RefreshArmoryVisuals();
            RefreshDynamicAarTagText();
            if (_armoryFeedbackGroup != null) _armoryFeedbackGroup.alpha = 0f;
            SnapPanelStates();
            SyncLoadoutPreviewStageVisibility();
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
            if (_titleMapHarborButton != null) _titleMapHarborButton.onClick.AddListener(() => SelectMapFromTitle(TacOpsMapCatalog.HarborDepotSceneName));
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
            if (_pauseMapHarborButton != null) _pauseMapHarborButton.onClick.AddListener(() => SelectMapFromPause(TacOpsMapCatalog.HarborDepotSceneName));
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

            // Phase 17 / v13 Match Limit selectors (Kill Target & Time Limit)
            if (_killTargetButtons != null)
            {
                int[] killOpts = TacOpsMatchSettings.KillTargetOptions;
                int count = Mathf.Min(_killTargetButtons.Length, killOpts.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_killTargetButtons[i] != null)
                    {
                        int targetKills = killOpts[i];
                        _killTargetButtons[i].onClick.AddListener(() => SelectKillTarget(targetKills));
                    }
                }
            }
            if (_timeLimitButtons != null)
            {
                int[] timeOpts = TacOpsMatchSettings.TimeLimitOptionsSeconds;
                int count = Mathf.Min(_timeLimitButtons.Length, timeOpts.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_timeLimitButtons[i] != null)
                    {
                        int limitSeconds = timeOpts[i];
                        _timeLimitButtons[i].onClick.AddListener(() => SelectTimeLimit(limitSeconds));
                    }
                }
            }

            // Phase 17 / v13 Expanded System Settings listeners
            if (_toggleAdsToggle != null) _toggleAdsToggle.onValueChanged.AddListener(OnToggleAdsChanged);
            if (_toggleCrouchToggle != null) _toggleCrouchToggle.onValueChanged.AddListener(OnToggleCrouchChanged);
            if (_toggleLeanToggle != null) _toggleLeanToggle.onValueChanged.AddListener(OnToggleLeanChanged);
            if (_shortRmbTacStanceToggle != null) _shortRmbTacStanceToggle.onValueChanged.AddListener(OnShortRmbTacStanceChanged);
            if (_crosshairClassicButton != null) _crosshairClassicButton.onClick.AddListener(() => SelectCrosshairStyle(UserSettingsData.CrosshairStyleClassic));
            if (_crosshairDotButton != null) _crosshairDotButton.onClick.AddListener(() => SelectCrosshairStyle(UserSettingsData.CrosshairStyleDot));
            if (_crosshairCompactButton != null) _crosshairCompactButton.onClick.AddListener(() => SelectCrosshairStyle(UserSettingsData.CrosshairStyleCompact));
            if (_crosshairThicknessSlider != null) _crosshairThicknessSlider.onValueChanged.AddListener(OnCrosshairThicknessChanged);
            if (_crosshairOpacitySlider != null) _crosshairOpacitySlider.onValueChanged.AddListener(OnCrosshairOpacityChanged);
            if (_showDamageNumbersToggle != null) _showDamageNumbersToggle.onValueChanged.AddListener(OnShowDamageNumbersChanged);
            if (_showRadialReloadToggle != null) _showRadialReloadToggle.onValueChanged.AddListener(OnShowRadialReloadChanged);

            // Phase 18 / v14.1 Graphics Quality & FPS Limit listeners
            if (_qualityPresetButtons != null)
            {
                for (int i = 0; i < _qualityPresetButtons.Length; i++)
                {
                    if (_qualityPresetButtons[i] != null)
                    {
                        int preset = i;
                        _qualityPresetButtons[i].onClick.AddListener(() => SelectGraphicsQuality(preset));
                    }
                }
            }
            if (_fpsLimitButtons != null)
            {
                int[] fpsOpts = UserSettingsData.FpsLimitOptions;
                int count = Mathf.Min(_fpsLimitButtons.Length, fpsOpts.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_fpsLimitButtons[i] != null)
                    {
                        int fps = fpsOpts[i];
                        _fpsLimitButtons[i].onClick.AddListener(() => SelectFpsLimit(fps));
                    }
                }
            }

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
            if (next == GameState.Playing || next == GameState.Title)
            {
                _hasFfaCompleted = false;
                _hasKillhouseClearCompleted = false;
                _isControlsGuideOpen = false;
                RefreshControlsGuideVisibility();
            }

            if (next != GameState.Title) RestoreWorld();
            if (next == GameState.Paused)
            {
                RefreshPauseTelemetry();
                RefreshMapSelectorVisuals();
                RefreshMatchConfigVisuals();
            }
            else if (next == GameState.Loadout)
            {
                RefreshLoadoutVisuals();
            }
            else if (next == GameState.Victory || next == GameState.Defeat)
            {
                IGameLoopController loop = TacOpsServices.GameLoop;
                if (loop != null)
                {
                    _latestStats = loop.CurrentStats;
                }
                _latestStats.Victory = next == GameState.Victory;
                if (!TacOpsMatchSettings.IsCircuit) PopulateAfterActionReport(_latestStats);
            }
            else if (next == GameState.Title)
            {
                pending=false;
                RefreshEncore();
                RefreshTitlePersonalBest();
                RefreshMapSelectorVisuals();
                RefreshMatchConfigVisuals();
            }

            SyncLoadoutPreviewStageVisibility();
            SyncCursorLock();
        }

        private void HandleMatchSettingsChanged()
        {
            RefreshMatchConfigVisuals();
            RefreshTitlePersonalBest();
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

        private void HandleWeaponHudUpdated(WeaponHudState state)
        {
            _latestWeaponState = state;
            _hasWeaponHudState = true;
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

        private void HandleFfaMatchCompleted(FfaMatchCompletedEvent completed)
        {
            _latestFfaCompleted = completed;
            _hasFfaCompleted = true;
            _hasKillhouseClearCompleted = false;
            _latestStats = completed.PlayerStats;
            _latestStats.Victory = completed.PlayerWon;
            _latestStats.IsDraw = completed.IsDraw;
            if (_currentState == GameState.Victory || _currentState == GameState.Defeat)
            {
                PopulateAfterActionReport(_latestStats, recordBest: false);
            }
        }

        private void HandleKillhouseClearCompleted(KillhouseClearCompletedEvent completed)
        {
            _latestClearCompleted = completed;
            _hasKillhouseClearCompleted = true;
            _hasFfaCompleted = false;
            _latestStats = completed.PlayerStats;
            _latestStats.Victory = completed.Completed;
            _latestStats.Mode = GameModeType.KillhouseClear;
            if (_currentState == GameState.Victory || _currentState == GameState.Defeat)
            {
                PopulateAfterActionReport(_latestStats, recordBest: false);
            }
        }

        private void HandleLoadoutChanged(LoadoutSelection loadout)
        {
            _loadout = loadout;
            EnsureLoadoutAttachmentsInitialized(ref _loadout);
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
            RefreshEncore();
            ApplyLocalizedTexts();
            RefreshMapSelectorVisuals();
            RefreshMatchConfigVisuals();
            RefreshTitlePersonalBest();
            RefreshLoadoutVisuals();
            RefreshPauseTelemetry();
            RefreshArmoryVisuals();
            UpdateSettingsValueLabels();
            RefreshDisplayAndKeybindsLabels();
            RefreshV30LocalizedLabels();
            RefreshDynamicAarTagText();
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
                LocKey k = _localizedTexts[i].Key;
                if (k == LocKey.AarTag
                    || k == LocKey.ToggleButtonHint
                    || k == LocKey.BtnConfirmDeploy
                    || k == LocKey.BestScoreCap
                    || k == LocKey.BestGradeCap
                    || k == LocKey.BestTimeCap
                    || k == LocKey.AarKillsCap
                    || k == LocKey.AarHeadshotsCap
                    || k == LocKey.AarAccuracyCap
                    || k == LocKey.AarStreakCap
                    || k == LocKey.AarTimeCap
                    || k == LocKey.AarScoreCap)
                {
                    continue;
                }
                _localizedTexts[i].Apply(lang);
            }
            RefreshV30LocalizedLabels();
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
                if (!TacOpsMatchSettings.IsCircuit) PopulateAfterActionReport(_latestStats);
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
            _isControlsGuideOpen = false;
            RefreshControlsGuideVisibility();
            _settingsReturnState = _currentState == GameState.Paused ? GameState.Paused : GameState.Title;
            _isSettingsOpen = true;
            SwitchSettingsTab(0);
            RefreshSettingsControls();
            RefreshDisplayAndKeybindsLabels();
            SyncLoadoutPreviewStageVisibility();
            SyncCursorLock();
        }

        public void CloseSettings()
        {
            CancelActiveKeybindCapture();
            SavePersistedSettings();
            _isSettingsOpen = false;
            SyncLoadoutPreviewStageVisibility();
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
            _isControlsGuideOpen = false;
            RefreshControlsGuideVisibility();
            SavePersistedWeaponAttachments(in _loadout);
#if UNITY_WEBGL && !UNITY_EDITOR
            RequestWebGlPointerLockImmediate();
#endif
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
                loop.SetGameMode(TacOpsMatchSettings.GameMode);
                string activeScene = SceneManager.GetActiveScene().name;
                string targetScene = TacOpsMapCatalog.ResolveLoadableSceneName(_selectedMapScene);
                if (!string.IsNullOrEmpty(targetScene)
                    && !string.Equals(activeScene, targetScene, StringComparison.OrdinalIgnoreCase)
                    && TacOpsMapCatalog.IsSceneLoadable(targetScene))
                {
                    loop.LoadMap(targetScene, startDirectlyIntoMatch: true);
                    return;
                }
                loop.StartMatch();
            }
            else
            {
                TransitionLocalFallback(GameState.Playing);
            }
        }

        private void OnSaveLoadoutAndBackClicked()
        {
            SavePersistedWeaponAttachments(in _loadout);
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
            }
            else
            {
                TacOpsEvents.RaiseLoadoutChanged(_loadout);
            }
            TacOpsServices.Audio?.PlayUI(SoundEventId.ResupplyPickup, 0.72f);
            OnReturnToTitleClicked();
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
            RefreshTitlePersonalBest();

            string activeScene = SceneManager.GetActiveScene().name;
            if (!string.Equals(activeScene, sceneName, StringComparison.OrdinalIgnoreCase)
                && TacOpsMapCatalog.IsSceneLoadable(sceneName))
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
            PlayerPrefs.SetString(LastMap,sceneName);
            _isSettingsOpen = false;

            string resolvedScene = TacOpsMapCatalog.ResolveLoadableSceneName(sceneName);
            string activeScene = SceneManager.GetActiveScene().name;
            if (string.Equals(activeScene, resolvedScene, StringComparison.OrdinalIgnoreCase))
            {
                OnResumeClicked();
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
                loop.LoadMap(resolvedScene, startDirectlyIntoMatch: true);
            }
            else if (TacOpsMapCatalog.IsSceneLoadable(resolvedScene))
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(resolvedScene, LoadSceneMode.Single);
            }
        }

        private void RefreshMapSelectorVisuals()
        {
            bool harborSelected = TacOpsMapCatalog.IsHarborDepot(_selectedMapScene);
            bool breachSelected = !harborSelected && TacOpsMapCatalog.IsBreachHouse(_selectedMapScene);
            bool killhouseSelected = !harborSelected && !breachSelected;

            string activeScene = SceneManager.GetActiveScene().name;
            bool pauseHarborActive = TacOpsMapCatalog.IsHarborDepot(activeScene);
            bool pauseBreachActive = !pauseHarborActive && TacOpsMapCatalog.IsBreachHouse(activeScene);
            bool pauseKillhouseActive = !pauseHarborActive && !pauseBreachActive;

            if (_titleMapBreachTactile != null) _titleMapBreachTactile.SetActiveChoice(breachSelected);
            if (_titleMapHarborTactile != null) _titleMapHarborTactile.SetActiveChoice(harborSelected);
            if (_titleMapKillhouseTactile != null) _titleMapKillhouseTactile.SetActiveChoice(killhouseSelected);

            if (_pauseMapBreachTactile != null) _pauseMapBreachTactile.SetActiveChoice(pauseBreachActive);
            if (_pauseMapHarborTactile != null) _pauseMapHarborTactile.SetActiveChoice(pauseHarborActive);
            if (_pauseMapKillhouseTactile != null) _pauseMapKillhouseTactile.SetActiveChoice(pauseKillhouseActive);

            if (_titleSectorTagText != null)
            {
                LocKey key = harborSelected
                    ? LocKey.TitleSectorTagHarbor
                    : (breachSelected ? LocKey.TitleSectorTagBreach : LocKey.TitleSectorTag);
                _titleSectorTagText.text = TacOpsLoc.Get(key);
            }
            if (_titleMainText != null)
            {
                LocKey key = harborSelected
                    ? LocKey.TitleMainHarbor
                    : (breachSelected ? LocKey.TitleMainBreach : LocKey.TitleMain);
                _titleMainText.text = TacOpsLoc.Get(key);
            }
            if (_titleSubtitleText != null)
            {
                LocKey key = harborSelected
                    ? LocKey.TitleSubtitleHarbor
                    : (breachSelected ? LocKey.TitleSubtitleBreach : LocKey.TitleSubtitle);
                _titleSubtitleText.text = TacOpsLoc.Get(key);
            }

            RefreshGameModeSelectorVisuals();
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
            TacOpsGraphicsSettings.GetNativeDisplayResolution(out int nativeW, out int nativeH);
            _settings.DisplayMode = UserSettingsData.DisplayModeBorderless;
            _settings.ResolutionWidth = nativeW;
            _settings.ResolutionHeight = nativeH;
            TacOpsGraphicsSettings.ApplyDisplay(_settings.DisplayMode, nativeW, nativeH);
            TacOpsLoc.SetLanguage(_settings.Language);
            RefreshSettingsControls();
            RefreshDisplayAndKeybindsLabels();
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
            if (LoadoutSlotRules.IsPistolWeapon(weapon))
            {
                _loadout.SecondaryWeapon = weapon;
            }
            else
            {
                _loadout.PrimaryWeapon = weapon;
                if (!LoadoutSlotRules.IsPistolWeapon(_loadout.SecondaryWeapon))
                {
                    _loadout.SecondaryWeapon = WeaponId.M1911;
                }
            }
            _inspectedLoadoutWeapon = weapon;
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

        private void OnAmbienceVolChanged(float val)
        {
            if (_suppressUiCallbacks) return;
            _settings.AmbienceVolume = Mathf.Clamp01(val);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void OnToggleAdsChanged(bool toggleMode)
        {
            if (_suppressUiCallbacks) return;
            _settings.ToggleAds = toggleMode;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void OnToggleCrouchChanged(bool toggleMode)
        {
            if (_suppressUiCallbacks) return;
            _settings.ToggleCrouch = toggleMode;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void OnToggleLeanChanged(bool toggleMode)
        {
            if (_suppressUiCallbacks) return;
            _settings.ToggleLean = toggleMode;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void OnShortRmbTacStanceChanged(bool enabled)
        {
            if (_suppressUiCallbacks) return;
            _settings.ShortRightClickTacStance = enabled;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void SelectCrosshairStyle(int style)
        {
            _settings.CrosshairStyle = Mathf.Clamp(style, UserSettingsData.CrosshairStyleClassic, UserSettingsData.CrosshairStyleCompact);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void OnCrosshairThicknessChanged(float val)
        {
            if (_suppressUiCallbacks) return;
            _settings.CrosshairThickness = Mathf.Clamp(val, 0.6f, 1.8f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void OnCrosshairOpacityChanged(float val)
        {
            if (_suppressUiCallbacks) return;
            _settings.CrosshairOpacity = Mathf.Clamp(val, 0.25f, 1.0f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
        }

        private void OnShowDamageNumbersChanged(bool show)
        {
            if (_suppressUiCallbacks) return;
            _settings.ShowDamageNumbers = show;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void OnShowRadialReloadChanged(bool show)
        {
            if (_suppressUiCallbacks) return;
            _settings.ShowRadialReloadArc = show;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void SelectGraphicsQuality(int preset)
        {
            _settings.GraphicsQuality = TacOpsGraphicsSettings.NormalizeQualityPreset(preset);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void SelectFpsLimit(int fpsLimit)
        {
            _settings.TargetFpsLimit = TacOpsGraphicsSettings.NormalizeFpsLimit(fpsLimit);
            UpdateSettingsValueLabels();
            PushSettingsLive();
            SavePersistedSettings();
        }

        private void PushSettingsLive()
        {
            TacOpsGraphicsSettings.Apply(_settings.GraphicsQuality, _settings.TargetFpsLimit);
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

        private void SelectKillTarget(int targetKills)
        {
            TacOpsMatchSettings.SetFfaKillTarget(targetKills);
            RefreshMatchConfigVisuals();
        }

        private void SelectTimeLimit(int limitSeconds)
        {
            TacOpsMatchSettings.SetFfaTimeLimitSeconds(limitSeconds);
            RefreshMatchConfigVisuals();
        }

        private void OnPauseWeaponModeClicked()
        {
            // Competitive Economy integrity: never allow bypassing Economy Buy mode mid-match.
            if (!TacOpsMatchSettings.IsFullArsenalUnlocked)
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                RefreshMatchConfigVisuals();
                return;
            }

            RefreshMatchConfigVisuals();
        }

        private void OnArmoryUnlockAllClicked()
        {
            if (!_isArmoryOpen)
            {
                return;
            }

            if (!TacOpsMatchSettings.IsFullArsenalUnlocked)
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.DryFire, 0.72f);
                RefreshArmoryVisuals();
                return;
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

            if (_killTargetTactiles != null)
            {
                int currentKills = TacOpsMatchSettings.FfaKillTarget;
                int[] killOpts = TacOpsMatchSettings.KillTargetOptions;
                int count = Mathf.Min(_killTargetTactiles.Length, killOpts.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_killTargetTactiles[i] != null)
                    {
                        _killTargetTactiles[i].SetActiveChoice(currentKills == killOpts[i]);
                    }
                }
            }

            if (_timeLimitTactiles != null)
            {
                int currentTime = TacOpsMatchSettings.FfaTimeLimitSeconds;
                int[] timeOpts = TacOpsMatchSettings.TimeLimitOptionsSeconds;
                int count = Mathf.Min(_timeLimitTactiles.Length, timeOpts.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_timeLimitTactiles[i] != null)
                    {
                        _timeLimitTactiles[i].SetActiveChoice(currentTime == timeOpts[i]);
                    }
                }
            }
            if (_timeLimitButtons != null)
            {
                int[] timeOpts = TacOpsMatchSettings.TimeLimitOptionsSeconds;
                int count = Mathf.Min(_timeLimitButtons.Length, timeOpts.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_timeLimitButtons[i] != null && timeOpts[i] > 0)
                    {
                        TMP_Text lbl = _timeLimitButtons[i].GetComponentInChildren<TMP_Text>(true);
                        if (lbl != null)
                        {
                            lbl.text = TacOpsLoc.Format(LocKey.MatchMinutesOptionFormat, timeOpts[i] / 60);
                        }
                    }
                }
            }

            if (_pauseWeaponModeLabel != null)
            {
                _pauseWeaponModeLabel.text = TacOpsLoc.Get(fullArsenal ? LocKey.PauseFullArsenalActive : LocKey.PauseEconomyLocked);
            }
            if (_pauseWeaponModeButton != null)
            {
                _pauseWeaponModeButton.interactable = fullArsenal;
            }
            if (_pauseWeaponModeTactile != null)
            {
                _pauseWeaponModeTactile.SetActiveChoice(fullArsenal);
            }

            SetArmoryFreeUnlockChromeVisible(fullArsenal);
            if (_armoryUnlockAllLabel != null)
            {
                _armoryUnlockAllLabel.text = TacOpsLoc.Get(LocKey.ArmoryUnlockAllActive);
            }
            if (_armoryUnlockAllTactile != null)
            {
                _armoryUnlockAllTactile.SetActiveChoice(fullArsenal);
            }

            RefreshGameModeSelectorVisuals();
        }

        private void SetArmoryFreeUnlockChromeVisible(bool visible)
        {
            if (_armoryUnlockAllButton == null) return;
            _armoryUnlockAllButton.gameObject.SetActive(visible);
            Transform parent = _armoryUnlockAllButton.transform.parent;
            if (parent == null) return;
            string[] chromeNames = { "FreeUnlockDivider", "FreeUnlockSectionHeader", "FreeUnlockAccentFrame" };
            for (int i = 0; i < chromeNames.Length; i++)
            {
                Transform child = parent.Find(chromeNames[i]);
                if (child != null && child.gameObject.activeSelf != visible)
                {
                    child.gameObject.SetActive(visible);
                }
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
                    : EncoreUI.Gold;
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

            if (_armoryPausedBadgeGo != null)
            {
                TacOpsGameLoop liveLoop = TacOpsGameLoop.Instance;
                bool showPausedBadge = liveLoop == null || liveLoop.IsArmoryPaused;
                _armoryPausedBadgeGo.SetActive(showPausedBadge);
            }

            bool fullArsenal = TacOpsMatchSettings.IsFullArsenalUnlocked;
            SetArmoryFreeUnlockChromeVisible(fullArsenal);
            if (_armoryUnlockAllLabel != null)
            {
                _armoryUnlockAllLabel.text = TacOpsLoc.Get(LocKey.ArmoryUnlockAllActive);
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

                if (card.ItemId == ArmoryItemId.LaserAttachment)
                {
                    RefreshArmoryLaserCard(card, shop, credits, fullArsenal);
                    continue;
                }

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
                    if (card.KeycapText != null)
                    {
                        if (slotNum > 0)
                        {
                            card.KeycapText.text = (slotNum % 10).ToString();
                        }
                        card.TitleText.text = GetArmoryItemTitle(card.ItemId);
                    }
                    else
                    {
                        card.TitleText.text = slotNum > 0
                            ? $"[{slotNum}] {GetArmoryItemTitle(card.ItemId)}"
                            : GetArmoryItemTitle(card.ItemId);
                    }
                }
                if (card.WeaponIconImage != null)
                {
                    card.WeaponIconImage.enabled = card.WeaponIconImage.sprite != null;
                    card.WeaponIconImage.color = ownedWeapon
                        ? Color.white
                        : (affordable
                            ? Color.white
                            : Color.white);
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
                        card.PriceText.color = EncoreUI.Aqua;
                    }
                    else if (armorFull)
                    {
                        card.PriceText.text = TacOpsLoc.Get(LocKey.ArmoryFullTag);
                        card.PriceText.color = EncoreUI.Aqua;
                    }
                    else if (cost <= 0)
                    {
                        card.PriceText.text = TacOpsLoc.Get(LocKey.ArmoryUnlockAllFreeTag);
                        card.PriceText.color = new Color(0.20f, 0.90f, 0.62f, 1f);
                    }
                    else
                    {
                        card.PriceText.text = TacOpsLoc.Format(LocKey.ArmoryCostFormat, cost);
                        card.PriceText.color = affordable ? EncoreUI.Gold : EncoreUI.RGB(0xC4CFD4);
                    }
                }

                if (card.Tactile != null)
                {
                    card.Tactile.SetActiveChoice(ownedWeapon);
                }
            }
        }

        private void RefreshArmoryLaserCard(ArmoryCardSlot card, IArmoryShopController shop, int credits, bool fullArsenal)
        {
            int cost = shop != null
                ? shop.GetItemCost(ArmoryItemId.LaserAttachment)
                : (fullArsenal ? 0 : LoadoutSlotRules.LaserAttachmentCost);
            bool isFree = fullArsenal || cost <= 0;
            bool affordable = isFree || credits >= cost;

            WeaponId activeWpn = _hasWeaponHudState ? _latestWeaponState.WeaponId : WeaponId.M1911;
            bool hasActiveFirearm = LoadoutSlotRules.IsFirearm(activeWpn);
            bool installed = hasActiveFirearm && (
                (shop != null && shop.IsItemOwned(ArmoryItemId.LaserAttachment))
                || (_hasWeaponHudState && _latestWeaponState.HasLaserInstalled));

            Color emerald = new Color(0.20f, 0.92f, 0.62f, 1f);

            if (card.TitleText != null)
            {
                card.TitleText.text = TacOpsLoc.Get(LocKey.ArmoryItemLaserName);
            }
            if (card.DescText != null)
            {
                card.DescText.text = TacOpsLoc.Get(LocKey.ArmoryItemLaserDesc);
            }
            if (card.WeaponIconImage != null)
            {
                card.WeaponIconImage.enabled = card.WeaponIconImage.sprite != null;
                card.WeaponIconImage.color = !hasActiveFirearm
                    ? new Color(0.48f, 0.55f, 0.64f, 0.45f)
                    : (installed ? emerald : TacOpsPalette.LaserBeamCrimson);
            }
            if (card.OwnedBadge != null)
            {
                card.OwnedBadge.SetActive(installed);
                if (installed && card.OwnedBadgeText != null)
                {
                    card.OwnedBadgeText.text = TacOpsLoc.Get(LocKey.ArmoryLaserInstalledCheckTag);
                    card.OwnedBadgeText.color = emerald;
                }
            }
            if (card.PriceText != null)
            {
                if (installed && card.OwnedBadge != null)
                {
                    card.PriceText.text = string.Empty;
                }
                else if (installed)
                {
                    card.PriceText.text = TacOpsLoc.Get(LocKey.ArmoryLaserInstalledCheckTag);
                    card.PriceText.color = emerald;
                }
                else if (!hasActiveFirearm)
                {
                    card.PriceText.text = TacOpsLoc.Get(LocKey.ArmoryLaserNoWeaponTag);
                    card.PriceText.color = TacOpsPalette.HudTextMuted;
                }
                else if (isFree)
                {
                    card.PriceText.text = TacOpsLoc.Get(LocKey.ArmoryUnlockAllFreeTag);
                    card.PriceText.color = emerald;
                }
                else
                {
                    card.PriceText.text = TacOpsLoc.Format(LocKey.ArmoryCostFormat, cost);
                    card.PriceText.color = affordable ? EncoreUI.Gold : EncoreUI.RGB(0xC4CFD4);
                }
            }
            if (card.CategoryTagText != null)
            {
                if (!hasActiveFirearm)
                {
                    card.CategoryTagText.text = TacOpsLoc.Get(LocKey.ArmoryLaserNoWeaponTag);
                    card.CategoryTagText.color = TacOpsPalette.HudTextMuted;
                }
                else
                {
                    string code = TacOpsLoc.GetWeaponShortCode(activeWpn);
                    if (installed)
                    {
                        card.CategoryTagText.text = $"{code}  \u00B7  {TacOpsLoc.Get(LocKey.ArmoryLaserInstalledCheckTag)}";
                        card.CategoryTagText.color = emerald;
                    }
                    else if (isFree)
                    {
                        card.CategoryTagText.text = $"{code}  \u00B7  {TacOpsLoc.Get(LocKey.ArmoryLaserInstallFreeTag)}";
                        card.CategoryTagText.color = emerald;
                    }
                    else
                    {
                        card.CategoryTagText.text = $"{code}  \u00B7  {TacOpsLoc.Format(LocKey.ArmoryLaserInstallCostFormat, cost)}";
                        card.CategoryTagText.color = affordable ? EncoreUI.Gold : TacOpsPalette.ThreatCrimson;
                    }
                }
            }
            if (card.Tactile != null)
            {
                card.Tactile.SetActiveChoice(installed);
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
                && itemId != ArmoryItemId.ShotgunChigurh && itemId != ArmoryItemId.SniperOryx
                && itemId != ArmoryItemId.SniperSr7)
            {
                return false;
            }
            if (shop != null)
            {
                return shop.IsItemOwned(itemId);
            }
            if (TacOpsMatchSettings.IsFullArsenalUnlocked)
            {
                return true;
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
                case ArmoryItemId.ShotgunChigurh: return _latestFfa.HasChigurh;
                case ArmoryItemId.SniperOryx: return _latestFfa.HasOryx;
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
                case ArmoryItemId.LaserAttachment: return LoadoutSlotRules.LaserAttachmentCost;
                case ArmoryItemId.BodyArmorLight:  return 300;
                case ArmoryItemId.HelmetArmor:     return 400;
                case ArmoryItemId.BodyArmorHeavy:  return 500;
                case ArmoryItemId.HandCannonHc50:  return 650;
                case ArmoryItemId.SmgPdw7:         return 900;
                case ArmoryItemId.ShotgunB12:      return 1100;
                case ArmoryItemId.CarbineVx4:      return 1400;
                case ArmoryItemId.HeavyRifleKr76:  return 1600;
                case ArmoryItemId.LmgMg55:         return 2100;
                case ArmoryItemId.SniperSr7:       return 2400;
                case ArmoryItemId.ShotgunChigurh: return TacOps.Combat.TacOpsArmoryShop.CostChigurh;
                case ArmoryItemId.SniperOryx: return TacOps.Combat.TacOpsArmoryShop.CostOryx;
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
                case ArmoryItemId.ShotgunChigurh: return 9;
                case ArmoryItemId.SniperOryx: return 10;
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
                case ArmoryItemId.ShotgunChigurh: return TacOpsLoc.Get(LocKey.CatShotgun);
                case ArmoryItemId.SniperOryx: return TacOpsLoc.Get(LocKey.CatSniper);
                default:                          return string.Empty;
            }
        }

        private static string GetArmoryItemTitle(ArmoryItemId itemId)
        {
            switch (itemId)
            {
                case ArmoryItemId.AmmoAndGrenades: return TacOpsLoc.Get(LocKey.ArmoryItemAmmoName);
                case ArmoryItemId.LaserAttachment: return TacOpsLoc.Get(LocKey.ArmoryItemLaserName);
                case ArmoryItemId.HandCannonHc50:  return TacOpsLoc.Get(LocKey.ArmoryItemHc50Name);
                case ArmoryItemId.SmgPdw7:         return TacOpsLoc.Get(LocKey.ArmoryItemSmgName);
                case ArmoryItemId.ShotgunB12:      return TacOpsLoc.Get(LocKey.ArmoryItemShotgunName);
                case ArmoryItemId.CarbineVx4:      return TacOpsLoc.Get(LocKey.ArmoryItemCarbineName);
                case ArmoryItemId.HeavyRifleKr76:  return TacOpsLoc.Get(LocKey.ArmoryItemKr76Name);
                case ArmoryItemId.LmgMg55:         return TacOpsLoc.Get(LocKey.ArmoryItemMg55Name);
                case ArmoryItemId.SniperSr7:       return TacOpsLoc.Get(LocKey.ArmoryItemSr7Name);
                case ArmoryItemId.ShotgunChigurh: return TacOpsWeaponPresets.GetCleanDisplayName(WeaponId.Chigurh);
                case ArmoryItemId.SniperOryx: return TacOpsWeaponPresets.GetCleanDisplayName(WeaponId.Oryx);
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
                case ArmoryItemId.LaserAttachment: return TacOpsLoc.Get(LocKey.ArmoryItemLaserDesc);
                case ArmoryItemId.HandCannonHc50:  return TacOpsLoc.Get(LocKey.ArmoryItemHc50Desc);
                case ArmoryItemId.SmgPdw7:         return TacOpsLoc.Get(LocKey.ArmoryItemSmgDesc);
                case ArmoryItemId.ShotgunB12:      return TacOpsLoc.Get(LocKey.ArmoryItemShotgunDesc);
                case ArmoryItemId.CarbineVx4:      return TacOpsLoc.Get(LocKey.ArmoryItemCarbineDesc);
                case ArmoryItemId.HeavyRifleKr76:  return TacOpsLoc.Get(LocKey.ArmoryItemKr76Desc);
                case ArmoryItemId.LmgMg55:         return TacOpsLoc.Get(LocKey.ArmoryItemMg55Desc);
                case ArmoryItemId.SniperSr7:       return TacOpsLoc.Get(LocKey.ArmoryItemSr7Desc);
                case ArmoryItemId.ShotgunChigurh: return EncoreUI.L("一体消音 · 6 发逐发装填","Integral suppressor · 6 shells");
                case ArmoryItemId.SniperOryx: return EncoreUI.L("栓动狙击 · 5 发弹匣","Bolt-action · 5 rounds");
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
            if (TickUpdatePanel(kb)) return;
            if (TickLan(kb)) return;
            if (kb != null)
            {
                if (HasModal && kb.escapeKey.wasPressedThisFrame) _modalEscapeFrame = Time.frameCount;
                if (_isArmoryOpen && _currentState == GameState.Playing && !_isSettingsOpen)
                {
                    if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.HandCannonHc50);
                    else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.SmgPdw7);
                    else if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.ShotgunB12);
                    else if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.CarbineVx4);
                    else if (kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.HeavyRifleKr76);
                    else if (kb.digit7Key.wasPressedThisFrame || kb.numpad7Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.LmgMg55);
                    else if (kb.digit8Key.wasPressedThisFrame || kb.numpad8Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.SniperSr7);
                    else if (kb.digit9Key.wasPressedThisFrame || kb.numpad9Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.ShotgunChigurh);
                    else if (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.SniperOryx);
                    else if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) OnArmoryItemClicked(ArmoryItemId.AmmoAndGrenades);
                    else if (TacOpsServices.ArmoryShop == null && (kb.escapeKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame))
                    {
                        OnArmoryCloseClicked();
                    }
                }
                else if (kb.f1Key.wasPressedThisFrame && !_isArmoryOpen)
                {
                    TacOpsPlayerInput liveInput = FindPlayerInput();
                    if (liveInput == null || !liveInput.IsRebinding)
                    {
                        TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.85f);
                        ToggleControlsGuide();
                    }
                }
                else if (kb.escapeKey.wasPressedThisFrame)
                {
                    TacOpsPlayerInput liveInput = FindPlayerInput();
                    if (liveInput != null && liveInput.IsRebinding)
                    {
                        liveInput.CancelActiveRebind();
                        RefreshKeybindButtonLabels();
                    }
                    else if (_isControlsGuideOpen)
                    {
                        TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.85f);
                        SetControlsGuideOpen(false);
                    }
                    else if (_isSettingsOpen)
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
                else if (_isSettingsOpen && kb.pKey.wasPressedThisFrame)
                {
                    TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
                    OnApplyAndCloseSettingsClicked();
                }
#endif
            }

            float udt = Time.unscaledDeltaTime;
            TickEncore(kb);
            TickCircuit();
            TickPhotos(kb);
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
            bool showPause = !TacOpsMatchSettings.IsCircuit && !_isSettingsOpen && _currentState == GameState.Paused;
            bool showSettings = _isSettingsOpen;
            bool showAfterAction = !TacOpsMatchSettings.IsCircuit && !_isSettingsOpen && (_currentState == GameState.Victory || _currentState == GameState.Defeat);
            bool showArmory = !_isSettingsOpen && _isArmoryOpen && _currentState == GameState.Playing;

            TickPanel(_titleScreen, showTitle, udt, rate);
            TickPanel(_loadoutScreen, showLoadout, udt, rate);
            TickPanel(_pauseScreen, showPause, udt, rate);
            TickPanel(_settingsScreen, showSettings, udt, rate);
            TickPanel(_afterActionScreen, showAfterAction, udt, rate);
            TickPanel(_armoryScreen, showArmory, udt, rate);

            float targetScrim = 0f;
            if (showPause || showSettings || showAfterAction) targetScrim = 0.72f;
            else if (showArmory) targetScrim = _hasEmbeddedArmoryBackdrop ? 0f : 0.68f;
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
            bool showPause = !TacOpsMatchSettings.IsCircuit && !_isSettingsOpen && _currentState == GameState.Paused;
            bool showSettings = _isSettingsOpen;
            bool showAfterAction = !TacOpsMatchSettings.IsCircuit && !_isSettingsOpen && (_currentState == GameState.Victory || _currentState == GameState.Defeat);
            bool showArmory = !_isSettingsOpen && _isArmoryOpen && _currentState == GameState.Playing;

            SnapPanel(_titleScreen, showTitle);
            SnapPanel(_loadoutScreen, showLoadout);
            SnapPanel(_pauseScreen, showPause);
            SnapPanel(_settingsScreen, showSettings);
            SnapPanel(_afterActionScreen, showAfterAction);
            SnapPanel(_armoryScreen, showArmory);

            _scrimAlpha = (showPause || showSettings || showAfterAction) ? 0.72f
                : (showArmory ? (_hasEmbeddedArmoryBackdrop ? 0f : 0.68f) : (showLoadout ? 0.44f : 0f));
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
            tmp.color = EncoreUI.Gold;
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
            ResolveTitlePersonalBestCaptions();
            bool isClearMode = TacOpsMatchSettings.IsKillhouseClearMode;

            if (isClearMode)
            {
                KillhouseClearBest clearBest = TacOpsGameLoop.GetKillhouseClearBest(_selectedMapScene);
                bool hasRecord = clearBest.HasRecord;
                string bestGrade = string.IsNullOrEmpty(clearBest.BestGrade) ? "--" : clearBest.BestGrade;

                if (_bestScoreCaptionText != null) _bestScoreCaptionText.text = TacOpsLoc.Get(LocKey.BestClearTimeCap);
                if (_bestGradeCaptionText != null) _bestGradeCaptionText.text = TacOpsLoc.Get(LocKey.BestClearGradeCap);
                if (_bestTimeCaptionText != null) _bestTimeCaptionText.text = TacOpsLoc.Get(LocKey.BestScoreCap);

                if (_bestScoreValueText != null)
                {
                    _bestScoreValueText.text = hasRecord ? FormatClearTime(clearBest.BestNetTimeSeconds) : TacOpsLoc.Get(LocKey.NoRecord);
                }
                if (_bestGradeValueText != null)
                {
                    _bestGradeValueText.text = hasRecord ? bestGrade : "--";
                    _bestGradeValueText.color = GetGradeColor(bestGrade);
                }
                if (_bestTimeValueText != null)
                {
                    _bestTimeValueText.text = hasRecord ? clearBest.BestScore.ToString("N0") : "--";
                }
                return;
            }

            if (_bestScoreCaptionText != null) _bestScoreCaptionText.text = TacOpsLoc.Get(LocKey.BestScoreCap);
            if (_bestGradeCaptionText != null) _bestGradeCaptionText.text = TacOpsLoc.Get(LocKey.BestGradeCap);
            if (_bestTimeCaptionText != null) _bestTimeCaptionText.text = TacOpsLoc.Get(LocKey.BestTimeCap);

            MapPersonalBest mapBest = TacOpsGameLoop.GetMapPersonalBest(_selectedMapScene);
            bool hasFfaRecord = mapBest.HasRecord;
            int bestScore = mapBest.BestScore;
            string ffaGrade = string.IsNullOrEmpty(mapBest.BestGrade) ? "--" : mapBest.BestGrade;
            float bestTime = mapBest.BestTimeSeconds;

            if (_bestScoreValueText != null)
            {
                _bestScoreValueText.text = hasFfaRecord ? bestScore.ToString("N0") : TacOpsLoc.Get(LocKey.NoRecord);
            }
            if (_bestGradeValueText != null)
            {
                _bestGradeValueText.text = hasFfaRecord ? ffaGrade : "--";
                _bestGradeValueText.color = GetGradeColor(ffaGrade);
            }
            if (_bestTimeValueText != null)
            {
                _bestTimeValueText.text = (hasFfaRecord && bestTime > 0.5f) ? FormatTime(bestTime) : "--:--";
            }
        }

        private void RefreshLoadoutVisuals()
        {
            bool m4Selected = _loadout.PrimaryWeapon != WeaponId.MP7;
            if (_loadoutM4Tactile != null) _loadoutM4Tactile.SetActiveChoice(m4Selected);
            if (_loadoutMp7Tactile != null) _loadoutMp7Tactile.SetActiveChoice(!m4Selected);
            if (_loadoutM4EquippedBadge != null) _loadoutM4EquippedBadge.SetActive(m4Selected);
            if (_loadoutMp7EquippedBadge != null) _loadoutMp7EquippedBadge.SetActive(!m4Selected);

            RefreshEightWeaponLoadoutVisuals();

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
            RefreshIntermission();
            if (_pauseTelemetryText == null) return;
            if (TacOpsMatchSettings.IsKillhouseClearMode)
            {
                string modeName = TacOpsLoc.Get(LocKey.GameModeKillhouseClear);
                string mapName = TacOpsLoc.GetMapDisplayName(SceneManager.GetActiveScene().name);
                string diffName = TacOpsLoc.GetDifficultyName(TacOpsMatchSettings.Difficulty);
                _pauseTelemetryText.text = $"{modeName} // {mapName} \u00B7 {diffName}";
                return;
            }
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
            RefreshAutoSwitch();
            _suppressUiCallbacks = true;
            if (_autoReloadToggle != null) _autoReloadToggle.SetIsOnWithoutNotify(_settings.AutoReload);
            if (_sensSlider != null) _sensSlider.SetValueWithoutNotify(_settings.MouseSensitivity);
            if (_adsSlider != null) _adsSlider.SetValueWithoutNotify(_settings.AdsSensitivityMultiplier);
            if (_fovSlider != null) _fovSlider.SetValueWithoutNotify(_settings.FieldOfView);
            if (_invertYToggle != null) _invertYToggle.SetIsOnWithoutNotify(_settings.InvertY);
            if (_masterVolSlider != null) _masterVolSlider.SetValueWithoutNotify(_settings.MasterVolume);
            if (_sfxVolSlider != null) _sfxVolSlider.SetValueWithoutNotify(_settings.SfxVolume);
            if (_musicVolSlider != null) _musicVolSlider.SetValueWithoutNotify(_settings.MusicVolume);
            if (_ambienceVolSlider != null) _ambienceVolSlider.SetValueWithoutNotify(Mathf.Clamp01(_settings.AmbienceVolume));
            if (_toggleAdsToggle != null) _toggleAdsToggle.SetIsOnWithoutNotify(_settings.ToggleAds);
            if (_toggleCrouchToggle != null) _toggleCrouchToggle.SetIsOnWithoutNotify(_settings.ToggleCrouch);
            if (_toggleLeanToggle != null) _toggleLeanToggle.SetIsOnWithoutNotify(_settings.ToggleLean);
            if (_shortRmbTacStanceToggle != null) _shortRmbTacStanceToggle.SetIsOnWithoutNotify(_settings.ShortRightClickTacStance);
            if (_crosshairThicknessSlider != null) _crosshairThicknessSlider.SetValueWithoutNotify(Mathf.Clamp(_settings.CrosshairThickness > 0.01f ? _settings.CrosshairThickness : 1.0f, 0.6f, 1.8f));
            if (_crosshairOpacitySlider != null) _crosshairOpacitySlider.SetValueWithoutNotify(Mathf.Clamp(_settings.CrosshairOpacity > 0.01f ? _settings.CrosshairOpacity : 0.90f, 0.25f, 1.0f));
            if (_showDamageNumbersToggle != null) _showDamageNumbersToggle.SetIsOnWithoutNotify(_settings.ShowDamageNumbers);
            if (_showRadialReloadToggle != null) _showRadialReloadToggle.SetIsOnWithoutNotify(_settings.ShowRadialReloadArc);
            _suppressUiCallbacks = false;

            UpdateSettingsValueLabels();
        }

        private void UpdateSettingsValueLabels()
        {
            if (_languageValueText != null)
            {
                bool isZh = _settings.Language == GameLanguage.ZhCn;
                _languageValueText.text = isZh ? TacOpsLoc.Get(LocKey.LanguageZhCnName) : TacOpsLoc.Get(LocKey.LanguageEnUsName);
                _languageValueText.color = isZh ? EncoreUI.Gold : EncoreUI.Aqua;
            }
            Color offBg = EncoreDesign.Slate;
            Color holdBg = EncoreDesign.Slate;

            UpdateBooleanTogglePill(_settings.AutoReload, _autoReloadStateText, _autoReloadCheckBg, offBg);
            if (_sensValueText != null) _sensValueText.text = _settings.MouseSensitivity.ToString("0.00");
            if (_adsValueText != null) _adsValueText.text = _settings.AdsSensitivityMultiplier.ToString("0.00") + "x";
            if (_fovValueText != null) _fovValueText.text = Mathf.RoundToInt(_settings.FieldOfView) + "\u00B0";
            UpdateBooleanTogglePill(_settings.InvertY, _invertYStateText, _invertYCheckBg, offBg);

            if (_masterVolValueText != null) _masterVolValueText.text = Mathf.RoundToInt(_settings.MasterVolume * 100f) + "%";
            if (_sfxVolValueText != null) _sfxVolValueText.text = Mathf.RoundToInt(_settings.SfxVolume * 100f) + "%";
            if (_musicVolValueText != null) _musicVolValueText.text = Mathf.RoundToInt(_settings.MusicVolume * 100f) + "%";
            if (_ambienceVolValueText != null) _ambienceVolValueText.text = Mathf.RoundToInt(Mathf.Clamp01(_settings.AmbienceVolume) * 100f) + "%";

            UpdateHoldToggleVisual(_settings.ToggleAds, _toggleAdsStateText, _toggleAdsCheckBg, holdBg);
            UpdateHoldToggleVisual(_settings.ToggleCrouch, _toggleCrouchStateText, _toggleCrouchCheckBg, holdBg);
            UpdateHoldToggleVisual(_settings.ToggleLean, _toggleLeanStateText, _toggleLeanCheckBg, holdBg);

            UpdateBooleanTogglePill(_settings.ShortRightClickTacStance, _shortRmbTacStanceStateText, _shortRmbTacStanceCheckBg, offBg);

            int style = Mathf.Clamp(_settings.CrosshairStyle, UserSettingsData.CrosshairStyleClassic, UserSettingsData.CrosshairStyleCompact);
            if (_crosshairClassicTactile != null) _crosshairClassicTactile.SetActiveChoice(style == UserSettingsData.CrosshairStyleClassic);
            if (_crosshairDotTactile != null) _crosshairDotTactile.SetActiveChoice(style == UserSettingsData.CrosshairStyleDot);
            if (_crosshairCompactTactile != null) _crosshairCompactTactile.SetActiveChoice(style == UserSettingsData.CrosshairStyleCompact);

            float thick = Mathf.Clamp(_settings.CrosshairThickness > 0.01f ? _settings.CrosshairThickness : 1.0f, 0.6f, 1.8f);
            float opacity = Mathf.Clamp(_settings.CrosshairOpacity > 0.01f ? _settings.CrosshairOpacity : 0.90f, 0.25f, 1.0f);
            if (_crosshairThicknessValueText != null) _crosshairThicknessValueText.text = thick.ToString("0.00") + "x";
            if (_crosshairOpacityValueText != null) _crosshairOpacityValueText.text = Mathf.RoundToInt(opacity * 100f) + "%";

            UpdateBooleanTogglePill(_settings.ShowDamageNumbers, _showDamageNumbersStateText, _showDamageNumbersCheckBg, offBg);
            UpdateBooleanTogglePill(_settings.ShowRadialReloadArc, _showRadialReloadStateText, _showRadialReloadCheckBg, offBg);

            int quality = TacOpsGraphicsSettings.NormalizeQualityPreset(_settings.GraphicsQuality);
            if (_qualityPresetTactiles != null)
            {
                for (int i = 0; i < _qualityPresetTactiles.Length; i++)
                {
                    if (_qualityPresetTactiles[i] != null)
                    {
                        _qualityPresetTactiles[i].SetActiveChoice(i == quality);
                    }
                }
            }

            int fpsLimit = TacOpsGraphicsSettings.NormalizeFpsLimit(_settings.TargetFpsLimit);
            if (_fpsLimitTactiles != null)
            {
                int[] fpsOpts = UserSettingsData.FpsLimitOptions;
                int count = Mathf.Min(_fpsLimitTactiles.Length, fpsOpts.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_fpsLimitTactiles[i] != null)
                    {
                        _fpsLimitTactiles[i].SetActiveChoice(fpsOpts[i] == fpsLimit);
                    }
                }
            }

            UpdateSettingsCrosshairPreview(style, thick, opacity);
        }

        private static void UpdateBooleanTogglePill(bool isOn, TMP_Text stateText, UnityEngine.UI.Image checkBg, Color offBg)
        {
            if (stateText != null)
            {
                stateText.text = TacOpsLoc.Get(isOn ? LocKey.PillOn : LocKey.PillOff);
                bool insidePill = checkBg != null && stateText.transform.IsChildOf(checkBg.transform);
                stateText.color = isOn
                    ? (EncoreUI.Gold)
                    : (insidePill ? new Color(0.84f, 0.89f, 0.95f, 0.95f) : TacOpsPalette.HudTextMuted);
            }
            if (checkBg != null)
            {
                checkBg.color = isOn ? EncoreUI.RGB(0x30392C) : offBg;
            }
        }

        private static void UpdateHoldToggleVisual(bool isToggle, TMP_Text stateText, UnityEngine.UI.Image checkBg, Color holdBg)
        {
            if (stateText != null)
            {
                stateText.text = TacOpsLoc.Get(isToggle ? LocKey.PillToggle : LocKey.PillHold);
                bool insidePill = checkBg != null && stateText.transform.IsChildOf(checkBg.transform);
                stateText.color = isToggle
                    ? (EncoreUI.Gold)
                    : (insidePill ? new Color(0.84f, 0.96f, 1.00f, 1f) : EncoreUI.Aqua);
            }
            if (checkBg != null)
            {
                checkBg.color = isToggle ? EncoreUI.RGB(0x30392C) : holdBg;
            }
        }

        private void UpdateSettingsCrosshairPreview(int style, float thickness, float opacity)
        {
            Color baseCol = TacOpsPalette.GetReticleColor(_settings.ReticleColor);
            if (_settingsCrosshairPreviewDot != null)
            {
                float dotSize = (style == UserSettingsData.CrosshairStyleDot ? 11f : 6.7f) * Mathf.Lerp(0.8f, 1.35f, (thickness - 0.6f) / 1.2f);
                _settingsCrosshairPreviewDot.rectTransform.sizeDelta = new Vector2(dotSize, dotSize);
                _settingsCrosshairPreviewDot.color = new Color(baseCol.r, baseCol.g, baseCol.b, opacity);
            }
            if (_settingsCrosshairPreviewProngs != null)
            {
                bool showProngs = style != UserSettingsData.CrosshairStyleDot;
                float len = style == UserSettingsData.CrosshairStyleCompact ? 9f : 13f;
                float gap = style == UserSettingsData.CrosshairStyleCompact ? 6f : 9f;
                float thickPx = 4.2f * thickness;
                Color prongCol = Color.Lerp(TacOpsPalette.HudTextPrimary, baseCol, 0.35f);
                prongCol.a = opacity;
                for (int i = 0; i < _settingsCrosshairPreviewProngs.Length; i++)
                {
                    UnityEngine.UI.Image p = _settingsCrosshairPreviewProngs[i];
                    if (p == null) continue;
                    p.enabled = showProngs;
                    p.color = prongCol;
                    p.rectTransform.sizeDelta = new Vector2(len, thickPx);
                    switch (i)
                    {
                        case 0: p.rectTransform.anchoredPosition = new Vector2(0f, gap); break;
                        case 1: p.rectTransform.anchoredPosition = new Vector2(0f, -gap); break;
                        case 2: p.rectTransform.anchoredPosition = new Vector2(-gap, 0f); break;
                        case 3: p.rectTransform.anchoredPosition = new Vector2(gap, 0f); break;
                    }
                }
            }
            if (_settingsCrosshairPreviewLabel != null)
            {
                _settingsCrosshairPreviewLabel.text = $"{TacOpsLoc.GetCrosshairStyleName(style)} · {thickness:0.00}x · {Mathf.RoundToInt(opacity * 100f)}%";
            }
        }

        private void PopulateAfterActionReport(MatchStats stats, bool recordBest = true)
        {
            RefreshDynamicAarTagText();
            ResolveAarStatTileCaptions();

            if (_hasKillhouseClearCompleted)
            {
                PopulateKillhouseClearAar(_latestClearCompleted);
                return;
            }

            ApplyAarTileCaptions(
                LocKey.AarKillsCap,
                LocKey.AarHeadshotsCap,
                LocKey.AarAccuracyCap,
                LocKey.AarStreakCap,
                LocKey.AarTimeCap,
                LocKey.AarScoreCap);

            bool isFfaMatch = _hasFfaCompleted || stats.EndReason != FfaMatchEndReason.None;
            bool isDraw = isFfaMatch && (_hasFfaCompleted ? _latestFfaCompleted.IsDraw : stats.IsDraw);
            bool victory = !isDraw && (isFfaMatch
                ? (_hasFfaCompleted ? _latestFfaCompleted.PlayerWon : stats.Victory)
                : (stats.Victory || _currentState == GameState.Victory));
            Color accent = isDraw
                ? EncoreUI.Gold
                : (victory ? EncoreUI.Aqua : TacOpsPalette.ThreatCrimson);

            if (_aarVerdictText != null)
            {
                if (isDraw)
                {
                    _aarVerdictText.text = TacOpsLoc.Get(LocKey.AarVerdictFfaDraw);
                }
                else
                {
                    _aarVerdictText.text = isFfaMatch
                        ? TacOpsLoc.Get(victory ? LocKey.AarVerdictFfaVictory : LocKey.AarVerdictFfaDefeat)
                        : TacOpsLoc.Get(victory ? LocKey.AarVerdictVictory : LocKey.AarVerdictDefeat);
                }
                _aarVerdictText.color = accent;
            }
            if (_aarSubtitleText != null)
            {
                if (isDraw)
                {
                    int tiedKills = _hasFfaCompleted ? _latestFfaCompleted.WinnerKills : stats.Kills;
                    _aarSubtitleText.text = TacOpsLoc.Format(LocKey.AarSubFfaDrawFormat, tiedKills);
                }
                else if (isFfaMatch && _hasFfaCompleted)
                {
                    LocKey subKey = _latestFfaCompleted.EndReason == FfaMatchEndReason.TimeLimitExpired
                        ? LocKey.AarSubFfaTimeLimitFormat
                        : LocKey.AarSubFfaKillTargetFormat;
                    string winnerName = string.IsNullOrEmpty(_latestFfaCompleted.WinnerCallsign)
                        ? TacOpsLoc.Get(LocKey.ScoreboardPlayerYouTag)
                        : TacOpsLoc.LocalizeEnemyName(_latestFfaCompleted.WinnerCallsign);
                    _aarSubtitleText.text = TacOpsLoc.Format(
                        subKey,
                        winnerName,
                        _latestFfaCompleted.WinnerKills,
                        Mathf.Max(1, _latestFfaCompleted.PlayerRank),
                        Mathf.Max(1, _latestFfaCompleted.TotalParticipants));
                }
                else
                {
                    _aarSubtitleText.text = victory
                        ? TacOpsLoc.Get(LocKey.AarSubVictory)
                        : TacOpsLoc.Format(LocKey.AarSubDefeatFormat, Mathf.Max(1, stats.WavesCleared + 1));
                }
            }
            if (_aarHeaderAccent != null) _aarHeaderAccent.color = accent;

            string grade;
            if (isFfaMatch)
            {
                int rank = _hasFfaCompleted ? _latestFfaCompleted.PlayerRank : stats.FinalRank;
                int totalP = _hasFfaCompleted ? _latestFfaCompleted.TotalParticipants : stats.TotalParticipants;
                grade = (_hasFfaCompleted && !string.IsNullOrEmpty(_latestFfaCompleted.RatingGrade))
                    ? _latestFfaCompleted.RatingGrade
                    : TacOpsGameLoop.ComputeFfaRatingGrade(stats, rank, Mathf.Max(1, totalP), victory);
            }
            else
            {
                grade = ComputePerformanceGrade(stats, victory);
            }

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
                if (isFfaMatch)
                {
                    int rank = Mathf.Max(1, _hasFfaCompleted ? _latestFfaCompleted.PlayerRank : stats.FinalRank);
                    int totalP = Mathf.Max(rank, _hasFfaCompleted ? _latestFfaCompleted.TotalParticipants : stats.TotalParticipants);
                    float kd = stats.Deaths > 0 ? (float)stats.Kills / stats.Deaths : stats.Kills;
                    _aarWavesValueText.text = TacOpsLoc.Format(LocKey.AarFfaRankStripFormat, rank, totalP, stats.Deaths, kd);
                }
                else
                {
                    int totalWaves = Mathf.Max(1, stats.TotalWaves > 0 ? stats.TotalWaves : 5);
                    int cleared = Mathf.Clamp(stats.WavesCleared, 0, totalWaves);
                    _aarWavesValueText.text = TacOpsLoc.Format(LocKey.AarWavesClearedFormat, cleared, totalWaves);
                }
            }

            int hsPct = stats.Kills > 0 ? Mathf.RoundToInt((stats.Headshots * 100f) / stats.Kills) : 0;
            if (_aarRedeployButton) _aarRedeployButton.gameObject.SetActive(!LanRoom.InRound);
            if (LanRoom.Teams && _aarSubtitleText)
                _aarSubtitleText.text = EncoreUI.L("我方   ","TEAM   ") + LanRoom.Current.PlayersScore + "     /     AI   " + LanRoom.Current.BotsScore;
            if (_aarKillsValueText != null) { _aarKillsValueText.text = stats.Kills.ToString(); _aarKillsValueText.color = TacOpsPalette.HudTextPrimary; }
            if (_aarHeadshotsValueText != null) { _aarHeadshotsValueText.text = $"{stats.Headshots} ({hsPct}%)"; _aarHeadshotsValueText.color = TacOpsPalette.HudTextPrimary; }
            if (_aarAccuracyValueText != null) { _aarAccuracyValueText.text = $"{stats.AccuracyPercent:0.0}%"; _aarAccuracyValueText.color = TacOpsPalette.HudTextPrimary; }
            if (_aarStreakValueText != null) { _aarStreakValueText.text = (TacOpsLoc.IsChinese ? "\u00D7" : "x") + stats.BestStreak; _aarStreakValueText.color = TacOpsPalette.HudTextPrimary; }
            if (_aarTimeValueText != null) { _aarTimeValueText.text = FormatTime(stats.ElapsedSeconds); _aarTimeValueText.color = TacOpsPalette.HudTextPrimary; }
            if (_aarScoreValueText != null) { _aarScoreValueText.text = stats.Score.ToString("N0"); _aarScoreValueText.color = TacOpsPalette.HudTextPrimary; }

            // Per-map FFA personal bests are persisted by TacOpsGameLoop; avoid polluting legacy Wave keys.
            bool isNewBest;
            if (isFfaMatch)
            {
                isNewBest = _hasFfaCompleted && _latestFfaCompleted.IsNewBestScore;
            }
            else
            {
                int prevBest = PlayerPrefs.GetInt(PrefBestScore, 0);
                isNewBest = recordBest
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
            }

            if (_aarNewBestBadge != null) _aarNewBestBadge.SetActive(isNewBest);
        }

        private void PopulateKillhouseClearAar(in KillhouseClearCompletedEvent ev)
        {
            ApplyAarTileCaptions(
                LocKey.AarClearNetTimeCap,
                LocKey.AarClearRawTimeCap,
                LocKey.AarClearBonusCap,
                LocKey.AarClearPenaltyCap,
                LocKey.AarClearBreachesCap,
                LocKey.AarClearHostagesCap);

            Color accent = ev.Completed ? EncoreUI.Aqua : TacOpsPalette.ThreatCrimson;
            if (_aarVerdictText != null)
            {
                _aarVerdictText.text = TacOpsLoc.Get(ev.Completed ? LocKey.AarVerdictClearComplete : LocKey.AarVerdictClearFailed);
                _aarVerdictText.color = accent;
            }
            if (_aarSubtitleText != null)
            {
                _aarSubtitleText.text = TacOpsLoc.Format(
                    LocKey.AarSubClearFormat,
                    FormatClearTime(ev.NetTimeSeconds),
                    ev.HostilesEliminated,
                    Mathf.Max(ev.HostilesEliminated, ev.HostilesTotal),
                    ev.BreachCount);
            }
            if (_aarHeaderAccent != null) _aarHeaderAccent.color = accent;

            string grade = string.IsNullOrEmpty(ev.RatingGrade) ? "C" : ev.RatingGrade;
            Color gradeCol = GetGradeColor(grade);
            if (_aarGradeText != null)
            {
                _aarGradeText.text = grade;
                _aarGradeText.color = gradeCol;
            }
            if (_aarGradeFrame != null)
            {
                _aarGradeFrame.color = Color.Lerp(TacOpsPalette.SteelDark, gradeCol, 0.30f);
            }

            if (_aarWavesValueText != null)
            {
                string hsCap = TacOpsLoc.Get(LocKey.AarHeadshotsCap);
                string scoreCap = TacOpsLoc.Get(LocKey.AarScoreCap);
                _aarWavesValueText.text = $"{hsCap}: {ev.Headshots}  \u00B7  {TacOpsLoc.Get(LocKey.AarAccuracyCap)}: {ev.PlayerStats.AccuracyPercent:0.0}%  \u00B7  {scoreCap}: {ev.TotalScore:N0}";
            }

            if (_aarKillsValueText != null)
            {
                _aarKillsValueText.text = FormatClearTime(ev.NetTimeSeconds);
                _aarKillsValueText.color = gradeCol;
            }
            if (_aarHeadshotsValueText != null)
            {
                _aarHeadshotsValueText.text = FormatClearTime(ev.RawElapsedSeconds);
                _aarHeadshotsValueText.color = TacOpsPalette.HudTextPrimary;
            }
            if (_aarAccuracyValueText != null)
            {
                _aarAccuracyValueText.text = $"-{ev.TimeBonusSeconds:0.0}s";
                _aarAccuracyValueText.color = ev.TimeBonusSeconds > 0.05f ? new Color(0.28f, 0.94f, 0.56f, 1f) : TacOpsPalette.HudTextMuted;
            }
            if (_aarStreakValueText != null)
            {
                _aarStreakValueText.text = $"+{ev.TimePenaltySeconds:0.0}s";
                _aarStreakValueText.color = ev.TimePenaltySeconds > 0.05f ? TacOpsPalette.ThreatCrimson : TacOpsPalette.HudTextMuted;
            }
            if (_aarTimeValueText != null)
            {
                _aarTimeValueText.text = $"{ev.BreachCount} / {ev.Headshots} HS";
                _aarTimeValueText.color = EncoreUI.Gold;
            }
            if (_aarScoreValueText != null)
            {
                _aarScoreValueText.text = $"{ev.HostagesIntact} / {Mathf.Max(ev.HostagesIntact, ev.HostagesTotal)}";
                _aarScoreValueText.color = ev.HostagePenalties > 0 ? TacOpsPalette.ThreatCrimson : EncoreUI.Aqua;
            }

            if (_aarNewBestBadge != null) _aarNewBestBadge.SetActive(ev.IsNewBestTime);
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
                case "S": return EncoreUI.Gold;
                case "A": return EncoreUI.Aqua;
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

            // Prefer canonical TacOps_UserSettings_v1 JSON whenever present.
            if (PlayerPrefs.HasKey(PrefGameLoopSettings))
            {
                string json = PlayerPrefs.GetString(PrefGameLoopSettings, string.Empty);
                if (!string.IsNullOrEmpty(json))
                {
                    try
                    {
                        UserSettingsData parsed = JsonUtility.FromJson<UserSettingsData>(json);
                        if (json.IndexOf("\"AmbienceVolume\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.AmbienceVolume = def.AmbienceVolume;
                        }
                        if (json.IndexOf("\"AutoReload\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.AutoReload = def.AutoReload;
                        }
                        if (json.IndexOf("\"ShowDamageNumbers\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.ShowDamageNumbers = def.ShowDamageNumbers;
                        }
                        if (json.IndexOf("\"ShowRadialReloadArc\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.ShowRadialReloadArc = def.ShowRadialReloadArc;
                        }
                        if (json.IndexOf("\"CrosshairThickness\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.CrosshairThickness = def.CrosshairThickness;
                        }
                        if (json.IndexOf("\"CrosshairOpacity\"", StringComparison.Ordinal) < 0)
                        {
                            parsed.CrosshairOpacity = def.CrosshairOpacity;
                        }

                        parsed.MouseSensitivity = Mathf.Clamp(parsed.MouseSensitivity <= 0.01f ? def.MouseSensitivity : parsed.MouseSensitivity, 0.2f, 3.0f);
                        parsed.AdsSensitivityMultiplier = Mathf.Clamp(parsed.AdsSensitivityMultiplier <= 0.01f ? def.AdsSensitivityMultiplier : parsed.AdsSensitivityMultiplier, 0.25f, 1.25f);
                        parsed.FieldOfView = Mathf.Clamp(parsed.FieldOfView < 50f ? def.FieldOfView : parsed.FieldOfView, 70f, 100f);
                        parsed.MasterVolume = Mathf.Clamp01(parsed.MasterVolume);
                        parsed.SfxVolume = Mathf.Clamp01(parsed.SfxVolume);
                        parsed.MusicVolume = Mathf.Clamp01(parsed.MusicVolume);
                        parsed.AmbienceVolume = Mathf.Clamp01(parsed.AmbienceVolume);
                        parsed.ReticleColor = (ReticleColorOption)Mathf.Clamp((int)parsed.ReticleColor, 0, 3);
                        parsed.Language = parsed.Language == GameLanguage.EnUs ? GameLanguage.EnUs : GameLanguage.ZhCn;
                        parsed.CrosshairStyle = Mathf.Clamp(parsed.CrosshairStyle, UserSettingsData.CrosshairStyleClassic, UserSettingsData.CrosshairStyleCompact);
                        parsed.CrosshairThickness = Mathf.Clamp(parsed.CrosshairThickness, 0.6f, 1.8f);
                        parsed.CrosshairOpacity = Mathf.Clamp(parsed.CrosshairOpacity, 0.25f, 1.0f);
                        parsed.GraphicsQuality = TacOpsGraphicsSettings.NormalizeQualityPreset(
                            PlayerPrefs.HasKey(PrefGraphicsQuality) ? PlayerPrefs.GetInt(PrefGraphicsQuality, def.GraphicsQuality) : parsed.GraphicsQuality);
                        parsed.TargetFpsLimit = TacOpsGraphicsSettings.NormalizeFpsLimit(
                            PlayerPrefs.HasKey(PrefTargetFpsLimit) ? PlayerPrefs.GetInt(PrefTargetFpsLimit, def.TargetFpsLimit) : parsed.TargetFpsLimit);
                        parsed.DisplayMode = TacOpsGraphicsSettings.NormalizeDisplayMode(
                            PlayerPrefs.HasKey(TacOpsGraphicsSettings.PrefKeyDisplayMode)
                                ? PlayerPrefs.GetInt(TacOpsGraphicsSettings.PrefKeyDisplayMode, def.DisplayMode)
                                : TacOpsGraphicsSettings.CurrentDisplayMode);
                        parsed.ResolutionWidth = PlayerPrefs.HasKey(TacOpsGraphicsSettings.PrefKeyResWidth)
                            ? PlayerPrefs.GetInt(TacOpsGraphicsSettings.PrefKeyResWidth, 0)
                            : TacOpsGraphicsSettings.CurrentResWidth;
                        parsed.ResolutionHeight = PlayerPrefs.HasKey(TacOpsGraphicsSettings.PrefKeyResHeight)
                            ? PlayerPrefs.GetInt(TacOpsGraphicsSettings.PrefKeyResHeight, 0)
                            : TacOpsGraphicsSettings.CurrentResHeight;
                        _settings = parsed;
                        return;
                    }
                    catch
                    {
                        // Fall through to read-only legacy flat migration or defaults if JSON is corrupt.
                    }
                }
            }

            // Read-only migration fallback for legacy flat PlayerPrefs keys when canonical JSON is absent.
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
                AmbienceVolume = Mathf.Clamp01(PlayerPrefs.HasKey(PrefAmbienceVol)
                    ? PlayerPrefs.GetFloat(PrefAmbienceVol, def.AmbienceVolume)
                    : PlayerPrefs.GetFloat(PrefLegacyAmbienceVol, def.AmbienceVolume)),
                ReticleColor = (ReticleColorOption)Mathf.Clamp(PlayerPrefs.GetInt(PrefReticle, (int)def.ReticleColor), 0, 3),
                Language = savedLang == (int)GameLanguage.EnUs ? GameLanguage.EnUs : GameLanguage.ZhCn,
                AutoReload = PlayerPrefs.GetInt(PrefAutoReload, def.AutoReload ? 1 : 0) == 1,
                ToggleAds = PlayerPrefs.GetInt(PrefToggleAds, def.ToggleAds ? 1 : 0) == 1,
                ToggleCrouch = PlayerPrefs.GetInt(PrefToggleCrouch, def.ToggleCrouch ? 1 : 0) == 1,
                ToggleLean = PlayerPrefs.GetInt(PrefToggleLean, def.ToggleLean ? 1 : 0) == 1,
                ShortRightClickTacStance = PlayerPrefs.GetInt(PrefShortRmbTacStance, def.ShortRightClickTacStance ? 1 : 0) == 1,
                ShowDamageNumbers = PlayerPrefs.GetInt(PrefShowDamageNumbers, def.ShowDamageNumbers ? 1 : 0) == 1,
                ShowRadialReloadArc = PlayerPrefs.GetInt(PrefShowRadialReloadArc, def.ShowRadialReloadArc ? 1 : 0) == 1,
                CrosshairStyle = Mathf.Clamp(PlayerPrefs.GetInt(PrefCrosshairStyle, def.CrosshairStyle), UserSettingsData.CrosshairStyleClassic, UserSettingsData.CrosshairStyleCompact),
                CrosshairThickness = Mathf.Clamp(PlayerPrefs.GetFloat(PrefCrosshairThickness, def.CrosshairThickness), 0.6f, 1.8f),
                CrosshairOpacity = Mathf.Clamp(PlayerPrefs.GetFloat(PrefCrosshairOpacity, def.CrosshairOpacity), 0.25f, 1.0f),
                GraphicsQuality = TacOpsGraphicsSettings.NormalizeQualityPreset(PlayerPrefs.HasKey(PrefGraphicsQuality) ? PlayerPrefs.GetInt(PrefGraphicsQuality, def.GraphicsQuality) : def.GraphicsQuality),
                TargetFpsLimit = TacOpsGraphicsSettings.NormalizeFpsLimit(PlayerPrefs.HasKey(PrefTargetFpsLimit) ? PlayerPrefs.GetInt(PrefTargetFpsLimit, def.TargetFpsLimit) : def.TargetFpsLimit),
                DisplayMode = TacOpsGraphicsSettings.NormalizeDisplayMode(
                    PlayerPrefs.HasKey(TacOpsGraphicsSettings.PrefKeyDisplayMode)
                        ? PlayerPrefs.GetInt(TacOpsGraphicsSettings.PrefKeyDisplayMode, def.DisplayMode)
                        : TacOpsGraphicsSettings.CurrentDisplayMode),
                ResolutionWidth = PlayerPrefs.HasKey(TacOpsGraphicsSettings.PrefKeyResWidth)
                    ? PlayerPrefs.GetInt(TacOpsGraphicsSettings.PrefKeyResWidth, 0)
                    : TacOpsGraphicsSettings.CurrentResWidth,
                ResolutionHeight = PlayerPrefs.HasKey(TacOpsGraphicsSettings.PrefKeyResHeight)
                    ? PlayerPrefs.GetInt(TacOpsGraphicsSettings.PrefKeyResHeight, 0)
                    : TacOpsGraphicsSettings.CurrentResHeight
            };
        }

        private void SavePersistedSettings()
        {
            _settings.AmbienceVolume = Mathf.Clamp01(_settings.AmbienceVolume);
            _settings.GraphicsQuality = TacOpsGraphicsSettings.NormalizeQualityPreset(_settings.GraphicsQuality);
            _settings.TargetFpsLimit = TacOpsGraphicsSettings.NormalizeFpsLimit(_settings.TargetFpsLimit);
            _settings.DisplayMode = TacOpsGraphicsSettings.NormalizeDisplayMode(_settings.DisplayMode);

            // Persist canonical UserSettings JSON + startup graphics/display keys read by TacOpsGraphicsSettings only.
            // Stop mirror-writing legacy flat slider/toggle keys (read-only migration remains in LoadPersistedSettings).
            PlayerPrefs.SetString(PrefGameLoopSettings, JsonUtility.ToJson(_settings));
            PlayerPrefs.SetInt(PrefGraphicsQuality, _settings.GraphicsQuality);
            PlayerPrefs.SetInt(PrefTargetFpsLimit, _settings.TargetFpsLimit);
            if (!TacOpsGraphicsSettings.HasCommandLineDisplayOverride())
            {
                PlayerPrefs.SetInt(TacOpsGraphicsSettings.PrefKeyDisplayMode, _settings.DisplayMode);
                PlayerPrefs.SetInt(TacOpsGraphicsSettings.PrefKeyResWidth, Mathf.Max(0, _settings.ResolutionWidth));
                PlayerPrefs.SetInt(TacOpsGraphicsSettings.PrefKeyResHeight, Mathf.Max(0, _settings.ResolutionHeight));
            }
            PurgeLegacyFlatSettingsKeys();
            PlayerPrefs.Save();
        }

        private static bool HasAnyLegacyFlatSettingsKey()
        {
            return PlayerPrefs.HasKey(PrefSens)
                || PlayerPrefs.HasKey(PrefAdsMult)
                || PlayerPrefs.HasKey(PrefFov)
                || PlayerPrefs.HasKey(PrefInvertY)
                || PlayerPrefs.HasKey(PrefMasterVol)
                || PlayerPrefs.HasKey(PrefSfxVol)
                || PlayerPrefs.HasKey(PrefMusicVol)
                || PlayerPrefs.HasKey(PrefAmbienceVol)
                || PlayerPrefs.HasKey(PrefLegacyAmbienceVol)
                || PlayerPrefs.HasKey(PrefReticle)
                || PlayerPrefs.HasKey(PrefLanguage)
                || PlayerPrefs.HasKey(PrefAutoReload)
                || PlayerPrefs.HasKey(PrefToggleAds)
                || PlayerPrefs.HasKey(PrefToggleCrouch)
                || PlayerPrefs.HasKey(PrefToggleLean)
                || PlayerPrefs.HasKey(PrefShortRmbTacStance)
                || PlayerPrefs.HasKey(PrefShowDamageNumbers)
                || PlayerPrefs.HasKey(PrefShowRadialReloadArc)
                || PlayerPrefs.HasKey(PrefCrosshairStyle)
                || PlayerPrefs.HasKey(PrefCrosshairThickness)
                || PlayerPrefs.HasKey(PrefCrosshairOpacity);
        }

        private static void PurgeLegacyFlatSettingsKeys()
        {
            PlayerPrefs.DeleteKey(PrefSens);
            PlayerPrefs.DeleteKey(PrefAdsMult);
            PlayerPrefs.DeleteKey(PrefFov);
            PlayerPrefs.DeleteKey(PrefInvertY);
            PlayerPrefs.DeleteKey(PrefMasterVol);
            PlayerPrefs.DeleteKey(PrefSfxVol);
            PlayerPrefs.DeleteKey(PrefMusicVol);
            PlayerPrefs.DeleteKey(PrefAmbienceVol);
            PlayerPrefs.DeleteKey(PrefLegacyAmbienceVol);
            PlayerPrefs.DeleteKey(PrefReticle);
            PlayerPrefs.DeleteKey(PrefLanguage);
            PlayerPrefs.DeleteKey(PrefAutoReload);
            PlayerPrefs.DeleteKey(PrefToggleAds);
            PlayerPrefs.DeleteKey(PrefToggleCrouch);
            PlayerPrefs.DeleteKey(PrefToggleLean);
            PlayerPrefs.DeleteKey(PrefShortRmbTacStance);
            PlayerPrefs.DeleteKey(PrefShowDamageNumbers);
            PlayerPrefs.DeleteKey(PrefShowRadialReloadArc);
            PlayerPrefs.DeleteKey(PrefCrosshairStyle);
            PlayerPrefs.DeleteKey(PrefCrosshairThickness);
            PlayerPrefs.DeleteKey(PrefCrosshairOpacity);
        }

        // =========================================================================
        // Stage 1-2 Polish: MainTitle Guard, Dynamic AAR Tag, Display/Keybinds Tabs, 8-Weapon Loadout
        // =========================================================================

        private int _activeSettingsTab;
        private GameObject _settingsGeneralTabBtnGo;
        private GameObject _settingsKeybindsTabBtnGo;
        private TMP_Text _settingsGeneralTabLabel;
        private TMP_Text _settingsKeybindsTabLabel;
        private UnityEngine.UI.Image _settingsGeneralTabBg;
        private UnityEngine.UI.Image _settingsKeybindsTabBg;
        private GameObject _settingsKeybindsPanel;
        private GameObject _settingsDisplayStrip;
        private TMP_Text _displayModeRowLabel;
        private TMP_Text _resolutionRowLabel;
        private TMP_Text _resolutionValueLabel;
        private UnityEngine.UI.Image[] _displayModeBtnBgs = Array.Empty<UnityEngine.UI.Image>();
        private TMP_Text[] _displayModeBtnLabels = Array.Empty<TMP_Text>();
        private Vector2Int[] _availableResolutions = Array.Empty<Vector2Int>();

        private struct KeybindRowRef
        {
            public string ActionName;
            public LocKey LabelKey;
            public TMP_Text ActionLabel;
            public TMP_Text KeyValueText;
            public UnityEngine.UI.Image KeyPillBg;
        }
        private readonly List<KeybindRowRef> _keybindRows = new List<KeybindRowRef>(12);
        private TMP_Text _keybindResetLabel;
        private string _activeRebindingAction;

        private struct LoadoutWeaponBtnRef
        {
            public WeaponId WeaponId;
            public UnityEngine.UI.Image BgImage;
            public UnityEngine.UI.Image AccentBar;
            public TMP_Text CodeText;
            public TMP_Text SubText;
        }
        private GameObject _eightWeaponLoadoutRoot;
        private readonly List<LoadoutWeaponBtnRef> _loadoutWeaponButtons = new List<LoadoutWeaponBtnRef>(10);
        private WeaponId _inspectedLoadoutWeapon = WeaponId.M4A1;
        private TMP_Text _loadoutLongHdrText;
        private TMP_Text _loadoutSidearmHdrText;
        private TMP_Text _inspectTitleText;
        private TMP_Text _inspectOpticText;
        private TMP_Text _inspectLaserText;
        private TMP_Text _inspectEquippedTagText;
        private UnityEngine.UI.Image _inspectSilhouette;
        private readonly RectTransform[] _inspectStatFills = new RectTransform[4];
        private readonly TMP_Text[] _inspectStatLabels = new TMP_Text[4];
        private readonly TMP_Text[] _inspectStatValues = new TMP_Text[4];
        private readonly Dictionary<WeaponId, Sprite> _weaponSpriteCache = new Dictionary<WeaponId, Sprite>(10);

        private void EnsureTitleHeaderMetrics()
        {
            if (_titleMainText != null)
            {
                RectTransform rt = _titleMainText.rectTransform;
                if (rt.sizeDelta.y < 60f)
                {
                    rt.sizeDelta = new Vector2(rt.sizeDelta.x, 62f);
                }
                _titleMainText.enableAutoSizing = true;
                _titleMainText.fontSizeMin = Mathf.Min(_titleMainText.fontSizeMin, 22f);
                _titleMainText.fontSizeMax = Mathf.Min(_titleMainText.fontSizeMax, 42f);
                _titleMainText.characterSpacing = Mathf.Min(_titleMainText.characterSpacing, 2.2f);
            }
        }

        private void ResolveDynamicAarTag()
        {
            if (_aarTagText == null && _afterActionScreen != null && _afterActionScreen.Root != null)
            {
                Transform tagTf = _afterActionScreen.Root.transform.Find("AfterActionCard/AarTag");
                if (tagTf != null)
                {
                    _aarTagText = tagTf.GetComponent<TMP_Text>();
                }
            }
        }

        private void RefreshDynamicAarTagText()
        {
            ResolveDynamicAarTag();
            if (_aarTagText == null) return;
            string mapName = TacOpsLoc.GetMapDisplayName(SceneManager.GetActiveScene().name);
            _aarTagText.text = TacOpsLoc.Format(LocKey.AarTagFormat, mapName);
        }

        private TMP_FontAsset ResolveShellFont()
        {
            if (_titleMainText != null && _titleMainText.font != null) return _titleMainText.font;
            if (_pauseTelemetryText != null && _pauseTelemetryText.font != null) return _pauseTelemetryText.font;
            if (_bestScoreValueText != null && _bestScoreValueText.font != null) return _bestScoreValueText.font;
            return TMP_Settings.defaultFontAsset;
        }

        private Sprite ResolveBarSprite()
        {
            if (_armoryFeedbackBg != null && _armoryFeedbackBg.sprite != null) return _armoryFeedbackBg.sprite;
            if (_autoReloadCheckBg != null && _autoReloadCheckBg.sprite != null) return _autoReloadCheckBg.sprite;
            return null;
        }

        private static TacOpsPlayerInput FindPlayerInput()
        {
            return FindAnyObjectByType<TacOpsPlayerInput>();
        }

        private void CancelActiveKeybindCapture()
        {
            _activeRebindingAction = null;
            TacOpsPlayerInput input = FindPlayerInput();
            if (input != null && input.IsRebinding)
            {
                input.CancelActiveRebind();
            }
        }

        private void EnsureSettingsDisplayAndKeybindsUi()
        {
            if (_settingsScreen == null || _settingsScreen.Root == null) return;
            Transform cardTf = _settingsScreen.Root.transform.Find("SettingsCard");
            if (cardTf is not RectTransform cardRt) return;
            if (cardTf.Find("SettingsTabBar") != null) return;

            TMP_FontAsset font = ResolveShellFont();
            Sprite barSprite = ResolveBarSprite();

            // Expand SettingsCard slightly (842 -> 906px) to cleanly host Display Mode + Resolution without crowding
            if (cardRt.sizeDelta.y < 906f)
            {
                cardRt.sizeDelta = new Vector2(cardRt.sizeDelta.x, 906f);
            }

            // 1. Top-Right Tab Switcher on SettingsCard header
            GameObject tabBar = new GameObject("SettingsTabBar", typeof(RectTransform));
            tabBar.transform.SetParent(cardTf, false);
            RectTransform tbRt = (RectTransform)tabBar.transform;
            tbRt.anchorMin = new Vector2(1f, 1f);
            tbRt.anchorMax = new Vector2(1f, 1f);
            tbRt.pivot = new Vector2(1f, 1f);
            tbRt.anchoredPosition = new Vector2(-38f, -24f);
            tbRt.sizeDelta = new Vector2(396f, 40f);

            UnityEngine.UI.Button tabGenBtn = BuildRuntimePillButton(
                tbRt, "TabGeneral", barSprite, font, new Vector2(0f, 0f), new Vector2(218f, 38f),
                out _settingsGeneralTabBg, out _settingsGeneralTabLabel);
            _settingsGeneralTabBtnGo = tabGenBtn.gameObject;
            tabGenBtn.onClick.AddListener(() => { TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.85f); SwitchSettingsTab(0); });

            UnityEngine.UI.Button tabKbBtn = BuildRuntimePillButton(
                tbRt, "TabKeybinds", barSprite, font, new Vector2(226f, 0f), new Vector2(170f, 38f),
                out _settingsKeybindsTabBg, out _settingsKeybindsTabLabel);
            _settingsKeybindsTabBtnGo = tabKbBtn.gameObject;
            tabKbBtn.onClick.AddListener(() => { TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.85f); SwitchSettingsTab(1); });

            // 2. Display Mode + Resolution Row right beneath GraphicsPerformanceStrip (y = -754)
            _availableResolutions = TacOpsGraphicsSettings.GetAvailableResolutions().ToArray();
            GameObject dispGo = new GameObject("DisplayResolutionStrip", typeof(RectTransform));
            dispGo.transform.SetParent(cardTf, false);
            RectTransform dispRt = (RectTransform)dispGo.transform;
            dispRt.anchorMin = new Vector2(0.5f, 1f);
            dispRt.anchorMax = new Vector2(0.5f, 1f);
            dispRt.pivot = new Vector2(0.5f, 1f);
            dispRt.anchoredPosition = new Vector2(0f, -756f);
            dispRt.sizeDelta = new Vector2(1144f, 48f);
            _settingsDisplayStrip = dispGo;

            // Left half: Display Mode (Fullscreen / Borderless / Windowed)
            GameObject dmRow = CreateRuntimePanel(dispRt, "Row_DisplayMode", barSprite, new Color(0.08f, 0.115f, 0.165f, 0.90f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(556f, 48f));
            _displayModeRowLabel = CreateRuntimeTmp(dmRow.transform, "Label", font, 16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft);
            SetRuntimeRect(_displayModeRowLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(150f, 30f));

            _displayModeBtnBgs = new UnityEngine.UI.Image[3];
            _displayModeBtnLabels = new TMP_Text[3];
            for (int i = 0; i < 3; i++)
            {
                int modeIdx = i;
                UnityEngine.UI.Button mBtn = BuildRuntimePillButton(
                    dmRow.transform, $"BtnDisplayMode_{i}", barSprite, font,
                    new Vector2(174f + i * 124f, -8f), new Vector2(118f, 32f),
                    out _displayModeBtnBgs[i], out _displayModeBtnLabels[i]);
                mBtn.onClick.AddListener(() => SelectDisplayMode(modeIdx));
            }

            // Right half: Resolution Stepper (< 1920 x 1080 >)
            GameObject resRow = CreateRuntimePanel(dispRt, "Row_Resolution", barSprite, new Color(0.08f, 0.115f, 0.165f, 0.90f),
                new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(556f, 48f));
            _resolutionRowLabel = CreateRuntimeTmp(resRow.transform, "Label", font, 16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft);
            SetRuntimeRect(_resolutionRowLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(142f, 30f));

            UnityEngine.UI.Button resPrev = BuildRuntimePillButton(resRow.transform, "BtnResPrev", barSprite, font,
                new Vector2(174f, -8f), new Vector2(46f, 32f), out _, out TMP_Text prevTxt);
            prevTxt.text = "<";
            resPrev.onClick.AddListener(() => StepResolution(-1));

            _resolutionValueLabel = CreateRuntimeTmp(resRow.transform, "ResolutionVal", font, 16f, EncoreUI.Gold, TextAlignmentOptions.Center);
            _resolutionValueLabel.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_resolutionValueLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(226f, 0f), new Vector2(256f, 32f));

            UnityEngine.UI.Button resNext = BuildRuntimePillButton(resRow.transform, "BtnResNext", barSprite, font,
                new Vector2(492f, -8f), new Vector2(46f, 32f), out _, out TMP_Text nextTxt);
            nextTxt.text = ">";
            resNext.onClick.AddListener(() => StepResolution(1));

            // 3. Keybinds Tab Panel — Full 2-Column Scrollable 24-Key Grid (12 Core FPS + 12 Tactical, zero dead void)
            GameObject kbPanel = new GameObject("KeybindsTabPanel", typeof(RectTransform));
            kbPanel.transform.SetParent(cardTf, false);
            RectTransform kbRt = (RectTransform)kbPanel.transform;
            kbRt.anchorMin = new Vector2(0.5f, 1f);
            kbRt.anchorMax = new Vector2(0.5f, 1f);
            kbRt.pivot = new Vector2(0.5f, 1f);
            kbRt.anchoredPosition = new Vector2(0f, -94f);
            kbRt.sizeDelta = new Vector2(1144f, 714f);
            _settingsKeybindsPanel = kbPanel;

            // Scroll viewport with RectMask2D
            GameObject scrollViewport = new GameObject("KeybindsScrollViewport", typeof(RectTransform), typeof(UnityEngine.UI.RectMask2D), typeof(UnityEngine.UI.Image));
            scrollViewport.transform.SetParent(kbRt, false);
            RectTransform vpRt = (RectTransform)scrollViewport.transform;
            SetRuntimeRect(vpRt, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(1144f, 656f));
            UnityEngine.UI.Image vpImg = scrollViewport.GetComponent<UnityEngine.UI.Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.01f);
            vpImg.raycastTarget = true;

            GameObject scrollContent = new GameObject("KeybindsScrollContent", typeof(RectTransform));
            scrollContent.transform.SetParent(vpRt, false);
            RectTransform contentRt = (RectTransform)scrollContent.transform;
            SetRuntimeRect(contentRt, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(1144f, 636f));

            UnityEngine.UI.ScrollRect scrollRect = scrollViewport.AddComponent<UnityEngine.UI.ScrollRect>();
            scrollRect.content = contentRt;
            scrollRect.viewport = vpRt;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 36f;

            // Column Section Headers
            _keybindCoreHeaderText = CreateRuntimeTmp(contentRt, "CoreHeader", font, 14f, EncoreUI.Gold, TextAlignmentOptions.MidlineLeft);
            _keybindCoreHeaderText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_keybindCoreHeaderText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, 0f), new Vector2(548f, 24f));

            _keybindTacticalHeaderText = CreateRuntimeTmp(contentRt, "TacticalHeader", font, 14f, EncoreUI.Aqua, TextAlignmentOptions.MidlineLeft);
            _keybindTacticalHeaderText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_keybindTacticalHeaderText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(592f, 0f), new Vector2(548f, 24f));

            (string action, LocKey key)[] coreDefs =
            {
                ("MoveForward", LocKey.KeybindMoveForward),
                ("MoveBack",    LocKey.KeybindMoveBack),
                ("MoveLeft",    LocKey.KeybindMoveLeft),
                ("MoveRight",   LocKey.KeybindMoveRight),
                ("Sprint",      LocKey.KeybindSprint),
                ("Crouch",      LocKey.KeybindCrouch),
                ("Jump",        LocKey.KeybindJump),
                ("Slot1",       LocKey.KeybindSlot1),
                ("Slot2",       LocKey.KeybindSlot2),
                ("Slot3",       LocKey.KeybindSlot3),
                ("Fire",        LocKey.KeybindFire),
                ("Aim",         LocKey.KeybindAim)
            };

            (string action, LocKey key)[] tacticalDefs =
            {
                ("Reload",          LocKey.KeybindReload),
                ("LeanLeft",        LocKey.KeybindLeanLeft),
                ("LeanRight",       LocKey.KeybindLeanRight),
                ("TacStanceToggle", LocKey.KeybindTacStance),
                ("FireModeToggle",  LocKey.KeybindFireMode),
                ("DropWeapon",      LocKey.KeybindDropWeapon),
                ("Grenade",         LocKey.KeybindGrenade),
                ("Melee",           LocKey.KeybindMelee),
                ("Interact",        LocKey.KeybindInteract),
                ("ToggleLaser",     LocKey.KeybindLaser),
                ("Scoreboard",      LocKey.KeybindInspect),
                ("QuickSwitch",     LocKey.KeybindQuickSwitch)
            };

            _keybindRows.Clear();
            BuildKeybindColumn(contentRt, coreDefs, 0f, barSprite, font);
            BuildKeybindColumn(contentRt, tacticalDefs, 588f, barSprite, font);

            UnityEngine.UI.Button resetKbBtn = BuildRuntimePillButton(kbRt, "BtnResetKeybinds", barSprite, font,
                new Vector2(0f, -666f), new Vector2(268f, 42f), out UnityEngine.UI.Image rstBg, out _keybindResetLabel);
            rstBg.color = new Color(0.24f, 0.14f, 0.14f, 0.95f);
            resetKbBtn.onClick.AddListener(OnResetAllKeybindsClicked);

            UnityEngine.UI.Button kbControlsGuideBtn = BuildRuntimePillButton(kbRt, "BtnKeybindControlsGuide", barSprite, font,
                new Vector2(886f, -666f), new Vector2(258f, 42f), out UnityEngine.UI.Image guideBg, out _settingsControlsGuideLabel);
            guideBg.color = new Color(0.08f, 0.20f, 0.28f, 0.95f);
            kbControlsGuideBtn.onClick.AddListener(() =>
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.88f);
                SetControlsGuideOpen(true);
            });

            kbPanel.SetActive(false);
            TacOpsLayers.SetLayerRecursively(tabBar, TacOpsLayers.UI);
            TacOpsLayers.SetLayerRecursively(dispGo, TacOpsLayers.UI);
            TacOpsLayers.SetLayerRecursively(kbPanel, TacOpsLayers.UI);

            SwitchSettingsTab(0);
            RefreshDisplayAndKeybindsLabels();
        }

        private void BuildKeybindColumn(RectTransform parent, (string action, LocKey key)[] defs, float columnX, Sprite barSprite, TMP_FontAsset font)
        {
            for (int i = 0; i < defs.Length; i++)
            {
                float y = -28f - i * 50f;
                GameObject rowPanel = CreateRuntimePanel(parent, $"Keybind_{defs[i].action}", barSprite,
                    new Color(0.075f, 0.110f, 0.160f, 0.92f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(columnX, y), new Vector2(556f, 46f));

                TMP_Text actLbl = CreateRuntimeTmp(rowPanel.transform, "ActionLabel", font, 15.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft);
                actLbl.enableAutoSizing = true;
                actLbl.fontSizeMin = 12f;
                actLbl.fontSizeMax = 15.5f;
                SetRuntimeRect(actLbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(290f, 30f));

                string capturedAction = defs[i].action;
                UnityEngine.UI.Button keyBtn = BuildRuntimePillButton(rowPanel.transform, "BtnBind", barSprite, font,
                    new Vector2(316f, -7f), new Vector2(226f, 32f), out UnityEngine.UI.Image keyBg, out TMP_Text keyLbl);
                keyLbl.fontSize = 14.5f;
                keyBtn.onClick.AddListener(() => OnKeybindRowClicked(capturedAction));

                _keybindRows.Add(new KeybindRowRef
                {
                    ActionName = capturedAction,
                    LabelKey = defs[i].key,
                    ActionLabel = actLbl,
                    KeyValueText = keyLbl,
                    KeyPillBg = keyBg
                });
            }
        }

        private void SwitchSettingsTab(int tabIndex)
        {
            _activeSettingsTab = tabIndex == 1 ? 1 : 0;
            bool showGeneral = _activeSettingsTab == 0;
            if (!showGeneral)
            {
                RefreshKeybindButtonLabels();
            }
            else
            {
                CancelActiveKeybindCapture();
            }

            if (_settingsScreen != null && _settingsScreen.Root != null)
            {
                Transform card = _settingsScreen.Root.transform.Find("SettingsCard");
                if (card != null)
                {
                    string[] generalNames = { "SettingRows", "SettingRowsRight", "SettingsColumnDivider", "GraphicsPerformanceStrip" };
                    for (int i = 0; i < generalNames.Length; i++)
                    {
                        Transform t = card.Find(generalNames[i]);
                        if (t != null) t.gameObject.SetActive(showGeneral);
                    }
                }
            }

            if (_settingsDisplayStrip != null) _settingsDisplayStrip.SetActive(showGeneral);
            if (_settingsKeybindsPanel != null) _settingsKeybindsPanel.SetActive(!showGeneral);

            Color activeBg = EncoreUI.Gold;
            Color idleBg = EncoreDesign.Slate;
            if (_settingsGeneralTabBg != null) _settingsGeneralTabBg.color = showGeneral ? activeBg : idleBg;
            if (_settingsKeybindsTabBg != null) _settingsKeybindsTabBg.color = !showGeneral ? activeBg : idleBg;
            if (_settingsGeneralTabLabel != null) _settingsGeneralTabLabel.color = showGeneral ? TacOpsPalette.ShadowSlate : TacOpsPalette.HudTextPrimary;
            if (_settingsKeybindsTabLabel != null) _settingsKeybindsTabLabel.color = !showGeneral ? TacOpsPalette.ShadowSlate : TacOpsPalette.HudTextPrimary;
        }

        private void SelectDisplayMode(int mode)
        {
            int normalized = TacOpsGraphicsSettings.NormalizeDisplayMode(mode);
            _settings.DisplayMode = normalized;
            TacOpsGraphicsSettings.GetNativeDisplayResolution(out int nativeW, out int nativeH);
            if (normalized == UserSettingsData.DisplayModeBorderless)
            {
                // Borderless fullscreen always snaps to crisp 1:1 native desktop pixels so it never stretches a blurry lower-res buffer.
                _settings.ResolutionWidth = nativeW;
                _settings.ResolutionHeight = nativeH;
            }
            else if (normalized == UserSettingsData.DisplayModeWindowed
                && (_settings.ResolutionWidth <= 0 || _settings.ResolutionWidth >= nativeW))
            {
                // Pick a comfortable bordered window size that fits cleanly inside the desktop work area.
                _settings.ResolutionWidth = nativeW >= 2560 ? 1920 : 1280;
                _settings.ResolutionHeight = nativeW >= 2560 ? 1080 : 720;
            }
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            TacOpsGraphicsSettings.ApplyDisplay(_settings.DisplayMode, _settings.ResolutionWidth, _settings.ResolutionHeight);
            PushSettingsLive();
            SavePersistedSettings();
            RefreshDisplayAndKeybindsLabels();
        }

        private void StepResolution(int delta)
        {
            if (_availableResolutions == null || _availableResolutions.Length == 0)
            {
                _availableResolutions = TacOpsGraphicsSettings.GetAvailableResolutions().ToArray();
            }
            if (_availableResolutions.Length == 0) return;

            int curW = _settings.ResolutionWidth > 0 ? _settings.ResolutionWidth : Screen.width;
            int curH = _settings.ResolutionHeight > 0 ? _settings.ResolutionHeight : Screen.height;
            int idx = _availableResolutions.Length - 1;
            for (int i = 0; i < _availableResolutions.Length; i++)
            {
                if (_availableResolutions[i].x == curW && _availableResolutions[i].y == curH)
                {
                    idx = i;
                    break;
                }
            }

            idx = (idx + delta + _availableResolutions.Length) % _availableResolutions.Length;
            _settings.ResolutionWidth = _availableResolutions[idx].x;
            _settings.ResolutionHeight = _availableResolutions[idx].y;

            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            TacOpsGraphicsSettings.ApplyDisplay(_settings.DisplayMode, _settings.ResolutionWidth, _settings.ResolutionHeight);
            PushSettingsLive();
            SavePersistedSettings();
            RefreshDisplayAndKeybindsLabels();
        }

        private void OnKeybindRowClicked(string actionName)
        {
            TacOpsPlayerInput input = FindPlayerInput();
            if (input == null)
            {
                return;
            }

            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.88f);
            _activeRebindingAction = actionName;
            RefreshKeybindButtonLabels();
            input.StartInteractiveRebind(actionName, (applied, _) =>
            {
                _activeRebindingAction = null;
                TacOpsServices.Audio?.PlayUI(applied ? SoundEventId.ResupplyPickup : SoundEventId.UiClick, 0.72f);
                RefreshKeybindButtonLabels();
            });
        }

        private void OnResetAllKeybindsClicked()
        {
            TacOpsPlayerInput input = FindPlayerInput();
            if (input != null)
            {
                input.ResetAllBindingOverrides();
            }
            _activeRebindingAction = null;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
            RefreshKeybindButtonLabels();
        }

        private void RefreshDisplayAndKeybindsLabels()
        {
            if (_settingsGeneralTabLabel != null) _settingsGeneralTabLabel.text = TacOpsLoc.Get(LocKey.SettingsTabGeneral);
            if (_settingsKeybindsTabLabel != null) _settingsKeybindsTabLabel.text = TacOpsLoc.Get(LocKey.SettingsTabKeybinds);
            if (_displayModeRowLabel != null) _displayModeRowLabel.text = TacOpsLoc.Get(LocKey.SettingDisplayMode);
            if (_resolutionRowLabel != null) _resolutionRowLabel.text = TacOpsLoc.Get(LocKey.SettingResolution);
            if (_keybindResetLabel != null) _keybindResetLabel.text = TacOpsLoc.Get(LocKey.KeybindResetAll);
            if (_keybindCoreHeaderText != null) _keybindCoreHeaderText.text = TacOpsLoc.Get(LocKey.KeybindSectionCore);
            if (_keybindTacticalHeaderText != null) _keybindTacticalHeaderText.text = TacOpsLoc.Get(LocKey.KeybindSectionTactical);
            if (_settingsControlsGuideLabel != null) _settingsControlsGuideLabel.text = TacOpsLoc.Get(LocKey.BtnControlsGuide);

            LocKey[] dmKeys = { LocKey.DisplayModeFullscreen, LocKey.DisplayModeBorderless, LocKey.DisplayModeWindowed };
            int curMode = TacOpsGraphicsSettings.NormalizeDisplayMode(_settings.DisplayMode);
            for (int i = 0; i < _displayModeBtnLabels.Length && i < 3; i++)
            {
                bool active = i == curMode;
                if (_displayModeBtnLabels[i] != null)
                {
                    _displayModeBtnLabels[i].text = TacOpsLoc.Get(dmKeys[i]);
                    _displayModeBtnLabels[i].color = active ? TacOpsPalette.ShadowSlate : TacOpsPalette.HudTextPrimary;
                }
                if (_displayModeBtnBgs[i] != null)
                {
                    _displayModeBtnBgs[i].color = active ? EncoreUI.Gold : EncoreDesign.Slate;
                }
            }

            if (_resolutionValueLabel != null)
            {
                int w = _settings.ResolutionWidth >= 1280 ? _settings.ResolutionWidth : TacOpsGraphicsSettings.CurrentResWidth;
                int h = _settings.ResolutionHeight >= 720 ? _settings.ResolutionHeight : TacOpsGraphicsSettings.CurrentResHeight;
                _resolutionValueLabel.text = $"{w} × {h}";
            }

            RefreshKeybindButtonLabels();
        }

        private void RefreshKeybindButtonLabels()
        {
            TacOpsPlayerInput input = FindPlayerInput();
            for (int i = 0; i < _keybindRows.Count; i++)
            {
                KeybindRowRef row = _keybindRows[i];
                if (row.ActionLabel != null)
                {
                    row.ActionLabel.text = TacOpsLoc.Get(row.LabelKey);
                }
                bool waiting = string.Equals(_activeRebindingAction, row.ActionName, StringComparison.OrdinalIgnoreCase);
                if (row.KeyValueText != null)
                {
                    row.KeyValueText.text = waiting
                        ? TacOpsLoc.Get(LocKey.KeybindPressAnyKey)
                        : (input != null ? input.GetBindingDisplayString(row.ActionName) : "—");
                    row.KeyValueText.color = waiting ? TacOpsPalette.ShadowSlate : EncoreUI.Frost;
                }
                if (row.KeyPillBg != null)
                {
                    row.KeyPillBg.color = waiting
                        ? EncoreUI.Gold
                        : EncoreDesign.Slate;
                }
            }
        }

        private void CacheWeaponSpritesFromScene()
        {
            if (_weaponSpriteCache.Count >= 6) return;
            if (_armoryCards != null)
            {
                for (int i = 0; i < _armoryCards.Length; i++)
                {
                    ArmoryCardSlot c = _armoryCards[i];
                    if (c == null || c.WeaponIconImage == null || c.WeaponIconImage.sprite == null) continue;
                    WeaponId id = c.ItemId switch
                    {
                        ArmoryItemId.HandCannonHc50 => WeaponId.HC50,
                        ArmoryItemId.SmgPdw7 => WeaponId.MP7,
                        ArmoryItemId.ShotgunB12 => WeaponId.M870,
                        ArmoryItemId.CarbineVx4 => WeaponId.M4A1,
                        ArmoryItemId.HeavyRifleKr76 => WeaponId.KR76,
                        ArmoryItemId.LmgMg55 => WeaponId.MG55,
                        ArmoryItemId.SniperSr7 => WeaponId.SR7,
                        ArmoryItemId.ShotgunChigurh => WeaponId.Chigurh,
                        ArmoryItemId.SniperOryx => WeaponId.Oryx,
                        _ => WeaponId.None
                    };
                    if (id != WeaponId.None) _weaponSpriteCache[id] = c.WeaponIconImage.sprite;
                }
            }
            if (_loadoutScreen != null && _loadoutScreen.Root != null)
            {
                Transform card = _loadoutScreen.Root.transform.Find("LoadoutCard");
                if (card != null)
                {
                    TryCacheSpriteFromPath(card, "Card_M4A1/Silhouette", WeaponId.M4A1);
                    TryCacheSpriteFromPath(card, "Card_MP7/Silhouette", WeaponId.MP7);
                    TryCacheSpriteFromPath(card, "SidearmSummary/M1911Mini", WeaponId.M1911);
                }
            }
        }

        private void TryCacheSpriteFromPath(Transform root, string path, WeaponId id)
        {
            if (_weaponSpriteCache.ContainsKey(id)) return;
            Transform tf = root.Find(path);
            UnityEngine.UI.Image img = tf != null ? tf.GetComponent<UnityEngine.UI.Image>() : null;
            if (img != null && img.sprite != null) _weaponSpriteCache[id] = img.sprite;
        }

        private void EnsureEightWeaponLoadoutUi()
        {
            if (_loadoutScreen == null || _loadoutScreen.Root == null) return;
            Transform cardTf = _loadoutScreen.Root.transform.Find("LoadoutCard");
            if (cardTf == null || cardTf.Find("EightWeaponArsenalRoot") != null) return;

            CacheWeaponSpritesFromScene();
            TMP_FontAsset font = ResolveShellFont();
            Sprite barSprite = ResolveBarSprite();

            // Expand LoadoutCard cleanly for the interactive 3D Weapon Turntable + 3-Slot Attachment Workshop
            if (cardTf is RectTransform cardRt)
            {
                cardRt.sizeDelta = new Vector2(1160f, 800f);
                Transform topAccent = cardTf.Find("TopAccent");
                if (topAccent is RectTransform taRt) taRt.sizeDelta = new Vector2(1088f, 4f);
            }

            // Hide legacy 2-weapon cards, static summary strip, and old bottom reticle strip (rebuilt cleanly in left column)
            string[] hideLegacy =
            {
                "Card_M4A1", "Card_MP7", "PrimaryHeader", "SidearmSummary",
                "ReticleHeader", "Reticle_Amber", "Reticle_Crimson", "Reticle_Cyan", "Reticle_Green", "ReticlePreviewBox"
            };
            for (int i = 0; i < hideLegacy.Length; i++)
            {
                Transform oldTf = cardTf.Find(hideLegacy[i]);
                if (oldTf != null) oldTf.gameObject.SetActive(false);
            }

            // Attach or find our isolated 3D weapon preview turntable stage
            _loadoutPreviewStage = GetComponent<TacOpsLoadoutPreviewStage>() ?? gameObject.AddComponent<TacOpsLoadoutPreviewStage>();
            _loadoutPreviewStage.EnsureInitialized();

            GameObject rootGo = new GameObject("EightWeaponArsenalRoot", typeof(RectTransform));
            rootGo.transform.SetParent(cardTf, false);
            RectTransform rt = (RectTransform)rootGo.transform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -88f);
            rt.sizeDelta = new Vector2(1088f, 616f);
            _eightWeaponLoadoutRoot = rootGo;

            // === LEFT COLUMN (448px): 6 Long Guns (2x3) + 2 Sidearms (2x1) + Reticle Color Picker ===
            _loadoutLongHdrText = CreateRuntimeTmp(rt, "LongGunHeader", font, 13.5f, EncoreUI.Gold, TextAlignmentOptions.MidlineLeft);
            _loadoutLongHdrText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_loadoutLongHdrText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(448f, 20f));

            WeaponId[] longGuns = { WeaponId.MP7, WeaponId.M870, WeaponId.M4A1, WeaponId.KR76, WeaponId.MG55, WeaponId.SR7, WeaponId.Chigurh, WeaponId.Oryx };
            _loadoutWeaponButtons.Clear();
            for (int i = 0; i < longGuns.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                AddLoadoutWeaponSelectorTile(rt, longGuns[i], barSprite, font, new Vector2(col * 228f, -24f - row * 74f), new Vector2(220f, 66f));
            }

            _loadoutSidearmHdrText = CreateRuntimeTmp(rt, "SidearmHeader", font, 13.5f, EncoreUI.Aqua, TextAlignmentOptions.MidlineLeft);
            _loadoutSidearmHdrText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_loadoutSidearmHdrText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -254f), new Vector2(448f, 20f));

            WeaponId[] sidearms = { WeaponId.M1911, WeaponId.HC50 };
            for (int i = 0; i < sidearms.Length; i++)
            {
                AddLoadoutWeaponSelectorTile(rt, sidearms[i], barSprite, font, new Vector2(i * 228f, -278f), new Vector2(220f, 66f));
            }

            // Compact Optic Reticle Color Section inside left column (y = -362)
            _loadoutReticleHdrText = CreateRuntimeTmp(rt, "ReticleColorHeader", font, 13.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft);
            _loadoutReticleHdrText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_loadoutReticleHdrText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -362f), new Vector2(448f, 20f));

            ReticleColorOption[] reticleOpts = { ReticleColorOption.Amber, ReticleColorOption.Crimson, ReticleColorOption.Cyan, ReticleColorOption.Green };
            _workshopReticleBgs = new UnityEngine.UI.Image[4];
            _workshopReticleLabels = new TMP_Text[4];
            for (int i = 0; i < reticleOpts.Length; i++)
            {
                ReticleColorOption capturedOpt = reticleOpts[i];
                UnityEngine.UI.Button rBtn = BuildRuntimePillButton(rt, $"WorkshopReticle_{capturedOpt}", barSprite, font,
                    new Vector2(i * 114f, -388f), new Vector2(106f, 40f), out _workshopReticleBgs[i], out _workshopReticleLabels[i]);
                rBtn.onClick.AddListener(() =>
                {
                    TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.88f);
                    SelectReticleColor(capturedOpt);
                });

                // Crisp color swatch dot inside reticle button
                GameObject dotGo = new GameObject("SwatchDot", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                dotGo.transform.SetParent(rBtn.transform, false);
                RectTransform dRt = (RectTransform)dotGo.transform;
                SetRuntimeRect(dRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(10f, 10f));
                UnityEngine.UI.Image dImg = dotGo.GetComponent<UnityEngine.UI.Image>();
                dImg.color = TacOpsPalette.GetReticleColor(capturedOpt);
                dImg.raycastTarget = false;
                _workshopReticleLabels[i].rectTransform.offsetMin = new Vector2(24f, 0f);
            }

            // Live Reticle + Laser Status Summary Card at bottom of left column (y = -442)
            GameObject leftInfoPanel = CreateRuntimePanel(rt, "WorkshopSummaryBox", barSprite,
                new Color(0.062f, 0.092f, 0.136f, 0.96f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -442f), new Vector2(448f, 152f));

            _workshopReticleActiveText = CreateRuntimeTmp(leftInfoPanel.transform, "ActiveReticleTxt", font, 15f, EncoreUI.Gold, TextAlignmentOptions.MidlineLeft);
            _workshopReticleActiveText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_workshopReticleActiveText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -14f), new Vector2(412f, 24f));

            _inspectLaserText = CreateRuntimeTmp(leftInfoPanel.transform, "InspectLaser", font, 13.5f, new Color(0.76f, 0.85f, 0.92f, 0.95f), TextAlignmentOptions.MidlineLeft);
            _inspectLaserText.enableAutoSizing = true;
            _inspectLaserText.fontSizeMin = 11f;
            _inspectLaserText.fontSizeMax = 13.5f;
            SetRuntimeRect(_inspectLaserText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -44f), new Vector2(412f, 22f));

            // Base Firearm Quick Specs (DMG / RPM / MAG / VEL)
            _workshopBaseSpecsText = CreateRuntimeTmp(leftInfoPanel.transform, "BaseSpecs", font, 13.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft);
            _workshopBaseSpecsText.enableAutoSizing = true;
            _workshopBaseSpecsText.fontSizeMin = 11f;
            _workshopBaseSpecsText.fontSizeMax = 13.5f;
            SetRuntimeRect(_workshopBaseSpecsText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -74f), new Vector2(412f, 24f));

            _workshopSidearmSummaryText = CreateRuntimeTmp(leftInfoPanel.transform, "EquippedPairSummary", font, 13.5f, EncoreUI.Aqua, TextAlignmentOptions.MidlineLeft);
            _workshopSidearmSummaryText.enableAutoSizing = true;
            _workshopSidearmSummaryText.fontSizeMin = 11f;
            _workshopSidearmSummaryText.fontSizeMax = 13.5f;
            SetRuntimeRect(_workshopSidearmSummaryText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 16f), new Vector2(412f, 24f));

            // === RIGHT COLUMN (620px): Interactive 3D Weapon Turntable + 3-Slot Attachments + Live Stat Bars ===
            GameObject inspPanel = CreateRuntimePanel(rt, "WeaponInspectorCard", barSprite,
                new Color(0.052f, 0.078f, 0.118f, 0.98f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(620f, 594f));

            // 1. Live 3D Weapon Turntable Viewport (604 x 268)
            GameObject stageBox = CreateRuntimePanel(inspPanel.transform, "Preview3DViewportBox", barSprite,
                new Color(0.026f, 0.042f, 0.068f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(604f, 268f));

            GameObject rawGo = new GameObject("Preview3DRawImage", typeof(RectTransform), typeof(UnityEngine.UI.RawImage), typeof(TacOpsTurntableDragHandler));
            rawGo.transform.SetParent(stageBox.transform, false);
            RectTransform rawRt = (RectTransform)rawGo.transform;
            rawRt.anchorMin = Vector2.zero;
            rawRt.anchorMax = Vector2.one;
            rawRt.offsetMin = new Vector2(2f, 2f);
            rawRt.offsetMax = new Vector2(-2f, -2f);
            _loadout3DPreviewImage = rawGo.GetComponent<UnityEngine.UI.RawImage>();
            _loadout3DPreviewImage.texture = _loadoutPreviewStage.PreviewTexture;
            _loadout3DPreviewImage.color = Color.white;
            _loadout3DPreviewImage.raycastTarget = true;
            rawGo.GetComponent<TacOpsTurntableDragHandler>().Bind(_loadoutPreviewStage);

            // Fallback 2D silhouette (hidden whenever 3D model is active)
            GameObject silGo = new GameObject("InspectSilhouette", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            silGo.transform.SetParent(stageBox.transform, false);
            _inspectSilhouette = silGo.GetComponent<UnityEngine.UI.Image>();
            _inspectSilhouette.preserveAspect = true;
            _inspectSilhouette.raycastTarget = false;
            SetRuntimeRect(_inspectSilhouette.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(360f, 130f));

            // Overlay header badges inside 3D viewport
            _inspectTitleText = CreateRuntimeTmp(stageBox.transform, "InspectTitle", font, 23f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft);
            _inspectTitleText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_inspectTitleText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(360f, 30f));

            _inspectEquippedTagText = CreateRuntimeTmp(stageBox.transform, "InspectEquipped", font, 13.5f, EncoreUI.Gold, TextAlignmentOptions.MidlineRight);
            _inspectEquippedTagText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_inspectEquippedTagText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -12f), new Vector2(130f, 24f));

            _inspectOpticText = CreateRuntimeTmp(stageBox.transform, "InspectOptic", font, 13.5f, EncoreUI.Aqua, TextAlignmentOptions.MidlineLeft);
            SetRuntimeRect(_inspectOpticText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -40f), new Vector2(460f, 20f));

            _loadoutPreviewHintText = CreateRuntimeTmp(stageBox.transform, "PreviewHint", font, 12f, new Color(0.76f, 0.84f, 0.92f, 0.86f), TextAlignmentOptions.MidlineLeft);
            SetRuntimeRect(_loadoutPreviewHintText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 10f), new Vector2(460f, 20f));

            // 2. Per-Weapon 3-Slot Attachment Selectors (Optic / Muzzle / Underbarrel)
            _loadoutAttachHeaderText = CreateRuntimeTmp(inspPanel.transform, "AttachHeader", font, 13.5f, EncoreUI.Gold, TextAlignmentOptions.MidlineLeft);
            _loadoutAttachHeaderText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_loadoutAttachHeaderText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -284f), new Vector2(588f, 20f));

            BuildAttachmentSelectorRow(inspPanel.transform, "RowAttachOptic", barSprite, font, -308f, 0,
                out _attachOpticSlotLabel, out _attachOpticValueText, out _attachOpticPillBg);
            BuildAttachmentSelectorRow(inspPanel.transform, "RowAttachMuzzle", barSprite, font, -354f, 1,
                out _attachMuzzleSlotLabel, out _attachMuzzleValueText, out _attachMuzzlePillBg);
            BuildAttachmentSelectorRow(inspPanel.transform, "RowAttachUnderbarrel", barSprite, font, -400f, 2,
                out _attachUnderbarrelSlotLabel, out _attachUnderbarrelValueText, out _attachUnderbarrelPillBg);

            // 3. Live Calculated Attachment-Modified Stat Bars (Recoil Control, Accuracy, ADS Speed, Stealth)
            LocKey[] attachStatKeys = { LocKey.AttachStatRecoil, LocKey.AttachStatSpread, LocKey.AttachStatAdsSpeed, LocKey.AttachStatStealth };
            for (int i = 0; i < 4; i++)
            {
                float y = -456f - i * 32f;
                _inspectStatLabels[i] = CreateRuntimeTmp(inspPanel.transform, $"StatLbl_{i}", font, 14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft);
                _inspectStatLabels[i].text = TacOpsLoc.Get(attachStatKeys[i]);
                SetRuntimeRect(_inspectStatLabels[i].rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, y), new Vector2(124f, 22f));

                GameObject trackGo = CreateRuntimePanel(inspPanel.transform, $"Track_{i}", barSprite,
                    new Color(0.12f, 0.17f, 0.24f, 0.94f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(148f, y - 6f), new Vector2(340f, 10f));
                GameObject fillGo = new GameObject("Fill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                fillGo.transform.SetParent(trackGo.transform, false);
                UnityEngine.UI.Image fillImg = fillGo.GetComponent<UnityEngine.UI.Image>();
                fillImg.sprite = barSprite;
                fillImg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                fillImg.color = EncoreUI.Aqua;
                RectTransform fRt = fillImg.rectTransform;
                fRt.anchorMin = Vector2.zero;
                fRt.anchorMax = new Vector2(0.5f, 1f);
                fRt.offsetMin = Vector2.zero;
                fRt.offsetMax = Vector2.zero;
                _inspectStatFills[i] = fRt;

                _inspectStatValues[i] = CreateRuntimeTmp(inspPanel.transform, $"StatVal_{i}", font, 14.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineRight);
                _inspectStatValues[i].fontStyle = FontStyles.Bold;
                SetRuntimeRect(_inspectStatValues[i].rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, y), new Vector2(104f, 22f));
            }

            // === SPLIT FOOTER CTA: [BACK]   ...   [SAVE LOADOUT]  [DEPLOY NOW] ===
            if (_loadoutBackButton != null && _loadoutBackButton.transform is RectTransform backRt)
            {
                SetRuntimeRect(backRt, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(36f, 24f), new Vector2(188f, 52f));
            }

            if (cardTf.Find("BtnLoadoutSaveOnly") == null)
            {
                UnityEngine.UI.Button saveBtn = BuildRuntimePillButton(cardTf, "BtnLoadoutSaveOnly", barSprite, font,
                    Vector2.zero, new Vector2(248f, 52f), out UnityEngine.UI.Image saveBg, out _loadoutSaveBtnLabel);
                SetRuntimeRect((RectTransform)saveBtn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-334f, 24f), new Vector2(248f, 52f));
                saveBg.color = new Color(0.09f, 0.24f, 0.34f, 0.96f);
                _loadoutSaveBtnLabel.fontSize = 18f;
                _loadoutSaveBtnLabel.fontSizeMax = 18f;
                _loadoutSaveBtnLabel.color = new Color(0.90f, 0.97f, 1.00f, 1f);
                saveBtn.onClick.AddListener(OnSaveLoadoutAndBackClicked);
                TacOpsLayers.SetLayerRecursively(saveBtn.gameObject, TacOpsLayers.UI);
            }

            if (_loadoutDeployButton != null && _loadoutDeployButton.transform is RectTransform depRt)
            {
                SetRuntimeRect(depRt, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-36f, 24f), new Vector2(282f, 52f));
                _loadoutDeployBtnLabel = _loadoutDeployButton.GetComponentInChildren<TMP_Text>(true);
            }

            EnsureLoadoutAttachmentsInitialized(ref _loadout);
            _inspectedLoadoutWeapon = _loadout.PrimaryWeapon != WeaponId.None ? _loadout.PrimaryWeapon : WeaponId.M4A1;
            TacOpsLayers.SetLayerRecursively(rootGo, TacOpsLayers.UI);
        }

        private void BuildAttachmentSelectorRow(
            Transform parent,
            string name,
            Sprite barSprite,
            TMP_FontAsset font,
            float topY,
            int slotKind,
            out TMP_Text slotLabel,
            out TMP_Text valueText,
            out UnityEngine.UI.Image pillBg)
        {
            GameObject row = CreateRuntimePanel(parent, name, barSprite,
                new Color(0.075f, 0.112f, 0.165f, 0.94f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, topY), new Vector2(588f, 40f));

            slotLabel = CreateRuntimeTmp(row.transform, "SlotLabel", font, 14.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft);
            slotLabel.fontStyle = FontStyles.Bold;
            SetRuntimeRect(slotLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(144f, 26f));

            UnityEngine.UI.Button prevBtn = BuildRuntimePillButton(row.transform, "BtnPrev", barSprite, font,
                new Vector2(164f, -5f), new Vector2(42f, 30f), out _, out TMP_Text prevTxt);
            prevTxt.text = "<";
            prevBtn.onClick.AddListener(() => CycleInspectedWeaponAttachment(slotKind, -1));

            UnityEngine.UI.Button centerBtn = BuildRuntimePillButton(row.transform, "BtnCenter", barSprite, font,
                new Vector2(212f, -5f), new Vector2(318f, 30f), out pillBg, out valueText);
            pillBg.color = new Color(0.11f, 0.18f, 0.26f, 0.96f);
            valueText.color = TacOpsPalette.HudTextPrimary;
            centerBtn.onClick.AddListener(() => CycleInspectedWeaponAttachment(slotKind, 1));

            UnityEngine.UI.Button nextBtn = BuildRuntimePillButton(row.transform, "BtnNext", barSprite, font,
                new Vector2(536f, -5f), new Vector2(42f, 30f), out _, out TMP_Text nextTxt);
            nextTxt.text = ">";
            nextBtn.onClick.AddListener(() => CycleInspectedWeaponAttachment(slotKind, 1));
        }

        private void CycleInspectedWeaponAttachment(int slotKind, int delta)
        {
            WeaponId w = _inspectedLoadoutWeapon != WeaponId.None ? _inspectedLoadoutWeapon : _loadout.PrimaryWeapon;
            EnsureLoadoutAttachmentsInitialized(ref _loadout);
            WeaponAttachmentConfig cfg = _loadout.GetAttachmentsFor(w);
            cfg.WeaponId = w;

            bool isPistol = LoadoutSlotRules.IsPistolWeapon(w);

            if (slotKind == 0)
            {
                OpticAttachment[] opts = isPistol
                    ? new[] { OpticAttachment.Default, OpticAttachment.IronSights, OpticAttachment.MicroReflex }
                    : new[] { OpticAttachment.Default, OpticAttachment.IronSights, OpticAttachment.MicroReflex, OpticAttachment.TacticalHolo, OpticAttachment.Prism172x };
                int idx = Array.IndexOf(opts, cfg.Optic);
                if (idx < 0) idx = 0;
                cfg.Optic = opts[(idx + delta + opts.Length) % opts.Length];
            }
            else if (slotKind == 1)
            {
                if (w == WeaponId.Chigurh) return;
                MuzzleAttachment[] opts = { MuzzleAttachment.Standard, MuzzleAttachment.Suppressor, MuzzleAttachment.Compensator };
                int idx = Array.IndexOf(opts, cfg.Muzzle);
                if (idx < 0) idx = 0;
                cfg.Muzzle = opts[(idx + delta + opts.Length) % opts.Length];
            }
            else
            {
                UnderbarrelAttachment[] opts = isPistol
                    ? new[] { UnderbarrelAttachment.None, UnderbarrelAttachment.TacticalLaser }
                    : new[] { UnderbarrelAttachment.None, UnderbarrelAttachment.VerticalGrip, UnderbarrelAttachment.TacticalLaser };
                int idx = Array.IndexOf(opts, cfg.Underbarrel);
                if (idx < 0) idx = 0;
                cfg.Underbarrel = opts[(idx + delta + opts.Length) % opts.Length];
            }

            _loadout.SetAttachmentsFor(in cfg);
            SavePersistedWeaponAttachments(in _loadout);

            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.90f);
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                loop.SetLoadout(_loadout);
            }
            else
            {
                TacOpsEvents.RaiseLoadoutChanged(_loadout);
            }
            TacOpsEvents.RaiseWeaponAttachmentsChanged(w, in cfg);
            RefreshEightWeaponLoadoutVisuals();
        }

        private void AddLoadoutWeaponSelectorTile(Transform parent, WeaponId wid, Sprite barSprite, TMP_FontAsset font, Vector2 topLeftPos, Vector2 size)
        {
            GameObject go = new GameObject($"Tile_{wid}", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            SetRuntimeRect(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), topLeftPos, size);

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = barSprite;
            bg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            bg.color = new Color(0.085f, 0.125f, 0.180f, 0.94f);
            bg.raycastTarget = true;

            GameObject accGo = new GameObject("Accent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            accGo.transform.SetParent(go.transform, false);
            UnityEngine.UI.Image acc = accGo.GetComponent<UnityEngine.UI.Image>();
            acc.color = EncoreUI.Gold;
            acc.raycastTarget = false;
            acc.rectTransform.anchorMin = new Vector2(0f, 0.10f);
            acc.rectTransform.anchorMax = new Vector2(0f, 0.90f);
            acc.rectTransform.pivot = new Vector2(0f, 0.5f);
            acc.rectTransform.anchoredPosition = new Vector2(4f, 0f);
            acc.rectTransform.sizeDelta = new Vector2(4f, 0f);

            TMP_Text codeTxt = CreateRuntimeTmp(go.transform, "Code", font, 17f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft);
            codeTxt.fontStyle = FontStyles.Bold;
            SetRuntimeRect(codeTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(204f, 24f));

            TMP_Text subTxt = CreateRuntimeTmp(go.transform, "Sub", font, 11.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft);
            subTxt.enableAutoSizing = true;
            subTxt.fontSizeMin = 9.5f;
            subTxt.fontSizeMax = 11.5f;
            SetRuntimeRect(subTxt.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 10f), new Vector2(204f, 20f));

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.onClick.AddListener(() =>
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.9f);
                SelectPrimaryWeapon(wid);
            });

            _loadoutWeaponButtons.Add(new LoadoutWeaponBtnRef
            {
                WeaponId = wid,
                BgImage = bg,
                AccentBar = acc,
                CodeText = codeTxt,
                SubText = subTxt
            });
        }

        private void RefreshEightWeaponLoadoutVisuals()
        {
            if (_eightWeaponLoadoutRoot == null) return;
            CacheWeaponSpritesFromScene();
            EnsureLoadoutAttachmentsInitialized(ref _loadout);
            bool isZh = TacOpsLoc.IsChinese;

            if (_loadoutLongHdrText != null) _loadoutLongHdrText.text = TacOpsLoc.Get(LocKey.LoadoutPrimaryHeader);
            if (_loadoutSidearmHdrText != null) _loadoutSidearmHdrText.text = TacOpsLoc.Get(LocKey.LoadoutSidearmHeader);
            if (_loadoutReticleHdrText != null) _loadoutReticleHdrText.text = TacOpsLoc.Get(LocKey.LoadoutReticleHeader);
            if (_loadoutPreviewHintText != null) _loadoutPreviewHintText.text = TacOpsLoc.Get(LocKey.LoadoutPreviewHint);
            if (_loadoutAttachHeaderText != null) _loadoutAttachHeaderText.text = TacOpsLoc.Get(LocKey.LoadoutAttachmentsHeader);
            if (_loadoutSaveBtnLabel != null) _loadoutSaveBtnLabel.text = TacOpsLoc.Get(LocKey.LoadoutBtnSave);
            if (_loadoutDeployBtnLabel != null) _loadoutDeployBtnLabel.text = TacOpsLoc.Get(LocKey.LoadoutBtnDeployNow);

            for (int i = 0; i < _loadoutWeaponButtons.Count; i++)
            {
                LoadoutWeaponBtnRef item = _loadoutWeaponButtons[i];
                bool isEquipped = item.WeaponId == _loadout.PrimaryWeapon || item.WeaponId == _loadout.SecondaryWeapon;
                bool isInspected = item.WeaponId == _inspectedLoadoutWeapon;
                if (item.BgImage != null)
                {
                    item.BgImage.color = isInspected
                        ? EncoreUI.RGB(0x33443A)
                        : (isEquipped ? EncoreUI.RGB(0x2A3938) : EncoreUI.RGB(0x20292E));
                }
                if (item.AccentBar != null)
                {
                    item.AccentBar.color = isEquipped
                        ? EncoreUI.Gold
                        : (isInspected ? EncoreUI.Aqua : Color.clear);
                }
                if (item.CodeText != null)
                {
                    string eqTag = isEquipped ? (isZh ? "  <size=65%>已装</size>" : "  <size=65%>EQ</size>") : string.Empty;
                    item.CodeText.text = $"{TacOpsWeaponPresets.GetShortTag(item.WeaponId)}{eqTag}";
                    item.CodeText.color = isEquipped ? EncoreUI.Gold : TacOpsPalette.HudTextPrimary;
                }
                if (item.SubText != null)
                {
                    WeaponAttachmentConfig itemCfg = _loadout.GetAttachmentsFor(item.WeaponId);
                    string optTxt = itemCfg.Optic == OpticAttachment.Default
                        ? StripFactorySuppressedSuffix(TacOpsWeaponPresets.GetOpticBadgeText(item.WeaponId, isZh))
                        : TacOpsLoc.GetOpticAttachmentName(itemCfg.Optic);
                    item.SubText.text = itemCfg.IsSuppressed
                        ? $"{optTxt} \u00B7 {TacOpsLoc.Get(LocKey.SuppressedBadge)}"
                        : optTxt;
                }
            }

            // Refresh Workshop Reticle Swatch buttons
            ReticleColorOption[] reticleOpts = { ReticleColorOption.Amber, ReticleColorOption.Crimson, ReticleColorOption.Cyan, ReticleColorOption.Green };
            for (int i = 0; i < reticleOpts.Length && i < _workshopReticleBgs.Length; i++)
            {
                bool active = _loadout.ReticleColor == reticleOpts[i];
                if (_workshopReticleBgs[i] != null)
                {
                    _workshopReticleBgs[i].color = active
                        ? new Color(0.24f, 0.30f, 0.40f, 0.98f)
                        : new Color(0.09f, 0.13f, 0.19f, 0.92f);
                }
                if (_workshopReticleLabels[i] != null)
                {
                    _workshopReticleLabels[i].text = TacOpsLoc.GetReticleColorName(reticleOpts[i]);
                    _workshopReticleLabels[i].color = active ? TacOpsPalette.GetReticleColor(reticleOpts[i]) : TacOpsPalette.HudTextPrimary;
                }
            }

            WeaponId w = _inspectedLoadoutWeapon != WeaponId.None ? _inspectedLoadoutWeapon : _loadout.PrimaryWeapon;
            WeaponAttachmentConfig cfg = _loadout.GetAttachmentsFor(w);
            WeaponAttachmentConfig defCfg = WeaponAttachmentConfig.DefaultFor(w);
            WeaponAttachmentModifiers mods = WeaponAttachmentModifiers.Evaluate(in cfg);
            WeaponAttachmentModifiers defMods = WeaponAttachmentModifiers.Evaluate(in defCfg);

            if (_workshopReticleActiveText != null)
            {
                _workshopReticleActiveText.text = TacOpsLoc.Format(LocKey.ActiveOpticFormat, TacOpsLoc.GetReticleColorName(_loadout.ReticleColor));
                _workshopReticleActiveText.color = TacOpsPalette.GetReticleColor(_loadout.ReticleColor);
            }
            if (_inspectTitleText != null) _inspectTitleText.text = TacOpsWeaponPresets.GetCleanDisplayName(w);
            if (_inspectOpticText != null)
            {
                string optSummary = cfg.Optic == OpticAttachment.Default
                    ? StripFactorySuppressedSuffix(TacOpsWeaponPresets.GetOpticBadgeText(w, isZh))
                    : TacOpsLoc.GetOpticAttachmentName(cfg.Optic);
                string muzSummary = TacOpsLoc.GetMuzzleAttachmentName(cfg.Muzzle);
                _inspectOpticText.text = $"{optSummary}  \u00B7  {muzSummary}";
            }
            if (_inspectLaserText != null)
            {
                bool hasLaser = cfg.HasLaser;
                _inspectLaserText.text = TacOpsLoc.Get(hasLaser ? LocKey.LoadoutLaserYes : LocKey.LoadoutLaserNo);
                _inspectLaserText.color = hasLaser ? new Color(0.32f, 0.92f, 0.64f, 0.96f) : new Color(0.75f, 0.82f, 0.89f, 0.86f);
            }
            if (_inspectEquippedTagText != null)
            {
                bool eq = w == _loadout.PrimaryWeapon || w == _loadout.SecondaryWeapon;
                _inspectEquippedTagText.text = eq ? TacOpsLoc.Get(LocKey.LoadoutEquipped) : string.Empty;
            }

            TacOpsWeaponPresets.GetNormalizedStats(w, out float baseDmg, out float baseRof, out float baseMag, out float baseVel);
            if (_workshopBaseSpecsText != null)
            {
                _workshopBaseSpecsText.text =
                    $"{TacOpsLoc.Get(LocKey.ArmoryStatDamage)} {Mathf.RoundToInt(baseDmg * 100f)}  \u00B7  " +
                    $"{TacOpsLoc.Get(LocKey.ArmoryStatFireRate)} {Mathf.RoundToInt(baseRof * 100f)}  \u00B7  " +
                    $"{TacOpsLoc.Get(LocKey.ArmoryStatCapacity)} {Mathf.RoundToInt(baseMag * 100f)}  \u00B7  " +
                    $"{TacOpsLoc.Get(LocKey.ArmoryStatVelocity)} {Mathf.RoundToInt(baseVel * 100f)}";
            }
            if (_workshopSidearmSummaryText != null)
            {
                string pCode = TacOpsWeaponPresets.GetShortTag(_loadout.PrimaryWeapon);
                string sCode = TacOpsWeaponPresets.GetShortTag(_loadout.SecondaryWeapon);
                _workshopSidearmSummaryText.text = TacOpsLoc.Format(LocKey.LoadoutActiveKitFormat, pCode, sCode);
            }

            // Refresh 3-slot attachment labels & highlight customized slots
            if (_attachOpticSlotLabel != null) _attachOpticSlotLabel.text = TacOpsLoc.Get(LocKey.AttachSlotOptic);
            if (_attachMuzzleSlotLabel != null) _attachMuzzleSlotLabel.text = TacOpsLoc.Get(LocKey.AttachSlotMuzzle);
            if (_attachUnderbarrelSlotLabel != null) _attachUnderbarrelSlotLabel.text = TacOpsLoc.Get(LocKey.AttachSlotUnderbarrel);

            if (_attachOpticValueText != null)
            {
                _attachOpticValueText.text = TacOpsLoc.GetOpticAttachmentName(cfg.Optic);
                _attachOpticValueText.color = cfg.Optic != OpticAttachment.Default ? EncoreUI.Gold : TacOpsPalette.HudTextPrimary;
            }
            if (_attachOpticPillBg != null)
            {
                _attachOpticPillBg.color = cfg.Optic != OpticAttachment.Default
                    ? new Color(0.20f, 0.16f, 0.08f, 0.96f)
                    : new Color(0.11f, 0.18f, 0.26f, 0.96f);
            }
            if (_attachMuzzleValueText != null)
            {
                _attachMuzzleValueText.text = w == WeaponId.Chigurh ? EncoreUI.L("一体消音", "INTEGRAL") : TacOpsLoc.GetMuzzleAttachmentName(cfg.Muzzle);
                _attachMuzzleValueText.color = cfg.Muzzle != MuzzleAttachment.Standard ? EncoreUI.Aqua : TacOpsPalette.HudTextPrimary;
            }
            if (_attachMuzzlePillBg != null)
            {
                _attachMuzzlePillBg.color = cfg.Muzzle != MuzzleAttachment.Standard
                    ? new Color(0.08f, 0.20f, 0.28f, 0.96f)
                    : new Color(0.11f, 0.18f, 0.26f, 0.96f);
            }
            if (_attachUnderbarrelValueText != null)
            {
                _attachUnderbarrelValueText.text = TacOpsLoc.GetUnderbarrelAttachmentName(cfg.Underbarrel);
                _attachUnderbarrelValueText.color = cfg.Underbarrel != UnderbarrelAttachment.None ? new Color(0.32f, 0.94f, 0.62f, 1f) : TacOpsPalette.HudTextPrimary;
            }
            if (_attachUnderbarrelPillBg != null)
            {
                _attachUnderbarrelPillBg.color = cfg.Underbarrel != UnderbarrelAttachment.None
                    ? new Color(0.07f, 0.20f, 0.14f, 0.96f)
                    : new Color(0.11f, 0.18f, 0.26f, 0.96f);
            }

            // Update live interactive 3D weapon turntable!
            bool has3D = false;
            if (_loadoutPreviewStage != null)
            {
                has3D = _loadoutPreviewStage.ShowWeapon(w, in cfg, _loadout.ReticleColor);
                if (_loadout3DPreviewImage != null)
                {
                    _loadout3DPreviewImage.texture = _loadoutPreviewStage.PreviewTexture;
                    _loadout3DPreviewImage.enabled = has3D;
                }
            }
            if (_inspectSilhouette != null)
            {
                if (!has3D && _weaponSpriteCache.TryGetValue(w, out Sprite sp) && sp != null)
                {
                    _inspectSilhouette.sprite = sp;
                    _inspectSilhouette.enabled = true;
                }
                else
                {
                    _inspectSilhouette.enabled = false;
                }
            }

            // Compute live attachment-modified performance metrics (0..1) vs factory baseline
            float baseRecoilCtrl = Mathf.Clamp01(0.58f + (1f - baseDmg) * 0.16f);
            float baseAccuracy   = Mathf.Clamp01(0.56f + baseVel * 0.24f);
            float baseAdsSpeed   = Mathf.Clamp01(0.64f + (1f - baseMag) * 0.14f);
            float baseStealth    = 0.36f;

            float curRecoil  = Mathf.Clamp01(baseRecoilCtrl + (1f - (mods.VerticalRecoilMultiplier * 0.5f + mods.HorizontalRecoilMultiplier * 0.5f)) * 0.95f);
            float curAcc     = Mathf.Clamp01(baseAccuracy + (1f - (mods.AdsSpreadMultiplier * 0.6f + mods.HipSpreadMultiplier * 0.4f)) * 0.85f);
            float curAds     = Mathf.Clamp01(baseAdsSpeed + (1f - mods.AdsTimeMultiplier) * 1.15f);
            float curStealth = Mathf.Clamp01(baseStealth + (1f - mods.AudibleRadiusMultiplier) * 0.85f);

            float defRecoil  = Mathf.Clamp01(baseRecoilCtrl + (1f - (defMods.VerticalRecoilMultiplier * 0.5f + defMods.HorizontalRecoilMultiplier * 0.5f)) * 0.95f);
            float defAcc     = Mathf.Clamp01(baseAccuracy + (1f - (defMods.AdsSpreadMultiplier * 0.6f + defMods.HipSpreadMultiplier * 0.4f)) * 0.85f);
            float defAds     = Mathf.Clamp01(baseAdsSpeed + (1f - defMods.AdsTimeMultiplier) * 1.15f);
            float defStealth = Mathf.Clamp01(baseStealth + (1f - defMods.AudibleRadiusMultiplier) * 0.85f);

            float[] vals = { curRecoil, curAcc, curAds, curStealth };
            float[] defs = { defRecoil, defAcc, defAds, defStealth };
            LocKey[] statKeys = { LocKey.AttachStatRecoil, LocKey.AttachStatSpread, LocKey.AttachStatAdsSpeed, LocKey.AttachStatStealth };
            for (int i = 0; i < 4; i++)
            {
                if (_inspectStatLabels[i] != null) _inspectStatLabels[i].text = TacOpsLoc.Get(statKeys[i]);
                if (_inspectStatFills[i] != null)
                {
                    _inspectStatFills[i].anchorMax = new Vector2(Mathf.Clamp01(vals[i]), 1f);
                    UnityEngine.UI.Image fi = _inspectStatFills[i].GetComponent<UnityEngine.UI.Image>();
                    if (fi != null)
                    {
                        int deltaPts = Mathf.RoundToInt((vals[i] - defs[i]) * 100f);
                        fi.color = deltaPts > 0
                            ? new Color(0.26f, 0.92f, 0.58f, 1f)
                            : (deltaPts < 0 ? EncoreUI.Gold : EncoreUI.Aqua);
                    }
                }
                if (_inspectStatValues[i] != null)
                {
                    int score = Mathf.RoundToInt(vals[i] * 100f);
                    int deltaPts = Mathf.RoundToInt((vals[i] - defs[i]) * 100f);
                    if (deltaPts > 0)
                    {
                        _inspectStatValues[i].text = $"{score} <color=#4ADE80>+{deltaPts}</color>";
                    }
                    else if (deltaPts < 0)
                    {
                        _inspectStatValues[i].text = $"{score} <color=#FB7185>{deltaPts}</color>";
                    }
                    else
                    {
                        _inspectStatValues[i].text = score.ToString();
                    }
                }
            }
        }

        private static GameObject CreateRuntimePanel(Transform parent, string name, Sprite sprite, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(parent, false);
            UnityEngine.UI.Image img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = sprite;
            img.type = sprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.color = color;
            SetRuntimeRect(img.rectTransform, anchor, pivot, pos, size);
            return go;
        }

        private static TMP_Text CreateRuntimeTmp(Transform parent, string name, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private static UnityEngine.UI.Button BuildRuntimePillButton(Transform parent, string name, Sprite sprite, TMP_FontAsset font, Vector2 pos, Vector2 size, out UnityEngine.UI.Image bg, out TMP_Text label)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            go.transform.SetParent(parent, false);
            SetRuntimeRect((RectTransform)go.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size);
            bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = sprite;
            bg.type = sprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            bg.color = EncoreDesign.Slate;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            label = CreateRuntimeTmp(go.transform, "Label", font, 14.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center);
            label.fontStyle = FontStyles.Bold;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10.5f;
            label.fontSizeMax = 14.5f;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(6f, 0f);
            label.rectTransform.offsetMax = new Vector2(-6f, 0f);
            return btn;
        }

        private static void SetRuntimeRect(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        // =========================================================================
        // Overhaul v3.0 (5.8 -> 10.0): Game Mode Selector, Ambience Slider, Direct
        // Toggle Pills, Armory Paused Badge, Controls Reference Card & 3D Loadout
        // =========================================================================

        private bool _v30ShellBuilt;
        private UnityEngine.UI.Slider _ambienceVolSlider;
        private TMP_Text _ambienceVolLabelText;
        private TMP_Text _ambienceVolValueText;

        private TMP_Text _keybindCoreHeaderText;
        private TMP_Text _keybindTacticalHeaderText;
        private TMP_Text _settingsControlsGuideLabel;
        private TMP_Text _pauseControlsGuideLabel;

        private GameObject _gameModeSelectorRoot;
        private TMP_Text _gameModeHeaderText;
        private UnityEngine.UI.Image _gameModeFfaBg;
        private TMP_Text _gameModeFfaLabel;
        private UnityEngine.UI.Image _gameModeClearBg;
        private TMP_Text _gameModeClearLabel;
        private GameObject _clearModeInfoCard;
        private TMP_Text _clearModeInfoTitle;
        private TMP_Text _clearModeInfoDesc;
        private TMP_Text _clearModeInfoPar;
        private bool _cachedOrigDiffPositions;
        private Vector2 _origDiffHeaderPos;
        private readonly Vector2[] _origDiffBtnPos = new Vector2[4];

        private TMP_Text _bestScoreCaptionText;
        private TMP_Text _bestGradeCaptionText;
        private TMP_Text _bestTimeCaptionText;
        private readonly TMP_Text[] _aarStatCaptionTexts = new TMP_Text[6];
        private bool _aarCaptionsResolved;

        private GameObject _armoryPausedBadgeGo;
        private TMP_Text _armoryPausedBadgeText;

        private GameObject _controlsGuideRoot;
        private TMP_Text _controlsGuideTitleText;
        private TMP_Text _controlsGuideCloseLabel;
        private readonly List<(string ActionName, LocKey LabelKey, TMP_Text ActionLbl, TMP_Text KeyLbl)> _controlsGuideRows
            = new List<(string, LocKey, TMP_Text, TMP_Text)>(24);

        private TacOpsLoadoutPreviewStage _loadoutPreviewStage;
        private UnityEngine.UI.RawImage _loadout3DPreviewImage;
        private TMP_Text _loadoutReticleHdrText;
        private TMP_Text _loadoutPreviewHintText;
        private TMP_Text _loadoutAttachHeaderText;
        private TMP_Text _loadoutSaveBtnLabel;
        private TMP_Text _loadoutDeployBtnLabel;
        private TMP_Text _workshopReticleActiveText;
        private TMP_Text _workshopBaseSpecsText;
        private TMP_Text _workshopSidearmSummaryText;
        private UnityEngine.UI.Image[] _workshopReticleBgs = Array.Empty<UnityEngine.UI.Image>();
        private TMP_Text[] _workshopReticleLabels = Array.Empty<TMP_Text>();
        private TMP_Text _attachOpticSlotLabel;
        private TMP_Text _attachOpticValueText;
        private UnityEngine.UI.Image _attachOpticPillBg;
        private TMP_Text _attachMuzzleSlotLabel;
        private TMP_Text _attachMuzzleValueText;
        private UnityEngine.UI.Image _attachMuzzlePillBg;
        private TMP_Text _attachUnderbarrelSlotLabel;
        private TMP_Text _attachUnderbarrelValueText;
        private UnityEngine.UI.Image _attachUnderbarrelPillBg;

        private void EnsureV30ShellUpgrades()
        {
            if (_v30ShellBuilt) return;
            _v30ShellBuilt = true;

            TMP_FontAsset font = ResolveShellFont();
            Sprite barSprite = ResolveBarSprite();

            UpgradeSettingsTogglePillsToDirectStateText();
            EnsureAmbienceVolumeSliderRow(barSprite, font);
            EnsureTitleGameModeSelector(barSprite, font);
            EnsureArmoryPausedBadge(barSprite, font);
            EnsurePauseControlsGuideButton(barSprite, font);
            EnsureControlsReferenceOverlay(barSprite, font);
            ResolveTitlePersonalBestCaptions();
            ResolveAarStatTileCaptions();
        }

        private void SyncLoadoutPreviewStageVisibility()
        {
            if (_loadoutPreviewStage == null) return;
            bool showLoadout = !_isSettingsOpen && _currentState == GameState.Loadout;
            _loadoutPreviewStage.SetStageActive(showLoadout);
        }

        private void UpgradeSettingsTogglePillsToDirectStateText()
        {
            UpgradeSingleTogglePill(_autoReloadToggle, _autoReloadStateText, _autoReloadCheckBg);
            UpgradeSingleTogglePill(_invertYToggle, _invertYStateText, _invertYCheckBg);
            UpgradeSingleTogglePill(_toggleAdsToggle, _toggleAdsStateText, _toggleAdsCheckBg);
            UpgradeSingleTogglePill(_toggleCrouchToggle, _toggleCrouchStateText, _toggleCrouchCheckBg);
            UpgradeSingleTogglePill(_toggleLeanToggle, _toggleLeanStateText, _toggleLeanCheckBg);
            UpgradeSingleTogglePill(_shortRmbTacStanceToggle, _shortRmbTacStanceStateText, _shortRmbTacStanceCheckBg);
            UpgradeSingleTogglePill(_showDamageNumbersToggle, _showDamageNumbersStateText, _showDamageNumbersCheckBg);
            UpgradeSingleTogglePill(_showRadialReloadToggle, _showRadialReloadStateText, _showRadialReloadCheckBg);
        }

        private static void UpgradeSingleTogglePill(UnityEngine.UI.Toggle toggle, TMP_Text stateText, UnityEngine.UI.Image checkBg)
        {
            if (toggle == null || checkBg == null) return;

            // Remove any legacy clunky "更改 / CHANGE" hint text inside pre-baked scene toggle pills
            Transform oldHint = toggle.transform.Find("ToggleHint");
            if (oldHint != null)
            {
                oldHint.gameObject.SetActive(false);
            }

            // Right-align pill cleanly to the row
            if (toggle.transform is RectTransform tRt)
            {
                tRt.anchorMin = new Vector2(1f, 0.5f);
                tRt.anchorMax = new Vector2(1f, 0.5f);
                tRt.pivot = new Vector2(1f, 0.5f);
                tRt.anchoredPosition = new Vector2(-14f, 0f);
                tRt.sizeDelta = new Vector2(148f, 30f);
            }

            // Reparent StateText directly inside the clickable pill if it was previously sitting outside on the row
            if (stateText != null && !stateText.transform.IsChildOf(toggle.transform))
            {
                stateText.transform.SetParent(toggle.transform, false);
                RectTransform sRt = stateText.rectTransform;
                sRt.anchorMin = Vector2.zero;
                sRt.anchorMax = Vector2.one;
                sRt.offsetMin = new Vector2(24f, 0f);
                sRt.offsetMax = new Vector2(-10f, 0f);
                stateText.alignment = TextAlignmentOptions.Center;
                stateText.fontSize = 15f;
                stateText.fontStyle = FontStyles.Bold;
                stateText.raycastTarget = false;
            }
        }

        private void EnsureAmbienceVolumeSliderRow(Sprite barSprite, TMP_FontAsset font)
        {
            if (_settingsScreen == null || _settingsScreen.Root == null) return;
            Transform rightRows = _settingsScreen.Root.transform.Find("SettingsCard/SettingRowsRight");
            if (rightRows == null || rightRows.Find("Row_AmbienceVol") != null) return;

            // Compact right column cleanly to 44px rows + 5px spacing (identical to left column's 543px rhythm)
            const float compactRowH = 44f;
            UnityEngine.UI.VerticalLayoutGroup vlg = rightRows.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            if (vlg != null) vlg.spacing = 5f;

            for (int i = 0; i < rightRows.childCount; i++)
            {
                Transform child = rightRows.GetChild(i);
                if (child == null) continue;
                RectTransform crt = child as RectTransform;
                UnityEngine.UI.LayoutElement cle = child.GetComponent<UnityEngine.UI.LayoutElement>();
                if (child.name.StartsWith("Row_", StringComparison.Ordinal) || child.name.Contains("CrosshairPreview"))
                {
                    if (crt != null) crt.sizeDelta = new Vector2(crt.sizeDelta.x, compactRowH);
                    if (cle != null) { cle.preferredHeight = compactRowH; cle.minHeight = compactRowH; }
                }
                else if (child.name == "Header_Audio")
                {
                    if (crt != null) crt.sizeDelta = new Vector2(crt.sizeDelta.x, 26f);
                    if (cle != null) { cle.preferredHeight = 26f; cle.minHeight = 26f; }
                }
            }

            // Clone Row_MusicVol if available so slider visuals match 1:1 with the rest of Audio Mix
            Transform musicRowTf = rightRows.Find("Row_MusicVol");
            if (musicRowTf != null)
            {
                GameObject ambRow = Instantiate(musicRowTf.gameObject, rightRows, false);
                ambRow.name = "Row_AmbienceVol";
                RectTransform aRt = ambRow.GetComponent<RectTransform>();
                if (aRt != null) aRt.sizeDelta = new Vector2(556f, compactRowH);
                UnityEngine.UI.LayoutElement ale = ambRow.GetComponent<UnityEngine.UI.LayoutElement>();
                if (ale != null) { ale.preferredHeight = compactRowH; ale.minHeight = compactRowH; }

                Transform lblTf = ambRow.transform.Find("Label");
                _ambienceVolLabelText = lblTf != null ? lblTf.GetComponent<TMP_Text>() : null;
                if (_ambienceVolLabelText != null) _ambienceVolLabelText.text = TacOpsLoc.Get(LocKey.SettingAmbienceVol);

                Transform valTf = ambRow.transform.Find("ValueText");
                _ambienceVolValueText = valTf != null ? valTf.GetComponent<TMP_Text>() : null;

                _ambienceVolSlider = ambRow.GetComponentInChildren<UnityEngine.UI.Slider>(true);
                if (_ambienceVolSlider != null)
                {
                    _ambienceVolSlider.onValueChanged = new UnityEngine.UI.Slider.SliderEvent();
                    _ambienceVolSlider.minValue = 0f;
                    _ambienceVolSlider.maxValue = 1f;
                    _ambienceVolSlider.wholeNumbers = false;
                    _ambienceVolSlider.SetValueWithoutNotify(Mathf.Clamp01(_settings.AmbienceVolume));
                    _ambienceVolSlider.onValueChanged.AddListener(OnAmbienceVolChanged);
                }

                TacOpsLayers.SetLayerRecursively(ambRow, TacOpsLayers.UI);
            }
        }

        private Transform ResolveTitleContentTransform()
        {
            if (_titleScreen == null || _titleScreen.Root == null) return null;
            Transform root = _titleScreen.Root.transform;
            Transform direct = root.Find("TitleLeftRail/TitleContent");
            if (direct != null) return direct;
            return FindDescendantTransform(root, "TitleContent");
        }

        private static Transform FindDescendantTransform(Transform root, string exactName)
        {
            if (root == null || string.IsNullOrEmpty(exactName)) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && string.Equals(all[i].name, exactName, StringComparison.Ordinal))
                {
                    return all[i];
                }
            }
            return null;
        }

        private static string StripFactorySuppressedSuffix(string rawOpticText)
        {
            if (string.IsNullOrEmpty(rawOpticText)) return string.Empty;
            string cleaned = rawOpticText
                .Replace(" \u00B7 \u6D88\u97F3", string.Empty)
                .Replace("\u00B7 \u6D88\u97F3", string.Empty)
                .Replace(" \u00B7 SUPPRESSED", string.Empty)
                .Replace(" \u00B7 SUPP", string.Empty);
            return cleaned.Trim();
        }

        private void EnsureTitleGameModeSelector(Sprite barSprite, TMP_FontAsset font)
        {
            Transform contentTf = ResolveTitleContentTransform();
            if (contentTf == null || contentTf.Find("GameModeSelectorBlock") != null) return;

            // Shift MatchConfigBlock (-242 -> -302) and NavButtons (-552 -> -608) down cleanly (leaves 56px clear gap above PersonalBestCard!)
            Transform matchCfgTf = contentTf.Find("MatchConfigBlock");
            if (matchCfgTf is RectTransform mcRt)
            {
                mcRt.anchoredPosition = new Vector2(mcRt.anchoredPosition.x, -302f);
            }
            Transform navTf = contentTf.Find("NavButtons");
            if (navTf is RectTransform navRt)
            {
                navRt.anchoredPosition = new Vector2(navRt.anchoredPosition.x, -608f);
            }

            GameObject modeBlock = new GameObject("GameModeSelectorBlock", typeof(RectTransform));
            modeBlock.transform.SetParent(contentTf, false);
            RectTransform mbRt = (RectTransform)modeBlock.transform;
            SetRuntimeRect(mbRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -238f), new Vector2(480f, 56f));
            _gameModeSelectorRoot = modeBlock;

            _gameModeHeaderText = CreateRuntimeTmp(mbRt, "GameModeHeader", font, 13f, EncoreUI.Gold, TextAlignmentOptions.MidlineLeft);
            _gameModeHeaderText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_gameModeHeaderText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(480f, 17f));

            UnityEngine.UI.Button ffaBtn = BuildRuntimePillButton(mbRt, "BtnModeFfa", barSprite, font,
                new Vector2(0f, -20f), new Vector2(236f, 36f), out _gameModeFfaBg, out _gameModeFfaLabel);
            ffaBtn.onClick.AddListener(() => SelectGameMode(GameModeType.FreeForAll));

            UnityEngine.UI.Button clearBtn = BuildRuntimePillButton(mbRt, "BtnModeKillhouseClear", barSprite, font,
                new Vector2(244f, -20f), new Vector2(236f, 36f), out _gameModeClearBg, out _gameModeClearLabel);
            clearBtn.onClick.AddListener(() => SelectGameMode(GameModeType.KillhouseClear));

            TacOpsLayers.SetLayerRecursively(modeBlock, TacOpsLayers.UI);

            // Build Killhouse Clear briefing card inside MatchConfigBlock (visible only when Killhouse Clear is active)
            if (matchCfgTf != null)
            {
                CacheOriginalDifficultyLayout(matchCfgTf);
                GameObject infoCard = CreateRuntimePanel(matchCfgTf, "KillhouseClearInfoCard", barSprite,
                    new Color(0.055f, 0.095f, 0.145f, 0.94f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -66f), new Vector2(480f, 224f));
                _clearModeInfoCard = infoCard;

                GameObject accGo = new GameObject("TopAccent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                accGo.transform.SetParent(infoCard.transform, false);
                RectTransform accRt = (RectTransform)accGo.transform;
                accRt.anchorMin = new Vector2(0f, 1f);
                accRt.anchorMax = new Vector2(1f, 1f);
                accRt.pivot = new Vector2(0.5f, 1f);
                accRt.anchoredPosition = Vector2.zero;
                accRt.sizeDelta = new Vector2(0f, 3f);
                accGo.GetComponent<UnityEngine.UI.Image>().color = EncoreUI.Aqua;

                _clearModeInfoTitle = CreateRuntimeTmp(infoCard.transform, "InfoTitle", font, 16.5f, EncoreUI.Aqua, TextAlignmentOptions.MidlineLeft);
                _clearModeInfoTitle.fontStyle = FontStyles.Bold;
                _clearModeInfoTitle.enableAutoSizing = true;
                _clearModeInfoTitle.fontSizeMin = 13f;
                _clearModeInfoTitle.fontSizeMax = 16.5f;
                SetRuntimeRect(_clearModeInfoTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -14f), new Vector2(448f, 24f));

                _clearModeInfoDesc = CreateRuntimeTmp(infoCard.transform, "InfoDesc", font, 14f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.TopLeft);
                _clearModeInfoDesc.textWrappingMode = TextWrappingModes.Normal;
                _clearModeInfoDesc.enableAutoSizing = true;
                _clearModeInfoDesc.fontSizeMin = 11.5f;
                _clearModeInfoDesc.fontSizeMax = 14f;
                SetRuntimeRect(_clearModeInfoDesc.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -46f), new Vector2(448f, 58f));

                _clearModeInfoPar = CreateRuntimeTmp(infoCard.transform, "InfoPar", font, 13.5f, EncoreUI.Gold, TextAlignmentOptions.TopLeft);
                _clearModeInfoPar.textWrappingMode = TextWrappingModes.Normal;
                _clearModeInfoPar.enableAutoSizing = true;
                _clearModeInfoPar.fontSizeMin = 11f;
                _clearModeInfoPar.fontSizeMax = 13.5f;
                SetRuntimeRect(_clearModeInfoPar.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 14f), new Vector2(448f, 96f));

                infoCard.SetActive(false);
                TacOpsLayers.SetLayerRecursively(infoCard, TacOpsLayers.UI);
            }
        }

        private void CacheOriginalDifficultyLayout(Transform matchCfgTf)
        {
            if (_cachedOrigDiffPositions || matchCfgTf == null) return;
            Transform diffHdr = matchCfgTf.Find("DifficultyHeader");
            if (diffHdr is RectTransform dhRt) _origDiffHeaderPos = dhRt.anchoredPosition;
            string[] btnNames = { "BtnDiffRecruit", "BtnDiffVeteran", "BtnDiffElite", "BtnDiffMaster" };
            for (int i = 0; i < btnNames.Length; i++)
            {
                Transform bt = matchCfgTf.Find(btnNames[i]);
                if (bt is RectTransform brt) _origDiffBtnPos[i] = brt.anchoredPosition;
            }
            _cachedOrigDiffPositions = true;
        }

        private void SelectGameMode(GameModeType mode)
        {
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.90f);
            TacOpsMatchSettings.SetGameMode(mode);
            TacOpsServices.GameLoop?.SetGameMode(mode);
            RefreshGameModeSelectorVisuals();
            RefreshTitlePersonalBest();
        }

        private void RefreshGameModeSelectorVisuals()
        {
            if (_gameModeSelectorRoot == null) return;
            bool isClear = TacOpsMatchSettings.IsKillhouseClearMode;

            if (_gameModeHeaderText != null) _gameModeHeaderText.text = TacOpsLoc.Get(LocKey.MatchGameModeHeader);
            if (_gameModeFfaLabel != null)
            {
                _gameModeFfaLabel.text = TacOpsLoc.Get(LocKey.GameModeFreeForAll);
                _gameModeFfaLabel.color = !isClear ? TacOpsPalette.ShadowSlate : TacOpsPalette.HudTextPrimary;
            }
            if (_gameModeFfaBg != null)
            {
                _gameModeFfaBg.color = !isClear ? EncoreUI.Gold : new Color(0.11f, 0.16f, 0.23f, 0.94f);
            }
            if (_gameModeClearLabel != null)
            {
                _gameModeClearLabel.text = TacOpsLoc.Get(LocKey.GameModeKillhouseClear);
                _gameModeClearLabel.color = isClear ? TacOpsPalette.ShadowSlate : TacOpsPalette.HudTextPrimary;
            }
            if (_gameModeClearBg != null)
            {
                _gameModeClearBg.color = isClear ? EncoreUI.Aqua : new Color(0.11f, 0.16f, 0.23f, 0.94f);
            }

            Transform contentTf = ResolveTitleContentTransform();
            if (contentTf != null)
            {
                Transform matchCfgTf = contentTf.Find("MatchConfigBlock");
                if (matchCfgTf != null)
                {
                    CacheOriginalDifficultyLayout(matchCfgTf);
                    for (int i = 0; i < matchCfgTf.childCount; i++)
                    {
                        Transform child = matchCfgTf.GetChild(i);
                        if (child == null) continue;
                        string n = child.name;
                        if (n == "KillhouseClearInfoCard")
                        {
                            child.gameObject.SetActive(isClear);
                        }
                        else if (n == "DifficultyHeader" || n.StartsWith("BtnDiff", StringComparison.Ordinal))
                        {
                            child.gameObject.SetActive(true);
                        }
                        else
                        {
                            child.gameObject.SetActive(!isClear);
                        }
                    }

                    // Reposition AI Difficulty neatly at top of MatchConfigBlock when in Killhouse Clear mode
                    Transform diffHdr = matchCfgTf.Find("DifficultyHeader");
                    if (diffHdr is RectTransform dhRt)
                    {
                        dhRt.anchoredPosition = isClear ? new Vector2(_origDiffHeaderPos.x, 0f) : _origDiffHeaderPos;
                    }
                    string[] btnNames = { "BtnDiffRecruit", "BtnDiffVeteran", "BtnDiffElite", "BtnDiffMaster" };
                    for (int i = 0; i < btnNames.Length; i++)
                    {
                        Transform bt = matchCfgTf.Find(btnNames[i]);
                        if (bt is RectTransform brt)
                        {
                            brt.anchoredPosition = isClear ? new Vector2(_origDiffBtnPos[i].x, -20f) : _origDiffBtnPos[i];
                        }
                    }
                }
            }

            if (_clearModeInfoCard != null && isClear)
            {
                if (_clearModeInfoTitle != null)
                {
                    _clearModeInfoTitle.text = $"{TacOpsLoc.Get(LocKey.GameModeKillhouseClear)}  //  {TacOpsLoc.GetMapDisplayName(_selectedMapScene)}";
                }
                if (_clearModeInfoDesc != null)
                {
                    _clearModeInfoDesc.text = TacOpsLoc.Get(LocKey.GameModeKillhouseClearDesc);
                }
                if (_clearModeInfoPar != null)
                {
                    GetParPreviewSeconds(_selectedMapScene, out float parS, out float parA, out float parB);
                    _clearModeInfoPar.text = TacOpsLoc.Format(LocKey.ClearParSummaryFormat, parS, parA, parB);
                }
            }
        }

        private static void GetParPreviewSeconds(string sceneName, out float parS, out float parA, out float parB)
        {
            if (TacOpsMapCatalog.IsHarborDepot(sceneName))
            {
                parS = 68f; parA = 92f; parB = 122f;
            }
            else if (TacOpsMapCatalog.IsBreachHouse(sceneName))
            {
                parS = 52f; parA = 72f; parB = 98f;
            }
            else
            {
                parS = 42f; parA = 58f; parB = 78f;
            }
        }

        private void EnsureArmoryPausedBadge(Sprite barSprite, TMP_FontAsset font)
        {
            if (_armoryScreen == null || _armoryScreen.Root == null) return;
            Transform cardTf = _armoryScreen.Root.transform.Find("ArmoryShopCard");
            if (cardTf == null || cardTf.Find("ArmoryPausedBadge") != null) return;

            GameObject badge = CreateRuntimePanel(cardTf, "ArmoryPausedBadge", barSprite,
                new Color(0.045f, 0.175f, 0.135f, 0.96f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-324f, -22f), new Vector2(226f, 38f));
            _armoryPausedBadgeGo = badge;

            GameObject dot = new GameObject("PauseDot", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            dot.transform.SetParent(badge.transform, false);
            SetRuntimeRect((RectTransform)dot.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(9f, 9f));
            UnityEngine.UI.Image dotImg = dot.GetComponent<UnityEngine.UI.Image>();
            dotImg.color = new Color(0.24f, 0.94f, 0.62f, 1f);
            dotImg.raycastTarget = false;

            _armoryPausedBadgeText = CreateRuntimeTmp(badge.transform, "PauseLabel", font, 14f, new Color(0.76f, 0.99f, 0.88f, 1f), TextAlignmentOptions.MidlineLeft);
            _armoryPausedBadgeText.fontStyle = FontStyles.Bold;
            _armoryPausedBadgeText.enableAutoSizing = true;
            _armoryPausedBadgeText.fontSizeMin = 11f;
            _armoryPausedBadgeText.fontSizeMax = 14f;
            SetRuntimeRect(_armoryPausedBadgeText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(30f, 0f), new Vector2(186f, 26f));
            _armoryPausedBadgeText.text = TacOpsLoc.Get(LocKey.ArmoryPausedBadge);

            TacOpsLayers.SetLayerRecursively(badge, TacOpsLayers.UI);
        }

        private void EnsurePauseControlsGuideButton(Sprite barSprite, TMP_FontAsset font)
        {
            if (_pauseScreen == null || _pauseScreen.Root == null) return;
            Transform pauseBtns = _pauseScreen.Root.transform.Find("PauseCard/PauseButtons");
            if (pauseBtns == null || pauseBtns.Find("BtnPauseControlsGuide") != null) return;

            UnityEngine.UI.VerticalLayoutGroup vlg = pauseBtns.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            if (vlg != null) vlg.spacing = 8f;

            // Slightly tighten existing 4 pause buttons so 5th "Controls Reference" button fits cleanly with zero overflow
            for (int i = 0; i < pauseBtns.childCount; i++)
            {
                if (pauseBtns.GetChild(i) is RectTransform childRt)
                {
                    float h = i == 0 ? 50f : 44f;
                    childRt.sizeDelta = new Vector2(childRt.sizeDelta.x, h);
                }
            }

            UnityEngine.UI.Button guideBtn = BuildRuntimePillButton(pauseBtns, "BtnPauseControlsGuide", barSprite, font,
                Vector2.zero, new Vector2(448f, 44f), out UnityEngine.UI.Image bg, out _pauseControlsGuideLabel);
            bg.color = new Color(0.08f, 0.19f, 0.27f, 0.95f);
            _pauseControlsGuideLabel.fontSize = 17f;
            _pauseControlsGuideLabel.fontSizeMax = 17f;
            _pauseControlsGuideLabel.color = new Color(0.86f, 0.96f, 1.00f, 1f);
            guideBtn.transform.SetSiblingIndex(2); // Right beneath Settings
            guideBtn.onClick.AddListener(() =>
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.88f);
                SetControlsGuideOpen(true);
            });
            TacOpsLayers.SetLayerRecursively(guideBtn.gameObject, TacOpsLayers.UI);
        }

        private void EnsureControlsReferenceOverlay(Sprite barSprite, TMP_FontAsset font)
        {
            if (_controlsGuideRoot != null) return;

            GameObject overlay = new GameObject("ControlsReferenceOverlay", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            overlay.transform.SetParent(transform, false);
            RectTransform ovRt = (RectTransform)overlay.transform;
            ovRt.anchorMin = Vector2.zero;
            ovRt.anchorMax = Vector2.one;
            ovRt.offsetMin = Vector2.zero;
            ovRt.offsetMax = Vector2.zero;
            UnityEngine.UI.Image ovBg = overlay.GetComponent<UnityEngine.UI.Image>();
            ovBg.color = new Color(0.015f, 0.025f, 0.040f, 0.72f);
            ovBg.raycastTarget = true;

            GameObject card = CreateRuntimePanel(ovRt, "ControlsGuideCard", barSprite,
                new Color(0.032f, 0.050f, 0.078f, 0.98f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 672f));

            GameObject topAcc = new GameObject("TopAccent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            topAcc.transform.SetParent(card.transform, false);
            RectTransform taRt = (RectTransform)topAcc.transform;
            taRt.anchorMin = new Vector2(0f, 1f);
            taRt.anchorMax = new Vector2(1f, 1f);
            taRt.pivot = new Vector2(0.5f, 1f);
            taRt.anchoredPosition = Vector2.zero;
            taRt.sizeDelta = new Vector2(0f, 4f);
            topAcc.GetComponent<UnityEngine.UI.Image>().color = EncoreUI.Aqua;

            _controlsGuideTitleText = CreateRuntimeTmp(card.transform, "Title", font, 26f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft);
            _controlsGuideTitleText.fontStyle = FontStyles.Bold;
            SetRuntimeRect(_controlsGuideTitleText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -18f), new Vector2(560f, 34f));

            UnityEngine.UI.Button closeBtn = BuildRuntimePillButton(card.transform, "BtnCloseGuide", barSprite, font,
                Vector2.zero, new Vector2(146f, 36f), out UnityEngine.UI.Image closeBg, out _controlsGuideCloseLabel);
            SetRuntimeRect((RectTransform)closeBtn.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -18f), new Vector2(146f, 36f));
            closeBg.color = new Color(0.24f, 0.14f, 0.14f, 0.95f);
            closeBtn.onClick.AddListener(() =>
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick, 0.85f);
                SetControlsGuideOpen(false);
            });

            (string action, LocKey key)[] allControls =
            {
                ("MoveForward", LocKey.KeybindMoveForward), ("MoveBack", LocKey.KeybindMoveBack),
                ("MoveLeft", LocKey.KeybindMoveLeft),       ("MoveRight", LocKey.KeybindMoveRight),
                ("Sprint", LocKey.KeybindSprint),           ("Crouch", LocKey.KeybindCrouch),
                ("Jump", LocKey.KeybindJump),               ("Slot1", LocKey.KeybindSlot1),
                ("Slot2", LocKey.KeybindSlot2),             ("Slot3", LocKey.KeybindSlot3),
                ("Fire", LocKey.KeybindFire),               ("Aim", LocKey.KeybindAim),
                ("Reload", LocKey.KeybindReload),           ("LeanLeft", LocKey.KeybindLeanLeft),
                ("LeanRight", LocKey.KeybindLeanRight),     ("TacStanceToggle", LocKey.KeybindTacStance),
                ("FireModeToggle", LocKey.KeybindFireMode), ("DropWeapon", LocKey.KeybindDropWeapon),
                ("Grenade", LocKey.KeybindGrenade),         ("Melee", LocKey.KeybindMelee),
                ("Interact", LocKey.KeybindInteract),       ("ToggleLaser", LocKey.KeybindLaser),
                ("Scoreboard", LocKey.KeybindInspect),      ("QuickSwitch", LocKey.KeybindQuickSwitch)
            };

            _controlsGuideRows.Clear();
            for (int i = 0; i < allControls.Length; i++)
            {
                int col = i / 12;
                int row = i % 12;
                float x = col == 0 ? 28f : 492f;
                float y = -74f - row * 47f;

                GameObject r = CreateRuntimePanel(card.transform, $"GuideRow_{i}", barSprite,
                    new Color(0.068f, 0.102f, 0.148f, 0.92f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(440f, 41f));
                TMP_Text aLbl = CreateRuntimeTmp(r.transform, "Act", font, 14.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft);
                aLbl.enableAutoSizing = true;
                aLbl.fontSizeMin = 11.5f;
                aLbl.fontSizeMax = 14.5f;
                SetRuntimeRect(aLbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(266f, 26f));

                GameObject kPill = CreateRuntimePanel(r.transform, "KeyPill", barSprite,
                    EncoreUI.RGB(0x2A3938), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(138f, 28f));
                TMP_Text kLbl = CreateRuntimeTmp(kPill.transform, "Key", font, 14f, EncoreUI.Gold, TextAlignmentOptions.Center);
                kLbl.fontStyle = FontStyles.Bold;
                kLbl.rectTransform.anchorMin = Vector2.zero;
                kLbl.rectTransform.anchorMax = Vector2.one;
                kLbl.rectTransform.offsetMin = new Vector2(6f, 0f);
                kLbl.rectTransform.offsetMax = new Vector2(-6f, 0f);

                _controlsGuideRows.Add((allControls[i].action, allControls[i].key, aLbl, kLbl));
            }

            overlay.SetActive(false);
            _controlsGuideRoot = overlay;
            DressCard(card.transform,1.31f);
            TacOpsLayers.SetLayerRecursively(overlay, TacOpsLayers.UI);
        }

        public void ToggleControlsGuide()
        {
            SetControlsGuideOpen(!_isControlsGuideOpen);
        }

        public void SetControlsGuideOpen(bool open)
        {
            _isControlsGuideOpen = open;
            RefreshControlsGuideVisibility();
        }

        private void RefreshControlsGuideVisibility()
        {
            if (_controlsGuideRoot == null) return;
            _controlsGuideRoot.SetActive(_isControlsGuideOpen);
            if (!_isControlsGuideOpen) return;

            // Keep non-blocking during live Playing so [F1] never disrupts mouse aim; modal-blocking in menus
            UnityEngine.UI.Image bg = _controlsGuideRoot.GetComponent<UnityEngine.UI.Image>();
            if (bg != null)
            {
                bool inLivePlay = _currentState == GameState.Playing && !_isSettingsOpen && !_isArmoryOpen;
                bg.raycastTarget = !inLivePlay;
                bg.color = inLivePlay ? new Color(0.015f, 0.025f, 0.040f, 0.36f) : new Color(0.015f, 0.025f, 0.040f, 0.72f);
            }

            if (_controlsGuideTitleText != null) _controlsGuideTitleText.text = TacOpsLoc.Get(LocKey.ControlsOverlayTitle);
            if (_controlsGuideCloseLabel != null) _controlsGuideCloseLabel.text = TacOpsLoc.Get(LocKey.ControlsOverlayClose);

            TacOpsPlayerInput input = FindPlayerInput();
            for (int i = 0; i < _controlsGuideRows.Count; i++)
            {
                var row = _controlsGuideRows[i];
                if (row.ActionLbl != null) row.ActionLbl.text = TacOpsLoc.Get(row.LabelKey);
                if (row.KeyLbl != null) row.KeyLbl.text = input != null ? input.GetBindingDisplayString(row.ActionName) : "\u2014";
            }
        }

        private void RefreshV30LocalizedLabels()
        {
            if (_ambienceVolLabelText != null) _ambienceVolLabelText.text = TacOpsLoc.Get(LocKey.SettingAmbienceVol);
            if (_armoryPausedBadgeText != null) _armoryPausedBadgeText.text = TacOpsLoc.Get(LocKey.ArmoryPausedBadge);
            if (_pauseControlsGuideLabel != null) _pauseControlsGuideLabel.text = TacOpsLoc.Get(LocKey.BtnControlsGuide);
            if (_loadoutSaveBtnLabel != null) _loadoutSaveBtnLabel.text = TacOpsLoc.Get(LocKey.LoadoutBtnSave);
            if (_loadoutDeployBtnLabel != null) _loadoutDeployBtnLabel.text = TacOpsLoc.Get(LocKey.LoadoutBtnDeployNow);
            RefreshGameModeSelectorVisuals();
            if (_isControlsGuideOpen) RefreshControlsGuideVisibility();
        }

        private void ResolveTitlePersonalBestCaptions()
        {
            if (_bestScoreCaptionText != null) return;
            Transform contentTf = ResolveTitleContentTransform();
            if (contentTf == null) return;
            Transform card = contentTf.Find("PersonalBestCard");
            if (card == null) return;
            _bestScoreCaptionText = card.Find("ScoreCap")?.GetComponent<TMP_Text>();
            _bestGradeCaptionText = card.Find("GradeCap")?.GetComponent<TMP_Text>();
            _bestTimeCaptionText  = card.Find("TimeCap")?.GetComponent<TMP_Text>();
        }

        private void ResolveAarStatTileCaptions()
        {
            if (_aarCaptionsResolved || _afterActionScreen == null || _afterActionScreen.Root == null) return;
            Transform card = _afterActionScreen.Root.transform.Find("AfterActionCard");
            if (card == null) return;
            string[] tileNames = { "Tile_Kills", "Tile_Headshots", "Tile_Accuracy", "Tile_Streak", "Tile_Time", "Tile_Score" };
            for (int i = 0; i < tileNames.Length; i++)
            {
                Transform cap = card.Find($"{tileNames[i]}/Caption");
                _aarStatCaptionTexts[i] = cap != null ? cap.GetComponent<TMP_Text>() : null;
            }
            _aarCaptionsResolved = true;
        }

        private void ApplyAarTileCaptions(LocKey c0, LocKey c1, LocKey c2, LocKey c3, LocKey c4, LocKey c5)
        {
            LocKey[] keys = { c0, c1, c2, c3, c4, c5 };
            for (int i = 0; i < _aarStatCaptionTexts.Length && i < keys.Length; i++)
            {
                if (_aarStatCaptionTexts[i] != null)
                {
                    _aarStatCaptionTexts[i].text = TacOpsLoc.Get(keys[i]);
                }
            }
        }

        private static string FormatClearTime(float seconds)
        {
            float clamped = Mathf.Max(0f, seconds);
            int mins = Mathf.FloorToInt(clamped / 60f);
            float rem = clamped - mins * 60f;
            return $"{mins:00}:{rem:00.00}";
        }

        private static void EnsureLoadoutAttachmentsInitialized(ref LoadoutSelection loadout)
        {
            if (loadout.WeaponAttachments == null || loadout.WeaponAttachments.Length == 0)
            {
                loadout.WeaponAttachments = LoadoutSelection.Default.WeaponAttachments;
            }
        }

        [Serializable]
        private struct AttachmentSaveBlob
        {
            public WeaponAttachmentConfig[] Items;
        }

        private static void LoadPersistedWeaponAttachments(ref LoadoutSelection loadout)
        {
            EnsureLoadoutAttachmentsInitialized(ref loadout);
            string json = PlayerPrefs.GetString(PrefWeaponAttachments, string.Empty);
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                AttachmentSaveBlob blob = JsonUtility.FromJson<AttachmentSaveBlob>(json);
                if (blob.Items != null && blob.Items.Length > 0)
                {
                    for (int i = 0; i < blob.Items.Length; i++)
                    {
                        if (blob.Items[i].WeaponId != WeaponId.None)
                        {
                            loadout.SetAttachmentsFor(in blob.Items[i]);
                        }
                    }
                }
            }
            catch
            {
                // Ignore corrupted legacy attachment blob and keep defaults
            }
        }

        private static void SavePersistedWeaponAttachments(in LoadoutSelection loadout)
        {
            if (loadout.WeaponAttachments == null || loadout.WeaponAttachments.Length == 0) return;
            try
            {
                AttachmentSaveBlob blob = new AttachmentSaveBlob { Items = loadout.WeaponAttachments };
                PlayerPrefs.SetString(PrefWeaponAttachments, JsonUtility.ToJson(blob));
                PlayerPrefs.Save();
            }
            catch
            {
                // Non-fatal persistence guard
            }
        }
    }
}

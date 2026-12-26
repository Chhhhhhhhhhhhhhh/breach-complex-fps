using System;
using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Core
{
    /// <summary>
    /// Applies persisted PC graphics quality presets (Low / Balanced / Ultra), display mode,
    /// resolution, and frame-rate limits (60 / 90 / 120 / 144 / VSync / Unlimited) cleanly.
    /// Keeps WebGL quality levels untouched under UNITY_WEBGL.
    /// </summary>
    public static class TacOpsGraphicsSettings
    {
        public const string PrefKeyGraphicsQuality = "TacOps_GraphicsQuality_v1";
        public const string PrefKeyTargetFpsLimit = "TacOps_TargetFpsLimit_v1";
        public const string PrefKeyDisplayMode = "TacOps_DisplayMode_v2";
        public const string PrefKeyResWidth = "TacOps_DisplayResW_v2";
        public const string PrefKeyResHeight = "TacOps_DisplayResH_v2";
        private const string PrefKeyPrefsHygieneDone = "TacOps_PrefsHygiene_v3";

        private static readonly string[] RetiredLegacyPrefKeys =
        {
            "TacOps_DisplayMode_v1",
            "TacOps_DisplayResW_v1",
            "TacOps_DisplayResH_v1",
            "TacOps_GraphicsPreset_v0",
            "TacOps_FpsLimit_v0",
            "TacOps_BestScore",
            "TacOps_BestGrade",
            "TacOps_BestTime",
            "TacOps_BestWave",
            "TacOps_BestScore_v1",
            "TacOps_BestClearTime_v1",
            "TacOps_LegacyWaveBestRetired_v2"
        };

        public const string QualityNameLow = "PC_Low";
        public const string QualityNameBalanced = "PC";
        public const string QualityNameUltra = "PC_Ultra";

        private static int s_CurrentPreset = UserSettingsData.GraphicsPresetBalanced;
        private static int s_CurrentFpsLimit = UserSettingsData.DefaultFpsLimitValue;
        private static int s_CurrentDisplayMode = UserSettingsData.DisplayModeBorderless;
        private static int s_CurrentResWidth;
        private static int s_CurrentResHeight;
        private static bool s_CliDisplayOverrideActive;
        private static bool s_Initialized;

        public static int CurrentPreset => s_CurrentPreset;
        public static int CurrentFpsLimit => s_CurrentFpsLimit;
        public static int CurrentDisplayMode => s_CurrentDisplayMode;
        public static int CurrentResWidth => s_CurrentResWidth > 0 ? s_CurrentResWidth : Screen.width;
        public static int CurrentResHeight => s_CurrentResHeight > 0 ? s_CurrentResHeight : Screen.height;
        public static bool IsCliDisplayOverrideActive => s_CliDisplayOverrideActive;

        public static event Action<int> OnQualityPresetChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_CurrentPreset = UserSettingsData.GraphicsPresetBalanced;
            s_CurrentFpsLimit = UserSettingsData.DefaultFpsLimitValue;
            s_CurrentDisplayMode = UserSettingsData.DisplayModeBorderless;
            s_CurrentResWidth = 0;
            s_CurrentResHeight = 0;
            s_CliDisplayOverrideActive = false;
            s_Initialized = false;
            OnQualityPresetChanged = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyPersistedOnStartup()
        {
            CleanupRetiredLegacyPrefsOnce();

            int savedQuality = PlayerPrefs.HasKey(PrefKeyGraphicsQuality)
                ? PlayerPrefs.GetInt(PrefKeyGraphicsQuality, UserSettingsData.GraphicsPresetBalanced)
                : UserSettingsData.GraphicsPresetBalanced;
            int savedFps = PlayerPrefs.HasKey(PrefKeyTargetFpsLimit)
                ? PlayerPrefs.GetInt(PrefKeyTargetFpsLimit, UserSettingsData.DefaultFpsLimitValue)
                : UserSettingsData.DefaultFpsLimitValue;

            bool hasCliDisplay = HasCommandLineDisplayOverride();
            s_CliDisplayOverrideActive = hasCliDisplay;
            if (hasCliDisplay)
            {
                SyncRuntimeDisplaySnapshot();
            }
            else
            {
                GetNativeDisplayResolution(out int nativeW, out int nativeH);
                bool hasSavedMode = PlayerPrefs.HasKey(PrefKeyDisplayMode);
                s_CurrentDisplayMode = hasSavedMode
                    ? NormalizeDisplayMode(PlayerPrefs.GetInt(PrefKeyDisplayMode, UserSettingsData.DisplayModeBorderless))
                    : UserSettingsData.DisplayModeBorderless;

                int savedW = PlayerPrefs.GetInt(PrefKeyResWidth, 0);
                int savedH = PlayerPrefs.GetInt(PrefKeyResHeight, 0);
                if (savedW < 1280 || savedH < 720)
                {
                    savedW = nativeW;
                    savedH = nativeH;
                }

                // Self-heal stale Unity Screenmanager sub-native Borderless launches
                ApplyDisplay(s_CurrentDisplayMode, savedW, savedH, persist: false);
            }

            Apply(savedQuality, savedFps, forceQualitySwitch: true);
        }

        /// <summary>
        /// One-time hygiene sweep removing retired prototype PlayerPrefs keys while preserving
        /// all active user settings, keybinds, loadouts, and per-map personal bests.
        /// </summary>
        public static void CleanupRetiredLegacyPrefsOnce()
        {
            if (PlayerPrefs.GetInt(PrefKeyPrefsHygieneDone, 0) == 1)
            {
                return;
            }

            bool deletedAny = false;
            for (int i = 0; i < RetiredLegacyPrefKeys.Length; i++)
            {
                string key = RetiredLegacyPrefKeys[i];
                if (PlayerPrefs.HasKey(key))
                {
                    PlayerPrefs.DeleteKey(key);
                    deletedAny = true;
                }
            }

            PlayerPrefs.SetInt(PrefKeyPrefsHygieneDone, 1);
            if (deletedAny)
            {
                PlayerPrefs.Save();
            }
        }

        /// <summary>
        /// Synchronizes cached display state with the live OS/Unity Screen state without overwriting persisted prefs.
        /// </summary>
        public static void SyncRuntimeDisplaySnapshot()
        {
            s_CurrentDisplayMode = DetectCurrentDisplayMode();
            s_CurrentResWidth = Screen.width;
            s_CurrentResHeight = Screen.height;
        }

        public static bool HasCommandLineDisplayOverride()
        {
#if UNITY_WEBGL || UNITY_EDITOR
            return false;
#else
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                if (args == null) return false;
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Equals(a, "-screen-width", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(a, "-screen-height", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(a, "-screen-fullscreen", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Ignore restricted environments.
            }
            return false;
#endif
        }

        /// <summary>
        /// Resolves the physical native monitor resolution (e.g. 2560x1600) even when the game window
        /// was previously opened at a smaller resolution such as 1280x720.
        /// </summary>
        public static void GetNativeDisplayResolution(out int width, out int height)
        {
            int w = 0;
            int h = 0;

            if (Display.main != null && Display.main.systemWidth >= 1280 && Display.main.systemHeight >= 720)
            {
                w = Display.main.systemWidth;
                h = Display.main.systemHeight;
            }

            Resolution[] raw = Screen.resolutions;
            if (raw != null && raw.Length > 0)
            {
                long bestArea = (long)w * h;
                for (int i = 0; i < raw.Length; i++)
                {
                    int rw = raw[i].width;
                    int rh = raw[i].height;
                    long area = (long)rw * rh;
                    if (rw >= 1280 && rh >= 720 && area > bestArea)
                    {
                        bestArea = area;
                        w = rw;
                        h = rh;
                    }
                }
            }

            if (w < 1280 || h < 720)
            {
                w = Screen.currentResolution.width >= 1280 ? Screen.currentResolution.width : 1920;
                h = Screen.currentResolution.height >= 720 ? Screen.currentResolution.height : 1080;
            }

            width = w;
            height = h;
        }

        public static int DetectCurrentDisplayMode()
        {
            switch (Screen.fullScreenMode)
            {
                case FullScreenMode.ExclusiveFullScreen: return UserSettingsData.DisplayModeFullscreen;
                case FullScreenMode.Windowed: return UserSettingsData.DisplayModeWindowed;
                default: return UserSettingsData.DisplayModeBorderless;
            }
        }

        public static int NormalizeDisplayMode(int mode)
        {
            return Mathf.Clamp(mode, UserSettingsData.DisplayModeFullscreen, UserSettingsData.DisplayModeWindowed);
        }

        public static FullScreenMode ToUnityFullScreenMode(int mode)
        {
            switch (NormalizeDisplayMode(mode))
            {
                case UserSettingsData.DisplayModeFullscreen: return FullScreenMode.ExclusiveFullScreen;
                case UserSettingsData.DisplayModeWindowed: return FullScreenMode.Windowed;
                default: return FullScreenMode.FullScreenWindow;
            }
        }

        public static List<Vector2Int> GetAvailableResolutions()
        {
            List<Vector2Int> list = new List<Vector2Int>(12);
            HashSet<long> seen = new HashSet<long>();

            Resolution[] raw = Screen.resolutions;
            if (raw != null)
            {
                for (int i = 0; i < raw.Length; i++)
                {
                    int w = raw[i].width;
                    int h = raw[i].height;
                    if (w < 1280 || h < 720)
                    {
                        continue;
                    }

                    long key = ((long)w << 32) | (uint)h;
                    if (seen.Add(key))
                    {
                        list.Add(new Vector2Int(w, h));
                    }
                }
            }

            // Always include true native monitor resolution and common 16:9 / 16:10 presets
            GetNativeDisplayResolution(out int maxW, out int maxH);
            Vector2Int[] fallbacks =
            {
                new Vector2Int(1280, 720),
                new Vector2Int(1600, 900),
                new Vector2Int(1920, 1080),
                new Vector2Int(1920, 1200),
                new Vector2Int(2560, 1440),
                new Vector2Int(2560, 1600),
                new Vector2Int(maxW, maxH)
            };
            for (int i = 0; i < fallbacks.Length; i++)
            {
                Vector2Int fb = fallbacks[i];
                if (fb.x > maxW || fb.y > maxH)
                {
                    continue;
                }
                long key = ((long)fb.x << 32) | (uint)fb.y;
                if (seen.Add(key))
                {
                    list.Add(fb);
                }
            }

            if (list.Count == 0)
            {
                list.Add(new Vector2Int(Mathf.Max(1280, Screen.width), Mathf.Max(720, Screen.height)));
            }

            list.Sort((a, b) =>
            {
                int cmp = a.x.CompareTo(b.x);
                return cmp != 0 ? cmp : a.y.CompareTo(b.y);
            });
            return list;
        }

        public static void ApplyDisplay(int displayMode, int width, int height, bool persist = true)
        {
            // Preserve explicit CLI -screen-width / -screen-height / -screen-fullscreen launch flags
            // unless the player explicitly changes display settings in-game (persist == true).
            if (!persist && s_CliDisplayOverrideActive)
            {
                SyncRuntimeDisplaySnapshot();
                return;
            }

            int normalizedMode = NormalizeDisplayMode(displayMode);
            GetNativeDisplayResolution(out int nativeW, out int nativeH);
            int targetW = width >= 1280 ? width : nativeW;
            int targetH = height >= 720 ? height : nativeH;
            targetW = Mathf.Min(targetW, nativeW);
            targetH = Mathf.Min(targetH, nativeH);

            FullScreenMode unityMode = ToUnityFullScreenMode(normalizedMode);
            bool changed = normalizedMode != s_CurrentDisplayMode
                || targetW != Screen.width
                || targetH != Screen.height
                || Screen.fullScreenMode != unityMode;

            s_CurrentDisplayMode = normalizedMode;
            s_CurrentResWidth = targetW;
            s_CurrentResHeight = targetH;

            if (persist)
            {
                s_CliDisplayOverrideActive = false;
                PlayerPrefs.SetInt(PrefKeyDisplayMode, normalizedMode);
                PlayerPrefs.SetInt(PrefKeyResWidth, targetW);
                PlayerPrefs.SetInt(PrefKeyResHeight, targetH);
                PlayerPrefs.Save();
            }

#if !UNITY_WEBGL && !UNITY_EDITOR
            if (changed)
            {
                Screen.SetResolution(targetW, targetH, unityMode);
            }
#endif
        }

        public static int GetSafeDisplayRefreshHz()
        {
            double hz = Screen.currentResolution.refreshRateRatio.value;
            if (double.IsNaN(hz) || double.IsInfinity(hz) || hz < 30.0 || hz > 360.0)
            {
                return 120;
            }

            return Mathf.Clamp(Mathf.RoundToInt((float)hz), 60, 240);
        }

        public static int NormalizeQualityPreset(int preset)
        {
            return Mathf.Clamp(preset, UserSettingsData.GraphicsPresetLow, UserSettingsData.GraphicsPresetUltra);
        }

        public static int NormalizeFpsLimit(int fpsLimit)
        {
            int[] opts = UserSettingsData.FpsLimitOptions;
            for (int i = 0; i < opts.Length; i++)
            {
                if (opts[i] == fpsLimit)
                {
                    return fpsLimit;
                }
            }

            return UserSettingsData.DefaultFpsLimitValue;
        }

        public static void ApplyFrameRateOnly(int fpsLimit)
        {
            int normalizedFps = NormalizeFpsLimit(fpsLimit);
            s_CurrentFpsLimit = normalizedFps;
#if !UNITY_WEBGL
            if (normalizedFps == UserSettingsData.FpsLimitVSync)
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = -1;
            }
            else if (normalizedFps == UserSettingsData.FpsLimitUnlimited)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            else
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = normalizedFps;
            }
#endif
        }

        public static void Apply(int qualityPreset, int fpsLimit, bool forceQualitySwitch = false)
        {
            int normalizedQuality = NormalizeQualityPreset(qualityPreset);
            int normalizedFps = NormalizeFpsLimit(fpsLimit);
            bool presetChanged = !s_Initialized || normalizedQuality != s_CurrentPreset;

            s_CurrentPreset = normalizedQuality;
            s_CurrentFpsLimit = normalizedFps;
            s_Initialized = true;

#if !UNITY_WEBGL
            if (presetChanged || forceQualitySwitch)
            {
                string targetName = GetQualityLevelName(normalizedQuality);
                int targetIndex = FindQualityLevelIndex(targetName);
                if (targetIndex < 0 && normalizedQuality != UserSettingsData.GraphicsPresetBalanced)
                {
                    targetIndex = FindQualityLevelIndex(QualityNameBalanced);
                }

                if (targetIndex >= 0 && QualitySettings.GetQualityLevel() != targetIndex)
                {
                    QualitySettings.SetQualityLevel(targetIndex, applyExpensiveChanges: true);
                }
            }

            ApplyFrameRateOnly(normalizedFps);
            TacOpsFrameRateGuard.NotifySettingsReapplied();
#endif

            if (presetChanged)
            {
                OnQualityPresetChanged?.Invoke(normalizedQuality);
            }
        }

        public static void GetPipScopeConfig(out int rtSize, out int msaaSamples, out bool renderShadows)
        {
#if UNITY_WEBGL
            rtSize = 512;
            msaaSamples = 1;
            renderShadows = false;
#else
            switch (s_CurrentPreset)
            {
                case UserSettingsData.GraphicsPresetLow:
                    rtSize = 512;
                    msaaSamples = 1;
                    renderShadows = false;
                    break;
                case UserSettingsData.GraphicsPresetUltra:
                    rtSize = 1024;
                    msaaSamples = 4;
                    renderShadows = true;
                    break;
                default:
                    rtSize = 768;
                    msaaSamples = 2;
                    renderShadows = true;
                    break;
            }
#endif
        }

        public static string GetQualityLevelName(int preset)
        {
            switch (NormalizeQualityPreset(preset))
            {
                case UserSettingsData.GraphicsPresetLow: return QualityNameLow;
                case UserSettingsData.GraphicsPresetUltra: return QualityNameUltra;
                default: return QualityNameBalanced;
            }
        }

        private static int FindQualityLevelIndex(string name)
        {
            string[] names = QualitySettings.names;
            if (names == null)
            {
                return -1;
            }

            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}

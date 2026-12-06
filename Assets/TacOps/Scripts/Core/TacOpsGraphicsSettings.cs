using System;
using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Core
{
    /// <summary>
    /// Applies persisted PC graphics quality presets (Low / Balanced / Ultra) and frame-rate limits
    /// (60 / 90 / 120 / 144 / VSync / Unlimited) cleanly at startup and runtime.
    /// Keeps WebGL quality levels untouched under UNITY_WEBGL.
    /// </summary>
    public static class TacOpsGraphicsSettings
    {
        public const string PrefKeyGraphicsQuality = "TacOps_GraphicsQuality_v1";
        public const string PrefKeyTargetFpsLimit = "TacOps_TargetFpsLimit_v1";

        public const string QualityNameLow = "PC_Low";
        public const string QualityNameBalanced = "PC";
        public const string QualityNameUltra = "PC_Ultra";

        private static int s_CurrentPreset = UserSettingsData.GraphicsPresetBalanced;
        private static int s_CurrentFpsLimit = UserSettingsData.FpsLimitVSync;
        private static bool s_Initialized;

        public static int CurrentPreset => s_CurrentPreset;
        public static int CurrentFpsLimit => s_CurrentFpsLimit;

        public static event Action<int> OnQualityPresetChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_CurrentPreset = UserSettingsData.GraphicsPresetBalanced;
            s_CurrentFpsLimit = UserSettingsData.FpsLimitVSync;
            s_Initialized = false;
            OnQualityPresetChanged = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyPersistedOnStartup()
        {
            int savedQuality = PlayerPrefs.HasKey(PrefKeyGraphicsQuality)
                ? PlayerPrefs.GetInt(PrefKeyGraphicsQuality, UserSettingsData.GraphicsPresetBalanced)
                : UserSettingsData.GraphicsPresetBalanced;
            int savedFps = PlayerPrefs.HasKey(PrefKeyTargetFpsLimit)
                ? PlayerPrefs.GetInt(PrefKeyTargetFpsLimit, UserSettingsData.FpsLimitVSync)
                : UserSettingsData.FpsLimitVSync;

            Apply(savedQuality, savedFps, forceQualitySwitch: true);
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

            return UserSettingsData.FpsLimitVSync;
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

            // Always apply vSyncCount & targetFrameRate AFTER SetQualityLevel because SetQualityLevel
            // overwrites vSyncCount with the value serialized in the selected quality tier.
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

using System;
using UnityEngine;

namespace TacOps.Contracts
{
    /// <summary>
    /// Static runtime match settings persisted across SceneManager.LoadScene transitions
    /// for continuous Free-For-All (FFA) brawl sessions. Reset cleanly on domain subsystem registration.
    /// </summary>
    public static class TacOpsMatchSettings
    {
        public const int MinBotCount = 0;
        public const int MaxBotCount = 16;
#if UNITY_WEBGL && !UNITY_EDITOR
        public const int DefaultBotCount = 6;
#else
        public const int DefaultBotCount = 10;
#endif
        public const BotDifficulty DefaultDifficulty = BotDifficulty.Veteran;
        public const WeaponProgressionMode DefaultWeaponMode = WeaponProgressionMode.EconomyBuy;
        public const GameModeType DefaultGameMode = GameModeType.FreeForAll;
        public const int DefaultFfaKillTarget = 25;
        public const int DefaultFfaTimeLimitSeconds = 300;
        public const float DefaultRespawnSeconds = 3.0f;
        public const float DefaultPlayerSpawnInvulnSeconds = 3.0f;
        public const float DefaultBotSpawnInvulnSeconds = 2.5f;

        /// <summary>Supported FFA kill-target presets (0 = endless).</summary>
        public static readonly int[] KillTargetOptions = { 15, 25, 50, 0 };

        /// <summary>Supported FFA match time-limit presets in seconds (0 = endless).</summary>
        public static readonly int[] TimeLimitOptionsSeconds = { 180, 300, 600, 0 };

        private static int s_BotCount = DefaultBotCount;
        private static BotDifficulty s_Difficulty = DefaultDifficulty;
        private static WeaponProgressionMode s_WeaponMode = DefaultWeaponMode;
        private static GameModeType s_GameMode = DefaultGameMode;
        private static int s_FfaKillTarget = DefaultFfaKillTarget;
        private static int s_FfaTimeLimitSeconds = DefaultFfaTimeLimitSeconds;
        private static float s_RespawnSeconds = DefaultRespawnSeconds;
        private static float s_PlayerSpawnInvulnSeconds = DefaultPlayerSpawnInvulnSeconds;
        private static float s_BotSpawnInvulnSeconds = DefaultBotSpawnInvulnSeconds;

        public static event Action OnMatchSettingsChanged;

        // Training overrides only the live rules. A scene switch restores the
        // previous match without applying a new preset or writing preferences.
        public static bool InRange { get; internal set; }


        public static int BotCount
        {
            get => InRange ? 0 : s_BotCount;
            set
            {
                int clamped = Mathf.Clamp(value, MinBotCount, MaxBotCount);
                if (s_BotCount != clamped)
                {
                    s_BotCount = clamped;
                    OnMatchSettingsChanged?.Invoke();
                }
            }
        }

        public static BotDifficulty Difficulty
        {
            get => s_Difficulty;
            set
            {
                if (s_Difficulty != value)
                {
                    s_Difficulty = value;
                    OnMatchSettingsChanged?.Invoke();
                }
            }
        }

        public static WeaponProgressionMode WeaponMode
        {
            get => InRange ? WeaponProgressionMode.FullArsenalUnlocked : s_WeaponMode;
            set
            {
                if (s_WeaponMode != value)
                {
                    s_WeaponMode = value;
                    OnMatchSettingsChanged?.Invoke();
                }
            }
        }

        public static bool IsFullArsenalUnlocked => WeaponMode == WeaponProgressionMode.FullArsenalUnlocked;

        public static GameModeType GameMode
        {
            get => InRange ? GameModeType.FreeForAll : s_GameMode;
            set
            {
                if (s_GameMode != value)
                {
                    s_GameMode = value;
                    OnMatchSettingsChanged?.Invoke();
                }
            }
        }

        public static bool IsCircuit => GameMode == GameModeType.Circuit;

        public static bool IsKillhouseClearMode => GameMode == GameModeType.KillhouseClear;

        /// <summary>Kills required for a participant (player or bot) to win the FFA match; 0 = endless.</summary>
        public static int FfaKillTarget
        {
            get => InRange ? 0 : s_FfaKillTarget;
            set
            {
                int sanitized = value <= 0 ? 0 : Mathf.Clamp(value, 1, 500);
                if (s_FfaKillTarget != sanitized)
                {
                    s_FfaKillTarget = sanitized;
                    OnMatchSettingsChanged?.Invoke();
                }
            }
        }

        /// <summary>FFA match time limit in seconds (180 / 300 / 600); 0 = endless.</summary>
        public static int FfaTimeLimitSeconds
        {
            get => InRange ? 0 : s_FfaTimeLimitSeconds;
            set
            {
                int sanitized = value <= 0 ? 0 : Mathf.Clamp(value, 30, 3600);
                if (s_FfaTimeLimitSeconds != sanitized)
                {
                    s_FfaTimeLimitSeconds = sanitized;
                    OnMatchSettingsChanged?.Invoke();
                }
            }
        }

        public static bool IsEndlessKills => FfaKillTarget <= 0;
        public static bool IsEndlessTime => FfaTimeLimitSeconds <= 0;

        public static float RespawnSeconds
        {
            get => s_RespawnSeconds;
            set => s_RespawnSeconds = Mathf.Clamp(value, 0.5f, 15.0f);
        }

        public static float PlayerSpawnInvulnSeconds
        {
            get => s_PlayerSpawnInvulnSeconds;
            set => s_PlayerSpawnInvulnSeconds = Mathf.Clamp(value, 0f, 10.0f);
        }

        public static float BotSpawnInvulnSeconds
        {
            get => s_BotSpawnInvulnSeconds;
            set => s_BotSpawnInvulnSeconds = Mathf.Clamp(value, 0f, 10.0f);
        }

        public static void StepBotCount(int delta)
        {
            BotCount = s_BotCount + delta;
        }

        public static void SetBotCount(int count)
        {
            BotCount = count;
        }

        public static void SetDifficulty(BotDifficulty difficulty)
        {
            Difficulty = difficulty;
        }

        public static void SetWeaponMode(WeaponProgressionMode mode)
        {
            WeaponMode = mode;
        }

        public static void SetGameMode(GameModeType mode)
        {
            GameMode = mode;
        }

        public static void CycleGameMode()
        {
            GameMode = s_GameMode == GameModeType.FreeForAll
                ? GameModeType.KillhouseClear
                : GameModeType.FreeForAll;
        }

        public static void SetFfaKillTarget(int target)
        {
            FfaKillTarget = target;
        }

        public static void SetFfaTimeLimitSeconds(int seconds)
        {
            FfaTimeLimitSeconds = seconds;
        }

        public static void CycleFfaKillTarget(int delta = 1)
        {
            int idx = Array.IndexOf(KillTargetOptions, s_FfaKillTarget);
            if (idx < 0) idx = 1;
            int len = KillTargetOptions.Length;
            int next = ((idx + delta) % len + len) % len;
            FfaKillTarget = KillTargetOptions[next];
        }

        public static void CycleFfaTimeLimit(int delta = 1)
        {
            int idx = Array.IndexOf(TimeLimitOptionsSeconds, s_FfaTimeLimitSeconds);
            if (idx < 0) idx = 1;
            int len = TimeLimitOptionsSeconds.Length;
            int next = ((idx + delta) % len + len) % len;
            FfaTimeLimitSeconds = TimeLimitOptionsSeconds[next];
        }

        const string Pref = "Encore.Options.";
        public static void RememberRules()
        {
            if (InRange) return;
            PlayerPrefs.SetInt(Pref+"Difficulty",(int)Difficulty);
            PlayerPrefs.SetInt(Pref+"Opponents",BotCount);
            PlayerPrefs.SetInt(Pref+"Target",FfaKillTarget);
            PlayerPrefs.SetInt(Pref+"Clock",FfaTimeLimitSeconds);
            // Clear assigns its own temporary preset. Keep the last FFA choice.
            if (!IsKillhouseClearMode) PlayerPrefs.SetInt(Pref+"Equipment",IsFullArsenalUnlocked?1:0);
        }

        public static void Remember()
        {
            if (InRange) return;
            RememberRules();
            PlayerPrefs.SetInt(Pref+"Mode",(int)GameMode);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Restore()
        {
            Difficulty=(BotDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(Pref+"Difficulty",(int)DefaultDifficulty),0,3);
            BotCount=PlayerPrefs.GetInt(Pref+"Opponents",DefaultBotCount);
            int target=PlayerPrefs.GetInt(Pref+"Target",DefaultFfaKillTarget);
            int clock=PlayerPrefs.GetInt(Pref+"Clock",DefaultFfaTimeLimitSeconds);
            if(Array.IndexOf(KillTargetOptions,target)>=0)FfaKillTarget=target;
            if(Array.IndexOf(TimeLimitOptionsSeconds,clock)>=0)FfaTimeLimitSeconds=clock;
            WeaponMode=PlayerPrefs.GetInt(Pref+"Equipment",0)==1 ? WeaponProgressionMode.FullArsenalUnlocked : DefaultWeaponMode;
            GameMode=(GameModeType)Mathf.Clamp(PlayerPrefs.GetInt(Pref+"Mode",0),0,2);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetDefaults()
        {
            InRange = false;
            s_BotCount = DefaultBotCount;
            s_Difficulty = DefaultDifficulty;
            s_WeaponMode = DefaultWeaponMode;
            s_GameMode = DefaultGameMode;
            s_FfaKillTarget = DefaultFfaKillTarget;
            s_FfaTimeLimitSeconds = DefaultFfaTimeLimitSeconds;
            s_RespawnSeconds = DefaultRespawnSeconds;
            s_PlayerSpawnInvulnSeconds = DefaultPlayerSpawnInvulnSeconds;
            s_BotSpawnInvulnSeconds = DefaultBotSpawnInvulnSeconds;
            OnMatchSettingsChanged = null;
        }
    }
}

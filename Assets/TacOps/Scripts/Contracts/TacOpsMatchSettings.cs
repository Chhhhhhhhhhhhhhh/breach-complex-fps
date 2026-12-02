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
        public const int MinBotCount = 4;
        public const int MaxBotCount = 16;
#if UNITY_WEBGL && !UNITY_EDITOR
        public const int DefaultBotCount = 6;
#else
        public const int DefaultBotCount = 10;
#endif
        public const BotDifficulty DefaultDifficulty = BotDifficulty.Veteran;
        public const WeaponProgressionMode DefaultWeaponMode = WeaponProgressionMode.EconomyBuy;
        public const float DefaultRespawnSeconds = 3.0f;
        public const float DefaultPlayerSpawnInvulnSeconds = 3.0f;
        public const float DefaultBotSpawnInvulnSeconds = 2.5f;

        private static int s_BotCount = DefaultBotCount;
        private static BotDifficulty s_Difficulty = DefaultDifficulty;
        private static WeaponProgressionMode s_WeaponMode = DefaultWeaponMode;
        private static float s_RespawnSeconds = DefaultRespawnSeconds;
        private static float s_PlayerSpawnInvulnSeconds = DefaultPlayerSpawnInvulnSeconds;
        private static float s_BotSpawnInvulnSeconds = DefaultBotSpawnInvulnSeconds;

        public static event Action OnMatchSettingsChanged;

        public static int BotCount
        {
            get => s_BotCount;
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
            get => s_WeaponMode;
            set
            {
                if (s_WeaponMode != value)
                {
                    s_WeaponMode = value;
                    OnMatchSettingsChanged?.Invoke();
                }
            }
        }

        public static bool IsFullArsenalUnlocked => s_WeaponMode == WeaponProgressionMode.FullArsenalUnlocked;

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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetDefaults()
        {
            s_BotCount = DefaultBotCount;
            s_Difficulty = DefaultDifficulty;
            s_WeaponMode = DefaultWeaponMode;
            s_RespawnSeconds = DefaultRespawnSeconds;
            s_PlayerSpawnInvulnSeconds = DefaultPlayerSpawnInvulnSeconds;
            s_BotSpawnInvulnSeconds = DefaultBotSpawnInvulnSeconds;
            OnMatchSettingsChanged = null;
        }
    }
}

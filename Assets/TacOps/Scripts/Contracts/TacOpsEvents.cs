using System;
using System.Collections.Generic;
using UnityEngine;

namespace TacOps.Contracts
{
    [Serializable]
    public struct EnemyArmorBreakEvent
    {
        public Vector3 WorldPosition;
        public Vector3 HitNormal;
        public bool IsHelmet;
        public bool IsKill;
        public bool FromPlayer;
        public string TargetName;
        public GameObject TargetObject;
    }

    /// <summary>
    /// Typed static event bus decoupling Gunplay, AI, Audio, VFX, GameLoop, and UI.
    /// Always call ResetAll() on clean scene reload or domain reset.
    /// </summary>
    public static class TacOpsEvents
    {
        public static event Action<GameState, GameState> OnGameStateChanged;
        public static event Action<LoadoutSelection> OnLoadoutChanged;
        public static event Action<UserSettingsData> OnSettingsChanged;
        public static event Action<PlayerHudState> OnPlayerHudUpdated;
        public static event Action<WeaponHudState> OnWeaponHudUpdated;
        public static event Action<WeaponId, Vector3, Vector3> OnWeaponFired;
        public static event Action<HitResult> OnHitConfirmed;
        public static event Action<float, Vector3, float> OnPlayerDamaged;
        public static event Action OnPlayerDied;
        public static event Action<PlayerDeathEvent> OnPlayerDeathDetailed;
        public static event Action OnPlayerRespawned;
        public static event Action<KillFeedEntry> OnEnemyKilled;
        public static event Action<int, string> OnScoreAwarded;
        public static event Action<WaveStatus> OnWaveStatusChanged;
        public static event Action<MatchStats> OnMatchStatsUpdated;
        public static event Action OnResupplyCompleted;
        public static event Action<float, Vector3> OnCameraImpulseRequested;
        public static event Action<float, float> OnHitstopRequested;
        public static event Action<Vector3> OnHostileShotFired;
        public static event Action<IReadOnlyList<RadarBlip>> OnRadarBlipsUpdated;
        public static event Action<string, float> OnNotificationBanner;
        public static event Action<FfaHudSnapshot> OnFfaHudChanged;
        public static event Action<ArmorSnapshot> OnArmorChanged;
        public static event Action<bool> OnArmoryOpenChanged;
        public static event Action<EnemyHitVisualEvent> OnEnemyHitVisual;
        public static event Action<EnemyArmorBreakEvent> OnEnemyArmorBroken;
        public static event Action<FfaMatchCompletedEvent> OnFfaMatchCompleted;
        public static event Action<KillhouseClearSnapshot> OnKillhouseClearHudChanged;
        public static event Action<KillhouseClearCompletedEvent> OnKillhouseClearCompleted;
        public static event Action<WeaponId, WeaponAttachmentConfig> OnWeaponAttachmentsChanged;
        public static event Action<Vector3, float, bool> OnAudibleThreatEmitted;
        public static event Action<string> OnModeSplitTriggered;
        public static event Action<WeaponPickupPromptSnapshot> OnWeaponPickupPromptChanged;
        public static event Action<string, float> OnCombatToast;

        public static void RaiseGameStateChanged(GameState previous, GameState next)
            => OnGameStateChanged?.Invoke(previous, next);

        public static void RaiseLoadoutChanged(in LoadoutSelection loadout)
            => OnLoadoutChanged?.Invoke(loadout);

        public static void RaiseSettingsChanged(in UserSettingsData settings)
            => OnSettingsChanged?.Invoke(settings);

        public static void RaisePlayerHudUpdated(in PlayerHudState state)
            => OnPlayerHudUpdated?.Invoke(state);

        public static void RaiseWeaponHudUpdated(in WeaponHudState state)
            => OnWeaponHudUpdated?.Invoke(state);

        public static void RaiseWeaponFired(WeaponId weapon, Vector3 muzzlePosition, Vector3 direction)
            => OnWeaponFired?.Invoke(weapon, muzzlePosition, direction);

        public static void RaiseHitConfirmed(in HitResult result)
            => OnHitConfirmed?.Invoke(result);

        public static void RaisePlayerDamaged(float damage, Vector3 attackerWorldPosition, float remainingHealthNormalized)
            => OnPlayerDamaged?.Invoke(damage, attackerWorldPosition, remainingHealthNormalized);

        public static void RaisePlayerDied()
            => OnPlayerDied?.Invoke();

        public static void RaisePlayerDeathDetailed(in PlayerDeathEvent deathEvent)
            => OnPlayerDeathDetailed?.Invoke(deathEvent);

        public static void RaisePlayerRespawned()
            => OnPlayerRespawned?.Invoke();

        public static void RaiseEnemyKilled(in KillFeedEntry entry)
            => OnEnemyKilled?.Invoke(entry);

        public static void RaiseScoreAwarded(int points, string reasonLabel)
            => OnScoreAwarded?.Invoke(points, reasonLabel);

        public static void RaiseWaveStatusChanged(in WaveStatus status)
            => OnWaveStatusChanged?.Invoke(status);

        public static void RaiseMatchStatsUpdated(in MatchStats stats)
            => OnMatchStatsUpdated?.Invoke(stats);

        public static void RaiseResupplyCompleted()
            => OnResupplyCompleted?.Invoke();

        public static void RaiseCameraImpulseRequested(float traumaStrength, Vector3 worldOrigin)
            => OnCameraImpulseRequested?.Invoke(traumaStrength, worldOrigin);

        public static void RaiseHitstopRequested(float durationSeconds, float fovPunchDegrees)
            => OnHitstopRequested?.Invoke(durationSeconds, fovPunchDegrees);

        public static void RaiseHostileShotFired(Vector3 worldOrigin)
            => OnHostileShotFired?.Invoke(worldOrigin);

        public static void RaiseRadarBlipsUpdated(IReadOnlyList<RadarBlip> blips)
            => OnRadarBlipsUpdated?.Invoke(blips);

        public static void RaiseNotificationBanner(string message, float durationSeconds = 2.5f)
            => OnNotificationBanner?.Invoke(message, durationSeconds);

        public static void RaiseFfaHudChanged(in FfaHudSnapshot snapshot)
            => OnFfaHudChanged?.Invoke(snapshot);

        public static void RaiseArmorChanged(in ArmorSnapshot snapshot)
            => OnArmorChanged?.Invoke(snapshot);

        public static void RaiseArmoryOpenChanged(bool isOpen)
            => OnArmoryOpenChanged?.Invoke(isOpen);

        public static void RaiseEnemyHitVisual(in EnemyHitVisualEvent hitEvent)
            => OnEnemyHitVisual?.Invoke(hitEvent);

        public static void RaiseEnemyArmorBroken(in EnemyArmorBreakEvent breakEvent)
            => OnEnemyArmorBroken?.Invoke(breakEvent);

        public static void RaiseFfaMatchCompleted(in FfaMatchCompletedEvent completedEvent)
            => OnFfaMatchCompleted?.Invoke(completedEvent);

        public static void RaiseKillhouseClearHudChanged(in KillhouseClearSnapshot snapshot)
            => OnKillhouseClearHudChanged?.Invoke(snapshot);

        public static void RaiseKillhouseClearCompleted(in KillhouseClearCompletedEvent completedEvent)
            => OnKillhouseClearCompleted?.Invoke(completedEvent);

        public static void RaiseWeaponAttachmentsChanged(WeaponId weaponId, in WeaponAttachmentConfig config)
            => OnWeaponAttachmentsChanged?.Invoke(weaponId, config);

        public static void RaiseAudibleThreatEmitted(Vector3 worldOrigin, float audibleRadius, bool isPlayerSource)
            => OnAudibleThreatEmitted?.Invoke(worldOrigin, audibleRadius, isPlayerSource);

        public static void RaiseModeSplitTriggered(string splitLabel)
            => OnModeSplitTriggered?.Invoke(splitLabel);

        public static void RaiseWeaponPickupPromptChanged(in WeaponPickupPromptSnapshot snapshot)
            => OnWeaponPickupPromptChanged?.Invoke(snapshot);

        public static void RaiseCombatToast(string message, float durationSeconds = 1.8f)
            => OnCombatToast?.Invoke(message, durationSeconds);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetAll()
        {
            OnGameStateChanged = null;
            OnLoadoutChanged = null;
            OnSettingsChanged = null;
            OnPlayerHudUpdated = null;
            OnWeaponHudUpdated = null;
            OnWeaponFired = null;
            OnHitConfirmed = null;
            OnPlayerDamaged = null;
            OnPlayerDied = null;
            OnPlayerDeathDetailed = null;
            OnPlayerRespawned = null;
            OnEnemyKilled = null;
            OnScoreAwarded = null;
            OnWaveStatusChanged = null;
            OnMatchStatsUpdated = null;
            OnResupplyCompleted = null;
            OnCameraImpulseRequested = null;
            OnHitstopRequested = null;
            OnHostileShotFired = null;
            OnRadarBlipsUpdated = null;
            OnNotificationBanner = null;
            OnFfaHudChanged = null;
            OnArmorChanged = null;
            OnArmoryOpenChanged = null;
            OnEnemyHitVisual = null;
            OnEnemyArmorBroken = null;
            OnFfaMatchCompleted = null;
            OnKillhouseClearHudChanged = null;
            OnKillhouseClearCompleted = null;
            OnWeaponAttachmentsChanged = null;
            OnAudibleThreatEmitted = null;
            OnModeSplitTriggered = null;
            OnWeaponPickupPromptChanged = null;
            OnCombatToast = null;
        }
    }
}

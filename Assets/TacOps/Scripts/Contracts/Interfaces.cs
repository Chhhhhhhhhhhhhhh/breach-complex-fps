using UnityEngine;

namespace TacOps.Contracts
{
    public interface IDamageable
    {
        bool IsAlive { get; }
        float CurrentHealth { get; }
        float MaxHealth { get; }
        HitResult ApplyDamage(in DamageInfo info);
    }

    public interface IInteractable
    {
        string InteractionPrompt { get; }
        bool CanInteract(GameObject interactor);
        void Interact(GameObject interactor);
    }

    public interface ITacOpsAudio
    {
        void PlayOneShot(SoundEventId id, Vector3 worldPosition, float volumeScale = 1f, float pitchScale = 1f);
        void PlayUI(SoundEventId id, float volumeScale = 1f);
        void PlayWeaponShot(WeaponId weapon, Vector3 worldPosition, bool isPlayer);
        void PlayWeaponShotSuppressed(WeaponId weapon, Vector3 worldPosition, bool isPlayer)
            => PlayWeaponShot(weapon, worldPosition, isPlayer);
        void SetMusicState(MusicState state) { }
        void PlayMusicStinger(MusicState stingerState, float volumeScale = 1f) { }
        void TriggerDuck(float strength = 1f, float duration = 0.25f);
        void SetPaused(bool paused);
        void SetLowHealthFactor(float normalized);
        void SetCombatIntensity(float normalized);
        void ApplySettings(in UserSettingsData settings);
    }

    public interface ITacOpsVfx
    {
        void SpawnMuzzleFlash(Vector3 position, Quaternion rotation, WeaponId weapon, bool isViewmodel);
        void SpawnTracer(Vector3 start, Vector3 end, bool isPlayer);
        void SpawnShellCasing(Vector3 position, Quaternion rotation, Vector3 ejectVelocity);
        void SpawnImpact(Vector3 point, Vector3 normal, SurfaceType surface);
        void SpawnExplosion(Vector3 position, float radius);
    }

    public interface ITacOpsPenetrable
    {
        bool CanPenetrate(WeaponId weapon, float remainingDamage);
        float PenetrationDamageMultiplier { get; }
        float MaxPenetrationThickness { get; }
    }

    public interface ITacOpsGrabbable
    {
        bool CanGrab { get; }
        float MassKg { get; }
        string GrabPromptLabel { get; }
        Rigidbody Body { get; }
        void OnGrabbed(GameObject holder);
        void OnReleased(Vector3 releaseVelocity, bool wasThrown);
    }

    public interface ITacOpsKickable
    {
        void OnKicked(Vector3 kickOrigin, Vector3 kickDirection, float impulse, GameObject kicker);
    }

    public interface IGameLoopController
    {
        GameState CurrentState { get; }
        LoadoutSelection ActiveLoadout { get; }
        UserSettingsData CurrentSettings { get; }
        MatchStats CurrentStats { get; }
        WaveStatus CurrentWave { get; }
        string CurrentMapSceneName { get; }
        GameModeType CurrentGameMode => TacOpsMatchSettings.GameMode;

        void SetLoadout(in LoadoutSelection loadout);
        void SetGameMode(GameModeType mode) => TacOpsMatchSettings.SetGameMode(mode);
        void ApplySettings(in UserSettingsData settings);
        void OpenLoadout();
        void StartMatch();
        void PauseGame();
        void ResumeGame();
        void Redeploy();
        void ReturnToTitle();
        void LoadMap(string sceneName, bool startDirectlyIntoMatch);
        void QuitApplication();
        void NotifyPlayerDied();
        void NotifyAllWavesCleared();
    }

    public interface IArmoryShopController
    {
        bool IsShopOpen { get; }
        int Credits { get; }
        void OpenShop();
        void CloseShop();
        bool TryPurchase(ArmoryItemId itemId, out string feedbackKey);
        int GetItemCost(ArmoryItemId itemId);
        bool IsItemOwned(ArmoryItemId itemId);
        void UnlockFullArsenalLive();
    }

    public interface IRadarTrackable
    {
        int TrackId { get; }
        Vector3 WorldPosition { get; }
        Vector3 WorldForward { get; }
        bool IsActiveOnRadar { get; }
        bool IsHostile { get; }
        bool IsFiringRecently { get; }
        bool IsObjective { get; }
        EnemyRole Role { get; }
    }
}

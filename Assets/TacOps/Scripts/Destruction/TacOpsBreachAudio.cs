using UnityEngine;
using TacOps.Audio;
using TacOps.Contracts;

namespace TacOps.Destruction
{
    /// <summary>
    /// Safe bridge to TacOpsAudioManager.PlayBreachSfx (Phase 9B frozen cross-module audio contract).
    /// Supports all 13 breach keys without throwing if audio manager is absent in isolated test scenes.
    /// </summary>
    public static class TacOpsBreachAudio
    {
        public const string ShotM870         = "ShotM870";
        public const string PumpRack         = "PumpRack";
        public const string ShellInsert      = "ShellInsert";
        public const string WoodBreak        = "WoodBreak";
        public const string DrywallBreak     = "DrywallBreak";
        public const string GlassShatter     = "GlassShatter";
        public const string DoorKick         = "DoorKick";
        public const string PropaneHiss      = "PropaneHiss";
        public const string ExtinguisherHiss = "ExtinguisherHiss";
        public const string MegaExplosion    = "MegaExplosion";
        public const string PlayerKick       = "PlayerKick";
        public const string PropGrab         = "PropGrab";
        public const string PropThrow        = "PropThrow";

        public static void Play(string sfxKey, Vector3 worldPos, float volumeScale = 1f)
        {
            if (string.IsNullOrEmpty(sfxKey) || volumeScale <= 0.0001f)
            {
                return;
            }

            if (TacOpsServices.Audio is TacOpsAudioManager audioMgr)
            {
                audioMgr.PlayBreachSfx(sfxKey, worldPos, volumeScale);
                return;
            }

            // Graceful fallback to standard SoundEventId if a mock ITacOpsAudio service is registered
            ITacOpsAudio audio = TacOpsServices.Audio;
            if (audio == null)
            {
                return;
            }

            SoundEventId fallback = MapFallbackEvent(sfxKey);
            if (fallback != SoundEventId.None)
            {
                audio.PlayOneShot(fallback, worldPos, volumeScale, 1f);
            }
        }

        private static SoundEventId MapFallbackEvent(string sfxKey)
        {
            switch (sfxKey)
            {
                case ShotM870:         return SoundEventId.ShotM870;
                case PumpRack:         return SoundEventId.ShotgunPump;
                case ShellInsert:      return SoundEventId.ShotgunShellInsert;
                case WoodBreak:        return SoundEventId.WallWoodSplinter;
                case DrywallBreak:     return SoundEventId.WallDrywallBreak;
                case GlassShatter:     return SoundEventId.GlassShatter;
                case DoorKick:         return SoundEventId.DoorKickBreach;
                case PropaneHiss:      return SoundEventId.PropaneHissJet;
                case ExtinguisherHiss: return SoundEventId.ExtinguisherSpray;
                case MegaExplosion:    return SoundEventId.ExplosionBarrel;
                case PlayerKick:       return SoundEventId.KickHit;
                case PropGrab:         return SoundEventId.PropGrab;
                case PropThrow:        return SoundEventId.PropThrow;
                default:               return SoundEventId.None;
            }
        }
    }
}

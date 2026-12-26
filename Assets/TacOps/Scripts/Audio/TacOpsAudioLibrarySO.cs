using System;
using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Audio
{
    public enum AudioBusGroup
    {
        SFX = 0,
        Feedback = 1,
        UI = 2,
        Ambience = 3,
        Music = 4
    }

    [Serializable]
    public sealed class SoundEventEntry
    {
        public SoundEventId EventId = SoundEventId.None;
        public AudioClip[] Clips = Array.Empty<AudioClip>();
        public AudioBusGroup Bus = AudioBusGroup.SFX;

        [Range(0f, 1.5f)] public float Volume = 1f;
        [Range(0.5f, 1.5f)] public float PitchMin = 0.97f;
        [Range(0.5f, 1.5f)] public float PitchMax = 1.03f;
        [Range(0f, 1f)] public float SpatialBlend = 1f;
        [Min(0.1f)] public float MinDistance = 1.5f;
        [Min(1f)] public float MaxDistance = 60f;
        [Range(0, 256)] public int Priority = 64;

        [Header("Sidechain Ducking")]
        [Range(0f, 1f)] public float DuckStrength = 0f;
        [Min(0f)] public float DuckDuration = 0.22f;

        [NonSerialized] private int _lastClipIndex = -1;

        public bool HasClips
        {
            get
            {
                if (Clips == null || Clips.Length == 0)
                {
                    return false;
                }

                for (int i = 0; i < Clips.Length; i++)
                {
                    if (Clips[i] != null)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public AudioClip PickClip(out float pitch)
        {
            float lo = Mathf.Min(PitchMin, PitchMax);
            float hi = Mathf.Max(PitchMin, PitchMax);
            pitch = Mathf.Approximately(lo, hi) ? lo : UnityEngine.Random.Range(lo, hi);

            if (Clips == null || Clips.Length == 0)
            {
                return null;
            }

            if (Clips.Length == 1)
            {
                return Clips[0];
            }

            int idx = UnityEngine.Random.Range(0, Clips.Length);
            if (idx == _lastClipIndex)
            {
                idx = (idx + 1 + UnityEngine.Random.Range(0, Clips.Length - 1)) % Clips.Length;
            }

            // Skip null slots gracefully if an asset wasn't populated yet
            for (int attempt = 0; attempt < Clips.Length; attempt++)
            {
                int candidate = (idx + attempt) % Clips.Length;
                if (Clips[candidate] != null)
                {
                    _lastClipIndex = candidate;
                    return Clips[candidate];
                }
            }

            return null;
        }
    }

    [Serializable]
    public sealed class SurfaceImpactEntry
    {
        public SurfaceType Surface = SurfaceType.Concrete;
        public AudioClip[] Clips = Array.Empty<AudioClip>();
        [Range(0f, 1.5f)] public float Volume = 0.72f;
        [Range(0.5f, 1.5f)] public float PitchMin = 0.92f;
        [Range(0.5f, 1.5f)] public float PitchMax = 1.08f;
        [Min(0.1f)] public float MinDistance = 1.5f;
        [Min(1f)] public float MaxDistance = 42f;

        [NonSerialized] private int _lastClipIndex = -1;

        public bool HasClips
        {
            get
            {
                if (Clips == null || Clips.Length == 0)
                {
                    return false;
                }

                for (int i = 0; i < Clips.Length; i++)
                {
                    if (Clips[i] != null)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public AudioClip PickClip(out float pitch)
        {
            float lo = Mathf.Min(PitchMin, PitchMax);
            float hi = Mathf.Max(PitchMin, PitchMax);
            pitch = Mathf.Approximately(lo, hi) ? lo : UnityEngine.Random.Range(lo, hi);

            if (Clips == null || Clips.Length == 0)
            {
                return null;
            }

            if (Clips.Length == 1)
            {
                return Clips[0];
            }

            int idx = UnityEngine.Random.Range(0, Clips.Length);
            if (idx == _lastClipIndex)
            {
                idx = (idx + 1) % Clips.Length;
            }

            for (int attempt = 0; attempt < Clips.Length; attempt++)
            {
                int candidate = (idx + attempt) % Clips.Length;
                if (Clips[candidate] != null)
                {
                    _lastClipIndex = candidate;
                    return Clips[candidate];
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Per-weapon keyed audio bank supporting the full 8-gun arsenal (VX4, PDW7, B12, P45, KR76, MG55, SR7, HC50)
    /// and any future weapons via string code lookup.
    /// </summary>
    [Serializable]
    public sealed class WeaponAudioBankEntry
    {
        public string WeaponCode = string.Empty;

        [Header("Weapon Audio Clips")]
        public AudioClip[] FireClips = Array.Empty<AudioClip>();
        public AudioClip[] FireTailClips = Array.Empty<AudioClip>();
        public AudioClip[] ReloadMagOutClips = Array.Empty<AudioClip>();
        public AudioClip[] ReloadMagInClips = Array.Empty<AudioClip>();
        public AudioClip[] ReloadBoltClips = Array.Empty<AudioClip>();
        public AudioClip[] EquipClips = Array.Empty<AudioClip>();

        [Header("Mix, Spatial & Dynamics Profile")]
        [Range(0f, 1.5f)] public float FireVolume = 1.0f;
        [Range(0f, 1.2f)] public float FireTailVolume = 0.56f;
        [Range(0.2f, 1.2f)] public float EnemyFireVolumeScale = 0.86f;
        [Range(0f, 1.5f)] public float ReloadVolume = 0.88f;
        [Range(0f, 1.5f)] public float EquipVolume = 0.84f;
        [Range(0.5f, 1.5f)] public float PitchMin = 0.96f;
        [Range(0.5f, 1.5f)] public float PitchMax = 1.04f;
        [Range(0f, 1f)] public float PlayerSpatialBlend = 0.12f;
        [Range(0f, 1f)] public float EnemySpatialBlend = 1.0f;
        [Min(0.5f)] public float MinDistance = 2.0f;
        [Min(5f)] public float MaxDistance = 95f;
        [Range(0, 256)] public int Priority = 6;

        [Header("Sidechain Ducking & Foley")]
        [Range(0f, 1f)] public float DuckStrength = 0.55f;
        [Min(0f)] public float DuckDuration = 0.24f;
        [Range(0f, 1f)] public float CombatHeatDelta = 0.16f;
        [Range(0.15f, 0.75f)] public float ShellCasingDelay = 0.32f;
        public bool EmitShellCasingEcho = true;

        [NonSerialized] private int _lastFireIdx = -1;
        [NonSerialized] private int _lastTailIdx = -1;
        [NonSerialized] private int _lastMagOutIdx = -1;
        [NonSerialized] private int _lastMagInIdx = -1;
        [NonSerialized] private int _lastBoltIdx = -1;
        [NonSerialized] private int _lastEquipIdx = -1;

        public bool HasFireClips => HasAnyNonNull(FireClips);
        public bool HasFireTailClips => HasAnyNonNull(FireTailClips);

        public AudioClip PickFireClip(out float pitch)
            => PickFromArray(FireClips, ref _lastFireIdx, PitchMin, PitchMax, out pitch);

        public AudioClip PickFireTailClip(out float pitch)
            => PickFromArray(FireTailClips, ref _lastTailIdx, Mathf.Max(0.92f, PitchMin), Mathf.Min(1.06f, PitchMax), out pitch);

        public AudioClip PickReloadMagOutClip(out float pitch)
            => PickFromArray(ReloadMagOutClips, ref _lastMagOutIdx, 0.97f, 1.03f, out pitch);

        public AudioClip PickReloadMagInClip(out float pitch)
            => PickFromArray(ReloadMagInClips, ref _lastMagInIdx, 0.97f, 1.03f, out pitch);

        public AudioClip PickReloadBoltClip(out float pitch)
            => PickFromArray(ReloadBoltClips, ref _lastBoltIdx, 0.97f, 1.03f, out pitch);

        public AudioClip PickEquipClip(out float pitch)
            => PickFromArray(EquipClips, ref _lastEquipIdx, 0.97f, 1.03f, out pitch);

        private static bool HasAnyNonNull(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                {
                    return true;
                }
            }

            return false;
        }

        private static AudioClip PickFromArray(AudioClip[] clips, ref int lastIndex, float pitchMin, float pitchMax, out float pitch)
        {
            float lo = Mathf.Min(pitchMin, pitchMax);
            float hi = Mathf.Max(pitchMin, pitchMax);
            pitch = Mathf.Approximately(lo, hi) ? lo : UnityEngine.Random.Range(lo, hi);

            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            if (clips.Length == 1)
            {
                return clips[0];
            }

            int idx = UnityEngine.Random.Range(0, clips.Length);
            if (idx == lastIndex)
            {
                idx = (idx + 1 + UnityEngine.Random.Range(0, clips.Length - 1)) % clips.Length;
            }

            for (int attempt = 0; attempt < clips.Length; attempt++)
            {
                int candidate = (idx + attempt) % clips.Length;
                if (clips[candidate] != null)
                {
                    lastIndex = candidate;
                    return clips[candidate];
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Data-driven sound bank mapping every SoundEventId, SurfaceType impact, extra foley bank,
    /// and seamless ambience/music loop for OPERATION: IRON KILLHOUSE.
    /// All AudioClip references are serialized directly into the ScriptableObject asset.
    /// </summary>
    [CreateAssetMenu(fileName = "TacOpsAudioLibrary", menuName = "TacOps/Audio Library")]
    public sealed class TacOpsAudioLibrarySO : ScriptableObject
    {
        [Header("Primary Sound Events (All SoundEventId Enum Entries)")]
        public SoundEventEntry[] Events = Array.Empty<SoundEventEntry>();

        [Header("Surface Bullet Impacts")]
        public SurfaceImpactEntry[] SurfaceImpacts = Array.Empty<SurfaceImpactEntry>();

        [Header("Specialized Foley & Feedback Banks")]
        public SoundEventEntry ReloadSlideRelease = new SoundEventEntry
        {
            EventId = SoundEventId.ReloadBoltRack,
            Bus = AudioBusGroup.SFX,
            Volume = 0.82f,
            PitchMin = 0.97f,
            PitchMax = 1.03f,
            SpatialBlend = 0.15f,
            MinDistance = 1f,
            MaxDistance = 18f,
            Priority = 56
        };

        public SoundEventEntry HitmarkerArmorVisor = new SoundEventEntry
        {
            EventId = SoundEventId.HitmarkerHeadshot,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.95f,
            PitchMin = 0.97f,
            PitchMax = 1.03f,
            SpatialBlend = 0f,
            Priority = 6
        };

        public SoundEventEntry ShellCasing = new SoundEventEntry
        {
            EventId = SoundEventId.None,
            Bus = AudioBusGroup.SFX,
            Volume = 0.24f,
            PitchMin = 0.84f,
            PitchMax = 0.98f,
            SpatialBlend = 0.85f,
            MinDistance = 0.8f,
            MaxDistance = 14f,
            Priority = 112
        };

        [Header("Seamless Stereo Loops")]
        public AudioClip AmbienceLoop;
        [Range(0f, 1f)] public float AmbienceBaseVolume = 0.55f;

        public AudioClip CombatMusicLoop;
        [Range(0f, 1f)] public float CombatMusicBaseVolume = 0.66f;

        public AudioClip TensionMusicLoop;
        [Range(0f, 1f)] public float TensionMusicBaseVolume = 0.62f;

        public AudioClip HeartbeatLoop;
        [Range(0f, 1f)] public float HeartbeatBaseVolume = 0.68f;

        [Header("Expanded 8-Gun Arsenal Weapon Audio Banks")]
        public WeaponAudioBankEntry[] WeaponBanks = Array.Empty<WeaponAudioBankEntry>();

        [Header("V10 Impact, Kill-Confirm, Multi-Kill, Low-Ammo & Slide Banks")]
        public SoundEventEntry HitBodyV10 = new SoundEventEntry
        {
            EventId = SoundEventId.HitmarkerBody,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.76f,
            PitchMin = 0.98f,
            PitchMax = 1.02f,
            SpatialBlend = 0f,
            Priority = 2
        };

        public SoundEventEntry HitArmorV10 = new SoundEventEntry
        {
            EventId = SoundEventId.HitmarkerBody,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.78f,
            PitchMin = 0.98f,
            PitchMax = 1.02f,
            SpatialBlend = 0f,
            Priority = 2
        };

        public SoundEventEntry HitHeadshotV10 = new SoundEventEntry
        {
            EventId = SoundEventId.HitmarkerHeadshot,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.80f,
            PitchMin = 0.98f,
            PitchMax = 1.02f,
            SpatialBlend = 0f,
            Priority = 1
        };

        public SoundEventEntry ArmorBreakV10 = new SoundEventEntry
        {
            EventId = SoundEventId.HitmarkerHeadshot,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.82f,
            PitchMin = 0.97f,
            PitchMax = 1.03f,
            SpatialBlend = 0f,
            Priority = 1,
            DuckStrength = 0.24f,
            DuckDuration = 0.16f
        };

        public SoundEventEntry KillConfirmV10 = new SoundEventEntry
        {
            EventId = SoundEventId.KillConfirm,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.80f,
            PitchMin = 0.99f,
            PitchMax = 1.01f,
            SpatialBlend = 0f,
            Priority = 1,
            DuckStrength = 0.28f,
            DuckDuration = 0.18f
        };

        public SoundEventEntry KillHeadshotV10 = new SoundEventEntry
        {
            EventId = SoundEventId.KillConfirm,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.82f,
            PitchMin = 0.99f,
            PitchMax = 1.01f,
            SpatialBlend = 0f,
            Priority = 1,
            DuckStrength = 0.34f,
            DuckDuration = 0.22f
        };

        public SoundEventEntry MultiKillChimeV10 = new SoundEventEntry
        {
            EventId = SoundEventId.KillConfirm,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.68f,
            PitchMin = 1.0f,
            PitchMax = 1.0f,
            SpatialBlend = 0f,
            Priority = 1
        };

        public SoundEventEntry LowAmmoTickV10 = new SoundEventEntry
        {
            EventId = SoundEventId.None,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.56f,
            PitchMin = 0.96f,
            PitchMax = 1.00f,
            SpatialBlend = 0f,
            Priority = 6
        };

        public SoundEventEntry SlideBoostV10 = new SoundEventEntry
        {
            EventId = SoundEventId.Slide,
            Bus = AudioBusGroup.SFX,
            Volume = 0.78f,
            PitchMin = 0.96f,
            PitchMax = 1.04f,
            SpatialBlend = 0.22f,
            MinDistance = 1.5f,
            MaxDistance = 24f,
            Priority = 10
        };

        public AudioClip WeaponThumpSubV10;

        [Header("V13 Spatial Acoustics & Tactical Foley Banks")]
        public SoundEventEntry VaultMantleV13 = new SoundEventEntry
        {
            EventId = SoundEventId.None,
            Bus = AudioBusGroup.SFX,
            Volume = 0.78f,
            PitchMin = 0.96f,
            PitchMax = 1.04f,
            SpatialBlend = 0.25f,
            MinDistance = 1.5f,
            MaxDistance = 22f,
            Priority = 12
        };

        public SoundEventEntry WeaponInspectV13 = new SoundEventEntry
        {
            EventId = SoundEventId.None,
            Bus = AudioBusGroup.SFX,
            Volume = 0.48f,
            PitchMin = 0.94f,
            PitchMax = 1.00f,
            SpatialBlend = 0.14f,
            MinDistance = 1.0f,
            MaxDistance = 12f,
            Priority = 36
        };

        public SoundEventEntry PlayerHelmetAbsorbV13 = new SoundEventEntry
        {
            EventId = SoundEventId.None,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.76f,
            PitchMin = 0.96f,
            PitchMax = 1.04f,
            SpatialBlend = 0f,
            Priority = 1,
            DuckStrength = 0.26f,
            DuckDuration = 0.18f
        };

        public SoundEventEntry PlayerBodyArmorHitV13 = new SoundEventEntry
        {
            EventId = SoundEventId.None,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.74f,
            PitchMin = 0.95f,
            PitchMax = 1.05f,
            SpatialBlend = 0f,
            Priority = 2,
            DuckStrength = 0.16f,
            DuckDuration = 0.12f
        };

        public SoundEventEntry DistantRifleCrackV13 = new SoundEventEntry
        {
            EventId = SoundEventId.None,
            Bus = AudioBusGroup.SFX,
            Volume = 0.66f,
            PitchMin = 0.94f,
            PitchMax = 1.06f,
            SpatialBlend = 0.92f,
            MinDistance = 28f,
            MaxDistance = 160f,
            Priority = 54
        };

        public SoundEventEntry DistantHeavyBoomV13 = new SoundEventEntry
        {
            EventId = SoundEventId.None,
            Bus = AudioBusGroup.SFX,
            Volume = 0.76f,
            PitchMin = 0.93f,
            PitchMax = 1.05f,
            SpatialBlend = 0.92f,
            MinDistance = 34f,
            MaxDistance = 195f,
            Priority = 44
        };

        public SoundEventEntry IndoorTailSlapV13 = new SoundEventEntry
        {
            EventId = SoundEventId.None,
            Bus = AudioBusGroup.SFX,
            Volume = 0.52f,
            PitchMin = 0.95f,
            PitchMax = 1.05f,
            SpatialBlend = 0.24f,
            MinDistance = 2.0f,
            MaxDistance = 45f,
            Priority = 14
        };

        [Header("Tactical Menu BGM, Stingers, Suppressed Shots & Mode SFX")]
        public AudioClip MenuMusicLoop;
        [Range(0f, 1f)] public float MenuMusicBaseVolume = 0.66f;

        public AudioClip VictoryStingerClip;
        public AudioClip DefeatStingerClip;
        public AudioClip DrawStingerClip;
        [Range(0f, 1f)] public float MusicStingerBaseVolume = 0.66f;

        public SoundEventEntry SuppressedShot = new SoundEventEntry
        {
            EventId = SoundEventId.ShotSuppressed,
            Bus = AudioBusGroup.SFX,
            Volume = 0.78f,
            PitchMin = 0.97f,
            PitchMax = 1.03f,
            SpatialBlend = 0.14f,
            MinDistance = 1.6f,
            MaxDistance = 42f,
            Priority = 8,
            DuckStrength = 0.18f,
            DuckDuration = 0.14f
        };

        public SoundEventEntry HostagePenalty = new SoundEventEntry
        {
            EventId = SoundEventId.HostagePenalty,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.78f,
            PitchMin = 0.99f,
            PitchMax = 1.01f,
            SpatialBlend = 0f,
            MinDistance = 1.0f,
            MaxDistance = 20f,
            Priority = 2,
            DuckStrength = 0.28f,
            DuckDuration = 0.30f
        };

        public SoundEventEntry SplitCheckpoint = new SoundEventEntry
        {
            EventId = SoundEventId.SplitCheckpoint,
            Bus = AudioBusGroup.Feedback,
            Volume = 0.76f,
            PitchMin = 0.99f,
            PitchMax = 1.01f,
            SpatialBlend = 0f,
            MinDistance = 1.0f,
            MaxDistance = 20f,
            Priority = 4,
            DuckStrength = 0.12f,
            DuckDuration = 0.18f
        };

        [NonSerialized] private Dictionary<SoundEventId, SoundEventEntry> _eventLookup;
        [NonSerialized] private Dictionary<SurfaceType, SurfaceImpactEntry> _surfaceLookup;
        [NonSerialized] private Dictionary<string, WeaponAudioBankEntry> _weaponBankLookup;
        [NonSerialized] private bool _lookupBuilt;

        private void OnEnable()
        {
            _lookupBuilt = false;
        }

        private void OnValidate()
        {
            _lookupBuilt = false;
        }

        public void InvalidateCache()
        {
            _lookupBuilt = false;
        }

        /// <summary>
        /// Normalizes weapon code strings (case-insensitive, hyphen/space-tolerant) and maps legacy IDs
        /// to canonical 8-gun arsenal codes: VX4, PDW7, B12, P45, KR76, MG55, SR7, HC50.
        /// </summary>
        public static string NormalizeWeaponCode(string rawCode)
        {
            if (string.IsNullOrEmpty(rawCode))
            {
                return string.Empty;
            }

            // Fast zero-allocation exact path for canonical hot-path keys
            if (string.Equals(rawCode, "VX4", StringComparison.Ordinal)) return "VX4";
            if (string.Equals(rawCode, "PDW7", StringComparison.Ordinal)) return "PDW7";
            if (string.Equals(rawCode, "B12", StringComparison.Ordinal)) return "B12";
            if (string.Equals(rawCode, "P45", StringComparison.Ordinal)) return "P45";
            if (string.Equals(rawCode, "KR76", StringComparison.Ordinal)) return "KR76";
            if (string.Equals(rawCode, "MG55", StringComparison.Ordinal)) return "MG55";
            if (string.Equals(rawCode, "SR7", StringComparison.Ordinal)) return "SR7";
            if (string.Equals(rawCode, "HC50", StringComparison.Ordinal)) return "HC50";

            // Strip hyphens, underscores, and whitespace, then uppercase
            char[] buf = new char[rawCode.Length];
            int len = 0;
            for (int i = 0; i < rawCode.Length; i++)
            {
                char c = rawCode[i];
                if (c == '-' || c == '_' || char.IsWhiteSpace(c))
                {
                    continue;
                }
                buf[len++] = char.ToUpperInvariant(c);
            }

            if (len == 0)
            {
                return string.Empty;
            }

            string clean = new string(buf, 0, len);
            switch (clean)
            {
                case "VX4":
                case "M4A1":
                case "M4":
                    return "VX4";
                case "PDW7":
                case "MP7":
                    return "PDW7";
                case "B12":
                case "M870":
                    return "B12";
                case "P45":
                case "M1911":
                    return "P45";
                case "KR76":
                    return "KR76";
                case "MG55":
                    return "MG55";
                case "SR7":
                    return "SR7";
                case "HC50":
                    return "HC50";
                default:
                    return clean;
            }
        }

        public void RebuildLookup()
        {
            if (_eventLookup == null)
            {
                _eventLookup = new Dictionary<SoundEventId, SoundEventEntry>(48);
            }
            else
            {
                _eventLookup.Clear();
            }

            if (Events != null)
            {
                for (int i = 0; i < Events.Length; i++)
                {
                    SoundEventEntry e = Events[i];
                    if (e != null && e.EventId != SoundEventId.None)
                    {
                        _eventLookup[e.EventId] = e;
                    }
                }
            }

            // Ensure newly added Wave 0/1 event entries are always reachable via TryGetEvent even
            // when populated through the typed inspector fields rather than Events[].
            if (!_eventLookup.ContainsKey(SoundEventId.ShotSuppressed) && SuppressedShot != null && SuppressedShot.HasClips)
            {
                SuppressedShot.EventId = SoundEventId.ShotSuppressed;
                _eventLookup[SoundEventId.ShotSuppressed] = SuppressedShot;
            }
            if (!_eventLookup.ContainsKey(SoundEventId.HostagePenalty) && HostagePenalty != null && HostagePenalty.HasClips)
            {
                HostagePenalty.EventId = SoundEventId.HostagePenalty;
                _eventLookup[SoundEventId.HostagePenalty] = HostagePenalty;
            }
            if (!_eventLookup.ContainsKey(SoundEventId.SplitCheckpoint) && SplitCheckpoint != null && SplitCheckpoint.HasClips)
            {
                SplitCheckpoint.EventId = SoundEventId.SplitCheckpoint;
                _eventLookup[SoundEventId.SplitCheckpoint] = SplitCheckpoint;
            }
            if (!_eventLookup.ContainsKey(SoundEventId.DrawSting) && DrawStingerClip != null)
            {
                _eventLookup[SoundEventId.DrawSting] = new SoundEventEntry
                {
                    EventId = SoundEventId.DrawSting,
                    Clips = new[] { DrawStingerClip },
                    Bus = AudioBusGroup.Music,
                    Volume = MusicStingerBaseVolume,
                    PitchMin = 1f,
                    PitchMax = 1f,
                    SpatialBlend = 0f,
                    Priority = 10,
                    DuckStrength = 0.45f,
                    DuckDuration = 0.65f
                };
            }

            if (_surfaceLookup == null)
            {
                _surfaceLookup = new Dictionary<SurfaceType, SurfaceImpactEntry>(8);
            }
            else
            {
                _surfaceLookup.Clear();
            }

            if (SurfaceImpacts != null)
            {
                for (int i = 0; i < SurfaceImpacts.Length; i++)
                {
                    SurfaceImpactEntry s = SurfaceImpacts[i];
                    if (s != null)
                    {
                        _surfaceLookup[s.Surface] = s;
                    }
                }
            }

            if (_weaponBankLookup == null)
            {
                _weaponBankLookup = new Dictionary<string, WeaponAudioBankEntry>(12, StringComparer.OrdinalIgnoreCase);
            }
            else
            {
                _weaponBankLookup.Clear();
            }

            if (WeaponBanks != null)
            {
                for (int i = 0; i < WeaponBanks.Length; i++)
                {
                    WeaponAudioBankEntry bank = WeaponBanks[i];
                    if (bank != null && !string.IsNullOrEmpty(bank.WeaponCode))
                    {
                        string key = NormalizeWeaponCode(bank.WeaponCode);
                        if (!string.IsNullOrEmpty(key))
                        {
                            _weaponBankLookup[key] = bank;
                        }
                    }
                }
            }

            _lookupBuilt = true;
        }

        public bool TryGetWeaponBank(string weaponCode, out WeaponAudioBankEntry bank)
        {
            bank = null;
            string normalized = NormalizeWeaponCode(weaponCode);
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }

            if (!_lookupBuilt)
            {
                RebuildLookup();
            }

            return _weaponBankLookup != null && _weaponBankLookup.TryGetValue(normalized, out bank) && bank != null;
        }

        public bool TryGetEvent(SoundEventId id, out SoundEventEntry entry)
        {
            if (id == SoundEventId.None)
            {
                entry = null;
                return false;
            }

            if (!_lookupBuilt)
            {
                RebuildLookup();
            }

            return _eventLookup.TryGetValue(id, out entry) && entry != null;
        }

        public bool TryGetSurfaceImpact(SurfaceType surface, out SurfaceImpactEntry entry)
        {
            if (!_lookupBuilt)
            {
                RebuildLookup();
            }

            if (_surfaceLookup.TryGetValue(surface, out entry) && entry != null && entry.Clips != null && entry.Clips.Length > 0)
            {
                return true;
            }

            // Fallback to Concrete if a surface bank was not populated
            if (surface != SurfaceType.Concrete && _surfaceLookup.TryGetValue(SurfaceType.Concrete, out entry) && entry != null)
            {
                return entry.Clips != null && entry.Clips.Length > 0;
            }

            entry = null;
            return false;
        }
    }
}

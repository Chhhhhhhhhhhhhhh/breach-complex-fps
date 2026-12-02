using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using TacOps.Audio;

namespace TacOps.Editor
{
    /// <summary>
    /// Editor auto-binder for the Expanded 8-Gun Arsenal audio banks.
    /// Configures import settings for all 32 new weapon WAVs (PC + WebGL overrides) and binds all 8 weapon banks
    /// (VX4, PDW7, B12, P45, KR76, MG55, SR7, HC50) directly into Assets/TacOps/Audio/TacOpsAudioLibrary.asset.
    /// Safe to invoke via MenuItem, C# integration scripts, or Unity batchmode:
    ///   -executeMethod TacOps.Editor.TacOpsAudioArsenalBinder.BindAllArsenalAudio
    /// </summary>
    public static class TacOpsAudioArsenalBinder
    {
        public const string DefaultAudioLibraryPath = "Assets/TacOps/Audio/TacOpsAudioLibrary.asset";
        private const string WeaponsAudioRoot = "Assets/TacOps/Audio/Weapons";
        private const string BreachAudioRoot = "Assets/TacOps/Audio/SFX/Breach";
        private const string WebGLPlatformName = "WebGL";

        private sealed class BankSpec
        {
            public string WeaponCode;
            public string[] FirePaths;
            public string[] FireTailPaths;
            public string[] MagOutPaths;
            public string[] MagInPaths;
            public string[] BoltPaths;
            public string[] EquipPaths;
            public float FireVolume = 1.0f;
            public float FireTailVolume = 0.56f;
            public float EnemyFireVolumeScale = 0.86f;
            public float ReloadVolume = 0.88f;
            public float EquipVolume = 0.84f;
            public float PitchMin = 0.96f;
            public float PitchMax = 1.04f;
            public float PlayerSpatialBlend = 0.12f;
            public float EnemySpatialBlend = 1.0f;
            public float MinDistance = 2.0f;
            public float MaxDistance = 95f;
            public int Priority = 6;
            public float DuckStrength = 0.55f;
            public float DuckDuration = 0.24f;
            public float CombatHeatDelta = 0.16f;
            public float ShellCasingDelay = 0.32f;
            public bool EmitShellCasingEcho = true;
        }

        private static readonly string[] NewWeaponCodes = { "KR76", "MG55", "SR7", "HC50" };

        private static readonly BankSpec[] ArsenalBankSpecs =
        {
            new BankSpec
            {
                WeaponCode = "VX4",
                FirePaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Shot_M4A1_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Shot_M4A1_02.wav",
                    $"{WeaponsAudioRoot}/SFX_Shot_M4A1_03.wav",
                    $"{WeaponsAudioRoot}/SFX_Shot_M4A1_04.wav"
                },
                FireTailPaths = Array.Empty<string>(),
                MagOutPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Reload_MagOut_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Reload_MagOut_02.wav"
                },
                MagInPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Reload_MagIn_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Reload_MagIn_02.wav"
                },
                BoltPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Reload_BoltRack_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Reload_BoltRack_02.wav"
                },
                EquipPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Weapon_Equip_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Weapon_Equip_02.wav"
                },
                FireVolume = 0.96f,
                FireTailVolume = 0f,
                EnemyFireVolumeScale = 0.86f,
                ReloadVolume = 0.86f,
                EquipVolume = 0.84f,
                PitchMin = 0.97f,
                PitchMax = 1.03f,
                PlayerSpatialBlend = 0.12f,
                MinDistance = 2.0f,
                MaxDistance = 88f,
                Priority = 6,
                DuckStrength = 0.55f,
                DuckDuration = 0.24f,
                CombatHeatDelta = 0.16f,
                ShellCasingDelay = 0.31f,
                EmitShellCasingEcho = true
            },
            new BankSpec
            {
                WeaponCode = "PDW7",
                FirePaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Shot_MP7_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Shot_MP7_02.wav",
                    $"{WeaponsAudioRoot}/SFX_Shot_MP7_03.wav",
                    $"{WeaponsAudioRoot}/SFX_Shot_MP7_04.wav"
                },
                FireTailPaths = Array.Empty<string>(),
                MagOutPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Reload_MagOut_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Reload_MagOut_02.wav"
                },
                MagInPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Reload_MagIn_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Reload_MagIn_02.wav"
                },
                BoltPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Reload_BoltRack_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Reload_BoltRack_02.wav"
                },
                EquipPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Weapon_Equip_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Weapon_Equip_02.wav"
                },
                FireVolume = 0.90f,
                FireTailVolume = 0f,
                EnemyFireVolumeScale = 0.84f,
                ReloadVolume = 0.84f,
                EquipVolume = 0.82f,
                PitchMin = 0.97f,
                PitchMax = 1.04f,
                PlayerSpatialBlend = 0.12f,
                MinDistance = 2.0f,
                MaxDistance = 62f,
                Priority = 8,
                DuckStrength = 0.35f,
                DuckDuration = 0.16f,
                CombatHeatDelta = 0.13f,
                ShellCasingDelay = 0.28f,
                EmitShellCasingEcho = true
            },
            new BankSpec
            {
                WeaponCode = "B12",
                FirePaths = new[]
                {
                    $"{BreachAudioRoot}/SFX_Breach_ShotM870_01.wav",
                    $"{BreachAudioRoot}/SFX_Breach_ShotM870_02.wav",
                    $"{BreachAudioRoot}/SFX_Breach_ShotM870_03.wav"
                },
                FireTailPaths = Array.Empty<string>(),
                MagOutPaths = new[]
                {
                    $"{BreachAudioRoot}/SFX_Breach_ShellInsert_01.wav",
                    $"{BreachAudioRoot}/SFX_Breach_ShellInsert_02.wav"
                },
                MagInPaths = new[]
                {
                    $"{BreachAudioRoot}/SFX_Breach_ShellInsert_01.wav",
                    $"{BreachAudioRoot}/SFX_Breach_ShellInsert_02.wav"
                },
                BoltPaths = new[]
                {
                    $"{BreachAudioRoot}/SFX_Breach_PumpRack_01.wav",
                    $"{BreachAudioRoot}/SFX_Breach_PumpRack_02.wav"
                },
                EquipPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Weapon_Equip_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Weapon_Equip_02.wav"
                },
                FireVolume = 1.12f,
                FireTailVolume = 0f,
                EnemyFireVolumeScale = 0.90f,
                ReloadVolume = 0.90f,
                EquipVolume = 0.84f,
                PitchMin = 0.97f,
                PitchMax = 1.03f,
                PlayerSpatialBlend = 0.10f,
                MinDistance = 2.5f,
                MaxDistance = 98f,
                Priority = 2,
                DuckStrength = 0.82f,
                DuckDuration = 0.34f,
                CombatHeatDelta = 0.22f,
                ShellCasingDelay = 0.38f,
                EmitShellCasingEcho = false
            },
            new BankSpec
            {
                WeaponCode = "P45",
                FirePaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Shot_M1911_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Shot_M1911_02.wav",
                    $"{WeaponsAudioRoot}/SFX_Shot_M1911_03.wav",
                    $"{WeaponsAudioRoot}/SFX_Shot_M1911_04.wav"
                },
                FireTailPaths = Array.Empty<string>(),
                MagOutPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Reload_MagOut_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Reload_MagOut_02.wav"
                },
                MagInPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Reload_MagIn_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Reload_MagIn_02.wav"
                },
                BoltPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Reload_SlideRelease_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Reload_SlideRelease_02.wav"
                },
                EquipPaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_Weapon_Equip_01.wav",
                    $"{WeaponsAudioRoot}/SFX_Weapon_Equip_02.wav"
                },
                FireVolume = 0.92f,
                FireTailVolume = 0f,
                EnemyFireVolumeScale = 0.82f,
                ReloadVolume = 0.86f,
                EquipVolume = 0.82f,
                PitchMin = 0.97f,
                PitchMax = 1.03f,
                PlayerSpatialBlend = 0.12f,
                MinDistance = 2.0f,
                MaxDistance = 74f,
                Priority = 8,
                DuckStrength = 0.44f,
                DuckDuration = 0.20f,
                CombatHeatDelta = 0.14f,
                ShellCasingDelay = 0.36f,
                EmitShellCasingEcho = true
            },
            new BankSpec
            {
                WeaponCode = "KR76",
                FirePaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_KR76_Fire_01.wav",
                    $"{WeaponsAudioRoot}/SFX_KR76_Fire_02.wav",
                    $"{WeaponsAudioRoot}/SFX_KR76_Fire_03.wav"
                },
                FireTailPaths = new[] { $"{WeaponsAudioRoot}/SFX_KR76_FireTail.wav" },
                MagOutPaths = new[] { $"{WeaponsAudioRoot}/SFX_KR76_ReloadMagOut.wav" },
                MagInPaths = new[] { $"{WeaponsAudioRoot}/SFX_KR76_ReloadMagIn.wav" },
                BoltPaths = new[] { $"{WeaponsAudioRoot}/SFX_KR76_ReloadBolt.wav" },
                EquipPaths = new[] { $"{WeaponsAudioRoot}/SFX_KR76_Equip.wav" },
                FireVolume = 1.02f,
                FireTailVolume = 0.52f,
                EnemyFireVolumeScale = 0.88f,
                ReloadVolume = 0.90f,
                EquipVolume = 0.86f,
                PitchMin = 0.97f,
                PitchMax = 1.03f,
                PlayerSpatialBlend = 0.12f,
                MinDistance = 2.2f,
                MaxDistance = 96f,
                Priority = 5,
                DuckStrength = 0.62f,
                DuckDuration = 0.26f,
                CombatHeatDelta = 0.18f,
                ShellCasingDelay = 0.33f,
                EmitShellCasingEcho = true
            },
            new BankSpec
            {
                WeaponCode = "MG55",
                FirePaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_MG55_Fire_01.wav",
                    $"{WeaponsAudioRoot}/SFX_MG55_Fire_02.wav",
                    $"{WeaponsAudioRoot}/SFX_MG55_Fire_03.wav"
                },
                FireTailPaths = new[] { $"{WeaponsAudioRoot}/SFX_MG55_FireTail.wav" },
                MagOutPaths = new[] { $"{WeaponsAudioRoot}/SFX_MG55_ReloadMagOut.wav" },
                MagInPaths = new[] { $"{WeaponsAudioRoot}/SFX_MG55_ReloadMagIn.wav" },
                BoltPaths = new[] { $"{WeaponsAudioRoot}/SFX_MG55_ReloadBolt.wav" },
                EquipPaths = new[] { $"{WeaponsAudioRoot}/SFX_MG55_Equip.wav" },
                FireVolume = 1.04f,
                FireTailVolume = 0.50f,
                EnemyFireVolumeScale = 0.90f,
                ReloadVolume = 0.92f,
                EquipVolume = 0.88f,
                PitchMin = 0.96f,
                PitchMax = 1.04f,
                PlayerSpatialBlend = 0.12f,
                MinDistance = 2.5f,
                MaxDistance = 112f,
                Priority = 4,
                DuckStrength = 0.66f,
                DuckDuration = 0.26f,
                CombatHeatDelta = 0.20f,
                ShellCasingDelay = 0.27f,
                EmitShellCasingEcho = true
            },
            new BankSpec
            {
                WeaponCode = "SR7",
                FirePaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_SR7_Fire_01.wav",
                    $"{WeaponsAudioRoot}/SFX_SR7_Fire_02.wav",
                    $"{WeaponsAudioRoot}/SFX_SR7_Fire_03.wav"
                },
                FireTailPaths = new[] { $"{WeaponsAudioRoot}/SFX_SR7_FireTail.wav" },
                MagOutPaths = new[] { $"{WeaponsAudioRoot}/SFX_SR7_ReloadMagOut.wav" },
                MagInPaths = new[] { $"{WeaponsAudioRoot}/SFX_SR7_ReloadMagIn.wav" },
                BoltPaths = new[] { $"{WeaponsAudioRoot}/SFX_SR7_ReloadBolt.wav" },
                EquipPaths = new[] { $"{WeaponsAudioRoot}/SFX_SR7_Equip.wav" },
                FireVolume = 1.10f,
                FireTailVolume = 0.74f,
                EnemyFireVolumeScale = 0.94f,
                ReloadVolume = 0.90f,
                EquipVolume = 0.85f,
                PitchMin = 0.97f,
                PitchMax = 1.03f,
                PlayerSpatialBlend = 0.10f,
                MinDistance = 3.0f,
                MaxDistance = 135f,
                Priority = 2,
                DuckStrength = 0.84f,
                DuckDuration = 0.36f,
                CombatHeatDelta = 0.24f,
                ShellCasingDelay = 0.44f,
                EmitShellCasingEcho = true
            },
            new BankSpec
            {
                WeaponCode = "HC50",
                FirePaths = new[]
                {
                    $"{WeaponsAudioRoot}/SFX_HC50_Fire_01.wav",
                    $"{WeaponsAudioRoot}/SFX_HC50_Fire_02.wav",
                    $"{WeaponsAudioRoot}/SFX_HC50_Fire_03.wav"
                },
                FireTailPaths = new[] { $"{WeaponsAudioRoot}/SFX_HC50_FireTail.wav" },
                MagOutPaths = new[] { $"{WeaponsAudioRoot}/SFX_HC50_ReloadMagOut.wav" },
                MagInPaths = new[] { $"{WeaponsAudioRoot}/SFX_HC50_ReloadMagIn.wav" },
                BoltPaths = new[] { $"{WeaponsAudioRoot}/SFX_HC50_ReloadBolt.wav" },
                EquipPaths = new[] { $"{WeaponsAudioRoot}/SFX_HC50_Equip.wav" },
                FireVolume = 1.08f,
                FireTailVolume = 0.68f,
                EnemyFireVolumeScale = 0.92f,
                ReloadVolume = 0.92f,
                EquipVolume = 0.86f,
                PitchMin = 0.97f,
                PitchMax = 1.03f,
                PlayerSpatialBlend = 0.10f,
                MinDistance = 2.5f,
                MaxDistance = 115f,
                Priority = 3,
                DuckStrength = 0.78f,
                DuckDuration = 0.32f,
                CombatHeatDelta = 0.22f,
                ShellCasingDelay = 0.40f,
                EmitShellCasingEcho = true
            }
        };

        /// <summary>
        /// Batchmode & MenuItem entry point. Imports/configures all 32 new weapon WAVs and populates
        /// all 8 WeaponBanks inside Assets/TacOps/Audio/TacOpsAudioLibrary.asset.
        /// </summary>
        [MenuItem("TacOps/Audio/Bind 8-Gun Arsenal Audio Library")]
        public static void BindAllArsenalAudio()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int configuredImporters = ConfigureNewWeaponAudioImporters();

            TacOpsAudioLibrarySO library = AssetDatabase.LoadAssetAtPath<TacOpsAudioLibrarySO>(DefaultAudioLibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<TacOpsAudioLibrarySO>();
                AssetDatabase.CreateAsset(library, DefaultAudioLibraryPath);
            }

            int totalBound = BindWeaponBanks(library, out int missingClips);

            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log(
                $"[TacOpsAudioArsenalBinder] Bound {ArsenalBankSpecs.Length} weapon banks " +
                $"({totalBound} AudioClip refs, {missingClips} missing, {configuredImporters} new WAV importers configured) " +
                $"into '{DefaultAudioLibraryPath}'.");

            if (missingClips > 0)
            {
                throw new InvalidOperationException(
                    $"[TacOpsAudioArsenalBinder] {missingClips} expected weapon AudioClip asset(s) failed to bind. See error logs above.");
            }
        }

        /// <summary>
        /// Programmatic entry point for scene/asset wiring scripts to populate all 8 WeaponAudioBankEntry
        /// records onto an existing TacOpsAudioLibrarySO without launching a full AssetDatabase refresh.
        /// </summary>
        public static int BindWeaponBanks(TacOpsAudioLibrarySO library, out int missingClips)
        {
            missingClips = 0;
            if (library == null)
            {
                Debug.LogError("[TacOpsAudioArsenalBinder] Cannot bind weapon banks: library is null.");
                missingClips = 1;
                return 0;
            }

            int totalBound = 0;
            var builtBanks = new WeaponAudioBankEntry[ArsenalBankSpecs.Length];

            for (int i = 0; i < ArsenalBankSpecs.Length; i++)
            {
                BankSpec spec = ArsenalBankSpecs[i];
                AudioClip[] fire = LoadClips(spec.FirePaths, spec.WeaponCode, "Fire", ref totalBound, ref missingClips);
                AudioClip[] tail = LoadClips(spec.FireTailPaths, spec.WeaponCode, "FireTail", ref totalBound, ref missingClips);
                AudioClip[] magOut = LoadClips(spec.MagOutPaths, spec.WeaponCode, "ReloadMagOut", ref totalBound, ref missingClips);
                AudioClip[] magIn = LoadClips(spec.MagInPaths, spec.WeaponCode, "ReloadMagIn", ref totalBound, ref missingClips);
                AudioClip[] bolt = LoadClips(spec.BoltPaths, spec.WeaponCode, "ReloadBolt", ref totalBound, ref missingClips);
                AudioClip[] equip = LoadClips(spec.EquipPaths, spec.WeaponCode, "Equip", ref totalBound, ref missingClips);

                builtBanks[i] = new WeaponAudioBankEntry
                {
                    WeaponCode = spec.WeaponCode,
                    FireClips = fire,
                    FireTailClips = tail,
                    ReloadMagOutClips = magOut,
                    ReloadMagInClips = magIn,
                    ReloadBoltClips = bolt,
                    EquipClips = equip,
                    FireVolume = spec.FireVolume,
                    FireTailVolume = spec.FireTailVolume,
                    EnemyFireVolumeScale = spec.EnemyFireVolumeScale,
                    ReloadVolume = spec.ReloadVolume,
                    EquipVolume = spec.EquipVolume,
                    PitchMin = spec.PitchMin,
                    PitchMax = spec.PitchMax,
                    PlayerSpatialBlend = spec.PlayerSpatialBlend,
                    EnemySpatialBlend = spec.EnemySpatialBlend,
                    MinDistance = spec.MinDistance,
                    MaxDistance = spec.MaxDistance,
                    Priority = spec.Priority,
                    DuckStrength = spec.DuckStrength,
                    DuckDuration = spec.DuckDuration,
                    CombatHeatDelta = spec.CombatHeatDelta,
                    ShellCasingDelay = spec.ShellCasingDelay,
                    EmitShellCasingEcho = spec.EmitShellCasingEcho
                };
            }

            library.WeaponBanks = builtBanks;
            library.InvalidateCache();
            EditorUtility.SetDirty(library);
            return totalBound;
        }

        private static int ConfigureNewWeaponAudioImporters()
        {
            string[] suffixes =
            {
                "Fire_01", "Fire_02", "Fire_03", "FireTail",
                "ReloadMagOut", "ReloadMagIn", "ReloadBolt", "Equip"
            };

            int reimported = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int w = 0; w < NewWeaponCodes.Length; w++)
                {
                    string code = NewWeaponCodes[w];
                    for (int s = 0; s < suffixes.Length; s++)
                    {
                        string assetPath = $"{WeaponsAudioRoot}/SFX_{code}_{suffixes[s]}.wav";
                        AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
                        if (importer == null)
                        {
                            continue;
                        }

                        bool dirty = false;
                        if (!importer.forceToMono)
                        {
                            importer.forceToMono = true;
                            dirty = true;
                        }

                        if (importer.loadInBackground)
                        {
                            importer.loadInBackground = false;
                            dirty = true;
                        }

                        AudioImporterSampleSettings pcSettings = importer.defaultSampleSettings;
                        if (pcSettings.loadType != AudioClipLoadType.DecompressOnLoad
                            || pcSettings.compressionFormat != AudioCompressionFormat.ADPCM
                            || pcSettings.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate
                            || !pcSettings.preloadAudioData)
                        {
                            pcSettings.loadType = AudioClipLoadType.DecompressOnLoad;
                            pcSettings.compressionFormat = AudioCompressionFormat.ADPCM;
                            pcSettings.quality = 1.0f;
                            pcSettings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                            pcSettings.preloadAudioData = true;
                            importer.defaultSampleSettings = pcSettings;
                            dirty = true;
                        }

                        bool hasWebGlOverride = importer.ContainsSampleSettingsOverride(WebGLPlatformName);
                        AudioImporterSampleSettings webglSettings = hasWebGlOverride
                            ? importer.GetOverrideSampleSettings(WebGLPlatformName)
                            : importer.defaultSampleSettings;
                        bool webglFormatMatches = webglSettings.compressionFormat == AudioCompressionFormat.AAC
                            || webglSettings.compressionFormat == AudioCompressionFormat.Vorbis;
                        if (!hasWebGlOverride
                            || webglSettings.loadType != AudioClipLoadType.CompressedInMemory
                            || !webglFormatMatches
                            || webglSettings.sampleRateSetting != AudioSampleRateSetting.OverrideSampleRate
                            || webglSettings.sampleRateOverride != 44100u)
                        {
                            webglSettings.loadType = AudioClipLoadType.CompressedInMemory;
                            webglSettings.compressionFormat = AudioCompressionFormat.AAC;
                            webglSettings.quality = 0.5f;
                            webglSettings.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
                            webglSettings.sampleRateOverride = 44100u;
                            webglSettings.preloadAudioData = true;
                            if (!importer.SetOverrideSampleSettings(WebGLPlatformName, webglSettings))
                            {
                                webglSettings.compressionFormat = AudioCompressionFormat.Vorbis;
                                importer.SetOverrideSampleSettings(WebGLPlatformName, webglSettings);
                            }
                            dirty = true;
                        }

                        if (dirty)
                        {
                            importer.SaveAndReimport();
                            reimported++;
                        }
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            if (reimported > 0)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            return reimported;
        }

        private static AudioClip[] LoadClips(
            string[] paths,
            string weaponCode,
            string slotLabel,
            ref int totalBound,
            ref int missingClips)
        {
            if (paths == null || paths.Length == 0)
            {
                return Array.Empty<AudioClip>();
            }

            var loaded = new List<AudioClip>(paths.Length);
            for (int i = 0; i < paths.Length; i++)
            {
                string path = paths[i];
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null)
                {
                    loaded.Add(clip);
                    totalBound++;
                }
                else
                {
                    missingClips++;
                    Debug.LogError($"[TacOpsAudioArsenalBinder] Missing AudioClip at '{path}' for {weaponCode}.{slotLabel}.");
                }
            }

            return loaded.ToArray();
        }
    }
}

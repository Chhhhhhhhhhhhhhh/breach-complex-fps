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
        private const string FeedbackAudioRoot = "Assets/TacOps/Audio/Feedback";
        private const string MovementAudioRoot = "Assets/TacOps/Audio/Movement";
        private const string LoopsAudioRoot = "Assets/TacOps/Audio/Loops";
        private const string WebGLPlatformName = "WebGL";

        private const string MenuMusicLoopPath = LoopsAudioRoot + "/Music_MenuTheme_Loop.wav";
        private const string TensionMusicLoopPath = LoopsAudioRoot + "/Music_TensionBed_Loop.wav";
        private const string CombatMusicLoopPath = LoopsAudioRoot + "/Music_CombatPulse_Loop.wav";
        private const string AmbienceLoopPath = LoopsAudioRoot + "/Ambience_KillhouseDusk_Loop.wav";
        private const string VictoryStingerPath = LoopsAudioRoot + "/Music_Stinger_Victory.wav";
        private const string DefeatStingerPath = LoopsAudioRoot + "/Music_Stinger_Defeat.wav";
        private const string DrawStingerPath = LoopsAudioRoot + "/Music_Stinger_Draw.wav";

        private static readonly string[] SuppressedShotPaths =
        {
            $"{WeaponsAudioRoot}/SFX_Shot_Suppressed_01.wav",
            $"{WeaponsAudioRoot}/SFX_Shot_Suppressed_02.wav",
            $"{WeaponsAudioRoot}/SFX_Shot_Suppressed_03.wav",
            $"{WeaponsAudioRoot}/SFX_Shot_Suppressed_04.wav"
        };

        private static readonly string[] HostagePenaltyPaths =
        {
            $"{FeedbackAudioRoot}/SFX_HostagePenalty.wav"
        };

        private static readonly string[] SplitCheckpointPaths =
        {
            $"{FeedbackAudioRoot}/SFX_SplitCheckpoint.wav"
        };

        private static readonly string[] V10HitBodyPaths =
        {
            $"{FeedbackAudioRoot}/SFX_Hit_Body_V10_01.wav",
            $"{FeedbackAudioRoot}/SFX_Hit_Body_V10_02.wav",
            $"{FeedbackAudioRoot}/SFX_Hit_Body_V10_03.wav"
        };

        private static readonly string[] V10HitArmorPaths =
        {
            $"{FeedbackAudioRoot}/SFX_Hit_Armor_V10_01.wav",
            $"{FeedbackAudioRoot}/SFX_Hit_Armor_V10_02.wav"
        };

        private static readonly string[] V10HitHeadshotPaths =
        {
            $"{FeedbackAudioRoot}/SFX_Hit_Headshot_V10_01.wav",
            $"{FeedbackAudioRoot}/SFX_Hit_Headshot_V10_02.wav"
        };

        private static readonly string[] V10ArmorBreakPaths =
        {
            $"{FeedbackAudioRoot}/SFX_ArmorBreak_01.wav",
            $"{FeedbackAudioRoot}/SFX_ArmorBreak_02.wav"
        };

        private static readonly string[] V10KillConfirmPaths =
        {
            $"{FeedbackAudioRoot}/SFX_Kill_Confirm_01.wav",
            $"{FeedbackAudioRoot}/SFX_Kill_Confirm_02.wav"
        };

        private static readonly string[] V10KillHeadshotPaths =
        {
            $"{FeedbackAudioRoot}/SFX_Kill_Headshot_01.wav",
            $"{FeedbackAudioRoot}/SFX_Kill_Headshot_02.wav"
        };

        private static readonly string[] V10MultiKillChimePaths =
        {
            $"{FeedbackAudioRoot}/SFX_MultiKill_Chime_01.wav"
        };

        private static readonly string[] V10LowAmmoTickPaths =
        {
            $"{FeedbackAudioRoot}/SFX_LowAmmo_Tick_01.wav",
            $"{FeedbackAudioRoot}/SFX_LowAmmo_Tick_02.wav"
        };

        private const string V10WeaponThumpSubPath = FeedbackAudioRoot + "/SFX_Weapon_ThumpSub_01.wav";

        private static readonly string[] V10SlideBoostPaths =
        {
            $"{MovementAudioRoot}/SFX_Slide_Boost_01.wav",
            $"{MovementAudioRoot}/SFX_Slide_Boost_02.wav"
        };

        private static readonly string[] V13VaultMantlePaths =
        {
            $"{MovementAudioRoot}/SFX_Vault_Mantle_01.wav",
            $"{MovementAudioRoot}/SFX_Vault_Mantle_02.wav"
        };

        private static readonly string[] V13WeaponInspectPaths =
        {
            $"{MovementAudioRoot}/SFX_Inspect_Weapon_01.wav"
        };

        private static readonly string[] V13PlayerHelmetAbsorbPaths =
        {
            $"{FeedbackAudioRoot}/SFX_Player_HelmetAbsorb_01.wav",
            $"{FeedbackAudioRoot}/SFX_Player_HelmetAbsorb_02.wav"
        };

        private static readonly string[] V13PlayerBodyArmorHitPaths =
        {
            $"{FeedbackAudioRoot}/SFX_Player_BodyArmorHit_01.wav",
            $"{FeedbackAudioRoot}/SFX_Player_BodyArmorHit_02.wav"
        };

        private static readonly string[] V13DistantRifleCrackPaths =
        {
            $"{WeaponsAudioRoot}/SFX_Distant_RifleCrack_01.wav",
            $"{WeaponsAudioRoot}/SFX_Distant_RifleCrack_02.wav"
        };

        private static readonly string[] V13DistantHeavyBoomPaths =
        {
            $"{WeaponsAudioRoot}/SFX_Distant_HeavyBoom_01.wav",
            $"{WeaponsAudioRoot}/SFX_Distant_HeavyBoom_02.wav"
        };

        private static readonly string[] V13IndoorTailSlapPaths =
        {
            $"{WeaponsAudioRoot}/SFX_Indoor_TailSlap_01.wav",
            $"{WeaponsAudioRoot}/SFX_Indoor_TailSlap_02.wav"
        };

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
                FireVolume = 0.84f,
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
                FireVolume = 0.80f,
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
                FireVolume = 0.88f,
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
                FireVolume = 0.82f,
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
                FireVolume = 0.84f,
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
                FireVolume = 0.82f,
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
                FireVolume = 0.88f,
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
                FireVolume = 0.86f,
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
        /// Batchmode &amp; MenuItem entry point. Imports/configures all 32 weapon WAVs + 19 V10
        /// impact/kill/armor/low-ammo/slide/sub-thump WAVs + 13 V13 spatial acoustic &amp; foley WAVs
        /// (PC + WebGL overrides) and binds all 8 WeaponBanks + V10 + V13 audio fields into
        /// Assets/TacOps/Audio/TacOpsAudioLibrary.asset.
        /// </summary>
        [MenuItem("TacOps/Audio/Bind 8-Gun Arsenal Audio Library")]
        public static void BindAllArsenalAudio()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int configuredWeaponImporters = ConfigureNewWeaponAudioImporters();
            int configuredV10Importers = ConfigureV10AudioImporters();
            int configuredV13Importers = ConfigureV13AudioImporters();
            int configuredMasteredImporters = ConfigureMasteredMusicAndModeImporters();

            TacOpsAudioLibrarySO library = AssetDatabase.LoadAssetAtPath<TacOpsAudioLibrarySO>(DefaultAudioLibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<TacOpsAudioLibrarySO>();
                AssetDatabase.CreateAsset(library, DefaultAudioLibraryPath);
            }

            int totalWeaponBound = BindWeaponBanks(library, out int missingWeaponClips);
            int totalV10Bound = BindV10ImpactAudio(library, out int missingV10Clips);
            int totalV13Bound = BindV13SpatialAudio(library, out int missingV13Clips);
            int totalMasteredBound = BindMasteredMusicAndModeAudio(library, out int missingMasteredClips);
            int totalMissing = missingWeaponClips + missingV10Clips + missingV13Clips + missingMasteredClips;

            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log(
                $"[TacOpsAudioArsenalBinder] Bound {ArsenalBankSpecs.Length} weapon banks " +
                $"({totalWeaponBound} weapon refs, {missingWeaponClips} missing, {configuredWeaponImporters} weapon importers configured) + " +
                $"V10 impact/kill/slide banks ({totalV10Bound} V10 refs, {missingV10Clips} missing, {configuredV10Importers} V10 importers configured) + " +
                $"V13 spatial/foley banks ({totalV13Bound} V13 refs, {missingV13Clips} missing, {configuredV13Importers} V13 importers configured) + " +
                $"Mastered BGM/Stinger/Suppressed/Mode banks ({totalMasteredBound} refs, {missingMasteredClips} missing, {configuredMasteredImporters} importers configured) " +
                $"into '{DefaultAudioLibraryPath}'.");

            if (totalMissing > 0)
            {
                throw new InvalidOperationException(
                    $"[TacOpsAudioArsenalBinder] {totalMissing} expected AudioClip asset(s) failed to bind " +
                    $"(weapon={missingWeaponClips}, v10={missingV10Clips}, v13={missingV13Clips}, mastered={missingMasteredClips}). See error logs above.");
            }
        }

        /// <summary>
        /// Programmatic entry point to bind all 13 V13 spatial acoustics &amp; tactical foley WAVs
        /// (vault/mantle, weapon inspect, defensive helmet absorb, defensive body armor hit,
        /// distant rifle crack, distant heavy boom, indoor slapback tail) onto TacOpsAudioLibrarySO.
        /// </summary>
        public static int BindV13SpatialAudio(TacOpsAudioLibrarySO library, out int missingClips)
        {
            missingClips = 0;
            if (library == null)
            {
                Debug.LogError("[TacOpsAudioArsenalBinder] Cannot bind V13 audio banks: library is null.");
                missingClips = 1;
                return 0;
            }

            int totalBound = 0;

            library.VaultMantleV13 = EnsureEntry(library.VaultMantleV13, Contracts.SoundEventId.None, AudioBusGroup.SFX, 0.78f, 0.96f, 1.04f, 0.25f, 1.5f, 22f, 12, 0f, 0.14f);
            library.VaultMantleV13.Clips = LoadClips(V13VaultMantlePaths, "V13", "VaultMantleV13", ref totalBound, ref missingClips);

            library.WeaponInspectV13 = EnsureEntry(library.WeaponInspectV13, Contracts.SoundEventId.None, AudioBusGroup.SFX, 0.48f, 0.94f, 1.00f, 0.14f, 1.0f, 12f, 36, 0f, 0.10f);
            library.WeaponInspectV13.Clips = LoadClips(V13WeaponInspectPaths, "V13", "WeaponInspectV13", ref totalBound, ref missingClips);

            library.PlayerHelmetAbsorbV13 = EnsureEntry(library.PlayerHelmetAbsorbV13, Contracts.SoundEventId.None, AudioBusGroup.Feedback, 0.76f, 0.96f, 1.04f, 0f, 1.0f, 20f, 1, 0.26f, 0.18f);
            library.PlayerHelmetAbsorbV13.Clips = LoadClips(V13PlayerHelmetAbsorbPaths, "V13", "PlayerHelmetAbsorbV13", ref totalBound, ref missingClips);

            library.PlayerBodyArmorHitV13 = EnsureEntry(library.PlayerBodyArmorHitV13, Contracts.SoundEventId.None, AudioBusGroup.Feedback, 0.74f, 0.95f, 1.05f, 0f, 1.0f, 20f, 2, 0.16f, 0.12f);
            library.PlayerBodyArmorHitV13.Clips = LoadClips(V13PlayerBodyArmorHitPaths, "V13", "PlayerBodyArmorHitV13", ref totalBound, ref missingClips);

            library.DistantRifleCrackV13 = EnsureEntry(library.DistantRifleCrackV13, Contracts.SoundEventId.None, AudioBusGroup.SFX, 0.66f, 0.94f, 1.06f, 0.92f, 28f, 160f, 54, 0f, 0.18f);
            library.DistantRifleCrackV13.Clips = LoadClips(V13DistantRifleCrackPaths, "V13", "DistantRifleCrackV13", ref totalBound, ref missingClips);

            library.DistantHeavyBoomV13 = EnsureEntry(library.DistantHeavyBoomV13, Contracts.SoundEventId.None, AudioBusGroup.SFX, 0.76f, 0.93f, 1.05f, 0.92f, 34f, 195f, 44, 0f, 0.22f);
            library.DistantHeavyBoomV13.Clips = LoadClips(V13DistantHeavyBoomPaths, "V13", "DistantHeavyBoomV13", ref totalBound, ref missingClips);

            library.IndoorTailSlapV13 = EnsureEntry(library.IndoorTailSlapV13, Contracts.SoundEventId.None, AudioBusGroup.SFX, 0.52f, 0.95f, 1.05f, 0.24f, 2.0f, 45f, 14, 0f, 0.14f);
            library.IndoorTailSlapV13.Clips = LoadClips(V13IndoorTailSlapPaths, "V13", "IndoorTailSlapV13", ref totalBound, ref missingClips);

            library.InvalidateCache();
            EditorUtility.SetDirty(library);
            return totalBound;
        }

        /// <summary>
        /// Programmatic entry point to bind all 19 V10 impact, headshot, armor-break, kill-confirm,
        /// multi-kill, low-ammo, weapon sub-thump, and extended slide WAVs onto TacOpsAudioLibrarySO.
        /// </summary>
        public static int BindV10ImpactAudio(TacOpsAudioLibrarySO library, out int missingClips)
        {
            missingClips = 0;
            if (library == null)
            {
                Debug.LogError("[TacOpsAudioArsenalBinder] Cannot bind V10 audio banks: library is null.");
                missingClips = 1;
                return 0;
            }

            int totalBound = 0;

            library.HitBodyV10 = EnsureEntry(library.HitBodyV10, Contracts.SoundEventId.HitmarkerBody, AudioBusGroup.Feedback, 0.76f, 0.98f, 1.02f, 0f, 1.5f, 40f, 2, 0f, 0.16f);
            library.HitBodyV10.Clips = LoadClips(V10HitBodyPaths, "V10", "HitBodyV10", ref totalBound, ref missingClips);

            library.HitArmorV10 = EnsureEntry(library.HitArmorV10, Contracts.SoundEventId.HitmarkerBody, AudioBusGroup.Feedback, 0.78f, 0.98f, 1.02f, 0f, 1.5f, 40f, 2, 0f, 0.16f);
            library.HitArmorV10.Clips = LoadClips(V10HitArmorPaths, "V10", "HitArmorV10", ref totalBound, ref missingClips);

            library.HitHeadshotV10 = EnsureEntry(library.HitHeadshotV10, Contracts.SoundEventId.HitmarkerHeadshot, AudioBusGroup.Feedback, 0.80f, 0.98f, 1.02f, 0f, 1.5f, 40f, 1, 0f, 0.18f);
            library.HitHeadshotV10.Clips = LoadClips(V10HitHeadshotPaths, "V10", "HitHeadshotV10", ref totalBound, ref missingClips);

            library.ArmorBreakV10 = EnsureEntry(library.ArmorBreakV10, Contracts.SoundEventId.HitmarkerHeadshot, AudioBusGroup.Feedback, 0.82f, 0.97f, 1.03f, 0f, 1.5f, 40f, 1, 0.24f, 0.16f);
            library.ArmorBreakV10.Clips = LoadClips(V10ArmorBreakPaths, "V10", "ArmorBreakV10", ref totalBound, ref missingClips);

            library.KillConfirmV10 = EnsureEntry(library.KillConfirmV10, Contracts.SoundEventId.KillConfirm, AudioBusGroup.Feedback, 0.80f, 0.99f, 1.01f, 0f, 1.5f, 40f, 1, 0.28f, 0.18f);
            library.KillConfirmV10.Clips = LoadClips(V10KillConfirmPaths, "V10", "KillConfirmV10", ref totalBound, ref missingClips);

            library.KillHeadshotV10 = EnsureEntry(library.KillHeadshotV10, Contracts.SoundEventId.KillConfirm, AudioBusGroup.Feedback, 0.82f, 0.99f, 1.01f, 0f, 1.5f, 40f, 1, 0.34f, 0.22f);
            library.KillHeadshotV10.Clips = LoadClips(V10KillHeadshotPaths, "V10", "KillHeadshotV10", ref totalBound, ref missingClips);

            library.MultiKillChimeV10 = EnsureEntry(library.MultiKillChimeV10, Contracts.SoundEventId.KillConfirm, AudioBusGroup.Feedback, 0.68f, 1.0f, 1.0f, 0f, 1.5f, 40f, 1, 0f, 0.18f);
            library.MultiKillChimeV10.Clips = LoadClips(V10MultiKillChimePaths, "V10", "MultiKillChimeV10", ref totalBound, ref missingClips);

            library.LowAmmoTickV10 = EnsureEntry(library.LowAmmoTickV10, Contracts.SoundEventId.None, AudioBusGroup.Feedback, 0.56f, 0.96f, 1.00f, 0f, 1.0f, 20f, 6, 0f, 0.10f);
            library.LowAmmoTickV10.Clips = LoadClips(V10LowAmmoTickPaths, "V10", "LowAmmoTickV10", ref totalBound, ref missingClips);

            library.SlideBoostV10 = EnsureEntry(library.SlideBoostV10, Contracts.SoundEventId.Slide, AudioBusGroup.SFX, 0.78f, 0.96f, 1.04f, 0.22f, 1.5f, 24f, 10, 0f, 0.16f);
            library.SlideBoostV10.Clips = LoadClips(V10SlideBoostPaths, "V10", "SlideBoostV10", ref totalBound, ref missingClips);

            AudioClip thumpClip = AssetDatabase.LoadAssetAtPath<AudioClip>(V10WeaponThumpSubPath);
            if (thumpClip != null)
            {
                library.WeaponThumpSubV10 = thumpClip;
                totalBound++;
            }
            else
            {
                missingClips++;
                Debug.LogError($"[TacOpsAudioArsenalBinder] Missing AudioClip at '{V10WeaponThumpSubPath}' for V10.WeaponThumpSubV10.");
            }

            library.InvalidateCache();
            EditorUtility.SetDirty(library);
            return totalBound;
        }

        /// <summary>
        /// Binds mastered multi-layer tactical BGM stems (Menu, Tension, Combat, Ambience), Victory/Defeat/Draw
        /// stingers, suppressed gunshot bank, and Killhouse Tactical Clear mode feedback cues onto TacOpsAudioLibrarySO.
        /// </summary>
        public static int BindMasteredMusicAndModeAudio(TacOpsAudioLibrarySO library, out int missingClips)
        {
            missingClips = 0;
            if (library == null)
            {
                Debug.LogError("[TacOpsAudioArsenalBinder] Cannot bind mastered BGM/Mode audio: library is null.");
                missingClips = 1;
                return 0;
            }

            int totalBound = 0;
            int localMissing = 0;

            AudioClip LoadSingle(string path, string slotLabel)
            {
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null)
                {
                    totalBound++;
                    return clip;
                }
                localMissing++;
                Debug.LogError($"[TacOpsAudioArsenalBinder] Missing AudioClip at '{path}' for Mastered.{slotLabel}.");
                return null;
            }

            library.MenuMusicLoop = LoadSingle(MenuMusicLoopPath, "MenuMusicLoop");
            library.MenuMusicBaseVolume = 0.66f;

            AudioClip tensionClip = LoadSingle(TensionMusicLoopPath, "TensionMusicLoop");
            if (tensionClip != null) library.TensionMusicLoop = tensionClip;
            AudioClip combatClip = LoadSingle(CombatMusicLoopPath, "CombatMusicLoop");
            if (combatClip != null) library.CombatMusicLoop = combatClip;
            AudioClip ambClip = LoadSingle(AmbienceLoopPath, "AmbienceLoop");
            if (ambClip != null) library.AmbienceLoop = ambClip;

            library.VictoryStingerClip = LoadSingle(VictoryStingerPath, "VictoryStingerClip");
            library.DefeatStingerClip = LoadSingle(DefeatStingerPath, "DefeatStingerClip");
            library.DrawStingerClip = LoadSingle(DrawStingerPath, "DrawStingerClip");
            library.MusicStingerBaseVolume = 0.78f;

            library.SuppressedShot = EnsureEntry(library.SuppressedShot, Contracts.SoundEventId.ShotSuppressed, AudioBusGroup.SFX, 0.78f, 0.97f, 1.03f, 0.14f, 1.6f, 42f, 8, 0.18f, 0.14f);
            library.SuppressedShot.Clips = LoadClips(SuppressedShotPaths, "Mastered", "SuppressedShot", ref totalBound, ref localMissing);

            library.HostagePenalty = EnsureEntry(library.HostagePenalty, Contracts.SoundEventId.HostagePenalty, AudioBusGroup.Feedback, 0.78f, 0.99f, 1.01f, 0f, 1.0f, 20f, 2, 0.28f, 0.30f);
            library.HostagePenalty.Clips = LoadClips(HostagePenaltyPaths, "Mastered", "HostagePenalty", ref totalBound, ref localMissing);

            library.SplitCheckpoint = EnsureEntry(library.SplitCheckpoint, Contracts.SoundEventId.SplitCheckpoint, AudioBusGroup.Feedback, 0.76f, 0.99f, 1.01f, 0f, 1.0f, 20f, 4, 0.12f, 0.18f);
            library.SplitCheckpoint.Clips = LoadClips(SplitCheckpointPaths, "Mastered", "SplitCheckpoint", ref totalBound, ref localMissing);

            missingClips = localMissing;
            library.InvalidateCache();
            EditorUtility.SetDirty(library);
            return totalBound;
        }

        private static SoundEventEntry EnsureEntry(
            SoundEventEntry existing,
            Contracts.SoundEventId eventId,
            AudioBusGroup bus,
            float volume,
            float pitchMin,
            float pitchMax,
            float spatialBlend,
            float minDist,
            float maxDist,
            int priority,
            float duckStrength,
            float duckDuration)
        {
            SoundEventEntry entry = existing ?? new SoundEventEntry();
            entry.EventId = eventId;
            entry.Bus = bus;
            entry.Volume = volume;
            entry.PitchMin = pitchMin;
            entry.PitchMax = pitchMax;
            entry.SpatialBlend = spatialBlend;
            entry.MinDistance = minDist;
            entry.MaxDistance = maxDist;
            entry.Priority = priority;
            entry.DuckStrength = duckStrength;
            entry.DuckDuration = duckDuration;
            return entry;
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

        private static int ConfigureV10AudioImporters()
        {
            var pcmTransientPaths = new List<string>(17);
            pcmTransientPaths.AddRange(V10HitBodyPaths);
            pcmTransientPaths.AddRange(V10HitArmorPaths);
            pcmTransientPaths.AddRange(V10HitHeadshotPaths);
            pcmTransientPaths.AddRange(V10ArmorBreakPaths);
            pcmTransientPaths.AddRange(V10KillConfirmPaths);
            pcmTransientPaths.AddRange(V10KillHeadshotPaths);
            pcmTransientPaths.AddRange(V10MultiKillChimePaths);
            pcmTransientPaths.AddRange(V10LowAmmoTickPaths);
            pcmTransientPaths.Add(V10WeaponThumpSubPath);

            int reimported = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                // Ultra-crisp short 2D feedback & sub-thump cues: lossless PCM on PC, AAC/Vorbis on WebGL
                for (int i = 0; i < pcmTransientPaths.Count; i++)
                {
                    if (ConfigureSingleAudioImporter(pcmTransientPaths[i], AudioCompressionFormat.PCM))
                    {
                        reimported++;
                    }
                }

                // Extended ~0.95s slide scrape foley: ADPCM on PC (matches Move_Slide convention), AAC/Vorbis on WebGL
                for (int i = 0; i < V10SlideBoostPaths.Length; i++)
                {
                    if (ConfigureSingleAudioImporter(V10SlideBoostPaths[i], AudioCompressionFormat.ADPCM))
                    {
                        reimported++;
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

        private static int ConfigureV13AudioImporters()
        {
            var pcmFeedbackPaths = new List<string>(4);
            pcmFeedbackPaths.AddRange(V13PlayerHelmetAbsorbPaths);
            pcmFeedbackPaths.AddRange(V13PlayerBodyArmorHitPaths);

            var adpcmSpatialPaths = new List<string>(9);
            adpcmSpatialPaths.AddRange(V13VaultMantlePaths);
            adpcmSpatialPaths.AddRange(V13WeaponInspectPaths);
            adpcmSpatialPaths.AddRange(V13DistantRifleCrackPaths);
            adpcmSpatialPaths.AddRange(V13DistantHeavyBoomPaths);
            adpcmSpatialPaths.AddRange(V13IndoorTailSlapPaths);

            int reimported = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                // Short 2D defensive incoming armor cues: lossless PCM on PC, AAC/Vorbis 44.1kHz on WebGL
                for (int i = 0; i < pcmFeedbackPaths.Count; i++)
                {
                    if (ConfigureSingleAudioImporter(pcmFeedbackPaths[i], AudioCompressionFormat.PCM))
                    {
                        reimported++;
                    }
                }

                // Movement foley & spatial acoustic tails: ADPCM on PC, AAC/Vorbis 44.1kHz on WebGL
                for (int i = 0; i < adpcmSpatialPaths.Count; i++)
                {
                    if (ConfigureSingleAudioImporter(adpcmSpatialPaths[i], AudioCompressionFormat.ADPCM))
                    {
                        reimported++;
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

        private static int ConfigureMasteredMusicAndModeImporters()
        {
            string[] stereoLoopAndStingerPaths =
            {
                MenuMusicLoopPath,
                TensionMusicLoopPath,
                CombatMusicLoopPath,
                AmbienceLoopPath,
                VictoryStingerPath,
                DefeatStingerPath,
                DrawStingerPath
            };

            string[] stereoPcmModePaths =
            {
                HostagePenaltyPaths[0],
                SplitCheckpointPaths[0]
            };

            int reimported = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                // Preserve exact mastered -16 LUFS stereo loudness: forceToMono=false, normalize=false
                for (int i = 0; i < stereoLoopAndStingerPaths.Length; i++)
                {
                    if (ConfigureStereoNonNormalizedImporter(
                            stereoLoopAndStingerPaths[i],
                            AudioClipLoadType.CompressedInMemory,
                            AudioCompressionFormat.Vorbis,
                            quality: 0.85f))
                    {
                        reimported++;
                    }
                }

                for (int i = 0; i < stereoPcmModePaths.Length; i++)
                {
                    if (ConfigureStereoNonNormalizedImporter(
                            stereoPcmModePaths[i],
                            AudioClipLoadType.DecompressOnLoad,
                            AudioCompressionFormat.PCM,
                            quality: 1.0f))
                    {
                        reimported++;
                    }
                }

                for (int i = 0; i < SuppressedShotPaths.Length; i++)
                {
                    if (ConfigureSingleAudioImporter(SuppressedShotPaths[i], AudioCompressionFormat.ADPCM))
                    {
                        reimported++;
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

        private static bool ConfigureStereoNonNormalizedImporter(
            string assetPath,
            AudioClipLoadType loadType,
            AudioCompressionFormat pcFormat,
            float quality)
        {
            AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
            {
                return false;
            }

            bool dirty = false;
            if (importer.forceToMono)
            {
                importer.forceToMono = false;
                dirty = true;
            }

            if (importer.loadInBackground)
            {
                importer.loadInBackground = false;
                dirty = true;
            }

            // Ensure Unity does not normalize pre-mastered stereo stems back to 0 dBFS
            SerializedObject importerSo = new SerializedObject(importer);
            SerializedProperty normProp = importerSo.FindProperty("m_Normalize");
            if (normProp != null && normProp.boolValue)
            {
                normProp.boolValue = false;
                importerSo.ApplyModifiedPropertiesWithoutUndo();
                dirty = true;
            }

            AudioImporterSampleSettings pcSettings = importer.defaultSampleSettings;
            if (pcSettings.loadType != loadType
                || pcSettings.compressionFormat != pcFormat
                || pcSettings.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate
                || !pcSettings.preloadAudioData)
            {
                pcSettings.loadType = loadType;
                pcSettings.compressionFormat = pcFormat;
                pcSettings.quality = quality;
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
                webglSettings.quality = 0.55f;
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
            }

            return dirty;
        }

        private static bool ConfigureSingleAudioImporter(string assetPath, AudioCompressionFormat pcFormat)
        {
            AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
            {
                return false;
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
                || pcSettings.compressionFormat != pcFormat
                || pcSettings.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate
                || !pcSettings.preloadAudioData)
            {
                pcSettings.loadType = AudioClipLoadType.DecompressOnLoad;
                pcSettings.compressionFormat = pcFormat;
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
            }

            return dirty;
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

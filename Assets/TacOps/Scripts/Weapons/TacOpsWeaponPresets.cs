using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Weapons
{
    /// <summary>
    /// Deterministic tactical weapon tuning presets for the 8-gun TacOps arsenal:
    /// [1] P45 Pistol, [2] HC-50 Hand Cannon, [3] PDW-7 SMG, [4] B12 Breacher Shotgun,
    /// [5] VX-4 5.56 Assault Rifle (Micro Red Dot), [6] KR-76 7.62 Heavy AR,
    /// [7] MG-55 Squad LMG, [8] SR-7 Precision Sniper (4.0x / 8.0x Magnified Optical Scope).
    /// Used both by Editor wiring builders to bake WeaponDataSO .asset files and as runtime fallbacks.
    /// </summary>
    public static class TacOpsWeaponPresets
    {
        public const int CurrentPresetRevision = 16;

        public static readonly WeaponId[] ArsenalSlotOrder =
        {
            WeaponId.M1911, // [1] P45  — Starter Tactical Pistol
            WeaponId.HC50,  // [2] HC-50 — .50 Heavy Hand Cannon
            WeaponId.MP7,   // [3] PDW-7 — High-Mobility Tactical SMG
            WeaponId.M870,  // [4] B12  — 8-Shell Breacher Shotgun
            WeaponId.M4A1,  // [5] VX-4 — 5.56 Assault Rifle (Micro Red Dot)
            WeaponId.KR76,  // [6] KR-76 — 7.62 Heavy Assault Rifle
            WeaponId.MG55,  // [7] MG-55 — 75rd Squad LMG
            WeaponId.SR7    // [8] SR-7 — Precision Magnified Sniper Rifle
        };

        public static int GetSlotNumber(WeaponId weaponId)
        {
            for (int i = 0; i < ArsenalSlotOrder.Length; i++)
            {
                if (ArsenalSlotOrder[i] == weaponId)
                {
                    return i + 1;
                }
            }
            return 0;
        }

        public static string GetWeaponCode(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return "P45";
                case WeaponId.HC50:  return "HC50";
                case WeaponId.MP7:   return "PDW7";
                case WeaponId.M870:  return "B12";
                case WeaponId.M4A1:  return "VX4";
                case WeaponId.KR76:  return "KR76";
                case WeaponId.MG55:  return "MG55";
                case WeaponId.SR7:   return "SR7";
                default:             return "VX4";
            }
        }

        public static string GetShortTag(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return "P45";
                case WeaponId.HC50:  return "HC-50";
                case WeaponId.MP7:   return "PDW-7";
                case WeaponId.M870:  return "B12";
                case WeaponId.M4A1:  return "VX-4";
                case WeaponId.KR76:  return "KR-76";
                case WeaponId.MG55:  return "MG-55";
                case WeaponId.SR7:   return "SR-7";
                default:             return "VX-4";
            }
        }

        public static string GetCleanDisplayName(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:    return "VX-4 TACTICAL";
                case WeaponId.MP7:     return "PDW-7 CQB";
                case WeaponId.M1911:   return "P45 TACTICAL";
                case WeaponId.M870:    return "B12 BREACHER";
                case WeaponId.HC50:    return "HC-50 MAGNUM";
                case WeaponId.KR76:    return "KR-76 HEAVY AR";
                case WeaponId.MG55:    return "MG-55 SQUAD LMG";
                case WeaponId.SR7:     return "SR-7 MARKSMAN";
                case WeaponId.FragM67: return "FRAG GRENADE";
                case WeaponId.Melee:   return "MELEE";
                default:               return "FIREARM";
            }
        }

        public static bool IsPistolWeapon(WeaponId weaponId)
        {
            return LoadoutSlotRules.IsPistolWeapon(weaponId);
        }

        /// <summary>
        /// Tactical-rail rifles/SMG/LMG/sniper ship with a rail laser installed by default;
        /// bare sidearms (P45, HC-50) and breacher shotgun (B12) start without a laser and can upgrade at [F] Armory.
        /// </summary>
        public static bool GetDefaultHasLaserAttachment(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:
                case WeaponId.MP7:
                case WeaponId.KR76:
                case WeaponId.MG55:
                case WeaponId.SR7:
                    return true;
                case WeaponId.M1911:
                case WeaponId.HC50:
                case WeaponId.M870:
                default:
                    return false;
            }
        }

        public static WeaponCategory GetCategory(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911:
                case WeaponId.HC50:  return WeaponCategory.Pistol;
                case WeaponId.MP7:   return WeaponCategory.SMG;
                case WeaponId.M870:  return WeaponCategory.Shotgun;
                case WeaponId.MG55:  return WeaponCategory.LMG;
                case WeaponId.SR7:   return WeaponCategory.Sniper;
                case WeaponId.KR76:
                case WeaponId.M4A1:
                default:             return WeaponCategory.AssaultRifle;
            }
        }

        public static float ComputeAdsWorldFov(float baseHipFov, WeaponDataSO data, float zoomOverride = 0f)
        {
            float hip = Mathf.Clamp(baseHipFov, 70f, 100f);
            if (data == null)
            {
                return Mathf.Clamp(hip / 1.18f, 10.0f, 75f);
            }

            float zoom = zoomOverride > 1.01f
                ? Mathf.Clamp(zoomOverride, 1.0f, 8.5f)
                : Mathf.Clamp(data.OpticZoomFactor, 1.0f, 8.5f);
            if (zoom > 1.01f)
            {
                // True angular magnification: tan(hip/2) / zoom -> tan(ads/2)
                float halfHipRad = hip * 0.5f * Mathf.Deg2Rad;
                float adsRad = 2f * Mathf.Atan(Mathf.Tan(halfHipRad) / zoom);
                return Mathf.Clamp(adsRad * Mathf.Rad2Deg, 10.0f, 76f);
            }

            return Mathf.Clamp(data.AdsFov, 10.0f, 76f);
        }

        /// <summary>
        /// Normalized 0..1 ratings for Armory Shop stat bars (Damage, Fire Rate, Mag Capacity, Muzzle/Tracer Velocity).
        /// </summary>
        public static void GetNormalizedStats(
            WeaponId weaponId,
            out float damageNorm,
            out float fireRateNorm,
            out float magNorm,
            out float velocityNorm)
        {
            switch (weaponId)
            {
                case WeaponId.M1911:
                    damageNorm = 0.46f; fireRateNorm = 0.49f; magNorm = 0.24f; velocityNorm = 0.50f;
                    break;
                case WeaponId.HC50:
                    damageNorm = 0.78f; fireRateNorm = 0.26f; magNorm = 0.16f; velocityNorm = 0.55f;
                    break;
                case WeaponId.MP7:
                    damageNorm = 0.36f; fireRateNorm = 0.96f; magNorm = 0.52f; velocityNorm = 0.58f;
                    break;
                case WeaponId.M870:
                    damageNorm = 0.94f; fireRateNorm = 0.18f; magNorm = 0.20f; velocityNorm = 0.47f;
                    break;
                case WeaponId.M4A1:
                    damageNorm = 0.56f; fireRateNorm = 0.80f; magNorm = 0.52f; velocityNorm = 0.80f;
                    break;
                case WeaponId.KR76:
                    damageNorm = 0.68f; fireRateNorm = 0.66f; magNorm = 0.52f; velocityNorm = 0.78f;
                    break;
                case WeaponId.MG55:
                    damageNorm = 0.62f; fireRateNorm = 0.76f; magNorm = 1.00f; velocityNorm = 0.76f;
                    break;
                case WeaponId.SR7:
                    damageNorm = 1.00f; fireRateNorm = 0.16f; magNorm = 0.22f; velocityNorm = 1.00f;
                    break;
                default:
                    damageNorm = 0.50f; fireRateNorm = 0.50f; magNorm = 0.50f; velocityNorm = 0.60f;
                    break;
            }
        }

        public static void ApplyPreset(WeaponDataSO data, WeaponId weaponId)
        {
            if (data == null) return;

            switch (weaponId)
            {
                case WeaponId.MP7:
                    ApplyMP7(data);
                    break;
                case WeaponId.M1911:
                    ApplyM1911(data);
                    break;
                case WeaponId.M870:
                    ApplyM870(data);
                    break;
                case WeaponId.HC50:
                    ApplyHC50(data);
                    break;
                case WeaponId.KR76:
                    ApplyKR76(data);
                    break;
                case WeaponId.MG55:
                    ApplyMG55(data);
                    break;
                case WeaponId.SR7:
                    ApplySR7(data);
                    break;
                case WeaponId.M4A1:
                default:
                    ApplyM4A1(data);
                    break;
            }
        }

        public static WeaponDataSO CreateRuntimePreset(WeaponId weaponId)
        {
            WeaponDataSO data = ScriptableObject.CreateInstance<WeaponDataSO>();
            data.name = $"Runtime_{weaponId}";
            ApplyPreset(data, weaponId);
            return data;
        }

        /// <summary>
        /// Ensures a loaded WeaponDataSO (including legacy serialized .asset files not yet re-baked by
        /// TacOpsWeaponArsenalWiring) carries calibrated v9 eye-relief, optic zoom, tracer velocity,
        /// weapon code, and slot assignment without mutating Editor assets on disk.
        /// </summary>
        public static WeaponDataSO EnsureV9Calibrated(WeaponDataSO source, WeaponId expectedId, ref WeaponDataSO ownedRuntimeClone)
        {
            if (source == null)
            {
                if (ownedRuntimeClone == null)
                {
                    ownedRuntimeClone = CreateRuntimePreset(expectedId);
                }
                return ownedRuntimeClone;
            }

            string expectedCode = GetWeaponCode(expectedId);
            int expectedSlot = GetSlotNumber(expectedId);
            bool needsUpgrade = source.WeaponId != expectedId
                || source.PresetRevision < CurrentPresetRevision
                || !string.Equals(source.WeaponCode, expectedCode, System.StringComparison.OrdinalIgnoreCase)
                || source.ArmorySlotNumber != expectedSlot
                || source.TracerVelocityMetersPerSec < 300f
                || source.HipLocalOffset.z < 0.36f
                || source.SprintToFireSeconds > 0.12f
                || (expectedId == WeaponId.SR7 && (source.OpticZoomFactor < 3.8f || source.AdsFov < 50f || Mathf.Abs(source.AdsEyeReliefZ - 0.107f) > 0.005f || Mathf.Abs(source.ViewmodelAdsFov - 42f) > 0.5f));

            if (!needsUpgrade)
            {
                return source;
            }

            if (ownedRuntimeClone == null)
            {
                ownedRuntimeClone = ScriptableObject.CreateInstance<WeaponDataSO>();
                ownedRuntimeClone.name = $"RuntimeV9_{expectedId}";
            }

            GameObject savedPrefab = source.ViewmodelPrefab;
            ApplyPreset(ownedRuntimeClone, expectedId);
            if (savedPrefab != null)
            {
                ownedRuntimeClone.ViewmodelPrefab = savedPrefab;
            }

            return ownedRuntimeClone;
        }

        // =====================================================================
        // [1] P45 — Starter Tactical Pistol (12rd, crisp semi-auto)
        // =====================================================================
        public static void ApplyM1911(WeaponDataSO data)
        {
            if (data == null) return;

            data.WeaponId = WeaponId.M1911;
            data.WeaponCode = "P45";
            data.DisplayName = "P45 TACTICAL";
            data.Category = WeaponCategory.Pistol;
            data.Slot = WeaponSlot.Secondary;
            data.ArmorySlotNumber = 1;
            data.ArmoryCost = 0;
            data.DefaultFireMode = FireMode.Semi;
            data.SupportsAutoToggle = false;

            data.BaseDamage = 42f;
            data.HeadshotMultiplier = 2.25f;
            data.LimbMultiplier = 0.80f;
            data.FalloffStartMeters = 18f;
            data.FalloffEndMeters = 48f;
            data.MinDamageMultiplier = 0.60f;
            data.EffectiveRange = 90f;
            data.HitImpulse = 14f;
            data.PelletsPerShot = 1;
            data.DestructibleDamageMultiplier = 1.0f;
            data.MaxPenetrations = 1;
            data.ArmorPenetration = 0.35f;
            data.TracerVelocityMetersPerSec = 360f;
            data.TracerStreakLengthMeters = 3.8f;

            data.RoundsPerMinute = 440f;
            data.MagazineSize = 12;
            data.StartingReserveAmmo = 60;
            data.MaxReserveAmmo = 84;
            data.TacticalReloadSeconds = 1.42f;
            data.EmptyReloadSeconds = 1.85f;
            data.EquipSeconds = 0.18f;
            data.SprintToFireSeconds = 0.055f;

            data.RecoilPitchMin = 1.48f;
            data.RecoilPitchMax = 1.92f;
            data.RecoilYawMin = -0.28f;
            data.RecoilYawMax = 0.28f;
            data.RecoilPattern = new[]
            {
                new Vector2(1.62f,  0.07f),
                new Vector2(1.72f, -0.09f),
                new Vector2(1.78f,  0.12f),
                new Vector2(1.66f, -0.10f)
            };
            data.RecoilSnappiness = 28f;
            data.RecoilRecoverySpeed = 14.5f;
            data.AdsRecoilMultiplier = 0.60f;

            data.VisualKickZ = 0.046f;
            data.VisualClimbDeg = 4.1f;
            data.VisualRollDeg = 0.85f;
            data.BoltBlowbackDistance = 0.042f;

            data.OpticType = OpticType.Iron;
            data.OpticZoomFactor = 1.08f;
            data.AdsFov = 70f;
            data.ViewmodelAdsFov = 64f;
            data.AdsEyeReliefZ = 0.340f;
            data.AdsTransitionSeconds = 0.105f;
            data.AdsMoveSpeedMultiplier = 0.72f;
            data.HipLocalOffset = new Vector3(0.152f, -0.162f, 0.410f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.048f, 0.278f);
            data.ReticleScale = 0.82f;
            data.HipSpreadDegrees = 1.25f;
            data.AdsSpreadDegrees = 0.14f;
            data.MoveSpreadDegrees = 0.72f;
            data.SprintSpreadDegrees = 2.2f;
            data.AirSpreadDegrees = 3.0f;
            data.SpreadPerShotDegrees = 0.45f;
            data.MaxSpreadDegrees = 4.2f;
            data.SpreadRecoveryPerSecond = 12.5f;

            data.PresetRevision = CurrentPresetRevision;
            data.HasDefaultLaserAttachment = false;
            data.TacStanceLocalOffset = new Vector3(-0.134f, 0.070f, -0.115f);
            data.TacStanceLocalEuler = new Vector3(0.0f, 0.0f, 38.0f);
            data.TacStanceFovZoomDeg = 8.0f;
            data.TacStanceSpreadMultiplier = 0.45f;
            data.TacStanceMoveSpeedMultiplier = 0.92f;
            data.TacStanceRecoilScale = 0.78f;

            data.MuzzleSocketName = "MuzzleSocket";
            data.EjectSocketName = "EjectSocket";
            data.OpticSightAnchorName = "OpticSightAnchor";
            data.BoltCarrierName = "Slide";
            data.MagazineName = "Magazine";
            data.LeftHandGripSocketName = "LeftHandGripSocket";
            data.RightHandGripSocketName = "RightHandGripSocket";
            data.FireSound = SoundEventId.ShotM1911;
            data.ReloadMagOutSound = SoundEventId.ReloadMagOut;
            data.ReloadMagInSound = SoundEventId.ReloadMagIn;
            data.ReloadBoltSound = SoundEventId.ReloadBoltRack;
            data.MuzzleLightIntensity = 3.6f;
            data.MuzzleLightRange = 5.5f;
        }

        // =====================================================================
        // [2] HC-50 — .50 Heavy Magnum Hand Cannon (7rd, 68 dmg, 2.2x HS one-tap)
        // =====================================================================
        public static void ApplyHC50(WeaponDataSO data)
        {
            if (data == null) return;

            data.WeaponId = WeaponId.HC50;
            data.WeaponCode = "HC50";
            data.DisplayName = "HC-50 MAGNUM";
            data.Category = WeaponCategory.Pistol;
            data.Slot = WeaponSlot.Secondary;
            data.ArmorySlotNumber = 2;
            data.ArmoryCost = 650;
            data.DefaultFireMode = FireMode.Semi;
            data.SupportsAutoToggle = false;

            data.BaseDamage = 68f;
            data.HeadshotMultiplier = 2.20f;
            data.LimbMultiplier = 0.82f;
            data.FalloffStartMeters = 24f;
            data.FalloffEndMeters = 62f;
            data.MinDamageMultiplier = 0.65f;
            data.EffectiveRange = 110f;
            data.HitImpulse = 26f;
            data.PelletsPerShot = 1;
            data.DestructibleDamageMultiplier = 1.60f;
            data.MaxPenetrations = 1;
            data.ArmorPenetration = 0.72f;
            data.TracerVelocityMetersPerSec = 390f;
            data.TracerStreakLengthMeters = 4.3f;

            data.RoundsPerMinute = 200f;
            data.MagazineSize = 7;
            data.StartingReserveAmmo = 42;
            data.MaxReserveAmmo = 63;
            data.TacticalReloadSeconds = 1.60f;
            data.EmptyReloadSeconds = 2.05f;
            data.EquipSeconds = 0.24f;
            data.SprintToFireSeconds = 0.065f;

            data.RecoilPitchMin = 3.15f;
            data.RecoilPitchMax = 3.85f;
            data.RecoilYawMin = -0.45f;
            data.RecoilYawMax = 0.45f;
            data.RecoilPattern = new[]
            {
                new Vector2(3.35f,  0.16f),
                new Vector2(3.55f, -0.18f),
                new Vector2(3.48f,  0.14f),
                new Vector2(3.62f, -0.15f)
            };
            data.RecoilSnappiness = 26f;
            data.RecoilRecoverySpeed = 11.5f;
            data.AdsRecoilMultiplier = 0.66f;

            data.VisualKickZ = 0.064f;
            data.VisualClimbDeg = 6.2f;
            data.VisualRollDeg = 1.65f;
            data.BoltBlowbackDistance = 0.054f;

            // Ultra-slim 1.8mm Micro Reflex + Tritium irons (OpticSightAnchor = 0, 0.0645, 0.092)
            data.OpticType = OpticType.RedDot;
            data.OpticZoomFactor = 1.12f;
            data.AdsFov = 68f;
            data.ViewmodelAdsFov = 63f;
            data.AdsEyeReliefZ = 0.295f;
            data.AdsTransitionSeconds = 0.12f;
            data.AdsMoveSpeedMultiplier = 0.68f;
            data.HipLocalOffset = new Vector3(0.155f, -0.160f, 0.415f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.0645f, 0.203f);
            data.ReticleScale = 0.80f;
            data.HipSpreadDegrees = 1.45f;
            data.AdsSpreadDegrees = 0.11f;
            data.MoveSpreadDegrees = 0.85f;
            data.SprintSpreadDegrees = 2.6f;
            data.AirSpreadDegrees = 3.6f;
            data.SpreadPerShotDegrees = 0.88f;
            data.MaxSpreadDegrees = 5.4f;
            data.SpreadRecoveryPerSecond = 10.5f;

            data.PresetRevision = CurrentPresetRevision;
            data.HasDefaultLaserAttachment = false;
            data.TacStanceLocalOffset = new Vector3(-0.135f, 0.062f, -0.150f);
            data.TacStanceLocalEuler = new Vector3(0.0f, 0.0f, 40.0f);
            data.TacStanceFovZoomDeg = 8.5f;
            data.TacStanceSpreadMultiplier = 0.46f;
            data.TacStanceMoveSpeedMultiplier = 0.91f;
            data.TacStanceRecoilScale = 0.78f;

            data.MuzzleSocketName = "MuzzleSocket";
            data.EjectSocketName = "EjectSocket";
            data.OpticSightAnchorName = "OpticSightAnchor";
            data.BoltCarrierName = "Slide";
            data.MagazineName = "Magazine";
            data.LeftHandGripSocketName = "LeftHandGripSocket";
            data.RightHandGripSocketName = "RightHandGripSocket";
            data.FireSound = SoundEventId.ShotM1911;
            data.ReloadMagOutSound = SoundEventId.ReloadMagOut;
            data.ReloadMagInSound = SoundEventId.ReloadMagIn;
            data.ReloadBoltSound = SoundEventId.ReloadBoltRack;
            data.MuzzleLightIntensity = 5.4f;
            data.MuzzleLightRange = 7.6f;
        }

        // =====================================================================
        // [3] PDW-7 — High-Mobility Tactical SMG (30rd, 900 RPM)
        // =====================================================================
        public static void ApplyMP7(WeaponDataSO data)
        {
            if (data == null) return;

            data.WeaponId = WeaponId.MP7;
            data.WeaponCode = "PDW7";
            data.DisplayName = "PDW-7 CQB";
            data.Category = WeaponCategory.SMG;
            data.Slot = WeaponSlot.Primary;
            data.ArmorySlotNumber = 3;
            data.ArmoryCost = 900;
            data.DefaultFireMode = FireMode.Auto;
            data.SupportsAutoToggle = true;

            data.BaseDamage = 25f;
            data.HeadshotMultiplier = 2.0f;
            data.LimbMultiplier = 0.78f;
            data.FalloffStartMeters = 18f;
            data.FalloffEndMeters = 48f;
            data.MinDamageMultiplier = 0.60f;
            data.EffectiveRange = 95f;
            data.HitImpulse = 10.5f;
            data.PelletsPerShot = 1;
            data.DestructibleDamageMultiplier = 1.05f;
            data.MaxPenetrations = 1;
            data.ArmorPenetration = 0.42f;
            data.TracerVelocityMetersPerSec = 400f;
            data.TracerStreakLengthMeters = 4.1f;

            data.RoundsPerMinute = 900f;
            data.MagazineSize = 30;
            data.StartingReserveAmmo = 150;
            data.MaxReserveAmmo = 210;
            data.TacticalReloadSeconds = 1.65f;
            data.EmptyReloadSeconds = 2.15f;
            data.EquipSeconds = 0.22f;
            data.SprintToFireSeconds = 0.055f;

            data.RecoilPitchMin = 0.66f;
            data.RecoilPitchMax = 0.96f;
            data.RecoilYawMin = -0.44f;
            data.RecoilYawMax = 0.44f;
            data.RecoilPattern = new[]
            {
                new Vector2(0.70f, -0.12f),
                new Vector2(0.76f, -0.18f),
                new Vector2(0.80f,  0.11f),
                new Vector2(0.84f,  0.22f),
                new Vector2(0.82f,  0.16f),
                new Vector2(0.78f, -0.14f),
                new Vector2(0.82f, -0.22f),
                new Vector2(0.80f,  0.10f),
                new Vector2(0.85f,  0.20f),
                new Vector2(0.78f, -0.11f)
            };
            data.RecoilSnappiness = 26f;
            data.RecoilRecoverySpeed = 13.5f;
            data.AdsRecoilMultiplier = 0.54f;

            data.VisualKickZ = 0.024f;
            data.VisualClimbDeg = 1.5f;
            data.VisualRollDeg = 0.95f;
            data.BoltBlowbackDistance = 0.034f;

            // Slim 1.8mm Micro Reflex (OpticSightAnchor = 0, 0.084, 0.018)
            data.OpticType = OpticType.RedDot;
            data.OpticZoomFactor = 1.16f;
            data.AdsFov = 66f;
            data.ViewmodelAdsFov = 63f;
            data.AdsEyeReliefZ = 0.250f;
            data.AdsTransitionSeconds = 0.115f;
            data.AdsMoveSpeedMultiplier = 0.68f;
            data.HipLocalOffset = new Vector3(0.172f, -0.170f, 0.395f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.084f, 0.232f);
            data.ReticleScale = 0.85f;
            data.HipSpreadDegrees = 1.12f;
            data.AdsSpreadDegrees = 0.19f;
            data.MoveSpreadDegrees = 0.62f;
            data.SprintSpreadDegrees = 2.0f;
            data.AirSpreadDegrees = 2.8f;
            data.SpreadPerShotDegrees = 0.21f;
            data.MaxSpreadDegrees = 4.5f;
            data.SpreadRecoveryPerSecond = 11.8f;

            data.PresetRevision = CurrentPresetRevision;
            data.HasDefaultLaserAttachment = true;
            data.TacStanceLocalOffset = new Vector3(-0.150f, 0.072f, -0.145f);
            data.TacStanceLocalEuler = new Vector3(0.0f, 0.0f, 46.0f);
            data.TacStanceFovZoomDeg = 9.0f;
            data.TacStanceSpreadMultiplier = 0.44f;
            data.TacStanceMoveSpeedMultiplier = 0.92f;
            data.TacStanceRecoilScale = 0.76f;

            data.MuzzleSocketName = "MuzzleSocket";
            data.EjectSocketName = "EjectSocket";
            data.OpticSightAnchorName = "OpticSightAnchor";
            data.BoltCarrierName = "BoltCarrier";
            data.MagazineName = "Magazine";
            data.LeftHandGripSocketName = "LeftHandGripSocket";
            data.RightHandGripSocketName = "RightHandGripSocket";
            data.FireSound = SoundEventId.ShotMP7;
            data.ReloadMagOutSound = SoundEventId.ReloadMagOut;
            data.ReloadMagInSound = SoundEventId.ReloadMagIn;
            data.ReloadBoltSound = SoundEventId.ReloadBoltRack;
            data.MuzzleLightIntensity = 2.8f;
            data.MuzzleLightRange = 4.6f;
        }

        // =====================================================================
        // [4] B12 — Breacher Pump Shotgun (8rd, 8 pellets, huge wall breach)
        // =====================================================================
        public static void ApplyM870(WeaponDataSO data)
        {
            if (data == null) return;

            data.WeaponId = WeaponId.M870;
            data.WeaponCode = "B12";
            data.DisplayName = "B12 BREACHER";
            data.Category = WeaponCategory.Shotgun;
            data.Slot = WeaponSlot.Breacher;
            data.ArmorySlotNumber = 4;
            data.ArmoryCost = 1100;
            data.DefaultFireMode = FireMode.Semi;
            data.SupportsAutoToggle = false;

            data.BaseDamage = 21f;
            data.HeadshotMultiplier = 1.65f;
            data.LimbMultiplier = 0.85f;
            data.FalloffStartMeters = 10f;
            data.FalloffEndMeters = 28f;
            data.MinDamageMultiplier = 0.34f;
            data.EffectiveRange = 50f;
            data.HitImpulse = 34f;
            data.PelletsPerShot = 8;
            data.DestructibleDamageMultiplier = 3.4f;
            data.MaxPenetrations = 1;
            data.ArmorPenetration = 0.40f;
            data.TracerVelocityMetersPerSec = 340f;
            data.TracerStreakLengthMeters = 3.2f;

            data.RoundsPerMinute = 96f;
            data.MagazineSize = 8;
            data.StartingReserveAmmo = 40;
            data.MaxReserveAmmo = 56;
            data.TacticalReloadSeconds = 1.90f;
            data.EmptyReloadSeconds = 2.35f;
            data.EquipSeconds = 0.30f;
            data.SprintToFireSeconds = 0.070f;

            data.RecoilPitchMin = 3.60f;
            data.RecoilPitchMax = 4.40f;
            data.RecoilYawMin = -0.80f;
            data.RecoilYawMax = 0.80f;
            data.RecoilPattern = new[]
            {
                new Vector2(3.85f,  0.32f),
                new Vector2(4.10f, -0.36f),
                new Vector2(3.95f,  0.26f),
                new Vector2(4.20f, -0.30f)
            };
            data.RecoilSnappiness = 25f;
            data.RecoilRecoverySpeed = 10.5f;
            data.AdsRecoilMultiplier = 0.66f;

            data.VisualKickZ = 0.056f;
            data.VisualClimbDeg = 5.0f;
            data.VisualRollDeg = 2.0f;
            data.BoltBlowbackDistance = 0.085f;

            data.OpticType = OpticType.RedDot;
            data.OpticZoomFactor = 1.14f;
            data.AdsFov = 67f;
            data.ViewmodelAdsFov = 63f;
            data.AdsEyeReliefZ = 0.300f;
            data.AdsTransitionSeconds = 0.135f;
            data.AdsMoveSpeedMultiplier = 0.60f;
            data.HipLocalOffset = new Vector3(0.188f, -0.188f, 0.430f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.082f, 0.285f);
            data.ReticleScale = 0.90f;
            data.HipSpreadDegrees = 3.65f;
            data.AdsSpreadDegrees = 2.15f;
            data.MoveSpreadDegrees = 1.05f;
            data.SprintSpreadDegrees = 3.1f;
            data.AirSpreadDegrees = 4.0f;
            data.SpreadPerShotDegrees = 1.15f;
            data.MaxSpreadDegrees = 7.0f;
            data.SpreadRecoveryPerSecond = 9.2f;

            data.PresetRevision = CurrentPresetRevision;
            data.HasDefaultLaserAttachment = false;
            data.TacStanceLocalOffset = new Vector3(-0.164f, 0.084f, -0.145f);
            data.TacStanceLocalEuler = new Vector3(0.0f, 0.0f, 46.0f);
            data.TacStanceFovZoomDeg = 8.5f;
            data.TacStanceSpreadMultiplier = 0.52f;
            data.TacStanceMoveSpeedMultiplier = 0.90f;
            data.TacStanceRecoilScale = 0.80f;

            data.MuzzleSocketName = "MuzzleSocket";
            data.EjectSocketName = "EjectSocket";
            data.OpticSightAnchorName = "OpticSightAnchor";
            data.BoltCarrierName = "PumpForend";
            data.MagazineName = "Shell_Live";
            data.LeftHandGripSocketName = "LeftHandGripSocket";
            data.RightHandGripSocketName = "RightHandGripSocket";
            data.FireSound = SoundEventId.ShotM870;
            data.ReloadMagOutSound = SoundEventId.ShotgunShellInsert;
            data.ReloadMagInSound = SoundEventId.ShotgunShellInsert;
            data.ReloadBoltSound = SoundEventId.ShotgunPump;
            data.MuzzleLightIntensity = 6.2f;
            data.MuzzleLightRange = 8.5f;
        }

        // =====================================================================
        // [5] VX-4 — 5.56 Assault Rifle with Sleek Micro Red Dot (1.18x)
        // =====================================================================
        public static void ApplyM4A1(WeaponDataSO data)
        {
            if (data == null) return;

            data.WeaponId = WeaponId.M4A1;
            data.WeaponCode = "VX4";
            data.DisplayName = "VX-4 TACTICAL";
            data.Category = WeaponCategory.AssaultRifle;
            data.Slot = WeaponSlot.Primary;
            data.ArmorySlotNumber = 5;
            data.ArmoryCost = 1400;
            data.DefaultFireMode = FireMode.Auto;
            data.SupportsAutoToggle = true;

            data.BaseDamage = 32f;
            data.HeadshotMultiplier = 2.0f;
            data.LimbMultiplier = 0.75f;
            data.FalloffStartMeters = 30f;
            data.FalloffEndMeters = 72f;
            data.MinDamageMultiplier = 0.70f;
            data.EffectiveRange = 135f;
            data.HitImpulse = 15.5f;
            data.PelletsPerShot = 1;
            data.DestructibleDamageMultiplier = 1.15f;
            data.MaxPenetrations = 1;
            data.ArmorPenetration = 0.55f;
            data.TracerVelocityMetersPerSec = 560f;
            data.TracerStreakLengthMeters = 5.0f;

            data.RoundsPerMinute = 750f;
            data.MagazineSize = 30;
            data.StartingReserveAmmo = 150;
            data.MaxReserveAmmo = 210;
            data.TacticalReloadSeconds = 1.85f;
            data.EmptyReloadSeconds = 2.35f;
            data.EquipSeconds = 0.26f;
            data.SprintToFireSeconds = 0.065f;

            data.RecoilPitchMin = 0.96f;
            data.RecoilPitchMax = 1.30f;
            data.RecoilYawMin = -0.42f;
            data.RecoilYawMax = 0.44f;
            data.RecoilPattern = new[]
            {
                new Vector2(0.98f,  0.11f),
                new Vector2(1.08f,  0.20f),
                new Vector2(1.14f,  0.16f),
                new Vector2(1.18f, -0.09f),
                new Vector2(1.20f, -0.24f),
                new Vector2(1.12f, -0.20f),
                new Vector2(1.10f,  0.13f),
                new Vector2(1.16f,  0.26f),
                new Vector2(1.12f,  0.14f),
                new Vector2(1.08f, -0.16f),
                new Vector2(1.10f, -0.24f),
                new Vector2(1.04f,  0.08f)
            };
            data.RecoilSnappiness = 24f;
            data.RecoilRecoverySpeed = 12.0f;
            data.AdsRecoilMultiplier = 0.56f;

            data.VisualKickZ = 0.033f;
            data.VisualClimbDeg = 2.0f;
            data.VisualRollDeg = 0.90f;
            data.BoltBlowbackDistance = 0.048f;

            // Sleek 1.8mm open-frame Micro Red Dot (OpticSightAnchor = 0, 0.088, 0.018; crisp natural 26.5cm eye-relief!)
            data.OpticType = OpticType.RedDot;
            data.OpticZoomFactor = 1.18f;
            data.AdsFov = 66f;
            data.ViewmodelAdsFov = 63f;
            data.AdsEyeReliefZ = 0.265f;
            data.AdsTransitionSeconds = 0.125f;
            data.AdsMoveSpeedMultiplier = 0.58f;
            data.HipLocalOffset = new Vector3(0.180f, -0.178f, 0.425f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.088f, 0.247f);
            data.ReticleScale = 0.82f;
            data.HipSpreadDegrees = 1.65f;
            data.AdsSpreadDegrees = 0.12f;
            data.MoveSpreadDegrees = 0.98f;
            data.SprintSpreadDegrees = 2.9f;
            data.AirSpreadDegrees = 3.7f;
            data.SpreadPerShotDegrees = 0.32f;
            data.MaxSpreadDegrees = 5.8f;
            data.SpreadRecoveryPerSecond = 10.2f;

            data.PresetRevision = CurrentPresetRevision;
            data.HasDefaultLaserAttachment = true;
            data.TacStanceLocalOffset = new Vector3(-0.154f, 0.076f, -0.163f);
            data.TacStanceLocalEuler = new Vector3(0.0f, 0.0f, 48.0f);
            data.TacStanceFovZoomDeg = 10.5f;
            data.TacStanceSpreadMultiplier = 0.46f;
            data.TacStanceMoveSpeedMultiplier = 0.90f;
            data.TacStanceRecoilScale = 0.78f;

            data.MuzzleSocketName = "MuzzleSocket";
            data.EjectSocketName = "EjectSocket";
            data.OpticSightAnchorName = "OpticSightAnchor";
            data.BoltCarrierName = "BoltCarrier";
            data.MagazineName = "Magazine";
            data.LeftHandGripSocketName = "LeftHandGripSocket";
            data.RightHandGripSocketName = "RightHandGripSocket";
            data.FireSound = SoundEventId.ShotM4A1;
            data.ReloadMagOutSound = SoundEventId.ReloadMagOut;
            data.ReloadMagInSound = SoundEventId.ReloadMagIn;
            data.ReloadBoltSound = SoundEventId.ReloadBoltRack;
            data.MuzzleLightIntensity = 4.6f;
            data.MuzzleLightRange = 6.8f;
        }

        // =====================================================================
        // [6] KR-76 — 7.62 Heavy Assault Rifle (30rd, 600 RPM, 38 dmg, high pen)
        // =====================================================================
        public static void ApplyKR76(WeaponDataSO data)
        {
            if (data == null) return;

            data.WeaponId = WeaponId.KR76;
            data.WeaponCode = "KR76";
            data.DisplayName = "KR-76 HEAVY AR";
            data.Category = WeaponCategory.AssaultRifle;
            data.Slot = WeaponSlot.Primary;
            data.ArmorySlotNumber = 6;
            data.ArmoryCost = 1600;
            data.DefaultFireMode = FireMode.Auto;
            data.SupportsAutoToggle = true;

            data.BaseDamage = 38f;
            data.HeadshotMultiplier = 2.10f;
            data.LimbMultiplier = 0.78f;
            data.FalloffStartMeters = 34f;
            data.FalloffEndMeters = 80f;
            data.MinDamageMultiplier = 0.74f;
            data.EffectiveRange = 145f;
            data.HitImpulse = 20f;
            data.PelletsPerShot = 1;
            data.DestructibleDamageMultiplier = 1.45f;
            data.MaxPenetrations = 2;
            data.ArmorPenetration = 0.78f;
            data.TracerVelocityMetersPerSec = 550f;
            data.TracerStreakLengthMeters = 5.2f;

            data.RoundsPerMinute = 600f;
            data.MagazineSize = 30;
            data.StartingReserveAmmo = 150;
            data.MaxReserveAmmo = 210;
            data.TacticalReloadSeconds = 2.00f;
            data.EmptyReloadSeconds = 2.60f;
            data.EquipSeconds = 0.28f;
            data.SprintToFireSeconds = 0.072f;

            data.RecoilPitchMin = 1.38f;
            data.RecoilPitchMax = 1.82f;
            data.RecoilYawMin = -0.58f;
            data.RecoilYawMax = 0.62f;
            data.RecoilPattern = new[]
            {
                new Vector2(1.42f,  0.18f),
                new Vector2(1.56f,  0.28f),
                new Vector2(1.64f,  0.22f),
                new Vector2(1.68f, -0.16f),
                new Vector2(1.72f, -0.34f),
                new Vector2(1.60f, -0.28f),
                new Vector2(1.58f,  0.20f),
                new Vector2(1.66f,  0.34f),
                new Vector2(1.62f,  0.18f),
                new Vector2(1.54f, -0.22f)
            };
            data.RecoilSnappiness = 23f;
            data.RecoilRecoverySpeed = 10.8f;
            data.AdsRecoilMultiplier = 0.60f;

            data.VisualKickZ = 0.044f;
            data.VisualClimbDeg = 2.95f;
            data.VisualRollDeg = 1.25f;
            data.BoltBlowbackDistance = 0.082f;

            // Slim 1.8mm open Micro Reflex (OpticSightAnchor = 0, 0.084, 0.018)
            data.OpticType = OpticType.RedDot;
            data.OpticZoomFactor = 1.18f;
            data.AdsFov = 66f;
            data.ViewmodelAdsFov = 63f;
            data.AdsEyeReliefZ = 0.265f;
            data.AdsTransitionSeconds = 0.135f;
            data.AdsMoveSpeedMultiplier = 0.55f;
            data.HipLocalOffset = new Vector3(0.182f, -0.178f, 0.425f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.084f, 0.247f);
            data.ReticleScale = 0.84f;
            data.HipSpreadDegrees = 1.85f;
            data.AdsSpreadDegrees = 0.14f;
            data.MoveSpreadDegrees = 1.15f;
            data.SprintSpreadDegrees = 3.2f;
            data.AirSpreadDegrees = 4.1f;
            data.SpreadPerShotDegrees = 0.42f;
            data.MaxSpreadDegrees = 6.6f;
            data.SpreadRecoveryPerSecond = 9.4f;

            data.PresetRevision = CurrentPresetRevision;
            data.HasDefaultLaserAttachment = true;
            data.TacStanceLocalOffset = new Vector3(-0.157f, 0.076f, -0.161f);
            data.TacStanceLocalEuler = new Vector3(0.0f, 0.0f, 47.0f);
            data.TacStanceFovZoomDeg = 11.0f;
            data.TacStanceSpreadMultiplier = 0.46f;
            data.TacStanceMoveSpeedMultiplier = 0.89f;
            data.TacStanceRecoilScale = 0.78f;

            data.MuzzleSocketName = "MuzzleSocket";
            data.EjectSocketName = "EjectSocket";
            data.OpticSightAnchorName = "OpticSightAnchor";
            data.BoltCarrierName = "BoltCarrier";
            data.MagazineName = "Magazine";
            data.LeftHandGripSocketName = "LeftHandGripSocket";
            data.RightHandGripSocketName = "RightHandGripSocket";
            data.FireSound = SoundEventId.ShotM4A1;
            data.ReloadMagOutSound = SoundEventId.ReloadMagOut;
            data.ReloadMagInSound = SoundEventId.ReloadMagIn;
            data.ReloadBoltSound = SoundEventId.ReloadBoltRack;
            data.MuzzleLightIntensity = 5.4f;
            data.MuzzleLightRange = 7.5f;
        }

        // =====================================================================
        // [7] MG-55 — Squad LMG (75rd box mag, 720 RPM, sustained wall-shredder)
        // =====================================================================
        public static void ApplyMG55(WeaponDataSO data)
        {
            if (data == null) return;

            data.WeaponId = WeaponId.MG55;
            data.WeaponCode = "MG55";
            data.DisplayName = "MG-55 SQUAD LMG";
            data.Category = WeaponCategory.LMG;
            data.Slot = WeaponSlot.Primary;
            data.ArmorySlotNumber = 7;
            data.ArmoryCost = 2100;
            data.DefaultFireMode = FireMode.Auto;
            data.SupportsAutoToggle = false;

            data.BaseDamage = 34f;
            data.HeadshotMultiplier = 1.90f;
            data.LimbMultiplier = 0.78f;
            data.FalloffStartMeters = 32f;
            data.FalloffEndMeters = 78f;
            data.MinDamageMultiplier = 0.72f;
            data.EffectiveRange = 140f;
            data.HitImpulse = 19f;
            data.PelletsPerShot = 1;
            data.DestructibleDamageMultiplier = 1.75f;
            data.MaxPenetrations = 2;
            data.ArmorPenetration = 0.72f;
            data.TracerVelocityMetersPerSec = 540f;
            data.TracerStreakLengthMeters = 5.4f;

            data.RoundsPerMinute = 720f;
            data.MagazineSize = 75;
            data.StartingReserveAmmo = 150;
            data.MaxReserveAmmo = 225;
            data.TacticalReloadSeconds = 2.60f;
            data.EmptyReloadSeconds = 3.20f;
            data.EquipSeconds = 0.36f;
            data.SprintToFireSeconds = 0.095f;

            data.RecoilPitchMin = 1.10f;
            data.RecoilPitchMax = 1.48f;
            data.RecoilYawMin = -0.62f;
            data.RecoilYawMax = 0.62f;
            data.RecoilPattern = new[]
            {
                new Vector2(1.18f,  0.22f),
                new Vector2(1.26f,  0.34f),
                new Vector2(1.30f, -0.20f),
                new Vector2(1.34f, -0.36f),
                new Vector2(1.24f,  0.26f),
                new Vector2(1.28f,  0.38f),
                new Vector2(1.22f, -0.30f),
                new Vector2(1.20f, -0.18f)
            };
            data.RecoilSnappiness = 20f;
            data.RecoilRecoverySpeed = 9.5f;
            data.AdsRecoilMultiplier = 0.58f;

            data.VisualKickZ = 0.038f;
            data.VisualClimbDeg = 2.35f;
            data.VisualRollDeg = 1.35f;
            data.BoltBlowbackDistance = 0.068f;

            // Slim 2.0mm Micro Reflex on feed cover (OpticSightAnchor = 0, 0.090, 0.018)
            data.OpticType = OpticType.RedDot;
            data.OpticZoomFactor = 1.20f;
            data.AdsFov = 65f;
            data.ViewmodelAdsFov = 62f;
            data.AdsEyeReliefZ = 0.270f;
            data.AdsTransitionSeconds = 0.180f;
            data.AdsMoveSpeedMultiplier = 0.46f;
            data.HipLocalOffset = new Vector3(0.190f, -0.188f, 0.435f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.090f, 0.252f);
            data.ReticleScale = 0.84f;
            data.HipSpreadDegrees = 2.45f;
            data.AdsSpreadDegrees = 0.24f;
            data.MoveSpreadDegrees = 1.55f;
            data.SprintSpreadDegrees = 3.8f;
            data.AirSpreadDegrees = 4.8f;
            data.SpreadPerShotDegrees = 0.30f;
            data.MaxSpreadDegrees = 7.2f;
            data.SpreadRecoveryPerSecond = 8.4f;

            data.PresetRevision = CurrentPresetRevision;
            data.HasDefaultLaserAttachment = true;
            data.TacStanceLocalOffset = new Vector3(-0.164f, 0.076f, -0.160f);
            data.TacStanceLocalEuler = new Vector3(0.0f, 0.0f, 45.0f);
            data.TacStanceFovZoomDeg = 11.0f;
            data.TacStanceSpreadMultiplier = 0.50f;
            data.TacStanceMoveSpeedMultiplier = 0.88f;
            data.TacStanceRecoilScale = 0.76f;

            data.MuzzleSocketName = "MuzzleSocket";
            data.EjectSocketName = "EjectSocket";
            data.OpticSightAnchorName = "OpticSightAnchor";
            data.BoltCarrierName = "BoltCarrier";
            data.MagazineName = "Magazine";
            data.LeftHandGripSocketName = "LeftHandGripSocket";
            data.RightHandGripSocketName = "RightHandGripSocket";
            data.FireSound = SoundEventId.ShotEnemyLMG;
            data.ReloadMagOutSound = SoundEventId.ReloadMagOut;
            data.ReloadMagInSound = SoundEventId.ReloadMagIn;
            data.ReloadBoltSound = SoundEventId.ReloadBoltRack;
            data.MuzzleLightIntensity = 5.8f;
            data.MuzzleLightRange = 8.2f;
        }

        // =====================================================================
        // [8] SR-7 — Precision Sniper Rifle (10rd, 92 dmg, 2.5x HS helmet pen, 4.0x/8.0x Optical Scope)
        // =====================================================================
        public static void ApplySR7(WeaponDataSO data)
        {
            if (data == null) return;

            data.WeaponId = WeaponId.SR7;
            data.WeaponCode = "SR7";
            data.DisplayName = "SR-7 MARKSMAN";
            data.Category = WeaponCategory.Sniper;
            data.Slot = WeaponSlot.Primary;
            data.ArmorySlotNumber = 8;
            data.ArmoryCost = 2400;
            data.DefaultFireMode = FireMode.Semi;
            data.SupportsAutoToggle = false;

            data.BaseDamage = 92f;
            data.HeadshotMultiplier = 2.50f;
            data.LimbMultiplier = 0.80f;
            data.FalloffStartMeters = 65f;
            data.FalloffEndMeters = 150f;
            data.MinDamageMultiplier = 0.85f;
            data.EffectiveRange = 220f;
            data.HitImpulse = 38f;
            data.PelletsPerShot = 1;
            data.DestructibleDamageMultiplier = 2.25f;
            data.MaxPenetrations = 2;
            data.ArmorPenetration = 0.98f;
            data.TracerVelocityMetersPerSec = 720f;
            data.TracerStreakLengthMeters = 6.4f;

            data.RoundsPerMinute = 88f;
            data.MagazineSize = 10;
            data.StartingReserveAmmo = 40;
            data.MaxReserveAmmo = 60;
            data.TacticalReloadSeconds = 2.10f;
            data.EmptyReloadSeconds = 2.70f;
            data.EquipSeconds = 0.34f;
            data.SprintToFireSeconds = 0.085f;

            data.RecoilPitchMin = 3.40f;
            data.RecoilPitchMax = 4.10f;
            data.RecoilYawMin = -0.35f;
            data.RecoilYawMax = 0.35f;
            data.RecoilPattern = new[]
            {
                new Vector2(3.65f,  0.12f),
                new Vector2(3.80f, -0.14f),
                new Vector2(3.72f,  0.10f),
                new Vector2(3.85f, -0.12f)
            };
            data.RecoilSnappiness = 24f;
            data.RecoilRecoverySpeed = 9.5f;
            data.AdsRecoilMultiplier = 0.62f;

            data.VisualKickZ = 0.062f;
            data.VisualClimbDeg = 4.6f;
            data.VisualRollDeg = 1.4f;
            data.BoltBlowbackDistance = 0.072f;

            // True 3D Dual-Render PiP Optical Sniper Scope (OpticSightAnchor = 0, 0.091, -0.056; LensRadius = 0.023m;
            // ViewmodelAdsFov = 42 deg + AdsEyeReliefZ = 0.107m -> exact 56.0% inner glass / 61.8% outer rim height, zero near-clip!
            // MainCamera stays un-zoomed 66 deg focus pull while ScopeRenderCamera magnifies 4.0x/8.0x inside the glass!)
            data.OpticType = OpticType.MagnifiedScope;
            data.OpticZoomFactor = 4.0f;
            data.AdsFov = 66.0f;
            data.ViewmodelAdsFov = 42f;
            data.AdsEyeReliefZ = 0.107f;
            data.AdsTransitionSeconds = 0.22f;
            data.AdsMoveSpeedMultiplier = 0.48f;
            data.HipLocalOffset = new Vector3(0.186f, -0.184f, 0.435f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.091f, 0.163f);
            data.ReticleScale = 0.78f;
            data.HipSpreadDegrees = 3.40f;
            data.AdsSpreadDegrees = 0.02f;
            data.MoveSpreadDegrees = 1.65f;
            data.SprintSpreadDegrees = 4.2f;
            data.AirSpreadDegrees = 5.4f;
            data.SpreadPerShotDegrees = 1.25f;
            data.MaxSpreadDegrees = 7.5f;
            data.SpreadRecoveryPerSecond = 8.5f;

            data.PresetRevision = CurrentPresetRevision;
            data.HasDefaultLaserAttachment = true;
            data.TacStanceLocalOffset = new Vector3(-0.164f, 0.078f, -0.193f);
            data.TacStanceLocalEuler = new Vector3(0.0f, 0.0f, 49.0f);
            data.TacStanceFovZoomDeg = 12.0f;
            data.TacStanceSpreadMultiplier = 0.42f;
            data.TacStanceMoveSpeedMultiplier = 0.88f;
            data.TacStanceRecoilScale = 0.80f;

            data.MuzzleSocketName = "MuzzleSocket";
            data.EjectSocketName = "EjectSocket";
            data.OpticSightAnchorName = "OpticSightAnchor";
            data.BoltCarrierName = "BoltCarrier";
            data.MagazineName = "Magazine";
            data.LeftHandGripSocketName = "LeftHandGripSocket";
            data.RightHandGripSocketName = "RightHandGripSocket";
            data.FireSound = SoundEventId.ShotM4A1;
            data.ReloadMagOutSound = SoundEventId.ReloadMagOut;
            data.ReloadMagInSound = SoundEventId.ReloadMagIn;
            data.ReloadBoltSound = SoundEventId.ReloadBoltRack;
            data.MuzzleLightIntensity = 6.5f;
            data.MuzzleLightRange = 9.0f;
        }
    }
}

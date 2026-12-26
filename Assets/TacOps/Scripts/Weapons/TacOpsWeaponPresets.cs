using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Weapons
{
    /// <summary>
    /// Deterministic tactical weapon tuning presets for the 10-gun TacOps arsenal:
    /// Used both by Editor wiring builders to bake WeaponDataSO .asset files and as runtime fallbacks.
    /// </summary>
    public static class TacOpsWeaponPresets
    {
        public const int CurrentPresetRevision = 19;

        public static readonly WeaponId[] ArsenalSlotOrder =
        {
            WeaponId.M1911, // [1] P45  — Starter Tactical Pistol
            WeaponId.HC50,  // [2] HC-50 — .50 Heavy Hand Cannon
            WeaponId.MP7,   // [3] PDW-7 — High-Mobility Tactical SMG
            WeaponId.M870,  // [4] B12  — 8-Shell Breacher Shotgun
            WeaponId.M4A1,  // [5] VX-4 — 5.56 Assault Rifle (Micro Red Dot)
            WeaponId.KR76,  // [6] KR-76 — 7.62 Heavy Assault Rifle
            WeaponId.MG55,  // [7] MG-55 — 75rd Squad LMG
            WeaponId.SR7,
            WeaponId.Chigurh,
            WeaponId.Oryx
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

        // Stable audio bank IDs are independent of the player-facing model names.
        public static string GetWeaponCode(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return "P45";
                case WeaponId.HC50:  return "HC50";
                case WeaponId.MP7:   return "PDW7";
                case WeaponId.Chigurh:
                case WeaponId.M870:  return "B12";
                case WeaponId.M4A1:  return "VX4";
                case WeaponId.KR76:  return "KR76";
                case WeaponId.MG55:  return "MG55";
                case WeaponId.Oryx:
                case WeaponId.SR7:   return "SR7";
                default:             return "VX4";
            }
        }

        public static string GetShortTag(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911:    return "WK-11";
                case WeaponId.M870:     return "11-87 P";
                case WeaponId.Chigurh:  return "11-87 C";
                case WeaponId.Oryx:     return "SRM-12";
                case WeaponId.None: return "—";
                default: return GetCleanDisplayName(weaponId);
            }
        }

        // Model labels follow the eight W_ prefabs in TacticalShooterPack.
        public static string GetCleanDisplayName(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:     return "TR15";
                case WeaponId.MP7:      return "MKR9";
                case WeaponId.M1911:    return "WK-11 Viper";
                case WeaponId.Oryx:     return "Oryx SRM-12";
                case WeaponId.Chigurh:  return "Herrington 11-87 Chigurh";
                case WeaponId.M870:     return "Herrington 11-87 Police";
                case WeaponId.KR76:     return "AK105";
                case WeaponId.MG55:     return "MX68";
                case WeaponId.SR7:      return "Mk14EBR";
                case WeaponId.HC50:     return "R08";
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
                case WeaponId.Oryx:
                case WeaponId.SR7:
                    return true;
                case WeaponId.M1911:
                case WeaponId.HC50:
                case WeaponId.Chigurh:
                case WeaponId.M870:
                default:
                    return false;
            }
        }

        public static string GetOpticBadgeText(WeaponId weaponId, bool isChinese)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return isChinese ? "氚光机械瞄具 1.08x" : "TRITIUM IRONS 1.08x";
                case WeaponId.HC50:  return isChinese ? "微型红点 1.12x" : "MICRO REFLEX 1.12x";
                case WeaponId.MP7:   return isChinese ? "开放反射红点 1.15x · 消音" : "OPEN REFLEX 1.15x · SUPP";
                case WeaponId.Chigurh:
                case WeaponId.M870:  return isChinese ? "霰弹鬼环红点 1.12x" : "GHOST-RING RDS 1.12x";
                case WeaponId.M4A1:  return isChinese ? "全息圈点瞄镜 1.24x" : "TACTICAL HOLO 1.24x";
                case WeaponId.KR76:  return isChinese ? "中距棱镜瞄镜 1.72x" : "PRISM CHEVRON 1.72x";
                case WeaponId.MG55:  return isChinese ? "重甲宽窗瞄镜 1.32x" : "ARMORED WIDE-HOLO 1.32x";
                case WeaponId.Oryx:
                case WeaponId.SR7:   return isChinese ? "双渲光学狙击镜 4x/8x" : "PIP OPTICAL SCOPE 4x/8x";
                default:             return isChinese ? "战术红点 1.15x" : "RED DOT 1.15x";
            }
        }

        public static WeaponCategory GetCategory(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911:
                case WeaponId.HC50:  return WeaponCategory.Pistol;
                case WeaponId.MP7:   return WeaponCategory.SMG;
                case WeaponId.Chigurh:
                case WeaponId.M870:  return WeaponCategory.Shotgun;
                case WeaponId.MG55:  return WeaponCategory.LMG;
                case WeaponId.Oryx:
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

        public static OpticType ResolveEffectiveOpticType(WeaponDataSO data, OpticAttachment attachment)
        {
            switch (attachment)
            {
                case OpticAttachment.IronSights:  return OpticType.Iron;
                case OpticAttachment.MicroReflex: return OpticType.RedDot;
                case OpticAttachment.TacticalHolo:
                case OpticAttachment.Prism172x:   return OpticType.Holo;
                case OpticAttachment.Default:
                default:
                    return data != null ? data.OpticType : OpticType.RedDot;
            }
        }

        public static float ResolveEffectiveOpticZoom(WeaponDataSO data, OpticAttachment attachment, bool highZoom = false)
        {
            switch (attachment)
            {
                case OpticAttachment.IronSights:  return 1.08f;
                case OpticAttachment.MicroReflex: return 1.15f;
                case OpticAttachment.TacticalHolo:return 1.25f;
                case OpticAttachment.Prism172x:   return 1.72f;
                case OpticAttachment.Default:
                default:
                    if (data != null && (data.OpticType == OpticType.MagnifiedScope || data.WeaponId == WeaponId.SR7))
                    {
                        return highZoom ? 8.0f : 4.0f;
                    }
                    return data != null ? Mathf.Clamp(data.OpticZoomFactor, 1.0f, 8.5f) : 1.18f;
            }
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
                case WeaponId.Chigurh:
                    damageNorm = .90f; fireRateNorm = .25f; magNorm = .15f; velocityNorm = .47f;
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
                case WeaponId.Oryx:
                    damageNorm = 1f; fireRateNorm = .08f; magNorm = .10f; velocityNorm = 1f;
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
                case WeaponId.Chigurh:
                    ApplyM870(data);
                    data.WeaponId = weaponId;
                    data.ArmorySlotNumber = GetSlotNumber(weaponId);
                    data.DisplayName = GetCleanDisplayName(weaponId);
                    data.BaseDamage = 20f;
                    data.RoundsPerMinute = 122f;
                    data.MagazineSize = 6;
                    data.StartingReserveAmmo = 36;
                    data.MaxReserveAmmo = 54;
                    break;
                case WeaponId.Oryx:
                    ApplySR7(data);
                    data.WeaponId = weaponId;
                    data.ArmorySlotNumber = GetSlotNumber(weaponId);
                    data.DisplayName = GetCleanDisplayName(weaponId);
                    data.BaseDamage = 118f;
                    data.RoundsPerMinute = 43f;
                    data.MagazineSize = 5;
                    data.StartingReserveAmmo = 25;
                    data.MaxReserveAmmo = 40;
                    data.TacticalReloadSeconds = 2.6f;
                    data.EmptyReloadSeconds = 3.15f;
                    data.EquipSeconds = .44f;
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
            data.DisplayName = GetCleanDisplayName(data.WeaponId);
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
            data.SupportsIncrementalShellReload = false;

            data.RecoilPitchMin = 1.48f;
            data.RecoilPitchMax = 1.92f;
            data.RecoilYawMin = -0.34f;
            data.RecoilYawMax = 0.40f;
            data.RecoilPattern = new[]
            {
                new Vector2(1.58f,  0.22f),
                new Vector2(1.74f, -0.14f),
                new Vector2(1.82f,  0.28f),
                new Vector2(1.68f, -0.20f),
                new Vector2(1.76f,  0.18f),
                new Vector2(1.64f, -0.24f)
            };
            data.RecoilHorizontalDriftScale = 0.90f;
            data.RecoilSnappiness = 28f;
            data.RecoilRecoverySpeed = 15.5f;
            data.AdsRecoilMultiplier = 0.60f;

            data.VisualKickZ = 0.046f;
            data.VisualClimbDeg = 4.1f;
            data.VisualRollDeg = 0.85f;
            data.BoltBlowbackDistance = 0.042f;

            // Slightly pushed eye relief + tighter VM ADS FOV eliminates minor left-cuff edge sliver cleanly
            data.OpticType = OpticType.Iron;
            data.OpticZoomFactor = 1.08f;
            data.AdsFov = 70f;
            data.ViewmodelAdsFov = 58f;
            data.AdsEyeReliefZ = 0.358f;
            data.AdsTransitionSeconds = 0.105f;
            data.AdsMoveSpeedMultiplier = 0.72f;
            data.HipLocalOffset = new Vector3(0.152f, -0.162f, 0.410f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.048f, 0.296f);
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
            data.AllowOpticAttachment = true;
            data.AllowMuzzleAttachment = true;
            data.AllowUnderbarrelAttachment = true;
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
            data.DisplayName = GetCleanDisplayName(data.WeaponId);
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
            data.SupportsIncrementalShellReload = false;

            data.RecoilPitchMin = 3.15f;
            data.RecoilPitchMax = 3.85f;
            data.RecoilYawMin = -0.52f;
            data.RecoilYawMax = 0.62f;
            data.RecoilPattern = new[]
            {
                new Vector2(3.30f,  0.48f),
                new Vector2(3.62f, -0.26f),
                new Vector2(3.48f,  0.54f),
                new Vector2(3.70f, -0.34f),
                new Vector2(3.52f,  0.40f)
            };
            data.RecoilHorizontalDriftScale = 1.12f;
            data.RecoilSnappiness = 26f;
            data.RecoilRecoverySpeed = 11.4f;
            data.AdsRecoilMultiplier = 0.65f;

            data.VisualKickZ = 0.064f;
            data.VisualClimbDeg = 6.2f;
            data.VisualRollDeg = 1.65f;
            data.BoltBlowbackDistance = 0.054f;

            // Ultra-slim 1.8mm Micro Reflex + Tritium irons — eye-relief pushed out to 37.6cm & tighter VM FOV eliminates left-wrist sliver
            data.OpticType = OpticType.RedDot;
            data.OpticZoomFactor = 1.12f;
            data.AdsFov = 68f;
            data.ViewmodelAdsFov = 57f;
            data.AdsEyeReliefZ = 0.376f;
            data.AdsTransitionSeconds = 0.12f;
            data.AdsMoveSpeedMultiplier = 0.68f;
            data.HipLocalOffset = new Vector3(0.155f, -0.160f, 0.415f);
            data.AdsLocalOffset = new Vector3(0.0f, -0.0645f, 0.284f);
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
            data.AllowOpticAttachment = true;
            data.AllowMuzzleAttachment = true;
            data.AllowUnderbarrelAttachment = true;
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
            data.DisplayName = GetCleanDisplayName(data.WeaponId);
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
            data.SupportsIncrementalShellReload = false;

            // Signature PDW-7 rapid CQB S-sway: agile initial left pull -> sweeping right ribbon -> weaving return
            data.RecoilPitchMin = 0.68f;
            data.RecoilPitchMax = 1.02f;
            data.RecoilYawMin = -0.62f;
            data.RecoilYawMax = 0.64f;
            data.RecoilPattern = new[]
            {
                new Vector2(0.76f, -0.26f),
                new Vector2(0.84f, -0.38f),
                new Vector2(0.88f, -0.44f),
                new Vector2(0.90f, -0.30f),
                new Vector2(0.86f,  0.24f),
                new Vector2(0.92f,  0.46f),
                new Vector2(0.94f,  0.52f),
                new Vector2(0.90f,  0.42f),
                new Vector2(0.86f,  0.20f),
                new Vector2(0.90f, -0.34f),
                new Vector2(0.92f, -0.48f),
                new Vector2(0.88f, -0.36f),
                new Vector2(0.84f,  0.28f),
                new Vector2(0.82f,  0.38f)
            };
            data.RecoilHorizontalDriftScale = 1.42f;
            data.RecoilSnappiness = 26f;
            data.RecoilRecoverySpeed = 12.2f;
            data.AdsRecoilMultiplier = 0.62f;

            data.VisualKickZ = 0.024f;
            data.VisualClimbDeg = 1.5f;
            data.VisualRollDeg = 0.95f;
            data.BoltBlowbackDistance = 0.034f;

            // Slim 1.8mm Open Micro Reflex (OpticSightAnchor = 0, 0.084, 0.018)
            data.OpticType = OpticType.RedDot;
            data.OpticZoomFactor = 1.15f;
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
            data.AllowOpticAttachment = true;
            data.AllowMuzzleAttachment = true;
            data.AllowUnderbarrelAttachment = true;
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
            data.DisplayName = GetCleanDisplayName(data.WeaponId);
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
            data.SupportsIncrementalShellReload = true;
            data.ShellReloadStartSeconds = 0.26f;
            data.ShellInsertSeconds = 0.40f;
            data.ShellReloadEndSeconds = 0.34f;

            data.RecoilPitchMin = 3.70f;
            data.RecoilPitchMax = 4.45f;
            data.RecoilYawMin = -0.88f;
            data.RecoilYawMax = 0.92f;
            data.RecoilPattern = new[]
            {
                new Vector2(3.90f,  0.66f),
                new Vector2(4.15f, -0.54f),
                new Vector2(4.02f,  0.58f),
                new Vector2(4.24f, -0.62f)
            };
            data.RecoilHorizontalDriftScale = 1.12f;
            data.RecoilSnappiness = 25f;
            data.RecoilRecoverySpeed = 10.8f;
            data.AdsRecoilMultiplier = 0.66f;

            data.VisualKickZ = 0.056f;
            data.VisualClimbDeg = 5.0f;
            data.VisualRollDeg = 2.0f;
            data.BoltBlowbackDistance = 0.085f;

            data.OpticType = OpticType.RedDot;
            data.OpticZoomFactor = 1.12f;
            data.AdsFov = 68f;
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
            data.AllowOpticAttachment = true;
            data.AllowMuzzleAttachment = true;
            data.AllowUnderbarrelAttachment = true;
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
            data.DisplayName = GetCleanDisplayName(data.WeaponId);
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
            data.SupportsIncrementalShellReload = false;

            // Signature VX-4 learnable tactical carbine S-curve: crisp first-shot kick -> smooth right drift -> clean left sweep -> right settle
            data.RecoilPitchMin = 1.14f;
            data.RecoilPitchMax = 1.58f;
            data.RecoilYawMin = -0.82f;
            data.RecoilYawMax = 0.82f;
            data.RecoilPattern = new[]
            {
                new Vector2(1.36f,  0.28f),
                new Vector2(1.22f,  0.42f),
                new Vector2(1.30f,  0.54f),
                new Vector2(1.36f,  0.50f),
                new Vector2(1.40f,  0.34f),
                new Vector2(1.38f, -0.36f),
                new Vector2(1.42f, -0.58f),
                new Vector2(1.36f, -0.68f),
                new Vector2(1.32f, -0.56f),
                new Vector2(1.28f, -0.34f),
                new Vector2(1.32f,  0.40f),
                new Vector2(1.38f,  0.58f),
                new Vector2(1.34f,  0.50f),
                new Vector2(1.26f, -0.32f),
                new Vector2(1.30f, -0.46f),
                new Vector2(1.24f,  0.28f)
            };
            data.RecoilHorizontalDriftScale = 1.62f;
            data.RecoilSnappiness = 24f;
            data.RecoilRecoverySpeed = 10.6f;
            data.AdsRecoilMultiplier = 0.64f;

            data.VisualKickZ = 0.036f;
            data.VisualClimbDeg = 2.35f;
            data.VisualRollDeg = 1.05f;
            data.BoltBlowbackDistance = 0.048f;

            // Hooded Holographic Circle-Dot Optic (1.24x tactical CQB/mid-range sight)
            data.OpticType = OpticType.Holo;
            data.OpticZoomFactor = 1.24f;
            data.AdsFov = 63f;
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
            data.AllowOpticAttachment = true;
            data.AllowMuzzleAttachment = true;
            data.AllowUnderbarrelAttachment = true;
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
            data.DisplayName = GetCleanDisplayName(data.WeaponId);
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
            data.SupportsIncrementalShellReload = false;

            // Signature KR-76 heavy 7.62 diagonal 7-hook: authoritative initial up-right pull -> broad left sweep -> sharp right hook (~±4-5 deg S-sway)
            data.RecoilPitchMin = 1.78f;
            data.RecoilPitchMax = 2.38f;
            data.RecoilYawMin = -1.05f;
            data.RecoilYawMax = 1.08f;
            data.RecoilPattern = new[]
            {
                new Vector2(2.12f,  0.50f),
                new Vector2(1.94f,  0.64f),
                new Vector2(2.06f,  0.76f),
                new Vector2(2.14f,  0.80f),
                new Vector2(2.10f,  0.58f),
                new Vector2(2.02f,  0.34f),
                new Vector2(2.16f, -0.62f),
                new Vector2(2.22f, -0.86f),
                new Vector2(2.14f, -0.90f),
                new Vector2(2.04f, -0.74f),
                new Vector2(1.98f, -0.46f),
                new Vector2(2.08f,  0.56f),
                new Vector2(2.16f,  0.80f),
                new Vector2(2.10f,  0.66f),
                new Vector2(2.02f, -0.52f),
                new Vector2(1.96f, -0.64f)
            };
            data.RecoilHorizontalDriftScale = 1.84f;
            data.RecoilSnappiness = 22f;
            data.RecoilRecoverySpeed = 9.2f;
            data.AdsRecoilMultiplier = 0.70f;

            data.VisualKickZ = 0.048f;
            data.VisualClimbDeg = 3.40f;
            data.VisualRollDeg = 1.45f;
            data.BoltBlowbackDistance = 0.082f;

            // Mid-Range 1.72x Prism Chevron Optic (distinct heavy battle-rifle sight picture)
            data.OpticType = OpticType.Holo;
            data.OpticZoomFactor = 1.72f;
            data.AdsFov = 51f;
            data.ViewmodelAdsFov = 58f;
            data.AdsEyeReliefZ = 0.238f;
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
            data.AllowOpticAttachment = true;
            data.AllowMuzzleAttachment = true;
            data.AllowUnderbarrelAttachment = true;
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
            data.DisplayName = GetCleanDisplayName(data.WeaponId);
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
            data.SupportsIncrementalShellReload = false;

            // Signature MG-55 belt-fed LMG figure-S walk when standing (~±5 deg); crouching + vertical grip dramatically tighten sway!
            data.RecoilPitchMin = 1.52f;
            data.RecoilPitchMax = 2.08f;
            data.RecoilYawMin = -1.16f;
            data.RecoilYawMax = 1.16f;
            data.RecoilPattern = new[]
            {
                new Vector2(1.82f,  0.62f),
                new Vector2(1.74f,  0.80f),
                new Vector2(1.80f,  0.94f),
                new Vector2(1.86f,  0.84f),
                new Vector2(1.78f,  0.48f),
                new Vector2(1.84f, -0.68f),
                new Vector2(1.90f, -0.96f),
                new Vector2(1.86f, -1.02f),
                new Vector2(1.78f, -0.82f),
                new Vector2(1.74f, -0.52f),
                new Vector2(1.82f,  0.64f),
                new Vector2(1.88f,  0.92f),
                new Vector2(1.84f,  0.78f),
                new Vector2(1.76f, -0.66f),
                new Vector2(1.80f, -0.86f),
                new Vector2(1.72f, -0.50f)
            };
            data.RecoilHorizontalDriftScale = 1.98f;
            data.RecoilSnappiness = 20f;
            data.RecoilRecoverySpeed = 8.4f;
            data.AdsRecoilMultiplier = 0.66f;

            data.VisualKickZ = 0.042f;
            data.VisualClimbDeg = 2.75f;
            data.VisualRollDeg = 1.55f;
            data.BoltBlowbackDistance = 0.068f;

            // Armored Wide-Window LMG Sight (1.32x suppression bracket; crouches dramatically stabilize climb)
            data.OpticType = OpticType.Holo;
            data.OpticZoomFactor = 1.32f;
            data.AdsFov = 60f;
            data.ViewmodelAdsFov = 61f;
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
            data.AllowOpticAttachment = true;
            data.AllowMuzzleAttachment = true;
            data.AllowUnderbarrelAttachment = true;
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
            data.DisplayName = GetCleanDisplayName(data.WeaponId);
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
            data.SupportsIncrementalShellReload = false;

            data.RecoilPitchMin = 3.40f;
            data.RecoilPitchMax = 4.10f;
            data.RecoilYawMin = -0.42f;
            data.RecoilYawMax = 0.48f;
            data.RecoilPattern = new[]
            {
                new Vector2(3.65f,  0.36f),
                new Vector2(3.82f, -0.22f),
                new Vector2(3.72f,  0.30f),
                new Vector2(3.86f, -0.26f)
            };
            data.RecoilHorizontalDriftScale = 0.84f;
            data.RecoilSnappiness = 24f;
            data.RecoilRecoverySpeed = 9.8f;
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
            data.AllowOpticAttachment = true;
            data.AllowMuzzleAttachment = true;
            data.AllowUnderbarrelAttachment = true;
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

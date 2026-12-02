using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    /// <summary>
    /// Deterministic tactical archetype preset provider so scene-integrator can bake
    /// EnemyArchetypeSO .asset files cleanly and TacOpsEnemyAI can fall back safely at runtime.
    /// </summary>
    public static class TacOpsEnemyPresets
    {
        public static void ApplyRifleman(EnemyArchetypeSO asset)
        {
            if (asset == null) return;

            asset.Role = EnemyRole.Rifleman;
            asset.DisplayName = "RIFLEMAN";

            asset.MaxHealth = 100f;
            asset.HeadDamageMultiplier = 2.0f;
            asset.VisorDamageMultiplier = 2.25f;
            asset.LimbDamageMultiplier = 0.75f;
            asset.StaggerDamageThreshold = 30f;
            asset.StaggerDuration = 0.28f;

            asset.WalkSpeed = 3.4f;
            asset.SprintSpeed = 5.3f;
            asset.AngularSpeed = 420f;
            asset.Acceleration = 12f;

            asset.SightRange = 48f;
            asset.SightFovDegrees = 130f;
            asset.PreferredEngageDistance = 18f;
            asset.MinEngageDistance = 7.5f;
            asset.MaxAttackRange = 42f;

            asset.WeaponId = WeaponId.M4A1;
            asset.FireSound = SoundEventId.ShotEnemyRifle;
            asset.BurstMinShots = 3;
            asset.BurstMaxShots = 4;
            asset.TimeBetweenBurstShots = 0.125f;
            asset.BurstCooldownMin = 1.15f;
            asset.BurstCooldownMax = 2.10f;
            asset.MagazineCapacity = 30;
            asset.ReloadSeconds = 2.2f;
            asset.ShotDamage = 7.5f;
            asset.AimSpreadDegrees = 4.2f;
            asset.TelegraphSeconds = 0.38f;

            asset.CoverPreference = 0.80f;
            asset.FlankWeight = 0.25f;
            asset.GrenadeEvadeRadius = 7.5f;
            asset.SuppressionTolerance = 0.50f;

            asset.KillScore = 100;
            asset.HeadshotBonusScore = 50;
            asset.VisorAccentColor = TacOpsPalette.AccentAmber;
        }

        public static void ApplyRusher(EnemyArchetypeSO asset)
        {
            if (asset == null) return;

            asset.Role = EnemyRole.Rusher;
            asset.DisplayName = "CQB RUSHER";

            asset.MaxHealth = 85f;
            asset.HeadDamageMultiplier = 2.0f;
            asset.VisorDamageMultiplier = 2.25f;
            asset.LimbDamageMultiplier = 0.80f;
            asset.StaggerDamageThreshold = 24f;
            asset.StaggerDuration = 0.26f;

            asset.WalkSpeed = 4.2f;
            asset.SprintSpeed = 6.8f;
            asset.AngularSpeed = 540f;
            asset.Acceleration = 16f;

            asset.SightRange = 46f;
            asset.SightFovDegrees = 145f;
            asset.PreferredEngageDistance = 8.5f;
            asset.MinEngageDistance = 3.5f;
            asset.MaxAttackRange = 28f;

            asset.WeaponId = WeaponId.MP7;
            asset.FireSound = SoundEventId.ShotEnemySMG;
            asset.BurstMinShots = 4;
            asset.BurstMaxShots = 7;
            asset.TimeBetweenBurstShots = 0.085f;
            asset.BurstCooldownMin = 0.65f;
            asset.BurstCooldownMax = 1.25f;
            asset.MagazineCapacity = 36;
            asset.ReloadSeconds = 1.85f;
            asset.ShotDamage = 8f;
            asset.AimSpreadDegrees = 3.9f;
            asset.TelegraphSeconds = 0.35f;

            asset.CoverPreference = 0.32f;
            asset.FlankWeight = 0.90f;
            asset.GrenadeEvadeRadius = 8.2f;
            asset.SuppressionTolerance = 0.35f;

            asset.KillScore = 125;
            asset.HeadshotBonusScore = 50;
            asset.VisorAccentColor = TacOpsPalette.ThreatCrimson;
        }

        public static void ApplyHeavyGunner(EnemyArchetypeSO asset)
        {
            if (asset == null) return;

            asset.Role = EnemyRole.HeavyGunner;
            asset.DisplayName = "HEAVY GUNNER";

            asset.MaxHealth = 240f;
            asset.HeadDamageMultiplier = 2.0f;
            asset.VisorDamageMultiplier = 2.5f;
            asset.LimbDamageMultiplier = 0.65f;
            asset.StaggerDamageThreshold = 75f;
            asset.StaggerDuration = 0.22f;

            asset.WalkSpeed = 2.4f;
            asset.SprintSpeed = 3.5f;
            asset.AngularSpeed = 300f;
            asset.Acceleration = 8.5f;

            asset.SightRange = 50f;
            asset.SightFovDegrees = 120f;
            asset.PreferredEngageDistance = 14f;
            asset.MinEngageDistance = 6.0f;
            asset.MaxAttackRange = 45f;

            asset.WeaponId = WeaponId.MG55;
            asset.FireSound = SoundEventId.ShotEnemyLMG;
            asset.BurstMinShots = 6;
            asset.BurstMaxShots = 10;
            asset.TimeBetweenBurstShots = 0.095f;
            asset.BurstCooldownMin = 1.05f;
            asset.BurstCooldownMax = 1.80f;
            asset.MagazineCapacity = 60;
            asset.ReloadSeconds = 3.2f;
            asset.ShotDamage = 12f;
            asset.AimSpreadDegrees = 3.6f;
            asset.TelegraphSeconds = 0.40f;

            asset.CoverPreference = 0.35f;
            asset.FlankWeight = 0.05f;
            asset.GrenadeEvadeRadius = 7.0f;
            asset.SuppressionTolerance = 0.90f;

            asset.KillScore = 250;
            asset.HeadshotBonusScore = 100;
            asset.VisorAccentColor = TacOpsPalette.ThreatCrimson;
        }

        public static void ApplyCommander(EnemyArchetypeSO asset)
        {
            if (asset == null) return;

            asset.Role = EnemyRole.Commander;
            asset.DisplayName = "ELITE COMMANDER";

            asset.MaxHealth = 210f;
            asset.HeadDamageMultiplier = 2.0f;
            asset.VisorDamageMultiplier = 2.5f;
            asset.LimbDamageMultiplier = 0.75f;
            asset.StaggerDamageThreshold = 55f;
            asset.StaggerDuration = 0.24f;

            asset.WalkSpeed = 3.7f;
            asset.SprintSpeed = 5.9f;
            asset.AngularSpeed = 480f;
            asset.Acceleration = 14f;

            asset.SightRange = 54f;
            asset.SightFovDegrees = 150f;
            asset.PreferredEngageDistance = 16f;
            asset.MinEngageDistance = 6.5f;
            asset.MaxAttackRange = 48f;

            asset.WeaponId = WeaponId.M4A1;
            asset.FireSound = SoundEventId.ShotEnemyRifle;
            asset.BurstMinShots = 4;
            asset.BurstMaxShots = 6;
            asset.TimeBetweenBurstShots = 0.095f;
            asset.BurstCooldownMin = 0.70f;
            asset.BurstCooldownMax = 1.30f;
            asset.MagazineCapacity = 40;
            asset.ReloadSeconds = 1.9f;
            asset.ShotDamage = 13f;
            asset.AimSpreadDegrees = 2.2f;
            asset.TelegraphSeconds = 0.35f;

            asset.CoverPreference = 0.75f;
            asset.FlankWeight = 0.55f;
            asset.GrenadeEvadeRadius = 8.0f;
            asset.SuppressionTolerance = 0.85f;

            asset.KillScore = 400;
            asset.HeadshotBonusScore = 150;
            asset.VisorAccentColor = new Color(1.0f, 0.38f, 0.12f, 1f);
        }

        public static void ApplyByRole(EnemyArchetypeSO asset, EnemyRole role)
        {
            switch (role)
            {
                case EnemyRole.Rusher:      ApplyRusher(asset); break;
                case EnemyRole.HeavyGunner: ApplyHeavyGunner(asset); break;
                case EnemyRole.Commander:   ApplyCommander(asset); break;
                case EnemyRole.Rifleman:
                default:                    ApplyRifleman(asset); break;
            }
        }

        public static EnemyArchetypeSO CreateRuntimePreset(EnemyRole role)
        {
            EnemyArchetypeSO runtime = ScriptableObject.CreateInstance<EnemyArchetypeSO>();
            runtime.name = $"Runtime_{role}";
            ApplyByRole(runtime, role);
            return runtime;
        }

        /// <summary>
        /// Assigns varied firearms from the 8-gun arsenal across FFA bots while matching each combatant's role.
        /// </summary>
        public static WeaponId PickVariedBotWeapon(EnemyRole role, int serialNumber)
        {
            int idx = Mathf.Abs(serialNumber);
            switch (role)
            {
                case EnemyRole.Rusher:
                    switch (idx % 3)
                    {
                        case 0: return WeaponId.MP7;
                        case 1: return WeaponId.M870;
                        default: return WeaponId.HC50;
                    }
                case EnemyRole.HeavyGunner:
                    return WeaponId.MG55;
                case EnemyRole.Commander:
                    switch (idx % 3)
                    {
                        case 0: return WeaponId.SR7;
                        case 1: return WeaponId.KR76;
                        default: return WeaponId.M4A1;
                    }
                case EnemyRole.Rifleman:
                default:
                    return (idx % 2 == 0) ? WeaponId.M4A1 : WeaponId.KR76;
            }
        }
    }
}

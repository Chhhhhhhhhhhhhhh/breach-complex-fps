using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    /// <summary>
    /// True per-weapon combat profile driving distinct AI burst cadence, shotgun pellets,
    /// effective range, damage, recoil spread, tracer kinematics, and breach efficiency.
    /// </summary>
    public readonly struct BotWeaponCombatProfile
    {
        public readonly WeaponId WeaponId;
        public readonly string AudioWeaponCode;
        public readonly int BurstMinShots;
        public readonly int BurstMaxShots;
        public readonly float FireIntervalSeconds;
        public readonly float BurstCooldownMin;
        public readonly float BurstCooldownMax;
        public readonly int PelletsPerShot;
        public readonly float PelletConeDegrees;
        public readonly float DamagePerPellet;
        public readonly float BotVsBotDamageScale;
        public readonly int MagazineCapacity;
        public readonly float ReloadSeconds;
        public readonly float PreferredEngageDistance;
        public readonly float MinEngageDistance;
        public readonly float MaxAttackRange;
        public readonly float FalloffStartMeters;
        public readonly float FalloffEndMeters;
        public readonly float MinDamageScale;
        public readonly float SpreadMultiplier;
        public readonly float TelegraphMultiplier;
        public readonly float RecoilAnimStrength;
        public readonly float TracerSpeed;
        public readonly float TracerWidth;
        public readonly float TracerStreakLength;
        public readonly float DestructibleDamageMultiplier;

        public BotWeaponCombatProfile(
            WeaponId weaponId,
            string audioWeaponCode,
            int burstMinShots,
            int burstMaxShots,
            float fireIntervalSeconds,
            float burstCooldownMin,
            float burstCooldownMax,
            int pelletsPerShot,
            float pelletConeDegrees,
            float damagePerPellet,
            float botVsBotDamageScale,
            int magazineCapacity,
            float reloadSeconds,
            float preferredEngageDistance,
            float minEngageDistance,
            float maxAttackRange,
            float falloffStartMeters,
            float falloffEndMeters,
            float minDamageScale,
            float spreadMultiplier,
            float telegraphMultiplier,
            float recoilAnimStrength,
            float tracerSpeed,
            float tracerWidth,
            float tracerStreakLength,
            float destructibleDamageMultiplier)
        {
            WeaponId = weaponId;
            AudioWeaponCode = audioWeaponCode;
            BurstMinShots = burstMinShots;
            BurstMaxShots = burstMaxShots;
            FireIntervalSeconds = fireIntervalSeconds;
            BurstCooldownMin = burstCooldownMin;
            BurstCooldownMax = burstCooldownMax;
            PelletsPerShot = pelletsPerShot;
            PelletConeDegrees = pelletConeDegrees;
            DamagePerPellet = damagePerPellet;
            BotVsBotDamageScale = botVsBotDamageScale;
            MagazineCapacity = magazineCapacity;
            ReloadSeconds = reloadSeconds;
            PreferredEngageDistance = preferredEngageDistance;
            MinEngageDistance = minEngageDistance;
            MaxAttackRange = maxAttackRange;
            FalloffStartMeters = falloffStartMeters;
            FalloffEndMeters = falloffEndMeters;
            MinDamageScale = minDamageScale;
            SpreadMultiplier = spreadMultiplier;
            TelegraphMultiplier = telegraphMultiplier;
            RecoilAnimStrength = recoilAnimStrength;
            TracerSpeed = tracerSpeed;
            TracerWidth = tracerWidth;
            TracerStreakLength = tracerStreakLength;
            DestructibleDamageMultiplier = destructibleDamageMultiplier;
        }
    }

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

            asset.MaxHealth = 145f;
            asset.HeadDamageMultiplier = 2.0f;
            asset.VisorDamageMultiplier = 2.5f;
            asset.LimbDamageMultiplier = 0.70f;
            asset.StaggerDamageThreshold = 45f;
            asset.StaggerDuration = 0.26f;

            asset.WalkSpeed = 2.35f;
            asset.SprintSpeed = 3.4f;
            asset.AngularSpeed = 290f;
            asset.Acceleration = 8.5f;

            asset.SightRange = 48f;
            asset.SightFovDegrees = 120f;
            asset.PreferredEngageDistance = 15f;
            asset.MinEngageDistance = 6.5f;
            asset.MaxAttackRange = 42f;

            asset.WeaponId = WeaponId.MG55;
            asset.FireSound = SoundEventId.ShotEnemyLMG;
            asset.BurstMinShots = 4;
            asset.BurstMaxShots = 7;
            asset.TimeBetweenBurstShots = 0.112f;
            asset.BurstCooldownMin = 1.38f;
            asset.BurstCooldownMax = 2.25f;
            asset.MagazineCapacity = 60;
            asset.ReloadSeconds = 3.4f;
            asset.ShotDamage = 9.0f;
            asset.AimSpreadDegrees = 4.4f;
            asset.TelegraphSeconds = 0.46f;

            asset.CoverPreference = 0.40f;
            asset.FlankWeight = 0.05f;
            asset.GrenadeEvadeRadius = 7.0f;
            asset.SuppressionTolerance = 0.75f;

            asset.KillScore = 250;
            asset.HeadshotBonusScore = 100;
            asset.VisorAccentColor = TacOpsPalette.ThreatCrimson;
        }

        public static void ApplyCommander(EnemyArchetypeSO asset)
        {
            if (asset == null) return;

            asset.Role = EnemyRole.Commander;
            asset.DisplayName = "ELITE COMMANDER";

            asset.MaxHealth = 155f;
            asset.HeadDamageMultiplier = 2.0f;
            asset.VisorDamageMultiplier = 2.5f;
            asset.LimbDamageMultiplier = 0.75f;
            asset.StaggerDamageThreshold = 42f;
            asset.StaggerDuration = 0.26f;

            asset.WalkSpeed = 3.6f;
            asset.SprintSpeed = 5.7f;
            asset.AngularSpeed = 460f;
            asset.Acceleration = 13.5f;

            asset.SightRange = 52f;
            asset.SightFovDegrees = 145f;
            asset.PreferredEngageDistance = 16f;
            asset.MinEngageDistance = 6.5f;
            asset.MaxAttackRange = 46f;

            asset.WeaponId = WeaponId.M4A1;
            asset.FireSound = SoundEventId.ShotEnemyRifle;
            asset.BurstMinShots = 3;
            asset.BurstMaxShots = 5;
            asset.TimeBetweenBurstShots = 0.105f;
            asset.BurstCooldownMin = 0.85f;
            asset.BurstCooldownMax = 1.50f;
            asset.MagazineCapacity = 30;
            asset.ReloadSeconds = 2.0f;
            asset.ShotDamage = 10.5f;
            asset.AimSpreadDegrees = 2.8f;
            asset.TelegraphSeconds = 0.40f;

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
                    switch (idx % 4)
                    {
                        case 0: return WeaponId.MP7;
                        case 1: return WeaponId.M870;
                        case 2: return WeaponId.HC50;
                        default: return WeaponId.M1911;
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

        /// <summary>
        /// Returns the calibrated real combat firing profile for every firearm in the 8-gun arsenal.
        /// Guarantees SR-7 snipers, MG-55 suppressors, M870 6-pellet breachers, PDW-7 rushers,
        /// HC-50 magnums, KR-76 heavy rifles, VX-4 carbines, and P45 sidearms feel unmistakably distinct.
        /// </summary>
        public static BotWeaponCombatProfile GetBotWeaponProfile(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911:
                    return new BotWeaponCombatProfile(
                        weaponId: WeaponId.M1911,
                        audioWeaponCode: "P45",
                        burstMinShots: 2,
                        burstMaxShots: 4,
                        fireIntervalSeconds: 0.175f,
                        burstCooldownMin: 0.82f,
                        burstCooldownMax: 1.42f,
                        pelletsPerShot: 1,
                        pelletConeDegrees: 0f,
                        damagePerPellet: 7.5f,
                        botVsBotDamageScale: 1.48f,
                        magazineCapacity: 12,
                        reloadSeconds: 1.55f,
                        preferredEngageDistance: 11f,
                        minEngageDistance: 3.8f,
                        maxAttackRange: 34f,
                        falloffStartMeters: 14f,
                        falloffEndMeters: 34f,
                        minDamageScale: 0.62f,
                        spreadMultiplier: 1.05f,
                        telegraphMultiplier: 0.90f,
                        recoilAnimStrength: 0.85f,
                        tracerSpeed: 360f,
                        tracerWidth: 0.011f,
                        tracerStreakLength: 3.1f,
                        destructibleDamageMultiplier: 1.0f);

                case WeaponId.HC50:
                    return new BotWeaponCombatProfile(
                        weaponId: WeaponId.HC50,
                        audioWeaponCode: "HC50",
                        burstMinShots: 1,
                        burstMaxShots: 2,
                        fireIntervalSeconds: 0.36f,
                        burstCooldownMin: 1.08f,
                        burstCooldownMax: 1.82f,
                        pelletsPerShot: 1,
                        pelletConeDegrees: 0f,
                        damagePerPellet: 17.5f,
                        botVsBotDamageScale: 1.65f,
                        magazineCapacity: 7,
                        reloadSeconds: 1.95f,
                        preferredEngageDistance: 14f,
                        minEngageDistance: 4.5f,
                        maxAttackRange: 46f,
                        falloffStartMeters: 18f,
                        falloffEndMeters: 46f,
                        minDamageScale: 0.66f,
                        spreadMultiplier: 0.78f,
                        telegraphMultiplier: 1.06f,
                        recoilAnimStrength: 1.45f,
                        tracerSpeed: 420f,
                        tracerWidth: 0.018f,
                        tracerStreakLength: 4.4f,
                        destructibleDamageMultiplier: 1.65f);

                case WeaponId.MP7:
                    return new BotWeaponCombatProfile(
                        weaponId: WeaponId.MP7,
                        audioWeaponCode: "PDW7",
                        burstMinShots: 5,
                        burstMaxShots: 8,
                        fireIntervalSeconds: 0.072f,
                        burstCooldownMin: 0.60f,
                        burstCooldownMax: 1.16f,
                        pelletsPerShot: 1,
                        pelletConeDegrees: 0f,
                        damagePerPellet: 5.8f,
                        botVsBotDamageScale: 1.42f,
                        magazineCapacity: 36,
                        reloadSeconds: 1.75f,
                        preferredEngageDistance: 9.0f,
                        minEngageDistance: 3.0f,
                        maxAttackRange: 31f,
                        falloffStartMeters: 12f,
                        falloffEndMeters: 31f,
                        minDamageScale: 0.58f,
                        spreadMultiplier: 1.24f,
                        telegraphMultiplier: 0.88f,
                        recoilAnimStrength: 0.78f,
                        tracerSpeed: 395f,
                        tracerWidth: 0.010f,
                        tracerStreakLength: 3.4f,
                        destructibleDamageMultiplier: 0.95f);

                case WeaponId.M870:
                    return new BotWeaponCombatProfile(
                        weaponId: WeaponId.M870,
                        audioWeaponCode: "B12",
                        burstMinShots: 1,
                        burstMaxShots: 2,
                        fireIntervalSeconds: 0.76f,
                        burstCooldownMin: 1.05f,
                        burstCooldownMax: 1.72f,
                        pelletsPerShot: 6,
                        pelletConeDegrees: 5.6f,
                        damagePerPellet: 4.4f,
                        botVsBotDamageScale: 1.58f,
                        magazineCapacity: 6,
                        reloadSeconds: 2.55f,
                        preferredEngageDistance: 7.5f,
                        minEngageDistance: 2.4f,
                        maxAttackRange: 23f,
                        falloffStartMeters: 8f,
                        falloffEndMeters: 23f,
                        minDamageScale: 0.42f,
                        spreadMultiplier: 0.74f,
                        telegraphMultiplier: 0.95f,
                        recoilAnimStrength: 1.62f,
                        tracerSpeed: 335f,
                        tracerWidth: 0.012f,
                        tracerStreakLength: 2.5f,
                        destructibleDamageMultiplier: 3.0f);

                case WeaponId.KR76:
                    return new BotWeaponCombatProfile(
                        weaponId: WeaponId.KR76,
                        audioWeaponCode: "KR76",
                        burstMinShots: 2,
                        burstMaxShots: 4,
                        fireIntervalSeconds: 0.135f,
                        burstCooldownMin: 1.02f,
                        burstCooldownMax: 1.82f,
                        pelletsPerShot: 1,
                        pelletConeDegrees: 0f,
                        damagePerPellet: 10.6f,
                        botVsBotDamageScale: 1.52f,
                        magazineCapacity: 30,
                        reloadSeconds: 2.25f,
                        preferredEngageDistance: 21f,
                        minEngageDistance: 7.5f,
                        maxAttackRange: 56f,
                        falloffStartMeters: 22f,
                        falloffEndMeters: 56f,
                        minDamageScale: 0.72f,
                        spreadMultiplier: 1.04f,
                        telegraphMultiplier: 1.03f,
                        recoilAnimStrength: 1.24f,
                        tracerSpeed: 540f,
                        tracerWidth: 0.015f,
                        tracerStreakLength: 5.0f,
                        destructibleDamageMultiplier: 1.38f);

                case WeaponId.MG55:
                    return new BotWeaponCombatProfile(
                        weaponId: WeaponId.MG55,
                        audioWeaponCode: "MG55",
                        burstMinShots: 4,
                        burstMaxShots: 7,
                        fireIntervalSeconds: 0.115f,
                        burstCooldownMin: 1.48f,
                        burstCooldownMax: 2.38f,
                        pelletsPerShot: 1,
                        pelletConeDegrees: 0f,
                        damagePerPellet: 6.4f,
                        botVsBotDamageScale: 1.20f,
                        magazineCapacity: 75,
                        reloadSeconds: 3.55f,
                        preferredEngageDistance: 18f,
                        minEngageDistance: 7.0f,
                        maxAttackRange: 50f,
                        falloffStartMeters: 18f,
                        falloffEndMeters: 50f,
                        minDamageScale: 0.64f,
                        spreadMultiplier: 1.48f,
                        telegraphMultiplier: 1.24f,
                        recoilAnimStrength: 1.32f,
                        tracerSpeed: 500f,
                        tracerWidth: 0.016f,
                        tracerStreakLength: 5.0f,
                        destructibleDamageMultiplier: 1.45f);

                case WeaponId.SR7:
                    return new BotWeaponCombatProfile(
                        weaponId: WeaponId.SR7,
                        audioWeaponCode: "SR7",
                        burstMinShots: 1,
                        burstMaxShots: 1,
                        fireIntervalSeconds: 1.15f,
                        burstCooldownMin: 1.55f,
                        burstCooldownMax: 2.45f,
                        pelletsPerShot: 1,
                        pelletConeDegrees: 0f,
                        damagePerPellet: 27.5f,
                        botVsBotDamageScale: 1.88f,
                        magazineCapacity: 10,
                        reloadSeconds: 2.65f,
                        preferredEngageDistance: 30f,
                        minEngageDistance: 12.0f,
                        maxAttackRange: 78f,
                        falloffStartMeters: 42f,
                        falloffEndMeters: 82f,
                        minDamageScale: 0.85f,
                        spreadMultiplier: 0.42f,
                        telegraphMultiplier: 1.38f,
                        recoilAnimStrength: 1.75f,
                        tracerSpeed: 720f,
                        tracerWidth: 0.022f,
                        tracerStreakLength: 6.8f,
                        destructibleDamageMultiplier: 1.85f);

                case WeaponId.M4A1:
                default:
                    return new BotWeaponCombatProfile(
                        weaponId: WeaponId.M4A1,
                        audioWeaponCode: "VX4",
                        burstMinShots: 3,
                        burstMaxShots: 5,
                        fireIntervalSeconds: 0.105f,
                        burstCooldownMin: 0.94f,
                        burstCooldownMax: 1.68f,
                        pelletsPerShot: 1,
                        pelletConeDegrees: 0f,
                        damagePerPellet: 7.8f,
                        botVsBotDamageScale: 1.46f,
                        magazineCapacity: 30,
                        reloadSeconds: 2.05f,
                        preferredEngageDistance: 18f,
                        minEngageDistance: 6.5f,
                        maxAttackRange: 50f,
                        falloffStartMeters: 20f,
                        falloffEndMeters: 50f,
                        minDamageScale: 0.68f,
                        spreadMultiplier: 0.96f,
                        telegraphMultiplier: 1.00f,
                        recoilAnimStrength: 1.00f,
                        tracerSpeed: 520f,
                        tracerWidth: 0.013f,
                        tracerStreakLength: 4.6f,
                        destructibleDamageMultiplier: 1.15f);
            }
        }

        /// <summary>
        /// Fair Economy-Buy progression for AI bots: bots start with $300 + P45 + 0 armor just like the player,
        /// earn curbed credits from kills/respawns, and progress smoothly through Pistol -> SMG/Shotgun -> Rifle -> Heavy
        /// tiers without ever ambushing players with $2100 MG-55 heavy kits early in a match.
        /// </summary>
        public static void ResolveBotEconomyLoadout(
            EnemyRole role,
            int slotId,
            ref int credits,
            ref WeaponId currentWeapon,
            ref float bodyArmor,
            ref float helmetArmor)
        {
            ResolveBotEconomyLoadout(
                role,
                slotId,
                matchElapsedSeconds: 120f,
                allowHeavyTier: true,
                ref credits,
                ref currentWeapon,
                ref bodyArmor,
                ref helmetArmor);
        }

        public static void ResolveBotEconomyLoadout(
            EnemyRole role,
            int slotId,
            float matchElapsedSeconds,
            bool allowHeavyTier,
            ref int credits,
            ref WeaponId currentWeapon,
            ref float bodyArmor,
            ref float helmetArmor)
        {
            if (currentWeapon == WeaponId.None)
            {
                currentWeapon = WeaponId.M1911;
            }

            // Tier 1 (0..18s): Pure opening pistol round — both player and bots deploy with P45 and zero armor.
            if (matchElapsedSeconds < 18f)
            {
                currentWeapon = WeaponId.M1911;
                bodyArmor = 0f;
                helmetArmor = 0f;
                return;
            }

            // Determine maximum weapon cost unlocked by match progression phase so early rounds feel crisp & fair:
            //   18..52s : Tier 2 (HC-50 $650 / PDW-7 $900 / B12 $1100) + Light Armor ($300)
            //   52..95s : Tier 3 (VX-4 $1400 / KR-76 $1600) + Helmet ($400)
            //   95s+    : Tier 4 (heavy gun $2100 or designated rifle $2400) + Heavy Armor ($500)
            int maxAllowedWeaponCost;
            if (matchElapsedSeconds < 52f)
            {
                maxAllowedWeaponCost = 1100;
            }
            else if (matchElapsedSeconds < 95f || (!allowHeavyTier && slotId != 7))
            {
                maxAllowedWeaponCost = 1600;
            }
            else
            {
                maxAllowedWeaponCost = 2400;
            }

            // The designated marksman saves for the rifle. He pays the normal price and
            // respects the time gate, but doesn't consume a heavy gunner population slot.
            if (slotId == 7 && currentWeapon != WeaponId.SR7 &&
                (maxAllowedWeaponCost < GetEconomyWeaponCost(WeaponId.SR7) ||
                 credits < GetEconomyWeaponCost(WeaponId.SR7))) return;
            if (role == EnemyRole.HeavyGunner && bodyArmor < 49f && credits >= 300)
            {
                credits -= 300;
                bodyArmor = 50f;
            }
            WeaponId targetWeapon = slotId == 7 ? WeaponId.SR7 : PickVariedBotWeapon(role, slotId);
            int targetCost = GetEconomyWeaponCost(targetWeapon);
            int currentTierCost = GetEconomyWeaponCost(currentWeapon);

            // 1. Stepwise weapon upgrade (never skip straight to MG-55/SR-7 before late match)
            if (targetCost > currentTierCost && targetCost <= maxAllowedWeaponCost && credits >= targetCost)
            {
                credits -= targetCost;
                currentWeapon = targetWeapon;
            }
            else if (currentWeapon == WeaponId.M1911)
            {
                if (maxAllowedWeaponCost >= 1100 && role == EnemyRole.Rusher && (slotId % 3 == 0) && credits >= 1100)
                {
                    credits -= 1100;
                    currentWeapon = WeaponId.M870;
                }
                else if (maxAllowedWeaponCost >= 900 && credits >= 900)
                {
                    credits -= 900;
                    currentWeapon = WeaponId.MP7;
                }
                else if (maxAllowedWeaponCost >= 650 && credits >= 650 && (slotId & 1) == 0)
                {
                    credits -= 650;
                    currentWeapon = WeaponId.HC50;
                }
            }
            else if (maxAllowedWeaponCost >= 1400 && currentTierCost < 1400 && role != EnemyRole.Rusher)
            {
                if (maxAllowedWeaponCost >= 1600 && (slotId & 1) == 1 && credits >= 1600)
                {
                    credits -= 1600;
                    currentWeapon = WeaponId.KR76;
                }
                else if (credits >= 1400)
                {
                    credits -= 1400;
                    currentWeapon = WeaponId.M4A1;
                }
            }

            // 2. Progressive armor purchases matching exact Armory prices ($300 Light +50 / $400 Helmet / $500 Heavy)
            if (currentWeapon != WeaponId.M1911)
            {
                if (bodyArmor < 49f && credits >= 300)
                {
                    credits -= 300;
                    bodyArmor = 50f;
                }
                if (matchElapsedSeconds >= 52f && helmetArmor < 49f && credits >= 400
                    && (role == EnemyRole.HeavyGunner || role == EnemyRole.Commander || credits >= 750))
                {
                    credits -= 400;
                    helmetArmor = 50f;
                }
                if (matchElapsedSeconds >= 95f && allowHeavyTier && bodyArmor < 99f && credits >= 500
                    && (role == EnemyRole.HeavyGunner || role == EnemyRole.Commander))
                {
                    credits -= 500;
                    bodyArmor = 100f;
                }
            }
        }

        private static int GetEconomyWeaponCost(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return 0;
                case WeaponId.HC50:  return 650;
                case WeaponId.MP7:   return 900;
                case WeaponId.M870:  return 1100;
                case WeaponId.M4A1:  return 1400;
                case WeaponId.KR76:  return 1600;
                case WeaponId.MG55:  return 2100;
                case WeaponId.SR7:   return 2400;
                default:             return 0;
            }
        }
    }
}

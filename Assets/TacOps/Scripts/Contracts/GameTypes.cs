using System;
using UnityEngine;

namespace TacOps.Contracts
{
    public enum GameState
    {
        Title = 0,
        Loadout = 1,
        Playing = 2,
        Paused = 3,
        Victory = 4,
        Defeat = 5
    }

    public enum WeaponSlot
    {
        Primary = 0,
        Secondary = 1,
        Equipment = 2,
        Breacher = 3
    }

    public enum LoadoutSlotIndex
    {
        Primary = 0,
        Secondary = 1,
        Pistol = 2
    }

    public static class LoadoutSlotRules
    {
        public const int SlotCount = 3;
        public const int PrimaryIndex = (int)LoadoutSlotIndex.Primary;
        public const int SecondaryIndex = (int)LoadoutSlotIndex.Secondary;
        public const int PistolIndex = (int)LoadoutSlotIndex.Pistol;
        public const int LaserAttachmentCost = 150;

        public static bool IsPistolWeapon(WeaponId weaponId)
        {
            return weaponId == WeaponId.M1911 || weaponId == WeaponId.HC50;
        }

        public static bool IsLongGunWeapon(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:
                case WeaponId.MP7:
                case WeaponId.M870:
                case WeaponId.KR76:
                case WeaponId.MG55:
                case WeaponId.SR7:
                case WeaponId.Oryx:
                case WeaponId.Chigurh:
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsFirearm(WeaponId weaponId)
        {
            return IsPistolWeapon(weaponId) || IsLongGunWeapon(weaponId);
        }

        public static bool CanFitInSlot(WeaponId weaponId, int slotIndex)
        {
            if (slotIndex == PistolIndex) return IsPistolWeapon(weaponId);
            if (slotIndex == PrimaryIndex || slotIndex == SecondaryIndex) return IsLongGunWeapon(weaponId);
            return false;
        }
    }

    public enum WeaponId
    {
        None = 0,
        M4A1 = 1,
        MP7 = 2,
        M1911 = 3,
        FragM67 = 4,
        Melee = 5,
        M870 = 6,
        KR76 = 7,
        MG55 = 8,
        SR7 = 9,
        HC50 = 10,
        Chigurh = 11,
        Oryx = 12
    }

    public enum WeaponCategory
    {
        Pistol = 0,
        SMG = 1,
        Shotgun = 2,
        AssaultRifle = 3,
        LMG = 4,
        Sniper = 5
    }

    public enum OpticType
    {
        Iron = 0,
        RedDot = 1,
        Holo = 2,
        MagnifiedScope = 3
    }

    public enum WeaponProgressionMode
    {
        EconomyBuy = 0,
        FullArsenalUnlocked = 1
    }

    public enum GameModeType
    {
        FreeForAll = 0,
        KillhouseClear = 1,
        Circuit = 2
    }

    public enum OpticAttachment
    {
        Default = 0,
        IronSights = 1,
        MicroReflex = 2,
        TacticalHolo = 3,
        Prism172x = 4,
        Phantom = 5,
        Dual = 6
    }

    public enum MuzzleAttachment
    {
        Standard = 0,
        Suppressor = 1,
        Compensator = 2
    }

    public enum UnderbarrelAttachment
    {
        None = 0,
        VerticalGrip = 1,
        TacticalLaser = 2,
        Angled = 3,
        Zetco = 4,
        Flashlight = 5
    }

    public enum MusicState
    {
        Menu = 0,
        Tension = 1,
        Combat = 2,
        Victory = 3,
        Defeat = 4,
        Silent = 5
    }

    [Serializable]
    public struct WeaponAttachmentConfig
    {
        public WeaponId WeaponId;
        public OpticAttachment Optic;
        public MuzzleAttachment Muzzle;
        public UnderbarrelAttachment Underbarrel;

        // Keep the serialized part IDs so pre-split kits retain their exact parts.
        public UnderbarrelAttachment SideRail;
        public bool HasLaser => SideRail == UnderbarrelAttachment.TacticalLaser;
        public bool HasFlashlight => SideRail == UnderbarrelAttachment.Flashlight;

        public readonly WeaponAttachmentConfig NormalizeRails()
        {
            var kit = this;
            if (SideRail is not (UnderbarrelAttachment.TacticalLaser or UnderbarrelAttachment.Flashlight))
                kit.SideRail = Underbarrel is UnderbarrelAttachment.TacticalLaser or UnderbarrelAttachment.Flashlight
                    ? Underbarrel : UnderbarrelAttachment.None;
            if (LoadoutSlotRules.IsPistolWeapon(WeaponId) || !kit.HasVerticalGrip)
                kit.Underbarrel = UnderbarrelAttachment.None;
            return kit;
        }

        public bool IsSuppressed => Muzzle == MuzzleAttachment.Suppressor;
        public bool HasCompensator => Muzzle == MuzzleAttachment.Compensator;
        public bool HasVerticalGrip => Underbarrel is UnderbarrelAttachment.VerticalGrip or UnderbarrelAttachment.Angled or UnderbarrelAttachment.Zetco;
        public bool Magnified => (WeaponId is WeaponId.SR7 or WeaponId.Oryx)
            && (Optic is OpticAttachment.Default or OpticAttachment.Phantom or OpticAttachment.Dual);

        public static WeaponAttachmentConfig DefaultFor(WeaponId weaponId)
        {
            bool defaultLaser = weaponId != WeaponId.M870 && weaponId != WeaponId.Chigurh && weaponId != WeaponId.M1911;
            MuzzleAttachment defaultMuzzle = weaponId == WeaponId.MP7 || weaponId == WeaponId.Chigurh
                ? MuzzleAttachment.Suppressor
                : MuzzleAttachment.Standard;

            return new WeaponAttachmentConfig
            {
                WeaponId = weaponId,
                Optic = OpticAttachment.Default,
                Muzzle = defaultMuzzle,
                SideRail = defaultLaser ? UnderbarrelAttachment.TacticalLaser : UnderbarrelAttachment.None
            };
        }
    }

    public readonly struct WeaponAttachmentModifiers
    {
        public readonly float VerticalRecoilMultiplier;
        public readonly float HorizontalRecoilMultiplier;
        public readonly float HipSpreadMultiplier;
        public readonly float AdsSpreadMultiplier;
        public readonly float AdsTimeMultiplier;
        public readonly float DamageRangeMultiplier;
        public readonly float AudibleRadiusMultiplier;
        public readonly bool IsSuppressed;
        public readonly bool HasLaser;
        public readonly bool HasVerticalGrip;
        public readonly OpticAttachment Optic;

        public WeaponAttachmentModifiers(
            float verticalRecoilMultiplier,
            float horizontalRecoilMultiplier,
            float hipSpreadMultiplier,
            float adsSpreadMultiplier,
            float adsTimeMultiplier,
            float damageRangeMultiplier,
            float audibleRadiusMultiplier,
            bool isSuppressed,
            bool hasLaser,
            bool hasVerticalGrip,
            OpticAttachment optic)
        {
            VerticalRecoilMultiplier = verticalRecoilMultiplier;
            HorizontalRecoilMultiplier = horizontalRecoilMultiplier;
            HipSpreadMultiplier = hipSpreadMultiplier;
            AdsSpreadMultiplier = adsSpreadMultiplier;
            AdsTimeMultiplier = adsTimeMultiplier;
            DamageRangeMultiplier = damageRangeMultiplier;
            AudibleRadiusMultiplier = audibleRadiusMultiplier;
            IsSuppressed = isSuppressed;
            HasLaser = hasLaser;
            HasVerticalGrip = hasVerticalGrip;
            Optic = optic;
        }

        public static WeaponAttachmentModifiers Evaluate(in WeaponAttachmentConfig config)
        {
            float vRecoil = 1f;
            float hRecoil = 1f;
            float hipSpread = 1f;
            float adsSpread = 1f;
            float adsTime = 1f;
            float range = 1f;
            float noise = 1f;

            switch (config.Optic)
            {
                case OpticAttachment.IronSights:
                    adsTime *= 0.88f;
                    break;
                case OpticAttachment.MicroReflex:
                    adsTime *= 0.94f;
                    adsSpread *= 0.94f;
                    break;
                case OpticAttachment.TacticalHolo:
                    adsSpread *= 0.88f;
                    break;
                case OpticAttachment.Phantom:
                    adsTime *= 1.06f;
                    break;
                case OpticAttachment.Dual:
                    adsTime *= 1.075f;
                    break;
                case OpticAttachment.Prism172x:
                    adsTime *= 1.08f;
                    adsSpread *= 0.80f;
                    range *= 1.08f;
                    break;
            }

            switch (config.Muzzle)
            {
                case MuzzleAttachment.Suppressor:
                    vRecoil *= 0.92f;
                    hRecoil *= 0.90f;
                    adsTime *= 1.04f;
                    range *= 0.95f;
                    noise *= 0.35f;
                    break;
                case MuzzleAttachment.Compensator:
                    vRecoil *= 0.80f;
                    hRecoil *= 0.78f;
                    noise *= 1.12f;
                    break;
            }

            switch (config.Underbarrel)
            {
                case UnderbarrelAttachment.Angled:
                    adsTime *= .89f;
                    hRecoil *= .87f;
                    break;
                case UnderbarrelAttachment.Zetco:
                    vRecoil *= .78f;
                    hRecoil *= .84f;
                    break;
                case UnderbarrelAttachment.VerticalGrip:
                    vRecoil *= 0.84f;
                    hRecoil *= 0.74f;
                    adsTime *= 0.95f;
                    break;
            }

            if (config.HasLaser)
            {
                hipSpread *= 0.75f;
                adsTime *= 0.96f;
            }

            return new WeaponAttachmentModifiers(
                vRecoil,
                hRecoil,
                hipSpread,
                adsSpread,
                adsTime,
                range,
                noise,
                config.IsSuppressed,
                config.HasLaser,
                config.HasVerticalGrip,
                config.Optic);
        }
    }

    public enum FireMode
    {
        Semi = 0,
        Auto = 1,
        Burst = 2
    }

    public enum SurfaceType
    {
        Concrete = 0,
        Metal = 1,
        Wood = 2,
        Dirt = 3,
        Glass = 4,
        Flesh = 5,
        Explosive = 6,
        Drywall = 7,
        Snow = 8,
        WetRoad = 9
    }

    public enum HitZone
    {
        Torso = 0,
        Head = 1,
        Limb = 2,
        ArmorVisor = 3
    }

    public enum EnemyRole
    {
        Rifleman = 0,
        Rusher = 1,
        HeavyGunner = 2,
        Commander = 3
    }

    public enum SoundEventId
    {
        None = 0,
        ShotM4A1 = 1,
        ShotMP7 = 2,
        ShotM1911 = 3,
        ShotEnemyRifle = 4,
        ShotEnemySMG = 5,
        ShotEnemyLMG = 6,
        DryFire = 7,
        ReloadMagOut = 8,
        ReloadMagIn = 9,
        ReloadBoltRack = 10,
        WeaponEquip = 11,
        AdsToggle = 12,
        HitmarkerBody = 13,
        HitmarkerHeadshot = 14,
        KillConfirm = 15,
        FootstepConcrete = 16,
        FootstepMetal = 17,
        FootstepDirt = 18,
        Jump = 19,
        Land = 20,
        Slide = 21,
        MeleeSwing = 22,
        MeleeHit = 23,
        GrenadePin = 24,
        GrenadeBounce = 25,
        ExplosionFrag = 26,
        ExplosionBarrel = 27,
        PlayerHurt = 28,
        HealthRegen = 29,
        ResupplyPickup = 30,
        WaveStart = 31,
        WaveClear = 32,
        VictorySting = 33,
        DefeatSting = 34,
        UiHover = 35,
        UiClick = 36,
        UiDeploy = 37,
        LaserToggle = 38,
        ShotM870 = 39,
        ShotgunPump = 40,
        ShotgunShellInsert = 41,
        WallDrywallBreak = 42,
        WallWoodSplinter = 43,
        GlassShatter = 44,
        DoorKickBreach = 45,
        PropGrab = 46,
        PropThrow = 47,
        PropImpact = 48,
        KickSwing = 49,
        KickHit = 50,
        PropaneHissJet = 51,
        ExtinguisherSpray = 52,
        ShotSuppressed = 53,
        HostagePenalty = 54,
        SplitCheckpoint = 55,
        DrawSting = 56
    }

    public enum GameLanguage
    {
        ZhCn = 0,
        EnUs = 1
    }

    public enum ReticleColorOption
    {
        Amber = 0,
        Crimson = 1,
        Cyan = 2,
        Green = 3
    }

    public enum BotDifficulty
    {
        Recruit = 0,
        Veteran = 1,
        Elite = 2,
        Master = 3
    }

    public enum ArmoryItemId
    {
        AmmoAndGrenades = 0,
        SmgPdw7 = 1,
        ShotgunB12 = 2,
        CarbineVx4 = 3,
        BodyArmorLight = 4,
        BodyArmorHeavy = 5,
        HelmetArmor = 6,
        HandCannonHc50 = 7,
        HeavyRifleKr76 = 8,
        LmgMg55 = 9,
        SniperSr7 = 10,
        LaserAttachment = 11,
        ShotgunChigurh = 12,
        SniperOryx = 13
    }

    [Serializable]
    public struct ArmorSnapshot
    {
        public float BodyArmor;
        public float MaxBodyArmor;
        public float HelmetArmor;
        public float MaxHelmetArmor;
        public float InvulnRemaining;

        public bool IsInvulnerable => InvulnRemaining > 0.001f;
        public float BodyArmorNormalized => MaxBodyArmor > 0.001f ? Mathf.Clamp01(BodyArmor / MaxBodyArmor) : 0f;
        public float HelmetArmorNormalized => MaxHelmetArmor > 0.001f ? Mathf.Clamp01(HelmetArmor / MaxHelmetArmor) : 0f;
    }

    [Serializable]
    public struct PlayerDeathEvent
    {
        public string KillerName;
        public int KillerSlotId;
        public Vector3 KillerWorldPosition;
        public bool HasKillerPosition;
        public Vector3 LethalHitDirection;
        public bool KilledByHeadshot;
        public bool KilledByExplosion;
        public WeaponId KillerWeaponId;
    }

    public enum FfaMatchEndReason
    {
        None = 0,
        KillTargetReached = 1,
        TimeLimitExpired = 2
    }

    [Serializable]
    public struct FfaStandingEntry
    {
        public int SlotId;
        public string Callsign;
        public bool IsPlayer;
        public bool IsAlive;
        public EnemyRole Role;
        public WeaponId CurrentWeaponId;
        public int Kills;
        public int Deaths;
        public int Score;
        public int Rank;

        public float KdRatio => Deaths > 0 ? (float)Kills / Deaths : Kills;
    }

    [Serializable]
    public struct FfaMatchCompletedEvent
    {
        public FfaMatchEndReason EndReason;
        public bool PlayerWon;
        public bool IsDraw;
        public int PlayerRank;
        public int TotalParticipants;
        public string WinnerCallsign;
        public int WinnerKills;
        public int WinnerScore;
        public int KillTarget;
        public int TimeLimitSeconds;
        public float ElapsedSeconds;
        public string RatingGrade;
        public bool IsNewBestScore;
        public MatchStats PlayerStats;
    }

    [Serializable]
    public struct MapPersonalBest
    {
        public string SceneName;
        public int BestScore;
        public int BestKills;
        public int BestDeaths;
        public float BestTimeSeconds;
        public int BestRank;
        public string BestGrade;
        public bool IsVictoryRun;

        public bool HasRecord => BestScore > 0 || BestKills > 0;
    }

    [Serializable]
    public struct KillhouseClearBest
    {
        public string SceneName;
        public float BestNetTimeSeconds;
        public float RawElapsedSeconds;
        public int BestScore;
        public int HostilesEliminated;
        public int Headshots;
        public int BreachCount;
        public int HostagePenalties;
        public string BestGrade;

        public bool HasRecord => BestNetTimeSeconds > 0.1f && !string.IsNullOrEmpty(BestGrade) && BestGrade != "--";
    }

    [Serializable]
    public struct KillhouseClearSnapshot
    {
        public bool IsActive;
        public int HostilesRemaining;
        public int HostilesTotal;
        public int RoomsCleared;
        public int RoomsTotal;
        public int HostagesIntact;
        public int HostagesTotal;
        public int HostagePenalties;
        public float RawElapsedSeconds;
        public float TimeBonusSeconds;
        public float TimePenaltySeconds;
        public float NetTimeSeconds;
        public float TargetParSecondsS;
        public float TargetParSecondsA;
        public float TargetParSecondsB;
        public int BreachCount;
        public int HeadshotCount;
        public int CurrentScore;
        public float LastSplitSeconds;
        public string LastSplitLabel;
    }

    [Serializable]
    public struct KillhouseClearCompletedEvent
    {
        public string MapSceneName;
        public bool Completed;
        public float RawElapsedSeconds;
        public float TimeBonusSeconds;
        public float TimePenaltySeconds;
        public float NetTimeSeconds;
        public int HostilesEliminated;
        public int HostilesTotal;
        public int Headshots;
        public int BreachCount;
        public int HostagesIntact;
        public int HostagesTotal;
        public int HostagePenalties;
        public int TotalScore;
        public string RatingGrade;
        public bool IsNewBestTime;
        public MatchStats PlayerStats;
    }

    [Serializable]
    public struct FfaHudSnapshot
    {
        public int Kills;
        public int Deaths;
        public int Credits;
        public int AliveBots;
        public int TargetBotCount;
        public BotDifficulty Difficulty;
        public bool IsRespawning;
        public float RespawnRemaining;
        public bool IsArmoryOpen;
        public bool HasSmg;
        public bool HasShotgun;
        public bool HasCarbine;
        public bool HasHc50;
        public bool HasKr76;
        public bool HasMg55;
        public bool HasSr7;
        public bool HasOryx;
        public bool HasChigurh;
        public int OwnedWeaponMask;
        public WeaponProgressionMode WeaponMode;
        public string KillerName;
        public Vector3 KillerWorldPosition;
        public bool HasKillerPosition;
        public Vector3 LethalHitDirection;
        public bool KilledByHeadshot;
        public int PlayerRank;
        public int TotalParticipants;
        public int LeaderKills;
        public string LeaderCallsign;
        public int KillTarget;
        public int TimeLimitSeconds;
        public float MatchTimeRemainingSeconds;

        public bool IsWeaponOwned(WeaponId weaponId)
        {
            if (weaponId == WeaponId.M1911) return true;
            if (OwnedWeaponMask != 0)
            {
                int bit = 1 << (int)weaponId;
                return (OwnedWeaponMask & bit) != 0;
            }
            switch (weaponId)
            {
                case WeaponId.M4A1: return HasCarbine;
                case WeaponId.MP7:  return HasSmg;
                case WeaponId.M870: return HasShotgun;
                case WeaponId.HC50: return HasHc50;
                case WeaponId.KR76: return HasKr76;
                case WeaponId.MG55: return HasMg55;
                case WeaponId.SR7:  return HasSr7;
                case WeaponId.Oryx: return HasOryx;
                case WeaponId.Chigurh: return HasChigurh;
                default:            return false;
            }
        }
    }

    [Serializable]
    public struct EnemyHitVisualEvent
    {
        public Vector3 WorldPosition;
        public Vector3 HitNormal;
        public float Damage;
        public bool IsHeadshot;
        public bool IsArmorHit;
        public bool IsKill;
        public bool FromPlayer;
        public GameObject TargetObject;
    }

    [Serializable]
    public struct DamageInfo
    {
        public float Amount;
        public Vector3 Point;
        public Vector3 Normal;
        public Vector3 Direction;
        public float Impulse;
        public HitZone HitZone;
        public WeaponId WeaponId;
        public Vector3 SourcePosition;
        public GameObject Attacker;
        public string AttackerCallsign;
        public int AttackerSlotId;
        public bool IsPlayerSource;
        public bool IsExplosive;
        public bool IsMelee;
    }

    [Serializable]
    public struct HitResult
    {
        public bool Accepted;
        public float DamageDealt;
        public bool Killed;
        public bool IsHeadshot;
        public HitZone HitZone;
        public SurfaceType SurfaceType;
        public string TargetName;
        public int ScoreAwarded;
        public Vector3 HitPoint;
    }

    [Serializable]
    public struct LoadoutSlotHudEntry
    {
        public bool Occupied;
        public WeaponId WeaponId;
        public int AmmoInMag;
        public int ReserveAmmo;
        public bool HasLaserInstalled;
        public bool IsActive;
    }

    [Serializable]
    public struct WeaponPickupPromptSnapshot
    {
        public bool Visible;
        public WeaponId WeaponId;
        public int AmmoInMag;
        public int ReserveAmmo;
        public bool HasLaserInstalled;
        public int TargetSlotIndex;
        public bool WillSwap;
        public WeaponId ReplacedWeaponId;
        public bool IsSameWeapon;

        public bool EqualsSnapshot(in WeaponPickupPromptSnapshot other)
        {
            return Visible == other.Visible
                && WeaponId == other.WeaponId
                && AmmoInMag == other.AmmoInMag
                && ReserveAmmo == other.ReserveAmmo
                && HasLaserInstalled == other.HasLaserInstalled
                && TargetSlotIndex == other.TargetSlotIndex
                && WillSwap == other.WillSwap
                && ReplacedWeaponId == other.ReplacedWeaponId
                && IsSameWeapon == other.IsSameWeapon;
        }
    }

    [Serializable]
    public struct WeaponHudState
    {
        public WeaponId WeaponId;
        public string WeaponName;
        public string WeaponCode;
        public WeaponCategory Category;
        public OpticType OpticType;
        public float OpticZoomFactor;
        public WeaponSlot Slot;
        public int SlotIndex;
        public FireMode FireMode;
        public bool SupportsAutoToggle;
        public int AmmoInMag;
        public int MagCapacity;
        public int ReserveAmmo;
        public int MaxReserveAmmo;
        public int FragCount;
        public int MaxFrags;
        public bool IsReloading;
        public float ReloadProgress;
        public bool IsAiming;
        public float AdsBlend;
        public float SpreadDegrees;
        public bool LowAmmo;
        public bool EmptyAmmo;
        public bool LaserEnabled;
        public bool IsTacStanceActive;
        public float TacStanceBlend;
        public bool HasLaserInstalled;
        public OpticAttachment ActiveOpticAttachment;
        public MuzzleAttachment ActiveMuzzleAttachment;
        public UnderbarrelAttachment ActiveUnderbarrelAttachment;
        public UnderbarrelAttachment ActiveSideRailAttachment;
        public bool IsSuppressed;
        public int ActiveLoadoutSlot;
        public LoadoutSlotHudEntry SlotPrimary;
        public LoadoutSlotHudEntry SlotSecondary;
        public LoadoutSlotHudEntry SlotPistol;

        public LoadoutSlotHudEntry GetLoadoutSlot(int slotIndex)
        {
            switch (slotIndex)
            {
                case LoadoutSlotRules.PrimaryIndex:   return SlotPrimary;
                case LoadoutSlotRules.SecondaryIndex: return SlotSecondary;
                case LoadoutSlotRules.PistolIndex:    return SlotPistol;
                default:                              return default;
            }
        }
    }

    [Serializable]
    public struct PlayerHudState
    {
        public float Health;
        public float MaxHealth;
        public bool IsSprinting;
        public bool IsTacticalSprinting;
        public bool IsCrouching;
        public bool IsSliding;
        public bool IsVaulting;
        public float VaultNormalizedTime;
        public bool IsGrounded;
        public bool IsAiming;
        public float LeanAmount;
        public float SpeedNormalized;
        public float StaminaNormalized;
        public float HeadingDegrees;
        public Vector3 Position;
        public string InteractPrompt;
        public bool CanInteract;

        public float HealthNormalized => MaxHealth > 0.001f ? Mathf.Clamp01(Health / MaxHealth) : 0f;
    }

    [Serializable]
    public struct WaveStatus
    {
        public int WaveNumber;
        public int TotalWaves;
        public int EnemiesRemaining;
        public int EnemiesTotal;
        public bool IsIntermission;
        public float IntermissionSecondsRemaining;
        public string ObjectiveText;
        public bool IsActive;
    }

    [Serializable]
    public struct MatchStats
    {
        public int Kills;
        public int Headshots;
        public int ShotsFired;
        public int ShotsHit;
        public float DamageDealt;
        public float DamageTaken;
        public int BestStreak;
        public int CurrentStreak;
        public int Score;
        public float ElapsedSeconds;
        public int WavesCleared;
        public int TotalWaves;
        public bool Victory;
        public bool IsDraw;
        public GameModeType Mode;
        public int Deaths;
        public int FinalRank;
        public int TotalParticipants;
        public FfaMatchEndReason EndReason;

        public float AccuracyPercent => ShotsFired > 0 ? Mathf.Clamp((ShotsHit * 100f) / ShotsFired, 0f, 100f) : 0f;
    }

    [Serializable]
    public struct KillFeedEntry
    {
        public int Id;
        public string KillerName;
        public string VictimName;
        public int KillerSlotId;
        public int VictimSlotId;
        public string WeaponName;
        public WeaponId WeaponId;
        public bool IsHeadshot;
        public bool IsExplosive;
        public bool IsMelee;
        public int ScoreAwarded;
        public float Timestamp;
    }

    [Serializable]
    public struct RadarBlip
    {
        public int Id;
        public Vector3 WorldPosition;
        public Vector3 Forward;
        public bool IsHostile;
        public bool IsFiring;
        public bool IsObjective;
        public EnemyRole Role;
        public float LastSeenTime;
    }

    [Serializable]
    public struct UserSettingsData
    {
        public const int CrosshairStyleClassic = 0;
        public const int CrosshairStyleDot = 1;
        public const int CrosshairStyleCompact = 2;

        public const int GraphicsPresetLow = 0;
        public const int GraphicsPresetBalanced = 1;
        public const int GraphicsPresetUltra = 2;

        public const int FpsLimitVSync = 0;
        public const int FpsLimitUnlimited = -1;
        public const int DefaultFpsLimitValue = 120;
        public static readonly int[] FpsLimitOptions = { 60, 90, 120, 144, FpsLimitVSync, FpsLimitUnlimited };

        public const int DisplayModeFullscreen = 0;
        public const int DisplayModeBorderless = 1;
        public const int DisplayModeWindowed = 2;

        public float MouseSensitivity;
        public float AdsSensitivityMultiplier;
        public float FieldOfView;
        public bool InvertY;
        public float MasterVolume;
        public float SfxVolume;
        public float MusicVolume;
        public float AmbienceVolume;
        public ReticleColorOption ReticleColor;
        public GameLanguage Language;
        public bool AutoReload;
        public bool ToggleAds;
        public bool ToggleCrouch;
        public bool ToggleLean;
        public bool ShortRightClickTacStance;
        public bool ShowDamageNumbers;
        public bool ShowRadialReloadArc;
        // Zero preserves normal feedback for settings saved by older clients.
        public int ShakeReduction;
        public bool HideHitmarker;
        public int CrosshairStyle;
        public float CrosshairThickness;
        public float CrosshairOpacity;
        public int GraphicsQuality;
        public int TargetFpsLimit;
        public int DisplayMode;
        public int ResolutionWidth;
        public int ResolutionHeight;

        public static UserSettingsData Default => new UserSettingsData
        {
            MouseSensitivity = 1.0f,
            AdsSensitivityMultiplier = 0.65f,
            FieldOfView = 78f,
            InvertY = false,
            MasterVolume = 0.85f,
            SfxVolume = 0.90f,
            MusicVolume = 0.65f,
            AmbienceVolume = 0.45f,
            ReticleColor = ReticleColorOption.Crimson,
            Language = GameLanguage.ZhCn,
            AutoReload = true,
            ToggleAds = false,
            ToggleCrouch = false,
            ToggleLean = false,
            ShortRightClickTacStance = false,
            ShowDamageNumbers = true,
            ShowRadialReloadArc = true,
            CrosshairStyle = CrosshairStyleClassic,
            CrosshairThickness = 1.0f,
            CrosshairOpacity = 0.90f,
            GraphicsQuality = GraphicsPresetBalanced,
            TargetFpsLimit = DefaultFpsLimitValue,
            DisplayMode = DisplayModeBorderless,
            ResolutionWidth = 0,
            ResolutionHeight = 0
        };
    }

    [Serializable]
    public struct LoadoutSelection
    {
        public WeaponId PrimaryWeapon;
        public WeaponId SecondaryWeapon;
        public ReticleColorOption ReticleColor;
        public int StartingFrags;
        public WeaponAttachmentConfig[] WeaponAttachments;

        public WeaponAttachmentConfig GetAttachmentsFor(WeaponId weaponId)
        {
            if (WeaponAttachments != null)
            {
                for (int i = 0; i < WeaponAttachments.Length; i++)
                {
                    if (WeaponAttachments[i].WeaponId == weaponId)
                    {
                        return WeaponAttachments[i].NormalizeRails();
                    }
                }
            }

            return WeaponAttachmentConfig.DefaultFor(weaponId);
        }

        public void SetAttachmentsFor(in WeaponAttachmentConfig config)
        {
            var rails = config.NormalizeRails();
            if (config.WeaponId == WeaponId.None)
            {
                return;
            }

            if (WeaponAttachments == null || WeaponAttachments.Length == 0)
            {
                WeaponAttachments = new[] { rails };
                return;
            }

            for (int i = 0; i < WeaponAttachments.Length; i++)
            {
                if (WeaponAttachments[i].WeaponId == config.WeaponId)
                {
                    WeaponAttachments[i] = rails;
                    return;
                }
            }

            WeaponAttachmentConfig[] expanded = new WeaponAttachmentConfig[WeaponAttachments.Length + 1];
            Array.Copy(WeaponAttachments, expanded, WeaponAttachments.Length);
            expanded[WeaponAttachments.Length] = rails;
            WeaponAttachments = expanded;
        }

        public static LoadoutSelection Default => new LoadoutSelection
        {
            PrimaryWeapon = WeaponId.M4A1,
            SecondaryWeapon = WeaponId.M1911,
            ReticleColor = ReticleColorOption.Crimson,
            StartingFrags = 2,
            WeaponAttachments = new[]
            {
                WeaponAttachmentConfig.DefaultFor(WeaponId.M1911),
                WeaponAttachmentConfig.DefaultFor(WeaponId.HC50),
                WeaponAttachmentConfig.DefaultFor(WeaponId.MP7),
                WeaponAttachmentConfig.DefaultFor(WeaponId.M870),
                WeaponAttachmentConfig.DefaultFor(WeaponId.M4A1),
                WeaponAttachmentConfig.DefaultFor(WeaponId.KR76),
                WeaponAttachmentConfig.DefaultFor(WeaponId.MG55),
                WeaponAttachmentConfig.DefaultFor(WeaponId.SR7),
                WeaponAttachmentConfig.DefaultFor(WeaponId.Chigurh),
                WeaponAttachmentConfig.DefaultFor(WeaponId.Oryx)
            }
        };
    }
}

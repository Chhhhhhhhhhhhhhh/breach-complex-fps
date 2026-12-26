using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using TacOps.Contracts;
using TacOps.Weapons;

namespace TacOps.UI
{
    /// <summary>
    /// Serialized binding pairing a static TMP_Text label with its LocKey and per-language character spacing
    /// so switching between Simplified Chinese and English updates every screen immediately at runtime.
    /// </summary>
    [Serializable]
    public struct LocalizedTextBinding
    {
        public TMP_Text Target;
        public LocKey Key;
        public float ZhCharSpacing;
        public float EnCharSpacing;

        public void Apply(GameLanguage language)
        {
            if (Target == null)
            {
                return;
            }

            Target.text = TacOpsLoc.Get(Key, language);
            Target.characterSpacing = language == GameLanguage.EnUs ? EnCharSpacing : ZhCharSpacing;
        }
    }

    /// <summary>
    /// Authoritative key enum for all localized UI, HUD, Wave, and Resupply text in OPERATION: IRON KILLHOUSE.
    /// Every visible string lives in TacOpsLoc so GetAllChineseCharacters() is guaranteed 100% complete.
    /// </summary>
    public enum LocKey
    {
        // Title Screen
        TitleSectorTag,
        TitleOperationEyebrow,
        TitleMain,
        TitleSubtitle,
        BtnDeploy,
        BtnLoadout,
        BtnSettings,
        BtnQuit,
        BestHeader,
        BestScoreCap,
        BestGradeCap,
        BestTimeCap,
        NoRecord,
        ControlsLegend,

        // Loadout Screen
        LoadoutTitle,
        LoadoutSubtitle,
        LoadoutPrimaryHeader,
        WeaponM4A1Name,
        WeaponM4A1Spec,
        WeaponMP7Name,
        WeaponMP7Spec,
        WeaponM1911Name,
        WeaponM870Name,
        WeaponFragName,
        WeaponMeleeName,
        WeaponKickName,
        LoadoutEquipped,
        StatFirepower,
        StatFireRate,
        StatMobility,
        StatControl,
        LoadoutSidearmLabel,
        LoadoutBreacherLabel,
        LoadoutFragLabel,
        LoadoutReticleHeader,
        ReticleAmber,
        ReticleCrimson,
        ReticleCyan,
        ReticleGreen,
        ActiveOpticFormat,
        BtnBack,
        BtnConfirmDeploy,

        // Pause Screen
        PauseTitle,
        PauseTelemetryFormat,
        BtnResume,
        BtnRedeploy,
        BtnMainMenu,

        // Settings Screen
        SettingsTitle,
        SettingsSubtitle,
        SettingLanguage,
        SettingLanguageButtonLabel,
        LanguageZhCnName,
        LanguageEnUsName,
        SettingAutoReload,
        SettingMouseSens,
        SettingAdsMult,
        SettingFov,
        SettingInvertY,
        SettingMasterVol,
        SettingSfxVol,
        SettingMusicVol,
        ToggleButtonHint,
        StateOn,
        StateOff,
        BtnResetDefaults,
        BtnSaveAndBack,

        // After-Action Report
        AarTag,
        AarVerdictVictory,
        AarVerdictDefeat,
        AarSubVictory,
        AarSubDefeatFormat,
        AarGradeCaption,
        AarWavesClearedFormat,
        AarKillsCap,
        AarHeadshotsCap,
        AarAccuracyCap,
        AarStreakCap,
        AarTimeCap,
        AarScoreCap,
        AarNewRecord,
        BtnRedeployAgain,

        // HUD Compass & Telemetry
        CompassN,
        CompassNE,
        CompassE,
        CompassSE,
        CompassS,
        CompassSW,
        CompassW,
        CompassNW,
        HudWaveFormat,
        HudHostilesFormat,
        HudNextWaveFormat,
        HudScoreFormat,
        HudObjectiveDefault,
        HudObjectiveRemainingFormat,
        HudObjectiveFinalFormat,
        HudObjectiveIntermissionFormat,
        HudObjectiveSecured,
        HudObjectiveStandby,

        // HUD Health & Stance
        HudHpCaption,
        StanceReady,
        StanceCritical,
        StanceSlide,
        StanceTacSprint,
        StanceSprint,
        StanceCrouch,
        StanceAds,

        // HUD Weapon Card & Laser
        FireModeAuto,
        FireModeSemi,
        FireModeBurst,
        ReloadingText,
        ReloadPrompt,
        ReloadMagEmpty,
        NoAmmoPrompt,
        LaserOnBadge,
        LaserOffBadge,
        HudSlotKeyHints,

        // HUD Kill Feed & Banners
        EnemyRifleman,
        EnemyRusher,
        EnemyHeavyGunner,
        EnemyCommander,
        EnemyHostile,
        KillHeadshotFormat,
        KillBlastFormat,
        KillMeleeFormat,
        KillEliminationFormat,
        ScoreHeadshotBonus,
        ScoreTacticalBonus,
        ScoreStreakFormat,
        ResupplyFeedText,
        ResupplyFeedBadge,
        BannerSubDefault,
        BannerSubCleared,
        BannerSubThreat,

        // Wave Director & Resupply
        WaveStartGenericFormat,
        WaveStart1,
        WaveStart2,
        WaveStart3,
        WaveStart4,
        WaveStart5,
        WaveSubHostilesFormat,
        WaveSubInbound,
        WaveClearedIntermissionFormat,
        WaveAllClearedBanner,
        ResupplyPromptReady,
        ResupplyPromptRechargingFormat,
        ResupplyCompletedBanner,

        // Phase 9B: Map Selector & Physics Destruction Sandbox
        TitleSectorTagBreach,
        TitleMainBreach,
        TitleSubtitleBreach,
        MapSelectorHeader,
        MapBreachHouseName,
        MapBreachHouseTag,
        MapKillhouseName,
        MapKillhouseTag,
        BtnSwitchMap,
        PropNamePropane,
        PropNameExtinguisher,
        PropNameBarrel,
        PropNameCrate,
        PropNameDesk,
        PropNameShelf,
        PropNameGeneric,
        PromptGrabFormat,
        PromptHoldingFormat,
        PromptKickDoor,
        PromptKickGlass,
        PromptKickWall,
        PromptKickPropFormat,

        // Phase 10A: Continuous FFA Brawl, Match Config, Armor, Respawn, Damage Popups & Armory Shop
        MatchBotCountHeader,
        MatchBotCountValueFormat,
        MatchDifficultyHeader,
        DifficultyRecruit,
        DifficultyVeteran,
        DifficultyElite,
        DifficultyMaster,
        FfaTopBarFormat,
        FfaModeBadge,
        FfaCreditsFormat,
        FfaKillsFormat,
        FfaBotsFormat,
        FfaDiffFormat,
        FfaObjectiveHint,
        PauseFfaTelemetryFormat,
        HudBodyArmorCaption,
        HudHelmetArmorCaption,
        HudSpawnInvulnFormat,
        HudRespawnTitle,
        HudRespawnCountdownFormat,
        HudRespawnSubHint,
        SlotLabelVx4,
        SlotLabelPdw7,
        SlotLabelB12,
        SlotLabelP45,
        SlotLockedTag,
        DmgPopupBodyFormat,
        DmgPopupArmorFormat,
        DmgPopupHeadshotFormat,
        DmgPopupKill,
        ArmoryTitle,
        ArmorySubtitle,
        ArmoryCreditsLabelFormat,
        ArmoryCloseBtn,
        ArmoryOwnedTag,
        ArmoryFullTag,
        ArmoryCostFormat,
        ArmoryItemAmmoName,
        ArmoryItemAmmoDesc,
        ArmoryItemSmgName,
        ArmoryItemSmgDesc,
        ArmoryItemShotgunName,
        ArmoryItemShotgunDesc,
        ArmoryItemCarbineName,
        ArmoryItemCarbineDesc,
        ArmoryItemLightArmorName,
        ArmoryItemLightArmorDesc,
        ArmoryItemHeavyArmorName,
        ArmoryItemHeavyArmorDesc,
        ArmoryItemHelmetName,
        ArmoryItemHelmetDesc,
        ArmoryFeedbackPurchased,
        ArmoryFeedbackInsufficient,
        ArmoryFeedbackAlreadyOwned,
        ArmoryFeedbackAlreadyFull,
        ArmoryFeedbackUnavailable,
        ArmoryPromptOpen,
        KillBotVsBotFormat,
        KillBotVsBotHeadshotFormat,

        // Phase 11A: AAA Player Death Screen & Killer Attribution
        DeathEliminatedByFormat,
        DeathHeadshotByFormat,
        DeathRespawnStatusFormat,
        DeathKillerBlast,
        DeathKillerHazard,

        // Phase 12 / v9: 8-Gun Arsenal, Weapon Categories, 4 Stat Bars, Optics & Weapon Mode Toggle
        WeaponHc50Name,
        WeaponKr76Name,
        WeaponMg55Name,
        WeaponSr7Name,
        CatPistol,
        CatSmg,
        CatShotgun,
        CatAssaultRifle,
        CatLmg,
        CatSniper,
        ArmoryStatDamage,
        ArmoryStatFireRate,
        ArmoryStatCapacity,
        ArmoryStatVelocity,
        MatchWeaponModeHeader,
        WeaponModeEconomy,
        WeaponModeFullArsenal,
        ArmoryUnlockAllBtn,
        ArmoryUnlockAllActive,
        PauseToggleWeaponMode,
        PauseFullArsenalActive,
        ArmoryWeaponsSection,
        ArmoryGearSection,
        ArmoryItemHc50Name,
        ArmoryItemHc50Desc,
        ArmoryItemKr76Name,
        ArmoryItemKr76Desc,
        ArmoryItemMg55Name,
        ArmoryItemMg55Desc,
        ArmoryItemSr7Name,
        ArmoryItemSr7Desc,
        SlotLabelHc50,
        SlotLabelKr76,
        SlotLabelMg55,
        SlotLabelSr7,
        FireModeToggleHintFormat,
        OpticZoomBadgeFormat,
        ScopeHoldBreathPrompt,
        ScopeHoldingBreath,
        ScopeBreathRecovering,

        // V10: Armor-Break, Kill Confirm Banner & Multi-Kill Callouts
        DmgPopupArmorBreak,
        KillBannerElimFormat,
        KillBannerHeadshotFormat,
        KillBannerArmorBreakFormat,
        KillBannerBlastFormat,
        KillBannerMeleeFormat,
        MultiKillDouble,
        MultiKillTriple,
        MultiKillQuad,
        MultiKillPenta,
        MultiKillGodlike,

        // V13: 3rd Map (HarborDepot), Match Limits, Armory Polish, [Tab] Scoreboard & Expanded Settings
        TitleSectorTagHarbor,
        TitleMainHarbor,
        TitleSubtitleHarbor,
        MapHarborDepotName,
        MapHarborDepotTag,
        MatchKillTargetHeader,
        MatchTimeLimitHeader,
        MatchOptionEndless,
        MatchMinutesOptionFormat,
        ArmoryStarterBadge,
        ArmoryFreeUnlockHeader,
        ArmoryUnlockAllFreeTag,
        ScoreboardTitle,
        ScoreboardGoalKillsFormat,
        ScoreboardGoalEndless,
        ScoreboardTimeLeftFormat,
        ScoreboardPlayerRankFormat,
        ScoreboardColRank,
        ScoreboardColCallsign,
        ScoreboardColWeapon,
        ScoreboardColKills,
        ScoreboardColDeaths,
        ScoreboardColKd,
        ScoreboardColScore,
        ScoreboardPlayerYouTag,
        ScoreboardFooterHint,
        SettingsSecGeneral,
        SettingsSecControls,
        SettingsSecReticle,
        SettingsSecAudio,
        SettingToggleAds,
        SettingToggleCrouch,
        SettingToggleLean,
        InputModeHold,
        InputModeToggle,
        SettingCrosshairStyle,
        CrosshairStyleClassic,
        CrosshairStyleDot,
        CrosshairStyleCompact,
        SettingCrosshairThickness,
        SettingCrosshairOpacity,
        SettingShowDamageNumbers,
        SettingShowRadialReload,
        SettingsSecGraphics,
        SettingGraphicsQuality,
        QualityPresetLow,
        QualityPresetBalanced,
        QualityPresetUltra,
        SettingFpsLimit,
        FpsLimitVSync,
        FpsLimitUnlimited,
        AarVerdictFfaVictory,
        AarVerdictFfaDefeat,
        AarSubFfaKillTargetFormat,
        AarSubFfaTimeLimitFormat,
        AarFfaRankStripFormat,

        // Phase 19 / v15: 3-Slot Loadout, Tactical Stance, Laser Attachment, Pickup Prompt & Combat Toasts
        LoadoutSlotPrimaryLabel,
        LoadoutSlotSecondaryLabel,
        LoadoutSlotPistolLabel,
        LoadoutSlotPrimaryShort,
        LoadoutSlotSecondaryShort,
        LoadoutSlotPistolShort,
        LoadoutSlotEmpty,
        TacStanceBadge,
        LaserStatusOn,
        LaserStatusOff,
        LaserStatusNone,
        LaserStatusUninstalled,
        ToastTacStanceNeedsLaser,
        ToastLaserNotInstalled,
        ToastKeepOneWeapon,
        ToastLaserInstalled,
        ToastLaserAlreadyInstalled,
        PickupPromptTakeFormat,
        PickupPromptSwapFormat,
        PickupSubStoreFormat,
        PickupSubSwapFormat,
        PickupSubSameWeapon,
        PickupTagHasLaser,
        PickupTagNoLaser,
        ArmoryItemLaserName,
        ArmoryItemLaserDesc,
        ArmoryLaserInstalledTag,
        ArmoryLaserInstalledCheckTag,
        ArmoryLaserInstallCostFormat,
        ArmoryLaserInstallFreeTag,
        ArmoryLaserNoWeaponTag,
        ArmoryFeedbackLaserInstalled,
        ArmoryFeedbackLaserAlreadyInstalled,
        SettingShortRmbTacStance,

        // Stage 1-3 Polish: Dynamic AAR, Solo/FullArsenal hints, Display/Resolution, Keybinds, 8-Weapon Loadout
        AarTagFormat,
        FfaObjectiveHintFullArsenal,
        FfaObjectiveHintSoloPractice,
        PauseEconomyLocked,
        SettingDisplayMode,
        DisplayModeFullscreen,
        DisplayModeBorderless,
        DisplayModeWindowed,
        SettingResolution,
        SettingsTabGeneral,
        SettingsTabKeybinds,
        KeybindResetAll,
        KeybindPressAnyKey,
        KeybindReload,
        KeybindLeanLeft,
        KeybindLeanRight,
        KeybindTacStance,
        KeybindFireMode,
        KeybindDropWeapon,
        KeybindGrenade,
        KeybindMelee,
        KeybindInteract,
        KeybindLaser,
        KeybindInspect,
        KeybindQuickSwitch,
        LoadoutArsenalHeader,
        LoadoutSidearmHeader,
        LoadoutLaserYes,
        LoadoutLaserNo,

        // Overhaul v3.0 (5.8 -> 10.0): Game Modes, Killhouse Clear, Attachments, Ambience, Core Keybinds & Polish
        MatchGameModeHeader,
        GameModeFreeForAll,
        GameModeKillhouseClear,
        GameModeFfaDesc,
        GameModeKillhouseClearDesc,
        ClearHudBadge,
        ClearHostilesFormat,
        ClearRoomsFormat,
        ClearHostagesFormat,
        ClearTimerFormat,
        ClearBonusFormat,
        ClearPenaltyFormat,
        ClearObjectiveHint,
        ClearSplitRoomClearedFormat,
        ClearHostagePenaltyToast,
        ClearHostageLabel,
        ClearTargetLabel,
        AarVerdictClearComplete,
        AarVerdictClearFailed,
        AarSubClearFormat,
        AarClearNetTimeCap,
        AarClearRawTimeCap,
        AarClearBonusCap,
        AarClearPenaltyCap,
        AarClearBreachesCap,
        AarClearHostagesCap,
        BestClearTimeCap,
        BestClearGradeCap,
        AarVerdictFfaDraw,
        AarSubFfaDrawFormat,
        LoadoutBtnSave,
        LoadoutBtnDeployNow,
        LoadoutPreviewHint,
        LoadoutAttachmentsHeader,
        AttachSlotOptic,
        AttachSlotMuzzle,
        AttachSlotUnderbarrel,
        AttachOpticDefault,
        AttachOpticIron,
        AttachOpticMicroReflex,
        AttachOpticHolo,
        AttachOpticPrism,
        AttachMuzzleStandard,
        AttachMuzzleSuppressor,
        AttachMuzzleCompensator,
        AttachUnderbarrelNone,
        AttachUnderbarrelGrip,
        AttachUnderbarrelLaser,
        AttachStatRecoil,
        AttachStatSpread,
        AttachStatAdsSpeed,
        AttachStatStealth,
        SuppressedBadge,
        SettingAmbienceVol,
        PillOn,
        PillOff,
        PillHold,
        PillToggle,
        KeybindSectionCore,
        KeybindSectionTactical,
        KeybindMoveForward,
        KeybindMoveBack,
        KeybindMoveLeft,
        KeybindMoveRight,
        KeybindSprint,
        KeybindCrouch,
        KeybindJump,
        KeybindSlot1,
        KeybindSlot2,
        KeybindSlot3,
        KeybindFire,
        KeybindAim,
        ControlsOverlayTitle,
        ControlsOverlayHint,
        BtnControlsGuide,
        ControlsOverlayClose,
        LoadoutActiveKitFormat,
        ClearParSummaryFormat,
        ArmoryWaypointLabel,
        ArmoryPausedBadge
    }

    /// <summary>
    /// Central Simplified Chinese (default) + English runtime localization table for OPERATION: IRON KILLHOUSE.
    /// Fires OnLanguageChanged whenever the active GameLanguage switches at runtime.
    /// </summary>
    public static class TacOpsLoc
    {
        private readonly struct Entry
        {
            public readonly string Zh;
            public readonly string En;

            public Entry(string zh, string en)
            {
                Zh = zh;
                En = en;
            }
        }

        private static Entry ModelName(WeaponId id)
        {
            string name = TacOpsWeaponPresets.GetCleanDisplayName(id);
            return new Entry(name, name);
        }

        private static readonly Dictionary<LocKey, Entry> Table = new Dictionary<LocKey, Entry>(128)
        {
            // --- Title Screen ---
            { LocKey.TitleSectorTag,        new Entry("04号战区 // 日间实战演习", "SECTOR 04 // DAYLIGHT KILLHOUSE SIM") },
            { LocKey.TitleOperationEyebrow, new Entry("行动代号：", "OPERATION:") },
            { LocKey.TitleMain,             new Entry("钢铁杀戮屋", "IRON KILLHOUSE") },
            { LocKey.TitleSubtitle,         new Entry("现代战术射击模拟", "MODERN TACTICAL COMBAT SIM") },
            { LocKey.BtnDeploy,             new Entry("开始部署", "DEPLOY") },
            { LocKey.BtnLoadout,            new Entry("武器配装", "LOADOUT") },
            { LocKey.BtnSettings,           new Entry("系统设置", "SETTINGS") },
            { LocKey.BtnQuit,               new Entry("退出游戏", "QUIT") },
            { LocKey.BestHeader,            new Entry("个人最佳战绩", "PERSONAL BEST RECORD") },
            { LocKey.BestScoreCap,          new Entry("得分", "SCORE") },
            { LocKey.BestGradeCap,          new Entry("评级", "GRADE") },
            { LocKey.BestTimeCap,           new Entry("用时", "CLEAR TIME") },
            { LocKey.NoRecord,              new Entry("暂无记录", "NO RECORD") },
            { LocKey.ControlsLegend,        new Entry("[1-3] 切枪 · [Q/E] 探头 · [H] 据枪 · [T] 丢枪 · [F] 拾取/军械库 · [G] 手雷", "[1-3] SLOTS · [Q/E] LEAN · [H] TAC-STANCE · [T] DROP · [F] PICKUP/ARMORY · [G] FRAG") },

            // --- Loadout Screen ---
            { LocKey.LoadoutTitle,          new Entry("武器配装", "TACTICAL LOADOUT") },
            { LocKey.LoadoutSubtitle,       new Entry("选择武器并调整配件", "Select a weapon to customize its attachments") },
            { LocKey.LoadoutPrimaryHeader,  new Entry("主武器", "PRIMARY") },
            { LocKey.WeaponM4A1Name,        ModelName(WeaponId.M4A1) },
            { LocKey.WeaponM4A1Spec,        new Entry("5.56mm 突击步枪 · 30发 · 750 RPM · 1.24x 全息圈点瞄镜", "5.56 AR · 30 RD · 750 RPM · 1.24x TACTICAL HOLO") },
            { LocKey.WeaponMP7Name,         ModelName(WeaponId.MP7) },
            { LocKey.WeaponMP7Spec,         new Entry("4.6mm 消音冲锋枪 · 30发 · 900 RPM · 开放红点 · 低焰消音", "4.6 SUPP SMG · 30 RD · 900 RPM · OPEN REFLEX") },
            { LocKey.WeaponM1911Name,       ModelName(WeaponId.M1911) },
            { LocKey.WeaponM870Name,        ModelName(WeaponId.M870) },
            { LocKey.WeaponFragName,        new Entry("破片手雷", "FRAG GRENADE") },
            { LocKey.WeaponMeleeName,       new Entry("战术近战", "TACTICAL MELEE") },
            { LocKey.WeaponKickName,        new Entry("战术破门踹", "BREACH KICK") },
            { LocKey.LoadoutEquipped,       new Entry("已装备", "EQUIPPED") },
            { LocKey.StatFirepower,         new Entry("火力", "FIREPOWER") },
            { LocKey.StatFireRate,          new Entry("射速", "FIRE RATE") },
            { LocKey.StatMobility,          new Entry("弹容", "CAPACITY") },
            { LocKey.StatControl,           new Entry("弹速", "VELOCITY") },
            { LocKey.LoadoutSidearmLabel,   new Entry("副武器：WK-11 Viper / R08 (3号槽位)", "SIDEARM: WK-11 Viper / R08 (SLOT [3])") },
            { LocKey.LoadoutBreacherLabel,  new Entry("Herrington 11-87 Police · 12 号 · 8 发", "Herrington 11-87 Police · 12 GA · 8 RD") },
            { LocKey.LoadoutFragLabel,      new Entry("破片手雷 ×2", "LETHAL: FRAG x2") },
            { LocKey.LoadoutReticleHeader,  new Entry("光学准星颜色", "OPTIC RETICLE COLOR") },
            { LocKey.ReticleAmber,          new Entry("琥珀", "AMBER") },
            { LocKey.ReticleCrimson,        new Entry("绯红", "CRIMSON") },
            { LocKey.ReticleCyan,           new Entry("冰青", "CYAN") },
            { LocKey.ReticleGreen,          new Entry("翠绿", "GREEN") },
            { LocKey.ActiveOpticFormat,     new Entry("当前准星：{0}", "ACTIVE OPTIC: {0}") },
            { LocKey.BtnBack,               new Entry("返回", "BACK") },
            { LocKey.BtnConfirmDeploy,      new Entry("确认部署", "DEPLOY TO KILLHOUSE") },

            // --- Pause Overlay ---
            { LocKey.PauseTitle,            new Entry("行动已暂停", "OPERATION PAUSED") },
            { LocKey.PauseTelemetryFormat,  new Entry("当前状态 // 波次 {0}/{1} · 得分 {2:N0} · 命中率 {3:0}%", "STATUS // WAVE {0}/{1} · SCORE {2:N0} · ACC {3:0}%") },
            { LocKey.BtnResume,             new Entry("继续行动", "RESUME") },
            { LocKey.BtnRedeploy,           new Entry("重新部署", "REDEPLOY") },
            { LocKey.BtnMainMenu,           new Entry("返回主菜单", "MAIN MENU") },

            // --- Settings Panel ---
            { LocKey.SettingsTitle,              new Entry("系统设置", "TACTICAL SETTINGS") },
            { LocKey.SettingsSubtitle,           new Entry("更改即时生效", "Changes take effect immediately") },
            { LocKey.SettingLanguage,            new Entry("界面语言", "LANGUAGE") },
            { LocKey.SettingLanguageButtonLabel, new Entry("简体中文 / English", "简体中文 / English") },
            { LocKey.LanguageZhCnName,           new Entry("简体中文", "简体中文") },
            { LocKey.LanguageEnUsName,           new Entry("English", "English") },
            { LocKey.SettingAutoReload,          new Entry("0弹自动换弹", "AUTO-RELOAD AT 0") },
            { LocKey.SettingMouseSens,           new Entry("鼠标灵敏度", "MOUSE SENSITIVITY") },
            { LocKey.SettingAdsMult,             new Entry("开镜灵敏度倍率", "ADS MULTIPLIER") },
            { LocKey.SettingFov,                 new Entry("视野角度 (FOV)", "FIELD OF VIEW (FOV)") },
            { LocKey.SettingInvertY,             new Entry("反转 Y 轴", "INVERT Y-AXIS") },
            { LocKey.SettingMasterVol,           new Entry("主音量", "MASTER VOLUME") },
            { LocKey.SettingSfxVol,              new Entry("音效音量", "SFX VOLUME") },
            { LocKey.SettingMusicVol,            new Entry("音乐音量", "MUSIC VOLUME") },
            { LocKey.ToggleButtonHint,           new Entry("更改", "CHANGE") },
            { LocKey.StateOn,                    new Entry("开启", "ON") },
            { LocKey.StateOff,                   new Entry("关闭", "OFF") },
            { LocKey.BtnResetDefaults,           new Entry("恢复默认", "RESET DEFAULTS") },
            { LocKey.BtnSaveAndBack,             new Entry("保存并返回", "APPLY & BACK") },

            // --- After-Action Report ---
            { LocKey.AarTag,                new Entry("战后复盘报告 // 行动代号：钢铁杀戮屋", "AFTER-ACTION DEBRIEF // OPERATION: IRON KILLHOUSE") },
            { LocKey.AarVerdictVictory,     new Entry("区域已肃清", "AREA SECURED") },
            { LocKey.AarVerdictDefeat,      new Entry("阵亡 — 行动失败", "KIA — OPERATION FAILED") },
            { LocKey.AarSubVictory,         new Entry("全部敌方波次已消灭 // 钢铁杀戮屋安全", "ALL HOSTILE WAVES NEUTRALIZED // IRON KILLHOUSE CLEARED") },
            { LocKey.AarSubDefeatFormat,    new Entry("特战干员于第 {0} 波阵亡 // 战后复盘就绪", "OPERATOR NEUTRALIZED ON WAVE {0} // DEBRIEF READY") },
            { LocKey.AarGradeCaption,       new Entry("作战评级", "GRADE") },
            { LocKey.AarWavesClearedFormat, new Entry("完成波次：{0} / {1}", "WAVES CLEARED: {0} / {1}") },
            { LocKey.AarKillsCap,           new Entry("击杀数", "ELIMINATIONS") },
            { LocKey.AarHeadshotsCap,       new Entry("爆头数", "HEADSHOTS") },
            { LocKey.AarAccuracyCap,        new Entry("命中率", "ACCURACY") },
            { LocKey.AarStreakCap,          new Entry("最高连杀", "MAX STREAK") },
            { LocKey.AarTimeCap,            new Entry("作战用时", "CLEAR TIME") },
            { LocKey.AarScoreCap,           new Entry("总得分", "TOTAL SCORE") },
            { LocKey.AarNewRecord,          new Entry("刷新纪录", "NEW BEST") },
            { LocKey.BtnRedeployAgain,      new Entry("再次部署", "REDEPLOY") },

            // --- HUD Compass & Telemetry ---
            { LocKey.CompassN,                       new Entry("北", "N") },
            { LocKey.CompassNE,                      new Entry("东北", "NE") },
            { LocKey.CompassE,                       new Entry("东", "E") },
            { LocKey.CompassSE,                      new Entry("东南", "SE") },
            { LocKey.CompassS,                       new Entry("南", "S") },
            { LocKey.CompassSW,                      new Entry("西南", "SW") },
            { LocKey.CompassW,                       new Entry("西", "W") },
            { LocKey.CompassNW,                      new Entry("西北", "NW") },
            { LocKey.HudWaveFormat,                  new Entry("波次 {0}/{1}", "WAVE {0}/{1}") },
            { LocKey.HudHostilesFormat,              new Entry("剩余敌军 {0:00}", "HOSTILES {0:00}") },
            { LocKey.HudNextWaveFormat,              new Entry("下波 {0}s", "NEXT WAVE {0}s") },
            { LocKey.HudScoreFormat,                 new Entry("得分 {0:N0}", "SCORE {0:N0}") },
            { LocKey.HudObjectiveDefault,            new Entry("消灭全部敌方武装", "ELIMINATE ALL HOSTILE FORCES") },
            { LocKey.HudObjectiveRemainingFormat,    new Entry("消灭剩余敌军 (剩余 {0} 名)", "ELIMINATE HOSTILES ({0} REMAINING)") },
            { LocKey.HudObjectiveFinalFormat,        new Entry("消灭最终波次与精英指挥官 (剩余 {0} 名)", "ELIMINATE FINAL WAVE & COMMANDER ({0} LEFT)") },
            { LocKey.HudObjectiveIntermissionFormat, new Entry("前往西侧补给站整备 ({0}s)", "RESUPPLY AT WEST STAGING BAY ({0}s)") },
            { LocKey.HudObjectiveSecured,            new Entry("区域已肃清", "KILLHOUSE SECURED") },
            { LocKey.HudObjectiveStandby,            new Entry("准备部署", "PREPARE FOR DEPLOYMENT") },

            // --- HUD Health & Stance ---
            { LocKey.HudHpCaption,    new Entry("生命", "HP") },
            { LocKey.StanceReady,     new Entry("就绪", "READY") },
            { LocKey.StanceCritical,  new Entry("危急", "CRITICAL") },
            { LocKey.StanceSlide,     new Entry("滑铲", "SLIDE") },
            { LocKey.StanceTacSprint, new Entry("战术冲刺", "TAC SPRINT") },
            { LocKey.StanceSprint,    new Entry("冲刺", "SPRINT") },
            { LocKey.StanceCrouch,    new Entry("蹲伏", "CROUCH") },
            { LocKey.StanceAds,       new Entry("瞄准", "ADS") },

            // --- HUD Weapon Card & Laser ---
            { LocKey.FireModeAuto,    new Entry("全自动", "AUTO") },
            { LocKey.FireModeSemi,    new Entry("半自动", "SEMI") },
            { LocKey.FireModeBurst,   new Entry("点射", "BURST") },
            { LocKey.ReloadingText,   new Entry("装弹中...", "RELOADING...") },
            { LocKey.ReloadPrompt,    new Entry("[R] 换弹", "[R] RELOAD") },
            { LocKey.ReloadMagEmpty,  new Entry("[R] 换弹 — 弹匣已空", "[R] RELOAD — MAG EMPTY") },
            { LocKey.NoAmmoPrompt,    new Entry("弹药耗尽 — 按 [F] 补给", "NO AMMO — RESUPPLY [F]") },
            { LocKey.LaserOnBadge,    new Entry("[L] 镭射 开", "[L] LASER ON") },
            { LocKey.LaserOffBadge,   new Entry("[L] 镭射 关", "[L] LASER OFF") },
            { LocKey.HudSlotKeyHints, new Entry("[1-3] 切枪  [Q/E] 探头  [H] 据枪  [T] 丢枪  [F] 拾取/军械库  [G] 手雷  [F1] 键位", "[1-3] SLOTS  [Q/E] LEAN  [H] TAC-STANCE  [T] DROP  [F] PICKUP/ARMORY  [G] FRAG  [F1] CONTROLS") },

            // --- HUD Kill Feed & Banners ---
            { LocKey.EnemyRifleman,         new Entry("突击兵", "RIFLEMAN") },
            { LocKey.EnemyRusher,           new Entry("冲锋兵", "CQB RUSHER") },
            { LocKey.EnemyHeavyGunner,      new Entry("重装机枪手", "HEAVY GUNNER") },
            { LocKey.EnemyCommander,        new Entry("精英指挥官", "ELITE COMMANDER") },
            { LocKey.EnemyHostile,          new Entry("敌方目标", "HOSTILE") },
            { LocKey.KillHeadshotFormat,    new Entry("爆头 // {0}", "HEADSHOT // {0}") },
            { LocKey.KillBlastFormat,       new Entry("爆破击杀 // {0}", "BLAST KILL // {0}") },
            { LocKey.KillMeleeFormat,       new Entry("近战击杀 // {0}", "MELEE KILL // {0}") },
            { LocKey.KillEliminationFormat, new Entry("击杀{0}", "ELIMINATION // {0}") },
            { LocKey.ScoreHeadshotBonus,    new Entry("爆头击杀", "HEADSHOT BONUS") },
            { LocKey.ScoreTacticalBonus,    new Entry("战术加分", "TACTICAL BONUS") },
            { LocKey.ScoreStreakFormat,     new Entry("连杀 ×{0}", "STREAK x{0}") },
            { LocKey.ResupplyFeedText,      new Entry("已补充弹药与破片手雷", "AMMO & FRAGS RESUPPLIED") },
            { LocKey.ResupplyFeedBadge,     new Entry("已满", "FULL") },
            { LocKey.BannerSubDefault,      new Entry("战术指挥部通报", "TACTICAL COMMAND UPDATE") },
            { LocKey.BannerSubCleared,      new Entry("战区状态确认", "SECTOR STATUS CONFIRMED") },
            { LocKey.BannerSubThreat,       new Entry("高危威胁警报", "HIGH-PRIORITY THREAT ALERT") },

            // --- Wave Director & Resupply ---
            { LocKey.WaveStartGenericFormat,        new Entry("第 {0} 波 // 敌军突入中", "WAVE {0} // HOSTILES INBOUND") },
            { LocKey.WaveStart1,                    new Entry("第 1 波 // 敌军突入中 — 突击步枪小队", "WAVE 1 // BREACH DETECTED — HOSTILE RIFLE SQUAD") },
            { LocKey.WaveStart2,                    new Entry("第 2 波 // 敌军突入中 — 侧翼冲锋兵逼近", "WAVE 2 // FLANK ALERT — CQB RUSHERS INBOUND") },
            { LocKey.WaveStart3,                    new Entry("第 3 波 // 敌军突入中 — 重装机枪手出现", "WAVE 3 // HEAVY ARMOR — AIM FOR VISOR SLIT") },
            { LocKey.WaveStart4,                    new Entry("第 4 波 // 敌军突入中 — 双重装火力压制", "WAVE 4 // REINFORCEMENTS — DUAL HEAVY SUPPRESSION") },
            { LocKey.WaveStart5,                    new Entry("第 5 波 // 敌军突入中 — 精英指挥官登场", "WAVE 5 // FINAL WAVE — ELITE COMMANDER ON FIELD") },
            { LocKey.WaveSubHostilesFormat,         new Entry("战区侦测到 {0} 名敌军武装", "{0} HOSTILES DETECTED IN COMPOUND") },
            { LocKey.WaveSubInbound,                new Entry("敌军正在突入战区", "HOSTILES INBOUND") },
            { LocKey.WaveClearedIntermissionFormat, new Entry("第 {0} 波已肃清 — 前往西侧补给站整备", "WAVE {0} CLEARED — RESUPPLY AT WEST STAGING BAY") },
            { LocKey.WaveAllClearedBanner,          new Entry("全部敌军已消灭 // 区域已肃清", "ALL HOSTILES ELIMINATED // AREA SECURED") },
            { LocKey.ResupplyPromptReady,           new Entry("[F] 补充弹药与破片手雷", "[F] RESUPPLY AMMO & FRAGS") },
            { LocKey.ResupplyPromptRechargingFormat,new Entry("补给站整备中 ({0}s)", "RESUPPLY RECHARGING ({0}s)") },
            { LocKey.ResupplyCompletedBanner,       new Entry("已补充弹药、手雷与护甲刺激剂", "RESUPPLIED // FULL AMMO, FRAGS & +35 HP STIM") },

            // --- Phase 9B: Map Selector & Physics Destruction Sandbox ---
            { LocKey.TitleSectorTagBreach,   new Entry("09号工坊 // 自由混战破坏沙盒", "SECTOR 09 // FFA BREACH ARENA") },
            { LocKey.TitleMainBreach,        new Entry("破坏工坊", "BREACH HOUSE") },
            { LocKey.TitleSubtitleBreach,    new Entry("全员大乱斗 · 物理破坏 · 军械补给", "FFA BRAWL · PHYSICS BREACH · ARMORY") },
            { LocKey.MapSelectorHeader,      new Entry("作战地图选择", "OPERATION MAP") },
            { LocKey.MapBreachHouseName,     new Entry("破坏工坊 [双层破墙]", "BREACH HOUSE [2F BREACH]") },
            { LocKey.MapBreachHouseTag,      new Entry("全员混战 · 可拆软墙 · 补给站购枪", "FFA BRAWL · SOFT WALLS · ARMORY SHOP") },
            { LocKey.MapKillhouseName,       new Entry("钢铁杀戮屋 [经典靶场]", "IRON KILLHOUSE [CLASSIC]") },
            { LocKey.MapKillhouseTag,        new Entry("经典日间靶场 · 自由乱斗演习", "CLASSIC DAYLIGHT RANGE · FFA SIM") },
            { LocKey.BtnSwitchMap,           new Entry("切换地图", "SWITCH MAP") },
            { LocKey.PropNamePropane,        new Entry("高压气瓶", "PROPANE TANK") },
            { LocKey.PropNameExtinguisher,   new Entry("灭火器", "EXTINGUISHER") },
            { LocKey.PropNameBarrel,         new Entry("爆燃油桶", "FUEL BARREL") },
            { LocKey.PropNameCrate,          new Entry("补给木箱", "SUPPLY CRATE") },
            { LocKey.PropNameDesk,           new Entry("办公桌", "OFFICE DESK") },
            { LocKey.PropNameShelf,          new Entry("钢铁货架", "STEEL SHELF") },
            { LocKey.PropNameGeneric,        new Entry("物理道具", "PHYSICS PROP") },
            { LocKey.PromptGrabFormat,       new Entry("[E] 抓起{0} / [LMB] 投掷", "[E] GRAB {0} / [LMB] THROW") },
            { LocKey.PromptHoldingFormat,    new Entry("[LMB] 投掷{0} / [E] 放下", "[LMB] THROW {0} / [E] DROP") },
            { LocKey.PromptKickDoor,         new Entry("[F] 踹门", "[F] KICK DOOR") },
            { LocKey.PromptKickGlass,        new Entry("[F] 踹碎玻璃", "[F] SHATTER GLASS") },
            { LocKey.PromptKickWall,         new Entry("[F] 破拆软墙", "[F] BREACH WALL") },
            { LocKey.PromptKickPropFormat,   new Entry("[E] 抓起{0} / [LMB] 投掷  ·  [F] 踢飞", "[E] GRAB {0} / [LMB] THROW  ·  [F] KICK") },

            // --- Phase 10A: Continuous FFA Brawl, Match Config, Armor, Respawn, Damage Popups & Armory Shop ---
            { LocKey.MatchBotCountHeader,        new Entry("人机数量", "BOT COUNT") },
            { LocKey.MatchBotCountValueFormat,   new Entry("{0} 名", "{0} BOTS") },
            { LocKey.MatchDifficultyHeader,      new Entry("人机智能", "AI DIFFICULTY") },
            { LocKey.DifficultyRecruit,          new Entry("新兵", "RECRUIT") },
            { LocKey.DifficultyVeteran,          new Entry("老兵", "VETERAN") },
            { LocKey.DifficultyElite,            new Entry("精英", "ELITE") },
            { LocKey.DifficultyMaster,           new Entry("大师", "MASTER") },
            { LocKey.FfaTopBarFormat,            new Entry("大乱斗 | 资金 ${0} | 击杀 {1} | 存活人机 {2}/{3} | 难度: {4}", "FFA | CREDITS ${0} | KILLS {1} | BOTS {2}/{3} | AI: {4}") },
            { LocKey.FfaModeBadge,               new Entry("大乱斗", "FFA") },
            { LocKey.FfaCreditsFormat,           new Entry("资金 ${0}", "CREDITS ${0}") },
            { LocKey.FfaKillsFormat,             new Entry("击杀 {0}", "KILLS {0}") },
            { LocKey.FfaBotsFormat,              new Entry("存活人机 {0}/{1}", "BOTS {0}/{1}") },
            { LocKey.FfaDiffFormat,              new Entry("难度: {0}", "AI: {0}") },
            { LocKey.FfaObjectiveHint,           new Entry("击杀赚取资金 · 补给站按 [F] 购枪与护甲", "EARN CREDITS ON KILLS · PRESS [F] AT SUPPLY STATION") },
            { LocKey.PauseFfaTelemetryFormat,    new Entry("大乱斗 // 资金 ${0} · 击杀 {1} · 阵亡 {2} · 难度: {3}", "FFA // CREDITS ${0} · KILLS {1} · DEATHS {2} · AI: {3}") },
            { LocKey.HudBodyArmorCaption,        new Entry("护甲", "ARMOR") },
            { LocKey.HudHelmetArmorCaption,      new Entry("头甲", "HELMET") },
            { LocKey.HudSpawnInvulnFormat,       new Entry("复活无敌保护 {0:0.0}s", "SPAWN PROTECTION {0:0.0}s") },
            { LocKey.HudRespawnTitle,            new Entry("已阵亡", "KILLED IN ACTION") },
            { LocKey.HudRespawnCountdownFormat,  new Entry("阵亡 // {0:0.0} 秒后于安全点重新部署", "KIA // REDEPLOYING AT SAFE ZONE IN {0:0.0}s") },
            { LocKey.HudRespawnSubHint,          new Entry("已购武器与可用资金将完整保留", "OWNED WEAPONS & CREDITS PRESERVED") },
            { LocKey.SlotLabelVx4,               new Entry("[5] TR15", "[5] TR15") },
            { LocKey.SlotLabelPdw7,              new Entry("[3] MKR9", "[3] MKR9") },
            { LocKey.SlotLabelB12,               new Entry("[4] 11-87 P", "[4] 11-87 P") },
            { LocKey.SlotLabelP45,               new Entry("[1] WK-11", "[1] WK-11") },
            { LocKey.SlotLockedTag,              new Entry("未购", "LOCKED") },
            { LocKey.DmgPopupBodyFormat,         new Entry("-{0}", "-{0}") },
            { LocKey.DmgPopupArmorFormat,        new Entry("护甲 -{0}", "ARMOR -{0}") },
            { LocKey.DmgPopupHeadshotFormat,     new Entry("爆头 -{0}", "HEADSHOT -{0}") },
            { LocKey.DmgPopupKill,               new Entry("击杀!", "KILL!") },
            { LocKey.ArmoryTitle,                new Entry("补给站", "ARMORY") },
            { LocKey.ArmorySubtitle,             new Entry("按数字键购买，武器槽已满时会掉落旧枪。", "Use the number keys to buy. A full slot drops its previous weapon.") },
            { LocKey.ArmoryCreditsLabelFormat,   new Entry("余额   ${0}", "CREDITS   ${0}") },
            { LocKey.ArmoryCloseBtn,             new Entry("关闭 [F / ESC]", "CLOSE [F / ESC]") },
            { LocKey.ArmoryOwnedTag,             new Entry("已拥有", "OWNED") },
            { LocKey.ArmoryFullTag,              new Entry("已满级", "MAXED") },
            { LocKey.ArmoryCostFormat,           new Entry("${0}", "${0}") },
            { LocKey.ArmoryItemAmmoName,         new Entry("弹药与手雷补满", "AMMO & GRENADES REFILL") },
            { LocKey.ArmoryItemAmmoDesc,         new Entry("补满全部已购武器弹药与破片手雷", "REFILL ALL OWNED WEAPONS & FRAGS") },
            { LocKey.ArmoryItemSmgName,          ModelName(WeaponId.MP7) },
            { LocKey.ArmoryItemSmgDesc,          new Entry("30 发  /  900 RPM  /  高机动", "30 RD  /  900 RPM  /  MOBILE") },
            { LocKey.ArmoryItemShotgunName,      ModelName(WeaponId.M870) },
            { LocKey.ArmoryItemShotgunDesc,      new Entry("8 发  /  逐发装填  /  破拆", "8 SHELLS  /  BREACHING") },
            { LocKey.ArmoryItemCarbineName,      ModelName(WeaponId.M4A1) },
            { LocKey.ArmoryItemCarbineDesc,      new Entry("30 发  /  750 RPM  /  均衡", "30 RD  /  750 RPM  /  BALANCED") },
            { LocKey.ArmoryItemLightArmorName,   new Entry("轻型身体护甲 +50", "LIGHT BODY ARMOR +50") },
            { LocKey.ArmoryItemLightArmorDesc,   new Entry("增加 50 点战术防弹衣护甲（可叠加至上限 100）", "ADDS +50 BODY ARMOR (STACKS UP TO 100)") },
            { LocKey.ArmoryItemHeavyArmorName,   new Entry("重型身体护甲 +100", "HEAVY BODY ARMOR +100") },
            { LocKey.ArmoryItemHeavyArmorDesc,   new Entry("直接补满 100 点重型防弹衣护甲", "FULL 100 HEAVY BODY ARMOR") },
            { LocKey.ArmoryItemHelmetName,       new Entry("战术防弹头盔 +60", "BALLISTIC HELMET +60") },
            { LocKey.ArmoryItemHelmetDesc,       new Entry("补满 60 点防弹头甲 · 抵御爆头伤害", "FULL 60 HELMET ARMOR · HEADSHOT PROTECTION") },
            { LocKey.ArmoryFeedbackPurchased,    new Entry("购买成功！", "PURCHASED!") },
            { LocKey.ArmoryFeedbackInsufficient, new Entry("资金不足", "INSUFFICIENT CREDITS") },
            { LocKey.ArmoryFeedbackAlreadyOwned, new Entry("已拥有", "ALREADY OWNED") },
            { LocKey.ArmoryFeedbackAlreadyFull,  new Entry("已满级", "ALREADY FULL") },
            { LocKey.ArmoryFeedbackUnavailable,  new Entry("当前不可购买", "UNAVAILABLE") },
            { LocKey.ArmoryPromptOpen,           new Entry("[F] 打开军械补给站", "[F] OPEN ARMORY") },
            { LocKey.KillBotVsBotFormat,         new Entry("{0} 击杀 {1}", "{0} KILLED {1}") },
            { LocKey.KillBotVsBotHeadshotFormat, new Entry("{0} 爆头 {1}", "{0} HEADSHOT {1}") },

            // --- Phase 11A: AAA Player Death Screen & Killer Attribution ---
            { LocKey.DeathEliminatedByFormat,    new Entry("被 {0} 击杀", "ELIMINATED BY {0}") },
            { LocKey.DeathHeadshotByFormat,      new Entry("被 {0} 爆头击杀", "HEADSHOT BY {0}") },
            { LocKey.DeathRespawnStatusFormat,   new Entry("{0:F1} 秒后于安全点重新部署 · 已购武器与资金保留", "REDEPLOYING AT SAFE ZONE IN {0:F1}s · WEAPONS & CREDITS PRESERVED") },
            { LocKey.DeathKillerBlast,           new Entry("爆破冲击波", "BLAST SHOCKWAVE") },
            { LocKey.DeathKillerHazard,          new Entry("战区爆炸", "COMBAT HAZARD") },

            // --- Phase 12 / v9: 8-Gun Arsenal, Weapon Categories, 4 Stat Bars, Optics & Weapon Mode Toggle ---
            { LocKey.WeaponHc50Name,             ModelName(WeaponId.HC50) },
            { LocKey.WeaponKr76Name,             ModelName(WeaponId.KR76) },
            { LocKey.WeaponMg55Name,             ModelName(WeaponId.MG55) },
            { LocKey.WeaponSr7Name,              ModelName(WeaponId.SR7) },
            { LocKey.CatPistol,                  new Entry("手枪", "PISTOL") },
            { LocKey.CatSmg,                     new Entry("冲锋枪", "SMG") },
            { LocKey.CatShotgun,                 new Entry("霰弹枪", "SHOTGUN") },
            { LocKey.CatAssaultRifle,            new Entry("突击步枪", "ASSAULT RIFLE") },
            { LocKey.CatLmg,                     new Entry("轻机枪", "LMG") },
            { LocKey.CatSniper,                  new Entry("狙击步枪", "SNIPER") },
            { LocKey.ArmoryStatDamage,           new Entry("伤害", "DMG") },
            { LocKey.ArmoryStatFireRate,         new Entry("射速", "ROF") },
            { LocKey.ArmoryStatCapacity,         new Entry("弹容", "MAG") },
            { LocKey.ArmoryStatVelocity,         new Entry("弹速", "VEL") },
            { LocKey.MatchWeaponModeHeader,      new Entry("武器模式", "WEAPON MODE") },
            { LocKey.WeaponModeEconomy,          new Entry("经济购买(手枪开局)", "ECONOMY (PISTOL)") },
            { LocKey.WeaponModeFullArsenal,      new Entry("全部开放", "FULL ARSENAL (10 GUNS)") },
            { LocKey.ArmoryUnlockAllBtn,         new Entry("一键解锁全军火库 (免费)", "UNLOCK FULL ARSENAL (FREE)") },
            { LocKey.ArmoryUnlockAllActive,      new Entry("全军火库已解锁 (8/8 · 免费)", "FULL ARSENAL ACTIVE (8/8)") },
            { LocKey.PauseToggleWeaponMode,      new Entry("武器模式：经济购买 → 解锁全部 10 把枪", "MODE: ECONOMY -> UNLOCK ALL 10") },
            { LocKey.PauseFullArsenalActive,     new Entry("武器模式：全军火库已解锁 (8/8)", "MODE: FULL ARSENAL (8/8)") },
            { LocKey.ArmoryWeaponsSection,       new Entry("武器", "WEAPONS") },
            { LocKey.ArmoryGearSection,          new Entry("补给与护甲", "SUPPLY & ARMOR") },
            { LocKey.ArmoryItemHc50Name,         ModelName(WeaponId.HC50) },
            { LocKey.ArmoryItemHc50Desc,         new Entry("7 发  /  大口径左轮", "7 RD  /  HEAVY REVOLVER") },
            { LocKey.ArmoryItemKr76Name,         ModelName(WeaponId.KR76) },
            { LocKey.ArmoryItemKr76Desc,         new Entry("30 发  /  600 RPM  /  高穿透", "30 RD  /  600 RPM  /  HIGH PEN") },
            { LocKey.ArmoryItemMg55Name,         ModelName(WeaponId.MG55) },
            { LocKey.ArmoryItemMg55Desc,         new Entry("75 发  /  720 RPM  /  持续压制", "75 RD  /  720 RPM  /  SUPPORT") },
            { LocKey.ArmoryItemSr7Name,          ModelName(WeaponId.SR7) },
            { LocKey.ArmoryItemSr7Desc,          new Entry("10 发  /  4× 与 8× 变倍", "10 RD  /  4× & 8× SCOPE") },
            { LocKey.SlotLabelHc50,              new Entry("[2] R08", "[2] R08") },
            { LocKey.SlotLabelKr76,              new Entry("[6] AK105", "[6] AK105") },
            { LocKey.SlotLabelMg55,              new Entry("[7] MX68", "[7] MX68") },
            { LocKey.SlotLabelSr7,               new Entry("[8] Mk14EBR", "[8] Mk14EBR") },
            { LocKey.FireModeToggleHintFormat,   new Entry("{0} [B]", "{0} [B]") },
            { LocKey.OpticZoomBadgeFormat,       new Entry("{0:0.0}X 瞄镜", "{0:0.0}X OPTIC") },
            { LocKey.ScopeHoldBreathPrompt,      new Entry("[Shift] 屏息稳镜", "[Shift] HOLD BREATH") },
            { LocKey.ScopeHoldingBreath,         new Entry("屏息稳镜中", "STEADY") },
            { LocKey.ScopeBreathRecovering,      new Entry("换气恢复中", "RECOVERING") },

            // --- V10: Armor-Break, Kill Confirm Banner & Multi-Kill Callouts ---
            { LocKey.DmgPopupArmorBreak,         new Entry("破甲!", "ARMOR BREAK!") },
            { LocKey.KillBannerElimFormat,       new Entry("击杀 +{0}", "KILL +{0}") },
            { LocKey.KillBannerHeadshotFormat,   new Entry("爆头击杀 +{0}", "HEADSHOT +{0}") },
            { LocKey.KillBannerArmorBreakFormat, new Entry("破甲 +{0}", "ARMOR BREAK +{0}") },
            { LocKey.KillBannerBlastFormat,      new Entry("爆破击杀 +{0}", "BLAST KILL +{0}") },
            { LocKey.KillBannerMeleeFormat,      new Entry("近战击杀 +{0}", "MELEE KILL +{0}") },
            { LocKey.MultiKillDouble,            new Entry("双杀", "DOUBLE KILL") },
            { LocKey.MultiKillTriple,            new Entry("三杀", "TRIPLE KILL") },
            { LocKey.MultiKillQuad,              new Entry("四杀", "QUAD KILL") },
            { LocKey.MultiKillPenta,             new Entry("五杀", "PENTA KILL") },
            { LocKey.MultiKillGodlike,           new Entry("超神连杀", "UNSTOPPABLE") },

            // --- V13: 3rd Map (HarborDepot), Match Limits, Armory Polish, [Tab] Scoreboard & Expanded Settings ---
            { LocKey.TitleSectorTagHarbor,       new Entry("07号港务 // 大型三线工业货场", "SECTOR 07 // 3-LANE PORT ARENA") },
            { LocKey.TitleMainHarbor,            new Entry("7号港务货场", "HARBOR DEPOT") },
            { LocKey.TitleSubtitleHarbor,        new Entry("大型三线混战 · 集装箱港湾 · 军械补给", "3-LANE FFA · PORT COMPLEX · ARMORY") },
            { LocKey.MapHarborDepotName,         new Entry("7号港务货场 [大型三线]", "HARBOR DEPOT [3-LANE FFA]") },
            { LocKey.MapHarborDepotTag,          new Entry("三线混战 · 集装箱卡车 · 瞭望狙击塔", "3-LANE FFA · CARGO YARD · GUARD TOWERS") },
            { LocKey.MatchKillTargetHeader,      new Entry("击杀目标", "KILL TARGET") },
            { LocKey.MatchTimeLimitHeader,       new Entry("时间上限", "TIME LIMIT") },
            { LocKey.MatchOptionEndless,         new Entry("无尽", "ENDLESS") },
            { LocKey.MatchMinutesOptionFormat,   new Entry("{0}分", "{0}M") },
            { LocKey.ArmoryStarterBadge,         new Entry("WK-11 Viper 已配备", "WK-11 Viper EQUIPPED") },
            { LocKey.ArmoryFreeUnlockHeader,     new Entry("沙盒畅玩 · 免费解锁", "SANDBOX · FREE UNLOCK") },
            { LocKey.ArmoryUnlockAllFreeTag,     new Entry("免费", "FREE") },
            { LocKey.ScoreboardTitle,            new Entry("实时战绩榜", "LIVE SCOREBOARD") },
            { LocKey.ScoreboardGoalKillsFormat,  new Entry("目标 {0} 击杀", "GOAL {0} KILLS") },
            { LocKey.ScoreboardGoalEndless,      new Entry("无尽模式", "ENDLESS") },
            { LocKey.ScoreboardTimeLeftFormat,   new Entry("剩余 {0}", "TIME {0}") },
            { LocKey.ScoreboardPlayerRankFormat, new Entry("当前排名 #{0}/{1}", "RANK #{0}/{1}") },
            { LocKey.ScoreboardColRank,          new Entry("排名", "RANK") },
            { LocKey.ScoreboardColCallsign,      new Entry("代号", "CALLSIGN") },
            { LocKey.ScoreboardColWeapon,        new Entry("主武器", "WEAPON") },
            { LocKey.ScoreboardColKills,         new Entry("击杀", "KILLS") },
            { LocKey.ScoreboardColDeaths,        new Entry("阵亡", "DEATHS") },
            { LocKey.ScoreboardColKd,            new Entry("K/D", "K/D") },
            { LocKey.ScoreboardColScore,         new Entry("得分", "SCORE") },
            { LocKey.ScoreboardPlayerYouTag,     new Entry("你", "YOU") },
            { LocKey.ScoreboardFooterHint,       new Entry("按住 [TAB] 查看实时战绩 · 先达击杀目标或时间结束领先者获胜", "HOLD [TAB] FOR LIVE STANDINGS · FIRST TO KILL TARGET OR LEADER AT TIME WINS") },
            { LocKey.SettingsSecGeneral,         new Entry("常规与视角", "GENERAL & CAMERA") },
            { LocKey.SettingsSecControls,        new Entry("操控方式（按住 / 切换）", "INPUT MODE (HOLD / TOGGLE)") },
            { LocKey.SettingsSecReticle,         new Entry("准星与战斗显示", "RETICLE & COMBAT HUD") },
            { LocKey.SettingsSecAudio,           new Entry("音频混音", "AUDIO MIX") },
            { LocKey.SettingToggleAds,           new Entry("开镜方式", "AIM DOWN SIGHTS") },
            { LocKey.SettingToggleCrouch,        new Entry("下蹲方式", "CROUCH MODE") },
            { LocKey.SettingToggleLean,          new Entry("探头方式 [Q/E]", "LEAN MODE [Q/E]") },
            { LocKey.InputModeHold,              new Entry("按住", "HOLD") },
            { LocKey.InputModeToggle,            new Entry("切换", "TOGGLE") },
            { LocKey.SettingCrosshairStyle,      new Entry("准星样式", "CROSSHAIR STYLE") },
            { LocKey.CrosshairStyleClassic,      new Entry("经典", "CLASSIC") },
            { LocKey.CrosshairStyleDot,          new Entry("中心点", "DOT") },
            { LocKey.CrosshairStyleCompact,      new Entry("紧凑", "COMPACT") },
            { LocKey.SettingCrosshairThickness,  new Entry("准星粗细", "CROSSHAIR THICKNESS") },
            { LocKey.SettingCrosshairOpacity,    new Entry("准星透明度", "CROSSHAIR OPACITY") },
            { LocKey.SettingShowDamageNumbers,   new Entry("伤害数字显示", "DAMAGE NUMBERS") },
            { LocKey.SettingShowRadialReload,    new Entry("近准星环形换弹", "RADIAL RELOAD ARC") },
            { LocKey.SettingsSecGraphics,        new Entry("画面与性能", "GRAPHICS & PERFORMANCE") },
            { LocKey.SettingGraphicsQuality,     new Entry("画质预设", "QUALITY PRESET") },
            { LocKey.QualityPresetLow,           new Entry("流畅", "LOW") },
            { LocKey.QualityPresetBalanced,      new Entry("均衡", "BALANCED") },
            { LocKey.QualityPresetUltra,         new Entry("极致", "ULTRA") },
            { LocKey.SettingFpsLimit,            new Entry("帧率上限", "FPS LIMIT") },
            { LocKey.FpsLimitVSync,              new Entry("同步", "VSYNC") },
            { LocKey.FpsLimitUnlimited,          new Entry("无限", "MAX") },
            { LocKey.AarVerdictFfaVictory,       new Entry("大乱斗冠军", "FFA CHAMPION") },
            { LocKey.AarVerdictFfaDefeat,        new Entry("对局结束", "MATCH COMPLETE") },
            { LocKey.AarSubFfaKillTargetFormat,  new Entry("优胜者：{0} ({1} 击杀) · 你的排名 #{2}/{3}", "WINNER: {0} ({1} KILLS) · RANK #{2}/{3}") },
            { LocKey.AarSubFfaTimeLimitFormat,   new Entry("时间结束 // 优胜者：{0} ({1} 击杀) · 你的排名 #{2}/{3}", "TIME UP // WINNER: {0} ({1} KILLS) · RANK #{2}/{3}") },
            { LocKey.AarFfaRankStripFormat,      new Entry("最终排名：#{0} / {1}  ·  阵亡 {2}  ·  K/D {3:0.00}", "FINAL RANK: #{0} / {1}  ·  DEATHS {2}  ·  K/D {3:0.00}") },

            // --- Phase 19 / v15: 3-Slot Loadout, Tactical Stance, Laser Attachment, Pickup Prompt & Combat Toasts ---
            { LocKey.LoadoutSlotPrimaryLabel,            new Entry("[1] 主武器", "[1] PRIMARY") },
            { LocKey.LoadoutSlotSecondaryLabel,          new Entry("[2] 副武器", "[2] SECONDARY") },
            { LocKey.LoadoutSlotPistolLabel,             new Entry("[3] 手枪", "[3] PISTOL") },
            { LocKey.LoadoutSlotPrimaryShort,            new Entry("主武器", "PRIMARY") },
            { LocKey.LoadoutSlotSecondaryShort,          new Entry("副武器", "SECONDARY") },
            { LocKey.LoadoutSlotPistolShort,             new Entry("手枪", "PISTOL") },
            { LocKey.LoadoutSlotEmpty,                   new Entry("空槽", "EMPTY") },
            { LocKey.TacStanceBadge,                     new Entry("战术据枪 [H]", "TAC-STANCE [H]") },
            { LocKey.LaserStatusOn,                      new Entry("镭射 开", "LASER ON") },
            { LocKey.LaserStatusOff,                     new Entry("镭射 关", "LASER OFF") },
            { LocKey.LaserStatusNone,                    new Entry("无镭射", "NO LASER") },
            { LocKey.LaserStatusUninstalled,             new Entry("未安装", "NONE") },
            { LocKey.ToastTacStanceNeedsLaser,           new Entry("当前武器未安装镭射，无法战术据枪（军械库 [F] 可加装）", "NO LASER INSTALLED — TAC-STANCE LOCKED (ARMORY [F])") },
            { LocKey.ToastLaserNotInstalled,             new Entry("当前武器未安装镭射（军械库 [F] 可加装）", "NO LASER INSTALLED (ADD AT ARMORY [F])") },
            { LocKey.ToastKeepOneWeapon,                 new Entry("至少保留 1 把武器 · 对准地上武器按 [F] 可替换", "KEEP AT LEAST 1 WEAPON · AIM AT GROUND GUN & PRESS [F] TO SWAP") },
            { LocKey.ToastLaserInstalled,                new Entry("已加装战术镭射", "TACTICAL LASER INSTALLED") },
            { LocKey.ToastLaserAlreadyInstalled,         new Entry("当前武器已安装镭射", "LASER ALREADY INSTALLED") },
            { LocKey.PickupPromptTakeFormat,             new Entry("[F] 拾取 {0}", "[F] PICK UP {0}") },
            { LocKey.PickupPromptSwapFormat,             new Entry("[F] 替换 [{1}] {0}", "[F] SWAP [{1}] {0}") },
            { LocKey.PickupSubStoreFormat,               new Entry("装入空槽 [{0}]", "STORE IN SLOT [{0}]") },
            { LocKey.PickupSubSwapFormat,                new Entry("替换 [{0}] {1}", "SWAP [{0}] {1}") },
            { LocKey.PickupSubSameWeapon,                new Entry("替换同款 · 保留新枪弹药", "SWAP SAME WEAPON") },
            { LocKey.PickupTagHasLaser,                  new Entry("含镭射", "LASER") },
            { LocKey.PickupTagNoLaser,                   new Entry("无镭射", "NO LASER") },
            { LocKey.ArmoryItemLaserName,                new Entry("战术镭射配件", "TACTICAL LASER") },
            { LocKey.ArmoryItemLaserDesc,                new Entry("解锁战术据枪 [H]（设置可开短按右键）· 腰射散布 -25%", "UNLOCKS TAC-STANCE [H] (OPT. TAP RMB) · -25% HIP SPREAD") },
            { LocKey.ArmoryLaserInstalledTag,            new Entry("已安装", "INSTALLED") },
            { LocKey.ArmoryLaserInstalledCheckTag,       new Entry("已安装 ✓", "INSTALLED ✓") },
            { LocKey.ArmoryLaserInstallCostFormat,       new Entry("${0} 加装至当前武器", "${0} INSTALL ON ACTIVE") },
            { LocKey.ArmoryLaserInstallFreeTag,          new Entry("免费加装", "FREE INSTALL") },
            { LocKey.ArmoryLaserNoWeaponTag,             new Entry("无可用武器", "NO WEAPON") },
            { LocKey.ArmoryFeedbackLaserInstalled,       new Entry("已加装战术镭射", "TACTICAL LASER INSTALLED") },
            { LocKey.ArmoryFeedbackLaserAlreadyInstalled,new Entry("当前武器已安装镭射", "LASER ALREADY INSTALLED") },
            { LocKey.SettingShortRmbTacStance,           new Entry("短按右键据枪", "TAP RMB TAC-STANCE") },

            // --- Stage 1-3 Polish ---
            { LocKey.AarTagFormat,                      new Entry("战后复盘报告 // 行动代号：{0}", "AFTER-ACTION DEBRIEF // OPERATION: {0}") },
            { LocKey.FfaObjectiveHintFullArsenal,       new Entry("全武器自由演练 · [F] 军械库免费换枪 · [TAB] 战绩榜", "FULL ARSENAL FREE-PLAY · [F] FREE ARMORY · [TAB] SCOREBOARD") },
            { LocKey.FfaObjectiveHintSoloPractice,      new Entry("单人靶场与破坏演练 · [F] 军械库 · [G] 手雷 · [H] 战术握枪", "SOLO RANGE & BREACH PRACTICE · [F] ARMORY · [G] FRAG · [H] TAC-STANCE") },
            { LocKey.PauseEconomyLocked,                new Entry("经济购买模式 (竞技规则锁定)", "ECONOMY MODE (COMPETITIVE LOCK)") },
            { LocKey.SettingDisplayMode,                new Entry("显示模式", "DISPLAY MODE") },
            { LocKey.DisplayModeFullscreen,             new Entry("全屏独占", "FULLSCREEN") },
            { LocKey.DisplayModeBorderless,             new Entry("无边框", "BORDERLESS") },
            { LocKey.DisplayModeWindowed,               new Entry("窗口化", "WINDOWED") },
            { LocKey.SettingResolution,                 new Entry("分辨率", "RESOLUTION") },
            { LocKey.SettingsTabGeneral,                new Entry("画面 / 操控 / 音频", "GENERAL & VIDEO") },
            { LocKey.SettingsTabKeybinds,               new Entry("键位绑定", "KEYBINDS") },
            { LocKey.KeybindResetAll,                   new Entry("恢复默认键位", "RESET KEYBINDS") },
            { LocKey.KeybindPressAnyKey,                new Entry("按任意键绑定 (ESC取消)...", "PRESS ANY KEY (ESC CANCEL)...") },
            { LocKey.KeybindReload,                     new Entry("分段换弹", "RELOAD") },
            { LocKey.KeybindLeanLeft,                   new Entry("向左探头", "LEAN LEFT") },
            { LocKey.KeybindLeanRight,                  new Entry("向右探头", "LEAN RIGHT") },
            { LocKey.KeybindTacStance,                  new Entry("战术握枪 (斜握)", "TACTICAL STANCE") },
            { LocKey.KeybindFireMode,                   new Entry("切换射击模式", "FIRE MODE") },
            { LocKey.KeybindDropWeapon,                 new Entry("丢弃当前武器", "DROP WEAPON") },
            { LocKey.KeybindGrenade,                    new Entry("投掷破片手雷", "FRAG GRENADE") },
            { LocKey.KeybindMelee,                      new Entry("近战打击", "MELEE BASH") },
            { LocKey.KeybindInteract,                   new Entry("交互 / 拾取 / 军械库", "INTERACT / ARMORY") },
            { LocKey.KeybindLaser,                      new Entry("战术镭射开关", "LASER TOGGLE") },
            { LocKey.KeybindInspect,                    new Entry("实时战绩榜", "SCOREBOARD") },
            { LocKey.KeybindQuickSwitch,                new Entry("切回上把枪 / 空仓拔手枪", "SWAP / EMPTY TO PISTOL") },
            { LocKey.LoadoutArsenalHeader,              new Entry("主武器", "PRIMARY") },
            { LocKey.LoadoutSidearmHeader,              new Entry("手枪", "SIDEARMS") },
            { LocKey.LoadoutLaserYes,                   new Entry("原厂配装战术镭射 · 支持 [H] 战术握枪", "FACTORY RAIL LASER · [H] TAC-STANCE READY") },
            { LocKey.LoadoutLaserNo,                    new Entry("基础导轨裸枪 · 可在 [F] 军械库加装镭射", "BARE RAIL · INSTALL LASER AT [F] ARMORY") },

            // --- Overhaul v3.0 (5.8 -> 10.0) ---
            { LocKey.MatchGameModeHeader,               new Entry("作战模式", "GAME MODE") },
            { LocKey.GameModeFreeForAll,                new Entry("自由大乱斗", "FREE-FOR-ALL") },
            { LocKey.GameModeKillhouseClear,            new Entry("战术清剿计时", "KILLHOUSE CLEAR") },
            { LocKey.GameModeFfaDesc,                   new Entry("多人机自由混战 · 军械库经济购枪 · 先达击杀目标夺冠", "BOT FFA ARENA · ARMORY ECONOMY · RACE TO KILL TARGET") },
            { LocKey.GameModeKillhouseClearDesc,        new Entry("CQB 破墙清房计时赛 · 精准爆头减秒 · 误伤人质罚时", "CQB BREACH TIME-TRIAL · HEADSHOT BONUS · NO-SHOOT HOSTAGES") },
            { LocKey.ClearHudBadge,                     new Entry("战术清剿", "CQB CLEAR") },
            { LocKey.ClearHostilesFormat,               new Entry("敌人  {0}/{1}", "HOSTILES {0}/{1}") },
            { LocKey.ClearRoomsFormat,                  new Entry("扇区 {0}/{1}", "SECTORS {0}/{1}") },
            { LocKey.ClearHostagesFormat,               new Entry("人质  {0}/{1}", "HOSTAGES {0}/{1}") },
            { LocKey.ClearTimerFormat,                  new Entry("净用时 {0}", "NET TIME {0}") },
            { LocKey.ClearBonusFormat,                  new Entry("战术减时 -{0:0.0}s", "BONUS -{0:0.0}s") },
            { LocKey.ClearPenaltyFormat,                new Entry("罚时 +{0:0.0}s", "PENALTY +{0:0.0}s") },
            { LocKey.ClearObjectiveHint,                new Entry("破墙突入清剿全部武装目标 · 严禁误伤蓝色非武装目标", "BREACH & ELIMINATE ALL HOSTILES · DO NOT HIT BLUE NO-SHOOTS") },
            { LocKey.ClearSplitRoomClearedFormat,       new Entry("扇区肃清：{0} ({1})", "SECTOR CLEAR: {0} ({1})") },
            { LocKey.ClearHostagePenaltyToast,          new Entry("警告：误伤非武装人质！罚时 +5.0s", "PENALTY: NON-COMBATANT HIT! +5.0s") },
            { LocKey.ClearHostageLabel,                 new Entry("人质 / 禁射", "NO-SHOOT") },
            { LocKey.ClearTargetLabel,                  new Entry("武装目标", "HOSTILE") },
            { LocKey.AarVerdictClearComplete,           new Entry("清剿完成", "KILLHOUSE CLEARED") },
            { LocKey.AarVerdictClearFailed,             new Entry("清剿中断", "RUN ABORTED") },
            { LocKey.AarSubClearFormat,                 new Entry("净用时 {0} · 肃清 {1}/{2} 目标 · 破拆 {3} 处", "NET TIME {0} · {1}/{2} HOSTILES · {3} BREACHES") },
            { LocKey.AarClearNetTimeCap,                new Entry("最终净用时", "NET CLEAR TIME") },
            { LocKey.AarClearRawTimeCap,                new Entry("原始用时", "RAW TIME") },
            { LocKey.AarClearBonusCap,                  new Entry("精准减时", "TIME BONUS") },
            { LocKey.AarClearPenaltyCap,                new Entry("误伤罚时", "PENALTIES") },
            { LocKey.AarClearBreachesCap,               new Entry("破墙/破门", "BREACHES") },
            { LocKey.AarClearHostagesCap,               new Entry("人质安全", "HOSTAGES SAFE") },
            { LocKey.BestClearTimeCap,                  new Entry("最快清剿", "BEST CLEAR") },
            { LocKey.BestClearGradeCap,                 new Entry("清剿评级", "CLEAR GRADE") },
            { LocKey.AarVerdictFfaDraw,                 new Entry("平局收场", "MATCH DRAW") },
            { LocKey.AarSubFfaDrawFormat,               new Entry("时间结束 // 榜首平分 ({0} 击杀) · 未决胜负", "TIME UP // TIED AT TOP ({0} KILLS) · DRAW") },
            { LocKey.LoadoutBtnSave,                    new Entry("保存配置", "SAVE LOADOUT") },
            { LocKey.LoadoutBtnDeployNow,               new Entry("立即部署", "DEPLOY NOW") },
            { LocKey.LoadoutPreviewHint,                new Entry("拖动旋转 3D 预览 · 实时切换配件", "DRAG TO ROTATE 3D PREVIEW · LIVE ATTACHMENTS") },
            { LocKey.LoadoutAttachmentsHeader,          new Entry("配件", "WEAPON ATTACHMENTS") },
            { LocKey.AttachSlotOptic,                   new Entry("瞄具", "OPTIC") },
            { LocKey.AttachSlotMuzzle,                  new Entry("枪口", "MUZZLE") },
            { LocKey.AttachSlotUnderbarrel,             new Entry("下挂", "UNDERBARREL") },
            { LocKey.AttachOpticDefault,                new Entry("原厂标配", "FACTORY") },
            { LocKey.AttachOpticIron,                   new Entry("机械瞄具", "IRON SIGHTS") },
            { LocKey.AttachOpticMicroReflex,            new Entry("微型反射红点", "MICRO REFLEX") },
            { LocKey.AttachOpticHolo,                   new Entry("战术全息镜", "TACTICAL HOLO") },
            { LocKey.AttachOpticPrism,                  new Entry("1.72x 棱镜镜", "1.72x PRISM") },
            { LocKey.AttachMuzzleStandard,              new Entry("标准枪口", "STANDARD") },
            { LocKey.AttachMuzzleSuppressor,            new Entry("战术消音器", "SUPPRESSOR") },
            { LocKey.AttachMuzzleCompensator,           new Entry("制退补偿器", "COMPENSATOR") },
            { LocKey.AttachUnderbarrelNone,             new Entry("无下挂", "NONE") },
            { LocKey.AttachUnderbarrelGrip,             new Entry("垂直握把", "VERTICAL GRIP") },
            { LocKey.AttachUnderbarrelLaser,            new Entry("战术镭射", "TACTICAL LASER") },
            { LocKey.AttachStatRecoil,                  new Entry("后坐控制", "RECOIL CTRL") },
            { LocKey.AttachStatSpread,                  new Entry("射击精度", "ACCURACY") },
            { LocKey.AttachStatAdsSpeed,                new Entry("开镜速度", "ADS SPEED") },
            { LocKey.AttachStatStealth,                 new Entry("声纹隐蔽", "STEALTH") },
            { LocKey.SuppressedBadge,                   new Entry("消音", "SUPPRESSED") },
            { LocKey.SettingAmbienceVol,                new Entry("环境音量", "AMBIENCE VOLUME") },
            { LocKey.PillOn,                            new Entry("开", "ON") },
            { LocKey.PillOff,                           new Entry("关", "OFF") },
            { LocKey.PillHold,                          new Entry("按住", "HOLD") },
            { LocKey.PillToggle,                        new Entry("切换", "TOGGLE") },
            { LocKey.KeybindSectionCore,                new Entry("基础移动与战斗", "CORE MOVEMENT & COMBAT") },
            { LocKey.KeybindSectionTactical,            new Entry("战术动作与装备", "TACTICAL ACTIONS & GEAR") },
            { LocKey.KeybindMoveForward,                new Entry("向前移动", "MOVE FORWARD") },
            { LocKey.KeybindMoveBack,                   new Entry("向后移动", "MOVE BACK") },
            { LocKey.KeybindMoveLeft,                   new Entry("向左平移", "STRAFE LEFT") },
            { LocKey.KeybindMoveRight,                  new Entry("向右平移", "STRAFE RIGHT") },
            { LocKey.KeybindSprint,                     new Entry("冲刺 / 横移侧闪", "SPRINT / SIDESTEP") },
            { LocKey.KeybindCrouch,                     new Entry("蹲伏 / 滑铲 / 落地接滑", "CROUCH / SLIDE / LANDING SLIDE") },
            { LocKey.KeybindJump,                       new Entry("跳跃 / 翻越 / 蹬墙 / 撑箱侧跳", "JUMP / VAULT / WALL KICK / SIDE VAULT") },
            { LocKey.KeybindSlot1,                      new Entry("主武器槽位", "PRIMARY SLOT") },
            { LocKey.KeybindSlot2,                      new Entry("副武器槽位", "SECONDARY SLOT") },
            { LocKey.KeybindSlot3,                      new Entry("手枪槽位", "SIDEARM SLOT") },
            { LocKey.KeybindFire,                       new Entry("开火", "FIRE") },
            { LocKey.KeybindAim,                        new Entry("瞄准 (ADS)", "AIM (ADS)") },
            { LocKey.ControlsOverlayTitle,              new Entry("操作键位一览", "CONTROLS REFERENCE") },
            { LocKey.ControlsOverlayHint,               new Entry("[WASD] 移动 · [Shift] 冲刺 · [Ctrl/C] 蹲铲 · [Space] 跳越 · [1-3] 切枪 · [Q/E] 探头 · [H] 据枪 · [G] 雷 · [V] 近战 · [F] 军械库", "[WASD] MOVE · [Shift] SPRINT · [Ctrl/C] CROUCH · [Space] JUMP · [1-3] SLOTS · [Q/E] LEAN · [H] TAC · [G] FRAG · [V] MELEE · [F] ARMORY") },
            { LocKey.BtnControlsGuide,                  new Entry("键位说明", "CONTROLS") },
            { LocKey.ControlsOverlayClose,              new Entry("关闭 [F1/ESC]", "CLOSE [F1/ESC]") },
            { LocKey.LoadoutActiveKitFormat,            new Entry("当前配装：[1] {0}  ·  [3] {1}  ·  手雷 ×2", "ACTIVE KIT: [1] {0}  ·  [3] {1}  ·  FRAGS x2") },
            { LocKey.ClearParSummaryFormat,             new Entry("评级标准：S < {0:0}s  ·  A < {1:0}s  ·  B < {2:0}s\n爆头 -1.5s  ·  破墙清房 -1.0s  ·  误伤人质 +5.0s\n全配装出击：使用武器配装中定制的主副武器与配件", "PAR TARGETS: S < {0:0}s  ·  A < {1:0}s  ·  B < {2:0}s\nHEADSHOT -1.5s  ·  BREACH -1.0s  ·  NO-SHOOT +5.0s\nFULL KIT DEPLOY: USES YOUR CUSTOM LOADOUT & ATTACHMENTS") },
            { LocKey.ArmoryWaypointLabel,               new Entry("军械库", "ARMORY") },
            { LocKey.ArmoryPausedBadge,                 new Entry("已暂停", "TACTICAL PAUSE ACTIVE") }
        };

        private static GameLanguage s_CurrentLanguage = GameLanguage.ZhCn;
        private static string s_CachedAllChineseChars;

        /// <summary>
        /// Active UI & Combat language. Defaults to Simplified Chinese (GameLanguage.ZhCn).
        /// </summary>
        public static GameLanguage CurrentLanguage => s_CurrentLanguage;

        /// <summary>
        /// True when active language is Simplified Chinese.
        /// </summary>
        public static bool IsChinese => s_CurrentLanguage == GameLanguage.ZhCn;

        /// <summary>
        /// Invoked immediately whenever SetLanguage switches the active language (or forceNotify is true).
        /// </summary>
        public static event Action<GameLanguage> OnLanguageChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_CurrentLanguage = GameLanguage.ZhCn;
            s_CachedAllChineseChars = null;
            OnLanguageChanged = null;
        }

        public static void SetLanguage(GameLanguage language, bool forceNotify = false)
        {
            GameLanguage normalized = language == GameLanguage.EnUs ? GameLanguage.EnUs : GameLanguage.ZhCn;
            if (s_CurrentLanguage == normalized && !forceNotify)
            {
                return;
            }

            s_CurrentLanguage = normalized;
            OnLanguageChanged?.Invoke(s_CurrentLanguage);
        }

        public static string Get(LocKey key)
        {
            return Get(key, s_CurrentLanguage);
        }

        public static string Get(LocKey key, GameLanguage language)
        {
            if (Table.TryGetValue(key, out Entry entry))
            {
                return language == GameLanguage.EnUs ? entry.En : entry.Zh;
            }
            return key.ToString();
        }

        public static string Format(LocKey key, object arg0)
        {
            return string.Format(Get(key), arg0);
        }

        public static string Format(LocKey key, object arg0, object arg1)
        {
            return string.Format(Get(key), arg0, arg1);
        }

        public static string Format(LocKey key, object arg0, object arg1, object arg2)
        {
            return string.Format(Get(key), arg0, arg1, arg2);
        }

        public static string Format(LocKey key, object arg0, object arg1, object arg2, object arg3)
        {
            return string.Format(Get(key), arg0, arg1, arg2, arg3);
        }

        public static string Format(LocKey key, object arg0, object arg1, object arg2, object arg3, object arg4)
        {
            return string.Format(Get(key), arg0, arg1, arg2, arg3, arg4);
        }

        public static string GetDifficultyName(BotDifficulty difficulty)
        {
            switch (difficulty)
            {
                case BotDifficulty.Recruit: return Get(LocKey.DifficultyRecruit);
                case BotDifficulty.Elite:   return Get(LocKey.DifficultyElite);
                case BotDifficulty.Master:  return Get(LocKey.DifficultyMaster);
                case BotDifficulty.Veteran:
                default:                    return Get(LocKey.DifficultyVeteran);
            }
        }

        public static string GetGameModeName(GameModeType mode)
        {
            return mode == GameModeType.KillhouseClear
                ? Get(LocKey.GameModeKillhouseClear)
                : Get(LocKey.GameModeFreeForAll);
        }

        public static string GetOpticAttachmentName(OpticAttachment optic)
        {
            switch (optic)
            {
                case OpticAttachment.IronSights:   return Get(LocKey.AttachOpticIron);
                case OpticAttachment.MicroReflex:  return Get(LocKey.AttachOpticMicroReflex);
                case OpticAttachment.TacticalHolo: return Get(LocKey.AttachOpticHolo);
                case OpticAttachment.Prism172x:    return Get(LocKey.AttachOpticPrism);
                case OpticAttachment.Default:
                default:                           return Get(LocKey.AttachOpticDefault);
            }
        }

        public static string GetMuzzleAttachmentName(MuzzleAttachment muzzle)
        {
            switch (muzzle)
            {
                case MuzzleAttachment.Suppressor:  return Get(LocKey.AttachMuzzleSuppressor);
                case MuzzleAttachment.Compensator: return Get(LocKey.AttachMuzzleCompensator);
                case MuzzleAttachment.Standard:
                default:                           return Get(LocKey.AttachMuzzleStandard);
            }
        }

        public static string GetUnderbarrelAttachmentName(UnderbarrelAttachment underbarrel)
        {
            switch (underbarrel)
            {
                case UnderbarrelAttachment.VerticalGrip:  return Get(LocKey.AttachUnderbarrelGrip);
                case UnderbarrelAttachment.TacticalLaser: return Get(LocKey.AttachUnderbarrelLaser);
                case UnderbarrelAttachment.None:
                default:                                  return Get(LocKey.AttachUnderbarrelNone);
            }
        }

        public static string GetArmoryFeedback(string feedbackKey, out bool isSuccess)
        {
            if (string.Equals(feedbackKey, "armory_laser_installed", StringComparison.OrdinalIgnoreCase))
            {
                isSuccess = true;
                return Get(LocKey.ArmoryFeedbackLaserInstalled);
            }
            if (string.Equals(feedbackKey, "armory_laser_already_installed", StringComparison.OrdinalIgnoreCase)
                || string.Equals(feedbackKey, "armory_already_installed", StringComparison.OrdinalIgnoreCase))
            {
                isSuccess = false;
                return Get(LocKey.ArmoryFeedbackLaserAlreadyInstalled);
            }
            isSuccess = string.Equals(feedbackKey, "armory_purchased", StringComparison.OrdinalIgnoreCase);
            if (isSuccess)
            {
                return Get(LocKey.ArmoryFeedbackPurchased);
            }
            if (string.Equals(feedbackKey, "armory_insufficient_credits", StringComparison.OrdinalIgnoreCase))
            {
                return Get(LocKey.ArmoryFeedbackInsufficient);
            }
            if (string.Equals(feedbackKey, "armory_already_owned", StringComparison.OrdinalIgnoreCase))
            {
                return Get(LocKey.ArmoryFeedbackAlreadyOwned);
            }
            if (string.Equals(feedbackKey, "armory_already_full", StringComparison.OrdinalIgnoreCase))
            {
                return Get(LocKey.ArmoryFeedbackAlreadyFull);
            }
            return Get(LocKey.ArmoryFeedbackUnavailable);
        }

        public static string GetLoadoutSlotShortName(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0:  return Get(LocKey.LoadoutSlotPrimaryShort);
                case 1:  return Get(LocKey.LoadoutSlotSecondaryShort);
                case 2:
                default: return Get(LocKey.LoadoutSlotPistolShort);
            }
        }

        public static string GetWeaponShortCode(WeaponId weaponId) =>
            TacOpsWeaponPresets.GetShortTag(weaponId);

        public static string GetWeaponName(WeaponId weaponId, string fallbackRaw = null)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:    return Get(LocKey.WeaponM4A1Name);
                case WeaponId.MP7:     return Get(LocKey.WeaponMP7Name);
                case WeaponId.M1911:   return Get(LocKey.WeaponM1911Name);
                case WeaponId.Oryx:
                case WeaponId.Chigurh: return TacOpsWeaponPresets.GetCleanDisplayName(weaponId);
                case WeaponId.M870:    return Get(LocKey.WeaponM870Name);
                case WeaponId.HC50:    return Get(LocKey.WeaponHc50Name);
                case WeaponId.KR76:    return Get(LocKey.WeaponKr76Name);
                case WeaponId.MG55:    return Get(LocKey.WeaponMg55Name);
                case WeaponId.SR7:     return Get(LocKey.WeaponSr7Name);
                case WeaponId.FragM67: return Get(LocKey.WeaponFragName);
                case WeaponId.Melee:   return Get(LocKey.WeaponMeleeName);
                default:
                    return string.IsNullOrEmpty(fallbackRaw)
                        ? weaponId.ToString().ToUpperInvariant()
                        : fallbackRaw.ToUpperInvariant();
            }
        }

        public static string GetCategoryName(WeaponCategory category)
        {
            switch (category)
            {
                case WeaponCategory.Pistol:       return Get(LocKey.CatPistol);
                case WeaponCategory.SMG:          return Get(LocKey.CatSmg);
                case WeaponCategory.Shotgun:      return Get(LocKey.CatShotgun);
                case WeaponCategory.LMG:          return Get(LocKey.CatLmg);
                case WeaponCategory.Sniper:       return Get(LocKey.CatSniper);
                case WeaponCategory.AssaultRifle:
                default:                          return Get(LocKey.CatAssaultRifle);
            }
        }

        public static string GetFireModeLabel(FireMode mode)
        {
            switch (mode)
            {
                case FireMode.Auto:  return Get(LocKey.FireModeAuto);
                case FireMode.Burst: return Get(LocKey.FireModeBurst);
                case FireMode.Semi:
                default:             return Get(LocKey.FireModeSemi);
            }
        }

        public static string GetReticleColorName(ReticleColorOption option)
        {
            switch (option)
            {
                case ReticleColorOption.Crimson: return Get(LocKey.ReticleCrimson);
                case ReticleColorOption.Cyan:    return Get(LocKey.ReticleCyan);
                case ReticleColorOption.Green:   return Get(LocKey.ReticleGreen);
                case ReticleColorOption.Amber:
                default:                         return Get(LocKey.ReticleAmber);
            }
        }

        public static string GetCrosshairStyleName(int style)
        {
            switch (style)
            {
                case UserSettingsData.CrosshairStyleDot:     return Get(LocKey.CrosshairStyleDot);
                case UserSettingsData.CrosshairStyleCompact: return Get(LocKey.CrosshairStyleCompact);
                case UserSettingsData.CrosshairStyleClassic:
                default:                                     return Get(LocKey.CrosshairStyleClassic);
            }
        }

        public static string GetMapDisplayName(string sceneName)
        {
            if (TacOpsMapCatalog.IsHarborDepot(sceneName))
            {
                return Get(LocKey.TitleMainHarbor);
            }
            if (TacOpsMapCatalog.IsBreachHouse(sceneName))
            {
                return Get(LocKey.TitleMainBreach);
            }
            return Get(LocKey.TitleMain);
        }

        public static string GetCompassCardinal(int normDeg)
        {
            int normalized = ((normDeg % 360) + 360) % 360;
            switch (normalized)
            {
                case 0:   return Get(LocKey.CompassN);
                case 45:  return Get(LocKey.CompassNE);
                case 90:  return Get(LocKey.CompassE);
                case 135: return Get(LocKey.CompassSE);
                case 180: return Get(LocKey.CompassS);
                case 225: return Get(LocKey.CompassSW);
                case 270: return Get(LocKey.CompassW);
                case 315: return Get(LocKey.CompassNW);
                default:  return string.Empty;
            }
        }

        public static string GetWaveStartBanner(int waveNumber)
        {
            switch (waveNumber)
            {
                case 1:  return Get(LocKey.WaveStart1);
                case 2:  return Get(LocKey.WaveStart2);
                case 3:  return Get(LocKey.WaveStart3);
                case 4:  return Get(LocKey.WaveStart4);
                case 5:  return Get(LocKey.WaveStart5);
                default: return Format(LocKey.WaveStartGenericFormat, waveNumber);
            }
        }

        public static string LocalizeEnemyName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName))
            {
                return Get(LocKey.EnemyHostile);
            }

            // Preserve tactical bot callsign suffix (e.g. "-04") when present for FFA kill feed clarity
            string callsignSuffix = string.Empty;
            int dashIdx = rawName.LastIndexOf('-');
            if (dashIdx > 0 && dashIdx < rawName.Length - 1)
            {
                bool allDigits = true;
                for (int i = dashIdx + 1; i < rawName.Length; i++)
                {
                    if (rawName[i] < '0' || rawName[i] > '9')
                    {
                        allDigits = false;
                        break;
                    }
                }
                if (allDigits)
                {
                    callsignSuffix = rawName.Substring(dashIdx);
                }
            }

            if (rawName.IndexOf("COMMANDER", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawName.IndexOf("指挥官", StringComparison.Ordinal) >= 0)
            {
                return Get(LocKey.EnemyCommander) + callsignSuffix;
            }

            if (rawName.IndexOf("HEAVY", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawName.IndexOf("重装", StringComparison.Ordinal) >= 0)
            {
                return Get(LocKey.EnemyHeavyGunner) + callsignSuffix;
            }

            if (rawName.IndexOf("RUSH", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawName.IndexOf("冲锋", StringComparison.Ordinal) >= 0)
            {
                return Get(LocKey.EnemyRusher) + callsignSuffix;
            }

            if (rawName.IndexOf("RIFLE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawName.IndexOf("突击", StringComparison.Ordinal) >= 0)
            {
                return Get(LocKey.EnemyRifleman) + callsignSuffix;
            }

            if (rawName.IndexOf("BLAST", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawName.IndexOf("SHOCKWAVE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawName.IndexOf("爆破", StringComparison.Ordinal) >= 0 ||
                rawName.IndexOf("冲击波", StringComparison.Ordinal) >= 0)
            {
                return Get(LocKey.DeathKillerBlast);
            }

            if (rawName.IndexOf("HAZARD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawName.IndexOf("爆炸", StringComparison.Ordinal) >= 0)
            {
                return Get(LocKey.DeathKillerHazard);
            }

            if (rawName.IndexOf("HOSTILE", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Get(LocKey.EnemyHostile) + callsignSuffix;
            }

            return IsChinese ? rawName : rawName.ToUpperInvariant();
        }

        public static string LocalizeScoreReason(string rawReason, out bool isHeadshot, out bool isStreak)
        {
            isHeadshot = false;
            isStreak = false;

            if (string.IsNullOrEmpty(rawReason))
            {
                return Get(LocKey.ScoreTacticalBonus);
            }

            if (rawReason.IndexOf("HEADSHOT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawReason.IndexOf("爆头", StringComparison.Ordinal) >= 0)
            {
                isHeadshot = true;
                return Get(LocKey.ScoreHeadshotBonus);
            }

            if (rawReason.IndexOf("STREAK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawReason.IndexOf("连杀", StringComparison.Ordinal) >= 0)
            {
                isStreak = true;
                int digits = ExtractFirstPositiveInt(rawReason);
                return digits > 0 ? Format(LocKey.ScoreStreakFormat, digits) : Get(LocKey.ScoreTacticalBonus);
            }

            if (rawReason.IndexOf("ELIM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawReason.IndexOf("击杀", StringComparison.Ordinal) >= 0)
            {
                string enemy = LocalizeEnemyName(rawReason);
                return Format(LocKey.KillEliminationFormat, enemy);
            }

            return IsChinese ? rawReason : rawReason.ToUpperInvariant();
        }

        /// <summary>
        /// Returns the sorted, deduplicated union of every CJK and non-ASCII character used across TacOpsLoc
        /// so TacOpsSceneBuilder can automatically verify and pre-bake 100% of them into TacOps_CJK_Fallback SDF.asset.
        /// </summary>
        public static string GetAllChineseCharacters()
        {
            if (s_CachedAllChineseChars != null)
            {
                return s_CachedAllChineseChars;
            }

            HashSet<char> unique = new HashSet<char>();
            foreach (KeyValuePair<LocKey, Entry> kvp in Table)
            {
                CollectNonAsciiChars(kvp.Value.Zh, unique);
                CollectNonAsciiChars(kvp.Value.En, unique);
            }

            // Include optic badge & loadout helper CJK characters plus tactical punctuation (°, ·, ×, —)
            CollectNonAsciiChars(
                "氚光机械瞄具微型红点开放反射消音霰弹鬼环全息圈中距棱镜重甲宽窗双渲光学狙击已装",
                unique);
            unique.Add('\u00B0'); // °
            unique.Add('\u00B7'); // ·
            unique.Add('\u00D7'); // ×
            unique.Add('\u2014'); // —

            List<char> sorted = new List<char>(unique);
            sorted.Sort();

            StringBuilder sb = new StringBuilder(sorted.Count);
            for (int i = 0; i < sorted.Count; i++)
            {
                sb.Append(sorted[i]);
            }

            s_CachedAllChineseChars = sb.ToString();
            return s_CachedAllChineseChars;
        }

        private static void CollectNonAsciiChars(string text, HashSet<char> set)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c > 127 && !char.IsControl(c) && !char.IsWhiteSpace(c))
                {
                    set.Add(c);
                }
            }
        }

        private static int ExtractFirstPositiveInt(string text)
        {
            int value = 0;
            bool found = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '0' && c <= '9')
                {
                    found = true;
                    value = value * 10 + (c - '0');
                }
                else if (found)
                {
                    break;
                }
            }
            return value;
        }
    }
}

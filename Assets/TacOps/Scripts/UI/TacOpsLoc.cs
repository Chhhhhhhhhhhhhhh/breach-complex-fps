using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using TacOps.Contracts;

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
        SettingShortRmbTacStance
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
            { LocKey.ControlsLegend,        new Entry("[1-3] 切枪 · [Q/E] 探头 · [N] 据枪 · [T] 丢枪 · [F] 拾取/军械库 · [G] 手雷", "[1-3] SLOTS · [Q/E] LEAN · [N] TAC-STANCE · [T] DROP · [F] PICKUP/ARMORY · [G] FRAG") },

            // --- Loadout Screen ---
            { LocKey.LoadoutTitle,          new Entry("武器配装", "TACTICAL LOADOUT") },
            { LocKey.LoadoutSubtitle,       new Entry("主武器预览 · 光学红点准星颜色配置", "PLATFORM PREVIEW & MICRO RED DOT RETICLE") },
            { LocKey.LoadoutPrimaryHeader,  new Entry("主武器预览", "PRIMARY PLATFORM") },
            { LocKey.WeaponM4A1Name,        new Entry("VX-4 突击步枪", "VX-4 ASSAULT RIFLE") },
            { LocKey.WeaponM4A1Spec,        new Entry("5.56mm 突击步枪 · 30发 · 750 RPM · 轻薄微型红点瞄准镜", "5.56 AR · 30 RD · 750 RPM · SLEEK MICRO RED DOT") },
            { LocKey.WeaponMP7Name,         new Entry("PDW-7 战术冲锋枪", "PDW-7 TACTICAL SMG") },
            { LocKey.WeaponMP7Spec,         new Entry("4.6mm 冲锋枪 · 30发 · 900 RPM · 高机动微型红点", "4.6 SMG · 30 RD · 900 RPM · HIGH MOBILITY REFLEX") },
            { LocKey.WeaponM1911Name,       new Entry("P45 战术手枪", "P45 TACTICAL") },
            { LocKey.WeaponM870Name,        new Entry("B12 破门霰弹枪", "B12 BREACHER") },
            { LocKey.WeaponFragName,        new Entry("破片手雷", "FRAG GRENADE") },
            { LocKey.WeaponMeleeName,       new Entry("战术近战", "TACTICAL MELEE") },
            { LocKey.WeaponKickName,        new Entry("战术破门踹", "BREACH KICK") },
            { LocKey.LoadoutEquipped,       new Entry("已装备", "EQUIPPED") },
            { LocKey.StatFirepower,         new Entry("火力", "FIREPOWER") },
            { LocKey.StatFireRate,          new Entry("射速", "FIRE RATE") },
            { LocKey.StatMobility,          new Entry("机动", "MOBILITY") },
            { LocKey.StatControl,           new Entry("控枪", "CONTROL") },
            { LocKey.LoadoutSidearmLabel,   new Entry("开局标配：P45 战术手枪 (.45 · 12发)", "STARTER: P45 TACTICAL (.45, 12 RD)") },
            { LocKey.LoadoutBreacherLabel,  new Entry("军械槽 [3]：B12 破门霰弹枪 (12号 · 6发)", "ARMORY [3]: B12 BREACHER (12 GA, 6 RD)") },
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
            { LocKey.SettingsSubtitle,           new Entry("语言、操控、视野与音频混音 // 实时生效", "LANGUAGE, CONTROLS, OPTICS & AUDIO // APPLIED LIVE") },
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
            { LocKey.ToggleButtonHint,           new Entry("切换", "TOGGLE") },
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
            { LocKey.HudSlotKeyHints, new Entry("[1-3] 切枪  [Q/E] 探头  [N] 据枪  [T] 丢枪  [F] 拾取/军械库  [G] 手雷", "[1-3] SLOTS  [Q/E] LEAN  [N] TAC-STANCE  [T] DROP  [F] PICKUP/ARMORY  [G] FRAG") },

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
            { LocKey.FfaTopBarFormat,            new Entry("大乱斗 | 积分 {0} | 击杀 {1} | 存活人机 {2}/{3} | 难度: {4}", "FFA | CREDITS {0} | KILLS {1} | BOTS {2}/{3} | AI: {4}") },
            { LocKey.FfaModeBadge,               new Entry("大乱斗", "FFA") },
            { LocKey.FfaCreditsFormat,           new Entry("积分 {0}", "CREDITS {0}") },
            { LocKey.FfaKillsFormat,             new Entry("击杀 {0}", "KILLS {0}") },
            { LocKey.FfaBotsFormat,              new Entry("存活人机 {0}/{1}", "BOTS {0}/{1}") },
            { LocKey.FfaDiffFormat,              new Entry("难度: {0}", "AI: {0}") },
            { LocKey.FfaObjectiveHint,           new Entry("击杀赚积分 · 补给站按 [F] 购枪与护甲", "EARN CREDITS ON KILLS · PRESS [F] AT SUPPLY STATION") },
            { LocKey.PauseFfaTelemetryFormat,    new Entry("大乱斗 // 积分 {0} · 击杀 {1} · 阵亡 {2} · 难度: {3}", "FFA // CREDITS {0} · KILLS {1} · DEATHS {2} · AI: {3}") },
            { LocKey.HudBodyArmorCaption,        new Entry("护甲", "ARMOR") },
            { LocKey.HudHelmetArmorCaption,      new Entry("头甲", "HELMET") },
            { LocKey.HudSpawnInvulnFormat,       new Entry("复活无敌保护 {0:0.0}s", "SPAWN PROTECTION {0:0.0}s") },
            { LocKey.HudRespawnTitle,            new Entry("已阵亡", "KILLED IN ACTION") },
            { LocKey.HudRespawnCountdownFormat,  new Entry("阵亡 // {0:0.0} 秒后于安全点重新部署", "KIA // REDEPLOYING AT SAFE ZONE IN {0:0.0}s") },
            { LocKey.HudRespawnSubHint,          new Entry("已购武器与可用积分将完整保留", "OWNED WEAPONS & CREDITS PRESERVED") },
            { LocKey.SlotLabelVx4,               new Entry("[5] VX-4", "[5] VX-4") },
            { LocKey.SlotLabelPdw7,              new Entry("[3] PDW-7", "[3] PDW-7") },
            { LocKey.SlotLabelB12,               new Entry("[4] B12", "[4] B12") },
            { LocKey.SlotLabelP45,               new Entry("[1] P45", "[1] P45") },
            { LocKey.SlotLockedTag,              new Entry("未购", "LOCKED") },
            { LocKey.DmgPopupBodyFormat,         new Entry("-{0}", "-{0}") },
            { LocKey.DmgPopupArmorFormat,        new Entry("护甲 -{0}", "ARMOR -{0}") },
            { LocKey.DmgPopupHeadshotFormat,     new Entry("爆头 -{0}", "HEADSHOT -{0}") },
            { LocKey.DmgPopupKill,               new Entry("击杀!", "KILL!") },
            { LocKey.ArmoryTitle,                new Entry("战术军械补给站", "TACTICAL ARMORY") },
            { LocKey.ArmorySubtitle,             new Entry("3 槽携行（1 主武器 + 1 副武器 + 1 手枪 · 满槽自动替换并掉落旧枪）· [2-8] 快捷购枪 · [1] 弹药 · [F]/[ESC] 关闭", "3-SLOT CARRY (1 PRIMARY + 1 SECONDARY + 1 PISTOL · FULL SLOT DROPS OLD GUN) · [2-8] BUY · [1] AMMO · [F]/[ESC] CLOSE") },
            { LocKey.ArmoryCreditsLabelFormat,   new Entry("可用积分: ${0}", "CREDITS: ${0}") },
            { LocKey.ArmoryCloseBtn,             new Entry("关闭 [F / ESC]", "CLOSE [F / ESC]") },
            { LocKey.ArmoryOwnedTag,             new Entry("已拥有", "OWNED") },
            { LocKey.ArmoryFullTag,              new Entry("已满级", "MAXED") },
            { LocKey.ArmoryCostFormat,           new Entry("${0}", "${0}") },
            { LocKey.ArmoryItemAmmoName,         new Entry("弹药与手雷补满", "AMMO & GRENADES REFILL") },
            { LocKey.ArmoryItemAmmoDesc,         new Entry("补满全部已购武器弹药与破片手雷", "REFILL ALL OWNED WEAPONS & FRAGS") },
            { LocKey.ArmoryItemSmgName,          new Entry("PDW-7 战术冲锋枪", "PDW-7 TACTICAL SMG") },
            { LocKey.ArmoryItemSmgDesc,          new Entry("30发 · 900 RPM · 高机动微型红点冲锋枪", "30 RD · 900 RPM · HIGH-MOBILITY SMG") },
            { LocKey.ArmoryItemShotgunName,      new Entry("B12 破门霰弹枪", "B12 BREACHER SHOTGUN") },
            { LocKey.ArmoryItemShotgunDesc,      new Entry("8发泵动 · 8颗鹿弹 · 极高软墙破拆火力", "8 RD PUMP · 8 PELLETS · WALL BREACHER") },
            { LocKey.ArmoryItemCarbineName,      new Entry("VX-4 突击步枪", "VX-4 5.56 ASSAULT RIFLE") },
            { LocKey.ArmoryItemCarbineDesc,      new Entry("5.56mm · 30发 · 750 RPM · 轻薄红点瞄准镜", "5.56MM · 30 RD · 750 RPM · MICRO RED DOT") },
            { LocKey.ArmoryItemLightArmorName,   new Entry("轻型身体护甲 +50", "LIGHT BODY ARMOR +50") },
            { LocKey.ArmoryItemLightArmorDesc,   new Entry("补充 50 点战术防弹衣护甲（上限 100）", "RESTORES 50 BODY ARMOR (MAX 100)") },
            { LocKey.ArmoryItemHeavyArmorName,   new Entry("重型身体护甲 +100", "HEAVY BODY ARMOR +100") },
            { LocKey.ArmoryItemHeavyArmorDesc,   new Entry("直接补满 100 点重型防弹衣护甲", "FULL 100 HEAVY BODY ARMOR") },
            { LocKey.ArmoryItemHelmetName,       new Entry("战术防弹头盔 +60", "BALLISTIC HELMET +60") },
            { LocKey.ArmoryItemHelmetDesc,       new Entry("补满 60 点防弹头甲 · 抵御爆头伤害", "FULL 60 HELMET ARMOR · HEADSHOT PROTECTION") },
            { LocKey.ArmoryFeedbackPurchased,    new Entry("购买成功！", "PURCHASED!") },
            { LocKey.ArmoryFeedbackInsufficient, new Entry("积分不足", "INSUFFICIENT CREDITS") },
            { LocKey.ArmoryFeedbackAlreadyOwned, new Entry("已拥有", "ALREADY OWNED") },
            { LocKey.ArmoryFeedbackAlreadyFull,  new Entry("已满级", "ALREADY FULL") },
            { LocKey.ArmoryFeedbackUnavailable,  new Entry("当前不可购买", "UNAVAILABLE") },
            { LocKey.ArmoryPromptOpen,           new Entry("[F] 打开军械补给站", "[F] OPEN TACTICAL ARMORY") },
            { LocKey.KillBotVsBotFormat,         new Entry("{0} 击杀 {1}", "{0} KILLED {1}") },
            { LocKey.KillBotVsBotHeadshotFormat, new Entry("{0} 爆头 {1}", "{0} HEADSHOT {1}") },

            // --- Phase 11A: AAA Player Death Screen & Killer Attribution ---
            { LocKey.DeathEliminatedByFormat,    new Entry("被 {0} 击杀", "ELIMINATED BY {0}") },
            { LocKey.DeathHeadshotByFormat,      new Entry("被 {0} 爆头击杀", "HEADSHOT BY {0}") },
            { LocKey.DeathRespawnStatusFormat,   new Entry("{0:F1} 秒后于安全点重新部署 · 已购武器与积分保留", "REDEPLOYING AT SAFE ZONE IN {0:F1}s · WEAPONS & CREDITS PRESERVED") },
            { LocKey.DeathKillerBlast,           new Entry("爆破冲击波", "BLAST SHOCKWAVE") },
            { LocKey.DeathKillerHazard,          new Entry("战区爆炸", "COMBAT HAZARD") },

            // --- Phase 12 / v9: 8-Gun Arsenal, Weapon Categories, 4 Stat Bars, Optics & Weapon Mode Toggle ---
            { LocKey.WeaponHc50Name,             new Entry("HC-50 重型手枪", "HC-50 HAND CANNON") },
            { LocKey.WeaponKr76Name,             new Entry("KR-76 重型突击步枪", "KR-76 HEAVY AR") },
            { LocKey.WeaponMg55Name,             new Entry("MG-55 班用轻机枪", "MG-55 SQUAD LMG") },
            { LocKey.WeaponSr7Name,              new Entry("SR-7 精确狙击步枪", "SR-7 PRECISION SNIPER") },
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
            { LocKey.WeaponModeFullArsenal,      new Entry("全军火库解锁(8枪全开)", "FULL ARSENAL (8 GUNS)") },
            { LocKey.ArmoryUnlockAllBtn,         new Entry("一键解锁全军火库 (免费)", "UNLOCK FULL ARSENAL (FREE)") },
            { LocKey.ArmoryUnlockAllActive,      new Entry("全军火库已解锁 (8/8 · 免费)", "FULL ARSENAL ACTIVE (8/8)") },
            { LocKey.PauseToggleWeaponMode,      new Entry("武器模式：经济购买 → 解锁全8枪", "MODE: ECONOMY -> UNLOCK ALL 8") },
            { LocKey.PauseFullArsenalActive,     new Entry("武器模式：全军火库已解锁 (8/8)", "MODE: FULL ARSENAL (8/8)") },
            { LocKey.ArmoryWeaponsSection,       new Entry("8 枪军火库（7 款待购）", "8-GUN ARSENAL (7 FOR PURCHASE)") },
            { LocKey.ArmoryGearSection,          new Entry("战术补给与护甲", "SUPPLY & ARMOR") },
            { LocKey.ArmoryItemHc50Name,         new Entry("HC-50 重型手枪", "HC-50 HAND CANNON") },
            { LocKey.ArmoryItemHc50Desc,         new Entry(".50大口径手炮 · 7发 · 68伤害 · 2.2倍一枪爆头", ".50 HAND CANNON · 7 RD · 68 DMG · 2.2X HS") },
            { LocKey.ArmoryItemKr76Name,         new Entry("KR-76 重型突击步枪", "KR-76 7.62 HEAVY AR") },
            { LocKey.ArmoryItemKr76Desc,         new Entry("7.62mm重型步枪 · 30发 · 600 RPM · 高穿甲穿墙", "7.62 HEAVY AR · 30 RD · 600 RPM · HIGH PEN") },
            { LocKey.ArmoryItemMg55Name,         new Entry("MG-55 班用轻机枪", "MG-55 SQUAD LMG") },
            { LocKey.ArmoryItemMg55Desc,         new Entry("75发大弹箱 · 720 RPM · 持续压制拆墙火力", "75 RD BOX MAG · 720 RPM · WALL SHREDDER") },
            { LocKey.ArmoryItemSr7Name,          new Entry("SR-7 精确狙击步枪", "SR-7 PRECISION SNIPER") },
            { LocKey.ArmoryItemSr7Desc,          new Entry("10发精确狙击 · 92伤害 · 4X/8X光学狙击镜穿头必杀", "10 RD SNIPER · 92 DMG · 4X/8X OPTICAL SCOPE") },
            { LocKey.SlotLabelHc50,              new Entry("[2] HC-50", "[2] HC-50") },
            { LocKey.SlotLabelKr76,              new Entry("[6] KR-76", "[6] KR-76") },
            { LocKey.SlotLabelMg55,              new Entry("[7] MG-55", "[7] MG-55") },
            { LocKey.SlotLabelSr7,               new Entry("[8] SR-7", "[8] SR-7") },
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
            { LocKey.ArmoryStarterBadge,         new Entry("P45 已配备", "P45 EQUIPPED") },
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
            { LocKey.ScoreboardColScore,         new Entry("积分", "SCORE") },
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
            { LocKey.TacStanceBadge,                     new Entry("战术据枪 [N]", "TAC-STANCE [N]") },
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
            { LocKey.ArmoryItemLaserDesc,                new Entry("解锁战术据枪 [N]（设置可开短按右键）· 腰射散布 -25%", "UNLOCKS TAC-STANCE [N] (OPT. TAP RMB) · -25% HIP SPREAD") },
            { LocKey.ArmoryLaserInstalledTag,            new Entry("已安装", "INSTALLED") },
            { LocKey.ArmoryLaserInstalledCheckTag,       new Entry("已安装 ✓", "INSTALLED ✓") },
            { LocKey.ArmoryLaserInstallCostFormat,       new Entry("${0} 加装至当前武器", "${0} INSTALL ON ACTIVE") },
            { LocKey.ArmoryLaserInstallFreeTag,          new Entry("免费加装", "FREE INSTALL") },
            { LocKey.ArmoryLaserNoWeaponTag,             new Entry("无可用武器", "NO WEAPON") },
            { LocKey.ArmoryFeedbackLaserInstalled,       new Entry("已加装战术镭射", "TACTICAL LASER INSTALLED") },
            { LocKey.ArmoryFeedbackLaserAlreadyInstalled,new Entry("当前武器已安装镭射", "LASER ALREADY INSTALLED") },
            { LocKey.SettingShortRmbTacStance,           new Entry("短按右键据枪", "TAP RMB TAC-STANCE") }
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

        public static string GetWeaponShortCode(WeaponId weaponId)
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
                default:             return "—";
            }
        }

        public static string GetWeaponName(WeaponId weaponId, string fallbackRaw = null)
        {
            switch (weaponId)
            {
                case WeaponId.M4A1:    return Get(LocKey.WeaponM4A1Name);
                case WeaponId.MP7:     return Get(LocKey.WeaponMP7Name);
                case WeaponId.M1911:   return Get(LocKey.WeaponM1911Name);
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

            // Include degree sign and common tactical punctuation used in formatted HUD strings (e.g. bearing 000°, FOV 78°)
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

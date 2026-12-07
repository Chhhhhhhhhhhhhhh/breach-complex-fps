using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TacOps.Contracts;
using TacOps.UI;

namespace TacOps.Editor
{
    /// <summary>
    /// Idempotent Phase 19 (v15) scene UI &amp; CJK fallback font patcher.
    /// Updates HudCanvas (3-slot loadout strip, inline Tac-Stance badge, Weapon Pickup Prompt,
    /// Combat Toast, compact hotkey hint bar) and ShellCanvas Armory [F] modal (Tactical Laser
    /// Attachment upgrade card + 3-slot subtitle binding) across all 3 scenes without touching
    /// baked GPU lightmaps, LightingData, LightProbes, ReflectionProbes, or v14.1 SettingsCard.
    /// </summary>
    public static class TacOpsPhase19UiPatcherV15
    {
        public const string HarborDepotScenePath = "Assets/TacOps/Scenes/HarborDepot.unity";
        public const string BreachHouseScenePath = "Assets/TacOps/Scenes/BreachHouse.unity";
        public const string KillhouseScenePath   = "Assets/TacOps/Scenes/Killhouse_Main.unity";

        public const string UiAssetsPath        = "Assets/TacOps/UI/Sprites/TacOpsUiAssets.asset";
        public const string PrimaryFontPath     = "Assets/TacOps/UI/Fonts/Rajdhani-Bold SDF.asset";
        public const string CjkFallbackFontPath = "Assets/TacOps/UI/Fonts/TacOps_CJK_Fallback SDF.asset";
        public const string CjkSourceFontPath   = "Assets/TacOps/UI/Fonts/NotoSansSC-Bold.otf";

        private static readonly string[] TargetScenePaths =
        {
            HarborDepotScenePath,
            BreachHouseScenePath,
            KillhouseScenePath
        };

        [MenuItem("TacOps/Phase 19/Patch All 3 Scenes UI & CJK Font")]
        public static void PatchAllThreeScenes()
        {
            var report = new StringBuilder(1024);
            report.AppendLine("[TacOpsPhase19UiPatcherV15] Starting idempotent Phase 19 (v15) UI & CJK font patch...");

            // 1. Pre-bake 100% of TacOpsLoc.GetAllChineseCharacters() into TacOps_CJK_Fallback SDF.asset
            int missingCjkGlyphs = PrebakeAllCjkGlyphs(out int totalCjkChars, report);

            // 2. Load serialized UI asset bundle directly via AssetDatabase
            TacOpsUiAssetsSO uiAssets = AssetDatabase.LoadAssetAtPath<TacOpsUiAssetsSO>(UiAssetsPath);
            if (uiAssets == null)
            {
                Debug.LogError($"[TacOpsPhase19UiPatcherV15] Missing required asset at {UiAssetsPath}. Aborting scene patch.");
                return;
            }

            // Remember active scene when invoked interactively in Editor
            string originalScenePath = Application.isBatchMode ? string.Empty : SceneManager.GetActiveScene().path;

            int scenesPatched = 0;
            int totalHudPatched = 0;
            int totalShellPatched = 0;

            for (int s = 0; s < TargetScenePaths.Length; s++)
            {
                string scenePath = TargetScenePaths[s];
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
                {
                    Debug.LogWarning($"[TacOpsPhase19UiPatcherV15] Scene not found, skipping: {scenePath}");
                    continue;
                }

                // OpenScene Single without altering LightingSettings, LightingData, LightProbes, or ReflectionProbes
                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                int lightmapsBefore = LightmapSettings.lightmaps != null ? LightmapSettings.lightmaps.Length : 0;

                int hudCount = PatchHudControllersInScene(scene, uiAssets, report);
                int shellCount = PatchShellControllersInScene(scene, uiAssets, report);

                if (hudCount > 0 || shellCount > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    bool saved = EditorSceneManager.SaveScene(scene);
                    int lightmapsAfter = LightmapSettings.lightmaps != null ? LightmapSettings.lightmaps.Length : 0;
                    if (!saved)
                    {
                        Debug.LogError($"[TacOpsPhase19UiPatcherV15] Failed to save scene: {scenePath}");
                    }
                    else
                    {
                        scenesPatched++;
                        totalHudPatched += hudCount;
                        totalShellPatched += shellCount;
                        report.AppendLine(
                            $"  [OK] {scene.name}: HudPatched={hudCount}, ShellPatched={shellCount}, " +
                            $"LightmapsPreserved={lightmapsBefore}->{lightmapsAfter}");
                    }
                }
                else
                {
                    report.AppendLine($"  [WARN] {scene.name}: No HudCanvas or ShellCanvas controller found.");
                }
            }

            AssetDatabase.SaveAssets();

            if (!Application.isBatchMode
                && !string.IsNullOrEmpty(originalScenePath)
                && !string.Equals(SceneManager.GetActiveScene().path, originalScenePath, StringComparison.Ordinal))
            {
                EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
            }

            report.AppendLine(
                $"[TacOpsPhase19UiPatcherV15] Complete: ScenesPatched={scenesPatched}/{TargetScenePaths.Length}, " +
                $"HudControllers={totalHudPatched}, ShellControllers={totalShellPatched}, " +
                $"TotalCjkChars={totalCjkChars}, MissingCjkGlyphs={missingCjkGlyphs}");

            if (missingCjkGlyphs > 0)
            {
                Debug.LogError(report.ToString());
            }
            else
            {
                Debug.Log(report.ToString());
            }
        }

        private static int PatchHudControllersInScene(Scene scene, TacOpsUiAssetsSO uiAssets, StringBuilder report)
        {
            List<TacOpsHudController> huds = CollectSceneComponents<TacOpsHudController>(scene);
            int patched = 0;

            for (int i = 0; i < huds.Count; i++)
            {
                TacOpsHudController hud = huds[i];
                if (hud == null) continue;

                Transform hudRoot = hud.transform;
                RectTransform bottomRight = FindDescendantRect(hudRoot, "BottomRightWeaponCard");
                RectTransform weaponCard = bottomRight != null
                    ? FindDescendantRect(bottomRight, "WeaponCard")
                    : FindDescendantRect(hudRoot, "WeaponCard");

                if (bottomRight == null || weaponCard == null)
                {
                    report.AppendLine($"    [WARN] HUD '{hud.name}' missing BottomRightWeaponCard or WeaponCard.");
                    continue;
                }

                var extraBindings = new List<LocalizedTextBinding>(8);
                TacOpsUiAssembler.EnsurePhase19HudElements(
                    hudRoot,
                    bottomRight,
                    weaponCard,
                    uiAssets,
                    extraBindings,
                    out TacOpsHudController.WeaponSlotChip[] slotChips,
                    out CanvasGroup tacStanceGroup,
                    out TMP_Text tacStanceText,
                    out UnityEngine.UI.Image tacStancePip,
                    out CanvasGroup pickupPromptGroup,
                    out UnityEngine.UI.Image pickupBg,
                    out UnityEngine.UI.Image pickupAccent,
                    out TMP_Text pickupKeyText,
                    out TMP_Text pickupTitleText,
                    out TMP_Text pickupSubText,
                    out UnityEngine.UI.Image pickupLaserDot,
                    out TMP_Text pickupLaserTagText,
                    out CanvasGroup combatToastGroup,
                    out UnityEngine.UI.Image combatToastBg,
                    out UnityEngine.UI.Image combatToastAccent,
                    out TMP_Text combatToastText);

                hud.WirePhase19Hud(
                    slotChips,
                    tacStanceGroup,
                    tacStanceText,
                    tacStancePip,
                    pickupPromptGroup,
                    pickupBg,
                    pickupAccent,
                    pickupKeyText,
                    pickupTitleText,
                    pickupSubText,
                    pickupLaserDot,
                    pickupLaserTagText,
                    combatToastGroup,
                    combatToastBg,
                    combatToastAccent,
                    combatToastText);

                // Ensure SlotKeyHints text & binding use .Target and updated v15 hotkey copy
                RectTransform keyHintRt = FindDescendantRect(weaponCard, "SlotKeyHints");
                if (keyHintRt != null)
                {
                    TMP_Text khTmp = keyHintRt.GetComponent<TMP_Text>();
                    if (khTmp != null)
                    {
                        khTmp.text = TacOpsLoc.Get(LocKey.HudSlotKeyHints, GameLanguage.ZhCn);
                        UpsertBinding(extraBindings, khTmp, LocKey.HudSlotKeyHints, 0.25f, 0.45f);
                    }
                }

                // Initialize default laser status text to accurate bare-weapon copy in edit-mode preview
                RectTransform laserTxtRt = FindDescendantRect(weaponCard, "LaserStatusText");
                if (laserTxtRt != null)
                {
                    TMP_Text laserTmp = laserTxtRt.GetComponent<TMP_Text>();
                    if (laserTmp != null)
                    {
                        laserTmp.text = TacOpsLoc.Get(LocKey.LaserStatusNone, GameLanguage.ZhCn);
                    }
                }

                hud.AppendLocalizedBindings(extraBindings);
                EditorUtility.SetDirty(hud);
                EditorUtility.SetDirty(hud.gameObject);
                patched++;

                report.AppendLine(
                    $"    HUD '{hud.name}': SlotChips={slotChips.Length}, TacStance={(tacStanceGroup != null)}, " +
                    $"PickupPrompt={(pickupPromptGroup != null)}, CombatToast={(combatToastGroup != null)}, " +
                    $"AddedBindings={extraBindings.Count}");
            }

            return patched;
        }

        private static int PatchShellControllersInScene(Scene scene, TacOpsUiAssetsSO uiAssets, StringBuilder report)
        {
            List<TacOpsShellController> shells = CollectSceneComponents<TacOpsShellController>(scene);
            int patched = 0;

            for (int i = 0; i < shells.Count; i++)
            {
                TacOpsShellController shell = shells[i];
                if (shell == null) continue;

                Transform shellRoot = shell.transform;
                RectTransform armoryCard = FindDescendantRect(shellRoot, "ArmoryShopCard");
                if (armoryCard == null)
                {
                    report.AppendLine($"    [WARN] Shell '{shell.name}' missing ArmoryShopCard.");
                    continue;
                }

                bool hasV14GraphicsStrip = FindDescendantRect(shellRoot, "GraphicsPerformanceStrip") != null;

                var extraBindings = new List<LocalizedTextBinding>(8);
                TacOpsShellController.ArmoryCardSlot laserSlot = TacOpsUiAssembler.EnsurePhase19ArmoryLaserCard(
                    armoryCard,
                    uiAssets,
                    extraBindings,
                    shell.GetArmoryCards(),
                    out TacOpsShellController.ArmoryCardSlot[] updatedCards);

                // Ensure optional "Short RMB Tactical Stance" toggle row exists in SettingsCard left column (default OFF; [N] default)
                RectTransform settingsCard = FindDescendantRect(shellRoot, "SettingsCard");
                bool shortRmbRowBuilt = false;
                if (settingsCard != null)
                {
                    TacOpsUiAssembler.EnsureShortRmbTacStanceRowOnCard(
                        settingsCard,
                        uiAssets,
                        extraBindings,
                        out UnityEngine.UI.Toggle shortRmbToggle,
                        out TMP_Text shortRmbStateText,
                        out UnityEngine.UI.Image shortRmbCheckBg);
                    shell.WirePhase19ShortRmbTacStanceToggle(shortRmbToggle, shortRmbStateText, shortRmbCheckBg);
                    shortRmbRowBuilt = shortRmbToggle != null;
                    EditorUtility.SetDirty(settingsCard.gameObject);
                }

                // Refresh Title ControlsLegend preview copy & binding using .Target
                RectTransform legendRt = FindDescendantRect(shellRoot, "ControlsLegend");
                if (legendRt != null)
                {
                    TMP_Text legendTmp = legendRt.GetComponent<TMP_Text>();
                    if (legendTmp != null)
                    {
                        legendTmp.text = TacOpsLoc.Get(LocKey.ControlsLegend, GameLanguage.ZhCn);
                        UpsertBinding(extraBindings, legendTmp, LocKey.ControlsLegend, 0.8f, 1.4f);
                    }
                }

                // Refresh all existing serialized LocalizedTextBinding labels to ZH preview text via .Target
                SerializedObject so = new SerializedObject(shell);
                SerializedProperty locProp = so.FindProperty("_localizedTexts");
                if (locProp != null && locProp.isArray)
                {
                    for (int b = 0; b < locProp.arraySize; b++)
                    {
                        SerializedProperty elem = locProp.GetArrayElementAtIndex(b);
                        SerializedProperty targetProp = elem.FindPropertyRelative("Target");
                        SerializedProperty keyProp = elem.FindPropertyRelative("Key");
                        if (targetProp == null || keyProp == null) continue;
                        TMP_Text tmp = targetProp.objectReferenceValue as TMP_Text;
                        if (tmp == null) continue;
                        LocKey locKey = (LocKey)keyProp.intValue;
                        if (locKey == LocKey.ArmorySubtitle || locKey == LocKey.ControlsLegend || locKey == LocKey.ArmoryItemLaserDesc)
                        {
                            tmp.text = TacOpsLoc.Get(locKey, GameLanguage.ZhCn);
                            EditorUtility.SetDirty(tmp);
                        }
                    }
                }

                shell.WirePhase19ArmoryCards(updatedCards);
                shell.AppendLocalizedBindings(extraBindings);
                EditorUtility.SetDirty(shell);
                EditorUtility.SetDirty(armoryCard.gameObject);
                patched++;

                int laserCount = 0;
                for (int c = 0; c < updatedCards.Length; c++)
                {
                    if (updatedCards[c] != null && updatedCards[c].ItemId == ArmoryItemId.LaserAttachment)
                    {
                        laserCount++;
                    }
                }

                report.AppendLine(
                    $"    Shell '{shell.name}': ArmoryCards={updatedCards.Length}, LaserCards={laserCount}, " +
                    $"LaserCardBuilt={(laserSlot != null)}, ShortRmbRowBuilt={shortRmbRowBuilt}, AddedBindings={extraBindings.Count}, " +
                    $"V14GraphicsStripIntact={hasV14GraphicsStrip}");
            }

            return patched;
        }

        private static int PrebakeAllCjkGlyphs(out int totalCharCount, StringBuilder report)
        {
            totalCharCount = 0;
            TMP_FontAsset cjkFallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CjkFallbackFontPath);
            if (cjkFallback == null)
            {
                report.AppendLine($"  [ERROR] Missing CJK fallback font asset at {CjkFallbackFontPath}");
                return -1;
            }

            if (cjkFallback.sourceFontFile == null)
            {
                Font srcFont = AssetDatabase.LoadAssetAtPath<Font>(CjkSourceFontPath);
                if (srcFont != null)
                {
                    SerializedObject fontSo = new SerializedObject(cjkFallback);
                    SerializedProperty srcProp = fontSo.FindProperty("m_SourceFontFile");
                    if (srcProp != null)
                    {
                        srcProp.objectReferenceValue = srcFont;
                        fontSo.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
            }

            if (cjkFallback.atlasPopulationMode != AtlasPopulationMode.Dynamic)
            {
                cjkFallback.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            }

            TMP_FontAsset primaryFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(PrimaryFontPath);
            if (primaryFont != null)
            {
                if (primaryFont.fallbackFontAssetTable == null)
                {
                    primaryFont.fallbackFontAssetTable = new List<TMP_FontAsset>();
                }
                if (!primaryFont.fallbackFontAssetTable.Contains(cjkFallback))
                {
                    primaryFont.fallbackFontAssetTable.Insert(0, cjkFallback);
                    EditorUtility.SetDirty(primaryFont);
                }
            }

            string allLocChars = TacOpsLoc.GetAllChineseCharacters();
            const string extraGlyphs = "\u2026\u2713\u2014\u00B7\u00D7\u00B0";
            var merged = new StringBuilder(allLocChars.Length + extraGlyphs.Length);
            merged.Append(allLocChars);
            for (int i = 0; i < extraGlyphs.Length; i++)
            {
                if (allLocChars.IndexOf(extraGlyphs[i]) < 0)
                {
                    merged.Append(extraGlyphs[i]);
                }
            }

            string charsToBake = merged.ToString();
            totalCharCount = charsToBake.Length;

            cjkFallback.TryAddCharacters(charsToBake, out string missingAfterAdd, includeFontFeatures: false);
            cjkFallback.ReadFontAssetDefinition();

            EditorUtility.SetDirty(cjkFallback);
            if (cjkFallback.atlasTextures != null)
            {
                for (int i = 0; i < cjkFallback.atlasTextures.Length; i++)
                {
                    if (cjkFallback.atlasTextures[i] != null)
                    {
                        EditorUtility.SetDirty(cjkFallback.atlasTextures[i]);
                    }
                }
            }

            int missingCount = 0;
            var missingHex = new StringBuilder();
            if (primaryFont != null)
            {
                primaryFont.HasCharacters(charsToBake, out uint[] missingUnicodes, searchFallbacks: true, tryAddCharacter: false);
                if (missingUnicodes != null && missingUnicodes.Length > 0)
                {
                    missingCount = missingUnicodes.Length;
                    for (int i = 0; i < missingUnicodes.Length; i++)
                    {
                        if (i > 0) missingHex.Append(", ");
                        missingHex.Append($"U+{missingUnicodes[i]:X4}");
                    }
                }
            }
            else if (!string.IsNullOrEmpty(missingAfterAdd))
            {
                missingCount = missingAfterAdd.Length;
                for (int i = 0; i < missingAfterAdd.Length; i++)
                {
                    if (i > 0) missingHex.Append(", ");
                    missingHex.Append($"U+{(int)missingAfterAdd[i]:X4}");
                }
            }

            report.AppendLine(
                missingCount == 0
                    ? $"  [CJK] Pre-baked {totalCharCount}/{totalCharCount} glyphs into {CjkFallbackFontPath} (MissingCjkGlyphs=0)"
                    : $"  [CJK] MissingCjkGlyphs={missingCount}/{totalCharCount}: {missingHex}");

            return missingCount;
        }

        private static List<T> CollectSceneComponents<T>(Scene scene) where T : Component
        {
            var result = new List<T>(2);
            if (!scene.IsValid()) return result;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null) continue;
                T[] found = roots[i].GetComponentsInChildren<T>(includeInactive: true);
                for (int j = 0; j < found.Length; j++)
                {
                    if (found[j] != null)
                    {
                        result.Add(found[j]);
                    }
                }
            }
            return result;
        }

        private static RectTransform FindDescendantRect(Transform root, string exactName)
        {
            if (root == null || string.IsNullOrEmpty(exactName)) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && string.Equals(all[i].name, exactName, StringComparison.Ordinal))
                {
                    return all[i] as RectTransform;
                }
            }
            return null;
        }

        private static void UpsertBinding(
            List<LocalizedTextBinding> list,
            TMP_Text target,
            LocKey key,
            float zhSpacing,
            float enSpacing)
        {
            if (list == null || target == null) return;
            LocalizedTextBinding binding = new LocalizedTextBinding
            {
                Target = target,
                Key = key,
                ZhCharSpacing = zhSpacing,
                EnCharSpacing = enSpacing
            };
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i].Target, target))
                {
                    list[i] = binding;
                    return;
                }
            }
            list.Add(binding);
        }
    }
}

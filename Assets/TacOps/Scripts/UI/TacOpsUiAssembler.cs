using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using TacOps.Contracts;
using TacOps.VFX;
using TacOps.Weapons;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TacOps.UI
{
    /// <summary>
    /// Deterministic builder (Editor & Runtime safe) that constructs the complete TacOps_UI_Root hierarchy:
    /// ScreenSpaceCamera HUD Canvas + Shell Canvas (1920x1080 ScaleWithScreenSize, match 0.5),
    /// single InputSystemUIInputModule EventSystem, Rajdhani-Bold SDF + NotoSansSC CJK fallback typography,
    /// daylight-hardened contrast surfaces, tactical laser HUD badge, live ZhCn/EnUs localization bindings,
    /// and complete serialized reference wiring onto TacOpsHudController and TacOpsShellController.
    /// </summary>
    public static class TacOpsUiAssembler
    {
        private static readonly Vector2 RefResolution = new Vector2(1920f, 1080f);

        // Shared shell / menu palette (preserved for Title, Pause, Loadout, Settings, and Armory Shop)
        private static readonly Color PanelTintDefault          = new Color(0.90f, 0.93f, 0.98f, 0.96f);
        private static readonly Color DaylightTitleRailBacking  = new Color(0.043f, 0.063f, 0.094f, 0.86f); // #0B1018 @ 86%
        private static readonly Color RecessedTileTint          = new Color(0.075f, 0.105f, 0.145f, 0.90f);
        private static readonly Color DividerTint               = new Color(0.28f, 0.37f, 0.48f, 0.60f);
        private static readonly Color TrackTint                 = new Color(0.16f, 0.22f, 0.30f, 0.96f);
        private static readonly Color ArmoryStatTrackTint       = new Color(0.22f, 0.30f, 0.41f, 0.98f);
        private static readonly Color ArmoryBackdropTint        = new Color(0.016f, 0.024f, 0.038f, 0.68f);
        private static readonly Color SandboxEmeraldAccent      = new Color(0.24f, 0.88f, 0.60f, 1.00f);

        // Minimalist borderless tactical HUD palette (runtime binds soft-feathered horizontal gradient sprites)
        private static readonly Color HudGlassCompass           = new Color(0.035f, 0.052f, 0.078f, 0.40f);
        private static readonly Color HudGlassSoft              = new Color(0.035f, 0.052f, 0.078f, 0.50f);
        private static readonly Color HudGlassCard              = new Color(0.035f, 0.052f, 0.078f, 0.56f);
        private static readonly Color HudGlassFaint             = new Color(0.035f, 0.052f, 0.078f, 0.38f);
        private static readonly Color HudGlassKillFeed          = new Color(0.035f, 0.052f, 0.078f, 0.46f);
        private static readonly Color HudTrackSoft              = new Color(0.070f, 0.105f, 0.155f, 0.42f);
        private static readonly Color HudHairlineSubtle         = new Color(0.84f, 0.91f, 0.98f, 0.20f);
        private static readonly Color HudTextShadowColor        = new Color(0.012f, 0.020f, 0.036f, 0.88f);

        public struct BuildResult
        {
            public GameObject Root;
            public Canvas HudCanvas;
            public Canvas ShellCanvas;
            public TacOpsHudController HudController;
            public TacOpsShellController ShellController;
            public EventSystem EventSystem;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Loads or creates the canonical TacOpsUiAssetsSO asset and populates it from
        /// Assets/TacOps/UI/Fonts/Rajdhani-Bold SDF.asset and Assets/TacOps/UI/Sprites/*.png.
        /// Call after AssetDatabase.Refresh() so sprite sub-assets exist.
        /// </summary>
        public static TacOpsUiAssetsSO EnsureUiAssetsSO(string assetPath = TacOpsUiAssetsSO.DefaultAssetPath)
        {
            TacOpsUiAssetsSO assets = AssetDatabase.LoadAssetAtPath<TacOpsUiAssetsSO>(assetPath);
            if (assets == null)
            {
                assets = ScriptableObject.CreateInstance<TacOpsUiAssetsSO>();
                AssetDatabase.CreateAsset(assets, assetPath);
            }

            assets.PopulateFromProjectAssets();
            EditorUtility.SetDirty(assets);
            AssetDatabase.SaveAssets();
            return assets;
        }
#endif

        /// <summary>
        /// Builds the complete TacOps_UI_Root hierarchy under the active scene (or optional parent),
        /// assigns UI layer recursively, wires UICamera to ScreenSpaceCamera Canvases, and ensures
        /// a clean InputSystemUIInputModule EventSystem exists.
        /// </summary>
        public static BuildResult BuildCompleteUi(
            TacOpsUiAssetsSO assets,
            Camera uiCamera,
            Transform parent = null,
            bool ensureEventSystem = true)
        {
            if (assets == null)
            {
                throw new ArgumentNullException(nameof(assets), "TacOpsUiAssembler requires a populated TacOpsUiAssetsSO.");
            }

            GameObject root = new GameObject("TacOps_UI_Root");
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }

            // 1. HUD Canvas (ScreenSpaceCamera, sortingOrder 10, no GraphicRaycaster)
            Canvas hudCanvas = CreateCanvas(root.transform, "TacOps_HUD_Canvas", uiCamera, 1.0f, 10, addRaycaster: false);
            TacOpsHudController hudController = BuildHudHierarchy(hudCanvas.gameObject, assets);

            // 2. Shell Canvas (ScreenSpaceCamera, sortingOrder 20, with GraphicRaycaster)
            Canvas shellCanvas = CreateCanvas(root.transform, "TacOps_Shell_Canvas", uiCamera, 0.8f, 20, addRaycaster: true);
            TacOpsShellController shellController = BuildShellHierarchy(shellCanvas.gameObject, assets);

            // Enforce UI layer recursively across every HUD & Shell element so UICamera renders them cleanly
            TacOpsLayers.SetLayerRecursively(root, TacOpsLayers.UI);

            // 3. Single EventSystem with InputSystemUIInputModule
            EventSystem eventSystem = ensureEventSystem ? EnsureInputSystemEventSystem() : null;

#if UNITY_EDITOR
            EditorUtility.SetDirty(root);
            EditorUtility.SetDirty(hudController);
            EditorUtility.SetDirty(shellController);
#endif

            return new BuildResult
            {
                Root = root,
                HudCanvas = hudCanvas,
                ShellCanvas = shellCanvas,
                HudController = hudController,
                ShellController = shellController,
                EventSystem = eventSystem
            };
        }

        /// <summary>
        /// Ensures exactly one EventSystem exists and uses InputSystemUIInputModule (never StandaloneInputModule).
        /// </summary>
        public static EventSystem EnsureInputSystemEventSystem()
        {
            EventSystem es = UnityEngine.Object.FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
            }

            StandaloneInputModule legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null)
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(legacy);
                else
                    UnityEngine.Object.DestroyImmediate(legacy);
            }

            InputSystemUIInputModule uiModule = es.GetComponent<InputSystemUIInputModule>();
            if (uiModule == null)
            {
                uiModule = es.gameObject.AddComponent<InputSystemUIInputModule>();
            }
            if (uiModule.actionsAsset == null)
            {
                uiModule.AssignDefaultActions();
            }

            return es;
        }

        // =========================================================================
        // CANVAS & PRIMITIVE BUILDERS
        // =========================================================================

        private static Canvas CreateCanvas(Transform parent, string name, Camera uiCamera, float planeDistance, int sortOrder, bool addRaycaster)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            go.transform.SetParent(parent, false);

            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = uiCamera != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = uiCamera;
            canvas.planeDistance = planeDistance;
            canvas.sortingOrder = sortOrder;
            canvas.additionalShaderChannels =
                AdditionalCanvasShaderChannels.TexCoord1 |
                AdditionalCanvasShaderChannels.Normal |
                AdditionalCanvasShaderChannels.Tangent;

            UnityEngine.UI.CanvasScaler scaler = go.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = RefResolution;
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            if (addRaycaster)
            {
                go.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            }

            return canvas;
        }

        private static RectTransform CreateRect(Transform parent, string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static void StretchFull(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static void SetAnchorPosSize(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        private static UnityEngine.UI.Image CreateImage(
            Transform parent,
            string name,
            Sprite sprite,
            Color color,
            bool sliced = false,
            bool raycastTarget = false,
            bool preserveAspect = false)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(parent, false);
            UnityEngine.UI.Image img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = sliced ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.raycastTarget = raycastTarget;
            img.preserveAspect = preserveAspect;
            return img;
        }

        private static void AddDaylightInsetBacking(Transform parent, TacOpsUiAssetsSO assets, Color backingColor, float inset = 4f)
        {
            UnityEngine.UI.Image backing = CreateImage(parent, "DaylightBacking", assets.BarTac, backingColor, sliced: true, raycastTarget: false);
            StretchFull(backing.rectTransform, inset, inset, inset, inset);
            backing.transform.SetAsFirstSibling();
        }

        private static void AddDaylightImageOutline(UnityEngine.UI.Image img)
        {
            if (img == null) return;
            UnityEngine.UI.Outline outline = img.gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color(0.043f, 0.063f, 0.094f, 0.80f);
            outline.effectDistance = new Vector2(1.25f, -1.25f);
            outline.useGraphicAlpha = true;
        }

        private static TextMeshProUGUI CreateTmp(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            string text,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            float charSpacing = 1.2f,
            bool autoSize = false,
            float minFontScale = 0.76f)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            if (assets != null && assets.FontAsset != null)
            {
                tmp.font = assets.FontAsset;
            }
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.characterSpacing = charSpacing;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = autoSize ? TextOverflowModes.Ellipsis : TextOverflowModes.Overflow;
            if (autoSize)
            {
                tmp.enableAutoSizing = true;
                tmp.fontSizeMax = fontSize;
                float minFloor = fontSize < 12f ? 7.0f : 10f;
                tmp.fontSizeMin = Mathf.Max(minFloor, Mathf.Round(fontSize * minFontScale));
            }
            return tmp;
        }

        private static TextMeshProUGUI CreateLocTmp(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            LocKey key,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            float zhCharSpacing = 1.4f,
            float enCharSpacing = 3.0f,
            bool autoSize = false,
            float minFontScale = 0.76f)
        {
            string initialText = TacOpsLoc.Get(key, GameLanguage.ZhCn);
            TextMeshProUGUI tmp = CreateTmp(parent, name, assets, initialText, fontSize, color, alignment, zhCharSpacing, autoSize, minFontScale);
            bindings?.Add(new LocalizedTextBinding
            {
                Target = tmp,
                Key = key,
                ZhCharSpacing = zhCharSpacing,
                EnCharSpacing = enCharSpacing
            });
            return tmp;
        }

        private static UnityEngine.UI.Button CreateTacticalButton(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            LocKey labelKey,
            Vector2 size,
            bool isPrimaryEmphasis,
            SoundEventId clickSound,
            out TacOpsTactileButton tactile)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.sizeDelta = size;

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            // Left vertical tactical accent bar
            UnityEngine.UI.Image accent = CreateImage(go.transform, "AccentBar", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true, raycastTarget: false);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.14f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.86f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(5f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(6f, 0f);

            TextMeshProUGUI lbl = CreateLocTmp(
                go.transform, "Label", assets, bindings, labelKey,
                isPrimaryEmphasis ? 24f : 21f,
                TacOpsPalette.HudTextPrimary,
                TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.6f,
                enCharSpacing: 4.2f,
                autoSize: true,
                minFontScale: 0.78f);
            StretchFull(lbl.rectTransform, left: 26f, bottom: 2f, right: 20f, top: 2f);

            tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, accent, lbl, isPrimaryEmphasis, clickSound);

            return btn;
        }

        // =========================================================================
        // 1. LIVE TACTICAL HUD HIERARCHY
        // =========================================================================

        private static TacOpsHudController BuildHudHierarchy(GameObject hudCanvasGo, TacOpsUiAssetsSO assets)
        {
            List<LocalizedTextBinding> hudBindings = new List<LocalizedTextBinding>(48);

            CanvasGroup hudRootGroup = hudCanvasGo.AddComponent<CanvasGroup>();
            hudRootGroup.blocksRaycasts = false;
            hudRootGroup.interactable = false;

            Transform root = hudCanvasGo.transform;

            // --- A. Full-Screen Low-Health Vignette ---
            UnityEngine.UI.Image vignetteImg = CreateImage(
                root, "LowHealthVignette", assets.VignetteDamage,
                new Color(TacOpsPalette.ThreatCrimson.r, TacOpsPalette.ThreatCrimson.g, TacOpsPalette.ThreatCrimson.b, 0f),
                sliced: false, raycastTarget: false);
            StretchFull(vignetteImg.rectTransform);

            // --- A2. World-Projected Floating Damage Popups Layer (behind reticle/hitmarkers) ---
            RectTransform damagePopupLayer = CreateRect(root, "WorldDamagePopupsLayer");
            StretchFull(damagePopupLayer);
            TacOpsWorldDamagePopup damagePopup = hudCanvasGo.AddComponent<TacOpsWorldDamagePopup>();
            damagePopup.Configure(hudCanvasGo.GetComponent<Canvas>(), assets, damagePopupLayer);

            // --- B. Directional Damage Arcs (4 pooled crescents orbiting screen center) ---
            RectTransform arcsRoot = CreateRect(root, "DirectionalDamageArcs");
            SetAnchorPosSize(arcsRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            TacOpsHudController.DamageArcSlot[] arcSlots = new TacOpsHudController.DamageArcSlot[4];
            for (int i = 0; i < arcSlots.Length; i++)
            {
                RectTransform pivot = CreateRect(arcsRoot, $"DamageArcPivot_{i}");
                SetAnchorPosSize(pivot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                UnityEngine.UI.Image arcImg = CreateImage(
                    pivot, "ArcCrescent", assets.DamageArc,
                    new Color(TacOpsPalette.ThreatCrimson.r, TacOpsPalette.ThreatCrimson.g, TacOpsPalette.ThreatCrimson.b, 0f),
                    sliced: false, raycastTarget: false);
                SetAnchorPosSize(arcImg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 152f), new Vector2(184f, 68f));
                arcSlots[i] = new TacOpsHudController.DamageArcSlot { Pivot = pivot, ArcImage = arcImg };
            }

            // --- C. Dynamic 4-Prong Crosshair + Center Dot (with daylight outline) ---
            RectTransform chRoot = CreateRect(root, "DynamicCrosshair");
            SetAnchorPosSize(chRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CanvasGroup chGroup = chRoot.gameObject.AddComponent<CanvasGroup>();
            chGroup.blocksRaycasts = false;
            chGroup.interactable = false;

            UnityEngine.UI.Image chDot = CreateImage(chRoot, "CrosshairDot", assets.CrosshairDot, TacOpsPalette.ReticleAmber);
            SetAnchorPosSize(chDot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            AddDaylightImageOutline(chDot);

            Color prongBright = new Color(0.953f, 0.969f, 0.984f, 0.98f);
            UnityEngine.UI.Image chTop = CreateImage(chRoot, "ProngTop", assets.CrosshairBar, prongBright);
            SetAnchorPosSize(chTop.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 16f), new Vector2(24f, 5f));
            chTop.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            AddDaylightImageOutline(chTop);

            UnityEngine.UI.Image chBottom = CreateImage(chRoot, "ProngBottom", assets.CrosshairBar, prongBright);
            SetAnchorPosSize(chBottom.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, -16f), new Vector2(24f, 5f));
            chBottom.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            AddDaylightImageOutline(chBottom);

            UnityEngine.UI.Image chLeft = CreateImage(chRoot, "ProngLeft", assets.CrosshairBar, prongBright);
            SetAnchorPosSize(chLeft.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(24f, 5f));
            AddDaylightImageOutline(chLeft);

            UnityEngine.UI.Image chRight = CreateImage(chRoot, "ProngRight", assets.CrosshairBar, prongBright);
            SetAnchorPosSize(chRight.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(24f, 5f));
            AddDaylightImageOutline(chRight);

            // Circular Shotgun Buckshot Spread Ring (auto-shown for Breacher shotgun in hipfire, hidden for rifles/SMG/pistol and in ADS;
            // keeps serialized sprite null if no disk asset is wired so Unity Edit-Mode scene saving stays 100% persistent, and TacOpsHudController.Awake assigns the procedural 128x128 sprite at runtime)
            UnityEngine.UI.Image shotgunRingImg = CreateImage(
                chRoot, "ShotgunSpreadRing",
                assets.ShotgunSpreadRing,
                new Color(0.975f, 0.985f, 1.0f, 0.98f),
                sliced: false, raycastTarget: false, preserveAspect: true);
            SetAnchorPosSize(shotgunRingImg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(114f, 114f));
            shotgunRingImg.enabled = false;

            // --- D. Hitmarker X & Headshot Pop ---
            UnityEngine.UI.Image hitmarkerImg = CreateImage(
                root, "HitmarkerX", assets.HitmarkerX,
                new Color(TacOpsPalette.HudTextPrimary.r, TacOpsPalette.HudTextPrimary.g, TacOpsPalette.HudTextPrimary.b, 0f));
            SetAnchorPosSize(hitmarkerImg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46f, 46f));

            UnityEngine.UI.Image hsPopImg = CreateImage(
                root, "HeadshotConfirmIcon", assets.IconHeadshot,
                new Color(TacOpsPalette.AccentAmber.r, TacOpsPalette.AccentAmber.g, TacOpsPalette.AccentAmber.b, 0f),
                preserveAspect: true);
            SetAnchorPosSize(hsPopImg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(48f, 32f), new Vector2(32f, 32f));

            // --- E. Minimalist Top-Center Bearing Compass & Auto-Fading Intro Hint ---
            // Keep procedural soft gradient sprites null in Edit-Mode serialization; TacOpsHudController.Awake binds them cleanly.
            RectTransform topHeader = CreateRect(root, "TopCompassAndWaveHeader");
            SetAnchorPosSize(topHeader, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(500f, 76f));

            UnityEngine.UI.Image compassCard = CreateImage(topHeader, "CompassCard", null, HudGlassCompass, sliced: false);
            SetAnchorPosSize(compassCard.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(480f, 28f));

            UnityEngine.UI.Image compassHairline = CreateImage(compassCard.transform, "CompassHairline", null, new Color(0.84f, 0.91f, 0.98f, 0.14f), sliced: false);
            SetAnchorPosSize(compassHairline.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(436f, 1f));

            RectTransform compassViewport = CreateRect(compassCard.transform, "CompassViewport");
            SetAnchorPosSize(compassViewport, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(448f, 26f));
            compassViewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();

            const float pxPerDeg = 3.6f;
            RectTransform compassTrack = CreateRect(compassViewport, "CompassStripTrack");
            SetAnchorPosSize(compassTrack, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f * pxPerDeg, 26f));

            // Populate seamless -180..+540 degree tape (every 15 deg) with live-localized cardinal bindings
            for (int deg = -180; deg <= 540; deg += 15)
            {
                int normDeg = ((deg % 360) + 360) % 360;
                float x = deg * pxPerDeg;
                if (TryGetCardinalLocKey(normDeg, out LocKey cardKey))
                {
                    bool isMajor = (normDeg % 90 == 0);
                    Color lblCol = normDeg == 0
                        ? TacOpsPalette.AccentAmber
                        : (isMajor ? TacOpsPalette.HudTextPrimary : new Color(0.78f, 0.84f, 0.91f, 0.88f));
                    TextMeshProUGUI t = CreateLocTmp(
                        compassTrack, $"Card_{deg}", assets, hudBindings, cardKey,
                        isMajor ? 15.5f : 12.5f,
                        lblCol,
                        TextAlignmentOptions.Center,
                        zhCharSpacing: 0.3f,
                        enCharSpacing: 1.2f);
                    t.fontStyle = FontStyles.Bold;
                    AddHudShadow(t, 1.1f, -1.1f, 0.90f);
                    SetAnchorPosSize(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(46f, 24f));
                }
                else
                {
                    UnityEngine.UI.Image tick = CreateImage(compassTrack, $"Tick_{deg}", null, new Color(0.76f, 0.84f, 0.92f, 0.52f), sliced: false);
                    SetAnchorPosSize(tick.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, -3f), new Vector2(1.5f, 7f));
                }
            }

            // Compass hostile gunfire blip pool (8)
            RectTransform compassBlipRoot = CreateRect(compassViewport, "CompassHostileBlips");
            StretchFull(compassBlipRoot);
            UnityEngine.UI.Image[] compassBlips = new UnityEngine.UI.Image[8];
            for (int i = 0; i < compassBlips.Length; i++)
            {
                UnityEngine.UI.Image b = CreateImage(compassBlipRoot, $"HostileCompassBlip_{i}", assets.BlipDot, TacOpsPalette.ThreatCrimson);
                SetAnchorPosSize(b.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(11f, 11f));
                b.gameObject.SetActive(false);
                compassBlips[i] = b;
            }

            // Crisp micro center pointer chevron & frameless numeric bearing readout
            UnityEngine.UI.Image centerPtr = CreateImage(compassCard.transform, "CenterPointer", assets.BlipTriangle, TacOpsPalette.AccentAmber);
            SetAnchorPosSize(centerPtr.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -1f), new Vector2(8f, 6f));
            centerPtr.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);

            UnityEngine.UI.Image bearingPill = CreateImage(topHeader, "BearingPill", null, new Color(0f, 0f, 0f, 0f), sliced: false);
            SetAnchorPosSize(bearingPill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -27f), new Vector2(56f, 18f));
            TextMeshProUGUI bearingText = CreateTmp(bearingPill.transform, "BearingText", assets, "000\u00B0", 12.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.2f);
            bearingText.fontStyle = FontStyles.Bold;
            AddHudShadow(bearingText, 1.1f, -1.1f, 0.92f);
            StretchFull(bearingText.rectTransform);

            // Slim frameless Wave / Hostiles / Score strip (hidden automatically in FFA mode)
            RectTransform waveRow = CreateRect(topHeader, "WaveTelemetryRow");
            SetAnchorPosSize(waveRow, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -47f), new Vector2(444f, 22f));

            UnityEngine.UI.Image waveCard = CreateImage(waveRow, "WaveBadge", null, HudGlassFaint, sliced: false);
            SetAnchorPosSize(waveCard.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(132f, 22f));
            TextMeshProUGUI waveBadgeText = CreateTmp(
                waveCard.transform, "WaveText", assets,
                TacOpsLoc.Format(LocKey.HudWaveFormat, 1, 5),
                13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.2f, autoSize: true, minFontScale: 0.76f);
            waveBadgeText.fontStyle = FontStyles.Bold;
            AddHudShadow(waveBadgeText, 1.0f, -1.0f, 0.88f);
            StretchFull(waveBadgeText.rectTransform, 6f, 1f, 6f, 1f);

            UnityEngine.UI.Image hostilesCard = CreateImage(waveRow, "HostilesBadge", null, HudGlassFaint, sliced: false);
            SetAnchorPosSize(hostilesCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(162f, 22f));
            TextMeshProUGUI hostilesBadgeText = CreateTmp(
                hostilesCard.transform, "HostilesText", assets,
                TacOpsLoc.Format(LocKey.HudHostilesFormat, 5),
                13.5f, TacOpsPalette.ThreatCrimson, TextAlignmentOptions.Center, 1.2f, autoSize: true, minFontScale: 0.76f);
            hostilesBadgeText.fontStyle = FontStyles.Bold;
            AddHudShadow(hostilesBadgeText, 1.0f, -1.0f, 0.88f);
            StretchFull(hostilesBadgeText.rectTransform, 6f, 1f, 6f, 1f);

            UnityEngine.UI.Image scoreCard = CreateImage(waveRow, "ScoreBadge", null, HudGlassFaint, sliced: false);
            SetAnchorPosSize(scoreCard.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(138f, 22f));
            TextMeshProUGUI scoreBadgeText = CreateTmp(
                scoreCard.transform, "ScoreText", assets,
                TacOpsLoc.Format(LocKey.HudScoreFormat, 0),
                13.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 1.1f, autoSize: true, minFontScale: 0.76f);
            scoreBadgeText.fontStyle = FontStyles.Bold;
            AddHudShadow(scoreBadgeText, 1.0f, -1.0f, 0.88f);
            StretchFull(scoreBadgeText.rectTransform, 6f, 1f, 6f, 1f);

            // Auto-fading intro objective hint below bearing (fades out cleanly after 5.5s during live combat)
            UnityEngine.UI.Image objectivePill = CreateImage(topHeader, "ObjectiveSubPill", null, HudGlassFaint, sliced: false);
            SetAnchorPosSize(objectivePill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -47f), new Vector2(420f, 22f));
            CanvasGroup objectivePillGroup = objectivePill.gameObject.AddComponent<CanvasGroup>();
            objectivePillGroup.alpha = 1f;
            objectivePillGroup.blocksRaycasts = false;
            objectivePillGroup.interactable = false;

            TextMeshProUGUI objectiveSubText = CreateTmp(
                objectivePill.transform, "ObjectiveSubText", assets,
                TacOpsLoc.Get(LocKey.FfaObjectiveHint, GameLanguage.ZhCn),
                12.5f, new Color(0.90f, 0.93f, 0.97f, 0.94f), TextAlignmentOptions.Center, 1.0f, autoSize: true, minFontScale: 0.74f);
            AddHudShadow(objectiveSubText, 1.0f, -1.0f, 0.88f);
            StretchFull(objectiveSubText.rectTransform, left: 16f, bottom: 1f, right: 16f, top: 1f);

            // Quiet Top-Left FFA Match Telemetry Strip (parented directly under root — keeps top-center & SR-7 turret clear)
            UnityEngine.UI.Image ffaTopBarBg = CreateImage(root, "FfaTopTelemetryBar", null, HudGlassSoft, sliced: false);
            SetAnchorPosSize(ffaTopBarBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(26f, -18f), new Vector2(296f, 28f));

            UnityEngine.UI.Image ffaLeftAccent = CreateImage(ffaTopBarBg.transform, "LeftAccent", null, new Color(0.96f, 0.77f, 0.33f, 0.72f), sliced: false);
            ffaLeftAccent.rectTransform.anchorMin = new Vector2(0f, 0.14f);
            ffaLeftAccent.rectTransform.anchorMax = new Vector2(0f, 0.86f);
            ffaLeftAccent.rectTransform.pivot = new Vector2(0f, 0.5f);
            ffaLeftAccent.rectTransform.anchoredPosition = Vector2.zero;
            ffaLeftAccent.rectTransform.sizeDelta = new Vector2(2f, 0f);

            TextMeshProUGUI ffaTopBarText = CreateTmp(
                ffaTopBarBg.transform, "FfaTelemetryText", assets,
                "$0  \u00B7  \u51FB\u6740 0  \u00B7  \u5B58\u6D3B 8",
                14.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 0.7f, autoSize: true, minFontScale: 0.76f);
            ffaTopBarText.fontStyle = FontStyles.Bold;
            AddHudShadow(ffaTopBarText, 1.1f, -1.1f, 0.88f);
            StretchFull(ffaTopBarText.rectTransform, 12f, 1f, 12f, 1f);
            ffaTopBarBg.gameObject.SetActive(false);

            // --- E2. High-Contrast Spawn Invulnerability Shield Badge ---
            UnityEngine.UI.Image spawnInvulnBg = CreateImage(root, "SpawnInvulnBanner", assets.BarTac, new Color(0.020f, 0.045f, 0.080f, 0.90f), sliced: true);
            SetAnchorPosSize(spawnInvulnBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(316f, 34f));
            CanvasGroup spawnInvulnGroup = spawnInvulnBg.gameObject.AddComponent<CanvasGroup>();
            spawnInvulnGroup.alpha = 0f;
            spawnInvulnGroup.blocksRaycasts = false;
            spawnInvulnGroup.interactable = false;

            UnityEngine.UI.Image spawnInvulnAccent = CreateImage(spawnInvulnBg.transform, "TopCyanAccent", null, TacOpsPalette.FriendlyCyan, sliced: false);
            spawnInvulnAccent.rectTransform.anchorMin = new Vector2(0f, 1f);
            spawnInvulnAccent.rectTransform.anchorMax = new Vector2(1f, 1f);
            spawnInvulnAccent.rectTransform.pivot = new Vector2(0.5f, 1f);
            spawnInvulnAccent.rectTransform.anchoredPosition = Vector2.zero;
            spawnInvulnAccent.rectTransform.sizeDelta = new Vector2(0f, 2.5f);

            UnityEngine.UI.Image spawnShieldPip = CreateImage(spawnInvulnBg.transform, "ShieldPip", null, TacOpsPalette.FriendlyCyan, sliced: false);
            SetAnchorPosSize(spawnShieldPip.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(9f, 9f));
            spawnShieldPip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            TextMeshProUGUI spawnInvulnText = CreateTmp(
                spawnInvulnBg.transform, "SpawnInvulnText", assets,
                TacOpsLoc.Format(LocKey.HudSpawnInvulnFormat, TacOpsMatchSettings.DefaultPlayerSpawnInvulnSeconds),
                16.5f, new Color(0.94f, 0.99f, 1.00f, 1f), TextAlignmentOptions.Center, 1.0f, autoSize: true, minFontScale: 0.80f);
            spawnInvulnText.fontStyle = FontStyles.Bold;
            AddHudShadow(spawnInvulnText, 1.2f, -1.2f, 0.95f);
            StretchFull(spawnInvulnText.rectTransform, left: 32f, bottom: 0f, right: 12f, top: 0f);

            // --- F. Wave Notification Banner (sleek soft-gradient, hidden unless announcing) ---
            RectTransform bannerRoot = CreateRect(root, "WaveNotificationBanner");
            SetAnchorPosSize(bannerRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -108f), new Vector2(620f, 56f));
            CanvasGroup bannerGroup = bannerRoot.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;

            UnityEngine.UI.Image bannerBg = CreateImage(bannerRoot, "BannerBg", null, new Color(0.035f, 0.052f, 0.078f, 0.62f), sliced: false);
            StretchFull(bannerBg.rectTransform);

            UnityEngine.UI.Image bannerLeft = CreateImage(bannerRoot, "LeftAccent", null, TacOpsPalette.AccentAmber, sliced: false);
            SetAnchorPosSize(bannerLeft.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(44f, 0f), new Vector2(2.5f, 30f));

            UnityEngine.UI.Image bannerRight = CreateImage(bannerRoot, "RightAccent", null, TacOpsPalette.AccentAmber, sliced: false);
            SetAnchorPosSize(bannerRight.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-44f, 0f), new Vector2(2.5f, 30f));

            TextMeshProUGUI bannerTitle = CreateTmp(
                bannerRoot, "BannerTitle", assets,
                TacOpsLoc.Get(LocKey.WaveStart1, GameLanguage.ZhCn),
                21f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 1.8f, autoSize: true, minFontScale: 0.74f);
            bannerTitle.fontStyle = FontStyles.Bold;
            AddHudShadow(bannerTitle, 1.3f, -1.3f, 0.90f);
            SetAnchorPosSize(bannerTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 9f), new Vector2(520f, 28f));

            TextMeshProUGUI bannerSub = CreateTmp(
                bannerRoot, "BannerSubtitle", assets,
                TacOpsLoc.Get(LocKey.BannerSubDefault, GameLanguage.ZhCn),
                12.5f, new Color(0.78f, 0.84f, 0.91f, 0.95f), TextAlignmentOptions.Center, 2.2f);
            AddHudShadow(bannerSub, 1.0f, -1.0f, 0.86f);
            SetAnchorPosSize(bannerSub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -14f), new Vector2(520f, 18f));

            // --- G. Bottom-Left Refined Tactical Radar + Compact Frameless Vitals ---
            RectTransform bottomLeft = CreateRect(root, "BottomLeftRadarAndHealth");
            SetAnchorPosSize(bottomLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 24f), new Vector2(226f, 248f));
            CanvasGroup bottomLeftGroup = bottomLeft.gameObject.AddComponent<CanvasGroup>();
            bottomLeftGroup.blocksRaycasts = false;
            bottomLeftGroup.interactable = false;

            RectTransform radarRoot = CreateRect(bottomLeft, "TacticalRadar");
            SetAnchorPosSize(radarRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, 0f), new Vector2(164f, 164f));

            UnityEngine.UI.Image radarRing = CreateImage(radarRoot, "RadarRing", assets.RadarRing, new Color(0.92f, 0.96f, 1.0f, 0.72f));
            StretchFull(radarRing.rectTransform);

            UnityEngine.UI.Image radarSweep = CreateImage(radarRoot, "RadarSweep", assets.RadarSweep,
                new Color(TacOpsPalette.FriendlyCyan.r, TacOpsPalette.FriendlyCyan.g, TacOpsPalette.FriendlyCyan.b, 0.20f));
            StretchFull(radarSweep.rectTransform, 5f, 5f, 5f, 5f);

            RectTransform radarBlipsContainer = CreateRect(radarRoot, "RadarBlips");
            StretchFull(radarBlipsContainer);
            UnityEngine.UI.Image[] radarBlips = new UnityEngine.UI.Image[24];
            for (int i = 0; i < radarBlips.Length; i++)
            {
                UnityEngine.UI.Image blip = CreateImage(radarBlipsContainer, $"RadarBlip_{i}", assets.BlipDot, TacOpsPalette.ThreatCrimson);
                SetAnchorPosSize(blip.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(11.5f, 11.5f));
                blip.gameObject.SetActive(false);
                radarBlips[i] = blip;
            }

            UnityEngine.UI.Image radarCone = CreateImage(radarRoot, "PlayerViewCone", assets.BlipCone,
                new Color(TacOpsPalette.FriendlyCyan.r, TacOpsPalette.FriendlyCyan.g, TacOpsPalette.FriendlyCyan.b, 0.28f));
            SetAnchorPosSize(radarCone.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(90f, 90f));

            UnityEngine.UI.Image radarPlayer = CreateImage(radarRoot, "PlayerChevron", assets.BlipTriangle, TacOpsPalette.FriendlyCyan);
            SetAnchorPosSize(radarPlayer.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(15f, 15f));

            UnityEngine.UI.Image northPipBg = CreateImage(radarRoot, "NorthPip", null, new Color(0.035f, 0.052f, 0.078f, 0.44f), sliced: false);
            SetAnchorPosSize(northPipBg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 80f), new Vector2(20f, 18f));
            TextMeshProUGUI northTxt = CreateLocTmp(
                northPipBg.transform, "NorthLabel", assets, hudBindings, LocKey.CompassN,
                11.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, zhCharSpacing: 0f, enCharSpacing: 0f);
            northTxt.fontStyle = FontStyles.Bold;
            AddHudShadow(northTxt, 0.9f, -0.9f, 0.90f);
            StretchFull(northTxt.rectTransform);

            // Compact Frameless Vitals Block (40% shorter than legacy 124px box; side-by-side slim armor bars)
            UnityEngine.UI.Image healthCard = CreateImage(bottomLeft, "HealthStripCard", null, HudGlassCard, sliced: false);
            SetAnchorPosSize(healthCard.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), Vector2.zero, new Vector2(226f, 74f));

            UnityEngine.UI.Image healthLeftHairline = CreateImage(healthCard.transform, "LeftAccent", null, HudHairlineSubtle, sliced: false);
            healthLeftHairline.rectTransform.anchorMin = new Vector2(0f, 0.08f);
            healthLeftHairline.rectTransform.anchorMax = new Vector2(0f, 0.92f);
            healthLeftHairline.rectTransform.pivot = new Vector2(0f, 0.5f);
            healthLeftHairline.rectTransform.anchoredPosition = Vector2.zero;
            healthLeftHairline.rectTransform.sizeDelta = new Vector2(2f, 0f);

            TextMeshProUGUI hpValue = CreateTmp(healthCard.transform, "HealthValue", assets, "100", 28f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 0.5f);
            hpValue.fontStyle = FontStyles.Bold;
            AddHudShadow(hpValue, 1.3f, -1.3f, 0.92f);
            SetAnchorPosSize(hpValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(11f, -3f), new Vector2(56f, 30f));

            TextMeshProUGUI hpCap = CreateLocTmp(
                healthCard.transform, "HpCaption", assets, hudBindings, LocKey.HudHpCaption,
                11f, new Color(0.76f, 0.83f, 0.90f, 0.65f), TextAlignmentOptions.MidlineLeft, zhCharSpacing: 0.8f, enCharSpacing: 2.0f);
            hpCap.fontStyle = FontStyles.Bold;
            AddHudShadow(hpCap, 0.9f, -0.9f, 0.82f);
            SetAnchorPosSize(hpCap.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(67f, -12f), new Vector2(36f, 18f));

            // Stance readout defaults empty (shown only during active Slide/Sprint/Crouch/ADS/Critical states)
            TextMeshProUGUI stanceText = CreateTmp(
                healthCard.transform, "StanceStatus", assets,
                string.Empty,
                11.5f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.MidlineRight, 1.0f, autoSize: true, minFontScale: 0.78f);
            stanceText.fontStyle = FontStyles.Bold;
            AddHudShadow(stanceText, 1.0f, -1.0f, 0.88f);
            SetAnchorPosSize(stanceText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(92f, 20f));

            UnityEngine.UI.Image hpTrack = CreateImage(healthCard.transform, "HealthBarTrack", null, HudTrackSoft, sliced: false);
            SetAnchorPosSize(hpTrack.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -35f), new Vector2(204f, 5.5f));
            UnityEngine.UI.Image hpFill = CreateImage(hpTrack.transform, "HealthBarFill", null, TacOpsPalette.FriendlyCyan, sliced: false);
            StretchFull(hpFill.rectTransform);

            // Side-by-side slim Armor bars: Left = Body Armor (steel-blue), Right = Helmet Armor (amber-cyan)
            Color bodyArmorCol = new Color(0.282f, 0.620f, 0.961f, 1f);
            UnityEngine.UI.Image bodyArmorPip = CreateImage(healthCard.transform, "BodyArmorIcon", null, bodyArmorCol, sliced: false);
            SetAnchorPosSize(bodyArmorPip.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -50.5f), new Vector2(6f, 6f));
            bodyArmorPip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            TextMeshProUGUI bodyArmorCap = CreateLocTmp(
                healthCard.transform, "BodyArmorCaption", assets, hudBindings, LocKey.HudBodyArmorCaption,
                10.5f, new Color(0.76f, 0.83f, 0.90f, 0.72f), TextAlignmentOptions.MidlineLeft, zhCharSpacing: 0.4f, enCharSpacing: 1.0f, autoSize: true, minFontScale: 0.74f);
            AddHudShadow(bodyArmorCap, 0.9f, -0.9f, 0.84f);
            SetAnchorPosSize(bodyArmorCap.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -45f), new Vector2(46f, 15f));

            TextMeshProUGUI bodyArmorValue = CreateTmp(healthCard.transform, "BodyArmorValue", assets, "0", 11.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineRight, 0.4f);
            bodyArmorValue.fontStyle = FontStyles.Bold;
            AddHudShadow(bodyArmorValue, 0.9f, -0.9f, 0.86f);
            SetAnchorPosSize(bodyArmorValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(70f, -45f), new Vector2(37f, 15f));

            UnityEngine.UI.Image bodyArmorTrack = CreateImage(healthCard.transform, "BodyArmorTrack", null, HudTrackSoft, sliced: false);
            SetAnchorPosSize(bodyArmorTrack.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(11f, -62f), new Vector2(96f, 3.5f));
            UnityEngine.UI.Image bodyArmorFill = CreateImage(bodyArmorTrack.transform, "BodyArmorFill", null, bodyArmorCol, sliced: false);
            StretchFull(bodyArmorFill.rectTransform);
            bodyArmorFill.rectTransform.anchorMax = new Vector2(0f, 1f);

            Color helmetBarCol = new Color(0.200f, 0.855f, 0.785f, 1f);
            Color helmetIconCol = new Color(0.980f, 0.780f, 0.260f, 1f);
            UnityEngine.UI.Image helmetArmorIcon = CreateImage(healthCard.transform, "HelmetArmorIcon", assets.IconHeadshot != null ? assets.IconHeadshot : assets.BarTac, helmetIconCol, preserveAspect: true);
            SetAnchorPosSize(helmetArmorIcon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(119f, -47.5f), new Vector2(10.5f, 10.5f));

            TextMeshProUGUI helmetArmorCap = CreateLocTmp(
                healthCard.transform, "HelmetArmorCaption", assets, hudBindings, LocKey.HudHelmetArmorCaption,
                10.5f, new Color(0.76f, 0.83f, 0.90f, 0.72f), TextAlignmentOptions.MidlineLeft, zhCharSpacing: 0.4f, enCharSpacing: 1.0f, autoSize: true, minFontScale: 0.74f);
            AddHudShadow(helmetArmorCap, 0.9f, -0.9f, 0.84f);
            SetAnchorPosSize(helmetArmorCap.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(132f, -45f), new Vector2(46f, 15f));

            TextMeshProUGUI helmetArmorValue = CreateTmp(healthCard.transform, "HelmetArmorValue", assets, "0", 11.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineRight, 0.4f);
            helmetArmorValue.fontStyle = FontStyles.Bold;
            AddHudShadow(helmetArmorValue, 0.9f, -0.9f, 0.86f);
            SetAnchorPosSize(helmetArmorValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(178f, -45f), new Vector2(37f, 15f));

            UnityEngine.UI.Image helmetArmorTrack = CreateImage(healthCard.transform, "HelmetArmorTrack", null, HudTrackSoft, sliced: false);
            SetAnchorPosSize(helmetArmorTrack.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(119f, -62f), new Vector2(96f, 3.5f));
            UnityEngine.UI.Image helmetArmorFill = CreateImage(helmetArmorTrack.transform, "HelmetArmorFill", null, helmetBarCol, sliced: false);
            StretchFull(helmetArmorFill.rectTransform);
            helmetArmorFill.rectTransform.anchorMax = new Vector2(0f, 1f);

            // --- H. Bottom-Right Frameless Weapon / Ammo Block + Minimalist 3-Slot Loadout Strip ---
            RectTransform bottomRight = CreateRect(root, "BottomRightWeaponCard");
            SetAnchorPosSize(bottomRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-28f, 26f), new Vector2(396f, 186f));
            CanvasGroup bottomRightGroup = bottomRight.gameObject.AddComponent<CanvasGroup>();
            bottomRightGroup.blocksRaycasts = false;
            bottomRightGroup.interactable = false;

            // Sleek borderless Low-Ammo / Reloading Strip (sits cleanly above the 3-slot loadout strip)
            UnityEngine.UI.Image reloadWarnBg = CreateImage(bottomRight, "ReloadWarningPill", null,
                new Color(0.035f, 0.052f, 0.078f, 0.56f), sliced: false);
            SetAnchorPosSize(reloadWarnBg.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0f, 140f), new Vector2(236f, 24f));
            CanvasGroup reloadWarnGroup = reloadWarnBg.gameObject.AddComponent<CanvasGroup>();
            reloadWarnGroup.alpha = 0f;
            reloadWarnGroup.blocksRaycasts = false;
            TextMeshProUGUI reloadWarnText = CreateTmp(
                reloadWarnBg.transform, "ReloadWarningText", assets,
                TacOpsLoc.Get(LocKey.ReloadPrompt, GameLanguage.ZhCn),
                13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 1.4f, autoSize: true, minFontScale: 0.76f);
            reloadWarnText.fontStyle = FontStyles.Bold;
            AddHudShadow(reloadWarnText, 1.1f, -1.1f, 0.90f);
            StretchFull(reloadWarnText.rectTransform, 10f, 1f, 12f, 1f);

            // Compact Frameless Right-to-Left Gradient Weapon Card (392x102)
            UnityEngine.UI.Image weaponCardBg = CreateImage(bottomRight, "WeaponCard", null, HudGlassCard, sliced: false);
            SetAnchorPosSize(weaponCardBg.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(392f, 102f));

            UnityEngine.UI.Image weaponRightHairline = CreateImage(weaponCardBg.transform, "RightAccent", null, new Color(0.84f, 0.91f, 0.98f, 0.24f), sliced: false);
            weaponRightHairline.rectTransform.anchorMin = new Vector2(1f, 0.08f);
            weaponRightHairline.rectTransform.anchorMax = new Vector2(1f, 0.92f);
            weaponRightHairline.rectTransform.pivot = new Vector2(1f, 0.5f);
            weaponRightHairline.rectTransform.anchoredPosition = Vector2.zero;
            weaponRightHairline.rectTransform.sizeDelta = new Vector2(2f, 0f);

            TextMeshProUGUI weaponNameText = CreateTmp(
                weaponCardBg.transform, "WeaponName", assets,
                TacOpsLoc.Get(LocKey.WeaponM1911Name, GameLanguage.ZhCn),
                14.0f, new Color(0.92f, 0.95f, 0.98f, 0.94f), TextAlignmentOptions.MidlineLeft, 0.9f, autoSize: true, minFontScale: 0.70f);
            weaponNameText.fontStyle = FontStyles.Bold;
            AddHudShadow(weaponNameText, 1.1f, -1.1f, 0.88f);
            SetAnchorPosSize(weaponNameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -7f), new Vector2(138f, 22f));

            // Frameless inline Tactical Laser readout (zero opaque pill box; glides left when Tac-Stance badge appears)
            UnityEngine.UI.Image laserPillBg = CreateImage(
                weaponCardBg.transform, "LaserStatusPill", null,
                new Color(0f, 0f, 0f, 0f), sliced: false);
            SetAnchorPosSize(laserPillBg.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-80f, -7f), new Vector2(68f, 20f));

            UnityEngine.UI.Image laserDot = CreateImage(laserPillBg.transform, "LaserDot", assets.BlipDot, new Color(0.42f, 0.49f, 0.58f, 0.20f));
            SetAnchorPosSize(laserDot.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(5f, 0f), new Vector2(6f, 6f));

            TextMeshProUGUI laserStatusText = CreateTmp(
                laserPillBg.transform, "LaserStatusText", assets,
                TacOpsLoc.Get(LocKey.LaserStatusNone, GameLanguage.ZhCn),
                11.0f, new Color(0.48f, 0.55f, 0.64f, 0.46f),
                TextAlignmentOptions.MidlineLeft, 0.4f, autoSize: true, minFontScale: 0.72f);
            laserStatusText.fontStyle = FontStyles.Bold;
            AddHudShadow(laserStatusText, 0.95f, -0.95f, 0.88f);
            StretchFull(laserStatusText.rectTransform, left: 15f, bottom: 0f, right: 2f, top: 0f);

            // Frameless inline Fire Mode readout (zero opaque pill box)
            UnityEngine.UI.Image fireModePill = CreateImage(weaponCardBg.transform, "FireModePill", null, new Color(0f, 0f, 0f, 0f), sliced: false);
            SetAnchorPosSize(fireModePill.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -7f), new Vector2(64f, 20f));
            TextMeshProUGUI fireModeText = CreateTmp(
                fireModePill.transform, "FireModeText", assets,
                TacOpsLoc.Get(LocKey.FireModeAuto, GameLanguage.ZhCn),
                11.0f, new Color(0.96f, 0.77f, 0.33f, 0.88f), TextAlignmentOptions.MidlineRight, 0.6f, autoSize: true, minFontScale: 0.72f);
            fireModeText.fontStyle = FontStyles.Bold;
            AddHudShadow(fireModeText, 0.95f, -0.95f, 0.88f);
            StretchFull(fireModeText.rectTransform, 2f, 0f, 2f, 0f);

            UnityEngine.UI.Image weaponSilhouette = CreateImage(weaponCardBg.transform, "WeaponSilhouette", assets.WeaponM4A1,
                new Color(0.92f, 0.95f, 0.99f, 0.78f), preserveAspect: true);
            SetAnchorPosSize(weaponSilhouette.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, -10f), new Vector2(132f, 46f));

            TextMeshProUGUI magAmmoText = CreateTmp(weaponCardBg.transform, "MagAmmo", assets, "30", 56f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineRight, 0.6f);
            magAmmoText.fontStyle = FontStyles.Bold;
            AddHudShadow(magAmmoText, 1.5f, -1.5f, 0.92f);
            SetAnchorPosSize(magAmmoText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-100f, -5f), new Vector2(98f, 56f));

            TextMeshProUGUI reserveAmmoText = CreateTmp(weaponCardBg.transform, "ReserveAmmo", assets, "/ 120", 20f, new Color(0.72f, 0.78f, 0.85f, 0.92f), TextAlignmentOptions.MidlineLeft, 0.6f);
            reserveAmmoText.fontStyle = FontStyles.Bold;
            AddHudShadow(reserveAmmoText, 1.1f, -1.1f, 0.88f);
            SetAnchorPosSize(reserveAmmoText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14f, 5f), new Vector2(76f, 26f));

            UnityEngine.UI.Image ammoIcon = CreateImage(weaponCardBg.transform, "AmmoIcon", assets.IconAmmo, new Color(0.76f, 0.82f, 0.89f, 0.48f), preserveAspect: true);
            SetAnchorPosSize(ammoIcon.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-74f, -20f), new Vector2(14f, 14f));

            UnityEngine.UI.Image fragIcon = CreateImage(weaponCardBg.transform, "FragIcon", assets.IconFrag, new Color(TacOpsPalette.AccentAmber.r, TacOpsPalette.AccentAmber.g, TacOpsPalette.AccentAmber.b, 0.90f), preserveAspect: true);
            SetAnchorPosSize(fragIcon.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-48f, -20f), new Vector2(16f, 16f));

            TextMeshProUGUI fragCountText = CreateTmp(weaponCardBg.transform, "FragCount", assets, "\u00D72", 15.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 0.4f);
            fragCountText.fontStyle = FontStyles.Bold;
            AddHudShadow(fragCountText, 1.0f, -1.0f, 0.88f);
            SetAnchorPosSize(fragCountText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14f, -20f), new Vector2(30f, 20f));

            // Slim reload progress bar along card bottom (hidden unless reloading)
            UnityEngine.UI.Image reloadTrack = CreateImage(weaponCardBg.transform, "ReloadProgressBar", null, HudTrackSoft, sliced: false);
            SetAnchorPosSize(reloadTrack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 5f), new Vector2(340f, 3.5f));
            UnityEngine.UI.Image reloadFill = CreateImage(reloadTrack.transform, "ReloadFill", null, TacOpsPalette.AccentAmber, sliced: false);
            StretchFull(reloadFill.rectTransform);
            reloadTrack.gameObject.SetActive(false);

            // Clean legible bottom hotkey hint strip (14.5pt at 720p+)
            TextMeshProUGUI keyHintText = CreateLocTmp(
                weaponCardBg.transform, "SlotKeyHints", assets, hudBindings, LocKey.HudSlotKeyHints,
                14.5f, new Color(0.90f, 0.94f, 0.98f, 0.94f),
                TextAlignmentOptions.MidlineRight, zhCharSpacing: 0.25f, enCharSpacing: 0.45f, autoSize: true, minFontScale: 0.88f);
            AddHudShadow(keyHintText, 1.0f, -1.0f, 0.90f);
            SetAnchorPosSize(keyHintText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-2f, -4f), new Vector2(700f, 26f));
            CanvasGroup keyHintGroup = keyHintText.gameObject.AddComponent<CanvasGroup>();
            keyHintGroup.alpha = 1f;
            keyHintGroup.blocksRaycasts = false;
            keyHintGroup.interactable = false;

            // Phase 19 / v15: Minimalist 3-Slot Strip, inline Tac-Stance badge, Weapon Pickup Prompt & Combat Toast
            EnsurePhase19HudElements(
                root, bottomRight, weaponCardBg.rectTransform, assets, hudBindings,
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

            // --- I. Top-Right Compact Kill Feed (max 4 slim rows — keeps right horizon & SR-7 turret clear) ---
            RectTransform killFeedRoot = CreateRect(root, "KillFeedStack");
            SetAnchorPosSize(killFeedRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-26f, -18f), new Vector2(310f, 108f));
            UnityEngine.UI.VerticalLayoutGroup kfLayout = killFeedRoot.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            kfLayout.spacing = 3f;
            kfLayout.childAlignment = TextAnchor.UpperRight;
            kfLayout.childControlWidth = true;
            kfLayout.childControlHeight = false;
            kfLayout.childForceExpandWidth = true;
            kfLayout.childForceExpandHeight = false;

            TacOpsHudController.KillFeedSlot[] kfSlots = new TacOpsHudController.KillFeedSlot[4];
            for (int i = 0; i < kfSlots.Length; i++)
            {
                RectTransform slotRoot = CreateRect(killFeedRoot, $"KillFeedEntry_{i}");
                slotRoot.sizeDelta = new Vector2(310f, 24f);
                UnityEngine.UI.LayoutElement le = slotRoot.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                le.preferredHeight = 24f;
                le.minHeight = 24f;
                CanvasGroup slotCg = slotRoot.gameObject.AddComponent<CanvasGroup>();
                slotCg.alpha = 0f;
                slotCg.blocksRaycasts = false;

                UnityEngine.UI.Image contentBg = CreateImage(slotRoot, "Content", null, HudGlassKillFeed, sliced: false);
                StretchFull(contentBg.rectTransform);

                UnityEngine.UI.Image accent = CreateImage(contentBg.transform, "Accent", null, TacOpsPalette.ThreatCrimson, sliced: false);
                accent.rectTransform.anchorMin = new Vector2(1f, 0.14f);
                accent.rectTransform.anchorMax = new Vector2(1f, 0.86f);
                accent.rectTransform.pivot = new Vector2(1f, 0.5f);
                accent.rectTransform.anchoredPosition = new Vector2(-1f, 0f);
                accent.rectTransform.sizeDelta = new Vector2(2f, 0f);

                UnityEngine.UI.Image hsIcon = CreateImage(contentBg.transform, "HeadshotIcon", assets.IconHeadshot, TacOpsPalette.AccentAmber, preserveAspect: true);
                SetAnchorPosSize(hsIcon.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-56f, 0f), new Vector2(14f, 14f));
                hsIcon.gameObject.SetActive(false);

                TextMeshProUGUI reasonTxt = CreateTmp(
                    contentBg.transform, "Reason", assets,
                    TacOpsLoc.Get(LocKey.ScoreHeadshotBonus, GameLanguage.ZhCn),
                    13f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineRight, 0.6f, autoSize: true, minFontScale: 0.76f);
                reasonTxt.fontStyle = FontStyles.Bold;
                AddHudShadow(reasonTxt, 1.0f, -1.0f, 0.90f);
                StretchFull(reasonTxt.rectTransform, left: 16f, bottom: 1f, right: 58f, top: 1f);

                TextMeshProUGUI ptsTxt = CreateTmp(contentBg.transform, "Points", assets, "+100", 13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 0.4f);
                ptsTxt.fontStyle = FontStyles.Bold;
                AddHudShadow(ptsTxt, 1.0f, -1.0f, 0.90f);
                StretchFull(ptsTxt.rectTransform, left: 248f, bottom: 1f, right: 10f, top: 1f);

                slotRoot.gameObject.SetActive(false);

                kfSlots[i] = new TacOpsHudController.KillFeedSlot
                {
                    Root = slotRoot,
                    ContentRect = contentBg.rectTransform,
                    CanvasGroup = slotCg,
                    AccentBar = accent,
                    HeadshotIcon = hsIcon,
                    ReasonText = reasonTxt,
                    PointsText = ptsTxt
                };
            }

            // --- J. Center-Bottom Sleek Translucent Interaction Prompt (hidden unless near interactable) ---
            RectTransform interactRoot = CreateRect(root, "InteractionPrompt");
            SetAnchorPosSize(interactRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 118f), new Vector2(390f, 34f));
            CanvasGroup interactGroup = interactRoot.gameObject.AddComponent<CanvasGroup>();
            interactGroup.alpha = 0f;
            interactGroup.blocksRaycasts = false;

            UnityEngine.UI.Image interactBg = CreateImage(interactRoot, "PromptBg", null, HudGlassCard, sliced: false);
            StretchFull(interactBg.rectTransform);

            UnityEngine.UI.Image interactAccent = CreateImage(interactRoot, "PromptAccent", null, new Color(TacOpsPalette.FriendlyCyan.r, TacOpsPalette.FriendlyCyan.g, TacOpsPalette.FriendlyCyan.b, 0.72f), sliced: false);
            SetAnchorPosSize(interactAccent.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(128f, 1.5f));

            TextMeshProUGUI interactTxt = CreateTmp(
                interactRoot, "PromptText", assets,
                TacOpsLoc.Get(LocKey.ResupplyPromptReady, GameLanguage.ZhCn),
                15.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 1.2f, autoSize: true, minFontScale: 0.78f);
            interactTxt.fontStyle = FontStyles.Bold;
            AddHudShadow(interactTxt, 1.1f, -1.1f, 0.90f);
            StretchFull(interactTxt.rectTransform, left: 18f, bottom: 2f, right: 18f, top: 1f);

            // --- K. Phase 11A Cinematic AAA Death Screen Overlay (Arterial Blood Edge Vignette + Full-Width Dark Band) ---
            // Keep procedural sprites null in Edit-Mode scene serialization; TacOpsHudController.Awake assigns the 256x256
            // arterial blood vignette & horizontal gradient sprites cleanly at runtime.
            UnityEngine.UI.Image deathBloodVignette = CreateImage(
                root, "DeathBloodVignette", null,
                new Color(1f, 1f, 1f, 0f),
                sliced: false, raycastTarget: false);
            StretchFull(deathBloodVignette.rectTransform);

            RectTransform respawnRoot = CreateRect(root, "PlayerRespawnOverlay");
            respawnRoot.anchorMin = new Vector2(0f, 0.5f);
            respawnRoot.anchorMax = new Vector2(1f, 0.5f);
            respawnRoot.pivot = new Vector2(0.5f, 0.5f);
            respawnRoot.anchoredPosition = new Vector2(0f, 78f);
            respawnRoot.sizeDelta = new Vector2(0f, 178f);
            CanvasGroup respawnOverlayGroup = respawnRoot.gameObject.AddComponent<CanvasGroup>();
            respawnOverlayGroup.alpha = 0f;
            respawnOverlayGroup.blocksRaycasts = false;
            respawnOverlayGroup.interactable = false;

            UnityEngine.UI.Image deathBandBg = CreateImage(respawnRoot, "DeathBandGradientBg", null, Color.white, sliced: false, raycastTarget: false);
            StretchFull(deathBandBg.rectTransform);

            // Subtle crimson hairline top & bottom borders with centered crimson glow accent
            UnityEngine.UI.Image topHairline = CreateImage(respawnRoot, "TopCrimsonHairline", assets.BarTac, new Color(0.76f, 0.12f, 0.15f, 0.82f));
            topHairline.rectTransform.anchorMin = new Vector2(0f, 1f);
            topHairline.rectTransform.anchorMax = new Vector2(1f, 1f);
            topHairline.rectTransform.pivot = new Vector2(0.5f, 1f);
            topHairline.rectTransform.anchoredPosition = Vector2.zero;
            topHairline.rectTransform.sizeDelta = new Vector2(0f, 2f);
            UnityEngine.UI.Image topCore = CreateImage(topHairline.transform, "CoreGlow", assets.BarTac, new Color(0.96f, 0.24f, 0.27f, 0.95f));
            SetAnchorPosSize(topCore.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(460f, 2f));

            UnityEngine.UI.Image botHairline = CreateImage(respawnRoot, "BottomCrimsonHairline", assets.BarTac, new Color(0.76f, 0.12f, 0.15f, 0.82f));
            botHairline.rectTransform.anchorMin = new Vector2(0f, 0f);
            botHairline.rectTransform.anchorMax = new Vector2(1f, 0f);
            botHairline.rectTransform.pivot = new Vector2(0.5f, 0f);
            botHairline.rectTransform.anchoredPosition = Vector2.zero;
            botHairline.rectTransform.sizeDelta = new Vector2(0f, 2f);
            UnityEngine.UI.Image botCore = CreateImage(botHairline.transform, "CoreGlow", assets.BarTac, new Color(0.96f, 0.24f, 0.27f, 0.95f));
            SetAnchorPosSize(botCore.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(460f, 2f));

            // Flanking crimson wing ticks beside headline
            UnityEngine.UI.Image leftWing = CreateImage(respawnRoot, "HeadlineLeftWing", assets.BarTac, new Color(0.88f, 0.18f, 0.21f, 0.85f));
            SetAnchorPosSize(leftWing.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-268f, -44f), new Vector2(92f, 2f));
            UnityEngine.UI.Image rightWing = CreateImage(respawnRoot, "HeadlineRightWing", assets.BarTac, new Color(0.88f, 0.18f, 0.21f, 0.85f));
            SetAnchorPosSize(rightWing.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(268f, -44f), new Vector2(92f, 2f));

            TextMeshProUGUI deathHeadlineText = CreateLocTmp(
                respawnRoot, "DeathHeadlineText", assets, hudBindings, LocKey.HudRespawnTitle,
                54f, new Color(0.992f, 0.945f, 0.949f, 1f), TextAlignmentOptions.Center,
                zhCharSpacing: 12f, enCharSpacing: 14f);
            deathHeadlineText.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(deathHeadlineText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -44f), new Vector2(780f, 64f));
            UnityEngine.UI.Outline deathHeadOutline = deathHeadlineText.gameObject.AddComponent<UnityEngine.UI.Outline>();
            deathHeadOutline.effectColor = new Color(0.745f, 0.105f, 0.145f, 0.92f);
            deathHeadOutline.effectDistance = new Vector2(2.0f, -2.0f);
            deathHeadOutline.useGraphicAlpha = true;

            TextMeshProUGUI deathKillerText = CreateTmp(
                respawnRoot, "DeathKillerText", assets,
                string.Empty,
                23f, new Color(0.955f, 0.968f, 0.985f, 1f), TextAlignmentOptions.Center, 2.0f, autoSize: true, minFontScale: 0.70f);
            deathKillerText.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(deathKillerText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -94f), new Vector2(820f, 34f));

            UnityEngine.UI.Image respawnTrack = CreateImage(respawnRoot, "RespawnProgressTrack", assets.BarTac, TrackTint, sliced: true);
            SetAnchorPosSize(respawnTrack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(540f, 6f));
            UnityEngine.UI.Image respawnFill = CreateImage(respawnTrack.transform, "RespawnProgressFill", assets.BarTac, TacOpsPalette.ThreatCrimson, sliced: true);
            StretchFull(respawnFill.rectTransform);

            TextMeshProUGUI respawnCountdownText = CreateTmp(
                respawnRoot, "RespawnCountdownText", assets,
                TacOpsLoc.Format(LocKey.DeathRespawnStatusFormat, TacOpsMatchSettings.DefaultRespawnSeconds),
                15.5f, new Color(0.82f, 0.87f, 0.93f, 0.95f), TextAlignmentOptions.Center, 1.2f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(respawnCountdownText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(880f, 24f));

            // --- L. Phase 17 / v13 [Tab] FFA Live Scoreboard Overlay (inactive by default; wired by Wave 2 TacOpsHudController) ---
            BuildScoreboardOverlay(root, assets, hudBindings);

            // Attach & wire TacOpsHudController
            TacOpsHudController hud = hudCanvasGo.AddComponent<TacOpsHudController>();
            hud.WireReferences(
                assets,
                hudRootGroup,
                chGroup,
                chTop.rectTransform, chBottom.rectTransform, chLeft.rectTransform, chRight.rectTransform,
                chTop, chBottom, chLeft, chRight,
                chDot,
                hitmarkerImg.rectTransform, hitmarkerImg,
                hsPopImg.rectTransform, hsPopImg,
                arcSlots,
                vignetteImg,
                hpValue, hpFill.rectTransform, hpFill, stanceText,
                weaponCardBg, weaponSilhouette,
                weaponNameText, fireModeText,
                laserPillBg, laserDot, laserStatusText,
                magAmmoText, reserveAmmoText,
                reloadTrack.gameObject, reloadFill.rectTransform, fragCountText,
                reloadWarnGroup, reloadWarnText, reloadWarnBg,
                compassTrack, pxPerDeg, 224f, bearingText,
                compassBlips,
                waveBadgeText, hostilesBadgeText, scoreBadgeText, objectiveSubText,
                radarSweep.rectTransform, northPipBg.rectTransform, radarBlips,
                kfSlots,
                interactGroup, interactTxt,
                bannerGroup, bannerRoot, bannerTitle, bannerSub,
                bannerLeft, bannerRight,
                hudBindings.ToArray());

            hud.WirePhase10Hud(
                shotgunRingImg.rectTransform,
                shotgunRingImg,
                waveRow.gameObject,
                ffaTopBarBg.gameObject,
                ffaTopBarText,
                bodyArmorValue,
                bodyArmorFill.rectTransform,
                bodyArmorFill,
                helmetArmorValue,
                helmetArmorFill.rectTransform,
                helmetArmorFill,
                helmetArmorIcon,
                spawnInvulnGroup,
                spawnInvulnText,
                respawnOverlayGroup,
                respawnCountdownText,
                respawnFill.rectTransform,
                slotChips);

            hud.WirePhase11DeathHud(
                deathBloodVignette,
                deathBandBg,
                deathHeadlineText.rectTransform,
                deathHeadlineText,
                deathKillerText,
                respawnFill,
                bottomLeftGroup,
                bottomRightGroup);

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

            return hud;
        }

        // =========================================================================
        // 2. COMPLETE GAME SHELL HIERARCHY (TITLE / LOADOUT / PAUSE / SETTINGS / AAR)
        // =========================================================================

        private static TacOpsShellController BuildShellHierarchy(GameObject shellCanvasGo, TacOpsUiAssetsSO assets)
        {
            List<LocalizedTextBinding> shellBindings = new List<LocalizedTextBinding>(96);
            Transform root = shellCanvasGo.transform;

            // --- Modal Dark Scrim (only fades in for Loadout / Pause / Settings / AAR) ---
            UnityEngine.UI.Image scrimImg = CreateImage(root, "ModalScrim", assets.BarTac, new Color(0.032f, 0.047f, 0.070f, 1.0f), sliced: true, raycastTarget: true);
            StretchFull(scrimImg.rectTransform);
            CanvasGroup scrimGroup = scrimImg.gameObject.AddComponent<CanvasGroup>();
            scrimGroup.alpha = 0f;
            scrimGroup.blocksRaycasts = false;
            scrimImg.gameObject.SetActive(false);

            // --- SCREEN 1: TITLE SCREEN (Left-aligned military rail leaving 70%+ open for live daylight Killhouse orbit) ---
            RectTransform titleRoot = CreateRect(root, "TitleScreen");
            StretchFull(titleRoot);
            CanvasGroup titleCg = titleRoot.gameObject.AddComponent<CanvasGroup>();

            UnityEngine.UI.Image titleRailBg = CreateImage(titleRoot, "TitleLeftRail", assets.BarTac, DaylightTitleRailBacking, sliced: true, raycastTarget: false);
            titleRailBg.rectTransform.anchorMin = new Vector2(0f, 0f);
            titleRailBg.rectTransform.anchorMax = new Vector2(0f, 1f);
            titleRailBg.rectTransform.pivot = new Vector2(0f, 0.5f);
            titleRailBg.rectTransform.anchoredPosition = Vector2.zero;
            titleRailBg.rectTransform.sizeDelta = new Vector2(564f, 0f);

            UnityEngine.UI.Image railRightEdge = CreateImage(titleRailBg.transform, "RailAccentEdge", assets.BarTac, new Color(0.35f, 0.48f, 0.62f, 0.75f));
            railRightEdge.rectTransform.anchorMin = new Vector2(1f, 0f);
            railRightEdge.rectTransform.anchorMax = new Vector2(1f, 1f);
            railRightEdge.rectTransform.pivot = new Vector2(1f, 0.5f);
            railRightEdge.rectTransform.sizeDelta = new Vector2(2f, 0f);

            RectTransform titleContent = CreateRect(titleRailBg.transform, "TitleContent");
            StretchFull(titleContent, left: 44f, bottom: 22f, right: 40f, top: 28f);

            TextMeshProUGUI sectorTag = CreateLocTmp(
                titleContent, "SectorTag", assets, shellBindings, LocKey.TitleSectorTagBreach,
                13.5f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.0f, enCharSpacing: 3.6f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(sectorTag.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(480f, 18f));

            TextMeshProUGUI opEyebrow = CreateLocTmp(
                titleContent, "OperationEyebrow", assets, shellBindings, LocKey.TitleOperationEyebrow,
                17f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 3.0f, enCharSpacing: 7.0f);
            SetAnchorPosSize(opEyebrow.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -20f), new Vector2(480f, 22f));

            TextMeshProUGUI mainTitle = CreateLocTmp(
                titleContent, "MainTitle", assets, shellBindings, LocKey.TitleMainBreach,
                42f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.2f, enCharSpacing: 2.0f, autoSize: true, minFontScale: 0.54f);
            SetAnchorPosSize(mainTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -40f), new Vector2(480f, 62f));

            TextMeshProUGUI subtitle = CreateLocTmp(
                titleContent, "Subtitle", assets, shellBindings, LocKey.TitleSubtitleBreach,
                15f, new Color(0.75f, 0.82f, 0.89f, 1.0f), TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.2f, enCharSpacing: 3.8f, autoSize: true, minFontScale: 0.74f);
            SetAnchorPosSize(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -101f), new Vector2(480f, 20f));

            UnityEngine.UI.Image titleRule = CreateImage(titleContent, "TitleRule", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(titleRule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -123f), new Vector2(132f, 3.5f));

            // 3-Map Sector Selector (BreachHouse + HarborDepot [大型三线] featured row + Killhouse_Main classic row)
            RectTransform titleMapBlock = CreateRect(titleContent, "MapSelectorBlock");
            SetAnchorPosSize(titleMapBlock, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -130f), new Vector2(480f, 102f));

            TextMeshProUGUI titleMapHdr = CreateLocTmp(
                titleMapBlock, "MapSelectorHeader", assets, shellBindings, LocKey.MapSelectorHeader,
                13f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.0f, enCharSpacing: 4.0f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(titleMapHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(480f, 18f));

            UnityEngine.UI.Button titleMapBreachBtn = BuildMapOptionButton(
                titleMapBlock, "BtnMapBreachHouse", assets, shellBindings,
                LocKey.MapBreachHouseName, new Vector2(0f, -21f), new Vector2(236f, 38f),
                defaultHighlight: true, out TacOpsTactileButton titleMapBreachTac);
            UnityEngine.UI.Button titleMapHarborBtn = BuildMapOptionButton(
                titleMapBlock, "BtnMapHarborDepot", assets, shellBindings,
                LocKey.MapHarborDepotName, new Vector2(244f, -21f), new Vector2(236f, 38f),
                defaultHighlight: false, out TacOpsTactileButton titleMapHarborTac);
            UnityEngine.UI.Button titleMapKillhouseBtn = BuildMapOptionButton(
                titleMapBlock, "BtnMapKillhouse", assets, shellBindings,
                LocKey.MapKillhouseName, new Vector2(0f, -65f), new Vector2(480f, 35f),
                defaultHighlight: false, out TacOpsTactileButton titleMapKillhouseTac);

            // Match Config Block: Bot Count (-/+) + AI Difficulty + Kill Target + Time Limit + Weapon Mode (total 302px, zero overlap)
            RectTransform matchConfigBlock = CreateRect(titleContent, "MatchConfigBlock");
            SetAnchorPosSize(matchConfigBlock, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -242f), new Vector2(480f, 302f));

            // Row 1: Bot Count Stepper
            UnityEngine.UI.Image botRowBg = CreateImage(matchConfigBlock, "BotCountRow", assets.BarTac, RecessedTileTint, sliced: true);
            SetAnchorPosSize(botRowBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(480f, 38f));

            TextMeshProUGUI botCountLbl = CreateLocTmp(
                botRowBg.transform, "BotCountHeader", assets, shellBindings, LocKey.MatchBotCountHeader,
                14.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.6f, enCharSpacing: 2.8f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(botCountLbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(184f, 26f));

            UnityEngine.UI.Button botMinusBtn = BuildStepperButton(botRowBg.transform, "BtnBotMinus", assets, "-", new Vector2(254f, 0f), new Vector2(44f, 30f));
            TextMeshProUGUI botCountValText = CreateTmp(
                botRowBg.transform, "BotCountValue", assets,
                TacOpsLoc.Format(LocKey.MatchBotCountValueFormat, TacOpsMatchSettings.DefaultBotCount),
                17f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.4f, autoSize: true, minFontScale: 0.78f);
            botCountValText.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(botCountValText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(304f, 0f), new Vector2(114f, 28f));
            UnityEngine.UI.Button botPlusBtn = BuildStepperButton(botRowBg.transform, "BtnBotPlus", assets, "+", new Vector2(424f, 0f), new Vector2(44f, 30f));

            // Row 2: 4-Way AI Difficulty Selector (Recruit / Veteran / Elite / Master)
            TextMeshProUGUI diffHdr = CreateLocTmp(
                matchConfigBlock, "DifficultyHeader", assets, shellBindings, LocKey.MatchDifficultyHeader,
                13f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.8f, enCharSpacing: 3.6f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(diffHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -45f), new Vector2(480f, 17f));

            UnityEngine.UI.Button diffRecruitBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnDiffRecruit", assets, shellBindings,
                LocKey.DifficultyRecruit, new Vector2(0f, -64f), new Vector2(114f, 35f),
                defaultHighlight: false, out TacOpsTactileButton diffRecruitTac);
            UnityEngine.UI.Button diffVeteranBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnDiffVeteran", assets, shellBindings,
                LocKey.DifficultyVeteran, new Vector2(122f, -64f), new Vector2(114f, 35f),
                defaultHighlight: true, out TacOpsTactileButton diffVeteranTac);
            UnityEngine.UI.Button diffEliteBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnDiffElite", assets, shellBindings,
                LocKey.DifficultyElite, new Vector2(244f, -64f), new Vector2(114f, 35f),
                defaultHighlight: false, out TacOpsTactileButton diffEliteTac);
            UnityEngine.UI.Button diffMasterBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnDiffMaster", assets, shellBindings,
                LocKey.DifficultyMaster, new Vector2(366f, -64f), new Vector2(114f, 35f),
                defaultHighlight: false, out TacOpsTactileButton diffMasterTac);

            // Row 3: Compact 4-Way Kill Target Selector (15 / 25 / 50 / 无尽)
            TextMeshProUGUI killTargetHdr = CreateLocTmp(
                matchConfigBlock, "KillTargetHeader", assets, shellBindings, LocKey.MatchKillTargetHeader,
                13f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.8f, enCharSpacing: 3.6f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(killTargetHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -106f), new Vector2(480f, 17f));

            int[] killOpts = TacOpsMatchSettings.KillTargetOptions;
            UnityEngine.UI.Button[] killTargetBtns = new UnityEngine.UI.Button[killOpts.Length];
            TacOpsTactileButton[] killTargetTacs = new TacOpsTactileButton[killOpts.Length];
            for (int i = 0; i < killOpts.Length; i++)
            {
                int val = killOpts[i];
                bool isDefault = val == TacOpsMatchSettings.DefaultFfaKillTarget;
                float x = i * 122f;
                if (val <= 0)
                {
                    killTargetBtns[i] = BuildMapOptionButton(
                        matchConfigBlock, "BtnKillTarget_Endless", assets, shellBindings,
                        LocKey.MatchOptionEndless, new Vector2(x, -125f), new Vector2(114f, 35f),
                        defaultHighlight: isDefault, out killTargetTacs[i]);
                }
                else
                {
                    killTargetBtns[i] = BuildRawOptionButton(
                        matchConfigBlock, $"BtnKillTarget_{val}", assets,
                        val.ToString(), new Vector2(x, -125f), new Vector2(114f, 35f),
                        defaultHighlight: isDefault, out killTargetTacs[i]);
                }
            }

            // Row 4: Compact 4-Way Time Limit Selector (3分 / 5分 / 10分 / 无尽)
            TextMeshProUGUI timeLimitHdr = CreateLocTmp(
                matchConfigBlock, "TimeLimitHeader", assets, shellBindings, LocKey.MatchTimeLimitHeader,
                13f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.8f, enCharSpacing: 3.6f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(timeLimitHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -167f), new Vector2(480f, 17f));

            int[] timeOpts = TacOpsMatchSettings.TimeLimitOptionsSeconds;
            UnityEngine.UI.Button[] timeLimitBtns = new UnityEngine.UI.Button[timeOpts.Length];
            TacOpsTactileButton[] timeLimitTacs = new TacOpsTactileButton[timeOpts.Length];
            for (int i = 0; i < timeOpts.Length; i++)
            {
                int sec = timeOpts[i];
                bool isDefault = sec == TacOpsMatchSettings.DefaultFfaTimeLimitSeconds;
                float x = i * 122f;
                if (sec <= 0)
                {
                    timeLimitBtns[i] = BuildMapOptionButton(
                        matchConfigBlock, "BtnTimeLimit_Endless", assets, shellBindings,
                        LocKey.MatchOptionEndless, new Vector2(x, -186f), new Vector2(114f, 35f),
                        defaultHighlight: isDefault, out timeLimitTacs[i]);
                }
                else
                {
                    string lbl = TacOpsLoc.Format(LocKey.MatchMinutesOptionFormat, sec / 60);
                    timeLimitBtns[i] = BuildRawOptionButton(
                        matchConfigBlock, $"BtnTimeLimit_{sec}", assets,
                        lbl, new Vector2(x, -186f), new Vector2(114f, 35f),
                        defaultHighlight: isDefault, out timeLimitTacs[i]);
                }
            }

            // Row 5: Prominent 2-Way Weapon Mode Toggle (经济购买 vs 全军火库解锁 8枪全开)
            TextMeshProUGUI weaponModeHdr = CreateLocTmp(
                matchConfigBlock, "WeaponModeHeader", assets, shellBindings, LocKey.MatchWeaponModeHeader,
                13f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.8f, enCharSpacing: 3.6f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(weaponModeHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -229f), new Vector2(480f, 17f));

            UnityEngine.UI.Button weaponModeEconomyBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnWeaponModeEconomy", assets, shellBindings,
                LocKey.WeaponModeEconomy, new Vector2(0f, -248f), new Vector2(236f, 42f),
                defaultHighlight: true, out TacOpsTactileButton weaponModeEconomyTac);
            UnityEngine.UI.Button weaponModeFullBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnWeaponModeFullArsenal", assets, shellBindings,
                LocKey.WeaponModeFullArsenal, new Vector2(244f, -248f), new Vector2(236f, 42f),
                defaultHighlight: false, out TacOpsTactileButton weaponModeFullTac);

            // Title Navigation Buttons (ends y=-766, leaving ~106px clean gap above PersonalBestCard at y=-872 -> ZERO overlap)
            RectTransform navStack = CreateRect(titleContent, "NavButtons");
            SetAnchorPosSize(navStack, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -552f), new Vector2(480f, 214f));
            UnityEngine.UI.VerticalLayoutGroup navVlg = navStack.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            navVlg.spacing = 10f;
            navVlg.childControlWidth = false;
            navVlg.childControlHeight = false;
            navVlg.childForceExpandWidth = false;
            navVlg.childForceExpandHeight = false;

            UnityEngine.UI.Button titleDeployBtn = CreateTacticalButton(navStack, "BtnDeploy", assets, shellBindings, LocKey.BtnDeploy, new Vector2(480f, 52f), isPrimaryEmphasis: true, clickSound: SoundEventId.UiDeploy, out _);
            UnityEngine.UI.Button titleLoadoutBtn = CreateTacticalButton(navStack, "BtnLoadout", assets, shellBindings, LocKey.BtnLoadout, new Vector2(480f, 44f), isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick, out _);
            UnityEngine.UI.Button titleSettingsBtn = CreateTacticalButton(navStack, "BtnSettings", assets, shellBindings, LocKey.BtnSettings, new Vector2(480f, 44f), isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick, out _);
            UnityEngine.UI.Button titleQuitBtn = CreateTacticalButton(navStack, "BtnQuit", assets, shellBindings, LocKey.BtnQuit, new Vector2(480f, 44f), isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick, out _);

            // Personal Best Record Card pinned cleanly below buttons (per-map v2 FFA best)
            UnityEngine.UI.Image bestCard = CreateImage(titleContent, "PersonalBestCard", assets.PanelChamfer, PanelTintDefault, sliced: true);
            SetAnchorPosSize(bestCard.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 34f), new Vector2(480f, 118f));

            TextMeshProUGUI bestHdr = CreateLocTmp(
                bestCard.transform, "BestHeader", assets, shellBindings, LocKey.BestHeader,
                13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.2f, enCharSpacing: 4.5f);
            SetAnchorPosSize(bestHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -11f), new Vector2(444f, 19f));

            UnityEngine.UI.Image bestDiv = CreateImage(bestCard.transform, "Divider", assets.BarTac, DividerTint);
            SetAnchorPosSize(bestDiv.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -35f), new Vector2(444f, 1.5f));

            TextMeshProUGUI bestScoreCap = CreateLocTmp(
                bestCard.transform, "ScoreCap", assets, shellBindings, LocKey.BestScoreCap,
                13.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.5f, enCharSpacing: 3.5f);
            SetAnchorPosSize(bestScoreCap.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 50f), new Vector2(168f, 19f));
            TextMeshProUGUI bestScoreVal = CreateTmp(
                bestCard.transform, "ScoreVal", assets,
                TacOpsLoc.Get(LocKey.NoRecord, GameLanguage.ZhCn),
                23f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.2f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(bestScoreVal.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 14f), new Vector2(190f, 34f));

            TextMeshProUGUI bestGradeCap = CreateLocTmp(
                bestCard.transform, "GradeCap", assets, shellBindings, LocKey.BestGradeCap,
                13.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.Center, zhCharSpacing: 1.5f, enCharSpacing: 3.5f);
            SetAnchorPosSize(bestGradeCap.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(22f, 50f), new Vector2(96f, 19f));
            TextMeshProUGUI bestGradeVal = CreateTmp(bestCard.transform, "GradeVal", assets, "--", 29f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1f);
            SetAnchorPosSize(bestGradeVal.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(22f, 12f), new Vector2(96f, 36f));

            TextMeshProUGUI bestTimeCap = CreateLocTmp(
                bestCard.transform, "TimeCap", assets, shellBindings, LocKey.BestTimeCap,
                13.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineRight, zhCharSpacing: 1.5f, enCharSpacing: 3.5f);
            SetAnchorPosSize(bestTimeCap.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 50f), new Vector2(130f, 19f));
            TextMeshProUGUI bestTimeVal = CreateTmp(bestCard.transform, "TimeVal", assets, "--:--", 25f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineRight, 1.5f);
            SetAnchorPosSize(bestTimeVal.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 14f), new Vector2(130f, 34f));

            TextMeshProUGUI controlsLegend = CreateLocTmp(
                titleContent, "ControlsLegend", assets, shellBindings, LocKey.ControlsLegend,
                12.5f, new Color(0.75f, 0.82f, 0.89f, 0.92f), TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 0.4f, enCharSpacing: 0.6f, autoSize: true, minFontScale: 0.72f);
            SetAnchorPosSize(controlsLegend.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 4f), new Vector2(480f, 22f));

            TacOpsShellController.ScreenPanel titlePanel = new TacOpsShellController.ScreenPanel
            {
                Root = titleRoot.gameObject,
                Group = titleCg,
                SlideRect = titleRailBg.rectTransform,
                RestingPosition = Vector2.zero,
                HiddenOffset = new Vector2(-36f, 0f)
            };

            // --- SCREEN 2: LOADOUT SCREEN ---
            RectTransform loadoutRoot = CreateRect(root, "LoadoutScreen");
            StretchFull(loadoutRoot);
            CanvasGroup loadoutCg = loadoutRoot.gameObject.AddComponent<CanvasGroup>();

            UnityEngine.UI.Image loadoutCard = CreateImage(loadoutRoot, "LoadoutCard", assets.PanelChamfer, PanelTintDefault, sliced: true, raycastTarget: true);
            SetAnchorPosSize(loadoutCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060f, 724f));

            UnityEngine.UI.Image loadoutTopAccent = CreateImage(loadoutCard.transform, "TopAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(loadoutTopAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(980f, 4f));

            TextMeshProUGUI loadoutTitle = CreateLocTmp(
                loadoutCard.transform, "LoadoutTitle", assets, shellBindings, LocKey.LoadoutTitle,
                34f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 3.0f, enCharSpacing: 5.0f);
            SetAnchorPosSize(loadoutTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -20f), new Vector2(560f, 40f));

            TextMeshProUGUI loadoutSub = CreateLocTmp(
                loadoutCard.transform, "LoadoutSubtitle", assets, shellBindings, LocKey.LoadoutSubtitle,
                15f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.0f, enCharSpacing: 4.5f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(loadoutSub.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -60f), new Vector2(760f, 22f));

            TextMeshProUGUI primaryHdr = CreateLocTmp(
                loadoutCard.transform, "PrimaryHeader", assets, shellBindings, LocKey.LoadoutPrimaryHeader,
                14f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.4f, enCharSpacing: 4.5f);
            SetAnchorPosSize(primaryHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -90f), new Vector2(320f, 20f));

            // Two Primary Weapon Cards side-by-side
            UnityEngine.UI.Button m4Btn = BuildWeaponOptionCard(
                loadoutCard.transform, "Card_M4A1", assets, shellBindings, new Vector2(-248f, 82f),
                assets.WeaponM4A1, LocKey.WeaponM4A1Name, LocKey.WeaponM4A1Spec,
                0.82f, 0.72f, 0.68f, 0.78f,
                out TacOpsTactileButton m4Tactile, out GameObject m4EquippedBadge);

            UnityEngine.UI.Button mp7Btn = BuildWeaponOptionCard(
                loadoutCard.transform, "Card_MP7", assets, shellBindings, new Vector2(248f, 82f),
                assets.WeaponMP7, LocKey.WeaponMP7Name, LocKey.WeaponMP7Spec,
                0.62f, 0.94f, 0.92f, 0.74f,
                out TacOpsTactileButton mp7Tactile, out GameObject mp7EquippedBadge);

            // Standard-issue Sidearm, Breacher Shotgun [3] & Equipment summary strip
            UnityEngine.UI.Image sidearmBar = CreateImage(loadoutCard.transform, "SidearmSummary", assets.BarTac, RecessedTileTint, sliced: true);
            SetAnchorPosSize(sidearmBar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -108f), new Vector2(988f, 44f));

            UnityEngine.UI.Image m1911Mini = CreateImage(sidearmBar.transform, "M1911Mini", assets.WeaponM1911, TacOpsPalette.HudTextPrimary, preserveAspect: true);
            SetAnchorPosSize(m1911Mini.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(48f, 24f));
            TextMeshProUGUI sidearmTxt = CreateLocTmp(
                sidearmBar.transform, "SidearmLabel", assets, shellBindings, LocKey.LoadoutSidearmLabel,
                15f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.0f, enCharSpacing: 1.8f, autoSize: true, minFontScale: 0.72f);
            SetAnchorPosSize(sidearmTxt.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(72f, 0f), new Vector2(272f, 26f));

            UnityEngine.UI.Image divBreacher = CreateImage(sidearmBar.transform, "DividerBreacher", assets.BarTac, DividerTint);
            SetAnchorPosSize(divBreacher.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(352f, 0f), new Vector2(2f, 22f));

            TextMeshProUGUI breacherTxt = CreateLocTmp(
                sidearmBar.transform, "BreacherLabel", assets, shellBindings, LocKey.LoadoutBreacherLabel,
                15f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.0f, enCharSpacing: 1.8f, autoSize: true, minFontScale: 0.72f);
            SetAnchorPosSize(breacherTxt.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(366f, 0f), new Vector2(312f, 26f));

            UnityEngine.UI.Image divFrag = CreateImage(sidearmBar.transform, "DividerFrag", assets.BarTac, DividerTint);
            SetAnchorPosSize(divFrag.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(686f, 0f), new Vector2(2f, 22f));

            UnityEngine.UI.Image fragMini = CreateImage(sidearmBar.transform, "FragMini", assets.IconFrag, TacOpsPalette.AccentAmber, preserveAspect: true);
            SetAnchorPosSize(fragMini.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(700f, 0f), new Vector2(24f, 24f));
            TextMeshProUGUI fragTxt = CreateLocTmp(
                sidearmBar.transform, "FragLabel", assets, shellBindings, LocKey.LoadoutFragLabel,
                15f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.0f, enCharSpacing: 1.8f, autoSize: true, minFontScale: 0.72f);
            SetAnchorPosSize(fragTxt.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(732f, 0f), new Vector2(242f, 26f));

            // Optic Reticle Color Section
            TextMeshProUGUI reticleHdr = CreateLocTmp(
                loadoutCard.transform, "ReticleHeader", assets, shellBindings, LocKey.LoadoutReticleHeader,
                15f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.2f, enCharSpacing: 4.5f);
            SetAnchorPosSize(reticleHdr.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(36f, -152f), new Vector2(320f, 22f));

            UnityEngine.UI.Button retAmberBtn = BuildReticleSwatch(loadoutCard.transform, "Reticle_Amber", assets, shellBindings, new Vector2(-414f, -200f), LocKey.ReticleAmber, TacOpsPalette.ReticleAmber, out TacOpsTactileButton retAmberTac);
            UnityEngine.UI.Button retCrimsonBtn = BuildReticleSwatch(loadoutCard.transform, "Reticle_Crimson", assets, shellBindings, new Vector2(-246f, -200f), LocKey.ReticleCrimson, TacOpsPalette.ReticleCrimson, out TacOpsTactileButton retCrimsonTac);
            UnityEngine.UI.Button retCyanBtn = BuildReticleSwatch(loadoutCard.transform, "Reticle_Cyan", assets, shellBindings, new Vector2(-78f, -200f), LocKey.ReticleCyan, TacOpsPalette.ReticleCyan, out TacOpsTactileButton retCyanTac);
            UnityEngine.UI.Button retGreenBtn = BuildReticleSwatch(loadoutCard.transform, "Reticle_Green", assets, shellBindings, new Vector2(90f, -200f), LocKey.ReticleGreen, TacOpsPalette.ReticleGreen, out TacOpsTactileButton retGreenTac);

            // Live Reticle Preview Box
            UnityEngine.UI.Image previewBox = CreateImage(loadoutCard.transform, "ReticlePreviewBox", assets.BarTac, RecessedTileTint, sliced: true);
            SetAnchorPosSize(previewBox.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-36f, -192f), new Vector2(292f, 88f));

            RectTransform prevCenter = CreateRect(previewBox.transform, "PreviewReticleCenter");
            SetAnchorPosSize(prevCenter, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(54f, 0f), Vector2.zero);

            UnityEngine.UI.Image prevDot = CreateImage(prevCenter, "PrevDot", assets.CrosshairDot, TacOpsPalette.ReticleAmber);
            SetAnchorPosSize(prevDot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));

            UnityEngine.UI.Image[] prevProngs = new UnityEngine.UI.Image[4];
            prevProngs[0] = CreateImage(prevCenter, "PrevTop", assets.CrosshairBar, TacOpsPalette.ReticleAmber);
            SetAnchorPosSize(prevProngs[0].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 12f), new Vector2(22f, 5f));
            prevProngs[0].rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            prevProngs[1] = CreateImage(prevCenter, "PrevBottom", assets.CrosshairBar, TacOpsPalette.ReticleAmber);
            SetAnchorPosSize(prevProngs[1].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, -12f), new Vector2(22f, 5f));
            prevProngs[1].rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);

            prevProngs[2] = CreateImage(prevCenter, "PrevLeft", assets.CrosshairBar, TacOpsPalette.ReticleAmber);
            SetAnchorPosSize(prevProngs[2].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(22f, 5f));

            prevProngs[3] = CreateImage(prevCenter, "PrevRight", assets.CrosshairBar, TacOpsPalette.ReticleAmber);
            SetAnchorPosSize(prevProngs[3].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(22f, 5f));

            TextMeshProUGUI prevLabel = CreateTmp(
                previewBox.transform, "ReticleSelectedLabel", assets,
                TacOpsLoc.Format(LocKey.ActiveOpticFormat, TacOpsLoc.Get(LocKey.ReticleAmber, GameLanguage.ZhCn)),
                16f, TacOpsPalette.ReticleAmber, TextAlignmentOptions.MidlineLeft, 1.5f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(prevLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(102f, 0f), new Vector2(180f, 36f));

            // Loadout Footer Buttons
            UnityEngine.UI.Button loadoutBackBtn = CreateTacticalButton(loadoutCard.transform, "BtnLoadoutBack", assets, shellBindings, LocKey.BtnBack, new Vector2(240f, 56f), false, SoundEventId.UiClick, out _);
            SetAnchorPosSize((RectTransform)loadoutBackBtn.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(36f, 28f), new Vector2(240f, 56f));

            UnityEngine.UI.Button loadoutDeployBtn = CreateTacticalButton(loadoutCard.transform, "BtnLoadoutDeploy", assets, shellBindings, LocKey.BtnConfirmDeploy, new Vector2(340f, 56f), true, SoundEventId.UiDeploy, out _);
            SetAnchorPosSize((RectTransform)loadoutDeployBtn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-36f, 28f), new Vector2(340f, 56f));

            TacOpsShellController.ScreenPanel loadoutPanel = new TacOpsShellController.ScreenPanel
            {
                Root = loadoutRoot.gameObject,
                Group = loadoutCg,
                SlideRect = loadoutCard.rectTransform,
                RestingPosition = Vector2.zero,
                HiddenOffset = new Vector2(0f, -22f)
            };

            // --- SCREEN 3: PAUSE OVERLAY ---
            RectTransform pauseRoot = CreateRect(root, "PauseScreen");
            StretchFull(pauseRoot);
            CanvasGroup pauseCg = pauseRoot.gameObject.AddComponent<CanvasGroup>();

            UnityEngine.UI.Image pauseCard = CreateImage(pauseRoot, "PauseCard", assets.PanelChamfer, PanelTintDefault, sliced: true, raycastTarget: true);
            SetAnchorPosSize(pauseCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(544f, 648f));

            UnityEngine.UI.Image pauseAccent = CreateImage(pauseCard.transform, "TopAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(pauseAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(472f, 4f));

            TextMeshProUGUI pauseTitle = CreateLocTmp(
                pauseCard.transform, "PauseTitle", assets, shellBindings, LocKey.PauseTitle,
                34f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, zhCharSpacing: 3.5f, enCharSpacing: 5.0f);
            SetAnchorPosSize(pauseTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(480f, 38f));

            TextMeshProUGUI pauseTelemetry = CreateTmp(
                pauseCard.transform, "PauseTelemetry", assets,
                TacOpsLoc.Format(LocKey.PauseTelemetryFormat, 1, 5, 0, 0f),
                15f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 1.5f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(pauseTelemetry.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -66f), new Vector2(500f, 24f));

            // 3-Map Quick Switch on Pause Menu (BreachHouse + HarborDepot top row, Killhouse classic bottom row)
            RectTransform pauseMapBlock = CreateRect(pauseCard.transform, "PauseMapSelector");
            SetAnchorPosSize(pauseMapBlock, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -98f), new Vector2(448f, 102f));

            TextMeshProUGUI pauseMapHdr = CreateLocTmp(
                pauseMapBlock, "PauseMapHeader", assets, shellBindings, LocKey.MapSelectorHeader,
                13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center,
                zhCharSpacing: 2.0f, enCharSpacing: 4.0f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(pauseMapHdr.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(448f, 18f));

            UnityEngine.UI.Button pauseMapBreachBtn = BuildMapOptionButton(
                pauseMapBlock, "BtnPauseMapBreachHouse", assets, shellBindings,
                LocKey.MapBreachHouseName, new Vector2(0f, -21f), new Vector2(219f, 38f),
                defaultHighlight: true, out TacOpsTactileButton pauseMapBreachTac);
            UnityEngine.UI.Button pauseMapHarborBtn = BuildMapOptionButton(
                pauseMapBlock, "BtnPauseMapHarborDepot", assets, shellBindings,
                LocKey.MapHarborDepotName, new Vector2(229f, -21f), new Vector2(219f, 38f),
                defaultHighlight: false, out TacOpsTactileButton pauseMapHarborTac);
            UnityEngine.UI.Button pauseMapKillhouseBtn = BuildMapOptionButton(
                pauseMapBlock, "BtnPauseMapKillhouse", assets, shellBindings,
                LocKey.MapKillhouseName, new Vector2(0f, -65f), new Vector2(448f, 35f),
                defaultHighlight: false, out TacOpsTactileButton pauseMapKillhouseTac);

            // Live Weapon Mode Quick Toggle in Pause Menu (lets players unlock all 8 guns mid-match!)
            UnityEngine.UI.Button pauseWeaponModeBtn = BuildActionPillButton(
                pauseCard.transform, "BtnPauseWeaponMode", assets,
                TacOpsLoc.Get(LocKey.PauseToggleWeaponMode, GameLanguage.ZhCn),
                new Vector2(0.5f, 1f), new Vector2(0f, -214f), new Vector2(448f, 44f),
                out TacOpsTactileButton pauseWeaponModeTac, out TMP_Text pauseWeaponModeLabel);

            RectTransform pauseBtns = CreateRect(pauseCard.transform, "PauseButtons");
            SetAnchorPosSize(pauseBtns, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -274f), new Vector2(448f, 272f));
            UnityEngine.UI.VerticalLayoutGroup pVlg = pauseBtns.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            pVlg.spacing = 12f;
            pVlg.childControlWidth = false;
            pVlg.childControlHeight = false;

            UnityEngine.UI.Button pauseResumeBtn = CreateTacticalButton(pauseBtns, "BtnResume", assets, shellBindings, LocKey.BtnResume, new Vector2(448f, 56f), true, SoundEventId.UiClick, out _);
            UnityEngine.UI.Button pauseSettingsBtn = CreateTacticalButton(pauseBtns, "BtnPauseSettings", assets, shellBindings, LocKey.BtnSettings, new Vector2(448f, 52f), false, SoundEventId.UiClick, out _);
            UnityEngine.UI.Button pauseRedeployBtn = CreateTacticalButton(pauseBtns, "BtnPauseRedeploy", assets, shellBindings, LocKey.BtnRedeploy, new Vector2(448f, 52f), false, SoundEventId.UiDeploy, out _);
            UnityEngine.UI.Button pauseMenuBtn = CreateTacticalButton(pauseBtns, "BtnPauseMainMenu", assets, shellBindings, LocKey.BtnMainMenu, new Vector2(448f, 52f), false, SoundEventId.UiClick, out _);

            TacOpsShellController.ScreenPanel pausePanel = new TacOpsShellController.ScreenPanel
            {
                Root = pauseRoot.gameObject,
                Group = pauseCg,
                SlideRect = pauseCard.rectTransform,
                RestingPosition = Vector2.zero,
                HiddenOffset = new Vector2(0f, -20f)
            };

            // --- SCREEN 4: EXPANDED 2-COLUMN SETTINGS PANEL (17 live settings + crosshair preview inside 1220x748, zero scroll/overflow) ---
            RectTransform settingsRoot = CreateRect(root, "SettingsScreen");
            StretchFull(settingsRoot);
            CanvasGroup settingsCg = settingsRoot.gameObject.AddComponent<CanvasGroup>();

            UnityEngine.UI.Image settingsCard = CreateImage(settingsRoot, "SettingsCard", assets.PanelChamfer, PanelTintDefault, sliced: true, raycastTarget: true);
            SetAnchorPosSize(settingsCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1220f, 842f));
            AddDaylightInsetBacking(settingsCard.transform, assets, new Color(0.032f, 0.048f, 0.074f, 0.97f), inset: 4f);

            UnityEngine.UI.Image setAccent = CreateImage(settingsCard.transform, "TopAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(setAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(1144f, 4f));

            TextMeshProUGUI setTitle = CreateLocTmp(
                settingsCard.transform, "SettingsTitle", assets, shellBindings, LocKey.SettingsTitle,
                31f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.8f, enCharSpacing: 4.5f);
            SetAnchorPosSize(setTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f, -16f), new Vector2(540f, 38f));

            TextMeshProUGUI setSub = CreateLocTmp(
                settingsCard.transform, "SettingsSubtitle", assets, shellBindings, LocKey.SettingsSubtitle,
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.6f, enCharSpacing: 3.4f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(setSub.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f, -54f), new Vector2(820f, 20f));

            UnityEngine.UI.Image setHeaderDiv = CreateImage(settingsCard.transform, "SettingsHeaderDivider", assets.BarTac, DividerTint);
            SetAnchorPosSize(setHeaderDiv.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -82f), new Vector2(1144f, 1.5f));

            UnityEngine.UI.Image setColDiv = CreateImage(settingsCard.transform, "SettingsColumnDivider", assets.BarTac, DividerTint);
            SetAnchorPosSize(setColDiv.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -96f), new Vector2(1.5f, 550f));

            const float setColW = 556f;
            const float setRowH = 48f;

            // LEFT COLUMN: General & Camera (5 rows) + Input Hold/Toggle Modes (4 rows) = 550px
            RectTransform leftRowsRoot = CreateRect(settingsCard.transform, "SettingRows");
            SetAnchorPosSize(leftRowsRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f, -94f), new Vector2(setColW, 556f));
            UnityEngine.UI.VerticalLayoutGroup leftVlg = leftRowsRoot.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            leftVlg.spacing = 6f;
            leftVlg.childControlWidth = true;
            leftVlg.childControlHeight = false;
            leftVlg.childForceExpandWidth = true;
            leftVlg.childForceExpandHeight = false;

            BuildSettingsSectionHeader(leftRowsRoot, "Header_General", assets, shellBindings, LocKey.SettingsSecGeneral, TacOpsPalette.AccentAmber, topSpacer: 0f);
            UnityEngine.UI.Button langToggleBtn = BuildLanguageCycleRow(leftRowsRoot, "Row_Language", assets, shellBindings, LocKey.SettingLanguage, out TMP_Text langValText, setColW, setRowH);
            UnityEngine.UI.Slider sensSlider = BuildSliderRow(leftRowsRoot, "Row_MouseSens", assets, shellBindings, LocKey.SettingMouseSens, 0.20f, 3.00f, 1.00f, false, out TMP_Text sensVal, setColW, setRowH);
            UnityEngine.UI.Slider adsSlider = BuildSliderRow(leftRowsRoot, "Row_AdsMult", assets, shellBindings, LocKey.SettingAdsMult, 0.25f, 1.25f, 0.65f, false, out TMP_Text adsVal, setColW, setRowH);
            UnityEngine.UI.Slider fovSlider = BuildSliderRow(leftRowsRoot, "Row_Fov", assets, shellBindings, LocKey.SettingFov, 70f, 100f, 78f, true, out TMP_Text fovVal, setColW, setRowH);
            UnityEngine.UI.Toggle invertYToggle = BuildToggleRow(leftRowsRoot, "Row_InvertY", assets, shellBindings, LocKey.SettingInvertY, initialOn: false, out TMP_Text invertStateTxt, out UnityEngine.UI.Image invertCheckBg, setColW, setRowH);

            BuildSettingsSectionHeader(leftRowsRoot, "Header_Controls", assets, shellBindings, LocKey.SettingsSecControls, TacOpsPalette.FriendlyCyan, topSpacer: 6f);
            UnityEngine.UI.Toggle autoReloadToggle = BuildToggleRow(leftRowsRoot, "Row_AutoReload", assets, shellBindings, LocKey.SettingAutoReload, initialOn: true, out TMP_Text autoReloadStateTxt, out UnityEngine.UI.Image autoReloadCheckBg, setColW, setRowH);
            UnityEngine.UI.Toggle toggleAdsToggle = BuildToggleRow(leftRowsRoot, "Row_ToggleAds", assets, shellBindings, LocKey.SettingToggleAds, initialOn: false, out TMP_Text toggleAdsStateTxt, out UnityEngine.UI.Image toggleAdsCheckBg, setColW, setRowH, LocKey.InputModeToggle, LocKey.InputModeHold);
            UnityEngine.UI.Toggle toggleCrouchToggle = BuildToggleRow(leftRowsRoot, "Row_ToggleCrouch", assets, shellBindings, LocKey.SettingToggleCrouch, initialOn: false, out TMP_Text toggleCrouchStateTxt, out UnityEngine.UI.Image toggleCrouchCheckBg, setColW, setRowH, LocKey.InputModeToggle, LocKey.InputModeHold);
            UnityEngine.UI.Toggle toggleLeanToggle = BuildToggleRow(leftRowsRoot, "Row_ToggleLean", assets, shellBindings, LocKey.SettingToggleLean, initialOn: false, out TMP_Text toggleLeanStateTxt, out UnityEngine.UI.Image toggleLeanCheckBg, setColW, setRowH, LocKey.InputModeToggle, LocKey.InputModeHold);
            EnsureShortRmbTacStanceRowOnCard(settingsCard.rectTransform, assets, shellBindings, out UnityEngine.UI.Toggle shortRmbTacToggle, out TMP_Text shortRmbTacStateTxt, out UnityEngine.UI.Image shortRmbTacCheckBg);

            // RIGHT COLUMN: Reticle & Combat HUD (5 rows + live preview strip) + Audio Mix (3 rows) = 550px
            RectTransform rightRowsRoot = CreateRect(settingsCard.transform, "SettingRowsRight");
            SetAnchorPosSize(rightRowsRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-38f, -94f), new Vector2(setColW, 556f));
            UnityEngine.UI.VerticalLayoutGroup rightVlg = rightRowsRoot.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            rightVlg.spacing = 6f;
            rightVlg.childControlWidth = true;
            rightVlg.childControlHeight = false;
            rightVlg.childForceExpandWidth = true;
            rightVlg.childForceExpandHeight = false;

            BuildSettingsSectionHeader(rightRowsRoot, "Header_Reticle", assets, shellBindings, LocKey.SettingsSecReticle, TacOpsPalette.AccentAmber, topSpacer: 0f);
            BuildCrosshairStyleRow(
                rightRowsRoot, "Row_CrosshairStyle", assets, shellBindings, setColW, setRowH,
                out UnityEngine.UI.Button chClassicBtn, out TacOpsTactileButton chClassicTac,
                out UnityEngine.UI.Button chDotBtn, out TacOpsTactileButton chDotTac,
                out UnityEngine.UI.Button chCompactBtn, out TacOpsTactileButton chCompactTac);
            UnityEngine.UI.Slider chThickSlider = BuildSliderRow(rightRowsRoot, "Row_CrosshairThickness", assets, shellBindings, LocKey.SettingCrosshairThickness, 0.60f, 1.80f, 1.00f, false, out TMP_Text chThickVal, setColW, setRowH);
            UnityEngine.UI.Slider chOpacitySlider = BuildSliderRow(rightRowsRoot, "Row_CrosshairOpacity", assets, shellBindings, LocKey.SettingCrosshairOpacity, 0.25f, 1.00f, 0.90f, false, out TMP_Text chOpacityVal, setColW, setRowH);
            BuildSettingsCrosshairPreviewStrip(
                rightRowsRoot, assets, setColW, setRowH,
                out UnityEngine.UI.Image setChPrevDot, out UnityEngine.UI.Image[] setChPrevProngs, out TMP_Text setChPrevLabel);
            UnityEngine.UI.Toggle showDmgNumToggle = BuildToggleRow(rightRowsRoot, "Row_ShowDamageNumbers", assets, shellBindings, LocKey.SettingShowDamageNumbers, initialOn: true, out TMP_Text showDmgNumStateTxt, out UnityEngine.UI.Image showDmgNumCheckBg, setColW, setRowH);
            UnityEngine.UI.Toggle showRadialReloadToggle = BuildToggleRow(rightRowsRoot, "Row_ShowRadialReload", assets, shellBindings, LocKey.SettingShowRadialReload, initialOn: true, out TMP_Text showRadialReloadStateTxt, out UnityEngine.UI.Image showRadialReloadCheckBg, setColW, setRowH);

            BuildSettingsSectionHeader(rightRowsRoot, "Header_Audio", assets, shellBindings, LocKey.SettingsSecAudio, TacOpsPalette.FriendlyCyan, topSpacer: 6f);
            UnityEngine.UI.Slider masterSlider = BuildSliderRow(rightRowsRoot, "Row_MasterVol", assets, shellBindings, LocKey.SettingMasterVol, 0f, 1f, 0.85f, false, out TMP_Text masterVal, setColW, setRowH);
            UnityEngine.UI.Slider sfxSlider = BuildSliderRow(rightRowsRoot, "Row_SfxVol", assets, shellBindings, LocKey.SettingSfxVol, 0f, 1f, 0.90f, false, out TMP_Text sfxVal, setColW, setRowH);
            UnityEngine.UI.Slider musicSlider = BuildSliderRow(rightRowsRoot, "Row_MusicVol", assets, shellBindings, LocKey.SettingMusicVol, 0f, 1f, 0.65f, false, out TMP_Text musicVal, setColW, setRowH);

            EnsureGraphicsSettingsStripOnCard(
                settingsCard.rectTransform, assets, shellBindings,
                out UnityEngine.UI.Button[] qualityPresetBtns, out TacOpsTactileButton[] qualityPresetTacs,
                out UnityEngine.UI.Button[] fpsLimitBtns, out TacOpsTactileButton[] fpsLimitTacs);

            UnityEngine.UI.Button setResetBtn = CreateTacticalButton(settingsCard.transform, "BtnResetSettings", assets, shellBindings, LocKey.BtnResetDefaults, new Vector2(256f, 52f), false, SoundEventId.UiClick, out _);
            SetAnchorPosSize((RectTransform)setResetBtn.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(38f, 24f), new Vector2(256f, 52f));

            UnityEngine.UI.Button setApplyBtn = CreateTacticalButton(settingsCard.transform, "BtnApplySettings", assets, shellBindings, LocKey.BtnSaveAndBack, new Vector2(304f, 52f), true, SoundEventId.UiClick, out _);
            SetAnchorPosSize((RectTransform)setApplyBtn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-38f, 24f), new Vector2(304f, 52f));

            TacOpsShellController.ScreenPanel settingsPanel = new TacOpsShellController.ScreenPanel
            {
                Root = settingsRoot.gameObject,
                Group = settingsCg,
                SlideRect = settingsCard.rectTransform,
                RestingPosition = Vector2.zero,
                HiddenOffset = new Vector2(0f, -20f)
            };

            // --- SCREEN 5: AFTER-ACTION REPORT (VICTORY / DEFEAT) ---
            RectTransform aarRoot = CreateRect(root, "AfterActionScreen");
            StretchFull(aarRoot);
            CanvasGroup aarCg = aarRoot.gameObject.AddComponent<CanvasGroup>();

            UnityEngine.UI.Image aarCard = CreateImage(aarRoot, "AfterActionCard", assets.PanelChamfer, PanelTintDefault, sliced: true, raycastTarget: true);
            SetAnchorPosSize(aarCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(912f, 656f));

            UnityEngine.UI.Image aarTopAccent = CreateImage(aarCard.transform, "HeaderAccent", assets.BarTac, TacOpsPalette.FriendlyCyan, sliced: true);
            SetAnchorPosSize(aarTopAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(836f, 6f));

            TextMeshProUGUI aarTag = CreateTmp(
                aarCard.transform, "AarTag", assets,
                TacOpsLoc.Format(LocKey.AarTagFormat, TacOpsLoc.Get(LocKey.TitleMainBreach, GameLanguage.ZhCn)),
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, 2.2f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(aarTag.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -22f), new Vector2(660f, 20f));

            TextMeshProUGUI aarVerdict = CreateTmp(
                aarCard.transform, "AarVerdict", assets,
                TacOpsLoc.Get(LocKey.AarVerdictVictory, GameLanguage.ZhCn),
                46f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.MidlineLeft, 2.5f, autoSize: true, minFontScale: 0.74f);
            SetAnchorPosSize(aarVerdict.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -46f), new Vector2(672f, 54f));

            TextMeshProUGUI aarSub = CreateTmp(
                aarCard.transform, "AarSubtitle", assets,
                TacOpsLoc.Get(LocKey.AarSubVictory, GameLanguage.ZhCn),
                15f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, 1.8f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(aarSub.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -104f), new Vector2(672f, 22f));

            // Performance Grade Emblem (top right of AAR card)
            UnityEngine.UI.Image gradeFrame = CreateImage(aarCard.transform, "GradeEmblem", assets.PanelChamfer, RecessedTileTint, sliced: true);
            SetAnchorPosSize(gradeFrame.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -22f), new Vector2(138f, 124f));

            TextMeshProUGUI gradeCap = CreateLocTmp(
                gradeFrame.transform, "GradeCaption", assets, shellBindings, LocKey.AarGradeCaption,
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.Center, zhCharSpacing: 2.0f, enCharSpacing: 4.5f);
            SetAnchorPosSize(gradeCap.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(124f, 20f));

            TextMeshProUGUI gradeVal = CreateTmp(gradeFrame.transform, "GradeLetter", assets, "A", 70f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 0f);
            SetAnchorPosSize(gradeVal.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(120f, 78f));

            // Waves Cleared Summary Strip
            UnityEngine.UI.Image wavesStrip = CreateImage(aarCard.transform, "WavesClearedStrip", assets.BarTac, RecessedTileTint, sliced: true);
            SetAnchorPosSize(wavesStrip.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 134f), new Vector2(832f, 36f));

            UnityEngine.UI.Image wavesStripAccent = CreateImage(wavesStrip.transform, "Accent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(wavesStripAccent.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(4f, 20f));

            TextMeshProUGUI aarWaves = CreateTmp(
                wavesStrip.transform, "WavesClearedText", assets,
                TacOpsLoc.Format(LocKey.AarWavesClearedFormat, 5, 5),
                17f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.8f);
            StretchFull(aarWaves.rectTransform, left: 22f, bottom: 2f, right: 20f, top: 2f);

            // 2x3 Telemetry Stat Grid
            TMP_Text aarKills = BuildAarStatTile(aarCard.transform, "Tile_Kills", assets, shellBindings, new Vector2(-282f, 44f), LocKey.AarKillsCap, "0");
            TMP_Text aarHeadshots = BuildAarStatTile(aarCard.transform, "Tile_Headshots", assets, shellBindings, new Vector2(0f, 44f), LocKey.AarHeadshotsCap, "0 (0%)");
            TMP_Text aarAccuracy = BuildAarStatTile(aarCard.transform, "Tile_Accuracy", assets, shellBindings, new Vector2(282f, 44f), LocKey.AarAccuracyCap, "0.0%");
            TMP_Text aarStreak = BuildAarStatTile(aarCard.transform, "Tile_Streak", assets, shellBindings, new Vector2(-282f, -82f), LocKey.AarStreakCap, "\u00D70");
            TMP_Text aarTime = BuildAarStatTile(aarCard.transform, "Tile_Time", assets, shellBindings, new Vector2(0f, -82f), LocKey.AarTimeCap, "00:00");
            TMP_Text aarScore = BuildAarStatTile(aarCard.transform, "Tile_Score", assets, shellBindings, new Vector2(282f, -82f), LocKey.AarScoreCap, "0", out RectTransform scoreTileRect);

            // NEW RECORD badge inside Score tile
            UnityEngine.UI.Image newBestBg = CreateImage(scoreTileRect, "NewRecordBadge", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(newBestBg.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(100f, 22f));
            TextMeshProUGUI newBestTxt = CreateLocTmp(
                newBestBg.transform, "NewRecordLabel", assets, shellBindings, LocKey.AarNewRecord,
                13.5f, TacOpsPalette.ShadowSlate, TextAlignmentOptions.Center, zhCharSpacing: 1.4f, enCharSpacing: 1.8f, autoSize: true, minFontScale: 0.78f);
            StretchFull(newBestTxt.rectTransform, 4f, 0f, 4f, 0f);
            newBestBg.gameObject.SetActive(false);

            // AAR Footer Buttons
            UnityEngine.UI.Button aarMenuBtn = CreateTacticalButton(aarCard.transform, "BtnAarMainMenu", assets, shellBindings, LocKey.BtnMainMenu, new Vector2(268f, 58f), false, SoundEventId.UiClick, out _);
            SetAnchorPosSize((RectTransform)aarMenuBtn.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 28f), new Vector2(268f, 58f));

            UnityEngine.UI.Button aarRedeployBtn = CreateTacticalButton(aarCard.transform, "BtnAarRedeploy", assets, shellBindings, LocKey.BtnRedeployAgain, new Vector2(328f, 58f), true, SoundEventId.UiDeploy, out _);
            SetAnchorPosSize((RectTransform)aarRedeployBtn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 28f), new Vector2(328f, 58f));

            TacOpsShellController.ScreenPanel aarPanel = new TacOpsShellController.ScreenPanel
            {
                Root = aarRoot.gameObject,
                Group = aarCg,
                SlideRect = aarCard.rectTransform,
                RestingPosition = Vector2.zero,
                HiddenOffset = new Vector2(0f, -24f)
            };

            // --- SCREEN 6: INTERACTIVE 8-GUN CATEGORIZED TACTICAL ARMORY SHOP POPUP ([F] at Supply Stations) ---
            RectTransform armoryRoot = CreateRect(root, "ArmoryShopScreen");
            StretchFull(armoryRoot);
            CanvasGroup armoryCg = armoryRoot.gameObject.AddComponent<CanvasGroup>();

            // Full-screen darkened backdrop overlay (alpha 0.68) so combat HUD chips & spawn invuln banners never visually bleed behind the modal
            UnityEngine.UI.Image armoryBackdrop = CreateImage(armoryRoot, "ArmoryBackdropOverlay", assets.BarTac, ArmoryBackdropTint, sliced: true, raycastTarget: true);
            StretchFull(armoryBackdrop.rectTransform);

            UnityEngine.UI.Image armoryCard = CreateImage(armoryRoot, "ArmoryShopCard", assets.PanelChamfer, PanelTintDefault, sliced: true, raycastTarget: true);
            SetAnchorPosSize(armoryCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 784f));
            AddDaylightInsetBacking(armoryCard.transform, assets, new Color(0.028f, 0.044f, 0.068f, 0.985f), inset: 4f);

            UnityEngine.UI.Image armoryTopAccent = CreateImage(armoryCard.transform, "TopAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(armoryTopAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(1168f, 4f));

            TextMeshProUGUI armoryTitle = CreateLocTmp(
                armoryCard.transform, "ArmoryTitle", assets, shellBindings, LocKey.ArmoryTitle,
                30f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.6f, enCharSpacing: 4.2f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(armoryTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -14f), new Vector2(520f, 36f));

            TextMeshProUGUI armorySubtitle = CreateLocTmp(
                armoryCard.transform, "ArmorySubtitle", assets, shellBindings, LocKey.ArmorySubtitle,
                13.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.0f, enCharSpacing: 1.8f, autoSize: true, minFontScale: 0.74f);
            SetAnchorPosSize(armorySubtitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -52f), new Vector2(820f, 20f));

            UnityEngine.UI.Image creditsPill = CreateImage(armoryCard.transform, "CreditsPill", assets.BarTac, new Color(0.175f, 0.130f, 0.042f, 0.97f), sliced: true);
            SetAnchorPosSize(creditsPill.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -18f), new Vector2(276f, 48f));
            TextMeshProUGUI armoryCreditsText = CreateTmp(
                creditsPill.transform, "CreditsText", assets,
                TacOpsLoc.Format(LocKey.ArmoryCreditsLabelFormat, 300),
                21f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.4f, autoSize: true, minFontScale: 0.74f);
            armoryCreditsText.fontStyle = FontStyles.Bold;
            StretchFull(armoryCreditsText.rectTransform, 12f, 2f, 12f, 2f);

            UnityEngine.UI.Image armoryHeaderDiv = CreateImage(armoryCard.transform, "HeaderDivider", assets.BarTac, DividerTint);
            SetAnchorPosSize(armoryHeaderDiv.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(1168f, 1.5f));

            // LEFT COLUMN (792px wide): 7 Unlockable Weapons [2]-[8] + [P45 已配备] starter badge + silhouette + numeric stat readouts
            RectTransform weaponsCol = CreateRect(armoryCard.transform, "ArmoryWeaponsColumn");
            SetAnchorPosSize(weaponsCol, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -88f), new Vector2(792f, 604f));

            TextMeshProUGUI weaponsHdr = CreateLocTmp(
                weaponsCol, "WeaponsHeader", assets, shellBindings, LocKey.ArmoryWeaponsSection,
                14.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.6f, enCharSpacing: 2.8f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(weaponsHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(560f, 24f));

            // [P45 已配备] starter indicator pill beside the Weapons section header
            UnityEngine.UI.Image starterBadge = CreateImage(weaponsCol, "StarterWeaponBadge", assets.BarTac, new Color(0.068f, 0.215f, 0.295f, 0.96f), sliced: true);
            SetAnchorPosSize(starterBadge.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f), new Vector2(194f, 22f));
            UnityEngine.UI.Image starterIcon = CreateImage(starterBadge.transform, "StarterP45Icon", assets.WeaponM1911, new Color(TacOpsPalette.FriendlyCyan.r, TacOpsPalette.FriendlyCyan.g, TacOpsPalette.FriendlyCyan.b, 0.96f), preserveAspect: true);
            SetAnchorPosSize(starterIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(38f, 16f));
            TextMeshProUGUI starterLbl = CreateLocTmp(
                starterBadge.transform, "StarterLabel", assets, shellBindings, LocKey.ArmoryStarterBadge,
                12f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 0.8f, enCharSpacing: 1.2f, autoSize: true, minFontScale: 0.72f);
            starterLbl.fontStyle = FontStyles.Bold;
            StretchFull(starterLbl.rectTransform, left: 50f, bottom: 0f, right: 8f, top: 0f);

            RectTransform weaponsListRoot = CreateRect(weaponsCol, "WeaponsList");
            SetAnchorPosSize(weaponsListRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -28f), new Vector2(792f, 574f));
            UnityEngine.UI.VerticalLayoutGroup weaponsVlg = weaponsListRoot.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            weaponsVlg.spacing = 6f;
            weaponsVlg.childControlWidth = true;
            weaponsVlg.childControlHeight = false;
            weaponsVlg.childForceExpandWidth = true;
            weaponsVlg.childForceExpandHeight = false;

            (ArmoryItemId ItemId, WeaponId WeaponId, int SlotNum)[] weaponEntries =
            {
                (ArmoryItemId.HandCannonHc50, WeaponId.HC50, 2),
                (ArmoryItemId.SmgPdw7,        WeaponId.MP7,  3),
                (ArmoryItemId.ShotgunB12,     WeaponId.M870, 4),
                (ArmoryItemId.CarbineVx4,     WeaponId.M4A1, 5),
                (ArmoryItemId.HeavyRifleKr76, WeaponId.KR76, 6),
                (ArmoryItemId.LmgMg55,        WeaponId.MG55, 7),
                (ArmoryItemId.SniperSr7,      WeaponId.SR7,  8)
            };

            // RIGHT COLUMN (352px wide): Paid Supply/Armor ($150-$600) + subtle divider + distinct FREE Full-Arsenal Unlock
            RectTransform gearCol = CreateRect(armoryCard.transform, "ArmoryGearColumn");
            SetAnchorPosSize(gearCol, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -88f), new Vector2(352f, 604f));

            TextMeshProUGUI gearHdr = CreateLocTmp(
                gearCol, "GearHeader", assets, shellBindings, LocKey.ArmoryGearSection,
                14.5f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.6f, enCharSpacing: 2.8f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(gearHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(352f, 24f));

            RectTransform gearListRoot = CreateRect(gearCol, "GearList");
            SetAnchorPosSize(gearListRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -28f), new Vector2(352f, 446f));
            UnityEngine.UI.VerticalLayoutGroup gearVlg = gearListRoot.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            gearVlg.spacing = 6f;
            gearVlg.childControlWidth = true;
            gearVlg.childControlHeight = false;
            gearVlg.childForceExpandWidth = true;
            gearVlg.childForceExpandHeight = false;

            ArmoryItemId[] gearEntries =
            {
                ArmoryItemId.AmmoAndGrenades,
                ArmoryItemId.LaserAttachment,
                ArmoryItemId.BodyArmorLight,
                ArmoryItemId.HelmetArmor,
                ArmoryItemId.BodyArmorHeavy
            };

            TacOpsShellController.ArmoryCardSlot[] armoryCards = new TacOpsShellController.ArmoryCardSlot[weaponEntries.Length + gearEntries.Length];
            for (int i = 0; i < weaponEntries.Length; i++)
            {
                armoryCards[i] = BuildArmoryWeaponCard(
                    weaponsListRoot, assets, shellBindings,
                    weaponEntries[i].SlotNum, weaponEntries[i].ItemId, weaponEntries[i].WeaponId);
            }
            for (int i = 0; i < gearEntries.Length; i++)
            {
                armoryCards[weaponEntries.Length + i] = BuildArmoryGearCard(gearListRoot, assets, gearEntries[i], cardHeight: 84f);
            }

            // Visual separation divider & distinct emerald sandbox accent for free Full-Arsenal Unlock button
            UnityEngine.UI.Image freeUnlockDiv = CreateImage(gearCol, "FreeUnlockDivider", assets.BarTac, new Color(SandboxEmeraldAccent.r, SandboxEmeraldAccent.g, SandboxEmeraldAccent.b, 0.45f));
            SetAnchorPosSize(freeUnlockDiv.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -480f), new Vector2(352f, 2f));

            TextMeshProUGUI freeUnlockHdr = CreateLocTmp(
                gearCol, "FreeUnlockSectionHeader", assets, shellBindings, LocKey.ArmoryFreeUnlockHeader,
                12.5f, SandboxEmeraldAccent, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.6f, enCharSpacing: 2.6f, autoSize: true, minFontScale: 0.78f);
            freeUnlockHdr.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(freeUnlockHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, -488f), new Vector2(348f, 18f));

            UnityEngine.UI.Image freeUnlockFrame = CreateImage(gearCol, "FreeUnlockAccentFrame", assets.BarTac, new Color(0.10f, 0.46f, 0.34f, 0.78f), sliced: true, raycastTarget: false);
            SetAnchorPosSize(freeUnlockFrame.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(352f, 90f));

            UnityEngine.UI.Button armoryUnlockAllBtn = BuildActionPillButton(
                gearCol, "BtnArmoryUnlockAll", assets,
                TacOpsLoc.Get(LocKey.ArmoryUnlockAllBtn, GameLanguage.ZhCn),
                new Vector2(0.5f, 0f), new Vector2(0f, 7f), new Vector2(346f, 84f),
                out TacOpsTactileButton armoryUnlockAllTac, out TMP_Text armoryUnlockAllLabel);

            UnityEngine.UI.Image freeTagPill = CreateImage(armoryUnlockAllBtn.transform, "FreeBadge", assets.BarTac, new Color(0.08f, 0.44f, 0.31f, 0.98f), sliced: true, raycastTarget: false);
            SetAnchorPosSize(freeTagPill.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -8f), new Vector2(62f, 20f));
            TextMeshProUGUI freeTagLbl = CreateLocTmp(
                freeTagPill.transform, "FreeBadgeText", assets, shellBindings, LocKey.ArmoryUnlockAllFreeTag,
                11.5f, SandboxEmeraldAccent, TextAlignmentOptions.Center, zhCharSpacing: 1.4f, enCharSpacing: 1.6f, autoSize: true, minFontScale: 0.76f);
            freeTagLbl.fontStyle = FontStyles.Bold;
            StretchFull(freeTagLbl.rectTransform, 4f, 0f, 4f, 0f);

            UnityEngine.UI.Image freeStrip = CreateImage(armoryUnlockAllBtn.transform, "EmeraldBottomStrip", assets.BarTac, SandboxEmeraldAccent, sliced: false, raycastTarget: false);
            freeStrip.rectTransform.anchorMin = new Vector2(0f, 0f);
            freeStrip.rectTransform.anchorMax = new Vector2(1f, 0f);
            freeStrip.rectTransform.pivot = new Vector2(0.5f, 0f);
            freeStrip.rectTransform.anchoredPosition = Vector2.zero;
            freeStrip.rectTransform.sizeDelta = new Vector2(0f, 3f);

            // Footer: Instant Green/Amber Feedback Toast + Close Button
            UnityEngine.UI.Image armoryFeedbackBg = CreateImage(armoryCard.transform, "ArmoryFeedbackToast", assets.BarTac, new Color(0.055f, 0.185f, 0.105f, 0.94f), sliced: true);
            SetAnchorPosSize(armoryFeedbackBg.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(36f, 20f), new Vector2(792f, 48f));
            CanvasGroup armoryFeedbackGroup = armoryFeedbackBg.gameObject.AddComponent<CanvasGroup>();
            armoryFeedbackGroup.alpha = 0f;
            armoryFeedbackGroup.blocksRaycasts = false;
            armoryFeedbackGroup.interactable = false;
            TextMeshProUGUI armoryFeedbackText = CreateTmp(
                armoryFeedbackBg.transform, "FeedbackText", assets,
                TacOpsLoc.Get(LocKey.ArmoryFeedbackPurchased, GameLanguage.ZhCn),
                19f, new Color(0.28f, 0.94f, 0.52f, 1f), TextAlignmentOptions.Center, 1.8f, autoSize: true, minFontScale: 0.78f);
            armoryFeedbackText.fontStyle = FontStyles.Bold;
            StretchFull(armoryFeedbackText.rectTransform, 14f, 2f, 14f, 2f);

            UnityEngine.UI.Button armoryCloseBtn = CreateTacticalButton(
                armoryCard.transform, "BtnArmoryClose", assets, shellBindings, LocKey.ArmoryCloseBtn,
                new Vector2(352f, 48f), isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick, out _);
            SetAnchorPosSize((RectTransform)armoryCloseBtn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-36f, 20f), new Vector2(352f, 48f));

            TacOpsShellController.ScreenPanel armoryPanel = new TacOpsShellController.ScreenPanel
            {
                Root = armoryRoot.gameObject,
                Group = armoryCg,
                SlideRect = armoryCard.rectTransform,
                RestingPosition = Vector2.zero,
                HiddenOffset = new Vector2(0f, -20f)
            };

            // Attach & wire TacOpsShellController
            TacOpsShellController shell = shellCanvasGo.AddComponent<TacOpsShellController>();
            shell.WireReferences(
                scrimGroup,
                titlePanel, loadoutPanel, pausePanel, settingsPanel, aarPanel,
                titleDeployBtn, titleLoadoutBtn, titleSettingsBtn, titleQuitBtn,
                bestScoreVal, bestGradeVal, bestTimeVal,
                m4Btn, mp7Btn, m4Tactile, mp7Tactile, m4EquippedBadge, mp7EquippedBadge,
                retAmberBtn, retCrimsonBtn, retCyanBtn, retGreenBtn,
                retAmberTac, retCrimsonTac, retCyanTac, retGreenTac,
                prevDot, prevProngs, prevLabel,
                loadoutDeployBtn, loadoutBackBtn,
                pauseTelemetry,
                pauseResumeBtn, pauseSettingsBtn, pauseRedeployBtn, pauseMenuBtn,
                langToggleBtn, langValText,
                autoReloadToggle, autoReloadStateTxt, autoReloadCheckBg,
                sensSlider, sensVal,
                adsSlider, adsVal,
                fovSlider, fovVal,
                invertYToggle, invertStateTxt, invertCheckBg,
                masterSlider, masterVal,
                sfxSlider, sfxVal,
                musicSlider, musicVal,
                setResetBtn, setApplyBtn,
                aarVerdict, aarSub, aarTopAccent,
                gradeVal, gradeFrame, aarWaves,
                aarKills, aarHeadshots, aarAccuracy,
                aarStreak, aarTime, aarScore, newBestBg.gameObject,
                aarRedeployBtn, aarMenuBtn,
                shellBindings.ToArray());

            shell.WireMapSelector(
                sectorTag, mainTitle, subtitle,
                titleMapBreachBtn, titleMapKillhouseBtn,
                titleMapBreachTac, titleMapKillhouseTac,
                pauseMapBreachBtn, pauseMapKillhouseBtn,
                pauseMapBreachTac, pauseMapKillhouseTac);

            shell.WirePhase10Shell(
                botMinusBtn, botPlusBtn, botCountValText,
                diffRecruitBtn, diffVeteranBtn, diffEliteBtn, diffMasterBtn,
                diffRecruitTac, diffVeteranTac, diffEliteTac, diffMasterTac,
                armoryPanel, armoryCreditsText, armoryCloseBtn,
                armoryFeedbackGroup, armoryFeedbackBg, armoryFeedbackText,
                armoryCards);

            shell.WireArsenalV9Shell(
                weaponModeEconomyBtn, weaponModeFullBtn,
                weaponModeEconomyTac, weaponModeFullTac,
                pauseWeaponModeBtn, pauseWeaponModeTac, pauseWeaponModeLabel,
                armoryUnlockAllBtn, armoryUnlockAllTac, armoryUnlockAllLabel);

            shell.WirePhase17V13Shell(
                titleMapHarborBtn, titleMapHarborTac,
                pauseMapHarborBtn, pauseMapHarborTac,
                killTargetBtns, killTargetTacs,
                timeLimitBtns, timeLimitTacs,
                toggleAdsToggle, toggleAdsStateTxt, toggleAdsCheckBg,
                toggleCrouchToggle, toggleCrouchStateTxt, toggleCrouchCheckBg,
                toggleLeanToggle, toggleLeanStateTxt, toggleLeanCheckBg,
                chClassicBtn, chClassicTac,
                chDotBtn, chDotTac,
                chCompactBtn, chCompactTac,
                chThickSlider, chThickVal,
                chOpacitySlider, chOpacityVal,
                showDmgNumToggle, showDmgNumStateTxt, showDmgNumCheckBg,
                showRadialReloadToggle, showRadialReloadStateTxt, showRadialReloadCheckBg,
                setChPrevDot, setChPrevProngs, setChPrevLabel,
                hasEmbeddedArmoryBackdrop: true);

            shell.WirePhase18GraphicsSettings(
                qualityPresetBtns, qualityPresetTacs,
                fpsLimitBtns, fpsLimitTacs);

            shell.WirePhase19ShortRmbTacStanceToggle(
                shortRmbTacToggle, shortRmbTacStateTxt, shortRmbTacCheckBg);

            return shell;
        }

        // =========================================================================
        // COMPONENT CARD HELPERS
        // =========================================================================

        private static UnityEngine.UI.Button BuildWeaponOptionCard(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            Vector2 centerPos,
            Sprite weaponSprite,
            LocKey titleKey,
            LocKey specKey,
            float firepower,
            float fireRate,
            float mobility,
            float control,
            out TacOpsTactileButton tactile,
            out GameObject equippedBadge)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            SetAnchorPosSize(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), centerPos, new Vector2(484f, 318f));

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            UnityEngine.UI.Image accent = CreateImage(go.transform, "AccentBar", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.08f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.92f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(5f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(6f, 0f);

            TextMeshProUGUI titleTxt = CreateLocTmp(
                go.transform, "WeaponTitle", assets, bindings, titleKey,
                25f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.8f, enCharSpacing: 3.2f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(titleTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -14f), new Vector2(318f, 32f));

            TextMeshProUGUI specTxt = CreateLocTmp(
                go.transform, "WeaponSpec", assets, bindings, specKey,
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 0.8f, enCharSpacing: 2.0f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(specTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -46f), new Vector2(440f, 20f));

            UnityEngine.UI.Image eqBadge = CreateImage(go.transform, "EquippedBadge", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(eqBadge.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -16f), new Vector2(104f, 26f));
            TextMeshProUGUI eqTxt = CreateLocTmp(
                eqBadge.transform, "EquippedText", assets, bindings, LocKey.LoadoutEquipped,
                14f, TacOpsPalette.ShadowSlate, TextAlignmentOptions.Center, zhCharSpacing: 1.8f, enCharSpacing: 2.6f, autoSize: true, minFontScale: 0.78f);
            StretchFull(eqTxt.rectTransform, 4f, 0f, 4f, 0f);
            equippedBadge = eqBadge.gameObject;

            UnityEngine.UI.Image sil = CreateImage(go.transform, "Silhouette", weaponSprite, TacOpsPalette.HudTextPrimary, preserveAspect: true);
            SetAnchorPosSize(sil.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(6f, -70f), new Vector2(340f, 114f));

            // 4 crisp stat bars (Firepower, Fire Rate, Mobility, Control)
            BuildStatBar(go.transform, assets, bindings, "Firepower", LocKey.StatFirepower, firepower, -196f);
            BuildStatBar(go.transform, assets, bindings, "FireRate", LocKey.StatFireRate, fireRate, -224f);
            BuildStatBar(go.transform, assets, bindings, "Mobility", LocKey.StatMobility, mobility, -252f);
            BuildStatBar(go.transform, assets, bindings, "Control", LocKey.StatControl, control, -280f);

            tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, accent, titleTxt, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);

            return btn;
        }

        private static void BuildStatBar(
            Transform parent,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            string keyName,
            LocKey labelKey,
            float normalizedValue,
            float yOffset)
        {
            TextMeshProUGUI lbl = CreateLocTmp(
                parent, $"Stat_{keyName}", assets, bindings, labelKey,
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.6f, enCharSpacing: 2.8f);
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, yOffset), new Vector2(114f, 20f));

            UnityEngine.UI.Image track = CreateImage(parent, $"Track_{keyName}", assets.BarTac, TrackTint, sliced: true);
            SetAnchorPosSize(track.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(142f, yOffset - 5f), new Vector2(268f, 10f));

            Color fillCol = normalizedValue >= 0.85f ? TacOpsPalette.AccentAmber : TacOpsPalette.FriendlyCyan;
            UnityEngine.UI.Image fill = CreateImage(track.transform, "Fill", assets.BarTac, fillCol, sliced: true);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(normalizedValue), 1f);
            fill.rectTransform.offsetMin = Vector2.zero;
            fill.rectTransform.offsetMax = Vector2.zero;

            TextMeshProUGUI num = CreateTmp(parent, $"Val_{keyName}", assets, Mathf.RoundToInt(normalizedValue * 100f).ToString(), 15f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineRight, 1f);
            SetAnchorPosSize(num.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, yOffset), new Vector2(44f, 20f));
        }

        private static UnityEngine.UI.Button BuildReticleSwatch(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            Vector2 pos,
            LocKey labelKey,
            Color swatchColor,
            out TacOpsTactileButton tactile)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            SetAnchorPosSize(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(156f, 52f));

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            UnityEngine.UI.Image chip = CreateImage(go.transform, "ColorChip", assets.BarTac, swatchColor, sliced: true);
            SetAnchorPosSize(chip.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(20f, 26f));

            TextMeshProUGUI lbl = CreateLocTmp(
                go.transform, "Label", assets, bindings, labelKey,
                18f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.0f, enCharSpacing: 2.8f, autoSize: true, minFontScale: 0.78f);
            StretchFull(lbl.rectTransform, left: 46f, bottom: 2f, right: 12f, top: 2f);

            tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, null, lbl, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);

            return btn;
        }

        private static UnityEngine.UI.Button BuildMapOptionButton(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            LocKey labelKey,
            Vector2 topLeftPos,
            Vector2 size,
            bool defaultHighlight,
            out TacOpsTactileButton tactile)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            SetAnchorPosSize(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), topLeftPos, size);

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            UnityEngine.UI.Image accent = CreateImage(go.transform, "AccentBar", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true, raycastTarget: false);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.14f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.86f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(4f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(5f, 0f);

            TextMeshProUGUI lbl = CreateLocTmp(
                go.transform, "Label", assets, bindings, labelKey,
                16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center,
                zhCharSpacing: 1.0f, enCharSpacing: 1.4f, autoSize: true, minFontScale: 0.68f);
            StretchFull(lbl.rectTransform, left: 14f, bottom: 2f, right: 10f, top: 2f);

            tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, accent, lbl, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);
            tactile.SetActiveChoice(defaultHighlight);

            return btn;
        }

        private static UnityEngine.UI.Button BuildRawOptionButton(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            string initialLabel,
            Vector2 topLeftPos,
            Vector2 size,
            bool defaultHighlight,
            out TacOpsTactileButton tactile)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            SetAnchorPosSize(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), topLeftPos, size);

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            UnityEngine.UI.Image accent = CreateImage(go.transform, "AccentBar", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true, raycastTarget: false);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.14f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.86f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(4f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(4.5f, 0f);

            TextMeshProUGUI lbl = CreateTmp(
                go.transform, "Label", assets, initialLabel,
                15.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center,
                0.8f, autoSize: true, minFontScale: 0.70f);
            lbl.fontStyle = FontStyles.Bold;
            StretchFull(lbl.rectTransform, left: 12f, bottom: 2f, right: 8f, top: 2f);

            tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, accent, lbl, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);
            tactile.SetActiveChoice(defaultHighlight);

            return btn;
        }

        private static void BuildScoreboardOverlay(
            Transform hudRoot,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> hudBindings)
        {
            const int maxRows = 17; // 1 local player + up to 16 FFA bots (TacOpsMatchSettings.MaxBotCount)
            const float cardW = 1080f;
            const float cardH = 766f;
            const float innerW = 1016f;

            RectTransform overlay = CreateRect(hudRoot, "ScoreboardOverlay");
            StretchFull(overlay);
            CanvasGroup overlayCg = overlay.gameObject.AddComponent<CanvasGroup>();
            overlayCg.alpha = 1f;
            overlayCg.blocksRaycasts = false;
            overlayCg.interactable = false;

            UnityEngine.UI.Image veil = CreateImage(overlay, "ScoreboardBackdrop", assets.BarTac, new Color(0.014f, 0.022f, 0.036f, 0.52f), sliced: true, raycastTarget: false);
            StretchFull(veil.rectTransform);

            UnityEngine.UI.Image card = CreateImage(overlay, "ScoreboardCard", assets.PanelChamfer, new Color(0.76f, 0.84f, 0.94f, 0.92f), sliced: true, raycastTarget: false);
            SetAnchorPosSize(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(cardW, cardH));
            AddDaylightInsetBacking(card.transform, assets, new Color(0.026f, 0.040f, 0.062f, 0.93f), inset: 4f);

            UnityEngine.UI.Image topAccent = CreateImage(card.transform, "TopAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(topAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(cardW - 72f, 3.5f));

            // Header band
            TextMeshProUGUI titleTxt = CreateLocTmp(
                card.transform, "ScoreboardTitle", assets, hudBindings, LocKey.ScoreboardTitle,
                26f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.6f, enCharSpacing: 4.0f, autoSize: true, minFontScale: 0.78f);
            titleTxt.fontStyle = FontStyles.Bold;
            AddHudShadow(titleTxt, 1.2f, -1.2f, 0.88f);
            SetAnchorPosSize(titleTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(32f, -14f), new Vector2(228f, 32f));

            TextMeshProUGUI mapNameTxt = CreateTmp(
                card.transform, "ScoreboardMapNameText", assets,
                TacOpsLoc.Get(LocKey.TitleMainBreach, GameLanguage.ZhCn),
                18f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.MidlineLeft, 1.6f, autoSize: true, minFontScale: 0.74f);
            mapNameTxt.fontStyle = FontStyles.Bold;
            AddHudShadow(mapNameTxt, 1.0f, -1.0f, 0.86f);
            SetAnchorPosSize(mapNameTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(268f, -17f), new Vector2(320f, 26f));

            UnityEngine.UI.Image modeBadge = CreateImage(card.transform, "ScoreboardModeBadge", assets.BarTac, new Color(0.18f, 0.13f, 0.045f, 0.92f), sliced: true);
            SetAnchorPosSize(modeBadge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(32f, -50f), new Vector2(88f, 22f));
            TextMeshProUGUI modeTxt = CreateLocTmp(
                modeBadge.transform, "ModeText", assets, hudBindings, LocKey.FfaModeBadge,
                12.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, zhCharSpacing: 1.4f, enCharSpacing: 2.0f, autoSize: true, minFontScale: 0.74f);
            modeTxt.fontStyle = FontStyles.Bold;
            StretchFull(modeTxt.rectTransform, 4f, 0f, 4f, 0f);

            TextMeshProUGUI goalTxt = CreateTmp(
                card.transform, "ScoreboardGoalText", assets,
                TacOpsLoc.Format(LocKey.ScoreboardGoalKillsFormat, TacOpsMatchSettings.DefaultFfaKillTarget),
                14f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.0f, autoSize: true, minFontScale: 0.76f);
            goalTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(goalTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(132f, -50f), new Vector2(220f, 22f));

            TextMeshProUGUI timeTxt = CreateTmp(
                card.transform, "ScoreboardTimeText", assets,
                TacOpsLoc.Format(LocKey.ScoreboardTimeLeftFormat, "05:00"),
                14f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft, 1.0f, autoSize: true, minFontScale: 0.76f);
            timeTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(timeTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(362f, -50f), new Vector2(190f, 22f));

            UnityEngine.UI.Image rankPill = CreateImage(card.transform, "ScoreboardPlayerRankPill", assets.BarTac, new Color(0.165f, 0.125f, 0.042f, 0.94f), sliced: true);
            SetAnchorPosSize(rankPill.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-32f, -18f), new Vector2(236f, 46f));
            TextMeshProUGUI rankPillTxt = CreateTmp(
                rankPill.transform, "ScoreboardPlayerRankText", assets,
                TacOpsLoc.Format(LocKey.ScoreboardPlayerRankFormat, 1, 11),
                18.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.2f, autoSize: true, minFontScale: 0.74f);
            rankPillTxt.fontStyle = FontStyles.Bold;
            StretchFull(rankPillTxt.rectTransform, 10f, 2f, 10f, 2f);

            UnityEngine.UI.Image hdrDiv = CreateImage(card.transform, "HeaderDivider", assets.BarTac, DividerTint);
            SetAnchorPosSize(hdrDiv.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -82f), new Vector2(innerW, 1.5f));

            // 7-Column Table Header: 排名 | 代号 | 主武器 | 击杀 | 阵亡 | K/D | 积分
            UnityEngine.UI.Image colHdrBg = CreateImage(card.transform, "ScoreboardColumnHeader", assets.BarTac, new Color(0.088f, 0.130f, 0.188f, 0.90f), sliced: true);
            SetAnchorPosSize(colHdrBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(innerW, 28f));

            Color colHdrTint = new Color(0.74f, 0.83f, 0.92f, 0.96f);
            BuildScoreboardColLabel(colHdrBg.transform, "ColRank",     assets, hudBindings, LocKey.ScoreboardColRank,     10f,  68f, TextAlignmentOptions.Center,       colHdrTint);
            BuildScoreboardColLabel(colHdrBg.transform, "ColCallsign", assets, hudBindings, LocKey.ScoreboardColCallsign, 86f, 296f, TextAlignmentOptions.MidlineLeft,  colHdrTint);
            BuildScoreboardColLabel(colHdrBg.transform, "ColWeapon",   assets, hudBindings, LocKey.ScoreboardColWeapon,  390f, 212f, TextAlignmentOptions.MidlineLeft,  colHdrTint);
            BuildScoreboardColLabel(colHdrBg.transform, "ColKills",    assets, hudBindings, LocKey.ScoreboardColKills,   610f,  88f, TextAlignmentOptions.Center,       colHdrTint);
            BuildScoreboardColLabel(colHdrBg.transform, "ColDeaths",   assets, hudBindings, LocKey.ScoreboardColDeaths,  706f,  88f, TextAlignmentOptions.Center,       colHdrTint);
            BuildScoreboardColLabel(colHdrBg.transform, "ColKd",       assets, hudBindings, LocKey.ScoreboardColKd,      802f,  92f, TextAlignmentOptions.Center,       colHdrTint);
            BuildScoreboardColLabel(colHdrBg.transform, "ColScore",    assets, hudBindings, LocKey.ScoreboardColScore,   902f, 102f, TextAlignmentOptions.MidlineRight, TacOpsPalette.AccentAmber);

            // 17 compact non-overlapping rows: 17 * 32 + 16 * 3 = 592px <= 598px
            RectTransform rowsContainer = CreateRect(card.transform, "ScoreboardRows");
            SetAnchorPosSize(rowsContainer, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(innerW, 598f));
            UnityEngine.UI.VerticalLayoutGroup rowsVlg = rowsContainer.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            rowsVlg.spacing = 3f;
            rowsVlg.childControlWidth = true;
            rowsVlg.childControlHeight = false;
            rowsVlg.childForceExpandWidth = true;
            rowsVlg.childForceExpandHeight = false;

            Color evenBg = new Color(0.052f, 0.076f, 0.112f, 0.72f);
            Color oddBg  = new Color(0.076f, 0.110f, 0.158f, 0.72f);

            for (int i = 0; i < maxRows; i++)
            {
                UnityEngine.UI.Image rowBg = CreateImage(rowsContainer, $"ScoreboardRow_{i}", assets.BarTac, (i % 2 == 0) ? evenBg : oddBg, sliced: true, raycastTarget: false);
                rowBg.rectTransform.sizeDelta = new Vector2(innerW, 32f);
                UnityEngine.UI.LayoutElement le = rowBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                le.preferredHeight = 32f;
                le.minHeight = 32f;

                UnityEngine.UI.Image rowAccent = CreateImage(rowBg.transform, "RowAccent", assets.BarTac, new Color(0.32f, 0.44f, 0.58f, 0.55f), sliced: false);
                rowAccent.rectTransform.anchorMin = new Vector2(0f, 0.12f);
                rowAccent.rectTransform.anchorMax = new Vector2(0f, 0.88f);
                rowAccent.rectTransform.pivot = new Vector2(0f, 0.5f);
                rowAccent.rectTransform.anchoredPosition = new Vector2(2f, 0f);
                rowAccent.rectTransform.sizeDelta = new Vector2(3f, 0f);

                TextMeshProUGUI rRank = CreateTmp(rowBg.transform, "RankText", assets, $"#{i + 1}", 14.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 0.6f);
                rRank.fontStyle = FontStyles.Bold;
                SetAnchorPosSize(rRank.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(68f, 26f));

                UnityEngine.UI.Image aliveDot = CreateImage(rowBg.transform, "AliveDot", assets.BlipDot, TacOpsPalette.FriendlyCyan);
                SetAnchorPosSize(aliveDot.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(86f, 0f), new Vector2(7f, 7f));

                TextMeshProUGUI rCall = CreateTmp(rowBg.transform, "CallsignText", assets, "--", 14.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 0.7f, autoSize: true, minFontScale: 0.74f);
                rCall.fontStyle = FontStyles.Bold;
                SetAnchorPosSize(rCall.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(100f, 0f), new Vector2(282f, 26f));

                UnityEngine.UI.Image wIcon = CreateImage(rowBg.transform, "WeaponIcon", assets.WeaponM1911, new Color(0.86f, 0.91f, 0.97f, 0.85f), preserveAspect: true);
                SetAnchorPosSize(wIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(390f, 0f), new Vector2(48f, 18f));
                wIcon.enabled = assets.WeaponM1911 != null;

                TextMeshProUGUI rWpn = CreateTmp(rowBg.transform, "WeaponText", assets, TacOpsWeaponPresets.GetShortTag(WeaponId.M1911), 13.5f, new Color(0.80f, 0.86f, 0.93f, 0.95f), TextAlignmentOptions.MidlineLeft, 0.5f, autoSize: true, minFontScale: 0.72f);
                SetAnchorPosSize(rWpn.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(444f, 0f), new Vector2(158f, 24f));

                TextMeshProUGUI rKills = CreateTmp(rowBg.transform, "KillsText", assets, "0", 15f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 0.5f);
                rKills.fontStyle = FontStyles.Bold;
                SetAnchorPosSize(rKills.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(610f, 0f), new Vector2(88f, 26f));

                TextMeshProUGUI rDeaths = CreateTmp(rowBg.transform, "DeathsText", assets, "0", 14.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.Center, 0.5f);
                SetAnchorPosSize(rDeaths.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(706f, 0f), new Vector2(88f, 26f));

                TextMeshProUGUI rKd = CreateTmp(rowBg.transform, "KdText", assets, "0.00", 14f, new Color(0.80f, 0.87f, 0.94f, 0.95f), TextAlignmentOptions.Center, 0.4f);
                SetAnchorPosSize(rKd.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(802f, 0f), new Vector2(92f, 26f));

                TextMeshProUGUI rScore = CreateTmp(rowBg.transform, "ScoreText", assets, "0", 15f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 0.5f);
                rScore.fontStyle = FontStyles.Bold;
                SetAnchorPosSize(rScore.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(902f, 0f), new Vector2(102f, 26f));

                rowBg.gameObject.SetActive(false);
            }

            // Footer
            UnityEngine.UI.Image ftrDiv = CreateImage(card.transform, "FooterDivider", assets.BarTac, DividerTint);
            SetAnchorPosSize(ftrDiv.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(innerW, 1f));

            TextMeshProUGUI footerHint = CreateLocTmp(
                card.transform, "ScoreboardFooterHint", assets, hudBindings, LocKey.ScoreboardFooterHint,
                12f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.Center, zhCharSpacing: 0.8f, enCharSpacing: 1.4f, autoSize: true, minFontScale: 0.72f);
            SetAnchorPosSize(footerHint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(innerW, 20f));

            // Inactive by default until player holds [Tab] during live play
            overlay.gameObject.SetActive(false);
        }

        private static void BuildScoreboardColLabel(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            LocKey key,
            float x,
            float width,
            TextAlignmentOptions align,
            Color color)
        {
            TextMeshProUGUI t = CreateLocTmp(
                parent, name, assets, bindings, key,
                12.5f, color, align, zhCharSpacing: 1.2f, enCharSpacing: 2.0f, autoSize: true, minFontScale: 0.76f);
            t.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(t.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(width, 22f));
        }

        private static UnityEngine.UI.Button BuildStepperButton(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            string symbol,
            Vector2 leftMidPos,
            Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            SetAnchorPosSize(rt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), leftMidPos, size);

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            TextMeshProUGUI lbl = CreateTmp(go.transform, "Label", assets, symbol, 22f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 0f);
            lbl.fontStyle = FontStyles.Bold;
            StretchFull(lbl.rectTransform);

            TacOpsTactileButton tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, null, lbl, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);

            return btn;
        }

        private static UnityEngine.UI.Button BuildActionPillButton(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            string initialLabel,
            Vector2 anchorPivot,
            Vector2 anchoredPos,
            Vector2 size,
            out TacOpsTactileButton tactile,
            out TMP_Text labelText)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            SetAnchorPosSize(rt, anchorPivot, anchorPivot, anchoredPos, size);

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            UnityEngine.UI.Image accent = CreateImage(go.transform, "AccentBar", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true, raycastTarget: false);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.14f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.86f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(5f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(5f, 0f);

            TextMeshProUGUI lbl = CreateTmp(
                go.transform, "Label", assets, initialLabel,
                16.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center,
                1.2f, autoSize: true, minFontScale: 0.70f);
            lbl.fontStyle = FontStyles.Bold;
            StretchFull(lbl.rectTransform, left: 16f, bottom: 4f, right: 12f, top: 4f);
            labelText = lbl;

            tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, accent, lbl, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);
            return btn;
        }

        private static TacOpsShellController.ArmoryCardSlot BuildArmoryWeaponCard(
            Transform parent,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            int slotNum,
            ArmoryItemId itemId,
            WeaponId weaponId)
        {
            GameObject go = new GameObject($"ArmoryWeapon_{slotNum}_{itemId}", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(792f, 76f);
            UnityEngine.UI.LayoutElement le = go.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 76f;
            le.minHeight = 76f;

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            UnityEngine.UI.Image accent = CreateImage(go.transform, "AccentBar", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true, raycastTarget: false);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.08f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.92f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(5f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(5f, 0f);

            // [2]-[8] quick-buy keycap indicator
            UnityEngine.UI.Image keycapBg = CreateImage(go.transform, "KeycapBadge", assets.BarTac, new Color(0.145f, 0.205f, 0.285f, 0.98f), sliced: true, raycastTarget: false);
            SetAnchorPosSize(keycapBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(28f, 28f));
            UnityEngine.UI.Image keycapRim = CreateImage(keycapBg.transform, "KeycapRim", assets.BarTac, TacOpsPalette.AccentAmber, sliced: false, raycastTarget: false);
            keycapRim.rectTransform.anchorMin = new Vector2(0.08f, 0f);
            keycapRim.rectTransform.anchorMax = new Vector2(0.92f, 0f);
            keycapRim.rectTransform.pivot = new Vector2(0.5f, 0f);
            keycapRim.rectTransform.anchoredPosition = Vector2.zero;
            keycapRim.rectTransform.sizeDelta = new Vector2(0f, 2.5f);
            TextMeshProUGUI keycapTxt = CreateTmp(
                keycapBg.transform, "KeycapText", assets, slotNum.ToString(),
                15f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 0f);
            keycapTxt.fontStyle = FontStyles.Bold;
            StretchFull(keycapTxt.rectTransform, 1f, 2f, 1f, 0f);

            // Miniature bespoke weapon silhouette inside subtle recessed thumbnail tile
            UnityEngine.UI.Image iconFrame = CreateImage(go.transform, "WeaponIconFrame", assets.BarTac, new Color(0.048f, 0.072f, 0.106f, 0.92f), sliced: true, raycastTarget: false);
            SetAnchorPosSize(iconFrame.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(50f, -7f), new Vector2(102f, 40f));
            Sprite weaponSprite = assets.GetWeaponSprite(weaponId);
            UnityEngine.UI.Image weaponIcon = CreateImage(iconFrame.transform, "WeaponSilhouette", weaponSprite, new Color(0.95f, 0.97f, 1.0f, 0.94f), preserveAspect: true);
            SetAnchorPosSize(weaponIcon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(92f, 34f));
            weaponIcon.enabled = weaponSprite != null;

            // Category tag pill (left of weapon title)
            UnityEngine.UI.Image catPill = CreateImage(go.transform, "CategoryPill", assets.BarTac, new Color(0.085f, 0.140f, 0.205f, 0.95f), sliced: true);
            SetAnchorPosSize(catPill.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(162f, -8f), new Vector2(72f, 20f));
            TextMeshProUGUI catTxt = CreateTmp(
                catPill.transform, "CategoryText", assets,
                TacOpsLoc.GetCategoryName(TacOpsWeaponPresets.GetCategory(weaponId)),
                11.5f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 0.6f, autoSize: true, minFontScale: 0.72f);
            catTxt.fontStyle = FontStyles.Bold;
            StretchFull(catTxt.rectTransform, 3f, 0f, 3f, 0f);

            TextMeshProUGUI titleTxt = CreateTmp(
                go.transform, "ItemTitle", assets, TacOpsWeaponPresets.GetCleanDisplayName(weaponId),
                17.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.0f, autoSize: true, minFontScale: 0.76f);
            titleTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(titleTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(242f, -6f), new Vector2(408f, 24f));

            TextMeshProUGUI descTxt = CreateTmp(
                go.transform, "ItemDesc", assets, string.Empty,
                12f, new Color(0.70f, 0.78f, 0.86f, 0.96f), TextAlignmentOptions.MidlineLeft, 0.5f, autoSize: true, minFontScale: 0.72f);
            SetAnchorPosSize(descTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(162f, -31f), new Vector2(496f, 17f));

            // 4 Inline Stat Bars with boosted slate tracks + compact numeric readouts (伤害 92 / 射速 600 / 弹容 75 / 弹速 720)
            TacOpsWeaponPresets.GetNormalizedStats(weaponId, out float dmgN, out float rofN, out float magN, out float velN);
            GetWeaponDisplayStatStrings(weaponId, out string dmgTxt, out string rofTxt, out string magTxt, out string velTxt);
            BuildArmoryMiniStat(go.transform, assets, bindings, "Dmg", LocKey.ArmoryStatDamage,   dmgTxt, dmgN,  16f, -52f);
            BuildArmoryMiniStat(go.transform, assets, bindings, "Rof", LocKey.ArmoryStatFireRate, rofTxt, rofN, 207f, -52f);
            BuildArmoryMiniStat(go.transform, assets, bindings, "Mag", LocKey.ArmoryStatCapacity, magTxt, magN, 398f, -52f);
            BuildArmoryMiniStat(go.transform, assets, bindings, "Vel", LocKey.ArmoryStatVelocity, velTxt, velN, 589f, -52f);

            UnityEngine.UI.Image ownedBadge = CreateImage(go.transform, "OwnedBadge", assets.BarTac, new Color(0.08f, 0.24f, 0.34f, 0.96f), sliced: true);
            SetAnchorPosSize(ownedBadge.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -9f), new Vector2(90f, 24f));
            TextMeshProUGUI ownedTxt = CreateTmp(
                ownedBadge.transform, "OwnedText", assets,
                TacOpsLoc.Get(LocKey.ArmoryOwnedTag, GameLanguage.ZhCn),
                13f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 1.2f, autoSize: true, minFontScale: 0.76f);
            ownedTxt.fontStyle = FontStyles.Bold;
            StretchFull(ownedTxt.rectTransform, 4f, 1f, 4f, 1f);
            ownedBadge.gameObject.SetActive(false);

            TextMeshProUGUI priceTxt = CreateTmp(
                go.transform, "PriceText", assets, "$1400",
                19.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 1.0f, autoSize: true, minFontScale: 0.76f);
            priceTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(priceTxt.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -7f), new Vector2(108f, 28f));

            TacOpsTactileButton tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, accent, titleTxt, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);

            return new TacOpsShellController.ArmoryCardSlot
            {
                ItemId = itemId,
                Button = btn,
                Tactile = tactile,
                CategoryTagText = catTxt,
                TitleText = titleTxt,
                DescText = descTxt,
                PriceText = priceTxt,
                OwnedBadge = ownedBadge.gameObject,
                OwnedBadgeText = ownedTxt,
                KeycapText = keycapTxt,
                WeaponIconImage = weaponIcon
            };
        }

        private static void GetWeaponDisplayStatStrings(
            WeaponId weaponId,
            out string damageText,
            out string fireRateText,
            out string capacityText,
            out string velocityText)
        {
            switch (weaponId)
            {
                case WeaponId.M1911:
                    damageText = "42"; fireRateText = "440"; capacityText = "12"; velocityText = "360";
                    break;
                case WeaponId.HC50:
                    damageText = "68"; fireRateText = "200"; capacityText = "7"; velocityText = "390";
                    break;
                case WeaponId.MP7:
                    damageText = "25"; fireRateText = "900"; capacityText = "30"; velocityText = "400";
                    break;
                case WeaponId.M870:
                    damageText = "21\u00D78"; fireRateText = "96"; capacityText = "8"; velocityText = "340";
                    break;
                case WeaponId.M4A1:
                    damageText = "32"; fireRateText = "750"; capacityText = "30"; velocityText = "560";
                    break;
                case WeaponId.KR76:
                    damageText = "38"; fireRateText = "600"; capacityText = "30"; velocityText = "550";
                    break;
                case WeaponId.MG55:
                    damageText = "34"; fireRateText = "720"; capacityText = "75"; velocityText = "540";
                    break;
                case WeaponId.SR7:
                    damageText = "92"; fireRateText = "88"; capacityText = "10"; velocityText = "720";
                    break;
                default:
                    damageText = "--"; fireRateText = "--"; capacityText = "--"; velocityText = "--";
                    break;
            }
        }

        private static void BuildArmoryMiniStat(
            Transform parent,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            string id,
            LocKey labelKey,
            string numericValue,
            float normalizedValue,
            float xPos,
            float yPos)
        {
            TextMeshProUGUI lbl = CreateLocTmp(
                parent, $"MiniStat_{id}", assets, bindings, labelKey,
                11f, new Color(0.82f, 0.89f, 0.96f, 0.96f), TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 0.3f, enCharSpacing: 0.4f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(xPos, yPos), new Vector2(32f, 18f));

            TextMeshProUGUI valTxt = CreateTmp(
                parent, $"MiniVal_{id}", assets, numericValue,
                11.5f, normalizedValue >= 0.85f ? TacOpsPalette.AccentAmber : TacOpsPalette.HudTextPrimary,
                TextAlignmentOptions.MidlineRight, 0.2f, autoSize: true, minFontScale: 0.76f);
            valTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(valTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(xPos + 32f, yPos), new Vector2(36f, 18f));

            UnityEngine.UI.Image track = CreateImage(parent, $"MiniTrack_{id}", assets.BarTac, ArmoryStatTrackTint, sliced: true);
            SetAnchorPosSize(track.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(xPos + 72f, yPos - 5f), new Vector2(110f, 8f));

            Color fillCol = normalizedValue >= 0.85f ? TacOpsPalette.AccentAmber : TacOpsPalette.FriendlyCyan;
            UnityEngine.UI.Image fill = CreateImage(track.transform, "Fill", assets.BarTac, fillCol, sliced: true);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(normalizedValue), 1f);
            fill.rectTransform.offsetMin = Vector2.zero;
            fill.rectTransform.offsetMax = Vector2.zero;
        }

        private static TacOpsShellController.ArmoryCardSlot BuildArmoryGearCard(
            Transform parent,
            TacOpsUiAssetsSO assets,
            ArmoryItemId itemId,
            float cardHeight = 84f)
        {
            bool isLaser = itemId == ArmoryItemId.LaserAttachment;
            Color accentColor = isLaser
                ? Color.Lerp(TacOpsPalette.LaserBeamCrimson, TacOpsPalette.AccentAmber, 0.32f)
                : TacOpsPalette.FriendlyCyan;

            GameObject go = new GameObject($"ArmoryGear_{itemId}", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(352f, cardHeight);
            UnityEngine.UI.LayoutElement le = go.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = cardHeight;
            le.minHeight = cardHeight;

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            UnityEngine.UI.Image accent = CreateImage(go.transform, "AccentBar", assets.BarTac, accentColor, sliced: true, raycastTarget: false);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.14f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.86f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(5f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(5f, 0f);

            bool hasKeycap1 = itemId == ArmoryItemId.AmmoAndGrenades;
            TMP_Text keycapTxt = null;
            UnityEngine.UI.Image laserDotIcon = null;
            float titleX = 20f;
            if (hasKeycap1)
            {
                UnityEngine.UI.Image keycapBg = CreateImage(go.transform, "KeycapBadge", assets.BarTac, new Color(0.105f, 0.195f, 0.265f, 0.98f), sliced: true, raycastTarget: false);
                SetAnchorPosSize(keycapBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -9f), new Vector2(24f, 22f));
                keycapTxt = CreateTmp(keycapBg.transform, "KeycapText", assets, "1", 13f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 0f);
                keycapTxt.fontStyle = FontStyles.Bold;
                StretchFull(keycapTxt.rectTransform);
                titleX = 48f;
            }
            else if (isLaser)
            {
                laserDotIcon = CreateImage(go.transform, "LaserDotIcon", assets.BlipDot, TacOpsPalette.LaserBeamCrimson, sliced: false, raycastTarget: false);
                SetAnchorPosSize(laserDotIcon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -16f), new Vector2(8.5f, 8.5f));
                titleX = 34f;
            }

            float titleRightLimit = isLaser ? 240f : 248f;
            TextMeshProUGUI titleTxt = CreateTmp(
                go.transform, "ItemTitle", assets,
                isLaser ? TacOpsLoc.Get(LocKey.ArmoryItemLaserName, GameLanguage.ZhCn) : itemId.ToString(),
                16.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 0.8f, autoSize: true, minFontScale: 0.70f);
            titleTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(titleTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(titleX, -8f), new Vector2(titleRightLimit - titleX, 24f));

            bool compact = cardHeight <= 86f;
            TextMeshProUGUI descTxt = CreateTmp(
                go.transform, "ItemDesc", assets,
                isLaser ? TacOpsLoc.Get(LocKey.ArmoryItemLaserDesc, GameLanguage.ZhCn) : string.Empty,
                isLaser ? 11.5f : (compact ? 12f : 12.5f),
                new Color(0.70f, 0.78f, 0.86f, 0.96f),
                TextAlignmentOptions.TopLeft, 0.4f, autoSize: true, minFontScale: 0.68f);
            descTxt.textWrappingMode = isLaser ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
            SetAnchorPosSize(
                descTxt.rectTransform,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(20f, isLaser ? -34f : (compact ? -35f : -40f)),
                new Vector2(316f, isLaser ? 20f : (compact ? 39f : 44f)));

            TMP_Text statusSubTxt = null;
            if (isLaser)
            {
                statusSubTxt = CreateTmp(
                    go.transform, "LaserLiveStatus", assets,
                    TacOpsLoc.Format(LocKey.ArmoryLaserInstallCostFormat, LoadoutSlotRules.LaserAttachmentCost),
                    12f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft, 0.6f, autoSize: true, minFontScale: 0.70f);
                statusSubTxt.fontStyle = FontStyles.Bold;
                SetAnchorPosSize(statusSubTxt.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 8f), new Vector2(316f, 19f));
            }

            UnityEngine.UI.Image ownedBadge = CreateImage(
                go.transform, "OwnedBadge", assets.BarTac,
                isLaser ? new Color(0.068f, 0.275f, 0.215f, 0.96f) : new Color(0.08f, 0.24f, 0.34f, 0.95f),
                sliced: true);
            SetAnchorPosSize(ownedBadge.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -8f), new Vector2(isLaser ? 92f : 78f, 24f));
            TextMeshProUGUI ownedTxt = CreateTmp(
                ownedBadge.transform, "OwnedText", assets,
                TacOpsLoc.Get(isLaser ? LocKey.ArmoryLaserInstalledCheckTag : LocKey.ArmoryFullTag, GameLanguage.ZhCn),
                12f, isLaser ? SandboxEmeraldAccent : TacOpsPalette.FriendlyCyan,
                TextAlignmentOptions.Center, 0.8f, autoSize: true, minFontScale: 0.72f);
            ownedTxt.fontStyle = FontStyles.Bold;
            StretchFull(ownedTxt.rectTransform, 4f, 1f, 4f, 1f);
            ownedBadge.gameObject.SetActive(false);

            TextMeshProUGUI priceTxt = CreateTmp(
                go.transform, "PriceText", assets,
                isLaser ? $"${LoadoutSlotRules.LaserAttachmentCost}" : "$300",
                18f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 0.9f, autoSize: true, minFontScale: 0.72f);
            priceTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(priceTxt.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -8f), new Vector2(92f, 25f));

            TacOpsTactileButton tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, accent, titleTxt, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);

            return new TacOpsShellController.ArmoryCardSlot
            {
                ItemId = itemId,
                Button = btn,
                Tactile = tactile,
                CategoryTagText = statusSubTxt,
                TitleText = titleTxt,
                DescText = descTxt,
                PriceText = priceTxt,
                OwnedBadge = ownedBadge.gameObject,
                OwnedBadgeText = ownedTxt,
                KeycapText = keycapTxt,
                WeaponIconImage = laserDotIcon
            };
        }

        /// <summary>
        /// Idempotently creates or replaces Phase 19 (v15) minimalist HUD elements:
        /// 3-slot loadout strip (Primary/Secondary/Pistol with laser dots), inline Tac-Stance badge,
        /// bottom-center borderless Weapon Pickup Prompt (y = 215px), and subtle Combat Toast (y = 276px).
        /// Shared by fresh UI assembly, Editor scene patching, and runtime fallback.
        /// </summary>
        public static void EnsurePhase19HudElements(
            Transform hudRoot,
            RectTransform bottomRight,
            RectTransform weaponCard,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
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
            out TMP_Text combatToastText)
        {
            slotChips = Array.Empty<TacOpsHudController.WeaponSlotChip>();
            tacStanceGroup = null;
            tacStanceText = null;
            tacStancePip = null;
            pickupPromptGroup = null;
            pickupBg = null;
            pickupAccent = null;
            pickupKeyText = null;
            pickupTitleText = null;
            pickupSubText = null;
            pickupLaserDot = null;
            pickupLaserTagText = null;
            combatToastGroup = null;
            combatToastBg = null;
            combatToastAccent = null;
            combatToastText = null;

            if (bottomRight != null)
            {
                bottomRight.sizeDelta = new Vector2(396f, Mathf.Max(bottomRight.sizeDelta.y, 186f));

                DestroyChildSafe(bottomRight, "WeaponSlotStrip");
                DestroyChildSafe(bottomRight, "WeaponSlotStrip8");
                DestroyChildSafe(bottomRight, "WeaponSlotStrip3");

                // Reposition ReloadWarningPill cleanly above the single-row 3-slot strip (y = 140)
                Transform reloadWarnTf = bottomRight.Find("ReloadWarningPill");
                if (reloadWarnTf is RectTransform rwRt)
                {
                    rwRt.anchoredPosition = new Vector2(0f, 140f);
                    rwRt.sizeDelta = new Vector2(Mathf.Max(rwRt.sizeDelta.x, 236f), rwRt.sizeDelta.y > 1f ? rwRt.sizeDelta.y : 24f);
                }

                // Single-row sleek 3-Slot Strip: [1] Primary | [2] Secondary | [3] Pistol (flush 392px width)
                RectTransform stripRoot = CreateRect(bottomRight, "WeaponSlotStrip3");
                SetAnchorPosSize(stripRoot, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0f, 108f), new Vector2(392f, 26f));
                CanvasGroup stripCg = stripRoot.gameObject.AddComponent<CanvasGroup>();
                stripCg.alpha = 1f;
                stripCg.blocksRaycasts = false;
                stripCg.interactable = false;

                slotChips = new TacOpsHudController.WeaponSlotChip[LoadoutSlotRules.SlotCount];
                const float chipW = 126f;
                const float chipH = 26f;
                const float chipGap = 7f;
                string[] initialLabels = { "[1] \u2014", "[2] \u2014", "[3] WK-11" };

                for (int i = 0; i < LoadoutSlotRules.SlotCount; i++)
                {
                    UnityEngine.UI.Image chipBg = CreateImage(
                        stripRoot, $"SlotChip_{i + 1}", null,
                        new Color(0.035f, 0.052f, 0.078f, i == 2 ? 0.44f : 0.16f), sliced: false);
                    SetAnchorPosSize(
                        chipBg.rectTransform,
                        new Vector2(0f, 0f),
                        new Vector2(0f, 0f),
                        new Vector2(i * (chipW + chipGap), 0f),
                        new Vector2(chipW, chipH));

                    CanvasGroup chipCg = chipBg.gameObject.AddComponent<CanvasGroup>();
                    chipCg.alpha = i == 2 ? 1f : 0.28f;
                    chipCg.blocksRaycasts = false;
                    chipCg.interactable = false;

                    // Crisp amber left vertical tick (visible on active slot)
                    UnityEngine.UI.Image chipAccent = CreateImage(chipBg.transform, "Accent", null, TacOpsPalette.AccentAmber, sliced: false);
                    chipAccent.rectTransform.anchorMin = new Vector2(0f, 0.16f);
                    chipAccent.rectTransform.anchorMax = new Vector2(0f, 0.84f);
                    chipAccent.rectTransform.pivot = new Vector2(0f, 0.5f);
                    chipAccent.rectTransform.anchoredPosition = Vector2.zero;
                    chipAccent.rectTransform.sizeDelta = new Vector2(2.5f, 0f);
                    chipAccent.color = i == 2 ? TacOpsPalette.AccentAmber : new Color(0f, 0f, 0f, 0f);

                    // Weapon short code + keycap index ([1] VX-4 / [2] —)
                    TextMeshProUGUI chipLbl = CreateTmp(
                        chipBg.transform, "Label", assets,
                        initialLabels[i],
                        12.0f, i == 2 ? TacOpsPalette.HudTextPrimary : TacOpsPalette.HudTextMuted,
                        TextAlignmentOptions.MidlineLeft, 0.45f, autoSize: true, minFontScale: 0.72f);
                    chipLbl.fontStyle = FontStyles.Bold;
                    AddHudShadow(chipLbl, 0.9f, -0.9f, 0.88f);
                    StretchFull(chipLbl.rectTransform, left: 10f, bottom: 1f, right: 18f, top: 1f);

                    // Tiny crimson/emerald laser indicator dot on right side (shown only when HasLaserInstalled)
                    UnityEngine.UI.Image dotImg = CreateImage(
                        chipBg.transform, "LaserDot",
                        assets != null ? assets.BlipDot : null,
                        TacOpsPalette.LaserBeamCrimson, sliced: false, raycastTarget: false);
                    SetAnchorPosSize(dotImg.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-7f, 0f), new Vector2(5.5f, 5.5f));
                    dotImg.enabled = false;

                    slotChips[i] = new TacOpsHudController.WeaponSlotChip
                    {
                        Group = chipCg,
                        BgImage = chipBg,
                        AccentImage = chipAccent,
                        LabelText = chipLbl,
                        LaserDotImage = dotImg
                    };
                }

                TacOpsLayers.SetLayerRecursively(stripRoot.gameObject, TacOpsLayers.UI);
            }

            if (weaponCard != null)
            {
                weaponCard.sizeDelta = new Vector2(392f, weaponCard.sizeDelta.y > 1f ? weaponCard.sizeDelta.y : 102f);

                Transform nameTf = weaponCard.Find("WeaponName");
                if (nameTf is RectTransform nameRt)
                {
                    nameRt.sizeDelta = new Vector2(138f, nameRt.sizeDelta.y > 1f ? nameRt.sizeDelta.y : 22f);
                }
                Transform fireTf = weaponCard.Find("FireModePill");
                if (fireTf is RectTransform fireRt)
                {
                    SetAnchorPosSize(fireRt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -7f), new Vector2(64f, 20f));
                }
                Transform laserTf = weaponCard.Find("LaserStatusPill");
                if (laserTf is RectTransform laserRt)
                {
                    SetAnchorPosSize(laserRt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-80f, -7f), new Vector2(68f, 20f));
                    Transform lDot = laserRt.Find("LaserDot");
                    if (lDot is RectTransform lDotRt)
                    {
                        SetAnchorPosSize(lDotRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(5f, 0f), new Vector2(6f, 6f));
                    }
                    Transform lTxt = laserRt.Find("LaserStatusText");
                    if (lTxt is RectTransform lTxtRt)
                    {
                        StretchFull(lTxtRt, left: 15f, bottom: 0f, right: 2f, top: 0f);
                    }
                }
                Transform keyHintTf = weaponCard.Find("SlotKeyHints");
                if (keyHintTf is RectTransform khRt)
                {
                    khRt.sizeDelta = new Vector2(Mathf.Max(khRt.sizeDelta.x, 700f), 26f);
                    TMP_Text khTmp = khRt.GetComponent<TMP_Text>();
                    if (khTmp != null)
                    {
                        khTmp.text = TacOpsLoc.Get(LocKey.HudSlotKeyHints, TacOpsLoc.CurrentLanguage);
                        khTmp.enableAutoSizing = true;
                        khTmp.fontSize = 14.5f;
                        khTmp.fontSizeMax = 15.0f;
                        khTmp.fontSizeMin = 13.0f;
                        khTmp.color = new Color(0.90f, 0.94f, 0.98f, 0.96f);
                        AddOrUpdateBinding(bindings, khTmp, LocKey.HudSlotKeyHints, 0.25f, 0.45f);
                    }
                }

                // Compact sleek inline Tac-Stance pill right beside FireModePill (fades in smoothly when active)
                DestroyChildSafe(weaponCard, "TacStancePill");
                UnityEngine.UI.Image tsBg = CreateImage(
                    weaponCard, "TacStancePill", null,
                    new Color(0.24f, 0.165f, 0.042f, 0.44f), sliced: false, raycastTarget: false);
                SetAnchorPosSize(tsBg.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-80f, -7f), new Vector2(88f, 20f));
                tacStanceGroup = tsBg.gameObject.AddComponent<CanvasGroup>();
                tacStanceGroup.alpha = 0f;
                tacStanceGroup.blocksRaycasts = false;
                tacStanceGroup.interactable = false;

                UnityEngine.UI.Image tsBottom = CreateImage(tsBg.transform, "Accent", null, new Color(TacOpsPalette.AccentAmber.r, TacOpsPalette.AccentAmber.g, TacOpsPalette.AccentAmber.b, 0.82f), sliced: false, raycastTarget: false);
                tsBottom.rectTransform.anchorMin = new Vector2(0.08f, 0f);
                tsBottom.rectTransform.anchorMax = new Vector2(0.92f, 0f);
                tsBottom.rectTransform.pivot = new Vector2(0.5f, 0f);
                tsBottom.rectTransform.anchoredPosition = Vector2.zero;
                tsBottom.rectTransform.sizeDelta = new Vector2(0f, 1.25f);

                tacStancePip = CreateImage(tsBg.transform, "CantedPip", null, TacOpsPalette.AccentAmber, sliced: false, raycastTarget: false);
                SetAnchorPosSize(tacStancePip.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(7f, 0f), new Vector2(5f, 5f));
                tacStancePip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

                TextMeshProUGUI tsLbl = CreateTmp(
                    tsBg.transform, "TacStanceText", assets,
                    TacOpsLoc.Get(LocKey.TacStanceBadge, GameLanguage.ZhCn),
                    10.5f, new Color(1.0f, 0.89f, 0.62f, 0.98f), TextAlignmentOptions.MidlineLeft, 0.35f, autoSize: true, minFontScale: 0.70f);
                tsLbl.fontStyle = FontStyles.Bold;
                AddHudShadow(tsLbl, 0.9f, -0.9f, 0.88f);
                StretchFull(tsLbl.rectTransform, left: 16f, bottom: 0f, right: 4f, top: 0f);
                AddOrUpdateBinding(bindings, tsLbl, LocKey.TacStanceBadge, 0.35f, 0.45f);
                tacStanceText = tsLbl;

                TacOpsLayers.SetLayerRecursively(tsBg.gameObject, TacOpsLayers.UI);
            }

            if (hudRoot != null)
            {
                // Minimalist borderless bottom-center Weapon Pickup Prompt (y = 215px above screen bottom)
                DestroyChildSafe(hudRoot, "WeaponPickupPrompt");
                RectTransform pickupRoot = CreateRect(hudRoot, "WeaponPickupPrompt");
                SetAnchorPosSize(pickupRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 215f), new Vector2(468f, 52f));
                pickupPromptGroup = pickupRoot.gameObject.AddComponent<CanvasGroup>();
                pickupPromptGroup.alpha = 0f;
                pickupPromptGroup.blocksRaycasts = false;
                pickupPromptGroup.interactable = false;

                pickupBg = CreateImage(pickupRoot, "PromptBg", null, new Color(0.032f, 0.048f, 0.072f, 0.72f), sliced: false, raycastTarget: false);
                StretchFull(pickupBg.rectTransform);

                pickupAccent = CreateImage(
                    pickupRoot, "PromptAccent", null,
                    new Color(TacOpsPalette.AccentAmber.r, TacOpsPalette.AccentAmber.g, TacOpsPalette.AccentAmber.b, 0.82f),
                    sliced: false, raycastTarget: false);
                SetAnchorPosSize(pickupAccent.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(156f, 1.5f));

                // Top primary row: [F] keycap + weapon name & ammo + laser indicator dot/tag
                UnityEngine.UI.Image keycapBg = CreateImage(
                    pickupRoot, "KeycapBadge",
                    assets != null ? assets.BarTac : null,
                    new Color(0.961f, 0.620f, 0.043f, 0.22f), sliced: assets != null && assets.BarTac != null, raycastTarget: false);
                SetAnchorPosSize(keycapBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(54f, -7f), new Vector2(24f, 22f));
                UnityEngine.UI.Image keycapLine = CreateImage(keycapBg.transform, "KeycapUnderline", null, TacOpsPalette.AccentAmber, sliced: false, raycastTarget: false);
                keycapLine.rectTransform.anchorMin = new Vector2(0f, 0f);
                keycapLine.rectTransform.anchorMax = new Vector2(1f, 0f);
                keycapLine.rectTransform.pivot = new Vector2(0.5f, 0f);
                keycapLine.rectTransform.sizeDelta = new Vector2(0f, 1.5f);

                TextMeshProUGUI keyTmp = CreateTmp(
                    keycapBg.transform, "KeycapText", assets, "F",
                    12.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 0f);
                keyTmp.fontStyle = FontStyles.Bold;
                AddHudShadow(keyTmp, 0.8f, -0.8f, 0.85f);
                StretchFull(keyTmp.rectTransform);
                pickupKeyText = keyTmp;

                TextMeshProUGUI pTitle = CreateTmp(
                    pickupRoot, "PickupTitleText", assets,
                    string.Empty,
                    15.0f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 0.55f, autoSize: true, minFontScale: 0.72f);
                pTitle.fontStyle = FontStyles.Bold;
                AddHudShadow(pTitle, 1.0f, -1.0f, 0.90f);
                SetAnchorPosSize(pTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(86f, -6f), new Vector2(256f, 24f));
                pickupTitleText = pTitle;

                pickupLaserDot = CreateImage(
                    pickupRoot, "PickupLaserDot",
                    assets != null ? assets.BlipDot : null,
                    TacOpsPalette.LaserBeamCrimson, sliced: false, raycastTarget: false);
                SetAnchorPosSize(pickupLaserDot.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-114f, -15f), new Vector2(6f, 6f));

                TextMeshProUGUI pLaserTxt = CreateTmp(
                    pickupRoot, "PickupLaserTag", assets,
                    TacOpsLoc.Get(LocKey.PickupTagNoLaser, GameLanguage.ZhCn),
                    11.5f, new Color(0.62f, 0.70f, 0.78f, 0.74f), TextAlignmentOptions.MidlineLeft, 0.4f, autoSize: true, minFontScale: 0.72f);
                pLaserTxt.fontStyle = FontStyles.Bold;
                AddHudShadow(pLaserTxt, 0.9f, -0.9f, 0.86f);
                SetAnchorPosSize(pLaserTxt.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-46f, -8f), new Vector2(62f, 20f));
                pickupLaserTagText = pLaserTxt;

                TextMeshProUGUI pSub = CreateTmp(
                    pickupRoot, "PickupSubText", assets,
                    string.Empty,
                    11.5f, new Color(0.76f, 0.83f, 0.90f, 0.82f), TextAlignmentOptions.Center, 0.65f, autoSize: true, minFontScale: 0.74f);
                AddHudShadow(pSub, 0.9f, -0.9f, 0.86f);
                SetAnchorPosSize(pSub.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 5f), new Vector2(360f, 17f));
                pickupSubText = pSub;

                TacOpsLayers.SetLayerRecursively(pickupRoot.gameObject, TacOpsLayers.UI);

                // Subtle non-intrusive Combat Toast (right above pickup prompt, y = 276px)
                DestroyChildSafe(hudRoot, "CombatToast");
                RectTransform toastRoot = CreateRect(hudRoot, "CombatToast");
                SetAnchorPosSize(toastRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 276f), new Vector2(540f, 30f));
                combatToastGroup = toastRoot.gameObject.AddComponent<CanvasGroup>();
                combatToastGroup.alpha = 0f;
                combatToastGroup.blocksRaycasts = false;
                combatToastGroup.interactable = false;

                combatToastBg = CreateImage(toastRoot, "ToastBg", null, new Color(0.035f, 0.052f, 0.078f, 0.68f), sliced: false, raycastTarget: false);
                StretchFull(combatToastBg.rectTransform);

                combatToastAccent = CreateImage(
                    toastRoot, "ToastAccent", null,
                    new Color(TacOpsPalette.AccentAmber.r, TacOpsPalette.AccentAmber.g, TacOpsPalette.AccentAmber.b, 0.78f),
                    sliced: false, raycastTarget: false);
                SetAnchorPosSize(combatToastAccent.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(124f, 1.5f));

                TextMeshProUGUI tTxt = CreateTmp(
                    toastRoot, "ToastText", assets,
                    string.Empty,
                    13.5f, new Color(0.98f, 0.91f, 0.74f, 0.98f), TextAlignmentOptions.Center, 0.6f, autoSize: true, minFontScale: 0.72f);
                tTxt.fontStyle = FontStyles.Bold;
                AddHudShadow(tTxt, 0.95f, -0.95f, 0.90f);
                StretchFull(tTxt.rectTransform, left: 26f, bottom: 2f, right: 26f, top: 1f);
                combatToastText = tTxt;

                TacOpsLayers.SetLayerRecursively(toastRoot.gameObject, TacOpsLayers.UI);

                // Keep pickup prompt & toast layered cleanly behind death overlay and scoreboard
                Transform deathVig = hudRoot.Find("DeathBloodVignette");
                if (deathVig != null)
                {
                    int targetIdx = deathVig.GetSiblingIndex();
                    pickupRoot.SetSiblingIndex(Mathf.Max(0, targetIdx));
                    toastRoot.SetSiblingIndex(Mathf.Max(0, targetIdx + 1));
                }
            }
        }

        /// <summary>
        /// Idempotently adds or refreshes the Tactical Laser Attachment ($150 / free in Full-Arsenal)
        /// card inside ArmoryShopCard's right utility column and updates the ArmorySubtitle binding
        /// without touching SettingsCard or GraphicsPerformanceStrip.
        /// </summary>
        public static TacOpsShellController.ArmoryCardSlot EnsurePhase19ArmoryLaserCard(
            RectTransform armoryCardRect,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            TacOpsShellController.ArmoryCardSlot[] existingCards,
            out TacOpsShellController.ArmoryCardSlot[] updatedCards)
        {
            updatedCards = existingCards ?? Array.Empty<TacOpsShellController.ArmoryCardSlot>();
            if (armoryCardRect == null || assets == null)
            {
                return null;
            }

            // Refresh ArmorySubtitle localized text & binding for 3-slot carry rule
            Transform subTf = armoryCardRect.Find("ArmorySubtitle");
            if (subTf != null)
            {
                TMP_Text subTmp = subTf.GetComponent<TMP_Text>();
                if (subTmp != null)
                {
                    subTmp.text = TacOpsLoc.Get(LocKey.ArmorySubtitle, TacOpsLoc.CurrentLanguage);
                    subTmp.enableAutoSizing = true;
                    subTmp.fontSizeMax = 13.5f;
                    subTmp.fontSizeMin = 9.0f;
                    AddOrUpdateBinding(bindings, subTmp, LocKey.ArmorySubtitle, 0.8f, 1.3f);
                }
            }

            Transform gearColTf = armoryCardRect.Find("ArmoryGearColumn");
            if (gearColTf == null)
            {
                return null;
            }

            RectTransform gearListRt = gearColTf.Find("GearList") as RectTransform;
            if (gearListRt == null)
            {
                return null;
            }

            SetAnchorPosSize(gearListRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -28f), new Vector2(352f, 446f));
            UnityEngine.UI.VerticalLayoutGroup gearVlg = gearListRt.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            if (gearVlg != null)
            {
                gearVlg.spacing = 6f;
            }

            // Remove any prior LaserAttachment card so repeated patching stays strictly idempotent
            DestroyChildSafe(gearListRt, $"ArmoryGear_{ArmoryItemId.LaserAttachment}");

            // Trim existing 4 gear cards cleanly from 94px -> 84px so all 5 fit with crisp spacing
            const float targetCardH = 84f;
            for (int i = 0; i < gearListRt.childCount; i++)
            {
                RectTransform childRt = gearListRt.GetChild(i) as RectTransform;
                if (childRt == null) continue;
                childRt.sizeDelta = new Vector2(352f, targetCardH);
                UnityEngine.UI.LayoutElement le = childRt.GetComponent<UnityEngine.UI.LayoutElement>();
                if (le != null)
                {
                    le.preferredHeight = targetCardH;
                    le.minHeight = targetCardH;
                }
                Transform descTf = childRt.Find("ItemDesc");
                if (descTf is RectTransform descRt)
                {
                    descRt.anchoredPosition = new Vector2(descRt.anchoredPosition.x, -35f);
                    descRt.sizeDelta = new Vector2(descRt.sizeDelta.x, 39f);
                }
            }

            // Build fresh Tactical Laser Attachment card and insert immediately after AmmoAndGrenades
            TacOpsShellController.ArmoryCardSlot laserSlot = BuildArmoryGearCard(
                gearListRt, assets, ArmoryItemId.LaserAttachment, cardHeight: targetCardH);
            if (laserSlot != null && laserSlot.Button != null)
            {
                int insertIdx = gearListRt.childCount > 1 ? 1 : 0;
                laserSlot.Button.transform.SetSiblingIndex(insertIdx);
                TacOpsLayers.SetLayerRecursively(laserSlot.Button.gameObject, TacOpsLayers.UI);
            }

            // Gently slide bottom Free Full-Arsenal Unlock block down 20px to clear 5th gear card
            if (gearColTf.Find("FreeUnlockDivider") is RectTransform divRt)
            {
                SetAnchorPosSize(divRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -480f), new Vector2(352f, 2f));
            }
            if (gearColTf.Find("FreeUnlockSectionHeader") is RectTransform hdrRt)
            {
                SetAnchorPosSize(hdrRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, -488f), new Vector2(348f, 18f));
            }
            if (gearColTf.Find("FreeUnlockAccentFrame") is RectTransform frameRt)
            {
                SetAnchorPosSize(frameRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(352f, 90f));
            }
            if (gearColTf.Find("BtnArmoryUnlockAll") is RectTransform unlockRt)
            {
                SetAnchorPosSize(unlockRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 7f), new Vector2(346f, 84f));
            }

            // Merge into serialized _armoryCards cleanly with zero stale/duplicate LaserAttachment entries
            List<TacOpsShellController.ArmoryCardSlot> merged = new List<TacOpsShellController.ArmoryCardSlot>((existingCards?.Length ?? 0) + 1);
            if (existingCards != null)
            {
                for (int i = 0; i < existingCards.Length; i++)
                {
                    TacOpsShellController.ArmoryCardSlot c = existingCards[i];
                    if (c == null || c.Button == null || c.ItemId == ArmoryItemId.LaserAttachment)
                    {
                        continue;
                    }
                    merged.Add(c);
                }
            }
            if (laserSlot != null)
            {
                merged.Add(laserSlot);
            }
            updatedCards = merged.ToArray();
            return laserSlot;
        }

        private static void DestroyChildSafe(Transform parent, string childName)
        {
            if (parent == null) return;
            Transform child = parent.Find(childName);
            if (child == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(child.gameObject);
            else UnityEngine.Object.DestroyImmediate(child.gameObject);
        }

        private static void AddOrUpdateBinding(
            List<LocalizedTextBinding> bindings,
            TMP_Text target,
            LocKey key,
            float zhSpacing,
            float enSpacing)
        {
            if (bindings == null || target == null) return;
            LocalizedTextBinding entry = new LocalizedTextBinding
            {
                Target = target,
                Key = key,
                ZhCharSpacing = zhSpacing,
                EnCharSpacing = enSpacing
            };
            for (int i = 0; i < bindings.Count; i++)
            {
                if (ReferenceEquals(bindings[i].Target, target))
                {
                    bindings[i] = entry;
                    return;
                }
            }
            bindings.Add(entry);
        }

        private static void BuildSettingsSectionHeader(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            LocKey labelKey,
            Color accentColor,
            float topSpacer = 0f)
        {
            float totalH = 22f + topSpacer;
            RectTransform rt = CreateRect(parent, name);
            rt.sizeDelta = new Vector2(556f, totalH);
            UnityEngine.UI.LayoutElement le = rt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = totalH;
            le.minHeight = totalH;

            UnityEngine.UI.Image pip = CreateImage(rt, "Pip", assets.BarTac, accentColor, sliced: false);
            SetAnchorPosSize(pip.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(2f, 4f), new Vector2(4f, 14f));

            TextMeshProUGUI hdr = CreateLocTmp(
                rt, "Label", assets, bindings, labelKey,
                13f, accentColor, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.8f, enCharSpacing: 3.0f, autoSize: true, minFontScale: 0.76f);
            hdr.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(hdr.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(12f, 1f), new Vector2(540f, 20f));
        }

        /// <summary>
        /// Idempotently inserts the optional "Short RMB Tactical Stance" (default OFF, [N] key default)
        /// toggle row at the bottom of the left Settings column while compacting left rows to 44px
        /// (543px total height, flush with the 542px right column above GraphicsPerformanceStrip).
        /// </summary>
        public static void EnsureShortRmbTacStanceRowOnCard(
            RectTransform settingsCardRect,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            out UnityEngine.UI.Toggle shortRmbToggle,
            out TMP_Text shortRmbStateText,
            out UnityEngine.UI.Image shortRmbCheckBg)
        {
            shortRmbToggle = null;
            shortRmbStateText = null;
            shortRmbCheckBg = null;
            if (settingsCardRect == null || assets == null) return;

            Transform leftRowsTr = settingsCardRect.Find("SettingRows");
            if (leftRowsTr == null) return;

            const string rowName = "Row_ShortRmbTacStance";
            Transform oldRow = leftRowsTr.Find(rowName);
            if (oldRow != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(oldRow.gameObject);
                else UnityEngine.Object.DestroyImmediate(oldRow.gameObject);
            }

            const float colW = 556f;
            const float compactRowH = 44f;

            UnityEngine.UI.VerticalLayoutGroup vlg = leftRowsTr.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.spacing = 5f;
            }

            for (int i = 0; i < leftRowsTr.childCount; i++)
            {
                Transform child = leftRowsTr.GetChild(i);
                if (child == null) continue;
                RectTransform crt = child as RectTransform;
                UnityEngine.UI.LayoutElement cle = child.GetComponent<UnityEngine.UI.LayoutElement>();
                if (child.name.StartsWith("Row_", System.StringComparison.Ordinal))
                {
                    if (crt != null) crt.sizeDelta = new Vector2(crt.sizeDelta.x, compactRowH);
                    if (cle != null)
                    {
                        cle.preferredHeight = compactRowH;
                        cle.minHeight = compactRowH;
                    }
                }
                else if (child.name == "Header_Controls")
                {
                    const float hdrH = 26f;
                    if (crt != null) crt.sizeDelta = new Vector2(crt.sizeDelta.x, hdrH);
                    if (cle != null)
                    {
                        cle.preferredHeight = hdrH;
                        cle.minHeight = hdrH;
                    }
                }
            }

            shortRmbToggle = BuildToggleRow(
                leftRowsTr,
                rowName,
                assets,
                bindings,
                LocKey.SettingShortRmbTacStance,
                initialOn: false,
                out shortRmbStateText,
                out shortRmbCheckBg,
                colW,
                compactRowH,
                LocKey.StateOn,
                LocKey.StateOff);
        }

        /// <summary>
        /// Idempotently builds or replaces the bottom full-width Graphics &amp; Performance strip
        /// (Quality Preset: Low/Balanced/Ultra + FPS Limit: 60/90/120/144/VSync/Max) on SettingsCard.
        /// Works both during fresh UI assembly and when patching already-baked scenes in Editor.
        /// </summary>
        public static void EnsureGraphicsSettingsStripOnCard(
            RectTransform settingsCardRect,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            out UnityEngine.UI.Button[] qualityBtns,
            out TacOpsTactileButton[] qualityTacs,
            out UnityEngine.UI.Button[] fpsBtns,
            out TacOpsTactileButton[] fpsTacs)
        {
            if (settingsCardRect != null && settingsCardRect.sizeDelta.y < 840f)
            {
                settingsCardRect.sizeDelta = new Vector2(settingsCardRect.sizeDelta.x, 842f);
            }

            const string stripName = "GraphicsPerformanceStrip";
            Transform oldStrip = settingsCardRect != null ? settingsCardRect.Find(stripName) : null;
            if (oldStrip != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(oldStrip.gameObject);
                else UnityEngine.Object.DestroyImmediate(oldStrip.gameObject);
            }

            const float fullW = 1144f;
            const float colW = 556f;
            const float rowH = 48f;

            RectTransform strip = CreateRect(settingsCardRect, stripName);
            SetAnchorPosSize(strip, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -660f), new Vector2(fullW, 88f));

            UnityEngine.UI.Image topDiv = CreateImage(strip, "GraphicsTopDivider", assets.BarTac, DividerTint);
            SetAnchorPosSize(topDiv.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(fullW, 1.5f));

            UnityEngine.UI.Image hdrTick = CreateImage(strip, "HeaderTick", assets.BarTac, TacOpsPalette.AccentAmber);
            SetAnchorPosSize(hdrTick.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -12f), new Vector2(4f, 16f));

            TextMeshProUGUI hdr = CreateLocTmp(
                strip, "Header_Graphics", assets, bindings, LocKey.SettingsSecGraphics,
                13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.0f, enCharSpacing: 3.6f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(hdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -10f), new Vector2(540f, 20f));

            // Left row: Quality Preset (流畅 / 均衡 / 极致)
            UnityEngine.UI.Image qBg = CreateImage(strip, "Row_GraphicsQuality", assets.BarTac, RecessedTileTint, sliced: true);
            SetAnchorPosSize(qBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -36f), new Vector2(colW, rowH));

            TextMeshProUGUI qLbl = CreateLocTmp(
                qBg.transform, "Label", assets, bindings, LocKey.SettingGraphicsQuality,
                16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.4f, enCharSpacing: 2.0f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(qLbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(168f, 30f));

            const float qGap = 6f;
            float qBtnW = Mathf.Floor((colW - 194f - 16f - qGap * 2f) / 3f);
            float btnH = Mathf.Max(28f, rowH - 16f);
            float yTop = -Mathf.Round((rowH - btnH) * 0.5f);

            LocKey[] qKeys = { LocKey.QualityPresetLow, LocKey.QualityPresetBalanced, LocKey.QualityPresetUltra };
            string[] qNames = { "BtnQualityLow", "BtnQualityBalanced", "BtnQualityUltra" };
            qualityBtns = new UnityEngine.UI.Button[3];
            qualityTacs = new TacOpsTactileButton[3];
            for (int i = 0; i < 3; i++)
            {
                qualityBtns[i] = BuildMapOptionButton(
                    qBg.transform, qNames[i], assets, bindings,
                    qKeys[i], new Vector2(194f + (qBtnW + qGap) * i, yTop), new Vector2(qBtnW, btnH),
                    defaultHighlight: i == UserSettingsData.GraphicsPresetBalanced, out qualityTacs[i]);
            }

            // Right row: FPS Limit (60 / 90 / 120 / 144 / 同步 / 无限)
            UnityEngine.UI.Image fBg = CreateImage(strip, "Row_FpsLimit", assets.BarTac, RecessedTileTint, sliced: true);
            SetAnchorPosSize(fBg.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -36f), new Vector2(colW, rowH));

            TextMeshProUGUI fLbl = CreateLocTmp(
                fBg.transform, "Label", assets, bindings, LocKey.SettingFpsLimit,
                16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.4f, enCharSpacing: 2.0f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(fLbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(132f, 30f));

            int[] fpsOpts = UserSettingsData.FpsLimitOptions;
            fpsBtns = new UnityEngine.UI.Button[fpsOpts.Length];
            fpsTacs = new TacOpsTactileButton[fpsOpts.Length];
            const float fStartX = 152f;
            const float fGap = 4f;
            float fBtnW = Mathf.Floor((colW - fStartX - 14f - fGap * (fpsOpts.Length - 1)) / fpsOpts.Length);
            for (int i = 0; i < fpsOpts.Length; i++)
            {
                int val = fpsOpts[i];
                bool isDefault = val == UserSettingsData.FpsLimitVSync;
                Vector2 pos = new Vector2(fStartX + (fBtnW + fGap) * i, yTop);
                Vector2 sz = new Vector2(fBtnW, btnH);
                if (val == UserSettingsData.FpsLimitVSync)
                {
                    fpsBtns[i] = BuildMapOptionButton(
                        fBg.transform, "BtnFps_VSync", assets, bindings,
                        LocKey.FpsLimitVSync, pos, sz, defaultHighlight: isDefault, out fpsTacs[i]);
                }
                else if (val == UserSettingsData.FpsLimitUnlimited)
                {
                    fpsBtns[i] = BuildMapOptionButton(
                        fBg.transform, "BtnFps_Max", assets, bindings,
                        LocKey.FpsLimitUnlimited, pos, sz, defaultHighlight: isDefault, out fpsTacs[i]);
                }
                else
                {
                    fpsBtns[i] = BuildRawOptionButton(
                        fBg.transform, $"BtnFps_{val}", assets,
                        val.ToString(), pos, sz, defaultHighlight: isDefault, out fpsTacs[i]);
                }
            }
        }

        private static void BuildCrosshairStyleRow(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            float rowWidth,
            float rowHeight,
            out UnityEngine.UI.Button classicBtn, out TacOpsTactileButton classicTac,
            out UnityEngine.UI.Button dotBtn, out TacOpsTactileButton dotTac,
            out UnityEngine.UI.Button compactBtn, out TacOpsTactileButton compactTac)
        {
            UnityEngine.UI.Image rowBg = CreateImage(parent, name, assets.BarTac, RecessedTileTint, sliced: true);
            rowBg.rectTransform.sizeDelta = new Vector2(rowWidth, rowHeight);
            UnityEngine.UI.LayoutElement le = rowBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = rowHeight;
            le.minHeight = rowHeight;

            TextMeshProUGUI lbl = CreateLocTmp(
                rowBg.transform, "Label", assets, bindings, LocKey.SettingCrosshairStyle,
                16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.4f, enCharSpacing: 2.0f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(170f, 30f));

            const float gap = 6f;
            float btnW = Mathf.Floor((rowWidth - 194f - 16f - gap * 2f) / 3f);
            float btnH = Mathf.Max(28f, rowHeight - 16f);
            float yTop = -Mathf.Round((rowHeight - btnH) * 0.5f);

            classicBtn = BuildMapOptionButton(
                rowBg.transform, "BtnCrosshairClassic", assets, bindings,
                LocKey.CrosshairStyleClassic, new Vector2(194f, yTop), new Vector2(btnW, btnH),
                defaultHighlight: true, out classicTac);
            dotBtn = BuildMapOptionButton(
                rowBg.transform, "BtnCrosshairDot", assets, bindings,
                LocKey.CrosshairStyleDot, new Vector2(194f + (btnW + gap), yTop), new Vector2(btnW, btnH),
                defaultHighlight: false, out dotTac);
            compactBtn = BuildMapOptionButton(
                rowBg.transform, "BtnCrosshairCompact", assets, bindings,
                LocKey.CrosshairStyleCompact, new Vector2(194f + (btnW + gap) * 2f, yTop), new Vector2(btnW, btnH),
                defaultHighlight: false, out compactTac);
        }

        private static void BuildSettingsCrosshairPreviewStrip(
            Transform parent,
            TacOpsUiAssetsSO assets,
            float rowWidth,
            float rowHeight,
            out UnityEngine.UI.Image previewDot,
            out UnityEngine.UI.Image[] previewProngs,
            out TMP_Text previewLabel)
        {
            UnityEngine.UI.Image strip = CreateImage(parent, "SettingsCrosshairPreview", assets.BarTac, new Color(0.044f, 0.066f, 0.098f, 0.95f), sliced: true);
            strip.rectTransform.sizeDelta = new Vector2(rowWidth, rowHeight);
            UnityEngine.UI.LayoutElement le = strip.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = rowHeight;
            le.minHeight = rowHeight;

            RectTransform center = CreateRect(strip.transform, "PreviewCenter");
            SetAnchorPosSize(center, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(68f, 0f), Vector2.zero);

            previewDot = CreateImage(center, "PrevDot", assets.CrosshairDot, TacOpsPalette.ReticleCrimson);
            SetAnchorPosSize(previewDot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8f, 8f));

            previewProngs = new UnityEngine.UI.Image[4];
            previewProngs[0] = CreateImage(center, "PrevTop", assets.CrosshairBar, TacOpsPalette.HudTextPrimary);
            SetAnchorPosSize(previewProngs[0].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 12f), new Vector2(20f, 4.2f));
            previewProngs[0].rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            previewProngs[1] = CreateImage(center, "PrevBottom", assets.CrosshairBar, TacOpsPalette.HudTextPrimary);
            SetAnchorPosSize(previewProngs[1].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, -12f), new Vector2(20f, 4.2f));
            previewProngs[1].rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);

            previewProngs[2] = CreateImage(center, "PrevLeft", assets.CrosshairBar, TacOpsPalette.HudTextPrimary);
            SetAnchorPosSize(previewProngs[2].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(20f, 4.2f));

            previewProngs[3] = CreateImage(center, "PrevRight", assets.CrosshairBar, TacOpsPalette.HudTextPrimary);
            SetAnchorPosSize(previewProngs[3].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(20f, 4.2f));

            previewLabel = CreateTmp(
                strip.transform, "PreviewSummaryLabel", assets,
                $"{TacOpsLoc.Get(LocKey.CrosshairStyleClassic, GameLanguage.ZhCn)} \u00B7 1.00x \u00B7 90%",
                14.5f, new Color(0.80f, 0.87f, 0.94f, 0.96f), TextAlignmentOptions.MidlineRight, 1.0f, autoSize: true, minFontScale: 0.76f);
            previewLabel.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(previewLabel.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(rowWidth - 150f, 28f));
        }

        private static UnityEngine.UI.Button BuildLanguageCycleRow(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            LocKey labelKey,
            out TMP_Text valueText,
            float rowWidth = 788f,
            float rowHeight = 52f)
        {
            bool compact = rowWidth < 640f;
            UnityEngine.UI.Image rowBg = CreateImage(parent, name, assets.BarTac, RecessedTileTint, sliced: true);
            rowBg.rectTransform.sizeDelta = new Vector2(rowWidth, rowHeight);
            UnityEngine.UI.LayoutElement le = rowBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = rowHeight;
            le.minHeight = rowHeight;

            TextMeshProUGUI lbl = CreateLocTmp(
                rowBg.transform, "Label", assets, bindings, labelKey,
                compact ? 16f : 18.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: compact ? 1.4f : 2.0f, enCharSpacing: compact ? 2.0f : 2.8f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(compact ? 16f : 22f, 0f), new Vector2(compact ? 162f : 256f, 32f));

            GameObject btnGo = new GameObject("LanguageCycleButton", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            btnGo.transform.SetParent(rowBg.transform, false);
            RectTransform bRt = (RectTransform)btnGo.transform;
            SetAnchorPosSize(bRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(compact ? 186f : 288f, 0f), new Vector2(compact ? 222f : 246f, compact ? 32f : 36f));

            UnityEngine.UI.Image btnBg = btnGo.GetComponent<UnityEngine.UI.Image>();
            btnBg.sprite = assets.ButtonTac;
            btnBg.type = UnityEngine.UI.Image.Type.Sliced;
            btnBg.raycastTarget = true;

            UnityEngine.UI.Button btn = btnGo.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = btnBg;

            UnityEngine.UI.Image accent = CreateImage(btnGo.transform, "AccentBar", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.14f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.86f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(4f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(5f, 0f);

            TextMeshProUGUI btnLbl = CreateLocTmp(
                btnGo.transform, "Label", assets, bindings, LocKey.SettingLanguageButtonLabel,
                compact ? 14.5f : 16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center,
                zhCharSpacing: 1.0f, enCharSpacing: 1.0f, autoSize: true, minFontScale: 0.74f);
            StretchFull(btnLbl.rectTransform, left: 14f, bottom: 1f, right: 10f, top: 1f);

            TacOpsTactileButton tactile = btnGo.GetComponent<TacOpsTactileButton>();
            tactile.Configure(btnBg, accent, btnLbl, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);

            valueText = CreateTmp(
                rowBg.transform, "LanguageValueText", assets,
                TacOpsLoc.Get(LocKey.LanguageZhCnName, GameLanguage.ZhCn),
                compact ? 15.5f : 18f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 1.2f, autoSize: true, minFontScale: 0.76f);
            valueText.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(valueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(compact ? -16f : -22f, 0f), new Vector2(compact ? 118f : 148f, 32f));

            return btn;
        }

        private static UnityEngine.UI.Slider BuildSliderRow(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            LocKey labelKey,
            float minVal,
            float maxVal,
            float initialVal,
            bool wholeNumbers,
            out TMP_Text valueText,
            float rowWidth = 788f,
            float rowHeight = 52f)
        {
            bool compact = rowWidth < 640f;
            UnityEngine.UI.Image rowBg = CreateImage(parent, name, assets.BarTac, RecessedTileTint, sliced: true);
            rowBg.rectTransform.sizeDelta = new Vector2(rowWidth, rowHeight);
            UnityEngine.UI.LayoutElement le = rowBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = rowHeight;
            le.minHeight = rowHeight;

            TextMeshProUGUI lbl = CreateLocTmp(
                rowBg.transform, "Label", assets, bindings, labelKey,
                compact ? 16f : 18.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: compact ? 1.3f : 1.8f, enCharSpacing: compact ? 1.8f : 2.6f, autoSize: true, minFontScale: 0.74f);
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(compact ? 16f : 22f, 0f), new Vector2(compact ? 186f : 256f, 32f));

            // Slider widget
            GameObject sliderGo = new GameObject("Slider", typeof(RectTransform), typeof(UnityEngine.UI.Slider));
            sliderGo.transform.SetParent(rowBg.transform, false);
            RectTransform sliderRt = (RectTransform)sliderGo.transform;
            float sliderX = compact ? 210f : 288f;
            float sliderW = compact ? (rowWidth - 210f - 96f) : 372f;
            SetAnchorPosSize(sliderRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(sliderX, 0f), new Vector2(sliderW, 26f));

            UnityEngine.UI.Image trackBg = CreateImage(sliderRt, "Background", assets.BarTac, ArmoryStatTrackTint, sliced: true, raycastTarget: true);
            trackBg.rectTransform.anchorMin = new Vector2(0f, 0.32f);
            trackBg.rectTransform.anchorMax = new Vector2(1f, 0.68f);
            trackBg.rectTransform.offsetMin = Vector2.zero;
            trackBg.rectTransform.offsetMax = Vector2.zero;

            RectTransform fillArea = CreateRect(sliderRt, "FillArea");
            fillArea.anchorMin = new Vector2(0f, 0.32f);
            fillArea.anchorMax = new Vector2(1f, 0.68f);
            fillArea.offsetMin = Vector2.zero;
            fillArea.offsetMax = Vector2.zero;

            UnityEngine.UI.Image fillImg = CreateImage(fillArea, "Fill", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            StretchFull(fillImg.rectTransform);

            RectTransform handleArea = CreateRect(sliderRt, "HandleSlideArea");
            StretchFull(handleArea, left: 8f, bottom: 0f, right: 8f, top: 0f);

            UnityEngine.UI.Image handleImg = CreateImage(handleArea, "Handle", assets.BarTac, TacOpsPalette.HudTextPrimary, sliced: true, raycastTarget: true);
            handleImg.rectTransform.sizeDelta = new Vector2(16f, 22f);

            UnityEngine.UI.Slider slider = sliderGo.GetComponent<UnityEngine.UI.Slider>();
            slider.fillRect = fillImg.rectTransform;
            slider.handleRect = handleImg.rectTransform;
            slider.targetGraphic = handleImg;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = minVal;
            slider.maxValue = maxVal;
            slider.wholeNumbers = wholeNumbers;
            slider.SetValueWithoutNotify(initialVal);

            UnityEngine.UI.ColorBlock cb = slider.colors;
            cb.normalColor = TacOpsPalette.HudTextPrimary;
            cb.highlightedColor = TacOpsPalette.AccentAmber;
            cb.pressedColor = TacOpsPalette.FriendlyCyan;
            cb.selectedColor = TacOpsPalette.AccentAmber;
            slider.colors = cb;

            valueText = CreateTmp(rowBg.transform, "ValueText", assets, initialVal.ToString("0.00"), compact ? 16.5f : 19f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 1.0f);
            valueText.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(valueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(compact ? -16f : -22f, 0f), new Vector2(compact ? 72f : 96f, 32f));

            return slider;
        }

        private static UnityEngine.UI.Toggle BuildToggleRow(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            LocKey labelKey,
            bool initialOn,
            out TMP_Text stateText,
            out UnityEngine.UI.Image checkBg,
            float rowWidth = 788f,
            float rowHeight = 52f,
            LocKey onLabelKey = LocKey.StateOn,
            LocKey offLabelKey = LocKey.StateOff)
        {
            bool compact = rowWidth < 640f;
            UnityEngine.UI.Image rowBg = CreateImage(parent, name, assets.BarTac, RecessedTileTint, sliced: true);
            rowBg.rectTransform.sizeDelta = new Vector2(rowWidth, rowHeight);
            UnityEngine.UI.LayoutElement le = rowBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = rowHeight;
            le.minHeight = rowHeight;

            TextMeshProUGUI lbl = CreateLocTmp(
                rowBg.transform, "Label", assets, bindings, labelKey,
                compact ? 16f : 18.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: compact ? 1.3f : 1.8f, enCharSpacing: compact ? 1.8f : 2.6f, autoSize: true, minFontScale: 0.74f);
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(compact ? 16f : 22f, 0f), new Vector2(compact ? 228f : 256f, 32f));

            bool isHoldTogglePair = offLabelKey == LocKey.InputModeHold || offLabelKey == LocKey.PillHold;
            LocKey pillOnKey = isHoldTogglePair ? LocKey.PillToggle : LocKey.PillOn;
            LocKey pillOffKey = isHoldTogglePair ? LocKey.PillHold : LocKey.PillOff;

            GameObject toggleGo = new GameObject("Toggle", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Toggle));
            toggleGo.transform.SetParent(rowBg.transform, false);
            RectTransform tRt = (RectTransform)toggleGo.transform;
            SetAnchorPosSize(tRt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(compact ? -14f : -20f, 0f), new Vector2(compact ? 148f : 164f, compact ? 30f : 34f));

            Color inactiveBg = isHoldTogglePair
                ? new Color(0.10f, 0.24f, 0.34f, 0.95f)
                : new Color(0.16f, 0.21f, 0.28f, 0.94f);

            checkBg = toggleGo.GetComponent<UnityEngine.UI.Image>();
            checkBg.sprite = assets.BarTac;
            checkBg.type = UnityEngine.UI.Image.Type.Sliced;
            checkBg.color = initialOn ? TacOpsPalette.AccentAmber : inactiveBg;
            checkBg.raycastTarget = true;

            UnityEngine.UI.Image checkMark = CreateImage(toggleGo.transform, "CheckMark", assets.BarTac, TacOpsPalette.ShadowSlate, sliced: true);
            SetAnchorPosSize(checkMark.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(10f, 14f));

            // Direct state text INSIDE the clickable pill (ON / OFF / HOLD / TOGGLE — zero clunky "CHANGE" text!)
            Color initialStateColor = initialOn
                ? TacOpsPalette.ShadowSlate
                : (isHoldTogglePair ? new Color(0.84f, 0.96f, 1.00f, 1f) : new Color(0.82f, 0.87f, 0.93f, 0.95f));
            stateText = CreateTmp(
                toggleGo.transform, "StateText", assets,
                TacOpsLoc.Get(initialOn ? pillOnKey : pillOffKey, GameLanguage.ZhCn),
                compact ? 15f : 16.5f, initialStateColor, TextAlignmentOptions.Center, 1.4f, autoSize: true, minFontScale: 0.78f);
            stateText.fontStyle = FontStyles.Bold;
            StretchFull(stateText.rectTransform, left: 24f, bottom: 0f, right: 10f, top: 0f);

            UnityEngine.UI.Toggle toggle = toggleGo.GetComponent<UnityEngine.UI.Toggle>();
            toggle.targetGraphic = checkBg;
            toggle.graphic = checkMark;
            toggle.SetIsOnWithoutNotify(initialOn);

            return toggle;
        }

        private static TMP_Text BuildAarStatTile(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            Vector2 pos,
            LocKey captionKey,
            string initialValue)
        {
            return BuildAarStatTile(parent, name, assets, bindings, pos, captionKey, initialValue, out _);
        }

        private static TMP_Text BuildAarStatTile(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            Vector2 pos,
            LocKey captionKey,
            string initialValue,
            out RectTransform tileRect)
        {
            UnityEngine.UI.Image tile = CreateImage(parent, name, assets.PanelChamfer, RecessedTileTint, sliced: true);
            tileRect = tile.rectTransform;
            SetAnchorPosSize(tileRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(266f, 110f));

            TextMeshProUGUI cap = CreateLocTmp(
                tile.transform, "Caption", assets, bindings, captionKey,
                15f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.0f, enCharSpacing: 4.0f);
            SetAnchorPosSize(cap.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -15f), new Vector2(226f, 22f));

            TextMeshProUGUI val = CreateTmp(tile.transform, "Value", assets, initialValue, 36f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.2f);
            SetAnchorPosSize(val.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 16f), new Vector2(230f, 46f));

            return val;
        }

        private static void AddHudShadow(TMP_Text text, float offsetX = 1.1f, float offsetY = -1.1f, float alpha = 0.88f)
        {
            if (text == null) return;
            UnityEngine.UI.Shadow shadow = text.gameObject.AddComponent<UnityEngine.UI.Shadow>();
            shadow.effectColor = new Color(HudTextShadowColor.r, HudTextShadowColor.g, HudTextShadowColor.b, alpha);
            shadow.effectDistance = new Vector2(offsetX, offsetY);
            shadow.useGraphicAlpha = true;
        }

        private static bool TryGetCardinalLocKey(int normDeg, out LocKey key)
        {
            switch (normDeg)
            {
                case 0:   key = LocKey.CompassN;  return true;
                case 45:  key = LocKey.CompassNE; return true;
                case 90:  key = LocKey.CompassE;  return true;
                case 135: key = LocKey.CompassSE; return true;
                case 180: key = LocKey.CompassS;  return true;
                case 225: key = LocKey.CompassSW; return true;
                case 270: key = LocKey.CompassW;  return true;
                case 315: key = LocKey.CompassNW; return true;
                default:  key = LocKey.CompassN;  return false;
            }
        }
    }
}

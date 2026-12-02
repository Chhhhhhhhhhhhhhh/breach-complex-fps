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

        // Daylight-hardened translucent backing palette (#0B1018 @ 82%-88% alpha for bright sky & sunlit concrete contrast)
        private static readonly Color PanelTintDefault          = new Color(0.90f, 0.93f, 0.98f, 0.96f);
        private static readonly Color PanelTintHud              = new Color(0.84f, 0.88f, 0.94f, 0.96f);
        private static readonly Color DaylightHudBacking        = new Color(0.043f, 0.063f, 0.094f, 0.84f); // #0B1018 @ 84%
        private static readonly Color DaylightCompassBacking    = new Color(0.043f, 0.063f, 0.094f, 0.82f); // #0B1018 @ 82%
        private static readonly Color DaylightObjectiveBacking  = new Color(0.043f, 0.063f, 0.094f, 0.84f); // #0B1018 @ 84%
        private static readonly Color DaylightTitleRailBacking  = new Color(0.043f, 0.063f, 0.094f, 0.86f); // #0B1018 @ 86%
        private static readonly Color DaylightKillFeedBacking   = new Color(0.043f, 0.063f, 0.094f, 0.88f); // #0B1018 @ 88%
        private static readonly Color RecessedTileTint          = new Color(0.075f, 0.105f, 0.145f, 0.90f);
        private static readonly Color DividerTint               = new Color(0.28f, 0.37f, 0.48f, 0.60f);
        private static readonly Color TrackTint                 = new Color(0.06f, 0.09f, 0.13f, 0.94f);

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
            if (assets.FontAsset != null)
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
                tmp.fontSizeMin = Mathf.Max(10f, Mathf.Round(fontSize * minFontScale));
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

            // --- E. Top-Center Bearing Compass & Wave Header ---
            RectTransform topHeader = CreateRect(root, "TopCompassAndWaveHeader");
            SetAnchorPosSize(topHeader, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(620f, 128f));

            UnityEngine.UI.Image compassCard = CreateImage(topHeader, "CompassCard", assets.PanelChamfer, PanelTintHud, sliced: true);
            SetAnchorPosSize(compassCard.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(584f, 42f));
            AddDaylightInsetBacking(compassCard.transform, assets, DaylightCompassBacking, inset: 3f);

            RectTransform compassViewport = CreateRect(compassCard.transform, "CompassViewport");
            SetAnchorPosSize(compassViewport, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(532f, 38f));
            compassViewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();

            const float pxPerDeg = 3.6f;
            RectTransform compassTrack = CreateRect(compassViewport, "CompassStripTrack");
            SetAnchorPosSize(compassTrack, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f * pxPerDeg, 36f));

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
                        : (isMajor ? TacOpsPalette.HudTextPrimary : new Color(0.76f, 0.82f, 0.89f, 0.95f));
                    TextMeshProUGUI t = CreateLocTmp(
                        compassTrack, $"Card_{deg}", assets, hudBindings, cardKey,
                        isMajor ? 19f : 15f,
                        lblCol,
                        TextAlignmentOptions.Center,
                        zhCharSpacing: 0.4f,
                        enCharSpacing: 1.5f);
                    SetAnchorPosSize(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(52f, 28f));
                }
                else
                {
                    UnityEngine.UI.Image tick = CreateImage(compassTrack, $"Tick_{deg}", assets.BarTac, new Color(0.62f, 0.72f, 0.84f, 0.65f));
                    SetAnchorPosSize(tick.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, -4f), new Vector2(2f, 10f));
                }
            }

            // Compass hostile gunfire blip pool (8)
            RectTransform compassBlipRoot = CreateRect(compassViewport, "CompassHostileBlips");
            StretchFull(compassBlipRoot);
            UnityEngine.UI.Image[] compassBlips = new UnityEngine.UI.Image[8];
            for (int i = 0; i < compassBlips.Length; i++)
            {
                UnityEngine.UI.Image b = CreateImage(compassBlipRoot, $"HostileCompassBlip_{i}", assets.BlipDot, TacOpsPalette.ThreatCrimson);
                SetAnchorPosSize(b.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(15f, 15f));
                b.gameObject.SetActive(false);
                compassBlips[i] = b;
            }

            // Center pointer chevron & numeric bearing readout
            UnityEngine.UI.Image centerPtr = CreateImage(compassCard.transform, "CenterPointer", assets.BlipTriangle, TacOpsPalette.AccentAmber);
            SetAnchorPosSize(centerPtr.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -2f), new Vector2(12f, 10f));
            centerPtr.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);

            UnityEngine.UI.Image bearingPill = CreateImage(topHeader, "BearingPill", assets.BarTac, new Color(0.043f, 0.063f, 0.094f, 0.92f), sliced: true);
            SetAnchorPosSize(bearingPill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(66f, 22f));
            TextMeshProUGUI bearingText = CreateTmp(bearingPill.transform, "BearingText", assets, "000\u00B0", 15f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.5f);
            StretchFull(bearingText.rectTransform);

            // Compact Wave / Hostiles / Score badge row
            RectTransform waveRow = CreateRect(topHeader, "WaveTelemetryRow");
            SetAnchorPosSize(waveRow, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -66f), new Vector2(584f, 34f));

            UnityEngine.UI.Image waveCard = CreateImage(waveRow, "WaveBadge", assets.PanelChamfer, PanelTintHud, sliced: true);
            SetAnchorPosSize(waveCard.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(166f, 34f));
            AddDaylightInsetBacking(waveCard.transform, assets, DaylightHudBacking, inset: 3f);
            TextMeshProUGUI waveBadgeText = CreateTmp(
                waveCard.transform, "WaveText", assets,
                TacOpsLoc.Format(LocKey.HudWaveFormat, 1, 5),
                17f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.8f, autoSize: true, minFontScale: 0.76f);
            StretchFull(waveBadgeText.rectTransform, 10f, 2f, 10f, 2f);

            UnityEngine.UI.Image hostilesCard = CreateImage(waveRow, "HostilesBadge", assets.PanelChamfer, PanelTintHud, sliced: true);
            SetAnchorPosSize(hostilesCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(214f, 34f));
            AddDaylightInsetBacking(hostilesCard.transform, assets, DaylightHudBacking, inset: 3f);
            TextMeshProUGUI hostilesBadgeText = CreateTmp(
                hostilesCard.transform, "HostilesText", assets,
                TacOpsLoc.Format(LocKey.HudHostilesFormat, 5),
                17f, TacOpsPalette.ThreatCrimson, TextAlignmentOptions.Center, 1.8f, autoSize: true, minFontScale: 0.76f);
            StretchFull(hostilesBadgeText.rectTransform, 10f, 2f, 10f, 2f);

            UnityEngine.UI.Image scoreCard = CreateImage(waveRow, "ScoreBadge", assets.PanelChamfer, PanelTintHud, sliced: true);
            SetAnchorPosSize(scoreCard.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(184f, 34f));
            AddDaylightInsetBacking(scoreCard.transform, assets, DaylightHudBacking, inset: 3f);
            TextMeshProUGUI scoreBadgeText = CreateTmp(
                scoreCard.transform, "ScoreText", assets,
                TacOpsLoc.Format(LocKey.HudScoreFormat, 0),
                17f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 1.6f, autoSize: true, minFontScale: 0.76f);
            StretchFull(scoreBadgeText.rectTransform, 10f, 2f, 10f, 2f);

            // Phase 10A Unified Live FFA Telemetry Strip (replaces Wave badges cleanly when FFA is active)
            UnityEngine.UI.Image ffaTopBarBg = CreateImage(topHeader, "FfaTopTelemetryBar", assets.PanelChamfer, PanelTintHud, sliced: true);
            SetAnchorPosSize(ffaTopBarBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -66f), new Vector2(736f, 34f));
            AddDaylightInsetBacking(ffaTopBarBg.transform, assets, DaylightHudBacking, inset: 3f);
            TextMeshProUGUI ffaTopBarText = CreateTmp(
                ffaTopBarBg.transform, "FfaTelemetryText", assets,
                TacOpsLoc.Format(LocKey.FfaTopBarFormat, 0, 0, TacOpsMatchSettings.DefaultBotCount, TacOpsMatchSettings.DefaultBotCount, TacOpsLoc.GetDifficultyName(TacOpsMatchSettings.DefaultDifficulty)),
                17f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 1.2f, autoSize: true, minFontScale: 0.72f);
            ffaTopBarText.fontStyle = FontStyles.Bold;
            StretchFull(ffaTopBarText.rectTransform, 14f, 2f, 14f, 2f);
            ffaTopBarBg.gameObject.SetActive(false);

            UnityEngine.UI.Image objectivePill = CreateImage(topHeader, "ObjectiveSubPill", assets.BarTac, DaylightObjectiveBacking, sliced: true);
            SetAnchorPosSize(objectivePill.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -104f), new Vector2(560f, 28f));

            UnityEngine.UI.Image objLeftTick = CreateImage(objectivePill.transform, "LeftTick", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(objLeftTick.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(6f, 0f), new Vector2(3f, 14f));
            UnityEngine.UI.Image objRightTick = CreateImage(objectivePill.transform, "RightTick", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(objRightTick.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(3f, 14f));

            TextMeshProUGUI objectiveSubText = CreateTmp(
                objectivePill.transform, "ObjectiveSubText", assets,
                TacOpsLoc.Get(LocKey.FfaObjectiveHint, GameLanguage.ZhCn),
                15f, new Color(0.929f, 0.949f, 0.969f, 1.0f), TextAlignmentOptions.Center, 1.8f, autoSize: true, minFontScale: 0.78f);
            StretchFull(objectiveSubText.rectTransform, left: 18f, bottom: 1f, right: 18f, top: 1f);

            // --- E2. Spawn Invulnerability Shield Badge ---
            UnityEngine.UI.Image spawnInvulnBg = CreateImage(root, "SpawnInvulnBanner", assets.BarTac, new Color(0.055f, 0.145f, 0.210f, 0.88f), sliced: true);
            SetAnchorPosSize(spawnInvulnBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -152f), new Vector2(292f, 32f));
            CanvasGroup spawnInvulnGroup = spawnInvulnBg.gameObject.AddComponent<CanvasGroup>();
            spawnInvulnGroup.alpha = 0f;
            spawnInvulnGroup.blocksRaycasts = false;
            spawnInvulnGroup.interactable = false;

            UnityEngine.UI.Image spawnShieldPip = CreateImage(spawnInvulnBg.transform, "ShieldPip", assets.BarTac, TacOpsPalette.FriendlyCyan);
            SetAnchorPosSize(spawnShieldPip.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(12f, 12f));
            spawnShieldPip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            TextMeshProUGUI spawnInvulnText = CreateTmp(
                spawnInvulnBg.transform, "SpawnInvulnText", assets,
                TacOpsLoc.Format(LocKey.HudSpawnInvulnFormat, TacOpsMatchSettings.DefaultPlayerSpawnInvulnSeconds),
                15.5f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 1.4f, autoSize: true, minFontScale: 0.78f);
            spawnInvulnText.fontStyle = FontStyles.Bold;
            StretchFull(spawnInvulnText.rectTransform, left: 36f, bottom: 1f, right: 12f, top: 1f);

            // --- F. Wave Notification Banner ---
            RectTransform bannerRoot = CreateRect(root, "WaveNotificationBanner");
            SetAnchorPosSize(bannerRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -156f), new Vector2(740f, 70f));
            CanvasGroup bannerGroup = bannerRoot.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;

            UnityEngine.UI.Image bannerBg = CreateImage(bannerRoot, "BannerBg", assets.PanelChamfer, PanelTintHud, sliced: true);
            StretchFull(bannerBg.rectTransform);
            AddDaylightInsetBacking(bannerBg.transform, assets, DaylightHudBacking, inset: 4f);

            UnityEngine.UI.Image bannerLeft = CreateImage(bannerRoot, "LeftAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(bannerLeft.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(6f, 44f));

            UnityEngine.UI.Image bannerRight = CreateImage(bannerRoot, "RightAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(bannerRight.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(6f, 44f));

            TextMeshProUGUI bannerTitle = CreateTmp(
                bannerRoot, "BannerTitle", assets,
                TacOpsLoc.Get(LocKey.WaveStart1, GameLanguage.ZhCn),
                24f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 2.0f, autoSize: true, minFontScale: 0.72f);
            SetAnchorPosSize(bannerTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(690f, 34f));

            TextMeshProUGUI bannerSub = CreateTmp(
                bannerRoot, "BannerSubtitle", assets,
                TacOpsLoc.Get(LocKey.BannerSubDefault, GameLanguage.ZhCn),
                14f, new Color(0.75f, 0.82f, 0.89f, 1.0f), TextAlignmentOptions.Center, 3.0f);
            SetAnchorPosSize(bannerSub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -16f), new Vector2(690f, 20f));

            // --- G. Bottom-Left Tactical Radar + Vitals Panel (HP + Body Armor + Helmet Armor) ---
            RectTransform bottomLeft = CreateRect(root, "BottomLeftRadarAndHealth");
            SetAnchorPosSize(bottomLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(32f, 28f), new Vector2(248f, 326f));
            CanvasGroup bottomLeftGroup = bottomLeft.gameObject.AddComponent<CanvasGroup>();
            bottomLeftGroup.blocksRaycasts = false;
            bottomLeftGroup.interactable = false;

            RectTransform radarRoot = CreateRect(bottomLeft, "TacticalRadar");
            SetAnchorPosSize(radarRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(188f, 188f));

            UnityEngine.UI.Image radarRing = CreateImage(radarRoot, "RadarRing", assets.RadarRing, new Color(0.92f, 0.96f, 1.0f, 0.98f));
            StretchFull(radarRing.rectTransform);

            UnityEngine.UI.Image radarSweep = CreateImage(radarRoot, "RadarSweep", assets.RadarSweep,
                new Color(TacOpsPalette.FriendlyCyan.r, TacOpsPalette.FriendlyCyan.g, TacOpsPalette.FriendlyCyan.b, 0.30f));
            StretchFull(radarSweep.rectTransform, 6f, 6f, 6f, 6f);

            RectTransform radarBlipsContainer = CreateRect(radarRoot, "RadarBlips");
            StretchFull(radarBlipsContainer);
            UnityEngine.UI.Image[] radarBlips = new UnityEngine.UI.Image[24];
            for (int i = 0; i < radarBlips.Length; i++)
            {
                UnityEngine.UI.Image blip = CreateImage(radarBlipsContainer, $"RadarBlip_{i}", assets.BlipDot, TacOpsPalette.ThreatCrimson);
                SetAnchorPosSize(blip.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14f, 14f));
                blip.gameObject.SetActive(false);
                radarBlips[i] = blip;
            }

            UnityEngine.UI.Image radarCone = CreateImage(radarRoot, "PlayerViewCone", assets.BlipCone,
                new Color(TacOpsPalette.FriendlyCyan.r, TacOpsPalette.FriendlyCyan.g, TacOpsPalette.FriendlyCyan.b, 0.40f));
            SetAnchorPosSize(radarCone.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(106f, 106f));

            UnityEngine.UI.Image radarPlayer = CreateImage(radarRoot, "PlayerChevron", assets.BlipTriangle, TacOpsPalette.FriendlyCyan);
            SetAnchorPosSize(radarPlayer.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 18f));

            UnityEngine.UI.Image northPipBg = CreateImage(radarRoot, "NorthPip", assets.BarTac, new Color(0.043f, 0.063f, 0.094f, 0.95f), sliced: true);
            SetAnchorPosSize(northPipBg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 92f), new Vector2(24f, 24f));
            TextMeshProUGUI northTxt = CreateLocTmp(
                northPipBg.transform, "NorthLabel", assets, hudBindings, LocKey.CompassN,
                14f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, zhCharSpacing: 0f, enCharSpacing: 0f);
            StretchFull(northTxt.rectTransform);

            // Vitals Card below Radar: HP + Independent Body Armor (steel-blue) + Independent Helmet Armor (amber-cyan)
            UnityEngine.UI.Image healthCard = CreateImage(bottomLeft, "HealthStripCard", assets.PanelChamfer, PanelTintHud, sliced: true);
            SetAnchorPosSize(healthCard.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(248f, 124f));
            AddDaylightInsetBacking(healthCard.transform, assets, DaylightHudBacking, inset: 3f);

            TextMeshProUGUI hpCap = CreateLocTmp(
                healthCard.transform, "HpCaption", assets, hudBindings, LocKey.HudHpCaption,
                14f, new Color(0.75f, 0.82f, 0.89f, 1.0f), TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.5f, enCharSpacing: 3.5f);
            SetAnchorPosSize(hpCap.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -8f), new Vector2(44f, 22f));

            TextMeshProUGUI hpValue = CreateTmp(healthCard.transform, "HealthValue", assets, "100", 26f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1f);
            SetAnchorPosSize(hpValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(58f, -4f), new Vector2(68f, 30f));

            TextMeshProUGUI stanceText = CreateTmp(
                healthCard.transform, "StanceStatus", assets,
                TacOpsLoc.Get(LocKey.StanceReady, GameLanguage.ZhCn),
                14f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.MidlineRight, 1.5f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(stanceText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -8f), new Vector2(96f, 22f));

            UnityEngine.UI.Image hpTrack = CreateImage(healthCard.transform, "HealthBarTrack", assets.BarTac, TrackTint, sliced: true);
            SetAnchorPosSize(hpTrack.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(220f, 8f));
            UnityEngine.UI.Image hpFill = CreateImage(hpTrack.transform, "HealthBarFill", assets.BarTac, TacOpsPalette.FriendlyCyan, sliced: true);
            StretchFull(hpFill.rectTransform);

            // Body Armor row (steel-blue bar)
            Color bodyArmorCol = new Color(0.282f, 0.620f, 0.961f, 1f);
            UnityEngine.UI.Image bodyArmorPip = CreateImage(healthCard.transform, "BodyArmorIcon", assets.BarTac, bodyArmorCol);
            SetAnchorPosSize(bodyArmorPip.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -64f), new Vector2(9f, 9f));
            bodyArmorPip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            TextMeshProUGUI bodyArmorCap = CreateLocTmp(
                healthCard.transform, "BodyArmorCaption", assets, hudBindings, LocKey.HudBodyArmorCaption,
                13.5f, new Color(0.75f, 0.82f, 0.89f, 1.0f), TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.0f, enCharSpacing: 1.8f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(bodyArmorCap.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -56f), new Vector2(46f, 22f));

            UnityEngine.UI.Image bodyArmorTrack = CreateImage(healthCard.transform, "BodyArmorTrack", assets.BarTac, TrackTint, sliced: true);
            SetAnchorPosSize(bodyArmorTrack.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(78f, -64f), new Vector2(114f, 8f));
            UnityEngine.UI.Image bodyArmorFill = CreateImage(bodyArmorTrack.transform, "BodyArmorFill", assets.BarTac, bodyArmorCol, sliced: true);
            StretchFull(bodyArmorFill.rectTransform);
            bodyArmorFill.rectTransform.anchorMax = new Vector2(0f, 1f);

            TextMeshProUGUI bodyArmorValue = CreateTmp(healthCard.transform, "BodyArmorValue", assets, "0", 16f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineRight, 1f);
            bodyArmorValue.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(bodyArmorValue.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -56f), new Vector2(38f, 22f));

            // Helmet Armor row (amber-cyan bar + gold icon)
            Color helmetBarCol = new Color(0.200f, 0.855f, 0.785f, 1f);
            Color helmetIconCol = new Color(0.980f, 0.780f, 0.260f, 1f);
            UnityEngine.UI.Image helmetArmorIcon = CreateImage(healthCard.transform, "HelmetArmorIcon", assets.IconHeadshot != null ? assets.IconHeadshot : assets.BarTac, helmetIconCol, preserveAspect: true);
            SetAnchorPosSize(helmetArmorIcon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -88f), new Vector2(14f, 14f));

            TextMeshProUGUI helmetArmorCap = CreateLocTmp(
                healthCard.transform, "HelmetArmorCaption", assets, hudBindings, LocKey.HudHelmetArmorCaption,
                13.5f, new Color(0.75f, 0.82f, 0.89f, 1.0f), TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.0f, enCharSpacing: 1.8f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(helmetArmorCap.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -86f), new Vector2(46f, 22f));

            UnityEngine.UI.Image helmetArmorTrack = CreateImage(healthCard.transform, "HelmetArmorTrack", assets.BarTac, TrackTint, sliced: true);
            SetAnchorPosSize(helmetArmorTrack.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(78f, -94f), new Vector2(114f, 8f));
            UnityEngine.UI.Image helmetArmorFill = CreateImage(helmetArmorTrack.transform, "HelmetArmorFill", assets.BarTac, helmetBarCol, sliced: true);
            StretchFull(helmetArmorFill.rectTransform);
            helmetArmorFill.rectTransform.anchorMax = new Vector2(0f, 1f);

            TextMeshProUGUI helmetArmorValue = CreateTmp(healthCard.transform, "HelmetArmorValue", assets, "0", 16f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineRight, 1f);
            helmetArmorValue.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(helmetArmorValue.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -86f), new Vector2(38f, 22f));

            // --- H. Bottom-Right Tactical Weapon Card + 8-Slot 2-Row Armory Strip ---
            RectTransform bottomRight = CreateRect(root, "BottomRightWeaponCard");
            SetAnchorPosSize(bottomRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-32f, 28f), new Vector2(430f, 266f));
            CanvasGroup bottomRightGroup = bottomRight.gameObject.AddComponent<CanvasGroup>();
            bottomRightGroup.blocksRaycasts = false;
            bottomRightGroup.interactable = false;

            // Low-Ammo / Reloading Warning Pill above 2-Row Slot Strip & Weapon Card (high-contrast daylight backing)
            UnityEngine.UI.Image reloadWarnBg = CreateImage(bottomRight, "ReloadWarningPill", assets.BarTac,
                new Color(0.043f, 0.063f, 0.094f, 0.88f), sliced: true);
            SetAnchorPosSize(reloadWarnBg.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(272f, 34f));
            CanvasGroup reloadWarnGroup = reloadWarnBg.gameObject.AddComponent<CanvasGroup>();
            reloadWarnGroup.alpha = 0f;
            reloadWarnGroup.blocksRaycasts = false;
            TextMeshProUGUI reloadWarnText = CreateTmp(
                reloadWarnBg.transform, "ReloadWarningText", assets,
                TacOpsLoc.Get(LocKey.ReloadPrompt, GameLanguage.ZhCn),
                17f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 2.0f, autoSize: true, minFontScale: 0.76f);
            StretchFull(reloadWarnText.rectTransform, 10f, 2f, 10f, 2f);

            // 8-Slot 2-Row Arsenal Weapon Strip (Bottom row: [1] P45..[4] B12, Top row: [5] VX-4..[8] SR-7)
            RectTransform slotStripRoot = CreateRect(bottomRight, "WeaponSlotStrip8");
            SetAnchorPosSize(slotStripRoot, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0f, 168f), new Vector2(430f, 54f));
            TacOpsHudController.WeaponSlotChip[] slotChips = new TacOpsHudController.WeaponSlotChip[8];
            LocKey[] slotKeys =
            {
                LocKey.SlotLabelP45, LocKey.SlotLabelHc50, LocKey.SlotLabelPdw7, LocKey.SlotLabelB12,
                LocKey.SlotLabelVx4, LocKey.SlotLabelKr76, LocKey.SlotLabelMg55, LocKey.SlotLabelSr7
            };
            const float chipW = 103f;
            const float chipH = 24f;
            const float chipGap = 6f;
            const float rowStepY = 28f;
            for (int i = 0; i < 8; i++)
            {
                int col = i % 4;
                int row = i / 4; // 0 = bottom row [1..4], 1 = top row [5..8]
                UnityEngine.UI.Image chipBg = CreateImage(slotStripRoot, $"SlotChip_{i + 1}", assets.BarTac, DaylightHudBacking, sliced: true);
                SetAnchorPosSize(chipBg.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(col * (chipW + chipGap), row * rowStepY), new Vector2(chipW, chipH));
                CanvasGroup chipCg = chipBg.gameObject.AddComponent<CanvasGroup>();
                chipCg.blocksRaycasts = false;
                chipCg.interactable = false;

                UnityEngine.UI.Image chipAccent = CreateImage(chipBg.transform, "Accent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
                chipAccent.rectTransform.anchorMin = new Vector2(0f, 0f);
                chipAccent.rectTransform.anchorMax = new Vector2(1f, 0f);
                chipAccent.rectTransform.pivot = new Vector2(0.5f, 0f);
                chipAccent.rectTransform.anchoredPosition = Vector2.zero;
                chipAccent.rectTransform.sizeDelta = new Vector2(0f, 2.5f);

                TextMeshProUGUI chipLbl = CreateTmp(
                    chipBg.transform, "Label", assets,
                    TacOpsLoc.Get(slotKeys[i], GameLanguage.ZhCn),
                    12.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 0.6f, autoSize: true, minFontScale: 0.74f);
                chipLbl.fontStyle = FontStyles.Bold;
                StretchFull(chipLbl.rectTransform, 3f, 2f, 3f, 1f);

                slotChips[i] = new TacOpsHudController.WeaponSlotChip
                {
                    Group = chipCg,
                    BgImage = chipBg,
                    AccentImage = chipAccent,
                    LabelText = chipLbl
                };
            }

            // Main Frosted Daylight-Hardened Weapon Card
            UnityEngine.UI.Image weaponCardBg = CreateImage(bottomRight, "WeaponCard", assets.PanelChamfer, PanelTintHud, sliced: true);
            SetAnchorPosSize(weaponCardBg.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(430f, 162f));
            AddDaylightInsetBacking(weaponCardBg.transform, assets, DaylightHudBacking, inset: 4f);

            TextMeshProUGUI weaponNameText = CreateTmp(
                weaponCardBg.transform, "WeaponName", assets,
                TacOpsLoc.Get(LocKey.WeaponM4A1Name, GameLanguage.ZhCn),
                19f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.8f, autoSize: true, minFontScale: 0.74f);
            SetAnchorPosSize(weaponNameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -10f), new Vector2(204f, 26f));

            // Tactical Laser Status Pill ([L] 激光 开 / [L] 激光 关)
            UnityEngine.UI.Image laserPillBg = CreateImage(
                weaponCardBg.transform, "LaserStatusPill", assets.BarTac,
                new Color(0.18f, 0.06f, 0.08f, 0.90f), sliced: true);
            SetAnchorPosSize(laserPillBg.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-94f, -11f), new Vector2(110f, 24f));

            UnityEngine.UI.Image laserDot = CreateImage(laserPillBg.transform, "LaserDot", assets.BlipDot, TacOpsPalette.LaserBeamCrimson);
            SetAnchorPosSize(laserDot.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(10f, 10f));

            TextMeshProUGUI laserStatusText = CreateTmp(
                laserPillBg.transform, "LaserStatusText", assets,
                TacOpsLoc.Get(LocKey.LaserOnBadge, GameLanguage.ZhCn),
                13.5f, Color.Lerp(TacOpsPalette.HudTextPrimary, TacOpsPalette.LaserBeamCrimson, 0.38f),
                TextAlignmentOptions.MidlineLeft, 0.8f, autoSize: true, minFontScale: 0.78f);
            StretchFull(laserStatusText.rectTransform, left: 22f, bottom: 1f, right: 6f, top: 1f);

            // Fire Mode Pill
            UnityEngine.UI.Image fireModePill = CreateImage(weaponCardBg.transform, "FireModePill", assets.BarTac, new Color(0.12f, 0.17f, 0.23f, 0.92f), sliced: true);
            SetAnchorPosSize(fireModePill.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -11f), new Vector2(72f, 24f));
            TextMeshProUGUI fireModeText = CreateTmp(
                fireModePill.transform, "FireModeText", assets,
                TacOpsLoc.Get(LocKey.FireModeAuto, GameLanguage.ZhCn),
                14f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.2f, autoSize: true, minFontScale: 0.76f);
            StretchFull(fireModeText.rectTransform, 4f, 1f, 4f, 1f);

            UnityEngine.UI.Image weaponSilhouette = CreateImage(weaponCardBg.transform, "WeaponSilhouette", assets.WeaponM4A1,
                new Color(0.94f, 0.96f, 0.99f, 0.95f), preserveAspect: true);
            SetAnchorPosSize(weaponSilhouette.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, -2f), new Vector2(180f, 68f));

            TextMeshProUGUI magAmmoText = CreateTmp(weaponCardBg.transform, "MagAmmo", assets, "30", 56f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineRight, 1f);
            SetAnchorPosSize(magAmmoText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-108f, 5f), new Vector2(98f, 58f));

            TextMeshProUGUI reserveAmmoText = CreateTmp(weaponCardBg.transform, "ReserveAmmo", assets, "/ 120", 24f, new Color(0.75f, 0.81f, 0.88f, 1.0f), TextAlignmentOptions.MidlineLeft, 1f);
            SetAnchorPosSize(reserveAmmoText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 13f), new Vector2(82f, 30f));

            UnityEngine.UI.Image ammoIcon = CreateImage(weaponCardBg.transform, "AmmoIcon", assets.IconAmmo, new Color(0.75f, 0.81f, 0.88f, 0.95f), preserveAspect: true);
            SetAnchorPosSize(ammoIcon.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-78f, -17f), new Vector2(20f, 20f));

            UnityEngine.UI.Image fragIcon = CreateImage(weaponCardBg.transform, "FragIcon", assets.IconFrag, TacOpsPalette.AccentAmber, preserveAspect: true);
            SetAnchorPosSize(fragIcon.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-46f, -17f), new Vector2(22f, 22f));

            TextMeshProUGUI fragCountText = CreateTmp(weaponCardBg.transform, "FragCount", assets, "\u00D72", 20f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 0.5f);
            SetAnchorPosSize(fragCountText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12f, -17f), new Vector2(32f, 24f));

            // Reload progress bar (hidden unless reloading)
            UnityEngine.UI.Image reloadTrack = CreateImage(weaponCardBg.transform, "ReloadProgressBar", assets.BarTac, TrackTint, sliced: true);
            SetAnchorPosSize(reloadTrack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(394f, 7f));
            UnityEngine.UI.Image reloadFill = CreateImage(reloadTrack.transform, "ReloadFill", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            StretchFull(reloadFill.rectTransform);
            reloadTrack.gameObject.SetActive(false);

            // Weapon hotkey hint strip at card base ([1] VX-4, [2] PDW-7, [3] B12, [4] P45, [F] Armory/Kick, [G] Frag)
            TextMeshProUGUI keyHintText = CreateLocTmp(
                weaponCardBg.transform, "SlotKeyHints", assets, hudBindings, LocKey.HudSlotKeyHints,
                13.5f, new Color(0.75f, 0.82f, 0.89f, 0.92f),
                TextAlignmentOptions.Center, zhCharSpacing: 0.5f, enCharSpacing: 0.9f, autoSize: true, minFontScale: 0.68f);
            SetAnchorPosSize(keyHintText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(414f, 20f));

            // --- I. Center-Right Kill Feed & Score Stack ---
            RectTransform killFeedRoot = CreateRect(root, "KillFeedStack");
            SetAnchorPosSize(killFeedRoot, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-32f, 96f), new Vector2(388f, 224f));
            UnityEngine.UI.VerticalLayoutGroup kfLayout = killFeedRoot.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            kfLayout.spacing = 6f;
            kfLayout.childAlignment = TextAnchor.UpperRight;
            kfLayout.childControlWidth = true;
            kfLayout.childControlHeight = false;
            kfLayout.childForceExpandWidth = true;
            kfLayout.childForceExpandHeight = false;

            TacOpsHudController.KillFeedSlot[] kfSlots = new TacOpsHudController.KillFeedSlot[5];
            for (int i = 0; i < kfSlots.Length; i++)
            {
                RectTransform slotRoot = CreateRect(killFeedRoot, $"KillFeedEntry_{i}");
                slotRoot.sizeDelta = new Vector2(388f, 38f);
                UnityEngine.UI.LayoutElement le = slotRoot.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                le.preferredHeight = 38f;
                le.minHeight = 38f;
                CanvasGroup slotCg = slotRoot.gameObject.AddComponent<CanvasGroup>();
                slotCg.alpha = 0f;
                slotCg.blocksRaycasts = false;

                UnityEngine.UI.Image contentBg = CreateImage(slotRoot, "Content", assets.BarTac, DaylightKillFeedBacking, sliced: true);
                StretchFull(contentBg.rectTransform);

                UnityEngine.UI.Image accent = CreateImage(contentBg.transform, "Accent", assets.BarTac, TacOpsPalette.ThreatCrimson, sliced: true);
                accent.rectTransform.anchorMin = new Vector2(1f, 0.12f);
                accent.rectTransform.anchorMax = new Vector2(1f, 0.88f);
                accent.rectTransform.pivot = new Vector2(1f, 0.5f);
                accent.rectTransform.anchoredPosition = new Vector2(-4f, 0f);
                accent.rectTransform.sizeDelta = new Vector2(5f, 0f);

                UnityEngine.UI.Image hsIcon = CreateImage(contentBg.transform, "HeadshotIcon", assets.IconHeadshot, TacOpsPalette.AccentAmber, preserveAspect: true);
                SetAnchorPosSize(hsIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(22f, 22f));
                hsIcon.gameObject.SetActive(false);

                TextMeshProUGUI reasonTxt = CreateTmp(
                    contentBg.transform, "Reason", assets,
                    TacOpsLoc.Get(LocKey.ScoreHeadshotBonus, GameLanguage.ZhCn),
                    16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.4f, autoSize: true, minFontScale: 0.78f);
                StretchFull(reasonTxt.rectTransform, left: 38f, bottom: 2f, right: 98f, top: 2f);

                TextMeshProUGUI ptsTxt = CreateTmp(contentBg.transform, "Points", assets, "+100", 20f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 1f);
                StretchFull(ptsTxt.rectTransform, left: 288f, bottom: 2f, right: 16f, top: 2f);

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

            // --- J. Center-Bottom Interaction & Physics Prompt ---
            RectTransform interactRoot = CreateRect(root, "InteractionPrompt");
            SetAnchorPosSize(interactRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 126f), new Vector2(520f, 48f));
            CanvasGroup interactGroup = interactRoot.gameObject.AddComponent<CanvasGroup>();
            interactGroup.alpha = 0f;
            interactGroup.blocksRaycasts = false;

            UnityEngine.UI.Image interactBg = CreateImage(interactRoot, "PromptBg", assets.PanelChamfer, PanelTintHud, sliced: true);
            StretchFull(interactBg.rectTransform);
            AddDaylightInsetBacking(interactBg.transform, assets, DaylightHudBacking, inset: 4f);

            UnityEngine.UI.Image interactAccent = CreateImage(interactRoot, "PromptAccent", assets.BarTac, TacOpsPalette.FriendlyCyan, sliced: true);
            SetAnchorPosSize(interactAccent.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(5f, 28f));

            TextMeshProUGUI interactTxt = CreateTmp(
                interactRoot, "PromptText", assets,
                TacOpsLoc.Get(LocKey.ResupplyPromptReady, GameLanguage.ZhCn),
                19f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, 1.8f, autoSize: true, minFontScale: 0.78f);
            StretchFull(interactTxt.rectTransform, left: 22f, bottom: 2f, right: 18f, top: 2f);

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
                compassTrack, pxPerDeg, 266f, bearingText,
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
            titleRailBg.rectTransform.sizeDelta = new Vector2(556f, 0f);

            UnityEngine.UI.Image railRightEdge = CreateImage(titleRailBg.transform, "RailAccentEdge", assets.BarTac, new Color(0.35f, 0.48f, 0.62f, 0.75f));
            railRightEdge.rectTransform.anchorMin = new Vector2(1f, 0f);
            railRightEdge.rectTransform.anchorMax = new Vector2(1f, 1f);
            railRightEdge.rectTransform.pivot = new Vector2(1f, 0.5f);
            railRightEdge.rectTransform.sizeDelta = new Vector2(2f, 0f);

            RectTransform titleContent = CreateRect(titleRailBg.transform, "TitleContent");
            StretchFull(titleContent, left: 50f, bottom: 36f, right: 42f, top: 50f);

            TextMeshProUGUI sectorTag = CreateLocTmp(
                titleContent, "SectorTag", assets, shellBindings, LocKey.TitleSectorTagBreach,
                14.5f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.2f, enCharSpacing: 4.0f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(sectorTag.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -2f), new Vector2(456f, 20f));

            TextMeshProUGUI opEyebrow = CreateLocTmp(
                titleContent, "OperationEyebrow", assets, shellBindings, LocKey.TitleOperationEyebrow,
                19f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 3.2f, enCharSpacing: 8.0f);
            SetAnchorPosSize(opEyebrow.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -24f), new Vector2(456f, 24f));

            TextMeshProUGUI mainTitle = CreateLocTmp(
                titleContent, "MainTitle", assets, shellBindings, LocKey.TitleMainBreach,
                48f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 3.2f, enCharSpacing: 2.5f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(mainTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -48f), new Vector2(460f, 54f));

            TextMeshProUGUI subtitle = CreateLocTmp(
                titleContent, "Subtitle", assets, shellBindings, LocKey.TitleSubtitleBreach,
                16f, new Color(0.75f, 0.82f, 0.89f, 1.0f), TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.6f, enCharSpacing: 4.5f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -104f), new Vector2(456f, 22f));

            UnityEngine.UI.Image titleRule = CreateImage(titleContent, "TitleRule", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(titleRule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -132f), new Vector2(132f, 4f));

            // 2-Map Sector Selector (BreachHouse FFA Brawl default highlighted + Killhouse_Main classic preserved)
            RectTransform titleMapBlock = CreateRect(titleContent, "MapSelectorBlock");
            SetAnchorPosSize(titleMapBlock, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -144f), new Vector2(448f, 62f));

            TextMeshProUGUI titleMapHdr = CreateLocTmp(
                titleMapBlock, "MapSelectorHeader", assets, shellBindings, LocKey.MapSelectorHeader,
                13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.2f, enCharSpacing: 4.5f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(titleMapHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(448f, 18f));

            UnityEngine.UI.Button titleMapBreachBtn = BuildMapOptionButton(
                titleMapBlock, "BtnMapBreachHouse", assets, shellBindings,
                LocKey.MapBreachHouseName, new Vector2(0f, -20f), new Vector2(218f, 40f),
                defaultHighlight: true, out TacOpsTactileButton titleMapBreachTac);
            UnityEngine.UI.Button titleMapKillhouseBtn = BuildMapOptionButton(
                titleMapBlock, "BtnMapKillhouse", assets, shellBindings,
                LocKey.MapKillhouseName, new Vector2(230f, -20f), new Vector2(218f, 40f),
                defaultHighlight: false, out TacOpsTactileButton titleMapKillhouseTac);

            // Match Config Block: Bot Count (- / +) + 4-Way AI Difficulty + Prominent 2-Way Weapon Mode Toggle
            RectTransform matchConfigBlock = CreateRect(titleContent, "MatchConfigBlock");
            SetAnchorPosSize(matchConfigBlock, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -214f), new Vector2(448f, 186f));

            // Row 1: Bot Count Stepper
            UnityEngine.UI.Image botRowBg = CreateImage(matchConfigBlock, "BotCountRow", assets.BarTac, RecessedTileTint, sliced: true);
            SetAnchorPosSize(botRowBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(448f, 40f));

            TextMeshProUGUI botCountLbl = CreateLocTmp(
                botRowBg.transform, "BotCountHeader", assets, shellBindings, LocKey.MatchBotCountHeader,
                15f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.8f, enCharSpacing: 3.0f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(botCountLbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(172f, 26f));

            UnityEngine.UI.Button botMinusBtn = BuildStepperButton(botRowBg.transform, "BtnBotMinus", assets, "-", new Vector2(226f, 0f), new Vector2(44f, 32f));
            TextMeshProUGUI botCountValText = CreateTmp(
                botRowBg.transform, "BotCountValue", assets,
                TacOpsLoc.Format(LocKey.MatchBotCountValueFormat, TacOpsMatchSettings.DefaultBotCount),
                17.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.4f, autoSize: true, minFontScale: 0.78f);
            botCountValText.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(botCountValText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(276f, 0f), new Vector2(110f, 30f));
            UnityEngine.UI.Button botPlusBtn = BuildStepperButton(botRowBg.transform, "BtnBotPlus", assets, "+", new Vector2(392f, 0f), new Vector2(44f, 32f));

            // Row 2: 4-Way AI Difficulty Selector (Recruit / Veteran / Elite / Master)
            TextMeshProUGUI diffHdr = CreateLocTmp(
                matchConfigBlock, "DifficultyHeader", assets, shellBindings, LocKey.MatchDifficultyHeader,
                13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.0f, enCharSpacing: 4.0f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(diffHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -46f), new Vector2(448f, 18f));

            UnityEngine.UI.Button diffRecruitBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnDiffRecruit", assets, shellBindings,
                LocKey.DifficultyRecruit, new Vector2(0f, -66f), new Vector2(106f, 38f),
                defaultHighlight: false, out TacOpsTactileButton diffRecruitTac);
            UnityEngine.UI.Button diffVeteranBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnDiffVeteran", assets, shellBindings,
                LocKey.DifficultyVeteran, new Vector2(114f, -66f), new Vector2(106f, 38f),
                defaultHighlight: true, out TacOpsTactileButton diffVeteranTac);
            UnityEngine.UI.Button diffEliteBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnDiffElite", assets, shellBindings,
                LocKey.DifficultyElite, new Vector2(228f, -66f), new Vector2(106f, 38f),
                defaultHighlight: false, out TacOpsTactileButton diffEliteTac);
            UnityEngine.UI.Button diffMasterBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnDiffMaster", assets, shellBindings,
                LocKey.DifficultyMaster, new Vector2(342f, -66f), new Vector2(106f, 38f),
                defaultHighlight: false, out TacOpsTactileButton diffMasterTac);

            // Row 3: Prominent 2-Way Weapon Mode Toggle (经济购买 vs 全军火库解锁 8枪全开)
            TextMeshProUGUI weaponModeHdr = CreateLocTmp(
                matchConfigBlock, "WeaponModeHeader", assets, shellBindings, LocKey.MatchWeaponModeHeader,
                13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.0f, enCharSpacing: 4.0f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(weaponModeHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -112f), new Vector2(448f, 18f));

            UnityEngine.UI.Button weaponModeEconomyBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnWeaponModeEconomy", assets, shellBindings,
                LocKey.WeaponModeEconomy, new Vector2(0f, -132f), new Vector2(218f, 44f),
                defaultHighlight: true, out TacOpsTactileButton weaponModeEconomyTac);
            UnityEngine.UI.Button weaponModeFullBtn = BuildMapOptionButton(
                matchConfigBlock, "BtnWeaponModeFullArsenal", assets, shellBindings,
                LocKey.WeaponModeFullArsenal, new Vector2(230f, -132f), new Vector2(218f, 44f),
                defaultHighlight: false, out TacOpsTactileButton weaponModeFullTac);

            // Title Navigation Buttons (clean 214px gap above PersonalBestCard -> ZERO overlap)
            RectTransform navStack = CreateRect(titleContent, "NavButtons");
            SetAnchorPosSize(navStack, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -408f), new Vector2(448f, 216f));
            UnityEngine.UI.VerticalLayoutGroup navVlg = navStack.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            navVlg.spacing = 10f;
            navVlg.childControlWidth = false;
            navVlg.childControlHeight = false;
            navVlg.childForceExpandWidth = false;
            navVlg.childForceExpandHeight = false;

            UnityEngine.UI.Button titleDeployBtn = CreateTacticalButton(navStack, "BtnDeploy", assets, shellBindings, LocKey.BtnDeploy, new Vector2(448f, 52f), isPrimaryEmphasis: true, clickSound: SoundEventId.UiDeploy, out _);
            UnityEngine.UI.Button titleLoadoutBtn = CreateTacticalButton(navStack, "BtnLoadout", assets, shellBindings, LocKey.BtnLoadout, new Vector2(448f, 44f), isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick, out _);
            UnityEngine.UI.Button titleSettingsBtn = CreateTacticalButton(navStack, "BtnSettings", assets, shellBindings, LocKey.BtnSettings, new Vector2(448f, 44f), isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick, out _);
            UnityEngine.UI.Button titleQuitBtn = CreateTacticalButton(navStack, "BtnQuit", assets, shellBindings, LocKey.BtnQuit, new Vector2(448f, 44f), isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick, out _);

            // Personal Best Record Card pinned cleanly below buttons
            UnityEngine.UI.Image bestCard = CreateImage(titleContent, "PersonalBestCard", assets.PanelChamfer, PanelTintDefault, sliced: true);
            SetAnchorPosSize(bestCard.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 46f), new Vector2(448f, 124f));

            TextMeshProUGUI bestHdr = CreateLocTmp(
                bestCard.transform, "BestHeader", assets, shellBindings, LocKey.BestHeader,
                14f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.4f, enCharSpacing: 5.0f);
            SetAnchorPosSize(bestHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -12f), new Vector2(412f, 20f));

            UnityEngine.UI.Image bestDiv = CreateImage(bestCard.transform, "Divider", assets.BarTac, DividerTint);
            SetAnchorPosSize(bestDiv.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(412f, 1.5f));

            TextMeshProUGUI bestScoreCap = CreateLocTmp(
                bestCard.transform, "ScoreCap", assets, shellBindings, LocKey.BestScoreCap,
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.5f, enCharSpacing: 3.5f);
            SetAnchorPosSize(bestScoreCap.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 52f), new Vector2(160f, 20f));
            TextMeshProUGUI bestScoreVal = CreateTmp(
                bestCard.transform, "ScoreVal", assets,
                TacOpsLoc.Get(LocKey.NoRecord, GameLanguage.ZhCn),
                24f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.2f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(bestScoreVal.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 16f), new Vector2(182f, 34f));

            TextMeshProUGUI bestGradeCap = CreateLocTmp(
                bestCard.transform, "GradeCap", assets, shellBindings, LocKey.BestGradeCap,
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.Center, zhCharSpacing: 1.5f, enCharSpacing: 3.5f);
            SetAnchorPosSize(bestGradeCap.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(22f, 52f), new Vector2(96f, 20f));
            TextMeshProUGUI bestGradeVal = CreateTmp(bestCard.transform, "GradeVal", assets, "--", 30f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1f);
            SetAnchorPosSize(bestGradeVal.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(22f, 14f), new Vector2(96f, 36f));

            TextMeshProUGUI bestTimeCap = CreateLocTmp(
                bestCard.transform, "TimeCap", assets, shellBindings, LocKey.BestTimeCap,
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineRight, zhCharSpacing: 1.5f, enCharSpacing: 3.5f);
            SetAnchorPosSize(bestTimeCap.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 52f), new Vector2(124f, 20f));
            TextMeshProUGUI bestTimeVal = CreateTmp(bestCard.transform, "TimeVal", assets, "--:--", 26f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineRight, 1.5f);
            SetAnchorPosSize(bestTimeVal.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 16f), new Vector2(124f, 34f));

            TextMeshProUGUI controlsLegend = CreateLocTmp(
                titleContent, "ControlsLegend", assets, shellBindings, LocKey.ControlsLegend,
                13.5f, new Color(0.75f, 0.82f, 0.89f, 0.92f), TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 0.6f, enCharSpacing: 0.8f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(controlsLegend.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 4f), new Vector2(462f, 24f));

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
            SetAnchorPosSize(pauseCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(524f, 608f));

            UnityEngine.UI.Image pauseAccent = CreateImage(pauseCard.transform, "TopAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(pauseAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(452f, 4f));

            TextMeshProUGUI pauseTitle = CreateLocTmp(
                pauseCard.transform, "PauseTitle", assets, shellBindings, LocKey.PauseTitle,
                34f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, zhCharSpacing: 3.5f, enCharSpacing: 5.0f);
            SetAnchorPosSize(pauseTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(460f, 38f));

            TextMeshProUGUI pauseTelemetry = CreateTmp(
                pauseCard.transform, "PauseTelemetry", assets,
                TacOpsLoc.Format(LocKey.PauseTelemetryFormat, 1, 5, 0, 0f),
                15f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 1.5f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(pauseTelemetry.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(484f, 24f));

            // 2-Map Quick Switch on Pause Menu
            RectTransform pauseMapBlock = CreateRect(pauseCard.transform, "PauseMapSelector");
            SetAnchorPosSize(pauseMapBlock, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -102f), new Vector2(420f, 64f));

            TextMeshProUGUI pauseMapHdr = CreateLocTmp(
                pauseMapBlock, "PauseMapHeader", assets, shellBindings, LocKey.MapSelectorHeader,
                13.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center,
                zhCharSpacing: 2.0f, enCharSpacing: 4.0f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(pauseMapHdr.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(420f, 18f));

            UnityEngine.UI.Button pauseMapBreachBtn = BuildMapOptionButton(
                pauseMapBlock, "BtnPauseMapBreachHouse", assets, shellBindings,
                LocKey.MapBreachHouseName, new Vector2(0f, -22f), new Vector2(204f, 42f),
                defaultHighlight: true, out TacOpsTactileButton pauseMapBreachTac);
            UnityEngine.UI.Button pauseMapKillhouseBtn = BuildMapOptionButton(
                pauseMapBlock, "BtnPauseMapKillhouse", assets, shellBindings,
                LocKey.MapKillhouseName, new Vector2(216f, -22f), new Vector2(204f, 42f),
                defaultHighlight: false, out TacOpsTactileButton pauseMapKillhouseTac);

            // Live Weapon Mode Quick Toggle in Pause Menu (lets players unlock all 8 guns mid-match!)
            UnityEngine.UI.Button pauseWeaponModeBtn = BuildActionPillButton(
                pauseCard.transform, "BtnPauseWeaponMode", assets,
                TacOpsLoc.Get(LocKey.PauseToggleWeaponMode, GameLanguage.ZhCn),
                new Vector2(0.5f, 1f), new Vector2(0f, -178f), new Vector2(420f, 46f),
                out TacOpsTactileButton pauseWeaponModeTac, out TMP_Text pauseWeaponModeLabel);

            RectTransform pauseBtns = CreateRect(pauseCard.transform, "PauseButtons");
            SetAnchorPosSize(pauseBtns, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -240f), new Vector2(420f, 276f));
            UnityEngine.UI.VerticalLayoutGroup pVlg = pauseBtns.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            pVlg.spacing = 12f;
            pVlg.childControlWidth = false;
            pVlg.childControlHeight = false;

            UnityEngine.UI.Button pauseResumeBtn = CreateTacticalButton(pauseBtns, "BtnResume", assets, shellBindings, LocKey.BtnResume, new Vector2(420f, 58f), true, SoundEventId.UiClick, out _);
            UnityEngine.UI.Button pauseSettingsBtn = CreateTacticalButton(pauseBtns, "BtnPauseSettings", assets, shellBindings, LocKey.BtnSettings, new Vector2(420f, 54f), false, SoundEventId.UiClick, out _);
            UnityEngine.UI.Button pauseRedeployBtn = CreateTacticalButton(pauseBtns, "BtnPauseRedeploy", assets, shellBindings, LocKey.BtnRedeploy, new Vector2(420f, 54f), false, SoundEventId.UiDeploy, out _);
            UnityEngine.UI.Button pauseMenuBtn = CreateTacticalButton(pauseBtns, "BtnPauseMainMenu", assets, shellBindings, LocKey.BtnMainMenu, new Vector2(420f, 54f), false, SoundEventId.UiClick, out _);

            TacOpsShellController.ScreenPanel pausePanel = new TacOpsShellController.ScreenPanel
            {
                Root = pauseRoot.gameObject,
                Group = pauseCg,
                SlideRect = pauseCard.rectTransform,
                RestingPosition = Vector2.zero,
                HiddenOffset = new Vector2(0f, -20f)
            };

            // --- SCREEN 4: SETTINGS PANEL (9 rows cleanly fit inside 864x756 with zero overflow) ---
            RectTransform settingsRoot = CreateRect(root, "SettingsScreen");
            StretchFull(settingsRoot);
            CanvasGroup settingsCg = settingsRoot.gameObject.AddComponent<CanvasGroup>();

            UnityEngine.UI.Image settingsCard = CreateImage(settingsRoot, "SettingsCard", assets.PanelChamfer, PanelTintDefault, sliced: true, raycastTarget: true);
            SetAnchorPosSize(settingsCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(864f, 756f));

            UnityEngine.UI.Image setAccent = CreateImage(settingsCard.transform, "TopAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(setAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(786f, 4f));

            TextMeshProUGUI setTitle = CreateLocTmp(
                settingsCard.transform, "SettingsTitle", assets, shellBindings, LocKey.SettingsTitle,
                32f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 3.0f, enCharSpacing: 5.0f);
            SetAnchorPosSize(setTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f, -20f), new Vector2(540f, 38f));

            TextMeshProUGUI setSub = CreateLocTmp(
                settingsCard.transform, "SettingsSubtitle", assets, shellBindings, LocKey.SettingsSubtitle,
                14.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.8f, enCharSpacing: 4.0f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(setSub.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f, -60f), new Vector2(680f, 22f));

            RectTransform rowsRoot = CreateRect(settingsCard.transform, "SettingRows");
            SetAnchorPosSize(rowsRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -96f), new Vector2(788f, 548f));
            UnityEngine.UI.VerticalLayoutGroup rowsVlg = rowsRoot.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            rowsVlg.spacing = 8f;
            rowsVlg.childControlWidth = true;
            rowsVlg.childControlHeight = false;
            rowsVlg.childForceExpandWidth = true;
            rowsVlg.childForceExpandHeight = false;

            // 9 rows x 52px + 8 gaps x 8px = 532px <= 548px (46px clean gap above footer buttons!)
            UnityEngine.UI.Button langToggleBtn = BuildLanguageCycleRow(rowsRoot, "Row_Language", assets, shellBindings, LocKey.SettingLanguage, out TMP_Text langValText);
            UnityEngine.UI.Toggle autoReloadToggle = BuildToggleRow(rowsRoot, "Row_AutoReload", assets, shellBindings, LocKey.SettingAutoReload, initialOn: true, out TMP_Text autoReloadStateTxt, out UnityEngine.UI.Image autoReloadCheckBg);
            UnityEngine.UI.Slider sensSlider = BuildSliderRow(rowsRoot, "Row_MouseSens", assets, shellBindings, LocKey.SettingMouseSens, 0.20f, 3.00f, 1.00f, false, out TMP_Text sensVal);
            UnityEngine.UI.Slider adsSlider = BuildSliderRow(rowsRoot, "Row_AdsMult", assets, shellBindings, LocKey.SettingAdsMult, 0.25f, 1.25f, 0.65f, false, out TMP_Text adsVal);
            UnityEngine.UI.Slider fovSlider = BuildSliderRow(rowsRoot, "Row_Fov", assets, shellBindings, LocKey.SettingFov, 70f, 100f, 78f, true, out TMP_Text fovVal);
            UnityEngine.UI.Toggle invertYToggle = BuildToggleRow(rowsRoot, "Row_InvertY", assets, shellBindings, LocKey.SettingInvertY, initialOn: false, out TMP_Text invertStateTxt, out UnityEngine.UI.Image invertCheckBg);
            UnityEngine.UI.Slider masterSlider = BuildSliderRow(rowsRoot, "Row_MasterVol", assets, shellBindings, LocKey.SettingMasterVol, 0f, 1f, 0.85f, false, out TMP_Text masterVal);
            UnityEngine.UI.Slider sfxSlider = BuildSliderRow(rowsRoot, "Row_SfxVol", assets, shellBindings, LocKey.SettingSfxVol, 0f, 1f, 0.90f, false, out TMP_Text sfxVal);
            UnityEngine.UI.Slider musicSlider = BuildSliderRow(rowsRoot, "Row_MusicVol", assets, shellBindings, LocKey.SettingMusicVol, 0f, 1f, 0.65f, false, out TMP_Text musicVal);

            UnityEngine.UI.Button setResetBtn = CreateTacticalButton(settingsCard.transform, "BtnResetSettings", assets, shellBindings, LocKey.BtnResetDefaults, new Vector2(256f, 54f), false, SoundEventId.UiClick, out _);
            SetAnchorPosSize((RectTransform)setResetBtn.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(38f, 26f), new Vector2(256f, 54f));

            UnityEngine.UI.Button setApplyBtn = CreateTacticalButton(settingsCard.transform, "BtnApplySettings", assets, shellBindings, LocKey.BtnSaveAndBack, new Vector2(296f, 54f), true, SoundEventId.UiClick, out _);
            SetAnchorPosSize((RectTransform)setApplyBtn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-38f, 26f), new Vector2(296f, 54f));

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

            TextMeshProUGUI aarTag = CreateLocTmp(
                aarCard.transform, "AarTag", assets, shellBindings, LocKey.AarTag,
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.2f, enCharSpacing: 5.0f, autoSize: true, minFontScale: 0.78f);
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

            UnityEngine.UI.Image armoryCard = CreateImage(armoryRoot, "ArmoryShopCard", assets.PanelChamfer, PanelTintDefault, sliced: true, raycastTarget: true);
            SetAnchorPosSize(armoryCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180f, 744f));
            AddDaylightInsetBacking(armoryCard.transform, assets, new Color(0.036f, 0.054f, 0.082f, 0.95f), inset: 5f);

            UnityEngine.UI.Image armoryTopAccent = CreateImage(armoryCard.transform, "TopAccent", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            SetAnchorPosSize(armoryTopAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(1108f, 4f));

            TextMeshProUGUI armoryTitle = CreateLocTmp(
                armoryCard.transform, "ArmoryTitle", assets, shellBindings, LocKey.ArmoryTitle,
                30f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 2.6f, enCharSpacing: 4.2f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(armoryTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -16f), new Vector2(560f, 36f));

            TextMeshProUGUI armorySubtitle = CreateLocTmp(
                armoryCard.transform, "ArmorySubtitle", assets, shellBindings, LocKey.ArmorySubtitle,
                14f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.2f, enCharSpacing: 2.0f, autoSize: true, minFontScale: 0.76f);
            SetAnchorPosSize(armorySubtitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -54f), new Vector2(720f, 20f));

            UnityEngine.UI.Image creditsPill = CreateImage(armoryCard.transform, "CreditsPill", assets.BarTac, new Color(0.165f, 0.125f, 0.045f, 0.95f), sliced: true);
            SetAnchorPosSize(creditsPill.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -20f), new Vector2(264f, 46f));
            TextMeshProUGUI armoryCreditsText = CreateTmp(
                creditsPill.transform, "CreditsText", assets,
                TacOpsLoc.Format(LocKey.ArmoryCreditsLabelFormat, 300),
                21f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center, 1.4f, autoSize: true, minFontScale: 0.74f);
            armoryCreditsText.fontStyle = FontStyles.Bold;
            StretchFull(armoryCreditsText.rectTransform, 12f, 2f, 12f, 2f);

            // LEFT COLUMN (740px wide): 7 Categorized Purchasable Weapons with 4 inline stat bars (伤害/射速/弹容/弹速)
            RectTransform weaponsCol = CreateRect(armoryCard.transform, "ArmoryWeaponsColumn");
            SetAnchorPosSize(weaponsCol, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -86f), new Vector2(740f, 568f));

            TextMeshProUGUI weaponsHdr = CreateLocTmp(
                weaponsCol, "WeaponsHeader", assets, shellBindings, LocKey.ArmoryWeaponsSection,
                14f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.8f, enCharSpacing: 3.2f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(weaponsHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(740f, 20f));

            RectTransform weaponsListRoot = CreateRect(weaponsCol, "WeaponsList");
            SetAnchorPosSize(weaponsListRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -24f), new Vector2(740f, 540f));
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

            // RIGHT COLUMN (348px wide): Ammo/Grenades + 3 Armor Cards + Live Full-Arsenal Unlock Button
            RectTransform gearCol = CreateRect(armoryCard.transform, "ArmoryGearColumn");
            SetAnchorPosSize(gearCol, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -86f), new Vector2(348f, 568f));

            TextMeshProUGUI gearHdr = CreateLocTmp(
                gearCol, "GearHeader", assets, shellBindings, LocKey.ArmoryGearSection,
                14f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.MidlineLeft, zhCharSpacing: 1.8f, enCharSpacing: 3.2f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(gearHdr.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(348f, 20f));

            RectTransform gearListRoot = CreateRect(gearCol, "GearList");
            SetAnchorPosSize(gearListRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -24f), new Vector2(348f, 414f));
            UnityEngine.UI.VerticalLayoutGroup gearVlg = gearListRoot.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            gearVlg.spacing = 10f;
            gearVlg.childControlWidth = true;
            gearVlg.childControlHeight = false;
            gearVlg.childForceExpandWidth = true;
            gearVlg.childForceExpandHeight = false;

            ArmoryItemId[] gearEntries =
            {
                ArmoryItemId.AmmoAndGrenades,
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
                armoryCards[weaponEntries.Length + i] = BuildArmoryGearCard(gearListRoot, assets, gearEntries[i]);
            }

            // Prominent Live Full-Arsenal Unlock Button pinned cleanly at bottom of Right Column
            UnityEngine.UI.Button armoryUnlockAllBtn = BuildActionPillButton(
                gearCol, "BtnArmoryUnlockAll", assets,
                TacOpsLoc.Get(LocKey.ArmoryUnlockAllBtn, GameLanguage.ZhCn),
                new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(348f, 108f),
                out TacOpsTactileButton armoryUnlockAllTac, out TMP_Text armoryUnlockAllLabel);

            // Footer: Instant Green/Amber Feedback Toast + Close Button
            UnityEngine.UI.Image armoryFeedbackBg = CreateImage(armoryCard.transform, "ArmoryFeedbackToast", assets.BarTac, new Color(0.055f, 0.185f, 0.105f, 0.94f), sliced: true);
            SetAnchorPosSize(armoryFeedbackBg.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(36f, 22f), new Vector2(740f, 46f));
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
                new Vector2(348f, 48f), isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick, out _);
            SetAnchorPosSize((RectTransform)armoryCloseBtn.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-36f, 21f), new Vector2(348f, 48f));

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
            rt.sizeDelta = new Vector2(740f, 72f);
            UnityEngine.UI.LayoutElement le = go.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 72f;
            le.minHeight = 72f;

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            UnityEngine.UI.Image accent = CreateImage(go.transform, "AccentBar", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true, raycastTarget: false);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.10f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.90f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(5f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(5f, 0f);

            // Category tag pill (left of weapon title)
            UnityEngine.UI.Image catPill = CreateImage(go.transform, "CategoryPill", assets.BarTac, new Color(0.085f, 0.140f, 0.205f, 0.94f), sliced: true);
            SetAnchorPosSize(catPill.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -6f), new Vector2(72f, 20f));
            TextMeshProUGUI catTxt = CreateTmp(
                catPill.transform, "CategoryText", assets,
                TacOpsLoc.GetCategoryName(TacOpsWeaponPresets.GetCategory(weaponId)),
                11.5f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 0.6f, autoSize: true, minFontScale: 0.72f);
            catTxt.fontStyle = FontStyles.Bold;
            StretchFull(catTxt.rectTransform, 3f, 0f, 3f, 0f);

            TextMeshProUGUI titleTxt = CreateTmp(
                go.transform, "ItemTitle", assets, $"[{slotNum}] {itemId}",
                17.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.0f, autoSize: true, minFontScale: 0.76f);
            titleTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(titleTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(98f, -4f), new Vector2(400f, 24f));

            TextMeshProUGUI descTxt = CreateTmp(
                go.transform, "ItemDesc", assets, string.Empty,
                12.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineLeft, 0.6f, autoSize: true, minFontScale: 0.74f);
            SetAnchorPosSize(descTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -30f), new Vector2(570f, 18f));

            // 4 Inline Stat Bars: 伤害 / 射速 / 弹容 / 弹速 (zero overlap, 174px each across 730px)
            TacOpsWeaponPresets.GetNormalizedStats(weaponId, out float dmgN, out float rofN, out float magN, out float velN);
            BuildArmoryMiniStat(go.transform, assets, bindings, "Dmg", LocKey.ArmoryStatDamage,   dmgN,  18f, -50f);
            BuildArmoryMiniStat(go.transform, assets, bindings, "Rof", LocKey.ArmoryStatFireRate, rofN, 192f, -50f);
            BuildArmoryMiniStat(go.transform, assets, bindings, "Mag", LocKey.ArmoryStatCapacity, magN, 366f, -50f);
            BuildArmoryMiniStat(go.transform, assets, bindings, "Vel", LocKey.ArmoryStatVelocity, velN, 540f, -50f);

            UnityEngine.UI.Image ownedBadge = CreateImage(go.transform, "OwnedBadge", assets.BarTac, new Color(0.08f, 0.24f, 0.34f, 0.95f), sliced: true);
            SetAnchorPosSize(ownedBadge.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -7f), new Vector2(88f, 24f));
            TextMeshProUGUI ownedTxt = CreateTmp(
                ownedBadge.transform, "OwnedText", assets,
                TacOpsLoc.Get(LocKey.ArmoryOwnedTag, GameLanguage.ZhCn),
                13f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 1.2f, autoSize: true, minFontScale: 0.76f);
            ownedTxt.fontStyle = FontStyles.Bold;
            StretchFull(ownedTxt.rectTransform, 4f, 1f, 4f, 1f);
            ownedBadge.gameObject.SetActive(false);

            TextMeshProUGUI priceTxt = CreateTmp(
                go.transform, "PriceText", assets, "$1400",
                19f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 1.0f, autoSize: true, minFontScale: 0.76f);
            priceTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(priceTxt.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -5f), new Vector2(104f, 26f));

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
                OwnedBadgeText = ownedTxt
            };
        }

        private static void BuildArmoryMiniStat(
            Transform parent,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            string id,
            LocKey labelKey,
            float normalizedValue,
            float xPos,
            float yPos)
        {
            TextMeshProUGUI lbl = CreateLocTmp(
                parent, $"MiniStat_{id}", assets, bindings, labelKey,
                11.5f, new Color(0.82f, 0.89f, 0.96f, 0.98f), TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 0.4f, enCharSpacing: 0.6f, autoSize: false);
            lbl.textWrappingMode = TextWrappingModes.NoWrap;
            lbl.overflowMode = TextOverflowModes.Overflow;
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(xPos, yPos), new Vector2(38f, 18f));

            UnityEngine.UI.Image track = CreateImage(parent, $"MiniTrack_{id}", assets.BarTac, TrackTint, sliced: true);
            SetAnchorPosSize(track.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(xPos + 40f, yPos - 5.5f), new Vector2(118f, 7f));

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
            ArmoryItemId itemId)
        {
            GameObject go = new GameObject($"ArmoryGear_{itemId}", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(348f, 96f);
            UnityEngine.UI.LayoutElement le = go.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 96f;
            le.minHeight = 96f;

            UnityEngine.UI.Image bg = go.GetComponent<UnityEngine.UI.Image>();
            bg.sprite = assets.ButtonTac;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.raycastTarget = true;

            UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.targetGraphic = bg;

            UnityEngine.UI.Image accent = CreateImage(go.transform, "AccentBar", assets.BarTac, TacOpsPalette.FriendlyCyan, sliced: true, raycastTarget: false);
            accent.rectTransform.anchorMin = new Vector2(0f, 0.14f);
            accent.rectTransform.anchorMax = new Vector2(0f, 0.86f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.anchoredPosition = new Vector2(5f, 0f);
            accent.rectTransform.sizeDelta = new Vector2(5f, 0f);

            TextMeshProUGUI titleTxt = CreateTmp(
                go.transform, "ItemTitle", assets, itemId.ToString(),
                17.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft, 1.0f, autoSize: true, minFontScale: 0.74f);
            titleTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(titleTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -10f), new Vector2(226f, 24f));

            TextMeshProUGUI descTxt = CreateTmp(
                go.transform, "ItemDesc", assets, string.Empty,
                12.5f, TacOpsPalette.HudTextMuted, TextAlignmentOptions.TopLeft, 0.6f, autoSize: true, minFontScale: 0.74f);
            descTxt.textWrappingMode = TextWrappingModes.Normal;
            SetAnchorPosSize(descTxt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -40f), new Vector2(310f, 44f));

            UnityEngine.UI.Image ownedBadge = CreateImage(go.transform, "OwnedBadge", assets.BarTac, new Color(0.08f, 0.24f, 0.34f, 0.95f), sliced: true);
            SetAnchorPosSize(ownedBadge.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -10f), new Vector2(78f, 24f));
            TextMeshProUGUI ownedTxt = CreateTmp(
                ownedBadge.transform, "OwnedText", assets,
                TacOpsLoc.Get(LocKey.ArmoryFullTag, GameLanguage.ZhCn),
                12.5f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center, 1.0f, autoSize: true, minFontScale: 0.76f);
            ownedTxt.fontStyle = FontStyles.Bold;
            StretchFull(ownedTxt.rectTransform, 4f, 1f, 4f, 1f);
            ownedBadge.gameObject.SetActive(false);

            TextMeshProUGUI priceTxt = CreateTmp(
                go.transform, "PriceText", assets, "$300",
                18.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 1.0f, autoSize: true, minFontScale: 0.76f);
            priceTxt.fontStyle = FontStyles.Bold;
            SetAnchorPosSize(priceTxt.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -9f), new Vector2(86f, 26f));

            TacOpsTactileButton tactile = go.GetComponent<TacOpsTactileButton>();
            tactile.Configure(bg, accent, titleTxt, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);

            return new TacOpsShellController.ArmoryCardSlot
            {
                ItemId = itemId,
                Button = btn,
                Tactile = tactile,
                TitleText = titleTxt,
                DescText = descTxt,
                PriceText = priceTxt,
                OwnedBadge = ownedBadge.gameObject,
                OwnedBadgeText = ownedTxt
            };
        }

        private static UnityEngine.UI.Button BuildLanguageCycleRow(
            Transform parent,
            string name,
            TacOpsUiAssetsSO assets,
            List<LocalizedTextBinding> bindings,
            LocKey labelKey,
            out TMP_Text valueText)
        {
            UnityEngine.UI.Image rowBg = CreateImage(parent, name, assets.BarTac, RecessedTileTint, sliced: true);
            rowBg.rectTransform.sizeDelta = new Vector2(788f, 52f);
            UnityEngine.UI.LayoutElement le = rowBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 52f;
            le.minHeight = 52f;

            TextMeshProUGUI lbl = CreateLocTmp(
                rowBg.transform, "Label", assets, bindings, labelKey,
                18.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 2.0f, enCharSpacing: 2.8f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(256f, 34f));

            GameObject btnGo = new GameObject("LanguageCycleButton", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(TacOpsTactileButton));
            btnGo.transform.SetParent(rowBg.transform, false);
            RectTransform bRt = (RectTransform)btnGo.transform;
            SetAnchorPosSize(bRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(288f, 0f), new Vector2(246f, 36f));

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
                16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center,
                zhCharSpacing: 1.2f, enCharSpacing: 1.2f, autoSize: true, minFontScale: 0.78f);
            StretchFull(btnLbl.rectTransform, left: 16f, bottom: 1f, right: 12f, top: 1f);

            TacOpsTactileButton tactile = btnGo.GetComponent<TacOpsTactileButton>();
            tactile.Configure(btnBg, accent, btnLbl, isPrimaryEmphasis: false, clickSound: SoundEventId.UiClick);

            valueText = CreateTmp(
                rowBg.transform, "LanguageValueText", assets,
                TacOpsLoc.Get(LocKey.LanguageZhCnName, GameLanguage.ZhCn),
                18f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 1.5f);
            SetAnchorPosSize(valueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(148f, 34f));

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
            out TMP_Text valueText)
        {
            UnityEngine.UI.Image rowBg = CreateImage(parent, name, assets.BarTac, RecessedTileTint, sliced: true);
            rowBg.rectTransform.sizeDelta = new Vector2(788f, 52f);
            UnityEngine.UI.LayoutElement le = rowBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 52f;
            le.minHeight = 52f;

            TextMeshProUGUI lbl = CreateLocTmp(
                rowBg.transform, "Label", assets, bindings, labelKey,
                18.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.8f, enCharSpacing: 2.6f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(256f, 34f));

            // Slider widget
            GameObject sliderGo = new GameObject("Slider", typeof(RectTransform), typeof(UnityEngine.UI.Slider));
            sliderGo.transform.SetParent(rowBg.transform, false);
            RectTransform sliderRt = (RectTransform)sliderGo.transform;
            SetAnchorPosSize(sliderRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(288f, 0f), new Vector2(372f, 28f));

            UnityEngine.UI.Image trackBg = CreateImage(sliderRt, "Background", assets.BarTac, TrackTint, sliced: true, raycastTarget: true);
            trackBg.rectTransform.anchorMin = new Vector2(0f, 0.34f);
            trackBg.rectTransform.anchorMax = new Vector2(1f, 0.66f);
            trackBg.rectTransform.offsetMin = Vector2.zero;
            trackBg.rectTransform.offsetMax = Vector2.zero;

            RectTransform fillArea = CreateRect(sliderRt, "FillArea");
            fillArea.anchorMin = new Vector2(0f, 0.34f);
            fillArea.anchorMax = new Vector2(1f, 0.66f);
            fillArea.offsetMin = Vector2.zero;
            fillArea.offsetMax = Vector2.zero;

            UnityEngine.UI.Image fillImg = CreateImage(fillArea, "Fill", assets.BarTac, TacOpsPalette.AccentAmber, sliced: true);
            StretchFull(fillImg.rectTransform);

            RectTransform handleArea = CreateRect(sliderRt, "HandleSlideArea");
            StretchFull(handleArea, left: 8f, bottom: 0f, right: 8f, top: 0f);

            UnityEngine.UI.Image handleImg = CreateImage(handleArea, "Handle", assets.BarTac, TacOpsPalette.HudTextPrimary, sliced: true, raycastTarget: true);
            handleImg.rectTransform.sizeDelta = new Vector2(18f, 24f);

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

            valueText = CreateTmp(rowBg.transform, "ValueText", assets, initialVal.ToString("0.00"), 19f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineRight, 1.2f);
            SetAnchorPosSize(valueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(96f, 34f));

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
            out UnityEngine.UI.Image checkBg)
        {
            UnityEngine.UI.Image rowBg = CreateImage(parent, name, assets.BarTac, RecessedTileTint, sliced: true);
            rowBg.rectTransform.sizeDelta = new Vector2(788f, 52f);
            UnityEngine.UI.LayoutElement le = rowBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 52f;
            le.minHeight = 52f;

            TextMeshProUGUI lbl = CreateLocTmp(
                rowBg.transform, "Label", assets, bindings, labelKey,
                18.5f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.MidlineLeft,
                zhCharSpacing: 1.8f, enCharSpacing: 2.6f, autoSize: true, minFontScale: 0.78f);
            SetAnchorPosSize(lbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(256f, 34f));

            GameObject toggleGo = new GameObject("Toggle", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Toggle));
            toggleGo.transform.SetParent(rowBg.transform, false);
            RectTransform tRt = (RectTransform)toggleGo.transform;
            SetAnchorPosSize(tRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(288f, 0f), new Vector2(156f, 34f));

            checkBg = toggleGo.GetComponent<UnityEngine.UI.Image>();
            checkBg.sprite = assets.BarTac;
            checkBg.type = UnityEngine.UI.Image.Type.Sliced;
            checkBg.color = initialOn ? TacOpsPalette.AccentAmber : new Color(0.18f, 0.24f, 0.31f, 0.92f);
            checkBg.raycastTarget = true;

            UnityEngine.UI.Image checkMark = CreateImage(toggleGo.transform, "CheckMark", assets.BarTac, TacOpsPalette.ShadowSlate, sliced: true);
            SetAnchorPosSize(checkMark.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(14f, 18f));

            TextMeshProUGUI toggleBtnTxt = CreateLocTmp(
                toggleGo.transform, "ToggleHint", assets, bindings, LocKey.ToggleButtonHint,
                16f, TacOpsPalette.HudTextPrimary, TextAlignmentOptions.Center, zhCharSpacing: 2.0f, enCharSpacing: 3.0f);
            StretchFull(toggleBtnTxt.rectTransform, left: 26f, bottom: 0f, right: 8f, top: 0f);

            UnityEngine.UI.Toggle toggle = toggleGo.GetComponent<UnityEngine.UI.Toggle>();
            toggle.targetGraphic = checkBg;
            toggle.graphic = checkMark;
            toggle.SetIsOnWithoutNotify(initialOn);

            stateText = CreateTmp(
                rowBg.transform, "StateText", assets,
                TacOpsLoc.Get(initialOn ? LocKey.StateOn : LocKey.StateOff, GameLanguage.ZhCn),
                18f, initialOn ? TacOpsPalette.AccentAmber : TacOpsPalette.HudTextMuted, TextAlignmentOptions.MidlineRight, 2.0f);
            SetAnchorPosSize(stateText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(140f, 34f));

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

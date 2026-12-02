using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using TacOps.Contracts;
using TacOps.VFX;

namespace TacOps.UI
{
    /// <summary>
    /// Drives the live tactical HUD for OPERATION: IRON KILLHOUSE / BREACH HOUSE:
    /// dynamic 4-prong crosshair + circular shotgun spread ring, kinetic hitmarker/kill confirm,
    /// directional damage arcs, low-HP vignette, vitals (HP + independent Body Armor &amp; Helmet Armor),
    /// spawn invulnerability badge, 3.0s respawn banner, bottom-right weapon card + 4-slot armory strip,
    /// scrolling top bearing compass, live FFA brawl telemetry bar, rotating bottom-left radar,
    /// animated kill feed, interaction prompt, and world-projected damage popups.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsHudController : MonoBehaviour
    {
        [Serializable]
        public sealed class WeaponSlotChip
        {
            public CanvasGroup Group;
            public UnityEngine.UI.Image BgImage;
            public UnityEngine.UI.Image AccentImage;
            public TMP_Text LabelText;
        }

        [Serializable]
        public sealed class DamageArcSlot
        {
            public RectTransform Pivot;
            public UnityEngine.UI.Image ArcImage;
            [NonSerialized] public float RemainingTime;
            [NonSerialized] public float TotalDuration;
            [NonSerialized] public float WorldBearingDeg;
            [NonSerialized] public Vector3 AttackerWorldPos;
            [NonSerialized] public bool HasWorldPos;
        }

        [Serializable]
        public sealed class KillFeedSlot
        {
            public RectTransform Root;
            public RectTransform ContentRect;
            public CanvasGroup CanvasGroup;
            public UnityEngine.UI.Image AccentBar;
            public UnityEngine.UI.Image HeadshotIcon;
            public TMP_Text ReasonText;
            public TMP_Text PointsText;
            [NonSerialized] public float Elapsed;
            [NonSerialized] public float Lifetime;
            [NonSerialized] public bool Active;
            [NonSerialized] public int OrderStamp;
        }

        private struct HostilePing
        {
            public Vector3 WorldPosition;
            public float RemainingTime;
            public float Duration;
        }

        [Header("Assets & Root")]
        [SerializeField] private TacOpsUiAssetsSO _assets;
        [SerializeField] private CanvasGroup _hudRootGroup;

        [Header("Dynamic Crosshair")]
        [SerializeField] private CanvasGroup _crosshairGroup;
        [SerializeField] private RectTransform _crosshairTop;
        [SerializeField] private RectTransform _crosshairBottom;
        [SerializeField] private RectTransform _crosshairLeft;
        [SerializeField] private RectTransform _crosshairRight;
        [SerializeField] private UnityEngine.UI.Image _crosshairTopImg;
        [SerializeField] private UnityEngine.UI.Image _crosshairBottomImg;
        [SerializeField] private UnityEngine.UI.Image _crosshairLeftImg;
        [SerializeField] private UnityEngine.UI.Image _crosshairRightImg;
        [SerializeField] private UnityEngine.UI.Image _crosshairDotImg;
        [SerializeField] private RectTransform _shotgunRingRect;
        [SerializeField] private UnityEngine.UI.Image _shotgunRingImage;

        [Header("Hitmarker & Kill Confirm")]
        [SerializeField] private RectTransform _hitmarkerRect;
        [SerializeField] private UnityEngine.UI.Image _hitmarkerImage;
        [SerializeField] private RectTransform _headshotPopRect;
        [SerializeField] private UnityEngine.UI.Image _headshotPopImage;

        [Header("Directional Damage & Low-HP Vignette")]
        [SerializeField] private DamageArcSlot[] _damageArcs = Array.Empty<DamageArcSlot>();
        [SerializeField] private UnityEngine.UI.Image _damageVignetteImage;

        [Header("Health Telemetry Strip")]
        [SerializeField] private TMP_Text _healthValueText;
        [SerializeField] private RectTransform _healthBarFillRect;
        [SerializeField] private UnityEngine.UI.Image _healthBarFillImage;
        [SerializeField] private TMP_Text _stanceStatusText;

        [Header("Bottom-Right Weapon Card")]
        [SerializeField] private UnityEngine.UI.Image _weaponCardBg;
        [SerializeField] private UnityEngine.UI.Image _weaponSilhouetteImage;
        [SerializeField] private TMP_Text _weaponNameText;
        [SerializeField] private TMP_Text _fireModeText;
        [SerializeField] private UnityEngine.UI.Image _laserPillBg;
        [SerializeField] private UnityEngine.UI.Image _laserDotImg;
        [SerializeField] private TMP_Text _laserStatusText;
        [SerializeField] private TMP_Text _magAmmoText;
        [SerializeField] private TMP_Text _reserveAmmoText;
        [SerializeField] private GameObject _reloadBarContainer;
        [SerializeField] private RectTransform _reloadBarFillRect;
        [SerializeField] private TMP_Text _fragCountText;
        [SerializeField] private CanvasGroup _reloadWarningGroup;
        [SerializeField] private TMP_Text _reloadWarningText;
        [SerializeField] private UnityEngine.UI.Image _reloadWarningBg;

        [Header("Localization Bindings")]
        [SerializeField] private LocalizedTextBinding[] _localizedTexts = Array.Empty<LocalizedTextBinding>();

        [Header("Top Bearing Compass & Wave Header")]
        [SerializeField] private RectTransform _compassStripTrack;
        [SerializeField] private float _compassPixelsPerDegree = 3.6f;
        [SerializeField] private float _compassHalfViewportWidth = 250f;
        [SerializeField] private TMP_Text _bearingText;
        [SerializeField] private UnityEngine.UI.Image[] _compassHostileBlips = Array.Empty<UnityEngine.UI.Image>();
        [SerializeField] private TMP_Text _waveBadgeText;
        [SerializeField] private TMP_Text _hostilesBadgeText;
        [SerializeField] private TMP_Text _scoreBadgeText;
        [SerializeField] private TMP_Text _objectiveSubText;

        [Header("Bottom-Left Tactical Radar")]
        [SerializeField] private RectTransform _radarSweepRect;
        [SerializeField] private RectTransform _radarNorthPipRect;
        [SerializeField] private float _radarRangeMeters = 38f;
        [SerializeField] private float _radarRadiusPixels = 78f;
        [SerializeField] private UnityEngine.UI.Image[] _radarBlipImages = Array.Empty<UnityEngine.UI.Image>();

        [Header("Kill Feed & Score Stack")]
        [SerializeField] private KillFeedSlot[] _killFeedSlots = Array.Empty<KillFeedSlot>();

        [Header("Interaction Prompt & Wave Banner")]
        [SerializeField] private CanvasGroup _interactPromptGroup;
        [SerializeField] private TMP_Text _interactPromptText;
        [SerializeField] private CanvasGroup _bannerGroup;
        [SerializeField] private RectTransform _bannerRect;
        [SerializeField] private TMP_Text _bannerTitleText;
        [SerializeField] private TMP_Text _bannerSubtitleText;
        [SerializeField] private UnityEngine.UI.Image _bannerLeftAccent;
        [SerializeField] private UnityEngine.UI.Image _bannerRightAccent;

        [Header("Phase 10A FFA Telemetry, Armor, Respawn & Slot Strip")]
        [SerializeField] private GameObject _waveRowContainer;
        [SerializeField] private GameObject _ffaTopBarRoot;
        [SerializeField] private TMP_Text _ffaTopBarText;
        [SerializeField] private TMP_Text _bodyArmorValueText;
        [SerializeField] private RectTransform _bodyArmorBarFillRect;
        [SerializeField] private UnityEngine.UI.Image _bodyArmorBarFillImage;
        [SerializeField] private TMP_Text _helmetArmorValueText;
        [SerializeField] private RectTransform _helmetArmorBarFillRect;
        [SerializeField] private UnityEngine.UI.Image _helmetArmorBarFillImage;
        [SerializeField] private UnityEngine.UI.Image _helmetArmorIconImage;
        [SerializeField] private CanvasGroup _spawnInvulnGroup;
        [SerializeField] private TMP_Text _spawnInvulnText;
        [SerializeField] private CanvasGroup _respawnOverlayGroup;
        [SerializeField] private TMP_Text _respawnCountdownText;
        [SerializeField] private RectTransform _respawnBarFillRect;
        [SerializeField] private WeaponSlotChip[] _weaponSlotChips = Array.Empty<WeaponSlotChip>();

        [Header("Phase 11A AAA Death Screen Overlay & HUD Dimming")]
        [SerializeField] private UnityEngine.UI.Image _deathBloodVignetteImage;
        [SerializeField] private UnityEngine.UI.Image _deathBandBgImage;
        [SerializeField] private RectTransform _deathHeadlineRect;
        [SerializeField] private TMP_Text _deathHeadlineText;
        [SerializeField] private TMP_Text _deathKillerText;
        [SerializeField] private UnityEngine.UI.Image _respawnBarFillImage;
        [SerializeField] private CanvasGroup _bottomLeftHudGroup;
        [SerializeField] private CanvasGroup _bottomRightHudGroup;

        // Kinetic hitmarker colors (high-contrast daylight readable)
        private static readonly Color HitColorBody     = new Color(1.000f, 1.000f, 1.000f, 1f); // #FFFFFF
        private static readonly Color HitColorArmor    = new Color(1.000f, 0.690f, 0.227f, 1f); // #FFB03A
        private static readonly Color HitColorHeadshot = new Color(1.000f, 0.847f, 0.290f, 1f); // #FFD84A
        private static readonly Color HitColorKill     = new Color(1.000f, 0.169f, 0.169f, 1f); // #FF2B2B
        private static readonly Color BodyArmorSteelBlue = new Color(0.282f, 0.620f, 0.961f, 1f); // #489EF5
        private static readonly Color HelmetAmberCyan    = new Color(0.200f, 0.855f, 0.785f, 1f); // #33DAC8
        private static readonly Color HelmetGoldAccent   = new Color(0.980f, 0.780f, 0.260f, 1f); // #FAC742

        private static Texture2D s_ProceduralShotgunRingTex;
        private static Sprite s_ProceduralShotgunRingSprite;
        private static Texture2D s_ProceduralDeathBloodTex;
        private static Sprite s_ProceduralDeathBloodSprite;
        private static Texture2D s_ProceduralDeathBandTex;
        private static Sprite s_ProceduralDeathBandSprite;
        private static Texture2D s_ProceduralScopeLensTex;
        private static Sprite s_ProceduralScopeLensSprite;

        // Procedural Magnified Tactical Scope overlay (SR-7 2.6x ADS — soft peripheral focus vignette only, strictly alpha 0 in hipfire)
        private CanvasGroup _scopeOverlayGroup;
        private TMP_Text _scopeZoomBadgeText;
        private float _scopeOverlayAlpha;

        public static TacOpsHudController Instance { get; private set; }
        public float CurrentAdsBlend => _smoothedAdsBlend;
        public bool IsCrosshairHiddenForAds => _isCrosshairHiddenForAds;
        public bool IsDeathOverlayVisible => _isDeathOverlayActive;
        public float DeathBloodVignetteAlpha => _deathBloodVignetteImage != null ? _deathBloodVignetteImage.color.a : 0f;
        public string CurrentDeathHeadlineText => _deathHeadlineText != null ? _deathHeadlineText.text : string.Empty;
        public string CurrentDeathKillerText => _deathKillerText != null ? _deathKillerText.text : string.Empty;
        public float BottomLeftHudAlpha => _bottomLeftHudGroup != null ? _bottomLeftHudGroup.alpha : 1f;
        public float BottomRightHudAlpha => _bottomRightHudGroup != null ? _bottomRightHudGroup.alpha : 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            Instance = null;
            s_ProceduralShotgunRingSprite = null;
            s_ProceduralShotgunRingTex = null;
            s_ProceduralDeathBloodSprite = null;
            s_ProceduralDeathBloodTex = null;
            s_ProceduralDeathBandSprite = null;
            s_ProceduralDeathBandTex = null;
            s_ProceduralScopeLensSprite = null;
            s_ProceduralScopeLensTex = null;
        }

        /// <summary>
        /// Procedurally generates a crisp 512x512 magnified tactical scope lens frame with an unobstructed
        /// crystal-clear optical center (r &lt;= 0.435), crisp machined lens bevel, and dark peripheral frame.
        /// Strictly hidden (alpha 0) in hipfire and smoothly revealed only during SR-7 MagnifiedScope ADS.
        /// </summary>
        public static Sprite GetOrCreateScopeLensSprite()
        {
            if (s_ProceduralScopeLensSprite != null && s_ProceduralScopeLensTex != null)
            {
                return s_ProceduralScopeLensSprite;
            }

            const int size = 512;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_MagnifiedScopeLens_512",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            const float invRadius = 1f / center;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - center) * invRadius;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) * invRadius;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    // Completely transparent center & mid-screen so the 3D SR-7 scope tube and 3D Mat_Wpn_ReticleScope
                    // own 100% of the optic picture; only feather-soft dark outer-edge peripheral vignette for eye focus.
                    if (r <= 0.62f)
                    {
                        pixels[y * size + x] = new Color(0.008f, 0.012f, 0.018f, 0f);
                    }
                    else
                    {
                        float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1.38f, r));
                        pixels[y * size + x] = new Color(0.008f, 0.012f, 0.018f, t * t * 0.34f);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_ProceduralScopeLensTex = tex;
            s_ProceduralScopeLensSprite = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            s_ProceduralScopeLensSprite.name = "TacOps_MagnifiedScopeLens_Sprite";
            return s_ProceduralScopeLensSprite;
        }

        /// <summary>
        /// Procedurally generates a razor-sharp, antialiased 128x128 RGBA circular buckshot spread ring
        /// with subtle dark outer/inner hairline outlines for high-contrast daylight visibility.
        /// </summary>
        public static Sprite GetOrCreateShotgunRingSprite()
        {
            if (s_ProceduralShotgunRingSprite != null && s_ProceduralShotgunRingTex != null)
            {
                return s_ProceduralShotgunRingSprite;
            }

            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_ShotgunSpreadRing_128",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            const float invRadius = 1f / ((size - 1) * 0.5f);
            const float ringR = 0.78f;
            const float ringHalfThick = 0.036f;
            const float outlineOuter = ringHalfThick + 0.034f;
            const float aaWidth = 0.022f;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - center) * invRadius;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) * invRadius;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float distFromRing = Mathf.Abs(r - ringR);

                    // Crisp main white ring alpha (GLSL-style smoothstep across [edge0, edge1])
                    float whiteRing = 1f - SmoothStepEdge(ringHalfThick - aaWidth * 0.5f, ringHalfThick + aaWidth * 0.5f, distFromRing);
                    // Subtle dark daylight-contrast hairline outline on both inner and outer edges
                    float darkOutline = 1f - SmoothStepEdge(outlineOuter - aaWidth * 0.6f, outlineOuter + aaWidth * 0.6f, distFromRing);

                    // Subtle 4 cardinal alignment micro-notches extending outward from the ring
                    float ax = Mathf.Abs(dx);
                    float ay = Mathf.Abs(dy);
                    bool inNotchBand = r >= (ringR + ringHalfThick * 0.5f) && r <= (ringR + 0.135f);
                    float notchWhite = 0f;
                    float notchOutline = 0f;
                    if (inNotchBand)
                    {
                        float minAxis = Mathf.Min(ax, ay);
                        float tipFade = 1f - SmoothStepEdge(ringR + 0.10f, ringR + 0.135f, r);
                        notchWhite = (1f - SmoothStepEdge(0.014f, 0.032f, minAxis)) * tipFade;
                        notchOutline = (1f - SmoothStepEdge(0.034f, 0.056f, minAxis)) * tipFade;
                    }

                    float w = Mathf.Clamp01(Mathf.Max(whiteRing, notchWhite));
                    float o = Mathf.Clamp01(Mathf.Max(darkOutline, notchOutline));

                    float finalAlpha = Mathf.Clamp01(Mathf.Max(w, o * 0.78f));
                    if (finalAlpha <= 0.002f)
                    {
                        pixels[y * size + x] = Color.clear;
                    }
                    else
                    {
                        // Blend crisp pure white core over dark tactical slate (#0B1018) hairline rim
                        float coreMix = Mathf.Clamp01(w / Mathf.Max(0.001f, finalAlpha));
                        float rr = Mathf.Lerp(0.043f, 1.0f, coreMix);
                        float gg = Mathf.Lerp(0.063f, 1.0f, coreMix);
                        float bb = Mathf.Lerp(0.094f, 1.0f, coreMix);
                        pixels[y * size + x] = new Color(rr, gg, bb, finalAlpha);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);

            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.name = "UI_ShotgunSpreadRing_Procedural";

            s_ProceduralShotgunRingTex = tex;
            s_ProceduralShotgunRingSprite = sprite;
            return sprite;
        }

        private static float SmoothStepEdge(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Procedurally generates a 256x256 RGBA32 organic radial arterial blood-splatter edge vignette:
        /// strictly transparent center (r &lt; 0.42) so the fallen floor &amp; killer remain crystal-clear,
        /// surrounded by jagged dark-crimson arterial veins, corner pooling, and subtle splatter droplets.
        /// </summary>
        public static Sprite GetOrCreateDeathBloodVignetteSprite()
        {
            if (s_ProceduralDeathBloodSprite != null && s_ProceduralDeathBloodTex != null)
            {
                return s_ProceduralDeathBloodSprite;
            }

            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_DeathBloodVignette_256",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            // Deterministic splatter droplet clusters positioned strictly near outer screen edges (r >= 0.72)
            Vector3[] droplets =
            {
                new Vector3(-0.84f,  0.70f, 0.058f),
                new Vector3(-0.68f,  0.82f, 0.044f),
                new Vector3(-0.90f,  0.26f, 0.052f),
                new Vector3(-0.80f, -0.66f, 0.062f),
                new Vector3(-0.64f, -0.84f, 0.042f),
                new Vector3( 0.82f,  0.72f, 0.058f),
                new Vector3( 0.68f,  0.84f, 0.040f),
                new Vector3( 0.91f,  0.22f, 0.050f),
                new Vector3( 0.78f, -0.70f, 0.064f),
                new Vector3( 0.64f, -0.82f, 0.044f),
                new Vector3( 0.22f,  0.89f, 0.046f),
                new Vector3(-0.26f,  0.88f, 0.050f),
                new Vector3( 0.26f, -0.89f, 0.048f),
                new Vector3(-0.22f, -0.86f, 0.044f),
                new Vector3(-0.89f, -0.22f, 0.042f),
                new Vector3( 0.88f, -0.26f, 0.046f)
            };

            Color[] pixels = new Color[size * size];
            const float invHalf = 2f / (size - 1);

            // Deep arterial palette (never flat pastel pink)
            Color oxbloodEdge = new Color(0.145f, 0.010f, 0.020f, 1f);   // #250205 outer coagulated rim
            Color arterialMid = new Color(0.365f, 0.024f, 0.044f, 1f);   // #5D060B mid arterial blood
            Color wetFringe   = new Color(0.545f, 0.040f, 0.068f, 1f);   // #8B0A11 inner wet splatter edge

            for (int y = 0; y < size; y++)
            {
                float v = y * invHalf - 1f;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invHalf - 1f;
                    // Slightly elliptical for 16:9 widescreen so the fallen floor & killer remain crystal-clear in center
                    float r = Mathf.Sqrt(u * u * 0.86f + v * v * 1.02f);
                    if (r < 0.56f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    // Multi-octave organic boundary warp
                    float angle = Mathf.Atan2(v, u);
                    float nLow = Mathf.PerlinNoise(u * 2.6f + 5.2f, v * 2.6f + 3.7f);
                    float nMid = Mathf.PerlinNoise(u * 7.2f + 14.1f, v * 7.2f + 9.4f);
                    float nHigh = Mathf.PerlinNoise(u * 15.0f + 22.8f, v * 15.0f + 17.3f);
                    float angularLobes = 0.5f + 0.5f * Mathf.Sin(angle * 6f + 0.7f) * Mathf.Cos(angle * 3f - 0.4f);

                    // Jagged organic radial threshold hugging the perimeter tightly
                    float warp = (nLow - 0.5f) * 0.22f + (nMid - 0.5f) * 0.14f + (angularLobes - 0.5f) * 0.07f;
                    float warpedR = r + warp;

                    // Corner & outer border dark-crimson pool
                    float borderMask = SmoothStepEdge(0.68f, 1.12f, warpedR);
                    float cornerBoost = SmoothStepEdge(0.92f, 1.36f, Mathf.Sqrt(u * u + v * v));

                    // Crisp capillary/arterial vein tendrils radiating inward from border
                    float veinSample = Mathf.PerlinNoise(
                        u * 6.4f + Mathf.Cos(angle) * 1.6f + 31.4f,
                        v * 6.4f + Mathf.Sin(angle) * 1.6f + 19.2f);
                    float veinRidge = 1f - Mathf.Abs(veinSample * 2f - 1f);
                    veinRidge = Mathf.Pow(Mathf.Clamp01(veinRidge), 5.0f);
                    float veinReach = SmoothStepEdge(0.58f, 0.94f, r + (nMid - 0.5f) * 0.12f);
                    float veinAlpha = veinRidge * veinReach * 0.68f;

                    // Crisp organic splatter flecks along perimeter
                    float dropAlpha = 0f;
                    if (r > 0.60f)
                    {
                        for (int d = 0; d < droplets.Length; d++)
                        {
                            float du = u - droplets[d].x;
                            float dv = v - droplets[d].y;
                            float distSq = du * du + dv * dv;
                            float rad = droplets[d].z * (0.80f + 0.38f * nHigh);
                            if (distSq < rad * rad)
                            {
                                float dd = Mathf.Sqrt(distSq) / Mathf.Max(0.001f, rad);
                                float s = 1f - SmoothStepEdge(0.42f, 1.0f, dd);
                                if (s > dropAlpha) dropAlpha = s;
                            }
                        }
                    }

                    // Strict smooth zero-clamp right above r = 0.56 so the center 60%+ viewport stays razor clear
                    float centerGuard = SmoothStepEdge(0.56f, 0.66f, r);
                    float rawAlpha = Mathf.Clamp01(borderMask * 0.86f + cornerBoost * 0.36f + veinAlpha + dropAlpha * 0.64f);
                    float alpha = Mathf.Clamp01(rawAlpha * centerGuard);

                    if (alpha <= 0.002f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    // Shade deep oxblood at dense border -> rich arterial mid -> slightly brighter wet crimson tips
                    float depthMix = Mathf.Clamp01(SmoothStepEdge(0.62f, 1.18f, warpedR) + cornerBoost * 0.35f);
                    Color baseCol = Color.Lerp(wetFringe, arterialMid, SmoothStepEdge(0.15f, 0.70f, rawAlpha));
                    baseCol = Color.Lerp(baseCol, oxbloodEdge, depthMix * 0.72f);
                    // Micro organic texture grain in blood film
                    float grain = 0.90f + 0.20f * nHigh;
                    pixels[y * size + x] = new Color(
                        Mathf.Clamp01(baseCol.r * grain),
                        Mathf.Clamp01(baseCol.g * grain),
                        Mathf.Clamp01(baseCol.b * grain),
                        alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);

            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.name = "UI_DeathBloodVignette_Procedural";

            s_ProceduralDeathBloodTex = tex;
            s_ProceduralDeathBloodSprite = sprite;
            return sprite;
        }

        /// <summary>
        /// Procedurally generates a sleek horizontal dark-gradient band texture (#0A0D12 core, feathered top/bottom)
        /// for the full-width cinematic KIA death overlay band.
        /// </summary>
        public static Sprite GetOrCreateDeathBandGradientSprite()
        {
            if (s_ProceduralDeathBandSprite != null && s_ProceduralDeathBandTex != null)
            {
                return s_ProceduralDeathBandSprite;
            }

            const int width = 16;
            const int height = 64;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "TacOps_DeathBandGradient_16x64",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[width * height];
            // Sleek dark obsidian-slate #0A0D12
            const float baseR = 0.0392f;
            const float baseG = 0.0510f;
            const float baseB = 0.0706f;

            for (int y = 0; y < height; y++)
            {
                float ny = (float)y / (height - 1); // 0 bottom -> 1 top
                float distFromCenter = Mathf.Abs(ny - 0.5f) * 2f; // 0 at center -> 1 at edge
                // Dense cinematic core (0.88 alpha) tapering gently to 0.58 near the hairline borders
                float alpha = Mathf.Lerp(0.88f, 0.56f, SmoothStepEdge(0.15f, 1.0f, distFromCenter));
                // Subtle warm-crimson undertone right near top/bottom hairline borders
                float edgeCrimson = SmoothStepEdge(0.75f, 1.0f, distFromCenter) * 0.055f;
                Color rowCol = new Color(baseR + edgeCrimson, baseG, baseB, alpha);

                for (int x = 0; x < width; x++)
                {
                    pixels[y * width + x] = rowCol;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);

            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.name = "UI_DeathBandGradient_Procedural";

            s_ProceduralDeathBandTex = tex;
            s_ProceduralDeathBandSprite = sprite;
            return sprite;
        }

        // Cached runtime state
        private GameState _currentGameState = GameState.Title;
        private ReticleColorOption _reticleColorOption = ReticleColorOption.Crimson;
        private PlayerHudState _playerState;
        private WeaponHudState _weaponState;
        private WaveStatus _waveState;
        private FfaHudSnapshot _ffaState;
        private ArmorSnapshot _armorState;
        private bool _hasPlayerState;
        private bool _hasWeaponState;
        private bool _hasFfaState;
        private bool _isArmoryOpen;
        private float _displayInvulnRemaining;
        private float _displayRespawnRemaining;
        private float _smoothedShotgunDiameterPx = 114f;
        private bool _phase10ElementsBuilt;
        private bool _deathOverlayElementsBuilt;
        private bool _isDeathOverlayActive;
        private float _deathOverlayElapsed;
        private float _deathBloodAlpha;
        private string _deathKillerRawName = string.Empty;
        private bool _deathKilledByHeadshot;
        private float _hudDimAlpha = 1f;
        private int _cachedBodyArmorInt = -1;
        private int _cachedHelmetArmorInt = -1;
        private int _cachedFfaCredits = int.MinValue;
        private int _cachedFfaKills = int.MinValue;
        private int _cachedFfaAlive = int.MinValue;
        private int _cachedFfaTarget = int.MinValue;
        private BotDifficulty _cachedFfaDiff = (BotDifficulty)(-1);

        private float _hudAlpha;
        private float _smoothedSpreadPx = 12f;
        private float _smoothedAdsBlend;
        private float _externalAdsBlend;
        private int _externalAdsFrame = -10;
        private bool _isCrosshairHiddenForAds;
        private float _crosshairFireKickPx;

        // Kinetic color-coded Hitmarker & Double-X state (100% independent of hipfire crosshair group)
        private float _hitmarkerTimer;
        private float _hitmarkerElapsed;
        private float _hitmarkerDuration = 0.14f;
        private float _hitmarkerStartScale = 1.45f;
        private float _hitmarkerEndScale = 1.0f;
        private float _hitmarkerAngleDeg;
        private Color _hitmarkerColor = Color.white;
        private bool _hitmarkerShowOuter;
        private Color _hitmarkerOuterColor = Color.white;
        private float _hitmarkerOuterStartScale = 1.85f;
        private float _hitmarkerOuterEndScale = 1.16f;
        private bool _hitmarkerShowArmorTick;
        private int _lastDirectHitmarkerFrame = -10;
        private int _lastHitmarkerPriorityFrame = -10;
        private int _lastHitmarkerPriority;

        private RectTransform _hitmarkerOuterRect;
        private UnityEngine.UI.Image _hitmarkerOuterImage;
        private RectTransform _hitmarkerArmorTickRect;
        private UnityEngine.UI.Image _hitmarkerArmorTickImage;

        // Kill Confirm Pop Badge below reticle (0.75s crisp fade, never obscures center aim)
        private RectTransform _killPopRoot;
        private CanvasGroup _killPopGroup;
        private UnityEngine.UI.Image _killPopBg;
        private UnityEngine.UI.Image _killPopLeftAccent;
        private UnityEngine.UI.Image _killPopRightAccent;
        private TMP_Text _killPopText;
        private float _killPopTimer;
        private float _killPopElapsed;
        private const float KillPopDuration = 0.75f;
        private int _lastKillPopFrame = -10;
        private bool _kineticElementsBuilt;

        private float _headshotPopTimer;
        private float _headshotPopDuration = 0.42f;
        private Color _headshotPopColor = Color.white;

        private float _damageVignetteSpike;
        private float _resupplyFlashTimer;

        private float _interactAlpha;
        private bool _physicsPromptVisible;
        private string _physicsPromptText = string.Empty;
        private float _bannerTimer;
        private float _bannerDuration = 2.6f;
        private float _bannerElapsed;
        private int _lastAnnouncedWave;

        private int _cachedHealthInt = -1;
        private int _cachedBearingInt = -1;
        private int _cachedMag = -1;
        private int _cachedReserve = -1;
        private int _cachedFrags = -1;
        private int _cachedScore = -1;
        private int _lastKnownScore;
        private int _lastAnnouncedStreak;
        private int _cachedWaveNum = -1;
        private int _cachedEnemiesRem = -1;
        private int _killFeedOrderCounter;
        private float _lastKillEventUnscaledTime = -10f;
        private int _lastKillScoreAwarded;

        private readonly List<HostilePing> _hostilePings = new List<HostilePing>(16);
        private readonly List<RadarBlip> _pushedBlips = new List<RadarBlip>(32);
        private float _lastPushedBlipsTime = -10f;
        private int _damageArcCursor;

        // Exposed wire-up helper for TacOpsUiAssembler (editor & runtime safe)
        public void WireReferences(
            TacOpsUiAssetsSO assets,
            CanvasGroup hudRootGroup,
            CanvasGroup crosshairGroup,
            RectTransform chTop, RectTransform chBottom, RectTransform chLeft, RectTransform chRight,
            UnityEngine.UI.Image chTopImg, UnityEngine.UI.Image chBottomImg, UnityEngine.UI.Image chLeftImg, UnityEngine.UI.Image chRightImg,
            UnityEngine.UI.Image chDotImg,
            RectTransform hitmarkerRect, UnityEngine.UI.Image hitmarkerImg,
            RectTransform headshotPopRect, UnityEngine.UI.Image headshotPopImg,
            DamageArcSlot[] damageArcs,
            UnityEngine.UI.Image damageVignetteImg,
            TMP_Text healthValueText, RectTransform healthBarFillRect, UnityEngine.UI.Image healthBarFillImg, TMP_Text stanceStatusText,
            UnityEngine.UI.Image weaponCardBg, UnityEngine.UI.Image weaponSilhouetteImg,
            TMP_Text weaponNameText, TMP_Text fireModeText,
            UnityEngine.UI.Image laserPillBg, UnityEngine.UI.Image laserDotImg, TMP_Text laserStatusText,
            TMP_Text magAmmoText, TMP_Text reserveAmmoText,
            GameObject reloadBarContainer, RectTransform reloadBarFillRect, TMP_Text fragCountText,
            CanvasGroup reloadWarningGroup, TMP_Text reloadWarningText, UnityEngine.UI.Image reloadWarningBg,
            RectTransform compassStripTrack, float compassPxPerDeg, float compassHalfWidth, TMP_Text bearingText,
            UnityEngine.UI.Image[] compassHostileBlips,
            TMP_Text waveBadgeText, TMP_Text hostilesBadgeText, TMP_Text scoreBadgeText, TMP_Text objectiveSubText,
            RectTransform radarSweepRect, RectTransform radarNorthPipRect, UnityEngine.UI.Image[] radarBlips,
            KillFeedSlot[] killFeedSlots,
            CanvasGroup interactPromptGroup, TMP_Text interactPromptText,
            CanvasGroup bannerGroup, RectTransform bannerRect, TMP_Text bannerTitleText, TMP_Text bannerSubtitleText,
            UnityEngine.UI.Image bannerLeftAccent, UnityEngine.UI.Image bannerRightAccent,
            LocalizedTextBinding[] localizedTexts)
        {
            _assets = assets;
            _hudRootGroup = hudRootGroup;
            _crosshairGroup = crosshairGroup;
            _crosshairTop = chTop;
            _crosshairBottom = chBottom;
            _crosshairLeft = chLeft;
            _crosshairRight = chRight;
            _crosshairTopImg = chTopImg;
            _crosshairBottomImg = chBottomImg;
            _crosshairLeftImg = chLeftImg;
            _crosshairRightImg = chRightImg;
            _crosshairDotImg = chDotImg;
            _hitmarkerRect = hitmarkerRect;
            _hitmarkerImage = hitmarkerImg;
            _headshotPopRect = headshotPopRect;
            _headshotPopImage = headshotPopImg;
            _damageArcs = damageArcs ?? Array.Empty<DamageArcSlot>();
            _damageVignetteImage = damageVignetteImg;
            _healthValueText = healthValueText;
            _healthBarFillRect = healthBarFillRect;
            _healthBarFillImage = healthBarFillImg;
            _stanceStatusText = stanceStatusText;
            _weaponCardBg = weaponCardBg;
            _weaponSilhouetteImage = weaponSilhouetteImg;
            _weaponNameText = weaponNameText;
            _fireModeText = fireModeText;
            _laserPillBg = laserPillBg;
            _laserDotImg = laserDotImg;
            _laserStatusText = laserStatusText;
            _magAmmoText = magAmmoText;
            _reserveAmmoText = reserveAmmoText;
            _reloadBarContainer = reloadBarContainer;
            _reloadBarFillRect = reloadBarFillRect;
            _fragCountText = fragCountText;
            _reloadWarningGroup = reloadWarningGroup;
            _reloadWarningText = reloadWarningText;
            _reloadWarningBg = reloadWarningBg;
            _compassStripTrack = compassStripTrack;
            _compassPixelsPerDegree = compassPxPerDeg;
            _compassHalfViewportWidth = compassHalfWidth;
            _bearingText = bearingText;
            _compassHostileBlips = compassHostileBlips ?? Array.Empty<UnityEngine.UI.Image>();
            _waveBadgeText = waveBadgeText;
            _hostilesBadgeText = hostilesBadgeText;
            _scoreBadgeText = scoreBadgeText;
            _objectiveSubText = objectiveSubText;
            _radarSweepRect = radarSweepRect;
            _radarNorthPipRect = radarNorthPipRect;
            _radarBlipImages = radarBlips ?? Array.Empty<UnityEngine.UI.Image>();
            _killFeedSlots = killFeedSlots ?? Array.Empty<KillFeedSlot>();
            _interactPromptGroup = interactPromptGroup;
            _interactPromptText = interactPromptText;
            _bannerGroup = bannerGroup;
            _bannerRect = bannerRect;
            _bannerTitleText = bannerTitleText;
            _bannerSubtitleText = bannerSubtitleText;
            _bannerLeftAccent = bannerLeftAccent;
            _bannerRightAccent = bannerRightAccent;
            _localizedTexts = localizedTexts ?? Array.Empty<LocalizedTextBinding>();
        }

        public void WirePhase10Hud(
            RectTransform shotgunRingRect,
            UnityEngine.UI.Image shotgunRingImage,
            GameObject waveRowContainer,
            GameObject ffaTopBarRoot,
            TMP_Text ffaTopBarText,
            TMP_Text bodyArmorValueText,
            RectTransform bodyArmorBarFillRect,
            UnityEngine.UI.Image bodyArmorBarFillImage,
            TMP_Text helmetArmorValueText,
            RectTransform helmetArmorBarFillRect,
            UnityEngine.UI.Image helmetArmorBarFillImage,
            UnityEngine.UI.Image helmetArmorIconImage,
            CanvasGroup spawnInvulnGroup,
            TMP_Text spawnInvulnText,
            CanvasGroup respawnOverlayGroup,
            TMP_Text respawnCountdownText,
            RectTransform respawnBarFillRect,
            WeaponSlotChip[] weaponSlotChips)
        {
            _shotgunRingRect = shotgunRingRect;
            _shotgunRingImage = shotgunRingImage;
            _waveRowContainer = waveRowContainer;
            _ffaTopBarRoot = ffaTopBarRoot;
            _ffaTopBarText = ffaTopBarText;
            _bodyArmorValueText = bodyArmorValueText;
            _bodyArmorBarFillRect = bodyArmorBarFillRect;
            _bodyArmorBarFillImage = bodyArmorBarFillImage;
            _helmetArmorValueText = helmetArmorValueText;
            _helmetArmorBarFillRect = helmetArmorBarFillRect;
            _helmetArmorBarFillImage = helmetArmorBarFillImage;
            _helmetArmorIconImage = helmetArmorIconImage;
            _spawnInvulnGroup = spawnInvulnGroup;
            _spawnInvulnText = spawnInvulnText;
            _respawnOverlayGroup = respawnOverlayGroup;
            _respawnCountdownText = respawnCountdownText;
            _respawnBarFillRect = respawnBarFillRect;
            _weaponSlotChips = weaponSlotChips ?? Array.Empty<WeaponSlotChip>();
        }

        public void WirePhase11DeathHud(
            UnityEngine.UI.Image deathBloodVignetteImage,
            UnityEngine.UI.Image deathBandBgImage,
            RectTransform deathHeadlineRect,
            TMP_Text deathHeadlineText,
            TMP_Text deathKillerText,
            UnityEngine.UI.Image respawnBarFillImage,
            CanvasGroup bottomLeftHudGroup,
            CanvasGroup bottomRightHudGroup)
        {
            _deathBloodVignetteImage = deathBloodVignetteImage;
            _deathBandBgImage = deathBandBgImage;
            _deathHeadlineRect = deathHeadlineRect;
            _deathHeadlineText = deathHeadlineText;
            _deathKillerText = deathKillerText;
            _respawnBarFillImage = respawnBarFillImage;
            _bottomLeftHudGroup = bottomLeftHudGroup;
            _bottomRightHudGroup = bottomRightHudGroup;
        }

        private void Awake()
        {
            Instance = this;
            EnsureKineticFeedbackElements();
            EnsureScopeOverlayElements();
            EnsurePhase10HudElements();
            EnsureDeathOverlayElements();
            EnsureWorldDamagePopup();
            InitializeDefaultVisuals();
        }

        private void OnEnable()
        {
            Instance = this;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnLoadoutChanged += HandleLoadoutChanged;
            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
            TacOpsEvents.OnPlayerHudUpdated += HandlePlayerHudUpdated;
            TacOpsEvents.OnWeaponHudUpdated += HandleWeaponHudUpdated;
            TacOpsEvents.OnWeaponFired += HandleWeaponFired;
            TacOpsEvents.OnHitConfirmed += HandleHitConfirmed;
            TacOpsEvents.OnPlayerDamaged += HandlePlayerDamaged;
            TacOpsEvents.OnPlayerDeathDetailed += HandlePlayerDeathDetailed;
            TacOpsEvents.OnPlayerRespawned += HandlePlayerRespawned;
            TacOpsEvents.OnEnemyKilled += HandleEnemyKilled;
            TacOpsEvents.OnScoreAwarded += HandleScoreAwarded;
            TacOpsEvents.OnWaveStatusChanged += HandleWaveStatusChanged;
            TacOpsEvents.OnMatchStatsUpdated += HandleMatchStatsUpdated;
            TacOpsEvents.OnHostileShotFired += HandleHostileShotFired;
            TacOpsEvents.OnRadarBlipsUpdated += HandleRadarBlipsUpdated;
            TacOpsEvents.OnNotificationBanner += HandleNotificationBanner;
            TacOpsEvents.OnResupplyCompleted += HandleResupplyCompleted;
            TacOpsEvents.OnFfaHudChanged += HandleFfaHudChanged;
            TacOpsEvents.OnArmorChanged += HandleArmorChanged;
            TacOpsEvents.OnArmoryOpenChanged += HandleArmoryOpenChanged;
            TacOpsLoc.OnLanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnLoadoutChanged -= HandleLoadoutChanged;
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnPlayerHudUpdated -= HandlePlayerHudUpdated;
            TacOpsEvents.OnWeaponHudUpdated -= HandleWeaponHudUpdated;
            TacOpsEvents.OnWeaponFired -= HandleWeaponFired;
            TacOpsEvents.OnHitConfirmed -= HandleHitConfirmed;
            TacOpsEvents.OnPlayerDamaged -= HandlePlayerDamaged;
            TacOpsEvents.OnPlayerDeathDetailed -= HandlePlayerDeathDetailed;
            TacOpsEvents.OnPlayerRespawned -= HandlePlayerRespawned;
            TacOpsEvents.OnEnemyKilled -= HandleEnemyKilled;
            TacOpsEvents.OnScoreAwarded -= HandleScoreAwarded;
            TacOpsEvents.OnWaveStatusChanged -= HandleWaveStatusChanged;
            TacOpsEvents.OnMatchStatsUpdated -= HandleMatchStatsUpdated;
            TacOpsEvents.OnHostileShotFired -= HandleHostileShotFired;
            TacOpsEvents.OnRadarBlipsUpdated -= HandleRadarBlipsUpdated;
            TacOpsEvents.OnNotificationBanner -= HandleNotificationBanner;
            TacOpsEvents.OnResupplyCompleted -= HandleResupplyCompleted;
            TacOpsEvents.OnFfaHudChanged -= HandleFfaHudChanged;
            TacOpsEvents.OnArmorChanged -= HandleArmorChanged;
            TacOpsEvents.OnArmoryOpenChanged -= HandleArmoryOpenChanged;
            TacOpsLoc.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(Instance, this))
            {
                Instance = null;
            }
        }

        private void Start()
        {
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                _currentGameState = loop.CurrentState;
                _reticleColorOption = loop.ActiveLoadout.ReticleColor;
                HandleWaveStatusChanged(loop.CurrentWave);
                HandleMatchStatsUpdated(loop.CurrentStats);
            }
            else
            {
                _currentGameState = GameState.Title;
            }

            ApplyLocalizedTexts();
            ApplyReticleTint();
            RefreshHealthDisplay();
            RefreshWeaponDisplay();
            RefreshWaveDisplay();
            SetScoreDisplay(_lastKnownScore, force: true);

            _hudAlpha = _currentGameState == GameState.Playing ? 1f : 0f;
            if (_hudRootGroup != null)
            {
                _hudRootGroup.alpha = _hudAlpha;
                _hudRootGroup.blocksRaycasts = false;
                _hudRootGroup.interactable = false;
            }
        }

        private void InitializeDefaultVisuals()
        {
            _playerState = new PlayerHudState
            {
                Health = 100f,
                MaxHealth = 100f,
                IsGrounded = true,
                HeadingDegrees = 0f,
                InteractPrompt = TacOpsLoc.Get(LocKey.ResupplyPromptReady)
            };

            _weaponState = new WeaponHudState
            {
                WeaponId = WeaponId.M1911,
                WeaponName = TacOpsLoc.GetWeaponName(WeaponId.M1911),
                Slot = WeaponSlot.Secondary,
                FireMode = FireMode.Semi,
                AmmoInMag = 12,
                MagCapacity = 12,
                ReserveAmmo = 60,
                MaxReserveAmmo = 84,
                FragCount = 2,
                MaxFrags = 2,
                SpreadDegrees = 1.6f,
                LaserEnabled = true
            };

            _armorState = new ArmorSnapshot
            {
                BodyArmor = 0f,
                MaxBodyArmor = 100f,
                HelmetArmor = 0f,
                MaxHelmetArmor = 60f,
                InvulnRemaining = 0f
            };

            _ffaState = new FfaHudSnapshot
            {
                Kills = 0,
                Deaths = 0,
                Credits = 0,
                AliveBots = TacOpsMatchSettings.BotCount,
                TargetBotCount = TacOpsMatchSettings.BotCount,
                Difficulty = TacOpsMatchSettings.Difficulty,
                IsRespawning = false,
                RespawnRemaining = 0f,
                IsArmoryOpen = false,
                HasSmg = false,
                HasShotgun = false,
                HasCarbine = false
            };

            _waveState = new WaveStatus
            {
                WaveNumber = 1,
                TotalWaves = 5,
                EnemiesRemaining = 5,
                EnemiesTotal = 5,
                ObjectiveText = TacOpsLoc.Get(LocKey.FfaObjectiveHint),
                IsActive = true
            };

            ClearTransientIndicators();
            ApplyLocalizedTexts();
            RefreshHealthDisplay();
            RefreshArmorDisplay(force: true);
            RefreshWeaponDisplay();
            RefreshWeaponSlotStrip();
            RefreshWaveDisplay();
            RefreshFfaTopBar(force: true);
            SetScoreDisplay(0, force: true);
            ApplyReticleTint();
            ApplyCrosshairAdsVisibility(0f);
        }

        private void ClearTransientIndicators()
        {
            _externalAdsBlend = 0f;
            _externalAdsFrame = -10;
            _hitmarkerTimer = 0f;
            _hitmarkerElapsed = 0f;
            _hitmarkerShowOuter = false;
            _hitmarkerShowArmorTick = false;
            _headshotPopTimer = 0f;
            _killPopTimer = 0f;
            _killPopElapsed = 0f;
            _crosshairFireKickPx = 0f;
            _damageVignetteSpike = 0f;
            _bannerTimer = 0f;
            _interactAlpha = 0f;
            _physicsPromptVisible = false;
            _physicsPromptText = string.Empty;
            _hostilePings.Clear();

            if (_hitmarkerImage != null)
            {
                Color c = _hitmarkerImage.color;
                c.a = 0f;
                _hitmarkerImage.color = c;
            }
            if (_hitmarkerOuterImage != null)
            {
                Color c = _hitmarkerOuterImage.color;
                c.a = 0f;
                _hitmarkerOuterImage.color = c;
            }
            if (_hitmarkerArmorTickImage != null)
            {
                Color c = _hitmarkerArmorTickImage.color;
                c.a = 0f;
                _hitmarkerArmorTickImage.color = c;
            }
            if (_killPopGroup != null)
            {
                _killPopGroup.alpha = 0f;
            }
            if (_headshotPopImage != null)
            {
                Color c = _headshotPopImage.color;
                c.a = 0f;
                _headshotPopImage.color = c;
            }
            if (_damageVignetteImage != null)
            {
                Color c = TacOpsPalette.ThreatCrimson;
                c.a = 0f;
                _damageVignetteImage.color = c;
            }
            for (int i = 0; i < _damageArcs.Length; i++)
            {
                if (_damageArcs[i] != null)
                {
                    _damageArcs[i].RemainingTime = 0f;
                    if (_damageArcs[i].ArcImage != null)
                    {
                        Color c = TacOpsPalette.ThreatCrimson;
                        c.a = 0f;
                        _damageArcs[i].ArcImage.color = c;
                    }
                }
            }
            for (int i = 0; i < _compassHostileBlips.Length; i++)
            {
                if (_compassHostileBlips[i] != null)
                {
                    _compassHostileBlips[i].gameObject.SetActive(false);
                }
            }
            for (int i = 0; i < _radarBlipImages.Length; i++)
            {
                if (_radarBlipImages[i] != null)
                {
                    _radarBlipImages[i].gameObject.SetActive(false);
                }
            }
            for (int i = 0; i < _killFeedSlots.Length; i++)
            {
                if (_killFeedSlots[i] != null)
                {
                    _killFeedSlots[i].Active = false;
                    if (_killFeedSlots[i].CanvasGroup != null) _killFeedSlots[i].CanvasGroup.alpha = 0f;
                    if (_killFeedSlots[i].Root != null) _killFeedSlots[i].Root.gameObject.SetActive(false);
                }
            }
            if (_interactPromptGroup != null) _interactPromptGroup.alpha = 0f;
            if (_bannerGroup != null) _bannerGroup.alpha = 0f;
            if (_reloadWarningGroup != null) _reloadWarningGroup.alpha = 0f;
            if (_reloadBarContainer != null) _reloadBarContainer.SetActive(false);
            if (_spawnInvulnGroup != null) _spawnInvulnGroup.alpha = 0f;
            if (_respawnOverlayGroup != null) _respawnOverlayGroup.alpha = 0f;
            if (_deathBloodVignetteImage != null)
            {
                Color c = Color.white;
                c.a = 0f;
                _deathBloodVignetteImage.color = c;
            }
            _isDeathOverlayActive = false;
            _deathOverlayElapsed = 0f;
            _deathBloodAlpha = 0f;
            _deathKillerRawName = string.Empty;
            _deathKilledByHeadshot = false;
            _hudDimAlpha = 1f;
            if (_bottomLeftHudGroup != null) _bottomLeftHudGroup.alpha = 1f;
            if (_bottomRightHudGroup != null) _bottomRightHudGroup.alpha = 1f;
            _scopeOverlayAlpha = 0f;
            if (_scopeOverlayGroup != null)
            {
                _scopeOverlayGroup.alpha = 0f;
                if (_scopeOverlayGroup.gameObject.activeSelf)
                {
                    _scopeOverlayGroup.gameObject.SetActive(false);
                }
            }
            _isArmoryOpen = false;
            _displayInvulnRemaining = 0f;
            _displayRespawnRemaining = 0f;
        }

        // --- Event Handlers ---

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next == GameState.Playing && (previous == GameState.Title || previous == GameState.Loadout || previous == GameState.Victory || previous == GameState.Defeat))
            {
                _lastAnnouncedWave = 0;
                _lastAnnouncedStreak = 0;
                ClearTransientIndicators();
            }
        }

        private void HandleLanguageChanged(GameLanguage _)
        {
            ApplyLocalizedTexts();
            if (TacOpsServices.GameLoop == null || TacOpsServices.GameLoop.CurrentState != GameState.Playing)
            {
                _waveState.ObjectiveText = TacOpsLoc.Get(LocKey.HudObjectiveDefault);
                _playerState.InteractPrompt = TacOpsLoc.Get(LocKey.ResupplyPromptReady);
            }
            _cachedWaveNum = -1;
            _cachedEnemiesRem = -1;
            _cachedScore = -1;
            _cachedFrags = -1;
            RefreshHealthDisplay();
            RefreshArmorDisplay(force: true);
            RefreshWeaponDisplay();
            RefreshWeaponSlotStrip();
            RefreshWaveDisplay();
            RefreshFfaTopBar(force: true);
            SetScoreDisplay(_lastKnownScore, force: true);
            RefreshDeathTypography();
        }

        private void ApplyLocalizedTexts()
        {
            if (_localizedTexts == null) return;
            GameLanguage lang = TacOpsLoc.CurrentLanguage;
            for (int i = 0; i < _localizedTexts.Length; i++)
            {
                _localizedTexts[i].Apply(lang);
            }
        }

        private void HandleLoadoutChanged(LoadoutSelection loadout)
        {
            _reticleColorOption = loadout.ReticleColor;
            ApplyReticleTint();
            RefreshLaserBadge();
        }

        private void HandleSettingsChanged(UserSettingsData settings)
        {
            _reticleColorOption = settings.ReticleColor;
            ApplyReticleTint();
            RefreshLaserBadge();
        }

        private void HandlePlayerHudUpdated(PlayerHudState state)
        {
            _playerState = state;
            _hasPlayerState = true;
            RefreshHealthDisplay();
        }

        private void HandleWeaponHudUpdated(WeaponHudState state)
        {
            _weaponState = state;
            _hasWeaponState = true;
            RefreshWeaponDisplay();
            RefreshWeaponSlotStrip();
            ApplyCrosshairAdsVisibility(ResolveEffectiveAdsBlend());
        }

        private void HandleFfaHudChanged(FfaHudSnapshot snapshot)
        {
            _ffaState = snapshot;
            _hasFfaState = true;
            _isArmoryOpen = snapshot.IsArmoryOpen;
            _displayRespawnRemaining = snapshot.IsRespawning ? Mathf.Max(0f, snapshot.RespawnRemaining) : 0f;

            if (snapshot.IsRespawning)
            {
                if (!string.IsNullOrEmpty(snapshot.KillerName))
                {
                    _deathKillerRawName = snapshot.KillerName;
                    _deathKilledByHeadshot = snapshot.KilledByHeadshot;
                }

                if (!_isDeathOverlayActive)
                {
                    BeginDeathOverlay(_deathKillerRawName, _deathKilledByHeadshot, _displayRespawnRemaining);
                }
                else
                {
                    RefreshDeathTypography();
                }
            }
            else if (_isDeathOverlayActive)
            {
                EndDeathOverlay();
            }

            RefreshFfaTopBar(force: false);
            RefreshWeaponSlotStrip();
            ApplyCrosshairAdsVisibility(ResolveEffectiveAdsBlend());
        }

        private void HandlePlayerDeathDetailed(PlayerDeathEvent deathEvent)
        {
            BeginDeathOverlay(
                deathEvent.KillerName,
                deathEvent.KilledByHeadshot,
                TacOpsMatchSettings.RespawnSeconds);
        }

        private void HandlePlayerRespawned()
        {
            EndDeathOverlay();
        }

        private void BeginDeathOverlay(string killerRawName, bool killedByHeadshot, float respawnSeconds)
        {
            EnsureDeathOverlayElements();

            _isDeathOverlayActive = true;
            _deathOverlayElapsed = 0f;
            _deathKillerRawName = string.IsNullOrEmpty(killerRawName)
                ? TacOpsLoc.Get(LocKey.EnemyHostile)
                : killerRawName;
            _deathKilledByHeadshot = killedByHeadshot;
            _displayRespawnRemaining = respawnSeconds > 0.01f ? respawnSeconds : TacOpsMatchSettings.RespawnSeconds;

            // Clear directional damage arcs and transient hit-vignette so nothing overlaps the cinematic death band
            _damageVignetteSpike = 0f;
            if (_damageVignetteImage != null)
            {
                Color vc = _damageVignetteImage.color;
                vc.a = 0f;
                _damageVignetteImage.color = vc;
            }
            if (_damageArcs != null)
            {
                for (int i = 0; i < _damageArcs.Length; i++)
                {
                    if (_damageArcs[i] != null)
                    {
                        _damageArcs[i].RemainingTime = 0f;
                        if (_damageArcs[i].ArcImage != null)
                        {
                            Color ac = _damageArcs[i].ArcImage.color;
                            ac.a = 0f;
                            _damageArcs[i].ArcImage.color = ac;
                        }
                    }
                }
            }

            RefreshDeathTypography();

            if (_deathHeadlineRect != null)
            {
                _deathHeadlineRect.localScale = new Vector3(1.35f, 1.35f, 1f);
            }

            ApplyCrosshairAdsVisibility(ResolveEffectiveAdsBlend());
        }

        private void EndDeathOverlay()
        {
            _isDeathOverlayActive = false;
            _displayRespawnRemaining = 0f;
            _hudDimAlpha = 1f;

            if (_bottomLeftHudGroup != null) _bottomLeftHudGroup.alpha = 1f;
            if (_bottomRightHudGroup != null) _bottomRightHudGroup.alpha = 1f;

            ApplyCrosshairAdsVisibility(ResolveEffectiveAdsBlend());
        }

        private void RefreshDeathTypography()
        {
            if (_deathHeadlineText != null)
            {
                _deathHeadlineText.text = TacOpsLoc.Get(LocKey.HudRespawnTitle);
                _deathHeadlineText.characterSpacing = TacOpsLoc.IsChinese ? 12f : 14f;
            }

            if (_deathKillerText != null)
            {
                string localizedKiller = string.IsNullOrEmpty(_deathKillerRawName)
                    ? TacOpsLoc.Get(LocKey.EnemyHostile)
                    : TacOpsLoc.LocalizeEnemyName(_deathKillerRawName);
                LocKey subKey = _deathKilledByHeadshot
                    ? LocKey.DeathHeadshotByFormat
                    : LocKey.DeathEliminatedByFormat;
                _deathKillerText.text = TacOpsLoc.Format(subKey, localizedKiller);
                _deathKillerText.color = _deathKilledByHeadshot
                    ? new Color(1.000f, 0.855f, 0.340f, 1f)  // Gold-amber highlight for headshot death
                    : new Color(0.955f, 0.968f, 0.985f, 1f); // Crisp high-contrast white
            }
        }

        private void HandleArmorChanged(ArmorSnapshot snapshot)
        {
            _armorState = snapshot;
            _displayInvulnRemaining = Mathf.Max(0f, snapshot.InvulnRemaining);
            RefreshArmorDisplay(force: false);
        }

        private void HandleArmoryOpenChanged(bool isOpen)
        {
            _isArmoryOpen = isOpen;
            ApplyCrosshairAdsVisibility(ResolveEffectiveAdsBlend());
        }

        private void HandleWeaponFired(WeaponId weapon, Vector3 muzzlePos, Vector3 direction)
        {
            if (_currentGameState != GameState.Playing) return;
            if (ResolveEffectiveAdsBlend() >= 0.20f) return;

            float kick;
            switch (weapon)
            {
                case WeaponId.M870:  kick = 13.5f; break;
                case WeaponId.SR7:   kick = 15.0f; break;
                case WeaponId.HC50:  kick = 13.0f; break;
                case WeaponId.M1911: kick = 10.5f; break;
                case WeaponId.MG55:  kick = 10.2f; break;
                case WeaponId.KR76:  kick = 9.8f;  break;
                case WeaponId.MP7:   kick = 6.5f;  break;
                default:             kick = 8.5f;  break;
            }
            _crosshairFireKickPx = Mathf.Min(26f, _crosshairFireKickPx + kick);
        }

        private void HandleHitConfirmed(HitResult hit)
        {
            if (!hit.Accepted) return;

            // If TacOpsWeaponController already invoked ShowHitmarker directly this frame with full armor/zone info,
            // avoid double-triggering; still handle explosive/grenade/indirect hits seamlessly!
            if (_lastDirectHitmarkerFrame == Time.frameCount) return;

            bool isHeadshot = hit.IsHeadshot || hit.HitZone == HitZone.Head || hit.HitZone == HitZone.ArmorVisor;
            bool isArmorHit = hit.HitZone == HitZone.ArmorVisor || hit.SurfaceType == SurfaceType.Metal || hit.SurfaceType == SurfaceType.Explosive;
            bool isEnemyKill = hit.Killed && (hit.ScoreAwarded > 0 || hit.SurfaceType == SurfaceType.Flesh);
            ShowHitmarker(isHeadshot, isArmorHit, isEnemyKill, hit.ScoreAwarded);
        }

        private void HandlePlayerDamaged(float damage, Vector3 attackerWorldPosition, float remainingHealthNormalized)
        {
            _playerState.Health = remainingHealthNormalized * (_playerState.MaxHealth > 1f ? _playerState.MaxHealth : 100f);
            RefreshHealthDisplay();
            TriggerDamageIndicator(attackerWorldPosition, damage);
        }

        private void HandleEnemyKilled(KillFeedEntry entry)
        {
            bool isBotVsBot = entry.ScoreAwarded <= 0
                && !string.IsNullOrEmpty(entry.KillerName)
                && !string.Equals(entry.KillerName, "OPERATOR", StringComparison.OrdinalIgnoreCase);

            if (isBotVsBot)
            {
                string killer = TacOpsLoc.LocalizeEnemyName(entry.KillerName);
                string botVictim = TacOpsLoc.LocalizeEnemyName(entry.VictimName);
                string botLabel = entry.IsHeadshot
                    ? TacOpsLoc.Format(LocKey.KillBotVsBotHeadshotFormat, killer, botVictim)
                    : TacOpsLoc.Format(LocKey.KillBotVsBotFormat, killer, botVictim);
                PushKillFeedEntry(botLabel, string.Empty, entry.IsHeadshot, new Color(0.84f, 0.50f, 0.24f, 1f));
                return;
            }

            _lastKillEventUnscaledTime = Time.unscaledTime;
            _lastKillScoreAwarded = entry.ScoreAwarded;

            string victim = TacOpsLoc.LocalizeEnemyName(entry.VictimName);
            string label = entry.IsHeadshot ? TacOpsLoc.Format(LocKey.KillHeadshotFormat, victim) :
                           entry.IsExplosive ? TacOpsLoc.Format(LocKey.KillBlastFormat, victim) :
                           entry.IsMelee ? TacOpsLoc.Format(LocKey.KillMeleeFormat, victim) :
                           TacOpsLoc.Format(LocKey.KillEliminationFormat, victim);
            int pts = entry.ScoreAwarded > 0 ? entry.ScoreAwarded : (entry.IsHeadshot ? 150 : 100);
            PushKillFeedEntry(label, $"+{pts}", entry.IsHeadshot, entry.IsHeadshot ? TacOpsPalette.AccentAmber : TacOpsPalette.ThreatCrimson);

            // Also ensure explosion/frag/indirect kills trigger the crisp center-bottom kill pop badge
            if (_lastKillPopFrame != Time.frameCount)
            {
                TriggerKillPopBadge(entry.IsHeadshot, pts);
            }
        }

        private void HandleScoreAwarded(int points, string reasonLabel)
        {
            if (points <= 0 && string.IsNullOrEmpty(reasonLabel)) return;

            // Avoid duplicate toast if OnEnemyKilled just emitted the base kill score in the exact same frame
            bool isDuplicateBaseKill = (Time.unscaledTime - _lastKillEventUnscaledTime) < 0.05f
                && points == _lastKillScoreAwarded
                && (string.IsNullOrEmpty(reasonLabel)
                    || reasonLabel.IndexOf("ELIM", StringComparison.OrdinalIgnoreCase) >= 0
                    || reasonLabel.IndexOf("击杀", StringComparison.Ordinal) >= 0);
            if (isDuplicateBaseKill) return;

            string clean = TacOpsLoc.LocalizeScoreReason(reasonLabel, out bool isHeadshot, out bool isStreak);
            Color accent = isHeadshot || isStreak ? TacOpsPalette.AccentAmber : TacOpsPalette.FriendlyCyan;
            string ptsStr = points > 0 ? $"+{points}" : string.Empty;
            PushKillFeedEntry(clean, ptsStr, isHeadshot, accent);
        }

        private void HandleWaveStatusChanged(WaveStatus status)
        {
            bool waveChanged = status.WaveNumber > 0 && status.WaveNumber != _lastAnnouncedWave && status.IsActive && !status.IsIntermission;
            _waveState = status;
            RefreshWaveDisplay();

            if (!_hasFfaState && waveChanged && _currentGameState == GameState.Playing)
            {
                _lastAnnouncedWave = status.WaveNumber;
                if (_bannerTimer <= 0.1f)
                {
                    string sub = status.EnemiesTotal > 0
                        ? TacOpsLoc.Format(LocKey.WaveSubHostilesFormat, status.EnemiesTotal)
                        : TacOpsLoc.Get(LocKey.WaveSubInbound);
                    ShowBanner(TacOpsLoc.GetWaveStartBanner(status.WaveNumber), sub, 2.75f, TacOpsPalette.AccentAmber);
                }
            }
        }

        private void HandleMatchStatsUpdated(MatchStats stats)
        {
            SetScoreDisplay(stats.Score);
            if (stats.CurrentStreak < 3)
            {
                _lastAnnouncedStreak = stats.CurrentStreak;
            }
            else if (stats.CurrentStreak > _lastAnnouncedStreak && _currentGameState == GameState.Playing)
            {
                _lastAnnouncedStreak = stats.CurrentStreak;
                PushKillFeedEntry(TacOpsLoc.Format(LocKey.ScoreStreakFormat, stats.CurrentStreak), string.Empty, false, TacOpsPalette.AccentAmber);
            }
        }

        private void HandleHostileShotFired(Vector3 worldOrigin)
        {
            if (_hostilePings.Count >= 16)
            {
                _hostilePings.RemoveAt(0);
            }
            _hostilePings.Add(new HostilePing
            {
                WorldPosition = worldOrigin,
                RemainingTime = 2.5f,
                Duration = 2.5f
            });
        }

        private void HandleRadarBlipsUpdated(IReadOnlyList<RadarBlip> blips)
        {
            _pushedBlips.Clear();
            if (blips != null)
            {
                for (int i = 0; i < blips.Count; i++)
                {
                    _pushedBlips.Add(blips[i]);
                }
            }
            _lastPushedBlipsTime = Time.unscaledTime;
        }

        private void HandleNotificationBanner(string message, float durationSeconds)
        {
            if (string.IsNullOrEmpty(message)) return;
            float dur = durationSeconds > 0.2f ? durationSeconds : 2.6f;

            string title = TacOpsLoc.IsChinese ? message : message.ToUpperInvariant();
            string subtitle = TacOpsLoc.Get(LocKey.BannerSubDefault);
            Color accent = TacOpsPalette.AccentAmber;

            if (title.IndexOf("CLEAR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                title.IndexOf("SECURED", StringComparison.OrdinalIgnoreCase) >= 0 ||
                title.IndexOf("RESUPPL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                title.IndexOf("肃清", StringComparison.Ordinal) >= 0 ||
                title.IndexOf("补给", StringComparison.Ordinal) >= 0 ||
                title.IndexOf("补充", StringComparison.Ordinal) >= 0 ||
                title.IndexOf("安全", StringComparison.Ordinal) >= 0)
            {
                accent = TacOpsPalette.FriendlyCyan;
                subtitle = TacOpsLoc.Get(LocKey.BannerSubCleared);
            }
            else if (title.IndexOf("HEAVY", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     title.IndexOf("COMMANDER", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     title.IndexOf("WARNING", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     title.IndexOf("KIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     title.IndexOf("重装", StringComparison.Ordinal) >= 0 ||
                     title.IndexOf("指挥官", StringComparison.Ordinal) >= 0 ||
                     title.IndexOf("警告", StringComparison.Ordinal) >= 0 ||
                     title.IndexOf("阵亡", StringComparison.Ordinal) >= 0 ||
                     title.IndexOf("最终", StringComparison.Ordinal) >= 0)
            {
                accent = TacOpsPalette.ThreatCrimson;
                subtitle = TacOpsLoc.Get(LocKey.BannerSubThreat);
            }

            ShowBanner(title, subtitle, dur, accent);
        }

        private void HandleResupplyCompleted()
        {
            _resupplyFlashTimer = 0.65f;
            PushKillFeedEntry(
                TacOpsLoc.Get(LocKey.ResupplyFeedText),
                TacOpsLoc.Get(LocKey.ResupplyFeedBadge),
                false,
                TacOpsPalette.FriendlyCyan);
        }

        // --- Public Direct Controls (for deterministic UI verification & live integration) ---

        /// <summary>
        /// Sets the contextual center-bottom physics sandbox prompt (grab/throw propane/extinguisher, kick door, etc.).
        /// Seamlessly shares the InteractionPrompt widget with Resupply Station without modifying TacOpsPlayerMotor.
        /// </summary>
        public void SetPhysicsPrompt(bool visible, string promptText)
        {
            _physicsPromptVisible = visible && !string.IsNullOrEmpty(promptText);
            _physicsPromptText = _physicsPromptVisible ? promptText : string.Empty;
        }

        public void ClearPhysicsPrompt()
        {
            _physicsPromptVisible = false;
            _physicsPromptText = string.Empty;
        }

        public void SetHudVisibilityForState(GameState state, bool instant = false)
        {
            _currentGameState = state;
            if (instant)
            {
                _hudAlpha = state == GameState.Playing ? 1f : 0f;
                if (_hudRootGroup != null) _hudRootGroup.alpha = _hudAlpha;
            }
        }

        /// <summary>
        /// Direct zero-latency ADS blend feed from ProceduralWeaponRig so hipfire crosshair elements
        /// vanish immediately as the weapon optic rises into screen center (eliminating dual crosshairs).
        /// </summary>
        public void SetAdsBlend(float adsBlend)
        {
            _externalAdsBlend = Mathf.Clamp01(adsBlend);
            _externalAdsFrame = Time.frameCount;
            ApplyCrosshairAdsVisibility(ResolveEffectiveAdsBlend());
        }

        /// <summary>
        /// Triggers the kinetic color-coded hitmarker (Body White, Armor Amber + inner tick,
        /// Headshot Gold Double-X, Kill Confirm Crimson Double-X + +/-3 deg punch + below-reticle kill pop).
        /// Operates 100% independently of the hipfire crosshair group so hitmarkers flash crisply during ADS.
        /// </summary>
        public void ShowHitmarker(bool isHeadshot, bool isArmorHit, bool isKill, int scoreAwarded = 0)
        {
            EnsureKineticFeedbackElements();

            int priority = isKill ? 4 : (isHeadshot ? 3 : (isArmorHit ? 2 : 1));
            if (_lastHitmarkerPriorityFrame == Time.frameCount && priority < _lastHitmarkerPriority)
            {
                return;
            }

            _lastDirectHitmarkerFrame = Time.frameCount;
            _lastHitmarkerPriorityFrame = Time.frameCount;
            _lastHitmarkerPriority = priority;

            _hitmarkerElapsed = 0f;
            _hitmarkerShowOuter = false;
            _hitmarkerShowArmorTick = false;

            if (isKill)
            {
                _hitmarkerColor = HitColorKill;
                _hitmarkerDuration = 0.26f;
                _hitmarkerStartScale = 1.85f;
                _hitmarkerEndScale = 1.12f;
                _hitmarkerAngleDeg = UnityEngine.Random.Range(-3.2f, 3.2f);
                _hitmarkerShowOuter = true;
                _hitmarkerOuterColor = isHeadshot ? Color.Lerp(HitColorKill, HitColorHeadshot, 0.35f) : HitColorKill;
                _hitmarkerOuterStartScale = 2.15f;
                _hitmarkerOuterEndScale = 1.24f;

                int pts = scoreAwarded > 0 ? scoreAwarded : (isHeadshot ? 150 : 100);
                TriggerKillPopBadge(isHeadshot, pts);
            }
            else if (isHeadshot)
            {
                _hitmarkerColor = HitColorHeadshot;
                _hitmarkerDuration = 0.20f;
                _hitmarkerStartScale = 1.60f;
                _hitmarkerEndScale = 1.04f;
                _hitmarkerAngleDeg = UnityEngine.Random.Range(-2.0f, 2.0f);
                _hitmarkerShowOuter = true;
                _hitmarkerOuterColor = new Color(1.0f, 0.91f, 0.48f, 1f);
                _hitmarkerOuterStartScale = 1.82f;
                _hitmarkerOuterEndScale = 1.14f;
                _hitmarkerShowArmorTick = isArmorHit;
            }
            else if (isArmorHit)
            {
                _hitmarkerColor = HitColorArmor;
                _hitmarkerDuration = 0.16f;
                _hitmarkerStartScale = 1.50f;
                _hitmarkerEndScale = 1.02f;
                _hitmarkerAngleDeg = UnityEngine.Random.Range(-1.5f, 1.5f);
                _hitmarkerShowArmorTick = true;
            }
            else
            {
                _hitmarkerColor = HitColorBody;
                _hitmarkerDuration = 0.14f;
                _hitmarkerStartScale = 1.45f;
                _hitmarkerEndScale = 1.00f;
                _hitmarkerAngleDeg = 0f;
            }

            _hitmarkerTimer = _hitmarkerDuration;

            if (_hitmarkerRect != null && !_hitmarkerRect.gameObject.activeSelf)
            {
                _hitmarkerRect.gameObject.SetActive(true);
            }

            if (isHeadshot)
            {
                _headshotPopDuration = isKill ? 0.44f : 0.34f;
                _headshotPopTimer = _headshotPopDuration;
                _headshotPopColor = isKill ? HitColorKill : HitColorHeadshot;
            }
        }

        public void TriggerHitmarker(bool isHeadshot, bool isKill)
        {
            ShowHitmarker(isHeadshot, false, isKill, isKill ? (isHeadshot ? 150 : 100) : 0);
        }

        private void TriggerKillPopBadge(bool isHeadshot, int points)
        {
            EnsureKineticFeedbackElements();
            if (_killPopRoot == null || _killPopGroup == null || _killPopText == null)
            {
                return;
            }

            _lastKillPopFrame = Time.frameCount;
            _killPopTimer = KillPopDuration;
            _killPopElapsed = 0f;

            int safePts = points > 0 ? points : (isHeadshot ? 150 : 100);
            if (TacOpsLoc.IsChinese)
            {
                _killPopText.text = isHeadshot ? $"\u7206\u5934\u51FB\u6740 +{safePts}" : $"\u51FB\u6740 +{safePts}";
            }
            else
            {
                _killPopText.text = isHeadshot ? $"HEADSHOT +{safePts}" : $"KILL +{safePts}";
            }

            Color accent = isHeadshot ? HitColorHeadshot : HitColorKill;
            _killPopText.color = isHeadshot ? HitColorHeadshot : HitColorBody;
            if (_killPopLeftAccent != null) _killPopLeftAccent.color = accent;
            if (_killPopRightAccent != null) _killPopRightAccent.color = accent;
            if (_killPopBg != null)
            {
                _killPopBg.color = isHeadshot
                    ? new Color(0.10f, 0.075f, 0.025f, 0.90f)
                    : new Color(0.11f, 0.030f, 0.036f, 0.90f);
            }

            _killPopRoot.anchoredPosition = new Vector2(0f, -168f);
            _killPopRoot.localScale = new Vector3(1.28f, 1.28f, 1f);
            _killPopGroup.alpha = 1f;
        }

        private void EnsureKineticFeedbackElements()
        {
            if (_kineticElementsBuilt)
            {
                return;
            }
            _kineticElementsBuilt = true;

            Transform hudContainer = _hitmarkerRect != null && _hitmarkerRect.parent != null
                ? _hitmarkerRect.parent
                : transform;

            if (_crosshairGroup != null && hudContainer == _crosshairGroup.transform && _crosshairGroup.transform.parent != null)
            {
                hudContainer = _crosshairGroup.transform.parent;
            }

            // Ensure crisp daylight dark outline on primary Hitmarker X so white/gold/crimson always pops over sunlit sky
            if (_hitmarkerImage != null && _hitmarkerImage.GetComponent<UnityEngine.UI.Outline>() == null)
            {
                UnityEngine.UI.Outline primaryOutline = _hitmarkerImage.gameObject.AddComponent<UnityEngine.UI.Outline>();
                primaryOutline.effectColor = new Color(0.043f, 0.063f, 0.094f, 0.86f);
                primaryOutline.effectDistance = new Vector2(1.4f, -1.4f);
                primaryOutline.useGraphicAlpha = true;
            }

            Sprite hitmarkerSprite = _assets != null && _assets.HitmarkerX != null
                ? _assets.HitmarkerX
                : (_hitmarkerImage != null ? _hitmarkerImage.sprite : null);

            // 1. Outer Double-X overlay (expanded corner ticks for Headshots & Kill Confirm)
            if (_hitmarkerOuterRect == null && hitmarkerSprite != null)
            {
                GameObject outerGo = new GameObject("HitmarkerOuterDoubleX", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                outerGo.transform.SetParent(hudContainer, false);
                _hitmarkerOuterRect = (RectTransform)outerGo.transform;
                _hitmarkerOuterRect.anchorMin = new Vector2(0.5f, 0.5f);
                _hitmarkerOuterRect.anchorMax = new Vector2(0.5f, 0.5f);
                _hitmarkerOuterRect.pivot = new Vector2(0.5f, 0.5f);
                _hitmarkerOuterRect.anchoredPosition = Vector2.zero;
                _hitmarkerOuterRect.sizeDelta = new Vector2(64f, 64f);

                _hitmarkerOuterImage = outerGo.GetComponent<UnityEngine.UI.Image>();
                _hitmarkerOuterImage.sprite = hitmarkerSprite;
                _hitmarkerOuterImage.color = new Color(1f, 1f, 1f, 0f);
                _hitmarkerOuterImage.raycastTarget = false;

                UnityEngine.UI.Outline outerOutline = outerGo.AddComponent<UnityEngine.UI.Outline>();
                outerOutline.effectColor = new Color(0.043f, 0.063f, 0.094f, 0.85f);
                outerOutline.effectDistance = new Vector2(1.5f, -1.5f);
                outerOutline.useGraphicAlpha = true;

                TacOpsLayers.SetLayerRecursively(outerGo, TacOpsLayers.UI);
            }

            // 2. Subtle inner Armor Hit diamond tick (visible on Heavy/Commander armor & visor hits)
            if (_hitmarkerArmorTickRect == null)
            {
                Sprite tickSprite = _assets != null && _assets.BarTac != null
                    ? _assets.BarTac
                    : (_assets != null ? _assets.CrosshairDot : null);

                GameObject tickGo = new GameObject("HitmarkerArmorInnerTick", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                tickGo.transform.SetParent(hudContainer, false);
                _hitmarkerArmorTickRect = (RectTransform)tickGo.transform;
                _hitmarkerArmorTickRect.anchorMin = new Vector2(0.5f, 0.5f);
                _hitmarkerArmorTickRect.anchorMax = new Vector2(0.5f, 0.5f);
                _hitmarkerArmorTickRect.pivot = new Vector2(0.5f, 0.5f);
                _hitmarkerArmorTickRect.anchoredPosition = Vector2.zero;
                _hitmarkerArmorTickRect.sizeDelta = new Vector2(11f, 11f);
                _hitmarkerArmorTickRect.localRotation = Quaternion.Euler(0f, 0f, 45f);

                _hitmarkerArmorTickImage = tickGo.GetComponent<UnityEngine.UI.Image>();
                _hitmarkerArmorTickImage.sprite = tickSprite;
                _hitmarkerArmorTickImage.color = new Color(HitColorArmor.r, HitColorArmor.g, HitColorArmor.b, 0f);
                _hitmarkerArmorTickImage.raycastTarget = false;

                UnityEngine.UI.Outline tickOutline = tickGo.AddComponent<UnityEngine.UI.Outline>();
                tickOutline.effectColor = new Color(0.043f, 0.063f, 0.094f, 0.85f);
                tickOutline.effectDistance = new Vector2(1.1f, -1.1f);
                tickOutline.useGraphicAlpha = true;

                TacOpsLayers.SetLayerRecursively(tickGo, TacOpsLayers.UI);
            }

            // 3. Crisp Kill Confirm Pop Badge below reticle (never obscures optic center aim)
            if (_killPopRoot == null)
            {
                GameObject popGo = new GameObject("KillConfirmPopBadge", typeof(RectTransform), typeof(CanvasGroup));
                popGo.transform.SetParent(hudContainer, false);
                _killPopRoot = (RectTransform)popGo.transform;
                _killPopRoot.anchorMin = new Vector2(0.5f, 0.5f);
                _killPopRoot.anchorMax = new Vector2(0.5f, 0.5f);
                _killPopRoot.pivot = new Vector2(0.5f, 0.5f);
                _killPopRoot.anchoredPosition = new Vector2(0f, -168f);
                _killPopRoot.sizeDelta = new Vector2(188f, 28f);

                _killPopGroup = popGo.GetComponent<CanvasGroup>();
                _killPopGroup.alpha = 0f;
                _killPopGroup.blocksRaycasts = false;
                _killPopGroup.interactable = false;

                Sprite barSprite = _assets != null ? _assets.BarTac : null;

                GameObject bgGo = new GameObject("Bg", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                bgGo.transform.SetParent(popGo.transform, false);
                RectTransform bgRt = (RectTransform)bgGo.transform;
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = Vector2.zero;
                bgRt.offsetMax = Vector2.zero;
                _killPopBg = bgGo.GetComponent<UnityEngine.UI.Image>();
                _killPopBg.sprite = barSprite;
                _killPopBg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                _killPopBg.color = new Color(0.12f, 0.035f, 0.040f, 0.84f);
                _killPopBg.raycastTarget = false;

                GameObject leftTickGo = new GameObject("LeftAccent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                leftTickGo.transform.SetParent(popGo.transform, false);
                RectTransform ltRt = (RectTransform)leftTickGo.transform;
                ltRt.anchorMin = new Vector2(0f, 0.16f);
                ltRt.anchorMax = new Vector2(0f, 0.84f);
                ltRt.pivot = new Vector2(0f, 0.5f);
                ltRt.anchoredPosition = new Vector2(3f, 0f);
                ltRt.sizeDelta = new Vector2(3.5f, 0f);
                _killPopLeftAccent = leftTickGo.GetComponent<UnityEngine.UI.Image>();
                _killPopLeftAccent.sprite = barSprite;
                _killPopLeftAccent.color = HitColorKill;
                _killPopLeftAccent.raycastTarget = false;

                GameObject rightTickGo = new GameObject("RightAccent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                rightTickGo.transform.SetParent(popGo.transform, false);
                RectTransform rtRt = (RectTransform)rightTickGo.transform;
                rtRt.anchorMin = new Vector2(1f, 0.16f);
                rtRt.anchorMax = new Vector2(1f, 0.84f);
                rtRt.pivot = new Vector2(1f, 0.5f);
                rtRt.anchoredPosition = new Vector2(-3f, 0f);
                rtRt.sizeDelta = new Vector2(3.5f, 0f);
                _killPopRightAccent = rightTickGo.GetComponent<UnityEngine.UI.Image>();
                _killPopRightAccent.sprite = barSprite;
                _killPopRightAccent.color = HitColorKill;
                _killPopRightAccent.raycastTarget = false;

                GameObject txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                txtGo.transform.SetParent(popGo.transform, false);
                RectTransform txtRt = (RectTransform)txtGo.transform;
                txtRt.anchorMin = Vector2.zero;
                txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = new Vector2(10f, 1f);
                txtRt.offsetMax = new Vector2(-10f, -1f);
                TextMeshProUGUI tmp = txtGo.GetComponent<TextMeshProUGUI>();
                if (_assets != null && _assets.FontAsset != null)
                {
                    tmp.font = _assets.FontAsset;
                }
                else if (_scoreBadgeText != null && _scoreBadgeText.font != null)
                {
                    tmp.font = _scoreBadgeText.font;
                }
                tmp.fontSize = 17f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.characterSpacing = 1.4f;
                tmp.color = HitColorBody;
                tmp.raycastTarget = false;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Overflow;
                tmp.text = string.Empty;
                _killPopText = tmp;

                TacOpsLayers.SetLayerRecursively(popGo, TacOpsLayers.UI);
            }
        }

        private void EnsureWorldDamagePopup()
        {
            TacOpsWorldDamagePopup popup = GetComponent<TacOpsWorldDamagePopup>();
            if (popup == null)
            {
                popup = gameObject.AddComponent<TacOpsWorldDamagePopup>();
            }
            popup.Configure(GetComponent<Canvas>(), _assets);
        }

        private TMP_FontAsset ResolveHudFont()
        {
            if (_assets != null && _assets.FontAsset != null) return _assets.FontAsset;
            if (_scoreBadgeText != null && _scoreBadgeText.font != null) return _scoreBadgeText.font;
            if (_healthValueText != null && _healthValueText.font != null) return _healthValueText.font;
            return null;
        }

        private void EnsurePhase10HudElements()
        {
            if (_phase10ElementsBuilt)
            {
                if (_shotgunRingImage != null && _shotgunRingImage.sprite == null)
                {
                    _shotgunRingImage.sprite = (_assets != null && _assets.ShotgunSpreadRing != null)
                        ? _assets.ShotgunSpreadRing
                        : GetOrCreateShotgunRingSprite();
                }
                return;
            }
            _phase10ElementsBuilt = true;

            Transform hudRoot = transform;
            TMP_FontAsset hudFont = ResolveHudFont();
            Sprite barSprite = _assets != null ? _assets.BarTac : null;
            Sprite panelSprite = _assets != null ? _assets.PanelChamfer : barSprite;
            Sprite ringSprite = (_assets != null && _assets.ShotgunSpreadRing != null)
                ? _assets.ShotgunSpreadRing
                : GetOrCreateShotgunRingSprite();

            // 1. Circular Shotgun Crosshair Ring inside DynamicCrosshair
            if (_shotgunRingImage == null && _crosshairGroup != null)
            {
                GameObject ringGo = new GameObject("ShotgunSpreadRing", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                ringGo.transform.SetParent(_crosshairGroup.transform, false);
                _shotgunRingRect = (RectTransform)ringGo.transform;
                _shotgunRingRect.anchorMin = new Vector2(0.5f, 0.5f);
                _shotgunRingRect.anchorMax = new Vector2(0.5f, 0.5f);
                _shotgunRingRect.pivot = new Vector2(0.5f, 0.5f);
                _shotgunRingRect.anchoredPosition = Vector2.zero;
                _shotgunRingRect.sizeDelta = new Vector2(114f, 114f);

                _shotgunRingImage = ringGo.GetComponent<UnityEngine.UI.Image>();
                _shotgunRingImage.sprite = ringSprite;
                _shotgunRingImage.color = new Color(0.97f, 0.985f, 1f, 0.98f);
                _shotgunRingImage.raycastTarget = false;
                _shotgunRingImage.preserveAspect = true;
                _shotgunRingImage.enabled = false;
                TacOpsLayers.SetLayerRecursively(ringGo, TacOpsLayers.UI);
            }
            else if (_shotgunRingImage != null && _shotgunRingImage.sprite == null)
            {
                _shotgunRingImage.sprite = ringSprite;
            }

            // 2. Unified Live FFA Top Telemetry Bar (replaces Wave badges cleanly when FFA is active)
            if (_waveRowContainer == null && _waveBadgeText != null && _waveBadgeText.transform.parent != null && _waveBadgeText.transform.parent.parent != null)
            {
                _waveRowContainer = _waveBadgeText.transform.parent.parent.gameObject;
            }

            if (_ffaTopBarRoot == null)
            {
                Transform topHeader = _waveRowContainer != null ? _waveRowContainer.transform.parent : hudRoot;
                GameObject ffaGo = new GameObject("FfaTopTelemetryBar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                ffaGo.transform.SetParent(topHeader, false);
                RectTransform ffaRt = (RectTransform)ffaGo.transform;
                ffaRt.anchorMin = new Vector2(0.5f, 1f);
                ffaRt.anchorMax = new Vector2(0.5f, 1f);
                ffaRt.pivot = new Vector2(0.5f, 1f);
                ffaRt.anchoredPosition = new Vector2(0f, topHeader == hudRoot ? -86f : -66f);
                ffaRt.sizeDelta = new Vector2(724f, 34f);

                UnityEngine.UI.Image ffaBg = ffaGo.GetComponent<UnityEngine.UI.Image>();
                ffaBg.sprite = panelSprite;
                ffaBg.type = panelSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                ffaBg.color = new Color(0.043f, 0.063f, 0.094f, 0.88f);
                ffaBg.raycastTarget = false;

                GameObject ffaTxtGo = new GameObject("FfaTelemetryText", typeof(RectTransform), typeof(TextMeshProUGUI));
                ffaTxtGo.transform.SetParent(ffaGo.transform, false);
                RectTransform ftRt = (RectTransform)ffaTxtGo.transform;
                ftRt.anchorMin = Vector2.zero;
                ftRt.anchorMax = Vector2.one;
                ftRt.offsetMin = new Vector2(14f, 2f);
                ftRt.offsetMax = new Vector2(-14f, -2f);

                TextMeshProUGUI ft = ffaTxtGo.GetComponent<TextMeshProUGUI>();
                if (hudFont != null) ft.font = hudFont;
                ft.fontSize = 17f;
                ft.fontStyle = FontStyles.Bold;
                ft.alignment = TextAlignmentOptions.Center;
                ft.characterSpacing = 1.2f;
                ft.color = TacOpsPalette.HudTextPrimary;
                ft.raycastTarget = false;
                ft.textWrappingMode = TextWrappingModes.NoWrap;
                ft.enableAutoSizing = true;
                ft.fontSizeMax = 17f;
                ft.fontSizeMin = 12f;

                _ffaTopBarRoot = ffaGo;
                _ffaTopBarText = ft;
                TacOpsLayers.SetLayerRecursively(ffaGo, TacOpsLayers.UI);
            }

            // 3. Independent Body Armor + Helmet Armor Strip (runtime fallback if older scene lacks them)
            if (_bodyArmorValueText == null && _healthValueText != null && _healthValueText.transform.parent != null)
            {
                Transform healthCardTf = _healthValueText.transform.parent;
                Transform bottomLeftTf = healthCardTf.parent != null ? healthCardTf.parent : hudRoot;

                GameObject armorCardGo = new GameObject("ArmorVitalsCard", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                armorCardGo.transform.SetParent(bottomLeftTf, false);
                RectTransform acRt = (RectTransform)armorCardGo.transform;
                acRt.anchorMin = new Vector2(0f, 0f);
                acRt.anchorMax = new Vector2(0f, 0f);
                acRt.pivot = new Vector2(0f, 0f);
                acRt.anchoredPosition = new Vector2(232f, 0f);
                acRt.sizeDelta = new Vector2(198f, 56f);

                UnityEngine.UI.Image acBg = armorCardGo.GetComponent<UnityEngine.UI.Image>();
                acBg.sprite = panelSprite;
                acBg.type = panelSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                acBg.color = new Color(0.043f, 0.063f, 0.094f, 0.86f);
                acBg.raycastTarget = false;

                CreateRuntimeArmorRow(armorCardGo.transform, "BodyArmorRow", 14f, TacOpsLoc.Get(LocKey.HudBodyArmorCaption), BodyArmorSteelBlue, hudFont, barSprite,
                    out _bodyArmorValueText, out _bodyArmorBarFillRect, out _bodyArmorBarFillImage, out _);
                CreateRuntimeArmorRow(armorCardGo.transform, "HelmetArmorRow", -12f, TacOpsLoc.Get(LocKey.HudHelmetArmorCaption), HelmetAmberCyan, hudFont, barSprite,
                    out _helmetArmorValueText, out _helmetArmorBarFillRect, out _helmetArmorBarFillImage, out _helmetArmorIconImage);

                TacOpsLayers.SetLayerRecursively(armorCardGo, TacOpsLayers.UI);
            }

            // 4. Spawn Invulnerability Shield Badge (top-center subtle shield pill)
            if (_spawnInvulnGroup == null)
            {
                GameObject invGo = new GameObject("SpawnInvulnBanner", typeof(RectTransform), typeof(CanvasGroup), typeof(UnityEngine.UI.Image));
                invGo.transform.SetParent(hudRoot, false);
                RectTransform invRt = (RectTransform)invGo.transform;
                invRt.anchorMin = new Vector2(0.5f, 1f);
                invRt.anchorMax = new Vector2(0.5f, 1f);
                invRt.pivot = new Vector2(0.5f, 1f);
                invRt.anchoredPosition = new Vector2(0f, -156f);
                invRt.sizeDelta = new Vector2(286f, 32f);

                _spawnInvulnGroup = invGo.GetComponent<CanvasGroup>();
                _spawnInvulnGroup.alpha = 0f;
                _spawnInvulnGroup.blocksRaycasts = false;
                _spawnInvulnGroup.interactable = false;

                UnityEngine.UI.Image invBg = invGo.GetComponent<UnityEngine.UI.Image>();
                invBg.sprite = barSprite;
                invBg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                invBg.color = new Color(0.055f, 0.145f, 0.210f, 0.88f);
                invBg.raycastTarget = false;

                GameObject iconGo = new GameObject("ShieldPip", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                iconGo.transform.SetParent(invGo.transform, false);
                RectTransform icRt = (RectTransform)iconGo.transform;
                icRt.anchorMin = new Vector2(0f, 0.5f);
                icRt.anchorMax = new Vector2(0f, 0.5f);
                icRt.pivot = new Vector2(0f, 0.5f);
                icRt.anchoredPosition = new Vector2(14f, 0f);
                icRt.sizeDelta = new Vector2(12f, 12f);
                icRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
                UnityEngine.UI.Image icImg = iconGo.GetComponent<UnityEngine.UI.Image>();
                icImg.sprite = barSprite;
                icImg.color = TacOpsPalette.FriendlyCyan;
                icImg.raycastTarget = false;

                GameObject txtGo = new GameObject("InvulnText", typeof(RectTransform), typeof(TextMeshProUGUI));
                txtGo.transform.SetParent(invGo.transform, false);
                RectTransform tRt = (RectTransform)txtGo.transform;
                tRt.anchorMin = Vector2.zero;
                tRt.anchorMax = Vector2.one;
                tRt.offsetMin = new Vector2(34f, 1f);
                tRt.offsetMax = new Vector2(-12f, -1f);
                TextMeshProUGUI tmp = txtGo.GetComponent<TextMeshProUGUI>();
                if (hudFont != null) tmp.font = hudFont;
                tmp.fontSize = 15.5f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.color = TacOpsPalette.FriendlyCyan;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.characterSpacing = 1.4f;
                tmp.raycastTarget = false;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                _spawnInvulnText = tmp;

                TacOpsLayers.SetLayerRecursively(invGo, TacOpsLayers.UI);
            }

            // 5. 3.0s Player Respawn Overlay Banner
            if (_respawnOverlayGroup == null)
            {
                GameObject rspGo = new GameObject("PlayerRespawnOverlay", typeof(RectTransform), typeof(CanvasGroup));
                rspGo.transform.SetParent(hudRoot, false);
                RectTransform rspRt = (RectTransform)rspGo.transform;
                rspRt.anchorMin = new Vector2(0.5f, 0.5f);
                rspRt.anchorMax = new Vector2(0.5f, 0.5f);
                rspRt.pivot = new Vector2(0.5f, 0.5f);
                rspRt.anchoredPosition = new Vector2(0f, 36f);
                rspRt.sizeDelta = new Vector2(680f, 108f);

                _respawnOverlayGroup = rspGo.GetComponent<CanvasGroup>();
                _respawnOverlayGroup.alpha = 0f;
                _respawnOverlayGroup.blocksRaycasts = false;
                _respawnOverlayGroup.interactable = false;

                GameObject bgGo = new GameObject("RespawnBg", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                bgGo.transform.SetParent(rspGo.transform, false);
                RectTransform bgRt = (RectTransform)bgGo.transform;
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = Vector2.zero;
                bgRt.offsetMax = Vector2.zero;
                UnityEngine.UI.Image bgImg = bgGo.GetComponent<UnityEngine.UI.Image>();
                bgImg.sprite = panelSprite;
                bgImg.type = panelSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                bgImg.color = new Color(0.105f, 0.032f, 0.040f, 0.88f);
                bgImg.raycastTarget = false;

                GameObject cdGo = new GameObject("CountdownText", typeof(RectTransform), typeof(TextMeshProUGUI));
                cdGo.transform.SetParent(rspGo.transform, false);
                RectTransform cdRt = (RectTransform)cdGo.transform;
                cdRt.anchorMin = new Vector2(0.5f, 1f);
                cdRt.anchorMax = new Vector2(0.5f, 1f);
                cdRt.pivot = new Vector2(0.5f, 1f);
                cdRt.anchoredPosition = new Vector2(0f, -14f);
                cdRt.sizeDelta = new Vector2(640f, 36f);
                TextMeshProUGUI cdTmp = cdGo.GetComponent<TextMeshProUGUI>();
                if (hudFont != null) cdTmp.font = hudFont;
                cdTmp.fontSize = 25f;
                cdTmp.fontStyle = FontStyles.Bold;
                cdTmp.color = TacOpsPalette.HudTextPrimary;
                cdTmp.alignment = TextAlignmentOptions.Center;
                cdTmp.characterSpacing = 1.6f;
                cdTmp.raycastTarget = false;
                cdTmp.textWrappingMode = TextWrappingModes.NoWrap;
                _respawnCountdownText = cdTmp;

                GameObject subGo = new GameObject("RespawnSubHint", typeof(RectTransform), typeof(TextMeshProUGUI));
                subGo.transform.SetParent(rspGo.transform, false);
                RectTransform subRt = (RectTransform)subGo.transform;
                subRt.anchorMin = new Vector2(0.5f, 1f);
                subRt.anchorMax = new Vector2(0.5f, 1f);
                subRt.pivot = new Vector2(0.5f, 1f);
                subRt.anchoredPosition = new Vector2(0f, -52f);
                subRt.sizeDelta = new Vector2(620f, 22f);
                TextMeshProUGUI subTmp = subGo.GetComponent<TextMeshProUGUI>();
                if (hudFont != null) subTmp.font = hudFont;
                subTmp.fontSize = 14.5f;
                subTmp.color = TacOpsPalette.AccentAmber;
                subTmp.alignment = TextAlignmentOptions.Center;
                subTmp.characterSpacing = 1.4f;
                subTmp.raycastTarget = false;
                subTmp.text = TacOpsLoc.Get(LocKey.HudRespawnSubHint);

                GameObject trackGo = new GameObject("RespawnTrack", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                trackGo.transform.SetParent(rspGo.transform, false);
                RectTransform trRt = (RectTransform)trackGo.transform;
                trRt.anchorMin = new Vector2(0.5f, 0f);
                trRt.anchorMax = new Vector2(0.5f, 0f);
                trRt.pivot = new Vector2(0.5f, 0f);
                trRt.anchoredPosition = new Vector2(0f, 14f);
                trRt.sizeDelta = new Vector2(540f, 7f);
                UnityEngine.UI.Image trImg = trackGo.GetComponent<UnityEngine.UI.Image>();
                trImg.sprite = barSprite;
                trImg.color = new Color(0.05f, 0.07f, 0.10f, 0.92f);
                trImg.raycastTarget = false;

                GameObject fillGo = new GameObject("RespawnFill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                fillGo.transform.SetParent(trackGo.transform, false);
                RectTransform fRt = (RectTransform)fillGo.transform;
                fRt.anchorMin = Vector2.zero;
                fRt.anchorMax = Vector2.one;
                fRt.offsetMin = Vector2.zero;
                fRt.offsetMax = Vector2.zero;
                UnityEngine.UI.Image fImg = fillGo.GetComponent<UnityEngine.UI.Image>();
                fImg.sprite = barSprite;
                fImg.color = TacOpsPalette.ThreatCrimson;
                fImg.raycastTarget = false;
                _respawnBarFillRect = fRt;

                TacOpsLayers.SetLayerRecursively(rspGo, TacOpsLayers.UI);
            }

            // 6. 8-Slot Arsenal Weapon Strip above Bottom-Right Weapon Card (2 crisp 4-column rows: [5..8] top, [1..4] bottom)
            if ((_weaponSlotChips == null || _weaponSlotChips.Length < 8) && _weaponCardBg != null && _weaponCardBg.transform.parent != null)
            {
                Transform brRoot = _weaponCardBg.transform.parent;

                // Cleanly hide any legacy 4-chip strip when upgrading an older serialized scene at runtime
                Transform oldStrip = brRoot.Find("WeaponSlotStrip");
                if (oldStrip != null)
                {
                    oldStrip.gameObject.SetActive(false);
                }

                GameObject stripGo = new GameObject("WeaponSlotStrip8", typeof(RectTransform));
                stripGo.transform.SetParent(brRoot, false);
                RectTransform sRt = (RectTransform)stripGo.transform;
                sRt.anchorMin = new Vector2(1f, 0f);
                sRt.anchorMax = new Vector2(1f, 0f);
                sRt.pivot = new Vector2(1f, 0f);
                sRt.anchoredPosition = new Vector2(0f, 168f);
                sRt.sizeDelta = new Vector2(430f, 54f);

                _weaponSlotChips = new WeaponSlotChip[8];
                string[] defaults =
                {
                    "[1] P45", "[2] HC-50", "[3] PDW-7", "[4] B12",
                    "[5] VX-4", "[6] KR-76", "[7] MG-55", "[8] SR-7"
                };
                const float chipW = 103f;
                const float chipH = 24f;
                const float gapX = 6f;
                const float rowStepY = 28f;

                for (int i = 0; i < 8; i++)
                {
                    int col = i % 4;
                    int row = i / 4; // 0 = bottom row [1..4], 1 = top row [5..8]

                    GameObject chipGo = new GameObject($"SlotChip_{i + 1}", typeof(RectTransform), typeof(CanvasGroup), typeof(UnityEngine.UI.Image));
                    chipGo.transform.SetParent(stripGo.transform, false);
                    RectTransform cRt = (RectTransform)chipGo.transform;
                    cRt.anchorMin = new Vector2(0f, 0f);
                    cRt.anchorMax = new Vector2(0f, 0f);
                    cRt.pivot = new Vector2(0f, 0f);
                    cRt.anchoredPosition = new Vector2(col * (chipW + gapX), row * rowStepY);
                    cRt.sizeDelta = new Vector2(chipW, chipH);

                    CanvasGroup cg = chipGo.GetComponent<CanvasGroup>();
                    cg.blocksRaycasts = false;
                    cg.interactable = false;

                    UnityEngine.UI.Image bg = chipGo.GetComponent<UnityEngine.UI.Image>();
                    bg.sprite = barSprite;
                    bg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                    bg.color = new Color(0.043f, 0.063f, 0.094f, 0.86f);
                    bg.raycastTarget = false;

                    GameObject accGo = new GameObject("Accent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                    accGo.transform.SetParent(chipGo.transform, false);
                    RectTransform aRt = (RectTransform)accGo.transform;
                    aRt.anchorMin = new Vector2(0f, 0f);
                    aRt.anchorMax = new Vector2(1f, 0f);
                    aRt.pivot = new Vector2(0.5f, 0f);
                    aRt.anchoredPosition = Vector2.zero;
                    aRt.sizeDelta = new Vector2(0f, 2.5f);
                    UnityEngine.UI.Image acc = accGo.GetComponent<UnityEngine.UI.Image>();
                    acc.sprite = barSprite;
                    acc.color = TacOpsPalette.AccentAmber;
                    acc.raycastTarget = false;

                    GameObject lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                    lblGo.transform.SetParent(chipGo.transform, false);
                    RectTransform lRt = (RectTransform)lblGo.transform;
                    lRt.anchorMin = Vector2.zero;
                    lRt.anchorMax = Vector2.one;
                    lRt.offsetMin = new Vector2(3f, 2f);
                    lRt.offsetMax = new Vector2(-3f, -1f);
                    TextMeshProUGUI lbl = lblGo.GetComponent<TextMeshProUGUI>();
                    if (hudFont != null) lbl.font = hudFont;
                    lbl.fontSize = 12.5f;
                    lbl.fontStyle = FontStyles.Bold;
                    lbl.alignment = TextAlignmentOptions.Center;
                    lbl.color = TacOpsPalette.HudTextPrimary;
                    lbl.text = defaults[i];
                    lbl.raycastTarget = false;
                    lbl.textWrappingMode = TextWrappingModes.NoWrap;

                    _weaponSlotChips[i] = new WeaponSlotChip
                    {
                        Group = cg,
                        BgImage = bg,
                        AccentImage = acc,
                        LabelText = lbl
                    };
                }

                TacOpsLayers.SetLayerRecursively(stripGo, TacOpsLayers.UI);
            }
        }

        private void EnsureScopeOverlayElements()
        {
            if (_scopeOverlayGroup != null)
            {
                return;
            }

            Transform hudRoot = _hudRootGroup != null ? _hudRootGroup.transform : transform;
            TMP_FontAsset hudFont = _assets != null && _assets.FontAsset != null
                ? _assets.FontAsset
                : (_weaponNameText != null ? _weaponNameText.font : null);

            GameObject scopeGo = new GameObject("MagnifiedScopeOverlay", typeof(RectTransform), typeof(CanvasGroup));
            scopeGo.transform.SetParent(hudRoot, false);
            scopeGo.transform.SetAsFirstSibling();
            RectTransform sRt = (RectTransform)scopeGo.transform;
            sRt.anchorMin = Vector2.zero;
            sRt.anchorMax = Vector2.one;
            sRt.offsetMin = Vector2.zero;
            sRt.offsetMax = Vector2.zero;

            _scopeOverlayGroup = scopeGo.GetComponent<CanvasGroup>();
            _scopeOverlayGroup.alpha = 0f;
            _scopeOverlayGroup.blocksRaycasts = false;
            _scopeOverlayGroup.interactable = false;

            // Feather-soft outer-edge screen vignette ONLY — lets the real 3D SR-7 scope tube and
            // 3D Mat_Wpn_ReticleScope mil-dot crosshair own 100% of the optic glass cleanly.
            GameObject vigGo = new GameObject("ScopePeripheralVignette", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            vigGo.transform.SetParent(scopeGo.transform, false);
            RectTransform vigRt = (RectTransform)vigGo.transform;
            vigRt.anchorMin = Vector2.zero;
            vigRt.anchorMax = Vector2.one;
            vigRt.offsetMin = Vector2.zero;
            vigRt.offsetMax = Vector2.zero;
            UnityEngine.UI.Image vigImg = vigGo.GetComponent<UnityEngine.UI.Image>();
            vigImg.sprite = GetOrCreateScopeLensSprite();
            vigImg.color = Color.white;
            vigImg.raycastTarget = false;

            // Subtle compact "2.6X" zoom readout tucked cleanly outside lower-right edge of the 3D scope
            GameObject zoomGo = new GameObject("ScopeZoomBadge", typeof(RectTransform), typeof(TextMeshProUGUI));
            zoomGo.transform.SetParent(scopeGo.transform, false);
            RectTransform zRt = (RectTransform)zoomGo.transform;
            zRt.anchorMin = new Vector2(0.5f, 0.5f);
            zRt.anchorMax = new Vector2(0.5f, 0.5f);
            zRt.pivot = new Vector2(0.5f, 0.5f);
            zRt.anchoredPosition = new Vector2(215f, -225f);
            zRt.sizeDelta = new Vector2(88f, 24f);
            TextMeshProUGUI zTmp = zoomGo.GetComponent<TextMeshProUGUI>();
            if (hudFont != null) zTmp.font = hudFont;
            zTmp.fontSize = 14f;
            zTmp.fontStyle = FontStyles.Bold;
            zTmp.alignment = TextAlignmentOptions.MidlineLeft;
            zTmp.color = new Color(0.95f, 0.72f, 0.28f, 0.86f);
            zTmp.text = "2.6X";
            zTmp.raycastTarget = false;
            _scopeZoomBadgeText = zTmp;

            TacOpsLayers.SetLayerRecursively(scopeGo, TacOpsLayers.UI);
            scopeGo.SetActive(false);
        }

        private void EnsureDeathOverlayElements()
        {
            // Assign runtime procedural sprites even when serialized UI elements were pre-built by TacOpsUiAssembler
            if (_deathBloodVignetteImage != null && _deathBloodVignetteImage.sprite == null)
            {
                _deathBloodVignetteImage.sprite = GetOrCreateDeathBloodVignetteSprite();
            }
            if (_deathBandBgImage != null && _deathBandBgImage.sprite == null)
            {
                _deathBandBgImage.sprite = GetOrCreateDeathBandGradientSprite();
            }

            if (_deathOverlayElementsBuilt)
            {
                return;
            }
            _deathOverlayElementsBuilt = true;

            Transform hudRoot = transform;
            TMP_FontAsset hudFont = ResolveHudFont();
            Sprite barSprite = _assets != null ? _assets.BarTac : null;

            // 1. Discover or attach CanvasGroups for clean HUD dimming (minimap + vitals & weapon card -> alpha 0.18 while dead)
            if (_bottomLeftHudGroup == null)
            {
                Transform blTf = hudRoot.Find("BottomLeftRadarAndHealth");
                if (blTf == null && _healthValueText != null && _healthValueText.transform.parent != null)
                {
                    blTf = _healthValueText.transform.parent.parent != null
                        ? _healthValueText.transform.parent.parent
                        : _healthValueText.transform.parent;
                }
                if (blTf != null && blTf != hudRoot)
                {
                    _bottomLeftHudGroup = blTf.GetComponent<CanvasGroup>();
                    if (_bottomLeftHudGroup == null)
                    {
                        _bottomLeftHudGroup = blTf.gameObject.AddComponent<CanvasGroup>();
                    }
                    _bottomLeftHudGroup.blocksRaycasts = false;
                    _bottomLeftHudGroup.interactable = false;
                }
            }

            if (_bottomRightHudGroup == null)
            {
                Transform brTf = hudRoot.Find("BottomRightWeaponCard");
                if (brTf == null && _weaponCardBg != null && _weaponCardBg.transform.parent != null)
                {
                    brTf = _weaponCardBg.transform.parent;
                }
                if (brTf != null && brTf != hudRoot)
                {
                    _bottomRightHudGroup = brTf.GetComponent<CanvasGroup>();
                    if (_bottomRightHudGroup == null)
                    {
                        _bottomRightHudGroup = brTf.gameObject.AddComponent<CanvasGroup>();
                    }
                    _bottomRightHudGroup.blocksRaycasts = false;
                    _bottomRightHudGroup.interactable = false;
                }
            }

            // 2. Full-Screen Organic Radial Arterial Blood-Splatter Edge Vignette (256x256 procedural RGBA)
            if (_deathBloodVignetteImage == null)
            {
                GameObject bloodGo = new GameObject("DeathBloodVignette", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                bloodGo.transform.SetParent(hudRoot, false);
                RectTransform bRt = (RectTransform)bloodGo.transform;
                bRt.anchorMin = Vector2.zero;
                bRt.anchorMax = Vector2.one;
                bRt.pivot = new Vector2(0.5f, 0.5f);
                bRt.offsetMin = Vector2.zero;
                bRt.offsetMax = Vector2.zero;

                _deathBloodVignetteImage = bloodGo.GetComponent<UnityEngine.UI.Image>();
                _deathBloodVignetteImage.sprite = GetOrCreateDeathBloodVignetteSprite();
                _deathBloodVignetteImage.type = UnityEngine.UI.Image.Type.Simple;
                _deathBloodVignetteImage.color = new Color(1f, 1f, 1f, 0f);
                _deathBloodVignetteImage.raycastTarget = false;

                // Place behind the Death Band so typography remains razor-sharp above the arterial edge frame
                if (_respawnOverlayGroup != null && _respawnOverlayGroup.transform.parent == hudRoot)
                {
                    int targetIdx = Mathf.Max(1, _respawnOverlayGroup.transform.GetSiblingIndex());
                    bloodGo.transform.SetSiblingIndex(targetIdx);
                }
                else
                {
                    bloodGo.transform.SetAsLastSibling();
                }

                TacOpsLayers.SetLayerRecursively(bloodGo, TacOpsLayers.UI);
            }

            // 3. Upgrade legacy Phase 10A box OR construct sleek full-width Phase 11A AAA Death Band
            if (_deathHeadlineText == null || _deathKillerText == null)
            {
                RectTransform bandRoot;
                if (_respawnOverlayGroup != null)
                {
                    bandRoot = (RectTransform)_respawnOverlayGroup.transform;
                    // Clear legacy plain box children cleanly when upgrading an older scene at runtime
                    for (int i = bandRoot.childCount - 1; i >= 0; i--)
                    {
                        Destroy(bandRoot.GetChild(i).gameObject);
                    }
                }
                else
                {
                    GameObject bandGo = new GameObject("PlayerRespawnOverlay", typeof(RectTransform), typeof(CanvasGroup));
                    bandGo.transform.SetParent(hudRoot, false);
                    bandRoot = (RectTransform)bandGo.transform;
                    _respawnOverlayGroup = bandGo.GetComponent<CanvasGroup>();
                    _respawnOverlayGroup.alpha = 0f;
                    _respawnOverlayGroup.blocksRaycasts = false;
                    _respawnOverlayGroup.interactable = false;
                }

                // Full-width horizontal sleek translucent dark-gradient band centered slightly above mid-screen
                // so the lower 60% clearly showcases the fallen sideways floor view & killer!
                bandRoot.anchorMin = new Vector2(0f, 0.5f);
                bandRoot.anchorMax = new Vector2(1f, 0.5f);
                bandRoot.pivot = new Vector2(0.5f, 0.5f);
                bandRoot.anchoredPosition = new Vector2(0f, 78f);
                bandRoot.sizeDelta = new Vector2(0f, 178f);
                bandRoot.SetAsLastSibling();

                // Dark gradient backing (#0A0D12 feathered vertical gradient)
                GameObject bgGo = new GameObject("DeathBandGradientBg", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                bgGo.transform.SetParent(bandRoot, false);
                RectTransform bgRt = (RectTransform)bgGo.transform;
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = Vector2.zero;
                bgRt.offsetMax = Vector2.zero;
                _deathBandBgImage = bgGo.GetComponent<UnityEngine.UI.Image>();
                _deathBandBgImage.sprite = GetOrCreateDeathBandGradientSprite();
                _deathBandBgImage.color = Color.white;
                _deathBandBgImage.raycastTarget = false;

                // Subtle full-width crimson hairline top & bottom borders
                CreateDeathBandHairline(bandRoot, "TopCrimsonHairline", isTop: true, barSprite);
                CreateDeathBandHairline(bandRoot, "BottomCrimsonHairline", isTop: false, barSprite);

                // Dramatic bold headline ("已阵亡" / "KILLED IN ACTION") with snappy 1.35x -> 1.0x kinetic scale-in
                GameObject headGo = new GameObject("DeathHeadlineText", typeof(RectTransform), typeof(TextMeshProUGUI));
                headGo.transform.SetParent(bandRoot, false);
                _deathHeadlineRect = (RectTransform)headGo.transform;
                _deathHeadlineRect.anchorMin = new Vector2(0.5f, 1f);
                _deathHeadlineRect.anchorMax = new Vector2(0.5f, 1f);
                _deathHeadlineRect.pivot = new Vector2(0.5f, 0.5f);
                _deathHeadlineRect.anchoredPosition = new Vector2(0f, -44f);
                _deathHeadlineRect.sizeDelta = new Vector2(780f, 64f);

                TextMeshProUGUI headTmp = headGo.GetComponent<TextMeshProUGUI>();
                if (hudFont != null) headTmp.font = hudFont;
                headTmp.fontSize = 54f;
                headTmp.fontStyle = FontStyles.Bold;
                headTmp.alignment = TextAlignmentOptions.Center;
                headTmp.characterSpacing = TacOpsLoc.IsChinese ? 12f : 14f;
                headTmp.color = new Color(0.992f, 0.945f, 0.949f, 1f); // Luminous crimson-white contrast
                headTmp.text = TacOpsLoc.Get(LocKey.HudRespawnTitle);
                headTmp.raycastTarget = false;
                headTmp.textWrappingMode = TextWrappingModes.NoWrap;
                headTmp.overflowMode = TextOverflowModes.Overflow;
                _deathHeadlineText = headTmp;

                UnityEngine.UI.Outline headOutline = headGo.AddComponent<UnityEngine.UI.Outline>();
                headOutline.effectColor = new Color(0.745f, 0.105f, 0.145f, 0.92f);
                headOutline.effectDistance = new Vector2(2.0f, -2.0f);
                headOutline.useGraphicAlpha = true;

                // Left & right crimson wing hairlines flanking the headline
                CreateHeadlineWing(bandRoot, "HeadlineLeftWing", -268f, barSprite);
                CreateHeadlineWing(bandRoot, "HeadlineRightWing", 268f, barSprite);

                // Killer attribution subtitle right beneath headline ("被 {0} 击杀" / "被 {0} 爆头击杀")
                GameObject killerGo = new GameObject("DeathKillerText", typeof(RectTransform), typeof(TextMeshProUGUI));
                killerGo.transform.SetParent(bandRoot, false);
                RectTransform kRt = (RectTransform)killerGo.transform;
                kRt.anchorMin = new Vector2(0.5f, 1f);
                kRt.anchorMax = new Vector2(0.5f, 1f);
                kRt.pivot = new Vector2(0.5f, 0.5f);
                kRt.anchoredPosition = new Vector2(0f, -94f);
                kRt.sizeDelta = new Vector2(820f, 34f);
                TextMeshProUGUI killerTmp = killerGo.GetComponent<TextMeshProUGUI>();
                if (hudFont != null) killerTmp.font = hudFont;
                killerTmp.fontSize = 23f;
                killerTmp.fontStyle = FontStyles.Bold;
                killerTmp.alignment = TextAlignmentOptions.Center;
                killerTmp.characterSpacing = 2.0f;
                killerTmp.color = new Color(0.955f, 0.968f, 0.985f, 1f);
                killerTmp.text = string.Empty;
                killerTmp.raycastTarget = false;
                killerTmp.textWrappingMode = TextWrappingModes.NoWrap;
                killerTmp.enableAutoSizing = true;
                killerTmp.fontSizeMax = 23f;
                killerTmp.fontSizeMin = 15f;
                _deathKillerText = killerTmp;

                // Sleek crimson-amber shrinking respawn progress bar
                GameObject trackGo = new GameObject("RespawnProgressTrack", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                trackGo.transform.SetParent(bandRoot, false);
                RectTransform trRt = (RectTransform)trackGo.transform;
                trRt.anchorMin = new Vector2(0.5f, 0f);
                trRt.anchorMax = new Vector2(0.5f, 0f);
                trRt.pivot = new Vector2(0.5f, 0f);
                trRt.anchoredPosition = new Vector2(0f, 44f);
                trRt.sizeDelta = new Vector2(540f, 6f);
                UnityEngine.UI.Image trImg = trackGo.GetComponent<UnityEngine.UI.Image>();
                trImg.sprite = barSprite;
                trImg.color = new Color(0.06f, 0.08f, 0.12f, 0.92f);
                trImg.raycastTarget = false;

                GameObject fillGo = new GameObject("RespawnProgressFill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                fillGo.transform.SetParent(trackGo.transform, false);
                RectTransform fRt = (RectTransform)fillGo.transform;
                fRt.anchorMin = Vector2.zero;
                fRt.anchorMax = Vector2.one;
                fRt.offsetMin = Vector2.zero;
                fRt.offsetMax = Vector2.zero;
                UnityEngine.UI.Image fImg = fillGo.GetComponent<UnityEngine.UI.Image>();
                fImg.sprite = barSprite;
                fImg.color = TacOpsPalette.ThreatCrimson;
                fImg.raycastTarget = false;
                _respawnBarFillRect = fRt;
                _respawnBarFillImage = fImg;

                // Crisp status line beneath progress bar ("{0:F1} 秒后于安全点重新部署 · 已购武器与积分保留")
                GameObject statusGo = new GameObject("RespawnCountdownText", typeof(RectTransform), typeof(TextMeshProUGUI));
                statusGo.transform.SetParent(bandRoot, false);
                RectTransform stRt = (RectTransform)statusGo.transform;
                stRt.anchorMin = new Vector2(0.5f, 0f);
                stRt.anchorMax = new Vector2(0.5f, 0f);
                stRt.pivot = new Vector2(0.5f, 0f);
                stRt.anchoredPosition = new Vector2(0f, 14f);
                stRt.sizeDelta = new Vector2(880f, 24f);
                TextMeshProUGUI stTmp = statusGo.GetComponent<TextMeshProUGUI>();
                if (hudFont != null) stTmp.font = hudFont;
                stTmp.fontSize = 15.5f;
                stTmp.alignment = TextAlignmentOptions.Center;
                stTmp.characterSpacing = 1.2f;
                stTmp.color = new Color(0.82f, 0.87f, 0.93f, 0.95f);
                stTmp.text = TacOpsLoc.Format(LocKey.DeathRespawnStatusFormat, TacOpsMatchSettings.DefaultRespawnSeconds);
                stTmp.raycastTarget = false;
                stTmp.textWrappingMode = TextWrappingModes.NoWrap;
                stTmp.enableAutoSizing = true;
                stTmp.fontSizeMax = 15.5f;
                stTmp.fontSizeMin = 12f;
                _respawnCountdownText = stTmp;

                TacOpsLayers.SetLayerRecursively(bandRoot.gameObject, TacOpsLayers.UI);
            }
            else if (_respawnBarFillImage == null && _respawnBarFillRect != null)
            {
                _respawnBarFillImage = _respawnBarFillRect.GetComponent<UnityEngine.UI.Image>();
            }
        }

        private static void CreateDeathBandHairline(Transform parent, string name, bool isTop, Sprite barSprite)
        {
            GameObject lineGo = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            lineGo.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)lineGo.transform;
            rt.anchorMin = new Vector2(0f, isTop ? 1f : 0f);
            rt.anchorMax = new Vector2(1f, isTop ? 1f : 0f);
            rt.pivot = new Vector2(0.5f, isTop ? 1f : 0f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 2f);
            UnityEngine.UI.Image img = lineGo.GetComponent<UnityEngine.UI.Image>();
            img.sprite = barSprite;
            img.color = new Color(0.76f, 0.12f, 0.15f, 0.82f);
            img.raycastTarget = false;

            GameObject coreGo = new GameObject("CoreGlow", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            coreGo.transform.SetParent(lineGo.transform, false);
            RectTransform cRt = (RectTransform)coreGo.transform;
            cRt.anchorMin = new Vector2(0.5f, 0.5f);
            cRt.anchorMax = new Vector2(0.5f, 0.5f);
            cRt.pivot = new Vector2(0.5f, 0.5f);
            cRt.anchoredPosition = Vector2.zero;
            cRt.sizeDelta = new Vector2(460f, 2f);
            UnityEngine.UI.Image cImg = coreGo.GetComponent<UnityEngine.UI.Image>();
            cImg.sprite = barSprite;
            cImg.color = new Color(0.96f, 0.24f, 0.27f, 0.95f);
            cImg.raycastTarget = false;
        }

        private static void CreateHeadlineWing(Transform parent, string name, float xOffset, Sprite barSprite)
        {
            GameObject wingGo = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            wingGo.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)wingGo.transform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(xOffset, -44f);
            rt.sizeDelta = new Vector2(92f, 2f);
            UnityEngine.UI.Image img = wingGo.GetComponent<UnityEngine.UI.Image>();
            img.sprite = barSprite;
            img.color = new Color(0.88f, 0.18f, 0.21f, 0.85f);
            img.raycastTarget = false;
        }

        private static void CreateRuntimeArmorRow(
            Transform parent,
            string rowName,
            float yOffset,
            string caption,
            Color barColor,
            TMP_FontAsset font,
            Sprite barSprite,
            out TMP_Text valueText,
            out RectTransform fillRect,
            out UnityEngine.UI.Image fillImg,
            out UnityEngine.UI.Image iconImg)
        {
            GameObject rowGo = new GameObject(rowName, typeof(RectTransform));
            rowGo.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)rowGo.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, yOffset);
            rt.sizeDelta = new Vector2(180f, 22f);

            GameObject pipGo = new GameObject("Icon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            pipGo.transform.SetParent(rowGo.transform, false);
            RectTransform pRt = (RectTransform)pipGo.transform;
            pRt.anchorMin = new Vector2(0f, 0.5f);
            pRt.anchorMax = new Vector2(0f, 0.5f);
            pRt.pivot = new Vector2(0f, 0.5f);
            pRt.anchoredPosition = new Vector2(2f, 0f);
            pRt.sizeDelta = new Vector2(8f, 8f);
            pRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            iconImg = pipGo.GetComponent<UnityEngine.UI.Image>();
            iconImg.sprite = barSprite;
            iconImg.color = barColor;
            iconImg.raycastTarget = false;

            GameObject capGo = new GameObject("Caption", typeof(RectTransform), typeof(TextMeshProUGUI));
            capGo.transform.SetParent(rowGo.transform, false);
            RectTransform cRt = (RectTransform)capGo.transform;
            cRt.anchorMin = new Vector2(0f, 0.5f);
            cRt.anchorMax = new Vector2(0f, 0.5f);
            cRt.pivot = new Vector2(0f, 0.5f);
            cRt.anchoredPosition = new Vector2(16f, 0f);
            cRt.sizeDelta = new Vector2(46f, 20f);
            TextMeshProUGUI capTmp = capGo.GetComponent<TextMeshProUGUI>();
            if (font != null) capTmp.font = font;
            capTmp.fontSize = 13f;
            capTmp.color = new Color(0.75f, 0.82f, 0.89f, 1f);
            capTmp.alignment = TextAlignmentOptions.MidlineLeft;
            capTmp.text = caption;
            capTmp.raycastTarget = false;

            GameObject trackGo = new GameObject("Track", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            trackGo.transform.SetParent(rowGo.transform, false);
            RectTransform tRt = (RectTransform)trackGo.transform;
            tRt.anchorMin = new Vector2(0f, 0.5f);
            tRt.anchorMax = new Vector2(0f, 0.5f);
            tRt.pivot = new Vector2(0f, 0.5f);
            tRt.anchoredPosition = new Vector2(64f, 0f);
            tRt.sizeDelta = new Vector2(78f, 7f);
            UnityEngine.UI.Image tImg = trackGo.GetComponent<UnityEngine.UI.Image>();
            tImg.sprite = barSprite;
            tImg.color = new Color(0.06f, 0.09f, 0.13f, 0.95f);
            tImg.raycastTarget = false;

            GameObject fillGo = new GameObject("Fill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            fillRect = (RectTransform)fillGo.transform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            fillImg = fillGo.GetComponent<UnityEngine.UI.Image>();
            fillImg.sprite = barSprite;
            fillImg.color = barColor;
            fillImg.raycastTarget = false;

            GameObject valGo = new GameObject("Value", typeof(RectTransform), typeof(TextMeshProUGUI));
            valGo.transform.SetParent(rowGo.transform, false);
            RectTransform vRt = (RectTransform)valGo.transform;
            vRt.anchorMin = new Vector2(1f, 0.5f);
            vRt.anchorMax = new Vector2(1f, 0.5f);
            vRt.pivot = new Vector2(1f, 0.5f);
            vRt.anchoredPosition = Vector2.zero;
            vRt.sizeDelta = new Vector2(34f, 20f);
            TextMeshProUGUI valTmp = valGo.GetComponent<TextMeshProUGUI>();
            if (font != null) valTmp.font = font;
            valTmp.fontSize = 15f;
            valTmp.fontStyle = FontStyles.Bold;
            valTmp.color = TacOpsPalette.HudTextMuted;
            valTmp.alignment = TextAlignmentOptions.MidlineRight;
            valTmp.text = "0";
            valTmp.raycastTarget = false;
            valueText = valTmp;
        }

        public void TriggerDamageIndicator(Vector3 attackerWorldPos, float damageAmount = 15f)
        {
            if (_isDeathOverlayActive) return;

            _damageVignetteSpike = Mathf.Clamp01(_damageVignetteSpike + Mathf.Clamp(damageAmount / 45f, 0.22f, 0.65f));

            if (_damageArcs == null || _damageArcs.Length == 0) return;

            DamageArcSlot slot = _damageArcs[_damageArcCursor % _damageArcs.Length];
            _damageArcCursor++;
            if (slot == null) return;

            slot.AttackerWorldPos = attackerWorldPos;
            slot.HasWorldPos = true;
            slot.TotalDuration = 1.25f;
            slot.RemainingTime = slot.TotalDuration;

            Vector3 origin = GetPlayerWorldPosition();
            Vector3 toAttacker = attackerWorldPos - origin;
            toAttacker.y = 0f;
            slot.WorldBearingDeg = toAttacker.sqrMagnitude > 0.001f
                ? Mathf.Atan2(toAttacker.x, toAttacker.z) * Mathf.Rad2Deg
                : GetPlayerHeadingDegrees();
        }

        public void PushKillFeedEntry(string reason, string pointsText, bool showHeadshotIcon, Color accentColor)
        {
            if (_killFeedSlots == null || _killFeedSlots.Length == 0) return;

            // Choose an inactive slot, or recycle the oldest active slot
            KillFeedSlot chosen = null;
            int oldestStamp = int.MaxValue;
            for (int i = 0; i < _killFeedSlots.Length; i++)
            {
                KillFeedSlot s = _killFeedSlots[i];
                if (s == null) continue;
                if (!s.Active)
                {
                    chosen = s;
                    break;
                }
                if (s.OrderStamp < oldestStamp)
                {
                    oldestStamp = s.OrderStamp;
                    chosen = s;
                }
            }

            if (chosen == null) return;

            chosen.Active = true;
            chosen.Elapsed = 0f;
            chosen.Lifetime = 3.0f;
            chosen.OrderStamp = ++_killFeedOrderCounter;

            if (chosen.Root != null)
            {
                chosen.Root.gameObject.SetActive(true);
                chosen.Root.SetAsFirstSibling();
            }
            if (chosen.ReasonText != null) chosen.ReasonText.text = reason;
            if (chosen.PointsText != null)
            {
                chosen.PointsText.text = pointsText;
                chosen.PointsText.color = accentColor;
            }
            if (chosen.AccentBar != null) chosen.AccentBar.color = accentColor;
            if (chosen.HeadshotIcon != null)
            {
                chosen.HeadshotIcon.gameObject.SetActive(showHeadshotIcon);
                chosen.HeadshotIcon.color = accentColor;
            }
            if (chosen.CanvasGroup != null) chosen.CanvasGroup.alpha = 1f;
        }

        public void ShowBanner(string title, string subtitle, float durationSeconds, Color accentColor)
        {
            _bannerDuration = Mathf.Max(0.8f, durationSeconds);
            _bannerTimer = _bannerDuration;
            _bannerElapsed = 0f;

            if (_bannerTitleText != null) _bannerTitleText.text = title;
            if (_bannerSubtitleText != null) _bannerSubtitleText.text = subtitle;
            if (_bannerLeftAccent != null) _bannerLeftAccent.color = accentColor;
            if (_bannerRightAccent != null) _bannerRightAccent.color = accentColor;
        }

        // --- Per-Frame Update ---

        private void Update()
        {
            float dt = Time.deltaTime;
            float udt = Time.unscaledDeltaTime;

            // Smooth HUD visibility fade on unscaled time
            float targetHudAlpha = _currentGameState == GameState.Playing ? 1f : 0f;
            _hudAlpha = Mathf.MoveTowards(_hudAlpha, targetHudAlpha, udt / 0.16f);
            if (_hudRootGroup != null)
            {
                _hudRootGroup.alpha = _hudAlpha;
            }

            if (_hudAlpha <= 0.002f)
            {
                return;
            }

            float heading = GetPlayerHeadingDegrees();
            Vector3 playerPos = GetPlayerWorldPosition();

            UpdateCrosshair(dt);
            UpdateHitmarker(dt, udt);
            UpdateDamageArcs(dt, heading, playerPos);
            UpdateDamageVignette(dt);
            UpdateWeaponCardEffects(dt);
            UpdateCompass(dt, heading, playerPos);
            UpdateRadar(dt, heading, playerPos);
            UpdateKillFeed(dt);
            UpdateInteractPrompt(dt);
            UpdateBanner(dt);
            UpdateSpawnInvulnBanner(dt);
            UpdateRespawnOverlay(dt, udt);
        }

        private float GetPlayerHeadingDegrees()
        {
            if (_hasPlayerState)
            {
                return Mathf.Repeat(_playerState.HeadingDegrees, 360f);
            }
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                Vector3 fwd = mainCam.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.0001f)
                {
                    return Mathf.Repeat(Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg, 360f);
                }
            }
            return 0f;
        }

        private Vector3 GetPlayerWorldPosition()
        {
            if (_hasPlayerState)
            {
                return _playerState.Position;
            }
            Camera mainCam = Camera.main;
            return mainCam != null ? mainCam.transform.position : Vector3.zero;
        }

        private void ApplyReticleTint()
        {
            Color reticle = TacOpsPalette.GetReticleColor(_reticleColorOption);
            Color brightProngBase = new Color(0.941f, 0.957f, 0.973f, 0.98f); // #F0F4F8 crisp core over sunlit concrete
            Color prongColor = Color.Lerp(brightProngBase, reticle, 0.16f);
            prongColor.a = 0.98f;

            if (_crosshairDotImg != null) _crosshairDotImg.color = reticle;
            if (_crosshairTopImg != null) _crosshairTopImg.color = prongColor;
            if (_crosshairBottomImg != null) _crosshairBottomImg.color = prongColor;
            if (_crosshairLeftImg != null) _crosshairLeftImg.color = prongColor;
            if (_crosshairRightImg != null) _crosshairRightImg.color = prongColor;
            if (_shotgunRingImage != null)
            {
                Color ringCol = Color.Lerp(new Color(0.975f, 0.985f, 1.0f, 0.98f), reticle, 0.12f);
                ringCol.a = 0.98f;
                _shotgunRingImage.color = ringCol;
            }
        }

        private bool IsShotgunEquipped()
        {
            return _hasWeaponState && (_weaponState.WeaponId == WeaponId.M870 || _weaponState.Slot == WeaponSlot.Breacher);
        }

        private float ResolveEffectiveAdsBlend()
        {
            float stateAds = _hasWeaponState
                ? Mathf.Clamp01(_weaponState.AdsBlend)
                : (_hasPlayerState && _playerState.IsAiming ? 1f : 0f);

            if (_externalAdsFrame >= Time.frameCount - 1)
            {
                return Mathf.Clamp01(Mathf.Max(stateAds, _externalAdsBlend));
            }

            return stateAds;
        }

        private bool IsFeedbackChildOfCrosshairGroup()
        {
            if (_crosshairGroup == null) return false;
            Transform cgTf = _crosshairGroup.transform;
            if (_hitmarkerRect != null && _hitmarkerRect.IsChildOf(cgTf)) return true;
            if (_headshotPopRect != null && _headshotPopRect.IsChildOf(cgTf)) return true;
            if (_hitmarkerOuterRect != null && _hitmarkerOuterRect.IsChildOf(cgTf)) return true;
            if (_killPopRoot != null && _killPopRoot.IsChildOf(cgTf)) return true;
            return false;
        }

        private void ApplyCrosshairAdsVisibility(float adsBlend)
        {
            float clampedAds = Mathf.Clamp01(adsBlend);
            bool hideCompletely = clampedAds >= 0.20f
                || _isArmoryOpen
                || _isDeathOverlayActive
                || (_hasFfaState && _ffaState.IsRespawning);

            if (hideCompletely)
            {
                if (_crosshairGroup != null)
                {
                    _crosshairGroup.alpha = 0f;
                    if (!IsFeedbackChildOfCrosshairGroup() && _crosshairGroup.gameObject.activeSelf)
                    {
                        _crosshairGroup.gameObject.SetActive(false);
                    }
                }

                if (_crosshairTopImg != null) _crosshairTopImg.enabled = false;
                if (_crosshairBottomImg != null) _crosshairBottomImg.enabled = false;
                if (_crosshairLeftImg != null) _crosshairLeftImg.enabled = false;
                if (_crosshairRightImg != null) _crosshairRightImg.enabled = false;
                if (_crosshairDotImg != null) _crosshairDotImg.enabled = false;
                if (_shotgunRingImage != null) _shotgunRingImage.enabled = false;

                _isCrosshairHiddenForAds = true;
                return;
            }

            _isCrosshairHiddenForAds = false;

            if (_crosshairGroup != null && !_crosshairGroup.gameObject.activeSelf)
            {
                _crosshairGroup.gameObject.SetActive(true);
            }

            bool useShotgunRing = IsShotgunEquipped();
            bool showCrossBars = !useShotgunRing;

            if (_crosshairTopImg != null) _crosshairTopImg.enabled = showCrossBars;
            if (_crosshairBottomImg != null) _crosshairBottomImg.enabled = showCrossBars;
            if (_crosshairLeftImg != null) _crosshairLeftImg.enabled = showCrossBars;
            if (_crosshairRightImg != null) _crosshairRightImg.enabled = showCrossBars;

            if (_crosshairDotImg != null)
            {
                _crosshairDotImg.enabled = true;
                float dotScale = useShotgunRing ? 0.72f : 1.0f;
                _crosshairDotImg.rectTransform.localScale = new Vector3(dotScale, dotScale, 1f);
            }

            if (_shotgunRingImage != null)
            {
                if (useShotgunRing && _shotgunRingImage.sprite == null)
                {
                    _shotgunRingImage.sprite = (_assets != null && _assets.ShotgunSpreadRing != null)
                        ? _assets.ShotgunSpreadRing
                        : GetOrCreateShotgunRingSprite();
                }
                _shotgunRingImage.enabled = useShotgunRing;
            }

            if (_crosshairGroup != null)
            {
                // Smoothly fade from 1 -> 0 across adsBlend 0.05 -> 0.20 so zero pop occurs right when hidden at 0.20
                float fadeT = Mathf.Clamp01((clampedAds - 0.05f) / 0.15f);
                float adsAlpha = 1f - (fadeT * fadeT * (3f - 2f * fadeT));
                float reloadFade = (_hasWeaponState && _weaponState.IsReloading) ? 0.35f : 1f;
                _crosshairGroup.alpha = adsAlpha * reloadFade;
            }
        }

        private void UpdateCrosshair(float dt)
        {
            float effectiveAds = ResolveEffectiveAdsBlend();
            _smoothedAdsBlend = effectiveAds;

            bool wasHidden = _isCrosshairHiddenForAds;
            ApplyCrosshairAdsVisibility(effectiveAds);
            UpdateMagnifiedScopeOverlay(effectiveAds);

            // Fast decay on per-shot hipfire expansion pulse
            if (_crosshairFireKickPx > 0.01f)
            {
                _crosshairFireKickPx = Mathf.Lerp(_crosshairFireKickPx, 0f, 1f - Mathf.Exp(-26f * dt));
            }
            else
            {
                _crosshairFireKickPx = 0f;
            }

            // Skip reticle layout while completely hidden in ADS / Armory / Respawning (hitmarker remains active & independent!)
            if (_isCrosshairHiddenForAds)
            {
                _smoothedSpreadPx = 6f;
                return;
            }

            float spreadDeg = _hasWeaponState ? _weaponState.SpreadDegrees : 1.8f;
            if (_hasPlayerState)
            {
                spreadDeg += _playerState.SpeedNormalized * 0.65f;
                if (_playerState.IsSprinting) spreadDeg += 1.4f;
                if (!_playerState.IsGrounded) spreadDeg += 1.6f;
            }

            if (IsShotgunEquipped())
            {
                float targetDiameterPx = Mathf.Clamp(78f + spreadDeg * 14.5f + _crosshairFireKickPx * 2.5f, 86f, 240f);
                targetDiameterPx = Mathf.Lerp(targetDiameterPx, 62f, Mathf.Clamp01(effectiveAds / 0.20f));
                if (wasHidden)
                {
                    _smoothedShotgunDiameterPx = Mathf.Min(targetDiameterPx, Mathf.Max(82f, targetDiameterPx * 0.80f));
                }

                float ringSpeed = targetDiameterPx > _smoothedShotgunDiameterPx ? 26f : 16f;
                _smoothedShotgunDiameterPx = Mathf.Lerp(_smoothedShotgunDiameterPx, targetDiameterPx, 1f - Mathf.Exp(-ringSpeed * dt));

                if (_shotgunRingRect != null)
                {
                    _shotgunRingRect.sizeDelta = new Vector2(_smoothedShotgunDiameterPx, _smoothedShotgunDiameterPx);
                }
                return;
            }

            float targetGapPx = Mathf.Clamp(9f + spreadDeg * 10.5f + _crosshairFireKickPx, 6f, 82f);
            targetGapPx = Mathf.Lerp(targetGapPx, 4.5f, Mathf.Clamp01(effectiveAds / 0.20f));

            if (wasHidden)
            {
                // Snappy contraction/snap-in when returning from ADS back to hipfire
                _smoothedSpreadPx = Mathf.Min(targetGapPx, Mathf.Max(7f, targetGapPx * 0.72f));
            }

            float responseSpeed = targetGapPx > _smoothedSpreadPx ? 28f : 19f;
            _smoothedSpreadPx = Mathf.Lerp(_smoothedSpreadPx, targetGapPx, 1f - Mathf.Exp(-responseSpeed * dt));

            if (_crosshairTop != null) _crosshairTop.anchoredPosition = new Vector2(0f, _smoothedSpreadPx);
            if (_crosshairBottom != null) _crosshairBottom.anchoredPosition = new Vector2(0f, -_smoothedSpreadPx);
            if (_crosshairLeft != null) _crosshairLeft.anchoredPosition = new Vector2(-_smoothedSpreadPx, 0f);
            if (_crosshairRight != null) _crosshairRight.anchoredPosition = new Vector2(_smoothedSpreadPx, 0f);
        }

        private void UpdateMagnifiedScopeOverlay(float effectiveAds)
        {
            if (_scopeOverlayGroup == null)
            {
                return;
            }

            bool isMagnifiedOptic = _hasWeaponState
                && (_weaponState.OpticType == OpticType.MagnifiedScope || _weaponState.WeaponId == WeaponId.SR7)
                && !_weaponState.IsReloading
                && !_isArmoryOpen
                && !_isDeathOverlayActive
                && !(_hasFfaState && _ffaState.IsRespawning)
                && _currentGameState == GameState.Playing;

            // Strictly invisible (alpha 0) in hipfire; fades smoothly in across adsBlend 0.56 -> 0.94
            float targetAlpha = isMagnifiedOptic
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 0.94f, effectiveAds))
                : 0f;

            _scopeOverlayAlpha = targetAlpha;
            bool shouldBeActive = targetAlpha > 0.005f;
            if (_scopeOverlayGroup.gameObject.activeSelf != shouldBeActive)
            {
                _scopeOverlayGroup.gameObject.SetActive(shouldBeActive);
            }
            if (shouldBeActive)
            {
                _scopeOverlayGroup.alpha = targetAlpha;
                if (_scopeZoomBadgeText != null)
                {
                    float zoom = _weaponState.OpticZoomFactor > 1.05f ? _weaponState.OpticZoomFactor : 2.6f;
                    string zoomLabel = $"{zoom:0.0}X";
                    if (_scopeZoomBadgeText.text != zoomLabel)
                    {
                        _scopeZoomBadgeText.text = zoomLabel;
                    }
                }
            }
        }

        private static float EaseOutExpo(float t)
        {
            t = Mathf.Clamp01(t);
            return t >= 0.999f ? 1f : 1f - Mathf.Pow(2f, -10f * t);
        }

        private void UpdateHitmarker(float dt, float udt)
        {
            // Advance on unscaled time while Playing so hitmarkers & kill pops snap crisply even during 25ms headshot hitstop
            float tickDt = _currentGameState == GameState.Playing ? Mathf.Max(dt, udt) : 0f;

            if (_hitmarkerTimer > 0f)
            {
                _hitmarkerTimer = Mathf.Max(0f, _hitmarkerTimer - tickDt);
                _hitmarkerElapsed += tickDt;

                float dur = Mathf.Max(0.01f, _hitmarkerDuration);
                float t = 1f - (_hitmarkerTimer / dur);
                float popEase = EaseOutExpo(Mathf.Clamp01(_hitmarkerElapsed / 0.13f));
                float scale = Mathf.Lerp(_hitmarkerStartScale, _hitmarkerEndScale, popEase);
                float alpha = t < 0.58f ? 1f : Mathf.Clamp01((1f - t) / 0.42f);

                if (_hitmarkerRect != null)
                {
                    _hitmarkerRect.localScale = new Vector3(scale, scale, 1f);
                    _hitmarkerRect.localRotation = Quaternion.Euler(0f, 0f, _hitmarkerAngleDeg);
                }
                if (_hitmarkerImage != null)
                {
                    Color c = _hitmarkerColor;
                    c.a = alpha;
                    _hitmarkerImage.color = c;
                }

                if (_hitmarkerOuterRect != null && _hitmarkerOuterImage != null)
                {
                    if (_hitmarkerShowOuter)
                    {
                        float outerScale = Mathf.Lerp(_hitmarkerOuterStartScale, _hitmarkerOuterEndScale, popEase);
                        _hitmarkerOuterRect.localScale = new Vector3(outerScale, outerScale, 1f);
                        _hitmarkerOuterRect.localRotation = Quaternion.Euler(0f, 0f, _hitmarkerAngleDeg * 1.15f);
                        Color oc = _hitmarkerOuterColor;
                        oc.a = alpha * 0.94f;
                        _hitmarkerOuterImage.color = oc;
                    }
                    else if (_hitmarkerOuterImage.color.a > 0f)
                    {
                        Color oc = _hitmarkerOuterImage.color;
                        oc.a = 0f;
                        _hitmarkerOuterImage.color = oc;
                    }
                }

                if (_hitmarkerArmorTickRect != null && _hitmarkerArmorTickImage != null)
                {
                    if (_hitmarkerShowArmorTick)
                    {
                        float tickScale = Mathf.Lerp(1.55f, 0.95f, popEase);
                        _hitmarkerArmorTickRect.localScale = new Vector3(tickScale, tickScale, 1f);
                        Color ac = HitColorArmor;
                        ac.a = alpha * 0.92f;
                        _hitmarkerArmorTickImage.color = ac;
                    }
                    else if (_hitmarkerArmorTickImage.color.a > 0f)
                    {
                        Color ac = _hitmarkerArmorTickImage.color;
                        ac.a = 0f;
                        _hitmarkerArmorTickImage.color = ac;
                    }
                }
            }
            else
            {
                if (_hitmarkerImage != null && _hitmarkerImage.color.a > 0f)
                {
                    Color c = _hitmarkerImage.color;
                    c.a = 0f;
                    _hitmarkerImage.color = c;
                }
                if (_hitmarkerOuterImage != null && _hitmarkerOuterImage.color.a > 0f)
                {
                    Color oc = _hitmarkerOuterImage.color;
                    oc.a = 0f;
                    _hitmarkerOuterImage.color = oc;
                }
                if (_hitmarkerArmorTickImage != null && _hitmarkerArmorTickImage.color.a > 0f)
                {
                    Color ac = _hitmarkerArmorTickImage.color;
                    ac.a = 0f;
                    _hitmarkerArmorTickImage.color = ac;
                }
            }

            if (_headshotPopTimer > 0f)
            {
                _headshotPopTimer = Mathf.Max(0f, _headshotPopTimer - tickDt);
                float t = 1f - (_headshotPopTimer / Mathf.Max(0.01f, _headshotPopDuration));
                float scale = Mathf.Lerp(1.42f, 0.96f, EaseOutExpo(Mathf.Clamp01(t * 2.2f)));
                float alpha = t < 0.52f ? 1f : Mathf.Clamp01((1f - t) / 0.48f);

                if (_headshotPopRect != null) _headshotPopRect.localScale = new Vector3(scale, scale, 1f);
                if (_headshotPopImage != null)
                {
                    Color c = _headshotPopColor;
                    c.a = alpha;
                    _headshotPopImage.color = c;
                }
            }
            else if (_headshotPopImage != null && _headshotPopImage.color.a > 0f)
            {
                Color c = _headshotPopImage.color;
                c.a = 0f;
                _headshotPopImage.color = c;
            }

            if (_killPopTimer > 0f && _killPopGroup != null && _killPopRoot != null)
            {
                _killPopTimer = Mathf.Max(0f, _killPopTimer - tickDt);
                _killPopElapsed += tickDt;

                float popEase = EaseOutExpo(Mathf.Clamp01(_killPopElapsed / 0.12f));
                float sc = Mathf.Lerp(1.28f, 1.0f, popEase);
                _killPopRoot.localScale = new Vector3(sc, sc, 1f);

                float lifeT = Mathf.Clamp01(_killPopElapsed / KillPopDuration);
                float yPos = Mathf.Lerp(-168f, -152f, 1f - Mathf.Pow(1f - lifeT, 2f));
                _killPopRoot.anchoredPosition = new Vector2(0f, yPos);

                float fadeIn = Mathf.Clamp01(_killPopElapsed / 0.04f);
                float fadeOut = lifeT < 0.60f ? 1f : Mathf.Clamp01((1f - lifeT) / 0.40f);
                _killPopGroup.alpha = fadeIn * fadeOut;
            }
            else if (_killPopGroup != null && _killPopGroup.alpha > 0f)
            {
                _killPopGroup.alpha = 0f;
            }
        }

        private void UpdateDamageArcs(float dt, float playerHeadingDeg, Vector3 playerPos)
        {
            for (int i = 0; i < _damageArcs.Length; i++)
            {
                DamageArcSlot slot = _damageArcs[i];
                if (slot == null || slot.ArcImage == null) continue;

                if (slot.RemainingTime > 0f)
                {
                    slot.RemainingTime = Mathf.Max(0f, slot.RemainingTime - dt);
                    float norm = slot.RemainingTime / Mathf.Max(0.01f, slot.TotalDuration);

                    if (slot.HasWorldPos)
                    {
                        Vector3 delta = slot.AttackerWorldPos - playerPos;
                        delta.y = 0f;
                        if (delta.sqrMagnitude > 0.01f)
                        {
                            slot.WorldBearingDeg = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                        }
                    }

                    float relAngle = Mathf.DeltaAngle(playerHeadingDeg, slot.WorldBearingDeg);
                    if (slot.Pivot != null)
                    {
                        slot.Pivot.localRotation = Quaternion.Euler(0f, 0f, -relAngle);
                        float punch = 1f + Mathf.Clamp01((norm - 0.82f) / 0.18f) * 0.16f;
                        slot.Pivot.localScale = new Vector3(punch, punch, 1f);
                    }

                    Color c = TacOpsPalette.ThreatCrimson;
                    c.a = Mathf.Pow(norm, 0.75f) * 0.92f;
                    slot.ArcImage.color = c;
                }
                else if (slot.ArcImage.color.a > 0f)
                {
                    Color c = slot.ArcImage.color;
                    c.a = 0f;
                    slot.ArcImage.color = c;
                }
            }
        }

        private void UpdateDamageVignette(float dt)
        {
            if (_damageVignetteImage == null) return;

            _damageVignetteSpike = Mathf.MoveTowards(_damageVignetteSpike, 0f, dt * 1.15f);

            // While fallen/dead, yield full-screen edge framing cleanly to the procedural 256x256 arterial blood-splatter vignette
            if (_isDeathOverlayActive)
            {
                Color dc = _damageVignetteImage.color;
                dc.a = Mathf.MoveTowards(dc.a, 0f, Time.unscaledDeltaTime * 4.5f);
                _damageVignetteImage.color = dc;
                return;
            }

            float hpNorm = _playerState.HealthNormalized;
            float lowHpAlpha = 0f;
            if (hpNorm < 0.40f)
            {
                float severity = 1f - Mathf.Clamp01(hpNorm / 0.40f);
                float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * Mathf.Lerp(4.2f, 7.6f, severity));
                lowHpAlpha = Mathf.Lerp(0.24f, 0.76f, severity) * pulse;
            }
            else if (hpNorm < 0.58f)
            {
                float mild = 1f - Mathf.InverseLerp(0.40f, 0.58f, hpNorm);
                lowHpAlpha = mild * 0.14f;
            }

            Color c = TacOpsPalette.ThreatCrimson;
            c.a = Mathf.Clamp01(Mathf.Max(lowHpAlpha, _damageVignetteSpike * 0.68f));
            _damageVignetteImage.color = c;
        }

        private void UpdateWeaponCardEffects(float dt)
        {
            Color cardBaseTint = new Color(0.84f, 0.88f, 0.94f, 0.96f);
            if (_resupplyFlashTimer > 0f)
            {
                _resupplyFlashTimer = Mathf.Max(0f, _resupplyFlashTimer - dt);
                if (_weaponCardBg != null)
                {
                    float flash = _resupplyFlashTimer / 0.65f;
                    _weaponCardBg.color = Color.Lerp(cardBaseTint, TacOpsPalette.FriendlyCyan, flash * 0.45f);
                }
            }
            else if (_weaponCardBg != null)
            {
                _weaponCardBg.color = cardBaseTint;
            }

            if (_reloadWarningGroup != null)
            {
                if (_hasWeaponState && _weaponState.IsReloading)
                {
                    _reloadWarningGroup.alpha = 0.96f;
                    if (_reloadWarningText != null)
                    {
                        _reloadWarningText.text = TacOpsLoc.Get(LocKey.ReloadingText);
                        _reloadWarningText.color = TacOpsPalette.AccentAmber;
                    }
                    if (_reloadWarningBg != null)
                    {
                        _reloadWarningBg.color = new Color(0.043f, 0.063f, 0.094f, 0.88f);
                    }
                    return;
                }

                bool showWarning = false;
                bool isEmpty = false;
                if (_hasWeaponState && _weaponState.MagCapacity > 0)
                {
                    float magRatio = (float)_weaponState.AmmoInMag / _weaponState.MagCapacity;
                    isEmpty = _weaponState.EmptyAmmo || _weaponState.AmmoInMag <= 0;
                    showWarning = isEmpty || _weaponState.LowAmmo || magRatio < 0.25f;
                }

                if (showWarning)
                {
                    float pulse = 0.68f + 0.32f * Mathf.Sin(Time.time * 7.5f);
                    _reloadWarningGroup.alpha = pulse;
                    if (_reloadWarningText != null)
                    {
                        if (isEmpty && _weaponState.ReserveAmmo <= 0)
                            _reloadWarningText.text = TacOpsLoc.Get(LocKey.NoAmmoPrompt);
                        else if (isEmpty)
                            _reloadWarningText.text = TacOpsLoc.Get(LocKey.ReloadMagEmpty);
                        else
                            _reloadWarningText.text = TacOpsLoc.Get(LocKey.ReloadPrompt);
                        _reloadWarningText.color = isEmpty ? TacOpsPalette.ThreatCrimson : TacOpsPalette.AccentAmber;
                    }
                    if (_reloadWarningBg != null)
                    {
                        _reloadWarningBg.color = isEmpty
                            ? new Color(0.18f, 0.05f, 0.06f, 0.90f)
                            : new Color(0.14f, 0.10f, 0.04f, 0.88f);
                    }
                }
                else
                {
                    _reloadWarningGroup.alpha = 0f;
                }
            }
        }

        private void UpdateCompass(float dt, float headingDeg, Vector3 playerPos)
        {
            if (_compassStripTrack != null)
            {
                float wrapped = Mathf.Repeat(headingDeg, 360f);
                _compassStripTrack.anchoredPosition = new Vector2(-wrapped * _compassPixelsPerDegree, 0f);
            }

            int bearingInt = Mathf.RoundToInt(Mathf.Repeat(headingDeg, 360f)) % 360;
            if (bearingInt != _cachedBearingInt && _bearingText != null)
            {
                _cachedBearingInt = bearingInt;
                _bearingText.text = bearingInt.ToString("000") + "\u00B0";
            }

            // Decay hostile gunfire pings over 2.5s
            for (int i = _hostilePings.Count - 1; i >= 0; i--)
            {
                HostilePing p = _hostilePings[i];
                p.RemainingTime -= dt;
                if (p.RemainingTime <= 0f)
                {
                    _hostilePings.RemoveAt(i);
                }
                else
                {
                    _hostilePings[i] = p;
                }
            }

            // Position compass hostile blips
            int maxBlips = _compassHostileBlips.Length;
            for (int i = 0; i < maxBlips; i++)
            {
                UnityEngine.UI.Image img = _compassHostileBlips[i];
                if (img == null) continue;

                if (i < _hostilePings.Count)
                {
                    HostilePing p = _hostilePings[i];
                    Vector3 d = p.WorldPosition - playerPos;
                    d.y = 0f;
                    float shotBearing = d.sqrMagnitude > 0.001f
                        ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg
                        : headingDeg;
                    float deltaDeg = Mathf.DeltaAngle(headingDeg, shotBearing);
                    float xPx = Mathf.Clamp(deltaDeg * _compassPixelsPerDegree, -_compassHalfViewportWidth + 10f, _compassHalfViewportWidth - 10f);
                    float lifeNorm = Mathf.Clamp01(p.RemainingTime / Mathf.Max(0.01f, p.Duration));

                    img.gameObject.SetActive(true);
                    img.rectTransform.anchoredPosition = new Vector2(xPx, 0f);
                    float sc = 0.85f + 0.35f * Mathf.Clamp01((lifeNorm - 0.7f) / 0.3f);
                    img.rectTransform.localScale = new Vector3(sc, sc, 1f);
                    Color c = TacOpsPalette.ThreatCrimson;
                    c.a = Mathf.Pow(lifeNorm, 0.65f);
                    img.color = c;
                }
                else if (img.gameObject.activeSelf)
                {
                    img.gameObject.SetActive(false);
                }
            }
        }

        private void UpdateRadar(float dt, float headingDeg, Vector3 playerPos)
        {
            if (_radarSweepRect != null)
            {
                _radarSweepRect.Rotate(0f, 0f, -72f * dt);
            }

            if (_radarNorthPipRect != null)
            {
                // True North is at -headingDeg in player-facing-up radar space
                float northAngleRad = -headingDeg * Mathf.Deg2Rad;
                float r = _radarRadiusPixels + 14f;
                _radarNorthPipRect.anchoredPosition = new Vector2(Mathf.Sin(northAngleRad) * r, Mathf.Cos(northAngleRad) * r);
            }

            int usedBlips = 0;
            int maxPool = _radarBlipImages.Length;
            float invRange = 1f / Mathf.Max(1f, _radarRangeMeters);
            float headingRad = headingDeg * Mathf.Deg2Rad;
            float cosH = Mathf.Cos(headingRad);
            float sinH = Mathf.Sin(headingRad);
            float pulseWave = 0.5f + 0.5f * Mathf.Sin(Time.time * 9.5f);

            bool usePushed = (Time.unscaledTime - _lastPushedBlipsTime) < 0.75f && _pushedBlips.Count > 0;

            if (usePushed)
            {
                for (int i = 0; i < _pushedBlips.Count && usedBlips < maxPool; i++)
                {
                    RadarBlip b = _pushedBlips[i];
                    PlaceRadarBlip(usedBlips++, b.WorldPosition, playerPos, cosH, sinH, invRange,
                        b.IsHostile, b.IsFiring, b.IsObjective, b.Role, pulseWave);
                }
            }
            else
            {
                IReadOnlyList<IRadarTrackable> trackables = TacOpsServices.RadarTrackables;
                if (trackables != null)
                {
                    for (int i = 0; i < trackables.Count && usedBlips < maxPool; i++)
                    {
                        IRadarTrackable tr = trackables[i];
                        if (tr == null || !tr.IsActiveOnRadar) continue;
                        PlaceRadarBlip(usedBlips++, tr.WorldPosition, playerPos, cosH, sinH, invRange,
                            tr.IsHostile, tr.IsFiringRecently, tr.IsObjective, tr.Role, pulseWave);
                    }
                }

                // Also show active gunfire pings on radar if no trackables were registered yet
                if (usedBlips == 0)
                {
                    for (int i = 0; i < _hostilePings.Count && usedBlips < maxPool; i++)
                    {
                        PlaceRadarBlip(usedBlips++, _hostilePings[i].WorldPosition, playerPos, cosH, sinH, invRange,
                            true, true, false, EnemyRole.Rifleman, pulseWave);
                    }
                }
            }

            for (int i = usedBlips; i < maxPool; i++)
            {
                if (_radarBlipImages[i] != null && _radarBlipImages[i].gameObject.activeSelf)
                {
                    _radarBlipImages[i].gameObject.SetActive(false);
                }
            }
        }

        private void PlaceRadarBlip(
            int slotIndex,
            Vector3 worldPos,
            Vector3 playerPos,
            float cosH,
            float sinH,
            float invRange,
            bool isHostile,
            bool isFiring,
            bool isObjective,
            EnemyRole role,
            float pulseWave)
        {
            UnityEngine.UI.Image img = _radarBlipImages[slotIndex];
            if (img == null) return;

            float dx = worldPos.x - playerPos.x;
            float dz = worldPos.z - playerPos.z;

            // Rotate world XZ delta into player-local radar coordinates (+Y = forward, +X = right)
            float localRight = dx * cosH - dz * sinH;
            float localFwd = dx * sinH + dz * cosH;

            Vector2 normPos = new Vector2(localRight * invRange, localFwd * invRange);
            float mag = normPos.magnitude;
            if (mag > 1f)
            {
                normPos /= mag;
            }

            img.gameObject.SetActive(true);
            img.rectTransform.anchoredPosition = normPos * _radarRadiusPixels;

            if (_assets != null)
            {
                bool heavyMarker = isHostile && (role == EnemyRole.HeavyGunner || role == EnemyRole.Commander);
                img.sprite = heavyMarker ? _assets.BlipTriangle : _assets.BlipDot;
            }

            if (isObjective && !isHostile)
            {
                Color c = TacOpsPalette.FriendlyCyan;
                c.a = 0.78f + 0.22f * pulseWave;
                img.color = c;
                float sc = 1.05f + 0.14f * pulseWave;
                img.rectTransform.localScale = new Vector3(sc, sc, 1f);
            }
            else if (isHostile)
            {
                Color c = isFiring
                    ? Color.Lerp(TacOpsPalette.ThreatCrimson, TacOpsPalette.AccentAmber, pulseWave * 0.35f)
                    : TacOpsPalette.ThreatCrimson;
                c.a = mag > 0.99f ? 0.72f : 0.98f;
                img.color = c;
                float baseScale = (role == EnemyRole.HeavyGunner || role == EnemyRole.Commander) ? 1.25f : 1.0f;
                float firingBoost = isFiring ? (0.32f * pulseWave + 0.12f) : 0f;
                float sc = baseScale + firingBoost;
                img.rectTransform.localScale = new Vector3(sc, sc, 1f);
            }
            else
            {
                img.color = TacOpsPalette.FriendlyCyan;
                img.rectTransform.localScale = Vector3.one;
            }
        }

        private void UpdateKillFeed(float dt)
        {
            for (int i = 0; i < _killFeedSlots.Length; i++)
            {
                KillFeedSlot slot = _killFeedSlots[i];
                if (slot == null || !slot.Active) continue;

                slot.Elapsed += dt;
                if (slot.Elapsed >= slot.Lifetime)
                {
                    slot.Active = false;
                    if (slot.CanvasGroup != null) slot.CanvasGroup.alpha = 0f;
                    if (slot.Root != null) slot.Root.gameObject.SetActive(false);
                    continue;
                }

                float inT = Mathf.Clamp01(slot.Elapsed / 0.18f);
                float easeIn = 1f - Mathf.Pow(1f - inT, 3f);
                float outT = slot.Elapsed > (slot.Lifetime - 0.58f)
                    ? Mathf.Clamp01((slot.Lifetime - slot.Elapsed) / 0.58f)
                    : 1f;

                if (slot.CanvasGroup != null)
                {
                    slot.CanvasGroup.alpha = easeIn * outT;
                }

                if (slot.ContentRect != null)
                {
                    float offsetX = Mathf.Lerp(34f, 0f, easeIn);
                    slot.ContentRect.anchoredPosition = new Vector2(offsetX, 0f);
                }
            }
        }

        private void UpdateInteractPrompt(float dt)
        {
            if (_interactPromptGroup == null) return;

            bool suppress = _isArmoryOpen || (_hasFfaState && _ffaState.IsRespawning);
            bool hasMotorInteract = !suppress && _hasPlayerState && _playerState.CanInteract;
            bool show = !suppress && (hasMotorInteract || _physicsPromptVisible);
            float target = show ? 1f : 0f;
            _interactAlpha = Mathf.MoveTowards(_interactAlpha, target, dt / 0.14f);
            _interactPromptGroup.alpha = _interactAlpha;

            if (show && _interactPromptText != null)
            {
                string prompt;
                if (hasMotorInteract)
                {
                    prompt = string.IsNullOrEmpty(_playerState.InteractPrompt)
                        ? TacOpsLoc.Get(LocKey.ResupplyPromptReady)
                        : _playerState.InteractPrompt;
                }
                else
                {
                    prompt = _physicsPromptText;
                }

                if (_interactPromptText.text != prompt)
                {
                    _interactPromptText.text = prompt;
                }
            }
        }

        private void UpdateBanner(float dt)
        {
            if (_bannerGroup == null) return;

            if (_bannerTimer > 0f)
            {
                _bannerElapsed += dt;
                _bannerTimer = Mathf.Max(0f, _bannerTimer - dt);

                float inT = Mathf.Clamp01(_bannerElapsed / 0.22f);
                float easeIn = 1f - Mathf.Pow(1f - inT, 3f);
                float outT = _bannerTimer < 0.35f ? Mathf.Clamp01(_bannerTimer / 0.35f) : 1f;

                _bannerGroup.alpha = easeIn * outT;
                if (_bannerRect != null)
                {
                    float scX = Mathf.Lerp(0.88f, 1.0f, easeIn);
                    _bannerRect.localScale = new Vector3(scX, 1f, 1f);
                }
            }
            else if (_bannerGroup.alpha > 0f)
            {
                _bannerGroup.alpha = 0f;
            }
        }

        private void UpdateSpawnInvulnBanner(float dt)
        {
            if (_spawnInvulnGroup == null) return;

            if (_displayInvulnRemaining > 0.01f && !(_hasFfaState && _ffaState.IsRespawning))
            {
                _displayInvulnRemaining = Mathf.Max(0f, _displayInvulnRemaining - dt);
                float pulse = 0.84f + 0.16f * Mathf.Sin(Time.unscaledTime * 8.5f);
                float fadeOut = _displayInvulnRemaining < 0.35f ? Mathf.Clamp01(_displayInvulnRemaining / 0.35f) : 1f;
                _spawnInvulnGroup.alpha = pulse * fadeOut;

                if (_spawnInvulnText != null)
                {
                    _spawnInvulnText.text = TacOpsLoc.Format(LocKey.HudSpawnInvulnFormat, _displayInvulnRemaining);
                }
            }
            else if (_spawnInvulnGroup.alpha > 0f)
            {
                _spawnInvulnGroup.alpha = Mathf.MoveTowards(_spawnInvulnGroup.alpha, 0f, dt * 6f);
            }
        }

        private void UpdateRespawnOverlay(float dt, float udt)
        {
            float tickDt = _currentGameState == GameState.Playing ? Mathf.Max(dt, udt) : 0f;
            bool show = _isDeathOverlayActive || (_hasFfaState && _ffaState.IsRespawning);

            if (show)
            {
                if (!_isDeathOverlayActive)
                {
                    BeginDeathOverlay(_ffaState.KillerName, _ffaState.KilledByHeadshot, _ffaState.RespawnRemaining);
                }

                _deathOverlayElapsed += tickDt;
                _displayRespawnRemaining = Mathf.Max(0f, _displayRespawnRemaining - tickDt);

                // 1. Organic arterial blood-splatter edge vignette smoothly fading 0 -> 0.88 alpha
                if (_deathBloodVignetteImage != null)
                {
                    if (_deathBloodVignetteImage.sprite == null)
                    {
                        _deathBloodVignetteImage.sprite = GetOrCreateDeathBloodVignetteSprite();
                    }

                    float targetBloodAlpha = 0.78f;
                    if (_deathOverlayElapsed > 0.35f)
                    {
                        // Subtle dark-crimson organic pulse while fallen on concrete
                        targetBloodAlpha = 0.76f + 0.03f * Mathf.Sin(_deathOverlayElapsed * 3.1f);
                    }
                    _deathBloodAlpha = Mathf.MoveTowards(_deathBloodAlpha, targetBloodAlpha, tickDt * 3.4f);
                    _deathBloodVignetteImage.color = new Color(1f, 1f, 1f, _deathBloodAlpha);
                }

                // 2. Full-width cinematic death band fade-in & headline kinetic scale-in (1.35x -> 1.0x)
                if (_respawnOverlayGroup != null)
                {
                    _respawnOverlayGroup.alpha = Mathf.MoveTowards(_respawnOverlayGroup.alpha, 1f, tickDt * 6.0f);
                }

                if (_deathHeadlineRect != null)
                {
                    float scaleEase = EaseOutExpo(Mathf.Clamp01(_deathOverlayElapsed / 0.24f));
                    float sc = Mathf.Lerp(1.35f, 1.0f, scaleEase);
                    _deathHeadlineRect.localScale = new Vector3(sc, sc, 1f);
                }

                // 3. Sleek crimson-amber shrinking respawn progress bar & crisp status line
                if (_respawnCountdownText != null)
                {
                    _respawnCountdownText.text = TacOpsLoc.Format(LocKey.DeathRespawnStatusFormat, _displayRespawnRemaining);
                }
                if (_respawnBarFillRect != null)
                {
                    float denom = Mathf.Max(0.5f, TacOpsMatchSettings.RespawnSeconds);
                    float ratio = Mathf.Clamp01(_displayRespawnRemaining / denom);
                    _respawnBarFillRect.anchorMax = new Vector2(ratio, 1f);
                    if (_respawnBarFillImage != null)
                    {
                        _respawnBarFillImage.color = Color.Lerp(TacOpsPalette.AccentAmber, TacOpsPalette.ThreatCrimson, ratio);
                    }
                }

                // 4. Clean HUD dimming: minimap, bottom-left vitals, and bottom-right weapon card -> alpha 0.18
                _hudDimAlpha = Mathf.MoveTowards(_hudDimAlpha, 0.18f, tickDt * 5.2f);
                if (_bottomLeftHudGroup != null) _bottomLeftHudGroup.alpha = _hudDimAlpha;
                if (_bottomRightHudGroup != null) _bottomRightHudGroup.alpha = _hudDimAlpha;
            }
            else
            {
                if (_deathBloodVignetteImage != null && _deathBloodAlpha > 0.001f)
                {
                    _deathBloodAlpha = Mathf.MoveTowards(_deathBloodAlpha, 0f, tickDt / 0.30f);
                    _deathBloodVignetteImage.color = new Color(1f, 1f, 1f, _deathBloodAlpha);
                }

                if (_respawnOverlayGroup != null && _respawnOverlayGroup.alpha > 0f)
                {
                    _respawnOverlayGroup.alpha = Mathf.MoveTowards(_respawnOverlayGroup.alpha, 0f, tickDt * 9f);
                }

                if (_hudDimAlpha < 0.999f)
                {
                    _hudDimAlpha = 1f;
                    if (_bottomLeftHudGroup != null) _bottomLeftHudGroup.alpha = 1f;
                    if (_bottomRightHudGroup != null) _bottomRightHudGroup.alpha = 1f;
                }
            }
        }

        // --- Discrete Display Refresh Helpers ---

        private void RefreshHealthDisplay()
        {
            int hpInt = Mathf.Clamp(Mathf.CeilToInt(_playerState.Health), 0, 999);
            float hpNorm = _playerState.HealthNormalized;

            if (hpInt != _cachedHealthInt)
            {
                _cachedHealthInt = hpInt;
                if (_healthValueText != null) _healthValueText.text = hpInt.ToString();
            }

            Color hpColor = hpNorm < 0.30f
                ? TacOpsPalette.ThreatCrimson
                : (hpNorm < 0.55f ? TacOpsPalette.AccentAmber : TacOpsPalette.HudTextPrimary);

            if (_healthValueText != null) _healthValueText.color = hpColor;
            if (_healthBarFillImage != null)
            {
                _healthBarFillImage.color = hpNorm < 0.30f
                    ? TacOpsPalette.ThreatCrimson
                    : (hpNorm < 0.55f ? TacOpsPalette.AccentAmber : TacOpsPalette.FriendlyCyan);
            }
            if (_healthBarFillRect != null)
            {
                _healthBarFillRect.anchorMax = new Vector2(Mathf.Clamp01(hpNorm), 1f);
            }

            if (_stanceStatusText != null)
            {
                bool isCritical = hpNorm < 0.30f;
                string stance = isCritical ? TacOpsLoc.Get(LocKey.StanceCritical) :
                                _playerState.IsSliding ? TacOpsLoc.Get(LocKey.StanceSlide) :
                                _playerState.IsTacticalSprinting ? TacOpsLoc.Get(LocKey.StanceTacSprint) :
                                _playerState.IsSprinting ? TacOpsLoc.Get(LocKey.StanceSprint) :
                                _playerState.IsCrouching ? TacOpsLoc.Get(LocKey.StanceCrouch) :
                                (_playerState.IsAiming ? TacOpsLoc.Get(LocKey.StanceAds) : TacOpsLoc.Get(LocKey.StanceReady));
                if (_stanceStatusText.text != stance) _stanceStatusText.text = stance;
                _stanceStatusText.color = isCritical ? TacOpsPalette.ThreatCrimson : TacOpsPalette.FriendlyCyan;
            }
        }

        private void RefreshWeaponDisplay()
        {
            if (_weaponSilhouetteImage != null && _assets != null)
            {
                WeaponId spriteKey = _weaponState.WeaponId == WeaponId.HC50
                    ? WeaponId.M1911
                    : _weaponState.WeaponId;
                _weaponSilhouetteImage.sprite = _assets.GetWeaponSprite(spriteKey);
            }

            if (_weaponNameText != null)
            {
                string wName = TacOpsLoc.GetWeaponName(_weaponState.WeaponId, _weaponState.WeaponName);
                if (_weaponNameText.text != wName) _weaponNameText.text = wName;
            }

            if (_fireModeText != null)
            {
                string baseMode = TacOpsLoc.GetFireModeLabel(_weaponState.FireMode);
                string mode = _weaponState.SupportsAutoToggle
                    ? TacOpsLoc.Format(LocKey.FireModeToggleHintFormat, baseMode)
                    : baseMode;
                if (_fireModeText.text != mode) _fireModeText.text = mode;
            }

            RefreshLaserBadge();

            if (_weaponState.AmmoInMag != _cachedMag)
            {
                _cachedMag = _weaponState.AmmoInMag;
                if (_magAmmoText != null) _magAmmoText.text = _cachedMag.ToString("00");
            }

            if (_magAmmoText != null)
            {
                bool isEmpty = _weaponState.EmptyAmmo || _weaponState.AmmoInMag <= 0;
                bool isLow = _weaponState.LowAmmo || (_weaponState.MagCapacity > 0 && ((float)_weaponState.AmmoInMag / _weaponState.MagCapacity) < 0.25f);
                _magAmmoText.color = isEmpty ? TacOpsPalette.ThreatCrimson : (isLow ? TacOpsPalette.AccentAmber : TacOpsPalette.HudTextPrimary);
            }

            if (_weaponState.ReserveAmmo != _cachedReserve)
            {
                _cachedReserve = _weaponState.ReserveAmmo;
                if (_reserveAmmoText != null) _reserveAmmoText.text = "/ " + _cachedReserve.ToString("000");
            }

            if (_weaponState.FragCount != _cachedFrags)
            {
                _cachedFrags = _weaponState.FragCount;
                if (_fragCountText != null)
                {
                    _fragCountText.text = (TacOpsLoc.IsChinese ? "\u00D7" : "x") + _cachedFrags;
                }
            }

            if (_reloadBarContainer != null)
            {
                _reloadBarContainer.SetActive(_weaponState.IsReloading);
            }
            if (_reloadBarFillRect != null && _weaponState.IsReloading)
            {
                _reloadBarFillRect.anchorMax = new Vector2(Mathf.Clamp01(_weaponState.ReloadProgress), 1f);
            }
        }

        private void RefreshLaserBadge()
        {
            bool enabled = _weaponState.LaserEnabled;
            Color laserAccent = _reticleColorOption == ReticleColorOption.Green
                ? TacOpsPalette.LaserBeamGreen
                : TacOpsPalette.LaserBeamCrimson;

            if (_laserStatusText != null)
            {
                string label = enabled ? TacOpsLoc.Get(LocKey.LaserOnBadge) : TacOpsLoc.Get(LocKey.LaserOffBadge);
                if (_laserStatusText.text != label) _laserStatusText.text = label;
                _laserStatusText.color = enabled
                    ? Color.Lerp(TacOpsPalette.HudTextPrimary, laserAccent, 0.38f)
                    : TacOpsPalette.HudTextMuted;
            }

            if (_laserDotImg != null)
            {
                _laserDotImg.color = enabled
                    ? laserAccent
                    : new Color(0.36f, 0.43f, 0.52f, 0.65f);
            }

            if (_laserPillBg != null)
            {
                _laserPillBg.color = enabled
                    ? new Color(
                        Mathf.Lerp(0.043f, laserAccent.r, 0.16f),
                        Mathf.Lerp(0.063f, laserAccent.g, 0.16f),
                        Mathf.Lerp(0.094f, laserAccent.b, 0.16f),
                        0.90f)
                    : new Color(0.043f, 0.063f, 0.094f, 0.86f);
            }
        }

        private void RefreshWaveDisplay()
        {
            int waveNum = Mathf.Max(1, _waveState.WaveNumber);
            int totalWaves = Mathf.Max(waveNum, _waveState.TotalWaves > 0 ? _waveState.TotalWaves : 5);
            if (waveNum != _cachedWaveNum && _waveBadgeText != null)
            {
                _cachedWaveNum = waveNum;
                _waveBadgeText.text = TacOpsLoc.Format(LocKey.HudWaveFormat, waveNum, totalWaves);
            }

            if (_waveState.IsIntermission)
            {
                _cachedEnemiesRem = -1;
                int sec = Mathf.CeilToInt(Mathf.Max(0f, _waveState.IntermissionSecondsRemaining));
                if (_hostilesBadgeText != null)
                {
                    _hostilesBadgeText.text = TacOpsLoc.Format(LocKey.HudNextWaveFormat, sec);
                    _hostilesBadgeText.color = TacOpsPalette.FriendlyCyan;
                }
                if (_objectiveSubText != null)
                {
                    _objectiveSubText.text = TacOpsLoc.Format(LocKey.HudObjectiveIntermissionFormat, sec);
                    _objectiveSubText.color = TacOpsPalette.FriendlyCyan;
                }
            }
            else
            {
                if (_waveState.EnemiesRemaining != _cachedEnemiesRem && _hostilesBadgeText != null)
                {
                    _cachedEnemiesRem = _waveState.EnemiesRemaining;
                    _hostilesBadgeText.text = TacOpsLoc.Format(LocKey.HudHostilesFormat, _cachedEnemiesRem);
                    _hostilesBadgeText.color = _cachedEnemiesRem > 0 ? TacOpsPalette.ThreatCrimson : TacOpsPalette.FriendlyCyan;
                }
                if (_objectiveSubText != null)
                {
                    string obj = string.IsNullOrEmpty(_waveState.ObjectiveText)
                        ? TacOpsLoc.Get(LocKey.HudObjectiveDefault)
                        : (TacOpsLoc.IsChinese ? _waveState.ObjectiveText : _waveState.ObjectiveText.ToUpperInvariant());
                    if (_objectiveSubText.text != obj) _objectiveSubText.text = obj;
                    _objectiveSubText.color = new Color(0.929f, 0.949f, 0.969f, 1.0f); // #EDF2F7 high-contrast daylight legibility
                }
            }
        }

        private void SetScoreDisplay(int score, bool force = false)
        {
            _lastKnownScore = score;
            if (!force && score == _cachedScore) return;
            _cachedScore = score;
            if (_scoreBadgeText != null)
            {
                _scoreBadgeText.text = TacOpsLoc.Format(LocKey.HudScoreFormat, score);
            }
        }

        private void RefreshArmorDisplay(bool force = false)
        {
            int bodyInt = Mathf.Clamp(Mathf.CeilToInt(_armorState.BodyArmor), 0, 999);
            float bodyNorm = _armorState.BodyArmorNormalized;
            if (force || bodyInt != _cachedBodyArmorInt)
            {
                _cachedBodyArmorInt = bodyInt;
                if (_bodyArmorValueText != null)
                {
                    _bodyArmorValueText.text = bodyInt.ToString();
                    _bodyArmorValueText.color = bodyInt > 0 ? BodyArmorSteelBlue : TacOpsPalette.HudTextMuted;
                }
            }
            if (_bodyArmorBarFillRect != null)
            {
                _bodyArmorBarFillRect.anchorMax = new Vector2(bodyNorm, 1f);
            }
            if (_bodyArmorBarFillImage != null)
            {
                _bodyArmorBarFillImage.color = bodyInt > 0
                    ? BodyArmorSteelBlue
                    : new Color(0.24f, 0.30f, 0.38f, 0.45f);
            }

            int helmInt = Mathf.Clamp(Mathf.CeilToInt(_armorState.HelmetArmor), 0, 999);
            float helmNorm = _armorState.HelmetArmorNormalized;
            if (force || helmInt != _cachedHelmetArmorInt)
            {
                _cachedHelmetArmorInt = helmInt;
                if (_helmetArmorValueText != null)
                {
                    _helmetArmorValueText.text = helmInt.ToString();
                    _helmetArmorValueText.color = helmInt > 0 ? HelmetGoldAccent : TacOpsPalette.HudTextMuted;
                }
            }
            if (_helmetArmorBarFillRect != null)
            {
                _helmetArmorBarFillRect.anchorMax = new Vector2(helmNorm, 1f);
            }
            if (_helmetArmorBarFillImage != null)
            {
                _helmetArmorBarFillImage.color = helmInt > 0
                    ? HelmetAmberCyan
                    : new Color(0.24f, 0.30f, 0.38f, 0.45f);
            }
            if (_helmetArmorIconImage != null)
            {
                _helmetArmorIconImage.color = helmInt > 0
                    ? HelmetGoldAccent
                    : new Color(0.32f, 0.38f, 0.46f, 0.55f);
            }
        }

        private void RefreshFfaTopBar(bool force = false)
        {
            if (_waveRowContainer != null)
            {
                bool showWaveRow = !_hasFfaState;
                if (_waveRowContainer.activeSelf != showWaveRow)
                {
                    _waveRowContainer.SetActive(showWaveRow);
                }
            }

            if (_ffaTopBarRoot != null)
            {
                bool showFfa = _hasFfaState;
                if (_ffaTopBarRoot.activeSelf != showFfa)
                {
                    _ffaTopBarRoot.SetActive(showFfa);
                }
            }

            if (!_hasFfaState || _ffaTopBarText == null)
            {
                return;
            }

            int credits = _ffaState.Credits;
            int kills = _ffaState.Kills;
            int alive = _ffaState.AliveBots;
            int target = Mathf.Max(1, _ffaState.TargetBotCount > 0 ? _ffaState.TargetBotCount : TacOpsMatchSettings.BotCount);
            BotDifficulty diff = _ffaState.Difficulty;

            if (!force
                && credits == _cachedFfaCredits
                && kills == _cachedFfaKills
                && alive == _cachedFfaAlive
                && target == _cachedFfaTarget
                && diff == _cachedFfaDiff)
            {
                return;
            }

            _cachedFfaCredits = credits;
            _cachedFfaKills = kills;
            _cachedFfaAlive = alive;
            _cachedFfaTarget = target;
            _cachedFfaDiff = diff;

            string modeStr = TacOpsLoc.Get(LocKey.FfaModeBadge);
            string creditsStr = TacOpsLoc.Format(LocKey.FfaCreditsFormat, credits);
            string killsStr = TacOpsLoc.Format(LocKey.FfaKillsFormat, kills);
            string botsStr = TacOpsLoc.Format(LocKey.FfaBotsFormat, alive, target);
            string diffStr = TacOpsLoc.Format(LocKey.FfaDiffFormat, TacOpsLoc.GetDifficultyName(diff));

            _ffaTopBarText.text =
                $"<color=#F59E0B>{modeStr}</color>  <color=#64748B>|</color>  " +
                $"<color=#FBBF24>{creditsStr}</color>  <color=#64748B>|</color>  " +
                $"<color=#E8EDF2>{killsStr}</color>  <color=#64748B>|</color>  " +
                $"<color=#EF4444>{botsStr}</color>  <color=#64748B>|</color>  " +
                $"<color=#38BDF8>{diffStr}</color>";

            if (_objectiveSubText != null)
            {
                string hint = TacOpsLoc.Get(LocKey.FfaObjectiveHint);
                if (_objectiveSubText.text != hint) _objectiveSubText.text = hint;
                _objectiveSubText.color = new Color(0.929f, 0.949f, 0.969f, 1.0f);
            }
        }

        private void RefreshWeaponSlotStrip()
        {
            if (_weaponSlotChips == null || _weaponSlotChips.Length < 4)
            {
                return;
            }

            WeaponId activeId = _hasWeaponState ? _weaponState.WeaponId : WeaponId.M1911;
            bool fullArsenal = TacOpsMatchSettings.IsFullArsenalUnlocked
                || (_hasFfaState && _ffaState.WeaponMode == WeaponProgressionMode.FullArsenalUnlocked);

            if (_weaponSlotChips.Length >= 8)
            {
                bool hasP45  = true;
                bool hasHc50 = fullArsenal || !_hasFfaState || _ffaState.IsWeaponOwned(WeaponId.HC50);
                bool hasPdw7 = fullArsenal || !_hasFfaState || _ffaState.IsWeaponOwned(WeaponId.MP7);
                bool hasB12  = fullArsenal || !_hasFfaState || _ffaState.IsWeaponOwned(WeaponId.M870);
                bool hasVx4  = fullArsenal || !_hasFfaState || _ffaState.IsWeaponOwned(WeaponId.M4A1);
                bool hasKr76 = fullArsenal || !_hasFfaState || _ffaState.IsWeaponOwned(WeaponId.KR76);
                bool hasMg55 = fullArsenal || !_hasFfaState || _ffaState.IsWeaponOwned(WeaponId.MG55);
                bool hasSr7  = fullArsenal || !_hasFfaState || _ffaState.IsWeaponOwned(WeaponId.SR7);

                ApplySlotChip(_weaponSlotChips[0], TacOpsLoc.Get(LocKey.SlotLabelP45),  hasP45,  activeId == WeaponId.M1911);
                ApplySlotChip(_weaponSlotChips[1], TacOpsLoc.Get(LocKey.SlotLabelHc50), hasHc50, activeId == WeaponId.HC50);
                ApplySlotChip(_weaponSlotChips[2], TacOpsLoc.Get(LocKey.SlotLabelPdw7), hasPdw7, activeId == WeaponId.MP7);
                ApplySlotChip(_weaponSlotChips[3], TacOpsLoc.Get(LocKey.SlotLabelB12),  hasB12,  activeId == WeaponId.M870);
                ApplySlotChip(_weaponSlotChips[4], TacOpsLoc.Get(LocKey.SlotLabelVx4),  hasVx4,  activeId == WeaponId.M4A1);
                ApplySlotChip(_weaponSlotChips[5], TacOpsLoc.Get(LocKey.SlotLabelKr76), hasKr76, activeId == WeaponId.KR76);
                ApplySlotChip(_weaponSlotChips[6], TacOpsLoc.Get(LocKey.SlotLabelMg55), hasMg55, activeId == WeaponId.MG55);
                ApplySlotChip(_weaponSlotChips[7], TacOpsLoc.Get(LocKey.SlotLabelSr7),  hasSr7,  activeId == WeaponId.SR7);
                return;
            }

            bool hasCarbine = fullArsenal || !_hasFfaState || _ffaState.HasCarbine;
            bool hasSmg = fullArsenal || !_hasFfaState || _ffaState.HasSmg;
            bool hasShotgun = fullArsenal || !_hasFfaState || _ffaState.HasShotgun;
            const bool hasPistol = true;

            ApplySlotChip(_weaponSlotChips[0], TacOpsLoc.Get(LocKey.SlotLabelVx4), hasCarbine, activeId == WeaponId.M4A1);
            ApplySlotChip(_weaponSlotChips[1], TacOpsLoc.Get(LocKey.SlotLabelPdw7), hasSmg, activeId == WeaponId.MP7);
            ApplySlotChip(_weaponSlotChips[2], TacOpsLoc.Get(LocKey.SlotLabelB12), hasShotgun, activeId == WeaponId.M870);
            ApplySlotChip(_weaponSlotChips[3], TacOpsLoc.Get(LocKey.SlotLabelP45), hasPistol, activeId == WeaponId.M1911);
        }

        private static void ApplySlotChip(WeaponSlotChip chip, string label, bool owned, bool equipped)
        {
            if (chip == null) return;

            if (chip.LabelText != null)
            {
                if (chip.LabelText.text != label) chip.LabelText.text = label;
                chip.LabelText.color = equipped
                    ? TacOpsPalette.AccentAmber
                    : (owned ? TacOpsPalette.HudTextPrimary : TacOpsPalette.HudTextMuted);
            }

            if (chip.Group != null)
            {
                chip.Group.alpha = equipped ? 1.0f : (owned ? 0.88f : 0.34f);
            }

            if (chip.BgImage != null)
            {
                chip.BgImage.color = equipped
                    ? new Color(0.220f, 0.165f, 0.068f, 0.95f)
                    : (owned ? new Color(0.055f, 0.082f, 0.120f, 0.88f) : new Color(0.040f, 0.055f, 0.080f, 0.72f));
            }

            if (chip.AccentImage != null)
            {
                chip.AccentImage.color = equipped
                    ? TacOpsPalette.AccentAmber
                    : (owned ? new Color(0.38f, 0.52f, 0.67f, 0.72f) : new Color(0.22f, 0.27f, 0.34f, 0.35f));
            }
        }
    }
}

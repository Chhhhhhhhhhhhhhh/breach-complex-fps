using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TacOps.Combat;
using TacOps.Contracts;
using TacOps.Player;
using TacOps.VFX;
using TacOps.Weapons;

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
    public sealed partial class TacOpsHudController : MonoBehaviour
    {
        [Serializable]
        public sealed class WeaponSlotChip
        {
            public CanvasGroup Group;
            public UnityEngine.UI.Image BgImage;
            public UnityEngine.UI.Image AccentImage;
            public TMP_Text LabelText;
            public UnityEngine.UI.Image LaserDotImage;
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
        [SerializeField] private float _radarRadiusPixels = 66f;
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

        [Header("V13 Minimap Architectural Floorplan")]
        [SerializeField] private Sprite _radarFloorplanSprite;
        [SerializeField] private Vector4 _radarFloorplanWorldBounds = Vector4.zero; // (minX, minZ, sizeX, sizeZ)
        [SerializeField] private Sprite _radarUpper;
        [SerializeField] private TacOps.Player.TacOpsPlayerMotor _radarRunner;
        private bool _viewingUpper;
        [SerializeField] private Sprite _radarFloorplanBreachHouse;
        [SerializeField] private Vector4 _radarBoundsBreachHouse = new Vector4(-24f, -24f, 48f, 48f);
        [SerializeField] private Sprite _radarFloorplanKillhouse;
        [SerializeField] private Vector4 _radarBoundsKillhouse = new Vector4(-32f, -32f, 64f, 64f);
        [SerializeField] private Sprite _radarFloorplanHarborDepot;
        [SerializeField] private Vector4 _radarBoundsHarborDepot = new Vector4(-56f, -56f, 112f, 112f);
        [SerializeField] private Color _radarFloorplanTint = new Color(0.70f, 0.85f, 0.96f, 0.44f);

        [Header("Phase 19 / v15 Minimalist 3-Slot, Tac-Stance, Pickup Prompt & Combat Toast")]
        [SerializeField] private CanvasGroup _tacStancePillGroup;
        [SerializeField] private TMP_Text _tacStancePillText;
        [SerializeField] private UnityEngine.UI.Image _tacStancePillPip;
        [SerializeField] private CanvasGroup _pickupPromptGroup;
        [SerializeField] private UnityEngine.UI.Image _pickupPromptBg;
        [SerializeField] private UnityEngine.UI.Image _pickupPromptAccent;
        [SerializeField] private TMP_Text _pickupPromptKeyText;
        [SerializeField] private TMP_Text _pickupPromptTitleText;
        [SerializeField] private TMP_Text _pickupPromptSubText;
        [SerializeField] private UnityEngine.UI.Image _pickupPromptLaserDot;
        [SerializeField] private TMP_Text _pickupPromptLaserTagText;
        [SerializeField] private CanvasGroup _combatToastGroup;
        [SerializeField] private UnityEngine.UI.Image _combatToastBg;
        [SerializeField] private UnityEngine.UI.Image _combatToastAccent;
        [SerializeField] private TMP_Text _combatToastText;

        private static Texture2D s_ProceduralRadialReloadTex;
        private static Sprite s_ProceduralRadialReloadSprite;
        private static Texture2D s_ProceduralRadarMaskTex;
        private static Sprite s_ProceduralRadarMaskSprite;
        private static Texture2D s_ProceduralElevChevronTex;
        private static Sprite s_ProceduralElevChevronSprite;

        // Kinetic hitmarker colors (high-contrast daylight readable V10 grammar)
        private static readonly Color HitColorBody          = new Color(1.000f, 1.000f, 1.000f, 1f); // #FFFFFF
        private static readonly Color HitColorArmor         = new Color(0.220f, 0.860f, 1.000f, 1f); // #38DBFF steel-cyan
        private static readonly Color HitColorArmorBreak    = new Color(0.760f, 0.980f, 1.000f, 1f); // #C2FAFF shatter flash
        private static readonly Color HitColorHeadshot      = new Color(1.000f, 0.620f, 0.140f, 1f); // #FF9E24 bold golden-orange
        private static readonly Color HitColorHeadshotOuter = new Color(1.000f, 0.875f, 0.340f, 1f); // #FFDF57 bright gold chevron
        private static readonly Color HitColorKill          = new Color(1.000f, 0.145f, 0.170f, 1f); // #FF252B vivid crimson
        private static readonly Color BodyArmorSteelBlue    = new Color(0.282f, 0.620f, 0.961f, 1f); // #489EF5
        private static readonly Color HelmetAmberCyan       = new Color(0.200f, 0.855f, 0.785f, 1f); // #33DAC8
        private static readonly Color HelmetGoldAccent      = new Color(0.980f, 0.780f, 0.260f, 1f); // #FAC742

        private static Texture2D s_ProceduralArmorShieldTex;
        private static Sprite s_ProceduralArmorShieldSprite;
        private static Texture2D s_ProceduralCrackedShieldTex;
        private static Sprite s_ProceduralCrackedShieldSprite;
        private static Texture2D s_ProceduralKillPulseVigTex;
        private static Sprite s_ProceduralKillPulseVigSprite;
        private static Texture2D s_ProceduralThickXTex;
        private static Sprite s_ProceduralThickXSprite;
        private static Texture2D s_HudGradCenterTex;
        private static Sprite s_HudGradCenterSprite;
        private static Texture2D s_HudGradLtrTex;
        private static Sprite s_HudGradLtrSprite;
        private static Texture2D s_HudGradRtlTex;
        private static Sprite s_HudGradRtlSprite;

        private static readonly Color HudWeaponCardTint     = new Color(0.035f, 0.052f, 0.078f, 0.58f);
        private static readonly Color HudWeaponAccentTint   = new Color(0.840f, 0.910f, 0.980f, 0.24f);
        private static readonly Color HudGlassCompassTint   = new Color(0.025f, 0.040f, 0.062f, 0.72f);
        private static readonly Color HudGlassSoftTint      = new Color(0.025f, 0.040f, 0.062f, 0.78f);
        private static readonly Color HudGlassVitalsTint    = new Color(0.025f, 0.040f, 0.062f, 0.82f);
        private static readonly Color HudGlassFaintTint     = new Color(0.025f, 0.040f, 0.062f, 0.68f);
        private static readonly Color HudGlassKillFeedTint  = new Color(0.025f, 0.040f, 0.062f, 0.78f);

        private static Texture2D s_ProceduralShotgunRingTex;
        private static Sprite s_ProceduralShotgunRingSprite;
        private static Texture2D s_ProceduralDeathBloodTex;
        private static Sprite s_ProceduralDeathBloodSprite;
        private static Texture2D s_ProceduralDeathBandTex;
        private static Sprite s_ProceduralDeathBandSprite;
        private static Texture2D s_ProceduralScopeApertureTex;
        private static Sprite s_ProceduralScopeApertureSprite;
        private static Texture2D s_ProceduralScopeShadowTex;
        private static Sprite s_ProceduralScopeShadowSprite;
        private static Texture2D s_ProceduralScopeReticleTex;
        private static Sprite s_ProceduralScopeReticleSprite;
        private static Texture2D s_ProceduralScopeDotCoreTex;
        private static Sprite s_ProceduralScopeDotCoreSprite;
        private static Texture2D s_ProceduralScopeDotRingTex;
        private static Sprite s_ProceduralScopeDotRingSprite;

        // Minimal PiP Optical Sniper Scope Telemetry HUD (SR-7 4.0x / 8.0x ADS — ZERO blackout surround!)
        private CanvasGroup _scopeOverlayGroup;
        private RectTransform _scopeOverlayRect;
        private RectTransform _scopeTelemetryRootRect;
        private TMP_Text _scopeZoomBadgeText;
        private float _displayedZoom;
        private float _scopeOverlayAlpha;
        private float _lastScopeCanvasDim;

        // Live optical scope telemetry pushed from TacOpsWeaponController
        private bool _scopeExternalDriven;
        private int _scopeExternalFrame = -10;
        private bool _scopeTargetActive;
        private float _scopeTargetAlpha;
        private float _scopeZoomFactor = 4.0f;
        public static TacOpsHudController Instance { get; private set; }
        public float CurrentAdsBlend => _smoothedAdsBlend;
        public float ScopeOverlayAlpha => _scopeOverlayAlpha;
        public bool IsScopeOverlayVisible => _scopeOverlayGroup != null && _scopeOverlayGroup.gameObject.activeSelf && _scopeOverlayAlpha > 0.005f;
        public bool IsCrosshairHiddenForAds => _isCrosshairHiddenForAds;
        public bool IsDeathOverlayVisible => _isDeathOverlayActive;
        public float DeathBloodVignetteAlpha => _deathBloodVignetteImage != null ? _deathBloodVignetteImage.color.a : 0f;
        public string CurrentDeathHeadlineText => _deathHeadlineText != null ? _deathHeadlineText.text : string.Empty;
        public string CurrentDeathKillerText => _deathKillerText != null ? _deathKillerText.text : string.Empty;
        public float BottomLeftHudAlpha => _bottomLeftHudGroup != null ? _bottomLeftHudGroup.alpha : 1f;
        public float BottomRightHudAlpha => _bottomRightHudGroup != null ? _bottomRightHudGroup.alpha : 1f;
        public float CurrentTacStanceBlend => _smoothedTacStanceBlend;
        public bool IsPickupPromptVisible => _pickupPromptGroup != null && _pickupPromptAlpha > 0.01f;
        public bool IsCombatToastVisible => _combatToastGroup != null && _combatToastAlpha > 0.01f;
        public string CurrentCombatToastText => _combatToastText != null ? _combatToastText.text : string.Empty;
        public int WeaponSlotChipCount => _weaponSlotChips != null ? _weaponSlotChips.Length : 0;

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
            s_ProceduralScopeApertureSprite = null;
            s_ProceduralScopeApertureTex = null;
            s_ProceduralScopeShadowSprite = null;
            s_ProceduralScopeShadowTex = null;
            s_ProceduralScopeReticleSprite = null;
            s_ProceduralScopeReticleTex = null;
            s_ProceduralScopeDotCoreSprite = null;
            s_ProceduralScopeDotCoreTex = null;
            s_ProceduralScopeDotRingSprite = null;
            s_ProceduralScopeDotRingTex = null;
            s_ProceduralArmorShieldSprite = null;
            s_ProceduralArmorShieldTex = null;
            s_ProceduralCrackedShieldSprite = null;
            s_ProceduralCrackedShieldTex = null;
            s_ProceduralKillPulseVigSprite = null;
            s_ProceduralKillPulseVigTex = null;
            s_ProceduralThickXSprite = null;
            s_ProceduralThickXTex = null;
            s_HudGradCenterSprite = null;
            s_HudGradCenterTex = null;
            s_HudGradLtrSprite = null;
            s_HudGradLtrTex = null;
            s_HudGradRtlSprite = null;
            s_HudGradRtlTex = null;
            s_ProceduralRadialReloadSprite = null;
            s_ProceduralRadialReloadTex = null;
            s_ProceduralRadarMaskSprite = null;
            s_ProceduralRadarMaskTex = null;
            s_ProceduralElevChevronSprite = null;
            s_ProceduralElevChevronTex = null;
        }

        /// <summary>
        /// Backwards-compatible alias returning the procedural 1024x1024 optical scope aperture mask.
        /// </summary>
        public static Sprite GetOrCreateScopeLensSprite()
        {
            return GetOrCreateScopeApertureMaskSprite();
        }

        /// <summary>
        /// Layer 1: Procedurally generates a 1024x1024 aspect-perfect matte-black optical scope aperture mask.
        /// Crystal clear center (r &lt;= 0.72), subtle multi-coated optical glass edge tint (0.72..0.835),
        /// smooth optical eye-cup feather (0.835..0.868, ~86% screen-height aperture), whisper-subtle
        /// anodized bevel highlight (0.870..0.888), and solid #020304 matte-black surround.
        /// </summary>
        public static Sprite GetOrCreateScopeApertureMaskSprite()
        {
            if (s_ProceduralScopeApertureSprite != null && s_ProceduralScopeApertureTex != null)
            {
                return s_ProceduralScopeApertureSprite;
            }

            const int size = 1024;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_ScopeApertureMask_1024",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            const float invRadius = 1f / center;

            // Pure 0.0 matte black outside the optical bevel guarantees exact 0-LSB [0,0,0] match
            // against all 4 blackout wings in Linear color space (zero vertical seam at square boundary).
            const float blackR = 0f;
            const float blackG = 0f;
            const float blackB = 0f;
            const float coatR = 0.015f;
            const float coatG = 0.028f;
            const float coatB = 0.045f;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - center) * invRadius;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) * invRadius;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    if (r <= 0.72f)
                    {
                        pixels[row + x] = new Color(coatR, coatG, coatB, 0f);
                    }
                    else if (r <= 0.835f)
                    {
                        float t = Mathf.Clamp01((r - 0.72f) / (0.835f - 0.72f));
                        float a = t * t * t * 0.14f;
                        pixels[row + x] = new Color(coatR, coatG, coatB, a);
                    }
                    else if (r <= 0.868f)
                    {
                        float t = SmoothStepEdge(0.835f, 0.868f, r);
                        float cr = Mathf.Lerp(coatR, blackR, t);
                        float cg = Mathf.Lerp(coatG, blackG, t);
                        float cb = Mathf.Lerp(coatB, blackB, t);
                        float a = Mathf.Lerp(0.14f, 1.0f, t);
                        pixels[row + x] = new Color(cr, cg, cb, a);
                    }
                    else if (r <= 0.888f)
                    {
                        // Whisper-subtle machined anodized bevel highlight on upper-left rim
                        float bevelEnv = Mathf.Sin(Mathf.Clamp01((r - 0.870f) / 0.018f) * Mathf.PI);
                        float dirWeight = Mathf.Clamp01(0.35f + 0.65f * ((-dx + dy) * 0.7071f * 0.5f + 0.5f));
                        float boost = 0.022f * bevelEnv * dirWeight;
                        pixels[row + x] = new Color(blackR + boost, blackG + boost * 1.05f, blackB + boost * 1.15f, 1f);
                    }
                    else
                    {
                        pixels[row + x] = new Color(blackR, blackG, blackB, 1f);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_ProceduralScopeApertureTex = tex;
            s_ProceduralScopeApertureSprite = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            s_ProceduralScopeApertureSprite.name = "TacOps_ScopeApertureMask_Sprite";
            return s_ProceduralScopeApertureSprite;
        }

        /// <summary>
        /// Layer 2: Procedurally generates a 512x512 soft eye-relief scope shadow parallax ring
        /// that shifts dynamically on look sweeps, breathing sway, strafing, and recoil.
        /// </summary>
        public static Sprite GetOrCreateScopeShadowParallaxSprite()
        {
            if (s_ProceduralScopeShadowSprite != null && s_ProceduralScopeShadowTex != null)
            {
                return s_ProceduralScopeShadowSprite;
            }

            const int size = 512;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_ScopeShadowParallax_512",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            const float invRadius = 1f / center;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - center) * invRadius;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) * invRadius;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r <= 0.74f)
                    {
                        pixels[row + x] = new Color(0f, 0f, 0f, 0f);
                    }
                    else
                    {
                        float t = SmoothStepEdge(0.74f, 0.94f, r);
                        pixels[row + x] = new Color(0f, 0f, 0f, t * 0.92f);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_ProceduralScopeShadowTex = tex;
            s_ProceduralScopeShadowSprite = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            s_ProceduralScopeShadowSprite.name = "TacOps_ScopeShadowParallax_Sprite";
            return s_ProceduralScopeShadowSprite;
        }

        /// <summary>
        /// Returns the 1024x1024 procedural SDF anti-aliased etched matte-black mil-dot &amp; BDC reticle texture
        /// for direct binding to the 3D PiP optical scope lens shader (TacOps/PiPScopeLens).
        /// </summary>
        public static Texture2D GetOrCreateScopeEtchedReticleTexture()
        {
            if (s_ProceduralScopeReticleTex == null)
            {
                GetOrCreateScopeEtchedReticleSprite();
            }
            return s_ProceduralScopeReticleTex;
        }

        /// <summary>
        /// Layer 3: Procedurally generates a 1024x1024 (1:1 native texel-mapped at 1080p) razor-sharp
        /// SDF anti-aliased etched matte-black mil-dot &amp; BDC rangefinder reticle with an 8px center micro-gap,
        /// 1.6px main hairlines, smoothly beveled heavy outer duplex posts, windage ticks, and widening BDC stadia.
        /// </summary>
        public static Sprite GetOrCreateScopeEtchedReticleSprite()
        {
            if (s_ProceduralScopeReticleSprite != null && s_ProceduralScopeReticleTex != null)
            {
                return s_ProceduralScopeReticleSprite;
            }

            const int size = 1024;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_ScopeEtchedReticle_1024",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f; // 511.5
            const float etchR = 0.025f;
            const float etchG = 0.030f;
            const float etchB = 0.038f;
            const float etchMaxAlpha = 0.95f;
            const float aaHalf = 0.325f; // 0.65px crisp SDF AA band

            for (int y = 0; y < size; y++)
            {
                float py = y - center;
                float ay = Mathf.Abs(py);
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float px = x - center;
                    float ax = Mathf.Abs(px);

                    // Fast early-out for >95% of empty glass pixels (zero reticle geometry outside +/-34px on X and +/-14px on Y)
                    if (ax > 34f && ay > 14f)
                    {
                        pixels[row + x] = Color.clear;
                        continue;
                    }

                    float r = Mathf.Sqrt(px * px + py * py);
                    if (r < 7.0f || r > 472f)
                    {
                        pixels[row + x] = Color.clear;
                        continue;
                    }

                    float d = 100f;

                    // 1. Horizontal main hairline (|x| in [8, 215], 1.6px) + beveled heavy outer duplex posts (215..468, 7px)
                    if (ay < 6f && ax >= 7f && ax <= 470f)
                    {
                        float hHalf;
                        if (ax <= 197f)
                        {
                            hHalf = 0.80f;
                        }
                        else if (ax < 215f)
                        {
                            hHalf = Mathf.Lerp(0.80f, 3.50f, SmoothStepEdge(197f, 215f, ax));
                        }
                        else
                        {
                            hHalf = 3.50f;
                        }
                        float dHoriz = Mathf.Max(ay - hHalf, Mathf.Max(8f - ax, ax - 468f));
                        if (dHoriz < d) d = dHoriz;
                    }

                    // 2. Vertical top hairline (y in [8, 275], 1.6px) + slimmer top duplex post (275..468, 5px)
                    if (ax < 5f && py >= 7f && py <= 470f)
                    {
                        float vTopHalf;
                        if (py <= 257f)
                        {
                            vTopHalf = 0.80f;
                        }
                        else if (py < 275f)
                        {
                            vTopHalf = Mathf.Lerp(0.80f, 2.50f, SmoothStepEdge(257f, 275f, py));
                        }
                        else
                        {
                            vTopHalf = 2.50f;
                        }
                        float dVertTop = Mathf.Max(ax - vTopHalf, Mathf.Max(8f - py, py - 468f));
                        if (dVertTop < d) d = dVertTop;
                    }

                    // 3. Vertical bottom hairline (y in [-215, -8], 1.6px) + heavy bottom duplex post (-468..-215, 7px)
                    if (ax < 6f && py <= -7f && py >= -470f)
                    {
                        float vBotHalf;
                        if (ay <= 197f)
                        {
                            vBotHalf = 0.80f;
                        }
                        else if (ay < 215f)
                        {
                            vBotHalf = Mathf.Lerp(0.80f, 3.50f, SmoothStepEdge(197f, 215f, ay));
                        }
                        else
                        {
                            vBotHalf = 3.50f;
                        }
                        float dVertBot = Mathf.Max(ax - vBotHalf, Mathf.Max(8f - ay, ay - 468f));
                        if (dVertBot < d) d = dVertBot;
                    }

                    // 4. Horizontal windage mil-ticks at x = +/-36, +/-72, +/-108, +/-144, +/-180
                    if (ay <= 12f && ax >= 33f && ax <= 183f)
                    {
                        float dTick;
                        dTick = SdfBox(ax, ay, 36f, 0f, 0.70f, 5.0f);  if (dTick < d) d = dTick;
                        dTick = SdfBox(ax, ay, 72f, 0f, 0.80f, 9.0f);  if (dTick < d) d = dTick;
                        dTick = SdfBox(ax, ay, 108f, 0f, 0.70f, 5.0f); if (dTick < d) d = dTick;
                        dTick = SdfBox(ax, ay, 144f, 0f, 0.80f, 9.0f); if (dTick < d) d = dTick;
                        dTick = SdfBox(ax, ay, 180f, 0f, 0.70f, 5.0f); if (dTick < d) d = dTick;
                    }

                    // 5. Vertical BDC rangefinder stadia below center (y = -36..-180, widening +/-6..+/-28px)
                    if (ax <= 32f && py <= -32f && py >= -184f)
                    {
                        float dBdc;
                        dBdc = SdfBox(ax, py, 0f, -36f,  6.0f,  0.75f); if (dBdc < d) d = dBdc;
                        dBdc = SdfBox(ax, py, 0f, -72f,  11.0f, 0.75f); if (dBdc < d) d = dBdc;
                        dBdc = SdfBox(ax, py, 0f, -108f, 16.0f, 0.75f); if (dBdc < d) d = dBdc;
                        dBdc = SdfBox(ax, py, 0f, -144f, 22.0f, 0.75f); if (dBdc < d) d = dBdc;
                        dBdc = SdfBox(ax, py, 0f, -180f, 28.0f, 0.75f); if (dBdc < d) d = dBdc;
                    }

                    // 6. Subtle upper elevation ticks above center (y = +36, +72, +108, +144)
                    if (ax <= 6f && py >= 32f && py <= 148f)
                    {
                        float dUp;
                        dUp = SdfBox(ax, py, 0f, 36f,  2.5f, 0.70f); if (dUp < d) d = dUp;
                        dUp = SdfBox(ax, py, 0f, 72f,  2.5f, 0.70f); if (dUp < d) d = dUp;
                        dUp = SdfBox(ax, py, 0f, 108f, 2.5f, 0.70f); if (dUp < d) d = dUp;
                        dUp = SdfBox(ax, py, 0f, 144f, 2.5f, 0.70f); if (dUp < d) d = dUp;
                    }

                    float cov = 1f - SmoothStepEdge(-aaHalf, aaHalf, d);
                    if (cov <= 0.002f)
                    {
                        pixels[row + x] = Color.clear;
                    }
                    else
                    {
                        pixels[row + x] = new Color(etchR, etchG, etchB, cov * etchMaxAlpha);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_ProceduralScopeReticleTex = tex;
            s_ProceduralScopeReticleSprite = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            s_ProceduralScopeReticleSprite.name = "TacOps_ScopeEtchedReticle_Sprite";
            return s_ProceduralScopeReticleSprite;
        }

        /// <summary>
        /// Layer 3b: 2x-supersampled 32x32 sprite (rendered at 16x16px) for the tiny 3.5px-diameter
        /// non-blooming LDR illuminated center pinpoint dot.
        /// </summary>
        public static Sprite GetOrCreateScopeCenterDotCoreSprite()
        {
            if (s_ProceduralScopeDotCoreSprite != null && s_ProceduralScopeDotCoreTex != null)
            {
                return s_ProceduralScopeDotCoreSprite;
            }

            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_ScopeCenterDotCore_32",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            // At 16x16 display size (2x supersampling): radius 3.5 texels = 1.75 screen px = 3.5px crisp diameter!
            for (int y = 0; y < size; y++)
            {
                float dy = y - center;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 1f - SmoothStepEdge(2.9f, 4.1f, r);
                    pixels[row + x] = a <= 0.002f ? Color.clear : new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_ProceduralScopeDotCoreTex = tex;
            s_ProceduralScopeDotCoreSprite = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            s_ProceduralScopeDotCoreSprite.name = "TacOps_ScopeCenterDotCore_Sprite";
            return s_ProceduralScopeDotCoreSprite;
        }

        /// <summary>
        /// Layer 3c: 2x-supersampled 32x32 razor-thin 1.0px dark etched ring around the 3.5px center dot
        /// for instant contrast over both sunlit concrete and shadowed interiors.
        /// </summary>
        public static Sprite GetOrCreateScopeCenterDotRingSprite()
        {
            if (s_ProceduralScopeDotRingSprite != null && s_ProceduralScopeDotRingTex != null)
            {
                return s_ProceduralScopeDotRingSprite;
            }

            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_ScopeCenterDotRing_32",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            // At 16x16 display size: dark halo spans r = 3.5..5.5 texels (1.75..2.75 screen px = 1.0px crisp ring)
            for (int y = 0; y < size; y++)
            {
                float dy = y - center;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float outer = 1f - SmoothStepEdge(5.0f, 6.2f, r);
                    float inner = SmoothStepEdge(2.6f, 3.6f, r);
                    float a = outer * inner * 0.58f;
                    pixels[row + x] = a <= 0.002f ? Color.clear : new Color(0.025f, 0.030f, 0.038f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_ProceduralScopeDotRingTex = tex;
            s_ProceduralScopeDotRingSprite = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            s_ProceduralScopeDotRingSprite.name = "TacOps_ScopeCenterDotRing_Sprite";
            return s_ProceduralScopeDotRingSprite;
        }

        private static float SdfBox(float px, float py, float cx, float cy, float hx, float hy)
        {
            float dx = Mathf.Abs(px - cx) - hx;
            float dy = Mathf.Abs(py - cy) - hy;
            float ox = Mathf.Max(dx, 0f);
            float oy = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f);
        }

        /// <summary>
        /// Procedurally generates a razor-sharp, 256x256 antialiased RGBA circular buckshot spread ring:
        /// slim ~1.6px tactical hairline white stroke with a subtle ~0.9px soft dark contrast outline and
        /// slender cardinal micro-ticks so it reads crisply against bright daylight sky AND dark rooms.
        /// </summary>
        public static Sprite GetOrCreateShotgunRingSprite()
        {
            if (s_ProceduralShotgunRingSprite != null && s_ProceduralShotgunRingTex != null)
            {
                return s_ProceduralShotgunRingSprite;
            }

            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_ShotgunSpreadRing_256",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            const float invRadius = 1f / center;
            const float ringR = 0.80f;
            // Slim tactical hairline (~1.6px white core + ~0.85px soft dark fringe at 130px hipfire diameter)
            const float ringHalfThick = 0.0125f;
            const float outlineOuter = ringHalfThick + 0.0115f;
            const float aaWidth = 0.0085f;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - center) * invRadius;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) * invRadius;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float distFromRing = Mathf.Abs(r - ringR);

                    // Razor-clean white hairline ring
                    float whiteRing = 1f - SmoothStepEdge(ringHalfThick - aaWidth * 0.5f, ringHalfThick + aaWidth * 0.5f, distFromRing);
                    // Subtle soft dark daylight-contrast hairline fringe on inner & outer edge
                    float darkOutline = 1f - SmoothStepEdge(outlineOuter - aaWidth * 0.6f, outlineOuter + aaWidth * 0.6f, distFromRing);

                    // 4 slender cardinal micro-ticks extending gently outward from the ring
                    float ax = Mathf.Abs(dx);
                    float ay = Mathf.Abs(dy);
                    bool inNotchBand = r >= (ringR + ringHalfThick * 0.6f) && r <= (ringR + 0.088f);
                    float notchWhite = 0f;
                    float notchOutline = 0f;
                    if (inNotchBand)
                    {
                        float minAxis = Mathf.Min(ax, ay);
                        float tipFade = 1f - SmoothStepEdge(ringR + 0.068f, ringR + 0.088f, r);
                        notchWhite = (1f - SmoothStepEdge(0.0065f, 0.0135f, minAxis)) * tipFade;
                        notchOutline = (1f - SmoothStepEdge(0.0145f, 0.0235f, minAxis)) * tipFade;
                    }

                    float w = Mathf.Clamp01(Mathf.Max(whiteRing, notchWhite));
                    float o = Mathf.Clamp01(Mathf.Max(darkOutline, notchOutline));

                    float finalAlpha = Mathf.Clamp01(Mathf.Max(w * 0.94f, o * 0.56f));
                    if (finalAlpha <= 0.002f)
                    {
                        pixels[row + x] = Color.clear;
                    }
                    else
                    {
                        // Blend crisp pure white core over subtle dark tactical slate (#0B1018) contrast fringe
                        float coreMix = Mathf.Clamp01((w * 0.94f) / Mathf.Max(0.001f, finalAlpha));
                        float rr = Mathf.Lerp(0.043f, 1.0f, coreMix);
                        float gg = Mathf.Lerp(0.063f, 1.0f, coreMix);
                        float bb = Mathf.Lerp(0.094f, 1.0f, coreMix);
                        pixels[row + x] = new Color(rr, gg, bb, finalAlpha);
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
        private int _cachedFfaKillTarget = int.MinValue;
        private int _cachedFfaRank = int.MinValue;
        private int _cachedFfaParticipants = int.MinValue;
        private int _cachedFfaTimerSec = int.MinValue;
        private BotDifficulty _cachedFfaDiff = (BotDifficulty)(-1);

        // V13 Custom Crosshair & Near-Center Radial Reload Arc
        private int _crosshairStyle = UserSettingsData.CrosshairStyleClassic;
        private float _crosshairThickness = 1.0f;
        private float _crosshairOpacity = 0.90f;
        private bool _showRadialReloadArc = true;
        private float _baseProngLengthPx = 24f;
        private float _baseProngThicknessPx = 5f;
        private float _baseDotSizePx = 10f;
        private bool _crosshairBaselinesCaptured;

        private CanvasGroup _radialReloadGroup;
        private RectTransform _radialReloadRect;
        private UnityEngine.UI.Image _radialReloadBgImage;
        private UnityEngine.UI.Image _radialReloadFillImage;
        private float _radialReloadAlpha;
        private bool _radialReloadBuilt;

        // V13 Live [Tab] Scoreboard (zero-GC buffered rows)
        private const int MaxScoreboardRows = 17;
        private const float RadarElevationThresholdMeters = 2.4f;

        private sealed class ScoreboardRowRef
        {
            public GameObject Root;
            public UnityEngine.UI.Image RowBg;
            public UnityEngine.UI.Image RowAccent;
            public TMP_Text RankText;
            public UnityEngine.UI.Image AliveDot;
            public TMP_Text CallsignText;
            public UnityEngine.UI.Image WeaponIcon;
            public TMP_Text WeaponText;
            public TMP_Text KillsText;
            public TMP_Text DeathsText;
            public TMP_Text KdText;
            public TMP_Text ScoreText;
            public int CachedRank = int.MinValue;
            public int CachedKills = int.MinValue;
            public int CachedDeaths = int.MinValue;
            public int CachedScore = int.MinValue;
            public int CachedKdHundredths = int.MinValue;
            public WeaponId CachedWeaponId = (WeaponId)(-1);
            public string CachedCallsign;
            public bool CachedIsPlayer;
            public bool CachedIsAlive;
            public bool CachedHasStyle;
        }

        private GameObject _scoreboardRoot;
        private CanvasGroup _scoreboardGroup;
        private TMP_Text _scoreboardMapNameText;
        private TMP_Text _scoreboardGoalText;
        private TMP_Text _scoreboardTimeText;
        private TMP_Text _scoreboardRankPillText;
        private readonly ScoreboardRowRef[] _scoreboardRows = new ScoreboardRowRef[MaxScoreboardRows];
        private readonly List<FfaStandingEntry> _scoreboardBuffer = new List<FfaStandingEntry>(MaxScoreboardRows);
        private bool _scoreboardBound;
        private bool _scoreboardForceRefresh = true;
        private float _scoreboardAlpha;
        private float _scoreboardRefreshTimer;
        private int _sbCachedGoal = int.MinValue;
        private int _sbCachedTimeSec = int.MinValue;
        private int _sbCachedPlayerRank = int.MinValue;
        private int _sbCachedParticipants = int.MinValue;
        private string _sbCachedMapScene = string.Empty;
        private GameLanguage _sbCachedLang = (GameLanguage)(-1);

        // Cached player input & shell controller (throttled lazy resolution, zero per-frame scene scans)
        private TacOpsPlayerInput _cachedPlayerInput;
        private float _nextInputResolveTime;
        private TacOpsShellController _cachedShellController;
        private float _nextShellResolveTime;

        // V13 Rotating Minimap Floorplan & per-blip 1F/2F elevation chevrons
        private RectTransform _radarFloorplanClip;
        private RectTransform _radarFloorplanPivot;
        private UnityEngine.UI.Image _radarFloorplanImage;
        private bool _radarFloorplanBuilt;
        private Sprite _activeFloorplanSprite;
        private Vector4 _activeFloorplanBounds;
        private UnityEngine.UI.Image[] _radarElevChevrons = Array.Empty<UnityEngine.UI.Image>();

        public bool IsScoreboardVisible => _scoreboardRoot != null && _scoreboardRoot.activeSelf && _scoreboardAlpha > 0.02f;

        private float _hudAlpha;
        private float _smoothedSpreadPx = 12f;
        private float _smoothedAdsBlend;
        private float _externalAdsBlend;
        private int _externalAdsFrame = -10;
        private bool _isCrosshairHiddenForAds;
        private float _crosshairFireKickPx;
        private float _smoothedTacStanceBlend;
        private float _lastAppliedTacTintBlend = -1f;
        private float _tacStancePillAlpha;
        private WeaponPickupPromptSnapshot _pickupSnapshot;
        private float _pickupPromptAlpha;
        private bool _pickupTextDirty;
        private float _combatToastTimer;
        private float _combatToastDuration = 1.8f;
        private float _combatToastAlpha;
        private bool _combatToastIsPositive;
        private int _lastSlotStripHash;
        private bool _hasLastSlotStripHash;
        private bool _phase19ElementsBuilt;
        private const float CombatToastDefaultDuration = 1.8f;

        // Kinetic spring-animated multi-state Hitmarker & Double-X (100% independent of hipfire crosshair group)
        private float _hitmarkerTimer;
        private float _hitmarkerElapsed;
        private float _hitmarkerDuration = 0.15f;
        private float _hitmarkerScale = 1f;
        private float _hitmarkerScaleVel;
        private float _hitmarkerTargetScale = 1f;
        private float _hitmarkerOuterScale = 1f;
        private float _hitmarkerOuterScaleVel;
        private float _hitmarkerOuterTargetScale = 1.18f;
        private float _hitmarkerAngleDeg;
        private Vector2 _hitmarkerJitterPx;
        private Color _hitmarkerColor = Color.white;
        private bool _hitmarkerShowOuter;
        private Color _hitmarkerOuterColor = Color.white;
        private bool _hitmarkerIsKillStyle;
        private bool _hitmarkerShowArmorShield;
        private float _armorShieldTimer;
        private float _armorShieldDuration = 0.22f;
        private bool _armorShieldIsBroken;
        private float _armorShieldScale = 1f;
        private float _armorShieldScaleVel;
        private float _lastHitUnscaledTime = -10f;
        private int _lastDirectHitmarkerFrame = -10;
        private int _lastHitmarkerPriorityFrame = -10;
        private int _lastHitmarkerPriority;
        private int _lastArmorFeedbackFrame = -10;

        private Sprite _defaultHitmarkerSprite;
        private RectTransform _hitmarkerOuterRect;
        private UnityEngine.UI.Image _hitmarkerOuterImage;
        private RectTransform _hitmarkerArmorTickRect;
        private UnityEngine.UI.Image _hitmarkerArmorTickImage;

        // Subtle 130ms screen-edge Kill / Armor-Break pulse vignette (separate from low-HP vignette!)
        private UnityEngine.UI.Image _killPulseVignetteImage;
        private float _killPulseTimer;
        private float _killPulseDuration = 0.15f;
        private float _killPulsePeakAlpha = 0.30f;
        private Color _killPulseColor = new Color(1f, 0.18f, 0.20f, 1f);

        // One confirmed elimination per enemy. Weapon contacts only drive the reticle.
        private RectTransform _killPopRoot;
        private CanvasGroup _killPopGroup;
        private float _killPopTimer, _killPopElapsed;
        private bool _kineticElementsBuilt;

        // Cached TopCompassAndWaveHeader CanvasGroup for subtle fade (~0.14) during SR-7 3D PiP ADS
        private CanvasGroup _topCompassHeaderGroup;
        private bool _topCompassHeaderResolved;
        private Camera _cachedMainCamera;

        // Minimalist HUD auto-fade groups & timers (intro hints + contextual weapon slot strip)
        private const float WeaponSlotStripHoldSeconds = 1.35f;
        private const int MaxVisibleKillFeedSlots = 4;
        private CanvasGroup _objectiveHintGroup;
        private CanvasGroup _weaponSlotStripGroup;
        private CanvasGroup _keyHintsGroup;
        private UnityEngine.UI.Image _weaponCardRightAccent;
        private RectTransform _reloadWarningRect;
        private RectTransform _spawnInvulnRect;
        private float _slotStripVisibleTimer = WeaponSlotStripHoldSeconds;
        private float _slotStripCurrentAlpha = 1f;
        private bool _hasLastSlotWeapon;
        private WeaponId _lastSlotWeaponId;
        private bool _hasLastOwnedMask;
        private int _lastOwnedWeaponMask;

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
        private bool _hasBannerDefaultY;
        private float _bannerDefaultY = -108f;
        private int _lastAnnouncedWave;

        private int _cachedHealthInt = -1;
        private int _cachedBearingInt = -1;
        private int _cachedMag = -1;
        private int _cachedReserve = -1;
        private int _cachedFrags = -1;
        private int _cachedScore = -1;
        private int _lastKnownScore;
        private int _lifeEliminations;
        private int _cachedWaveNum = -1;
        private int _cachedEnemiesRem = -1;
        private int _killFeedOrderCounter;

        private readonly List<HostilePing> _hostilePings = new List<HostilePing>(16);
        private readonly List<RadarBlip> _pushedBlips = new List<RadarBlip>(32);
        private float _lastPushedBlipsTime = -10f;
        private int _damageArcCursor;

        // Overhaul v3.0: 3D World-Space Armory Waypoints + Killhouse Tactical Clear HUD
        private const int MaxArmoryWaypoints = 1;
        private sealed class ArmoryWaypointMarker
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public UnityEngine.UI.Image DiamondImg;
            public UnityEngine.UI.Image PillBg;
            public UnityEngine.UI.Image TopAccent;
            public TMP_Text LabelText;
        }
        private RectTransform _armoryWaypointsContainer;
        private ArmoryWaypointMarker[] _armoryWaypoints = Array.Empty<ArmoryWaypointMarker>();
        private RectTransform _hudCanvasRect;

        private bool _v30HudBuilt;
        private bool _hasKillhouseClearState;
        private KillhouseClearSnapshot _killhouseClearState;
        private GameObject _killhouseClearRoot;
        private TMP_Text _clearBadgeText;
        private TMP_Text _clearTimerText;
        private UnityEngine.UI.Image _clearGradeBg;
        private TMP_Text _clearGradeText;
        private RectTransform _clearPaceFillRect;
        private UnityEngine.UI.Image _clearPaceFillImg;
        private RectTransform _clearParTickS;
        private RectTransform _clearParTickA;
        private TMP_Text _clearParLegendText;
        private TMP_Text _clearHostilesText;
        private TMP_Text _clearRoomsText;
        private TMP_Text _clearHostagesText;
        private UnityEngine.UI.Image _clearHostagesBg;
        private CanvasGroup _clearDeltaPopupGroup;
        private RectTransform _clearDeltaPopupRect;
        private UnityEngine.UI.Image _clearDeltaPopupBg;
        private TMP_Text _clearDeltaPopupText;
        private float _clearDeltaPopupTimer;
        private float _clearDeltaPopupDuration = 1.6f;
        private float _lastClearBonusSeconds;
        private float _lastClearPenaltySeconds;
        private CanvasGroup _clearSplitGroup;
        private TMP_Text _clearSplitText;
        private float _clearSplitTimer;
        private float _clearSplitDuration = 2.4f;
        private int _cachedClearHostiles = -1;
        private int _cachedClearRooms = -1;
        private int _cachedClearHostages = -1;
        private int _cachedClearPenalties = -1;
        private string _cachedClearGrade = string.Empty;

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

        public void WirePhase19Hud(
            WeaponSlotChip[] threeSlotChips,
            CanvasGroup tacStancePillGroup,
            TMP_Text tacStancePillText,
            UnityEngine.UI.Image tacStancePillPip,
            CanvasGroup pickupPromptGroup,
            UnityEngine.UI.Image pickupPromptBg,
            UnityEngine.UI.Image pickupPromptAccent,
            TMP_Text pickupPromptKeyText,
            TMP_Text pickupPromptTitleText,
            TMP_Text pickupPromptSubText,
            UnityEngine.UI.Image pickupPromptLaserDot,
            TMP_Text pickupPromptLaserTagText,
            CanvasGroup combatToastGroup,
            UnityEngine.UI.Image combatToastBg,
            UnityEngine.UI.Image combatToastAccent,
            TMP_Text combatToastText)
        {
            if (threeSlotChips != null && threeSlotChips.Length > 0)
            {
                _weaponSlotChips = threeSlotChips;
            }
            _tacStancePillGroup = tacStancePillGroup;
            _tacStancePillText = tacStancePillText;
            _tacStancePillPip = tacStancePillPip;
            _pickupPromptGroup = pickupPromptGroup;
            _pickupPromptBg = pickupPromptBg;
            _pickupPromptAccent = pickupPromptAccent;
            _pickupPromptKeyText = pickupPromptKeyText;
            _pickupPromptTitleText = pickupPromptTitleText;
            _pickupPromptSubText = pickupPromptSubText;
            _pickupPromptLaserDot = pickupPromptLaserDot;
            _pickupPromptLaserTagText = pickupPromptLaserTagText;
            _combatToastGroup = combatToastGroup;
            _combatToastBg = combatToastBg;
            _combatToastAccent = combatToastAccent;
            _combatToastText = combatToastText;
        }

        public void AppendLocalizedBindings(IList<LocalizedTextBinding> extraBindings)
        {
            if (extraBindings == null || extraBindings.Count == 0) return;
            var merged = new List<LocalizedTextBinding>((_localizedTexts?.Length ?? 0) + extraBindings.Count);
            if (_localizedTexts != null)
            {
                for (int i = 0; i < _localizedTexts.Length; i++)
                {
                    if (_localizedTexts[i].Target != null)
                    {
                        merged.Add(_localizedTexts[i]);
                    }
                }
            }
            for (int i = 0; i < extraBindings.Count; i++)
            {
                LocalizedTextBinding b = extraBindings[i];
                if (b.Target == null) continue;
                bool exists = false;
                for (int j = 0; j < merged.Count; j++)
                {
                    if (ReferenceEquals(merged[j].Target, b.Target))
                    {
                        merged[j] = b;
                        exists = true;
                        break;
                    }
                }
                if (!exists) merged.Add(b);
            }
            _localizedTexts = merged.ToArray();
        }

        private void Awake()
        {
            Instance = this;
            EnsureKineticFeedbackElements();
            EnsureScopeOverlayElements();
            EnsurePhase10HudElements();
            EnsurePhase19HudElements();
            EnsureDeathOverlayElements();
            EnsureWorldDamagePopup();
            ApplyMinimalistHudStyling();
            EnsureV13HudElements();
            EnsureV30HudElements();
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
            TacOpsEvents.OnEnemyArmorBroken += HandleEnemyArmorBroken;
            TacOpsEvents.OnWaveStatusChanged += HandleWaveStatusChanged;
            TacOpsEvents.OnMatchStatsUpdated += HandleMatchStatsUpdated;
            TacOpsEvents.OnHostileShotFired += HandleHostileShotFired;
            TacOpsEvents.OnRadarBlipsUpdated += HandleRadarBlipsUpdated;
            TacOpsEvents.OnNotificationBanner += HandleNotificationBanner;
            TacOpsEvents.OnResupplyCompleted += HandleResupplyCompleted;
            TacOpsEvents.OnFfaHudChanged += HandleFfaHudChanged;
            TacOpsEvents.OnArmorChanged += HandleArmorChanged;
            TacOpsEvents.OnArmoryOpenChanged += HandleArmoryOpenChanged;
            TacOpsEvents.OnWeaponPickupPromptChanged += HandleWeaponPickupPromptChanged;
            TacOpsEvents.OnCombatToast += HandleCombatToast;
            TacOpsEvents.OnKillhouseClearHudChanged += HandleKillhouseClearHudChanged;
            TacOpsEvents.OnModeSplitTriggered += HandleModeSplitTriggered;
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
            TacOpsEvents.OnEnemyArmorBroken -= HandleEnemyArmorBroken;
            TacOpsEvents.OnWaveStatusChanged -= HandleWaveStatusChanged;
            TacOpsEvents.OnMatchStatsUpdated -= HandleMatchStatsUpdated;
            TacOpsEvents.OnHostileShotFired -= HandleHostileShotFired;
            TacOpsEvents.OnRadarBlipsUpdated -= HandleRadarBlipsUpdated;
            TacOpsEvents.OnNotificationBanner -= HandleNotificationBanner;
            TacOpsEvents.OnResupplyCompleted -= HandleResupplyCompleted;
            TacOpsEvents.OnFfaHudChanged -= HandleFfaHudChanged;
            TacOpsEvents.OnArmorChanged -= HandleArmorChanged;
            TacOpsEvents.OnArmoryOpenChanged -= HandleArmoryOpenChanged;
            TacOpsEvents.OnWeaponPickupPromptChanged -= HandleWeaponPickupPromptChanged;
            TacOpsEvents.OnCombatToast -= HandleCombatToast;
            TacOpsEvents.OnKillhouseClearHudChanged -= HandleKillhouseClearHudChanged;
            TacOpsEvents.OnModeSplitTriggered -= HandleModeSplitTriggered;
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
            ResolveShellController();
            StyleFieldHud();
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                _currentGameState = loop.CurrentState;
                ApplyCrosshairSettingsFromData(loop.CurrentSettings);
                _reticleColorOption = loop.ActiveLoadout.ReticleColor;
                HandleWaveStatusChanged(loop.CurrentWave);
                HandleMatchStatsUpdated(loop.CurrentStats);
            }
            else
            {
                _currentGameState = GameState.Title;
                ApplyCrosshairSettingsFromData(UserSettingsData.Default);
            }

            ResolveActiveMinimapFloorplan();
            ApplyLocalizedTexts();
            ApplyReticleTint();
            ApplyCustomCrosshairGeometry();
            RefreshHealthDisplay();
            RefreshWeaponDisplay();
            RefreshWaveDisplay();
            SetScoreDisplay(_lastKnownScore, force: true);

            _hudAlpha = _currentGameState == GameState.Playing ? 1f : 0f;
            if (_currentGameState == GameState.Playing)
            {
                ResetMinimalistIntroTimers();
            }
            if (_hudRootGroup != null)
            {
                _hudRootGroup.alpha = _isArmoryOpen || (_cachedShellController && _cachedShellController.HasModal) ? 0f : _hudAlpha;
                _hudRootGroup.blocksRaycasts = false;
                _hudRootGroup.interactable = false;
            }
            ScaleCornerDisplays();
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
                LaserEnabled = false,
                HasLaserInstalled = false,
                IsTacStanceActive = false,
                TacStanceBlend = 0f,
                ActiveLoadoutSlot = LoadoutSlotRules.PistolIndex,
                SlotPistol = new LoadoutSlotHudEntry
                {
                    Occupied = true,
                    WeaponId = WeaponId.M1911,
                    AmmoInMag = 12,
                    ReserveAmmo = 60,
                    HasLaserInstalled = false,
                    IsActive = true
                }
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
            if (_tacStancePillText != null)
            {
                _tacStancePillText.text = TacOpsLoc.Get(LocKey.TacStanceBadge);
            }
            _pickupTextDirty = true;
            RefreshPickupPromptContents();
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
            _hitmarkerShowArmorShield = false;
            _armorShieldTimer = 0f;
            _killPulseTimer = 0f;
            _headshotPopTimer = 0f;
            ClearElimination();
            _crosshairFireKickPx = 0f;
            _damageVignetteSpike = 0f;
            _bannerTimer = 0f;
            _interactAlpha = 0f;
            _physicsPromptVisible = false;
            _physicsPromptText = string.Empty;
            _smoothedTacStanceBlend = 0f;
            _lastAppliedTacTintBlend = -1f;
            _tacStancePillAlpha = 0f;
            if (_tacStancePillGroup != null) _tacStancePillGroup.alpha = 0f;
            _pickupSnapshot = default;
            _pickupPromptAlpha = 0f;
            _pickupTextDirty = false;
            if (_pickupPromptGroup != null) _pickupPromptGroup.alpha = 0f;
            _combatToastTimer = 0f;
            _combatToastAlpha = 0f;
            if (_combatToastGroup != null) _combatToastGroup.alpha = 0f;
            _hostilePings.Clear();

            if (_killPulseVignetteImage != null)
            {
                Color c = _killPulseVignetteImage.color;
                c.a = 0f;
                _killPulseVignetteImage.color = c;
            }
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
            if (_laserPillBg != null)
            {
                Vector2 lp = _laserPillBg.rectTransform.anchoredPosition;
                lp.x = -80f;
                _laserPillBg.rectTransform.anchoredPosition = lp;
            }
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
            ClearSniperScopeImmediate();
            _isArmoryOpen = false;
            _displayInvulnRemaining = 0f;
            _displayRespawnRemaining = 0f;
        }

        // --- Event Handlers ---

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next != GameState.Playing)
            {
                ClearSniperScopeImmediate();
                HideScoreboardImmediate();
                ForceSnapHideDeathOverlay();
                HideAllArmoryWaypoints();
            }
            if (next == GameState.Playing && (previous == GameState.Title || previous == GameState.Loadout || previous == GameState.Victory || previous == GameState.Defeat))
            {
                _lastAnnouncedWave = 0;
                _lifeEliminations = 0;
                ClearElimination();
                _killPulseTimer = 0f;
                _armorShieldTimer = 0f;
                _hitmarkerShowArmorShield = false;
                _lastClearBonusSeconds = 0f;
                _lastClearPenaltySeconds = 0f;
                _clearDeltaPopupTimer = 0f;
                _clearSplitTimer = 0f;
                if (!TacOpsMatchSettings.IsKillhouseClearMode)
                {
                    _hasKillhouseClearState = false;
                    _killhouseClearState = default;
                    if (_killhouseClearRoot != null) _killhouseClearRoot.SetActive(false);
                }
                if (_killPulseVignetteImage != null)
                {
                    Color vc = _killPulseVignetteImage.color;
                    vc.a = 0f;
                    _killPulseVignetteImage.color = vc;
                }
                ForceSnapHideDeathOverlay();
                ClearTransientIndicators();
                ResetMinimalistIntroTimers();
                RefreshFfaTopBar(force: true);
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
            if (_tacStancePillText != null)
            {
                _tacStancePillText.text = TacOpsLoc.Get(LocKey.TacStanceBadge);
            }
            _pickupTextDirty = true;
            RefreshPickupPromptContents();
            RefreshWaveDisplay();
            RefreshFfaTopBar(force: true);
            RefreshKillhouseClearDisplay(force: true);
            SetScoreDisplay(_lastKnownScore, force: true);
            RefreshDeathTypography();
            _scoreboardForceRefresh = true;
            if (_scoreboardRoot != null && _scoreboardRoot.activeSelf)
            {
                RefreshScoreboardContents(force: true);
            }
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
            ApplyCrosshairSettingsFromData(settings);
            ApplyReticleTint();
            ApplyCustomCrosshairGeometry();
            ApplyCrosshairAdsVisibility(ResolveEffectiveAdsBlend());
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
            int stripHash = ComputeLoadoutStripHash(state);
            if ((_hasLastSlotWeapon && state.WeaponId != _lastSlotWeaponId)
                || (_hasLastSlotStripHash && stripHash != _lastSlotStripHash))
            {
                _slotStripVisibleTimer = WeaponSlotStripHoldSeconds;
            }
            _lastSlotWeaponId = state.WeaponId;
            _hasLastSlotWeapon = true;
            _lastSlotStripHash = stripHash;
            _hasLastSlotStripHash = true;

            _weaponState = state;
            _hasWeaponState = true;
            RefreshWeaponDisplay();
            RefreshWeaponSlotStrip();
            RefreshHealthDisplay();
            ApplyCrosshairAdsVisibility(ResolveEffectiveAdsBlend());
        }

        private static int ComputeLoadoutStripHash(in WeaponHudState s)
        {
            unchecked
            {
                int h = s.ActiveLoadoutSlot * 31 + (s.HasLaserInstalled ? 1 : 0);
                h = h * 31 + PackSlotHash(s.SlotPrimary);
                h = h * 31 + PackSlotHash(s.SlotSecondary);
                h = h * 31 + PackSlotHash(s.SlotPistol);
                return h;
            }
        }

        private static int PackSlotHash(in LoadoutSlotHudEntry e)
        {
            return (e.Occupied ? 1 : 0)
                | ((int)e.WeaponId << 1)
                | (e.HasLaserInstalled ? (1 << 8) : 0)
                | (e.IsActive ? (1 << 9) : 0);
        }

        private void HandleWeaponPickupPromptChanged(WeaponPickupPromptSnapshot snapshot)
        {
            if (_pickupSnapshot.EqualsSnapshot(snapshot))
            {
                return;
            }
            _pickupSnapshot = snapshot;
            _pickupTextDirty = true;
            if (snapshot.Visible)
            {
                RefreshPickupPromptContents();
            }
        }

        private void HandleCombatToast(string message, float durationSeconds)
        {
            if (string.IsNullOrEmpty(message))
            {
                _combatToastTimer = 0f;
                return;
            }
            float dur = durationSeconds > 0.15f ? durationSeconds : CombatToastDefaultDuration;
            _combatToastDuration = dur;
            _combatToastTimer = dur;
            _combatToastIsPositive = message.IndexOf("\u5DF2\u52A0\u88C5", StringComparison.Ordinal) >= 0
                || (message.IndexOf("INSTALLED", StringComparison.OrdinalIgnoreCase) >= 0
                    && message.IndexOf("ALREADY", StringComparison.OrdinalIgnoreCase) < 0
                    && message.IndexOf("NO LASER", StringComparison.OrdinalIgnoreCase) < 0);
            if (_combatToastText != null)
            {
                _combatToastText.text = message;
                _combatToastText.color = _combatToastIsPositive
                    ? new Color(0.42f, 0.96f, 0.72f, 0.98f)
                    : new Color(0.99f, 0.91f, 0.72f, 0.98f);
            }
            if (_combatToastAccent != null)
            {
                _combatToastAccent.color = _combatToastIsPositive
                    ? new Color(0.18f, 0.88f, 0.62f, 0.86f)
                    : new Color(TacOpsPalette.AccentAmber.r, TacOpsPalette.AccentAmber.g, TacOpsPalette.AccentAmber.b, 0.82f);
            }
        }

        private void HandleFfaHudChanged(FfaHudSnapshot snapshot)
        {
            _ffaState = snapshot;
            _hasFfaState = true;
            _isArmoryOpen = snapshot.IsArmoryOpen;
            _displayRespawnRemaining = snapshot.IsRespawning ? Mathf.Max(0f, snapshot.RespawnRemaining) : 0f;

            int ownedMask = ComputeOwnedWeaponBitmask(snapshot);
            if (_hasLastOwnedMask && ownedMask != _lastOwnedWeaponMask)
            {
                _slotStripVisibleTimer = WeaponSlotStripHoldSeconds;
            }
            _lastOwnedWeaponMask = ownedMask;
            _hasLastOwnedMask = true;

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
            _lifeEliminations = 0;
            ClearElimination();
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
            ClearSniperScopeImmediate();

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

        private void ForceSnapHideDeathOverlay()
        {
            _isDeathOverlayActive = false;
            _displayRespawnRemaining = 0f;
            _deathOverlayElapsed = 0f;
            _deathBloodAlpha = 0f;
            if (_deathBloodVignetteImage != null)
            {
                _deathBloodVignetteImage.color = new Color(1f, 1f, 1f, 0f);
            }
            if (_respawnOverlayGroup != null)
            {
                _respawnOverlayGroup.alpha = 0f;
            }
            _hudDimAlpha = 1f;
            if (_bottomLeftHudGroup != null) _bottomLeftHudGroup.alpha = 1f;
            if (_bottomRightHudGroup != null) _bottomRightHudGroup.alpha = 1f;
        }

        private void EndDeathOverlay()
        {
            ForceSnapHideDeathOverlay();
            _slotStripVisibleTimer = Mathf.Max(_slotStripVisibleTimer, 2.0f);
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
            bool wasOpen = _isArmoryOpen;
            _isArmoryOpen = isOpen;
            if (isOpen)
            {
                ClearSniperScopeImmediate();
                HideScoreboardImmediate();
            }
            else if (wasOpen)
            {
                _slotStripVisibleTimer = Mathf.Max(_slotStripVisibleTimer, 2.0f);
            }
            ApplyCrosshairAdsVisibility(ResolveEffectiveAdsBlend());
        }

        private void HandleWeaponFired(WeaponId weapon, Vector3 muzzlePos, Vector3 direction)
        {
            if (_currentGameState != GameState.Playing) return;
            if (ResolveEffectiveAdsBlend() >= 0.20f) return;

            float kick;
            switch (weapon)
            {
                case WeaponId.Chigurh:
                case WeaponId.M870:  kick = 13.5f; break;
                case WeaponId.Oryx:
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
            bool isBotVsBot = entry.ScoreAwarded <= 0;
            if (isBotVsBot)
            {
                string killer = TacOpsLoc.LocalizeEnemyName(entry.KillerName);
                string botVictim = TacOpsLoc.LocalizeEnemyName(entry.VictimName);
                string botLabel = entry.IsHeadshot
                    ? TacOpsLoc.Format(LocKey.KillBotVsBotHeadshotFormat, killer, botVictim)
                    : TacOpsLoc.Format(LocKey.KillBotVsBotFormat, killer, botVictim);
                PushKillFeedEntry(botLabel, string.Empty, entry.IsHeadshot, EncoreUI.RGB(0xA4B1BB, .8f));
                return;
            }

            // Score components arrive before the death event. Only this event has the final
            // total, target and kill type. A grenade can confirm multiple victims in one frame.
            string victim = TacOpsLoc.LocalizeEnemyName(entry.VictimName);
            _lifeEliminations++;
            string actor = _lifeEliminations >= 3
                ? TacOpsLoc.Format(LocKey.ScoreStreakFormat, _lifeEliminations)
                : EncoreUI.L("你", "YOU");
            string label = $"{actor}   /   {victim}";
            PushKillFeedEntry(label, string.Empty, entry.IsHeadshot, entry.IsHeadshot ? PrecisionTint : EncoreUI.Gold);
            ConfirmElimination(entry.IsHeadshot);
        }

        private void HandleEnemyArmorBroken(EnemyArmorBreakEvent evt)
        {
            if (!evt.FromPlayer || evt.IsKill)
            {
                return;
            }

            if (_lastArmorFeedbackFrame == Time.frameCount)
            {
                return;
            }
            _lastArmorFeedbackFrame = Time.frameCount;

            TriggerArmorShieldIndicator(isBroken: true);
            TriggerKillPulseVignette(HitColorArmor, 0.20f, 0.11f);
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
                if (_hudRootGroup != null) _hudRootGroup.alpha = _isArmoryOpen || (_cachedShellController && _cachedShellController.HasModal) ? 0f : _hudAlpha;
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
        /// Receives live optical sniper scope telemetry from TacOpsWeaponController (SR-7 4x/8x PiP ADS).
        /// </summary>
        public void SetSniperScopeState(
            bool active,
            float alpha,
            float rawAdsProgress,
            bool isEntering,
            float zoomFactor,
            float breathStamina,
            bool isHoldingBreath,
            bool isBreathExhausted,
            Vector2 lookDelta,
            float moveX,
            Vector2 swayDeg)
        {
            _scopeExternalDriven = true;
            _scopeExternalFrame = Time.frameCount;
            _scopeTargetActive = active;
            _scopeTargetAlpha = Mathf.Clamp01(alpha);
            _scopeZoomFactor = zoomFactor > 1.05f ? zoomFactor : 4.0f;
        }

        /// <summary>
        /// Backwards-compatible recoil hook; physical eye-relief scope shadow kick is driven directly in
        /// ProceduralWeaponRig on the 3D PiP scope lens shader.
        /// </summary>
        public void TriggerScopeRecoilPulse()
        {
        }

        /// <summary>
        /// Immediately hides the PiP sniper scope telemetry strip.
        /// </summary>
        public void ClearSniperScopeImmediate()
        {
            _scopeExternalDriven = false;
            _scopeExternalFrame = -10;
            _scopeTargetActive = false;
            _scopeTargetAlpha = 0f;
            _scopeOverlayAlpha = 0f;
            UpdateTopCompassScopeDim(0f);

            if (_scopeOverlayGroup != null)
            {
                _scopeOverlayGroup.alpha = 0f;
                if (_scopeOverlayGroup.gameObject.activeSelf)
                {
                    _scopeOverlayGroup.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// Triggers the spring-animated multi-state kinetic hitmarker:
        /// - Body hit: crisp white diagonal X (1.42x -> 1.0x spring pop + micro spray jitter)
        /// - Armor hit: steel-cyan X + mini shield icon
        /// - Armor Break: flaring cyan-white X + cracked-shield icon + lower-center 破甲 +35 banner
        /// - Headshot: bold double-chevron golden-orange X (1.65x -> 1.05x)
        /// - Kill confirm: thick vivid crimson double-X cross (0.38s fade) + edge pulse vignette + lower-center kill/multi-kill banner.
        /// Operates 100% independently of the hipfire crosshair group so hitmarkers flash crisply during ADS.
        /// </summary>
        public void ShowHitmarker(
            bool isHeadshot,
            bool isArmorHit,
            bool isKill,
            int scoreAwarded = 0,
            bool isArmorBreak = false,
            bool isHelmetBreak = false,
            string targetName = null,
            int multiKillCount = 0)
        {
            EnsureKineticFeedbackElements();

            int priority = isKill ? 5 : (isArmorBreak ? 4 : (isHeadshot ? 3 : (isArmorHit ? 2 : 1)));
            if (_lastHitmarkerPriorityFrame == Time.frameCount && priority < _lastHitmarkerPriority)
            {
                return;
            }

            bool rapidSpray = (Time.unscaledTime - _lastHitUnscaledTime) < 0.24f;
            _lastHitUnscaledTime = Time.unscaledTime;
            _lastDirectHitmarkerFrame = Time.frameCount;
            _lastHitmarkerPriorityFrame = Time.frameCount;
            _lastHitmarkerPriority = priority;

            _hitmarkerElapsed = 0f;
            _hitmarkerShowOuter = false;
            _hitmarkerIsKillStyle = false;
            _hitmarkerJitterPx = rapidSpray
                ? new Vector2(UnityEngine.Random.Range(-1.5f, 1.5f), UnityEngine.Random.Range(-1.5f, 1.5f))
                : Vector2.zero;

            if (isKill)
            {
                _hitmarkerIsKillStyle = true;
                _hitmarkerColor = isHeadshot ? PrecisionTint : HitColorKill;
                _hitmarkerDuration = .26f;
                _hitmarkerScale = 1.32f;
                _hitmarkerScaleVel = 0f;
                _hitmarkerTargetScale = .92f;
                _hitmarkerAngleDeg = 0;
                _hitmarkerJitterPx = Vector2.zero;
                _headshotPopTimer = 0;

                // A fatal shot supersedes the last contact, including a still-visible cracked shield.
                _lastArmorFeedbackFrame = Time.frameCount;
                _hitmarkerShowArmorShield = false;
                _armorShieldTimer = 0f;
                _killPulseTimer = 0f;
            }
            else if (isHeadshot)
            {
                _hitmarkerColor = HitColorHeadshot;
                _hitmarkerDuration = 0.24f;
                _hitmarkerScale = 1.65f;
                _hitmarkerScaleVel = 4.2f;
                _hitmarkerTargetScale = 1.05f;
                _hitmarkerAngleDeg = UnityEngine.Random.Range(-2.4f, 2.4f);
                _hitmarkerShowOuter = true;
                _hitmarkerOuterColor = isArmorBreak ? HitColorArmorBreak : HitColorHeadshotOuter;
                _hitmarkerOuterScale = isArmorBreak ? 2.15f : 1.92f;
                _hitmarkerOuterScaleVel = 6.2f;
                _hitmarkerOuterTargetScale = 1.18f;

                if (isArmorBreak || isHelmetBreak)
                {
                    _lastArmorFeedbackFrame = Time.frameCount;
                    TriggerArmorShieldIndicator(isBroken: true);
                    TriggerKillPulseVignette(HitColorArmor, 0.22f, 0.11f);
                }
                else if (isArmorHit)
                {
                    TriggerArmorShieldIndicator(isBroken: false);
                }
            }
            else if (isArmorBreak)
            {
                _hitmarkerColor = HitColorArmorBreak;
                _hitmarkerDuration = 0.28f;
                _hitmarkerScale = 1.72f;
                _hitmarkerScaleVel = 4.8f;
                _hitmarkerTargetScale = 1.08f;
                _hitmarkerAngleDeg = UnityEngine.Random.Range(-2.8f, 2.8f);
                _hitmarkerShowOuter = true;
                _hitmarkerOuterColor = HitColorArmor;
                _hitmarkerOuterScale = 2.18f;
                _hitmarkerOuterScaleVel = 7.4f;
                _hitmarkerOuterTargetScale = 1.26f;

                _lastArmorFeedbackFrame = Time.frameCount;
                TriggerArmorShieldIndicator(isBroken: true);
                TriggerKillPulseVignette(HitColorArmor, 0.22f, 0.11f);
            }
            else if (isArmorHit)
            {
                _hitmarkerColor = HitColorArmor;
                _hitmarkerDuration = 0.18f;
                _hitmarkerScale = 1.48f;
                _hitmarkerScaleVel = 2.6f;
                _hitmarkerTargetScale = 1.02f;
                _hitmarkerAngleDeg = UnityEngine.Random.Range(-1.9f, 1.9f);
                TriggerArmorShieldIndicator(isBroken: false);
            }
            else
            {
                _hitmarkerColor = HitColorBody;
                _hitmarkerDuration = 0.15f;
                _hitmarkerScale = 1.42f;
                _hitmarkerScaleVel = 2.2f;
                _hitmarkerTargetScale = 1.00f;
                _hitmarkerAngleDeg = rapidSpray ? UnityEngine.Random.Range(-1.8f, 1.8f) : 0f;
            }

            if (_hitmarkerImage != null)
            {
                _hitmarkerImage.sprite = _hitmarkerIsKillStyle
                    ? GetOrCreateThickXSprite()
                    : (_defaultHitmarkerSprite != null ? _defaultHitmarkerSprite : GetOrCreateThickXSprite());
            }
            if (_hitmarkerOuterImage != null)
            {
                _hitmarkerOuterImage.sprite = (_hitmarkerIsKillStyle || isHeadshot || isArmorBreak)
                    ? GetOrCreateThickXSprite()
                    : _defaultHitmarkerSprite;
            }

            _hitmarkerTimer = _hitmarkerDuration;

            if (_hitmarkerRect != null && !_hitmarkerRect.gameObject.activeSelf)
            {
                _hitmarkerRect.gameObject.SetActive(true);
            }

            if (isHeadshot && !isKill)
            {
                _headshotPopDuration = .34f;
                _headshotPopTimer = _headshotPopDuration;
                _headshotPopColor = HitColorHeadshot;
            }
        }

        private void TriggerArmorShieldIndicator(bool isBroken)
        {
            EnsureKineticFeedbackElements();
            _hitmarkerShowArmorShield = true;
            _armorShieldIsBroken = isBroken;
            _armorShieldDuration = isBroken ? 0.42f : 0.22f;
            _armorShieldTimer = _armorShieldDuration;
            _armorShieldScale = isBroken ? 1.72f : 1.32f;
            _armorShieldScaleVel = isBroken ? 5.2f : 2.2f;

            if (_hitmarkerArmorTickImage != null)
            {
                _hitmarkerArmorTickImage.sprite = isBroken
                    ? GetOrCreateCrackedShieldSprite()
                    : GetOrCreateArmorShieldSprite();
            }
            if (_hitmarkerArmorTickRect != null)
            {
                _hitmarkerArmorTickRect.sizeDelta = isBroken ? new Vector2(28f, 28f) : new Vector2(20f, 20f);
                _hitmarkerArmorTickRect.localRotation = Quaternion.Euler(0f, 0f, isBroken ? UnityEngine.Random.Range(-6f, 6f) : 0f);
            }
        }

        private void TriggerKillPulseVignette(Color color, float peakAlpha, float durationSeconds)
        {
            EnsureKineticFeedbackElements();
            _killPulseColor = color;
            _killPulsePeakAlpha = Mathf.Clamp(peakAlpha, 0.05f, 0.48f);
            _killPulseDuration = Mathf.Clamp(durationSeconds, 0.08f, 0.28f);
            _killPulseTimer = _killPulseDuration;
        }

        public void TriggerHitmarker(bool isHeadshot, bool isKill)
        {
            ShowHitmarker(isHeadshot, false, isKill, isKill ? (isHeadshot ? 150 : 100) : 0);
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
            _defaultHitmarkerSprite = hitmarkerSprite;

            // 0. Subtle 130ms screen-edge Kill / Headshot / Armor-Break pulse vignette (independent of low-HP vignette!)
            if (_killPulseVignetteImage == null)
            {
                Transform vigParent = _damageVignetteImage != null && _damageVignetteImage.transform.parent != null
                    ? _damageVignetteImage.transform.parent
                    : hudContainer;
                GameObject vigGo = new GameObject("KillPulseEdgeVignette", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                vigGo.transform.SetParent(vigParent, false);
                RectTransform vigRt = (RectTransform)vigGo.transform;
                vigRt.anchorMin = Vector2.zero;
                vigRt.anchorMax = Vector2.one;
                vigRt.offsetMin = Vector2.zero;
                vigRt.offsetMax = Vector2.zero;
                vigRt.SetAsFirstSibling();

                _killPulseVignetteImage = vigGo.GetComponent<UnityEngine.UI.Image>();
                _killPulseVignetteImage.sprite = GetOrCreateKillPulseVignetteSprite();
                _killPulseVignetteImage.color = new Color(1f, 0.2f, 0.2f, 0f);
                _killPulseVignetteImage.raycastTarget = false;
                TacOpsLayers.SetLayerRecursively(vigGo, TacOpsLayers.UI);
            }

            // 1. Outer Double-X overlay (expanded bold chevron ticks for Headshots, Armor Break & Kill Confirm)
            if (_hitmarkerOuterRect == null)
            {
                GameObject outerGo = new GameObject("HitmarkerOuterDoubleX", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                outerGo.transform.SetParent(hudContainer, false);
                _hitmarkerOuterRect = (RectTransform)outerGo.transform;
                _hitmarkerOuterRect.anchorMin = new Vector2(0.5f, 0.5f);
                _hitmarkerOuterRect.anchorMax = new Vector2(0.5f, 0.5f);
                _hitmarkerOuterRect.pivot = new Vector2(0.5f, 0.5f);
                _hitmarkerOuterRect.anchoredPosition = Vector2.zero;
                _hitmarkerOuterRect.sizeDelta = new Vector2(68f, 68f);

                _hitmarkerOuterImage = outerGo.GetComponent<UnityEngine.UI.Image>();
                _hitmarkerOuterImage.sprite = GetOrCreateThickXSprite();
                _hitmarkerOuterImage.color = new Color(1f, 1f, 1f, 0f);
                _hitmarkerOuterImage.raycastTarget = false;

                UnityEngine.UI.Outline outerOutline = outerGo.AddComponent<UnityEngine.UI.Outline>();
                outerOutline.effectColor = new Color(0.032f, 0.048f, 0.075f, 0.90f);
                outerOutline.effectDistance = new Vector2(1.6f, -1.6f);
                outerOutline.useGraphicAlpha = true;

                TacOpsLayers.SetLayerRecursively(outerGo, TacOpsLayers.UI);
            }

            // 2. Crisp tactical Shield / Cracked-Shield icon indicator next to reticle (Armor hit / Armor Break)
            if (_hitmarkerArmorTickRect == null)
            {
                GameObject tickGo = new GameObject("HitmarkerArmorShieldIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                tickGo.transform.SetParent(hudContainer, false);
                _hitmarkerArmorTickRect = (RectTransform)tickGo.transform;
                _hitmarkerArmorTickRect.anchorMin = new Vector2(0.5f, 0.5f);
                _hitmarkerArmorTickRect.anchorMax = new Vector2(0.5f, 0.5f);
                _hitmarkerArmorTickRect.pivot = new Vector2(0.5f, 0.5f);
                _hitmarkerArmorTickRect.anchoredPosition = new Vector2(36f, -26f);
                _hitmarkerArmorTickRect.sizeDelta = new Vector2(20f, 20f);

                _hitmarkerArmorTickImage = tickGo.GetComponent<UnityEngine.UI.Image>();
                _hitmarkerArmorTickImage.sprite = GetOrCreateArmorShieldSprite();
                _hitmarkerArmorTickImage.preserveAspect = true;
                _hitmarkerArmorTickImage.color = new Color(HitColorArmor.r, HitColorArmor.g, HitColorArmor.b, 0f);
                _hitmarkerArmorTickImage.raycastTarget = false;

                UnityEngine.UI.Outline tickOutline = tickGo.AddComponent<UnityEngine.UI.Outline>();
                tickOutline.effectColor = new Color(0.030f, 0.046f, 0.072f, 0.92f);
                tickOutline.effectDistance = new Vector2(1.2f, -1.2f);
                tickOutline.useGraphicAlpha = true;

                TacOpsLayers.SetLayerRecursively(tickGo, TacOpsLayers.UI);
            }

            MountElimination(hudContainer);
        }

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.InverseLerp(edge0, edge1, x);
            return t * t * (3f - 2f * t);
        }

        private static Sprite GetOrCreateThickXSprite()
        {
            if (s_ProceduralThickXSprite != null) return s_ProceduralThickXSprite;
            const int size = 96;
            s_ProceduralThickXTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "UI_HitmarkerThickX_Procedural",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = ((y + 0.5f) / size) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = ((x + 0.5f) / size) * 2f - 1f;
                    float ax = Mathf.Abs(nx);
                    float ay = Mathf.Abs(ny);
                    // Distance along 45-degree diagonal tick and perpendicular thickness
                    float along = (ax + ay) * 0.70710678f;
                    float perp = Mathf.Abs(ax - ay) * 0.70710678f;
                    float halfThick = Mathf.Lerp(0.095f, 0.062f, Mathf.InverseLerp(0.28f, 0.90f, along));
                    float maskPerp = 1f - SmoothStep01(halfThick - 0.025f, halfThick + 0.025f, perp);
                    float maskInner = SmoothStep01(0.26f, 0.31f, along);
                    float maskOuter = 1f - SmoothStep01(0.86f, 0.92f, along);
                    float alpha = Mathf.Clamp01(maskPerp * maskInner * maskOuter);
                    px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            s_ProceduralThickXTex.SetPixels(px);
            s_ProceduralThickXTex.Apply(false, true);
            s_ProceduralThickXSprite = Sprite.Create(s_ProceduralThickXTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            s_ProceduralThickXSprite.name = "UI_HitmarkerThickX_Sprite";
            return s_ProceduralThickXSprite;
        }

        private static Sprite GetOrCreateArmorShieldSprite()
        {
            if (s_ProceduralArmorShieldSprite != null) return s_ProceduralArmorShieldSprite;
            const int size = 64;
            s_ProceduralArmorShieldTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "UI_ArmorShield_Procedural",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = ((y + 0.5f) / size) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = ((x + 0.5f) / size) * 2f - 1f;
                    float sd = EvaluateShieldSdf(nx, ny);
                    float fill = (1f - SmoothStep01(-0.04f, 0.04f, sd)) * 0.42f;
                    float border = 1f - SmoothStep01(0.055f, 0.115f, Mathf.Abs(sd + 0.05f));
                    float alpha = Mathf.Clamp01(Mathf.Max(fill, border));
                    px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            s_ProceduralArmorShieldTex.SetPixels(px);
            s_ProceduralArmorShieldTex.Apply(false, true);
            s_ProceduralArmorShieldSprite = Sprite.Create(s_ProceduralArmorShieldTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            s_ProceduralArmorShieldSprite.name = "UI_ArmorShield_Sprite";
            return s_ProceduralArmorShieldSprite;
        }

        private static Sprite GetOrCreateCrackedShieldSprite()
        {
            if (s_ProceduralCrackedShieldSprite != null) return s_ProceduralCrackedShieldSprite;
            const int size = 64;
            s_ProceduralCrackedShieldTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "UI_CrackedShield_Procedural",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = ((y + 0.5f) / size) * 2f - 1f;
                // Jagged diagonal fracture line across shield center
                float crackX = Mathf.Sin(ny * 7.5f) * 0.14f + ny * 0.12f;
                for (int x = 0; x < size; x++)
                {
                    float nx = ((x + 0.5f) / size) * 2f - 1f;
                    float side = nx >= crackX ? 1f : -1f;
                    // Split two halves gently apart
                    float sx = nx - side * 0.10f;
                    float sy = ny - side * 0.04f;
                    float sd = EvaluateShieldSdf(sx, sy);
                    float distCrack = Mathf.Abs(nx - crackX);
                    float crackCut = SmoothStep01(0.055f, 0.115f, distCrack);
                    float fill = (1f - SmoothStep01(-0.04f, 0.04f, sd)) * 0.65f * crackCut;
                    float border = (1f - SmoothStep01(0.055f, 0.115f, Mathf.Abs(sd + 0.05f))) * crackCut;
                    float crackGlow = (1f - SmoothStep01(0.01f, 0.09f, distCrack)) * (1f - SmoothStep01(-0.15f, 0.15f, sd)) * 0.45f;
                    float alpha = Mathf.Clamp01(Mathf.Max(Mathf.Max(fill, border), crackGlow));
                    px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            s_ProceduralCrackedShieldTex.SetPixels(px);
            s_ProceduralCrackedShieldTex.Apply(false, true);
            s_ProceduralCrackedShieldSprite = Sprite.Create(s_ProceduralCrackedShieldTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            s_ProceduralCrackedShieldSprite.name = "UI_CrackedShield_Sprite";
            return s_ProceduralCrackedShieldSprite;
        }

        private static float EvaluateShieldSdf(float nx, float ny)
        {
            float ax = Mathf.Abs(nx);
            float topCap = ny - (0.76f - ax * 0.24f);
            float sideWidth = ny > -0.05f
                ? 0.68f
                : Mathf.Lerp(0.68f, 0.0f, Mathf.Pow(Mathf.InverseLerp(-0.05f, -0.84f, ny), 1.25f));
            float sideDist = ax - sideWidth;
            float botCap = -0.84f - ny;
            return Mathf.Max(topCap, Mathf.Max(sideDist, botCap));
        }

        private static Sprite GetOrCreateKillPulseVignetteSprite()
        {
            if (s_ProceduralKillPulseVigSprite != null) return s_ProceduralKillPulseVigSprite;
            const int size = 128;
            s_ProceduralKillPulseVigTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "UI_KillPulseVignette_Procedural",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = ((y + 0.5f) / size) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = ((x + 0.5f) / size) * 2f - 1f;
                    // Pure soft outer edge rim so center sightline & PiP scope stay 100% crystal clear
                    float r = Mathf.Sqrt(nx * nx * 0.88f + ny * ny * 1.04f);
                    float rim = SmoothStep01(0.66f, 1.18f, r);
                    px[y * size + x] = new Color(1f, 1f, 1f, rim * rim);
                }
            }
            s_ProceduralKillPulseVigTex.SetPixels(px);
            s_ProceduralKillPulseVigTex.Apply(false, true);
            s_ProceduralKillPulseVigSprite = Sprite.Create(s_ProceduralKillPulseVigTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            s_ProceduralKillPulseVigSprite.name = "UI_KillPulseVignette_Sprite";
            return s_ProceduralKillPulseVigSprite;
        }

        private static Sprite GetOrCreateCenterFadeGradientSprite()
        {
            if (s_HudGradCenterSprite != null && s_HudGradCenterTex != null) return s_HudGradCenterSprite;
            const int width = 128;
            const int height = 4;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "UI_HudGradCenter_Procedural",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[width * height];
            for (int x = 0; x < width; x++)
            {
                float u = (x + 0.5f) / width;
                float left = SmoothStep01(0.0f, 0.11f, u);
                float right = 1f - SmoothStep01(0.89f, 1.0f, u);
                Color c = new Color(1f, 1f, 1f, left * right);
                for (int y = 0; y < height; y++)
                {
                    px[y * width + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            s_HudGradCenterTex = tex;
            s_HudGradCenterSprite = Sprite.Create(tex, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
            s_HudGradCenterSprite.name = "UI_HudGradCenter_Sprite";
            return s_HudGradCenterSprite;
        }

        private static Sprite GetOrCreateLeftToRightGradientSprite()
        {
            if (s_HudGradLtrSprite != null && s_HudGradLtrTex != null) return s_HudGradLtrSprite;
            const int width = 128;
            const int height = 4;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "UI_HudGradLtr_Procedural",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[width * height];
            for (int x = 0; x < width; x++)
            {
                float u = (x + 0.5f) / width;
                float a = 1f - SmoothStep01(0.76f, 1.0f, u);
                Color c = new Color(1f, 1f, 1f, a);
                for (int y = 0; y < height; y++)
                {
                    px[y * width + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            s_HudGradLtrTex = tex;
            s_HudGradLtrSprite = Sprite.Create(tex, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
            s_HudGradLtrSprite.name = "UI_HudGradLtr_Sprite";
            return s_HudGradLtrSprite;
        }

        private static Sprite GetOrCreateRightToLeftGradientSprite()
        {
            if (s_HudGradRtlSprite != null && s_HudGradRtlTex != null) return s_HudGradRtlSprite;
            const int width = 128;
            const int height = 4;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "UI_HudGradRtl_Procedural",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[width * height];
            for (int x = 0; x < width; x++)
            {
                float u = (x + 0.5f) / width;
                float a = SmoothStep01(0.0f, 0.24f, u);
                Color c = new Color(1f, 1f, 1f, a);
                for (int y = 0; y < height; y++)
                {
                    px[y * width + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            s_HudGradRtlTex = tex;
            s_HudGradRtlSprite = Sprite.Create(tex, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
            s_HudGradRtlSprite.name = "UI_HudGradRtl_Sprite";
            return s_HudGradRtlSprite;
        }

        private static void AssignGradientSprite(UnityEngine.UI.Image img, Sprite gradSprite, Color tint)
        {
            if (img == null || gradSprite == null) return;
            img.sprite = gradSprite;
            img.type = UnityEngine.UI.Image.Type.Simple;
            img.color = tint;
        }

        private static CanvasGroup EnsureNonBlockingCanvasGroup(GameObject go)
        {
            if (go == null) return null;
            CanvasGroup cg = go.GetComponent<CanvasGroup>();
            if (cg == null)
            {
                cg = go.AddComponent<CanvasGroup>();
            }
            cg.blocksRaycasts = false;
            cg.interactable = false;
            return cg;
        }

        private static int ComputeOwnedWeaponBitmask(FfaHudSnapshot snapshot)
        {
            int mask = 1; // P45 always owned
            if (snapshot.IsWeaponOwned(WeaponId.HC50)) mask |= (1 << 1);
            if (snapshot.IsWeaponOwned(WeaponId.MP7))  mask |= (1 << 2);
            if (snapshot.IsWeaponOwned(WeaponId.M870)) mask |= (1 << 3);
            if (snapshot.IsWeaponOwned(WeaponId.M4A1)) mask |= (1 << 4);
            if (snapshot.IsWeaponOwned(WeaponId.KR76)) mask |= (1 << 5);
            if (snapshot.IsWeaponOwned(WeaponId.MG55)) mask |= (1 << 6);
            if (snapshot.IsWeaponOwned(WeaponId.SR7))  mask |= (1 << 7);
            return mask;
        }

        private void ResetMinimalistIntroTimers()
        {
            _slotStripVisibleTimer = 0f;
            _slotStripCurrentAlpha = 0f;
            if (_objectiveHintGroup != null) _objectiveHintGroup.alpha = 0f;
            if (_keyHintsGroup != null) _keyHintsGroup.alpha = 0f;
            if (_weaponSlotStripGroup != null) _weaponSlotStripGroup.alpha = 0f;
        }

        private void ApplyMinimalistHudStyling()
        {
            Sprite centerGrad = GetOrCreateCenterFadeGradientSprite();
            Sprite ltrGrad = GetOrCreateLeftToRightGradientSprite();
            Sprite rtlGrad = GetOrCreateRightToLeftGradientSprite();

            // 1. Top-center compass card & subtle hairline
            if (_compassStripTrack != null && _compassStripTrack.parent != null && _compassStripTrack.parent.parent != null)
            {
                Transform compassCardTf = _compassStripTrack.parent.parent;
                AssignGradientSprite(compassCardTf.GetComponent<UnityEngine.UI.Image>(), centerGrad, HudGlassCompassTint);
                Transform hairlineTf = compassCardTf.Find("CompassHairline");
                if (hairlineTf != null)
                {
                    AssignGradientSprite(hairlineTf.GetComponent<UnityEngine.UI.Image>(), centerGrad, new Color(0.84f, 0.91f, 0.98f, 0.16f));
                }
            }

            // 2. Auto-fading intro objective hint below bearing
            if (_objectiveSubText != null && _objectiveSubText.transform.parent != null)
            {
                Transform objPillTf = _objectiveSubText.transform.parent;
                AssignGradientSprite(objPillTf.GetComponent<UnityEngine.UI.Image>(), centerGrad, HudGlassFaintTint);
                _objectiveHintGroup = EnsureNonBlockingCanvasGroup(objPillTf.gameObject);
            }

            // 3. Wave strip badges (when in Wave mode)
            if (_waveRowContainer != null)
            {
                Transform wr = _waveRowContainer.transform;
                for (int i = 0; i < wr.childCount; i++)
                {
                    AssignGradientSprite(wr.GetChild(i).GetComponent<UnityEngine.UI.Image>(), centerGrad, HudGlassFaintTint);
                }
            }

            // 4. Quiet top-left FFA telemetry strip (widen gently for rank & match timer, keeping wide gap to compass)
            if (_ffaTopBarRoot != null)
            {
                AssignGradientSprite(_ffaTopBarRoot.GetComponent<UnityEngine.UI.Image>(), ltrGrad, HudGlassSoftTint);
                if (_ffaTopBarRoot.transform is RectTransform ffaRt && ffaRt.sizeDelta.x < 404f)
                {
                    ffaRt.sizeDelta = new Vector2(404f, ffaRt.sizeDelta.y);
                }
            }

            // 5. High-contrast Spawn Protection pill backdrop (100% legible over bright daylight clouds in CN & EN)
            if (_spawnInvulnGroup != null)
            {
                UnityEngine.UI.Image invBg = _spawnInvulnGroup.GetComponent<UnityEngine.UI.Image>();
                if (invBg != null)
                {
                    Sprite barSp = _assets != null ? _assets.BarTac : null;
                    invBg.sprite = barSp;
                    invBg.type = barSp != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                    invBg.color = new Color(0.020f, 0.045f, 0.080f, 0.90f);
                }
                _spawnInvulnRect = _spawnInvulnGroup.transform as RectTransform;
                if (_spawnInvulnRect != null)
                {
                    _spawnInvulnRect.sizeDelta = new Vector2(Mathf.Max(_spawnInvulnRect.sizeDelta.x, 316f), Mathf.Max(_spawnInvulnRect.sizeDelta.y, 34f));
                    if (_spawnInvulnRect.Find("TopCyanAccent") == null)
                    {
                        GameObject accGo = new GameObject("TopCyanAccent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                        accGo.transform.SetParent(_spawnInvulnRect, false);
                        RectTransform accRt = (RectTransform)accGo.transform;
                        accRt.anchorMin = new Vector2(0f, 1f);
                        accRt.anchorMax = new Vector2(1f, 1f);
                        accRt.pivot = new Vector2(0.5f, 1f);
                        accRt.anchoredPosition = Vector2.zero;
                        accRt.sizeDelta = new Vector2(0f, 2.5f);
                        UnityEngine.UI.Image accImg = accGo.GetComponent<UnityEngine.UI.Image>();
                        accImg.color = TacOpsPalette.FriendlyCyan;
                        accImg.raycastTarget = false;
                        TacOpsLayers.SetLayerRecursively(accGo, TacOpsLayers.UI);
                    }
                }
                if (_spawnInvulnText != null)
                {
                    _spawnInvulnText.fontSize = 16.5f;
                    _spawnInvulnText.fontSizeMin = 13.5f;
                    _spawnInvulnText.fontSizeMax = 17.0f;
                    _spawnInvulnText.fontStyle = FontStyles.Bold;
                    _spawnInvulnText.color = new Color(0.94f, 0.99f, 1.00f, 1f);
                    if (_spawnInvulnText.GetComponent<UnityEngine.UI.Outline>() == null)
                    {
                        UnityEngine.UI.Outline ol = _spawnInvulnText.gameObject.AddComponent<UnityEngine.UI.Outline>();
                        ol.effectColor = new Color(0.01f, 0.02f, 0.04f, 0.95f);
                        ol.effectDistance = new Vector2(1.2f, -1.2f);
                    }
                }
            }

            // 6. Wave notification banner backdrop
            if (_bannerRect != null)
            {
                if (!_hasBannerDefaultY)
                {
                    _bannerDefaultY = _bannerRect.anchoredPosition.y;
                    _hasBannerDefaultY = true;
                }
                Transform bannerBgTf = _bannerRect.Find("BannerBg");
                if (bannerBgTf != null)
                {
                    AssignGradientSprite(bannerBgTf.GetComponent<UnityEngine.UI.Image>(), centerGrad, new Color(0.035f, 0.052f, 0.078f, 0.64f));
                }
            }

            // 7. Sync radar blip/north radius dynamically to current radar ring size (164px -> ~66px radius)
            if (_radarSweepRect != null && _radarSweepRect.parent is RectTransform radarParentRt)
            {
                float radarW = radarParentRt.sizeDelta.x;
                if (radarW > 40f)
                {
                    _radarRadiusPixels = Mathf.Clamp(radarW * 0.402f, 52f, 80f);
                }
            }

            // 8. Bottom-left compact frameless vitals gradient
            if (_healthValueText != null && _healthValueText.transform.parent != null)
            {
                AssignGradientSprite(_healthValueText.transform.parent.GetComponent<UnityEngine.UI.Image>(), ltrGrad, HudGlassVitalsTint);
            }

            // 9. Bottom-right frameless weapon card, right accent hairline, slot strip & key hints auto-fade
            if (_weaponCardBg != null)
            {
                AssignGradientSprite(_weaponCardBg, rtlGrad, HudWeaponCardTint);
                Transform rightAccTf = _weaponCardBg.transform.Find("RightAccent");
                if (rightAccTf != null)
                {
                    _weaponCardRightAccent = rightAccTf.GetComponent<UnityEngine.UI.Image>();
                }
                Transform keyHintTf = _weaponCardBg.transform.Find("SlotKeyHints");
                if (keyHintTf != null)
                {
                    _keyHintsGroup = EnsureNonBlockingCanvasGroup(keyHintTf.gameObject);
                    if (keyHintTf is RectTransform khRt)
                    {
                        khRt.sizeDelta = new Vector2(Mathf.Max(khRt.sizeDelta.x, 700f), 26f);
                        khRt.anchoredPosition = new Vector2(-2f, -4f);
                        if (khRt.Find("KeyHintsBackdrop") == null)
                        {
                            GameObject bgGo = new GameObject("KeyHintsBackdrop", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                            bgGo.transform.SetParent(khRt, false);
                            bgGo.transform.SetAsFirstSibling();
                            RectTransform bgRt = (RectTransform)bgGo.transform;
                            bgRt.anchorMin = Vector2.zero;
                            bgRt.anchorMax = Vector2.one;
                            bgRt.offsetMin = new Vector2(-10f, -2f);
                            bgRt.offsetMax = new Vector2(6f, 2f);
                            UnityEngine.UI.Image bgImg = bgGo.GetComponent<UnityEngine.UI.Image>();
                            bgImg.sprite = _assets != null ? _assets.BarTac : null;
                            bgImg.type = bgImg.sprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                            bgImg.color = new Color(0.022f, 0.036f, 0.056f, 0.72f);
                            bgImg.raycastTarget = false;
                            TacOpsLayers.SetLayerRecursively(bgGo, TacOpsLayers.UI);
                        }
                    }
                    TMP_Text khTmp = keyHintTf.GetComponent<TMP_Text>();
                    if (khTmp != null)
                    {
                        khTmp.enableAutoSizing = true;
                        khTmp.fontSize = 14.5f;
                        khTmp.fontSizeMin = 13.0f;
                        khTmp.fontSizeMax = 15.0f;
                        khTmp.color = new Color(0.90f, 0.94f, 0.98f, 0.96f);
                    }
                }
                if (_weaponCardBg.transform.parent != null)
                {
                    Transform stripTf = _weaponCardBg.transform.parent.Find("WeaponSlotStrip3")
                        ?? _weaponCardBg.transform.parent.Find("WeaponSlotStrip8");
                    if (stripTf != null)
                    {
                        _weaponSlotStripGroup = EnsureNonBlockingCanvasGroup(stripTf.gameObject);
                    }
                }
            }

            // 9b. Phase 19 sleek 3-slot pills (left-to-right feather from crisp amber left tick) + Tac-Stance inline glow
            if (_weaponSlotChips != null && _weaponSlotChips.Length == LoadoutSlotRules.SlotCount)
            {
                for (int i = 0; i < _weaponSlotChips.Length; i++)
                {
                    WeaponSlotChip chip = _weaponSlotChips[i];
                    if (chip != null && chip.BgImage != null)
                    {
                        chip.BgImage.sprite = ltrGrad;
                        chip.BgImage.type = UnityEngine.UI.Image.Type.Simple;
                    }
                }
            }
            if (_tacStancePillGroup != null)
            {
                UnityEngine.UI.Image tsBg = _tacStancePillGroup.GetComponent<UnityEngine.UI.Image>();
                if (tsBg != null)
                {
                    AssignGradientSprite(tsBg, centerGrad, new Color(0.24f, 0.165f, 0.042f, 0.52f));
                }
            }

            // 9c. Phase 19 borderless soft-gradient Weapon Pickup Prompt & Combat Toast
            if (_pickupPromptBg != null)
            {
                AssignGradientSprite(_pickupPromptBg, centerGrad, new Color(0.032f, 0.048f, 0.072f, 0.74f));
            }
            if (_pickupPromptAccent != null)
            {
                _pickupPromptAccent.sprite = centerGrad;
                _pickupPromptAccent.type = UnityEngine.UI.Image.Type.Simple;
            }
            if (_combatToastBg != null)
            {
                AssignGradientSprite(_combatToastBg, centerGrad, new Color(0.035f, 0.052f, 0.078f, 0.70f));
            }
            if (_combatToastAccent != null)
            {
                _combatToastAccent.sprite = centerGrad;
                _combatToastAccent.type = UnityEngine.UI.Image.Type.Simple;
            }

            if (_reloadWarningBg != null)
            {
                AssignGradientSprite(_reloadWarningBg, rtlGrad, new Color(0.035f, 0.052f, 0.078f, 0.56f));
                _reloadWarningRect = _reloadWarningBg.rectTransform;
            }

            // 10. Top-right sleek killfeed gradient rows
            if (_killFeedSlots != null)
            {
                for (int i = 0; i < _killFeedSlots.Length; i++)
                {
                    KillFeedSlot slot = _killFeedSlots[i];
                    if (slot != null && slot.ContentRect != null)
                    {
                        AssignGradientSprite(slot.ContentRect.GetComponent<UnityEngine.UI.Image>(), rtlGrad, HudGlassKillFeedTint);
                    }
                }
            }

            // 11. Center-bottom translucent interaction prompt
            if (_interactPromptGroup != null)
            {
                Transform promptBgTf = _interactPromptGroup.transform.Find("PromptBg");
                if (promptBgTf != null)
                {
                    AssignGradientSprite(promptBgTf.GetComponent<UnityEngine.UI.Image>(), centerGrad, HudGlassVitalsTint);
                }
            }

            ResetMinimalistIntroTimers();
        }

        private bool IsKillhouseClearHudLayoutActive()
        {
            return (_killhouseClearRoot != null && _killhouseClearRoot.activeSelf)
                || (_hasKillhouseClearState && _killhouseClearState.IsActive)
                || TacOpsMatchSettings.IsKillhouseClearMode;
        }

        private float ComputeNotificationBannerTargetY()
        {
            if (!_hasBannerDefaultY && _bannerRect != null)
            {
                _bannerDefaultY = _bannerRect.anchoredPosition.y;
                _hasBannerDefaultY = true;
            }

            if (!IsKillhouseClearHudLayoutActive())
            {
                return _bannerDefaultY;
            }

            // Place cleanly below KillhouseClearHudRoot's counter strip (PillRooms bottom = -166)
            float targetY = -182f;
            if (_clearSplitGroup != null && _clearSplitGroup.alpha > 0.05f)
            {
                targetY = Mathf.Min(targetY, -210f);
            }
            if (_spawnInvulnGroup != null && _spawnInvulnGroup.alpha > 0.05f)
            {
                targetY = Mathf.Min(targetY, -222f);
            }
            return targetY;
        }

        private void SyncNotificationBannerPosition(float dt, bool snap)
        {
            if (_bannerRect == null) return;
            float targetY = ComputeNotificationBannerTargetY();
            Vector2 pos = _bannerRect.anchoredPosition;
            if (Mathf.Abs(pos.y - targetY) <= 0.1f) return;

            bool shouldSnap = snap
                || (_bannerGroup != null && _bannerGroup.alpha <= 0.01f)
                || Mathf.Abs(pos.y - targetY) > 40f;
            pos.y = shouldSnap ? targetY : Mathf.MoveTowards(pos.y, targetY, dt * 360f);
            _bannerRect.anchoredPosition = pos;
        }

        private void UpdateMinimalistAutoFades(float dt)
        {
            bool activeCombat = _currentGameState == GameState.Playing && !_isDeathOverlayActive;
            bool clearHudActive = IsKillhouseClearHudLayoutActive();

            if (_objectiveHintGroup)
                _objectiveHintGroup.alpha = !clearHudActive && !_hasFfaState && _waveState.IsIntermission ? 1f : 0f;

            if (_spawnInvulnGroup)
            {
                if (!_spawnInvulnRect) _spawnInvulnRect = (RectTransform)_spawnInvulnGroup.transform;
                _spawnInvulnRect.anchoredPosition = new Vector2(0, clearHudActive ? -119f : -72f);
            }

            // Show inventory only when it changes. Never compete with reload warnings.
            if (activeCombat && !_isArmoryOpen)
                _slotStripVisibleTimer = Mathf.Max(0f, _slotStripVisibleTimer - dt);
            bool stripAllowed = activeCombat && !_isArmoryOpen && !_weaponState.IsReloading
                && !_weaponState.LowAmmo && !_weaponState.EmptyAmmo && _scopeOverlayAlpha < .08f;
            float target = stripAllowed ? Mathf.Clamp01(_slotStripVisibleTimer / .35f) : 0f;
            _slotStripCurrentAlpha = Mathf.MoveTowards(_slotStripCurrentAlpha, target, dt * 9f);
            if (_weaponSlotStripGroup) _weaponSlotStripGroup.alpha = _slotStripCurrentAlpha;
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
                GameObject ffaGo = new GameObject("FfaTopTelemetryBar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                ffaGo.transform.SetParent(hudRoot, false);
                RectTransform ffaRt = (RectTransform)ffaGo.transform;
                ffaRt.anchorMin = new Vector2(0f, 1f);
                ffaRt.anchorMax = new Vector2(0f, 1f);
                ffaRt.pivot = new Vector2(0f, 1f);
                ffaRt.anchoredPosition = new Vector2(26f, -18f);
                ffaRt.sizeDelta = new Vector2(296f, 28f);

                UnityEngine.UI.Image ffaBg = ffaGo.GetComponent<UnityEngine.UI.Image>();
                ffaBg.sprite = null;
                ffaBg.type = UnityEngine.UI.Image.Type.Simple;
                ffaBg.color = HudGlassSoftTint;
                ffaBg.raycastTarget = false;

                GameObject ffaTxtGo = new GameObject("FfaTelemetryText", typeof(RectTransform), typeof(TextMeshProUGUI));
                ffaTxtGo.transform.SetParent(ffaGo.transform, false);
                RectTransform ftRt = (RectTransform)ffaTxtGo.transform;
                ftRt.anchorMin = Vector2.zero;
                ftRt.anchorMax = Vector2.one;
                ftRt.offsetMin = new Vector2(12f, 1f);
                ftRt.offsetMax = new Vector2(-12f, -1f);

                TextMeshProUGUI ft = ffaTxtGo.GetComponent<TextMeshProUGUI>();
                if (hudFont != null) ft.font = hudFont;
                ft.fontSize = 14.5f;
                ft.fontStyle = FontStyles.Bold;
                ft.alignment = TextAlignmentOptions.MidlineLeft;
                ft.characterSpacing = 0.7f;
                ft.color = TacOpsPalette.HudTextPrimary;
                ft.raycastTarget = false;
                ft.textWrappingMode = TextWrappingModes.NoWrap;
                ft.enableAutoSizing = true;
                ft.fontSizeMax = 14.5f;
                ft.fontSizeMin = 11f;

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

            // 6. Phase 19 replaces legacy 8-slot strip with minimalist 3-slot strip in EnsurePhase19HudElements().
        }

        private void EnsurePhase19HudElements()
        {
            if (_phase19ElementsBuilt)
            {
                return;
            }
            _phase19ElementsBuilt = true;

            Transform hudRoot = _hudRootGroup != null ? _hudRootGroup.transform : transform;
            RectTransform weaponCardRt = _weaponCardBg != null ? _weaponCardBg.rectTransform : null;
            RectTransform bottomRightRt = weaponCardRt != null ? weaponCardRt.parent as RectTransform : null;

            bool needsThreeSlotStrip = _weaponSlotChips == null || _weaponSlotChips.Length != LoadoutSlotRules.SlotCount;
            if (!needsThreeSlotStrip)
            {
                for (int i = 0; i < _weaponSlotChips.Length; i++)
                {
                    WeaponSlotChip c = _weaponSlotChips[i];
                    if (c == null || c.BgImage == null || c.LabelText == null)
                    {
                        needsThreeSlotStrip = true;
                        break;
                    }
                    if (c.LaserDotImage == null)
                    {
                        Transform dotTf = c.BgImage.transform.Find("LaserDot");
                        if (dotTf != null)
                        {
                            c.LaserDotImage = dotTf.GetComponent<UnityEngine.UI.Image>();
                        }
                    }
                }
            }

            // Hide any stale legacy 4-slot or 8-slot strip if present in an unpatched scene
            if (bottomRightRt != null)
            {
                Transform legacy4 = bottomRightRt.Find("WeaponSlotStrip");
                if (legacy4 != null) legacy4.gameObject.SetActive(false);
                Transform legacy8 = bottomRightRt.Find("WeaponSlotStrip8");
                if (legacy8 != null) legacy8.gameObject.SetActive(false);
            }

            bool needsAnyOverlay = _tacStancePillGroup == null || _pickupPromptGroup == null || _combatToastGroup == null;
            if (!needsThreeSlotStrip && !needsAnyOverlay)
            {
                return;
            }

            var extraBindings = new List<LocalizedTextBinding>(4);
            TacOpsUiAssembler.EnsurePhase19HudElements(
                needsAnyOverlay ? hudRoot : null,
                needsThreeSlotStrip ? bottomRightRt : null,
                _tacStancePillGroup == null ? weaponCardRt : null,
                _assets,
                extraBindings,
                out WeaponSlotChip[] builtChips,
                out CanvasGroup builtTacGroup,
                out TMP_Text builtTacText,
                out UnityEngine.UI.Image builtTacPip,
                out CanvasGroup builtPickupGroup,
                out UnityEngine.UI.Image builtPickupBg,
                out UnityEngine.UI.Image builtPickupAccent,
                out TMP_Text builtPickupKey,
                out TMP_Text builtPickupTitle,
                out TMP_Text builtPickupSub,
                out UnityEngine.UI.Image builtPickupLaserDot,
                out TMP_Text builtPickupLaserTag,
                out CanvasGroup builtToastGroup,
                out UnityEngine.UI.Image builtToastBg,
                out UnityEngine.UI.Image builtToastAccent,
                out TMP_Text builtToastText);

            if (needsThreeSlotStrip && builtChips != null && builtChips.Length == LoadoutSlotRules.SlotCount)
            {
                _weaponSlotChips = builtChips;
            }
            if (builtTacGroup != null)
            {
                _tacStancePillGroup = builtTacGroup;
                _tacStancePillText = builtTacText;
                _tacStancePillPip = builtTacPip;
            }
            if (builtPickupGroup != null)
            {
                _pickupPromptGroup = builtPickupGroup;
                _pickupPromptBg = builtPickupBg;
                _pickupPromptAccent = builtPickupAccent;
                _pickupPromptKeyText = builtPickupKey;
                _pickupPromptTitleText = builtPickupTitle;
                _pickupPromptSubText = builtPickupSub;
                _pickupPromptLaserDot = builtPickupLaserDot;
                _pickupPromptLaserTagText = builtPickupLaserTag;
            }
            if (builtToastGroup != null)
            {
                _combatToastGroup = builtToastGroup;
                _combatToastBg = builtToastBg;
                _combatToastAccent = builtToastAccent;
                _combatToastText = builtToastText;
            }

            // Ensure runtime-created TMP labels inherit the active HUD font if _assets was null
            TMP_FontAsset fallbackFont = ResolveHudFont();
            if (fallbackFont != null)
            {
                if (_tacStancePillText != null && _tacStancePillText.font == null) _tacStancePillText.font = fallbackFont;
                if (_pickupPromptKeyText != null && _pickupPromptKeyText.font == null) _pickupPromptKeyText.font = fallbackFont;
                if (_pickupPromptTitleText != null && _pickupPromptTitleText.font == null) _pickupPromptTitleText.font = fallbackFont;
                if (_pickupPromptSubText != null && _pickupPromptSubText.font == null) _pickupPromptSubText.font = fallbackFont;
                if (_pickupPromptLaserTagText != null && _pickupPromptLaserTagText.font == null) _pickupPromptLaserTagText.font = fallbackFont;
                if (_combatToastText != null && _combatToastText.font == null) _combatToastText.font = fallbackFont;
                if (_weaponSlotChips != null)
                {
                    for (int i = 0; i < _weaponSlotChips.Length; i++)
                    {
                        if (_weaponSlotChips[i]?.LabelText != null && _weaponSlotChips[i].LabelText.font == null)
                        {
                            _weaponSlotChips[i].LabelText.font = fallbackFont;
                        }
                    }
                }
            }

            AppendLocalizedBindings(extraBindings);
        }

        private void EnsureScopeOverlayElements()
        {
            if (_scopeOverlayGroup != null)
            {
                return;
            }

            Transform hudRoot = _hudRootGroup != null ? _hudRootGroup.transform : transform;
            TMP_FontAsset hudFont = ResolveHudFont();

            // Minimal PiP Optical Scope Telemetry Container: ZERO full-screen black surround, ZERO aperture mask,
            // ZERO UI reticle (magnified view, etched mil-dot crosshair & eye-relief shadow render natively on the 3D PiP lens!).
            GameObject scopeGo = new GameObject("MagnifiedScopeOverlay", typeof(RectTransform), typeof(CanvasGroup));
            scopeGo.transform.SetParent(hudRoot, false);
            scopeGo.transform.SetAsFirstSibling();
            _scopeOverlayRect = (RectTransform)scopeGo.transform;
            _scopeOverlayRect.anchorMin = Vector2.zero;
            _scopeOverlayRect.anchorMax = Vector2.one;
            _scopeOverlayRect.offsetMin = Vector2.zero;
            _scopeOverlayRect.offsetMax = Vector2.zero;

            _scopeOverlayGroup = scopeGo.GetComponent<CanvasGroup>();
            _scopeOverlayGroup.alpha = 0f;
            _scopeOverlayGroup.blocksRaycasts = false;
            _scopeOverlayGroup.interactable = false;

            // Scaled 1080p reference anchor so lower-center PiP telemetry pill stays cleanly below the 3D circular scope
            // and completely clear of the minimap (bottom-left), weapon card (bottom-right), and weapon slot strip.
            GameObject telRootGo = new GameObject("ScopeTelemetryRoot", typeof(RectTransform));
            telRootGo.transform.SetParent(scopeGo.transform, false);
            _scopeTelemetryRootRect = (RectTransform)telRootGo.transform;
            _scopeTelemetryRootRect.anchorMin = new Vector2(0.5f, 0.5f);
            _scopeTelemetryRootRect.anchorMax = new Vector2(0.5f, 0.5f);
            _scopeTelemetryRootRect.pivot = new Vector2(0.5f, 0.5f);
            _scopeTelemetryRootRect.anchoredPosition = Vector2.zero;
            _scopeTelemetryRootRect.sizeDelta = new Vector2(1080f, 1080f);

            // Keep magnification readable without putting the breathing mechanic over the sight.
            var zoom = EncoreUI.Center(telRootGo.transform, "ScopeZoomBadge", 92f, 30f);
            zoom.anchoredPosition = new Vector2(0f, -428f);
            var tint = zoom.gameObject.AddComponent<UnityEngine.UI.Image>();
            tint.sprite = GetOrCreateCenterFadeGradientSprite();
            tint.color = EncoreUI.RGB(0x050A10, .71f);
            tint.raycastTarget = false;
            _scopeZoomBadgeText = EncoreUI.Type(zoom, hudFont, string.Empty, 0, 0, 92, 30,
                18, EncoreUI.Frost, TextAlignmentOptions.Midline);
            _scopeZoomBadgeText.fontStyle = FontStyles.Bold;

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

            // Choose an inactive slot (capped at MaxVisibleKillFeedSlots = 4), or recycle the oldest active slot
            int slotCap = Mathf.Min(_killFeedSlots.Length, MaxVisibleKillFeedSlots);
            KillFeedSlot chosen = null;
            int oldestStamp = int.MaxValue;
            for (int i = 0; i < slotCap; i++)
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
            chosen.Lifetime = 2.6f;
            chosen.OrderStamp = ++_killFeedOrderCounter;

            bool hasPoints = !string.IsNullOrEmpty(pointsText);
            if (chosen.Root != null)
            {
                chosen.Root.gameObject.SetActive(true);
                chosen.Root.SetAsFirstSibling();
            }
            if (chosen.PointsText != null)
            {
                chosen.PointsText.text = hasPoints ? pointsText : string.Empty;
                chosen.PointsText.color = accentColor;
            }
            if (chosen.HeadshotIcon != null)
            {
                chosen.HeadshotIcon.gameObject.SetActive(showHeadshotIcon);
                chosen.HeadshotIcon.color = accentColor;
                RectTransform hsRt = chosen.HeadshotIcon.rectTransform;
                if (hsRt.anchorMax.x > 0.5f)
                {
                    hsRt.anchoredPosition = new Vector2(hasPoints ? -56f : -10f, 0f);
                }
            }
            if (chosen.ReasonText != null)
            {
                chosen.ReasonText.text = reason;
                if (chosen.ReasonText.alignment == TextAlignmentOptions.MidlineRight)
                {
                    float rightPad = hasPoints
                        ? (showHeadshotIcon ? 74f : 56f)
                        : (showHeadshotIcon ? 28f : 11f);
                    RectTransform rRt = chosen.ReasonText.rectTransform;
                    rRt.offsetMax = new Vector2(-rightPad, rRt.offsetMax.y);
                    if (chosen.ContentRect != null)
                    {
                        RectTransform band = chosen.ContentRect;
                        band.anchorMin = Vector2.right;
                        band.anchorMax = Vector2.one;
                        band.pivot = new Vector2(1f, .5f);
                        float labelWidth = chosen.ReasonText.GetPreferredValues(reason, 600f, 60f).x;
                        float width = hasPoints ? 310f : Mathf.Clamp(labelWidth + rightPad + 46f, 132f, 310f);
                        band.sizeDelta = new Vector2(width, 0);
                        band.anchoredPosition = Vector2.zero;
                    }
                }
            }
            if (chosen.AccentBar != null) chosen.AccentBar.color = accentColor;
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
            SyncNotificationBannerPosition(0f, snap: true);
        }

        // --- Per-Frame Update ---

        private void Update()
        {
            float dt = Time.deltaTime;
            float udt = Time.unscaledDeltaTime;

            // Smooth HUD visibility fade on unscaled time
            float targetHudAlpha = _currentGameState == GameState.Playing && !TacOpsMatchSettings.IsCircuit ? 1f : 0f;
            if (TacOpsMatchSettings.IsCircuit) _hudAlpha=0;
            _hudAlpha = Mathf.MoveTowards(_hudAlpha, targetHudAlpha, udt / 0.16f);
            if (_hudRootGroup != null)
            {
                _hudRootGroup.alpha = _isArmoryOpen || (_cachedShellController && _cachedShellController.HasModal) ? 0f : _hudAlpha;
            }

            if (_hudAlpha <= 0.002f)
            {
                if (_scopeOverlayAlpha > 0.001f)
                {
                    ClearSniperScopeImmediate();
                }
                if (_scoreboardAlpha > 0.001f || (_scoreboardRoot != null && _scoreboardRoot.activeSelf))
                {
                    HideScoreboardImmediate();
                }
                return;
            }

            float heading = GetPlayerHeadingDegrees();
            Vector3 playerPos = GetPlayerWorldPosition();

            UpdateArmoryQuickBuyHotkeys();
            UpdateCrosshair(dt);
            UpdateRadialReloadArc(dt, udt);
            UpdateHitmarker(dt, udt);
            UpdateDamageArcs(dt, heading, playerPos);
            UpdateDamageVignette(dt);
            UpdateWeaponCardEffects(dt);
            // North and enemy bearings are drawn on the minimap.
            UpdateRadar(dt, heading, playerPos);
            UpdateKillFeed(dt);
            UpdateInteractPrompt(dt);
            UpdatePickupPrompt(dt);
            UpdateCombatToast(dt);
            UpdateBanner(dt);
            UpdateSpawnInvulnBanner(dt);
            UpdateMinimalistAutoFades(dt);
            UpdateRespawnOverlay(dt, udt);
            UpdateArmoryWaypoints(playerPos);
            UpdateKillhouseClearHud(dt, udt);
            UpdateScoreboardOverlay(udt);
            TickFfaTopBarClock();
            FocusField();
        }

        private float GetPlayerHeadingDegrees()
        {
            if (_hasPlayerState)
            {
                return Mathf.Repeat(_playerState.HeadingDegrees, 360f);
            }
            Camera mainCam = ResolveMainCamera();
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
            Camera mainCam = ResolveMainCamera();
            return mainCam != null ? mainCam.transform.position : Vector3.zero;
        }

        private Camera ResolveMainCamera()
        {
            if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
            {
                _cachedMainCamera = Camera.main;
            }
            return _cachedMainCamera;
        }

        private void ApplyReticleTint()
        {
            ApplyReticleTintWithTacStance(_smoothedTacStanceBlend);
        }

        private void ApplyReticleTintWithTacStance(float tacBlend)
        {
            float tb = Mathf.Clamp01(tacBlend);
            _lastAppliedTacTintBlend = tb;

            Color reticle = TacOpsPalette.GetReticleColor(_reticleColorOption);
            float opacity = Mathf.Clamp(_crosshairOpacity, 0.25f, 1.0f);
            Color warmAmberGlow = new Color(1.000f, 0.890f, 0.650f, 1f);
            Color dotColor = Color.Lerp(reticle, new Color(1.000f, 0.840f, 0.450f, 1f), tb * 0.28f);
            dotColor.a = opacity * Mathf.Lerp(1.0f, 0.88f, tb);

            Color brightProngBase = new Color(0.941f, 0.957f, 0.973f, 1f); // #F0F4F8 crisp core over sunlit concrete
            Color baseProng = Color.Lerp(brightProngBase, reticle, 0.16f);
            Color prongColor = Color.Lerp(baseProng, warmAmberGlow, tb * 0.48f);
            bool shotgunTicks = IsShotgunEquipped() && tb > 0.04f;
            float tacProngAlphaMult = Mathf.Lerp(1.0f, 0.64f, tb);
            prongColor.a = shotgunTicks ? (opacity * tb * 0.60f) : (opacity * tacProngAlphaMult);

            if (_crosshairDotImg != null) _crosshairDotImg.color = dotColor;
            if (_crosshairTopImg != null) _crosshairTopImg.color = prongColor;
            if (_crosshairBottomImg != null) _crosshairBottomImg.color = prongColor;
            if (_crosshairLeftImg != null) _crosshairLeftImg.color = prongColor;
            if (_crosshairRightImg != null) _crosshairRightImg.color = prongColor;
            if (_shotgunRingImage != null)
            {
                Color baseRing = Color.Lerp(new Color(0.975f, 0.985f, 1.0f, 1f), reticle, 0.12f);
                Color ringCol = Color.Lerp(baseRing, warmAmberGlow, tb * 0.44f);
                ringCol.a = opacity * Mathf.Lerp(1.0f, 0.74f, tb);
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
            bool isTacStance = _hasWeaponState && _weaponState.IsTacStanceActive;
            float effectiveHideAds = isTacStance ? 0f : clampedAds;
            bool hideCompletely = effectiveHideAds >= 0.20f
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
            bool showShotgunTacTicks = useShotgunRing && _smoothedTacStanceBlend > 0.04f;
            bool showCrossBars = (!useShotgunRing && _crosshairStyle != UserSettingsData.CrosshairStyleDot)
                || showShotgunTacTicks;

            if (_crosshairTopImg != null) _crosshairTopImg.enabled = showCrossBars;
            if (_crosshairBottomImg != null) _crosshairBottomImg.enabled = showCrossBars;
            if (_crosshairLeftImg != null) _crosshairLeftImg.enabled = showCrossBars;
            if (_crosshairRightImg != null) _crosshairRightImg.enabled = showCrossBars;

            if (_crosshairDotImg != null)
            {
                _crosshairDotImg.enabled = true;
                float dotScale = useShotgunRing
                    ? Mathf.Lerp(0.56f, 0.64f, _smoothedTacStanceBlend)
                    : Mathf.Lerp(1.0f, 0.86f, _smoothedTacStanceBlend);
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
                // Smoothly fade from 1 -> 0 across adsBlend 0.05 -> 0.20 (stays crisp in 45° Tac-Stance)
                float fadeT = Mathf.Clamp01((effectiveHideAds - 0.05f) / 0.15f);
                float adsAlpha = 1f - (fadeT * fadeT * (3f - 2f * fadeT));
                float reloadFade = (_hasWeaponState && _weaponState.IsReloading) ? 0.35f : 1f;
                _crosshairGroup.alpha = adsAlpha * reloadFade;
            }
        }

        private void UpdateCrosshair(float dt)
        {
            float effectiveAds = ResolveEffectiveAdsBlend();
            _smoothedAdsBlend = effectiveAds;

            // Smooth 0..1 blend for 45° canted Tactical Stance reticle (uses live blend when supplied)
            float targetTacBlend = 0f;
            if (_hasWeaponState && !_weaponState.IsReloading)
            {
                targetTacBlend = _weaponState.TacStanceBlend > 0.001f
                    ? Mathf.Clamp01(_weaponState.TacStanceBlend)
                    : (_weaponState.IsTacStanceActive ? 1f : 0f);
            }
            float tacSpeed = targetTacBlend > _smoothedTacStanceBlend ? 18f : 14f;
            _smoothedTacStanceBlend = Mathf.Lerp(_smoothedTacStanceBlend, targetTacBlend, 1f - Mathf.Exp(-tacSpeed * dt));
            if (Mathf.Abs(_smoothedTacStanceBlend - targetTacBlend) < 0.001f)
            {
                _smoothedTacStanceBlend = targetTacBlend;
            }

            bool wasHidden = _isCrosshairHiddenForAds;
            ApplyCrosshairAdsVisibility(effectiveAds);
            UpdateMagnifiedScopeOverlay(effectiveAds, dt);

            if (Mathf.Abs(_smoothedTacStanceBlend - _lastAppliedTacTintBlend) > 0.004f)
            {
                ApplyReticleTintWithTacStance(_smoothedTacStanceBlend);
            }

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

            float cantDeg = _smoothedTacStanceBlend * 45f;
            float cantRad = cantDeg * Mathf.Deg2Rad;
            float cosA = Mathf.Cos(cantRad);
            float sinA = Mathf.Sin(cantRad);

            if (IsShotgunEquipped())
            {
                float tacRingMult = Mathf.Lerp(1.0f, 0.78f, _smoothedTacStanceBlend);
                float targetDiameterPx = Mathf.Clamp((78f + spreadDeg * 14.5f + _crosshairFireKickPx * 2.5f) * tacRingMult, 68f, 240f);
                if (!(_hasWeaponState && _weaponState.IsTacStanceActive))
                {
                    targetDiameterPx = Mathf.Lerp(targetDiameterPx, 62f, Mathf.Clamp01(effectiveAds / 0.20f));
                }
                if (wasHidden)
                {
                    _smoothedShotgunDiameterPx = Mathf.Min(targetDiameterPx, Mathf.Max(70f, targetDiameterPx * 0.80f));
                }

                float ringSpeed = targetDiameterPx > _smoothedShotgunDiameterPx ? 26f : 16f;
                _smoothedShotgunDiameterPx = Mathf.Lerp(_smoothedShotgunDiameterPx, targetDiameterPx, 1f - Mathf.Exp(-ringSpeed * dt));

                if (_shotgunRingRect != null)
                {
                    _shotgunRingRect.sizeDelta = new Vector2(_smoothedShotgunDiameterPx, _smoothedShotgunDiameterPx);
                    _shotgunRingRect.localRotation = Quaternion.Euler(0f, 0f, cantDeg);
                }

                // Subtle 45° canted outer tick marks flanking the tightened B12 hairline ring during Tac-Stance
                if (_smoothedTacStanceBlend > 0.04f)
                {
                    float tickRadius = _smoothedShotgunDiameterPx * 0.415f;
                    Vector3 tickScale = new Vector3(0.32f, 0.60f, 1f);
                    PositionCantedCrosshairProngs(tickRadius, cantDeg, cosA, sinA, tickScale);
                }
                return;
            }

            float styleGapScale = _crosshairStyle == UserSettingsData.CrosshairStyleCompact ? 0.68f : 1.0f;
            float tacGapScale = Mathf.Lerp(1.0f, 0.62f, _smoothedTacStanceBlend);
            float targetGapPx = Mathf.Clamp((6f + spreadDeg * 9f + _crosshairFireKickPx) * styleGapScale * tacGapScale, 3.8f, 82f);
            if (!(_hasWeaponState && _weaponState.IsTacStanceActive))
            {
                targetGapPx = Mathf.Lerp(targetGapPx, 4.0f, Mathf.Clamp01(effectiveAds / 0.20f));
            }

            if (wasHidden)
            {
                // Snappy contraction/snap-in when returning from ADS back to hipfire / Tac-Stance
                _smoothedSpreadPx = Mathf.Min(targetGapPx, Mathf.Max(6f, targetGapPx * 0.72f));
            }

            float responseSpeed = targetGapPx > _smoothedSpreadPx ? 28f : 19f;
            _smoothedSpreadPx = Mathf.Lerp(_smoothedSpreadPx, targetGapPx, 1f - Mathf.Exp(-responseSpeed * dt));

            // Smoothly rotate & slim 4 crosshair prongs 0° -> 45° (subtle unobstructed 'x' framing centerline laser)
            float tacLenScale = Mathf.Lerp(1.0f, 0.66f, _smoothedTacStanceBlend);
            float tacThickScale = Mathf.Lerp(1.0f, 0.72f, _smoothedTacStanceBlend);
            PositionCantedCrosshairProngs(_smoothedSpreadPx, cantDeg, cosA, sinA, new Vector3(tacLenScale, tacThickScale, 1f));
        }

        private void PositionCantedCrosshairProngs(float gapPx, float angleDeg, float cosA, float sinA, Vector3 localScale)
        {
            if (_crosshairTop != null)
            {
                _crosshairTop.anchoredPosition = new Vector2(-sinA * gapPx, cosA * gapPx);
                _crosshairTop.localRotation = Quaternion.Euler(0f, 0f, 90f + angleDeg);
                _crosshairTop.localScale = localScale;
            }
            if (_crosshairBottom != null)
            {
                _crosshairBottom.anchoredPosition = new Vector2(sinA * gapPx, -cosA * gapPx);
                _crosshairBottom.localRotation = Quaternion.Euler(0f, 0f, -90f + angleDeg);
                _crosshairBottom.localScale = localScale;
            }
            if (_crosshairLeft != null)
            {
                _crosshairLeft.anchoredPosition = new Vector2(-cosA * gapPx, -sinA * gapPx);
                _crosshairLeft.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
                _crosshairLeft.localScale = localScale;
            }
            if (_crosshairRight != null)
            {
                _crosshairRight.anchoredPosition = new Vector2(cosA * gapPx, sinA * gapPx);
                _crosshairRight.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
                _crosshairRight.localScale = localScale;
            }
        }

        private void UpdateMagnifiedScopeOverlay(float effectiveAds, float dt)
        {
            if (_scopeOverlayGroup == null)
            {
                return;
            }

            bool isTacStance = _hasWeaponState && _weaponState.IsTacStanceActive;
            bool isMagnifiedOptic = _hasWeaponState
                && !isTacStance
                && (_weaponState.OpticType == OpticType.MagnifiedScope || _weaponState.WeaponId == WeaponId.SR7)
                && !_weaponState.IsReloading
                && !_isArmoryOpen
                && !_isDeathOverlayActive
                && !(_hasFfaState && _ffaState.IsRespawning)
                && _currentGameState == GameState.Playing;

            bool hasFreshExternalFeed = _scopeExternalDriven && (Time.frameCount - _scopeExternalFrame <= 2);
            float targetAlpha = 0f;
            if (isMagnifiedOptic)
            {
                if (hasFreshExternalFeed)
                {
                    targetAlpha = _scopeTargetActive ? _scopeTargetAlpha : 0f;
                }
                else
                {
                    targetAlpha = SmoothStepEdge(0.32f, 0.68f, effectiveAds);
                }
            }

            _scopeOverlayAlpha = isTacStance && _scopeOverlayAlpha > 0.005f
                ? Mathf.MoveTowards(_scopeOverlayAlpha, 0f, dt * 11f)
                : targetAlpha;
            UpdateTopCompassScopeDim(_scopeOverlayAlpha);
            bool shouldBeActive = _scopeOverlayAlpha > 0.005f;
            if (_scopeOverlayGroup.gameObject.activeSelf != shouldBeActive)
            {
                _scopeOverlayGroup.gameObject.SetActive(shouldBeActive);
            }

            if (!shouldBeActive)
            {
                return;
            }

            // Responsive 1080p-anchored telemetry scale across 16:9, 21:9, 16:10, and 4:3
            if (_scopeOverlayRect != null && _scopeTelemetryRootRect != null)
            {
                float canvasH = _scopeOverlayRect.rect.height;
                float canvasW = _scopeOverlayRect.rect.width;
                float squareDim = canvasH > 100f
                    ? Mathf.Clamp(Mathf.Min(canvasH, canvasW > 100f ? canvasW : canvasH), 480f, 2400f)
                    : 1080f;
                if (Mathf.Abs(squareDim - _lastScopeCanvasDim) > 1f)
                {
                    _lastScopeCanvasDim = squareDim;
                    float telScale = squareDim / 1080f;
                    _scopeTelemetryRootRect.localScale = new Vector3(telScale, telScale, 1f);
                }
            }

            _scopeOverlayGroup.alpha = _scopeOverlayAlpha;

            if (_scopeZoomBadgeText != null)
            {
                float zoom = hasFreshExternalFeed ? _scopeZoomFactor :
                    (_weaponState.OpticZoomFactor > 1.05f ? _weaponState.OpticZoomFactor : 4.0f);
                if (!Mathf.Approximately(zoom, _displayedZoom))
                {
                    _displayedZoom = zoom;
                    _scopeZoomBadgeText.text = $"{zoom:0.#}×";
                    _scopeZoomBadgeText.color = zoom >= 6f ? EncoreUI.Gold : EncoreUI.Frost;
                }
            }
        }

        private void UpdateTopCompassScopeDim(float scopeAlpha)
        {
            if (!_topCompassHeaderResolved)
            {
                _topCompassHeaderResolved = true;
                Transform cursor = _compassStripTrack;
                while (cursor != null)
                {
                    if (string.Equals(cursor.name, "TopCompassAndWaveHeader", StringComparison.Ordinal))
                    {
                        _topCompassHeaderGroup = cursor.GetComponent<CanvasGroup>() ?? cursor.gameObject.AddComponent<CanvasGroup>();
                        break;
                    }
                    cursor = cursor.parent;
                }
            }

            if (_topCompassHeaderGroup != null)
            {
                // Dim top compass header to ~0.14 during SR-7 3D PiP ADS so top elevation turret ticks read crisply
                float dimWeight = SmoothStep01(0.15f, 0.65f, scopeAlpha);
                _topCompassHeaderGroup.alpha = Mathf.Lerp(1.0f, 0.14f, dimWeight);
            }
        }

        private static float EaseOutExpo(float t)
        {
            t = Mathf.Clamp01(t);
            return t >= 0.999f ? 1f : 1f - Mathf.Pow(2f, -10f * t);
        }

        private void UpdateHitmarker(float dt, float udt)
        {
            // Advance on unscaled time while Playing for razor-crisp kinetic response
            float tickDt = _currentGameState == GameState.Playing ? Mathf.Min(Mathf.Max(dt, udt), 0.04f) : 0f;

            if (_hitmarkerTimer > 0f)
            {
                _hitmarkerTimer = Mathf.Max(0f, _hitmarkerTimer - tickDt);
                _hitmarkerElapsed += tickDt;

                // Crisp under-damped spring scale for primary hitmarker X
                const float hmK = 520f;
                const float hmC = 32f;
                float hmAcc = -hmK * (_hitmarkerScale - _hitmarkerTargetScale) - hmC * _hitmarkerScaleVel;
                _hitmarkerScaleVel += hmAcc * tickDt;
                _hitmarkerScale = Mathf.Clamp(_hitmarkerScale + _hitmarkerScaleVel * tickDt, 0.72f, 2.8f);

                float dur = Mathf.Max(0.01f, _hitmarkerDuration);
                float t = 1f - (_hitmarkerTimer / dur);
                float holdRatio = _hitmarkerIsKillStyle ? 0.48f : 0.56f;
                float alpha = t < holdRatio ? 1f : Mathf.Clamp01((1f - t) / (1f - holdRatio));
                Vector2 jitterDecay = _hitmarkerJitterPx * Mathf.Clamp01(1f - _hitmarkerElapsed / 0.08f);

                if (_hitmarkerRect != null)
                {
                    _hitmarkerRect.anchoredPosition = jitterDecay;
                    _hitmarkerRect.localScale = new Vector3(_hitmarkerScale, _hitmarkerScale, 1f);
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
                        const float outK = 440f;
                        const float outC = 28f;
                        float oAcc = -outK * (_hitmarkerOuterScale - _hitmarkerOuterTargetScale) - outC * _hitmarkerOuterScaleVel;
                        _hitmarkerOuterScaleVel += oAcc * tickDt;
                        _hitmarkerOuterScale = Mathf.Clamp(_hitmarkerOuterScale + _hitmarkerOuterScaleVel * tickDt, 0.85f, 3.2f);

                        _hitmarkerOuterRect.anchoredPosition = jitterDecay * 0.65f;
                        _hitmarkerOuterRect.localScale = new Vector3(_hitmarkerOuterScale, _hitmarkerOuterScale, 1f);
                        _hitmarkerOuterRect.localRotation = Quaternion.Euler(0f, 0f, _hitmarkerAngleDeg * 1.15f);
                        Color oc = _hitmarkerOuterColor;
                        oc.a = alpha * (_hitmarkerIsKillStyle ? 0.96f : 0.90f);
                        _hitmarkerOuterImage.color = oc;
                    }
                    else if (_hitmarkerOuterImage.color.a > 0f)
                    {
                        Color oc = _hitmarkerOuterImage.color;
                        oc.a = 0f;
                        _hitmarkerOuterImage.color = oc;
                    }
                }
            }
            else
            {
                if (_hitmarkerRect != null && _hitmarkerRect.anchoredPosition.sqrMagnitude > 0.01f)
                {
                    _hitmarkerRect.anchoredPosition = Vector2.zero;
                }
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
            }

            // Dedicated Armor Shield / Cracked-Shield icon spring timer (outlives brief hitmarker on Armor Break!)
            if (_hitmarkerShowArmorShield && _armorShieldTimer > 0f && _hitmarkerArmorTickRect != null && _hitmarkerArmorTickImage != null)
            {
                _armorShieldTimer = Mathf.Max(0f, _armorShieldTimer - tickDt);
                float st = 1f - (_armorShieldTimer / Mathf.Max(0.01f, _armorShieldDuration));
                float targetS = _armorShieldIsBroken ? 1.16f : 0.98f;
                float sAcc = -380f * (_armorShieldScale - targetS) - 24f * _armorShieldScaleVel;
                _armorShieldScaleVel += sAcc * tickDt;
                _armorShieldScale = Mathf.Clamp(_armorShieldScale + _armorShieldScaleVel * tickDt, 0.65f, 2.4f);

                _hitmarkerArmorTickRect.localScale = new Vector3(_armorShieldScale, _armorShieldScale, 1f);
                float sAlpha = st < 0.52f ? 1f : Mathf.Clamp01((1f - st) / 0.48f);
                Color ac = _armorShieldIsBroken
                    ? Color.Lerp(HitColorArmorBreak, HitColorArmor, Mathf.Clamp01(st * 1.8f))
                    : HitColorArmor;
                ac.a = sAlpha * 0.96f;
                _hitmarkerArmorTickImage.color = ac;
            }
            else if (_hitmarkerArmorTickImage != null && _hitmarkerArmorTickImage.color.a > 0f)
            {
                _hitmarkerShowArmorShield = false;
                Color ac = _hitmarkerArmorTickImage.color;
                ac.a = 0f;
                _hitmarkerArmorTickImage.color = ac;
            }

            // Subtle 130ms screen-edge Kill / Headshot / Armor-Break pulse vignette
            if (_killPulseTimer > 0f && _killPulseVignetteImage != null)
            {
                _killPulseTimer = Mathf.Max(0f, _killPulseTimer - tickDt);
                float pt = 1f - (_killPulseTimer / Mathf.Max(0.01f, _killPulseDuration));
                float env = pt < 0.14f
                    ? Mathf.Clamp01(pt / 0.14f)
                    : Mathf.Pow(Mathf.Clamp01((1f - pt) / 0.86f), 1.65f);
                Color vc = _killPulseColor;
                vc.a = _isDeathOverlayActive ? 0f : (_killPulsePeakAlpha * env);
                _killPulseVignetteImage.color = vc;
            }
            else if (_killPulseVignetteImage != null && _killPulseVignetteImage.color.a > 0f)
            {
                Color vc = _killPulseVignetteImage.color;
                vc.a = 0f;
                _killPulseVignetteImage.color = vc;
            }

            if (_headshotPopTimer > 0f)
            {
                _headshotPopTimer = Mathf.Max(0f, _headshotPopTimer - tickDt);
                float t = 1f - (_headshotPopTimer / Mathf.Max(0.01f, _headshotPopDuration));
                float scale = Mathf.Lerp(1.48f, 0.96f, EaseOutExpo(Mathf.Clamp01(t * 2.2f)));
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

            TickElimination(tickDt);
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
            if (_resupplyFlashTimer > 0f)
            {
                _resupplyFlashTimer = Mathf.Max(0f, _resupplyFlashTimer - dt);
                float flash = _resupplyFlashTimer / 0.65f;
                if (_weaponCardBg != null)
                {
                    Color flashTint = Color.Lerp(HudWeaponCardTint, new Color(TacOpsPalette.FriendlyCyan.r, TacOpsPalette.FriendlyCyan.g, TacOpsPalette.FriendlyCyan.b, 0.72f), flash * 0.34f);
                    _weaponCardBg.color = flashTint;
                }
                if (_weaponCardRightAccent != null)
                {
                    _weaponCardRightAccent.color = Color.Lerp(HudWeaponAccentTint, TacOpsPalette.FriendlyCyan, flash);
                }
            }
            else
            {
                if (_weaponCardBg != null) _weaponCardBg.color = HudWeaponCardTint;
                if (_weaponCardRightAccent != null) _weaponCardRightAccent.color = HudWeaponAccentTint;
            }

            // Phase 19: smoothly reveal sleek inline Tac-Stance badge beside FireModePill & glide LaserStatusPill left
            float targetTacPill = (_hasWeaponState && _weaponState.IsTacStanceActive && !_weaponState.IsReloading) ? 1f : 0f;
            _tacStancePillAlpha = Mathf.MoveTowards(_tacStancePillAlpha, targetTacPill, dt * 8.5f);
            if (_tacStancePillGroup != null)
            {
                _tacStancePillGroup.alpha = _tacStancePillAlpha;
            }
            if (_laserPillBg != null)
            {
                float targetLaserX = Mathf.Lerp(-80f, -172f, _tacStancePillAlpha);
                Vector2 lp = _laserPillBg.rectTransform.anchoredPosition;
                if (Mathf.Abs(lp.x - targetLaserX) > 0.1f)
                {
                    lp.x = targetLaserX;
                    _laserPillBg.rectTransform.anchoredPosition = lp;
                }
            }

            if (_reloadWarningGroup != null)
            {
                if (_hasWeaponState && _weaponState.IsReloading)
                {
                    // Reload progress is shown either at the reticle or under the ammo count.
                    _reloadWarningGroup.alpha = 0f;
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
                            ? new Color(0.18f, 0.045f, 0.055f, 0.62f)
                            : new Color(0.14f, 0.095f, 0.035f, 0.56f);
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
            UpdateRadarFloorplanTransform(headingDeg, playerPos);

            if (_radarSweepRect != null && _radarSweepRect.gameObject.activeSelf)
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
                if (i < _radarElevChevrons.Length && _radarElevChevrons[i] != null && _radarElevChevrons[i].enabled)
                {
                    _radarElevChevrons[i].enabled = false;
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

            UpdateRadarBlipElevationChevron(slotIndex, worldPos.y - playerPos.y, isHostile, isObjective, img.color, img.rectTransform.localScale.x);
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

                float inT = Mathf.Clamp01(slot.Elapsed / 0.15f);
                float easeIn = 1f - Mathf.Pow(1f - inT, 3f);
                float outT = slot.Elapsed > (slot.Lifetime - 0.48f)
                    ? Mathf.Clamp01((slot.Lifetime - slot.Elapsed) / 0.48f)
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

        private void RefreshPickupPromptContents()
        {
            if (!_pickupTextDirty || !_pickupSnapshot.Visible)
            {
                return;
            }
            _pickupTextDirty = false;

            string weaponName = TacOpsLoc.GetWeaponName(_pickupSnapshot.WeaponId);
            string ammoTag = $"<color=#A3B3C6> ({_pickupSnapshot.AmmoInMag} / {_pickupSnapshot.ReserveAmmo})</color>";
            int slotNum = Mathf.Clamp(_pickupSnapshot.TargetSlotIndex, 0, LoadoutSlotRules.SlotCount - 1) + 1;

            if (_pickupPromptKeyText != null)
            {
                _pickupPromptKeyText.text = "F";
            }

            if (_pickupPromptTitleText != null)
            {
                string raw = _pickupSnapshot.WillSwap
                    ? TacOpsLoc.Format(LocKey.PickupPromptSwapFormat, weaponName, slotNum)
                    : TacOpsLoc.Format(LocKey.PickupPromptTakeFormat, weaponName);
                // Strip leading "[F] " because the crisp [F] keycap badge already renders beside the label
                if (raw.StartsWith("[F] ", StringComparison.Ordinal))
                {
                    raw = raw.Substring(4);
                }
                _pickupPromptTitleText.text = raw + ammoTag;
            }

            if (_pickupPromptSubText != null)
            {
                if (_pickupSnapshot.IsSameWeapon)
                {
                    _pickupPromptSubText.text = TacOpsLoc.Get(LocKey.PickupSubSameWeapon);
                    _pickupPromptSubText.color = new Color(0.56f, 0.88f, 0.98f, 0.86f);
                }
                else if (_pickupSnapshot.WillSwap)
                {
                    string replacedCode = TacOpsLoc.GetWeaponShortCode(_pickupSnapshot.ReplacedWeaponId);
                    _pickupPromptSubText.text = TacOpsLoc.Format(LocKey.PickupSubSwapFormat, slotNum, replacedCode);
                    _pickupPromptSubText.color = new Color(0.96f, 0.82f, 0.52f, 0.86f);
                }
                else
                {
                    _pickupPromptSubText.text = TacOpsLoc.Format(LocKey.PickupSubStoreFormat, slotNum);
                    _pickupPromptSubText.color = new Color(0.76f, 0.84f, 0.92f, 0.80f);
                }
            }

            bool hasLaser = _pickupSnapshot.HasLaserInstalled;
            Color laserAccent = _reticleColorOption == ReticleColorOption.Green
                ? TacOpsPalette.LaserBeamGreen
                : Color.Lerp(TacOpsPalette.LaserBeamCrimson, TacOpsPalette.AccentAmber, 0.25f);
            if (_pickupPromptLaserDot != null)
            {
                _pickupPromptLaserDot.color = hasLaser
                    ? new Color(laserAccent.r, laserAccent.g, laserAccent.b, 0.96f)
                    : new Color(0.45f, 0.52f, 0.60f, 0.28f);
            }
            if (_pickupPromptLaserTagText != null)
            {
                _pickupPromptLaserTagText.text = TacOpsLoc.Get(hasLaser ? LocKey.PickupTagHasLaser : LocKey.PickupTagNoLaser);
                _pickupPromptLaserTagText.color = hasLaser
                    ? Color.Lerp(TacOpsPalette.HudTextPrimary, laserAccent, 0.36f)
                    : new Color(0.56f, 0.63f, 0.72f, 0.54f);
            }
            if (_pickupPromptAccent != null)
            {
                _pickupPromptAccent.color = _pickupSnapshot.WillSwap
                    ? new Color(TacOpsPalette.AccentAmber.r, TacOpsPalette.AccentAmber.g, TacOpsPalette.AccentAmber.b, 0.84f)
                    : new Color(TacOpsPalette.FriendlyCyan.r, TacOpsPalette.FriendlyCyan.g, TacOpsPalette.FriendlyCyan.b, 0.76f);
            }
        }

        private void UpdatePickupPrompt(float dt)
        {
            if (_pickupPromptGroup == null) return;

            bool suppress = _isArmoryOpen
                || _isDeathOverlayActive
                || (_hasFfaState && _ffaState.IsRespawning)
                || _currentGameState != GameState.Playing
                || _scopeOverlayAlpha > 0.35f;

            bool show = !suppress && _pickupSnapshot.Visible;
            if (show && _pickupTextDirty)
            {
                RefreshPickupPromptContents();
            }

            float target = show ? 1f : 0f;
            float speed = show ? 10.5f : 7.5f;
            _pickupPromptAlpha = Mathf.MoveTowards(_pickupPromptAlpha, target, dt * speed);
            _pickupPromptGroup.alpha = _pickupPromptAlpha;
        }

        private void UpdateCombatToast(float dt)
        {
            if (_combatToastGroup == null) return;

            bool suppress = _isArmoryOpen
                || _isDeathOverlayActive
                || (_hasFfaState && _ffaState.IsRespawning)
                || _currentGameState != GameState.Playing;

            if (suppress)
            {
                _combatToastAlpha = Mathf.MoveTowards(_combatToastAlpha, 0f, dt * 10f);
                _combatToastGroup.alpha = _combatToastAlpha;
                return;
            }

            float targetAlpha = 0f;
            if (_combatToastTimer > 0f)
            {
                _combatToastTimer = Mathf.Max(0f, _combatToastTimer - dt);
                const float fadeOutWindow = 0.42f;
                targetAlpha = _combatToastTimer < fadeOutWindow
                    ? Mathf.Clamp01(_combatToastTimer / fadeOutWindow)
                    : 1f;
            }

            float rate = targetAlpha > _combatToastAlpha ? 12f : 8f;
            _combatToastAlpha = Mathf.MoveTowards(_combatToastAlpha, targetAlpha, dt * rate);
            _combatToastGroup.alpha = _combatToastAlpha;

            // Glide cleanly between y = 248 (no pickup prompt) and y = 286 (clear above pickup prompt at y = 215..267)
            if (_combatToastGroup.transform is RectTransform toastRt)
            {
                float targetY = Mathf.Lerp(248f, 286f, _pickupPromptAlpha);
                Vector2 pos = toastRt.anchoredPosition;
                if (_combatToastAlpha <= 0.005f)
                {
                    if (Mathf.Abs(pos.y - targetY) > 0.1f)
                    {
                        pos.y = targetY;
                        toastRt.anchoredPosition = pos;
                    }
                }
                else if (Mathf.Abs(pos.y - targetY) > 0.1f)
                {
                    pos.y = Mathf.MoveTowards(pos.y, targetY, dt * 360f);
                    toastRt.anchoredPosition = pos;
                }
            }
        }

        private void UpdateBanner(float dt)
        {
            if (_bannerGroup == null) return;
            SyncNotificationBannerPosition(dt, snap: false);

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
            if (_currentGameState != GameState.Playing)
            {
                ForceSnapHideDeathOverlay();
                return;
            }

            float tickDt = Mathf.Max(dt, udt);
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
                    : (hpNorm < 0.55f ? TacOpsPalette.AccentAmber : EncoreUI.Gold);
            }
            if (_healthBarFillRect != null)
            {
                _healthBarFillRect.anchorMax = new Vector2(Mathf.Clamp01(hpNorm), 1f);
            }

            if (_stanceStatusText != null)
            {
                bool isCritical = hpNorm < 0.30f;
                bool isTacStance = _hasWeaponState && _weaponState.IsTacStanceActive && !_weaponState.IsReloading;
                string stance = isCritical ? TacOpsLoc.Get(LocKey.StanceCritical) :
                                _playerState.IsSliding ? TacOpsLoc.Get(LocKey.StanceSlide) :
                                _playerState.IsTacticalSprinting ? TacOpsLoc.Get(LocKey.StanceTacSprint) :
                                _playerState.IsSprinting ? TacOpsLoc.Get(LocKey.StanceSprint) :
                                _playerState.IsCrouching ? TacOpsLoc.Get(LocKey.StanceCrouch) :
                                isTacStance ? TacOpsLoc.Get(LocKey.TacStanceBadge) :
                                (_playerState.IsAiming ? TacOpsLoc.Get(LocKey.StanceAds) : string.Empty);
                if (_stanceStatusText.text != stance) _stanceStatusText.text = stance;
                _stanceStatusText.color = isCritical
                    ? TacOpsPalette.ThreatCrimson
                    : (isTacStance ? TacOpsPalette.AccentAmber : TacOpsPalette.FriendlyCyan);
            }
        }

        private void RefreshWeaponDisplay()
        {
            if (_weaponSilhouetteImage != null && _assets != null)
            {
                _weaponSilhouetteImage.sprite = _assets.GetWeaponSprite(_weaponState.WeaponId);
            }

            if (_weaponNameText != null)
            {
                string wName = TacOpsLoc.GetWeaponShortCode(_weaponState.WeaponId);
                if (_weaponState.IsSuppressed)
                    wName += "  <size=82%>" + TacOpsLoc.Get(LocKey.SuppressedBadge) + "</size>";
                if (_weaponNameText.text != wName) _weaponNameText.text = wName;
            }

            if (_fireModeText != null)
            {
                string mode = TacOpsLoc.GetFireModeLabel(_weaponState.FireMode);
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
                if (_reserveAmmoText != null) _reserveAmmoText.text = "/ " + _cachedReserve.ToString();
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
                _reloadBarContainer.SetActive(_weaponState.IsReloading && !_showRadialReloadArc);
            }
            if (_reloadBarFillRect != null && _weaponState.IsReloading)
            {
                _reloadBarFillRect.anchorMax = new Vector2(Mathf.Clamp01(_weaponState.ReloadProgress), 1f);
            }
        }

        private void RefreshLaserBadge()
        {
            bool installed = _weaponState.HasLaserInstalled;
            bool enabled = installed && _weaponState.LaserEnabled;
            if (fieldLaser)
            {
                fieldLaser.enabled = installed;
                fieldLaser.text = enabled ? EncoreUI.L("镭射", "LASER") : EncoreUI.L("镭射关", "LASER OFF");
                fieldLaser.color = enabled ? EncoreUI.Gold : EncoreUI.Soft;
            }
            Color laserAccent = _reticleColorOption == ReticleColorOption.Green
                ? TacOpsPalette.LaserBeamGreen
                : Color.Lerp(TacOpsPalette.LaserBeamCrimson, TacOpsPalette.AccentAmber, 0.22f);

            if (_laserStatusText != null)
            {
                string label = !installed
                    ? TacOpsLoc.Get(LocKey.LaserStatusNone)
                    : (enabled ? TacOpsLoc.Get(LocKey.LaserStatusOn) : TacOpsLoc.Get(LocKey.LaserStatusOff));
                if (_laserStatusText.text != label) _laserStatusText.text = label;
                _laserStatusText.color = !installed
                    ? new Color(0.80f, 0.85f, 0.91f, 0.84f)
                    : (enabled
                        ? Color.Lerp(TacOpsPalette.HudTextPrimary, laserAccent, 0.34f)
                        : new Color(0.84f, 0.89f, 0.94f, 0.90f));
            }

            if (_laserDotImg != null)
            {
                _laserDotImg.color = !installed
                    ? new Color(0.58f, 0.65f, 0.74f, 0.40f)
                    : (enabled
                        ? new Color(laserAccent.r, laserAccent.g, laserAccent.b, 0.96f)
                        : new Color(0.62f, 0.70f, 0.78f, 0.56f));
            }

            if (_laserPillBg != null)
            {
                // Frameless inline indicator — zero boxy pill surround
                _laserPillBg.color = new Color(0f, 0f, 0f, 0f);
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
                if (!_hasFfaState && _objectiveSubText != null)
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
                    _bodyArmorValueText.color = bodyInt > 0 ? EncoreUI.Frost : TacOpsPalette.HudTextMuted;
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
            UpdateArmorSlots(bodyInt, helmInt);
            if (force || helmInt != _cachedHelmetArmorInt)
            {
                _cachedHelmetArmorInt = helmInt;
                if (_helmetArmorValueText != null)
                {
                    _helmetArmorValueText.text = helmInt.ToString();
                    _helmetArmorValueText.color = helmInt > 0 ? EncoreUI.Frost : TacOpsPalette.HudTextMuted;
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
            bool clearActive = (_hasKillhouseClearState && _killhouseClearState.IsActive) || TacOpsMatchSettings.IsKillhouseClearMode;

            if (_waveRowContainer != null)
            {
                bool showWaveRow = !_hasFfaState && !clearActive;
                if (_waveRowContainer.activeSelf != showWaveRow)
                {
                    _waveRowContainer.SetActive(showWaveRow);
                }
            }

            if (_ffaTopBarRoot != null)
            {
                bool showFfa = _hasFfaState && !clearActive;
                if (_ffaTopBarRoot.activeSelf != showFfa)
                {
                    _ffaTopBarRoot.SetActive(showFfa);
                }
            }

            if (clearActive || !_hasFfaState || _ffaTopBarText == null)
            {
                return;
            }

            int credits = _ffaState.Credits;
            int kills = _ffaState.Kills;
            int alive = _ffaState.AliveBots;
            int target = Mathf.Max(0, _ffaState.TargetBotCount >= 0 ? _ffaState.TargetBotCount : TacOpsMatchSettings.BotCount);
            BotDifficulty diff = _ffaState.Difficulty;

            TacOpsGameLoop liveLoop = TacOpsGameLoop.Instance;
            int killTarget = _ffaState.KillTarget > 0 ? _ffaState.KillTarget : TacOpsMatchSettings.FfaKillTarget;
            // The event already carries a consistent standings snapshot. Do not sort
            // all participants again for each individual label on every frame.
            int rank = Mathf.Max(1, _ffaState.PlayerRank);
            int participants = _ffaState.TotalParticipants > 0 ? _ffaState.TotalParticipants : target + 1;
            float timeRem = liveLoop != null
                ? liveLoop.MatchTimeRemainingSeconds
                : (_ffaState.TimeLimitSeconds > 0 ? _ffaState.MatchTimeRemainingSeconds : -1f);
            int timeSec = timeRem >= 0f ? Mathf.Max(0, Mathf.CeilToInt(timeRem)) : -1;

            if (!force
                && credits == _cachedFfaCredits
                && kills == _cachedFfaKills
                && alive == _cachedFfaAlive
                && target == _cachedFfaTarget
                && killTarget == _cachedFfaKillTarget
                && lastLeader == _ffaState.LeaderKills
                && rank == _cachedFfaRank
                && participants == _cachedFfaParticipants
                && timeSec == _cachedFfaTimerSec
                && diff == _cachedFfaDiff)
            {
                return;
            }

            _cachedFfaCredits = credits;
            _cachedFfaKills = kills;
            _cachedFfaAlive = alive;
            _cachedFfaTarget = target;
            _cachedFfaKillTarget = killTarget;
            _cachedFfaRank = rank;
            _cachedFfaParticipants = participants;
            _cachedFfaTimerSec = timeSec;
            _cachedFfaDiff = diff;

            UpdateScore(credits, kills, killTarget, rank, participants, timeSec);

            if (_objectiveSubText != null)
            {
                LocKey hintKey = target <= 0
                    ? LocKey.FfaObjectiveHintSoloPractice
                    : (TacOpsMatchSettings.IsFullArsenalUnlocked ? LocKey.FfaObjectiveHintFullArsenal : LocKey.FfaObjectiveHint);
                string hint = TacOpsLoc.Get(hintKey);
                if (_objectiveSubText.text != hint) _objectiveSubText.text = hint;
                _objectiveSubText.color = new Color(0.945f, 0.965f, 0.985f, 1.0f);
            }
        }

        private void RefreshWeaponSlotStrip()
        {
            if (_weaponSlotChips == null || _weaponSlotChips.Length == 0)
            {
                return;
            }

            // Phase 19: minimalist 3-slot loadout pills ([1] Primary, [2] Secondary, [3] Pistol)
            if (_weaponSlotChips.Length == LoadoutSlotRules.SlotCount)
            {
                bool hasLiveSlots = _weaponState.SlotPrimary.Occupied
                    || _weaponState.SlotSecondary.Occupied
                    || _weaponState.SlotPistol.Occupied;

                Color laserAccent = _reticleColorOption == ReticleColorOption.Green
                    ? TacOpsPalette.LaserBeamGreen
                    : TacOpsPalette.LaserBeamCrimson;

                for (int i = 0; i < LoadoutSlotRules.SlotCount; i++)
                {
                    LoadoutSlotHudEntry entry;
                    if (hasLiveSlots)
                    {
                        entry = _weaponState.GetLoadoutSlot(i);
                    }
                    else
                    {
                        WeaponId activeFallback = _hasWeaponState ? _weaponState.WeaponId : WeaponId.M1911;
                        bool isPistol = LoadoutSlotRules.IsPistolWeapon(activeFallback);
                        bool matchSlot = (isPistol && i == LoadoutSlotRules.PistolIndex)
                            || (!isPistol && i == LoadoutSlotRules.PrimaryIndex);
                        entry = matchSlot
                            ? new LoadoutSlotHudEntry
                            {
                                Occupied = true,
                                WeaponId = activeFallback,
                                AmmoInMag = _weaponState.AmmoInMag,
                                ReserveAmmo = _weaponState.ReserveAmmo,
                                HasLaserInstalled = _weaponState.HasLaserInstalled,
                                IsActive = true
                            }
                            : default;
                    }

                    bool isActive = entry.Occupied
                        && (entry.IsActive || (hasLiveSlots && _weaponState.ActiveLoadoutSlot == i));
                    ApplyThreeSlotChip(_weaponSlotChips[i], i + 1, entry, isActive, laserAccent);
                }
                return;
            }

            if (_weaponSlotChips.Length < 4)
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

        private static void ApplyThreeSlotChip(
            WeaponSlotChip chip,
            int displaySlotNum,
            in LoadoutSlotHudEntry entry,
            bool isActive,
            Color laserAccent)
        {
            if (chip == null) return;

            bool occupied = entry.Occupied && entry.WeaponId != WeaponId.None;
            if (chip.Group && chip.Group.gameObject.activeSelf != occupied)
                chip.Group.gameObject.SetActive(occupied);
            if (!occupied) return;
            if (chip.LabelText != null)
            {
                string code = TacOpsLoc.GetWeaponShortCode(entry.WeaponId);
                string label = $"<color=#CED6D7>{displaySlotNum}</color>   {code}";
                if (chip.LabelText.text != label) chip.LabelText.text = label;
                chip.LabelText.color = isActive ? EncoreUI.Gold : EncoreUI.Frost;
            }
            if (chip.Group) chip.Group.alpha = isActive ? 1f : .84f;
            if (chip.BgImage) chip.BgImage.color = EncoreUI.RGB(0x081015,.62f);
            if (chip.AccentImage) chip.AccentImage.color = isActive ? EncoreUI.Gold : Color.clear;

            if (chip.LaserDotImage != null)
            {
                bool showDot = occupied && entry.HasLaserInstalled;
                chip.LaserDotImage.enabled = showDot;
                if (showDot)
                {
                    chip.LaserDotImage.color = isActive
                        ? new Color(laserAccent.r, laserAccent.g, laserAccent.b, 0.96f)
                        : new Color(laserAccent.r, laserAccent.g, laserAccent.b, 0.62f);
                }
            }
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
                chip.Group.alpha = equipped ? 1.0f : (owned ? 0.82f : 0.30f);
            }

            if (chip.BgImage != null)
            {
                chip.BgImage.color = equipped
                    ? new Color(0.200f, 0.145f, 0.052f, 0.56f)
                    : (owned ? new Color(0.035f, 0.052f, 0.078f, 0.34f) : new Color(0.030f, 0.044f, 0.064f, 0.18f));
            }

            if (chip.AccentImage != null)
            {
                chip.AccentImage.color = equipped
                    ? TacOpsPalette.AccentAmber
                    : new Color(0f, 0f, 0f, 0f);
            }
        }

        // =========================================================================
        // Phase 17 / V13: Live [Tab] Scoreboard, Armory Quick-Buy, Custom Crosshair,
        // Near-Center Radial Reload Arc & Architectural Minimap Floorplan + Elevation
        // =========================================================================

        /// <summary>
        /// Editor/scene wiring helper allowing TacOpsBuildOptimizerV13 to bind baked top-down
        /// architectural floorplan sprites and exact world (minX, minZ, sizeX, sizeZ) bounds.
        /// </summary>
        public void ConfigureMinimapFloorplan(Sprite sprite, Vector4 worldBounds, string targetSceneName = null, bool setAsActiveSceneDefault = true)
        {
            if (setAsActiveSceneDefault)
            {
                _radarFloorplanSprite = sprite;
                _radarFloorplanWorldBounds = worldBounds;
            }

            if (!string.IsNullOrEmpty(targetSceneName))
            {
                if (TacOpsMapCatalog.IsBreachHouse(targetSceneName))
                {
                    _radarFloorplanBreachHouse = sprite;
                    _radarBoundsBreachHouse = worldBounds;
                }
                else if (TacOpsMapCatalog.IsHarborDepot(targetSceneName))
                {
                    _radarFloorplanHarborDepot = sprite;
                    _radarBoundsHarborDepot = worldBounds;
                }
                else if (TacOpsMapCatalog.IsKillhouse(targetSceneName))
                {
                    _radarFloorplanKillhouse = sprite;
                    _radarBoundsKillhouse = worldBounds;
                }
            }

            if (Application.isPlaying)
            {
                ResolveActiveMinimapFloorplan();
            }
        }

        private void EnsureV13HudElements()
        {
            CaptureCrosshairBaselines();
            EnsureRadialReloadArc();
            EnsureScoreboardBindings();
            EnsureRadarFloorplanAndChevrons();
        }

        private void CaptureCrosshairBaselines()
        {
            if (_crosshairBaselinesCaptured)
            {
                return;
            }
            _crosshairBaselinesCaptured = true;

            if (_crosshairRight != null && _crosshairRight.sizeDelta.x > 2f && _crosshairRight.sizeDelta.y > 0.5f)
            {
                _baseProngLengthPx = _crosshairRight.sizeDelta.x;
                _baseProngThicknessPx = _crosshairRight.sizeDelta.y;
            }
            else if (_crosshairTop != null && _crosshairTop.sizeDelta.x > 2f && _crosshairTop.sizeDelta.y > 0.5f)
            {
                _baseProngLengthPx = _crosshairTop.sizeDelta.x;
                _baseProngThicknessPx = _crosshairTop.sizeDelta.y;
            }

            if (_crosshairDotImg != null && _crosshairDotImg.rectTransform.sizeDelta.x > 1f)
            {
                _baseDotSizePx = _crosshairDotImg.rectTransform.sizeDelta.x;
            }
        }

        private void ApplyCrosshairSettingsFromData(in UserSettingsData settings)
        {
            _crosshairStyle = Mathf.Clamp(
                settings.CrosshairStyle,
                UserSettingsData.CrosshairStyleClassic,
                UserSettingsData.CrosshairStyleCompact);
            _crosshairThickness = Mathf.Clamp(
                settings.CrosshairThickness > 0.01f ? settings.CrosshairThickness : 1.0f,
                0.6f,
                1.8f);
            _crosshairOpacity = Mathf.Clamp(
                settings.CrosshairOpacity > 0.01f ? settings.CrosshairOpacity : 0.90f,
                0.25f,
                1.0f);
            _showRadialReloadArc = settings.ShowRadialReloadArc;
        }

        private void ApplyCustomCrosshairGeometry()
        {
            CaptureCrosshairBaselines();

            float thickness = Mathf.Clamp(_crosshairThickness, 0.6f, 1.8f);
            float prongLen = _crosshairStyle == UserSettingsData.CrosshairStyleCompact
                ? _baseProngLengthPx * 0.44f
                : _baseProngLengthPx * 0.66f;
            float prongThick = (_crosshairStyle == UserSettingsData.CrosshairStyleCompact
                ? _baseProngThicknessPx * 0.92f
                : _baseProngThicknessPx) * thickness;

            Vector2 prongSize = new Vector2(prongLen, prongThick);
            if (_crosshairTop != null) _crosshairTop.sizeDelta = prongSize;
            if (_crosshairBottom != null) _crosshairBottom.sizeDelta = prongSize;
            if (_crosshairLeft != null) _crosshairLeft.sizeDelta = prongSize;
            if (_crosshairRight != null) _crosshairRight.sizeDelta = prongSize;

            if (_crosshairDotImg != null)
            {
                float styleDotMult = _crosshairStyle == UserSettingsData.CrosshairStyleDot
                    ? 1.15f
                    : (_crosshairStyle == UserSettingsData.CrosshairStyleCompact ? 0.86f : 1.0f);
                float thickDotMult = Mathf.Lerp(0.80f, 1.35f, (thickness - 0.6f) / 1.2f);
                float dotPx = _baseDotSizePx * styleDotMult * thickDotMult * (_crosshairStyle == UserSettingsData.CrosshairStyleDot ? 1f : 0.84f);
                _crosshairDotImg.rectTransform.sizeDelta = new Vector2(dotPx, dotPx);
            }
        }

        private void EnsureRadialReloadArc()
        {
            if (_radialReloadBuilt)
            {
                return;
            }

            Transform parentTf = null;
            if (_hitmarkerRect != null && _hitmarkerRect.parent != null)
            {
                parentTf = _hitmarkerRect.parent;
            }
            else if (_crosshairGroup != null && _crosshairGroup.transform.parent != null)
            {
                parentTf = _crosshairGroup.transform.parent;
            }
            else if (_hudRootGroup != null)
            {
                parentTf = _hudRootGroup.transform;
            }
            if (parentTf == null)
            {
                return;
            }

            Transform existing = parentTf.Find("RadialReloadArc");
            GameObject rootGo;
            if (existing != null)
            {
                rootGo = existing.gameObject;
                _radialReloadRect = existing as RectTransform;
            }
            else
            {
                rootGo = new GameObject("RadialReloadArc", typeof(RectTransform), typeof(CanvasGroup));
                rootGo.transform.SetParent(parentTf, false);
                _radialReloadRect = (RectTransform)rootGo.transform;
                _radialReloadRect.anchorMin = new Vector2(0.5f, 0.5f);
                _radialReloadRect.anchorMax = new Vector2(0.5f, 0.5f);
                _radialReloadRect.pivot = new Vector2(0.5f, 0.5f);
                _radialReloadRect.anchoredPosition = Vector2.zero;
                _radialReloadRect.sizeDelta = new Vector2(48f, 48f);
                TacOpsLayers.SetLayerRecursively(rootGo, TacOpsLayers.UI);
            }

            _radialReloadGroup = rootGo.GetComponent<CanvasGroup>() ?? rootGo.AddComponent<CanvasGroup>();
            _radialReloadGroup.alpha = 0f;
            _radialReloadGroup.blocksRaycasts = false;
            _radialReloadGroup.interactable = false;

            Sprite ringSprite = GetOrCreateRadialReloadRingSprite();

            Transform bgTf = rootGo.transform.Find("Track");
            if (bgTf == null)
            {
                GameObject bgGo = new GameObject("Track", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                bgGo.transform.SetParent(rootGo.transform, false);
                bgTf = bgGo.transform;
                RectTransform bgRt = (RectTransform)bgTf;
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = Vector2.zero;
                bgRt.offsetMax = Vector2.zero;
            }
            _radialReloadBgImage = bgTf.GetComponent<UnityEngine.UI.Image>();
            _radialReloadBgImage.sprite = ringSprite;
            _radialReloadBgImage.type = UnityEngine.UI.Image.Type.Simple;
            _radialReloadBgImage.color = new Color(0.05f, 0.08f, 0.12f, 0.34f);
            _radialReloadBgImage.raycastTarget = false;

            Transform fillTf = rootGo.transform.Find("Fill");
            if (fillTf == null)
            {
                GameObject fillGo = new GameObject("Fill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                fillGo.transform.SetParent(rootGo.transform, false);
                fillTf = fillGo.transform;
                RectTransform fillRt = (RectTransform)fillTf;
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = Vector2.one;
                fillRt.offsetMin = Vector2.zero;
                fillRt.offsetMax = Vector2.zero;
            }
            _radialReloadFillImage = fillTf.GetComponent<UnityEngine.UI.Image>();
            _radialReloadFillImage.sprite = ringSprite;
            _radialReloadFillImage.type = UnityEngine.UI.Image.Type.Filled;
            _radialReloadFillImage.fillMethod = UnityEngine.UI.Image.FillMethod.Radial360;
            _radialReloadFillImage.fillOrigin = (int)UnityEngine.UI.Image.Origin360.Top;
            _radialReloadFillImage.fillClockwise = true;
            _radialReloadFillImage.fillAmount = 0f;
            _radialReloadFillImage.color = new Color(0.92f, 0.96f, 1.0f, 0.88f);
            _radialReloadFillImage.raycastTarget = false;

            rootGo.SetActive(false);
            _radialReloadBuilt = true;
        }

        private void UpdateRadialReloadArc(float dt, float udt)
        {
            if (!_radialReloadBuilt)
            {
                EnsureRadialReloadArc();
                if (!_radialReloadBuilt) return;
            }

            bool wantVisible = _showRadialReloadArc
                && _hasWeaponState
                && _weaponState.IsReloading
                && !_isArmoryOpen
                && !_isDeathOverlayActive
                && !(_hasFfaState && _ffaState.IsRespawning)
                && _scoreboardAlpha < 0.35f;

            float step = wantVisible ? (udt / 0.08f) : (udt / 0.11f);
            _radialReloadAlpha = Mathf.MoveTowards(_radialReloadAlpha, wantVisible ? 1f : 0f, step);

            if (_radialReloadAlpha <= 0.002f)
            {
                if (_radialReloadGroup.gameObject.activeSelf)
                {
                    _radialReloadGroup.alpha = 0f;
                    _radialReloadGroup.gameObject.SetActive(false);
                }
                return;
            }

            if (!_radialReloadGroup.gameObject.activeSelf)
            {
                _radialReloadGroup.gameObject.SetActive(true);
            }

            float opacity = Mathf.Clamp(_crosshairOpacity, 0.25f, 1.0f);
            _radialReloadGroup.alpha = _radialReloadAlpha * Mathf.Lerp(0.55f, 0.94f, (opacity - 0.25f) / 0.75f);

            float progress = Mathf.Clamp01(_weaponState.ReloadProgress);
            if (_radialReloadFillImage != null)
            {
                _radialReloadFillImage.fillAmount = progress;
                Color baseFill = new Color(0.93f, 0.97f, 1.0f, 0.92f);
                Color readyFill = EncoreUI.Gold;
                readyFill.a = 0.96f;
                float readyT = SmoothStepEdge(0.84f, 0.98f, progress);
                _radialReloadFillImage.color = Color.Lerp(baseFill, readyFill, readyT);
            }

            if (_radialReloadRect != null)
            {
                float targetDia = IsShotgunEquipped() ? 58f : Mathf.Clamp(_smoothedSpreadPx * 2f + 16f, 42f, 62f);
                float curDia = _radialReloadRect.sizeDelta.x;
                float nextDia = Mathf.Lerp(curDia, targetDia, 1f - Mathf.Exp(-14f * Mathf.Max(0.001f, dt)));
                _radialReloadRect.sizeDelta = new Vector2(nextDia, nextDia);
            }
        }

        private static Sprite GetOrCreateRadialReloadRingSprite()
        {
            if (s_ProceduralRadialReloadSprite != null && s_ProceduralRadialReloadTex != null)
            {
                return s_ProceduralRadialReloadSprite;
            }

            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_RadialReloadRing_128",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            const float invR = 1f / center;
            const float ringR = 0.84f;
            // ~2px razor-clean hairline core at 48px HUD diameter + subtle dark halo for daylight clarity
            const float coreHalf = 0.036f;
            const float haloHalf = 0.064f;
            const float aa = 0.022f;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - center) * invR;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) * invR;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float d = Mathf.Abs(r - ringR);

                    float core = 1f - SmoothStepEdge(coreHalf - aa * 0.5f, coreHalf + aa * 0.5f, d);
                    float halo = 1f - SmoothStepEdge(haloHalf - aa * 0.5f, haloHalf + aa * 0.5f, d);
                    float alpha = Mathf.Clamp01(Mathf.Max(core, halo * 0.48f));
                    if (alpha <= 0.002f)
                    {
                        pixels[row + x] = Color.clear;
                    }
                    else
                    {
                        float mix = Mathf.Clamp01(core / Mathf.Max(0.001f, alpha));
                        pixels[row + x] = new Color(
                            Mathf.Lerp(0.04f, 1.0f, mix),
                            Mathf.Lerp(0.06f, 1.0f, mix),
                            Mathf.Lerp(0.09f, 1.0f, mix),
                            alpha);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_ProceduralRadialReloadTex = tex;
            s_ProceduralRadialReloadSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0u,
                SpriteMeshType.FullRect);
            s_ProceduralRadialReloadSprite.name = "UI_RadialReloadRing_Runtime";
            return s_ProceduralRadialReloadSprite;
        }

        private void EnsureScoreboardBindings()
        {
            if (_scoreboardBound)
            {
                return;
            }

            Transform searchRoot = _hudRootGroup != null ? _hudRootGroup.transform : transform;
            Transform overlayTf = searchRoot.Find("ScoreboardOverlay");
            if (overlayTf == null && searchRoot != transform)
            {
                overlayTf = transform.Find("ScoreboardOverlay");
            }
            if (overlayTf == null)
            {
                return;
            }

            _scoreboardRoot = overlayTf.gameObject;
            _scoreboardGroup = _scoreboardRoot.GetComponent<CanvasGroup>() ?? _scoreboardRoot.AddComponent<CanvasGroup>();
            _scoreboardGroup.blocksRaycasts = false;
            _scoreboardGroup.interactable = false;
            _scoreboardGroup.alpha = 0f;
            _scoreboardRoot.SetActive(false);

            Transform cardTf = overlayTf.Find("ScoreboardCard");
            if (cardTf != null)
            {
                StyleStandings(cardTf);
                _scoreboardMapNameText = cardTf.Find("ScoreboardMapNameText")?.GetComponent<TMP_Text>();
                _scoreboardGoalText = cardTf.Find("ScoreboardGoalText")?.GetComponent<TMP_Text>();
                _scoreboardTimeText = cardTf.Find("ScoreboardTimeText")?.GetComponent<TMP_Text>();
                _scoreboardRankPillText = cardTf.Find("ScoreboardPlayerRankPill/ScoreboardPlayerRankText")?.GetComponent<TMP_Text>();

                Transform rowsTf = cardTf.Find("ScoreboardRows");
                if (rowsTf != null)
                {
                    for (int i = 0; i < MaxScoreboardRows; i++)
                    {
                        Transform rTf = rowsTf.Find($"ScoreboardRow_{i}");
                        if (rTf == null) continue;
                        _scoreboardRows[i] = new ScoreboardRowRef
                        {
                            Root = rTf.gameObject,
                            RowBg = rTf.GetComponent<UnityEngine.UI.Image>(),
                            RowAccent = rTf.Find("RowAccent")?.GetComponent<UnityEngine.UI.Image>(),
                            RankText = rTf.Find("RankText")?.GetComponent<TMP_Text>(),
                            AliveDot = rTf.Find("AliveDot")?.GetComponent<UnityEngine.UI.Image>(),
                            CallsignText = rTf.Find("CallsignText")?.GetComponent<TMP_Text>(),
                            WeaponIcon = rTf.Find("WeaponIcon")?.GetComponent<UnityEngine.UI.Image>(),
                            WeaponText = rTf.Find("WeaponText")?.GetComponent<TMP_Text>(),
                            KillsText = rTf.Find("KillsText")?.GetComponent<TMP_Text>(),
                            DeathsText = rTf.Find("DeathsText")?.GetComponent<TMP_Text>(),
                            KdText = rTf.Find("KdText")?.GetComponent<TMP_Text>(),
                            ScoreText = rTf.Find("ScoreText")?.GetComponent<TMP_Text>()
                        };
                    }
                }
            }

            _scoreboardBound = true;
            _scoreboardForceRefresh = true;
        }

        private void HideScoreboardImmediate()
        {
            _scoreboardAlpha = 0f;
            if (_scoreboardGroup != null)
            {
                _scoreboardGroup.alpha = 0f;
            }
            if (_scoreboardRoot != null && _scoreboardRoot.activeSelf)
            {
                _scoreboardRoot.SetActive(false);
            }
        }

        private TacOpsPlayerInput ResolvePlayerInput()
        {
            if (_cachedPlayerInput != null && _cachedPlayerInput.isActiveAndEnabled)
            {
                return _cachedPlayerInput;
            }
            if (Time.unscaledTime < _nextInputResolveTime)
            {
                return _cachedPlayerInput;
            }
            _nextInputResolveTime = Time.unscaledTime + 0.5f;
            _cachedPlayerInput = FindAnyObjectByType<TacOpsPlayerInput>();
            return _cachedPlayerInput;
        }

        private TacOpsShellController ResolveShellController()
        {
            if (_cachedShellController != null && _cachedShellController.isActiveAndEnabled)
            {
                return _cachedShellController;
            }
            if (Time.unscaledTime < _nextShellResolveTime)
            {
                return _cachedShellController;
            }
            _nextShellResolveTime = Time.unscaledTime + 0.5f;
            _cachedShellController = FindAnyObjectByType<TacOpsShellController>();
            return _cachedShellController;
        }

        private void UpdateScoreboardOverlay(float udt)
        {
            if (!_scoreboardBound)
            {
                EnsureScoreboardBindings();
                if (!_scoreboardBound) return;
            }

            TacOpsPlayerInput input = ResolvePlayerInput();
            bool held = input != null
                ? input.ScoreboardHeld
                : (Keyboard.current != null && Keyboard.current.tabKey.isPressed);
            bool wantOpen = !TacOpsMatchSettings.InRange && _currentGameState == GameState.Playing
                && !_isArmoryOpen
                && held;

            float fadeSpeed = wantOpen ? (udt / 0.08f) : (udt / 0.07f);
            _scoreboardAlpha = Mathf.MoveTowards(_scoreboardAlpha, wantOpen ? 1f : 0f, fadeSpeed);

            if (_scoreboardAlpha <= 0.002f)
            {
                if (_scoreboardRoot.activeSelf)
                {
                    _scoreboardGroup.alpha = 0f;
                    _scoreboardRoot.SetActive(false);
                }
                return;
            }

            bool justOpened = !_scoreboardRoot.activeSelf;
            if (justOpened)
            {
                _scoreboardRoot.SetActive(true);
                _scoreboardRoot.transform.SetAsLastSibling();
                _scoreboardRefreshTimer = 0f;
                RefreshScoreboardContents(force: true);
            }

            _scoreboardGroup.alpha = _scoreboardAlpha;

            _scoreboardRefreshTimer -= udt;
            if (_scoreboardForceRefresh || _scoreboardRefreshTimer <= 0f)
            {
                _scoreboardRefreshTimer = 0.12f;
                RefreshScoreboardContents(force: _scoreboardForceRefresh);
                _scoreboardForceRefresh = false;
            }
        }

        private void RefreshScoreboardContents(bool force)
        {
            if (!_scoreboardBound)
            {
                return;
            }

            GameLanguage lang = TacOpsLoc.CurrentLanguage;
            string sceneName = SceneManager.GetActiveScene().name;
            bool langChanged = force || lang != _sbCachedLang;

            if (_scoreboardMapNameText != null && (langChanged || !string.Equals(sceneName, _sbCachedMapScene, StringComparison.Ordinal)))
            {
                TacOpsMapCatalog.MapEntry map = TacOpsMapCatalog.FindBySceneName(sceneName);
                _scoreboardMapNameText.text = lang == GameLanguage.ZhCn ? map.DisplayNameZh : map.DisplayNameEn;
                _sbCachedMapScene = sceneName;
            }

            TacOpsGameLoop loop = TacOpsGameLoop.Instance;
            int count = 0;
            if (loop != null)
            {
                count = loop.GetFfaLeaderboard(_scoreboardBuffer);
            }
            else
            {
                _scoreboardBuffer.Clear();
            }

            int killTarget = _hasFfaState && _ffaState.KillTarget > 0
                ? _ffaState.KillTarget
                : TacOpsMatchSettings.FfaKillTarget;
            if (_scoreboardGoalText != null && (langChanged || killTarget != _sbCachedGoal))
            {
                _sbCachedGoal = killTarget;
                _scoreboardGoalText.text = killTarget > 0
                    ? TacOpsLoc.Format(LocKey.ScoreboardGoalKillsFormat, killTarget)
                    : TacOpsLoc.Get(LocKey.ScoreboardGoalEndless);
            }

            float timeRem = loop != null
                ? loop.MatchTimeRemainingSeconds
                : (_hasFfaState && _ffaState.TimeLimitSeconds > 0 ? _ffaState.MatchTimeRemainingSeconds : -1f);
            int timeSec = timeRem >= 0f ? Mathf.Max(0, Mathf.CeilToInt(timeRem)) : -1;
            if (_scoreboardTimeText != null && (langChanged || timeSec != _sbCachedTimeSec))
            {
                _sbCachedTimeSec = timeSec;
                if (timeSec >= 0)
                {
                    _scoreboardTimeText.text = TacOpsLoc.Format(LocKey.ScoreboardTimeLeftFormat, FormatMatchClock(timeSec));
                    _scoreboardTimeText.color = timeSec <= 30 ? TacOpsPalette.ThreatCrimson : EncoreUI.Gold;
                }
                else
                {
                    _scoreboardTimeText.text = TacOpsLoc.Get(LocKey.MatchOptionEndless);
                    _scoreboardTimeText.color = TacOpsPalette.HudTextMuted;
                }
            }

            int playerRank = loop != null && loop.PlayerRank > 0
                ? loop.PlayerRank
                : (_hasFfaState && _ffaState.PlayerRank > 0 ? _ffaState.PlayerRank : 1);
            int totalParticipants = loop != null && loop.TotalParticipants > 0
                ? loop.TotalParticipants
                : Mathf.Max(1, count > 0 ? count : (_hasFfaState ? _ffaState.TotalParticipants : 1));
            if (_scoreboardRankPillText != null && (langChanged || playerRank != _sbCachedPlayerRank || totalParticipants != _sbCachedParticipants))
            {
                _sbCachedPlayerRank = playerRank;
                _sbCachedParticipants = totalParticipants;
                _scoreboardRankPillText.text = TacOpsLoc.Format(LocKey.ScoreboardPlayerRankFormat, playerRank, totalParticipants);
            }

            _sbCachedLang = lang;

            Color evenBg = Color.clear;
            Color oddBg = EncoreUI.RGB(0x8997A2,.045f);
            Color playerBg = EncoreUI.RGB(0x344031);
            Color leaderAccent = EncoreUI.Gold;
            Color botAccent = Color.clear;
            Color deadDot = EncoreUI.RGB(0x616B71);
            Color aliveBotDot = EncoreUI.Soft;

            int clampedCount = Mathf.Min(count, MaxScoreboardRows);
            FitStandings(clampedCount);
            for (int i = 0; i < MaxScoreboardRows; i++)
            {
                ScoreboardRowRef row = _scoreboardRows[i];
                if (row == null || row.Root == null) continue;

                if (i >= clampedCount)
                {
                    if (row.Root.activeSelf)
                    {
                        row.Root.SetActive(false);
                    }
                    continue;
                }

                if (!row.Root.activeSelf)
                {
                    row.Root.SetActive(true);
                }

                FfaStandingEntry entry = _scoreboardBuffer[i];
                int displayRank = entry.Rank > 0 ? entry.Rank : (i + 1);
                bool styleDirty = langChanged
                    || !row.CachedHasStyle
                    || row.CachedIsPlayer != entry.IsPlayer
                    || row.CachedIsAlive != entry.IsAlive
                    || row.CachedRank != displayRank;

                if (styleDirty)
                {
                    if (row.RowBg != null)
                    {
                        row.RowBg.color = entry.IsPlayer ? playerBg : ((i & 1) == 0 ? evenBg : oddBg);
                    }
                    if (row.RowAccent != null)
                    {
                        row.RowAccent.color = entry.IsPlayer
                            ? EncoreUI.Gold
                            : (displayRank == 1 ? leaderAccent : botAccent);
                    }
                    if (row.AliveDot != null)
                    {
                        row.AliveDot.color = !entry.IsAlive
                            ? deadDot
                            : (entry.IsPlayer ? EncoreUI.Gold : (displayRank == 1 ? leaderAccent : aliveBotDot));
                    }

                    Color primaryText = entry.IsPlayer
                        ? new Color(0.95f, 0.99f, 1.0f, 1f)
                        : (entry.IsAlive ? TacOpsPalette.HudTextPrimary : new Color(0.58f, 0.64f, 0.72f, 0.72f));
                    Color secondaryText = entry.IsAlive
                        ? new Color(0.80f, 0.87f, 0.94f, 0.95f)
                        : new Color(0.52f, 0.58f, 0.66f, 0.68f);

                    if (row.RankText != null) row.RankText.color = displayRank == 1 ? leaderAccent : primaryText;
                    if (row.CallsignText != null) row.CallsignText.color = entry.IsPlayer ? EncoreUI.Gold : primaryText;
                    if (row.WeaponText != null) row.WeaponText.color = secondaryText;
                    if (row.WeaponIcon != null) row.WeaponIcon.color = entry.IsAlive ? new Color(0.90f, 0.94f, 0.98f, 0.90f) : new Color(0.54f, 0.59f, 0.66f, 0.52f);
                    if (row.KillsText != null) row.KillsText.color = primaryText;
                    if (row.KdText != null) row.KdText.color = secondaryText;
                    if (row.ScoreText != null) row.ScoreText.color = entry.IsPlayer ? EncoreUI.Gold : primaryText;

                    row.CachedIsPlayer = entry.IsPlayer;
                    row.CachedIsAlive = entry.IsAlive;
                    row.CachedHasStyle = true;
                }

                if (row.RankText != null && (force || row.CachedRank != displayRank))
                {
                    row.CachedRank = displayRank;
                    row.RankText.SetText("#{0}", displayRank);
                }

                string rawCallsign = string.IsNullOrEmpty(entry.Callsign) ? "--" : entry.Callsign;
                if (row.CallsignText != null && (langChanged || !string.Equals(row.CachedCallsign, rawCallsign, StringComparison.Ordinal)))
                {
                    row.CachedCallsign = rawCallsign;
                    row.CallsignText.text = entry.IsPlayer
                        ? $"{rawCallsign} [{TacOpsLoc.Get(LocKey.ScoreboardPlayerYouTag)}]"
                        : rawCallsign;
                }

                if (force || row.CachedWeaponId != entry.CurrentWeaponId)
                {
                    row.CachedWeaponId = entry.CurrentWeaponId;
                    if (row.WeaponIcon != null && _assets != null)
                    {
                        Sprite wSprite = _assets.GetWeaponSprite(entry.CurrentWeaponId);
                        row.WeaponIcon.sprite = wSprite;
                        row.WeaponIcon.enabled = wSprite != null;
                    }
                    if (row.WeaponText != null)
                    {
                        row.WeaponText.text = TacOpsLoc.GetWeaponShortCode(entry.CurrentWeaponId);
                    }
                }

                if (row.KillsText != null && (force || row.CachedKills != entry.Kills))
                {
                    row.CachedKills = entry.Kills;
                    row.KillsText.SetText("{0}", entry.Kills);
                }

                if (row.DeathsText != null && (force || row.CachedDeaths != entry.Deaths))
                {
                    row.CachedDeaths = entry.Deaths;
                    row.DeathsText.SetText("{0}", entry.Deaths);
                }

                float kd = entry.KdRatio;
                int kdHundredths = Mathf.RoundToInt(kd * 100f);
                if (row.KdText != null && (force || row.CachedKdHundredths != kdHundredths))
                {
                    row.CachedKdHundredths = kdHundredths;
                    row.KdText.SetText("{0:2}", kd);
                }

                if (row.ScoreText != null && (force || row.CachedScore != entry.Score))
                {
                    row.CachedScore = entry.Score;
                    row.ScoreText.SetText("{0}", entry.Score);
                }
            }
        }

        private void TickFfaTopBarClock()
        {
            if (!_hasFfaState || TacOpsMatchSettings.IsKillhouseClearMode || TacOpsMatchSettings.IsCircuit)
            {
                return;
            }
            TacOpsGameLoop loop = TacOpsGameLoop.Instance;
            if (loop == null)
            {
                return;
            }
            float rem = loop.MatchTimeRemainingSeconds;
            int sec = rem >= 0f ? Mathf.Max(0, Mathf.CeilToInt(rem)) : -1;
            if (sec != _cachedFfaTimerSec)
            {
                RefreshFfaTopBar(force: false);
            }
        }

        private void UpdateArmoryQuickBuyHotkeys()
        {
            if (!_isArmoryOpen || _currentGameState != GameState.Playing || !Application.isFocused)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            IArmoryShopController shop = TacOpsServices.ArmoryShop;
            if (shop != null && !shop.IsShopOpen)
            {
                return;
            }

            ArmoryItemId itemId;
            WeaponId equipWeapon = WeaponId.None;
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.AmmoAndGrenades;
            }
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.HandCannonHc50;
                equipWeapon = WeaponId.HC50;
            }
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.SmgPdw7;
                equipWeapon = WeaponId.MP7;
            }
            else if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.ShotgunB12;
                equipWeapon = WeaponId.M870;
            }
            else if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.CarbineVx4;
                equipWeapon = WeaponId.M4A1;
            }
            else if (kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.HeavyRifleKr76;
                equipWeapon = WeaponId.KR76;
            }
            else if (kb.digit7Key.wasPressedThisFrame || kb.numpad7Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.LmgMg55;
                equipWeapon = WeaponId.MG55;
            }
            else if (kb.digit8Key.wasPressedThisFrame || kb.numpad8Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.SniperSr7;
                equipWeapon = WeaponId.SR7;
            }
            else if (kb.digit9Key.wasPressedThisFrame || kb.numpad9Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.ShotgunChigurh;
                equipWeapon = WeaponId.Chigurh;
            }
            else if (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame)
            {
                itemId = ArmoryItemId.SniperOryx;
                equipWeapon = WeaponId.Oryx;
            }
            else
            {
                return;
            }

            // TacOpsShellController routes [1]-[8] quick-buy + 3-slot swap + feedback banner whenever active.
            // Execute TryPurchase directly here only when ShellController is absent/inactive to avoid double-triggering.
            TacOpsShellController shell = ResolveShellController();
            if (shell == null || !shell.isActiveAndEnabled)
            {
                if (shop != null && shop.TryPurchase(itemId, out _))
                {
                    TacOpsServices.Audio?.PlayUI(SoundEventId.ResupplyPickup, 0.92f);
                }
            }
            _ = equipWeapon;
        }

        private void EnsureRadarFloorplanAndChevrons()
        {
            if (!_radarFloorplanBuilt && _radarSweepRect != null && _radarSweepRect.parent is RectTransform radarRoot)
            {
                Transform existingClip = radarRoot.Find("RadarFloorplanClip");
                GameObject clipGo;
                if (existingClip != null)
                {
                    clipGo = existingClip.gameObject;
                    _radarFloorplanClip = (RectTransform)existingClip;
                }
                else
                {
                    clipGo = new GameObject("RadarFloorplanClip", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Mask));
                    clipGo.transform.SetParent(radarRoot, false);
                    _radarFloorplanClip = (RectTransform)clipGo.transform;
                    _radarFloorplanClip.anchorMin = Vector2.zero;
                    _radarFloorplanClip.anchorMax = Vector2.one;
                    _radarFloorplanClip.offsetMin = new Vector2(6f, 6f);
                    _radarFloorplanClip.offsetMax = new Vector2(-6f, -6f);
                    // Sit right above RadarRing (index 0) and cleanly behind RadarSweep & RadarBlips
                    int sweepIdx = _radarSweepRect.GetSiblingIndex();
                    _radarFloorplanClip.SetSiblingIndex(Mathf.Max(0, sweepIdx));
                    TacOpsLayers.SetLayerRecursively(clipGo, TacOpsLayers.UI);
                }

                UnityEngine.UI.Image maskImg = clipGo.GetComponent<UnityEngine.UI.Image>();
                maskImg.sprite = GetOrCreateRadarCircleMaskSprite();
                maskImg.color = Color.white;
                maskImg.raycastTarget = false;

                UnityEngine.UI.Mask maskComp = clipGo.GetComponent<UnityEngine.UI.Mask>();
                maskComp.showMaskGraphic = false;

                Transform pivotTf = clipGo.transform.Find("RadarFloorplanPivot");
                if (pivotTf == null)
                {
                    GameObject pivotGo = new GameObject("RadarFloorplanPivot", typeof(RectTransform));
                    pivotGo.transform.SetParent(clipGo.transform, false);
                    pivotTf = pivotGo.transform;
                }
                _radarFloorplanPivot = (RectTransform)pivotTf;
                _radarFloorplanPivot.anchorMin = new Vector2(0.5f, 0.5f);
                _radarFloorplanPivot.anchorMax = new Vector2(0.5f, 0.5f);
                _radarFloorplanPivot.pivot = new Vector2(0.5f, 0.5f);
                _radarFloorplanPivot.anchoredPosition = Vector2.zero;
                _radarFloorplanPivot.sizeDelta = Vector2.zero;

                Transform imgTf = pivotTf.Find("RadarFloorplanImage");
                if (imgTf == null)
                {
                    GameObject imgGo = new GameObject("RadarFloorplanImage", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                    imgGo.transform.SetParent(pivotTf, false);
                    imgTf = imgGo.transform;
                }
                RectTransform imgRt = (RectTransform)imgTf;
                imgRt.anchorMin = new Vector2(0.5f, 0.5f);
                imgRt.anchorMax = new Vector2(0.5f, 0.5f);
                imgRt.pivot = new Vector2(0.5f, 0.5f);
                _radarFloorplanImage = imgTf.GetComponent<UnityEngine.UI.Image>();
                _radarFloorplanImage.color = _radarFloorplanTint;
                _radarFloorplanImage.preserveAspect = false;
                _radarFloorplanImage.raycastTarget = false;

                clipGo.SetActive(false);
                _radarFloorplanBuilt = true;
            }

            if (_radarBlipImages != null && _radarBlipImages.Length > 0 && _radarElevChevrons.Length != _radarBlipImages.Length)
            {
                _radarElevChevrons = new UnityEngine.UI.Image[_radarBlipImages.Length];
                Sprite chevronSprite = GetOrCreateElevChevronSprite();
                for (int i = 0; i < _radarBlipImages.Length; i++)
                {
                    UnityEngine.UI.Image blip = _radarBlipImages[i];
                    if (blip == null) continue;

                    Transform existing = blip.transform.Find("ElevChevron");
                    GameObject go;
                    if (existing != null)
                    {
                        go = existing.gameObject;
                    }
                    else
                    {
                        go = new GameObject("ElevChevron", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                        go.transform.SetParent(blip.transform, false);
                        RectTransform rt = (RectTransform)go.transform;
                        rt.anchorMin = new Vector2(0.5f, 0.5f);
                        rt.anchorMax = new Vector2(0.5f, 0.5f);
                        rt.pivot = new Vector2(0.5f, 0.5f);
                        rt.sizeDelta = new Vector2(7f, 5f);
                        TacOpsLayers.SetLayerRecursively(go, TacOpsLayers.UI);
                    }

                    UnityEngine.UI.Image chevImg = go.GetComponent<UnityEngine.UI.Image>();
                    chevImg.sprite = chevronSprite;
                    chevImg.raycastTarget = false;
                    chevImg.enabled = false;
                    _radarElevChevrons[i] = chevImg;
                }
            }
        }

        private void ResolveActiveMinimapFloorplan()
        {
            if (!_radarFloorplanBuilt)
            {
                EnsureRadarFloorplanAndChevrons();
            }

            string sceneName = SceneManager.GetActiveScene().name;
            Sprite chosen = null;
            Vector4 bounds = Vector4.zero;

            if (TacOpsMapCatalog.IsHarborDepot(sceneName) && _radarFloorplanHarborDepot != null)
            {
                chosen = _radarFloorplanHarborDepot;
                bounds = _radarBoundsHarborDepot;
            }
            else if (TacOpsMapCatalog.IsBreachHouse(sceneName) && _radarFloorplanBreachHouse != null)
            {
                chosen = _radarFloorplanBreachHouse;
                bounds = _radarBoundsBreachHouse;
            }
            else if (TacOpsMapCatalog.IsKillhouse(sceneName) && _radarFloorplanKillhouse != null)
            {
                chosen = _radarFloorplanKillhouse;
                bounds = _radarBoundsKillhouse;
            }

            if (chosen == null && _radarFloorplanSprite != null)
            {
                chosen = _radarFloorplanSprite;
                bounds = _radarFloorplanWorldBounds;
            }

            _activeFloorplanSprite = chosen;
            _activeFloorplanBounds = bounds;

            if (_radarFloorplanClip != null && _radarFloorplanImage != null)
            {
                bool valid = _activeFloorplanSprite != null && _activeFloorplanBounds.z > 1f && _activeFloorplanBounds.w > 1f;
                _radarFloorplanImage.sprite = valid ? _activeFloorplanSprite : null;
                _radarFloorplanImage.color = _radarFloorplanTint;
                _radarFloorplanClip.gameObject.SetActive(valid);
            }
        }

        private void UpdateRadarFloorplanTransform(float headingDeg, Vector3 playerPos)
        {
            if (!_radarFloorplanBuilt || _activeFloorplanSprite == null || _radarFloorplanClip == null || !_radarFloorplanClip.gameObject.activeSelf)
            {
                return;
            }

            // Switch only on a landing or a ramp. Hysteresis avoids a floor
            // flash when the player jumps, takes a step or rides a camera bob.
            if (_radarUpper && _radarRunner && _radarRunner.IsGrounded)
            {
                float feet = _radarRunner.transform.position.y;
                _viewingUpper = feet > (_viewingUpper ? 2.48f : 2.96f);
                var plan = _viewingUpper ? _radarUpper : _activeFloorplanSprite;
                if (_radarFloorplanImage.sprite != plan) _radarFloorplanImage.sprite = plan;
            }
            float sizeX = _activeFloorplanBounds.z;
            float sizeZ = _activeFloorplanBounds.w;
            if (sizeX <= 1f || sizeZ <= 1f)
            {
                return;
            }

            float pxPerMeter = _radarRadiusPixels / Mathf.Max(1f, _radarRangeMeters);
            float centerX = _activeFloorplanBounds.x + sizeX * 0.5f;
            float centerZ = _activeFloorplanBounds.y + sizeZ * 0.5f;

            // Player-facing-up radar rotates world XZ by +headingDeg around Z (matches PlaceRadarBlip rotation!)
            _radarFloorplanPivot.localRotation = Quaternion.Euler(0f, 0f, headingDeg);
            RectTransform imgRt = _radarFloorplanImage.rectTransform;
            imgRt.sizeDelta = new Vector2(sizeX * pxPerMeter, sizeZ * pxPerMeter);
            imgRt.anchoredPosition = new Vector2((centerX - playerPos.x) * pxPerMeter, (centerZ - playerPos.z) * pxPerMeter);
        }

        private void UpdateRadarBlipElevationChevron(
            int slotIndex,
            float deltaY,
            bool isHostile,
            bool isObjective,
            Color blipColor,
            float parentScale)
        {
            if (slotIndex < 0 || slotIndex >= _radarElevChevrons.Length)
            {
                return;
            }

            UnityEngine.UI.Image chev = _radarElevChevrons[slotIndex];
            if (chev == null)
            {
                return;
            }

            if ((!isHostile && !isObjective) || Mathf.Abs(deltaY) <= RadarElevationThresholdMeters)
            {
                if (chev.enabled) chev.enabled = false;
                return;
            }

            bool isAbove = deltaY > 0f;
            chev.enabled = true;
            float invParent = 1f / Mathf.Max(0.55f, parentScale);
            RectTransform rt = chev.rectTransform;
            rt.localScale = new Vector3(invParent, invParent, 1f);
            rt.anchoredPosition = new Vector2(0f, (isAbove ? 7.4f : -7.4f) * invParent);
            rt.localRotation = isAbove ? Quaternion.identity : Quaternion.Euler(0f, 0f, 180f);
            chev.color = isAbove
                ? Color.Lerp(blipColor, new Color(1.0f, 0.94f, 0.68f, 1f), 0.42f)
                : Color.Lerp(blipColor, new Color(0.72f, 0.84f, 0.96f, 0.88f), 0.36f);
        }

        private static Sprite GetOrCreateRadarCircleMaskSprite()
        {
            if (s_ProceduralRadarMaskSprite != null && s_ProceduralRadarMaskTex != null)
            {
                return s_ProceduralRadarMaskSprite;
            }

            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TacOps_RadarCircleMask_128",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            const float invR = 1f / center;
            for (int y = 0; y < size; y++)
            {
                float dy = (y - center) * invR;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) * invR;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 1f - SmoothStepEdge(0.955f, 0.995f, r);
                    pixels[row + x] = a > 0.01f ? new Color(1f, 1f, 1f, a) : Color.clear;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_ProceduralRadarMaskTex = tex;
            s_ProceduralRadarMaskSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            s_ProceduralRadarMaskSprite.name = "UI_RadarCircleMask_Runtime";
            return s_ProceduralRadarMaskSprite;
        }

        private static Sprite GetOrCreateElevChevronSprite()
        {
            if (s_ProceduralElevChevronSprite != null && s_ProceduralElevChevronTex != null)
            {
                return s_ProceduralElevChevronSprite;
            }

            const int w = 24;
            const int h = 18;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "TacOps_RadarElevChevron_24x18",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h; // 0 = bottom, 1 = apex top
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs(((x + 0.5f) / w) * 2f - 1f); // 0 = center, 1 = edge
                    float triEdge = (1f - v) * 0.92f;
                    bool inBottom = v >= 0.14f && v <= 0.92f;
                    float inside = inBottom ? (1f - SmoothStepEdge(triEdge - 0.10f, triEdge + 0.08f, u)) : 0f;
                    float outline = (v >= 0.06f && v <= 0.98f)
                        ? (1f - SmoothStepEdge(triEdge + 0.04f, triEdge + 0.22f, u))
                        : 0f;
                    float a = Mathf.Clamp01(Mathf.Max(inside, outline * 0.65f));
                    if (a <= 0.01f)
                    {
                        pixels[row + x] = Color.clear;
                    }
                    else
                    {
                        float mix = Mathf.Clamp01(inside / Mathf.Max(0.001f, a));
                        pixels[row + x] = new Color(
                            Mathf.Lerp(0.03f, 1f, mix),
                            Mathf.Lerp(0.05f, 1f, mix),
                            Mathf.Lerp(0.08f, 1f, mix),
                            a);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            s_ProceduralElevChevronTex = tex;
            s_ProceduralElevChevronSprite = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
            s_ProceduralElevChevronSprite.name = "UI_RadarElevChevron_Runtime";
            return s_ProceduralElevChevronSprite;
        }

        private static string FormatMatchClock(int totalSeconds)
        {
            int clamped = Mathf.Max(0, totalSeconds);
            int mins = clamped / 60;
            int secs = clamped % 60;
            return $"{mins:00}:{secs:00}";
        }



        // =========================================================================
        // Overhaul v3.0: 3D World-Space Armory Waypoints & Killhouse Tactical Clear HUD
        // =========================================================================

        private void EnsureV30HudElements()
        {
            if (_v30HudBuilt)
            {
                return;
            }
            _v30HudBuilt = true;

            Transform hudRoot = _hudRootGroup != null ? _hudRootGroup.transform : transform;
            _hudCanvasRect = hudRoot as RectTransform ?? transform as RectTransform;
            TMP_FontAsset font = ResolveHudFont();
            Sprite barSprite = _assets != null ? _assets.BarTac : null;

            // 1. 3D World-Space Armory Waypoints Container (placed behind crosshair/overlays)
            if (_armoryWaypointsContainer == null)
            {
                GameObject wpContainerGo = new GameObject("ArmoryWaypointsContainer", typeof(RectTransform));
                wpContainerGo.transform.SetParent(hudRoot, false);
                wpContainerGo.transform.SetAsFirstSibling();
                _armoryWaypointsContainer = (RectTransform)wpContainerGo.transform;
                _armoryWaypointsContainer.anchorMin = Vector2.zero;
                _armoryWaypointsContainer.anchorMax = Vector2.one;
                _armoryWaypointsContainer.offsetMin = Vector2.zero;
                _armoryWaypointsContainer.offsetMax = Vector2.zero;

                _armoryWaypoints = new ArmoryWaypointMarker[MaxArmoryWaypoints];
                for (int i = 0; i < MaxArmoryWaypoints; i++)
                {
                    GameObject itemGo = new GameObject($"ArmoryWaypoint_{i}", typeof(RectTransform), typeof(CanvasGroup));
                    itemGo.transform.SetParent(_armoryWaypointsContainer, false);
                    RectTransform rt = (RectTransform)itemGo.transform;
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = new Vector2(146f, 48f);

                    CanvasGroup cg = itemGo.GetComponent<CanvasGroup>();
                    cg.alpha = 0f;
                    cg.blocksRaycasts = false;
                    cg.interactable = false;

                    // Crisp rotated tactical diamond above the station
                    GameObject diaGo = new GameObject("Diamond", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                    diaGo.transform.SetParent(rt, false);
                    RectTransform diaRt = (RectTransform)diaGo.transform;
                    diaRt.anchorMin = new Vector2(0.5f, 0f);
                    diaRt.anchorMax = new Vector2(0.5f, 0f);
                    diaRt.pivot = new Vector2(0.5f, 0.5f);
                    diaRt.anchoredPosition = new Vector2(0f, 8f);
                    diaRt.sizeDelta = new Vector2(13f, 13f);
                    diaRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    UnityEngine.UI.Image diaImg = diaGo.GetComponent<UnityEngine.UI.Image>();
                    diaImg.color = TacOpsPalette.FriendlyCyan;
                    diaImg.raycastTarget = false;
                    UnityEngine.UI.Outline diaOl = diaGo.AddComponent<UnityEngine.UI.Outline>();
                    diaOl.effectColor = new Color(0.015f, 0.025f, 0.045f, 0.95f);
                    diaOl.effectDistance = new Vector2(1.4f, -1.4f);

                    // Dark high-contrast pill badge above diamond
                    GameObject pillGo = new GameObject("BadgePill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                    pillGo.transform.SetParent(rt, false);
                    RectTransform pillRt = (RectTransform)pillGo.transform;
                    pillRt.anchorMin = new Vector2(0.5f, 1f);
                    pillRt.anchorMax = new Vector2(0.5f, 1f);
                    pillRt.pivot = new Vector2(0.5f, 1f);
                    pillRt.anchoredPosition = Vector2.zero;
                    pillRt.sizeDelta = new Vector2(142f, 24f);
                    UnityEngine.UI.Image pillBg = pillGo.GetComponent<UnityEngine.UI.Image>();
                    pillBg.sprite = barSprite;
                    pillBg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                    pillBg.color = new Color(0.024f, 0.044f, 0.072f, 0.86f);
                    pillBg.raycastTarget = false;

                    GameObject topAccGo = new GameObject("TopAccent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                    topAccGo.transform.SetParent(pillRt, false);
                    RectTransform accRt = (RectTransform)topAccGo.transform;
                    accRt.anchorMin = new Vector2(0f, 1f);
                    accRt.anchorMax = new Vector2(1f, 1f);
                    accRt.pivot = new Vector2(0.5f, 1f);
                    accRt.anchoredPosition = Vector2.zero;
                    accRt.sizeDelta = new Vector2(0f, 2f);
                    UnityEngine.UI.Image topAcc = topAccGo.GetComponent<UnityEngine.UI.Image>();
                    topAcc.color = TacOpsPalette.FriendlyCyan;
                    topAcc.raycastTarget = false;

                    GameObject lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                    lblGo.transform.SetParent(pillRt, false);
                    RectTransform lblRt = (RectTransform)lblGo.transform;
                    lblRt.anchorMin = Vector2.zero;
                    lblRt.anchorMax = Vector2.one;
                    lblRt.offsetMin = new Vector2(6f, 0f);
                    lblRt.offsetMax = new Vector2(-6f, 0f);
                    TextMeshProUGUI lblTmp = lblGo.GetComponent<TextMeshProUGUI>();
                    if (font != null) lblTmp.font = font;
                    lblTmp.fontSize = 13f;
                    lblTmp.fontStyle = FontStyles.Bold;
                    lblTmp.color = new Color(0.94f, 0.98f, 1.00f, 1f);
                    lblTmp.alignment = TextAlignmentOptions.Center;
                    lblTmp.textWrappingMode = TextWrappingModes.NoWrap;
                    lblTmp.enableAutoSizing = true;
                    lblTmp.fontSizeMin = 10.5f;
                    lblTmp.fontSizeMax = 13.5f;
                    lblTmp.raycastTarget = false;

                    itemGo.SetActive(false);
                    _armoryWaypoints[i] = new ArmoryWaypointMarker
                    {
                        Root = rt,
                        Group = cg,
                        DiamondImg = diaImg,
                        PillBg = pillBg,
                        TopAccent = topAcc,
                        LabelText = lblTmp
                    };
                }

                TacOpsLayers.SetLayerRecursively(wpContainerGo, TacOpsLayers.UI);
            }

            // 2. Killhouse Tactical Clear HUD (top-center millisecond timer, pace bar, counters & delta popups)
            if (_killhouseClearRoot == null)
            {
                GameObject rootGo = new GameObject("KillhouseClearHudRoot", typeof(RectTransform));
                rootGo.transform.SetParent(hudRoot, false);
                RectTransform rootRt = (RectTransform)rootGo.transform;
                rootRt.anchorMin = new Vector2(0.5f, 1f);
                rootRt.anchorMax = new Vector2(0.5f, 1f);
                rootRt.pivot = new Vector2(0.5f, 1f);
                rootRt.anchoredPosition = new Vector2(0f, -54f);
                rootRt.sizeDelta = new Vector2(490f, 118f);
                _killhouseClearRoot = rootGo;

                // Main timer backdrop card
                GameObject cardGo = new GameObject("ClearTimerCard", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                cardGo.transform.SetParent(rootRt, false);
                RectTransform cardRt = (RectTransform)cardGo.transform;
                cardRt.anchorMin = new Vector2(0.5f, 1f);
                cardRt.anchorMax = new Vector2(0.5f, 1f);
                cardRt.pivot = new Vector2(0.5f, 1f);
                cardRt.anchoredPosition = Vector2.zero;
                cardRt.sizeDelta = new Vector2(364f, 52f);
                UnityEngine.UI.Image cardBg = cardGo.GetComponent<UnityEngine.UI.Image>();
                cardBg.sprite = barSprite;
                cardBg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                cardBg.color = new Color(0.022f, 0.038f, 0.064f, 0.88f);
                cardBg.raycastTarget = false;

                GameObject cardTop = new GameObject("TopAccent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                cardTop.transform.SetParent(cardRt, false);
                RectTransform cardTopRt = (RectTransform)cardTop.transform;
                cardTopRt.anchorMin = new Vector2(0f, 1f);
                cardTopRt.anchorMax = new Vector2(1f, 1f);
                cardTopRt.pivot = new Vector2(0.5f, 1f);
                cardTopRt.anchoredPosition = Vector2.zero;
                cardTopRt.sizeDelta = new Vector2(0f, 3f);
                UnityEngine.UI.Image cardTopImg = cardTop.GetComponent<UnityEngine.UI.Image>();
                cardTopImg.color = TacOpsPalette.AccentAmber;
                cardTopImg.raycastTarget = false;

                _clearBadgeText = CreateRuntimeClearTmp(cardRt, "ClearBadge", font, 12.5f, TacOpsPalette.AccentAmber, TextAlignmentOptions.MidlineLeft);
                _clearBadgeText.fontStyle = FontStyles.Bold;
                RectTransform cbRt = _clearBadgeText.rectTransform;
                cbRt.anchorMin = new Vector2(0f, 0.5f);
                cbRt.anchorMax = new Vector2(0f, 0.5f);
                cbRt.pivot = new Vector2(0f, 0.5f);
                cbRt.anchoredPosition = new Vector2(14f, 0f);
                cbRt.sizeDelta = new Vector2(96f, 26f);

                _clearTimerText = CreateRuntimeClearTmp(cardRt, "ClearTimer", font, 32f, new Color(0.96f, 0.98f, 1f, 1f), TextAlignmentOptions.Center);
                _clearTimerText.fontStyle = FontStyles.Bold;
                _clearTimerText.characterSpacing = 1.6f;
                RectTransform ctRt = _clearTimerText.rectTransform;
                ctRt.anchorMin = new Vector2(0.5f, 0.5f);
                ctRt.anchorMax = new Vector2(0.5f, 0.5f);
                ctRt.pivot = new Vector2(0.5f, 0.5f);
                ctRt.anchoredPosition = new Vector2(6f, -1f);
                ctRt.sizeDelta = new Vector2(174f, 42f);

                // Live S/A/B pace grade badge
                GameObject gradeGo = new GameObject("ClearGradePill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                gradeGo.transform.SetParent(cardRt, false);
                RectTransform gRt = (RectTransform)gradeGo.transform;
                gRt.anchorMin = new Vector2(1f, 0.5f);
                gRt.anchorMax = new Vector2(1f, 0.5f);
                gRt.pivot = new Vector2(1f, 0.5f);
                gRt.anchoredPosition = new Vector2(-10f, 0f);
                gRt.sizeDelta = new Vector2(44f, 34f);
                _clearGradeBg = gradeGo.GetComponent<UnityEngine.UI.Image>();
                _clearGradeBg.sprite = barSprite;
                _clearGradeBg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                _clearGradeBg.color = new Color(0.24f, 0.18f, 0.04f, 0.94f);
                _clearGradeBg.raycastTarget = false;

                _clearGradeText = CreateRuntimeClearTmp(gRt, "GradeText", font, 22f, TacOpsPalette.AccentAmber, TextAlignmentOptions.Center);
                _clearGradeText.fontStyle = FontStyles.Bold;
                _clearGradeText.rectTransform.anchorMin = Vector2.zero;
                _clearGradeText.rectTransform.anchorMax = Vector2.one;
                _clearGradeText.rectTransform.offsetMin = Vector2.zero;
                _clearGradeText.rectTransform.offsetMax = Vector2.zero;

                // S/A/B Par-Time Pace Bar right under the timer
                GameObject paceTrackGo = new GameObject("ClearPaceBar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                paceTrackGo.transform.SetParent(rootRt, false);
                RectTransform paceRt = (RectTransform)paceTrackGo.transform;
                paceRt.anchorMin = new Vector2(0.5f, 1f);
                paceRt.anchorMax = new Vector2(0.5f, 1f);
                paceRt.pivot = new Vector2(0.5f, 1f);
                paceRt.anchoredPosition = new Vector2(0f, -55f);
                paceRt.sizeDelta = new Vector2(364f, 10f);
                UnityEngine.UI.Image paceTrackImg = paceTrackGo.GetComponent<UnityEngine.UI.Image>();
                paceTrackImg.color = new Color(0.05f, 0.08f, 0.12f, 0.86f);
                paceTrackImg.raycastTarget = false;

                GameObject paceFillGo = new GameObject("Fill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                paceFillGo.transform.SetParent(paceRt, false);
                _clearPaceFillRect = (RectTransform)paceFillGo.transform;
                _clearPaceFillRect.anchorMin = Vector2.zero;
                _clearPaceFillRect.anchorMax = new Vector2(0f, 1f);
                _clearPaceFillRect.offsetMin = Vector2.zero;
                _clearPaceFillRect.offsetMax = Vector2.zero;
                _clearPaceFillImg = paceFillGo.GetComponent<UnityEngine.UI.Image>();
                _clearPaceFillImg.color = TacOpsPalette.AccentAmber;
                _clearPaceFillImg.raycastTarget = false;

                _clearParTickS = CreateParTick(paceRt, "ParTickS", TacOpsPalette.AccentAmber);
                _clearParTickA = CreateParTick(paceRt, "ParTickA", TacOpsPalette.FriendlyCyan);

                _clearParLegendText = CreateRuntimeClearTmp(rootRt, "ParLegend", font, 11.5f, new Color(0.82f, 0.89f, 0.95f, 0.92f), TextAlignmentOptions.Center);
                RectTransform plRt = _clearParLegendText.rectTransform;
                plRt.anchorMin = new Vector2(0.5f, 1f);
                plRt.anchorMax = new Vector2(0.5f, 1f);
                plRt.pivot = new Vector2(0.5f, 1f);
                plRt.anchoredPosition = new Vector2(0f, -66f);
                plRt.sizeDelta = new Vector2(364f, 16f);

                // Tactical Counter Strip: Hostiles | Sectors | Hostages Intact
                _clearHostilesText = CreateClearCounterPill(rootRt, "PillHostiles", barSprite, font, new Vector2(-162f, -86f), new Vector2(154f, 26f),
                    new Color(0.16f, 0.045f, 0.055f, 0.86f), new Color(1.00f, 0.82f, 0.78f, 1f), out _);
                _clearRoomsText = CreateClearCounterPill(rootRt, "PillRooms", barSprite, font, new Vector2(0f, -86f), new Vector2(146f, 26f),
                    new Color(0.035f, 0.065f, 0.105f, 0.86f), new Color(0.95f, 0.86f, 0.56f, 1f), out _);
                _clearHostagesText = CreateClearCounterPill(rootRt, "PillHostages", barSprite, font, new Vector2(162f, -86f), new Vector2(154f, 26f),
                    new Color(0.032f, 0.115f, 0.165f, 0.88f), new Color(0.68f, 0.94f, 1.00f, 1f), out _clearHostagesBg);

                // Live Green Bonus (-1.5s) / Red Penalty (+5.0s) Floating Delta Popup right beside timer
                GameObject deltaGo = new GameObject("ClearDeltaPopup", typeof(RectTransform), typeof(CanvasGroup), typeof(UnityEngine.UI.Image));
                deltaGo.transform.SetParent(rootRt, false);
                _clearDeltaPopupRect = (RectTransform)deltaGo.transform;
                _clearDeltaPopupRect.anchorMin = new Vector2(1f, 1f);
                _clearDeltaPopupRect.anchorMax = new Vector2(1f, 1f);
                _clearDeltaPopupRect.pivot = new Vector2(0f, 0.5f);
                _clearDeltaPopupRect.anchoredPosition = new Vector2(-54f, -26f);
                _clearDeltaPopupRect.sizeDelta = new Vector2(154f, 32f);
                _clearDeltaPopupGroup = deltaGo.GetComponent<CanvasGroup>();
                _clearDeltaPopupGroup.alpha = 0f;
                _clearDeltaPopupGroup.blocksRaycasts = false;
                _clearDeltaPopupGroup.interactable = false;
                _clearDeltaPopupBg = deltaGo.GetComponent<UnityEngine.UI.Image>();
                _clearDeltaPopupBg.sprite = barSprite;
                _clearDeltaPopupBg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                _clearDeltaPopupBg.color = new Color(0.04f, 0.18f, 0.10f, 0.92f);
                _clearDeltaPopupBg.raycastTarget = false;

                _clearDeltaPopupText = CreateRuntimeClearTmp(_clearDeltaPopupRect, "DeltaText", font, 16f, new Color(0.32f, 0.98f, 0.62f, 1f), TextAlignmentOptions.Center);
                _clearDeltaPopupText.fontStyle = FontStyles.Bold;
                _clearDeltaPopupText.rectTransform.anchorMin = Vector2.zero;
                _clearDeltaPopupText.rectTransform.anchorMax = Vector2.one;
                _clearDeltaPopupText.rectTransform.offsetMin = new Vector2(6f, 0f);
                _clearDeltaPopupText.rectTransform.offsetMax = new Vector2(-6f, 0f);

                // Split checkpoint announcement banner beneath counters
                GameObject splitGo = new GameObject("ClearSplitToast", typeof(RectTransform), typeof(CanvasGroup), typeof(UnityEngine.UI.Image));
                splitGo.transform.SetParent(rootRt, false);
                RectTransform splitRt = (RectTransform)splitGo.transform;
                splitRt.anchorMin = new Vector2(0.5f, 1f);
                splitRt.anchorMax = new Vector2(0.5f, 1f);
                splitRt.pivot = new Vector2(0.5f, 1f);
                splitRt.anchoredPosition = new Vector2(0f, -118f);
                splitRt.sizeDelta = new Vector2(380f, 28f);
                _clearSplitGroup = splitGo.GetComponent<CanvasGroup>();
                _clearSplitGroup.alpha = 0f;
                _clearSplitGroup.blocksRaycasts = false;
                _clearSplitGroup.interactable = false;
                UnityEngine.UI.Image splitBg = splitGo.GetComponent<UnityEngine.UI.Image>();
                splitBg.sprite = barSprite;
                splitBg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
                splitBg.color = new Color(0.03f, 0.11f, 0.17f, 0.90f);
                splitBg.raycastTarget = false;

                _clearSplitText = CreateRuntimeClearTmp(splitRt, "SplitText", font, 14f, TacOpsPalette.FriendlyCyan, TextAlignmentOptions.Center);
                _clearSplitText.fontStyle = FontStyles.Bold;
                _clearSplitText.rectTransform.anchorMin = Vector2.zero;
                _clearSplitText.rectTransform.anchorMax = Vector2.one;
                _clearSplitText.rectTransform.offsetMin = new Vector2(10f, 0f);
                _clearSplitText.rectTransform.offsetMax = new Vector2(-10f, 0f);

                rootGo.SetActive(false);
                TacOpsLayers.SetLayerRecursively(rootGo, TacOpsLayers.UI);
            }
        }

        private static RectTransform CreateParTick(RectTransform parent, string name, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(2.5f, 4f);
            UnityEngine.UI.Image img = go.GetComponent<UnityEngine.UI.Image>();
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private static TMP_Text CreateClearCounterPill(
            RectTransform parent,
            string name,
            Sprite barSprite,
            TMP_FontAsset font,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            Color textColor,
            out UnityEngine.UI.Image bgImg)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            bgImg = go.GetComponent<UnityEngine.UI.Image>();
            bgImg.sprite = barSprite;
            bgImg.type = barSprite != null ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            bgImg.color = bgColor;
            bgImg.raycastTarget = false;

            TMP_Text txt = CreateRuntimeClearTmp(rt, "Value", font, 13.5f, textColor, TextAlignmentOptions.Center);
            txt.fontStyle = FontStyles.Bold;
            txt.rectTransform.anchorMin = Vector2.zero;
            txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(6f, 0f);
            txt.rectTransform.offsetMax = new Vector2(-6f, 0f);
            return txt;
        }

        private static TMP_Text CreateRuntimeClearTmp(Transform parent, string name, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = Mathf.Max(9.5f, size * 0.72f);
            tmp.fontSizeMax = size;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            return tmp;
        }

        private void HandleKillhouseClearHudChanged(KillhouseClearSnapshot snapshot)
        {
            bool wasActive = _hasKillhouseClearState && _killhouseClearState.IsActive;
            if (!wasActive && snapshot.IsActive)
            {
                _lastClearBonusSeconds = snapshot.TimeBonusSeconds;
                _lastClearPenaltySeconds = snapshot.TimePenaltySeconds;
            }
            else if (snapshot.IsActive)
            {
                float bonusDelta = snapshot.TimeBonusSeconds - _lastClearBonusSeconds;
                if (bonusDelta >= 0.05f)
                {
                    TriggerClearDeltaPopup(isPenalty: false, bonusDelta);
                    _lastClearBonusSeconds = snapshot.TimeBonusSeconds;
                }
                float penaltyDelta = snapshot.TimePenaltySeconds - _lastClearPenaltySeconds;
                if (penaltyDelta >= 0.05f)
                {
                    TriggerClearDeltaPopup(isPenalty: true, penaltyDelta);
                    _lastClearPenaltySeconds = snapshot.TimePenaltySeconds;
                }
            }

            _killhouseClearState = snapshot;
            _hasKillhouseClearState = true;
            RefreshFfaTopBar(force: false);
            RefreshKillhouseClearDisplay(force: false);
        }

        private void HandleModeSplitTriggered(string splitLabel)
        {
            if (string.IsNullOrEmpty(splitLabel) || _clearSplitText == null || _clearSplitGroup == null)
            {
                return;
            }

            string formattedTime = FormatClearMilliseconds(_killhouseClearState.NetTimeSeconds);
            _clearSplitText.text = TacOpsLoc.Format(LocKey.ClearSplitRoomClearedFormat, splitLabel, formattedTime);
            _clearSplitTimer = _clearSplitDuration;
            _clearSplitGroup.alpha = 1f;
        }

        private void TriggerClearDeltaPopup(bool isPenalty, float deltaSeconds)
        {
            if (_clearDeltaPopupGroup == null || _clearDeltaPopupText == null) return;

            _clearDeltaPopupDuration = isPenalty ? 2.2f : 1.55f;
            _clearDeltaPopupTimer = _clearDeltaPopupDuration;

            if (isPenalty)
            {
                _clearDeltaPopupText.text = TacOpsLoc.Format(LocKey.ClearPenaltyFormat, deltaSeconds);
                _clearDeltaPopupText.color = new Color(1.00f, 0.36f, 0.38f, 1f);
                if (_clearDeltaPopupBg != null) _clearDeltaPopupBg.color = new Color(0.24f, 0.04f, 0.05f, 0.94f);
            }
            else
            {
                _clearDeltaPopupText.text = TacOpsLoc.Format(LocKey.ClearBonusFormat, deltaSeconds);
                _clearDeltaPopupText.color = new Color(0.32f, 0.98f, 0.62f, 1f);
                if (_clearDeltaPopupBg != null) _clearDeltaPopupBg.color = new Color(0.04f, 0.20f, 0.11f, 0.92f);
            }

            _clearDeltaPopupGroup.alpha = 1f;
            if (_clearDeltaPopupRect != null)
            {
                _clearDeltaPopupRect.anchoredPosition = new Vector2(-54f, -26f);
                _clearDeltaPopupRect.localScale = new Vector3(1.18f, 1.18f, 1f);
            }
        }

        private void RefreshKillhouseClearDisplay(bool force)
        {
            if (_killhouseClearRoot == null) return;

            bool show = _hasKillhouseClearState && _killhouseClearState.IsActive && _currentGameState == GameState.Playing;
            if (_killhouseClearRoot.activeSelf != show)
            {
                _killhouseClearRoot.SetActive(show);
            }
            if (!show) return;

            KillhouseClearSnapshot s = _killhouseClearState;
            if (_clearBadgeText != null)
            {
                _clearBadgeText.text = TacOpsLoc.Get(LocKey.ClearHudBadge);
            }

            float parS = s.TargetParSecondsS > 1f ? s.TargetParSecondsS : 35f;
            float parA = s.TargetParSecondsA > parS ? s.TargetParSecondsA : parS + 15f;
            float parB = s.TargetParSecondsB > parA ? s.TargetParSecondsB : parA + 20f;
            float netSec = Mathf.Max(0f, s.NetTimeSeconds);

            string liveGrade;
            Color paceColor;
            if (s.HostagePenalties == 0 && netSec <= parS)
            {
                liveGrade = "S";
                paceColor = TacOpsPalette.AccentAmber;
            }
            else if (s.HostagePenalties <= 1 && netSec <= parA)
            {
                liveGrade = "A";
                paceColor = TacOpsPalette.FriendlyCyan;
            }
            else if (netSec <= parB)
            {
                liveGrade = "B";
                paceColor = TacOpsPalette.HudTextPrimary;
            }
            else
            {
                liveGrade = s.HostagePenalties >= 2 ? "D" : "C";
                paceColor = new Color(0.95f, 0.48f, 0.30f, 1f);
            }

            if (_clearTimerText != null)
            {
                _clearTimerText.text = FormatClearMilliseconds(netSec);
                _clearTimerText.color = liveGrade == "S"
                    ? new Color(1.00f, 0.95f, 0.78f, 1f)
                    : (liveGrade == "A" ? new Color(0.84f, 0.96f, 1.00f, 1f) : TacOpsPalette.HudTextPrimary);
            }

            if (force || liveGrade != _cachedClearGrade)
            {
                _cachedClearGrade = liveGrade;
                if (_clearGradeText != null)
                {
                    _clearGradeText.text = liveGrade;
                    _clearGradeText.color = liveGrade == "S" ? EncoreUI.Gold : paceColor;
                }
                if (_clearGradeBg != null)
                {
                    _clearGradeBg.color = new Color(paceColor.r * 0.22f, paceColor.g * 0.22f, paceColor.b * 0.22f, 0.94f);
                }
            }

            // Pace bar fill and S/A threshold ticks relative to Par B * 1.15 ceiling
            float scaleMax = Mathf.Max(10f, parB * 1.15f);
            float fillT = Mathf.Clamp01(netSec / scaleMax);
            if (_clearPaceFillRect != null) _clearPaceFillRect.anchorMax = new Vector2(fillT, 1f);
            if (_clearPaceFillImg != null) _clearPaceFillImg.color = paceColor;
            if (_clearParTickS != null)
            {
                float sx = Mathf.Clamp01(parS / scaleMax);
                _clearParTickS.anchorMin = new Vector2(sx, 0f);
                _clearParTickS.anchorMax = new Vector2(sx, 1f);
                _clearParTickS.anchoredPosition = Vector2.zero;
            }
            if (_clearParTickA != null)
            {
                float ax = Mathf.Clamp01(parA / scaleMax);
                _clearParTickA.anchorMin = new Vector2(ax, 0f);
                _clearParTickA.anchorMax = new Vector2(ax, 1f);
                _clearParTickA.anchoredPosition = Vector2.zero;
            }
            if (_clearParLegendText != null)
            {
                _clearParLegendText.text = $"<color=#F59E0B>S {parS:0}s</color>  \u00B7  <color=#38BDF8>A {parA:0}s</color>  \u00B7  B {parB:0}s";
            }

            if (force || s.HostilesRemaining != _cachedClearHostiles)
            {
                _cachedClearHostiles = s.HostilesRemaining;
                if (_clearHostilesText != null)
                {
                    _clearHostilesText.text = TacOpsLoc.Format(LocKey.ClearHostilesFormat, s.HostilesRemaining, Mathf.Max(s.HostilesRemaining, s.HostilesTotal));
                }
            }
            if (force || s.RoomsCleared != _cachedClearRooms)
            {
                _cachedClearRooms = s.RoomsCleared;
                if (_clearRoomsText != null)
                {
                    _clearRoomsText.text = TacOpsLoc.Format(LocKey.ClearRoomsFormat, s.RoomsCleared, Mathf.Max(1, s.RoomsTotal));
                }
            }
            if (force || s.HostagesIntact != _cachedClearHostages || s.HostagePenalties != _cachedClearPenalties)
            {
                _cachedClearHostages = s.HostagesIntact;
                _cachedClearPenalties = s.HostagePenalties;
                if (_clearHostagesText != null)
                {
                    _clearHostagesText.text = TacOpsLoc.Format(LocKey.ClearHostagesFormat, s.HostagesIntact, Mathf.Max(s.HostagesIntact, s.HostagesTotal));
                    _clearHostagesText.color = s.HostagePenalties > 0
                        ? new Color(1.00f, 0.56f, 0.56f, 1f)
                        : EncoreUI.Frost;
                }
                if (_clearHostagesBg != null)
                {
                    _clearHostagesBg.color = s.HostagePenalties > 0
                        ? new Color(0.24f, 0.045f, 0.055f, 0.90f)
                        : new Color(0.032f, 0.115f, 0.165f, 0.88f);
                }
            }

            if (_objectiveSubText != null)
            {
                string clearHint = TacOpsLoc.Get(LocKey.ClearObjectiveHint);
                if (_objectiveSubText.text != clearHint) _objectiveSubText.text = clearHint;
            }
        }

        private void UpdateKillhouseClearHud(float dt, float udt)
        {
            if (_killhouseClearRoot == null) return;

            bool active = _hasKillhouseClearState && _killhouseClearState.IsActive && _currentGameState == GameState.Playing;
            if (_killhouseClearRoot.activeSelf != active)
            {
                _killhouseClearRoot.SetActive(active);
            }
            if (!active) return;

            if (_clearDeltaPopupTimer > 0f && _clearDeltaPopupGroup != null)
            {
                _clearDeltaPopupTimer = Mathf.Max(0f, _clearDeltaPopupTimer - udt);
                float t = 1f - (_clearDeltaPopupTimer / Mathf.Max(0.1f, _clearDeltaPopupDuration));
                float fadeOut = _clearDeltaPopupTimer < 0.35f ? Mathf.Clamp01(_clearDeltaPopupTimer / 0.35f) : 1f;
                _clearDeltaPopupGroup.alpha = fadeOut;
                if (_clearDeltaPopupRect != null)
                {
                    _clearDeltaPopupRect.anchoredPosition = new Vector2(-54f, -26f + t * 18f);
                    float sc = Mathf.Lerp(1.18f, 1.0f, Mathf.Clamp01(t * 5f));
                    _clearDeltaPopupRect.localScale = new Vector3(sc, sc, 1f);
                }
            }

            if (_clearSplitTimer > 0f && _clearSplitGroup != null)
            {
                _clearSplitTimer = Mathf.Max(0f, _clearSplitTimer - udt);
                _clearSplitGroup.alpha = _clearSplitTimer < 0.4f ? Mathf.Clamp01(_clearSplitTimer / 0.4f) : 1f;
            }
        }

        private void HideAllArmoryWaypoints()
        {
            if (_armoryWaypoints == null) return;
            for (int i = 0; i < _armoryWaypoints.Length; i++)
            {
                if (_armoryWaypoints[i] != null && _armoryWaypoints[i].Root != null && _armoryWaypoints[i].Root.gameObject.activeSelf)
                {
                    _armoryWaypoints[i].Root.gameObject.SetActive(false);
                }
            }
        }

        private void UpdateArmoryWaypoints(Vector3 playerPos)
        {
            if (_armoryWaypoints == null || _armoryWaypoints.Length == 0) return;

            bool clearActive = (_hasKillhouseClearState && _killhouseClearState.IsActive) || TacOpsMatchSettings.IsKillhouseClearMode;
            if (_currentGameState != GameState.Playing
                || _isArmoryOpen
                || _isDeathOverlayActive
                || _scopeOverlayAlpha > 0.35f
                || clearActive)
            {
                HideAllArmoryWaypoints();
                return;
            }

            IReadOnlyList<TacOpsResupplyStation> stations = TacOpsResupplyStation.ActiveStations;
            Camera cam = ResolveMainCamera();
            if (stations == null || stations.Count == 0 || cam == null || _hudCanvasRect == null)
            {
                HideAllArmoryWaypoints();
                return;
            }

            bool urgent = _weaponState.EmptyAmmo || (_weaponState.LowAmmo && _weaponState.ReserveAmmo <= 0);
            float aim=ResolveEffectiveAdsBlend();
            if (aim > .25f || _scoreboardAlpha > .05f || _weaponState.IsReloading)
            {
                HideAllArmoryWaypoints();
                return;
            }

            // The map covers distant stations. A single subtle callout is enough up close.
            TacOpsResupplyStation nearest = null;
            float best = urgent ? float.MaxValue : 17f*17f;
            for(int i=0;i<stations.Count;i++)
            {
                var station=stations[i];
                if (!station || !station.isActiveAndEnabled) continue;
                float sq=(playerPos-station.WorldPosition).sqrMagnitude;
                if(sq>=best)continue;
                nearest=station;
                best=sq;
            }
            if (!nearest || best<3.2f*3.2f)
            {
                HideAllArmoryWaypoints();
                return;
            }
            var vp=cam.WorldToViewportPoint(nearest.WorldPosition+Vector3.up*1.85f);
            bool behind=vp.z<=0;
            bool inView=!behind && vp.x>.06f && vp.x<.94f && vp.y>.15f && vp.y<.87f;
            if (!inView && !urgent)
            {
                HideAllArmoryWaypoints();
                return;
            }
            float x=Mathf.Clamp(behind?1-vp.x:vp.x,.075f,.925f);
            float y=Mathf.Clamp(behind?.16f:vp.y,.16f,.84f);
            if (x<.16f && y>.72f)y=.72f;
            if (Mathf.Abs(x-.5f)<.09f && Mathf.Abs(y-.5f)<.085f)y=.60f;
            var marker=_armoryWaypoints[0];
            marker.Root.gameObject.SetActive(true);
            var size=_hudCanvasRect.rect;
            marker.Root.anchoredPosition=new Vector2((x-.5f)*size.width,(y-.5f)*size.height);
            marker.Root.localScale=Vector3.one;
            float distance=Mathf.Sqrt(best);
            marker.Group.alpha=(urgent?.9f:Mathf.SmoothStep(.83f,0f,Mathf.InverseLerp(12f,17f,distance)))*(1-aim*4f);
            marker.DiamondImg.color=urgent?EncoreUI.Gold:EncoreUI.Frost;
            marker.TopAccent.enabled=false;
            int meters=Mathf.RoundToInt(distance);
            if(_stationMeters!=meters||_stationZh!=TacOpsLoc.IsChinese)
            {
                _stationMeters=meters;_stationZh=TacOpsLoc.IsChinese;
                marker.LabelText.text=EncoreUI.L("补给  ","SUPPLY  ")+meters+" m";
            }
        }
        int _stationMeters=-1;
        bool _stationZh;

        private static string FormatClearMilliseconds(float seconds)
        {
            float clamped = Mathf.Max(0f, seconds);
            int mins = Mathf.FloorToInt(clamped / 60f);
            float rem = clamped - mins * 60f;
            return $"{mins:00}:{rem:00.00}";
        }
    }
}

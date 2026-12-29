using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TacOps.Contracts;

namespace TacOps.VFX
{
    /// <summary>
    /// Pooled shot, impact and environmental effects for the world and weapon cameras.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(40)] // resolve the socket after the viewmodel spring
    public sealed partial class TacOpsVfxManager : MonoBehaviour, ITacOpsVfx
    {
        [Header("Optional Scene-Wired URP Decal Materials (Auto-Fallback If Null)")]
        [SerializeField] private Material bulletHoleConcreteDecalMat;
        [SerializeField] private Material bulletHoleMetalDecalMat;
        [SerializeField] private Material blastScorchDecalMat;

        [Header("Pool Capacities")]
        [SerializeField] private int muzzlePoolPrewarm = 16;
        [SerializeField] private int tracerPoolPrewarm = 40;
        [SerializeField] private int shellPoolPrewarm = 32;
        [SerializeField] private int impactPoolPrewarm = 32;
        [SerializeField] private int decalPoolMaxActive = 128;
        [SerializeField] private int explosionPoolPrewarm = 4;
        [SerializeField] private int smokeCloudPoolPrewarm = 4;

        [Header("Lifetimes & Tuning")]
        [SerializeField] private float muzzleFlashDuration = 0.036f;
        [SerializeField] private float muzzleLightDuration = 0.035f;
        [SerializeField] private float tracerSpeed = 560f;
        [SerializeField] private float bulletHoleLifetime = 24f;
        [SerializeField] private float blastScorchLifetime = 36f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int DecalBaseMapId = Shader.PropertyToID("Base_Map");

        // Procedural assets owned by this manager (destroyed cleanly in OnDestroy)
        private readonly List<Object> _ownedAssets = new List<Object>(32);
        private Texture2D _radialGlowTex;
        private Texture2D _muzzleAtlasTex;
        private Texture2D _impactStarTex;
        private Texture2D _smokePuffTex;
        private Texture2D _corditeWispTex;
        private Texture2D _bloodMistTex;
        private Texture2D _sparkStreakTex;
        private Texture2D _dropletStreakTex;
        private Texture2D _tracerStreakTex;
        private Texture2D _shockwaveRingTex;
        private Texture2D _bulletHoleTex;
        private Texture2D _woodBulletHoleTex;
        private Texture2D _scorchMarkTex;

        private Material _muzzleFlashMat;
        private Material _impactFlashMat;
        private Material _tracerMat;
        private Material _additiveSparkMat;
        private Material _alphaSmokeMat;
        private Material _corditeSmokeMat;
        private Material _crimsonMistMat;
        private Material _alphaDropletMat;
        private Material _shockwaveMat;
        private Material _fireballMat;
        private Material _brassCasingMat;
        private Material _bulletHoleQuadMat;
        private Material _woodBulletHoleQuadMat;
        private Material _bladeSlashMat, _bladeThrustMat;
        private Material _fallbackConcreteDecalMat;
        private Material _fallbackMetalDecalMat;
        private Material _fallbackWoodDecalMat;
        private Material _fallbackScorchDecalMat;
        private Camera _cachedMainCamera;
        private int _decalDepthStep;
        private int _activeBotDecalCount;
        private int _breachDustFrame = -1;
        private int _breachDustCountThisFrame;

        private Mesh _muzzleCardsMesh;
        private Mesh _quadMesh;
        private Mesh _shellMesh;

        private Transform _poolRoot;

        // ObjectPools + active tick lists (zero GC iteration)
        private UnityEngine.Pool.ObjectPool<MuzzleFlashItem> _muzzlePool;
        private UnityEngine.Pool.ObjectPool<TracerItem> _tracerPool;
        private UnityEngine.Pool.ObjectPool<ShellCasingItem> _shellPool;
        private UnityEngine.Pool.ObjectPool<ImpactBurstItem> _impactPool;
        private UnityEngine.Pool.ObjectPool<DecalItem> _decalPool;
        private UnityEngine.Pool.ObjectPool<ExplosionItem> _explosionPool;
        private UnityEngine.Pool.ObjectPool<SmokeCloudItem> _smokeCloudPool;

        private readonly List<MuzzleFlashItem> _activeMuzzles = new List<MuzzleFlashItem>(24);
        private readonly List<TracerItem> _activeTracers = new List<TracerItem>(32);
        private readonly List<ShellCasingItem> _activeShells = new List<ShellCasingItem>(48);
        private readonly List<ImpactBurstItem> _activeImpacts = new List<ImpactBurstItem>(48);
        private readonly List<DecalItem> _activeDecals = new List<DecalItem>(128);
        private readonly List<ExplosionItem> _activeExplosions = new List<ExplosionItem>(8);
        private readonly List<SmokeCloudItem> _activeSmokeClouds = new List<SmokeCloudItem>(8);

        private MaterialPropertyBlock _sharedMpb;

        // Live ADS blend (0 = Hipfire, 1 = Full ADS) fed by weapon rig for sight-picture clarity
        private float _muzzleAdsBlend;
        private int _playerShotCounter;
        private WeaponId _currentPlayerWeaponId = WeaponId.M4A1;

        // Same-frame enemy hit deduplication so SpawnImpact doesn't double-burst or stamp decals on enemies
        private int _lastEnemyHitFrame = -1;
        private Vector3 _lastEnemyHitPosition;

        public float CurrentMuzzleAdsBlend => _muzzleAdsBlend;
        public int ActiveTracerCount => _activeTracers.Count;

        private sealed class MuzzleFlashItem
        {
            public GameObject Root;
            public GameObject CardsObject;
            public Transform Anchor;
            public int Born;
            public MeshRenderer CardsRenderer;
            public Light FlashLight;
            public ParticleSystem SmokeWisp;
            public ParticleSystem MuzzleSparks;
            public float Elapsed;
            public float FlashDuration;
            public float LightDuration;
            public float TotalDuration;
            public float PeakLightIntensity;
            public float BaseScale;
            public Color BaseColor;
        }

        private sealed class TracerItem
        {
            public GameObject Root;
            public LineRenderer Line;
            public int Born;
            public Gradient CachedGradient;
            public GradientColorKey[] CachedColorKeys;
            public GradientAlphaKey[] CachedAlphaKeys;
            public Vector3 Start;
            public Vector3 Direction;
            public float TotalDistance;
            public float StreakLength;
            public float Speed;
            public float TravelDist;
            public float BaseStartWidth;
            public float BaseEndWidth;
            public Color HdrGainColor;
        }


        private sealed class ImpactBurstItem
        {
            public GameObject Root;
            public ParticleSystem SparksPs;
            public ParticleSystem MistPs;
            public ParticleSystem DropletsPs;
            public GameObject FlashObject;
            public Transform FlashTransform;
            public MeshRenderer FlashRenderer;
            public float FlashElapsed;
            public int Born;
            public float FlashDuration;
            public float FlashBaseScale;
            public float FlashRoll;
            public Color FlashBaseColor;
            public float Elapsed;
            public float Lifetime;
        }

        private sealed class DecalItem
        {
            public Collider BladeSurface;
            public Vector3 LocalPoint;
            public Quaternion LocalRotation;
            public GameObject Root;
            public DecalProjector Projector;
            public MeshRenderer QuadRenderer;
            public bool UseQuad;
            public bool IsPlayerShot;
            public Color BaseTint;
            public float Elapsed;
            public float Lifetime;
        }

        private sealed class ExplosionItem
        {
            public GameObject Root;
            public Transform FireballTransform;
            public MeshRenderer FireballRenderer;
            public Transform ShockwaveTransform;
            public MeshRenderer ShockwaveRenderer;
            public Light BlastLight;
            public ParticleSystem EmbersPs;
            public ParticleSystem SmokePs;
            public float Elapsed;
            public float TotalDuration;
            public float Radius;
            public float PeakLightIntensity;
        }

        private sealed class SmokeCloudItem
        {
            public GameObject Root;
            public ParticleSystem PlumePs;
            public Vector3 Origin;
            public float Radius;
            public float Elapsed;
            public float TotalDuration;
            public float EmitDuration;
            public float NextTrickleTime;
        }

        public void SetDecalMaterials(Material concreteDecal, Material metalDecal, Material blastScorch)
        {
            if (concreteDecal != null) bulletHoleConcreteDecalMat = concreteDecal;
            if (metalDecal != null) bulletHoleMetalDecalMat = metalDecal;
            if (blastScorch != null) blastScorchDecalMat = blastScorch;
        }

        /// <summary>
        /// Stores current 0..1 ADS blend so viewmodel muzzle smoke &amp; flash automatically
        /// attenuate cleanly in ADS for a 100% crystal-clear sight picture during full-auto fire.
        /// </summary>
        public void SetMuzzleAdsBlend(float adsBlend)
        {
            _muzzleAdsBlend = Mathf.Clamp01(adsBlend);
        }

        /// <summary>
        /// Spawns subtle low-hugging ground scuff chips, faint dust wisps, and steel sparks (on metal floors)
        /// during extended V10 tactical slides. Zero GC, zero thick smoke clouds.
        /// </summary>
        public void SpawnSlideScuff(Vector3 position, Vector3 slideDirection, SurfaceType surface, float intensity = 0.85f)
        {
            if (_impactPool == null) return;

            Vector3 flatDir = new Vector3(slideDirection.x, 0f, slideDirection.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
            flatDir.Normalize();
            Vector3 backDir = (-flatDir * 0.82f + Vector3.up * 0.42f).normalized;
            float clamped = Mathf.Clamp(intensity, 0.25f, 1.2f);

            ImpactBurstItem item = _impactPool.Get();
            item.Root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(backDir));
            item.Elapsed = 0f;
            item.Lifetime = 0.48f;
            item.SparksPs.Clear();
            item.MistPs.Clear();
            item.DropletsPs.Clear();
            item.FlashDuration = 0f;
            item.FlashElapsed = 0f;
            item.FlashObject.SetActive(false);

            if (surface == SurfaceType.Metal)
            {
                EmitDirectionalSparks(
                    item.SparksPs,
                    position,
                    backDir,
                    Mathf.RoundToInt(7 * clamped),
                    new Color(1.0f, 0.86f, 0.36f, 1.0f),
                    new Color(1.0f, 0.46f, 0.08f, 1.0f),
                    3.2f * clamped,
                    7.4f * clamped,
                    0.022f,
                    0.24f);
            }
            else if (surface == SurfaceType.Concrete)
            {
                // Occasional crisp knee-pad grit sparks on hard concrete
                EmitDirectionalSparks(
                    item.SparksPs,
                    position,
                    backDir,
                    Mathf.Max(2, Mathf.RoundToInt(3 * clamped)),
                    new Color(1.0f, 0.84f, 0.44f, 0.92f),
                    new Color(0.95f, 0.52f, 0.16f, 0.85f),
                    2.4f * clamped,
                    5.2f * clamped,
                    0.016f,
                    0.16f);
            }

            Color dustLight = surface == SurfaceType.Dirt
                ? new Color(0.46f, 0.38f, 0.28f, 0.30f * clamped)
                : (surface == SurfaceType.Wood
                    ? new Color(0.50f, 0.39f, 0.26f, 0.24f * clamped)
                    : new Color(0.54f, 0.56f, 0.60f, 0.26f * clamped));
            Color dustDark = new Color(dustLight.r * 0.65f, dustLight.g * 0.65f, dustLight.b * 0.65f, dustLight.a * 0.78f);

            EmitHitMist(
                item.MistPs,
                position,
                backDir,
                Mathf.Max(2, Mathf.RoundToInt(4 * clamped)),
                dustLight,
                dustDark,
                1.2f * clamped,
                3.0f * clamped,
                0.20f * clamped,
                0.34f);

            EmitAlphaDroplets(
                item.DropletsPs,
                position,
                backDir,
                Mathf.Max(3, Mathf.RoundToInt(5 * clamped)),
                new Color(dustDark.r, dustDark.g, dustDark.b, 0.82f),
                new Color(dustDark.r * 0.55f, dustDark.g * 0.55f, dustDark.b * 0.55f, 0.78f),
                2.0f * clamped,
                4.8f * clamped,
                0.016f,
                0.24f);

            _activeImpacts.Add(item);
        }

        /// <summary>
        /// Spawns differentiated, daylight-readable combat impact feedback directly on a struck enemy:
        /// - Body hit: directional mist with a faster fringe of fine droplets
        /// - Armor hit: bright cyan-steel ceramic spark burst (#38E0FF) + ceramic plate chips
        /// - Armor Break: dramatic shattering blue-white shard/spark flash (28 high-velocity cyan-white streaks)
        /// - Headshot: bright gold-crimson directional spark shower + sharp flash + crimson droplets
        /// </summary>
        public void SpawnEnemyHitFeedback(
            Vector3 position,
            Vector3 normal,
            bool isHeadshot,
            bool isArmorHit,
            bool isKill,
            bool isArmorBreak = false)
        {
            if (_impactPool == null) return;

            _lastEnemyHitFrame = Time.frameCount;
            _lastEnemyHitPosition = position;

            Vector3 safeNormal = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            Quaternion hitRot = Quaternion.LookRotation(safeNormal);
            Vector3 origin = position + safeNormal * 0.025f;

            ImpactBurstItem item = _impactPool.Get();
            item.Root.transform.SetPositionAndRotation(origin, hitRot);
            item.Elapsed = 0f;
            item.Lifetime = (isKill || isArmorBreak) ? 0.78f : 0.64f;
            item.SparksPs.Clear();
            item.MistPs.Clear();
            item.DropletsPs.Clear();
            item.FlashDuration = 0f;
            item.FlashElapsed = 0f;
            item.FlashObject.SetActive(false);

            float hitScale = isHeadshot ? 1.38f : 1.0f;
            float killMult = isKill ? 1.24f : 1.0f;
            if (!isArmorHit && !isArmorBreak)
                EmitBloodVeil(origin, safeNormal, isHeadshot, isKill, true);
            if (isArmorBreak || isArmorHit)
                _strikeLight.Fire(origin + safeNormal * .31f, new Color(.34f, .78f, 1f),
                    isArmorBreak ? 1.65f : .68f, isArmorBreak ? 1.85f : 1.08f, isArmorBreak ? .071f : .039f);

            if (isArmorBreak)
            {
                ScatterArmorChips(origin, safeNormal, isHeadshot);
                // Short white edge flashes keep the darker ceramic chips readable.
                EmitDirectionalSparks(
                    item.SparksPs,
                    origin,
                    safeNormal,
                    12,
                    new Color(0.92f, 0.97f, 1.0f, 1.0f),
                    new Color(0.51f, 0.69f, 0.8f, 1.0f),
                    7.4f * killMult,
                    12.8f * killMult,
                    0.032f,
                    0.27f);

                EmitDirectionalSparks(
                    item.SparksPs,
                    origin,
                    safeNormal,
                    7,
                    new Color(0.95f, 0.99f, 1.0f, 1.0f),
                    new Color(0.45f, 0.92f, 1.0f, 1.0f),
                    8.8f * killMult,
                    18.2f * killMult,
                    0.032f,
                    0.28f);

                // Flying shattered blue-slate ballistic plate shards
                EmitAlphaDroplets(
                    item.DropletsPs,
                    origin,
                    safeNormal,
                    6,
                    new Color(0.69f, 0.78f, 0.81f, 0.96f),
                    new Color(0.14f, 0.24f, 0.34f, 0.95f),
                    4.8f * killMult,
                    11.6f * killMult,
                    0.032f,
                    0.34f);

                EmitHitMist(
                    item.MistPs,
                    origin,
                    safeNormal,
                    6,
                    new Color(0.62f, 0.90f, 1.0f, 0.42f),
                    new Color(0.28f, 0.54f, 0.72f, 0.34f),
                    2.2f,
                    5.2f,
                    0.18f,
                    0.26f);

                ArmImpactFlash(item, .44f * killMult, .046f, new Color(2.4f, 5.2f, 6.4f, 1f));
            }

            if (isHeadshot && !isArmorHit && !isArmorBreak)
            {
                // Bright gold-crimson directional spark burst
                EmitDirectionalSparks(
                    item.SparksPs,
                    origin,
                    safeNormal,
                    isKill ? 20 : 16,
                    new Color(1.0f, 0.88f, 0.34f, 1.0f),
                    new Color(1.0f, 0.32f, 0.08f, 1.0f),
                    7.2f * killMult,
                    15.6f * killMult,
                    0.038f * hitScale,
                    0.38f);

                EmitDirectionalSparks(
                    item.SparksPs,
                    origin,
                    safeNormal,
                    isKill ? 7 : 5,
                    new Color(1.0f, 0.98f, 0.84f, 1.0f),
                    new Color(1.0f, 0.72f, 0.24f, 1.0f),
                    8.6f * killMult,
                    16.8f * killMult,
                    0.026f * hitScale,
                    0.24f);

                // Crisp dark-crimson directional splatter droplets
                EmitAlphaDroplets(
                    item.DropletsPs,
                    origin,
                    safeNormal,
                    isKill ? 18 : 14,
                    new Color(0.42f, 0.020f, 0.028f, 0.96f),
                    new Color(0.20f, 0.010f, 0.016f, 0.94f),
                    4.8f * killMult,
                    10.8f * killMult,
                    0.026f * hitScale,
                    0.26f);

                // Razor-sharp brief golden-amber headshot spark flash
                ArmImpactFlash(item, .36f * killMult, .040f, new Color(6.2f, 3.95f, 1.25f, 1f));
            }
            else if (isArmorHit && !isArmorBreak)
            {
                // Bright cyan-steel ceramic armor spark burst (unmistakably distinct from gold headshot & orange metal wall!)
                EmitDirectionalSparks(
                    item.SparksPs,
                    origin,
                    safeNormal,
                    isKill ? 18 : 15,
                    new Color(.12f, .86f, 1f, 1f),
                    new Color(.025f, .45f, 1f, 1f),
                    6.6f * killMult,
                    14.4f * killMult,
                    0.038f * killMult,
                    0.36f);

                EmitDirectionalSparks(
                    item.SparksPs,
                    origin,
                    safeNormal,
                    isKill ? 6 : 5,
                    new Color(0.92f, 0.99f, 1.0f, 1.0f),
                    new Color(0.52f, 0.90f, 1.0f, 1.0f),
                    7.8f * killMult,
                    15.8f * killMult,
                    0.026f,
                    0.22f);

                // Crisp steel-ceramic armor chips
                EmitAlphaDroplets(
                    item.DropletsPs,
                    origin,
                    safeNormal,
                    isKill ? 12 : 8,
                    new Color(0.45f, 0.82f, 0.96f, 0.94f),
                    new Color(0.16f, 0.22f, 0.28f, 0.92f),
                    4.2f * killMult,
                    9.4f * killMult,
                    0.024f,
                    0.26f);

                // Crisp electric cyan-steel spark flash
                ArmImpactFlash(
                    item,
                    0.32f * killMult,
                    0.036f,
                    new Color(2.0f, 4.4f, 5.6f, 1.0f));
            }
            else if (!isArmorBreak)
            {
                // Faster droplets separate from the central veil.
                EmitAlphaDroplets(
                    item.DropletsPs,
                    origin,
                    safeNormal,
                    isKill ? 17 : 13,
                    new Color(0.40f, 0.018f, 0.026f, 0.96f),
                    new Color(0.20f, 0.010f, 0.015f, 0.92f),
                    4.2f * killMult,
                    9.6f * killMult,
                    0.026f * killMult,
                    0.25f);

                EmitAlphaDroplets(
                    item.DropletsPs,
                    origin,
                    safeNormal,
                    isKill ? 5 : 4,
                    new Color(0.20f, 0.22f, 0.20f, 0.88f),
                    new Color(0.11f, 0.12f, 0.13f, 0.86f),
                    2.9f * killMult,
                    6.6f * killMult,
                    0.020f,
                    0.24f);

                // Extra kill-pop spark glint + brief crimson-gold flash so fatal body shots visibly pop
                if (isKill)
                {
                    EmitDirectionalSparks(
                        item.SparksPs,
                        origin,
                        safeNormal,
                        10,
                        new Color(1.0f, 0.72f, 0.30f, 1.0f),
                        new Color(0.98f, 0.26f, 0.10f, 1.0f),
                        4.8f,
                        9.8f,
                        0.028f,
                        0.24f);

                    ArmImpactFlash(
                        item,
                        0.25f,
                        0.034f,
                        new Color(4.6f, 2.15f, 0.85f, 0.94f));
                }
            }

            _activeImpacts.Add(item);
        }

        private void Awake()
        {
            // Upgrade legacy slow serialized tracer speed (165 m/s) in existing scenes to crisp high-velocity ballistics
            if (tracerSpeed < 300f)
            {
                tracerSpeed = 560f;
            }
            if (tracerPoolPrewarm < 32)
            {
                tracerPoolPrewarm = 40;
            }
            if (decalPoolMaxActive < 120)
            {
                decalPoolMaxActive = 128;
            }
            if (impactPoolPrewarm < 32)
            {
                impactPoolPrewarm = 32;
            }

            _sharedMpb = new MaterialPropertyBlock();

            GameObject container = new GameObject("TacOps_VFX_Pools");
            container.transform.SetParent(transform, false);
            _poolRoot = container.transform;

            BuildProceduralTextures();
            BuildProceduralMeshes();
            BuildUrpMaterials();
            InitializePools();
            BuildArmorChips();
            BuildSurfaceDetails();
            BuildBloodVeil();
            BuildThermalWake();
            BuildPackEffects();

            TacOpsServices.Register<ITacOpsVfx>(this);
        }

        private void OnEnable()
        {
            TacOpsServices.Register<ITacOpsVfx>(this);
            TacOpsEvents.OnWeaponHudUpdated += HandleWeaponHudUpdated;
        }

        private void OnDisable()
        {
            TacOpsEvents.OnWeaponHudUpdated -= HandleWeaponHudUpdated;
            _wallLight.Clear();
            _strikeLight.Clear();
            if (_bloodVeil) _bloodVeil.Clear(false);
            ClearThermalWake();
            ClearPackEffects();
        }

        private void HandleWeaponHudUpdated(WeaponHudState state)
        {
            if (state.WeaponId != WeaponId.None)
            {
                if (state.WeaponId != _currentPlayerWeaponId) { ClearThermalWake(); ClearPackEffects(); }
                _currentPlayerWeaponId = state.WeaponId;
                SetMuzzleAdsBlend(state.AdsBlend);
            }
        }

        private void OnDestroy()
        {
            TacOpsServices.Unregister<ITacOpsVfx>(this);

            _muzzlePool?.Clear();
            _tracerPool?.Clear();
            _shellPool?.Clear();
            _impactPool?.Clear();
            _decalPool?.Clear();
            _explosionPool?.Clear();
            _smokeCloudPool?.Clear();

            for (int i = 0; i < _ownedAssets.Count; i++)
            {
                if (_ownedAssets[i] != null)
                {
                    Destroy(_ownedAssets[i]);
                }
            }
            _ownedAssets.Clear();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _wallLight.Step(dt);
            _strikeLight.Step(dt);
            TickMuzzleFlashes(dt);
            TickTracers(dt);
            TickBoltCase(dt);
            TickShellCasings(dt);
            TickImpacts(dt);
            TickDecals(dt);
            TickExplosions(dt);
            TickSmokeClouds(dt);
        }

        // ------------------------------------------------------------------
        // ITacOpsVfx Implementation
        // ------------------------------------------------------------------

        public void SpawnMuzzleFlash(Vector3 position, Quaternion rotation, WeaponId weapon, bool isViewmodel)
            => SpawnMuzzleFlash(position, rotation, weapon, isViewmodel, null, WeaponAttachmentConfig.DefaultFor(weapon).IsSuppressed);

        internal void SpawnMuzzleFlash(Vector3 position, Quaternion rotation, WeaponId weapon,
            bool isViewmodel, Transform anchor, bool isSuppressed)
        {
            if (_muzzlePool == null) return;

            MuzzleFlashItem item = _muzzlePool.Get();
            item.Anchor = anchor;
            item.Born = Time.frameCount;
            item.Root.transform.SetPositionAndRotation(position, rotation);

            int cardLayer = isViewmodel ? TacOpsLayers.Viewmodel : TacOpsLayers.Default;
            item.CardsObject.layer = cardLayer;

            // Rotate the asymmetric gas plume independently of the weapon cant.
            float flashRoll = Random.Range(-26f, 26f) + 180f * (_playerShotCounter & 1);
            item.CardsObject.transform.localRotation = Quaternion.Euler(0f, 0f, flashRoll);

            float adsBlend = isViewmodel ? _muzzleAdsBlend : 0f;
            float adsFlashScale = Mathf.Lerp(1f, .52f, adsBlend);
            float adsHdrScale = Mathf.Lerp(1.14f, .68f, adsBlend);

            float scale;
            float flashDur;
            float lightIntensity;
            float lightRange;
            Color hdrColor;
            float hipSmokeAlpha;
            float hipSmokeSize;



            switch (weapon)
            {
                case WeaponId.MP7:
                    // Bare muzzle defaults. Attachment suppression is applied below.
                    scale = isViewmodel ? .078f : .148f;
                    flashDur = .026f;
                    lightIntensity = 2.1f;
                    lightRange = 3.6f;
                    hdrColor = new Color(2.35f, 1.24f, .44f, .87f);
                    hipSmokeAlpha = .086f;
                    hipSmokeSize = isViewmodel ? .043f : .085f;
                    break;
                case WeaponId.M1911:
                    scale = isViewmodel ? 0.094f : 0.16f;
                    flashDur = Mathf.Clamp(muzzleFlashDuration * 1.04f, 0.030f, 0.042f);
                    lightIntensity = 3.2f;
                    lightRange = 5.4f;
                    hdrColor = new Color(2.65f, 1.32f, 0.36f, 0.90f);
                    hipSmokeAlpha = 0.100f;
                    hipSmokeSize = isViewmodel ? 0.048f : 0.098f;
                    break;
                case WeaponId.HC50:
                    scale = isViewmodel ? 0.132f : 0.25f;
                    flashDur = Mathf.Clamp(muzzleFlashDuration * 1.18f, 0.034f, 0.046f);
                    lightIntensity = isViewmodel ? 4.8f : 5.4f;
                    lightRange = 7.4f;
                    hdrColor = isViewmodel
                        ? new Color(3.35f, 1.62f, 0.42f, 0.95f)
                        : new Color(3.85f, 1.32f, 0.34f, 0.96f);
                    hipSmokeAlpha = 0.115f;
                    hipSmokeSize = isViewmodel ? 0.052f : 0.110f;
                    break;
                case WeaponId.Chigurh:
                case WeaponId.M870:
                    scale = isViewmodel ? 0.128f : 0.26f;
                    flashDur = Mathf.Clamp(muzzleFlashDuration * 1.14f, 0.034f, 0.046f);
                    lightIntensity = isViewmodel ? 4.6f : 5.2f;
                    lightRange = 7.2f;
                    hdrColor = isViewmodel
                        ? new Color(3.25f, 1.48f, 0.38f, 0.94f)
                        : new Color(3.75f, 1.24f, 0.32f, 0.95f);
                    hipSmokeAlpha = 0.105f;
                    hipSmokeSize = isViewmodel ? 0.052f : 0.108f;
                    break;
                case WeaponId.KR76:
                    scale = isViewmodel ? 0.122f : 0.24f;
                    flashDur = Mathf.Clamp(muzzleFlashDuration * 1.06f, 0.032f, 0.044f);
                    lightIntensity = isViewmodel ? 4.6f : 5.0f;
                    lightRange = 7.2f;
                    hdrColor = isViewmodel
                        ? new Color(3.10f, 1.45f, 0.38f, 0.94f)
                        : new Color(3.65f, 1.24f, 0.32f, 0.95f);
                    hipSmokeAlpha = 0.098f;
                    hipSmokeSize = isViewmodel ? 0.048f : 0.102f;
                    break;
                case WeaponId.MG55:
                    scale = isViewmodel ? 0.126f : 0.26f;
                    flashDur = Mathf.Clamp(muzzleFlashDuration * 1.08f, 0.032f, 0.044f);
                    lightIntensity = isViewmodel ? 4.8f : 5.4f;
                    lightRange = 7.8f;
                    hdrColor = isViewmodel
                        ? new Color(3.20f, 1.56f, 0.42f, 0.94f)
                        : new Color(3.75f, 1.30f, 0.34f, 0.95f);
                    hipSmokeAlpha = 0.096f;
                    hipSmokeSize = isViewmodel ? 0.048f : 0.108f;
                    break;
                case WeaponId.Oryx:
                case WeaponId.SR7:
                    scale = isViewmodel ? 0.140f : 0.28f;
                    flashDur = Mathf.Clamp(muzzleFlashDuration * 1.18f, 0.036f, 0.048f);
                    lightIntensity = isViewmodel ? 5.2f : 5.8f;
                    lightRange = 8.4f;
                    hdrColor = isViewmodel
                        ? new Color(3.70f, 1.92f, 0.54f, 0.96f)
                        : new Color(4.05f, 1.42f, 0.38f, 0.96f);
                    hipSmokeAlpha = 0.092f;
                    hipSmokeSize = isViewmodel ? 0.046f : 0.112f;
                    break;
                default: // Carbine & rifle/LMG bursts
                    scale = isViewmodel ? 0.108f : 0.22f;
                    flashDur = Mathf.Clamp(muzzleFlashDuration, 0.030f, 0.042f);
                    lightIntensity = isViewmodel ? 4.0f : 4.6f;
                    lightRange = 6.6f;
                    hdrColor = isViewmodel
                        ? new Color(2.85f, 1.40f, 0.38f, 0.92f)
                        : new Color(3.45f, 1.20f, 0.32f, 0.94f);
                    hipSmokeAlpha = 0.090f;
                    hipSmokeSize = isViewmodel ? 0.046f : 0.100f;
                    break;
            }

            if (isSuppressed)
            {
                scale *= .29f;
                flashDur = .014f;
                lightIntensity *= .09f;
                lightRange *= .42f;
                hdrColor = new Color(1.4f, .72f, .29f, .42f);
                hipSmokeAlpha *= 1.26f;
            }
            if (isViewmodel)
            {
                _playerShotCounter++;
                hdrColor = new Color(
                    hdrColor.r * adsHdrScale,
                    hdrColor.g * adsHdrScale * .82f,
                    hdrColor.b * adsHdrScale,
                    hdrColor.a);
            }

            bool authored = isViewmodel && EmitPackFlash(weapon, anchor, position, rotation, adsBlend, isSuppressed);
            if (authored)
            {
                // Keep the one-frame incandescent core. The authored brake jets
                // now provide the rest of the flash and most of the particles.
                scale *= .74f;
                hdrColor.a *= .72f;
                hipSmokeAlpha *= .58f;
            }
            item.BaseScale = scale * adsFlashScale * Random.Range(.93f, 1.26f);
            item.BaseColor = hdrColor;
            item.Elapsed = 0f;
            item.FlashDuration = flashDur * Random.Range(.68f, .88f);
            item.LightDuration = Mathf.Min(flashDur, muzzleLightDuration) * 1.04f;
            item.TotalDuration = 0.44f;
            item.PeakLightIntensity = lightIntensity * (isViewmodel ? .44f : .86f) * Mathf.Lerp(1f, .64f, adsBlend);

            item.CardsObject.SetActive(true);
            item.CardsObject.transform.localScale = Vector3.one * item.BaseScale;
            ApplyMpbColor(item.CardsRenderer, hdrColor);

            // Keep the flash cards visible at distance, but spend a pixel light only nearby.
            item.FlashLight.enabled = isViewmodel || UseLocalFlash(position);
            item.FlashLight.intensity = item.PeakLightIntensity;
            item.FlashLight.range = lightRange * (isViewmodel ? .56f : .84f);
            item.FlashLight.color = isViewmodel ? new Color(1f, 0.76f, 0.40f) : new Color(1f, 0.50f, 0.24f);

            Vector3 forward = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;

            if (isViewmodel)
            {
                if (!isSuppressed) LightNearCover(position, forward, lightIntensity, adsBlend);
                HeatBarrel(anchor, weapon, isSuppressed);
            }

            // Low-alpha wispy cordite smoke ribbon drifting UP & RIGHT AWAY from sightline!
            // Automatically attenuated by >70% (alpha <= 0.042, size *= 0.45) when _muzzleAdsBlend > 0.5.
            if (item.SmokeWisp != null)
            {
                item.SmokeWisp.gameObject.layer = cardLayer;
                item.SmokeWisp.Clear();

                float adsSmokeAtten = isViewmodel ? Mathf.Clamp01((adsBlend - 0.15f) / 0.35f) : 0f;
                bool emitWisp = !isViewmodel || adsBlend <= 0.5f || (_playerShotCounter & 1) == 0;

                if (emitWisp)
                {
                    float finalAlpha = isViewmodel
                        ? Mathf.Lerp(hipSmokeAlpha, Mathf.Min(0.042f, hipSmokeAlpha * 0.42f), adsSmokeAtten)
                        : hipSmokeAlpha * 1.05f;
                    float finalSize = isViewmodel
                        ? Mathf.Lerp(hipSmokeSize, hipSmokeSize * 0.62f, adsSmokeAtten)
                        : hipSmokeSize;
                    float smokeLife = isViewmodel
                        ? Mathf.Lerp(Random.Range(0.28f, 0.38f), Random.Range(0.24f, 0.31f), adsSmokeAtten)
                        : Random.Range(0.28f, 0.40f);

                    // Offset start cleanly to muzzle brake side-vent so smoke drifts UP-RIGHT away from optic sightline
                    float sideOffset = isViewmodel ? Mathf.Lerp(.008f, .023f, adsSmokeAtten) : .01f;
                    Vector3 spawnPos = position + forward * .044f + right * sideOffset + up * .008f;
                    Vector3 wispVel = right * Random.Range(.12f, .36f)
                                    + Vector3.up * Random.Range(.34f, .56f)
                        + forward * Random.Range(0.20f, 0.38f);

                    ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
                    {
                        position = spawnPos,
                        velocity = wispVel,
                        startSize = finalSize * Random.Range(0.88f, 1.15f),
                        startLifetime = smokeLife,
                        rotation = Random.Range(0f, 360f),
                        angularVelocity = Random.Range(-48f, 48f),
                        startColor = new Color(0.56f, 0.60f, 0.66f, finalAlpha)
                    };
                    item.SmokeWisp.Emit(ep, 1);
                    if (isViewmodel) VentGas(item.SmokeWisp, position, forward, right, finalSize, finalAlpha, isSuppressed, adsBlend);
                    if (isViewmodel && !isSuppressed && adsBlend < .48f)
                    {
                        // A brief side vent peels away before the slower rising wisp.
                        ep.position = position + forward * .052f - right * .024f;
                        ep.velocity = forward * .44f - right * 1.18f + Vector3.up * .32f;
                        ep.startSize = finalSize * .76f;
                        ep.startColor = new Color(.83f, .79f, .72f, finalAlpha * .74f);
                        ep.startLifetime = .155f;
                        ep.angularVelocity = -130f;
                        item.SmokeWisp.Emit(ep, 1);
                    }
                }
            }

            // Crisp micro powder-grain muzzle sparks (adds fierce firing punch with zero sight obscuration)
            if (item.MuzzleSparks != null)
            {
                item.MuzzleSparks.gameObject.layer = cardLayer;
                item.MuzzleSparks.Clear();

                int sparkCount = isSuppressed ? 0 : (isViewmodel ? (adsBlend > .5f ? 1 : Random.Range(2,5)) : 4);
                if (authored) sparkCount = 0;
                float sparkSize = isViewmodel ? Mathf.Lerp(.0068f, .004f, adsBlend) : .019f;
                for (int i = 0; i < sparkCount; i++)
                {
                    float sideSign = (i & 1) == 0 ? 1f : -1f;
                    Vector3 sparkDir = (forward * Random.Range(0.75f, 1.15f)
                        + right * (sideSign * Random.Range(0.28f, 0.65f))
                        + up * Random.Range(-0.22f, 0.16f)).normalized;

                    ParticleSystem.EmitParams sp = new ParticleSystem.EmitParams
                    {
                        position = position + forward * 0.04f,
                        velocity = sparkDir * Random.Range(4.5f, 9.2f),
                        startSize = sparkSize * Random.Range(0.8f, 1.25f),
                        startLifetime = Random.Range(0.045f, 0.075f),
                        startColor = new Color(1.0f, 0.82f, 0.36f, 0.95f)
                    };
                    item.MuzzleSparks.Emit(sp, 1);
                }
            }

            _activeMuzzles.Add(item);
        }

        public void SpawnTracer(Vector3 start, Vector3 end, bool isPlayer)
        {
            WeaponId wId = isPlayer ? _currentPlayerWeaponId : WeaponId.M4A1;
            SpawnWeaponTracer(start, end, wId, isPlayer);
        }

        /// <summary>
        /// Backward-compatible tracer overload delegating into high-velocity military ballistic tracers.
        /// </summary>
        public void SpawnTracer(Vector3 start, Vector3 end, bool isPlayer, bool isShotgunPellet)
        {
            WeaponId wId = isShotgunPellet
                ? WeaponId.M870
                : (isPlayer ? _currentPlayerWeaponId : WeaponId.M4A1);
            SpawnWeaponTracer(start, end, wId, isPlayer);
        }

        /// <summary>
        /// Render only the travelling luminous section of each shot. The endpoint comes
        /// from hit detection, while speed and length control appearance only.
        /// </summary>
        public void SpawnWeaponTracer(
            Vector3 start,
            Vector3 end,
            WeaponId weaponId,
            bool isPlayer,
            float speedOverride = -1f,
            float streakLengthOverride = -1f)
        {
            if (isPlayer)
            {
                bool pellet = (weaponId == WeaponId.M870 || weaponId == WeaponId.Chigurh);
                bool heavy = (weaponId == WeaponId.SR7 || weaponId == WeaponId.Oryx) || weaponId == WeaponId.KR76 ||
                             weaponId == WeaponId.MG55 || weaponId == WeaponId.HC50;
                float speed = speedOverride > 120f ? speedOverride : weaponId switch
                {
                    WeaponId.M870 or WeaponId.Chigurh => 340f,
                    WeaponId.M1911 => 360f,
                    WeaponId.HC50 => 395f,
                    WeaponId.MP7 => 400f,
                    WeaponId.KR76 => 550f,
                    WeaponId.MG55 => 540f,
                    WeaponId.SR7 or WeaponId.Oryx => 720f,
                    _ => Mathf.Clamp(tracerSpeed, 520f, 620f)
                };
                float length = streakLengthOverride > 1f ? streakLengthOverride : speed * .009f;
                // A narrow leading core and a cooler fading tail. Pellets share the
                // available brightness, especially when their projected paths overlap.
                SpawnTracerInternal(start, end,
                    coreColor: new Color(4.2f, 1.84f, .53f, pellet ? .55f : .98f),
                    midColor: new Color(2.9f, 1.02f, .20f, pellet ? .21f : .58f),
                    tailColor: new Color(.9f, .19f, .026f, 0f),
                    startWidth: pellet ? .0019f : .0032f,
                    endWidth: pellet ? .010f : heavy ? .023f : .019f,
                    speed: speed * Random.Range(.98f, 1.02f),
                    streakLength: length * Random.Range(.51f, .61f),
                    startLeadMeters: .14f, minVisibleDuration: .027f);
            }
            else
            {
                float enemySpeed = (weaponId == WeaponId.SR7 || weaponId == WeaponId.Oryx) ? 560f
                    : (weaponId == WeaponId.MG55 || weaponId == WeaponId.KR76 || weaponId == WeaponId.M4A1 ? 440f : 380f);
                if (speedOverride > 120f) enemySpeed = speedOverride;
                float enemyLen = (weaponId == WeaponId.SR7 || weaponId == WeaponId.Oryx) ? Random.Range(4.8f, 5.8f) : Random.Range(3.6f, 4.6f);

                SpawnTracerInternal(
                    start,
                    end,
                    coreColor: new Color(3.65f, .64f, .21f, .96f),
                    midColor: new Color(2.15f, .22f, .03f, .59f),
                    tailColor: new Color(1.45f, .1f, 0f, 0f),
                    startWidth: .004f,
                    endWidth: .018f,
                    speed: enemySpeed * Random.Range(0.96f, 1.04f),
                    streakLength: enemyLen * .72f,
                    startLeadMeters: 0.42f,
                    minVisibleDuration: 0.036f);
            }
        }

        /// <summary>
        /// Custom-colored traveling HDR ballistic bullet tracer overload preserving caller palette.
        /// </summary>
        public void SpawnTracer(
            Vector3 start,
            Vector3 end,
            Color coreColor,
            Color trailColor,
            float width = 0.011f,
            float duration = 0.095f,
            bool isEnemyTracer = false)
        {
            float clampedWidth = Mathf.Clamp(width, 0.005f, 0.032f);
            float clampedDur = Mathf.Clamp(duration, 0.065f, 0.25f);
            float dist = Vector3.Distance(start, end);
            float streakLen = isEnemyTracer ? Random.Range(2.0f, 2.8f) : Random.Range(1.8f, 2.6f);
            float derivedSpeed = Mathf.Clamp((dist + streakLen) / clampedDur, 90f, 220f);

            Color mid = Color.Lerp(trailColor, coreColor, 0.52f);
            mid.a = 0.82f;
            Color tail = trailColor;
            tail.a = 0.0f;
            Color head = coreColor;
            head.a = 1.0f;

            SpawnTracerInternal(
                start,
                end,
                coreColor: head,
                midColor: mid,
                tailColor: tail,
                startWidth: clampedWidth * 0.46f,
                endWidth: clampedWidth,
                speed: derivedSpeed,
                streakLength: streakLen,
                startLeadMeters: isEnemyTracer ? 0.48f : 0.55f,
                minVisibleDuration: 0.065f);
        }

        private void SpawnTracerInternal(
            Vector3 start,
            Vector3 end,
            Color coreColor,
            Color midColor,
            Color tailColor,
            float startWidth,
            float endWidth,
            float speed,
            float streakLength,
            float startLeadMeters,
            float minVisibleDuration)
        {
            if (_tracerPool == null) return;

            Vector3 delta = end - start;
            float dist = delta.magnitude;
            if (dist < 0.22f) return;

            Vector3 dir = delta / dist;
            float effectiveLead = dist > (startLeadMeters * 3.0f) ? startLeadMeters : dist * 0.24f;
            Vector3 effectiveStart = start + dir * effectiveLead;
            float effectiveDist = Mathf.Max(0.20f, dist - effectiveLead);

            // Clamp moving streak length cleanly on very close shots while staying super crisp & snappy!
            float effectiveStreakLen = Mathf.Min(streakLength, Mathf.Max(.14f, effectiveDist * .44f));
            float initialTravel = Mathf.Min(effectiveStreakLen * .81f, effectiveDist * .38f);
            float totalTravelNeeded = effectiveDist + effectiveStreakLen;
            float remainingTravel = Mathf.Max(0.05f, totalTravelNeeded - initialTravel);

            float effectiveSpeed = Mathf.Max(140f, speed);
            if (minVisibleDuration > 0.005f)
            {
                float nominalDur = remainingTravel / effectiveSpeed;
                if (nominalDur < minVisibleDuration)
                {
                    effectiveSpeed = Mathf.Max(110f, remainingTravel / minVisibleDuration);
                }
            }

            TracerItem item = _tracerPool.Get();
            item.Born = Time.frameCount;
            item.Start = effectiveStart;
            item.Direction = dir;
            item.TotalDistance = effectiveDist;
            item.StreakLength = effectiveStreakLen;
            item.Speed = effectiveSpeed;
            item.TravelDist = initialTravel;
            item.BaseStartWidth = startWidth;
            item.BaseEndWidth = endWidth;

            // Relative vertex tints are multiplied by this HDR value in the shot shader.
            item.HdrGainColor = new Color(coreColor.r, coreColor.g, coreColor.b, 1.0f);

            Color Relative(Color color) => new Color(
                Mathf.Clamp01(color.r / Mathf.Max(.001f, coreColor.r)),
                Mathf.Clamp01(color.g / Mathf.Max(.001f, coreColor.g)),
                Mathf.Clamp01(color.b / Mathf.Max(.001f, coreColor.b)), 1f);
            item.CachedColorKeys[0] = new GradientColorKey(Relative(tailColor), 0f);
            item.CachedColorKeys[1] = new GradientColorKey(Relative(midColor), .4f);
            item.CachedColorKeys[2] = new GradientColorKey(Color.white, 0.85f);
            item.CachedColorKeys[3] = new GradientColorKey(Color.white, 1.00f);

            item.CachedAlphaKeys[0] = new GradientAlphaKey(0.00f, 0.00f);
            item.CachedAlphaKeys[1] = new GradientAlphaKey(Mathf.Clamp01(midColor.a), 0.40f);
            item.CachedAlphaKeys[2] = new GradientAlphaKey(Mathf.Clamp01(coreColor.a), 0.85f);
            item.CachedAlphaKeys[3] = new GradientAlphaKey(Mathf.Clamp01(coreColor.a), 1.00f);

            item.CachedGradient.SetKeys(item.CachedColorKeys, item.CachedAlphaKeys);
            item.Line.colorGradient = item.CachedGradient;
            item.Line.startWidth = startWidth;
            item.Line.endWidth = endWidth;

            Camera cam = ResolveMainCamera();
            ApplyTracerFrameState(item, cam != null, cam != null ? cam.transform.position : Vector3.zero);
            _activeTracers.Add(item);
        }

        private void ApplyTracerFrameState(TracerItem item, bool hasCam, Vector3 camPos)
        {
            float headDist = Mathf.Min(item.TotalDistance, item.TravelDist);
            float tailDist = Mathf.Clamp(item.TravelDist - item.StreakLength, 0f, item.TotalDistance);
            float visibleLen = Mathf.Max(0.01f, headDist - tailDist);

            Vector3 p0 = item.Start + item.Direction * tailDist;
            Vector3 p1 = item.Start + item.Direction * (tailDist + visibleLen * 0.40f);
            Vector3 p2 = item.Start + item.Direction * (tailDist + visibleLen * 0.85f);
            Vector3 p3 = item.Start + item.Direction * headDist;

            item.Line.SetPosition(0, p0);
            item.Line.SetPosition(1, p1);
            item.Line.SetPosition(2, p2);
            item.Line.SetPosition(3, p3);

            // Hold full golden intensity in flight; smoothly dissolve as tail collapses into the impact point
            float impactCollapse = item.TravelDist > item.TotalDistance
                ? Mathf.Clamp01((item.TravelDist - item.TotalDistance) / Mathf.Max(0.05f, item.StreakLength))
                : 0f;
            float alphaScale = 1f - (impactCollapse * impactCollapse);
            float widthScale = Mathf.Lerp(1.0f, 0.72f, impactCollapse);

            // Prevent sub-pixel dropout on mid/distant 12-72m crossfire tracers while keeping close shots crisp
            float distAntiAliasScale = 1.0f;
            if (hasCam && item.BaseEndWidth > 0.001f)
            {
                float distFromCam = Vector3.Distance(camPos, p2);
                float minScreenHeadWidth = distFromCam * .0032f;
                if (minScreenHeadWidth > item.BaseEndWidth)
                {
                    distAntiAliasScale = Mathf.Min(8f, minScreenHeadWidth / item.BaseEndWidth);
                }
            }

            float finalWidthScale = widthScale * distAntiAliasScale;
            item.Line.startWidth = item.BaseStartWidth * finalWidthScale;
            item.Line.endWidth = item.BaseEndWidth * finalWidthScale;

            Color gain = item.HdrGainColor;
            gain.a = alphaScale;
            ApplyMpbColor(item.Line, gain);
        }


        public void SpawnImpact(Vector3 point, Vector3 normal, SurfaceType surface)
        {
            SpawnImpact(point, normal, surface, isPlayerShot: false, spawnDecal: true);
        }

        public void SpawnImpact(Vector3 point, Vector3 normal, SurfaceType surface, bool isPlayerShot)
        {
            SpawnImpact(point, normal, surface, isPlayerShot, spawnDecal: true);
        }

        public void SpawnImpact(Vector3 point, Vector3 normal, SurfaceType surface, bool isPlayerShot, bool spawnDecal,
            Vector3 incoming = default)
        {
            if (_impactPool == null) return;

            // Avoid double-bursting or projecting bullet decals onto an enemy already handled by SpawnEnemyHitFeedback this frame
            if (Time.frameCount == _lastEnemyHitFrame
                && (point - _lastEnemyHitPosition).sqrMagnitude <= 0.0064f)
            {
                return;
            }

            Vector3 safeNormal = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            Vector3 origin = point + safeNormal * 0.018f;
            ImpactBurstItem item = TakeImpact(origin, safeNormal);

            Camera camera = ResolveMainCamera();
            float range = camera ? Vector3.Distance(camera.transform.position, point) : 0f;
            float readability = 1f + Mathf.Clamp((range - 4f) * .092f, 0f, 1.72f);
            if (isPlayerShot && range < 33f && incoming.sqrMagnitude > .001f)
                SurfaceDetails(surface, origin, safeNormal, incoming.normalized, readability, item.MistPs);
            switch (surface)
            {
                case SurfaceType.Metal:
                case SurfaceType.Explosive:
                    // Glancing strikes carry the fast fragments along the surface;
                    // the slower fan lifts away from it and falls under gravity.
                    Vector3 reflected = incoming.sqrMagnitude > .001f
                        ? Vector3.Reflect(incoming.normalized, safeNormal) : safeNormal;
                    EmitDirectionalSparks(item.SparksPs, origin, safeNormal, 12,
                        new Color(1f, .74f, .26f), new Color(1f, .37f, .065f),
                        4.4f, 9.1f, .041f * readability, .30f);
                    EmitDirectionalSparks(item.SparksPs, origin, safeNormal, 7,
                        new Color(1f, .98f, .76f), new Color(1f, .69f, .27f),
                        8.1f, 15.2f, .032f * readability, .183f, reflected);
                    ArmImpactFlash(item, .27f * Mathf.Sqrt(readability), .032f, new Color(5.6f, 3.26f, 1.07f, 1f));
                    if (spawnDecal) SpawnDecal(point, safeNormal, false, surface, .069f, isPlayerShot);
                    break;

                case SurfaceType.Flesh:
                    // Secondary hits (AI vs AI, remote shooter seen by host).
                    EmitBloodVeil(origin, safeNormal, false, false, false);
                    EmitAlphaDroplets(
                        item.DropletsPs,
                        origin,
                        safeNormal,
                        11,
                        new Color(0.36f, 0.018f, 0.024f, 0.95f),
                        new Color(0.20f, 0.010f, 0.014f, 0.92f),
                        3.6f,
                        8.2f,
                        0.024f,
                        0.24f);
                    break;

                case SurfaceType.Wood:
                    // A quick splinter fan and a slower veil of sawdust.
                    EmitAlphaDroplets(
                        item.DropletsPs,
                        origin,
                        safeNormal,
                        11,
                        new Color(0.46f, 0.31f, 0.16f, 0.96f),
                        new Color(0.24f, 0.15f, 0.08f, 0.92f),
                        3.4f,
                        7.8f,
                        0.028f,
                        0.30f);
                    // Fine sawdust hangs behind the faster chips.
                    EmitHitMist(item.MistPs, origin, safeNormal, 4,
                        new Color(.76f,.56f,.33f,.68f), new Color(.42f,.31f,.17f,.32f),
                        .55f, 1.85f, .17f * Mathf.Sqrt(readability), .24f);
                    if (spawnDecal) SpawnDecal(point, safeNormal, false, surface, 0.152f, isPlayerShot);
                    break;

                case SurfaceType.Glass:
                    // Short glints leave the tumbling facets visible. Reserve long blue streaks for armour.
                    EmitDirectionalSparks(item.SparksPs, origin, safeNormal, 6,
                        new Color(.87f, 1f, .98f, .86f), new Color(.52f, .93f, .83f, .66f),
                        2.8f, 6.2f, .021f * Mathf.Sqrt(readability), .117f);
                    EmitAlphaDroplets(
                        item.DropletsPs,
                        origin,
                        safeNormal,
                        8,
                        new Color(0.76f, 0.88f, 0.95f, 0.86f),
                        new Color(0.46f, 0.62f, 0.72f, 0.80f),
                        3.2f,
                        7.4f,
                        0.024f,
                        0.28f);
                    ArmImpactFlash(item, 0.18f, 0.030f, new Color(3.2f, 4.0f, 4.6f, 0.95f));
                    break;

                case SurfaceType.Snow:
                    EmitAlphaDroplets(item.DropletsPs, origin, safeNormal, 16,
                        new Color(.94f,.98f,1f,.92f), new Color(.69f,.82f,.96f,.45f),
                        1.9f, 5.8f, .034f, .36f);
                    if (spawnDecal) SpawnDecal(point, safeNormal, false, SurfaceType.Dirt, .13f, isPlayerShot);
                    break;

                case SurfaceType.WetRoad:
                    EmitAlphaDroplets(item.DropletsPs, origin, safeNormal, 12,
                        new Color(.74f,.85f,.98f,.71f), new Color(.35f,.47f,.63f,.38f),
                        2.8f, 6.6f, .018f, .22f);
                    if (spawnDecal) SpawnDecal(point, safeNormal, false, SurfaceType.Concrete, .11f, isPlayerShot);
                    break;

                case SurfaceType.Dirt:
                    // Sandbags / earth cover: crisp solid dark soil/grit chips + subtle warm flint sparks (ZERO misty smoke plumes!)
                    EmitAlphaDroplets(
                        item.DropletsPs,
                        origin,
                        safeNormal,
                        10,
                        new Color(0.26f, 0.21f, 0.15f, 0.95f),
                        new Color(0.14f, 0.11f, 0.08f, 0.92f),
                        3.4f,
                        7.8f,
                        0.026f,
                        0.30f);
                    EmitHitMist(item.MistPs, origin, safeNormal, 7,
                        new Color(.59f,.46f,.32f,.81f), new Color(.39f,.31f,.23f,.38f),
                        .6f, 2.3f, .29f * Mathf.Sqrt(readability), .38f);
                    if (spawnDecal) SpawnDecal(point, safeNormal, false, surface, 0.155f, isPlayerShot);
                    break;

                case SurfaceType.Drywall:
                    // Drywall regular hit: crisp plaster chips + tight flint spark (100% smoke-free; dust puff spawns ONLY on cell fracture!)
                    EmitAlphaDroplets(
                        item.DropletsPs,
                        origin,
                        safeNormal,
                        11,
                        new Color(0.84f, 0.81f, 0.76f, 0.95f),
                        new Color(0.56f, 0.53f, 0.49f, 0.92f),
                        3.4f,
                        8.0f,
                        0.024f,
                        0.28f);
                    EmitHitMist(item.MistPs, origin, safeNormal, 6,
                        new Color(.89f,.86f,.81f,.72f), new Color(.64f,.61f,.57f,.37f),
                        .45f, 1.95f, .27f * Mathf.Sqrt(readability), .36f);
                    if (spawnDecal) SpawnDecal(point, safeNormal, false, surface, 0.148f, isPlayerShot);
                    break;

                case SurfaceType.Concrete:
                default:
                    EmitHitMist(item.MistPs, origin, safeNormal, 5,
                        new Color(.76f, .72f, .65f, .74f), new Color(.46f, .435f, .41f, .45f),
                        .35f, 1.45f, .32f * Mathf.Sqrt(readability), .325f);
                    // Glancing strikes can glint. A square hit should read as stone, not a steel plate.
                    if (incoming.sqrMagnitude > .001f && Mathf.Abs(Vector3.Dot(incoming.normalized, safeNormal)) < .38f)
                        EmitDirectionalSparks(item.SparksPs, origin, safeNormal, 2,
                            new Color(1f, .87f, .53f), new Color(1f, .54f, .25f),
                            3.4f, 7.1f, .025f * readability, .095f, Vector3.Reflect(incoming.normalized, safeNormal));
                    EmitAlphaDroplets(
                        item.DropletsPs,
                        origin,
                        safeNormal,
                        11,
                        new Color(0.22f, 0.23f, 0.25f, 0.96f),
                        new Color(0.10f, 0.11f, 0.13f, 0.94f),
                        3.8f,
                        8.6f,
                        0.023f,
                        0.28f);
                    if (spawnDecal) SpawnDecal(point, safeNormal, false, surface, .084f, isPlayerShot);
                    break;
            }

            _activeImpacts.Add(item);
        }

        internal void SpawnKnifeImpact(RaycastHit hit, SurfaceType surface, Vector3 stroke, bool thrust, bool leaveMark = true)
        {
            if (_impactPool == null || surface == SurfaceType.Flesh || hit.normal.sqrMagnitude < .001f) return;
            Vector3 n = hit.normal.normalized;
            Vector3 along = Vector3.ProjectOnPlane(stroke, n);
            if (along.sqrMagnitude < .001f)
                along = Vector3.Cross(n, Mathf.Abs(n.y) < .9f ? Vector3.up : Vector3.right);
            along.Normalize();
            var origin = hit.point + n * .009f;
            var item = TakeImpact(origin, n);
            item.Lifetime = .42f;
            Color tint = new Color(.93f, .90f, .84f, .94f);
            if (surface is SurfaceType.Metal or SurfaceType.Explosive)
            {
                tint = new Color(.85f, .93f, 1f, .98f);
                EmitDirectionalSparks(item.SparksPs, origin, n, thrust ? 3 : 6,
                    new Color(1f,.84f,.42f), new Color(1f,.44f,.13f), 1.7f, 4.6f, .015f, .12f,
                    thrust ? n : along + n * .25f);
            }
            else if (surface == SurfaceType.Glass)
            {
                tint = new Color(.70f, .92f, 1f, .65f);
                EmitAlphaDroplets(item.DropletsPs, origin, n, 4, tint, Color.white, .8f, 2.6f, .012f, .16f);
            }
            else
            {
                if (surface == SurfaceType.Wood) tint = new Color(1f,.76f,.46f,.96f);
                else if (surface == SurfaceType.Dirt) tint = new Color(.62f,.46f,.32f,.82f);
                else if (surface == SurfaceType.Snow) tint = new Color(.79f,.91f,1f,.58f);
                EmitAlphaDroplets(item.DropletsPs, origin, n, thrust ? 2 : 5,
                    tint, tint * .6f, .55f, 2.4f, .010f, .18f);
                EmitHitMist(item.MistPs, origin, n, 2, tint * .48f, tint * .25f, .16f, .52f, .066f, .19f);
            }
            _activeImpacts.Add(item);

            var carrier = hit.collider;
            if (!leaveMark || !carrier || !carrier.enabled || !carrier.gameObject.activeInHierarchy) return;
            float radius = thrust ? Random.Range(.029f,.037f) : Random.Range(.135f,.175f);
            // Keep the line on the struck face, especially at door jambs, thin
            // railings and corners. Don't paint across a gap onto another prop.
            float Extent(Vector3 axis)
            {
                for (int step = 4; step > 0; step--)
                {
                    float distance = radius * step * .25f;
                    var ray = new Ray(hit.point + axis * distance + n * .012f, -n);
                    if (carrier.Raycast(ray, out RaycastHit probe, .024f) &&
                        Mathf.Abs(probe.distance - .012f) < .003f && Vector3.Dot(n, probe.normal) > .97f)
                        return distance;
                }
                return 0f;
            }
            float left = Extent(-along), right = Extent(along);
            if (left + right < .023f) return;
            var mark = TakeDecal(true);
            if (mark == null) return;
            var center = hit.point + along * ((right-left)*.5f) + n * (.0034f + (_decalDepthStep++ & 7) * .00019f);
            var rotation = Quaternion.LookRotation(-n, Vector3.Cross(-n, along));
            mark.Root.transform.SetPositionAndRotation(center, rotation);
            mark.BladeSurface = carrier;
            mark.LocalPoint = carrier.transform.InverseTransformPoint(center);
            mark.LocalRotation = Quaternion.Inverse(carrier.transform.rotation) * rotation;
            mark.UseQuad = true;
            mark.Projector.enabled = false;
            mark.QuadRenderer.sharedMaterial = thrust ? _bladeThrustMat : _bladeSlashMat;
            mark.QuadRenderer.transform.localScale = new Vector3(left+right, thrust ? .023f : .044f, 1f);
            mark.QuadRenderer.enabled = true;
            mark.BaseTint = tint;
            mark.Lifetime = bulletHoleLifetime;
            ApplyMpbColor(mark.QuadRenderer, tint);
        }

        private ImpactBurstItem TakeImpact(Vector3 origin, Vector3 normal)
        {
            var item = _impactPool.Get();
            item.Root.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(normal));
            item.Elapsed = 0f;
            item.Lifetime = 0.72f;
            item.SparksPs.Clear();
            item.MistPs.Clear();
            item.DropletsPs.Clear();
            item.FlashDuration = 0f;
            item.FlashElapsed = 0f;
            item.FlashObject.SetActive(false);
            return item;
        }

        /// <summary>
        /// Spawns a brief, grounded, thin directional gypsum or wood-splinter dust puff strictly
        /// when a TacOpsDestructibleCell fractures/breaks (keeps regular gunfire 100% smoke-free,
        /// and NEVER stamps an orphan bullet-hole decal onto the vanished cell).
        /// </summary>
        public void SpawnBreachFractureDust(Vector3 worldPos, Vector3 breachDirection, SurfaceType surface, bool heavy = false)
        {
            if (_impactPool == null) return;

            int frame = Time.frameCount;
            if (_breachDustFrame != frame)
            {
                _breachDustFrame = frame;
                _breachDustCountThisFrame = 0;
            }
            if (_breachDustCountThisFrame >= 6)
            {
                return;
            }
            _breachDustCountThisFrame++;

            Vector3 dir = breachDirection.sqrMagnitude > 0.001f ? breachDirection.normalized : Vector3.forward;
            ImpactBurstItem item = _impactPool.Get();
            item.Root.transform.SetPositionAndRotation(worldPos, Quaternion.LookRotation(dir));
            item.Elapsed = 0f;
            item.Lifetime = heavy ? 0.78f : 0.64f;
            item.SparksPs.Clear();
            item.MistPs.Clear();
            item.DropletsPs.Clear();
            item.FlashDuration = 0f;
            item.FlashElapsed = 0f;
            item.FlashObject.SetActive(false);

            bool isWood = surface == SurfaceType.Wood;
            if (isWood)
            {
                // Thin warm sawdust / splinter veil exiting the breach (transparent, grounded, dissipates cleanly)
                EmitHitMist(
                    item.MistPs,
                    worldPos + dir * 0.06f,
                    (dir * 0.85f + Vector3.down * 0.15f).normalized,
                    heavy ? 7 : 5,
                    new Color(0.66f, 0.48f, 0.29f, heavy ? 0.30f : 0.24f),
                    new Color(0.42f, 0.28f, 0.16f, heavy ? 0.22f : 0.18f),
                    1.1f,
                    heavy ? 3.4f : 2.5f,
                    heavy ? 0.42f : 0.32f,
                    heavy ? 0.62f : 0.48f);
                EmitHitMist(
                    item.MistPs,
                    worldPos - dir * 0.05f,
                    (-dir * 0.80f + Vector3.up * 0.12f).normalized,
                    heavy ? 3 : 2,
                    new Color(0.60f, 0.44f, 0.26f, 0.18f),
                    new Color(0.38f, 0.25f, 0.14f, 0.14f),
                    0.7f,
                    1.9f,
                    0.28f,
                    0.44f);
                EmitAlphaDroplets(
                    item.DropletsPs,
                    worldPos,
                    dir,
                    heavy ? 16 : 11,
                    new Color(0.56f, 0.37f, 0.19f, 0.96f),
                    new Color(0.28f, 0.17f, 0.09f, 0.94f),
                    3.2f,
                    heavy ? 8.8f : 6.8f,
                    0.036f,
                    0.42f);
            }
            else
            {
                // Thin pale warm gypsum / plaster dust puff exiting the broken drywall cell
                EmitHitMist(
                    item.MistPs,
                    worldPos + dir * 0.06f,
                    (dir * 0.86f + Vector3.down * 0.12f).normalized,
                    heavy ? 8 : 6,
                    new Color(0.89f, 0.87f, 0.82f, heavy ? 0.34f : 0.27f),
                    new Color(0.72f, 0.69f, 0.64f, heavy ? 0.26f : 0.20f),
                    1.0f,
                    heavy ? 3.2f : 2.4f,
                    heavy ? 0.48f : 0.36f,
                    heavy ? 0.68f : 0.54f);
                EmitHitMist(
                    item.MistPs,
                    worldPos - dir * 0.05f,
                    (-dir * 0.80f + Vector3.up * 0.10f).normalized,
                    heavy ? 3 : 2,
                    new Color(0.86f, 0.84f, 0.79f, 0.22f),
                    new Color(0.68f, 0.65f, 0.60f, 0.16f),
                    0.65f,
                    1.8f,
                    0.30f,
                    0.48f);
                EmitAlphaDroplets(
                    item.DropletsPs,
                    worldPos,
                    dir,
                    heavy ? 16 : 12,
                    new Color(0.88f, 0.85f, 0.80f, 0.96f),
                    new Color(0.56f, 0.53f, 0.48f, 0.94f),
                    2.8f,
                    heavy ? 8.2f : 6.4f,
                    0.034f,
                    0.40f);
            }

            _activeImpacts.Add(item);
        }

        public void SpawnExplosion(Vector3 position, float radius)
        {
            if (_explosionPool == null) return;

            float clampedRadius = Mathf.Clamp(radius, 2.5f, 16f);
            ExplosionItem item = _explosionPool.Get();
            item.Root.transform.SetPositionAndRotation(position, Quaternion.identity);
            item.Elapsed = 0f;
            item.TotalDuration = 2.85f;
            item.Radius = clampedRadius;
            item.PeakLightIntensity = Mathf.Lerp(14f, 24f, Mathf.InverseLerp(3f, 10f, clampedRadius));

            item.FireballTransform.gameObject.SetActive(true);
            item.FireballTransform.localScale = Vector3.one * 0.45f;
            ApplyMpbColor(item.FireballRenderer, new Color(5.2f, 2.1f, 0.38f, 1f));

            item.ShockwaveTransform.gameObject.SetActive(true);
            item.ShockwaveTransform.localScale = Vector3.one * 0.5f;
            item.ShockwaveTransform.localRotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
            ApplyMpbColor(item.ShockwaveRenderer, new Color(3.6f, 1.9f, 0.72f, 0.92f));

            item.BlastLight.enabled = true;
            item.BlastLight.intensity = item.PeakLightIntensity;
            item.BlastLight.range = clampedRadius * 2.5f;
            item.BlastLight.color = new Color(1.0f, 0.54f, 0.16f);

            // Stage 3: Rising HDR embers & blast sparks
            item.EmbersPs.Clear();
            for (int i = 0; i < 34; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.85f + 0.2f;
                dir.Normalize();

                ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
                {
                    position = position + dir * Random.Range(0.15f, 0.65f),
                    velocity = dir * Random.Range(4.5f, 13.5f),
                    startSize = Random.Range(0.055f, 0.13f),
                    startLifetime = Random.Range(0.65f, 1.65f),
                    startColor = Color.Lerp(
                        new Color(1.0f, 0.54f, 0.12f, 1f),
                        new Color(0.95f, 0.24f, 0.05f, 1f),
                        Random.value)
                };
                item.EmbersPs.Emit(ep, 1);
            }

            // Stage 4: Dark tactical smoke plume (charcoal-slate, NEVER untinted white!)
            item.SmokePs.Clear();
            for (int i = 0; i < 18; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.9f + 0.35f;
                dir.Normalize();

                float shade = Random.Range(0.22f, 0.34f);
                ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
                {
                    position = position + dir * Random.Range(0.2f, clampedRadius * 0.28f),
                    velocity = dir * Random.Range(1.6f, 4.4f) + Vector3.up * Random.Range(1.2f, 2.6f),
                    startSize = Random.Range(clampedRadius * 0.22f, clampedRadius * 0.38f),
                    startLifetime = Random.Range(1.5f, 2.55f),
                    rotation = Random.Range(0f, 360f),
                    startColor = new Color(shade, shade * 1.04f, shade * 1.10f, Random.Range(0.46f, 0.66f))
                };
                item.SmokePs.Emit(ep, 1);
            }

            // Stage 5: Ground/surface charred blast scorch URP DecalProjector
            if (Physics.Raycast(
                position + Vector3.up * 0.6f,
                Vector3.down,
                out RaycastHit floorHit,
                3.5f,
                TacOpsLayers.WorldGeometryMask,
                QueryTriggerInteraction.Ignore))
            {
                SpawnDecal(floorHit.point, floorHit.normal, true, SurfaceType.Concrete, clampedRadius * 0.56f, true);
            }

            _activeExplosions.Add(item);
        }

        /// <summary>
        /// Spawns a pooled volumetric tactical smoke cloud (reserved for Fire Extinguishers,
        /// smoke grenades, and tactical visual screens — NEVER used on standard bullet impacts).
        /// </summary>
        public void SpawnTacticalSmokeCloud(Vector3 position, float radius = 4.2f, float duration = 9.5f)
        {
            if (_smokeCloudPool == null) return;

            float clampedRadius = Mathf.Clamp(radius, 1.5f, 10.0f);
            float clampedDuration = Mathf.Clamp(duration, 2.5f, 25.0f);

            SmokeCloudItem item = _smokeCloudPool.Get();
            item.Origin = position;
            item.Radius = clampedRadius;
            item.Elapsed = 0f;
            item.EmitDuration = Mathf.Min(clampedDuration * 0.35f, 3.2f);
            item.TotalDuration = clampedDuration;
            item.NextTrickleTime = 0.24f;
            item.Root.transform.SetPositionAndRotation(position, Quaternion.identity);
            item.PlumePs.Clear();

            // Pressurized initial plume discharge that blooms outward to form tactical cover
            float initialLife = Mathf.Clamp(clampedDuration * 0.78f, 2.0f, clampedDuration - 0.35f);
            EmitTacticalSmokePuffs(item.PlumePs, position, clampedRadius, 28, initialLife, initialBurst: true);

            _activeSmokeClouds.Add(item);
        }

        // ------------------------------------------------------------------
        // Active Pool Ticks
        // ------------------------------------------------------------------

        // Sample after the weapon springs. Only the flash follows the weapon;
        // ejected particles and the tracer remain in world space.
        private void LateUpdate()
        {
            TickThermalWake(Time.deltaTime);
            FollowBrake();
            for (int i = 0; i < _activeMuzzles.Count; i++)
            {
                var flash = _activeMuzzles[i];
                if (!flash.Anchor || !flash.CardsObject.activeSelf) continue;
                flash.Root.transform.SetPositionAndRotation(flash.Anchor.position, flash.Anchor.rotation);
            }
        }

        private void TickMuzzleFlashes(float dt)
        {
            for (int i = _activeMuzzles.Count - 1; i >= 0; i--)
            {
                MuzzleFlashItem item = _activeMuzzles[i];
                if (item.Born == Time.frameCount) continue;
                item.Elapsed += dt;

                if (item.Elapsed >= item.FlashDuration)
                {
                    if (item.CardsObject.activeSelf)
                    {
                        item.CardsObject.SetActive(false);
                    }
                }
                else
                {
                    float ft = item.Elapsed / Mathf.Max(0.005f, item.FlashDuration);
                    float scale = item.BaseScale * Mathf.Lerp(1f, .69f, ft * ft);
                    item.CardsObject.transform.localScale = new Vector3(scale, scale, scale * (1f + .48f * ft));
                    Color faded = item.BaseColor;
                    faded.g *= 1f - .49f * ft;
                    faded.b *= 1f - .84f * ft;
                    faded.a *= (1f - ft * ft);
                    ApplyMpbColor(item.CardsRenderer, faded);
                }

                if (item.Elapsed >= item.LightDuration)
                {
                    item.FlashLight.enabled = false;
                }
                else
                {
                    float lt = item.Elapsed / Mathf.Max(0.005f, item.LightDuration);
                    float tail = 1f - lt;
                    item.FlashLight.intensity = item.PeakLightIntensity * tail * (1f - .37f * lt);
                    item.FlashLight.color = Color.Lerp(item.FlashLight.color, new Color(1f, .38f, .12f), lt);
                }

                if (item.Elapsed >= item.TotalDuration)
                {
                    item.Anchor = null;
                    _activeMuzzles.RemoveAt(i);
                    _muzzlePool.Release(item);
                }
            }
        }

        private void TickTracers(float dt)
        {
            if (_activeTracers.Count == 0) return;

            Camera cam = ResolveMainCamera();
            bool hasCam = cam != null;
            Vector3 camPos = hasCam ? cam.transform.position : Vector3.zero;

            for (int i = _activeTracers.Count - 1; i >= 0; i--)
            {
                TracerItem item = _activeTracers[i];
                if (item.Born == Time.frameCount) continue;
                item.TravelDist += item.Speed * dt;

                float tailDist = item.TravelDist - item.StreakLength;
                if (tailDist >= item.TotalDistance - 0.01f)
                {
                    _activeTracers.RemoveAt(i);
                    _tracerPool.Release(item);
                    continue;
                }

                ApplyTracerFrameState(item, hasCam, camPos);
            }
        }


        private void TickImpacts(float dt)
        {
            Camera cam = ResolveMainCamera();

            for (int i = _activeImpacts.Count - 1; i >= 0; i--)
            {
                ImpactBurstItem item = _activeImpacts[i];
                if (item.Born == Time.frameCount) continue;
                item.Elapsed += dt;

                if (item.FlashDuration > 0f && item.FlashObject.activeSelf)
                {
                    item.FlashElapsed += dt;
                    if (item.FlashElapsed >= item.FlashDuration)
                    {
                        item.FlashObject.SetActive(false);
                    }
                    else
                    {
                        float ft = item.FlashElapsed / item.FlashDuration;
                        float s = item.FlashBaseScale * Mathf.Lerp(1.18f, 0.48f, ft);
                        item.FlashTransform.localScale = Vector3.one * s;
                        if (cam != null)
                        {
                            item.FlashTransform.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, item.FlashRoll);
                        }

                        Color c = item.FlashBaseColor;
                        c.a *= (1f - ft);
                        ApplyMpbColor(item.FlashRenderer, c);
                    }
                }

                if (item.Elapsed >= item.Lifetime)
                {
                    _activeImpacts.RemoveAt(i);
                    _impactPool.Release(item);
                }
            }
        }

        private void TickDecals(float dt)
        {
            for (int i = _activeDecals.Count - 1; i >= 0; i--)
            {
                DecalItem item = _activeDecals[i];
                item.Elapsed += dt;
                float remaining = item.Lifetime - item.Elapsed;
                if (!ReferenceEquals(item.BladeSurface, null))
                {
                    // Follow a moving prop and retire immediately when a panel
                    // is broken. The pool keeps ownership of the quad.
                    var owner = item.BladeSurface;
                    if (!owner || !owner.enabled || !owner.gameObject.activeInHierarchy) remaining = 0f;
                    else if (!owner.gameObject.isStatic)
                    {
                        var t = owner.transform;
                        item.Root.transform.SetPositionAndRotation(t.TransformPoint(item.LocalPoint),
                            t.rotation * item.LocalRotation);
                    }
                }

                if (remaining <= 0f)
                {
                    if (!item.IsPlayerShot && _activeBotDecalCount > 0) _activeBotDecalCount--;
                    _activeDecals.RemoveAt(i);
                    _decalPool.Release(item);
                }
                else if (remaining < 4.0f)
                {
                    float fade = Mathf.Clamp01(remaining / 4.0f);
                    if (item.UseQuad && item.QuadRenderer != null)
                    {
                        Color col = item.BaseTint;
                        col.a *= fade;
                        ApplyMpbColor(item.QuadRenderer, col);
                    }
                    else if (item.Projector != null)
                    {
                        item.Projector.fadeFactor = fade;
                    }
                }
            }
        }

        private void TickExplosions(float dt)
        {
            Camera cam = ResolveMainCamera();

            for (int i = _activeExplosions.Count - 1; i >= 0; i--)
            {
                ExplosionItem item = _activeExplosions[i];
                item.Elapsed += dt;

                // Stage 1: Expanding HDR fireball core (0..0.42s)
                const float fireballDur = 0.42f;
                if (item.Elapsed < fireballDur)
                {
                    float ft = item.Elapsed / fireballDur;
                    float easeOut = 1f - Mathf.Pow(1f - ft, 3f);
                    float size = Mathf.Lerp(0.45f, item.Radius * 0.68f, easeOut);
                    item.FireballTransform.localScale = Vector3.one * size;
                    if (cam != null)
                    {
                        item.FireballTransform.rotation = cam.transform.rotation;
                    }

                    Color col = Color.Lerp(
                        new Color(5.2f, 2.15f, 0.40f, 1.0f),
                        new Color(1.8f, 0.28f, 0.05f, 0.0f),
                        ft);
                    ApplyMpbColor(item.FireballRenderer, col);
                }
                else if (item.FireballTransform.gameObject.activeSelf)
                {
                    item.FireballTransform.gameObject.SetActive(false);
                }

                // Stage 2: Expanding shockwave ring (0..0.26s)
                const float ringDur = 0.26f;
                if (item.Elapsed < ringDur)
                {
                    float rt = item.Elapsed / ringDur;
                    float easeOut = 1f - Mathf.Pow(1f - rt, 3f);
                    float ringSize = Mathf.Lerp(0.55f, item.Radius * 1.75f, easeOut);
                    item.ShockwaveTransform.localScale = Vector3.one * ringSize;

                    Color ringCol = new Color(3.6f, 1.85f, 0.72f, (1f - rt) * 0.90f);
                    ApplyMpbColor(item.ShockwaveRenderer, ringCol);
                }
                else if (item.ShockwaveTransform.gameObject.activeSelf)
                {
                    item.ShockwaveTransform.gameObject.SetActive(false);
                }

                // Stage 5: Forward+ dynamic orange explosion light flicker (0..0.46s)
                const float lightDur = 0.46f;
                if (item.Elapsed < lightDur)
                {
                    float lt = item.Elapsed / lightDur;
                    float flicker = 0.88f + 0.12f * Mathf.Sin(item.Elapsed * 75f);
                    item.BlastLight.intensity = item.PeakLightIntensity * Mathf.Pow(1f - lt, 1.8f) * flicker;
                }
                else
                {
                    item.BlastLight.enabled = false;
                }

                if (item.Elapsed >= item.TotalDuration)
                {
                    _activeExplosions.RemoveAt(i);
                    _explosionPool.Release(item);
                }
            }
        }

        private void TickSmokeClouds(float dt)
        {
            for (int i = _activeSmokeClouds.Count - 1; i >= 0; i--)
            {
                SmokeCloudItem item = _activeSmokeClouds[i];
                item.Elapsed += dt;

                // Sustained pressurized hiss refreshes core density during the first ~35% of cloud duration
                if (item.Elapsed < item.EmitDuration && item.Elapsed >= item.NextTrickleTime)
                {
                    item.NextTrickleTime += 0.26f;
                    float remaining = Mathf.Max(0.8f, item.TotalDuration - item.Elapsed);
                    EmitTacticalSmokePuffs(item.PlumePs, item.Origin, item.Radius, 2, remaining * 0.92f, initialBurst: false);
                }

                if (item.Elapsed >= item.TotalDuration)
                {
                    _activeSmokeClouds.RemoveAt(i);
                    _smokeCloudPool.Release(item);
                }
            }
        }

        // ------------------------------------------------------------------
        // Decal Spawning (Player-Prioritized Pooled Surface Quads, 128 Cap)
        // ------------------------------------------------------------------

        private DecalItem TakeDecal(bool isPlayerShot)
        {
            if (_decalPool == null) return null;

            int cap = Mathf.Max(32, decalPoolMaxActive);
            int maxBotDecals = Mathf.Max(16, cap / 3); // Reserve >= 2/3 (~85 of 128) exclusively for player shots!

            // Throttle non-player FFA bot decals by evicting the oldest bot decal rather than wiping player hits
            if (!isPlayerShot && _activeBotDecalCount >= maxBotDecals)
            {
                if (!TryReleaseOldestDecal(preferBotOnly: true))
                {
                    return null;
                }
            }

            while (_activeDecals.Count >= cap)
            {
                if (!TryReleaseOldestDecal(preferBotOnly: true))
                {
                    TryReleaseOldestDecal(preferBotOnly: false);
                }
            }

            DecalItem item = _decalPool.Get();
            item.IsPlayerShot = isPlayerShot;
            item.Elapsed = 0f;
            if (!isPlayerShot) _activeBotDecalCount++;
            _activeDecals.Add(item);
            return item;
        }

        private void SpawnDecal(Vector3 point, Vector3 normal, bool isScorch, SurfaceType surface, float sizeMeters, bool isPlayerShot = false)
        {
            var item = TakeDecal(isPlayerShot);
            if (item == null) return;
            Vector3 safeNormal = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            Quaternion rot = Quaternion.LookRotation(-safeNormal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            // Monotonic micro-offset prevents Z-fighting on overlapping shotgun pellet / full-auto bursts
            float normalBias = isScorch ? 0.025f : (0.006f + (_decalDepthStep++ & 15) * 0.00045f);
            item.Root.transform.SetPositionAndRotation(point + safeNormal * normalBias, rot);

            bool useQuad = !isScorch && item.QuadRenderer != null && _bulletHoleQuadMat != null;
            item.UseQuad = useQuad;

            if (useQuad)
            {
                if (item.Projector != null && item.Projector.enabled)
                {
                    item.Projector.enabled = false;
                }

                float scale = sizeMeters * Random.Range(0.86f, 1.18f);
                item.QuadRenderer.transform.localScale = new Vector3(scale, scale, 1f);
                item.QuadRenderer.sharedMaterial = (surface == SurfaceType.Wood && _woodBulletHoleQuadMat != null)
                    ? _woodBulletHoleQuadMat
                    : _bulletHoleQuadMat;
                item.QuadRenderer.enabled = true;

                Color tint;
                switch (surface)
                {
                    case SurfaceType.Metal:
                    case SurfaceType.Explosive:
                        tint = new Color(0.82f, 0.88f, 0.96f, 0.94f);
                        break;
                    case SurfaceType.Wood:
                        tint = new Color(0.92f, 0.74f, 0.50f, 0.96f);
                        break;
                    case SurfaceType.Dirt:
                        tint = new Color(0.56f, 0.46f, 0.34f, 0.86f);
                        break;
                    case SurfaceType.Drywall:
                        tint = new Color(0.92f, 0.90f, 0.86f, 0.92f);
                        break;
                    default:
                        tint = new Color(0.88f, 0.90f, 0.92f, 0.94f);
                        break;
                }
                item.BaseTint = tint;
                ApplyMpbColor(item.QuadRenderer, tint);
            }
            else
            {
                if (item.QuadRenderer != null && item.QuadRenderer.enabled)
                {
                    item.QuadRenderer.enabled = false;
                }

                Material chosenMat;
                if (isScorch)
                {
                    chosenMat = blastScorchDecalMat != null ? blastScorchDecalMat : _fallbackScorchDecalMat;
                }
                else if (surface == SurfaceType.Metal || surface == SurfaceType.Explosive)
                {
                    chosenMat = bulletHoleMetalDecalMat != null ? bulletHoleMetalDecalMat : _fallbackMetalDecalMat;
                }
                else if (surface == SurfaceType.Wood && _fallbackWoodDecalMat != null)
                {
                    chosenMat = _fallbackWoodDecalMat;
                }
                else
                {
                    chosenMat = bulletHoleConcreteDecalMat != null ? bulletHoleConcreteDecalMat : _fallbackConcreteDecalMat;
                }

                if (item.Projector != null && chosenMat != null)
                {
                    item.Projector.enabled = true;
                    item.Projector.material = chosenMat;
                    float depth = isScorch ? 0.75f : 0.24f;
                    item.Projector.size = new Vector3(sizeMeters, sizeMeters, depth);
                    item.Projector.pivot = new Vector3(0f, 0f, depth * 0.5f);
                    item.Projector.drawDistance = isScorch ? 75f : 52f;
                    item.Projector.fadeFactor = 1f;
                }
            }

            item.Lifetime = isScorch ? blastScorchLifetime : (isPlayerShot ? bulletHoleLifetime : bulletHoleLifetime * 0.55f);
        }

        private bool TryReleaseOldestDecal(bool preferBotOnly)
        {
            if (_activeDecals.Count == 0) return false;
            int idx = -1;
            if (preferBotOnly)
            {
                for (int i = 0; i < _activeDecals.Count; i++)
                {
                    if (!_activeDecals[i].IsPlayerShot)
                    {
                        idx = i;
                        break;
                    }
                }
            }
            else
            {
                idx = 0;
            }

            if (idx < 0) return false;
            DecalItem victim = _activeDecals[idx];
            if (!victim.IsPlayerShot && _activeBotDecalCount > 0) _activeBotDecalCount--;
            _activeDecals.RemoveAt(idx);
            _decalPool.Release(victim);
            return true;
        }

        private Camera ResolveMainCamera()
        {
            if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
            {
                _cachedMainCamera = Camera.main;
            }
            return _cachedMainCamera;
        }

        // ------------------------------------------------------------------
        // Particle Emit & Flash Helpers (Zero Allocations)
        // ------------------------------------------------------------------

        private void ArmImpactFlash(ImpactBurstItem item, float scale, float duration, Color hdrColor)
        {
            if (item == null || item.FlashObject == null) return;

            item.FlashBaseScale = scale;
            item.FlashDuration = duration;
            item.FlashElapsed = 0f;
            item.FlashRoll = Random.Range(0f, 360f);
            item.FlashBaseColor = hdrColor;

            Camera cam = ResolveMainCamera();
            if (cam != null)
            {
                item.FlashTransform.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, item.FlashRoll);
            }

            item.FlashTransform.localScale = Vector3.one * scale;
            item.FlashObject.SetActive(true);
            ApplyMpbColor(item.FlashRenderer, hdrColor);
        }

        private static void EmitDirectionalSparks(
            ParticleSystem ps,
            Vector3 origin,
            Vector3 normal,
            int count,
            Color hotColor,
            Color coolColor,
            float minSpeed,
            float maxSpeed,
            float size,
            float lifetime,
            Vector3 reflection = default)
        {
            if (ps == null) return;

            for (int i = 0; i < count; i++)
            {
                Vector3 randVec = Random.insideUnitSphere;
                float normalProj = Vector3.Dot(randVec, normal);
                if (normalProj < 0f)
                {
                    // Reflect inward vectors to outward hemisphere so 100% of sparks visibly ricochet off the surface
                    randVec -= normal * (normalProj * 2f);
                }

                Vector3 dir = reflection.sqrMagnitude > .001f
                    ? (reflection + randVec * .48f + normal * .094f).normalized
                    : (normal * Random.Range(.07f, .48f) + randVec).normalized;
                Vector3 vel = dir * Random.Range(minSpeed, maxSpeed) + Vector3.up * Random.Range(.12f, .72f);
                ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
                {
                    position = origin + normal * 0.01f,
                    velocity = vel,
                    startSize = size * Random.Range(0.72f, 1.35f),
                    startLifetime = lifetime * Random.Range(0.68f, 1.25f),
                    startColor = Color.Lerp(hotColor, coolColor, Random.value)
                };
                ps.Emit(ep, 1);
            }
        }

        private static void EmitTacticalSmokePuffs(
            ParticleSystem ps,
            Vector3 origin,
            float radius,
            int count,
            float baseLifetime,
            bool initialBurst)
        {
            if (ps == null) return;

            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.65f + 0.10f;
                dir.Normalize();

                float spawnOffset = initialBurst
                    ? Random.Range(0.15f, radius * 0.42f)
                    : Random.Range(0.08f, radius * 0.24f);
                float speed = initialBurst
                    ? Random.Range(radius * 0.45f, radius * 1.05f)
                    : Random.Range(radius * 0.22f, radius * 0.52f);

                // Cool slate/CO2-tinted tactical smoke (NEVER untinted solid white cards)
                float shade = Random.Range(0.68f, 0.84f);
                ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
                {
                    position = origin + Vector3.up * 0.22f + dir * spawnOffset,
                    velocity = dir * speed + Vector3.up * Random.Range(0.18f, 0.58f),
                    startSize = Random.Range(radius * 0.36f, radius * 0.62f),
                    startLifetime = baseLifetime * Random.Range(0.78f, 1.04f),
                    rotation = Random.Range(0f, 360f),
                    angularVelocity = Random.Range(-32f, 32f),
                    startColor = new Color(shade * 0.95f, shade * 0.98f, shade * 1.03f, Random.Range(0.58f, 0.78f))
                };
                ps.Emit(ep, 1);
            }
        }

        private static void EmitHitMist(
            ParticleSystem ps,
            Vector3 origin,
            Vector3 normal,
            int count,
            Color lightTone,
            Color darkTone,
            float minSpeed,
            float maxSpeed,
            float size,
            float lifetime)
        {
            if (ps == null) return;

            for (int i = 0; i < count; i++)
            {
                // Tight directional dark-crimson spray along impact normal
                Vector3 dir = (normal * 0.82f + Random.insideUnitSphere * 0.58f).normalized;
                ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
                {
                    position = origin + dir * Random.Range(0.01f, 0.04f),
                    velocity = dir * Random.Range(minSpeed, maxSpeed) + Vector3.up * Random.Range(0.10f, 0.45f),
                    startSize = size * Random.Range(0.75f, 1.25f),
                    startLifetime = lifetime * Random.Range(0.72f, 1.18f),
                    rotation = Random.Range(0f, 360f),
                    angularVelocity = Random.Range(-80f, 80f),
                    startColor = Color.Lerp(lightTone, darkTone, Random.value)
                };
                ps.Emit(ep, 1);
            }
        }

        private ParticleSystem _plateChips;

        private void BuildArmorChips()
        {
            // A single prewarmed mesh emitter, without per-hit GameObjects or rigid bodies.
            var root = new GameObject("Ceramic flakes");
            root.transform.SetParent(_poolRoot, false);
            var ps = _plateChips = root.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.45f;
            main.startRotation3D = true;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var collisions = ps.collision;
            collisions.enabled = true;
            collisions.type = ParticleSystemCollisionType.World;
            collisions.collidesWith = TacOpsLayers.EnvironmentMask;
            collisions.quality = ParticleSystemCollisionQuality.Low;
            collisions.enableDynamicColliders = false;
            collisions.bounce = .29f;
            collisions.dampen = .38f;
            collisions.lifetimeLoss = .28f;
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-16f, 16f);
            spin.y = new ParticleSystem.MinMaxCurve(3f, 14f);
            spin.z = new ParticleSystem.MinMaxCurve(-18f, 12f);
            var fade = ps.sizeOverLifetime;
            fade.enabled = true;
            fade.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0, 1), new Keyframe(.62f, 1), new Keyframe(1, 0)));
            Vector3[] p = { new Vector3(-.48f,-.28f,0), new Vector3(.43f,-.16f,0),
                new Vector3(.24f,.15f,0), new Vector3(-.18f,.34f,0), new Vector3(0,0,.12f),
                new Vector3(-.06f,0,-.09f) };
            int[] facets = {0,1,4, 1,2,4, 2,3,4, 3,0,4, 1,0,5, 2,1,5, 3,2,5, 0,3,5};
            var verts = new Vector3[facets.Length];
            for (int i = 0; i < facets.Length; i++) { verts[i] = p[facets[i]]; facets[i] = i; }
            var mesh = new Mesh { name = "Plate chip", vertices = verts, triangles = facets };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var mat = new Material(_brassCasingMat) { name = "Exposed ceramic" };
            mat.SetColor("_BaseColor", new Color(.35f,.41f,.46f));
            mat.SetFloat("_Metallic", .46f);
            mat.SetFloat("_Smoothness", .56f);
            _ownedAssets.Add(mesh);
            _ownedAssets.Add(mat);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = mesh;
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void ScatterArmorChips(Vector3 origin, Vector3 normal, bool helmet)
        {
            if (_plateChips == null) return;
            for (int i = 0; i < (helmet ? 6 : 10); i++)
            {
                var dir = Vector3.ProjectOnPlane(Random.insideUnitSphere, normal) * 3.7f +
                    normal * Random.Range(.6f, 2.6f) + Vector3.up * Random.Range(.35f, 1.85f);
                var chip = new ParticleSystem.EmitParams {
                    position = origin, velocity = dir, startLifetime = Random.Range(.36f,.64f),
                    startSize = Random.Range(.033f, helmet ? .076f : .108f),
                    rotation3D = Random.insideUnitSphere * 180f };
                _plateChips.Emit(chip, 1);
            }
        }

        private static void EmitAlphaDroplets(
            ParticleSystem ps,
            Vector3 origin,
            Vector3 normal,
            int count,
            Color primaryColor,
            Color secondaryColor,
            float minSpeed,
            float maxSpeed,
            float size,
            float lifetime)
        {
            if (ps == null) return;

            for (int i = 0; i < count; i++)
            {
                Vector3 randVec = Random.insideUnitSphere;
                float normalProj = Vector3.Dot(randVec, normal);
                if (normalProj < 0f)
                {
                    randVec -= normal * (normalProj * 2f);
                }

                Vector3 dir = (normal * Random.Range(0.40f, 0.96f) + randVec * 0.72f).normalized;
                ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
                {
                    position = origin + dir * 0.02f,
                    velocity = dir * Random.Range(minSpeed, maxSpeed) + Vector3.up * Random.Range(0.35f, 1.25f),
                    startSize = size * Random.Range(0.72f, 1.32f),
                    startLifetime = lifetime * Random.Range(0.68f, 1.22f),
                    startColor = Color.Lerp(primaryColor, secondaryColor, Random.value)
                };
                ps.Emit(ep, 1);
            }
        }

        // ------------------------------------------------------------------
        // ObjectPool Construction & Pre-Warming
        // ------------------------------------------------------------------

        private void InitializePools()
        {
            int effectiveMuzzlePrewarm = Mathf.Max(12, muzzlePoolPrewarm);
            int effectiveTracerPrewarm = Mathf.Max(44, tracerPoolPrewarm);
            int effectiveShellPrewarm = Mathf.Max(32, shellPoolPrewarm);
            int effectiveImpactPrewarm = Mathf.Max(28, impactPoolPrewarm);

            _muzzlePool = new UnityEngine.Pool.ObjectPool<MuzzleFlashItem>(
                CreateMuzzleFlashItem,
                item => item.Root.SetActive(true),
                item =>
                {
                    item.FlashLight.enabled = false;
                    item.CardsObject.SetActive(false);
                    item.Root.SetActive(false);
                },
                item => { if (item.Root != null) Destroy(item.Root); },
                collectionCheck: false,
                defaultCapacity: effectiveMuzzlePrewarm,
                maxSize: 32);

            _tracerPool = new UnityEngine.Pool.ObjectPool<TracerItem>(
                CreateTracerItem,
                item => item.Root.SetActive(true),
                item => item.Root.SetActive(false),
                item => { if (item.Root != null) Destroy(item.Root); },
                collectionCheck: false,
                defaultCapacity: effectiveTracerPrewarm,
                maxSize: 128);

            _shellPool = new UnityEngine.Pool.ObjectPool<ShellCasingItem>(
                CreateShellCasingItem,
                item => item.Root.SetActive(true),
                item => item.Root.SetActive(false),
                item => { if (item.Root != null) Destroy(item.Root); },
                collectionCheck: false,
                defaultCapacity: effectiveShellPrewarm,
                maxSize: 64);

            _impactPool = new UnityEngine.Pool.ObjectPool<ImpactBurstItem>(
                CreateImpactBurstItem,
                item => { item.Born = Time.frameCount; item.Root.SetActive(true); },
                item =>
                {
                    item.FlashObject.SetActive(false);
                    item.Root.SetActive(false);
                },
                item => { if (item.Root != null) Destroy(item.Root); },
                collectionCheck: false,
                defaultCapacity: effectiveImpactPrewarm,
                maxSize: 64);

            _decalPool = new UnityEngine.Pool.ObjectPool<DecalItem>(
                CreateDecalItem,
                item => item.Root.SetActive(true),
                item => { item.BladeSurface = null; item.Root.SetActive(false); },
                item => { if (item.Root != null) Destroy(item.Root); },
                collectionCheck: false,
                defaultCapacity: Mathf.Min(16, decalPoolMaxActive),
                maxSize: Mathf.Max(16, decalPoolMaxActive + 8));

            _explosionPool = new UnityEngine.Pool.ObjectPool<ExplosionItem>(
                CreateExplosionItem,
                item => item.Root.SetActive(true),
                item =>
                {
                    item.BlastLight.enabled = false;
                    item.Root.SetActive(false);
                },
                item => { if (item.Root != null) Destroy(item.Root); },
                collectionCheck: false,
                defaultCapacity: explosionPoolPrewarm,
                maxSize: 12);

            int effectiveSmokePrewarm = Mathf.Max(2, smokeCloudPoolPrewarm);
            _smokeCloudPool = new UnityEngine.Pool.ObjectPool<SmokeCloudItem>(
                CreateSmokeCloudItem,
                item => item.Root.SetActive(true),
                item =>
                {
                    item.PlumePs.Clear();
                    item.Root.SetActive(false);
                },
                item => { if (item.Root != null) Destroy(item.Root); },
                collectionCheck: false,
                defaultCapacity: effectiveSmokePrewarm,
                maxSize: 12);

            PrewarmPool(_muzzlePool, effectiveMuzzlePrewarm);
            PrewarmPool(_tracerPool, effectiveTracerPrewarm);
            PrewarmPool(_shellPool, effectiveShellPrewarm);
            PrewarmPool(_impactPool, effectiveImpactPrewarm);
            PrewarmPool(_decalPool, Mathf.Min(16, decalPoolMaxActive));
            PrewarmPool(_explosionPool, explosionPoolPrewarm);
            PrewarmPool(_smokeCloudPool, effectiveSmokePrewarm);
        }

        private static void PrewarmPool<T>(UnityEngine.Pool.ObjectPool<T> pool, int count) where T : class
        {
            if (pool == null || count <= 0) return;
            T[] temp = new T[count];
            for (int i = 0; i < count; i++) temp[i] = pool.Get();
            for (int i = 0; i < count; i++) pool.Release(temp[i]);
        }

        private MuzzleFlashItem CreateMuzzleFlashItem()
        {
            GameObject root = new GameObject("Pooled_MuzzleFlash");
            root.transform.SetParent(_poolRoot, false);

            GameObject cardsGo = new GameObject("FlashCards");
            cardsGo.transform.SetParent(root.transform, false);
            MeshFilter mf = cardsGo.AddComponent<MeshFilter>();
            mf.sharedMesh = _muzzleCardsMesh;
            MeshRenderer mr = cardsGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _muzzleFlashMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            Light flashLight = root.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.shadows = LightShadows.None;
            flashLight.range = 6.5f;
            flashLight.intensity = 4.4f;
            flashLight.color = new Color(1f, 0.76f, 0.40f);
            flashLight.enabled = false;

            // Wispy low-alpha cordite ribbon with smooth fade-in (0..0.12), fade-out (0.35..1.0), and soft turbulence
            ParticleSystem wisp = CreateCorditeWispParticleSystem(root.transform, _corditeSmokeMat);

            // Micro incandescent gunpowder sparks for crisp barrel blast readability
            ParticleSystem muzzleSparks = CreateConfiguredParticleSystem(
                root.transform,
                "MuzzleSparks",
                _additiveSparkMat,
                true,
                0.35f,
                1.2f,
                0.45f,
                TacOpsPalette.AccentAmber,
                // Close to the eye the default velocity stretch can span half a pistol.
                velocityScale: .009f,
                lengthScale: 1.32f);

            root.SetActive(false);

            return new MuzzleFlashItem
            {
                Root = root,
                CardsObject = cardsGo,
                CardsRenderer = mr,
                FlashLight = flashLight,
                SmokeWisp = wisp,
                MuzzleSparks = muzzleSparks
            };
        }

        private TracerItem CreateTracerItem()
        {
            GameObject root = new GameObject("Pooled_Tracer");
            root.transform.SetParent(_poolRoot, false);

            LineRenderer lr = root.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 4;
            lr.numCapVertices = 2;
            lr.sharedMaterial = _tracerMat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.textureMode = LineTextureMode.Stretch;
            root.SetActive(false);

            return new TracerItem
            {
                Root = root,
                Line = lr,
                CachedGradient = new Gradient(),
                CachedColorKeys = new GradientColorKey[4],
                CachedAlphaKeys = new GradientAlphaKey[4]
            };
        }

        private ShellCasingItem CreateShellCasingItem()
        {
            GameObject root = new GameObject("Pooled_ShellCasing");
            root.transform.SetParent(_poolRoot, false);

            MeshFilter mf = root.AddComponent<MeshFilter>();
            mf.sharedMesh = _shellMesh;
            MeshRenderer mr = root.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _brassCasingMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            root.SetActive(false);

            return new ShellCasingItem { Root = root, Mesh = mf, Renderer = mr };
        }

        private ImpactBurstItem CreateImpactBurstItem()
        {
            GameObject root = new GameObject("Pooled_ImpactBurst");
            root.transform.SetParent(_poolRoot, false);

            // One reusable emitter per role; dust and mist share the neutral soft texture.
            ParticleSystem sparks = CreateConfiguredParticleSystem(
                root.transform,
                "Sparks",
                _additiveSparkMat,
                true,
                1.46f, .76f, .36f, TacOpsPalette.AccentAmber,
                velocityScale: .047f, lengthScale: 2.05f, enableWorldBounce: true);

            ParticleSystem mist = CreateConfiguredParticleSystem(
                root.transform,
                "CrimsonMist",
                _crimsonMistMat,
                false,
                0.65f,
                3.20f,
                1.12f,
                new Color(0.42f, 0.03f, 0.04f, 0.82f));

            ParticleSystem droplets = CreateConfiguredParticleSystem(
                root.transform,
                "ImpactDroplets",
                _alphaDropletMat,
                true,
                1.75f,
                0.42f,
                0.52f,
                new Color(0.32f, 0.02f, 0.03f, 0.94f),
                velocityScale: 0.052f,
                lengthScale: 2.1f);

            GameObject flashGo = new GameObject("ImpactFlash");
            flashGo.transform.SetParent(root.transform, false);
            flashGo.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
            MeshRenderer flashMr = flashGo.AddComponent<MeshRenderer>();
            flashMr.sharedMaterial = _impactFlashMat;
            flashMr.shadowCastingMode = ShadowCastingMode.Off;
            flashMr.receiveShadows = false;
            flashGo.SetActive(false);

            root.SetActive(false);

            return new ImpactBurstItem
            {
                Root = root,
                SparksPs = sparks,
                MistPs = mist,
                DropletsPs = droplets,
                FlashObject = flashGo,
                FlashTransform = flashGo.transform,
                FlashRenderer = flashMr
            };
        }

        private DecalItem CreateDecalItem()
        {
            GameObject root = new GameObject("Pooled_Decal");
            root.transform.SetParent(_poolRoot, false);

            // Lightweight surface-aligned quad (100% crisp across PC & WebGL, distinct surface tinting, zero decal pass cost)
            GameObject quadGo = new GameObject("HoleQuad");
            quadGo.transform.SetParent(root.transform, false);
            quadGo.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
            MeshRenderer quadMr = quadGo.AddComponent<MeshRenderer>();
            quadMr.sharedMaterial = _bulletHoleQuadMat;
            quadMr.shadowCastingMode = ShadowCastingMode.Off;
            quadMr.receiveShadows = false;
            quadMr.enabled = false;

            DecalProjector projector = root.AddComponent<DecalProjector>();
            projector.scaleMode = DecalScaleMode.ScaleInvariant;
            projector.material = bulletHoleConcreteDecalMat != null ? bulletHoleConcreteDecalMat : _fallbackConcreteDecalMat;
            projector.size = new Vector3(0.15f, 0.15f, 0.24f);
            projector.pivot = new Vector3(0f, 0f, 0.12f);
            projector.drawDistance = 52f;
            projector.fadeScale = 0.85f;
            projector.enabled = false;
            root.SetActive(false);

            return new DecalItem
            {
                Root = root,
                Projector = projector,
                QuadRenderer = quadMr,
                BaseTint = Color.white
            };
        }

        private ExplosionItem CreateExplosionItem()
        {
            GameObject root = new GameObject("Pooled_Explosion");
            root.transform.SetParent(_poolRoot, false);

            GameObject fireballGo = new GameObject("FireballCore");
            fireballGo.transform.SetParent(root.transform, false);
            fireballGo.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
            MeshRenderer fireballMr = fireballGo.AddComponent<MeshRenderer>();
            fireballMr.sharedMaterial = _fireballMat;
            fireballMr.shadowCastingMode = ShadowCastingMode.Off;
            fireballMr.receiveShadows = false;

            GameObject shockGo = new GameObject("ShockwaveRing");
            shockGo.transform.SetParent(root.transform, false);
            shockGo.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
            MeshRenderer shockMr = shockGo.AddComponent<MeshRenderer>();
            shockMr.sharedMaterial = _shockwaveMat;
            shockMr.shadowCastingMode = ShadowCastingMode.Off;
            shockMr.receiveShadows = false;

            Light lightComp = root.AddComponent<Light>();
            lightComp.type = LightType.Point;
            lightComp.shadows = LightShadows.None;
            lightComp.color = new Color(1.0f, 0.54f, 0.16f);
            lightComp.intensity = 18f;
            lightComp.range = 16f;
            lightComp.enabled = false;

            // Palette-derived startColors: Embers (#FF8C32), DarkSmoke (#2A303A)
            ParticleSystem embers = CreateConfiguredParticleSystem(
                root.transform,
                "Embers",
                _additiveSparkMat,
                true,
                0.75f,
                0.2f,
                0.35f,
                new Color(1.0f, 0.549f, 0.196f, 1f));
            ParticleSystem smoke = CreateConfiguredParticleSystem(
                root.transform,
                "DarkSmoke",
                _alphaSmokeMat,
                false,
                -0.08f,
                0.65f,
                2.3f,
                new Color(0.165f, 0.188f, 0.227f, 0.80f));
            root.SetActive(false);

            return new ExplosionItem
            {
                Root = root,
                FireballTransform = fireballGo.transform,
                FireballRenderer = fireballMr,
                ShockwaveTransform = shockGo.transform,
                ShockwaveRenderer = shockMr,
                BlastLight = lightComp,
                EmbersPs = embers,
                SmokePs = smoke
            };
        }

        private SmokeCloudItem CreateSmokeCloudItem()
        {
            GameObject root = new GameObject("Pooled_TacticalSmokeCloud");
            root.transform.SetParent(_poolRoot, false);

            GameObject psGo = new GameObject("TacticalSmokePlume");
            psGo.transform.SetParent(root.transform, false);

            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.025f;
            main.maxParticles = 96;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.74f, 0.78f, 0.82f, 0.72f));

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.LimitVelocityOverLifetimeModule limitVel = ps.limitVelocityOverLifetime;
            limitVel.enabled = true;
            limitVel.drag = 2.15f;
            limitVel.dampen = 0.35f;

            ParticleSystem.ColorOverLifetimeModule colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.95f, 0.97f, 1.0f), 0f),
                    new GradientColorKey(new Color(0.80f, 0.84f, 0.88f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.0f, 0.00f),
                    new GradientAlphaKey(1.0f, 0.10f),
                    new GradientAlphaKey(0.94f, 0.70f),
                    new GradientAlphaKey(0.0f, 1.00f)
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.45f),
                new Keyframe(0.22f, 1.00f),
                new Keyframe(1.00f, 1.55f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.32f;
            noise.frequency = 0.65f;
            noise.scrollSpeed = 0.35f;
            noise.octaveCount = 2;
            noise.damping = true;

            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _alphaSmokeMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.renderMode = ParticleSystemRenderMode.Billboard;

            root.SetActive(false);

            return new SmokeCloudItem
            {
                Root = root,
                PlumePs = ps
            };
        }

        private static ParticleSystem CreateCorditeWispParticleSystem(Transform parent, Material mat)
        {
            GameObject go = new GameObject("MuzzleWisp");
            go.transform.SetParent(parent, false);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.22f; // Gentle thermal lift away from sightline
            main.maxParticles = 12;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.56f, 0.60f, 0.66f, 0.13f));

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.LimitVelocityOverLifetimeModule limitVel = ps.limitVelocityOverLifetime;
            limitVel.enabled = true;
            limitVel.drag = 2.6f;
            limitVel.dampen = 0.35f;

            // Smooth fade-in (0..0.12) and fast soft dissipation (0.35..1.0) so zero harsh balls ever pop over the optic
            ParticleSystem.ColorOverLifetimeModule colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.95f, 0.96f, 1.0f), 0f),
                    new GradientColorKey(new Color(0.84f, 0.88f, 0.94f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.0f, 0.00f),
                    new GradientAlphaKey(1.0f, 0.12f),
                    new GradientAlphaKey(0.82f, 0.35f),
                    new GradientAlphaKey(0.0f, 1.00f)
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            // Compact gentle wisp curl expansion (never balloons into a sight-blocking wall)
            ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.55f),
                new Keyframe(0.30f, 1.00f),
                new Keyframe(1.00f, 1.38f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // Soft organic cordite curl turbulence
            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.28f;
            noise.frequency = 2.6f;
            noise.scrollSpeed = 1.4f;
            noise.octaveCount = 2;
            noise.damping = true;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.renderMode = ParticleSystemRenderMode.Billboard;

            return ps;
        }

        private static ParticleSystem CreateConfiguredParticleSystem(
            Transform parent,
            string childName,
            Material mat,
            bool stretchedBillboard,
            float gravityModifier,
            float drag,
            float endSizeScale,
            Color defaultStartColor,
            float velocityScale = 0.065f,
            float lengthScale = 2.4f,
            bool enableWorldBounce = false)
        {
            GameObject go = new GameObject(childName);
            go.transform.SetParent(parent, false);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravityModifier;
            main.maxParticles = enableWorldBounce ? 96 : 64;
            main.startColor = new ParticleSystem.MinMaxGradient(defaultStartColor);

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.LimitVelocityOverLifetimeModule limitVel = ps.limitVelocityOverLifetime;
            limitVel.enabled = drag > 0.01f;
            limitVel.drag = drag;
            limitVel.dampen = 0.25f;

            if (enableWorldBounce)
            {
                ParticleSystem.CollisionModule collision = ps.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.World;
                collision.mode = ParticleSystemCollisionMode.Collision3D;
                collision.collidesWith = TacOpsLayers.WorldGeometryMask;
                collision.bounce = 0.54f;
                collision.dampen = 0.22f;
                collision.lifetimeLoss = 0.08f;
                collision.radiusScale = 0.28f;
                collision.quality = ParticleSystemCollisionQuality.Medium;
            }

            ParticleSystem.ColorOverLifetimeModule colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                enableWorldBounce
                    ? new[] { new GradientColorKey(Color.white, 0f),
                        new GradientColorKey(new Color(1f, .78f, .51f), .29f),
                        new GradientColorKey(new Color(1f, .31f, .09f), 1f) }
                    : new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.86f, 0.35f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = stretchedBillboard
                ? new AnimationCurve(
                    new Keyframe(0f, 0.96f),
                    new Keyframe(0.16f, 1.0f),
                    new Keyframe(1f, endSizeScale))
                : new AnimationCurve(
                    new Keyframe(0f, 0.65f),
                    new Keyframe(0.22f, 1.0f),
                    new Keyframe(1f, endSizeScale));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            if (stretchedBillboard)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = velocityScale;
                psr.lengthScale = lengthScale;
            }
            else
            {
                psr.renderMode = ParticleSystemRenderMode.Billboard;
            }

            return ps;
        }

        // ------------------------------------------------------------------
        // URP Materials, Procedural Meshes & Crisp Procedural Textures
        // ------------------------------------------------------------------

        private void BuildUrpMaterials()
        {
            Shader particleUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader decalShader = Shader.Find("Shader Graphs/Decal");
            // Keep vertex color and alpha in standalone builds even if URP's built-in
            // particle variants are stripped. The same pass serves particles and lines.
            Shader shot = Resources.Load<Shader>("Encore/Shot") ?? particleUnlit;

            _muzzleFlashMat = CreateUrpParticleMaterial("Mat_TacOps_MuzzleFlash", particleUnlit, _muzzleAtlasTex, true, new Color(1.0f, 0.84f, 0.52f, 1f));
            _impactFlashMat = CreateUrpParticleMaterial("Mat_TacOps_ImpactFlash", particleUnlit, _impactStarTex, true, new Color(1.0f, 0.88f, 0.56f, 1f));
            // Vertex color supplies the taper; additive blending preserves the background.
            _tracerMat = CreateUrpParticleMaterial("Mat_TacOps_Tracer", shot, _tracerStreakTex, true, Color.white);
            // Neutral HDR multiplier on additive spark material so warm amber metal sparks AND vivid cyan-steel armor sparks both bloom true!
            _additiveSparkMat = CreateUrpParticleMaterial("Mat_TacOps_Sparks", shot, _sparkStreakTex, true, new Color(5.65f, 5.25f, 5.10f, 1f));
            // Neutral tint on alpha-blended dust/mist/droplet materials so per-emit startColor renders with accurate daylight contrast
            _alphaSmokeMat = CreateUrpParticleMaterial("Mat_TacOps_Smoke", particleUnlit, _smokePuffTex, false, new Color(0.92f, 0.93f, 0.95f, 1f));
            _corditeSmokeMat = CreateUrpParticleMaterial("Mat_TacOps_CorditeWisp", shot, _corditeWispTex, false, new Color(0.80f, 0.84f, 0.90f, 1f));
            _crimsonMistMat = CreateUrpParticleMaterial("Mat_TacOps_CrimsonMist", shot, _bloodMistTex, false, Color.white);
            _alphaDropletMat = CreateUrpParticleMaterial("Mat_TacOps_ImpactDroplets", shot, _dropletStreakTex, false, Color.white);
            _shockwaveMat = CreateUrpParticleMaterial("Mat_TacOps_Shockwave", particleUnlit, _shockwaveRingTex, true, new Color(1.0f, 0.78f, 0.48f, 1f));
            _fireballMat = CreateUrpParticleMaterial("Mat_TacOps_Fireball", particleUnlit, _radialGlowTex, true, new Color(1.0f, 0.68f, 0.30f, 1f));

            // Realistic PBR satin brass shell casing material (no artificial self-emission bloom blob near lens)
            _brassCasingMat = new Material(urpLit != null ? urpLit : particleUnlit) { name = "Mat_TacOps_BrassCasing" };
            _brassCasingMat.SetColor(BaseColorId, new Color(0.84f, 0.66f, 0.26f, 1f));
            if (_brassCasingMat.HasProperty("_Metallic")) _brassCasingMat.SetFloat("_Metallic", 0.90f);
            if (_brassCasingMat.HasProperty("_Smoothness")) _brassCasingMat.SetFloat("_Smoothness", 0.76f);
            if (_brassCasingMat.HasProperty(EmissionColorId))
            {
                _brassCasingMat.DisableKeyword("_EMISSION");
                _brassCasingMat.SetColor(EmissionColorId, Color.black);
            }
            _ownedAssets.Add(_brassCasingMat);
            BuildHullMaterials();

            Shader quadUnlit = Shader.Find("Universal Render Pipeline/Unlit") ?? particleUnlit;
            _bulletHoleQuadMat = CreateUrpParticleMaterial("Mat_TacOps_BulletHoleQuad", quadUnlit, _bulletHoleTex, false, Color.white);
            _woodBulletHoleQuadMat = CreateUrpParticleMaterial("Mat_TacOps_BulletHoleWoodQuad", quadUnlit, _woodBulletHoleTex, false, Color.white);
            _bladeSlashMat = CreateUrpParticleMaterial("Mat_TacOps_BladeSlash", quadUnlit, BladeTexture(false), false, Color.white);
            _bladeThrustMat = CreateUrpParticleMaterial("Mat_TacOps_BladeThrust", quadUnlit, BladeTexture(true), false, Color.white);

            _fallbackConcreteDecalMat = CreateFallbackDecalMaterial("Mat_TacOps_DecalConcrete", decalShader, particleUnlit, _bulletHoleTex);
            _fallbackMetalDecalMat = CreateFallbackDecalMaterial("Mat_TacOps_DecalMetal", decalShader, particleUnlit, _bulletHoleTex);
            _fallbackWoodDecalMat = CreateFallbackDecalMaterial("Mat_TacOps_DecalWood", decalShader, particleUnlit, _woodBulletHoleTex);
            _fallbackScorchDecalMat = CreateFallbackDecalMaterial("Mat_TacOps_DecalScorch", decalShader, particleUnlit, _scorchMarkTex);
        }

        private Material CreateUrpParticleMaterial(string matName, Shader shader, Texture2D mainTex, bool additive, Color tint)
        {
            Material mat = new Material(shader) { name = matName };
            mat.SetTexture(BaseMapId, mainTex);
            mat.mainTexture = mainTex;
            mat.SetColor(BaseColorId, tint);
            if (shader.name == "Encore/Shot")
            {
                mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                _ownedAssets.Add(mat);
                return mat;
            }
            mat.SetColor(ColorId, tint);

            // Configure URP Particles/Unlit transparent rendering cleanly
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;

            _ownedAssets.Add(mat);
            return mat;
        }

        private Material CreateFallbackDecalMaterial(string matName, Shader decalShader, Shader fallbackUnlit, Texture2D tex)
        {
            Shader chosen = decalShader != null ? decalShader : fallbackUnlit;
            Material mat = new Material(chosen) { name = matName };

            if (mat.HasProperty(DecalBaseMapId)) mat.SetTexture(DecalBaseMapId, tex);
            if (mat.HasProperty(BaseMapId)) mat.SetTexture(BaseMapId, tex);
            mat.mainTexture = tex;

            if (decalShader == null && fallbackUnlit != null)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }

            _ownedAssets.Add(mat);
            return mat;
        }

        private void BuildProceduralMeshes()
        {
            _quadMesh = CreateCenteredQuadMesh();
            _muzzleCardsMesh = CreateMultiCardMuzzleMesh();
            _shellMesh = CaseMesh(.68f, false);
            _straightMesh = CaseMesh(.98f, false);
            _hullMesh = CaseMesh(1f, true);
            _ownedAssets.Add(_straightMesh);
            _ownedAssets.Add(_hullMesh);

            _ownedAssets.Add(_quadMesh);
            _ownedAssets.Add(_muzzleCardsMesh);
            _ownedAssets.Add(_shellMesh);
        }

        private static Mesh CreateCenteredQuadMesh()
        {
            Mesh mesh = new Mesh { name = "TacOps_VFX_Quad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Single-draw-call 3-card tactical muzzle flash:
        /// - Card 1 (left atlas half U 0.01..0.49): Compact side-baffle compensator star with trimmed top lobe for ADS clarity.
        /// - Cards 2 &amp; 3 (right atlas half U 0.51..0.99): Orthogonal forward supersonic flame tongues anchored at z = 0.
        /// </summary>
        private static Mesh CreateMultiCardMuzzleMesh()
        {
            Mesh mesh = new Mesh { name = "TacOps_VFX_MuzzleCards" };
            List<Vector3> verts = new List<Vector3>(12);
            List<Vector2> uvs = new List<Vector2>(12);
            List<int> tris = new List<int>(18);

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uMin, float uMax)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                uvs.Add(new Vector2(uMin, 0f)); uvs.Add(new Vector2(uMax, 0f));
                uvs.Add(new Vector2(uMax, 1f)); uvs.Add(new Vector2(uMin, 1f));
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            }

            // Card 1: Crisp horizontal-biased side-baffle starburst right at muzzle brake (clears handguard sides while trimming top lobe)
            AddQuad(
                new Vector3(-0.66f, -0.34f, 0.025f),
                new Vector3( 0.66f, -0.34f, 0.025f),
                new Vector3( 0.66f,  0.30f, 0.025f),
                new Vector3(-0.66f,  0.30f, 0.025f),
                0.01f, 0.49f);

            // Card 2: Sharp horizontal forward flame tongue extending along +Z (V=0 at muzzle, V=1 at spear tip)
            AddQuad(
                new Vector3(-0.22f, 0f, 0.00f),
                new Vector3( 0.22f, 0f, 0.00f),
                new Vector3( 0.22f, 0f, 0.96f),
                new Vector3(-0.22f, 0f, 0.96f),
                0.51f, 0.99f);

            // Card 3: Compact vertical forward flame tongue extending along +Z (trimmed upward to protect optic sightline)
            AddQuad(
                new Vector3(0f, -0.18f, 0.00f),
                new Vector3(0f,  0.15f, 0.00f),
                new Vector3(0f,  0.15f, 0.92f),
                new Vector3(0f, -0.18f, 0.92f),
                0.51f, 0.99f);

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }


        private void BuildProceduralTextures()
        {
            _radialGlowTex = GenerateRadialGlowTexture(128);
            _muzzleAtlasTex = GenerateMuzzleFlashAtlasTexture(256, 128);
            _impactStarTex = GenerateImpactStarTexture(128);
            _smokePuffTex = GenerateSmokePuffTexture(128);
            _corditeWispTex = GenerateCorditeWispTexture(128);
            _bloodMistTex = GenerateBloodMistTexture(128);
            _sparkStreakTex = GenerateSparkStreakTexture(128);
            _dropletStreakTex = GenerateDropletStreakTexture(128);
            _tracerStreakTex = GenerateTracerStreakTexture(128, 64);
            _shockwaveRingTex = GenerateShockwaveRingTexture(128);
            _bulletHoleTex = GenerateBulletHoleTexture(128);
            _woodBulletHoleTex = GenerateWoodBulletHoleTexture(128);
            _scorchMarkTex = GenerateScorchMarkTexture(128);

            _ownedAssets.Add(_radialGlowTex);
            _ownedAssets.Add(_muzzleAtlasTex);
            _ownedAssets.Add(_impactStarTex);
            _ownedAssets.Add(_smokePuffTex);
            _ownedAssets.Add(_corditeWispTex);
            _ownedAssets.Add(_bloodMistTex);
            _ownedAssets.Add(_sparkStreakTex);
            _ownedAssets.Add(_dropletStreakTex);
            _ownedAssets.Add(_tracerStreakTex);
            _ownedAssets.Add(_shockwaveRingTex);
            _ownedAssets.Add(_bulletHoleTex);
            _ownedAssets.Add(_woodBulletHoleTex);
            _ownedAssets.Add(_scorchMarkTex);
        }

        // A dark groove and a narrow exposed lip, with tapered tips and
        // irregular chips. Both blade textures are shared by the decal pool.
        private Texture2D BladeTexture(bool thrust)
        {
            int w = thrust ? 96 : 256;
            const int h = 48;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) {
                name = thrust ? "Blade thrust" : "Blade slash",
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            var pixels = new Color32[w*h];
            var grain = new System.Random(thrust ? 23 : 71);
            for (int x=0; x<w; x++)
            {
                float u = (x+.5f)/w;
                float bell = Mathf.Max(0,1-Mathf.Abs(2*u-1));
                float taper = Mathf.Sqrt(bell) * (thrust ? 1f : 1.32f-u*.62f);
                float rough = (float)grain.NextDouble();
                float axis = .5f + (thrust ? .02f : .092f) * Mathf.Sin(u*Mathf.PI) + (rough-.5f)*.026f;
                float radius = (thrust ? .209f : .095f)*taper*(.76f+rough*.39f);
                for (int y=0; y<h; y++)
                {
                    float speck = (float)grain.NextDouble();
                    float v = (y+.5f)/h-axis;
                    float edge = Mathf.Abs(v)-radius;
                    float groove = Mathf.Clamp01(.5f-edge*h);
                    float chip = Mathf.Clamp01(.5f-(edge-radius*(.24f+speck*.60f))*h);
                    float sheen = v>0 ? .96f : .68f;
                    float tone = Mathf.Lerp(sheen*(.76f+.24f*speck), .048f+.035f*speck, groove);
                    float opacity = Mathf.Max(groove,chip*(.57f+.42f*rough))*Mathf.Clamp01(8*bell);
                    pixels[y*w+x] = new Color(tone,tone,tone,opacity);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            _ownedAssets.Add(tex);
            return tex;
        }

        private static Texture2D GenerateWoodBulletHoleTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_WoodBulletHole", size, size);
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float inv = 1f / Mathf.Max(1f, half);

            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) * inv;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) * inv;
                    // Subtle grain-elongated impact hole with splintered raw wood rim
                    float rCore = Mathf.Sqrt(dx * dx * 0.90f + dy * dy * 1.18f);
                    float ang = Mathf.Atan2(dy, dx);
                    float grainTear = Mathf.Sin(dy * 29.0f) * 0.08f + Mathf.Cos(ang * 5.0f + 0.7f) * 0.06f + Mathf.Sin(ang * 11.0f) * 0.04f;
                    float horizSplit = Mathf.Exp(-Mathf.Abs(dy) * 7.5f) * Mathf.Max(0f, 1f - Mathf.Abs(dx) * 1.15f);

                    float coreEdge = 0.25f + grainTear * 0.5f;
                    float coreT = Mathf.Clamp01((rCore - (coreEdge - 0.04f)) / 0.08f);
                    float coreMask = 1f - (coreT * coreT * (3f - 2f * coreT));

                    float splinterEdge = 0.58f + grainTear * 1.55f + horizSplit * 0.24f;
                    float spT = Mathf.Clamp01((rCore - (splinterEdge - 0.14f)) / 0.18f);
                    float splinterMask = (1f - (spT * spT * (3f - 2f * spT))) * Mathf.Clamp01(1f - rCore * 1.04f);

                    float crackLine = horizSplit * (Mathf.Abs(dy) < 0.06f ? 0.68f : 0.25f) * Mathf.Clamp01(1f - Mathf.Abs(dx) * 1.08f);
                    float alpha = Mathf.Clamp01(Mathf.Max(coreMask * 0.97f, Mathf.Max(splinterMask * 0.76f, crackLine * 0.65f)));
                    if (alpha <= 0.008f)
                    {
                        pixels[row + x] = Color.clear;
                        continue;
                    }

                    // Raw warm splintered cedar/pine exposed around a dark charred puncture core
                    float streak = 0.5f + 0.5f * Mathf.Sin(dy * 42.0f + dx * 6.0f);
                    Color rawWood = Color.Lerp(
                        new Color(0.46f, 0.27f, 0.12f, 1f),
                        new Color(0.76f, 0.53f, 0.29f, 1f),
                        streak);
                    Color darkCore = new Color(0.085f, 0.048f, 0.024f, 1f);
                    float darkMix = Mathf.Clamp01(coreMask * 0.96f + crackLine * 0.55f);
                    Color col = Color.Lerp(rawWood, darkCore, darkMix);
                    col.a = alpha;
                    pixels[row + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateTextureShell(string texName, int width, int height)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = texName,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
        }

        private static Texture2D CreateTextureShell(string texName, int size)
        {
            return CreateTextureShell(texName, size, size);
        }

        private static Texture2D GenerateRadialGlowTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_RadialGlow", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);
                    float hotCore = Mathf.Pow(Mathf.Clamp01(1f - r * 1.6f), 2.5f);
                    float lum = Mathf.Clamp01(0.72f + hotCore * 0.28f);
                    pixels[y * size + x] = new Color(lum, lum * 0.94f, lum * 0.82f, a * a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// 256x128 side-by-side muzzle flash atlas:
        /// - Left panel: Razor-sharp side-baffle compensator starburst with trimmed upper prong for clear ADS sights.
        /// - Right panel: Directional supersonic forward flame tongue anchored cleanly at V = 0 (muzzle crown).
        /// </summary>
        private static Texture2D GenerateMuzzleFlashAtlasTexture(int width, int height)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_MuzzleAtlas", width, height);
            Color[] pixels = new Color[width * height];
            int halfW = width / 2;

            for (int y = 0; y < height; y++)
            {
                float v = y / (height - 1f);
                float ny = v * 2f - 1f;

                for (int x = 0; x < width; x++)
                {
                    if (x < halfW)
                    {
                        // Left panel: Side-baffle compensator star
                        float uLocal = x / (halfW - 1f);
                        float nx = uLocal * 2f - 1f;
                        float r = Mathf.Sqrt(nx * nx + ny * ny);
                        float angle = Mathf.Atan2(ny, nx);

                        float noise = Mathf.PerlinNoise(nx * 6.4f + 1.8f, ny * 5.6f + 4.6f);
                        float fringe = Mathf.PerlinNoise(nx * 14f + 8f, ny * 15f + 1.1f);
                        float tongues = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle * 5f + noise * 2.6f)), 3f);
                        float radius = .21f + tongues * .385f + noise * .42f;
                        float body = 1f - SmoothStepEdge(.09f, radius, r + .31f * (fringe - .52f));
                        float jets = Mathf.Exp(-Mathf.Pow((ny + .08f * (noise - .5f)) / .112f, 2f))
                            * (1f - SmoothStepEdge(.15f, .94f, Mathf.Abs(nx)));
                        float core = Mathf.Exp(-r * r * 14f);
                        float alpha = Mathf.Clamp01(core + .84f * body + .47f * jets + .19f * (1f - SmoothStepEdge(0f, .95f, r)));
                        float heat = Mathf.Clamp01(core * 1.1f + body * .28f + .12f * jets);
                        Color col = Color.Lerp(new Color(1f, .265f, .045f, alpha), new Color(1f, .99f, .89f, alpha), heat);
                        pixels[y * width + x] = col;
                    }
                    else
                    {
                        // Right panel: Forward supersonic flame spear (V=0 at muzzle base, V=1 at spear tip)
                        float uLocal = (x - halfW) / (halfW - 1f);
                        float lx = uLocal * 2f - 1f;
                        float ly = v;

                        float throatExpand = Mathf.Lerp(0.24f, 0.44f, SmoothStepEdge(0.0f, 0.16f, ly));
                        float widthAtY = Mathf.Max(.048f, throatExpand * Mathf.Pow(Mathf.Clamp01(1f - ly), .72f));
                        float coreSpear = Mathf.Exp(-Mathf.Pow(lx / widthAtY, 2f));
                        float machDiamond = Mathf.Exp(-Mathf.Pow((ly - 0.18f) / 0.14f, 2f)) * Mathf.Exp(-Mathf.Pow(lx / 0.20f, 2f)) * 0.95f;

                        float jetNoise = Mathf.PerlinNoise(lx * 4.5f + 2.3f, ly * 3.4f + 6.7f);
                        float baseMask = SmoothStepEdge(0.0f, 0.055f, ly);
                        float tipMask = 1f - SmoothStepEdge(0.62f, 1.0f, ly);
                        float sideBorder = 1f - SmoothStepEdge(0.74f, 0.96f, Mathf.Abs(lx));

                        float alpha = Mathf.Clamp01((coreSpear * Mathf.Lerp(.34f, 1.35f, jetNoise) * tipMask + machDiamond) * baseMask * sideBorder);
                        float heat = Mathf.Clamp01(machDiamond * 1.15f + coreSpear * (1f - ly) * 0.75f);
                        Color col = Color.Lerp(new Color(1.0f, 0.52f, 0.12f, alpha), new Color(1.0f, 0.98f, 0.88f, alpha), heat);
                        pixels[y * width + x] = col;
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateImpactStarTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_ImpactStar", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float angle = Mathf.Atan2(ny, nx);

                    float radialDecay = Mathf.Pow(Mathf.Clamp01(1f - r), 1.75f);
                    float spikes = Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * 3f)), 14.0f) * radialDecay * 0.92f;
                    float crossSpikes = Mathf.Pow(Mathf.Abs(Mathf.Sin(angle * 2f)), 16.0f) * Mathf.Pow(Mathf.Clamp01(1f - r * 1.18f), 1.8f) * 0.65f;
                    float core = Mathf.Pow(Mathf.Clamp01(1f - r * 2.4f), 2.4f);
                    float alpha = Mathf.Clamp01(core + spikes + crossSpikes);

                    Color col = Color.Lerp(new Color(1f, 0.64f, 0.20f, alpha), new Color(1f, 0.99f, 0.92f, alpha), Mathf.Clamp01(core * 1.4f));
                    pixels[y * size + x] = col;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// Lacy, wispy cordite ribbon texture with organic open gaps and feather-soft edges
        /// so gunsmoke curls subtly without ever forming a milky opaque sphere over the barrel.
        /// </summary>
        private static Texture2D GenerateCorditeWispTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_CorditeWisp", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float radial = Mathf.Pow(Mathf.Clamp01(1f - r), 2.15f);

                    float n1 = Mathf.PerlinNoise((nx + 1f) * 2.6f + 4.3f, (ny + 1f) * 2.6f + 8.1f);
                    float n2 = Mathf.PerlinNoise((nx + 1f) * 5.8f + 13.7f, (ny + 1f) * 5.8f + 2.4f);

                    // Ridged wispy tendrils with airy transparent voids
                    float curl = 1f - Mathf.Abs(Mathf.Sin((nx * 2.2f + n1 * 2.6f) * Mathf.PI * 0.5f));
                    float wisps = Mathf.Clamp01((n1 * 0.55f + n2 * 0.45f) * 0.65f + curl * 0.45f);
                    float lacyMask = SmoothStepEdge(0.32f, 0.88f, wisps);

                    float alpha = Mathf.Clamp01(radial * lacyMask * 0.78f);
                    float shade = Mathf.Lerp(0.58f, 0.80f, n1);
                    pixels[y * size + x] = new Color(shade, shade * 1.02f, shade * 1.06f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateSmokePuffTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_SmokePuff", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float radial = Mathf.Clamp01(1f - r);
                    radial = radial * radial * (3f - 2f * radial);

                    float n1 = Mathf.PerlinNoise((nx + 1f) * 2.4f + 3.1f, (ny + 1f) * 2.4f + 5.7f);
                    float n2 = Mathf.PerlinNoise((nx + 1f) * 5.2f + 11.3f, (ny + 1f) * 5.2f + 1.9f);
                    float cloud = Mathf.Clamp01(n1 * 0.65f + n2 * 0.35f);

                    float alpha = Mathf.Clamp01(radial * Mathf.Lerp(0.45f, 1.15f, cloud));
                    float shade = Mathf.Lerp(0.68f, 0.96f, cloud);
                    pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// High-contrast fine aerosol + organic spatter mist texture for daylight-readable combat hits.
        /// </summary>
        private static Texture2D GenerateBloodMistTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_BloodMist", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float radial = Mathf.Pow(Mathf.Clamp01(1f - r), 1.65f);

                    float n1 = Mathf.PerlinNoise((nx + 1f) * 3.8f + 1.7f, (ny + 1f) * 3.8f + 9.4f);
                    float n2 = Mathf.PerlinNoise((nx + 1f) * 8.5f + 6.2f, (ny + 1f) * 8.5f + 3.1f);
                    float spatter = SmoothStepEdge(0.28f, 0.82f, n1 * 0.58f + n2 * 0.42f);

                    float core = Mathf.Pow(Mathf.Clamp01(1f - r * 1.45f), 2.2f) * 0.45f;
                    float alpha = Mathf.Clamp01(radial * spatter + core);
                    float shade = Mathf.Lerp(0.76f, 1.0f, n1);
                    pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// Vertically aligned spark streak (V = velocity stretch direction in ParticleSystemRenderMode.Stretch).
        /// </summary>
        private static Texture2D GenerateSparkStreakTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_SparkStreak", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float dist = Mathf.Sqrt(nx * nx * 2.65f + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - dist), 1.22f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// Vertically aligned tapered droplet/debris-chip streak for alpha-blended stretched impact spray.
        /// </summary>
        private static Texture2D GenerateDropletStreakTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_DropletStreak", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (size - 1f);
                float ny = v * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    // Teardrop profile: fuller head near v = 0.72, tapering cleanly to a fine tail at v = 0
                    float radiusAtV = Mathf.Lerp(0.10f, 0.42f, SmoothStepEdge(0.0f, 0.72f, v)) * (1f - SmoothStepEdge(0.74f, 1.0f, v));
                    float cross = Mathf.Clamp01(1f - Mathf.Abs(nx) / Mathf.Max(0.04f, radiusAtV));
                    float tailFade = SmoothStepEdge(0.0f, 0.25f, v) * (1f - SmoothStepEdge(0.84f, 1.0f, v));
                    float alpha = Mathf.Pow(cross, 1.25f) * tailFade;
                    float shade = Mathf.Lerp(0.80f, 1.0f, Mathf.Clamp01(0.5f + ny * 0.5f));
                    pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// Horizontally aligned neutral-white traveling bullet tracer streak texture for LineRenderer (U = tail->head, V = width).
        /// Feathered trailing wake (U 0.00..0.40) into a sharp luminous bullet body (0.40..0.85) and concentrated
        /// bullet-tip core (0.85..0.97) with clean nose taper so golden-yellow &amp; orange-red tracers read like true
        /// flying incandescent rounds rather than static laser beams.
        /// </summary>
        private static Texture2D GenerateTracerStreakTexture(int width, int height)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_TracerStreak", width, height);
            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = (y / (height - 1f)) * 2f - 1f;
                float absY = Mathf.Abs(ny);
                float coreY = Mathf.Exp(-ny * ny * 14f);
                float haloY = Mathf.Pow(Mathf.Clamp01(1f - absY), 1.5f);

                for (int x = 0; x < width; x++)
                {
                    float u = x / (width - 1f);
                    float tailRamp = SmoothStepEdge(0.0f, 0.18f, u) * Mathf.Lerp(0.42f, 1.0f, Mathf.Pow(u, 0.55f));
                    float headCap = 1f - SmoothStepEdge(0.95f, 1.0f, u);
                    float lengthProfile = tailRamp * headCap;

                    // Concentrated luminous incandescent bullet head near U = 0.90 tapering cleanly to the nose
                    float headHotspot = Mathf.Exp(-Mathf.Pow((u - 0.90f) / 0.11f, 2f)) * headCap;
                    float alpha = Mathf.Clamp01((coreY * .87f + haloY * .37f) * lengthProfile + coreY * headHotspot * .58f);
                    pixels[y * width + x] = new Color(1, .69f + coreY * .31f, .35f + coreY * .65f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static float SmoothStepEdge(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static Texture2D GenerateShockwaveRingTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_ShockwaveRing", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float band = Mathf.Exp(-Mathf.Pow((r - 0.74f) / 0.11f, 2f));
                    float outerMask = Mathf.Clamp01(1f - Mathf.InverseLerp(0.88f, 1.0f, r));
                    float alpha = band * outerMask;
                    pixels[y * size + x] = new Color(1f, 0.85f, 0.62f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateBulletHoleTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_BulletHole", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float noise = Mathf.PerlinNoise((nx + 1f) * 6.5f + 2.3f, (ny + 1f) * 6.5f + 7.1f);
                    float jitterR = r + (noise - 0.5f) * 0.24f;

                    float coreHole = 1f - SmoothStepEdge(0.18f, 0.36f, jitterR);
                    float scorchHalo = (1f - SmoothStepEdge(0.30f, 0.86f, jitterR)) * (0.55f + 0.45f * noise);
                    float chipRing = SmoothStepEdge(0.24f, 0.40f, jitterR) * (1f - SmoothStepEdge(0.46f, 0.72f, jitterR)) * noise;
                    float alpha = Mathf.Clamp01(coreHole * 0.98f + scorchHalo * 0.68f);

                    Color haloCol = new Color(0.14f, 0.15f, 0.17f, alpha);
                    Color rimCol = new Color(0.56f, 0.58f, 0.60f, alpha);
                    Color pitCol = new Color(0.018f, 0.020f, 0.026f, alpha);
                    Color outer = Color.Lerp(haloCol, rimCol, chipRing * 0.85f);
                    pixels[y * size + x] = Color.Lerp(outer, pitCol, coreHole);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateScorchMarkTexture(int size)
        {
            Texture2D tex = CreateTextureShell("Tex_TacOps_ScorchMark", size);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float angle = Mathf.Atan2(ny, nx);

                    float streakNoise = Mathf.PerlinNoise(Mathf.Cos(angle) * 3.5f + 5f, Mathf.Sin(angle) * 3.5f + 5f);
                    float detailNoise = Mathf.PerlinNoise((nx + 1f) * 4.2f + 1.5f, (ny + 1f) * 4.2f + 9.2f);
                    float warpedR = r - (streakNoise - 0.5f) * 0.26f;

                    float alpha = Mathf.Clamp01(1f - SmoothStepEdge(0.12f, 0.92f, warpedR));
                    alpha *= Mathf.Lerp(0.55f, 1.0f, detailNoise) * 0.88f;

                    float soot = Mathf.Lerp(0.04f, 0.14f, r);
                    pixels[y * size + x] = new Color(soot, soot * 0.95f, soot * 0.90f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private void ApplyMpbColor(Renderer rend, Color col)
        {
            if (rend == null) return;
            rend.GetPropertyBlock(_sharedMpb);
            _sharedMpb.SetColor(BaseColorId, col);
            _sharedMpb.SetColor(ColorId, col);
            rend.SetPropertyBlock(_sharedMpb);
        }
    }
}

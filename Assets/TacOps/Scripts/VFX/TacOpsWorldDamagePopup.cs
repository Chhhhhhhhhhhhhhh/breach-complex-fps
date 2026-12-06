using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TacOps.Contracts;
using TacOps.Player;
using TacOps.UI;

namespace TacOps.VFX
{
    /// <summary>
    /// Pooled daylight-readable world-projected floating damage popup system for player hits.
    /// Subscribes to TacOpsEvents.OnEnemyHitVisual (FromPlayer == true) and renders crisp
    /// color-coded floating feedback at the exact 3D hit point on the struck enemy:
    /// - Body hit: crisp bright white (-32)
    /// - Armor hit: crisp amber-gold (护甲 -28)
    /// - Headshot: bold gold-red (爆头 -64, 1.3x pop)
    /// - Kill: bold crimson (击杀!, 1.4x pop)
    /// Note: Enemy renderer hit-rim &amp; spawn-invulnerability MaterialPropertyBlock pulses are owned
    /// exclusively by TacOpsEnemyAI to avoid any MPB state contention.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsWorldDamagePopup : MonoBehaviour
    {
        private const int PoolCapacity = 40;
        private const float DefaultDuration = 0.58f;
        private const float HeadshotDuration = 0.68f;
        private const float ArmorBreakDuration = 0.72f;
        private const float KillDuration = 0.74f;
        private const float WorldRiseMeters = 0.68f;
        private const float ScreenRisePixels = 34f;
        private const float CenterHitmarkerClearRadiusPx = 62f;
        private const float PipLensBarrelDistortion = 0.045f;
        private const float PipLensMaxNormRadius = 0.94f;
        private const float PipReticleClearRadiusPx = 66f;

        private static readonly Color ColorBody       = new Color(0.985f, 0.992f, 1.000f, 1f); // Crisp bright White
        private static readonly Color ColorArmor      = new Color(0.220f, 0.855f, 1.000f, 1f); // Crisp Steel-Cyan (#38DAFF)
        private static readonly Color ColorArmorBreak = new Color(0.680f, 0.970f, 1.000f, 1f); // Electric Ice-Cyan
        private static readonly Color ColorHeadshot   = new Color(1.000f, 0.560f, 0.120f, 1f); // Bold Amber-Crimson Gold
        private static readonly Color ColorKill       = new Color(1.000f, 0.165f, 0.185f, 1f); // Bold Vivid Crimson
        private static readonly Color OutlineDark     = new Color(0.030f, 0.044f, 0.070f, 0.96f);
        private static readonly Color ShadowDark      = new Color(0.012f, 0.020f, 0.036f, 0.90f);

        private sealed class PopupEntry
        {
            public GameObject Root;
            public RectTransform Rect;
            public TextMeshProUGUI Label;
            public CanvasGroup Group;
            public Vector3 WorldAnchor;
            public Vector2 ScreenJitterPx;
            public Vector2 ArcDriftPx;
            public float GravityDropPx;
            public float Elapsed;
            public float Duration;
            public float StartScale;
            public float PeakScale;
            public float EndScale;
            public float BaseDamage;
            public bool IsHeadshot;
            public bool IsArmorHit;
            public bool IsKill;
            public bool IsSpecialBadge;
            public int SpawnFrame;
            public GameObject TargetObject;
            public bool Active;
        }

        [SerializeField] private Canvas _targetCanvas;
        [SerializeField] private RectTransform _popupContainer;
        [SerializeField] private TacOpsUiAssetsSO _assets;

        private readonly List<PopupEntry> _pool = new List<PopupEntry>(PoolCapacity);
        private readonly List<PopupEntry> _active = new List<PopupEntry>(PoolCapacity);

        private RectTransform _canvasRect;
        private Camera _cachedMainCamera;
        private TacOpsCameraRig _cachedCameraRig;
        private float _nextCameraRigResolveTime;
        private bool _showDamageNumbers = true;
        private bool _poolInitialized;
        private int _scatterIndex;

        public static TacOpsWorldDamagePopup Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            Instance = null;
        }

        public void Configure(Canvas hudCanvas, TacOpsUiAssetsSO assets, RectTransform optionalContainer = null)
        {
            _targetCanvas = hudCanvas;
            if (assets != null)
            {
                _assets = assets;
            }
            if (optionalContainer != null)
            {
                _popupContainer = optionalContainer;
            }
            if (Application.isPlaying)
            {
                EnsureInitialized();
            }
        }

        private void Awake()
        {
            Instance = this;
            EnsureInitialized();
        }

        private void OnEnable()
        {
            Instance = this;
            EnsureInitialized();
            SyncDamageNumberSetting();
            TacOpsEvents.OnEnemyHitVisual += HandleEnemyHitVisual;
            TacOpsEvents.OnEnemyArmorBroken += HandleEnemyArmorBroken;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
        }

        private void OnDisable()
        {
            TacOpsEvents.OnEnemyHitVisual -= HandleEnemyHitVisual;
            TacOpsEvents.OnEnemyArmorBroken -= HandleEnemyArmorBroken;
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(Instance, this))
            {
                Instance = null;
            }
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            if (next != GameState.Playing)
            {
                ClearAllActive();
            }
        }

        private void HandleSettingsChanged(UserSettingsData settings)
        {
            _showDamageNumbers = settings.ShowDamageNumbers;
            if (!_showDamageNumbers && _active.Count > 0)
            {
                ClearAllActive();
            }
        }

        private bool IsDamageNumbersEnabled()
        {
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                _showDamageNumbers = loop.CurrentSettings.ShowDamageNumbers;
            }
            return _showDamageNumbers;
        }

        private void SyncDamageNumberSetting()
        {
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null)
            {
                _showDamageNumbers = loop.CurrentSettings.ShowDamageNumbers;
            }
        }

        private void HandleEnemyArmorBroken(EnemyArmorBreakEvent evt)
        {
            if (!evt.FromPlayer || !IsDamageNumbersEnabled())
            {
                return;
            }

            EnsureInitialized();
            if (!_poolInitialized)
            {
                return;
            }

            Vector3 pos = evt.WorldPosition + Vector3.up * (evt.IsHelmet ? 0.34f : 0.30f);
            SpawnArmorBreakBadge(pos, evt.TargetObject, Time.frameCount, evt.IsKill);
        }

        private void HandleEnemyHitVisual(EnemyHitVisualEvent evt)
        {
            if (!evt.FromPlayer || !IsDamageNumbersEnabled())
            {
                return;
            }

            EnsureInitialized();
            if (!_poolInitialized)
            {
                return;
            }

            GameObject targetObj = evt.TargetObject;
            int frame = Time.frameCount;

            // Aggregate multi-pellet shotgun hits landing on the same enemy in the exact same frame
            // so buckshot blasts display a clean summed damage total instead of 8 overlapping labels.
            if (targetObj != null)
            {
                for (int i = _active.Count - 1; i >= 0; i--)
                {
                    PopupEntry existing = _active[i];
                    if (existing.SpawnFrame == frame && ReferenceEquals(existing.TargetObject, targetObj) && !existing.IsSpecialBadge)
                    {
                        existing.BaseDamage += Mathf.Max(0f, evt.Damage);
                        existing.IsHeadshot |= evt.IsHeadshot;
                        existing.IsArmorHit |= evt.IsArmorHit;
                        existing.WorldAnchor = Vector3.Lerp(existing.WorldAnchor, evt.WorldPosition + Vector3.up * 0.24f, 0.35f);

                        bool newlyKilled = evt.IsKill && !existing.IsKill;
                        existing.IsKill |= evt.IsKill;
                        ApplyDamagePopupStyle(existing);

                        if (newlyKilled)
                        {
                            SpawnKillBadge(evt.WorldPosition + Vector3.up * 0.40f, targetObj, frame);
                        }
                        return;
                    }
                }
            }

            Vector3 anchor = evt.WorldPosition + Vector3.up * 0.24f;
            if (evt.HitNormal.sqrMagnitude > 0.001f)
            {
                anchor += evt.HitNormal.normalized * 0.08f;
            }

            // Spawn damage number popup (white body / cyan armor / amber-crimson headshot w/ 1.45x overshoot)
            if (evt.Damage >= 0.5f || !evt.IsKill)
            {
                PopupEntry dmgEntry = AcquireEntry();
                if (dmgEntry != null)
                {
                    ComputeNextArcSpread(out Vector2 jitterPx, out Vector2 arcDriftPx);
                    dmgEntry.WorldAnchor = anchor;
                    dmgEntry.ScreenJitterPx = jitterPx;
                    dmgEntry.ArcDriftPx = arcDriftPx;
                    dmgEntry.GravityDropPx = evt.IsHeadshot ? 10f : 16f;
                    dmgEntry.Elapsed = 0f;
                    dmgEntry.Duration = evt.IsHeadshot ? HeadshotDuration : DefaultDuration;
                    dmgEntry.BaseDamage = Mathf.Max(1f, evt.Damage);
                    dmgEntry.IsHeadshot = evt.IsHeadshot;
                    dmgEntry.IsArmorHit = evt.IsArmorHit;
                    dmgEntry.IsKill = evt.IsKill;
                    dmgEntry.IsSpecialBadge = false;
                    dmgEntry.SpawnFrame = frame;
                    dmgEntry.TargetObject = targetObj;

                    ApplyDamagePopupStyle(dmgEntry);
                    ActivateEntry(dmgEntry);
                }
            }

            // On fatal hits, pop a bold Crimson 1.50x "击杀!" badge cleanly above the damage value
            if (evt.IsKill)
            {
                SpawnKillBadge(anchor + Vector3.up * 0.18f, targetObj, frame);
            }
        }

        private void SpawnArmorBreakBadge(Vector3 worldPos, GameObject targetObj, int frame, bool alongsideKill)
        {
            PopupEntry entry = AcquireEntry();
            if (entry == null)
            {
                return;
            }

            float sideX = alongsideKill ? -52f : ((_scatterIndex & 1) == 0 ? 38f : -38f);
            entry.WorldAnchor = worldPos;
            entry.ScreenJitterPx = new Vector2(sideX, alongsideKill ? 52f : 56f);
            entry.ArcDriftPx = new Vector2(sideX * 0.42f, 22f);
            entry.GravityDropPx = 6f;
            entry.Elapsed = 0f;
            entry.Duration = ArmorBreakDuration;
            entry.BaseDamage = 0f;
            entry.IsHeadshot = false;
            entry.IsArmorHit = true;
            entry.IsKill = false;
            entry.IsSpecialBadge = true;
            entry.SpawnFrame = frame;
            entry.TargetObject = targetObj;
            entry.StartScale = 0.84f;
            entry.PeakScale = 1.44f;
            entry.EndScale = 1.04f;

            entry.Label.text = TacOpsLoc.Get(LocKey.DmgPopupArmorBreak);
            entry.Label.fontSize = 26f;
            entry.Label.fontStyle = FontStyles.Bold;
            entry.Label.color = ColorArmorBreak;

            ActivateEntry(entry);
        }

        private void SpawnKillBadge(Vector3 worldPos, GameObject targetObj, int frame)
        {
            // Prevent duplicate kill badges for the same target on the same frame
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                PopupEntry e = _active[i];
                if (e.IsSpecialBadge && e.IsKill && e.SpawnFrame == frame && targetObj != null && ReferenceEquals(e.TargetObject, targetObj))
                {
                    return;
                }
            }

            PopupEntry killEntry = AcquireEntry();
            if (killEntry == null)
            {
                return;
            }

            killEntry.WorldAnchor = worldPos;
            killEntry.ScreenJitterPx = new Vector2(0f, 68f);
            killEntry.ArcDriftPx = new Vector2(0f, 26f);
            killEntry.GravityDropPx = 0f;
            killEntry.Elapsed = 0f;
            killEntry.Duration = KillDuration;
            killEntry.BaseDamage = 0f;
            killEntry.IsHeadshot = false;
            killEntry.IsArmorHit = false;
            killEntry.IsKill = true;
            killEntry.IsSpecialBadge = true;
            killEntry.SpawnFrame = frame;
            killEntry.TargetObject = targetObj;
            killEntry.StartScale = 0.88f;
            killEntry.PeakScale = 1.50f;
            killEntry.EndScale = 1.08f;

            killEntry.Label.text = TacOpsLoc.Get(LocKey.DmgPopupKill);
            killEntry.Label.fontSize = 29f;
            killEntry.Label.fontStyle = FontStyles.Bold;
            killEntry.Label.color = ColorKill;

            ActivateEntry(killEntry);
        }

        private static void ApplyDamagePopupStyle(PopupEntry entry)
        {
            int dmgInt = Mathf.Max(1, Mathf.RoundToInt(entry.BaseDamage));

            if (entry.IsHeadshot)
            {
                entry.Label.text = TacOpsLoc.Format(LocKey.DmgPopupHeadshotFormat, dmgInt);
                entry.Label.fontSize = 26f;
                entry.Label.fontStyle = FontStyles.Bold;
                entry.Label.color = entry.IsKill ? Color.Lerp(ColorHeadshot, ColorKill, 0.35f) : ColorHeadshot;
                entry.StartScale = 0.86f;
                entry.PeakScale = 1.44f; // Snappy overshoot reserved for headshots/crits
                entry.EndScale = 1.00f;
            }
            else if (entry.IsArmorHit)
            {
                entry.Label.text = TacOpsLoc.Format(LocKey.DmgPopupArmorFormat, dmgInt);
                entry.Label.fontSize = 20.5f;
                entry.Label.fontStyle = FontStyles.Bold;
                entry.Label.color = ColorArmor;
                entry.StartScale = 0.86f;
                entry.PeakScale = 1.14f;
                entry.EndScale = 0.88f;
            }
            else
            {
                entry.Label.text = TacOpsLoc.Format(LocKey.DmgPopupBodyFormat, dmgInt);
                entry.Label.fontSize = 19.5f;
                entry.Label.fontStyle = FontStyles.Bold;
                entry.Label.color = ColorBody;
                entry.StartScale = 0.84f;
                entry.PeakScale = 1.08f;
                entry.EndScale = 0.86f;
            }
        }

        private void ActivateEntry(PopupEntry entry)
        {
            entry.Active = true;
            entry.Root.SetActive(true);
            entry.Group.alpha = 1f;
            entry.Rect.localScale = new Vector3(entry.StartScale, entry.StartScale, 1f);
            entry.Rect.SetAsLastSibling();

            if (!_active.Contains(entry))
            {
                _active.Add(entry);
            }

            UpdateEntryProjection(entry, 0f, ResolveMainCamera());
        }

        private void LateUpdate()
        {
            if (_active.Count == 0)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            Camera mainCam = ResolveMainCamera();

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                PopupEntry entry = _active[i];
                entry.Elapsed += dt;
                float t = Mathf.Clamp01(entry.Elapsed / Mathf.Max(0.05f, entry.Duration));

                if (t >= 1f)
                {
                    entry.Active = false;
                    entry.TargetObject = null;
                    entry.Group.alpha = 0f;
                    entry.Root.SetActive(false);
                    _active.RemoveAt(i);
                    continue;
                }

                UpdateEntryProjection(entry, t, mainCam);
            }
        }

        private Camera ResolveMainCamera()
        {
            if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
            {
                _cachedMainCamera = Camera.main;
            }
            return _cachedMainCamera;
        }

        private TacOpsCameraRig ResolveCameraRig()
        {
            TacOpsCameraRig inst = TacOpsCameraRig.Instance;
            if (inst != null && inst.isActiveAndEnabled)
            {
                _cachedCameraRig = inst;
                return inst;
            }
            if (_cachedCameraRig != null && _cachedCameraRig.isActiveAndEnabled)
            {
                return _cachedCameraRig;
            }
            if (Time.unscaledTime < _nextCameraRigResolveTime)
            {
                return null;
            }
            _nextCameraRigResolveTime = Time.unscaledTime + 0.5f;
            _cachedCameraRig = FindAnyObjectByType<TacOpsCameraRig>();
            return _cachedCameraRig;
        }

        private void UpdateEntryProjection(PopupEntry entry, float t, Camera mainCam)
        {
            if (mainCam == null || _canvasRect == null)
            {
                entry.Group.alpha = 0f;
                return;
            }

            Rect rect = _canvasRect.rect;
            float easeOut = 1f - Mathf.Pow(1f - t, 3f);
            Vector3 worldPos = entry.WorldAnchor + Vector3.up * (WorldRiseMeters * easeOut);

            bool projectedViaPip = false;
            float depthMeters = 0f;
            Vector2 localPoint = Vector2.zero;
            Vector2 clearCenterLocal = Vector2.zero;
            float clearRadiusPx = CenterHitmarkerClearRadiusPx;
            Vector2 lensCenterLocal = Vector2.zero;
            float lensRadiusPx = 0f;

            // When SR-7 True 3D PiP optical scope is live, project in-FOV world hits through
            // ScopeRenderCamera directly onto the 3D SR7_PiP_Lens screen circle so numbers track
            // the 4x/8x magnified enemy accurately through recoil and sway.
            TacOpsCameraRig camRig = ResolveCameraRig();
            if (camRig != null && camRig.IsPipScopeActive)
            {
                Camera scopeCam = camRig.ScopeCamera;
                if (scopeCam != null)
                {
                    Vector3 svp = scopeCam.WorldToViewportPoint(worldPos);
                    if (svp.z > 0.10f)
                    {
                        Vector2 pDist = new Vector2((svp.x - 0.5f) * 2f, (svp.y - 0.5f) * 2f);
                        float r2Est = Mathf.Min(1.25f, pDist.sqrMagnitude);
                        float invDistort = 1f / Mathf.Max(0.85f, 1f + PipLensBarrelDistortion * (r2Est - 1f));
                        Vector2 p = pDist * invDistort;
                        if (p.sqrMagnitude <= PipLensMaxNormRadius * PipLensMaxNormRadius)
                        {
                            Vector2 lensCenterVp = camRig.PipLensViewportCenter;
                            lensRadiusPx = Mathf.Max(48f, camRig.PipLensViewportRadiusY * rect.height);
                            lensCenterLocal = new Vector2((lensCenterVp.x - 0.5f) * rect.width, (lensCenterVp.y - 0.5f) * rect.height);
                            localPoint = lensCenterLocal + p * lensRadiusPx;
                            clearCenterLocal = lensCenterLocal;
                            clearRadiusPx = Mathf.Min(PipReticleClearRadiusPx, lensRadiusPx * 0.42f);
                            depthMeters = svp.z;
                            projectedViaPip = true;
                        }
                    }
                }
            }

            if (!projectedViaPip)
            {
                Vector3 vp = mainCam.WorldToViewportPoint(worldPos);
                if (vp.z <= 0.10f || vp.x < -0.15f || vp.x > 1.15f || vp.y < -0.15f || vp.y > 1.15f)
                {
                    entry.Group.alpha = 0f;
                    return;
                }
                localPoint = new Vector2((vp.x - 0.5f) * rect.width, (vp.y - 0.5f) * rect.height);
                depthMeters = vp.z;
            }

            // Smart parabolic arc spread + guaranteed upward/outward clearance so popups NEVER overlap the center reticle/hitmarker!
            float spreadScale = projectedViaPip ? 0.78f : 1.0f;
            Vector2 arcOffset = new Vector2(
                entry.ArcDriftPx.x * easeOut * spreadScale,
                (ScreenRisePixels + entry.ArcDriftPx.y) * easeOut * spreadScale - entry.GravityDropPx * (t * t) * spreadScale);
            Vector2 screenPos = localPoint + entry.ScreenJitterPx * spreadScale + arcOffset;

            Vector2 deltaFromReticle = screenPos - clearCenterLocal;
            float distFromCenter = deltaFromReticle.magnitude;
            if (distFromCenter < clearRadiusPx)
            {
                Vector2 pushDir = distFromCenter > 4f
                    ? (deltaFromReticle / distFromCenter)
                    : new Vector2(entry.ScreenJitterPx.x >= 0f ? 0.58f : -0.58f, 0.81f).normalized;
                if (pushDir.y < 0.30f)
                {
                    pushDir = new Vector2(pushDir.x >= 0f ? Mathf.Max(0.42f, pushDir.x) : Mathf.Min(-0.42f, pushDir.x), 0.72f).normalized;
                }
                screenPos = clearCenterLocal + pushDir * clearRadiusPx;
            }

            if (projectedViaPip && lensRadiusPx > 1f)
            {
                Vector2 relLens = screenPos - lensCenterLocal;
                float maxInsideLens = lensRadiusPx * 0.92f;
                float relMag = relLens.magnitude;
                if (relMag > maxInsideLens)
                {
                    screenPos = lensCenterLocal + (relLens / relMag) * maxInsideLens;
                }
            }

            entry.Rect.anchoredPosition = screenPos;

            // Two-stage spring overshoot pop: fast launch (0..0.048s -> PeakScale e.g. 1.48x on HS), crisp settle (0.048..0.19s -> EndScale)
            float baseScale;
            if (entry.Elapsed < 0.048f)
            {
                float upT = Mathf.Clamp01(entry.Elapsed / 0.048f);
                float upEase = 1f - (1f - upT) * (1f - upT);
                baseScale = Mathf.Lerp(entry.StartScale, entry.PeakScale, upEase);
            }
            else
            {
                float downT = Mathf.Clamp01((entry.Elapsed - 0.048f) / 0.145f);
                float downEase = 1f - Mathf.Pow(2f, -9f * downT);
                baseScale = Mathf.Lerp(entry.PeakScale, entry.EndScale, downEase);
            }

            float distScale = projectedViaPip
                ? Mathf.Clamp(1.06f - depthMeters * 0.0016f, 0.88f, 1.08f)
                : Mathf.Clamp(1.08f - depthMeters * 0.0038f, 0.82f, 1.08f);
            float finalScale = baseScale * distScale;
            entry.Rect.localScale = new Vector3(finalScale, finalScale, 1f);

            // Hold solid brightness through 60% of lifetime, then fade smoothly
            float fadeOut = t < 0.60f ? 1f : Mathf.Clamp01((1f - t) / 0.40f);
            entry.Group.alpha = fadeOut;
        }

        private void ComputeNextArcSpread(out Vector2 initialJitterPx, out Vector2 arcDriftPx)
        {
            // 12-slot alternating upward arc fan (+30px baseline Y clearance above crosshair/hitmarker)
            int idx = _scatterIndex++ % 12;
            float side = (idx & 1) == 0 ? 1f : -1f;
            int lane = idx / 2; // 0..5
            float xBase;
            float yBase;
            float xDrift;
            float yDrift;
            switch (lane)
            {
                case 0: xBase = 28f; yBase = 32f; xDrift = 22f; yDrift = 12f; break;
                case 1: xBase = 46f; yBase = 42f; xDrift = 34f; yDrift = 18f; break;
                case 2: xBase = 18f; yBase = 52f; xDrift = 16f; yDrift = 24f; break;
                case 3: xBase = 58f; yBase = 28f; xDrift = 40f; yDrift = 10f; break;
                case 4: xBase = 36f; yBase = 48f; xDrift = 28f; yDrift = 20f; break;
                default: xBase = 22f; yBase = 38f; xDrift = 20f; yDrift = 14f; break;
            }
            initialJitterPx = new Vector2(side * xBase, yBase);
            arcDriftPx = new Vector2(side * xDrift, yDrift);
        }

        private PopupEntry AcquireEntry()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                if (!_pool[i].Active)
                {
                    return _pool[i];
                }
            }

            // Recycle oldest active entry if all 32 slots are occupied
            if (_active.Count > 0)
            {
                PopupEntry oldest = _active[0];
                _active.RemoveAt(0);
                return oldest;
            }

            return null;
        }

        private void ClearAllActive()
        {
            for (int i = 0; i < _active.Count; i++)
            {
                PopupEntry entry = _active[i];
                entry.Active = false;
                entry.TargetObject = null;
                entry.Group.alpha = 0f;
                if (entry.Root != null)
                {
                    entry.Root.SetActive(false);
                }
            }
            _active.Clear();
        }

        private void EnsureInitialized()
        {
            if (_poolInitialized)
            {
                RefreshCanvasCache();
                return;
            }

            if (_targetCanvas == null)
            {
                _targetCanvas = GetComponentInParent<Canvas>();
            }

            if (_targetCanvas == null)
            {
                GameObject canvasGo = new GameObject("TacOps_WorldDamagePopup_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasGo.transform.SetParent(transform, false);
                _targetCanvas = canvasGo.GetComponent<Canvas>();
                _targetCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _targetCanvas.sortingOrder = 12;

                CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
            }

            RefreshCanvasCache();

            if (_popupContainer == null)
            {
                GameObject containerGo = new GameObject("WorldDamagePopupsLayer", typeof(RectTransform));
                containerGo.transform.SetParent(_targetCanvas.transform, false);
                _popupContainer = (RectTransform)containerGo.transform;
                _popupContainer.anchorMin = Vector2.zero;
                _popupContainer.anchorMax = Vector2.one;
                _popupContainer.pivot = new Vector2(0.5f, 0.5f);
                _popupContainer.offsetMin = Vector2.zero;
                _popupContainer.offsetMax = Vector2.zero;
                // Place right behind crosshair/hitmarker/killfeed while staying visible over 3D world
                _popupContainer.SetAsFirstSibling();
                TacOpsLayers.SetLayerRecursively(containerGo, TacOpsLayers.UI);
            }

            TMP_FontAsset font = _assets != null ? _assets.FontAsset : null;
            if (font == null)
            {
                TMP_Text existingTmp = _targetCanvas.GetComponentInChildren<TMP_Text>(true);
                if (existingTmp != null)
                {
                    font = existingTmp.font;
                }
            }

            _pool.Clear();
            for (int i = 0; i < PoolCapacity; i++)
            {
                GameObject go = new GameObject($"DmgPopup_{i}", typeof(RectTransform), typeof(CanvasGroup), typeof(TextMeshProUGUI));
                go.transform.SetParent(_popupContainer, false);

                RectTransform rt = (RectTransform)go.transform;
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(240f, 44f);

                CanvasGroup cg = go.GetComponent<CanvasGroup>();
                cg.alpha = 0f;
                cg.blocksRaycasts = false;
                cg.interactable = false;

                TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
                if (font != null)
                {
                    tmp.font = font;
                }
                tmp.fontSize = 20f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.characterSpacing = 0.9f;
                tmp.raycastTarget = false;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Overflow;
                tmp.text = string.Empty;

                // Crisp dark outline + subtle drop shadow for clean daylight legibility without chunky weight
                Outline outline = go.AddComponent<Outline>();
                outline.effectColor = OutlineDark;
                outline.effectDistance = new Vector2(1.3f, -1.3f);
                outline.useGraphicAlpha = true;

                Shadow shadow = go.AddComponent<Shadow>();
                shadow.effectColor = ShadowDark;
                shadow.effectDistance = new Vector2(1.8f, -1.8f);
                shadow.useGraphicAlpha = true;

                TacOpsLayers.SetLayerRecursively(go, TacOpsLayers.UI);
                go.SetActive(false);

                _pool.Add(new PopupEntry
                {
                    Root = go,
                    Rect = rt,
                    Label = tmp,
                    Group = cg,
                    Active = false
                });
            }

            _poolInitialized = true;
        }

        private void RefreshCanvasCache()
        {
            if (_targetCanvas == null)
            {
                return;
            }
            _canvasRect = _targetCanvas.transform as RectTransform;
        }
    }
}

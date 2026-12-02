using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TacOps.Contracts;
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
        private const int PoolCapacity = 32;
        private const float DefaultDuration = 0.56f;
        private const float KillDuration = 0.68f;
        private const float WorldRiseMeters = 0.72f;
        private const float ScreenRisePixels = 26f;

        private static readonly Color ColorBody     = new Color(0.985f, 0.992f, 1.000f, 1f); // Crisp bright White
        private static readonly Color ColorArmor    = new Color(1.000f, 0.735f, 0.220f, 1f); // Crisp Amber-Gold
        private static readonly Color ColorHeadshot = new Color(1.000f, 0.440f, 0.140f, 1f); // Bold Gold-Red
        private static readonly Color ColorKill     = new Color(1.000f, 0.195f, 0.195f, 1f); // Bold Crimson
        private static readonly Color OutlineDark   = new Color(0.035f, 0.051f, 0.078f, 0.94f);
        private static readonly Color ShadowDark    = new Color(0.015f, 0.024f, 0.040f, 0.86f);

        private sealed class PopupEntry
        {
            public GameObject Root;
            public RectTransform Rect;
            public TextMeshProUGUI Label;
            public CanvasGroup Group;
            public Vector3 WorldAnchor;
            public Vector2 ScreenJitterPx;
            public float Elapsed;
            public float Duration;
            public float StartScale;
            public float EndScale;
            public float BaseDamage;
            public bool IsHeadshot;
            public bool IsArmorHit;
            public bool IsKill;
            public bool IsKillBannerOnly;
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
            TacOpsEvents.OnEnemyHitVisual += HandleEnemyHitVisual;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
        }

        private void OnDisable()
        {
            TacOpsEvents.OnEnemyHitVisual -= HandleEnemyHitVisual;
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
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

        private void HandleEnemyHitVisual(EnemyHitVisualEvent evt)
        {
            if (!evt.FromPlayer)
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
                    if (existing.SpawnFrame == frame && ReferenceEquals(existing.TargetObject, targetObj) && !existing.IsKillBannerOnly)
                    {
                        existing.BaseDamage += Mathf.Max(0f, evt.Damage);
                        existing.IsHeadshot |= evt.IsHeadshot;
                        existing.IsArmorHit |= evt.IsArmorHit;
                        existing.WorldAnchor = Vector3.Lerp(existing.WorldAnchor, evt.WorldPosition + Vector3.up * 0.22f, 0.35f);

                        bool newlyKilled = evt.IsKill && !existing.IsKill;
                        existing.IsKill |= evt.IsKill;
                        ApplyDamagePopupStyle(existing);

                        if (newlyKilled)
                        {
                            SpawnKillBadge(evt.WorldPosition + Vector3.up * 0.36f, targetObj, frame);
                        }
                        return;
                    }
                }
            }

            Vector3 anchor = evt.WorldPosition + Vector3.up * 0.22f;
            if (evt.HitNormal.sqrMagnitude > 0.001f)
            {
                anchor += evt.HitNormal.normalized * 0.08f;
            }

            // Spawn damage number popup (white body / amber armor / bold gold-red headshot)
            if (evt.Damage >= 0.5f || !evt.IsKill)
            {
                PopupEntry dmgEntry = AcquireEntry();
                if (dmgEntry != null)
                {
                    dmgEntry.WorldAnchor = anchor;
                    dmgEntry.ScreenJitterPx = ComputeNextJitter();
                    dmgEntry.Elapsed = 0f;
                    dmgEntry.Duration = evt.IsHeadshot ? 0.60f : DefaultDuration;
                    dmgEntry.BaseDamage = Mathf.Max(1f, evt.Damage);
                    dmgEntry.IsHeadshot = evt.IsHeadshot;
                    dmgEntry.IsArmorHit = evt.IsArmorHit;
                    dmgEntry.IsKill = evt.IsKill;
                    dmgEntry.IsKillBannerOnly = false;
                    dmgEntry.SpawnFrame = frame;
                    dmgEntry.TargetObject = targetObj;

                    ApplyDamagePopupStyle(dmgEntry);
                    ActivateEntry(dmgEntry);
                }
            }

            // On fatal hits, pop a bold Crimson 1.4x "击杀!" badge cleanly above the damage value
            if (evt.IsKill)
            {
                SpawnKillBadge(anchor + Vector3.up * 0.16f, targetObj, frame);
            }
        }

        private void SpawnKillBadge(Vector3 worldPos, GameObject targetObj, int frame)
        {
            // Prevent duplicate kill badges for the same target on the same frame
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                PopupEntry e = _active[i];
                if (e.IsKillBannerOnly && e.SpawnFrame == frame && targetObj != null && ReferenceEquals(e.TargetObject, targetObj))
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
            killEntry.ScreenJitterPx = new Vector2(0f, 34f);
            killEntry.Elapsed = 0f;
            killEntry.Duration = KillDuration;
            killEntry.BaseDamage = 0f;
            killEntry.IsHeadshot = false;
            killEntry.IsArmorHit = false;
            killEntry.IsKill = true;
            killEntry.IsKillBannerOnly = true;
            killEntry.SpawnFrame = frame;
            killEntry.TargetObject = targetObj;
            killEntry.StartScale = 1.40f;
            killEntry.EndScale = 1.08f;

            killEntry.Label.text = TacOpsLoc.Get(LocKey.DmgPopupKill);
            killEntry.Label.fontSize = 31f;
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
                entry.Label.fontSize = 27f;
                entry.Label.fontStyle = FontStyles.Bold;
                entry.Label.color = ColorHeadshot;
                entry.StartScale = 1.30f;
                entry.EndScale = 1.02f;
            }
            else if (entry.IsArmorHit)
            {
                entry.Label.text = TacOpsLoc.Format(LocKey.DmgPopupArmorFormat, dmgInt);
                entry.Label.fontSize = 24f;
                entry.Label.fontStyle = FontStyles.Bold;
                entry.Label.color = ColorArmor;
                entry.StartScale = 1.14f;
                entry.EndScale = 0.96f;
            }
            else
            {
                entry.Label.text = TacOpsLoc.Format(LocKey.DmgPopupBodyFormat, dmgInt);
                entry.Label.fontSize = 23f;
                entry.Label.fontStyle = FontStyles.Bold;
                entry.Label.color = ColorBody;
                entry.StartScale = 1.08f;
                entry.EndScale = 0.94f;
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

            UpdateEntryProjection(entry, 0f, Camera.main);
        }

        private void LateUpdate()
        {
            if (_active.Count == 0)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            Camera mainCam = Camera.main;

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

        private void UpdateEntryProjection(PopupEntry entry, float t, Camera mainCam)
        {
            if (mainCam == null || _canvasRect == null)
            {
                entry.Group.alpha = 0f;
                return;
            }

            float easeOut = 1f - Mathf.Pow(1f - t, 3f);
            Vector3 worldPos = entry.WorldAnchor + Vector3.up * (WorldRiseMeters * easeOut);
            Vector3 vp = mainCam.WorldToViewportPoint(worldPos);

            if (vp.z <= 0.10f || vp.x < -0.15f || vp.x > 1.15f || vp.y < -0.15f || vp.y > 1.15f)
            {
                entry.Group.alpha = 0f;
                return;
            }

            Rect rect = _canvasRect.rect;
            Vector2 localPoint = new Vector2((vp.x - 0.5f) * rect.width, (vp.y - 0.5f) * rect.height);
            entry.Rect.anchoredPosition = localPoint + entry.ScreenJitterPx + new Vector2(0f, ScreenRisePixels * easeOut);

            // Crisp scale pop settling cleanly over first 0.14s, with subtle distance normalization
            float popT = Mathf.Clamp01(entry.Elapsed / 0.14f);
            float popEase = 1f - Mathf.Pow(2f, -10f * popT);
            float baseScale = Mathf.Lerp(entry.StartScale, entry.EndScale, popEase);
            float distScale = Mathf.Clamp(1.06f - vp.z * 0.0042f, 0.78f, 1.06f);
            float finalScale = baseScale * distScale;
            entry.Rect.localScale = new Vector3(finalScale, finalScale, 1f);

            // Hold solid brightness through 58% of lifetime, then fade smoothly
            float fadeOut = t < 0.58f ? 1f : Mathf.Clamp01((1f - t) / 0.42f);
            entry.Group.alpha = fadeOut;
        }

        private Vector2 ComputeNextJitter()
        {
            // Deterministic micro-fan jitter prevents rapid-fire rifle/SMG hits from stacking on one pixel
            int idx = _scatterIndex++ & 7;
            float x;
            float y;
            switch (idx)
            {
                case 0: x =  14f; y =  6f; break;
                case 1: x = -16f; y = 10f; break;
                case 2: x =  22f; y = -2f; break;
                case 3: x = -20f; y =  2f; break;
                case 4: x =   8f; y = 14f; break;
                case 5: x = -10f; y = 12f; break;
                case 6: x =  18f; y =  8f; break;
                default: x = -14f; y = -4f; break;
            }
            return new Vector2(x, y);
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
                tmp.fontSize = 24f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.characterSpacing = 1.2f;
                tmp.raycastTarget = false;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Overflow;
                tmp.text = string.Empty;

                // Dual dark outline + drop shadow guarantees 100% crisp daylight legibility over sky & sunlit concrete
                Outline outline = go.AddComponent<Outline>();
                outline.effectColor = OutlineDark;
                outline.effectDistance = new Vector2(1.8f, -1.8f);
                outline.useGraphicAlpha = true;

                Shadow shadow = go.AddComponent<Shadow>();
                shadow.effectColor = ShadowDark;
                shadow.effectDistance = new Vector2(2.4f, -2.4f);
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

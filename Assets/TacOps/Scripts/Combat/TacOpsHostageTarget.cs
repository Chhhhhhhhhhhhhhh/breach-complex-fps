using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using TacOps.Contracts;

namespace TacOps.Combat
{
    /// <summary>
    /// Procedural high-visibility No-Shoot Civilian / Hostage range silhouette target for Killhouse Tactical Clear.
    /// Designed with unmistakable bright cyan/white high-vis safety vest, raised non-threatening surrender arms,
    /// and a floating billboarded "NO-SHOOT" stencil placard so players instantly distinguish non-combatants
    /// from dark-armored hostiles during rapid CQB breaches.
    /// Implements IDamageable (strictly player-source only; single-trigger per target to prevent shotgun multi-penalty)
    /// and IRadarTrackable (friendly cyan objective dot).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsHostageTarget : MonoBehaviour, IDamageable, IRadarTrackable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static Material s_BaseSteelMat;
        private static Material s_WhiteSuitMat;
        private static Material s_CyanVestMat;
        private static Material s_DarkTrimMat;
        private static Material s_PlacardBgMat;
        private static Material s_PenaltyRedMat;

        private EntityId _entityId;
        private int _sectorIndex;
        private bool _isCompromised;
        private float _knockdownProgress;
        private Transform _hingePivot;
        private Transform _floatingStencilRoot;
        private TextMeshPro _floatingLabel;
        private TextMeshPro _chestLabel;
        private MeshRenderer[] _vestRenderers;
        private Collider[] _hitColliders;
        private Action<TacOpsHostageTarget, DamageInfo> _onCompromisedCallback;

        private static Camera s_CachedCamera;
        private static float s_NextCamResolveTime;

        public int SectorIndex => _sectorIndex;
        public bool IsCompromised => _isCompromised;

        // IDamageable
        public bool IsAlive => !_isCompromised;
        public float CurrentHealth => _isCompromised ? 0f : 1f;
        public float MaxHealth => 1f;

        // IRadarTrackable (Friendly Cyan marker on tactical radar)
        public int TrackId => _entityId.GetHashCode();
        public Vector3 WorldPosition => transform.position;
        public Vector3 WorldForward => transform.forward;
        public bool IsActiveOnRadar => !_isCompromised && gameObject.activeInHierarchy;
        public bool IsHostile => false;
        public bool IsFiringRecently => false;
        public bool IsObjective => true;
        public EnemyRole Role => EnemyRole.Rifleman;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticMaterials()
        {
            s_BaseSteelMat = null;
            s_WhiteSuitMat = null;
            s_CyanVestMat = null;
            s_DarkTrimMat = null;
            s_PlacardBgMat = null;
            s_PenaltyRedMat = null;
            s_CachedCamera = null;
            s_NextCamResolveTime = 0f;
        }

        public static TacOpsHostageTarget Spawn(
            Vector3 worldPosition,
            Quaternion worldRotation,
            int sectorIndex,
            Transform parent,
            Action<TacOpsHostageTarget, DamageInfo> onCompromisedCallback)
        {
            GameObject root = new GameObject($"Killhouse_NoShoot_Hostage_S{sectorIndex + 1:00}");
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }
            root.transform.SetPositionAndRotation(worldPosition, worldRotation);

            TacOpsHostageTarget target = root.AddComponent<TacOpsHostageTarget>();
            target.Initialize(sectorIndex, onCompromisedCallback);
            return target;
        }

        private void Awake()
        {
            _entityId = GetEntityId();
        }

        private void OnEnable()
        {
            TacOpsServices.RegisterRadarTrackable(this);
        }

        private void OnDisable()
        {
            TacOpsServices.UnregisterRadarTrackable(this);
        }

        public void Initialize(int sectorIndex, Action<TacOpsHostageTarget, DamageInfo> onCompromisedCallback)
        {
            _sectorIndex = sectorIndex;
            _onCompromisedCallback = onCompromisedCallback;
            _isCompromised = false;
            _knockdownProgress = 0f;

            EnsureSharedMaterials();
            BuildSilhouetteVisuals();
        }

        private void Update()
        {
            // Smooth reactive range-board knockdown when accidentally struck
            if (_isCompromised && _hingePivot != null && _knockdownProgress < 1f)
            {
                _knockdownProgress = Mathf.Min(1f, _knockdownProgress + Time.deltaTime * 4.5f);
                float ease = 1f - Mathf.Pow(1f - _knockdownProgress, 3f);
                _hingePivot.localRotation = Quaternion.Euler(ease * -78f, 0f, 0f);
            }

            // Billboard overhead NO-SHOOT stencil cleanly toward player camera on horizontal Y axis
            if (_floatingStencilRoot != null)
            {
                Camera cam = ResolveCamera();
                if (cam != null)
                {
                    Vector3 toCam = cam.transform.position - _floatingStencilRoot.position;
                    toCam.y = 0f;
                    if (toCam.sqrMagnitude > 0.01f)
                    {
                        _floatingStencilRoot.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
                    }
                }

                // Gentle vertical hover pulse while intact
                if (!_isCompromised)
                {
                    float bob = Mathf.Sin(Time.time * 2.8f + _sectorIndex * 1.3f) * 0.03f;
                    _floatingStencilRoot.localPosition = new Vector3(0f, 2.08f + bob, 0f);
                }
            }
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            // Ignore stray bot rounds or repeat hits on an already-compromised target (e.g. multi-pellet shotgun blast)
            if (_isCompromised || !info.IsPlayerSource)
            {
                return new HitResult
                {
                    Accepted = false,
                    SurfaceType = SurfaceType.Wood,
                    TargetName = "NO-SHOOT",
                    HitPoint = info.Point
                };
            }

            _isCompromised = true;
            TacOpsServices.UnregisterRadarTrackable(this);

            // Disable hitboxes immediately so additional pellets from the same blast never re-hit
            if (_hitColliders != null)
            {
                for (int i = 0; i < _hitColliders.Length; i++)
                {
                    if (_hitColliders[i] != null)
                    {
                        _hitColliders[i].enabled = false;
                    }
                }
            }

            // Flash silhouette vest and floating stencil red for instant unmistakable penalty readability
            if (_vestRenderers != null && s_PenaltyRedMat != null)
            {
                for (int i = 0; i < _vestRenderers.Length; i++)
                {
                    if (_vestRenderers[i] != null)
                    {
                        _vestRenderers[i].sharedMaterial = s_PenaltyRedMat;
                    }
                }
            }

            if (_floatingLabel != null)
            {
                _floatingLabel.text = "PENALTY +5.0s";
                _floatingLabel.color = new Color(1.0f, 0.32f, 0.28f, 1f);
            }
            if (_chestLabel != null)
            {
                _chestLabel.text = "PENALTY";
                _chestLabel.color = new Color(1.0f, 0.32f, 0.28f, 1f);
            }

            _onCompromisedCallback?.Invoke(this, info);

            return new HitResult
            {
                Accepted = true,
                DamageDealt = info.Amount,
                Killed = false,
                IsHeadshot = false,
                HitZone = HitZone.Torso,
                SurfaceType = SurfaceType.Wood,
                TargetName = "NO-SHOOT",
                ScoreAwarded = 0,
                HitPoint = info.Point != Vector3.zero ? info.Point : transform.position + Vector3.up * 1.25f
            };
        }

        private void BuildSilhouetteVisuals()
        {
            // Weighted steel range stand baseplate (stays anchored on ground)
            CreatePrimitivePart(
                "BasePlate",
                PrimitiveType.Cube,
                transform,
                new Vector3(0f, 0.03f, 0f),
                new Vector3(0.70f, 0.06f, 0.56f),
                Quaternion.identity,
                s_BaseSteelMat,
                addHitbox: false);

            // Hinged board pivot at ankle height so struck targets cleanly tip back
            GameObject hingeGo = new GameObject("SilhouetteHinge");
            hingeGo.transform.SetParent(transform, false);
            hingeGo.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            _hingePivot = hingeGo.transform;

            // Central mounting post
            CreatePrimitivePart(
                "SupportPost",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(0f, 0.36f, -0.05f),
                new Vector3(0.08f, 0.72f, 0.06f),
                Quaternion.identity,
                s_BaseSteelMat,
                addHitbox: false);

            // Lower silhouette legs (crisp white/light-grey civilian slacks)
            CreatePrimitivePart(
                "Leg_L",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(-0.12f, 0.42f, 0f),
                new Vector3(0.14f, 0.78f, 0.10f),
                Quaternion.identity,
                s_WhiteSuitMat,
                addHitbox: false);
            CreatePrimitivePart(
                "Leg_R",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(+0.12f, 0.42f, 0f),
                new Vector3(0.14f, 0.78f, 0.10f),
                Quaternion.identity,
                s_WhiteSuitMat,
                addHitbox: false);

            // Bright Cyan/White High-Vis Safety Vest Torso (primary hitbox on Layer 9 EnemyHitbox)
            MeshRenderer torsoMr = CreatePrimitivePart(
                "HighVisVest_Torso",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(0f, 1.08f, 0f),
                new Vector3(0.44f, 0.56f, 0.16f),
                Quaternion.identity,
                s_CyanVestMat,
                addHitbox: true);

            // High-contrast vertical white reflective vest stripes (front & back)
            CreatePrimitivePart(
                "VestStripe_FL",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(-0.13f, 1.08f, +0.085f),
                new Vector3(0.055f, 0.52f, 0.015f),
                Quaternion.identity,
                s_WhiteSuitMat,
                addHitbox: false);
            CreatePrimitivePart(
                "VestStripe_FR",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(+0.13f, 1.08f, +0.085f),
                new Vector3(0.055f, 0.52f, 0.015f),
                Quaternion.identity,
                s_WhiteSuitMat,
                addHitbox: false);

            // Raised surrender arms (unmistakable non-combatant silhouette vs rifle-aiming enemies!)
            CreatePrimitivePart(
                "ArmRaised_L_Upper",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(-0.30f, 1.24f, 0f),
                new Vector3(0.11f, 0.30f, 0.10f),
                Quaternion.Euler(0f, 0f, 36f),
                s_WhiteSuitMat,
                addHitbox: false);
            CreatePrimitivePart(
                "ArmRaised_L_Hand",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(-0.38f, 1.50f, 0.02f),
                new Vector3(0.10f, 0.28f, 0.09f),
                Quaternion.Euler(0f, 0f, -8f),
                s_CyanVestMat,
                addHitbox: false);
            CreatePrimitivePart(
                "ArmRaised_R_Upper",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(+0.30f, 1.24f, 0f),
                new Vector3(0.11f, 0.30f, 0.10f),
                Quaternion.Euler(0f, 0f, -36f),
                s_WhiteSuitMat,
                addHitbox: false);
            CreatePrimitivePart(
                "ArmRaised_R_Hand",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(+0.38f, 1.50f, 0.02f),
                new Vector3(0.10f, 0.28f, 0.09f),
                Quaternion.Euler(0f, 0f, 8f),
                s_CyanVestMat,
                addHitbox: false);

            // Head silhouette + bright cyan safety band (secondary hitbox on Layer 9 EnemyHitbox)
            CreatePrimitivePart(
                "Head_Silhouette",
                PrimitiveType.Sphere,
                _hingePivot,
                new Vector3(0f, 1.56f, 0f),
                new Vector3(0.25f, 0.28f, 0.22f),
                Quaternion.identity,
                s_WhiteSuitMat,
                addHitbox: true);
            MeshRenderer bandMr = CreatePrimitivePart(
                "Head_CyanBand",
                PrimitiveType.Cylinder,
                _hingePivot,
                new Vector3(0f, 1.63f, 0f),
                new Vector3(0.26f, 0.045f, 0.24f),
                Quaternion.identity,
                s_CyanVestMat,
                addHitbox: false);

            _vestRenderers = new[] { torsoMr, bandMr };

            // Chest stencil plate ("NO-SHOOT")
            CreatePrimitivePart(
                "ChestPlate_Bg",
                PrimitiveType.Cube,
                _hingePivot,
                new Vector3(0f, 1.12f, +0.092f),
                new Vector3(0.32f, 0.12f, 0.012f),
                Quaternion.identity,
                s_PlacardBgMat,
                addHitbox: false);

            GameObject chestTextGo = new GameObject("ChestStencil_Text");
            chestTextGo.transform.SetParent(_hingePivot, false);
            chestTextGo.transform.localPosition = new Vector3(0f, 1.12f, +0.102f);
            chestTextGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _chestLabel = chestTextGo.AddComponent<TextMeshPro>();
            _chestLabel.text = "NO-SHOOT";
            _chestLabel.fontSize = 0.72f;
            _chestLabel.fontStyle = FontStyles.Bold;
            _chestLabel.alignment = TextAlignmentOptions.Center;
            _chestLabel.color = new Color(0.55f, 0.96f, 1.0f, 1f);
            _chestLabel.rectTransform.sizeDelta = new Vector2(0.36f, 0.14f);

            // Floating overhead NO-SHOOT stencil banner (billboarded toward player for instant recognition)
            GameObject floatRoot = new GameObject("FloatingNoShootStencil");
            floatRoot.transform.SetParent(transform, false);
            floatRoot.transform.localPosition = new Vector3(0f, 2.08f, 0f);
            _floatingStencilRoot = floatRoot.transform;

            CreatePrimitivePart(
                "StencilBorder",
                PrimitiveType.Cube,
                _floatingStencilRoot,
                new Vector3(0f, 0f, 0.01f),
                new Vector3(0.84f, 0.24f, 0.016f),
                Quaternion.identity,
                s_CyanVestMat,
                addHitbox: false);
            CreatePrimitivePart(
                "StencilBacking",
                PrimitiveType.Cube,
                _floatingStencilRoot,
                new Vector3(0f, 0f, 0.002f),
                new Vector3(0.78f, 0.19f, 0.018f),
                Quaternion.identity,
                s_PlacardBgMat,
                addHitbox: false);

            GameObject floatTextGo = new GameObject("FloatingStencil_Text");
            floatTextGo.transform.SetParent(_floatingStencilRoot, false);
            floatTextGo.transform.localPosition = new Vector3(0f, 0f, -0.012f);
            _floatingLabel = floatTextGo.AddComponent<TextMeshPro>();
            _floatingLabel.text = "NO-SHOOT";
            _floatingLabel.fontSize = 1.45f;
            _floatingLabel.fontStyle = FontStyles.Bold;
            _floatingLabel.alignment = TextAlignmentOptions.Center;
            _floatingLabel.color = new Color(0.62f, 0.98f, 1.0f, 1f);
            _floatingLabel.rectTransform.sizeDelta = new Vector2(0.82f, 0.22f);

            _hitColliders = GetComponentsInChildren<Collider>(true);
        }

        private static MeshRenderer CreatePrimitivePart(
            string partName,
            PrimitiveType primitive,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Quaternion localRot,
            Material material,
            bool addHitbox)
        {
            GameObject go = GameObject.CreatePrimitive(primitive);
            go.name = partName;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            Collider col = go.GetComponent<Collider>();
            if (addHitbox)
            {
                go.layer = TacOpsLayers.EnemyHitbox;
            }
            else
            {
                go.layer = TacOpsLayers.Default;
                if (col != null)
                {
                    Destroy(col);
                }
            }

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (material != null)
                {
                    mr.sharedMaterial = material;
                }
                mr.shadowCastingMode = addHitbox ? ShadowCastingMode.On : ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }

            return mr;
        }

        private static Camera ResolveCamera()
        {
            if (s_CachedCamera != null && s_CachedCamera.isActiveAndEnabled)
            {
                return s_CachedCamera;
            }
            if (Time.unscaledTime < s_NextCamResolveTime)
            {
                return s_CachedCamera;
            }
            s_NextCamResolveTime = Time.unscaledTime + 0.5f;
            s_CachedCamera = Camera.main;
            return s_CachedCamera;
        }

        private static void EnsureSharedMaterials()
        {
            if (s_CyanVestMat != null)
            {
                return;
            }

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null)
            {
                litShader = Shader.Find("Standard");
            }
            if (litShader == null)
            {
                return;
            }

            s_BaseSteelMat = CreateMaterial(litShader, "Mat_Hostage_Steel", new Color(0.16f, 0.19f, 0.23f, 1f), Color.black, 0.45f, 0.55f);
            s_WhiteSuitMat = CreateMaterial(litShader, "Mat_Hostage_White", new Color(0.90f, 0.94f, 0.98f, 1f), new Color(0.08f, 0.11f, 0.14f, 1f), 0.05f, 0.28f);
            s_CyanVestMat = CreateMaterial(litShader, "Mat_Hostage_CyanVest", new Color(0.10f, 0.86f, 0.98f, 1f), new Color(0.12f, 0.72f, 0.88f, 1f), 0.08f, 0.35f);
            s_DarkTrimMat = CreateMaterial(litShader, "Mat_Hostage_Trim", new Color(0.08f, 0.12f, 0.16f, 1f), Color.black, 0.15f, 0.35f);
            s_PlacardBgMat = CreateMaterial(litShader, "Mat_Hostage_PlacardBg", new Color(0.04f, 0.11f, 0.16f, 1f), new Color(0.02f, 0.07f, 0.10f, 1f), 0.05f, 0.25f);
            s_PenaltyRedMat = CreateMaterial(litShader, "Mat_Hostage_PenaltyRed", new Color(0.92f, 0.18f, 0.16f, 1f), new Color(0.85f, 0.14f, 0.12f, 1f), 0.05f, 0.35f);
        }

        private static Material CreateMaterial(
            Shader shader,
            string matName,
            Color baseColor,
            Color emissionColor,
            float metallic,
            float smoothness)
        {
            Material mat = new Material(shader) { name = matName };
            mat.SetColor(BaseColorId, baseColor);
            mat.SetColor(ColorId, baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emissionColor.maxColorComponent > 0.001f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, emissionColor);
            }
            return mat;
        }
    }
}

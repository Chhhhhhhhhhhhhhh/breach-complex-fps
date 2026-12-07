using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TacOps.Audio;
using TacOps.Contracts;
using TacOps.Player;

namespace TacOps.Weapons
{
    /// <summary>
    /// Dual-layer 3-camera visible rail-mounted / LAM tactical laser sight system for OPERATION: IRON KILLHOUSE.
    /// - Zeroed Crosshair Convergence in Ready Hipfire / ADS (Layer 7 Viewmodel + Layer 0 World Dot):
    ///   At combat distances (&gt;= 2.5m) the straight Viewmodel beam and World impact dot smoothly converge onto the
    ///   MainCamera center crosshair hit point (matching bullet impacts) with a natural angular deflection clamp.
    ///   Below 1.0m (pressed flush to a wall) and throughout Sprint, TacSprint, Slide, Vault, Reload, or Inspect,
    ///   it smoothly returns to pure physical barrel-axis projection (1.0m-2.5m Hermite transition) with 0px seam
    ///   between the Viewmodel beam tip and World dot across FOV 60° (VM) &lt;-&gt; FOV 78° (Main).
    /// - Toggle via [L] / Gamepad D-Pad Right with LaserToggle SFX (AdsToggle fallback), laser LED emissive control,
    ///   and 25% hipfire spread reduction perk.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public sealed class TacOpsTacticalLaser : MonoBehaviour
    {
        [Header("Scene Wiring")]
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Camera viewmodelCamera;
        [SerializeField] private ProceduralWeaponRig weaponRig;
        [SerializeField] private TacOpsWeaponController weaponController;
        [SerializeField] private TacOpsPlayerInput playerInput;
        [SerializeField] private TacOpsPlayerMotor playerMotor;

        [Header("Laser Behavior & Gameplay Perk")]
        [SerializeField] private bool startEnabled = true;
        [SerializeField, Range(0.5f, 1.0f)] private float hipfireSpreadMultiplier = 0.75f;
        [SerializeField] private float maxRaycastDistance = 60f;
        [SerializeField] private float minStraightBeamLength = 0.25f;
        [SerializeField] private float maxStraightBeamLength = 45f;
        [Header("Crosshair Zeroing & Near-Wall Parallax")]
        [SerializeField] private float nearParallaxStartDistance = 1.0f;
        [SerializeField] private float nearParallaxFullConvergeDistance = 2.5f;
        [SerializeField] private float maxConvergenceAngleDeg = 8.0f;
        [SerializeField] private float convergenceBlendSpeed = 14f;

        [Header("Daylight-Calibrated Visuals")]
        [SerializeField] private float beamStartWidth = 0.0026f;
        [SerializeField] private float beamEndWidth = 0.0048f;
        [SerializeField] private float beamFarEndWidth = 0.0195f;
        [SerializeField] private float beamHdrIntensity = 2.6f;
        [SerializeField] private float dotMinSizeMeters = 0.022f;
        [SerializeField] private float dotMaxSizeMeters = 0.075f;
        [SerializeField] private float dotCoreHdrIntensity = 2.6f;
        [SerializeField] private float dotHaloHdrIntensity = 0.85f;
        [SerializeField] private float surfaceLightRange = 0.8f;
        [SerializeField] private float surfaceLightIntensity = 0.38f;
        [SerializeField] private float peqLedOnHdrIntensity = 3.8f;

        [Header("Calibrated Local Emitter Offsets (Receiver Space)")]
        [SerializeField] private Vector3 m4a1LaserApertureOffset = new Vector3(-0.015f, 0.060f, 0.337f);
        [SerializeField] private Vector3 mp7EmitterLocalOffset = new Vector3(0.036f, 0.014f, 0.195f);
        [SerializeField] private Vector3 m1911EmitterLocalOffset = new Vector3(0.000f, -0.011f, 0.168f);

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // Procedural assets owned & destroyed cleanly in OnDestroy
        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>(12);
        private readonly Gradient _beamGradient = new Gradient();
        private readonly GradientColorKey[] _beamColorKeys = new GradientColorKey[3];
        private readonly GradientAlphaKey[] _beamAlphaKeys = new GradientAlphaKey[4];
        private Texture2D _beamTex;
        private Texture2D _dotRingTex;
        private Texture2D _haloTex;
        private Mesh _quadMesh;
        private Material _beamMat;
        private Material _dotCoreMat;
        private Material _dotHaloMat;
        private Material _emitterFlareMat;
        private MaterialPropertyBlock _mpb;

        // Layer 7 Viewmodel laser objects
        private GameObject _vmBeamGo;
        private LineRenderer _vmBeamLine;
        private GameObject _vmEmitterFlareGo;
        private MeshRenderer _vmEmitterFlareRenderer;

        // Layer 0 World target impact dot objects
        private GameObject _worldDotRoot;
        private Transform _dotCoreTransform;
        private MeshRenderer _dotCoreRenderer;
        private Transform _dotHaloTransform;
        private MeshRenderer _dotHaloRenderer;
        private Light _surfaceGlowLight;

        // Active weapon emitter, physical barrel axis & laser indicator LED state
        private GameObject _boundWeaponObject;
        private WeaponId _boundWeaponId = WeaponId.None;
        private Transform _emitterReference;
        private Transform _barrelAxisTransform;
        private Vector3 _emitterLocalOffset;
        private readonly List<Renderer> _peqLedRenderers = new List<Renderer>(4);

        // Runtime toggle, attachment gate & color state
        private bool _hasLaserInstalled = true;
        private bool _laserEnabled = true;
        private bool _isSuppressed;
        private float _lastAppliedTacBoost = 1f;
        private GameState _currentGameState = GameState.Playing;
        private ReticleColorOption _currentReticleColor = ReticleColorOption.Crimson;
        private Color _activeBaseColor;
        private bool _visualsBuilt;
        private bool _lastHitValid;
        private Vector3 _lastHitPoint;
        private float _lastHitDistance;
        private Vector3 _lastBeamOrigin;
        private Vector3 _lastBeamDirection = Vector3.forward;
        private Vector3 _lastBeamEndPoint;
        private Vector3 _lastWorldRayDirection = Vector3.forward;
        private float _convergeBlend = 1f;

        public bool HasLaserInstalled => _hasLaserInstalled;
        public bool IsLaserEnabled => _hasLaserInstalled && _laserEnabled;
        public bool IsLaserSuppressed => _isSuppressed || !_hasLaserInstalled;
        public bool IsLaserVisuallyActive => _hasLaserInstalled && _laserEnabled && !_isSuppressed;
        public float HipfireSpreadMultiplier => (_hasLaserInstalled && _laserEnabled && !_isSuppressed) ? hipfireSpreadMultiplier : 1f;

        /// <summary>
        /// Sets whether the currently held weapon instance has a tactical laser attachment installed.
        /// Default is true until notified by TacOpsWeaponController. When false, beam, flare, world dot,
        /// surface glow light, and rail laser indicator emissive LEDs stay strictly OFF and [L] toggle refuses silently.
        /// </summary>
        public void SetWeaponHasLaserAttachment(bool installed)
        {
            _hasLaserInstalled = installed;
            if (!_hasLaserInstalled)
            {
                _lastHitValid = false;
                SetVisualsActive(false, false, false);
                UpdatePeqIndicatorLeds(false);
            }
            else
            {
                UpdatePeqIndicatorLeds(_laserEnabled && _currentGameState == GameState.Playing);
            }
        }
        public bool HasWorldTargetHit => _lastHitValid;
        public Vector3 LastWorldHitPoint => _lastHitPoint;
        public float LastWorldHitDistance => _lastHitDistance;
        public Vector3 LastBeamOrigin => _lastBeamOrigin;
        public Vector3 LastBeamDirection => _lastBeamDirection;
        public Vector3 LastBeamEndPoint => _lastBeamEndPoint;
        public Vector3 LastWorldRayDirection => _lastWorldRayDirection;

        public void ConfigureReferences(
            Camera worldCam,
            Camera vmCam,
            ProceduralWeaponRig rig,
            TacOpsWeaponController controller,
            TacOpsPlayerInput input = null,
            TacOpsPlayerMotor motor = null)
        {
            if (worldCam != null) mainCamera = worldCam;
            if (vmCam != null) viewmodelCamera = vmCam;
            if (rig != null) weaponRig = rig;
            if (controller != null) weaponController = controller;
            if (input != null) playerInput = input;
            if (motor != null) playerMotor = motor;
            EnsureReferences();
        }

        private void Awake()
        {
            _laserEnabled = startEnabled;
            _mpb = new MaterialPropertyBlock();
            _activeBaseColor = TacOpsPalette.LaserBeamCrimson;

            EnsureReferences();
            BuildRuntimeVisuals();
            ApplyLaserColor(ResolveLaserColor(_currentReticleColor));
        }

        private void OnEnable()
        {
            EnsureReferences();
            TacOpsEvents.OnSettingsChanged += HandleSettingsChanged;
            TacOpsEvents.OnLoadoutChanged += HandleLoadoutChanged;
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;

            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
                _currentReticleColor = TacOpsServices.GameLoop.CurrentSettings.ReticleColor;
            }
            else if (weaponRig != null)
            {
                _currentReticleColor = weaponRig.CurrentReticleColor;
            }

            _convergeBlend = IsFreeBarrelState() ? 0f : 1f;
            ApplyLaserColor(ResolveLaserColor(_currentReticleColor));
            SyncBoundWeaponIfChanged(force: true);
        }

        private void OnDisable()
        {
            TacOpsEvents.OnSettingsChanged -= HandleSettingsChanged;
            TacOpsEvents.OnLoadoutChanged -= HandleLoadoutChanged;
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            SetVisualsActive(false, false);
        }

        private void OnDestroy()
        {
            if (_vmBeamGo != null) Destroy(_vmBeamGo);
            if (_vmEmitterFlareGo != null) Destroy(_vmEmitterFlareGo);
            if (_worldDotRoot != null) Destroy(_worldDotRoot);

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
            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
            }

            if (_currentGameState != GameState.Playing)
            {
                return;
            }

            if (playerMotor != null && !playerMotor.IsAlive)
            {
                return;
            }

            if (playerInput != null && playerInput.ToggleLaserPressed)
            {
                ToggleLaser();
            }
        }

        private void LateUpdate()
        {
            if (!_visualsBuilt)
            {
                return;
            }

            EnsureReferences();
            SyncBoundWeaponIfChanged(force: false);

            if (weaponRig != null && weaponRig.CurrentReticleColor != _currentReticleColor)
            {
                _currentReticleColor = weaponRig.CurrentReticleColor;
                ApplyLaserColor(ResolveLaserColor(_currentReticleColor));
            }

            if (!_hasLaserInstalled)
            {
                _isSuppressed = true;
                _lastHitValid = false;
                UpdatePeqIndicatorLeds(false);
                SetVisualsActive(false, false, false);
                return;
            }

            _isSuppressed = ComputeIsSuppressed();
            bool showLaser = _laserEnabled && !_isSuppressed && _emitterReference != null && mainCamera != null && viewmodelCamera != null;

            UpdatePeqIndicatorLeds(_laserEnabled && _currentGameState == GameState.Playing);

            if (!showLaser)
            {
                _lastHitValid = false;
                SetVisualsActive(false, false);
                return;
            }

            UpdateDualLayerLaserGeometry();
        }

        public bool ToggleLaser()
        {
            if (!_hasLaserInstalled)
            {
                return false;
            }

            SetLaserEnabled(!_laserEnabled, playSfx: true);
            return true;
        }

        public void SetLaserEnabled(bool enabled, bool playSfx = false)
        {
            if (enabled && !_hasLaserInstalled)
            {
                UpdatePeqIndicatorLeds(false);
                SetVisualsActive(false, false, false);
                return;
            }

            if (_laserEnabled == enabled && !playSfx)
            {
                return;
            }

            _laserEnabled = enabled;
            UpdatePeqIndicatorLeds(_hasLaserInstalled && _laserEnabled && _currentGameState == GameState.Playing);

            if (playSfx && _hasLaserInstalled)
            {
                PlayLaserToggleAudio(_laserEnabled);
            }
        }

        public void ResetForMatch()
        {
            _laserEnabled = startEnabled;
            _lastHitValid = false;
            _convergeBlend = 1f;
            SyncBoundWeaponIfChanged(force: true);
            UpdatePeqIndicatorLeds(_hasLaserInstalled && _laserEnabled);
        }

        /// <summary>
        /// Called by TacOpsWeaponController when equipping or swapping weapons to re-discover
        /// the weapon's rail laser emitter lens and status LED renderers.
        /// </summary>
        public void NotifyWeaponBound(GameObject weaponInstance, WeaponId weaponId)
        {
            _boundWeaponObject = weaponInstance;
            _boundWeaponId = weaponId;
            _emitterReference = null;
            _barrelAxisTransform = null;
            _emitterLocalOffset = Vector3.zero;
            _peqLedRenderers.Clear();

            if (weaponInstance == null)
            {
                return;
            }

            Transform root = weaponInstance.transform;
            Transform receiver = FindChildExact(root, "Receiver") ?? root;
            Transform muzzle = FindChildExact(root, "MuzzleSocket");

            // Physical barrel forward axis (MuzzleSocket when aligned with Receiver, else Receiver)
            _barrelAxisTransform = muzzle != null ? muzzle : receiver;

            // Collect laser indicator LED renderers for tactile emissive toggle feedback
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                string goName = r.gameObject.name;
                string matName = r.sharedMaterial != null ? r.sharedMaterial.name : string.Empty;
                if (ContainsIgnoreCase(goName, "PeqLed") || ContainsIgnoreCase(matName, "PeqLed"))
                {
                    _peqLedRenderers.Add(r);
                }
            }

            // 1. Prefer explicit front laser emitter socket if authored on a prefab
            Transform explicitEmitter = FindChildExact(root, "LaserEmitterSocket")
                ?? FindChildExact(root, "LaserEmitter")
                ?? FindChildExact(root, "PeqEmitter")
                ?? FindChildExact(root, "LamEmitter");

            if (explicitEmitter != null)
            {
                _emitterReference = explicitEmitter;
                _barrelAxisTransform = explicitEmitter;
                _emitterLocalOffset = Vector3.zero;
            }
            else if (weaponId == WeaponId.M4A1)
            {
                // Exact front machined-steel visible laser aperture on top-rail tactical laser module
                _emitterReference = receiver;
                _emitterLocalOffset = m4a1LaserApertureOffset;
            }
            else if (weaponId == WeaponId.MP7)
            {
                // Exact front lens of right-side LAM cylinder
                _emitterReference = receiver;
                _emitterLocalOffset = mp7EmitterLocalOffset;
            }
            else if (weaponId == WeaponId.M1911 || weaponId == WeaponId.HC50)
            {
                // Exact front tip of underbarrel rail laser (HC50 LaserEmitter = 0.000, -0.0125, 0.220)
                _emitterReference = receiver;
                _emitterLocalOffset = weaponId == WeaponId.HC50
                    ? new Vector3(0.000f, -0.0125f, 0.220f)
                    : m1911EmitterLocalOffset;
            }
            else if (weaponId == WeaponId.KR76)
            {
                _emitterReference = receiver;
                _emitterLocalOffset = new Vector3(0.032f, 0.014f, 0.308f);
            }
            else if (weaponId == WeaponId.MG55)
            {
                _emitterReference = receiver;
                _emitterLocalOffset = new Vector3(-0.040f, 0.014f, 0.348f);
            }
            else if (weaponId == WeaponId.SR7)
            {
                _emitterReference = receiver;
                _emitterLocalOffset = new Vector3(0.033f, 0.020f, 0.406f);
            }
            else
            {
                // Generic weapon fallback: discover rail laser box or PeqLed transform
                Transform peqNode = FindChildContaining(root, "PeqBox")
                    ?? FindChildContaining(root, "Lam")
                    ?? FindChildContaining(root, "Peq");

                if (peqNode != null)
                {
                    _emitterReference = peqNode;
                    // PeqLed sits on the rear operator-facing side of the chassis; offset forward to front lens
                    _emitterLocalOffset = ContainsIgnoreCase(peqNode.name, "Led")
                        ? new Vector3(0.020f, 0f, 0.090f)
                        : new Vector3(0f, 0f, 0.042f);
                }
                else
                {
                    _emitterReference = muzzle != null ? muzzle : receiver;
                    _emitterLocalOffset = muzzle != null
                        ? new Vector3(0.016f, 0.022f, -0.090f)
                        : new Vector3(-0.015f, 0.055f, 0.28f);
                }
            }

            UpdatePeqIndicatorLeds(_hasLaserInstalled && _laserEnabled && _currentGameState == GameState.Playing);
        }

        // ------------------------------------------------------------------
        // Dual-Layer 3-Camera Rendering Update (100% Physical Barrel-Aligned)
        // ------------------------------------------------------------------

        private void UpdateDualLayerLaserGeometry()
        {
            Transform mainCamTf = mainCamera.transform;
            Transform vmCamTf = viewmodelCamera.transform;

            // Ensure ViewmodelCamera never far-clips the straight laser beam before reaching distant targets
            float requiredVmFar = Mathf.Max(55f, maxStraightBeamLength + 6f);
            if (viewmodelCamera.farClipPlane < requiredVmFar)
            {
                viewmodelCamera.farClipPlane = requiredVmFar;
            }

            // 1. Physical Viewmodel Emitter Ray: 100% strictly along weapon barrel axis (MuzzleSocket / Receiver forward)
            Vector3 vmOrigin = _emitterReference.TransformPoint(_emitterLocalOffset);
            Vector3 rawVmDir = _barrelAxisTransform != null ? _barrelAxisTransform.forward : _emitterReference.forward;
            if (!IsFinite(vmOrigin) || !IsFinite(rawVmDir) || rawVmDir.sqrMagnitude < 1e-6f)
            {
                _lastHitValid = false;
                SetVisualsActive(false, false, false);
                return;
            }
            Vector3 vmDir = rawVmDir.normalized;

            // Behind-camera / near-clip guard (keeps steep TacSprint high-ready & canted reload beams artifact-free)
            Vector3 vmOriginLocal = vmCamTf.InverseTransformPoint(vmOrigin);
            Vector3 vmDirLocal = vmCamTf.InverseTransformDirection(vmDir);
            float vmNearSafe = Mathf.Max(0.02f, viewmodelCamera.nearClipPlane + 0.01f);

            Vector3 visualOrigin = vmOrigin;
            bool showEmitterFlare = true;
            if (vmOriginLocal.z < vmNearSafe)
            {
                if (vmDirLocal.z <= 0.01f)
                {
                    _lastHitValid = false;
                    SetVisualsActive(false, false, false);
                    return;
                }

                float startAdvance = (vmNearSafe - vmOriginLocal.z) / vmDirLocal.z;
                if (float.IsNaN(startAdvance) || float.IsInfinity(startAdvance) || startAdvance < 0f || startAdvance > maxStraightBeamLength)
                {
                    _lastHitValid = false;
                    SetVisualsActive(false, false, false);
                    return;
                }

                visualOrigin = vmOrigin + vmDir * startAdvance;
                showEmitterFlare = false;
            }

            // 2. Exact 3-Camera FOV-Matched World Ray (ViewmodelCamera FOV 60° <-> MainCamera FOV 78°)
            //    Project emitter origin & straight barrel vanishing point from ViewmodelCamera into MainCamera space
            //    so the World ray projects onto the EXACT same 2D screen line as the straight Viewmodel beam!
            Vector3 vpStart = viewmodelCamera.WorldToViewportPoint(visualOrigin);
            Vector3 vpVanish = viewmodelCamera.WorldToViewportPoint(visualOrigin + vmDir * 250f);

            const float maxViewportExtent = 12f;
            bool canFovMatch = vmDirLocal.z > 0.08f
                && IsFinite(vpStart) && IsFinite(vpVanish)
                && vpStart.z > 0.01f && vpVanish.z > 0.1f
                && Mathf.Abs(vpStart.x - 0.5f) < 4f && Mathf.Abs(vpStart.y - 0.5f) < 4f
                && Mathf.Abs(vpVanish.x - 0.5f) < maxViewportExtent && Mathf.Abs(vpVanish.y - 0.5f) < maxViewportExtent;

            Vector3 worldStart;
            Vector3 worldDir;
            if (canFovMatch)
            {
                Ray startRay = mainCamera.ViewportPointToRay(new Vector3(vpStart.x, vpStart.y, 0f));
                Ray vanishRay = mainCamera.ViewportPointToRay(new Vector3(vpVanish.x, vpVanish.y, 0f));
                if (IsFinite(startRay.origin) && IsFinite(startRay.direction)
                    && IsFinite(vanishRay.direction) && vanishRay.direction.sqrMagnitude > 1e-6f)
                {
                    worldStart = startRay.GetPoint(0.35f);
                    worldDir = vanishRay.direction.normalized;
                }
                else
                {
                    worldDir = vmDir;
                    worldStart = mainCamTf.position + worldDir * 0.35f;
                }
            }
            else
            {
                worldDir = vmDir;
                worldStart = mainCamTf.position + worldDir * 0.35f;
            }

            // 2b. Smooth crosshair zeroing for ready hipfire/ADS:
            //     - >= 2.5m: beam & dot converge dead-on the MainCamera center crosshair (matches bullet impact!).
            //     - 1.0m..2.5m: Hermite ramp preserves natural rail-offset parallax when close to a wall.
            //     - < 1.0m or Sprint/Slide/Vault/Reload/Inspect: pure physical barrel-axis projection.
            bool freeBarrel = IsFreeBarrelState();
            float targetStateWeight = freeBarrel ? 0f : 1f;
            float dt = Time.deltaTime > 0f ? Time.deltaTime : Time.unscaledDeltaTime;
            _convergeBlend = Mathf.MoveTowards(_convergeBlend, targetStateWeight, convergenceBlendSpeed * Mathf.Max(0f, dt));

            Vector3 finalWorldDir = worldDir;
            bool usedConvergedAim = false;
            float effectiveConverge = 0f;

            if (_convergeBlend > 0.001f)
            {
                bool centerHitValid = Physics.Raycast(
                    mainCamTf.position,
                    mainCamTf.forward,
                    out RaycastHit centerHit,
                    maxRaycastDistance,
                    TacOpsLayers.PlayerBulletHitMask,
                    QueryTriggerInteraction.Ignore);

                float centerDist = centerHitValid ? centerHit.distance : maxRaycastDistance;
                Vector3 centerPoint = centerHitValid
                    ? centerHit.point
                    : mainCamTf.position + mainCamTf.forward * maxRaycastDistance;

                float u = Mathf.Clamp01(Mathf.InverseLerp(nearParallaxStartDistance, nearParallaxFullConvergeDistance, centerDist));
                float distFactor = u * u * (3f - 2f * u); // Explicit Hermite smoothstep (Unity Mathf.SmoothStep has opposite arg order)
                effectiveConverge = _convergeBlend * distFactor;

                if (effectiveConverge > 0.001f)
                {
                    Vector3 toCenter = centerPoint - worldStart;
                    if (IsFinite(toCenter) && toCenter.sqrMagnitude > 0.01f)
                    {
                        Vector3 toCenterDir = toCenter.normalized;
                        float angleDeg = Vector3.Angle(worldDir, toCenterDir);
                        float maxAngle = Mathf.Max(0.5f, maxConvergenceAngleDeg);
                        Vector3 clampedDir = angleDeg > maxAngle
                            ? Vector3.RotateTowards(worldDir, toCenterDir, maxAngle * Mathf.Deg2Rad, 0f).normalized
                            : toCenterDir;
                        finalWorldDir = Vector3.Slerp(worldDir, clampedDir, effectiveConverge).normalized;
                        usedConvergedAim = true;
                    }
                }
            }

            bool hitSurface = Physics.Raycast(
                worldStart,
                finalWorldDir,
                out RaycastHit hit,
                maxRaycastDistance + 0.5f,
                TacOpsLayers.PlayerBulletHitMask,
                QueryTriggerInteraction.Ignore);

            if (hitSurface && (!IsFinite(hit.point) || hit.distance > maxRaycastDistance))
            {
                hitSurface = false;
            }

            Vector3 worldTargetPoint = hitSurface ? hit.point : worldStart + finalWorldDir * maxRaycastDistance;
            float hitDist = hitSurface ? hit.distance : maxRaycastDistance;

            _lastHitValid = hitSurface;
            _lastHitPoint = worldTargetPoint;
            _lastHitDistance = hitDist;
            _lastBeamOrigin = visualOrigin;
            _lastWorldRayDirection = finalWorldDir;

            // 3. Layer 7 Viewmodel Straight Beam — razor-straight line from diode flare terminating pixel-exact on World dot!
            float minLen = Mathf.Max(0.10f, minStraightBeamLength);
            float maxLen = Mathf.Clamp(maxStraightBeamLength, minLen + 0.5f, Mathf.Max(minLen + 1f, viewmodelCamera.farClipPlane - 2.0f));
            float beamLength = maxLen;
            Vector3 beamEndPos;
            Vector3 beamDrawDir = vmDir;

            bool solvedConvergedEnd = false;
            if (usedConvergedAim)
            {
                Vector3 vpTarget = mainCamera.WorldToViewportPoint(worldTargetPoint);
                if (IsFinite(vpTarget) && vpTarget.z > 0.05f
                    && Mathf.Abs(vpTarget.x - 0.5f) < maxViewportExtent
                    && Mathf.Abs(vpTarget.y - 0.5f) < maxViewportExtent)
                {
                    Ray vmTargetRay = viewmodelCamera.ViewportPointToRay(new Vector3(vpTarget.x, vpTarget.y, 0f));
                    if (IsFinite(vmTargetRay.origin) && IsFinite(vmTargetRay.direction) && vmTargetRay.direction.sqrMagnitude > 1e-6f)
                    {
                        float targetDepth = Mathf.Clamp(hitDist, minLen, maxLen);
                        Vector3 candidateEnd = vmTargetRay.GetPoint(targetDepth);
                        Vector3 delta = candidateEnd - visualOrigin;
                        if (IsFinite(candidateEnd) && delta.sqrMagnitude > 0.0025f)
                        {
                            beamEndPos = candidateEnd;
                            beamLength = delta.magnitude;
                            beamDrawDir = delta / beamLength;
                            solvedConvergedEnd = true;
                        }
                        else
                        {
                            beamEndPos = visualOrigin + vmDir * minLen;
                        }
                    }
                    else
                    {
                        beamEndPos = visualOrigin + vmDir * maxLen;
                    }
                }
                else
                {
                    beamEndPos = visualOrigin + vmDir * maxLen;
                }
            }
            else
            {
                beamEndPos = visualOrigin + vmDir * maxLen;
            }

            if (!solvedConvergedEnd)
            {
                if (hitSurface)
                {
                    Vector3 vpHit = mainCamera.WorldToViewportPoint(hit.point);
                    bool hitInFront = IsFinite(vpHit) && vpHit.z > 0.05f
                        && Mathf.Abs(vpHit.x - 0.5f) < maxViewportExtent
                        && Mathf.Abs(vpHit.y - 0.5f) < maxViewportExtent;
                    if (hitInFront && TrySolveStraightRayViewportDepth(visualOrigin, vmDir, vpHit, out float solvedT))
                    {
                        beamLength = Mathf.Clamp(solvedT, minLen, maxLen);
                    }
                    else
                    {
                        beamLength = Mathf.Clamp(hitDist + 0.35f, minLen, maxLen);
                    }
                }

                // Prevent far tip from ever crossing behind ViewmodelCamera near plane if barrel angles back toward camera
                if (vmDirLocal.z < -1e-4f)
                {
                    Vector3 visualOriginLocal = vmCamTf.InverseTransformPoint(visualOrigin);
                    float maxSafeT = (vmNearSafe + 0.01f - visualOriginLocal.z) / vmDirLocal.z;
                    if (float.IsNaN(maxSafeT) || float.IsInfinity(maxSafeT) || maxSafeT <= 0.02f)
                    {
                        _lastHitValid = false;
                        SetVisualsActive(false, false, false);
                        return;
                    }
                    beamLength = Mathf.Min(beamLength, maxSafeT);
                }

                beamEndPos = visualOrigin + vmDir * beamLength;
                beamDrawDir = vmDir;
            }

            if (!IsFinite(beamEndPos))
            {
                _lastHitValid = false;
                SetVisualsActive(false, false, false);
                return;
            }
            _lastBeamDirection = beamDrawDir;
            _lastBeamEndPoint = beamEndPos;

            // Steady optical output (v14.3 non-flickering baseline; subtle 1.18x crispness lift during canted Tac-Stance)
            const float shimmer = 1.0f;
            float tacBlend = weaponRig != null ? Mathf.Clamp01(weaponRig.TacStanceBlend) : 0f;
            float tacBoost = Mathf.Lerp(1.0f, 1.18f, tacBlend);
            if (Mathf.Abs(tacBoost - _lastAppliedTacBoost) > 0.005f)
            {
                ApplyLaserMaterialIntensities(tacBoost, tacBlend);
            }

            if (_vmBeamLine != null)
            {
                // Maintain razor-sharp continuous sub-pixel width out to 45m without breaking up into dotted aliasing
                float farT = Mathf.InverseLerp(6f, 45f, beamLength);
                _vmBeamLine.startWidth = beamStartWidth;
                _vmBeamLine.endWidth = Mathf.Lerp(beamEndWidth, beamFarEndWidth, farT);

                _vmBeamLine.SetPosition(0, visualOrigin);
                _vmBeamLine.SetPosition(1, Vector3.Lerp(visualOrigin, beamEndPos, 0.08f));
                _vmBeamLine.SetPosition(2, Vector3.Lerp(visualOrigin, beamEndPos, 0.52f));
                _vmBeamLine.SetPosition(3, beamEndPos);

                UpdateBeamGradient(hitSurface, shimmer, tacBlend);
            }

            if (_vmEmitterFlareGo != null && showEmitterFlare)
            {
                _vmEmitterFlareGo.transform.position = vmOrigin + beamDrawDir * 0.002f;
                _vmEmitterFlareGo.transform.rotation = vmCamTf.rotation;
                float flareScale = 0.0110f * shimmer;
                _vmEmitterFlareGo.transform.localScale = new Vector3(flareScale, flareScale, 1f);
            }

            // 4. Layer 0 World Laser Impact Dot + Surface Bounce Point Light (dead-on the straight beam tip!)
            if (hitSurface && _worldDotRoot != null)
            {
                Vector3 safeNormal = (IsFinite(hit.normal) && hit.normal.sqrMagnitude > 0.001f) ? hit.normal.normalized : -finalWorldDir;
                Vector3 toCameraRaw = mainCamTf.position - hit.point;
                Vector3 toCamera = toCameraRaw.sqrMagnitude > 1e-6f ? toCameraRaw.normalized : -finalWorldDir;

                // Exact 8mm surface normal lift + 4mm camera-ray lift eliminates Z-fighting with zero viewport shift
                Vector3 dotWorldPos = hit.point + safeNormal * 0.008f + toCamera * 0.004f;
                _worldDotRoot.transform.position = dotWorldPos;

                float distT = Mathf.InverseLerp(2.2f, 52f, hit.distance);
                float coreSize = Mathf.Lerp(dotMinSizeMeters, dotMaxSizeMeters, distT) * shimmer;
                float haloSize = coreSize * 2.45f;

                if (_dotCoreTransform != null)
                {
                    _dotCoreTransform.rotation = mainCamTf.rotation;
                    _dotCoreTransform.localScale = new Vector3(coreSize, coreSize, 1f);
                }

                if (_dotHaloTransform != null)
                {
                    _dotHaloTransform.position = dotWorldPos + toCamera * 0.002f;
                    _dotHaloTransform.rotation = mainCamTf.rotation;
                    _dotHaloTransform.localScale = new Vector3(haloSize, haloSize, 1f);
                }

                if (_surfaceGlowLight != null)
                {
                    _surfaceGlowLight.transform.position = hit.point + safeNormal * 0.055f;
                    _surfaceGlowLight.range = surfaceLightRange;
                    _surfaceGlowLight.intensity = surfaceLightIntensity * shimmer * Mathf.Lerp(1.0f, 1.12f, tacBlend);
                    _surfaceGlowLight.enabled = true;
                }

                SetVisualsActive(showBeam: true, showWorldDot: true, showEmitterFlare: showEmitterFlare);
            }
            else
            {
                if (_surfaceGlowLight != null)
                {
                    _surfaceGlowLight.enabled = false;
                }
                SetVisualsActive(showBeam: true, showWorldDot: false, showEmitterFlare: showEmitterFlare);
            }
        }

        /// <summary>
        /// Solves the exact 1D distance t along the straight Viewmodel ray (vmOrigin + t * vmDir)
        /// whose ViewmodelCamera viewport projection matches the MainCamera viewport point vpHit.
        /// Keeps the Viewmodel beam 100% geometrically straight while terminating pixel-exact at the World dot.
        /// </summary>
        private bool TrySolveStraightRayViewportDepth(
            Vector3 vmOrigin,
            Vector3 vmDir,
            Vector3 vpHit,
            out float solvedT)
        {
            solvedT = 0f;
            Transform vmCamTf = viewmodelCamera.transform;

            Vector3 o = vmCamTf.InverseTransformPoint(vmOrigin);
            Vector3 d = vmCamTf.InverseTransformDirection(vmDir);

            Ray vmHitRay = viewmodelCamera.ViewportPointToRay(new Vector3(vpHit.x, vpHit.y, 0f));
            if (!IsFinite(vmHitRay.direction))
            {
                return false;
            }

            Vector3 q = vmCamTf.InverseTransformDirection(vmHitRay.direction);
            if (!IsFinite(q) || q.z <= 0.001f)
            {
                return false;
            }

            float qx = q.x / q.z;
            float qy = q.y / q.z;

            // (o.x + t*d.x) / (o.z + t*d.z) = qx  =>  t * (d.x - qx*d.z) = qx*o.z - o.x
            // (o.y + t*d.y) / (o.z + t*d.z) = qy  =>  t * (d.y - qy*d.z) = qy*o.z - o.y
            float ax = d.x - qx * d.z;
            float bx = qx * o.z - o.x;
            float ay = d.y - qy * d.z;
            float by = qy * o.z - o.y;

            float denom = ax * ax + ay * ay;
            if (denom < 1e-8f)
            {
                return false;
            }

            float t = (ax * bx + ay * by) / denom;
            if (float.IsNaN(t) || float.IsInfinity(t) || t <= 0f)
            {
                return false;
            }

            if (o.z + t * d.z <= viewmodelCamera.nearClipPlane + 0.02f)
            {
                return false;
            }

            solvedT = t;
            return true;
        }

        private static bool IsFinite(Vector3 v)
        {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x)
                && !float.IsNaN(v.y) && !float.IsInfinity(v.y)
                && !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }

        private void SetVisualsActive(bool showBeam, bool showWorldDot, bool showEmitterFlare = true)
        {
            if (_vmBeamGo != null && _vmBeamGo.activeSelf != showBeam)
            {
                _vmBeamGo.SetActive(showBeam);
            }

            bool flareActive = showBeam && showEmitterFlare;
            if (_vmEmitterFlareGo != null && _vmEmitterFlareGo.activeSelf != flareActive)
            {
                _vmEmitterFlareGo.SetActive(flareActive);
            }

            if (_worldDotRoot != null && _worldDotRoot.activeSelf != showWorldDot)
            {
                _worldDotRoot.SetActive(showWorldDot);
            }

            if (!showWorldDot && _surfaceGlowLight != null && _surfaceGlowLight.enabled)
            {
                _surfaceGlowLight.enabled = false;
            }
        }

        private bool IsFreeBarrelState()
        {
            if (weaponRig != null && (weaponRig.IsReloading || weaponRig.IsInspecting))
            {
                return true;
            }

            if (weaponController != null && (weaponController.IsReloading || weaponController.IsSwapping || weaponController.IsMeleeActive || weaponController.IsGrenadeActive))
            {
                return true;
            }

            if (playerMotor != null && (playerMotor.IsSprinting || playerMotor.IsTacticalSprinting || playerMotor.IsSliding || playerMotor.IsVaulting))
            {
                return true;
            }

            return false;
        }

        private bool ComputeIsSuppressed()
        {
            if (_currentGameState != GameState.Playing)
            {
                return true;
            }

            if (playerMotor != null && !playerMotor.IsAlive)
            {
                return true;
            }

            // Tactical rail laser behavior: keep laser module continuously active during Walk, Crouch,
            // Sprint, Tactical Sprint, Slide, Hipfire, ADS, AND Reload (naturally tracking the barrel axis).
            // Suppress only during Melee bash, Grenade cook/throw, weapon swap holster, or hidden viewmodel.
            if (weaponController != null)
            {
                if (weaponController.IsSwapping
                    || weaponController.IsMeleeActive
                    || weaponController.IsGrenadeActive
                    || weaponController.IsScopeOverlayActive)
                {
                    return true;
                }
            }

            if (weaponRig != null && (!weaponRig.IsViewmodelVisible || weaponRig.IsScopeOverlayHidden))
            {
                return true;
            }

            // Suppress tactical laser cleanly whenever SR-7 is aiming through its PiP optical scope
            // so no red beam or dot cuts across the magnified circular lens (stays ON in canted Tac-Stance!).
            if (weaponController != null
                && weaponController.ActiveWeaponData != null
                && (weaponController.ActiveWeaponData.OpticType == OpticType.MagnifiedScope
                    || weaponController.ActiveWeaponData.WeaponId == WeaponId.SR7)
                && weaponRig != null
                && weaponRig.AdsRawProgress > 0.25f
                && weaponRig.TacStanceBlend < 0.05f)
            {
                return true;
            }

            return false;
        }

        // ------------------------------------------------------------------
        // Color, Laser LED, & Audio Helpers
        // ------------------------------------------------------------------

        private static Color ResolveLaserColor(ReticleColorOption option)
        {
            return option == ReticleColorOption.Green
                ? TacOpsPalette.LaserBeamGreen
                : TacOpsPalette.LaserBeamCrimson;
        }

        private void ApplyLaserColor(Color baseColor)
        {
            _activeBaseColor = baseColor;
            float tacBlend = weaponRig != null ? Mathf.Clamp01(weaponRig.TacStanceBlend) : 0f;
            float tacBoost = Mathf.Lerp(1.0f, 1.18f, tacBlend);
            ApplyLaserMaterialIntensities(tacBoost, tacBlend);

            if (_surfaceGlowLight != null)
            {
                _surfaceGlowLight.color = baseColor;
            }

            UpdatePeqIndicatorLeds(_hasLaserInstalled && _laserEnabled && _currentGameState == GameState.Playing);
        }

        private void ApplyLaserMaterialIntensities(float tacBoost, float tacBlend)
        {
            _lastAppliedTacBoost = tacBoost;

            Color beamHdr = _activeBaseColor * (beamHdrIntensity * tacBoost);
            beamHdr.a = 1f;

            Color coreHdr = _activeBaseColor * (dotCoreHdrIntensity * tacBoost);
            coreHdr.a = 1f;

            Color haloHdr = _activeBaseColor * (dotHaloHdrIntensity * Mathf.Lerp(1.0f, 1.08f, tacBlend));
            haloHdr.a = 0.65f;

            Color flareHdr = _activeBaseColor * (beamHdrIntensity * 1.15f * tacBoost);
            flareHdr.a = 0.92f;

            if (_beamMat != null)
            {
                _beamMat.SetColor(BaseColorId, beamHdr);
                _beamMat.SetColor(ColorId, beamHdr);
            }

            if (_dotCoreMat != null)
            {
                _dotCoreMat.SetColor(BaseColorId, coreHdr);
                _dotCoreMat.SetColor(ColorId, coreHdr);
            }

            if (_dotHaloMat != null)
            {
                _dotHaloMat.SetColor(BaseColorId, haloHdr);
                _dotHaloMat.SetColor(ColorId, haloHdr);
            }

            if (_emitterFlareMat != null)
            {
                _emitterFlareMat.SetColor(BaseColorId, flareHdr);
                _emitterFlareMat.SetColor(ColorId, flareHdr);
            }
        }

        private void UpdateBeamGradient(bool hitSurface, float shimmer, float tacBlend = 0f)
        {
            if (_vmBeamLine == null) return;

            float tipAlpha = hitSurface ? Mathf.Lerp(0.58f, 0.68f, tacBlend) : 0.0f;
            float midAlpha = Mathf.Lerp(0.68f, 0.78f, tacBlend);
            float nearAlpha = Mathf.Lerp(0.86f, 0.93f, tacBlend);
            _beamColorKeys[0] = new GradientColorKey(new Color(1.0f, 0.96f, 0.96f), 0.00f);
            _beamColorKeys[1] = new GradientColorKey(Color.white, 0.14f);
            _beamColorKeys[2] = new GradientColorKey(Color.white, 1.00f);

            _beamAlphaKeys[0] = new GradientAlphaKey(Mathf.Clamp01(0.96f * shimmer), 0.00f);
            _beamAlphaKeys[1] = new GradientAlphaKey(Mathf.Clamp01(nearAlpha * shimmer), 0.10f);
            _beamAlphaKeys[2] = new GradientAlphaKey(Mathf.Clamp01(midAlpha * shimmer), 0.55f);
            _beamAlphaKeys[3] = new GradientAlphaKey(Mathf.Clamp01(tipAlpha * shimmer), 1.00f);

            _beamGradient.SetKeys(_beamColorKeys, _beamAlphaKeys);
            _vmBeamLine.colorGradient = _beamGradient;
        }

        private void UpdatePeqIndicatorLeds(bool lit)
        {
            if (_peqLedRenderers.Count == 0) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            Color baseCol = lit ? _activeBaseColor : new Color(0.14f, 0.16f, 0.19f, 1f);
            Color emitCol = lit ? _activeBaseColor * peqLedOnHdrIntensity : Color.black;

            for (int i = 0; i < _peqLedRenderers.Count; i++)
            {
                Renderer r = _peqLedRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, baseCol);
                _mpb.SetColor(ColorId, baseCol);
                _mpb.SetColor(EmissionColorId, emitCol);
                r.SetPropertyBlock(_mpb);
            }
        }

        private void PlayLaserToggleAudio(bool turnedOn)
        {
            ITacOpsAudio audio = TacOpsServices.Audio;
            if (audio == null) return;

            float pitch = turnedOn ? 1.04f : 0.94f;
            bool hasDedicatedClip = false;

            if (audio is TacOpsAudioManager mgr && mgr.Library != null)
            {
                if (mgr.Library.TryGetEvent(SoundEventId.LaserToggle, out SoundEventEntry entry)
                    && entry != null
                    && entry.Clips != null
                    && entry.Clips.Length > 0
                    && entry.Clips[0] != null)
                {
                    hasDedicatedClip = true;
                }
            }
            else
            {
                // Non-TacOpsAudioManager custom implementation: assume LaserToggle is handled directly
                hasDedicatedClip = true;
            }

            if (hasDedicatedClip)
            {
                audio.PlayOneShot(SoundEventId.LaserToggle, transform.position, 0.85f, pitch);
            }
            else
            {
                // Graceful fallback to crisp high-pitched AdsToggle click when LaserToggle asset isn't baked yet
                audio.PlayOneShot(SoundEventId.AdsToggle, transform.position, 0.55f, turnedOn ? 1.28f : 1.10f);
            }
        }

        // ------------------------------------------------------------------
        // Procedural Visual Setup (URP Particles/Unlit Additive, Zero Sprites/Default)
        // ------------------------------------------------------------------

        private void BuildRuntimeVisuals()
        {
            if (_visualsBuilt) return;

            Shader additiveShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit");

            _beamTex = GenerateLaserBeamTexture(64, 64);
            _dotRingTex = GenerateLaserDotMultiRingTexture(128);
            _haloTex = GenerateLaserHaloTexture(128);
            _quadMesh = CreateQuadMesh();

            _ownedAssets.Add(_beamTex);
            _ownedAssets.Add(_dotRingTex);
            _ownedAssets.Add(_haloTex);
            _ownedAssets.Add(_quadMesh);

            _beamMat = CreateAdditiveLaserMaterial("Mat_TacOps_LaserBeam", additiveShader, _beamTex, TacOpsPalette.LaserBeamCrimson * beamHdrIntensity);
            _dotCoreMat = CreateAdditiveLaserMaterial("Mat_TacOps_LaserDotCore", additiveShader, _dotRingTex, TacOpsPalette.LaserBeamCrimson * dotCoreHdrIntensity);
            _dotHaloMat = CreateAdditiveLaserMaterial("Mat_TacOps_LaserDotHalo", additiveShader, _haloTex, TacOpsPalette.LaserBeamCrimson * dotHaloHdrIntensity);
            _emitterFlareMat = CreateAdditiveLaserMaterial("Mat_TacOps_LaserEmitterFlare", additiveShader, _dotRingTex, TacOpsPalette.LaserBeamCrimson * beamHdrIntensity);

            // 1. Layer 7 Viewmodel Beam
            _vmBeamGo = new GameObject("TacOps_Laser_ViewmodelBeam");
            _vmBeamGo.layer = TacOpsLayers.Viewmodel;
            _vmBeamGo.transform.SetParent(transform, false);

            _vmBeamLine = _vmBeamGo.AddComponent<LineRenderer>();
            _vmBeamLine.useWorldSpace = true;
            _vmBeamLine.positionCount = 4;
            _vmBeamLine.alignment = LineAlignment.View;
            _vmBeamLine.textureMode = LineTextureMode.Stretch;
            _vmBeamLine.numCapVertices = 2;
            _vmBeamLine.numCornerVertices = 0;
            _vmBeamLine.shadowCastingMode = ShadowCastingMode.Off;
            _vmBeamLine.receiveShadows = false;
            _vmBeamLine.sharedMaterial = _beamMat;
            _vmBeamLine.widthCurve = new AnimationCurve(
                new Keyframe(0.0f, beamStartWidth),
                new Keyframe(1.0f, beamEndWidth));
            _vmBeamLine.widthMultiplier = 1f;
            UpdateBeamGradient(true, 1f);

            // 2. Layer 7 Emitter Aperture Lens Glint
            _vmEmitterFlareGo = new GameObject("TacOps_Laser_EmitterFlare");
            _vmEmitterFlareGo.layer = TacOpsLayers.Viewmodel;
            _vmEmitterFlareGo.transform.SetParent(transform, false);
            _vmEmitterFlareGo.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
            _vmEmitterFlareRenderer = _vmEmitterFlareGo.AddComponent<MeshRenderer>();
            _vmEmitterFlareRenderer.sharedMaterial = _emitterFlareMat;
            _vmEmitterFlareRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _vmEmitterFlareRenderer.receiveShadows = false;

            // 3. Layer 0 World Target Impact Dot (Core Multi-Ring + Soft Halo + 0.8m Glow Light)
            _worldDotRoot = new GameObject("TacOps_Laser_WorldDot");
            _worldDotRoot.layer = TacOpsLayers.Default;
            _worldDotRoot.transform.SetParent(transform, false);

            GameObject coreGo = new GameObject("DotCore");
            coreGo.layer = TacOpsLayers.Default;
            coreGo.transform.SetParent(_worldDotRoot.transform, false);
            coreGo.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
            _dotCoreRenderer = coreGo.AddComponent<MeshRenderer>();
            _dotCoreRenderer.sharedMaterial = _dotCoreMat;
            _dotCoreRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _dotCoreRenderer.receiveShadows = false;
            _dotCoreTransform = coreGo.transform;

            GameObject haloGo = new GameObject("DotHalo");
            haloGo.layer = TacOpsLayers.Default;
            haloGo.transform.SetParent(_worldDotRoot.transform, false);
            haloGo.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
            _dotHaloRenderer = haloGo.AddComponent<MeshRenderer>();
            _dotHaloRenderer.sharedMaterial = _dotHaloMat;
            _dotHaloRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _dotHaloRenderer.receiveShadows = false;
            _dotHaloTransform = haloGo.transform;

            GameObject lightGo = new GameObject("DotSurfaceLight");
            lightGo.layer = TacOpsLayers.Default;
            lightGo.transform.SetParent(_worldDotRoot.transform, false);
            _surfaceGlowLight = lightGo.AddComponent<Light>();
            _surfaceGlowLight.type = LightType.Point;
            _surfaceGlowLight.shadows = LightShadows.None;
            _surfaceGlowLight.color = TacOpsPalette.LaserBeamCrimson;
            _surfaceGlowLight.range = surfaceLightRange;
            _surfaceGlowLight.intensity = surfaceLightIntensity;
            _surfaceGlowLight.enabled = false;

            SetVisualsActive(false, false);
            _visualsBuilt = true;
        }

        private Material CreateAdditiveLaserMaterial(string matName, Shader shader, Texture2D tex, Color hdrTint)
        {
            Material mat = new Material(shader) { name = matName };
            mat.SetTexture(BaseMapId, tex);
            mat.mainTexture = tex;
            mat.SetColor(BaseColorId, hdrTint);
            mat.SetColor(ColorId, hdrTint);

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f); // Additive
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent + 12;

            _ownedAssets.Add(mat);
            return mat;
        }

        private static Mesh CreateQuadMesh()
        {
            Mesh mesh = new Mesh { name = "TacOps_Laser_Quad" };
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

        private static Texture2D GenerateLaserBeamTexture(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Tex_TacOps_LaserBeam",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                // Cross-section across line width (v = -1..+1): sharp hot laser core + tight atmospheric halo
                float dy = Mathf.Abs((y / (height - 1f)) * 2f - 1f);
                float core = Mathf.Exp(-dy * dy * 18.0f);
                float sheath = Mathf.Exp(-dy * dy * 3.8f) * 0.52f;
                float edgeMask = 1f - Mathf.SmoothStep(0.84f, 1.0f, dy);
                float alpha = Mathf.Clamp01((core + sheath) * edgeMask);
                float lum = Mathf.Clamp01(0.65f + core * 0.35f);

                for (int x = 0; x < width; x++)
                {
                    pixels[y * width + x] = new Color(lum, lum, lum, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateLaserDotMultiRingTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_TacOps_LaserDotMultiRing",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);

                    // Razor-sharp pinpoint laser center + crisp optical diffraction ring + smooth outer bloom
                    float hotCore = Mathf.Exp(-r * r * 36.0f);
                    float diffractionRing = Mathf.Exp(-Mathf.Pow((r - 0.34f) / 0.085f, 2f)) * 0.42f;
                    float outerGlow = Mathf.Pow(Mathf.Clamp01(1f - r), 2.4f) * 0.55f;
                    float alpha = Mathf.Clamp01(hotCore + diffractionRing + outerGlow);
                    float lum = Mathf.Clamp01(0.70f + hotCore * 0.30f);

                    pixels[y * size + x] = new Color(lum, lum, lum, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateLaserHaloTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_TacOps_LaserHalo",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (size - 1f)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.75f);
                    pixels[y * size + x] = new Color(0.92f, 0.92f, 0.92f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        // ------------------------------------------------------------------
        // Discovery & Event Sync Helpers
        // ------------------------------------------------------------------

        private void EnsureReferences()
        {
            if (playerInput == null) playerInput = GetComponent<TacOpsPlayerInput>() ?? GetComponentInParent<TacOpsPlayerInput>();
            if (playerMotor == null) playerMotor = GetComponent<TacOpsPlayerMotor>() ?? GetComponentInParent<TacOpsPlayerMotor>();
            if (weaponController == null) weaponController = GetComponent<TacOpsWeaponController>() ?? GetComponentInParent<TacOpsWeaponController>();
            if (weaponRig == null) weaponRig = GetComponentInChildren<ProceduralWeaponRig>(true);

            if (mainCamera == null || viewmodelCamera == null)
            {
                TacOpsCameraRig camRig = GetComponent<TacOpsCameraRig>() ?? GetComponentInParent<TacOpsCameraRig>();
                if (camRig != null)
                {
                    if (mainCamera == null) mainCamera = camRig.MainCamera;
                    if (viewmodelCamera == null) viewmodelCamera = camRig.ViewmodelCamera;
                }
            }

            if (viewmodelCamera != null && viewmodelCamera.farClipPlane < 55f)
            {
                viewmodelCamera.farClipPlane = 60f;
            }
        }

        private void SyncBoundWeaponIfChanged(bool force)
        {
            if (weaponRig == null) return;

            GameObject currentObj = weaponRig.ActiveWeaponObject;
            WeaponId currentId = weaponController != null ? weaponController.ActiveWeaponId : WeaponId.None;
            if (currentId == WeaponId.None && weaponRig.ActiveWeaponData != null)
            {
                currentId = weaponRig.ActiveWeaponData.WeaponId;
            }

            if (force || currentObj != _boundWeaponObject || currentId != _boundWeaponId)
            {
                NotifyWeaponBound(currentObj, currentId);
            }
        }

        private void HandleSettingsChanged(UserSettingsData settings)
        {
            _currentReticleColor = settings.ReticleColor;
            ApplyLaserColor(ResolveLaserColor(_currentReticleColor));
        }

        private void HandleLoadoutChanged(LoadoutSelection loadout)
        {
            _currentReticleColor = loadout.ReticleColor;
            ApplyLaserColor(ResolveLaserColor(_currentReticleColor));
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next == GameState.Playing &&
                (previous == GameState.Title || previous == GameState.Loadout || previous == GameState.Victory || previous == GameState.Defeat))
            {
                ResetForMatch();
            }
        }

        private static Transform FindChildExact(Transform parent, string targetName)
        {
            if (parent == null || string.IsNullOrEmpty(targetName)) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (string.Equals(child.name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }
                Transform nested = FindChildExact(child, targetName);
                if (nested != null) return nested;
            }
            return null;
        }

        private static Transform FindChildContaining(Transform parent, string substring)
        {
            if (parent == null || string.IsNullOrEmpty(substring)) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (ContainsIgnoreCase(child.name, substring))
                {
                    return child;
                }
                Transform nested = FindChildContaining(child, substring);
                if (nested != null) return nested;
            }
            return null;
        }

        private static bool ContainsIgnoreCase(string source, string value)
        {
            return !string.IsNullOrEmpty(source)
                && !string.IsNullOrEmpty(value)
                && source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}

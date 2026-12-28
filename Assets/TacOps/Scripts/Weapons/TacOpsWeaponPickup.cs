using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using TacOps.Contracts;

namespace TacOps.Weapons
{
    /// <summary>
    /// Physical 3D dropped weapon pickup carrying live instance state (WeaponId, AmmoInMag,
    /// ReserveAmmo, HasLaserInstalled, IsSemiAuto). Reuses real weapon Receiver geometry
    /// cloned from serialized WeaponDataSO.ViewmodelPrefab / viewmodel templates with FPS arm
    /// meshes and spare reload parts stripped (zero Resources.Load, ShadowCastingMode.Off).
    /// Auto-settles to kinematic sleep, displays a subtle horizontal floor accent ring + optional
    /// laser-installed indicator pip, and enforces a global FIFO cap of 18 pickups + 45s lifetime.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsWeaponPickup : MonoBehaviour
    {
        public const int MaxActivePickups = 18;
        public const float AutoDespawnSeconds = 45f;
        public const float DefaultPickupRange = 2.8f;

        private const float MinFlightBeforeSettleSeconds = 0.25f;
        private const float RestConfirmSeconds = 0.14f;
        private const float MaxDynamicSeconds = 3.0f;
        private const float RestLinearSpeedSq = 0.018f;
        private const float RestAngularSpeedSq = 0.06f;
        private const float KillFloorY = -30f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly List<TacOpsWeaponPickup> s_ActivePickups = new List<TacOpsWeaponPickup>(MaxActivePickups + 2);
        private static readonly Dictionary<WeaponId, GameObject> s_PrefabTemplates = new Dictionary<WeaponId, GameObject>(8);
        private static readonly Dictionary<WeaponId, GameObject> s_InstanceFallbackTemplates = new Dictionary<WeaponId, GameObject>(8);
        private static readonly Dictionary<WeaponId, WeaponDataSO> s_WeaponDataTemplates = new Dictionary<WeaponId, WeaponDataSO>(8);

        private static bool s_SceneHookRegistered;
        private static Texture2D s_FloorRingTexture;
        private static Texture2D s_LaserPipTexture;
        private static Mesh s_HorizontalQuadMesh;
        private static Material s_AccentMaterial;
        private static PhysicsMaterial s_WeaponPhysMat;

        private WeaponId _weaponId = WeaponId.None;
        private int _ammoInMag;
        private int _reserveAmmo;
        private bool _hasLaserInstalled;
        private bool _isSemiAuto;
        private float _spawnTime;
        private float _ageSeconds;
        private float _restTimer;
        private bool _isSettled;
        private bool _isConsumed;
        private bool _isHovered;
        private bool _playedBounceSfx;
        private float _nextClink;

        private Rigidbody _rb;
        private BoxCollider _boxCollider;
        private Transform _visualRoot;
        private Renderer _peqLedRenderer;
        private Transform _accentRoot;
        private MeshRenderer _ringRenderer;
        private MeshRenderer _laserPipRenderer;
        private MaterialPropertyBlock _ringMpb;
        private MaterialPropertyBlock _pipMpb;
        private MaterialPropertyBlock _ledMpb;
        private float _floorRingRadius = 0.30f;
        private float _pickupRadius = 0.34f;
        private CharacterController _ignoredPlayerCc;

        public WeaponId WeaponId => _weaponId;
        public int AmmoInMag => _ammoInMag;
        public int ReserveAmmo => _reserveAmmo;
        public bool HasLaserInstalled => _hasLaserInstalled;
        public bool IsSemiAuto => _isSemiAuto;
        public FireMode FireMode => _isSemiAuto ? FireMode.Semi : FireMode.Auto;
        public float SpawnTime => _spawnTime;
        public bool IsSettled => _isSettled;
        public bool IsConsumed => _isConsumed;

        public bool IsHovered
        {
            get => _isHovered;
            set => _isHovered = value;
        }

        public static IReadOnlyList<TacOpsWeaponPickup> ActivePickups => s_ActivePickups;
        public static int ActivePickupCount => s_ActivePickups.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_ActivePickups.Clear();
            s_PrefabTemplates.Clear();
            s_InstanceFallbackTemplates.Clear();
            s_WeaponDataTemplates.Clear();
            if (s_SceneHookRegistered)
            {
                SceneManager.sceneUnloaded -= HandleSceneUnloaded;
                s_SceneHookRegistered = false;
            }
            s_FloorRingTexture = null;
            s_LaserPipTexture = null;
            s_HorizontalQuadMesh = null;
            s_AccentMaterial = null;
            s_WeaponPhysMat = null;
        }

        private static void EnsureSceneHook()
        {
            if (!s_SceneHookRegistered)
            {
                SceneManager.sceneUnloaded += HandleSceneUnloaded;
                s_SceneHookRegistered = true;
            }
        }

        private static void HandleSceneUnloaded(Scene unloadedScene)
        {
            ClearAllPickups(destroyGameObjects: false);
            s_InstanceFallbackTemplates.Clear();
        }

        /// <summary>
        /// Registers a serialized weapon prefab and/or runtime viewmodel fallback for pickup visual cloning.
        /// Called by TacOpsWeaponController (zero Resources.Load, prevents standalone build mesh stripping).
        /// </summary>
        public static void RegisterTemplate(
            WeaponId weaponId,
            GameObject prefabTemplate,
            GameObject instanceFallback = null,
            WeaponDataSO weaponData = null)
        {
            if (!LoadoutSlotRules.IsFirearm(weaponId))
            {
                return;
            }

            if (prefabTemplate != null)
            {
                s_PrefabTemplates[weaponId] = prefabTemplate;
            }

            if (instanceFallback != null)
            {
                s_InstanceFallbackTemplates[weaponId] = instanceFallback;
            }

            if (weaponData != null)
            {
                s_WeaponDataTemplates[weaponId] = weaponData;
            }
        }

        /// <summary>
        /// Returns cached WeaponDataSO registered for the given firearm, if available.
        /// </summary>
        public static WeaponDataSO GetRegisteredWeaponData(WeaponId weaponId)
        {
            if (s_WeaponDataTemplates.TryGetValue(weaponId, out WeaponDataSO data) && data != null)
            {
                return data;
            }
            return null;
        }

        /// <summary>
        /// Destroys and unregisters every active dropped weapon pickup (match start, redeploy, title return).
        /// </summary>
        public static void ClearAllPickups()
        {
            ClearAllPickups(destroyGameObjects: true);
        }

        private static void ClearAllPickups(bool destroyGameObjects)
        {
            for (int i = s_ActivePickups.Count - 1; i >= 0; i--)
            {
                TacOpsWeaponPickup p = s_ActivePickups[i];
                if (p != null)
                {
                    p._isConsumed = true;
                    if (destroyGameObjects && p.gameObject != null)
                    {
                        Destroy(p.gameObject);
                    }
                }
            }
            s_ActivePickups.Clear();
        }

        /// <summary>
        /// Spawns a physical 3D dropped weapon pickup carrying exact live magazine/reserve/laser/fire-mode state.
        /// Automatically enforces the global FIFO cap of 18 pickups.
        /// </summary>
        public static TacOpsWeaponPickup Spawn(
            WeaponId weaponId,
            int ammoInMag,
            int reserveAmmo,
            bool hasLaserInstalled,
            bool isSemiAuto,
            Vector3 worldPosition,
            Quaternion worldRotation,
            Vector3 initialLinearVelocity,
            Vector3 initialAngularVelocity,
            CharacterController ignorePlayerController = null)
        {
            if (!LoadoutSlotRules.IsFirearm(weaponId))
            {
                return null;
            }

            EnsureSceneHook();
            PruneNullEntries();
            EnforceGlobalCapBeforeSpawn();

            if (TacOpsWeaponController.Instance != null)
            {
                TacOpsWeaponController.Instance.EnsurePickupTemplatesRegistered();
            }

            GameObject go = new GameObject($"Pickup_{weaponId}");
            // Debris (Layer 15) collides strictly with Default | Environment | Destructible,
            // never snags Player CharacterController, never blocks bullets or Armory [F] raycasts,
            // and renders cleanly on MainCamera.
            go.layer = TacOpsLayers.Debris;
            go.transform.SetPositionAndRotation(worldPosition, worldRotation);

            TacOpsWeaponPickup pickup = go.AddComponent<TacOpsWeaponPickup>();
            pickup.InitializeInternal(
                weaponId,
                Mathf.Max(0, ammoInMag),
                Mathf.Max(0, reserveAmmo),
                hasLaserInstalled,
                isSemiAuto,
                initialLinearVelocity,
                initialAngularVelocity,
                ignorePlayerController);

            s_ActivePickups.Add(pickup);
            return pickup;
        }

        /// <summary>
        /// Finds the best hovered weapon pickup within range and crosshair cone with unobstructed LOS.
        /// Zero-GC O(N) scan over at most 18 active pickups.
        /// </summary>
        public static TacOpsWeaponPickup FindBestPickupTarget(
            Vector3 eyePos,
            Vector3 eyeForward,
            float maxRange = DefaultPickupRange)
        {
            PruneNullEntries();
            if (s_ActivePickups.Count == 0)
            {
                return null;
            }

            Vector3 fwd = eyeForward.sqrMagnitude > 0.0001f ? eyeForward.normalized : Vector3.forward;
            float range = Mathf.Max(0.5f, maxRange);
            float rangeSq = range * range;

            // Minimum cosine allows crisp crosshair targeting (~19 deg cone), plus close-ray distance assist for small floor pistols
            const float minConeCos = 0.942f; // ~19.6 deg
            const float maxPerpDist = 0.44f;

            TacOpsWeaponPickup best = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < s_ActivePickups.Count; i++)
            {
                TacOpsWeaponPickup candidate = s_ActivePickups[i];
                if (candidate == null || candidate._isConsumed || !candidate.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 targetCenter = candidate.transform.position;
                Vector3 toTarget = targetCenter - eyePos;
                float distSq = toTarget.sqrMagnitude;
                if (distSq > rangeSq || distSq < 0.01f)
                {
                    continue;
                }

                float dist = Mathf.Sqrt(distSq);
                float along = Vector3.Dot(toTarget, fwd);
                if (along <= 0.12f)
                {
                    continue;
                }

                float cosAngle = along / dist;
                Vector3 closestOnRay = eyePos + fwd * along;
                float perpDist = Vector3.Distance(closestOnRay, targetCenter);
                float effectivePerpLimit = Mathf.Max(maxPerpDist, candidate._pickupRadius * 1.15f);

                bool withinCone = cosAngle >= minConeCos;
                bool withinRayTube = perpDist <= effectivePerpLimit && cosAngle >= 0.86f;
                if (!withinCone && !withinRayTube)
                {
                    continue;
                }

                // Prevent picking up guns through solid concrete walls or closed doors
                Vector3 losTarget = targetCenter + Vector3.up * 0.08f;
                if (Physics.Linecast(eyePos, losTarget, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                // Lower score = closer to crosshair center, slightly favoring nearer pickups on ties
                float angularPenalty = (1f - Mathf.Clamp01(cosAngle)) * 18.0f;
                float score = angularPenalty + perpDist * 1.35f + dist * 0.12f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            return best;
        }

        /// <summary>
        /// Clears hover visual highlight on every pickup except <paramref name="hovered"/>.
        /// </summary>
        public static void SetExclusiveHovered(TacOpsWeaponPickup hovered)
        {
            for (int i = 0; i < s_ActivePickups.Count; i++)
            {
                TacOpsWeaponPickup p = s_ActivePickups[i];
                if (p != null)
                {
                    p._isHovered = p == hovered;
                }
            }
        }

        /// <summary>
        /// Marks this pickup consumed (guards against double-pickup in the same frame) and destroys it.
        /// </summary>
        public void Consume()
        {
            if (_isConsumed)
            {
                return;
            }

            _isConsumed = true;
            _isHovered = false;
            s_ActivePickups.Remove(this);
            Destroy(gameObject);
        }

        private static void EnforceGlobalCapBeforeSpawn()
        {
            while (s_ActivePickups.Count >= MaxActivePickups)
            {
                int removeIdx = 0;
                // Avoid despawning the pickup the player is actively looking at when another older pickup exists
                if (s_ActivePickups.Count > 1 && s_ActivePickups[0] != null && s_ActivePickups[0]._isHovered)
                {
                    removeIdx = 1;
                }

                TacOpsWeaponPickup oldest = s_ActivePickups[removeIdx];
                s_ActivePickups.RemoveAt(removeIdx);
                if (oldest != null)
                {
                    oldest._isConsumed = true;
                    Destroy(oldest.gameObject);
                }
            }
        }

        private static void PruneNullEntries()
        {
            for (int i = s_ActivePickups.Count - 1; i >= 0; i--)
            {
                TacOpsWeaponPickup p = s_ActivePickups[i];
                if (p == null || p._isConsumed)
                {
                    s_ActivePickups.RemoveAt(i);
                }
            }
        }

        private void InitializeInternal(
            WeaponId weaponId,
            int ammoInMag,
            int reserveAmmo,
            bool hasLaserInstalled,
            bool isSemiAuto,
            Vector3 initialLinearVelocity,
            Vector3 initialAngularVelocity,
            CharacterController ignorePlayerController)
        {
            _weaponId = weaponId;
            _ammoInMag = ammoInMag;
            _reserveAmmo = reserveAmmo;
            _hasLaserInstalled = hasLaserInstalled;
            _isSemiAuto = isSemiAuto;
            _spawnTime = Time.time;
            _ageSeconds = 0f;
            _restTimer = 0f;
            _isSettled = false;
            _isConsumed = false;
            _isHovered = false;
            _playedBounceSfx = false;

            _ringMpb = new MaterialPropertyBlock();
            _pipMpb = new MaterialPropertyBlock();
            _ledMpb = new MaterialPropertyBlock();

            Bounds fittedBounds = BuildWeaponVisualGeometry(weaponId);

            bool isPistol = LoadoutSlotRules.IsPistolWeapon(weaponId);
            float visualScale = isPistol ? 1.18f : 1.06f;
            if (_visualRoot != null)
            {
                _visualRoot.localScale = Vector3.one * visualScale;
            }

            Vector3 scaledSize = fittedBounds.size * visualScale;
            _boxCollider = gameObject.AddComponent<BoxCollider>();
            _boxCollider.center = Vector3.zero;
            _boxCollider.size = new Vector3(
                Mathf.Clamp(scaledSize.x, 0.068f, 0.28f),
                Mathf.Clamp(scaledSize.y, 0.095f, 0.36f),
                Mathf.Clamp(scaledSize.z, isPistol ? 0.24f : 0.42f, 1.25f));
            _boxCollider.sharedMaterial = GetOrCreateWeaponPhysicsMaterial();

            float longestDim = Mathf.Max(_boxCollider.size.x, Mathf.Max(_boxCollider.size.y, _boxCollider.size.z));
            _floorRingRadius = Mathf.Clamp(longestDim * 0.42f, 0.20f, 0.44f);
            _pickupRadius = Mathf.Clamp(longestDim * 0.48f, 0.28f, 0.50f);

            _rb = gameObject.AddComponent<Rigidbody>();
            _rb.mass = ResolveWeaponMass(weaponId);
            _rb.linearDamping = 0.50f;
            _rb.angularDamping = 1.75f;
            _rb.useGravity = true;
            _rb.isKinematic = false;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _rb.maxAngularVelocity = 12f;
            _rb.maxDepenetrationVelocity = 1.8f;
            _rb.WakeUp();
            _rb.linearVelocity = Vector3.ClampMagnitude(initialLinearVelocity, 10f);
            _rb.angularVelocity = Vector3.ClampMagnitude(initialAngularVelocity, 9f);

            IgnorePlayerCollision(ignorePlayerController);
            UpdatePeqLedVisual();
            BuildFloorAccentVisual();
            UpdateFloorAccentTransformAndColors();
        }

        private Bounds BuildWeaponVisualGeometry(WeaponId weaponId)
        {
            GameObject visualGo = new GameObject("VisualRoot");
            visualGo.layer = TacOpsLayers.Debris;
            visualGo.transform.SetParent(transform, false);
            visualGo.transform.localPosition = Vector3.zero;
            visualGo.transform.localRotation = Quaternion.identity;
            _visualRoot = visualGo.transform;

            GameObject template = ResolveVisualTemplate(weaponId);
            if (template != null)
            {
                Transform receiverSource = FindDeepChildIgnoreCase(template.transform, "Receiver")
                    ?? FindDeepChildIgnoreCase(template.transform, "Weapon_Root")
                    ?? template.transform;

                GameObject cloned = Instantiate(receiverSource.gameObject, _visualRoot, false);
                cloned.name = $"Model_{weaponId}";
                cloned.SetActive(true);
                cloned.transform.localPosition = Vector3.zero;
                cloned.transform.localRotation = Quaternion.identity;
                cloned.transform.localScale = Vector3.one;

                TacOpsLayers.SetLayerRecursively(cloned, TacOpsLayers.Debris);
                StripUnwantedComponentsAndMeshes(cloned);
                ProceduralWeaponRig.SetReceiverFinish(cloned.transform, firstPerson: false);

                if (TryComputeLocalMeshBounds(_visualRoot, cloned, out Bounds meshBounds))
                {
                    cloned.transform.localPosition = -meshBounds.center;
                    return meshBounds;
                }
            }

            // Should never happen in normal scenes where all 8 WeaponDataSO prefabs are wired;
            // keep a tiny unobtrusive fallback size without throwing null references.
            return LoadoutSlotRules.IsPistolWeapon(weaponId)
                ? new Bounds(Vector3.zero, new Vector3(0.05f, 0.14f, 0.24f))
                : new Bounds(Vector3.zero, new Vector3(0.07f, 0.20f, 0.72f));
        }

        private static GameObject ResolveVisualTemplate(WeaponId weaponId)
        {
            if (s_PrefabTemplates.TryGetValue(weaponId, out GameObject prefab) && prefab != null)
            {
                return prefab;
            }

            if (s_WeaponDataTemplates.TryGetValue(weaponId, out WeaponDataSO data) && data != null && data.ViewmodelPrefab != null)
            {
                s_PrefabTemplates[weaponId] = data.ViewmodelPrefab;
                return data.ViewmodelPrefab;
            }

            if (s_InstanceFallbackTemplates.TryGetValue(weaponId, out GameObject inst) && inst != null)
            {
                return inst;
            }

            if (TacOpsWeaponController.Instance != null)
            {
                return TacOpsWeaponController.Instance.GetPickupVisualTemplate(weaponId);
            }

            return null;
        }

        private void StripUnwantedComponentsAndMeshes(GameObject root)
        {
            // Remove Animators, Cameras, Lights, AudioSources, Colliders, Rigidbodies, and viewmodel MonoBehaviours
            Animator[] animators = root.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                if (animators[i] != null) Destroy(animators[i]);
            }

            Animation[] legacyAnims = root.GetComponentsInChildren<Animation>(true);
            for (int i = 0; i < legacyAnims.Length; i++)
            {
                if (legacyAnims[i] != null) Destroy(legacyAnims[i]);
            }

            Camera[] cams = root.GetComponentsInChildren<Camera>(true);
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] != null) Destroy(cams[i]);
            }

            Light[] lights = root.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null) Destroy(lights[i]);
            }

            AudioSource[] audioSources = root.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < audioSources.Length; i++)
            {
                if (audioSources[i] != null) Destroy(audioSources[i]);
            }

            Collider[] cols = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) Destroy(cols[i]);
            }

            Rigidbody[] rbs = root.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rbs.Length; i++)
            {
                if (rbs[i] != null) Destroy(rbs[i]);
            }

            MonoBehaviour[] scripts = root.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < scripts.Length; i++)
            {
                if (scripts[i] != null) Destroy(scripts[i]);
            }

            // Strip FPS arm SkinnedMeshRenderers (Arms / Gloves / Sleeve / Hands)
            SkinnedMeshRenderer[] skinned = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer smr = skinned[i];
                if (smr == null) continue;
                if (IsArmOrHiddenNodeName(smr.name))
                {
                    smr.enabled = false;
                    smr.gameObject.SetActive(false);
                    Destroy(smr.gameObject);
                }
            }

            // Disable & destroy spare reload magazines, loose shotgun shells, arm anchors, and floating reticle quads
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform tf = transforms[i];
                if (tf == null || tf == root.transform) continue;
                if (IsArmOrHiddenNodeName(tf.name))
                {
                    tf.gameObject.SetActive(false);
                    Destroy(tf.gameObject);
                }
            }

            // Configure all remaining renderers: ShadowCastingMode.Off (preserves v14.1 FPS), LightProbes on,
            // clean glass appearance on SR-7 PiP lens, and cache PeqLed for laser indicator tint.
            Material frontOpticLensMat = null;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                if (r.name.IndexOf("OpticLens_Front", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    frontOpticLensMat = r.sharedMaterial;
                    break;
                }
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.gameObject.activeInHierarchy) continue;

                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

                if (r.name.IndexOf("PeqLed", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _peqLedRenderer = r;
                }
                else if (r.name.IndexOf("PiP_Lens", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (frontOpticLensMat != null)
                    {
                        r.sharedMaterial = frontOpticLensMat;
                    }
                    else
                    {
                        MaterialPropertyBlock lensBlock = new MaterialPropertyBlock();
                        lensBlock.SetColor(BaseColorId, new Color(0.05f, 0.08f, 0.12f, 1f));
                        lensBlock.SetColor(ColorId, new Color(0.05f, 0.08f, 0.12f, 1f));
                        lensBlock.SetColor(EmissionColorId, Color.black);
                        r.SetPropertyBlock(lensBlock);
                    }
                }
            }
        }

        private static bool IsArmOrHiddenNodeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("FPSArm", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Arms_Anchor", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Arms", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Glove", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Sleeve", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Hand_", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Hands", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Magazine_Extra", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Shell_Live", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("OpticReticle", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Camera_Anim", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TryComputeLocalMeshBounds(Transform spaceRoot, GameObject modelRoot, out Bounds bounds)
        {
            bounds = default;
            bool hasAny = false;
            Matrix4x4 rootInv = spaceRoot.worldToLocalMatrix;

            MeshFilter[] filters = modelRoot.GetComponentsInChildren<MeshFilter>(false);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy)
                {
                    continue;
                }

                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled)
                {
                    continue;
                }

                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 toRoot = rootInv * mf.transform.localToWorldMatrix;
                EncapsulateTransformedBounds(ref bounds, ref hasAny, mb, toRoot);
            }

            SkinnedMeshRenderer[] skinned = modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer smr = skinned[i];
                if (smr == null || !smr.enabled || !smr.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Bounds sb = smr.localBounds;
                Matrix4x4 toRoot = rootInv * smr.transform.localToWorldMatrix;
                EncapsulateTransformedBounds(ref bounds, ref hasAny, sb, toRoot);
            }

            return hasAny && bounds.size.sqrMagnitude > 0.0001f;
        }

        private static void EncapsulateTransformedBounds(ref Bounds accum, ref bool hasAny, in Bounds localBounds, in Matrix4x4 matrix)
        {
            Vector3 c = localBounds.center;
            Vector3 e = localBounds.extents;

            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 corner = new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z);
                        Vector3 transformed = matrix.MultiplyPoint3x4(corner);
                        if (!hasAny)
                        {
                            accum = new Bounds(transformed, Vector3.zero);
                            hasAny = true;
                        }
                        else
                        {
                            accum.Encapsulate(transformed);
                        }
                    }
                }
            }
        }

        private void UpdatePeqLedVisual()
        {
            if (_peqLedRenderer == null)
            {
                return;
            }

            Color ledEmission = _hasLaserInstalled
                ? new Color(1.45f, 0.24f, 0.18f, 1f)
                : Color.black;
            _ledMpb.SetColor(EmissionColorId, ledEmission);
            _peqLedRenderer.SetPropertyBlock(_ledMpb);
        }

        private void BuildFloorAccentVisual()
        {
            EnsureSharedAccentAssets();
            if (s_HorizontalQuadMesh == null || s_AccentMaterial == null)
            {
                return;
            }

            GameObject accentGo = new GameObject("FloorAccent");
            accentGo.layer = TacOpsLayers.Debris;
            accentGo.transform.SetParent(transform, false);
            _accentRoot = accentGo.transform;

            GameObject ringGo = new GameObject("AccentRing");
            ringGo.layer = TacOpsLayers.Debris;
            ringGo.transform.SetParent(_accentRoot, false);
            ringGo.transform.localPosition = Vector3.zero;
            ringGo.transform.localRotation = Quaternion.identity;
            float ringDiameter = _floorRingRadius * 2f;
            ringGo.transform.localScale = new Vector3(ringDiameter, 1f, ringDiameter);
            ringGo.AddComponent<MeshFilter>().sharedMesh = s_HorizontalQuadMesh;
            _ringRenderer = ringGo.AddComponent<MeshRenderer>();
            _ringRenderer.sharedMaterial = s_AccentMaterial;
            _ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _ringRenderer.receiveShadows = false;
            _ringRenderer.lightProbeUsage = LightProbeUsage.Off;

            if (_hasLaserInstalled && s_LaserPipTexture != null)
            {
                GameObject pipGo = new GameObject("LaserIndicatorPip");
                pipGo.layer = TacOpsLayers.Debris;
                pipGo.transform.SetParent(_accentRoot, false);
                pipGo.transform.localPosition = new Vector3(_floorRingRadius * 0.78f, 0.002f, 0f);
                pipGo.transform.localRotation = Quaternion.identity;
                const float pipSize = 0.088f;
                pipGo.transform.localScale = new Vector3(pipSize, 1f, pipSize);
                pipGo.AddComponent<MeshFilter>().sharedMesh = s_HorizontalQuadMesh;
                _laserPipRenderer = pipGo.AddComponent<MeshRenderer>();
                _laserPipRenderer.sharedMaterial = s_AccentMaterial;
                _laserPipRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _laserPipRenderer.receiveShadows = false;
                _laserPipRenderer.lightProbeUsage = LightProbeUsage.Off;
            }
        }

        private void IgnorePlayerCollision(CharacterController explicitCc)
        {
            if (_boxCollider == null)
            {
                return;
            }

            CharacterController cc = explicitCc;
            if (cc == null && TacOpsWeaponController.Instance != null)
            {
                cc = TacOpsWeaponController.Instance.GetComponent<CharacterController>();
            }
            if (cc == null)
            {
                GameObject playerGo = GameObject.FindWithTag(TacOpsLayers.TagPlayer);
                if (playerGo != null)
                {
                    cc = playerGo.GetComponent<CharacterController>();
                }
            }

            if (cc != null && cc != _ignoredPlayerCc)
            {
                _ignoredPlayerCc = cc;
                Physics.IgnoreCollision(cc, _boxCollider, true);
            }
        }

        private void Update()
        {
            if (_isConsumed)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _ageSeconds += dt;
            if (_ageSeconds >= AutoDespawnSeconds || transform.position.y < KillFloorY)
            {
                Consume();
                return;
            }

            if (!_isSettled && _rb != null && !_rb.isKinematic)
            {
                bool slowEnough = _rb.linearVelocity.sqrMagnitude <= RestLinearSpeedSq
                    && _rb.angularVelocity.sqrMagnitude <= RestAngularSpeedSq;

                if (_ageSeconds >= MinFlightBeforeSettleSeconds && slowEnough)
                {
                    _restTimer += dt;
                    if (_restTimer >= RestConfirmSeconds)
                    {
                        SettleToKinematic(snapIfFloating: false);
                    }
                }
                else
                {
                    _restTimer = 0f;
                    if (_ageSeconds >= MaxDynamicSeconds)
                    {
                        SettleToKinematic(snapIfFloating: true);
                    }
                }
            }

            UpdateFloorAccentTransformAndColors();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_isConsumed || _isSettled || collision == null || collision.contactCount == 0 ||
                (TacOpsLayers.WorldGeometryMask & (1 << collision.gameObject.layer)) == 0) return;

            ContactPoint contact = collision.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            if (speed < .95f || _ageSeconds < _nextClink || (_playedBounceSfx && speed < 1.85f)) return;

            float volume = Mathf.Lerp(.16f, .53f, Mathf.InverseLerp(.95f, 5.2f, speed));
            bool light = LoadoutSlotRules.IsPistolWeapon(_weaponId);
            if (!_playedBounceSfx)
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.PropImpact, contact.point,
                    volume * (light ? .47f : .76f), light ? 1.22f : .93f);
            if (TacOpsServices.Audio is TacOps.Audio.TacOpsAudioManager audio)
                audio.PlaySurfaceImpact(SurfaceType.Metal, contact.point, volume * (_playedBounceSfx ? .38f : 1f));
            _nextClink = _playedBounceSfx ? float.PositiveInfinity : _ageSeconds + .115f;
            _playedBounceSfx = true;
        }

        private void OnDestroy()
        {
            _isConsumed = true;
            s_ActivePickups.Remove(this);
        }

        private void SettleToKinematic(bool snapIfFloating)
        {
            if (_isSettled)
            {
                return;
            }

            _isSettled = true;
            if (_rb != null)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _rb.isKinematic = true;
                _rb.interpolation = RigidbodyInterpolation.None;
                _rb.Sleep();
            }

            if (snapIfFloating && Physics.Raycast(
                transform.position + Vector3.up * 0.15f,
                Vector3.down,
                out RaycastHit floorHit,
                1.4f,
                TacOpsLayers.WorldGeometryMask,
                QueryTriggerInteraction.Ignore))
            {
                float minHalf = _boxCollider != null
                    ? Mathf.Min(_boxCollider.size.x, Mathf.Min(_boxCollider.size.y, _boxCollider.size.z)) * 0.5f
                    : 0.04f;
                float targetY = floorHit.point.y + minHalf + 0.008f;
                if (transform.position.y > targetY + 0.06f)
                {
                    Vector3 pos = transform.position;
                    pos.y = targetY;
                    transform.position = pos;
                }
            }
        }

        private void UpdateFloorAccentTransformAndColors()
        {
            if (_accentRoot == null || _ringRenderer == null)
            {
                return;
            }

            // Keep the subtle floor ring strictly horizontal just above concrete beneath the gun
            Vector3 probeOrigin = transform.position + Vector3.up * 0.22f;
            bool hasFloor = Physics.Raycast(
                probeOrigin,
                Vector3.down,
                out RaycastHit hit,
                1.65f,
                TacOpsLayers.WorldGeometryMask,
                QueryTriggerInteraction.Ignore);

            if (!hasFloor)
            {
                _ringRenderer.enabled = false;
                if (_laserPipRenderer != null) _laserPipRenderer.enabled = false;
                return;
            }

            _ringRenderer.enabled = true;
            _accentRoot.position = hit.point + hit.normal * 0.016f;
            _accentRoot.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);

            float fadeOut = _ageSeconds > (AutoDespawnSeconds - 4f)
                ? Mathf.Clamp01((AutoDespawnSeconds - _ageSeconds) / 4f)
                : 1f;
            float heightAtten = Mathf.Clamp01(1f - Mathf.Max(0f, hit.distance - 0.30f) / 1.15f);
            float pulse = _isHovered
                ? 0.88f + 0.12f * Mathf.Sin(Time.time * 6.5f)
                : 0.90f + 0.10f * Mathf.Sin(Time.time * 2.4f + _spawnTime);

            // Grounded, eye-comfort muted tint: calm cyan for laser-equipped, warm soft amber for bare firearms
            Color baseTint = _isHovered
                ? new Color(1.00f, 0.80f, 0.34f, 0.62f)
                : (_hasLaserInstalled
                    ? new Color(0.32f, 0.82f, 0.92f, 0.34f)
                    : new Color(0.92f, 0.72f, 0.36f, 0.28f));

            baseTint.a *= pulse * fadeOut * heightAtten;
            if (s_FloorRingTexture != null)
            {
                _ringMpb.SetTexture(BaseMapId, s_FloorRingTexture);
            }
            _ringMpb.SetColor(BaseColorId, baseTint);
            _ringMpb.SetColor(ColorId, baseTint);
            _ringRenderer.SetPropertyBlock(_ringMpb);

            if (_laserPipRenderer != null)
            {
                _laserPipRenderer.enabled = true;
                Color pipColor = _isHovered
                    ? new Color(1.00f, 0.36f, 0.28f, 0.82f)
                    : new Color(0.96f, 0.30f, 0.24f, 0.56f);
                pipColor.a *= pulse * fadeOut * heightAtten;
                if (s_LaserPipTexture != null)
                {
                    _pipMpb.SetTexture(BaseMapId, s_LaserPipTexture);
                }
                _pipMpb.SetColor(BaseColorId, pipColor);
                _pipMpb.SetColor(ColorId, pipColor);
                _laserPipRenderer.SetPropertyBlock(_pipMpb);
            }
        }

        private static float ResolveWeaponMass(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.M1911: return 1.15f;
                case WeaponId.HC50:  return 1.55f;
                case WeaponId.MP7:   return 2.25f;
                case WeaponId.Chigurh:
                case WeaponId.M870:  return 3.55f;
                case WeaponId.M4A1:  return 3.25f;
                case WeaponId.KR76:  return 3.70f;
                case WeaponId.MG55:  return 5.40f;
                case WeaponId.Oryx:
                case WeaponId.SR7:   return 4.85f;
                default:             return 3.00f;
            }
        }

        private static Transform FindDeepChildIgnoreCase(Transform root, string exactName)
        {
            if (root == null) return null;
            if (string.Equals(root.name, exactName, StringComparison.OrdinalIgnoreCase))
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeepChildIgnoreCase(root.GetChild(i), exactName);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        private static PhysicsMaterial GetOrCreateWeaponPhysicsMaterial()
        {
            if (s_WeaponPhysMat == null)
            {
                s_WeaponPhysMat = new PhysicsMaterial("PM_TacOps_WeaponPickup")
                {
                    dynamicFriction = 0.72f,
                    staticFriction = 0.82f,
                    bounciness = 0.16f,
                    frictionCombine = PhysicsMaterialCombine.Average,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
            }
            return s_WeaponPhysMat;
        }

        private static void EnsureSharedAccentAssets()
        {
            if (s_HorizontalQuadMesh == null)
            {
                Mesh mesh = new Mesh { name = "Mesh_TacOps_PickupFloorQuad" };
                mesh.vertices = new[]
                {
                    new Vector3(-0.5f, 0f, -0.5f),
                    new Vector3( 0.5f, 0f, -0.5f),
                    new Vector3( 0.5f, 0f,  0.5f),
                    new Vector3(-0.5f, 0f,  0.5f)
                };
                mesh.uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, 1f)
                };
                mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                mesh.RecalculateBounds();
                s_HorizontalQuadMesh = mesh;
            }

            if (s_FloorRingTexture == null)
            {
                const int size = 96;
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "Tex_TacOps_PickupRing",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };

                Color[] pixels = new Color[size * size];
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);

                        // Subtle thin outer ring + ultra-soft inner mist
                        float ringDist = Mathf.Abs(r - 0.78f);
                        float ringAlpha = Mathf.Clamp01(1f - ringDist / 0.095f);
                        ringAlpha = ringAlpha * ringAlpha * (3f - 2f * ringAlpha);
                        float innerGlow = Mathf.Clamp01(1f - r / 0.85f);
                        innerGlow *= innerGlow * 0.24f;
                        float edgeClip = r <= 0.96f ? 1f : Mathf.Clamp01((1f - r) / 0.04f);

                        float a = Mathf.Clamp01((ringAlpha * 0.92f + innerGlow) * edgeClip);
                        pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                tex.SetPixels(pixels);
                tex.Apply(false, true);
                s_FloorRingTexture = tex;
            }

            if (s_LaserPipTexture == null)
            {
                const int size = 48;
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "Tex_TacOps_PickupLaserPip",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };

                Color[] pixels = new Color[size * size];
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float core = Mathf.Clamp01(1f - r / 0.42f);
                        core = core * core * (3f - 2f * core);
                        float halo = Mathf.Clamp01(1f - r / 0.92f);
                        halo *= halo * 0.42f;
                        pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(core + halo));
                    }
                }
                tex.SetPixels(pixels);
                tex.Apply(false, true);
                s_LaserPipTexture = tex;
            }

            if (s_AccentMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    Material mat = new Material(shader) { name = "Mat_TacOps_PickupFloorAccent" };
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                    if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Off);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                    mat.SetTexture(BaseMapId, s_FloorRingTexture);
                    mat.SetColor(BaseColorId, new Color(1f, 1f, 1f, 0.35f));
                    s_AccentMaterial = mat;
                }
            }
        }
    }
}

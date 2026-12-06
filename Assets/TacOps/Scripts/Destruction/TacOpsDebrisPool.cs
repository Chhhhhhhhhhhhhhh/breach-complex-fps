using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Destruction
{
    /// <summary>
    /// Global pre-warmed ObjectPool for flying destruction debris shards on Layer 15 (Debris).
    /// Enforces hard cap of 60 active dynamic shards with LRU eviction, zero Debris-Debris / Debris-Player
    /// collision via Layer 15 matrix, auto-sleep to kinematic after 0.6s below 0.2 m/s, and smooth
    /// scale-shrink recycle at 6.5s lifetime.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsDebrisPool : MonoBehaviour
    {
        public const int MaxActiveDebris = 60;
        private const int PrewarmCount = 32;
        private const float SleepSpeedSqrThreshold = 0.04f; // 0.2 m/s squared
        private const float SleepSettleSeconds = 0.60f;
        private const float ShrinkDurationSeconds = 0.45f;

        private sealed class DebrisItem
        {
            public GameObject Root;
            public Transform Transform;
            public MeshFilter MeshFilter;
            public MeshRenderer MeshRenderer;
            public BoxCollider Collider;
            public Rigidbody Body;
            public Vector3 InitialScale;
            public float Elapsed;
            public float Lifetime;
            public float LowSpeedTimer;
            public bool IsKinematicResting;
            public bool Active;
        }

        private static TacOpsDebrisPool s_Instance;
        private static Mesh s_FallbackChunkMesh;
        private static Material s_FallbackChunkMat;

        private UnityEngine.Pool.ObjectPool<DebrisItem> _pool;
        private readonly List<DebrisItem> _activeItems = new List<DebrisItem>(MaxActiveDebris + 4);
        private Transform _poolRoot;

        public static int ActiveDebrisCount => s_Instance != null ? s_Instance._activeItems.Count : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            s_Instance = null;
            s_FallbackChunkMesh = null;
            s_FallbackChunkMat = null;
        }

        public static void ResetAll()
        {
            if (s_Instance == null)
            {
                return;
            }

            s_Instance.RecycleAllActive();
        }

        public static TacOpsDebrisPool GetOrCreate()
        {
            if (s_Instance != null)
            {
                return s_Instance;
            }

            s_Instance = FindAnyObjectByType<TacOpsDebrisPool>();
            if (s_Instance != null)
            {
                s_Instance.EnsureInitialized();
                return s_Instance;
            }

            GameObject go = new GameObject("TacOps_DebrisPool");
            s_Instance = go.AddComponent<TacOpsDebrisPool>();
            s_Instance.EnsureInitialized();
            return s_Instance;
        }

        /// <summary>
        /// Spawns a pooled Layer 15 physics shard matching the mesh, materials, and world transform
        /// of a fractured cell/plank/glass shard, launching it with an impulse.
        /// </summary>
        public static void SpawnDebrisShard(
            MeshFilter sourceFilter,
            MeshRenderer sourceRenderer,
            Vector3 impulse,
            Vector3 impulsePoint,
            float lifetime = 6.5f)
        {
            if (sourceFilter == null && sourceRenderer == null)
            {
                return;
            }

            Transform srcTf = sourceFilter != null ? sourceFilter.transform : sourceRenderer.transform;
            Mesh mesh = sourceFilter != null ? sourceFilter.sharedMesh : null;
            Material[] mats = sourceRenderer != null ? sourceRenderer.sharedMaterials : null;

            GetOrCreate().SpawnInternal(
                mesh,
                mats,
                srcTf.position,
                srcTf.rotation,
                srcTf.lossyScale,
                impulse,
                impulsePoint,
                lifetime);
        }

        /// <summary>
        /// Convenience overload accepting any shard Transform (e.g., pre-fractured Door_Splinter / Glass_Shard / Crate_Plank).
        /// </summary>
        public static void SpawnDebrisFromTransform(
            Transform shardTransform,
            Vector3 impulse,
            Vector3 impulsePoint,
            float lifetime = 6.5f)
        {
            if (shardTransform == null)
            {
                return;
            }

            MeshFilter mf = shardTransform.GetComponent<MeshFilter>() ?? shardTransform.GetComponentInChildren<MeshFilter>(true);
            MeshRenderer mr = shardTransform.GetComponent<MeshRenderer>() ?? shardTransform.GetComponentInChildren<MeshRenderer>(true);
            if (mf == null && mr == null)
            {
                return;
            }

            Mesh mesh = mf != null ? mf.sharedMesh : null;
            Material[] mats = mr != null ? mr.sharedMaterials : null;
            Transform visualTf = mf != null ? mf.transform : mr.transform;

            GetOrCreate().SpawnInternal(
                mesh,
                mats,
                visualTf.position,
                visualTf.rotation,
                visualTf.lossyScale,
                impulse,
                impulsePoint,
                lifetime);
        }

        /// <summary>
        /// Spawns a procedural fallback debris chunk when no pre-fractured shard mesh exists.
        /// </summary>
        public static void SpawnFallbackChunk(
            Vector3 worldPos,
            Quaternion worldRot,
            Vector3 scale,
            Material material,
            Vector3 impulse,
            Vector3 impulsePoint,
            float lifetime = 5.5f)
        {
            Material[] mats = material != null ? new[] { material } : null;
            GetOrCreate().SpawnInternal(
                EnsureFallbackChunkMesh(),
                mats,
                worldPos,
                worldRot,
                scale,
                impulse,
                impulsePoint,
                lifetime);
        }

        private void Awake()
        {
            if (s_Instance != null && s_Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_Instance = this;
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }

        private void EnsureInitialized()
        {
            if (_pool != null)
            {
                return;
            }

            GameObject rootGo = new GameObject("DebrisInstances");
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            _pool = new UnityEngine.Pool.ObjectPool<DebrisItem>(
                CreateDebrisItem,
                OnTakeFromPool,
                OnReturnToPool,
                OnDestroyPoolItem,
                collectionCheck: false,
                defaultCapacity: PrewarmCount,
                maxSize: MaxActiveDebris + 8);

            // Pre-warm shards to eliminate first-breach Instantiate hitch
            DebrisItem[] prewarm = new DebrisItem[PrewarmCount];
            for (int i = 0; i < PrewarmCount; i++)
            {
                prewarm[i] = _pool.Get();
            }
            for (int i = 0; i < PrewarmCount; i++)
            {
                _pool.Release(prewarm[i]);
            }
        }

        private DebrisItem CreateDebrisItem()
        {
            GameObject go = new GameObject("DebrisShard");
            go.transform.SetParent(_poolRoot, false);
            go.layer = TacOpsLayers.Debris;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;

            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(0.25f, 0.25f, 0.12f);

            Rigidbody rb = go.AddComponent<Rigidbody>();
            rb.mass = 1.2f;
            rb.linearDamping = 0.22f;
            rb.angularDamping = 0.48f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.useGravity = true;
            rb.isKinematic = false;

            go.SetActive(false);

            return new DebrisItem
            {
                Root = go,
                Transform = go.transform,
                MeshFilter = mf,
                MeshRenderer = mr,
                Collider = box,
                Body = rb,
                InitialScale = Vector3.one
            };
        }

        private static void OnTakeFromPool(DebrisItem item)
        {
            item.Active = true;
            item.Elapsed = 0f;
            item.LowSpeedTimer = 0f;
            item.IsKinematicResting = false;
            item.Root.layer = TacOpsLayers.Debris;
            item.Collider.enabled = true;
            item.Body.isKinematic = false;
            item.Body.useGravity = true;
            item.Body.detectCollisions = true;
            item.Root.SetActive(true);
        }

        private static void OnReturnToPool(DebrisItem item)
        {
            item.Active = false;
            if (item.Body != null)
            {
                if (!item.Body.isKinematic)
                {
                    item.Body.linearVelocity = Vector3.zero;
                    item.Body.angularVelocity = Vector3.zero;
                }
                item.Body.isKinematic = true;
            }
            if (item.Collider != null)
            {
                item.Collider.enabled = false;
            }
            if (item.Root != null)
            {
                item.Root.SetActive(false);
            }
        }

        private static void OnDestroyPoolItem(DebrisItem item)
        {
            if (item != null && item.Root != null)
            {
                Destroy(item.Root);
            }
        }

        private void SpawnInternal(
            Mesh mesh,
            Material[] sharedMaterials,
            Vector3 position,
            Quaternion rotation,
            Vector3 lossyScale,
            Vector3 impulse,
            Vector3 impulsePoint,
            float lifetime)
        {
            EnsureInitialized();

            // Strict LRU cap: evict oldest shard immediately if at 60 active limit
            while (_activeItems.Count >= MaxActiveDebris)
            {
                DebrisItem oldest = _activeItems[0];
                _activeItems.RemoveAt(0);
                _pool.Release(oldest);
            }

            DebrisItem item = _pool.Get();
            Mesh resolvedMesh = mesh != null ? mesh : EnsureFallbackChunkMesh();
            item.MeshFilter.sharedMesh = resolvedMesh;

            if (sharedMaterials != null && sharedMaterials.Length > 0)
            {
                item.MeshRenderer.sharedMaterials = sharedMaterials;
            }
            else
            {
                item.MeshRenderer.sharedMaterial = EnsureFallbackChunkMaterial();
            }

            Vector3 safeScale = new Vector3(
                Mathf.Max(0.02f, Mathf.Abs(lossyScale.x)),
                Mathf.Max(0.02f, Mathf.Abs(lossyScale.y)),
                Mathf.Max(0.02f, Mathf.Abs(lossyScale.z)));

            item.Transform.SetPositionAndRotation(position, rotation);
            item.Transform.localScale = safeScale;
            item.InitialScale = safeScale;
            item.Lifetime = Mathf.Clamp(lifetime, 1.5f, 12.0f);

            Bounds meshBounds = resolvedMesh.bounds;
            Vector3 boxSize = new Vector3(
                Mathf.Max(0.05f, meshBounds.size.x * 0.90f),
                Mathf.Max(0.05f, meshBounds.size.y * 0.90f),
                Mathf.Max(0.03f, meshBounds.size.z * 0.90f));
            item.Collider.center = meshBounds.center;
            item.Collider.size = boxSize;

            float approxVol = boxSize.x * safeScale.x * boxSize.y * safeScale.y * boxSize.z * safeScale.z;
            item.Body.mass = Mathf.Clamp(approxVol * 45f, 0.35f, 3.5f);
            item.Body.linearVelocity = Vector3.zero;
            item.Body.angularVelocity = Vector3.zero;
            item.Body.WakeUp();

            Vector3 clampedImpulse = Vector3.ClampMagnitude(impulse, 26f);
            if (impulsePoint != Vector3.zero && (impulsePoint - position).sqrMagnitude > 0.0001f)
            {
                item.Body.AddForceAtPosition(clampedImpulse, impulsePoint, ForceMode.Impulse);
            }
            else
            {
                item.Body.AddForce(clampedImpulse, ForceMode.Impulse);
            }

            item.Body.angularVelocity = new Vector3(
                Random.Range(-8.5f, 8.5f),
                Random.Range(-8.5f, 8.5f),
                Random.Range(-8.5f, 8.5f));

            _activeItems.Add(item);
        }

        private void Update()
        {
            if (_activeItems.Count == 0)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            for (int i = _activeItems.Count - 1; i >= 0; i--)
            {
                DebrisItem item = _activeItems[i];
                if (item == null || item.Root == null)
                {
                    _activeItems.RemoveAt(i);
                    continue;
                }

                item.Elapsed += dt;

                // Auto-sleep to kinematic once resting < 0.2 m/s for 0.6s
                if (!item.IsKinematicResting && item.Elapsed > 0.35f)
                {
                    if (item.Body.linearVelocity.sqrMagnitude < SleepSpeedSqrThreshold &&
                        item.Body.angularVelocity.sqrMagnitude < 0.25f)
                    {
                        item.LowSpeedTimer += dt;
                        if (item.LowSpeedTimer >= SleepSettleSeconds)
                        {
                            item.Body.linearVelocity = Vector3.zero;
                            item.Body.angularVelocity = Vector3.zero;
                            item.Body.isKinematic = true;
                            item.Collider.enabled = false;
                            item.IsKinematicResting = true;
                        }
                    }
                    else
                    {
                        item.LowSpeedTimer = 0f;
                    }
                }

                // Smooth scale shrink over final 0.45s before recycling
                float remaining = item.Lifetime - item.Elapsed;
                if (remaining <= 0f)
                {
                    _activeItems.RemoveAt(i);
                    _pool.Release(item);
                }
                else if (remaining < ShrinkDurationSeconds)
                {
                    float t = Mathf.Clamp01(remaining / ShrinkDurationSeconds);
                    float smooth = t * t * (3f - 2f * t);
                    item.Transform.localScale = item.InitialScale * smooth;
                }
            }
        }

        private void RecycleAllActive()
        {
            for (int i = _activeItems.Count - 1; i >= 0; i--)
            {
                DebrisItem item = _activeItems[i];
                if (item != null)
                {
                    _pool.Release(item);
                }
            }
            _activeItems.Clear();
        }

        private static Mesh EnsureFallbackChunkMesh()
        {
            if (s_FallbackChunkMesh != null)
            {
                return s_FallbackChunkMesh;
            }

            GameObject prim = GameObject.CreatePrimitive(PrimitiveType.Cube);
            s_FallbackChunkMesh = prim.GetComponent<MeshFilter>().sharedMesh;
            Destroy(prim);
            return s_FallbackChunkMesh;
        }

        private static Material EnsureFallbackChunkMaterial()
        {
            if (s_FallbackChunkMat != null)
            {
                return s_FallbackChunkMat;
            }

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            s_FallbackChunkMat = new Material(lit) { name = "TacOps_DebrisFallback_Mat" };
            s_FallbackChunkMat.SetColor("_BaseColor", new Color(0.68f, 0.62f, 0.54f, 1f));
            s_FallbackChunkMat.SetFloat("_Smoothness", 0.20f);
            return s_FallbackChunkMat;
        }
    }
}

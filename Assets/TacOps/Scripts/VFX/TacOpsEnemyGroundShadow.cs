using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using TacOps.AI;
using TacOps.Contracts;

namespace TacOps.VFX
{
    /// <summary>
    /// Lightweight, zero-GC runtime contact shadow pad anchored beneath each Enemy Operator's feet.
    /// Renders an analytic radial-ellipse SDF quad via <c>TacOps/ContactShadow</c> using a serialized
    /// material reference (<c>Mat_TacOps_EnemyFootShadow</c>) so Standalone PC builds never strip the shader.
    /// The quad is hosted in a scene-scoped container rather than parented under the enemy root so
    /// <see cref="TacOpsEnemyAI"/>'s hit-rim <see cref="MaterialPropertyBlock"/> sweep never overwrites
    /// this shadow's opacity block, and ragdoll/slope rotations never skew the ground plane.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsEnemyGroundShadow : MonoBehaviour
    {
        private const string ContainerName = "TacOps_EnemyGroundShadows";
        private const float RayStartHeight = 0.65f;
        private const float RayMaxDistance = 3.25f;
        private const float WalkableNormalMinY = 0.65f;
        private const float TeleportSnapDistanceSqr = 1.0f;
        private const float ScaleLerpSpeed = 10.0f;
        private const float NormalLerpSpeed = 12.0f;
        private const float DeathFadeSpeed = 2.85f;
        private const float RespawnFadeSpeed = 8.0f;
        private const float CrouchHeadDropThreshold = 0.16f;
        private const float StandingHeadHeightFallback = 1.56f;
        private const float OpacityWriteEpsilon = 0.002f;
        private const float MinVisibleOpacity = 0.002f;
        private const int GroundLayerMask = TacOpsLayers.DefaultMask | TacOpsLayers.EnvironmentMask;

        private static readonly int OpacityPropId = Shader.PropertyToID("_Opacity");
        private static readonly int IsCrouchingHash = Animator.StringToHash("IsCrouching");

        private static Mesh s_sharedQuadMesh;
        private static Transform s_containerTransform;

        [Header("Shadow Material (Bound in Editor to Prevent Shader Stripping)")]
        [SerializeField] private Material _shadowMaterial;

        [Header("Grounding & Stance Calibration")]
        [SerializeField, Min(0.1f)] private float _standingScale = 0.82f;
        [SerializeField, Min(0.1f)] private float _crouchingScale = 0.94f;
        [SerializeField, Range(0.002f, 0.08f)] private float _groundOffset = 0.012f;
        [SerializeField, Range(0.0f, 1.0f)] private float _baseOpacity = 0.46f;
        [SerializeField, Min(0.15f)] private float _maxAirborneHeight = 1.65f;

        [Header("Raycast Throttling")]
        [SerializeField, Range(0.01f, 0.25f)] private float _raycastIntervalSeconds = 0.05f;
        [SerializeField, Min(0.0001f)] private float _raycastMoveThresholdSqr = 0.0025f;

        private TacOpsEnemyAI _enemyAi;
        private TacOpsEnemyAnimator _enemyAnimator;
        private TacOpsEnemyRagdoll _enemyRagdoll;
        private Animator _animator;
        private bool _hasIsCrouchingParam;
        private bool _animatorChecked;
        private float _standingHeadLocalY = StandingHeadHeightFallback;
        private bool _capturedStandingHead;

        private GameObject _shadowObject;
        private Transform _shadowTransform;
        private MeshRenderer _shadowRenderer;
        private MaterialPropertyBlock _propBlock;

        private float _cachedGroundY;
        private Vector3 _targetGroundNormal = Vector3.up;
        private Vector3 _smoothedGroundNormal = Vector3.up;
        private Vector3 _lastRaycastRootPos;
        private float _nextRaycastTime;
        private bool _needsImmediateSnap = true;

        private float _currentScale;
        private float _lifeFade = 1.0f;
        private float _lastAppliedOpacity = -1.0f;
        private bool _componentsCached;

        /// <summary>Gets the serialized contact-shadow material bound to this enemy.</summary>
        public Material ShadowMaterial => _shadowMaterial;

        /// <summary>
        /// Assigns the serialized contact-shadow material and default opacity (safe to call from Editor utilities or runtime spawners).
        /// </summary>
        public void ConfigureShadowMaterial(Material material, float baseOpacity = 0.46f)
        {
            _shadowMaterial = material;
            _baseOpacity = Mathf.Clamp01(baseOpacity);

            if (_shadowRenderer != null)
            {
                _shadowRenderer.sharedMaterial = _shadowMaterial;
                _lastAppliedOpacity = -1.0f;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (s_sharedQuadMesh != null)
            {
                DestroyImmediate(s_sharedQuadMesh);
                s_sharedQuadMesh = null;
            }

            s_containerTransform = null;
        }

        private void Awake()
        {
            CacheComponents();
            _currentScale = _standingScale;
            _cachedGroundY = transform.position.y;
            _lastRaycastRootPos = transform.position;
        }

        private void OnEnable()
        {
            CacheComponents();
            _needsImmediateSnap = true;
            _nextRaycastTime = 0f;
            _lifeFade = IsOperatorActive() ? 1.0f : 0.0f;
            _currentScale = _standingScale;
            _smoothedGroundNormal = Vector3.up;
            _targetGroundNormal = Vector3.up;
            _lastAppliedOpacity = -1.0f;

            if (_shadowObject != null)
            {
                _shadowObject.SetActive(true);
            }
        }

        private void OnDisable()
        {
            if (_shadowObject != null)
            {
                _shadowObject.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (_shadowObject != null)
            {
                Destroy(_shadowObject);
                _shadowObject = null;
                _shadowTransform = null;
                _shadowRenderer = null;
            }
        }

        private void LateUpdate()
        {
            if (_shadowMaterial == null)
            {
                if (_shadowRenderer != null && _shadowRenderer.enabled)
                {
                    _shadowRenderer.enabled = false;
                }
                return;
            }

            if (!EnsureShadowQuad())
            {
                return;
            }

            float dt = Time.deltaTime;
            Vector3 rootPos = transform.position;
            bool isAliveActive = IsOperatorActive();

            float targetLifeFade = isAliveActive ? 1.0f : 0.0f;
            float fadeRate = isAliveActive ? RespawnFadeSpeed : DeathFadeSpeed;
            _lifeFade = _needsImmediateSnap
                ? targetLifeFade
                : Mathf.MoveTowards(_lifeFade, targetLifeFade, dt * fadeRate);

            if (_lifeFade <= MinVisibleOpacity)
            {
                if (_shadowRenderer.enabled)
                {
                    _shadowRenderer.enabled = false;
                }
                _needsImmediateSnap = false;
                return;
            }

            // Throttled single Physics.Raycast when enemy moves (or immediate snap on enable/teleport).
            Vector3 delta = rootPos - _lastRaycastRootPos;
            float moveSqr = delta.sqrMagnitude;
            float now = Time.time;
            bool teleported = moveSqr >= TeleportSnapDistanceSqr;

            if (_needsImmediateSnap || teleported || (now >= _nextRaycastTime && moveSqr >= _raycastMoveThresholdSqr))
            {
                SampleGround(rootPos);
                _lastRaycastRootPos = rootPos;
                _nextRaycastTime = now + _raycastIntervalSeconds;
            }

            float heightAboveGround = Mathf.Max(0f, rootPos.y - _cachedGroundY);
            float airborneNorm = Mathf.Clamp01(heightAboveGround / Mathf.Max(0.15f, _maxAirborneHeight));
            float airborneFade = 1.0f - airborneNorm;
            airborneFade *= airborneFade;

            float finalOpacity = _baseOpacity * _lifeFade * airborneFade;
            if (finalOpacity <= MinVisibleOpacity)
            {
                if (_shadowRenderer.enabled)
                {
                    _shadowRenderer.enabled = false;
                }
                _needsImmediateSnap = false;
                return;
            }

            if (!_shadowRenderer.enabled)
            {
                _shadowRenderer.enabled = true;
            }

            bool isCrouching = EvaluateCrouching(rootPos.y);
            float stanceScale = isCrouching ? _crouchingScale : _standingScale;
            // Subtle widening when jumping/falling mirrors softer penumbra height spread.
            float targetScale = stanceScale * (1.0f + airborneNorm * 0.22f);

            if (_needsImmediateSnap || teleported)
            {
                _currentScale = targetScale;
                _smoothedGroundNormal = _targetGroundNormal;
                _needsImmediateSnap = false;
            }
            else
            {
                float scaleT = 1.0f - Mathf.Exp(-ScaleLerpSpeed * dt);
                float normT = 1.0f - Mathf.Exp(-NormalLerpSpeed * dt);
                _currentScale = Mathf.Lerp(_currentScale, targetScale, scaleT);
                _smoothedGroundNormal = Vector3.Slerp(_smoothedGroundNormal, _targetGroundNormal, normT);
            }

            // Tiny extra lift on sloped ramps keeps quad edges strictly above concrete treads.
            float slopeLift = (1.0f - Mathf.Clamp01(_smoothedGroundNormal.y)) * 0.045f;
            _shadowTransform.position = new Vector3(rootPos.x, _cachedGroundY + _groundOffset + slopeLift, rootPos.z);

            if (_smoothedGroundNormal.y < 0.9995f)
            {
                _shadowTransform.rotation = Quaternion.FromToRotation(Vector3.up, _smoothedGroundNormal);
            }
            else
            {
                _shadowTransform.rotation = Quaternion.identity;
            }

            _shadowTransform.localScale = new Vector3(_currentScale, 1.0f, _currentScale);

            if (Mathf.Abs(finalOpacity - _lastAppliedOpacity) >= OpacityWriteEpsilon)
            {
                _propBlock.SetFloat(OpacityPropId, finalOpacity);
                _shadowRenderer.SetPropertyBlock(_propBlock);
                _lastAppliedOpacity = finalOpacity;
            }
        }

        private void CacheComponents()
        {
            if (_componentsCached)
            {
                return;
            }

            _enemyAi = GetComponent<TacOpsEnemyAI>();
            _enemyAnimator = GetComponent<TacOpsEnemyAnimator>();
            _enemyRagdoll = GetComponent<TacOpsEnemyRagdoll>();
            _animator = GetComponentInChildren<Animator>(true);
            _componentsCached = true;
        }

        private bool IsOperatorActive()
        {
            if (_enemyAi != null && !_enemyAi.IsAlive)
            {
                return false;
            }

            if (_enemyRagdoll != null && _enemyRagdoll.IsRagdollActive)
            {
                return false;
            }

            return true;
        }

        private bool EvaluateCrouching(float rootY)
        {
            if (_animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
            {
                if (!_animatorChecked && _animator.isInitialized)
                {
                    _animatorChecked = true;
                    _hasIsCrouchingParam = false;
                    int count = _animator.parameterCount;
                    for (int i = 0; i < count; i++)
                    {
                        AnimatorControllerParameter param = _animator.GetParameter(i);
                        if (param.nameHash == IsCrouchingHash && param.type == AnimatorControllerParameterType.Bool)
                        {
                            _hasIsCrouchingParam = true;
                            break;
                        }
                    }
                }

                if (_hasIsCrouchingParam)
                {
                    return _animator.GetBool(IsCrouchingHash);
                }
            }

            // Procedural fallback when no AnimatorController IsCrouching parameter exists.
            if (_enemyAnimator != null)
            {
                Transform head = _enemyAnimator.HeadTransform;
                if (head != null && head != transform)
                {
                    float headLocalY = head.position.y - rootY;
                    if (!_capturedStandingHead && headLocalY > 1.20f)
                    {
                        _standingHeadLocalY = headLocalY;
                        _capturedStandingHead = true;
                    }

                    if (headLocalY > 0.35f && headLocalY < _standingHeadLocalY - CrouchHeadDropThreshold)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void SampleGround(Vector3 rootPos)
        {
            Vector3 origin = new Vector3(rootPos.x, rootPos.y + RayStartHeight, rootPos.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, RayMaxDistance, GroundLayerMask, QueryTriggerInteraction.Ignore))
            {
                _cachedGroundY = hit.point.y;
                _targetGroundNormal = hit.normal.y >= WalkableNormalMinY ? hit.normal.normalized : Vector3.up;
            }
            else
            {
                _cachedGroundY = rootPos.y;
                _targetGroundNormal = Vector3.up;
            }
        }

        private bool EnsureShadowQuad()
        {
            if (_shadowObject != null)
            {
                return true;
            }

            Scene ownerScene = gameObject.scene;
            if (!ownerScene.IsValid() || !ownerScene.isLoaded)
            {
                return false;
            }

            Transform container = GetOrCreateContainer(ownerScene);
            Mesh quadMesh = GetOrCreateSharedQuadMesh();

            _shadowObject = new GameObject("EnemyFootShadow");
            _shadowObject.layer = TacOpsLayers.Default;
            _shadowTransform = _shadowObject.transform;
            _shadowTransform.SetParent(container, false);

            MeshFilter mf = _shadowObject.AddComponent<MeshFilter>();
            mf.sharedMesh = quadMesh;

            _shadowRenderer = _shadowObject.AddComponent<MeshRenderer>();
            _shadowRenderer.sharedMaterial = _shadowMaterial;
            _shadowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _shadowRenderer.receiveShadows = false;
            _shadowRenderer.lightProbeUsage = LightProbeUsage.Off;
            _shadowRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _shadowRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            _shadowRenderer.allowOcclusionWhenDynamic = false;

            if (_propBlock == null)
            {
                _propBlock = new MaterialPropertyBlock();
            }

            _lastAppliedOpacity = -1.0f;
            return true;
        }

        private static Transform GetOrCreateContainer(Scene targetScene)
        {
            if (s_containerTransform != null && s_containerTransform.gameObject.scene == targetScene)
            {
                return s_containerTransform;
            }

            GameObject containerGo = new GameObject(ContainerName);
            containerGo.layer = TacOpsLayers.Default;
            SceneManager.MoveGameObjectToScene(containerGo, targetScene);
            s_containerTransform = containerGo.transform;
            return s_containerTransform;
        }

        private static Mesh GetOrCreateSharedQuadMesh()
        {
            if (s_sharedQuadMesh != null)
            {
                return s_sharedQuadMesh;
            }

            // Unit horizontal XZ quad centered at origin with upward +Y front-face normal (CW viewed from +Y).
            Mesh mesh = new Mesh
            {
                name = "TacOps_EnemyGroundShadow_Quad",
                hideFlags = HideFlags.HideAndDontSave
            };

            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3( 0.5f, 0f, -0.5f),
                new Vector3( 0.5f, 0f,  0.5f),
                new Vector3(-0.5f, 0f,  0.5f)
            };

            mesh.normals = new[]
            {
                Vector3.up,
                Vector3.up,
                Vector3.up,
                Vector3.up
            };

            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };

            mesh.triangles = new[] { 0, 3, 2, 0, 2, 1 };
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1.0f, 0.05f, 1.0f));
            mesh.UploadMeshData(markNoLongerReadable: true);

            s_sharedQuadMesh = mesh;
            return s_sharedQuadMesh;
        }
    }
}

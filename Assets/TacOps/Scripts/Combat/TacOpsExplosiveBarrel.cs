using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TacOps.AI;
using TacOps.Contracts;
using TacOps.Destruction;
using TacOps.UI;

namespace TacOps.Combat
{
    /// <summary>
    /// Interactive red hazard fuel drum on Layer 11 (Destructible) with carving NavMeshObstacle.
    /// Emits warning sparks/fire when damaged below 50% HP, detonates at 0 HP with a 6.5m LOS-checked
    /// blast radius, triggers 0.15s delayed chain reactions on nearby barrels, wakes &amp; launches Rigidbodies,
    /// spawns explosion VFX/SFX, and requests camera trauma impulse.
    /// Phase 9B: Implements ITacOpsGrabbable and ITacOpsKickable (supports grab/throw, mid-air instant
    /// detonation, kick-punting, and soft-wall/door/crate radial breaching!).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshObstacle))]
    public sealed class TacOpsExplosiveBarrel : MonoBehaviour, IDamageable, ITacOpsGrabbable, ITacOpsKickable
    {
        private static readonly List<TacOpsExplosiveBarrel> ActiveBarrels = new List<TacOpsExplosiveBarrel>(16);
        private static Material s_SharedSparkMaterial;
        private static Texture2D s_SharedSparkTex;

        [Header("Vitals & Blast Tuning")]
        [Min(5f)] [SerializeField] private float maxHealth = 55f;
        [Min(2f)] [SerializeField] private float blastRadius = 6.5f;
        [Min(10f)] [SerializeField] private float maxEnemyDamage = 190f;
        [Min(5f)] [SerializeField] private float maxPlayerDamage = 65f;
        [Min(5f)] [SerializeField] private float maxBarrelDamage = 95f;
        [SerializeField] private float explosionForce = 28f;
        [SerializeField] private float upwardsModifier = 1.2f;
        [Min(0.05f)] [SerializeField] private float chainReactionDelay = 0.15f;

        [Header("Damaged Warning (< 50% HP)")]
        [Range(0.1f, 0.9f)] [SerializeField] private float warningThresholdNormalized = 0.50f;
        [Min(0.5f)] [SerializeField] private float warningCookoffDuration = 2.8f;
        [SerializeField] private float sparkEmissionHeight = 0.78f;

        [Header("Scene Wiring (Optional Auto-Discover)")]
        [SerializeField] private Renderer[] barrelRenderers;
        [SerializeField] private Collider barrelCollider;
        [SerializeField] private NavMeshObstacle navObstacle;
        [SerializeField] private Rigidbody barrelBody;
        [SerializeField] private ParticleSystem warningFireVfx;
        [SerializeField] private Light warningLight;
        [SerializeField] private float massKg = 22f;

        private readonly Collider[] _overlapBuffer = new Collider[64];
        private readonly HashSet<EntityId> _damagedTargetsScratch = new HashSet<EntityId>();
        private readonly HashSet<EntityId> _pushedBodiesScratch = new HashSet<EntityId>();

        private float _currentHealth;
        private bool _isBurning;
        private bool _isDetonated;
        private bool _detonationScheduled;
        private bool _isHeld;
        private float _thrownUntilTime = -10f;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private float _burnElapsed;
        private GameObject _lastAttacker;
        private bool _lastAttackerIsPlayer;
        private Coroutine _detonationCoroutine;
        private ParticleSystem _runtimeWarningVfx;
        private Light _runtimeWarningLight;

        public bool IsAlive => !_isDetonated && _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public float BlastRadius => blastRadius;

        // ITacOpsGrabbable
        public bool CanGrab => !_isDetonated && !_isHeld;
        public float MassKg => massKg;
        public string GrabPromptLabel => TacOpsLoc.Get(LocKey.PropNameBarrel);
        public Rigidbody Body => EnsureDynamicBody();
        public bool IsRecentlyThrown => Time.time <= _thrownUntilTime;

        public void MarkThrown(float durationSeconds = 3.5f)
        {
            _thrownUntilTime = Mathf.Max(_thrownUntilTime, Time.time + durationSeconds);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveBarrels.Clear();
            s_SharedSparkMaterial = null;
            s_SharedSparkTex = null;
        }

        public static void ResetAllBarrels()
        {
            for (int i = 0; i < ActiveBarrels.Count; i++)
            {
                if (ActiveBarrels[i] != null)
                {
                    ActiveBarrels[i].ResetBarrel();
                }
            }
        }

        private void Awake()
        {
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);

            if (barrelBody == null)
            {
                barrelBody = GetComponent<Rigidbody>();
            }

            if (barrelRenderers == null || barrelRenderers.Length == 0)
            {
                barrelRenderers = GetComponentsInChildren<Renderer>(true);
            }

            if (barrelCollider == null)
            {
                barrelCollider = GetComponent<Collider>();
                if (barrelCollider == null)
                {
                    CapsuleCollider cap = gameObject.AddComponent<CapsuleCollider>();
                    cap.center = new Vector3(0f, 0.46f, 0f);
                    cap.radius = 0.30f;
                    cap.height = 0.94f;
                    barrelCollider = cap;
                }
            }

            if (navObstacle == null)
            {
                navObstacle = GetComponent<NavMeshObstacle>();
            }
            ConfigureNavObstacle();

            _currentHealth = maxHealth;
        }

        private void OnEnable()
        {
            if (!ActiveBarrels.Contains(this))
            {
                ActiveBarrels.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveBarrels.Remove(this);
        }

        private void Update()
        {
            if (!_isBurning || _isDetonated || _detonationScheduled)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                return;
            }

            _burnElapsed += Time.deltaTime;

            Light activeLight = warningLight != null ? warningLight : _runtimeWarningLight;
            if (activeLight != null)
            {
                float flicker = 0.7f + Mathf.PerlinNoise(Time.time * 24f, transform.position.x) * 0.8f;
                activeLight.intensity = Mathf.Lerp(2.5f, 6.5f, _burnElapsed / Mathf.Max(0.5f, warningCookoffDuration)) * flicker;
            }

            if (_burnElapsed >= warningCookoffDuration)
            {
                _currentHealth = 0f;
                TriggerDetonation(_lastAttacker, _lastAttackerIsPlayer, 0f);
            }
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (_isDetonated)
            {
                return new HitResult
                {
                    Accepted = false,
                    SurfaceType = SurfaceType.Explosive,
                    TargetName = "EXPLOSIVE BARREL",
                    HitPoint = info.Point
                };
            }

            float damage = Mathf.Max(0f, info.Amount);
            _currentHealth = Mathf.Max(0f, _currentHealth - damage);

            if (info.Attacker != null)
            {
                _lastAttacker = info.Attacker;
                _lastAttackerIsPlayer = info.IsPlayerSource;
            }

            bool midAirOrShotgunInstant = IsRecentlyThrown
                || ((info.WeaponId == WeaponId.M870 || info.WeaponId == WeaponId.Chigurh) && Vector3.Distance(info.SourcePosition, info.Point) <= 6.5f);
            bool killed = _currentHealth <= 0.001f || midAirOrShotgunInstant;

            if (killed)
            {
                _currentHealth = 0f;
                float delay = (info.IsExplosive && !midAirOrShotgunInstant) ? chainReactionDelay : 0f;
                TriggerDetonation(_lastAttacker, _lastAttackerIsPlayer, delay);
            }
            else if (!_isBurning && _currentHealth <= maxHealth * warningThresholdNormalized)
            {
                EnterWarningBurnState();
            }

            return new HitResult
            {
                Accepted = true,
                DamageDealt = damage,
                Killed = killed,
                IsHeadshot = false,
                HitZone = HitZone.Torso,
                SurfaceType = SurfaceType.Explosive,
                TargetName = "EXPLOSIVE BARREL",
                ScoreAwarded = 0,
                HitPoint = info.Point
            };
        }

        public void OnGrabbed(GameObject holder)
        {
            _isHeld = true;
            _thrownUntilTime = -10f;
            if (holder != null)
            {
                _lastAttacker = holder;
                _lastAttackerIsPlayer = true;
            }
            EnsureDynamicBody();
            if (navObstacle != null)
            {
                navObstacle.carving = false;
                navObstacle.enabled = false;
            }
        }

        public void OnReleased(Vector3 releaseVelocity, bool wasThrown)
        {
            _isHeld = false;
            if (wasThrown)
            {
                MarkThrown();
            }
        }

        public void OnKicked(Vector3 kickOrigin, Vector3 kickDirection, float impulse, GameObject kicker)
        {
            if (_isDetonated)
            {
                return;
            }

            Vector3 dir = kickDirection.sqrMagnitude > 0.001f ? kickDirection.normalized : transform.forward;
            _lastAttacker = kicker;
            _lastAttackerIsPlayer = kicker != null
                && (kicker.CompareTag(TacOpsLayers.TagPlayer)
                    || kicker.GetComponent<TacOps.Player.TacOpsPlayerMotor>() != null);

            if (navObstacle != null)
            {
                navObstacle.carving = false;
                navObstacle.enabled = false;
            }

            Rigidbody rb = EnsureDynamicBody();
            rb.isKinematic = false;
            rb.WakeUp();
            rb.linearVelocity = dir * 15.5f + Vector3.up * 2.4f;
            rb.angularVelocity = Vector3.Cross(Vector3.up, dir) * 6.0f;
            MarkThrown();
        }

        private Rigidbody EnsureDynamicBody()
        {
            if (barrelBody == null)
            {
                barrelBody = GetComponent<Rigidbody>();
            }
            if (barrelBody == null)
            {
                barrelBody = gameObject.AddComponent<Rigidbody>();
                barrelBody.mass = massKg;
                barrelBody.linearDamping = 0.40f;
                barrelBody.angularDamping = 0.55f;
                barrelBody.interpolation = RigidbodyInterpolation.Interpolate;
                barrelBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                barrelBody.useGravity = true;
                barrelBody.isKinematic = false;
            }
            if (barrelCollider is MeshCollider mc)
            {
                mc.convex = true;
            }
            return barrelBody;
        }

        /// <summary>
        /// Cleanly restores this barrel to pristine intact state for match reset.
        /// </summary>
        public void ResetBarrel()
        {
            if (_detonationCoroutine != null)
            {
                StopCoroutine(_detonationCoroutine);
                _detonationCoroutine = null;
            }

            _currentHealth = maxHealth;
            _isBurning = false;
            _isDetonated = false;
            _detonationScheduled = false;
            _isHeld = false;
            _thrownUntilTime = -10f;
            _burnElapsed = 0f;
            _lastAttacker = null;
            _lastAttackerIsPlayer = false;

            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            if (barrelBody != null)
            {
                barrelBody.isKinematic = false;
                barrelBody.linearVelocity = Vector3.zero;
                barrelBody.angularVelocity = Vector3.zero;
            }

            SetVisualsAndCollisionActive(true);
            StopWarningEffects();
        }

        private void EnterWarningBurnState()
        {
            _isBurning = true;
            _burnElapsed = 0f;

            // Warn nearby enemies that this barrel is about to cook off (wide safety radius)!
            TacOpsSquadCoordinator.NotifyGrenadeDanger(transform.position, blastRadius * 1.35f);

            ParticleSystem vfx = warningFireVfx != null ? warningFireVfx : EnsureRuntimeWarningVfx();
            if (vfx != null && !vfx.isPlaying)
            {
                vfx.Play();
            }

            Light lightRef = warningLight != null ? warningLight : EnsureRuntimeWarningLight();
            if (lightRef != null)
            {
                lightRef.enabled = true;
            }
        }

        private void TriggerDetonation(GameObject attacker, bool isPlayerSource, float delaySeconds)
        {
            if (_isDetonated || _detonationScheduled)
            {
                return;
            }

            if (delaySeconds <= 0.001f)
            {
                DetonateNow(attacker, isPlayerSource);
            }
            else
            {
                _detonationScheduled = true;
                EnterWarningBurnState();
                _detonationCoroutine = StartCoroutine(DelayedDetonationRoutine(attacker, isPlayerSource, delaySeconds));
            }
        }

        private IEnumerator DelayedDetonationRoutine(GameObject attacker, bool isPlayerSource, float delay)
        {
            yield return new WaitForSeconds(delay);
            _detonationCoroutine = null;
            DetonateNow(attacker, isPlayerSource);
        }

        internal void DetonateNow(GameObject attacker, bool isPlayerSource)
        {
            if (_isDetonated)
            {
                return;
            }

            if (LanRoom.Playing) LanRoom.Current.Prop(this, Vector3.zero);
            _isDetonated = true;
            _isBurning = false;
            _detonationScheduled = false;

            Vector3 blastCenter = transform.position + Vector3.up * 0.5f;

            // Hide barrel visuals, disable collider & carving obstacle immediately so the LOS raycasts
            // don't hit this barrel's own collider and the NavMesh opens up cleanly.
            StopWarningEffects();
            SetVisualsAndCollisionActive(false);

            // Spawn explosion VFX, audio, sidechain duck, and camera trauma impulse.
            TacOpsServices.Vfx?.SpawnExplosion(blastCenter, blastRadius);
            TacOpsBreachAudio.Play(TacOpsBreachAudio.MegaExplosion, blastCenter, 1.0f);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.ExplosionBarrel, blastCenter, 0.85f, Random.Range(0.92f, 1.08f));
            TacOpsServices.Audio?.TriggerDuck(1.0f, 0.45f);
            TacOpsEvents.RaiseCameraImpulseRequested(0.95f, blastCenter);

            // Alert enemies just beyond direct radius to scatter.
            TacOpsSquadCoordinator.NotifyGrenadeDanger(blastCenter, blastRadius * 1.25f);

            // Apply LOS-checked radial damage to enemies, player, and nearby barrels + physics blast impulse.
            if (LanRoom.InRound && !LanRoom.Current.Host) return;
            _damagedTargetsScratch.Clear();
            _pushedBodiesScratch.Clear();

            int hitCount = Physics.OverlapSphereNonAlloc(
                blastCenter,
                blastRadius,
                _overlapBuffer,
                TacOpsLayers.ExplosionTargetMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null || col == barrelCollider)
                {
                    continue;
                }

                Vector3 closestPoint = col.ClosestPoint(blastCenter);
                float dist = Vector3.Distance(blastCenter, closestPoint);
                if (dist > blastRadius)
                {
                    continue;
                }

                // Check line-of-sight occlusion against indestructible walls/containers (soft destructibles always take blast).
                bool isDestructibleTarget = col.gameObject.layer == TacOpsLayers.Destructible || col.gameObject.layer == TacOpsLayers.HeldProp;
                if (!isDestructibleTarget && IsBlastOccludedByWorld(blastCenter, closestPoint, col))
                {
                    continue;
                }

                float falloff = 1f - Mathf.Clamp01(dist / blastRadius);
                float damageCurve = Mathf.Lerp(0.25f, 1.0f, falloff * falloff + 0.35f * falloff);
                damageCurve = Mathf.Clamp01(damageCurve);

                // Resolve logical IDamageable target and deduplicate by its EntityId so multi-hitbox enemies
                // only take blast damage ONCE per detonation!
                IDamageable damageable = ResolveLogicalDamageable(col, out EntityId targetKey);
                if (damageable != null && targetKey != EntityId.None && _damagedTargetsScratch.Add(targetKey))
                {
                    float maxDmg = ResolveMaxDamageForTarget(col, damageable);
                    Vector3 pushDir = (closestPoint - blastCenter);
                    if (pushDir.sqrMagnitude < 0.001f) pushDir = Vector3.up;
                    pushDir.Normalize();

                    DamageInfo blastInfo = new DamageInfo
                    {
                        Amount = maxDmg * damageCurve,
                        Point = closestPoint,
                        Normal = -pushDir,
                        Direction = pushDir,
                        Impulse = explosionForce * damageCurve,
                        HitZone = HitZone.Torso,
                        WeaponId = WeaponId.None,
                        SourcePosition = blastCenter,
                        Attacker = attacker != null ? attacker : gameObject,
                        IsPlayerSource = isPlayerSource,
                        IsExplosive = true,
                        IsMelee = false
                    };

                    HitResult result = damageable.ApplyDamage(in blastInfo);
                    if (result.Accepted && isPlayerSource && damageable is TacOpsEnemyAI)
                    {
                        TacOpsEvents.RaiseHitConfirmed(in result);
                    }
                }

                // Wake and launch any dynamic Rigidbodies (ragdolls, loose props) in blast radius.
                Rigidbody rb = col.attachedRigidbody;
                if (rb != null && !rb.isKinematic && _pushedBodiesScratch.Add(rb.GetEntityId()))
                {
                    rb.WakeUp();
                    rb.AddExplosionForce(explosionForce, blastCenter, blastRadius, upwardsModifier, ForceMode.Impulse);
                }
            }
        }

        private bool IsBlastOccludedByWorld(Vector3 blastOrigin, Vector3 targetPoint, Collider targetCollider)
        {
            Vector3 toTarget = targetPoint - blastOrigin;
            float dist = toTarget.magnitude;
            if (dist <= 0.35f)
            {
                return false;
            }

            if (Physics.Raycast(blastOrigin, toTarget / dist, out RaycastHit hit, dist - 0.1f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == targetCollider || hit.collider.transform.IsChildOf(targetCollider.transform.root))
                {
                    return false;
                }
                return true;
            }

            return false;
        }

        private static IDamageable ResolveLogicalDamageable(Collider col, out EntityId targetKey)
        {
            targetKey = EntityId.None;

            TacOpsHitbox hitbox = col.GetComponent<TacOpsHitbox>();
            if (hitbox != null && hitbox.Owner != null)
            {
                targetKey = hitbox.Owner.GetEntityId();
                return hitbox.Owner;
            }

            IDamageable direct = col.GetComponent<IDamageable>();
            if (direct == null)
            {
                direct = col.GetComponentInParent<IDamageable>();
            }

            if (direct is Component comp)
            {
                targetKey = comp.GetEntityId();
                return direct;
            }

            return null;
        }

        private float ResolveMaxDamageForTarget(Collider col, IDamageable target)
        {
            if (target is TacOpsExplosiveBarrel)
            {
                return maxBarrelDamage;
            }
            if (col.gameObject.layer == TacOpsLayers.Player || col.CompareTag(TacOpsLayers.TagPlayer))
            {
                return maxPlayerDamage;
            }
            return maxEnemyDamage;
        }

        private void ConfigureNavObstacle()
        {
            if (navObstacle == null) return;
            navObstacle.shape = NavMeshObstacleShape.Capsule;
            navObstacle.center = new Vector3(0f, 0.46f, 0f);
            navObstacle.radius = 0.34f;
            navObstacle.height = 0.96f;
            navObstacle.carving = true;
            navObstacle.carveOnlyStationary = true;
            navObstacle.carvingMoveThreshold = 0.1f;
            navObstacle.carvingTimeToStationary = 0.25f;
        }

        private void SetVisualsAndCollisionActive(bool active)
        {
            if (barrelRenderers != null)
            {
                for (int i = 0; i < barrelRenderers.Length; i++)
                {
                    if (barrelRenderers[i] != null)
                    {
                        barrelRenderers[i].enabled = active;
                    }
                }
            }

            if (barrelCollider != null)
            {
                barrelCollider.enabled = active;
            }

            if (barrelBody != null)
            {
                if (!active)
                {
                    if (!barrelBody.isKinematic)
                    {
                        barrelBody.linearVelocity = Vector3.zero;
                        barrelBody.angularVelocity = Vector3.zero;
                    }
                    barrelBody.isKinematic = true;
                }
                else
                {
                    barrelBody.isKinematic = false;
                }
            }

            if (navObstacle != null)
            {
                navObstacle.carving = active;
                navObstacle.enabled = active;
            }
        }

        private void StopWarningEffects()
        {
            if (warningFireVfx != null) warningFireVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_runtimeWarningVfx != null) _runtimeWarningVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (warningLight != null) warningLight.enabled = false;
            if (_runtimeWarningLight != null) _runtimeWarningLight.enabled = false;
        }

        private ParticleSystem EnsureRuntimeWarningVfx()
        {
            if (_runtimeWarningVfx != null)
            {
                return _runtimeWarningVfx;
            }

            GameObject go = new GameObject("BarrelWarningSparks");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, sparkEmissionHeight, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startColor = new ParticleSystem.MinMaxGradient(TacOpsPalette.AccentAmber, TacOpsPalette.ThreatCrimson);
            main.gravityModifier = 0.85f;
            main.maxParticles = 60;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 42f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = 0.12f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystemRenderer renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (s_SharedSparkTex == null)
            {
                Texture2D tex = new Texture2D(64, 64, TextureFormat.RGBA32, false)
                {
                    name = "Tex_TacOps_BarrelSpark",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                Color[] px = new Color[64 * 64];
                for (int y = 0; y < 64; y++)
                {
                    float ny = (y / 63f) * 2f - 1f;
                    for (int x = 0; x < 64; x++)
                    {
                        float nx = (x / 63f) * 2f - 1f;
                        float r = Mathf.Sqrt(nx * nx + ny * ny);
                        float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.0f);
                        px[y * 64 + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                tex.SetPixels(px);
                tex.Apply(false, true);
                s_SharedSparkTex = tex;
            }
            if (s_SharedSparkMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader != null)
                {
                    s_SharedSparkMaterial = new Material(shader) { name = "TacOps_BarrelSpark_Mat" };
                    s_SharedSparkMaterial.SetTexture("_BaseMap", s_SharedSparkTex);
                    s_SharedSparkMaterial.mainTexture = s_SharedSparkTex;
                    s_SharedSparkMaterial.SetColor("_BaseColor", TacOpsPalette.AccentAmber);
                    s_SharedSparkMaterial.SetFloat("_Surface", 1f);
                    s_SharedSparkMaterial.SetFloat("_Blend", 2f);
                    s_SharedSparkMaterial.SetFloat("_ZWrite", 0f);
                    s_SharedSparkMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    s_SharedSparkMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    s_SharedSparkMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    s_SharedSparkMaterial.renderQueue = 3000;
                }
            }

            if (renderer != null && s_SharedSparkMaterial != null)
            {
                renderer.sharedMaterial = s_SharedSparkMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            _runtimeWarningVfx = ps;
            return _runtimeWarningVfx;
        }

        private Light EnsureRuntimeWarningLight()
        {
            if (_runtimeWarningLight != null)
            {
                return _runtimeWarningLight;
            }

            GameObject go = new GameObject("BarrelWarningLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, sparkEmissionHeight + 0.15f, 0f);

            Light pt = go.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = TacOpsPalette.AccentAmber;
            pt.range = 4.5f;
            pt.intensity = 3.0f;
            pt.shadows = LightShadows.None;
            pt.enabled = false;

            _runtimeWarningLight = pt;
            return _runtimeWarningLight;
        }
    }
}

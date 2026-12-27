using System;
using System.Collections.Generic;
using UnityEngine;
using TacOps.AI;
using TacOps.Contracts;
using TacOps.UI;

namespace TacOps.Destruction
{
    /// <summary>
    /// Bright red pressurized propane rocket cylinder (Prop_PropaneTank.fbx) implementing
    /// IDamageable, ITacOpsGrabbable, and ITacOpsKickable.
    /// - Bullet puncture while resting -> ignites blazing flame jet from NozzleSocket, rockets wildly
    ///   across the room for 1.8s knocking down enemies, then triggers a massive 6.0m MegaExplosion
    ///   that breaches soft walls, doors, crates, and launches ragdolls!
    /// - Mid-Air / Thrown Detonation (tactical physics sandbox signature): shooting while airborne or recently
    ///   thrown (or hitting point-blank with M870 shotgun / explosion) triggers INSTANT MegaExplosion!
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsPropaneTank : MonoBehaviour, IDamageable, ITacOpsGrabbable, ITacOpsKickable
    {
        private enum TankState
        {
            Intact = 0,
            HissingJet = 1,
            Detonated = 2
        }

        private static readonly List<TacOpsPropaneTank> ActiveTanks = new List<TacOpsPropaneTank>(16);
        private static Material s_SharedJetFlameMat;
        private static Texture2D s_SharedJetFlameTex;

        [Header("Physics & Vitals")]
        [SerializeField] private float massKg = 12f;
        [Min(5f)] [SerializeField] private float punctureHealth = 22f;
        [Min(0.4f)] [SerializeField] private float jetFlightDuration = 1.80f;
        [SerializeField] private float jetThrustAcceleration = 42f;
        [SerializeField] private float jetImpactDetonateSpeed = 10.5f;
        [SerializeField] private float thrownDetonateWindowSeconds = 3.5f;

        [Header("Mega Shockwave Detonation")]
        [Min(3f)] [SerializeField] private float blastRadius = 6.0f;
        [Min(20f)] [SerializeField] private float maxEnemyDamage = 220f;
        [Min(10f)] [SerializeField] private float maxPlayerDamage = 60f;
        [Min(20f)] [SerializeField] private float maxDestructibleDamage = 180f;
        [SerializeField] private float explosionForce = 32f;
        [SerializeField] private float upwardsModifier = 1.35f;

        [Header("Scene Wiring (Auto-Discovered if Null)")]
        [SerializeField] private Rigidbody body;
        [SerializeField] private Transform nozzleSocket;
        [SerializeField] private Renderer[] tankRenderers = Array.Empty<Renderer>();
        [SerializeField] private Collider[] tankColliders = Array.Empty<Collider>();

        private readonly Collider[] _overlapBuffer = new Collider[64];
        private readonly HashSet<EntityId> _damagedScratch = new HashSet<EntityId>();
        private readonly HashSet<EntityId> _pushedBodiesScratch = new HashSet<EntityId>();

        private TankState _state = TankState.Intact;
        private float _currentHealth;
        private float _jetElapsed;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private bool _isHeld;
        private float _thrownUntilTime = -10f;
        private GameObject _lastAttacker;
        private bool _lastAttackerIsPlayer;
        private Vector3 _wobbleSeed;
        private ParticleSystem _jetVfx;
        private Light _jetLight;

        // IDamageable
        public bool IsAlive => _state != TankState.Detonated;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => punctureHealth;

        // ITacOpsGrabbable
        public bool CanGrab => _state == TankState.Intact && !_isHeld;
        public float MassKg => massKg;
        public string GrabPromptLabel => TacOpsLoc.Get(LocKey.PropNamePropane);
        public Rigidbody Body => body;

        public bool IsRecentlyThrown => Time.time <= _thrownUntilTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveTanks.Clear();
            s_SharedJetFlameMat = null;
            s_SharedJetFlameTex = null;
        }

        public static void ResetAllTanks()
        {
            for (int i = 0; i < ActiveTanks.Count; i++)
            {
                if (ActiveTanks[i] != null)
                {
                    ActiveTanks[i].ResetTank();
                }
            }
        }

        public void MarkThrown(float windowSeconds = -1f)
        {
            float dur = windowSeconds > 0f ? windowSeconds : thrownDetonateWindowSeconds;
            _thrownUntilTime = Mathf.Max(_thrownUntilTime, Time.time + dur);
        }

        private void Awake()
        {
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            _wobbleSeed = new Vector3(
                UnityEngine.Random.Range(1f, 50f),
                UnityEngine.Random.Range(51f, 100f),
                UnityEngine.Random.Range(101f, 150f));

            SetupComponents();
            _currentHealth = punctureHealth;
            _state = TankState.Intact;
        }

        private void OnEnable()
        {
            if (!ActiveTanks.Contains(this))
            {
                ActiveTanks.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveTanks.Remove(this);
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
            if (_state == TankState.Detonated || body == null)
            {
                return;
            }

            Vector3 dir = kickDirection.sqrMagnitude > 0.001f ? kickDirection.normalized : transform.forward;
            _lastAttacker = kicker;
            _lastAttackerIsPlayer = kicker != null
                && (kicker.CompareTag(TacOpsLayers.TagPlayer)
                    || kicker.GetComponent<TacOps.Player.TacOpsPlayerMotor>() != null);

            body.isKinematic = false;
            body.WakeUp();
            body.linearVelocity = dir * 16.0f + Vector3.up * 2.8f;
            body.angularVelocity = Vector3.Cross(Vector3.up, dir) * 7.5f;
            MarkThrown();
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (_state == TankState.Detonated)
            {
                return new HitResult
                {
                    Accepted = false,
                    SurfaceType = SurfaceType.Explosive,
                    TargetName = "PROPANE TANK",
                    HitPoint = info.Point
                };
            }

            if (info.Attacker != null)
            {
                _lastAttacker = info.Attacker;
                _lastAttackerIsPlayer = info.IsPlayerSource;
            }

            float dmg = Mathf.Max(0f, info.Amount);
            _currentHealth = Mathf.Max(0f, _currentHealth - dmg);

            float hitDist = Vector3.Distance(info.SourcePosition, info.Point);
            bool isShotgunPointBlank = (info.WeaponId == WeaponId.M870 || info.WeaponId == WeaponId.Chigurh) && hitDist <= 7.0f;
            bool isMidAirShot = IsRecentlyThrown || IsAirborneHighSpeed();

            // Mid-air thrown shot, explosion, close shotgun blast, or second shot while already jetting -> INSTANT MEGA DETONATION!
            if (info.IsExplosive || isMidAirShot || isShotgunPointBlank || _state == TankState.HissingJet)
            {
                DetonateNow(_lastAttacker, _lastAttackerIsPlayer);
            }
            else if (_currentHealth <= 0.001f || dmg >= 14f)
            {
                IgniteRocketJet(info.Direction);
            }

            return new HitResult
            {
                Accepted = true,
                DamageDealt = dmg,
                Killed = _state == TankState.Detonated,
                IsHeadshot = false,
                HitZone = HitZone.Torso,
                SurfaceType = SurfaceType.Explosive,
                TargetName = "PROPANE TANK",
                ScoreAwarded = 0,
                HitPoint = info.Point
            };
        }

        private void Update()
        {
            if (_state != TankState.HissingJet)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                return;
            }

            _jetElapsed += Time.deltaTime;

            if (_jetLight != null)
            {
                float flick = 0.75f + Mathf.PerlinNoise(Time.time * 28f, _wobbleSeed.x) * 0.85f;
                _jetLight.intensity = 6.2f * flick;
            }

            if (_jetElapsed >= jetFlightDuration)
            {
                DetonateNow(_lastAttacker, _lastAttackerIsPlayer);
            }
        }

        private void FixedUpdate()
        {
            if (_state != TankState.HissingJet || body == null || body.isKinematic)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                return;
            }

            // Blazing jet thrust opposite NozzleSocket (+Y points out of valve -> thrust pushes -up)
            Vector3 nozzleDir = nozzleSocket != null ? nozzleSocket.up : transform.up;
            Vector3 thrustDir = -nozzleDir;
            body.WakeUp();
            body.AddForce(thrustDir * jetThrustAcceleration, ForceMode.Acceleration);

            // Chaotic rocket wobble torque so cylinder careens thrillingly across the killhouse!
            float t = Time.time * 6.5f;
            Vector3 wobble = new Vector3(
                (Mathf.PerlinNoise(_wobbleSeed.x, t) - 0.5f) * 28f,
                (Mathf.PerlinNoise(_wobbleSeed.y, t) - 0.5f) * 18f,
                (Mathf.PerlinNoise(_wobbleSeed.z, t) - 0.5f) * 28f);
            body.AddTorque(wobble, ForceMode.Acceleration);

            if (body.linearVelocity.magnitude > 24f)
            {
                body.linearVelocity = body.linearVelocity.normalized * 24f;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (LanRoom.InRound && !LanRoom.Current.Host) return;
            if (_state == TankState.Detonated || collision == null)
            {
                return;
            }

            float impactSpeed = collision.relativeVelocity.magnitude;

            // Knock enemies flying if hit by a rocketing or high-speed thrown propane tank!
            TacOpsEnemyAI enemy = collision.collider.GetComponentInParent<TacOpsEnemyAI>();
            if (enemy != null && enemy.IsAlive && (impactSpeed >= 6.5f || _state == TankState.HissingJet))
            {
                Vector3 pushDir = body != null && body.linearVelocity.sqrMagnitude > 0.25f
                    ? body.linearVelocity.normalized
                    : transform.forward;
                float dmg = _state == TankState.HissingJet ? 95f : 55f;
                HitResult hit = enemy.ApplyKineticKnockback(pushDir, dmg, 14f, 4.0f, 0.85f, _lastAttacker != null ? _lastAttacker : gameObject, _lastAttackerIsPlayer);
                if (hit.Accepted && _lastAttackerIsPlayer)
                {
                    TacOpsEvents.RaiseHitConfirmed(in hit);
                }

                if (_state == TankState.HissingJet)
                {
                    DetonateNow(_lastAttacker, _lastAttackerIsPlayer);
                    return;
                }
            }

            if (_state == TankState.HissingJet && _jetElapsed >= 0.35f && impactSpeed >= jetImpactDetonateSpeed)
            {
                DetonateNow(_lastAttacker, _lastAttackerIsPlayer);
            }
        }

        public void ResetTank()
        {
            _state = TankState.Intact;
            _currentHealth = punctureHealth;
            _jetElapsed = 0f;
            _isHeld = false;
            _thrownUntilTime = -10f;
            _lastAttacker = null;
            _lastAttackerIsPlayer = false;

            StopJetEffects();
            SetVisualsAndCollidersActive(true);
            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);

            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            if (body != null)
            {
                body.isKinematic = false;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private void IgniteRocketJet(Vector3 shotDirection)
        {
            if (_state != TankState.Intact)
            {
                return;
            }

            _state = TankState.HissingJet;
            _jetElapsed = 0f;

            // Warn nearby enemies to scatter!
            TacOpsSquadCoordinator.NotifyGrenadeDanger(transform.position, blastRadius * 1.15f);

            if (body != null)
            {
                body.isKinematic = false;
                body.WakeUp();
                // Tip tank slightly along shot direction so it rockets horizontally across the room instead of drilling straight into the floor!
                Vector3 kickDir = shotDirection;
                kickDir.y = 0f;
                if (kickDir.sqrMagnitude < 0.01f) kickDir = transform.forward;
                kickDir.Normalize();

                Vector3 tiltAxis = Vector3.Cross(Vector3.up, kickDir);
                if (tiltAxis.sqrMagnitude < 0.001f) tiltAxis = transform.right;
                body.angularVelocity = tiltAxis.normalized * 6.5f + Vector3.up * UnityEngine.Random.Range(-5f, 5f);
                body.linearVelocity += kickDir * 7.2f + Vector3.up * 2.4f;
            }

            StartJetEffects();
            TacOpsBreachAudio.Play(TacOpsBreachAudio.PropaneHiss, transform.position, 1.0f);
        }

        internal void DetonateNow(GameObject attacker, bool isPlayerSource)
        {
            if (_state == TankState.Detonated)
            {
                return;
            }

            if (LanRoom.Playing) LanRoom.Current.Prop(this, Vector3.zero);
            _state = TankState.Detonated;
            _isHeld = false;
            Vector3 blastCenter = transform.position + Vector3.up * 0.35f;

            StopJetEffects();
            SetVisualsAndCollidersActive(false);

            // Mega shockwave VFX, audio, duck, camera trauma & squad danger ping
            TacOpsServices.Vfx?.SpawnExplosion(blastCenter, blastRadius);
            TacOpsBreachAudio.Play(TacOpsBreachAudio.MegaExplosion, blastCenter, 1.0f);
            TacOpsServices.Audio?.TriggerDuck(1.0f, 0.50f);
            TacOpsEvents.RaiseCameraImpulseRequested(1.0f, blastCenter);
            TacOpsEvents.RaiseAudibleThreatEmitted(blastCenter, blastRadius * 4.5f, isPlayerSource);
            TacOpsSquadCoordinator.NotifyGrenadeDanger(blastCenter, blastRadius * 1.35f);

            if (LanRoom.InRound && !LanRoom.Current.Host) return;
            ApplyShockwaveDamageAndImpulse(blastCenter, attacker, isPlayerSource);
        }

        private void ApplyShockwaveDamageAndImpulse(Vector3 blastCenter, GameObject attacker, bool isPlayerSource)
        {
            _damagedScratch.Clear();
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
                if (col == null || col.transform.IsChildOf(transform))
                {
                    continue;
                }

                Vector3 closest = col.ClosestPoint(blastCenter);
                float dist = Vector3.Distance(blastCenter, closest);
                if (dist > blastRadius)
                {
                    continue;
                }

                bool isDestructible = col.gameObject.layer == TacOpsLayers.Destructible || col.gameObject.layer == TacOpsLayers.HeldProp;
                if (!isDestructible && IsOccludedByIndestructibleCover(blastCenter, closest, col))
                {
                    continue;
                }

                float falloff = 1f - Mathf.Clamp01(dist / blastRadius);
                float curve = Mathf.Clamp01(Mathf.Lerp(0.30f, 1.0f, falloff * falloff + 0.35f * falloff));

                IDamageable dmgTarget = ResolveDamageable(col, out EntityId key);
                if (dmgTarget != null && key != EntityId.None && _damagedScratch.Add(key))
                {
                    float maxDmg = ResolveMaxDamage(col, dmgTarget);
                    Vector3 dir = closest - blastCenter;
                    if (dir.sqrMagnitude < 0.001f) dir = Vector3.up;
                    dir.Normalize();

                    DamageInfo blastInfo = new DamageInfo
                    {
                        Amount = maxDmg * curve,
                        Point = closest,
                        Normal = -dir,
                        Direction = dir,
                        Impulse = explosionForce * curve,
                        HitZone = HitZone.Torso,
                        WeaponId = WeaponId.None,
                        SourcePosition = blastCenter,
                        Attacker = attacker != null ? attacker : gameObject,
                        IsPlayerSource = isPlayerSource,
                        IsExplosive = true,
                        IsMelee = false
                    };

                    HitResult res = dmgTarget.ApplyDamage(in blastInfo);
                    if (res.Accepted && isPlayerSource && dmgTarget is TacOpsEnemyAI)
                    {
                        TacOpsEvents.RaiseHitConfirmed(in res);
                    }
                }

                Rigidbody rb = col.attachedRigidbody;
                if (rb != null && rb != body && !rb.isKinematic && _pushedBodiesScratch.Add(rb.GetEntityId()))
                {
                    rb.WakeUp();
                    rb.AddExplosionForce(explosionForce, blastCenter, blastRadius, upwardsModifier, ForceMode.Impulse);
                }
            }

            // Second quick overlap pass so freshly ragdolled enemies also receive explosive launch!
            int postCount = Physics.OverlapSphereNonAlloc(
                blastCenter,
                blastRadius,
                _overlapBuffer,
                TacOpsLayers.RagdollMask | TacOpsLayers.DestructibleMask | TacOpsLayers.HeldPropMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < postCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;
                Rigidbody rb = col.attachedRigidbody;
                if (rb != null && rb != body && !rb.isKinematic && _pushedBodiesScratch.Add(rb.GetEntityId()))
                {
                    rb.WakeUp();
                    rb.AddExplosionForce(explosionForce, blastCenter, blastRadius, upwardsModifier, ForceMode.Impulse);
                }
            }
        }

        private bool IsAirborneHighSpeed()
        {
            if (body == null || body.isKinematic) return false;
            if (body.linearVelocity.magnitude >= 5.5f) return true;
            return !Physics.Raycast(transform.position + Vector3.up * 0.15f, Vector3.down, 0.55f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore);
        }

        private static bool IsOccludedByIndestructibleCover(Vector3 origin, Vector3 targetPoint, Collider targetCollider)
        {
            Vector3 toTarget = targetPoint - origin;
            float dist = toTarget.magnitude;
            if (dist <= 0.35f) return false;

            if (Physics.Raycast(origin, toTarget / dist, out RaycastHit hit, dist - 0.12f, TacOpsLayers.EnvironmentMask | TacOpsLayers.DefaultMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == targetCollider || hit.collider.transform.IsChildOf(targetCollider.transform.root))
                {
                    return false;
                }
                return true;
            }
            return false;
        }

        private static IDamageable ResolveDamageable(Collider col, out EntityId key)
        {
            key = EntityId.None;
            TacOpsHitbox hb = col.GetComponent<TacOpsHitbox>();
            if (hb != null && hb.Owner != null)
            {
                key = hb.Owner.GetEntityId();
                return hb.Owner;
            }

            IDamageable direct = col.GetComponent<IDamageable>() ?? col.GetComponentInParent<IDamageable>();
            if (direct is Component comp)
            {
                key = comp.GetEntityId();
                return direct;
            }
            return null;
        }

        private float ResolveMaxDamage(Collider col, IDamageable target)
        {
            if (col.gameObject.layer == TacOpsLayers.Player || col.CompareTag(TacOpsLayers.TagPlayer))
            {
                return maxPlayerDamage;
            }
            if (target is TacOpsEnemyAI)
            {
                return maxEnemyDamage;
            }
            return maxDestructibleDamage;
        }

        private void SetupComponents()
        {
            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);
            gameObject.tag = TacOpsLayers.TagDestructible;

            if (body == null)
            {
                body = GetComponent<Rigidbody>() ?? gameObject.AddComponent<Rigidbody>();
            }
            body.mass = massKg;
            body.linearDamping = 0.25f;
            body.angularDamping = 0.45f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.useGravity = true;
            body.isKinematic = false;

            if (nozzleSocket == null)
            {
                Transform[] children = GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < children.Length; i++)
                {
                    if (children[i].name.IndexOf("Nozzle", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        nozzleSocket = children[i];
                        break;
                    }
                }
            }

            if (tankRenderers == null || tankRenderers.Length == 0)
            {
                tankRenderers = GetComponentsInChildren<Renderer>(true);
            }

            if (tankColliders == null || tankColliders.Length == 0)
            {
                tankColliders = GetComponentsInChildren<Collider>(true);
            }

            if (tankColliders.Length == 0)
            {
                CapsuleCollider cap = gameObject.AddComponent<CapsuleCollider>();
                cap.center = new Vector3(0f, 0.36f, 0f);
                cap.radius = 0.155f;
                cap.height = 0.72f;
                tankColliders = new Collider[] { cap };
            }
            else
            {
                for (int i = 0; i < tankColliders.Length; i++)
                {
                    if (tankColliders[i] is MeshCollider mc)
                    {
                        mc.convex = true;
                    }
                }
            }
        }

        private void SetVisualsAndCollidersActive(bool active)
        {
            if (tankRenderers != null)
            {
                for (int i = 0; i < tankRenderers.Length; i++)
                {
                    if (tankRenderers[i] != null) tankRenderers[i].enabled = active;
                }
            }
            if (tankColliders != null)
            {
                for (int i = 0; i < tankColliders.Length; i++)
                {
                    if (tankColliders[i] != null) tankColliders[i].enabled = active;
                }
            }
            if (body != null)
            {
                if (!active)
                {
                    if (!body.isKinematic)
                    {
                        body.linearVelocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                    }
                    body.isKinematic = true;
                }
                else
                {
                    body.isKinematic = false;
                }
            }
        }

        private void StartJetEffects()
        {
            Transform anchor = nozzleSocket != null ? nozzleSocket : transform;
            Vector3 localOffset = nozzleSocket != null ? Vector3.zero : new Vector3(0f, 0.72f, 0f);

            if (_jetVfx == null)
            {
                GameObject go = new GameObject("PropaneFlameJet");
                go.transform.SetParent(anchor, false);
                go.transform.localPosition = localOffset;
                go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

                _jetVfx = go.AddComponent<ParticleSystem>();
                _jetVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                ParticleSystem.MainModule main = _jetVfx.main;
                main.playOnAwake = false;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(9f, 16f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1.0f, 0.85f, 0.28f, 1f),
                    new Color(1.0f, 0.28f, 0.05f, 1f));
                main.maxParticles = 120;

                ParticleSystem.EmissionModule em = _jetVfx.emission;
                em.rateOverTime = 140f;

                ParticleSystem.ShapeModule sh = _jetVfx.shape;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 11f;
                sh.radius = 0.03f;

                ParticleSystemRenderer psr = _jetVfx.GetComponent<ParticleSystemRenderer>();
                if (s_SharedJetFlameTex == null)
                {
                    s_SharedJetFlameTex = CreateSoftRadialParticleTexture("Tex_TacOps_PropaneJet", 64, 1.85f);
                }
                if (s_SharedJetFlameMat == null)
                {
                    Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Universal Render Pipeline/Unlit");
                    if (shader != null)
                    {
                        s_SharedJetFlameMat = new Material(shader) { name = "TacOps_PropaneJet_Mat" };
                        s_SharedJetFlameMat.SetTexture("_BaseMap", s_SharedJetFlameTex);
                        s_SharedJetFlameMat.mainTexture = s_SharedJetFlameTex;
                        s_SharedJetFlameMat.SetColor("_BaseColor", new Color(1.0f, 0.72f, 0.24f, 1f));
                        s_SharedJetFlameMat.SetFloat("_Surface", 1f);
                        s_SharedJetFlameMat.SetFloat("_Blend", 2f);
                        s_SharedJetFlameMat.SetFloat("_ZWrite", 0f);
                        s_SharedJetFlameMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        s_SharedJetFlameMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                        s_SharedJetFlameMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        s_SharedJetFlameMat.renderQueue = 3000;
                    }
                }
                if (psr != null && s_SharedJetFlameMat != null)
                {
                    psr.sharedMaterial = s_SharedJetFlameMat;
                    psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            if (_jetLight == null)
            {
                GameObject lgo = new GameObject("PropaneJetLight");
                lgo.transform.SetParent(anchor, false);
                lgo.transform.localPosition = localOffset + Vector3.up * 0.08f;
                _jetLight = lgo.AddComponent<Light>();
                _jetLight.type = LightType.Point;
                _jetLight.color = new Color(1.0f, 0.56f, 0.15f, 1f);
                _jetLight.range = 6.5f;
                _jetLight.intensity = 5.5f;
                _jetLight.shadows = LightShadows.None;
            }

            _jetVfx.Play();
            _jetLight.enabled = true;
        }

        private static Texture2D CreateSoftRadialParticleTexture(string texName, int size, float power)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = texName,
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
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), power);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private void StopJetEffects()
        {
            if (_jetVfx != null) _jetVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_jetLight != null) _jetLight.enabled = false;
        }
    }
}

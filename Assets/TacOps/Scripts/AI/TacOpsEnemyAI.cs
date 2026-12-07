using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TacOps.Audio;
using TacOps.Contracts;
using TacOps.Destruction;
using TacOps.Player;
using TacOps.UI;
using TacOps.VFX;
using TacOps.Weapons;

namespace TacOps.AI
{
    public enum EnemyState
    {
        AdvanceCover = 0,
        InCover = 1,
        PeekFire = 2,
        Flank = 3,
        EvadeGrenade = 4,
        HitStagger = 5,
        Dead = 6
    }

    /// <summary>
    /// Tactical Free-For-All (FFA) combatant powered by NavMeshAgent + SquadCoordinator + Procedural Animator + Ragdoll.
    /// Scans and engages BOTH the Player and all other living bots, adapts dynamically to the 4 BotDifficulty tiers
    /// (Recruit / Veteran / Elite / Master), supports 2.5s spawn invulnerability cyan rim pulse and 0.09s hit-rim flash,
    /// and emits OnEnemyHitVisual events for world-space hit readability.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class TacOpsEnemyAI : MonoBehaviour, IDamageable, IRadarTrackable
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static int s_NextKillFeedId = 1;
        private static int s_NextBotSerial = 1;
        private static float s_NextGlobalBotGrenadeTime;

        private readonly struct DifficultyTuning
        {
            public readonly float ReactionSeconds;
            public readonly float AimSpreadDegrees;
            public readonly int BurstMinShots;
            public readonly int BurstMaxShots;
            public readonly float BurstCooldownMult;
            public readonly float FlankWeightMult;
            public readonly float HeadshotChanceVsPlayer;
            public readonly bool AllowCombatStrafe;
            public readonly float StrafeSpeedMult;

            public DifficultyTuning(
                float reactionSeconds,
                float aimSpreadDegrees,
                int burstMinShots,
                int burstMaxShots,
                float burstCooldownMult,
                float flankWeightMult,
                float headshotChanceVsPlayer,
                bool allowCombatStrafe,
                float strafeSpeedMult)
            {
                ReactionSeconds = reactionSeconds;
                AimSpreadDegrees = aimSpreadDegrees;
                BurstMinShots = burstMinShots;
                BurstMaxShots = burstMaxShots;
                BurstCooldownMult = burstCooldownMult;
                FlankWeightMult = flankWeightMult;
                HeadshotChanceVsPlayer = headshotChanceVsPlayer;
                AllowCombatStrafe = allowCombatStrafe;
                StrafeSpeedMult = strafeSpeedMult;
            }
        }

        [Header("Archetype & Core Components")]
        [SerializeField] private EnemyArchetypeSO archetype;
        [SerializeField] private TacOpsEnemyAnimator enemyAnimator;
        [SerializeField] private TacOpsEnemyRagdoll enemyRagdoll;
        [SerializeField] private Collider bodyCollider;

        [Header("Socket Overrides (Optional)")]
        [SerializeField] private Transform muzzleSocketOverride;
        [SerializeField] private Transform eyeOriginOverride;

        [Header("Safety & Auto-Setup")]
        [SerializeField] private bool autoBuildHitboxesIfMissing = true;
        [SerializeField] private float defaultEyeHeight = 1.62f;
        [SerializeField] private float crouchEyeHeight = 1.05f;
        [SerializeField] private float coverArrivalThreshold = 0.72f;

        private NavMeshAgent _agent;
        private TacOpsSquadCoordinator _coordinator;
        private Transform _playerTransform;
        private CharacterController _playerCharacterController;
        private TacOpsPlayerMotor _playerMotor;
        private TacOpsPlayerHealth _playerHealth;
        private Action<TacOpsEnemyAI, KillFeedEntry> _onKilledCallback;

        // FFA dynamic target selection (Player or another living Bot)
        private bool _targetingPlayer = true;
        private TacOpsEnemyAI _targetBot;
        private float _nextTargetScanTime;
        private GameObject _lastAttackerObject;
        private float _strafeSign = 1f;
        private float _nextStrafeFlipTime;
        private int _botSerialNumber = 1;
        private int _botSlotId = -1;
        private WeaponId _assignedWeaponId = WeaponId.None;
        private BotWeaponCombatProfile _weaponProfile;
        private bool _hasWeaponProfile;

        public WeaponId EquippedWeaponId => _assignedWeaponId != WeaponId.None
            ? _assignedWeaponId
            : (archetype != null ? archetype.WeaponId : WeaponId.M4A1);
        public int BotSlotId => _botSlotId > 0 ? _botSlotId : _botSerialNumber;
        public BotWeaponCombatProfile ActiveWeaponProfile => _hasWeaponProfile
            ? _weaponProfile
            : TacOpsEnemyPresets.GetBotWeaponProfile(EquippedWeaponId);

        // Spawn invulnerability & hit-rim flash visual state (MaterialPropertyBlock)
        private float _invulnRemaining;
        private float _hitFlashRemaining;
        private bool _hitFlashIsHeadshot;
        private bool _hitFlashIsArmor;
        private bool _hitFlashIsArmorBreak;
        private bool _rimMpbActive;
        private Renderer[] _rimVisualRenderers;
        private MaterialPropertyBlock _rimPropBlock;
        private readonly RaycastHit[] _botRayHitBuffer = new RaycastHit[16];

        private EntityId _entityId;
        private EnemyState _state = EnemyState.AdvanceCover;
        private TacOpsCoverPoint _currentCover;
        private Vector3 _peekPosition;
        private Vector3 _evadeHazardPos;
        private float _evadeHazardRadius;

        private float _currentHealth = 100f;
        private float _maxHealth = 100f;
        private float _currentBodyArmor;
        private float _maxBodyArmor;
        private float _currentHelmetArmor;
        private float _maxHelmetArmor;
        private int _lastHitFrame = -10;
        private bool _lastHitWasArmor;
        private bool _lastHitBrokeArmor;
        private bool _lastHitBrokeHelmet;
        private int _ammoInMag = 30;
        private bool _isReloading;
        private float _reloadEndTime;
        private bool _isCurrentMoveSprint;

        private float _stateEnterTime;
        private float _nextDecisionTime;
        private float _nextCoverEvalTime;
        private float _nextBurstAllowedTime;
        private float _staggerEndTime;
        private float _evadeEndTime;
        private float _lastShotTime = -99f;
        private float _lastTookDamageTime = -99f;
        private float _staggerDamageAccum;
        private float _staggerResetTime;
        private float _microStaggerEndTime;
        private float _desiredAgentSpeed = 3.4f;
        private bool _microStaggerSpeedApplied;
        private float _flankEndTime;
        private float _lostLosInPeekTime = -1f;

        // Burst & Telegraph runtime counters
        private bool _telegraphCompleted;
        private float _telegraphElapsed;
        private int _shotsRemainingInBurst;
        private float _nextBurstShotTime;

        // Explosion deduplication across multi-hitbox overlaps in the same detonation
        private float _lastExplosionTime = -10f;
        private Vector3 _lastExplosionOrigin;

        // Phase 9B kinetic knockback slide (kick / breached door slam / rocketing propane impact)
        private Vector3 _knockbackVelocity;
        private float _knockbackRemaining;
        private bool _knockbackWallSlamArmed;
        private GameObject _knockbackAttacker;
        private bool _knockbackIsPlayerSource;

        // Phase 17 tactical AI upgrades: frag grenades, intentional breaching, corner peek lean & stuck recovery
        private float _nextGrenadeAllowedTime = 12f;
        private bool _pendingGrenadeThrow;
        private float _grenadeWindupEndTime;
        private Vector3 _pendingGrenadeLandPos;
        private Vector3 _pendingGrenadeLaunchVel;
        private float _pendingGrenadeFuseSeconds;
        private Vector3 _lastKnownTargetPos;
        private float _lastSawTargetTime = -99f;
        private Vector3 _targetCampAnchor;
        private float _targetCampDuration;
        private float _lastCampUpdateTime;

        private bool _isBreachBurstActive;
        private Vector3 _breachAimWorldPoint;
        private float _nextBreachBurstAllowedTime;
        private float _nextDoorKickAllowedTime;
        private float _nextDoorProbeTime;

        private float _activePeekLeanTarget;
        private float _activePeekLeanCurrent;

        private Vector3 _stuckSamplePos;
        private float _stuckSampleTimer;
        private int _consecutiveStuckCount;
        private float _stuckRecoverySign = 1f;

        private bool _initialized;
        private bool _runtimeCreatedArchetype;
        private readonly List<TacOpsHitbox> _hitboxes = new List<TacOpsHitbox>(12);

        // Held 3P weapon visual references (hidden on death when dropping physical TacOpsWeaponPickup; restored on reuse)
        private Transform _heldWeaponMount;
        private Transform _heldWeaponMountOriginalParent;
        private Vector3 _heldWeaponMountLocalPos;
        private Quaternion _heldWeaponMountLocalRot = Quaternion.identity;
        private Vector3 _heldWeaponMountLocalScale = Vector3.one;
        private readonly List<MeshRenderer> _heldWeaponRenderers = new List<MeshRenderer>(4);
        private bool _heldWeaponVisualsCached;
        private bool _droppedWeaponOnDeath;

        public EntityId EntityKey => _entityId;
        public EnemyArchetypeSO Archetype => archetype;
        public EnemyRole Role => archetype != null ? archetype.Role : EnemyRole.Rifleman;
        public bool HasHeavyArmor => Role == EnemyRole.HeavyGunner || Role == EnemyRole.Commander;
        public float CurrentBodyArmor => _currentBodyArmor;
        public float MaxBodyArmor => _maxBodyArmor;
        public float CurrentHelmetArmor => _currentHelmetArmor;
        public float MaxHelmetArmor => _maxHelmetArmor;
        public bool HasRemainingBodyArmor => _currentBodyArmor > 0.01f;
        public bool HasRemainingHelmetArmor => _currentHelmetArmor > 0.01f;
        public int LastHitFrame => _lastHitFrame;
        public bool LastHitWasArmor => _lastHitWasArmor;
        public bool LastHitBrokeArmor => _lastHitBrokeArmor;
        public bool LastHitBrokeHelmet => _lastHitBrokeHelmet;
        public EnemyState CurrentState => _state;
        public float GrenadeEvadeRadius => archetype != null ? archetype.GrenadeEvadeRadius : 7.5f;
        public bool IsInvulnerable => _invulnRemaining > 0.001f;
        public float InvulnRemaining => _invulnRemaining;
        public string Callsign => FormatBotCallsign(Role, _botSerialNumber);

        // IDamageable
        public bool IsAlive => _state != EnemyState.Dead && _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => _maxHealth;

        // IRadarTrackable
        public int TrackId => _entityId.GetHashCode();
        public Vector3 WorldPosition => transform.position;
        public Vector3 WorldForward => transform.forward;
        public bool IsActiveOnRadar => IsAlive && gameObject.activeInHierarchy;
        public bool IsHostile => true;
        public bool IsFiringRecently => Time.time - _lastShotTime <= 2.2f;
        public bool IsObjective => false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCounters()
        {
            s_NextKillFeedId = 1;
            s_NextBotSerial = 1;
            s_NextGlobalBotGrenadeTime = 0f;
        }

        public static void ResetBotSerialCounter()
        {
            s_NextBotSerial = 1;
            s_NextGlobalBotGrenadeTime = 0f;
        }

        public void GrantSpawnInvulnerability(float durationSeconds)
        {
            _invulnRemaining = Mathf.Max(0f, durationSeconds);
            CacheRimVisualRenderersIfNeeded();
            UpdateVisualRimEffects(0f);
        }

        public void TriggerHitRimFlash(bool isHeadshot, bool isArmorHit, bool isArmorBreak = false)
        {
            _hitFlashRemaining = isArmorBreak ? 0.16f : 0.095f;
            _hitFlashIsHeadshot = isHeadshot;
            _hitFlashIsArmor = isArmorHit;
            _hitFlashIsArmorBreak = isArmorBreak;
            CacheRimVisualRenderersIfNeeded();
            UpdateVisualRimEffects(0f);
        }

        private void Awake()
        {
            _entityId = GetEntityId();
            _agent = GetComponent<NavMeshAgent>();

            if (enemyAnimator == null)
            {
                enemyAnimator = GetComponent<TacOpsEnemyAnimator>();
                if (enemyAnimator == null)
                {
                    enemyAnimator = gameObject.AddComponent<TacOpsEnemyAnimator>();
                }
            }

            if (enemyRagdoll == null)
            {
                enemyRagdoll = GetComponent<TacOpsEnemyRagdoll>();
                if (enemyRagdoll == null)
                {
                    enemyRagdoll = gameObject.AddComponent<TacOpsEnemyRagdoll>();
                }
            }

            if (bodyCollider == null)
            {
                bodyCollider = GetComponent<Collider>();
            }
        }

        private void Start()
        {
            if (!_initialized)
            {
                Initialize(archetype, TacOpsSquadCoordinator.Instance, null, null);
            }
        }

        private void OnDisable()
        {
            TacOpsServices.UnregisterRadarTrackable(this);
            if (_coordinator != null)
            {
                _coordinator.UnregisterUnit(this);
            }
        }

        private void OnDestroy()
        {
            TacOpsServices.UnregisterRadarTrackable(this);
            if (_coordinator != null)
            {
                _coordinator.UnregisterUnit(this);
            }
            if (_runtimeCreatedArchetype && archetype != null)
            {
                Destroy(archetype);
                archetype = null;
            }
        }

        /// <summary>
        /// Deterministic entry point called by TacOpsWaveDirector (or Start fallback) to spawn and activate this unit.
        /// </summary>
        public void Initialize(
            EnemyArchetypeSO assignedArchetype,
            TacOpsSquadCoordinator coordinator,
            Transform playerTarget,
            Action<TacOpsEnemyAI, KillFeedEntry> onKilledCallback)
        {
            Initialize(assignedArchetype, coordinator, playerTarget, onKilledCallback, persistentSlotId: -1, weaponVariationSeed: 0);
        }

        /// <summary>
        /// Persistent-slot overload allowing TacOpsWaveDirector to reuse fixed bot slot identities (01..16)
        /// across respawns while varying weapon loadouts cleanly.
        /// </summary>
        public void Initialize(
            EnemyArchetypeSO assignedArchetype,
            TacOpsSquadCoordinator coordinator,
            Transform playerTarget,
            Action<TacOpsEnemyAI, KillFeedEntry> onKilledCallback,
            int persistentSlotId,
            int weaponVariationSeed = 0)
        {
            if (assignedArchetype != null)
            {
                archetype = assignedArchetype;
            }
            else if (archetype == null)
            {
                archetype = TacOpsEnemyPresets.CreateRuntimePreset(EnemyRole.Rifleman);
                _runtimeCreatedArchetype = true;
            }

            _coordinator = coordinator != null ? coordinator : TacOpsSquadCoordinator.Instance;
            if (_coordinator == null)
            {
                _coordinator = FindAnyObjectByType<TacOpsSquadCoordinator>();
            }

            _onKilledCallback = onKilledCallback;

            if (playerTarget != null)
            {
                SetPlayerTarget(playerTarget);
            }
            else if (_coordinator != null && _coordinator.PlayerTransform != null)
            {
                SetPlayerTarget(_coordinator.PlayerTransform);
            }
            else
            {
                GameObject tagged = GameObject.FindWithTag(TacOpsLayers.TagPlayer);
                if (tagged != null)
                {
                    SetPlayerTarget(tagged.transform);
                }
            }

            if (persistentSlotId >= 1)
            {
                _botSlotId = persistentSlotId;
                _botSerialNumber = persistentSlotId;
            }
            else
            {
                _botSlotId = -1;
                _botSerialNumber = s_NextBotSerial++;
            }

            _assignedWeaponId = TacOpsEnemyPresets.PickVariedBotWeapon(Role, _botSerialNumber + Mathf.Max(0, weaponVariationSeed));
            _weaponProfile = TacOpsEnemyPresets.GetBotWeaponProfile(EquippedWeaponId);
            _hasWeaponProfile = true;

            _strafeSign = UnityEngine.Random.value > 0.5f ? 1f : -1f;
            _nextStrafeFlipTime = Time.time + UnityEngine.Random.Range(0.75f, 1.45f);
            _targetingPlayer = true;
            _targetBot = null;
            _lastAttackerObject = null;
            _nextTargetScanTime = Time.time;

            _maxHealth = Mathf.Max(10f, archetype.MaxHealth);
            _currentHealth = _maxHealth;
            InitializeReactiveArmorPools(Role);
            _lastHitFrame = -10;
            _lastHitWasArmor = false;
            _lastHitBrokeArmor = false;
            _lastHitBrokeHelmet = false;
            _ammoInMag = Mathf.Max(1, _weaponProfile.MagazineCapacity);
            _isReloading = false;
            _state = EnemyState.AdvanceCover;
            _stateEnterTime = Time.time;
            _nextBurstAllowedTime = Time.time + UnityEngine.Random.Range(0.45f, 1.15f);
            _nextDecisionTime = Time.time + UnityEngine.Random.Range(0.15f, 0.45f);

            // Reset tactical upgrade timers
            _pendingGrenadeThrow = false;
            _nextGrenadeAllowedTime = Time.time + UnityEngine.Random.Range(9.5f, 17.5f);
            _lastSawTargetTime = -99f;
            _lastKnownTargetPos = transform.position + transform.forward * 12f;
            _targetCampAnchor = _lastKnownTargetPos;
            _targetCampDuration = 0f;
            _lastCampUpdateTime = Time.time;

            _isBreachBurstActive = false;
            _nextBreachBurstAllowedTime = Time.time + UnityEngine.Random.Range(2.8f, 6.2f);
            _nextDoorKickAllowedTime = Time.time + 0.6f;
            _nextDoorProbeTime = Time.time + UnityEngine.Random.Range(0.05f, 0.26f);

            _activePeekLeanTarget = 0f;
            _activePeekLeanCurrent = 0f;

            _stuckSamplePos = transform.position;
            _stuckSampleTimer = 0f;
            _consecutiveStuckCount = 0;
            _stuckRecoverySign = UnityEngine.Random.value > 0.5f ? 1f : -1f;

            CacheAndRestoreHeldWeaponVisuals();
            CacheRimVisualRenderersIfNeeded();
            ConfigureNavMeshAgent();
            EnsureHitboxesWired();

            if (enemyAnimator != null)
            {
                enemyAnimator.SetLocomotionReferenceSpeeds(archetype.WalkSpeed, archetype.SprintSpeed);
                enemyAnimator.SetReloading(false);
                enemyAnimator.SetCrouch(false);
                enemyAnimator.SetSprinting(false);
            }

            if (_coordinator != null)
            {
                _coordinator.RegisterUnit(this);
            }
            TacOpsServices.RegisterRadarTrackable(this);

            _initialized = true;

            // Choose opening tactical maneuver based on role.
            if (Role == EnemyRole.Rusher && _coordinator != null && _coordinator.RequestFlankSlot(this))
            {
                EnterState(EnemyState.Flank);
            }
            else
            {
                EnterState(EnemyState.AdvanceCover);
            }
        }

        public float GetZoneMultiplier(HitZone zone)
        {
            if (archetype == null)
            {
                switch (zone)
                {
                    case HitZone.Head:       return 2.0f;
                    case HitZone.ArmorVisor: return 2.5f;
                    case HitZone.Limb:       return 0.75f;
                    default:                 return 1.0f;
                }
            }

            switch (zone)
            {
                case HitZone.Head:       return archetype.HeadDamageMultiplier;
                case HitZone.ArmorVisor: return archetype.VisorDamageMultiplier;
                case HitZone.Limb:       return archetype.LimbDamageMultiplier;
                case HitZone.Torso:
                default:                 return 1.0f;
            }
        }

        /// <summary>
        /// Direct IDamageable entry point (e.g. explosive splash hitting root body or melee check).
        /// </summary>
        public HitResult ApplyDamage(in DamageInfo info)
        {
            return ReceiveHitboxDamage(in info, enemyAnimator != null ? enemyAnimator.HeadTransform : transform);
        }

        /// <summary>
        /// Central damage resolver called by TacOpsHitbox (with zone-scaled damage and exact struck bone)
        /// or direct root hits.
        /// </summary>
        public HitResult ReceiveHitboxDamage(in DamageInfo info, Transform struckBone)
        {
            if (!IsAlive)
            {
                return new HitResult
                {
                    Accepted = false,
                    HitZone = info.HitZone,
                    SurfaceType = info.HitZone == HitZone.ArmorVisor ? SurfaceType.Metal : SurfaceType.Flesh,
                    HitPoint = info.Point
                };
            }

            // 2.5s bot spawn invulnerability blocks incoming damage cleanly
            if (IsInvulnerable)
            {
                return new HitResult
                {
                    Accepted = false,
                    HitZone = info.HitZone,
                    SurfaceType = SurfaceType.Metal,
                    TargetName = Callsign,
                    HitPoint = info.Point != Vector3.zero ? info.Point : transform.position + Vector3.up * 1.2f
                };
            }

            // Deduplicate multi-hitbox overlaps from a single explosion detonation.
            if (info.IsExplosive)
            {
                if (Time.time - _lastExplosionTime < 0.06f &&
                    (info.SourcePosition - _lastExplosionOrigin).sqrMagnitude < 0.5f)
                {
                    return new HitResult
                    {
                        Accepted = false,
                        HitZone = HitZone.Torso,
                        SurfaceType = SurfaceType.Flesh,
                        HitPoint = info.Point
                    };
                }
                _lastExplosionTime = Time.time;
                _lastExplosionOrigin = info.SourcePosition;
            }

            float rawDamage = Mathf.Max(0f, info.Amount);
            bool isHeadshot = !info.IsExplosive && (info.HitZone == HitZone.Head || info.HitZone == HitZone.ArmorVisor);

            // Reactive Body / Helmet ballistic plate durability: triggers unmistakable cyan armor hits
            // and dramatic shattering Armor Break events when reaching 0, without inflating TTK!
            bool struckHelmetArmor = !info.IsExplosive && isHeadshot && _currentHelmetArmor > 0.01f;
            bool struckBodyArmor = !info.IsExplosive && info.HitZone == HitZone.Torso && _currentBodyArmor > 0.01f;
            bool isArmorHit = struckHelmetArmor || struckBodyArmor;
            bool brokeArmor = false;
            bool brokeHelmet = false;
            float damage = rawDamage;

            if (struckHelmetArmor)
            {
                float prev = _currentHelmetArmor;
                _currentHelmetArmor = Mathf.Max(0f, _currentHelmetArmor - rawDamage);
                if (prev > 0.01f && _currentHelmetArmor <= 0.01f)
                {
                    brokeArmor = true;
                    brokeHelmet = true;
                }
            }
            else if (struckBodyArmor)
            {
                float prev = _currentBodyArmor;
                _currentBodyArmor = Mathf.Max(0f, _currentBodyArmor - rawDamage);
                if (HasHeavyArmor)
                {
                    damage = rawDamage * 0.90f; // Light plate reduction on Heavy/Commander until broken
                }
                if (prev > 0.01f && _currentBodyArmor <= 0.01f)
                {
                    brokeArmor = true;
                    brokeHelmet = false;
                }
            }
            else if (HasHeavyArmor && !info.IsExplosive && info.HitZone == HitZone.Torso && _maxBodyArmor > 0.01f)
            {
                damage = rawDamage * 1.12f; // Exposed chest reward once heavy ceramic plate shatters!
            }

            _lastHitFrame = Time.frameCount;
            _lastHitWasArmor = isArmorHit;
            _lastHitBrokeArmor = brokeArmor;
            _lastHitBrokeHelmet = brokeHelmet;

            _currentHealth = Mathf.Max(0f, _currentHealth - damage);
            _lastTookDamageTime = Time.time;
            if (info.Attacker != null && info.Attacker != gameObject)
            {
                _lastAttackerObject = info.Attacker;
                _nextTargetScanTime = Mathf.Min(_nextTargetScanTime, Time.time + 0.05f);
            }

            bool killed = _currentHealth <= 0.001f;
            SurfaceType surface = isArmorHit ? SurfaceType.Metal : SurfaceType.Flesh;

            // Emit world-space hit visual event + crisp armor break event + hit-rim flash!
            Vector3 hitPos = info.Point != Vector3.zero ? info.Point : transform.position + Vector3.up * 1.2f;
            Vector3 hitNormal = info.Normal.sqrMagnitude > 0.001f ? info.Normal : (info.Direction.sqrMagnitude > 0.001f ? -info.Direction.normalized : Vector3.up);
            TacOpsEvents.RaiseEnemyHitVisual(new EnemyHitVisualEvent
            {
                WorldPosition = hitPos,
                HitNormal = hitNormal,
                Damage = damage,
                IsHeadshot = isHeadshot,
                IsArmorHit = isArmorHit,
                IsKill = killed,
                FromPlayer = info.IsPlayerSource,
                TargetObject = gameObject
            });

            if (brokeArmor)
            {
                TacOpsEvents.RaiseEnemyArmorBroken(new EnemyArmorBreakEvent
                {
                    WorldPosition = hitPos,
                    HitNormal = hitNormal,
                    IsHelmet = brokeHelmet,
                    IsKill = killed,
                    FromPlayer = info.IsPlayerSource,
                    TargetName = Callsign,
                    TargetObject = gameObject
                });
            }

            if (!killed)
            {
                TriggerHitRimFlash(isHeadshot, isArmorHit, brokeArmor);
            }

            // Alert squad immediately to player sightings when player attacks.
            if (info.IsPlayerSource && info.SourcePosition.sqrMagnitude > 0.01f && _coordinator != null)
            {
                _coordinator.ReportPlayerSighting(info.SourcePosition);
            }

            int totalScoreAwarded = 0;
            if (killed)
            {
                int baseCredits = 0;
                int bonusCredits = 0;
                if (info.IsPlayerSource)
                {
                    if (isHeadshot)
                    {
                        baseCredits = 250;
                        bonusCredits = 100;
                    }
                    else if (info.IsExplosive || info.IsMelee)
                    {
                        baseCredits = 300;
                        bonusCredits = 0;
                    }
                    else
                    {
                        baseCredits = 250;
                        bonusCredits = 0;
                    }
                }
                totalScoreAwarded = baseCredits + bonusCredits;

                HandleDeath(in info, struckBone, isHeadshot, baseCredits, bonusCredits);
            }
            else
            {
                // Phase 8A amplified directional hit-flinch + brief 0.14s aim/movement micro-stagger on headshots/heavy hits.
                Vector3 hitDir = info.Direction.sqrMagnitude > 0.001f
                    ? info.Direction.normalized
                    : (transform.position - info.SourcePosition).normalized;
                bool isHeavyHit = isArmorHit || brokeArmor || damage >= 32f || info.IsMelee;

                if (enemyRagdoll != null)
                {
                    float flinchPower = isHeadshot ? 2.15f : (brokeArmor ? 1.85f : (isHeavyHit ? 1.38f : 1.18f));
                    enemyRagdoll.TriggerHitFlinch(hitDir, info.HitZone, flinchPower);
                }

                if (enemyAnimator != null)
                {
                    enemyAnimator.TriggerHitReaction(info.HitZone, hitDir, info.Point, isHeavyHit);
                }

                if (isHeadshot || isHeavyHit)
                {
                    _microStaggerEndTime = Mathf.Max(_microStaggerEndTime, Time.time + 0.14f);
                    _nextBurstShotTime = Mathf.Max(_nextBurstShotTime, Time.time + 0.14f);
                    if (!_telegraphCompleted)
                    {
                        _telegraphElapsed = Mathf.Max(0f, _telegraphElapsed - 0.10f);
                    }
                    ApplyMicroStaggerSpeedSlow();
                }

                if (Time.time > _staggerResetTime)
                {
                    _staggerDamageAccum = 0f;
                }
                _staggerDamageAccum += damage;
                _staggerResetTime = Time.time + 0.75f;

                float staggerThreshold = archetype != null ? archetype.StaggerDamageThreshold : 30f;
                if ((_staggerDamageAccum >= staggerThreshold || isHeadshot || brokeArmor || info.IsMelee) &&
                    _state != EnemyState.EvadeGrenade &&
                    _state != EnemyState.HitStagger)
                {
                    _staggerDamageAccum = 0f;
                    EnterState(EnemyState.HitStagger);
                }
            }

            return new HitResult
            {
                Accepted = true,
                DamageDealt = damage,
                Killed = killed,
                IsHeadshot = isHeadshot,
                HitZone = info.HitZone,
                SurfaceType = surface,
                TargetName = Callsign,
                ScoreAwarded = totalScoreAwarded,
                HitPoint = info.Point
            };
        }

        /// <summary>
        /// Phase 9B kinetic knockback from player breach kick, kicked door slab, or rocketing propane tank.
        /// Boots enemies backward into heavy stagger (with wall-slam bonus damage) and launches enemies standing
        /// near elevated 2F balconies cleanly over railings as lethal ragdolls!
        /// </summary>
        public HitResult ApplyKineticKnockback(
            Vector3 pushDirection,
            float damage,
            float horizontalPushSpeed,
            float upwardSpeed,
            float staggerDuration,
            GameObject attacker,
            bool isPlayerSource,
            WeaponId weaponId = WeaponId.Melee,
            bool isMelee = true)
        {
            if (!IsAlive)
            {
                return new HitResult { Accepted = false };
            }

            Vector3 flatDir = pushDirection;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 0.001f)
            {
                flatDir = -transform.forward;
            }
            flatDir.Normalize();

            // Check if enemy is being kicked over a 2F balcony railing / steep dropoff (> 2.0m drop ahead)
            bool kickedOverBalcony = horizontalPushSpeed >= 10f && IsBalconyDropAhead(flatDir);
            float effectiveDamage = kickedOverBalcony ? Mathf.Max(damage, _currentHealth + 25f) : damage;

            Vector3 launchDir = (flatDir + Vector3.up * Mathf.Clamp(upwardSpeed / Mathf.Max(4f, horizontalPushSpeed), 0.18f, 0.55f)).normalized;
            float launchImpulse = Mathf.Clamp(horizontalPushSpeed * 2.1f, 16f, 36f);

            DamageInfo info = new DamageInfo
            {
                Amount = effectiveDamage,
                Point = transform.position + Vector3.up * 1.15f,
                Normal = -flatDir,
                Direction = launchDir,
                Impulse = launchImpulse,
                HitZone = HitZone.Torso,
                WeaponId = weaponId,
                SourcePosition = attacker != null ? attacker.transform.position : transform.position - flatDir * 1.5f,
                Attacker = attacker,
                IsPlayerSource = isPlayerSource,
                IsExplosive = false,
                IsMelee = isMelee
            };

            HitResult result = ReceiveHitboxDamage(in info, enemyAnimator != null ? enemyAnimator.HeadTransform : transform);

            if (IsAlive)
            {
                // Heavy stagger + physical backward slide with wall-slam collision check
                _knockbackVelocity = flatDir * Mathf.Clamp(horizontalPushSpeed, 5f, 16f);
                _knockbackRemaining = 0.30f;
                _knockbackWallSlamArmed = horizontalPushSpeed >= 9.5f;
                _knockbackAttacker = attacker;
                _knockbackIsPlayerSource = isPlayerSource;

                if (_state != EnemyState.HitStagger)
                {
                    EnterState(EnemyState.HitStagger);
                }
                _staggerEndTime = Mathf.Max(_staggerEndTime, Time.time + Mathf.Clamp(staggerDuration, 0.45f, 1.4f));
            }

            return result;
        }

        private bool IsBalconyDropAhead(Vector3 flatDir)
        {
            // Probe 1.45m..2.35m along kick direction; if floor drops > 2.0m below current feet, booting them sends them over!
            for (float probeDist = 1.35f; probeDist <= 2.35f; probeDist += 0.50f)
            {
                Vector3 probeOrigin = transform.position + flatDir * probeDist + Vector3.up * 1.15f;
                // Make sure no tall solid wall blocks the horizontal flight at chest height
                if (Physics.Raycast(transform.position + Vector3.up * 1.15f, flatDir, probeDist, TacOpsLayers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                {
                    return false;
                }

                if (!Physics.Raycast(probeOrigin, Vector3.down, out RaycastHit downHit, 2.75f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    return true;
                }
                if (transform.position.y - downHit.point.y >= 1.95f)
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateKineticKnockback(float dt)
        {
            if (_knockbackRemaining <= 0f || !IsAlive)
            {
                return;
            }

            _knockbackRemaining = Mathf.Max(0f, _knockbackRemaining - dt);
            Vector3 step = _knockbackVelocity * dt;
            float stepMag = step.magnitude;

            if (stepMag > 0.002f)
            {
                Vector3 moveDir = step / stepMag;
                if (Physics.SphereCast(
                    transform.position + Vector3.up * 1.0f,
                    0.34f,
                    moveDir,
                    out RaycastHit wallHit,
                    stepMag + 0.16f,
                    TacOpsLayers.WorldGeometryMask,
                    QueryTriggerInteraction.Ignore))
                {
                    // Wall-slam impact: halt slide and award bonus kinetic wall-slam damage!
                    if (_knockbackWallSlamArmed && _knockbackVelocity.magnitude >= 6.0f)
                    {
                        _knockbackWallSlamArmed = false;
                        DamageInfo slamInfo = new DamageInfo
                        {
                            Amount = 35f,
                            Point = wallHit.point,
                            Normal = wallHit.normal,
                            Direction = moveDir,
                            Impulse = 16f,
                            HitZone = HitZone.Torso,
                            WeaponId = WeaponId.Melee,
                            SourcePosition = transform.position,
                            Attacker = _knockbackAttacker,
                            IsPlayerSource = _knockbackIsPlayerSource,
                            IsExplosive = false,
                            IsMelee = true
                        };
                        HitResult slamRes = ReceiveHitboxDamage(in slamInfo, transform);
                        if (slamRes.Accepted && _knockbackIsPlayerSource)
                        {
                            TacOpsEvents.RaiseHitConfirmed(in slamRes);
                        }
                    }

                    _knockbackVelocity = Vector3.zero;
                    _knockbackRemaining = 0f;
                    return;
                }

                if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                {
                    _agent.Move(step);
                }
                else
                {
                    transform.position += step;
                }
            }

            _knockbackVelocity = Vector3.Lerp(_knockbackVelocity, Vector3.zero, 1f - Mathf.Exp(-7.5f * dt));
        }

        /// <summary>
        /// Alerts this enemy to an active grenade or imminent barrel explosion so it sprints clear.
        /// </summary>
        public void NotifyGrenadeDanger(Vector3 dangerWorldPos, float dangerRadius)
        {
            if (!IsAlive)
            {
                return;
            }

            _evadeHazardPos = dangerWorldPos;
            _evadeHazardRadius = Mathf.Max(3.5f, dangerRadius);
            _evadeEndTime = Time.time + 1.85f;

            if (_state != EnemyState.EvadeGrenade)
            {
                EnterState(EnemyState.EvadeGrenade);
            }
            else
            {
                MoveAwayFromHazard();
            }
        }

        private void Update()
        {
            if (!IsAlive)
            {
                return;
            }

            // Pause AI movement and shooting cleanly when game is not in Playing state.
            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh && !_agent.isStopped)
                {
                    _agent.isStopped = true;
                }
                if (enemyAnimator != null)
                {
                    enemyAnimator.SetTelegraph(0f, transform.position + transform.forward * 5f, archetype.VisorAccentColor);
                }
                return;
            }

            ResolvePlayerIfNeeded();
            UpdateVisualRimEffects(Time.deltaTime);
            UpdateReloadTimer();
            UpdateMicroStaggerSpeedRecovery();
            UpdateKineticKnockback(Time.deltaTime);
            if (!IsAlive)
            {
                return;
            }

            if (Time.time >= _nextTargetScanTime || !HasValidActiveTarget())
            {
                SelectBestFfaTarget();
                _nextTargetScanTime = Time.time + UnityEngine.Random.Range(0.24f, 0.38f);
            }

            if (!HasValidActiveTarget())
            {
                return;
            }

            Vector3 targetEyePos = GetActiveTargetEyePosition();
            Vector3 targetChestPos = GetActiveTargetChestPosition();
            bool hasLos = HasLineOfSightTo(targetEyePos);
            bool targetInvuln = IsActiveTargetInvulnerable();

            if (_targetingPlayer && hasLos && _coordinator != null && _playerTransform != null)
            {
                _coordinator.ReportPlayerSighting(_playerTransform.position);
            }

            UpdateTargetCampTracking(targetChestPos, hasLos);
            UpdatePeekLeanDamping(Time.deltaTime);

            if (_pendingGrenadeThrow)
            {
                TickPendingGrenadeThrow(targetEyePos);
                return;
            }

            switch (_state)
            {
                case EnemyState.AdvanceCover:
                    TickAdvanceCover(targetEyePos, targetChestPos, hasLos && !targetInvuln);
                    break;
                case EnemyState.InCover:
                    TickInCover(targetEyePos, targetChestPos, hasLos && !targetInvuln);
                    break;
                case EnemyState.PeekFire:
                    TickPeekFire(targetEyePos, targetChestPos, hasLos && !targetInvuln);
                    break;
                case EnemyState.Flank:
                    TickFlank(targetEyePos, targetChestPos, hasLos && !targetInvuln);
                    break;
                case EnemyState.EvadeGrenade:
                    TickEvadeGrenade(targetEyePos);
                    break;
                case EnemyState.HitStagger:
                    TickHitStagger(targetEyePos, hasLos && !targetInvuln);
                    break;
            }

            UpdateStuckAgentRecovery(Time.deltaTime);
        }

        private void EnterState(EnemyState nextState)
        {
            // Exit cleanup for previous state
            if (_state == EnemyState.PeekFire)
            {
                _isBreachBurstActive = false;
                _activePeekLeanTarget = 0f;
                if (enemyAnimator != null)
                {
                    enemyAnimator.SetTelegraph(0f, transform.position + transform.forward * 5f, archetype.VisorAccentColor);
                }
                if (_coordinator != null)
                {
                    _coordinator.ReleaseFireToken(this);
                }
            }
            else if (_state == EnemyState.Flank && nextState != EnemyState.PeekFire)
            {
                if (_coordinator != null)
                {
                    _coordinator.ReleaseFlankSlot(this);
                }
            }

            if (nextState == EnemyState.HitStagger || nextState == EnemyState.EvadeGrenade || nextState == EnemyState.Dead)
            {
                _pendingGrenadeThrow = false;
                _activePeekLeanTarget = 0f;
            }

            _state = nextState;
            _stateEnterTime = Time.time;
            _stuckSamplePos = transform.position;
            _stuckSampleTimer = 0f;

            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(false);
                enemyAnimator.SetSprinting(false);
                enemyAnimator.SetTelegraph(0f, transform.position + transform.forward * 5f, archetype.VisorAccentColor);
            }

            switch (nextState)
            {
                case EnemyState.AdvanceCover:
                    BeginAdvanceCover();
                    break;
                case EnemyState.InCover:
                    BeginInCover();
                    break;
                case EnemyState.PeekFire:
                    BeginPeekFire();
                    break;
                case EnemyState.Flank:
                    BeginFlank();
                    break;
                case EnemyState.EvadeGrenade:
                    BeginEvadeGrenade();
                    break;
                case EnemyState.HitStagger:
                    BeginHitStagger();
                    break;
            }
        }

        private void BeginAdvanceCover()
        {
            Vector3 targetEye = GetActiveTargetEyePosition();
            bool preferFlank = Role == EnemyRole.Rusher;

            if (_coordinator != null && archetype.CoverPreference > 0.15f)
            {
                _currentCover = _coordinator.RequestCoverPoint(this, targetEye, preferFlank);
            }

            if (_currentCover != null)
            {
                bool shouldSprint = Role == EnemyRole.Rusher ||
                                    Vector3.Distance(transform.position, _currentCover.CoverPosition) > 7f;
                SetAgentDestination(_currentCover.GetNavMeshCoverPosition(), shouldSprint ? archetype.SprintSpeed : archetype.WalkSpeed, shouldSprint);
            }
            else
            {
                // Fallback when no unoccupied cover is available: advance to preferred engagement ring.
                Vector3 approachPos = ComputeTacticalApproachPosition(targetEye, preferFlank);
                SetAgentDestination(approachPos, archetype.WalkSpeed, false);
            }

            _nextCoverEvalTime = Time.time + UnityEngine.Random.Range(2.2f, 3.5f);
        }

        private void TickAdvanceCover(Vector3 playerEyePos, Vector3 playerChestPos, bool hasLos)
        {
            float distToPlayer = Vector3.Distance(transform.position, playerEyePos);
            float horizSpeed = GetAgentHorizontalSpeed();
            bool activelySprinting = _isCurrentMoveSprint && horizSpeed > archetype.WalkSpeed * 0.65f;
            BotWeaponCombatProfile profile = ActiveWeaponProfile;

            TryKickBlockingDoorAhead(forceImmediate: false);

            if (enemyAnimator != null)
            {
                enemyAnimator.SetSprinting(activelySprinting);
                // Carry rifle in SprintCarry during long-range cover dashes; raise to aim when jogging or engaging closer.
                bool shouldAim = hasLos && (!activelySprinting || distToPlayer <= 16f);
                enemyAnimator.SetAiming(shouldAim, playerChestPos);
            }

            // Heavy Gunner / LMG / SR7 sniper engages aggressively down-lane when within weapon's preferred range & LOS!
            bool longRangeWeapon = profile.WeaponId == WeaponId.SR7 || profile.WeaponId == WeaponId.MG55;
            if ((Role == EnemyRole.HeavyGunner || longRangeWeapon) && hasLos && !_isReloading &&
                distToPlayer <= Mathf.Min(profile.MaxAttackRange, profile.PreferredEngageDistance + (profile.WeaponId == WeaponId.SR7 ? 18f : 10f)) &&
                Time.time >= _nextBurstAllowedTime)
            {
                if (_coordinator == null || _coordinator.RequestFireToken(this, _targetingPlayer))
                {
                    EnterState(EnemyState.PeekFire);
                    return;
                }
            }

            // Active FFA mid/close-range engagement scaled to the bot's actual equipped firearm!
            float reflexRange = !_targetingPlayer
                ? Mathf.Min(profile.MaxAttackRange, profile.PreferredEngageDistance + 6f)
                : Mathf.Min(profile.MaxAttackRange, profile.MinEngageDistance + 5.5f);
            if (hasLos && !_isReloading && distToPlayer < reflexRange &&
                Time.time >= _nextBurstAllowedTime)
            {
                if (_coordinator == null || _coordinator.RequestFireToken(this, _targetingPlayer))
                {
                    EnterState(EnemyState.PeekFire);
                    return;
                }
            }

            // When target is right behind a soft drywall/wood wall or closed door, intentionally breach or flush with frag!
            if (!hasLos && !IsActiveTargetInvulnerable())
            {
                if (TryBeginSoftWallBreach(playerChestPos))
                {
                    return;
                }
                if (TryStartTacticalFragThrow(playerChestPos))
                {
                    return;
                }
            }

            if (HasArrivedAtDestination(coverArrivalThreshold))
            {
                if (_currentCover != null)
                {
                    EnterState(EnemyState.InCover);
                }
                else if (hasLos && !_isReloading && Time.time >= _nextBurstAllowedTime)
                {
                    EnterState(EnemyState.PeekFire);
                }
                else
                {
                    BeginAdvanceCover();
                }
                return;
            }

            // Re-evaluate if path stalled or failed.
            if (Time.time >= _nextCoverEvalTime)
            {
                _nextCoverEvalTime = Time.time + 2.5f;
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh &&
                    (!_agent.hasPath || _agent.pathStatus == NavMeshPathStatus.PathInvalid))
                {
                    BeginAdvanceCover();
                }
            }
        }

        private void BeginInCover()
        {
            StopAgentMovement();

            bool shouldCrouch = _currentCover != null && _currentCover.Type == CoverType.Crouch;
            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(shouldCrouch);
                enemyAnimator.SetSprinting(false);
            }

            if (_ammoInMag <= 0 && !_isReloading)
            {
                StartReload();
            }

            _nextDecisionTime = Time.time + UnityEngine.Random.Range(0.45f, 1.05f);
        }

        private void TickInCover(Vector3 playerEyePos, Vector3 playerChestPos, bool hasLos)
        {
            RotateToward(playerEyePos, 6.0f);

            bool shouldCrouch = (_currentCover != null && _currentCover.Type == CoverType.Crouch) ||
                                (_isReloading && _currentCover != null);
            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(shouldCrouch);
                enemyAnimator.SetSprinting(false);
                enemyAnimator.SetAiming(false, playerChestPos);
            }

            if (Time.time < _nextDecisionTime)
            {
                return;
            }
            _nextDecisionTime = Time.time + UnityEngine.Random.Range(0.32f, 0.65f);

            // Wait out reload safely behind cover.
            if (_isReloading)
            {
                return;
            }

            float distToPlayer = Vector3.Distance(transform.position, playerEyePos);
            BotWeaponCombatProfile profile = ActiveWeaponProfile;

            // Check whether current cover has been flanked/compromised or player moved far out of weapon range.
            bool coverCompromised = _currentCover != null &&
                                    !_currentCover.ProvidesProtectionFrom(playerEyePos) &&
                                    (hasLos || Time.time - _lastTookDamageTime < 1.5f);
            bool tooFar = distToPlayer > profile.MaxAttackRange * 0.94f;
            bool tooClose = distToPlayer < profile.MinEngageDistance * 0.78f
                && Role != EnemyRole.Rusher
                && profile.WeaponId != WeaponId.M870
                && profile.WeaponId != WeaponId.MP7;

            if (!hasLos && !IsActiveTargetInvulnerable())
            {
                if (TryStartTacticalFragThrow(playerChestPos))
                {
                    return;
                }
                if (TryBeginSoftWallBreach(playerChestPos))
                {
                    return;
                }
            }

            DifficultyTuning diff = GetDifficultyTuning();
            float effectiveFlankWeight = Mathf.Clamp01(archetype.FlankWeight * diff.FlankWeightMult);

            if (coverCompromised || tooFar || tooClose)
            {
                if (_coordinator != null &&
                    UnityEngine.Random.value < effectiveFlankWeight &&
                    _coordinator.RequestFlankSlot(this))
                {
                    EnterState(EnemyState.Flank);
                }
                else
                {
                    EnterState(EnemyState.AdvanceCover);
                }
                return;
            }

            // Opportunistic flanking scaled by BotDifficulty intelligence tier.
            if (Time.time - _stateEnterTime > 2.0f &&
                _coordinator != null &&
                UnityEngine.Random.value < effectiveFlankWeight * 0.45f &&
                _coordinator.RequestFlankSlot(this))
            {
                EnterState(EnemyState.Flank);
                return;
            }

            // Ready to pop out and engage!
            if (Time.time >= _nextBurstAllowedTime)
            {
                bool canPeek = _currentCover == null
                    ? hasLos
                    : _currentCover.TryGetBestPeekPosition(playerEyePos, out _peekPosition, out _);

                if (canPeek)
                {
                    if (_coordinator == null || _coordinator.RequestFireToken(this, _targetingPlayer) || distToPlayer < 12f)
                    {
                        EnterState(EnemyState.PeekFire);
                        return;
                    }
                }
                else if (Time.time - _stateEnterTime > 2.4f)
                {
                    // No peek sightline from this cover -> reposition to an active firing angle.
                    EnterState(EnemyState.AdvanceCover);
                }
            }
        }

        private void BeginPeekFire()
        {
            _telegraphCompleted = false;
            _telegraphElapsed = 0f;
            _lostLosInPeekTime = -1f;
            _activePeekLeanTarget = 0f;

            BotWeaponCombatProfile profile = ActiveWeaponProfile;
            if (_isBreachBurstActive)
            {
                int breachShots = profile.WeaponId == WeaponId.M870 || profile.WeaponId == WeaponId.SR7
                    ? 1
                    : (profile.WeaponId == WeaponId.HC50 ? 2 : UnityEngine.Random.Range(3, 6));
                _shotsRemainingInBurst = Mathf.Max(1, Mathf.Min(_ammoInMag, breachShots));
                StopAgentMovement();
            }
            else
            {
                float diffBurstMult = 1.0f;
                switch (TacOpsMatchSettings.Difficulty)
                {
                    case BotDifficulty.Recruit: diffBurstMult = 0.75f; break;
                    case BotDifficulty.Elite:   diffBurstMult = 1.15f; break;
                    case BotDifficulty.Master:  diffBurstMult = 1.25f; break;
                }

                int minShots = profile.BurstMaxShots <= 1
                    ? 1
                    : Mathf.Max(1, Mathf.RoundToInt(profile.BurstMinShots * diffBurstMult));
                int maxShots = profile.BurstMaxShots <= 1
                    ? 1
                    : (profile.WeaponId == WeaponId.M870
                        ? Mathf.Clamp(profile.BurstMaxShots, 1, 2)
                        : Mathf.Max(minShots, Mathf.RoundToInt(profile.BurstMaxShots * diffBurstMult)));

                _shotsRemainingInBurst = Mathf.Max(1, Mathf.Min(_ammoInMag, UnityEngine.Random.Range(minShots, maxShots + 1)));

                Vector3 targetEye = GetActiveTargetEyePosition();
                if (_currentCover != null && _currentCover.TryGetBestPeekPosition(targetEye, out Vector3 peekPos, out CoverPeekSide side))
                {
                    _peekPosition = peekPos;
                    _activePeekLeanTarget = side == CoverPeekSide.Left ? -1f : (side == CoverPeekSide.Right ? 1f : 0f);
                    if (side != CoverPeekSide.Top && Vector3.Distance(transform.position, _peekPosition) > 0.22f)
                    {
                        SetAgentDestination(_peekPosition, archetype.WalkSpeed, false);
                    }
                    else
                    {
                        StopAgentMovement();
                    }
                }
                else
                {
                    StopAgentMovement();
                }
            }

            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(false);
                enemyAnimator.SetSprinting(false);
                enemyAnimator.SetAiming(true, _isBreachBurstActive ? _breachAimWorldPoint : GetActiveTargetChestPosition());
            }
        }

        private void TickPeekFire(Vector3 playerEyePos, Vector3 playerChestPos, bool hasLos)
        {
            DifficultyTuning diff = GetDifficultyTuning();
            BotWeaponCombatProfile profile = ActiveWeaponProfile;
            Vector3 targetWorldPos = _isBreachBurstActive ? _breachAimWorldPoint : playerChestPos;
            Vector3 lookTarget = _isBreachBurstActive ? _breachAimWorldPoint : playerEyePos;

            RotateToward(lookTarget, diff.AllowCombatStrafe ? 11.0f : 8.5f);

            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(false);
                enemyAnimator.SetSprinting(false);
                enemyAnimator.SetAiming(true, targetWorldPos);
            }

            // Wait briefly if sidestepping out of standing cover to reach the peek corner.
            bool stillSteppingOut = !_isBreachBurstActive && _agent != null && _agent.enabled && _agent.isOnNavMesh &&
                                    !_agent.isStopped && !HasArrivedAtDestination(0.32f) &&
                                    Time.time - _stateEnterTime < 0.85f;
            if (stillSteppingOut)
            {
                return;
            }

            StopAgentMovement();

            if (!_isBreachBurstActive)
            {
                if (!hasLos)
                {
                    if (_lostLosInPeekTime < 0f)
                    {
                        _lostLosInPeekTime = Time.time;
                    }
                    else if (Time.time - _lostLosInPeekTime > 0.40f)
                    {
                        FinishPeekAndReturnToCover();
                        return;
                    }
                }
                else
                {
                    _lostLosInPeekTime = -1f;
                }
            }
            else if (hasLos)
            {
                // Soft wall/door just shattered mid-burst — transition aim smoothly onto the exposed target!
                _isBreachBurstActive = false;
                targetWorldPos = playerChestPos;
            }

            // Elite & Master tiers perform tactical lateral combat strafing while firing in open duels!
            if (!_isBreachBurstActive && Mathf.Abs(_activePeekLeanTarget) < 0.1f && diff.AllowCombatStrafe && hasLos && _agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                ApplyTacticalCombatStrafe(playerEyePos, diff.StrafeSpeedMult);
            }

            // Phase 1: Difficulty + weapon-scaled reaction & telegraph window (SR7 sniper holds a clearer glint!)
            if (!_telegraphCompleted)
            {
                float telegraphDuration = Mathf.Max(0.10f, diff.ReactionSeconds * profile.TelegraphMultiplier * (_isBreachBurstActive ? 0.65f : 1.0f));
                _telegraphElapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(_telegraphElapsed / telegraphDuration);

                if (enemyAnimator != null)
                {
                    enemyAnimator.SetTelegraph(progress, targetWorldPos, archetype.VisorAccentColor);
                }

                if (_telegraphElapsed >= telegraphDuration)
                {
                    _telegraphCompleted = true;
                    _nextBurstShotTime = Time.time;
                    if (enemyAnimator != null)
                    {
                        enemyAnimator.SetTelegraph(0f, targetWorldPos, archetype.VisorAccentColor);
                    }
                }
                return;
            }

            // Phase 2: Fire weapon-differentiated tactical burst (or deliberate soft-wall breach burst).
            if (_shotsRemainingInBurst > 0 && _ammoInMag > 0)
            {
                if (Time.time >= _nextBurstShotTime)
                {
                    FireSingleShot(targetWorldPos, _isBreachBurstActive);
                    _shotsRemainingInBurst--;
                    _ammoInMag--;
                    _nextBurstShotTime = Time.time + Mathf.Max(0.055f, profile.FireIntervalSeconds);
                }
                return;
            }

            // Burst finished -> reload if empty, schedule weapon-specific burst cooldown, and pull back into cover or flank.
            if (_ammoInMag <= 0)
            {
                StartReload();
            }

            bool wasBreach = _isBreachBurstActive;
            _isBreachBurstActive = false;
            if (wasBreach)
            {
                _nextBurstAllowedTime = Time.time + UnityEngine.Random.Range(0.35f, 0.72f);
                EnterState(EnemyState.AdvanceCover);
                return;
            }

            FinishPeekAndReturnToCover();
        }

        private void FinishPeekAndReturnToCover()
        {
            DifficultyTuning diff = GetDifficultyTuning();
            BotWeaponCombatProfile profile = ActiveWeaponProfile;
            float cdMin = profile.BurstCooldownMin * diff.BurstCooldownMult;
            float cdMax = profile.BurstCooldownMax * diff.BurstCooldownMult;
            _nextBurstAllowedTime = Time.time + UnityEngine.Random.Range(cdMin, cdMax);

            if ((Role == EnemyRole.Rusher || diff.AllowCombatStrafe) && _coordinator != null && _coordinator.IsFlanker(this))
            {
                EnterState(EnemyState.Flank);
                return;
            }

            if (_currentCover != null)
            {
                float distToCover = Vector3.Distance(transform.position, _currentCover.CoverPosition);
                if (distToCover > 0.45f)
                {
                    SetAgentDestination(_currentCover.GetNavMeshCoverPosition(), archetype.WalkSpeed, false);
                    EnterState(EnemyState.AdvanceCover);
                }
                else
                {
                    EnterState(EnemyState.InCover);
                }
            }
            else
            {
                EnterState(EnemyState.AdvanceCover);
            }
        }

        private void BeginFlank()
        {
            Vector3 targetEye = GetActiveTargetEyePosition();
            _flankEndTime = Time.time + UnityEngine.Random.Range(3.5f, 5.8f);

            // Release old non-flank cover and seek a flank lane cover node or lateral rush angle.
            if (_coordinator != null)
            {
                _coordinator.ReleaseCoverPoint(this);
                _currentCover = _coordinator.RequestCoverPoint(this, targetEye, preferFlank: true);
            }

            Vector3 targetPos;
            if (_currentCover != null && (_currentCover.IsFlankNode || Role != EnemyRole.Rusher))
            {
                targetPos = _currentCover.GetNavMeshCoverPosition();
            }
            else
            {
                targetPos = ComputeTacticalApproachPosition(targetEye, preferFlank: true);
            }

            SetAgentDestination(targetPos, archetype.SprintSpeed, isSprinting: true);
        }

        private void TickFlank(Vector3 playerEyePos, Vector3 playerChestPos, bool hasLos)
        {
            float distToPlayer = Vector3.Distance(transform.position, playerEyePos);
            bool activelySprinting = GetAgentHorizontalSpeed() > archetype.WalkSpeed * 0.55f;
            BotWeaponCombatProfile profile = ActiveWeaponProfile;

            TryKickBlockingDoorAhead(forceImmediate: false);

            if (enemyAnimator != null)
            {
                enemyAnimator.SetSprinting(activelySprinting);
                enemyAnimator.SetAiming(hasLos && distToPlayer < 13f, playerChestPos);
            }

            // Rusher/Flanker engages aggressively once reaching weapon's preferred pocket with LOS.
            if (hasLos && !_isReloading && distToPlayer <= Mathf.Min(profile.MaxAttackRange, profile.PreferredEngageDistance + 3.5f) &&
                Time.time >= _nextBurstAllowedTime)
            {
                EnterState(EnemyState.PeekFire);
                return;
            }

            if (!hasLos && !IsActiveTargetInvulnerable() && TryBeginSoftWallBreach(playerChestPos))
            {
                return;
            }

            if (HasArrivedAtDestination(coverArrivalThreshold + 0.25f))
            {
                if (hasLos && !_isReloading)
                {
                    EnterState(EnemyState.PeekFire);
                }
                else if (_currentCover != null)
                {
                    EnterState(EnemyState.InCover);
                }
                else
                {
                    EnterState(EnemyState.AdvanceCover);
                }
                return;
            }

            if (Time.time >= _flankEndTime)
            {
                EnterState(EnemyState.AdvanceCover);
            }
        }

        private void BeginEvadeGrenade()
        {
            if (_coordinator != null)
            {
                _coordinator.ReleaseFireToken(this);
            }
            MoveAwayFromHazard();
        }

        private void MoveAwayFromHazard()
        {
            Vector3 targetEye = GetActiveTargetEyePosition();

            // Prefer sprinting to a safe unoccupied cover node outside the blast zone.
            if (_coordinator != null)
            {
                TacOpsCoverPoint safeCover = _coordinator.RequestCoverPoint(
                    this,
                    targetEye,
                    preferFlank: false,
                    avoidHazardPos: _evadeHazardPos,
                    avoidRadius: _evadeHazardRadius);

                if (safeCover != null && Vector3.Distance(safeCover.CoverPosition, _evadeHazardPos) > _evadeHazardRadius * 1.1f)
                {
                    _currentCover = safeCover;
                    SetAgentDestination(safeCover.GetNavMeshCoverPosition(), archetype.SprintSpeed * 1.12f, isSprinting: true);
                    return;
                }
            }

            // Fallback: sprint directly away from the grenade/barrel to nearest safe NavMesh point.
            Vector3 away = transform.position - _evadeHazardPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.05f)
            {
                away = -transform.forward;
            }
            away.Normalize();

            Vector3 desiredEscape = _evadeHazardPos + away * (_evadeHazardRadius + 3.8f);
            if (NavMesh.SamplePosition(desiredEscape, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            {
                SetAgentDestination(hit.position, archetype.SprintSpeed * 1.12f, isSprinting: true);
            }
            else
            {
                SetAgentDestination(transform.position + away * 5f, archetype.SprintSpeed * 1.12f, isSprinting: true);
            }
        }

        private void TickEvadeGrenade(Vector3 playerEyePos)
        {
            TryKickBlockingDoorAhead(forceImmediate: false);
            if (enemyAnimator != null)
            {
                enemyAnimator.SetSprinting(true);
                enemyAnimator.SetCrouch(false);
                enemyAnimator.SetAiming(false, playerEyePos);
            }

            float distFromHazard = Vector3.Distance(transform.position, _evadeHazardPos);
            if (Time.time >= _evadeEndTime ||
                (distFromHazard > _evadeHazardRadius * 1.18f && HasArrivedAtDestination(coverArrivalThreshold + 0.4f)))
            {
                if (_currentCover != null && Vector3.Distance(transform.position, _currentCover.CoverPosition) <= 1.2f)
                {
                    EnterState(EnemyState.InCover);
                }
                else
                {
                    EnterState(EnemyState.AdvanceCover);
                }
            }
        }

        private void BeginHitStagger()
        {
            StopAgentMovement();
            if (enemyAnimator != null)
            {
                enemyAnimator.SetSprinting(false);
                enemyAnimator.SetAiming(false, GetActiveTargetChestPosition());
            }
            float dur = archetype != null ? archetype.StaggerDuration : 0.28f;
            _staggerEndTime = Time.time + dur;
        }

        private void TickHitStagger(Vector3 playerEyePos, bool hasLos)
        {
            RotateToward(playerEyePos, 5f);
            if (Time.time < _staggerEndTime)
            {
                return;
            }

            if (_currentCover != null && Vector3.Distance(transform.position, _currentCover.CoverPosition) < 1.35f)
            {
                EnterState(EnemyState.InCover);
            }
            else if (hasLos && !_isReloading && Time.time >= _nextBurstAllowedTime)
            {
                EnterState(EnemyState.PeekFire);
            }
            else
            {
                EnterState(EnemyState.AdvanceCover);
            }
        }

        private void FireSingleShot(Vector3 targetChestPos, bool isBreachBurst = false)
        {
            DifficultyTuning diff = GetDifficultyTuning();
            BotWeaponCombatProfile profile = ActiveWeaponProfile;
            WeaponId botWeapon = profile.WeaponId;

            Transform muzzle = muzzleSocketOverride != null
                ? muzzleSocketOverride
                : (enemyAnimator != null ? enemyAnimator.MuzzleTransform : transform);

            Vector3 muzzlePos = muzzle.position;
            Vector3 toTarget = targetChestPos - muzzlePos;
            float targetDist = toTarget.magnitude;
            if (targetDist < 0.1f)
            {
                toTarget = transform.forward;
                targetDist = 1f;
            }
            Vector3 baseDir = toTarget / targetDist;

            // Difficulty + weapon-profile aim spread with fair range & target-movement scaling
            float spreadDeg = diff.AimSpreadDegrees * profile.SpreadMultiplier;
            if (isBreachBurst)
            {
                spreadDeg *= 0.42f;
            }
            else
            {
                if (targetDist > profile.FalloffStartMeters)
                {
                    spreadDeg *= Mathf.Lerp(1f, 1.36f, Mathf.InverseLerp(profile.FalloffStartMeters, profile.FalloffEndMeters, targetDist));
                }
                if (_targetingPlayer && _playerCharacterController != null)
                {
                    float playerSpeed = _playerCharacterController.velocity.magnitude;
                    if (playerSpeed > 5.5f)
                    {
                        spreadDeg *= 1.32f;
                    }
                    else if (playerSpeed > 2.5f)
                    {
                        spreadDeg *= 1.12f;
                    }
                }
            }

            float distanceDamageScale = targetDist > profile.FalloffStartMeters
                ? Mathf.Lerp(1f, profile.MinDamageScale, Mathf.InverseLerp(profile.FalloffStartMeters, profile.FalloffEndMeters, targetDist))
                : 1f;

            Vector3 aimedDir = ApplyAngularSpread(baseDir, spreadDeg);
            Quaternion muzzleRot = Quaternion.LookRotation(aimedDir, Vector3.up);
            float maxRange = Mathf.Max(14f, profile.MaxAttackRange);
            int pelletCount = Mathf.Max(1, profile.PelletsPerShot);
            int mySlotId = BotSlotId;
            TacOpsVfxManager vfxMgr = TacOpsServices.Vfx as TacOpsVfxManager;

            TacOpsServices.Vfx?.SpawnMuzzleFlash(muzzlePos, muzzleRot, botWeapon, false);

            for (int p = 0; p < pelletCount; p++)
            {
                Vector3 shotDir = pelletCount > 1
                    ? ApplyAngularSpread(aimedDir, profile.PelletConeDegrees)
                    : aimedDir;
                Vector3 tracerEnd = muzzlePos + shotDir * maxRange;

                // FFA Raycast hits BOTH Player AND all OTHER bots' Layer-9 hitboxes / Layer-8 bodies (excluding self!)
                int hitCount = Physics.RaycastNonAlloc(
                    muzzlePos,
                    shotDir,
                    _botRayHitBuffer,
                    maxRange,
                    TacOpsLayers.FfaBotBulletHitMask,
                    QueryTriggerInteraction.Ignore);

                if (hitCount > 0)
                {
                    // Insertion-sort hits by ascending distance (zero GC)
                    for (int i = 1; i < hitCount; i++)
                    {
                        RaycastHit key = _botRayHitBuffer[i];
                        int j = i - 1;
                        while (j >= 0 && _botRayHitBuffer[j].distance > key.distance)
                        {
                            _botRayHitBuffer[j + 1] = _botRayHitBuffer[j];
                            j--;
                        }
                        _botRayHitBuffer[j + 1] = key;
                    }

                    for (int i = 0; i < hitCount; i++)
                    {
                        RaycastHit hit = _botRayHitBuffer[i];
                        if (hit.collider == null || hit.collider.transform.IsChildOf(transform) || hit.collider.gameObject == gameObject)
                        {
                            continue;
                        }

                        tracerEnd = hit.point;

                        TacOpsHitbox hitEnemyBox = hit.collider.GetComponent<TacOpsHitbox>();
                        TacOpsEnemyAI otherBot = hitEnemyBox != null
                            ? hitEnemyBox.Owner
                            : hit.collider.GetComponentInParent<TacOpsEnemyAI>();

                        // Skip our own hitboxes or body colliders
                        if (otherBot == this)
                        {
                            continue;
                        }

                        if (otherBot != null)
                        {
                            // True FFA Bot-vs-Bot combat!
                            if (otherBot.IsAlive)
                            {
                                float botVsBotDamage = profile.DamagePerPellet * distanceDamageScale * profile.BotVsBotDamageScale;
                                if (hitEnemyBox != null)
                                {
                                    DamageInfo botDmg = new DamageInfo
                                    {
                                        Amount = botVsBotDamage,
                                        Point = hit.point,
                                        Normal = hit.normal,
                                        Direction = shotDir,
                                        Impulse = botWeapon == WeaponId.SR7 ? 16f : (botWeapon == WeaponId.M870 ? 6.5f : 8.5f),
                                        HitZone = hitEnemyBox.HitZone,
                                        WeaponId = botWeapon,
                                        SourcePosition = muzzlePos,
                                        Attacker = gameObject,
                                        AttackerCallsign = Callsign,
                                        AttackerSlotId = mySlotId,
                                        IsPlayerSource = false,
                                        IsExplosive = false,
                                        IsMelee = false
                                    };
                                    HitResult res = hitEnemyBox.ApplyDamage(in botDmg);
                                    if (res.Accepted)
                                    {
                                        TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, res.SurfaceType);
                                    }
                                }
                                else
                                {
                                    float hsChance = pelletCount > 1 ? diff.HeadshotChanceVsPlayer * 0.35f : diff.HeadshotChanceVsPlayer * 0.7f;
                                    bool rolledHs = UnityEngine.Random.value < hsChance;
                                    DamageInfo botDmg = new DamageInfo
                                    {
                                        Amount = botVsBotDamage * (rolledHs ? 1.85f : 1.0f),
                                        Point = hit.point,
                                        Normal = hit.normal,
                                        Direction = shotDir,
                                        Impulse = botWeapon == WeaponId.SR7 ? 16f : 8.5f,
                                        HitZone = rolledHs ? HitZone.Head : HitZone.Torso,
                                        WeaponId = botWeapon,
                                        SourcePosition = muzzlePos,
                                        Attacker = gameObject,
                                        AttackerCallsign = Callsign,
                                        AttackerSlotId = mySlotId,
                                        IsPlayerSource = false,
                                        IsExplosive = false,
                                        IsMelee = false
                                    };
                                    HitResult res = otherBot.ApplyDamage(in botDmg);
                                    if (res.Accepted)
                                    {
                                        TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, res.SurfaceType);
                                    }
                                }
                            }
                            break;
                        }

                        IDamageable damageable = hit.collider.GetComponent<IDamageable>()
                            ?? hit.collider.GetComponentInParent<IDamageable>();

                        if (damageable != null && !ReferenceEquals(damageable, this))
                        {
                            bool isPlayerHit = hit.collider.gameObject.layer == TacOpsLayers.Player
                                || hit.collider.GetComponentInParent<TacOpsPlayerMotor>() != null;

                            float hsChance = pelletCount > 1 ? diff.HeadshotChanceVsPlayer * 0.32f : diff.HeadshotChanceVsPlayer;
                            bool rolledHeadshot = isPlayerHit && UnityEngine.Random.value < hsChance;
                            float destructibleScale = isPlayerHit
                                ? 1.0f
                                : profile.DestructibleDamageMultiplier * (isBreachBurst ? 1.85f : 1.0f);
                            float finalAmount = profile.DamagePerPellet * distanceDamageScale * destructibleScale * (rolledHeadshot ? 1.75f : 1.0f);

                            DamageInfo dmg = new DamageInfo
                            {
                                Amount = finalAmount,
                                Point = hit.point,
                                Normal = hit.normal,
                                Direction = shotDir,
                                Impulse = botWeapon == WeaponId.SR7 ? 9.5f : 4.5f,
                                HitZone = rolledHeadshot ? HitZone.Head : HitZone.Torso,
                                WeaponId = botWeapon,
                                SourcePosition = muzzlePos,
                                Attacker = gameObject,
                                AttackerCallsign = Callsign,
                                AttackerSlotId = mySlotId,
                                IsPlayerSource = false,
                                IsExplosive = false,
                                IsMelee = false
                            };
                            damageable.ApplyDamage(in dmg);
                            if (!isPlayerHit)
                            {
                                TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, InferWorldSurface(hit.collider));
                            }
                            break;
                        }

                        SurfaceType surface = InferWorldSurface(hit.collider);
                        TacOpsServices.Vfx?.SpawnImpact(hit.point, hit.normal, surface);
                        break;
                    }
                }

                // Weapon-calibrated ballistic tracer (M870 spawns 6 distinct buckshot pellet streaks, SR7 720 m/s lance!)
                if (vfxMgr != null)
                {
                    vfxMgr.SpawnWeaponTracer(muzzlePos, tracerEnd, botWeapon, false, profile.TracerSpeed, profile.TracerStreakLength);
                }
                else
                {
                    TacOpsServices.Vfx?.SpawnTracer(muzzlePos, tracerEnd, false);
                }
            }

            // Spatial weapon fire audio via exact weapon code (auto-applies wall-occlusion LPF + 18-75m distant echo tails!)
            TacOpsAudioManager audioMgr = (TacOpsServices.Audio as TacOpsAudioManager) ?? TacOpsAudioManager.Instance;
            if (audioMgr != null)
            {
                string code = !string.IsNullOrEmpty(profile.AudioWeaponCode)
                    ? profile.AudioWeaponCode
                    : TacOpsWeaponPresets.GetWeaponCode(botWeapon);
                audioMgr.PlayWeaponFireByCode(code, muzzlePos, false, 0.92f);
            }
            else
            {
                ITacOpsAudio audio = TacOpsServices.Audio;
                if (audio != null)
                {
                    if (archetype.FireSound != SoundEventId.None)
                    {
                        audio.PlayOneShot(archetype.FireSound, muzzlePos, 0.95f, UnityEngine.Random.Range(0.94f, 1.06f));
                    }
                    else
                    {
                        audio.PlayWeaponShot(botWeapon, muzzlePos, false);
                    }
                }
            }

            _lastShotTime = Time.time;
            TacOpsEvents.RaiseHostileShotFired(muzzlePos);

            if (enemyAnimator != null)
            {
                enemyAnimator.TriggerShotRecoil(profile.RecoilAnimStrength);
            }
        }

        private void HandleDeath(in DamageInfo fatalInfo, Transform struckBone, bool isHeadshot, int baseScore, int hsBonus)
        {
            Vector3 inheritedVelocity = _agent != null && _agent.enabled ? _agent.velocity : Vector3.zero;
            _state = EnemyState.Dead;
            _currentHealth = 0f;
            _invulnRemaining = 0f;
            _hitFlashRemaining = 0f;
            _pendingGrenadeThrow = false;
            _isBreachBurstActive = false;
            _activePeekLeanTarget = 0f;
            _activePeekLeanCurrent = 0f;
            Vector3 uprightEuler = transform.eulerAngles;
            transform.rotation = Quaternion.Euler(0f, uprightEuler.y, 0f);
            ClearVisualRimMpb();

            TacOpsServices.UnregisterRadarTrackable(this);
            if (_coordinator != null)
            {
                _coordinator.UnregisterUnit(this);
            }

            // Hide 3P held weapon mesh cleanly and drop a physical lootable TacOpsWeaponPickup at the bot's hand
            DropEquippedWeaponOnDeath(in fatalInfo, inheritedVelocity);

            if (enemyRagdoll != null)
            {
                enemyRagdoll.ActivateRagdoll(
                    fatalInfo.Point,
                    fatalInfo.Direction,
                    fatalInfo.Impulse,
                    struckBone,
                    inheritedVelocity,
                    fatalInfo.IsExplosive,
                    fatalInfo.SourcePosition,
                    6.5f,
                    fatalInfo.HitZone,
                    fatalInfo.WeaponId);
            }
            else
            {
                if (_agent != null && _agent.enabled) _agent.enabled = false;
                Destroy(gameObject, 3f);
            }

            string victimLabel = Callsign;
            string weaponLabel = FormatWeaponLabel(fatalInfo);
            string killerLabel = ResolveKillerName(in fatalInfo);
            int killerSlotId = ResolveKillerSlotId(in fatalInfo);
            int awardedCredits = fatalInfo.IsPlayerSource ? (baseScore + hsBonus) : 0;

            KillFeedEntry entry = new KillFeedEntry
            {
                Id = s_NextKillFeedId++,
                KillerName = killerLabel,
                VictimName = victimLabel,
                KillerSlotId = killerSlotId,
                VictimSlotId = BotSlotId,
                WeaponName = weaponLabel,
                WeaponId = fatalInfo.WeaponId,
                IsHeadshot = isHeadshot,
                IsExplosive = fatalInfo.IsExplosive,
                IsMelee = fatalInfo.IsMelee,
                ScoreAwarded = awardedCredits,
                Timestamp = Time.time
            };

            // Credit score right before OnEnemyKilled so kill-target victory captures exact final score!
            if (fatalInfo.IsPlayerSource && awardedCredits > 0)
            {
                TacOpsEvents.RaiseScoreAwarded(baseScore, $"{victimLabel} ELIMINATION");
                if (isHeadshot && hsBonus > 0)
                {
                    TacOpsEvents.RaiseScoreAwarded(hsBonus, "HEADSHOT");
                }
            }

            TacOpsEvents.RaiseEnemyKilled(in entry);

            _onKilledCallback?.Invoke(this, entry);
        }

        private void CacheAndRestoreHeldWeaponVisuals()
        {
            _droppedWeaponOnDeath = false;

            if (!_heldWeaponVisualsCached)
            {
                _heldWeaponVisualsCached = true;
                _heldWeaponRenderers.Clear();
                _heldWeaponMount = FindDeepChild(transform, "WeaponMount_R");
                if (_heldWeaponMount != null)
                {
                    _heldWeaponMountOriginalParent = _heldWeaponMount.parent;
                    _heldWeaponMountLocalPos = _heldWeaponMount.localPosition;
                    _heldWeaponMountLocalRot = _heldWeaponMount.localRotation;
                    _heldWeaponMountLocalScale = _heldWeaponMount.localScale;

                    MeshRenderer[] mountRenderers = _heldWeaponMount.GetComponentsInChildren<MeshRenderer>(true);
                    for (int i = 0; i < mountRenderers.Length; i++)
                    {
                        if (mountRenderers[i] != null && !_heldWeaponRenderers.Contains(mountRenderers[i]))
                        {
                            _heldWeaponRenderers.Add(mountRenderers[i]);
                        }
                    }
                }

                // Fallback discovery for any 3P weapon MeshRenderer named "Weapon_*" outside WeaponMount_R
                MeshRenderer[] allMeshRenderers = GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < allMeshRenderers.Length; i++)
                {
                    MeshRenderer mr = allMeshRenderers[i];
                    if (mr != null
                        && mr.name.StartsWith("Weapon_", StringComparison.OrdinalIgnoreCase)
                        && !_heldWeaponRenderers.Contains(mr))
                    {
                        _heldWeaponRenderers.Add(mr);
                    }
                }
            }

            // Re-attach WeaponMount_R and re-enable held 3P weapon visuals cleanly on respawn / pool reuse
            if (_heldWeaponMount != null && _heldWeaponMountOriginalParent != null)
            {
                if (_heldWeaponMount.parent != _heldWeaponMountOriginalParent)
                {
                    _heldWeaponMount.SetParent(_heldWeaponMountOriginalParent, false);
                    _heldWeaponMount.localPosition = _heldWeaponMountLocalPos;
                    _heldWeaponMount.localRotation = _heldWeaponMountLocalRot;
                    _heldWeaponMount.localScale = _heldWeaponMountLocalScale;
                }

                Rigidbody mountRb = _heldWeaponMount.GetComponent<Rigidbody>();
                if (mountRb != null)
                {
                    mountRb.isKinematic = true;
                    mountRb.useGravity = false;
                }

                BoxCollider mountBox = _heldWeaponMount.GetComponent<BoxCollider>();
                if (mountBox != null)
                {
                    mountBox.enabled = false;
                }

                _heldWeaponMount.gameObject.SetActive(true);
            }

            for (int i = 0; i < _heldWeaponRenderers.Count; i++)
            {
                MeshRenderer mr = _heldWeaponRenderers[i];
                if (mr != null)
                {
                    mr.gameObject.SetActive(true);
                    mr.enabled = true;
                }
            }
        }

        private void DropEquippedWeaponOnDeath(in DamageInfo fatalInfo, Vector3 inheritedVelocity)
        {
            if (_droppedWeaponOnDeath)
            {
                return;
            }
            _droppedWeaponOnDeath = true;

            // Capture world hand/weapon spawn pose before hiding the held 3P weapon mesh
            Transform weaponAnchor = _heldWeaponMount != null
                ? _heldWeaponMount
                : (enemyAnimator != null && enemyAnimator.RightHandTransform != null
                    ? enemyAnimator.RightHandTransform
                    : (enemyAnimator != null ? enemyAnimator.MuzzleTransform : null));

            Vector3 anchorPos = weaponAnchor != null
                ? weaponAnchor.position + Vector3.up * 0.08f
                : transform.position + Vector3.up * 1.15f + transform.right * 0.24f + transform.forward * 0.26f;

            // Hide all held 3P weapon renderers cleanly so no duplicate dummy gun detaches onto the corpse
            for (int i = 0; i < _heldWeaponRenderers.Count; i++)
            {
                MeshRenderer mr = _heldWeaponRenderers[i];
                if (mr != null)
                {
                    mr.enabled = false;
                    mr.gameObject.SetActive(false);
                }
            }

            WeaponId dropWeaponId = EquippedWeaponId;
            if (!LoadoutSlotRules.IsFirearm(dropWeaponId))
            {
                dropWeaponId = WeaponId.M4A1;
            }

            TacOpsWeaponController wc = TacOpsWeaponController.Instance;
            WeaponDataSO data = wc != null
                ? wc.GetWeaponDataAsset(dropWeaponId)
                : TacOpsWeaponPickup.GetRegisteredWeaponData(dropWeaponId);

            int magSize = data != null
                ? Mathf.Max(1, data.MagazineSize)
                : Mathf.Max(1, ActiveWeaponProfile.MagazineCapacity);

            // Realistic ammo drop: 35%-85% of MagazineSize (at least 1 round) + 1-2 spare magazines in reserve
            float fillRatio = UnityEngine.Random.Range(0.35f, 0.85f);
            int ammoInMag = Mathf.Clamp(Mathf.RoundToInt(magSize * fillRatio), 1, magSize);
            int spareMags = UnityEngine.Random.Range(1, 3);
            int reserveAmmo = spareMags * magSize;
            if (data != null && data.MaxReserveAmmo > 0)
            {
                reserveAmmo = Mathf.Min(reserveAmmo, data.MaxReserveAmmo);
            }

            // Realistic laser drop chance: 80% on weapons with default laser rail, 35% on bare weapons
            bool defaultHasLaser = data != null
                ? data.HasDefaultLaserAttachment
                : TacOpsWeaponPresets.GetDefaultHasLaserAttachment(dropWeaponId);
            bool hasLaser = UnityEngine.Random.value < (defaultHasLaser ? 0.80f : 0.35f);

            bool isSemiAuto = data != null
                ? data.DefaultFireMode == FireMode.Semi
                : (LoadoutSlotRules.IsPistolWeapon(dropWeaponId) || dropWeaponId == WeaponId.M870 || dropWeaponId == WeaponId.SR7);

            // Natural sideways + upward toss (2.0 - 3.5 m/s) away from wall obstacles
            Vector3 hitFlat = fatalInfo.Direction;
            hitFlat.y = 0f;
            if (hitFlat.sqrMagnitude < 0.001f)
            {
                hitFlat = -transform.forward;
                hitFlat.y = 0f;
            }
            if (hitFlat.sqrMagnitude < 0.001f) hitFlat = Vector3.forward;
            hitFlat.Normalize();

            float sideSign = UnityEngine.Random.value > 0.5f ? 1f : -1f;
            Vector3 sideDir = Vector3.Cross(Vector3.up, hitFlat).normalized * sideSign;
            if (Physics.Raycast(anchorPos, sideDir, 0.55f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                sideDir = -sideDir;
            }

            Vector3 chestOrigin = transform.position + Vector3.up * 1.15f;
            Vector3 toAnchor = anchorPos - chestOrigin;
            float toAnchorDist = toAnchor.magnitude;
            Vector3 spawnPos = anchorPos;
            if (toAnchorDist > 0.02f)
            {
                Vector3 toAnchorDir = toAnchor / toAnchorDist;
                if (Physics.SphereCast(chestOrigin, 0.12f, toAnchorDir, out RaycastHit wallHit, toAnchorDist, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    spawnPos = wallHit.point - toAnchorDir * 0.16f;
                }
                else
                {
                    spawnPos = anchorPos + sideDir * 0.10f;
                }
            }
            else
            {
                spawnPos = chestOrigin + sideDir * 0.10f;
            }

            Vector3 horizontalDir = (sideDir * 0.80f + hitFlat * 0.42f);
            if (horizontalDir.sqrMagnitude < 0.001f) horizontalDir = sideDir;
            horizontalDir.Normalize();

            float tossSpeed = UnityEngine.Random.Range(2.0f, 3.5f);
            Vector3 tossVel = horizontalDir * (tossSpeed * 0.72f)
                + Vector3.up * (tossSpeed * 0.69f)
                + Vector3.ClampMagnitude(inheritedVelocity * 0.22f, 0.9f);
            Vector3 spinVel = new Vector3(
                UnityEngine.Random.Range(-4.2f, 4.2f),
                UnityEngine.Random.Range(-4.8f, 4.8f),
                UnityEngine.Random.Range(-5.2f, 5.2f));

            Quaternion spawnRot = Quaternion.LookRotation(horizontalDir, Vector3.up)
                * Quaternion.Euler(UnityEngine.Random.Range(-12f, 14f), UnityEngine.Random.Range(-40f, 40f), sideSign * 82f);

            TacOpsWeaponPickup.Spawn(
                dropWeaponId,
                ammoInMag,
                reserveAmmo,
                hasLaser,
                isSemiAuto,
                spawnPos,
                spawnRot,
                tossVel,
                spinVel,
                _playerCharacterController);
        }

        private void StartReload()
        {
            _isReloading = true;
            BotWeaponCombatProfile profile = ActiveWeaponProfile;
            _reloadEndTime = Time.time + Mathf.Max(0.6f, profile.ReloadSeconds);
            if (enemyAnimator != null)
            {
                enemyAnimator.SetReloading(true);
            }
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.ReloadMagOut, transform.position, 0.45f, 1f);
        }

        private void UpdateReloadTimer()
        {
            if (!_isReloading)
            {
                return;
            }

            if (Time.time >= _reloadEndTime)
            {
                _isReloading = false;
                _ammoInMag = Mathf.Max(1, ActiveWeaponProfile.MagazineCapacity);
                if (enemyAnimator != null)
                {
                    enemyAnimator.SetReloading(false);
                }
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.ReloadBoltRack, transform.position, 0.45f, 1f);
            }
        }

        private void ConfigureNavMeshAgent()
        {
            if (_agent == null) return;

            _agent.speed = archetype.WalkSpeed;
            // Smooth human turning & acceleration so locomotion blends gracefully through Idle -> Walk -> Jog -> Sprint -> Cover.
            _agent.angularSpeed = Mathf.Clamp(archetype.AngularSpeed * 0.72f, 200f, 360f);
            _agent.acceleration = Mathf.Clamp(archetype.Acceleration * 0.78f, 6.0f, 11.5f);
            _agent.stoppingDistance = 0.25f;
            _agent.autoBraking = true;
            _agent.autoRepath = true;
            _agent.autoTraverseOffMeshLink = true;
            _agent.radius = Role == EnemyRole.HeavyGunner ? 0.48f : 0.40f;
            _agent.height = Role == EnemyRole.HeavyGunner ? 1.92f : 1.82f;

            switch (Role)
            {
                case EnemyRole.HeavyGunner: _agent.avoidancePriority = 30; break;
                case EnemyRole.Commander:   _agent.avoidancePriority = 35; break;
                case EnemyRole.Rifleman:    _agent.avoidancePriority = 50; break;
                case EnemyRole.Rusher:      _agent.avoidancePriority = 60; break;
            }

            if (enemyAnimator != null)
            {
                enemyAnimator.SetLocomotionReferenceSpeeds(archetype.WalkSpeed, archetype.SprintSpeed);
            }

            // Guarantee NavMesh grounding via Warp (never desync NavMeshAgent with raw transform teleport).
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
            {
                _agent.Warp(hit.position);
            }
        }

        private void SetAgentDestination(Vector3 worldPos, float speed, bool isSprinting)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                return;
            }

            _isCurrentMoveSprint = isSprinting;
            _desiredAgentSpeed = Mathf.Max(1f, speed);
            _agent.isStopped = false;
            if (Time.time < _microStaggerEndTime)
            {
                _agent.speed = Mathf.Max(0.65f, _desiredAgentSpeed * 0.35f);
                _microStaggerSpeedApplied = true;
            }
            else
            {
                _agent.speed = _desiredAgentSpeed;
                _microStaggerSpeedApplied = false;
            }
            _agent.SetDestination(worldPos);

            if (enemyAnimator != null)
            {
                enemyAnimator.SetSprinting(isSprinting);
            }
        }

        private void ApplyMicroStaggerSpeedSlow()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.isStopped)
            {
                return;
            }

            if (!_microStaggerSpeedApplied)
            {
                _desiredAgentSpeed = Mathf.Max(1f, _agent.speed);
            }
            _agent.speed = Mathf.Max(0.65f, _desiredAgentSpeed * 0.35f);
            _microStaggerSpeedApplied = true;
        }

        private void UpdateMicroStaggerSpeedRecovery()
        {
            if (!_microStaggerSpeedApplied || Time.time < _microStaggerEndTime)
            {
                return;
            }

            _microStaggerSpeedApplied = false;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.speed = Mathf.Max(1f, _desiredAgentSpeed);
            }
        }

        private void StopAgentMovement()
        {
            _isCurrentMoveSprint = false;
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                return;
            }
            _agent.isStopped = true;
            if (enemyAnimator != null)
            {
                enemyAnimator.SetSprinting(false);
            }
        }

        private float GetAgentHorizontalSpeed()
        {
            if (_agent == null || !_agent.enabled)
            {
                return 0f;
            }
            Vector3 vel = _agent.velocity;
            return Mathf.Sqrt(vel.x * vel.x + vel.z * vel.z);
        }

        private bool HasArrivedAtDestination(float threshold)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                return true;
            }

            // Per Unity AI Navigation guide: ALWAYS guard remainingDistance with !pathPending.
            return !_agent.pathPending && _agent.remainingDistance <= threshold;
        }

        private Vector3 ComputeTacticalApproachPosition(Vector3 playerWorldPos, bool preferFlank)
        {
            Vector3 fromPlayer = transform.position - playerWorldPos;
            fromPlayer.y = 0f;
            if (fromPlayer.sqrMagnitude < 0.1f)
            {
                fromPlayer = transform.forward;
            }
            fromPlayer.Normalize();

            float angleOffset = preferFlank
                ? (UnityEngine.Random.value > 0.5f ? 58f : -58f)
                : UnityEngine.Random.Range(-22f, 22f);

            Vector3 dir = Quaternion.Euler(0f, angleOffset, 0f) * fromPlayer;
            BotWeaponCombatProfile profile = ActiveWeaponProfile;
            float dist = Mathf.Clamp(profile.PreferredEngageDistance, profile.MinEngageDistance, profile.MaxAttackRange * 0.8f);
            Vector3 desired = playerWorldPos + dir * dist;

            if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            {
                return hit.position;
            }

            if (NavMesh.SamplePosition(playerWorldPos, out NavMeshHit fallback, 6f, NavMesh.AllAreas))
            {
                return fallback.position;
            }

            return transform.position;
        }

        private bool HasLineOfSightTo(Vector3 targetWorldPos)
        {
            Vector3 eyePos = GetOwnEyePosition();
            Vector3 toTarget = targetWorldPos - eyePos;
            float dist = toTarget.magnitude;
            float effectiveSightRange = Mathf.Max(archetype.SightRange, ActiveWeaponProfile.MaxAttackRange + 4f);
            if (dist > effectiveSightRange || dist < 0.05f)
            {
                return false;
            }

            // Analytical tactical smoke volume check (Fire Extinguisher smoke blinds enemy LOS!)
            if (TacOpsSmokeVolumeRegistry.IsSightBlockedBySmoke(eyePos, targetWorldPos))
            {
                return false;
            }

            // WorldGeometryMask (Default + Environment + Destructible) blocks vision cleanly.
            return !Physics.Linecast(eyePos, targetWorldPos, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore);
        }

        private Vector3 GetOwnEyePosition()
        {
            if (eyeOriginOverride != null)
            {
                return eyeOriginOverride.position;
            }
            if (enemyAnimator != null && enemyAnimator.HeadTransform != null && enemyAnimator.HeadTransform != transform)
            {
                return enemyAnimator.HeadTransform.position + Vector3.up * 0.08f;
            }
            float h = (_state == EnemyState.InCover && _currentCover != null && _currentCover.Type == CoverType.Crouch)
                ? crouchEyeHeight
                : defaultEyeHeight;
            return transform.position + Vector3.up * h;
        }

        private Vector3 GetPlayerEyePosition()
        {
            if (_playerTransform == null) return transform.position + transform.forward * 10f + Vector3.up * 1.6f;
            if (_playerCharacterController != null)
            {
                return _playerTransform.position + Vector3.up * Mathf.Max(0.75f, _playerCharacterController.height * 0.85f);
            }
            return _playerTransform.position + Vector3.up * 1.55f;
        }

        private Vector3 GetPlayerChestPosition()
        {
            if (_playerTransform == null) return transform.position + transform.forward * 10f + Vector3.up * 1.25f;
            if (_playerCharacterController != null)
            {
                return _playerTransform.position + Vector3.up * Mathf.Max(0.55f, _playerCharacterController.height * 0.65f);
            }
            return _playerTransform.position + Vector3.up * 1.22f;
        }

        private void RotateToward(Vector3 worldTarget, float turnSpeed)
        {
            Vector3 toTarget = worldTarget - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.001f) return;

            Quaternion yawRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            Quaternion targetRot = Mathf.Abs(_activePeekLeanCurrent) > 0.005f
                ? yawRot * Quaternion.Euler(0f, 0f, -_activePeekLeanCurrent * 8.5f)
                : yawRot;
            float t = 1f - Mathf.Exp(-Mathf.Max(0.5f, turnSpeed) * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, t);
        }

        private void UpdatePeekLeanDamping(float dt)
        {
            float target = _state == EnemyState.PeekFire && !_isBreachBurstActive ? _activePeekLeanTarget : 0f;
            float blend = 1f - Mathf.Exp(-9.5f * dt);
            _activePeekLeanCurrent = Mathf.Lerp(_activePeekLeanCurrent, target, blend);
            if (Mathf.Abs(_activePeekLeanCurrent) < 0.003f && Mathf.Abs(target) < 0.003f)
            {
                _activePeekLeanCurrent = 0f;
            }

            if (_state != EnemyState.PeekFire && Mathf.Abs(Mathf.DeltaAngle(0f, transform.eulerAngles.z)) > 0.08f)
            {
                Quaternion upright = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, upright, blend);
            }
        }

        private void UpdateTargetCampTracking(Vector3 targetChestPos, bool hasLos)
        {
            float now = Time.time;
            float dt = Mathf.Clamp(now - _lastCampUpdateTime, 0f, 0.25f);
            _lastCampUpdateTime = now;

            if (hasLos)
            {
                _lastKnownTargetPos = targetChestPos;
                _lastSawTargetTime = now;
            }

            Vector3 delta = targetChestPos - _targetCampAnchor;
            delta.y = 0f;
            if (delta.sqrMagnitude <= 2.6f * 2.6f)
            {
                _targetCampDuration += dt;
            }
            else
            {
                _targetCampAnchor = targetChestPos;
                _targetCampDuration = 0f;
            }
        }

        /// <summary>
        /// Veteran/Elite/Master bots lob a telegraphed frag grenade to flush a target camping behind cover,
        /// with strict minimum self-safety distance (7.0m), ceiling/forward arc checks, and generous 14-22s cooldown.
        /// </summary>
        private bool TryStartTacticalFragThrow(Vector3 targetChestPos)
        {
            BotDifficulty diff = TacOpsMatchSettings.Difficulty;
            if (diff == BotDifficulty.Recruit || _isReloading || _pendingGrenadeThrow)
            {
                return false;
            }

            float now = Time.time;
            if (now < _nextGrenadeAllowedTime || now < s_NextGlobalBotGrenadeTime)
            {
                return false;
            }

            bool targetCamping = _targetCampDuration >= 2.2f;
            float sinceSeen = now - _lastSawTargetTime;
            bool recentlyDuckingIntoCover = sinceSeen >= 1.1f && sinceSeen <= 8.5f;
            if (!targetCamping && !recentlyDuckingIntoCover)
            {
                return false;
            }

            Vector3 landPos = recentlyDuckingIntoCover && Vector3.Distance(_lastKnownTargetPos, targetChestPos) <= 6.5f
                ? _lastKnownTargetPos
                : targetChestPos;

            // Ground landing target cleanly
            if (Physics.Raycast(landPos + Vector3.up * 0.6f, Vector3.down, out RaycastHit floorHit, 4.0f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                landPos = floorHit.point + Vector3.up * 0.12f;
            }

            Vector3 myPos = transform.position;
            Vector3 toLand = landPos - myPos;
            Vector3 toLandFlat = new Vector3(toLand.x, 0f, toLand.z);
            float flatDist = toLandFlat.magnitude;

            // Strict self-safety ring so bots NEVER suicide with their own frag!
            if (flatDist < 7.5f || flatDist > 23.5f || Mathf.Abs(toLand.y) > 4.5f)
            {
                return false;
            }

            // Avoid bouncing off a low overhead roof directly back onto ourselves
            Vector3 throwOrigin = myPos + Vector3.up * 1.56f + (toLandFlat / flatDist) * 0.45f;
            if (Physics.Raycast(myPos + Vector3.up * 1.50f, Vector3.up, 1.45f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            float grav = Mathf.Abs(Physics.gravity.y);
            if (grav < 1f) grav = 9.81f;
            float flightTime = Mathf.Clamp(0.68f + flatDist * 0.042f, 0.90f, 1.55f);
            Vector3 displacement = landPos - throwOrigin;
            Vector3 launchVel = new Vector3(
                displacement.x / flightTime,
                (displacement.y + 0.5f * grav * flightTime * flightTime) / flightTime,
                displacement.z / flightTime);

            float launchSpeed = launchVel.magnitude;
            if (launchSpeed < 4.5f || launchSpeed > 26f)
            {
                return false;
            }

            // Ensure initial throw lane is unobstructed for at least 2.2m
            Vector3 launchDir = launchVel / launchSpeed;
            if (Physics.SphereCast(throwOrigin, 0.14f, launchDir, out _, 2.2f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            // Commit to brief 0.38s telegraphed pin-pull windup!
            _pendingGrenadeThrow = true;
            _grenadeWindupEndTime = now + 0.38f;
            _pendingGrenadeLandPos = landPos;
            _pendingGrenadeLaunchVel = launchVel;
            _pendingGrenadeFuseSeconds = Mathf.Clamp(flightTime + 1.35f, 2.2f, 3.4f);

            float cooldownMin = diff == BotDifficulty.Master ? 14f : (diff == BotDifficulty.Elite ? 16f : 18f);
            float cooldownMax = diff == BotDifficulty.Master ? 18f : (diff == BotDifficulty.Elite ? 20f : 22f);
            _nextGrenadeAllowedTime = now + UnityEngine.Random.Range(cooldownMin, cooldownMax);
            s_NextGlobalBotGrenadeTime = now + 5.0f;

            StopAgentMovement();
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.GrenadePin, throwOrigin, 0.85f, UnityEngine.Random.Range(0.95f, 1.05f));
            return true;
        }

        private void TickPendingGrenadeThrow(Vector3 targetEyePos)
        {
            RotateToward(_pendingGrenadeLandPos, 10f);
            float remaining = _grenadeWindupEndTime - Time.time;
            float progress = 1f - Mathf.Clamp01(remaining / 0.38f);

            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(false);
                enemyAnimator.SetSprinting(false);
                enemyAnimator.SetAiming(true, _pendingGrenadeLandPos + Vector3.up * 1.4f);
                enemyAnimator.SetTelegraph(progress, targetEyePos, TacOpsPalette.ThreatCrimson);
            }

            if (remaining > 0f)
            {
                return;
            }

            _pendingGrenadeThrow = false;
            if (enemyAnimator != null)
            {
                enemyAnimator.SetTelegraph(0f, targetEyePos, archetype.VisorAccentColor);
            }

            // Re-verify safe self-distance before releasing the live frag
            if (Vector3.Distance(transform.position, _pendingGrenadeLandPos) >= 6.8f)
            {
                Vector3 toFlat = _pendingGrenadeLandPos - transform.position;
                toFlat.y = 0f;
                Vector3 fwd = toFlat.sqrMagnitude > 0.01f ? toFlat.normalized : transform.forward;
                Vector3 spawnPos = transform.position + Vector3.up * 1.56f + fwd * 0.45f;

                TacOpsFragGrenade frag = TacOpsFragGrenade.CreateFallbackGrenade(spawnPos, Quaternion.LookRotation(fwd, Vector3.up));
                if (frag != null)
                {
                    Vector3 spin = new Vector3(
                        UnityEngine.Random.Range(-8f, 8f),
                        UnityEngine.Random.Range(-5f, 5f),
                        UnityEngine.Random.Range(-8f, 8f));
                    frag.Initialize(gameObject, isPlayerOwned: false, _pendingGrenadeFuseSeconds, _pendingGrenadeLaunchVel, spin);
                    TacOpsServices.Audio?.PlayOneShot(SoundEventId.PropThrow, spawnPos, 0.72f, UnityEngine.Random.Range(0.96f, 1.08f));
                    enemyAnimator?.TriggerShotRecoil(0.95f);
                }
            }

            _nextBurstAllowedTime = Mathf.Max(_nextBurstAllowedTime, Time.time + 0.85f);
            EnterState(_currentCover != null ? EnemyState.InCover : EnemyState.AdvanceCover);
        }

        /// <summary>
        /// Kicks open an intact destructible wooden breach door directly blocking the bot's forward path.
        /// </summary>
        private bool TryKickBlockingDoorAhead(bool forceImmediate)
        {
            float now = Time.time;
            if (now < _nextDoorKickAllowedTime)
            {
                return false;
            }
            if (!forceImmediate && now < _nextDoorProbeTime)
            {
                return false;
            }
            _nextDoorProbeTime = now + 0.26f;

            Vector3 probeDir = transform.forward;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.hasPath)
            {
                Vector3 toSteer = _agent.steeringTarget - transform.position;
                toSteer.y = 0f;
                if (toSteer.sqrMagnitude > 0.04f)
                {
                    probeDir = toSteer.normalized;
                }
            }

            Vector3 origin = transform.position + Vector3.up * 0.98f;
            if (!Physics.Raycast(origin, probeDir, out RaycastHit hit, 1.95f, TacOpsLayers.DestructibleMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            TacOpsDestructibleDoor door = hit.collider.GetComponent<TacOpsDestructibleDoor>()
                ?? hit.collider.GetComponentInParent<TacOpsDestructibleDoor>();
            if (door == null || door.IsBreached)
            {
                return false;
            }

            _nextDoorKickAllowedTime = now + 2.2f;
            door.OnKicked(origin, probeDir, 20f, gameObject);
            enemyAnimator?.TriggerShotRecoil(0.95f);
            return true;
        }

        /// <summary>
        /// Detects when the active target is directly behind a nearby destructible soft wall or closed door
        /// and initiates a deliberate breach burst (or door kick if within boot reach).
        /// </summary>
        private bool TryBeginSoftWallBreach(Vector3 targetChestPos)
        {
            float now = Time.time;
            if (_isReloading || _ammoInMag <= 0 || now < _nextBreachBurstAllowedTime || now < _nextBurstAllowedTime)
            {
                return false;
            }

            BotWeaponCombatProfile profile = ActiveWeaponProfile;
            float maxTargetDist = profile.WeaponId == WeaponId.M870 ? 11.5f
                : (profile.WeaponId == WeaponId.MP7 || profile.WeaponId == WeaponId.M1911 ? 13.0f : 16.5f);

            Vector3 eyePos = GetOwnEyePosition();
            Vector3 toTarget = targetChestPos - eyePos;
            float distToTarget = toTarget.magnitude;
            if (distToTarget < 1.2f || distToTarget > maxTargetDist)
            {
                return false;
            }

            Vector3 dir = toTarget / distToTarget;
            if (!Physics.Raycast(eyePos, dir, out RaycastHit hit, Mathf.Min(9.5f, distToTarget), TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            if (hit.collider == null || hit.collider.gameObject.layer != TacOpsLayers.Destructible)
            {
                return false;
            }

            // Target must be directly behind this wall/door (within 6.8m and no solid concrete wall beyond it)
            float beyondDist = distToTarget - hit.distance;
            if (beyondDist <= 0.25f || beyondDist > 6.8f)
            {
                return false;
            }

            Vector3 probePast = hit.point + dir * 0.35f;
            if (Physics.Linecast(probePast, targetChestPos, TacOpsLayers.EnvironmentMask | TacOpsLayers.DefaultMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            TacOpsDestructibleDoor door = hit.collider.GetComponent<TacOpsDestructibleDoor>()
                ?? hit.collider.GetComponentInParent<TacOpsDestructibleDoor>();
            if (door != null && !door.IsBreached)
            {
                if (hit.distance <= 2.15f && now >= _nextDoorKickAllowedTime)
                {
                    _nextDoorKickAllowedTime = now + 2.2f;
                    _nextBreachBurstAllowedTime = now + 2.5f;
                    door.OnKicked(transform.position + Vector3.up * 0.98f, dir, 20f, gameObject);
                    enemyAnimator?.TriggerShotRecoil(0.95f);
                    return true;
                }

                _isBreachBurstActive = true;
                _breachAimWorldPoint = hit.point;
                _nextBreachBurstAllowedTime = now + UnityEngine.Random.Range(5.2f, 8.2f);
                EnterState(EnemyState.PeekFire);
                return true;
            }

            TacOpsDestructibleCell cell = hit.collider.GetComponent<TacOpsDestructibleCell>()
                ?? hit.collider.GetComponentInParent<TacOpsDestructibleCell>();
            if (cell != null && !cell.IsBroken && cell.ParentWall != null && !cell.ParentWall.IsBreachedWalkable)
            {
                _isBreachBurstActive = true;
                _breachAimWorldPoint = cell.WorldCenter;
                _nextBreachBurstAllowedTime = now + UnityEngine.Random.Range(5.6f, 8.8f);
                EnterState(EnemyState.PeekFire);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Tracks displacement over 1.4s while attempting NavMesh locomotion; if wedged (&lt; 0.25m)
        /// against a barrier/prop, performs a clean lateral sidestep, NavMesh sample nudge, and repath.
        /// </summary>
        private void UpdateStuckAgentRecovery(float dt)
        {
            bool shouldBeMoving = (_state == EnemyState.AdvanceCover || _state == EnemyState.Flank || _state == EnemyState.EvadeGrenade)
                && _knockbackRemaining <= 0.01f
                && !_pendingGrenadeThrow
                && _agent != null
                && _agent.enabled
                && _agent.isOnNavMesh
                && !_agent.isStopped
                && !_agent.pathPending
                && _agent.remainingDistance > coverArrivalThreshold + 0.35f;

            if (!shouldBeMoving)
            {
                _stuckSamplePos = transform.position;
                _stuckSampleTimer = 0f;
                return;
            }

            Vector3 delta = transform.position - _stuckSamplePos;
            delta.y = 0f;
            if (delta.sqrMagnitude >= 0.45f * 0.45f)
            {
                _stuckSamplePos = transform.position;
                _stuckSampleTimer = 0f;
                _consecutiveStuckCount = 0;
                return;
            }

            _stuckSampleTimer += dt;
            if (_stuckSampleTimer < 1.4f)
            {
                return;
            }

            _stuckSampleTimer = 0f;
            if (delta.magnitude >= 0.25f)
            {
                _stuckSamplePos = transform.position;
                _consecutiveStuckCount = 0;
                return;
            }

            _consecutiveStuckCount++;
            _stuckSamplePos = transform.position;

            // If stalled right against a closed wooden breach door, kick it open!
            if (TryKickBlockingDoorAhead(forceImmediate: true))
            {
                return;
            }

            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, fwd) * _stuckRecoverySign;
            _stuckRecoverySign = -_stuckRecoverySign;

            // Apply a small collision-checked lateral nudge to clear snag edges
            Vector3 probeEye = transform.position + Vector3.up * 0.9f;
            Vector3 nudgeDir = side;
            if (Physics.Raycast(probeEye, nudgeDir, 0.9f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                nudgeDir = -side;
            }
            if (!Physics.Raycast(probeEye, nudgeDir, 0.7f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                _agent.Move(nudgeDir * 0.48f);
            }

            Vector3[] escapeProbes =
            {
                transform.position + side * 1.65f - fwd * 0.40f,
                transform.position - side * 1.65f - fwd * 0.40f,
                transform.position - fwd * 1.50f
            };

            Vector3 sampledPos = transform.position;
            bool foundSample = false;
            for (int i = 0; i < escapeProbes.Length; i++)
            {
                if (NavMesh.SamplePosition(escapeProbes[i], out NavMeshHit navHit, 1.8f, NavMesh.AllAreas))
                {
                    if ((navHit.position - transform.position).sqrMagnitude >= 0.35f * 0.35f)
                    {
                        sampledPos = navHit.position;
                        foundSample = true;
                        break;
                    }
                }
            }

            if (_consecutiveStuckCount >= 2)
            {
                _consecutiveStuckCount = 0;
                if (_coordinator != null)
                {
                    _coordinator.ReleaseCoverPoint(this);
                }
                _currentCover = null;
                _agent.ResetPath();
                if (_state == EnemyState.EvadeGrenade)
                {
                    MoveAwayFromHazard();
                }
                else
                {
                    Vector3 targetEye = GetActiveTargetEyePosition();
                    Vector3 altPos = foundSample ? sampledPos : ComputeTacticalApproachPosition(targetEye, preferFlank: true);
                    SetAgentDestination(altPos, archetype.SprintSpeed, isSprinting: true);
                }
            }
            else if (foundSample)
            {
                _agent.ResetPath();
                SetAgentDestination(sampledPos, archetype.WalkSpeed, isSprinting: false);
                _nextCoverEvalTime = Time.time + 0.85f;
            }
            else
            {
                _agent.ResetPath();
                BeginAdvanceCover();
            }
        }

        private void SetPlayerTarget(Transform target)
        {
            _playerTransform = target;
            _playerCharacterController = target != null ? target.GetComponent<CharacterController>() : null;
            _playerMotor = target != null ? target.GetComponent<TacOpsPlayerMotor>() : null;
            _playerHealth = target != null ? target.GetComponent<TacOpsPlayerHealth>() : null;
        }

        private bool HasValidActiveTarget()
        {
            if (_targetingPlayer)
            {
                return _playerTransform != null
                    && _playerTransform.gameObject.activeInHierarchy
                    && (_playerMotor == null || _playerMotor.IsAlive);
            }

            return _targetBot != null && _targetBot != this && _targetBot.IsAlive;
        }

        private bool IsActiveTargetInvulnerable()
        {
            if (_targetingPlayer)
            {
                if (_playerHealth == null && _playerTransform != null)
                {
                    _playerHealth = _playerTransform.GetComponent<TacOpsPlayerHealth>() ?? TacOpsPlayerHealth.Instance;
                }
                return _playerHealth != null && _playerHealth.IsInvulnerable;
            }

            return _targetBot != null && _targetBot.IsInvulnerable;
        }

        private Vector3 GetActiveTargetEyePosition()
        {
            if (_targetingPlayer)
            {
                return GetPlayerEyePosition();
            }

            if (_targetBot != null && _targetBot.IsAlive)
            {
                return _targetBot.GetOwnEyePosition();
            }

            return transform.position + transform.forward * 10f + Vector3.up * 1.55f;
        }

        private Vector3 GetActiveTargetChestPosition()
        {
            if (_targetingPlayer)
            {
                return GetPlayerChestPosition();
            }

            if (_targetBot != null && _targetBot.IsAlive)
            {
                return _targetBot.transform.position + Vector3.up * 1.24f;
            }

            return transform.position + transform.forward * 10f + Vector3.up * 1.24f;
        }

        private void SelectBestFfaTarget()
        {
            Vector3 myPos = transform.position;
            bool bestIsPlayer = false;
            TacOpsEnemyAI bestBot = null;
            float bestScore = float.NegativeInfinity;

            // 1. Evaluate Player candidate
            if (_playerTransform != null && _playerTransform.gameObject.activeInHierarchy && (_playerMotor == null || _playerMotor.IsAlive))
            {
                if (_playerHealth == null)
                {
                    _playerHealth = _playerTransform.GetComponent<TacOpsPlayerHealth>() ?? TacOpsPlayerHealth.Instance;
                }

                Vector3 pEye = GetPlayerEyePosition();
                float dist = Vector3.Distance(myPos, _playerTransform.position);
                bool los = HasLineOfSightTo(pEye);
                bool invuln = _playerHealth != null && _playerHealth.IsInvulnerable;

                float score = 100f - dist * 1.45f;
                if (los) score += 70f;
                if (invuln) score -= 165f;
                if (_targetingPlayer) score += 16f;
                if (_lastAttackerObject == _playerTransform.gameObject && Time.time - _lastTookDamageTime <= 3.5f)
                {
                    score += 34f;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIsPlayer = true;
                    bestBot = null;
                }
            }

            // 2. Evaluate ALL other living bots in the FFA arena
            if (_coordinator != null)
            {
                IReadOnlyList<TacOpsEnemyAI> units = _coordinator.ActiveUnits;
                for (int i = 0; i < units.Count; i++)
                {
                    TacOpsEnemyAI candidate = units[i];
                    if (candidate == null || candidate == this || !candidate.IsAlive)
                    {
                        continue;
                    }

                    float dist = Vector3.Distance(myPos, candidate.transform.position);
                    bool los = HasLineOfSightTo(candidate.GetOwnEyePosition());
                    bool invuln = candidate.IsInvulnerable;

                    float score = 100f - dist * 1.45f;
                    if (los) score += 70f;
                    if (invuln) score -= 165f;
                    if (!_targetingPlayer && _targetBot == candidate) score += 16f;
                    if (_lastAttackerObject == candidate.gameObject && Time.time - _lastTookDamageTime <= 3.5f)
                    {
                        score += 34f;
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestIsPlayer = false;
                        bestBot = candidate;
                    }
                }
            }

            _targetingPlayer = bestIsPlayer;
            _targetBot = bestBot;
        }

        private void ApplyTacticalCombatStrafe(Vector3 targetPos, float strafeSpeedMult)
        {
            if (Time.time >= _nextStrafeFlipTime)
            {
                _strafeSign = -_strafeSign;
                _nextStrafeFlipTime = Time.time + UnityEngine.Random.Range(0.55f, 1.25f);
            }

            Vector3 toTarget = targetPos - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.25f)
            {
                return;
            }

            Vector3 right = Vector3.Cross(Vector3.up, toTarget.normalized);
            Vector3 strafeDir = right * _strafeSign;
            float speed = Mathf.Max(1.2f, archetype.WalkSpeed * strafeSpeedMult);
            Vector3 step = strafeDir * (speed * Time.deltaTime);

            // Guard against strafing straight into a wall
            if (Physics.Raycast(transform.position + Vector3.up * 0.9f, strafeDir, 0.85f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                _strafeSign = -_strafeSign;
                return;
            }

            _agent.Move(step);
        }

        private static DifficultyTuning GetDifficultyTuning()
        {
            switch (TacOpsMatchSettings.Difficulty)
            {
                case BotDifficulty.Recruit:
                    return new DifficultyTuning(0.85f, 5.2f, 2, 3, 1.45f, 0.45f, 0.06f, false, 0f);
                case BotDifficulty.Elite:
                    return new DifficultyTuning(0.24f, 1.6f, 4, 6, 0.78f, 1.55f, 0.24f, true, 0.62f);
                case BotDifficulty.Master:
                    return new DifficultyTuning(0.13f, 0.95f, 4, 7, 0.58f, 2.10f, 0.36f, true, 0.92f);
                case BotDifficulty.Veteran:
                default:
                    return new DifficultyTuning(0.45f, 2.9f, 3, 5, 1.00f, 1.00f, 0.14f, false, 0f);
            }
        }

        private void CacheRimVisualRenderersIfNeeded()
        {
            if (_rimPropBlock == null)
            {
                _rimPropBlock = new MaterialPropertyBlock();
            }

            if (_rimVisualRenderers != null && _rimVisualRenderers.Length > 0)
            {
                return;
            }

            Renderer[] all = GetComponentsInChildren<Renderer>(true);
            List<Renderer> filtered = new List<Renderer>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                Renderer r = all[i];
                if (r != null && (r is MeshRenderer || r is SkinnedMeshRenderer))
                {
                    filtered.Add(r);
                }
            }
            _rimVisualRenderers = filtered.ToArray();
        }

        private void UpdateVisualRimEffects(float dt)
        {
            if (_invulnRemaining > 0f)
            {
                _invulnRemaining = Mathf.Max(0f, _invulnRemaining - dt);
            }

            if (_hitFlashRemaining > 0f)
            {
                _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - dt);
            }

            if (_hitFlashRemaining > 0.001f)
            {
                float denom = _hitFlashIsArmorBreak ? 0.16f : 0.095f;
                float t = Mathf.Clamp01(_hitFlashRemaining / denom);
                Color flashColor;
                if (_hitFlashIsArmorBreak)
                {
                    flashColor = new Color(1.45f, 2.85f, 3.60f, 1f) * t;
                }
                else if (_hitFlashIsHeadshot)
                {
                    flashColor = new Color(2.85f, 1.35f, 0.28f, 1f) * t;
                }
                else if (_hitFlashIsArmor)
                {
                    flashColor = new Color(0.38f, 1.92f, 2.65f, 1f) * t;
                }
                else
                {
                    flashColor = new Color(1.95f, 1.60f, 1.25f, 1f) * t;
                }

                ApplyVisualRimEmission(flashColor);
                return;
            }

            if (_invulnRemaining > 0.001f)
            {
                float pulse = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.time * 13.0f));
                Color shieldColor = Color.Lerp(new Color(0.28f, 0.85f, 1.0f, 1f), Color.white, 0.35f) * (pulse * 0.95f);
                ApplyVisualRimEmission(shieldColor);
                return;
            }

            if (_rimMpbActive)
            {
                ClearVisualRimMpb();
            }
        }

        private void InitializeReactiveArmorPools(EnemyRole role)
        {
            switch (role)
            {
                case EnemyRole.Commander:
                    _maxBodyArmor = 120f;
                    _maxHelmetArmor = 75f;
                    break;
                case EnemyRole.HeavyGunner:
                    _maxBodyArmor = 100f;
                    _maxHelmetArmor = 65f;
                    break;
                case EnemyRole.Rifleman:
                    // Light tactical plate carrier (shatters after ~2 rifle torso shots; head stays crisp unarmored)
                    _maxBodyArmor = 42f;
                    _maxHelmetArmor = 0f;
                    break;
                case EnemyRole.Rusher:
                default:
                    // Agile unarmored CQB flanker for crisp direct flesh hits
                    _maxBodyArmor = 0f;
                    _maxHelmetArmor = 0f;
                    break;
            }

            _currentBodyArmor = _maxBodyArmor;
            _currentHelmetArmor = _maxHelmetArmor;
        }

        private void ApplyVisualRimEmission(Color hdrEmission)
        {
            CacheRimVisualRenderersIfNeeded();
            if (_rimVisualRenderers == null || _rimVisualRenderers.Length == 0)
            {
                return;
            }

            _rimPropBlock.SetColor(EmissionColorId, hdrEmission);
            for (int i = 0; i < _rimVisualRenderers.Length; i++)
            {
                Renderer r = _rimVisualRenderers[i];
                if (r != null)
                {
                    r.SetPropertyBlock(_rimPropBlock);
                }
            }
            _rimMpbActive = true;
        }

        private void ClearVisualRimMpb()
        {
            if (_rimVisualRenderers != null)
            {
                for (int i = 0; i < _rimVisualRenderers.Length; i++)
                {
                    if (_rimVisualRenderers[i] != null)
                    {
                        _rimVisualRenderers[i].SetPropertyBlock(null);
                    }
                }
            }
            _rimMpbActive = false;
        }

        private static string ResolveKillerName(in DamageInfo fatalInfo)
        {
            if (fatalInfo.IsPlayerSource)
            {
                return "OPERATOR";
            }

            if (fatalInfo.Attacker != null)
            {
                TacOpsEnemyAI killerBot = fatalInfo.Attacker.GetComponent<TacOpsEnemyAI>()
                    ?? fatalInfo.Attacker.GetComponentInParent<TacOpsEnemyAI>();
                if (killerBot != null)
                {
                    return killerBot.Callsign;
                }
            }

            if (!string.IsNullOrEmpty(fatalInfo.AttackerCallsign))
            {
                return fatalInfo.AttackerCallsign;
            }

            return fatalInfo.IsExplosive
                ? TacOpsLoc.Get(LocKey.DeathKillerBlast)
                : TacOpsLoc.Get(LocKey.DeathKillerHazard);
        }

        private static int ResolveKillerSlotId(in DamageInfo fatalInfo)
        {
            if (fatalInfo.IsPlayerSource)
            {
                return 0;
            }
            if (fatalInfo.AttackerSlotId >= 1)
            {
                return fatalInfo.AttackerSlotId;
            }
            if (fatalInfo.Attacker != null)
            {
                TacOpsEnemyAI killerBot = fatalInfo.Attacker.GetComponent<TacOpsEnemyAI>()
                    ?? fatalInfo.Attacker.GetComponentInParent<TacOpsEnemyAI>();
                if (killerBot != null)
                {
                    return killerBot.BotSlotId;
                }
            }
            return -1;
        }

        public static string FormatBotCallsign(EnemyRole role, int serial)
        {
            LocKey prefixKey;
            switch (role)
            {
                case EnemyRole.Rusher:      prefixKey = LocKey.EnemyRusher; break;
                case EnemyRole.HeavyGunner: prefixKey = LocKey.EnemyHeavyGunner; break;
                case EnemyRole.Commander:   prefixKey = LocKey.EnemyCommander; break;
                case EnemyRole.Rifleman:
                default:                    prefixKey = LocKey.EnemyRifleman; break;
            }
            return $"{TacOpsLoc.Get(prefixKey)}-{serial:00}";
        }

        private void ResolvePlayerIfNeeded()
        {
            if (_playerTransform != null && _playerTransform.gameObject.activeInHierarchy)
            {
                return;
            }

            if (_coordinator != null && _coordinator.PlayerTransform != null)
            {
                SetPlayerTarget(_coordinator.PlayerTransform);
                return;
            }

            GameObject tagged = GameObject.FindWithTag(TacOpsLayers.TagPlayer);
            if (tagged != null)
            {
                SetPlayerTarget(tagged.transform);
            }
        }

        private void EnsureHitboxesWired()
        {
            _hitboxes.Clear();
            TacOpsHitbox[] existing = GetComponentsInChildren<TacOpsHitbox>(true);
            for (int i = 0; i < existing.Length; i++)
            {
                TacOpsHitbox hb = existing[i];
                hb.Configure(this, hb.HitZone, hb.HitBone);
                _hitboxes.Add(hb);
            }

            if (_hitboxes.Count > 0 || !autoBuildHitboxesIfMissing)
            {
                return;
            }

            // Auto-build clean Layer 9 (EnemyHitbox) locational colliders bound to the Blender hierarchy
            // so headshots (2.0x), heavy/commander visor crits (2.5x), torso (1.0x), and limbs (0.75x) always work!
            Transform hips = FindDeepChild(transform, "Hips");
            Transform chest = FindDeepChild(transform, "Chest");
            Transform head = FindDeepChild(transform, "Head");

            if (head != null)
            {
                AddSphereHitbox(head, "Hitbox_Head", HitZone.Head, Vector3.up * 0.11f, 0.145f);

                if (Role == EnemyRole.HeavyGunner || Role == EnemyRole.Commander)
                {
                    AddBoxHitbox(head, "Hitbox_ArmorVisor", HitZone.ArmorVisor, new Vector3(0f, 0.11f, 0.115f), new Vector3(0.20f, 0.11f, 0.08f));
                }
            }

            if (chest != null)
            {
                float torsoScale = Role == EnemyRole.HeavyGunner ? 1.22f : 1.0f;
                AddBoxHitbox(chest, "Hitbox_Torso", HitZone.Torso, Vector3.up * 0.14f, new Vector3(0.36f * torsoScale, 0.44f, 0.26f * torsoScale));
            }
            if (hips != null)
            {
                AddBoxHitbox(hips, "Hitbox_Pelvis", HitZone.Torso, Vector3.zero, new Vector3(0.32f, 0.24f, 0.22f));
            }

            TryAddLimbHitbox("UpperArm_L", "Forearm_L", 0.075f);
            TryAddLimbHitbox("Forearm_L", "Hand_L", 0.065f);
            TryAddLimbHitbox("UpperArm_R", "Forearm_R", 0.075f);
            TryAddLimbHitbox("Forearm_R", "Hand_R", 0.065f);
            TryAddLimbHitbox("Thigh_L", "Shin_L", 0.095f);
            TryAddLimbHitbox("Shin_L", "Foot_L", 0.080f);
            TryAddLimbHitbox("Thigh_R", "Shin_R", 0.095f);
            TryAddLimbHitbox("Shin_R", "Foot_R", 0.080f);

            // Fallback capsule hitbox if spawned on a non-rigged placeholder object.
            if (_hitboxes.Count == 0)
            {
                AddBoxHitbox(transform, "Hitbox_TorsoFallback", HitZone.Torso, Vector3.up * 0.95f, new Vector3(0.50f, 1.15f, 0.36f));
                AddSphereHitbox(transform, "Hitbox_HeadFallback", HitZone.Head, Vector3.up * 1.66f, 0.16f);
            }
        }

        private void TryAddLimbHitbox(string boneName, string childBoneName, float radius)
        {
            Transform bone = FindDeepChild(transform, boneName);
            if (bone == null) return;
            Transform child = FindDeepChild(transform, childBoneName);

            Vector3 center = Vector3.down * 0.16f;
            float height = 0.34f;
            int direction = 1;

            if (child != null)
            {
                Vector3 localToChild = bone.InverseTransformPoint(child.position);
                float len = localToChild.magnitude;
                if (len > 0.06f)
                {
                    center = localToChild * 0.5f;
                    height = Mathf.Max(radius * 2f, len * 0.92f);
                    float ax = Mathf.Abs(localToChild.x);
                    float ay = Mathf.Abs(localToChild.y);
                    float az = Mathf.Abs(localToChild.z);
                    direction = (ax >= ay && ax >= az) ? 0 : (ay >= ax && ay >= az ? 1 : 2);
                }
            }

            GameObject go = new GameObject($"Hitbox_{boneName}");
            go.layer = TacOpsLayers.EnemyHitbox;
            go.transform.SetParent(bone, false);
            CapsuleCollider cap = go.AddComponent<CapsuleCollider>();
            cap.center = center;
            cap.radius = radius;
            cap.height = height;
            cap.direction = direction;

            TacOpsHitbox hb = go.AddComponent<TacOpsHitbox>();
            hb.Configure(this, HitZone.Limb, bone);
            _hitboxes.Add(hb);
        }

        private void AddSphereHitbox(Transform parentBone, string name, HitZone zone, Vector3 center, float radius)
        {
            GameObject go = new GameObject(name);
            go.layer = TacOpsLayers.EnemyHitbox;
            go.transform.SetParent(parentBone, false);
            SphereCollider sphere = go.AddComponent<SphereCollider>();
            sphere.center = center;
            sphere.radius = radius;

            TacOpsHitbox hb = go.AddComponent<TacOpsHitbox>();
            hb.Configure(this, zone, parentBone);
            _hitboxes.Add(hb);
        }

        private void AddBoxHitbox(Transform parentBone, string name, HitZone zone, Vector3 center, Vector3 size)
        {
            GameObject go = new GameObject(name);
            go.layer = TacOpsLayers.EnemyHitbox;
            go.transform.SetParent(parentBone, false);
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;

            TacOpsHitbox hb = go.AddComponent<TacOpsHitbox>();
            hb.Configure(this, zone, parentBone);
            _hitboxes.Add(hb);
        }

        private static Vector3 ApplyAngularSpread(Vector3 direction, float maxSpreadDegrees)
        {
            if (maxSpreadDegrees <= 0.01f) return direction;
            float yaw = UnityEngine.Random.Range(-maxSpreadDegrees, maxSpreadDegrees);
            float pitch = UnityEngine.Random.Range(-maxSpreadDegrees, maxSpreadDegrees);
            return (Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, Vector3.Cross(Vector3.up, direction).normalized)) * direction;
        }

        private static SurfaceType InferWorldSurface(Collider col)
        {
            if (col == null) return SurfaceType.Concrete;
            if (col.gameObject.layer == TacOpsLayers.Destructible) return SurfaceType.Metal;

            string lower = col.name.ToLowerInvariant();
            if (lower.Contains("container") || lower.Contains("catwalk") || lower.Contains("steel") || lower.Contains("metal") || lower.Contains("barrel"))
            {
                return SurfaceType.Metal;
            }
            if (lower.Contains("crate") || lower.Contains("wood") || lower.Contains("plank"))
            {
                return SurfaceType.Wood;
            }
            if (lower.Contains("sandbag") || lower.Contains("dirt"))
            {
                return SurfaceType.Dirt;
            }
            return SurfaceType.Concrete;
        }

        private static string FormatWeaponLabel(in DamageInfo info)
        {
            if (info.IsMelee) return "MELEE";
            if (info.IsExplosive)
            {
                return info.WeaponId == WeaponId.FragM67 ? "FRAG" : "BLAST";
            }

            switch (info.WeaponId)
            {
                case WeaponId.M4A1:    return "VX-4";
                case WeaponId.MP7:     return "PDW-7";
                case WeaponId.M1911:   return "P45";
                case WeaponId.M870:    return "B12";
                case WeaponId.HC50:    return "HC-50";
                case WeaponId.KR76:    return "KR-76";
                case WeaponId.MG55:    return "MG-55";
                case WeaponId.SR7:     return "SR-7";
                case WeaponId.FragM67: return "FRAG";
                case WeaponId.Melee:   return "MELEE";
                default:               return "FIREARM";
            }
        }

        private static Transform FindDeepChild(Transform root, string exactName)
        {
            if (root == null) return null;
            if (root.name == exactName) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeepChild(root.GetChild(i), exactName);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }
    }
}

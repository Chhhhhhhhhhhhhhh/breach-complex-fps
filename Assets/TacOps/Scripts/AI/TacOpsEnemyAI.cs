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
    public sealed partial class TacOpsEnemyAI : MonoBehaviour, IDamageable, IRadarTrackable
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static int s_NextKillFeedId = 1;
        private static int s_NextBotSerial = 1;
        private static float s_NextGlobalBotGrenadeTime;

        private readonly struct DifficultyTuning
        {
            public readonly float ReactionSeconds;
            public readonly float AimSpreadDegrees;
            public readonly float BurstCooldownMult;
            public readonly float FlankWeightMult;
            public readonly float HeadshotChanceVsPlayer;

            public DifficultyTuning(
                float reactionSeconds,
                float aimSpreadDegrees,
                float burstCooldownMult,
                float flankWeightMult,
                float headshotChanceVsPlayer)
            {
                ReactionSeconds = reactionSeconds;
                AimSpreadDegrees = aimSpreadDegrees;
                BurstCooldownMult = burstCooldownMult;
                FlankWeightMult = flankWeightMult;
                HeadshotChanceVsPlayer = headshotChanceVsPlayer;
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
        private int _botSerialNumber = 1;
        private int _botSlotId = -1;
        private WeaponId _assignedWeaponId = WeaponId.None;
        private BotWeaponCombatProfile _weaponProfile;
        private bool _hasWeaponProfile;
        private bool _hasWeaponLaser;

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

        // Stage 2 AI tactical polish: cover return preservation, 3D footsteps, FOV stealth, burst convergence
        private bool _returningToExistingCover;
        private GroundStride _groundStride;
        private float _lastDamagedTime = -99f;
        private int _burstShotIndex;

        // Overhaul v3.0 AI upgrades: close-range duel hysteresis, gunshot/near-miss hearing, cover-stall escape, Killhouse Clear defender leash
        private float _duelCommitUntil;
        private bool _duelCommitIsPlayer;
        private TacOpsEnemyAI _duelCommitBot;
        private float _alertedByAudioUntil;
        private Vector3 _lastHeardThreatPos;
        private bool _heardThreatIsPlayer;
        private float _coverStallTimer;
        private TacOpsCoverPoint _blacklistedCover;
        private float _blacklistedCoverUntil;
        private bool _isKillhouseClearDefender;
        private Vector3 _defenderHoldAnchor;
        private float _defenderLeashRadius = 9.5f;
        private int _defenderSectorIndex = -1;

        public bool IsKillhouseClearDefender => _isKillhouseClearDefender;
        public int DefenderSectorIndex => _defenderSectorIndex;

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
        public string Callsign => LanRoom.InRound ? LanRoom.Current.Label(LanId>=0 ? LanId : LanRoom.Humans+BotSlotId-1) : _arenaParticipant
            ? ArenaName(Role, BotSlotId, IsRival, EquippedWeaponId)
            : FormatBotCallsign(Role, _botSerialNumber);

        // IDamageable
        public bool IsAlive => _state != EnemyState.Dead && _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => _maxHealth;

        // IRadarTrackable
        public int TrackId => _entityId.GetHashCode();
        public Vector3 WorldPosition => transform.position;
        public Vector3 WorldForward => transform.forward;
        public bool IsActiveOnRadar => IsAlive && gameObject.activeInHierarchy;
        public bool IsHostile => !(LanRoom.Teams && LanId>=0 && LanId<LanRoom.Humans);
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
            OperatorWardrobe.Fit(gameObject, Role.ToString());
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

        private void OnEnable()
        {
            TacOpsEvents.OnAudibleThreatEmitted += HandleAudibleThreatEmitted;
            TacOpsEvents.OnWeaponFired += HandleWeaponFiredNearMiss;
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
            EndDuelMove();
            ResetExchange(true);
            TacOpsEvents.OnAudibleThreatEmitted -= HandleAudibleThreatEmitted;
            TacOpsEvents.OnWeaponFired -= HandleWeaponFiredNearMiss;
            TacOpsServices.UnregisterRadarTrackable(this);
            if (_coordinator != null)
            {
                _coordinator.UnregisterUnit(this);
            }
        }

        private void OnDestroy()
        {
            TacOpsEvents.OnAudibleThreatEmitted -= HandleAudibleThreatEmitted;
            TacOpsEvents.OnWeaponFired -= HandleWeaponFiredNearMiss;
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
            int weaponVariationSeed = 0,
            WeaponId weaponOverride = WeaponId.None,
            float bodyArmorOverride = -1f,
            float helmetArmorOverride = -1f,
            float maxHealthOverride = -1f)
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

            _assignedWeaponId = weaponOverride != WeaponId.None
                ? weaponOverride
                : TacOpsEnemyPresets.PickVariedBotWeapon(Role, _botSerialNumber + Mathf.Max(0, weaponVariationSeed));
            _weaponProfile = TacOpsEnemyPresets.GetBotWeaponProfile(EquippedWeaponId);
            _hasWeaponProfile = true;
            _hasWeaponLaser = TacOpsWeaponPresets.GetDefaultHasLaserAttachment(EquippedWeaponId);

            _nextBurstShotTime = 0f;
            ClearSightHistory();
            _targetingPlayer = true;
            _targetBot = null;
            _lastAttackerObject = null;
            _nextTargetScanTime = Time.time;

            _maxHealth = maxHealthOverride > 10f ? maxHealthOverride : Mathf.Max(10f, archetype.MaxHealth);
            _currentHealth = _maxHealth;
            if (bodyArmorOverride >= 0f || helmetArmorOverride >= 0f)
            {
                _maxBodyArmor = Mathf.Max(0f, bodyArmorOverride);
                _maxHelmetArmor = Mathf.Max(0f, helmetArmorOverride);
                _currentBodyArmor = _maxBodyArmor;
                _currentHelmetArmor = _maxHelmetArmor;
            }
            else
            {
                InitializeReactiveArmorPools(Role);
            }
            _returningToExistingCover = false;
            _groundStride = default;
            _lastDamagedTime = -99f;
            _burstShotIndex = 0;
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

            _duelCommitUntil = -10f;
            _duelCommitIsPlayer = false;
            _duelCommitBot = null;
            _alertedByAudioUntil = -10f;
            _lastHeardThreatPos = transform.position + transform.forward * 8f;
            _heardThreatIsPlayer = false;
            _coverStallTimer = 0f;
            _blacklistedCover = null;
            _blacklistedCoverUntil = -10f;
            _isKillhouseClearDefender = false;
            _defenderHoldAnchor = transform.position;
            _defenderLeashRadius = 9.5f;
            _defenderSectorIndex = -1;
            SetDeployment();
            _previousRoot = transform.position;
            _strideVelocity = _balanceVelocity = Vector3.zero;
            _nextBalanceTime = 0f;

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
                enemyAnimator.SetWeaponLaserEquipped(_hasWeaponLaser);
                enemyAnimator.SetGrenadeWindup(false);
                enemyAnimator.SetLocomotionSuppressed(false);
            }

            if (_coordinator != null)
            {
                _coordinator.RegisterUnit(this);
            }
            TacOpsServices.RegisterRadarTrackable(this);

            _initialized = true;
            if (LanId >= 0)
            {
                if (_agent) _agent.enabled = false;
                _state = EnemyState.InCover;
                return;
            }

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

        /// <summary>
        /// Configures this enemy as a structured room/sector defender for Killhouse Tactical Clear mode:
        /// targets strictly the Player (zero bot-vs-bot fighting), holds within leashRadius of its
        /// room anchor until engaged/breached, and disables FFA spawn invulnerability.
        /// </summary>
        public void ConfigureKillhouseClearDefender(Vector3 holdAnchor, float leashRadius = 9.0f, int sectorIndex = 0)
        {
            _isKillhouseClearDefender = true;
            _defenderHoldAnchor = holdAnchor;
            _defenderLeashRadius = Mathf.Max(3.5f, leashRadius);
            _defenderSectorIndex = sectorIndex;
            JoinDefendingPair();
            _invulnRemaining = 0f;
            _targetingPlayer = true;
            _targetBot = null;
            _duelCommitUntil = -10f;
            ClearVisualRimMpb();

            if (_coordinator != null)
            {
                _coordinator.ReleaseFlankSlot(this);
                _coordinator.ReleaseCoverPoint(this);
            }
            _currentCover = null;
            EnterState(EnemyState.InCover);
        }

        /// <summary>
        /// Alerts this bot to a nearby gunshot, explosion, or whizzing near-miss round so bots never
        /// ignore close-range shots or .50 rounds whistling past their head.
        /// </summary>
        public void NotifyAudibleThreat(Vector3 origin, float audibleRadius, bool isPlayerSource, bool isNearMiss = false)
        {
            if (!IsAlive || !gameObject.activeInHierarchy)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                return;
            }

            if (_isKillhouseClearDefender && !isPlayerSource)
            {
                return;
            }

            Vector3 delta = origin - transform.position;
            float distSq = delta.sqrMagnitude;
            if (!isNearMiss && !isPlayerSource && distSq < 1.25f)
            {
                return;
            }

            float radiusScale = _isKillhouseClearDefender ? 0.62f : 1.0f;
            float effectiveRadius = Mathf.Max(4.5f, audibleRadius * radiusScale);
            if (!isNearMiss && distSq > effectiveRadius * effectiveRadius)
            {
                return;
            }

            float now = Time.time;
            _alertedByAudioUntil = Mathf.Max(_alertedByAudioUntil, now + (isNearMiss ? 4.5f : 3.5f));
            _lastHeardThreatPos = origin;
            if (isPlayerSource) RememberContact(origin, false);
            _heardThreatIsPlayer = isPlayerSource;
            _lastKnownTargetPos = origin;
            _nextTargetScanTime = Mathf.Min(_nextTargetScanTime, now);

            if (isPlayerSource && _playerTransform != null && distSq <= 196f)
            {
                _duelCommitIsPlayer = true;
                _duelCommitBot = null;
                _duelCommitUntil = Mathf.Max(_duelCommitUntil, now + 2.8f);
            }

            if (_state == EnemyState.InCover && !_isReloading)
            {
                _nextDecisionTime = Mathf.Min(_nextDecisionTime, now + 0.05f);
            }

            if (isNearMiss)
            {
                _underFireUntil = now + .74f;
                Vector3 toThreat = origin - transform.position;
                toThreat.y = 0f;
                if (toThreat.sqrMagnitude > 0.04f)
                {
                    Quaternion snapRot = Quaternion.LookRotation(toThreat.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, snapRot, 0.65f);
                }
            }
        }

        private void HandleAudibleThreatEmitted(Vector3 worldOrigin, float audibleRadius, bool isPlayerSource)
        {
            if (LanId < 0) NotifyAudibleThreat(worldOrigin, audibleRadius, isPlayerSource, isNearMiss: false);
        }

        private void HandleWeaponFiredNearMiss(WeaponId weapon, Vector3 muzzlePos, Vector3 direction)
        {
            if (LanId >= 0 || !IsAlive || !gameObject.activeInHierarchy || weapon == WeaponId.Melee || weapon == WeaponId.FragM67)
            {
                return;
            }

            if (direction.sqrMagnitude < 0.01f)
            {
                return;
            }

            Vector3 dirNorm = direction.normalized;
            Vector3 chestPos = transform.position + Vector3.up * 1.25f;
            Vector3 toBot = chestPos - muzzlePos;
            float along = Vector3.Dot(toBot, dirNorm);
            if (along < 0.6f || along > 55f)
            {
                return;
            }

            Vector3 closestPoint = muzzlePos + dirNorm * along;
            float perpDistSq = (chestPos - closestPoint).sqrMagnitude;
            if (perpDistSq > 3.2f * 3.2f)
            {
                return;
            }

            // Ensure no solid wall completely blocked the round far upstream of the bot
            if (Physics.Linecast(muzzlePos, closestPoint, TacOpsLayers.EnvironmentMask | TacOpsLayers.DefaultMask, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            NotifyAudibleThreat(muzzlePos, 60f, isPlayerSource: true, isNearMiss: true);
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
            Transform hitBone = (info.HitZone == HitZone.Head || info.HitZone == HitZone.ArmorVisor) && enemyAnimator
                ? enemyAnimator.HeadTransform : null;
            return ReceiveHitboxDamage(in info, hitBone);
        }

        /// <summary>
        /// Central damage resolver called by TacOpsHitbox (with zone-scaled damage and exact struck bone)
        /// or direct root hits.
        /// </summary>
        public HitResult ReceiveHitboxDamage(in DamageInfo info, Transform struckBone)
        {
            if (LanId >= 0) return LanRoom.Playing ? LanRoom.Current.Hurt(LanId, info) : default;
            if (LanRoom.Teams && info.Attacker && info.Attacker.TryGetComponent<TacOpsEnemyAI>(out var ally) && ally.LanId < 0)
                return default;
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
            _lastDamagedTime = Time.time;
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
            if (brokeArmor && HasHeavyArmor && !brokeHelmet)
                _displacedUntil = Time.time + 2.6f;
            _lastTookDamageTime = Time.time;
            if (info.Attacker != null && info.Attacker != gameObject)
            {
                _lastAttackerObject = info.Attacker;
                _nextTargetScanTime = Mathf.Min(_nextTargetScanTime, Time.time + 0.05f);

                // Taking fire in close quarters (< 14m) locks 2.8s duel commitment onto the attacker
                float attackerDistSq = (info.Attacker.transform.position - transform.position).sqrMagnitude;
                if (attackerDistSq <= 14.0f * 14.0f)
                {
                    if (info.IsPlayerSource)
                    {
                        _duelCommitIsPlayer = true;
                        _duelCommitBot = null;
                        _duelCommitUntil = Time.time + 2.8f;
                    }
                    else if (!_isKillhouseClearDefender)
                    {
                        TacOpsEnemyAI attackerBot = info.Attacker.GetComponent<TacOpsEnemyAI>()
                            ?? info.Attacker.GetComponentInParent<TacOpsEnemyAI>();
                        if (attackerBot != null && attackerBot != this && attackerBot.IsAlive)
                        {
                            _duelCommitIsPlayer = false;
                            _duelCommitBot = attackerBot;
                            _duelCommitUntil = Time.time + 2.8f;
                        }
                    }
                }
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
                bool legHit = info.HitZone == HitZone.Limb && TacOpsEnemyRagdoll.IsLeg(struckBone, info.Point, transform);

                // Use the same incoming momentum as the ragdoll, even when a plate absorbed the damage.
                float strength = Mathf.Lerp(.68f, 1.36f, Mathf.InverseLerp(7f, 39f, info.Impulse));
                if (isArmorHit && !brokeArmor) strength *= .78f;
                if (brokeArmor) strength = Mathf.Max(1.18f, strength);
                Vector3 stride = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(_strideVelocity, Vector3.up), 7.5f);
                strength = Mathf.Clamp(strength - .034f * Vector3.Dot(stride, hitDir), .56f, 1.48f);

                if (enemyRagdoll != null)
                {
                    float flinchPower = strength * (isHeadshot ? 2.05f : (brokeArmor ? 1.6f : (isHeavyHit ? 1.32f : 1.16f)));
                    enemyRagdoll.TriggerHitFlinch(hitDir, info.HitZone, flinchPower);
                }

                if (enemyAnimator != null)
                {
                    enemyAnimator.TriggerHitReaction(info.HitZone, hitDir, info.Point, isHeavyHit, legHit, brokeArmor, strength, stride, struckBone);
                }

                if (legHit || isHeadshot || isHeavyHit)
                {
                LoseBalance(hitDir, legHit, brokeArmor, info.Impulse);
                float recover = brokeArmor ? .34f : legHit ? .25f : .14f;
                _microStaggerEndTime = Mathf.Max(_microStaggerEndTime, Time.time + recover);
                _nextBurstShotTime = Mathf.Max(_nextBurstShotTime, Time.time + (brokeArmor ? .32f : .14f));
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
                if (brokeArmor && _state == EnemyState.HitStagger)
                    _staggerEndTime = Mathf.Max(_staggerEndTime, Time.time + .32f);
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
            _evadeEndTime = Time.time + 3.25f;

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
            if (LanId >= 0) return;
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

            UpdateBotFootsteps(Time.deltaTime);
            TrackMovement(Time.deltaTime);
            StepBalance(Time.deltaTime);
            ResolvePlayerIfNeeded();
            if (_revengeUntil > 0f && Time.time >= _revengeUntil) ResolveRevenge();
            UpdateVisualRimEffects(Time.deltaTime);
            UpdateReloadTimer();
            UpdateMicroStaggerSpeedRecovery();
            UpdateKineticKnockback(Time.deltaTime);
            enemyAnimator?.SetLocomotionSuppressed(_knockbackRemaining > 0.01f);
            if (!IsAlive)
            {
                return;
            }

            // Immediately drop dead target aim tracking on the exact frame a target dies (prevents floor/corpse staring)
            if (!_targetingPlayer && (_targetBot == null || !_targetBot.IsAlive))
            {
                _targetBot = null;
                if (!_duelCommitIsPlayer && (_duelCommitBot == null || !_duelCommitBot.IsAlive))
                {
                    _duelCommitBot = null;
                    _duelCommitUntil = -10f;
                }
                enemyAnimator?.ClearAimTarget();
                _nextTargetScanTime = Time.time;
            }
            else if (_targetingPlayer && _playerMotor != null && !_playerMotor.IsAlive)
            {
                if (_duelCommitIsPlayer)
                {
                    _duelCommitUntil = -10f;
                }
                enemyAnimator?.ClearAimTarget();
                _nextTargetScanTime = Time.time;
            }

            // Keep momentum through a target change. Finish the physical move without shooting
            // a defeated opponent, then scan again once boots are on the ground.
            if (CarryingMove && !HasValidActiveTarget())
            {
                _study.Visible = false;
                TickDuelMove();
                _nextTargetScanTime = Time.time;
                return;
            }
            if (!CarryingMove && (Time.time >= _nextTargetScanTime || !HasValidActiveTarget()))
            {
                SelectBestFfaTarget();
                _nextTargetScanTime = Time.time + UnityEngine.Random.Range(0.24f, 0.38f);
            }

            if (!HasValidActiveTarget())
            {
                if (_harbor) { LeaveCorner(); _wasExposed = _seesPlayer = false; }
                _study.Visible = false;
                EndDuelMove();
                ResetExchange(true);
                ResetObservation();
                ClearSightHistory();
                enemyAnimator?.ClearAimTarget();
                return;
            }

            // The actual eye position is a visibility probe only. A hidden player must not
            // steer a bot's flank, cover search, grenade, aim animation or target selection.
            bool observingPlayer = _harbor && _targetingPlayer;
            Vector3 targetEyePos = observingPlayer ? GetPlayerEyePosition() : GetActiveTargetEyePosition();
            bool targetInvuln = IsActiveTargetInvulnerable();
            bool hasLos = HasLineOfSightTo(targetEyePos) && !(observingPlayer && targetInvuln);
            _seesPlayer = observingPlayer && hasLos;
            if (observingPlayer && !hasLos) targetEyePos = GetActiveTargetEyePosition();
            Vector3 targetChestPos = GetActiveTargetChestPosition();

            if (hasLos && !targetInvuln)
            {
                float engageDistSq = (targetEyePos - transform.position).sqrMagnitude;
                if (engageDistSq <= 14.0f * 14.0f)
                {
                    _duelCommitIsPlayer = _targetingPlayer;
                    _duelCommitBot = _targetingPlayer ? null : _targetBot;
                    _duelCommitUntil = Time.time + 2.8f;
                }
            }
            else if (!_holdingCorner && Time.time <= _alertedByAudioUntil && _state != EnemyState.EvadeGrenade)
            {
                // Snap awareness toward nearby gunshot or near-miss while searching for visual lock
                RotateToward(_lastHeardThreatPos, 11.5f);
            }

            if (_targetingPlayer && hasLos && _coordinator != null && _playerTransform != null)
            {
                _coordinator.ReportPlayerSighting(_playerTransform.position);
            }

            UpdateTargetCampTracking(targetChestPos, hasLos);
            UpdateTracking(hasLos && !targetInvuln, targetChestPos, Time.time, Time.deltaTime);
            StudyDuel(hasLos && !targetInvuln);
            if (_targetingPlayer && hasLos && !targetInvuln) RememberContact(targetChestPos, true);
            UpdatePeekLeanDamping(Time.deltaTime);
            UpdateEvasion(hasLos && !targetInvuln, targetEyePos);

            if (_pendingGrenadeThrow)
            {
                TickPendingGrenadeThrow(targetEyePos);
                return;
            }

            if (TickHarborDuel(targetChestPos, hasLos && !targetInvuln) ||
                TickTactics(targetEyePos, targetChestPos, hasLos && !targetInvuln))
            {
                UpdateStuckAgentRecovery(Time.deltaTime);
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

        private void UpdateBotFootsteps(float dt)
        {
            if (CarryingMove || !_agent || !_agent.enabled || !_agent.isOnNavMesh || _knockbackRemaining > .01f)
            {
                _groundStride.Stop();
                return;
            }
            // Sample before TrackMovement updates _previousRoot. Animation speed keeps
            // decaying after an abrupt stop and would otherwise produce phantom steps.
            _groundStride.Advance(this, transform.position - _previousRoot, dt, false,
                enemyAnimator && enemyAnimator.BootsCrouched, _isCurrentMoveSprint, Role == EnemyRole.HeavyGunner);
        }

        private void EnterState(EnemyState nextState)
        {
            EndDuelMove();
            ResetExchange(false);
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

            if (nextState != EnemyState.AdvanceCover && _maneuver != Maneuver.None)
                FinishManeuver(false);
            _state = nextState;
            _stateEnterTime = Time.time;
            _stuckSamplePos = transform.position;
            _stuckSampleTimer = 0f;
            _coverStallTimer = 0f;

            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(false);
                enemyAnimator.SetSprinting(false);
                enemyAnimator.SetGrenadeWindup(false);
                enemyAnimator.SetTelegraph(0f, transform.position + transform.forward * 5f, archetype.VisorAccentColor);
            }

            if (_agent != null && _agent.enabled)
            {
                _agent.updateRotation = nextState != EnemyState.PeekFire
                    && nextState != EnemyState.InCover
                    && nextState != EnemyState.HitStagger;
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
            if (_maneuver != Maneuver.None)
            {
                SetAgentDestination(_goal, archetype.SprintSpeed, true);
                return;
            }
            Vector3 targetEye = GetActiveTargetEyePosition();
            bool preferFlank = Role == EnemyRole.Rusher;

            if (_returningToExistingCover && _currentCover != null)
            {
                _returningToExistingCover = false;
                SetAgentDestination(_currentCover.GetNavMeshCoverPosition(), archetype.WalkSpeed, false);
                _nextCoverEvalTime = Time.time + UnityEngine.Random.Range(2.0f, 3.2f);
                return;
            }
            _returningToExistingCover = false;

            if (_coordinator != null && archetype.CoverPreference > 0.15f)
            {
                TacOpsCoverPoint candidateCover = _coordinator.RequestCoverPoint(
                    this,
                    targetEye,
                    preferFlank,
                    excludedCover: GetActiveBlacklistedCover());

                if (_isKillhouseClearDefender && candidateCover != null &&
                    Vector3.Distance(candidateCover.CoverPosition, _defenderHoldAnchor) > _defenderLeashRadius)
                {
                    _coordinator.ReleaseCoverPoint(this);
                    candidateCover = null;
                }

                _currentCover = candidateCover;
            }

            if (_currentCover != null)
            {
                bool shouldSprint = Role == EnemyRole.Rusher ||
                                    Vector3.Distance(transform.position, _currentCover.CoverPosition) > 7f;
                SetAgentDestination(_currentCover.GetNavMeshCoverPosition(), shouldSprint ? archetype.SprintSpeed : archetype.WalkSpeed, shouldSprint);
            }
            else if (_isKillhouseClearDefender)
            {
                Vector3 holdPos = ComputeDefenderHoldPosition(targetEye);
                SetAgentDestination(holdPos, archetype.WalkSpeed, false);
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

            float currentSpeed = Mathf.Max(GetAgentHorizontalSpeed(), enemyAnimator != null ? enemyAnimator.CurrentPlanarSpeed : 0f);
            bool shouldCrouch = _currentCover != null && _currentCover.Type == CoverType.Crouch && currentSpeed < 2.4f;
            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(shouldCrouch);
                enemyAnimator.SetSprinting(false);
            }

            if (_ammoInMag <= 0 && !_isReloading)
            {
                StartReload();
            }

            _nextDecisionTime = Time.time + UnityEngine.Random.Range(.36f, .82f) * Mathf.Lerp(1.2f, .54f, DuelSkill);
        }

        private void TickInCover(Vector3 playerEyePos, Vector3 playerChestPos, bool hasLos)
        {
            float distToPlayerNow = Vector3.Distance(transform.position, playerEyePos);
            bool defenderAlert = !_isKillhouseClearDefender
                || hasLos
                || distToPlayerNow <= 16.5f
                || Time.time <= _alertedByAudioUntil
                || (Time.time - _lastTookDamageTime) < 4.0f;

            if (defenderAlert)
            {
                RotateToward(hasLos ? playerEyePos : (Time.time <= _alertedByAudioUntil ? _lastHeardThreatPos : playerEyePos), 6.5f);
            }

            float coverSpeed = Mathf.Max(GetAgentHorizontalSpeed(), enemyAnimator != null ? enemyAnimator.CurrentPlanarSpeed : 0f);
            bool shouldCrouch = ((_currentCover != null && _currentCover.Type == CoverType.Crouch) ||
                                (_isReloading && _currentCover != null)) && coverSpeed < 2.4f;
            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(shouldCrouch);
                enemyAnimator.SetSprinting(false);
                enemyAnimator.SetAiming(hasLos && _isKillhouseClearDefender, playerChestPos);
            }

            if (Time.time < _nextDecisionTime)
            {
                return;
            }
            _nextDecisionTime = Time.time + UnityEngine.Random.Range(.26f, .52f) * Mathf.Lerp(1.15f, .57f, DuelSkill);

            // Wait out reload safely behind cover.
            if (_isReloading)
            {
                return;
            }

            // Killhouse Clear defenders hold their assigned sector/room pocket until player breaches or approaches!
            if (_isKillhouseClearDefender && !defenderAlert)
            {
                return;
            }

            float distToPlayer = distToPlayerNow;
            BotWeaponCombatProfile profile = ActiveWeaponProfile;

            // Check whether current cover has been flanked/compromised or player moved far out of weapon range.
            bool coverCompromised = _currentCover != null &&
                                    !_currentCover.ProvidesProtectionFrom(playerEyePos) &&
                                    (hasLos || Time.time - _lastTookDamageTime < 1.5f);
            bool tooFar = !_isKillhouseClearDefender && distToPlayer > profile.MaxAttackRange * 0.94f;
            bool tooClose = distToPlayer < profile.MinEngageDistance * 0.78f
                && Role != EnemyRole.Rusher
                && profile.WeaponId != WeaponId.M870
                && profile.WeaponId != WeaponId.MP7;

            if (!hasLos && !IsActiveTargetInvulnerable())
            {
                if (!_isKillhouseClearDefender && TryStartTacticalFragThrow(playerChestPos))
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
                if (!_isKillhouseClearDefender && _coordinator != null &&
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
            if (!_isKillhouseClearDefender && Time.time - _stateEnterTime > 2.0f &&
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
                bool canPeek = hasLos || (_currentCover &&
                    (_currentCover.TryGetBestPeekPosition(PeekThreat(playerEyePos), out _peekPosition, out _) ||
                    (NearCover && Time.time - _stateEnterTime < 2f && RecentContact)));

                if (canPeek)
                {
                    if (_coordinator == null || _coordinator.RequestFireToken(this, _targetingPlayer) || distToPlayer < 4.5f)
                    {
                        EnterState(EnemyState.PeekFire);
                        return;
                    }
                }
                else if (Time.time - _stateEnterTime > 2.4f && (!_isKillhouseClearDefender || distToPlayer <= 16.5f))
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
            _burstShotIndex = 0;
            _followups = 0;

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

                if (HoldingStill && profile.BurstMaxShots > 1)
                    minShots = Mathf.Max(minShots, Mathf.Min(maxShots, 2 + (int)TacOpsMatchSettings.Difficulty));
                _shotsRemainingInBurst = Mathf.Max(1, Mathf.Min(_ammoInMag, UnityEngine.Random.Range(minShots, maxShots + 1)));
                MatchBurst(profile, false);

                Vector3 targetEye = PeekThreat(GetActiveTargetEyePosition());
                bool covered = NearCover;
                if (TryDuelMove(targetEye, covered))
                {
                    // Movement and aiming overlap. TickPeekFire owns the shot window.
                    _peekPosition = _moveStart + _travel;
                }
                else if (covered && !HoldingStill && _currentCover.TryGetBestPeekPosition(targetEye, out Vector3 peekPos, out CoverPeekSide side))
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
                enemyAnimator.SetAiming(true, ResolveAimTarget(GetActiveTargetChestPosition(), _sampleCount > 0));
            }
        }

        private void TickPeekFire(Vector3 playerEyePos, Vector3 playerChestPos, bool hasLos)
        {
            DifficultyTuning diff = GetDifficultyTuning();
            BotWeaponCombatProfile profile = ActiveWeaponProfile;
            if (TickDuelMove()) return;
            float range = Vector3.Distance(transform.position, playerEyePos);
            if (!TickImitation(playerEyePos, range, hasLos))
            {
                if (UsesCloseFootwork(range)) TickExchange(playerEyePos, range, hasLos);
                else ConsiderCounterMove(playerEyePos, hasLos);
            }
            Vector3 targetWorldPos = ResolveAimTarget(playerChestPos, hasLos);
            Vector3 lookTarget = _targetingPlayer || _isBreachBurstActive || !hasLos ? targetWorldPos : playerEyePos;

            RotateToward(lookTarget, Mathf.Lerp(8.5f, 13.5f, DuelSkill));

            if (enemyAnimator != null)
            {
                enemyAnimator.SetCrouch(false);
                enemyAnimator.SetSprinting(false);
                enemyAnimator.SetAiming(true, targetWorldPos);
            }

            // Wait briefly if sidestepping out of standing cover to reach the peek corner.
            bool stillSteppingOut = !InDuelMove && !_isBreachBurstActive && _agent != null && _agent.enabled && _agent.isOnNavMesh &&
                                    !_agent.isStopped && !HasArrivedAtDestination(0.32f) &&
                                    Time.time - _stateEnterTime < 0.85f;
            if (stillSteppingOut)
            {
                return;
            }

            if (InDuelMove && !hasLos) return;
            StopAgentMovement();

            if (!_isBreachBurstActive)
            {
                bool isSuppressor = Role == EnemyRole.HeavyGunner || profile.WeaponId == WeaponId.MG55
                    || PressesTarget || Paired;
                if (!hasLos)
                {
                    // Hold the remembered opening without spending ammo into a wall.
                    if (ExpectingReturn(Time.time)) return;
                    if (_lostLosInPeekTime < 0f)
                    {
                        _lostLosInPeekTime = Time.time;
                    }
                    else if (Time.time - _lostLosInPeekTime > (isSuppressor ? 1.15f : 0.42f))
                    {
                        FinishPeekAndReturnToCover();
                        return;
                    }
                    if (IsMarksman || (_targetingPlayer && !_hadVisual) ||
                        (isSuppressor && Time.time - _lastSawTargetTime > 1.15f))
                    {
                        FinishPeekAndReturnToCover();
                        return;
                    }
                    // Suppression stays at the last visible corner, even if the player moves behind it.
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
                targetWorldPos = ResolveAimTarget(playerChestPos, true);
            }

            // Movement is a committed choice, never a periodic side flip tied to a shot.
            float distNow = range;

            // Phase 1: Difficulty + weapon-scaled reaction & telegraph window (SR7 sniper holds a clearer glint!)
            if (!_telegraphCompleted)
            {
                float telegraphDuration = Mathf.Max(0.10f, diff.ReactionSeconds * profile.TelegraphMultiplier * (_isBreachBurstActive ? 0.65f : 1.0f));
                if (_targetingPlayer && hasLos && !_isBreachBurstActive)
                    telegraphDuration *= 1f - .31f * Readiness - (HoldingStill ? .13f * DuelSkill : 0f);
                if (_harbor && _targetingPlayer && !_isBreachBurstActive && _stateEnterTime <= _readUntil)
                    telegraphDuration = Mathf.Max(.1f, telegraphDuration + _readDelay);
                if (IsMarksman)
                    telegraphDuration = Mathf.Max(telegraphDuration, distNow > 10f ? 0.62f : 0.36f);
                _telegraphElapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(_telegraphElapsed / telegraphDuration);

                if (enemyAnimator != null)
                {
                    enemyAnimator.SetTelegraph(progress, targetWorldPos, archetype.VisorAccentColor,
                        IsMarksman && hasLos && _targetingPlayer);
                }

                if (_telegraphElapsed >= telegraphDuration)
                {
                    _telegraphCompleted = true;
                    _nextBurstShotTime = Mathf.Max(_nextBurstShotTime, Time.time);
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
                if (MustSettle || (_targetingPlayer && !_isBreachBurstActive && hasLos && !_canFollowThrough))
                    return;
                if (Time.time >= _nextBurstShotTime)
                {
                    if (_targetingPlayer && _coordinator != null && !_coordinator.RequestFireToken(this, true))
                    {
                        if (!CarryingMove) FinishPeekAndReturnToCover();
                        return;
                    }
                    if (!FireSingleShot(targetWorldPos, _isBreachBurstActive)) return;
                    _shotsRemainingInBurst--;
                    _ammoInMag--;
                    _nextBurstShotTime = Time.time + Mathf.Max(0.055f, profile.FireIntervalSeconds);
                }
                return;
            }

            if (hasLos && (!InDuelMove || Chaining) && TryFollowUp(profile, distNow)) return;
            if (InDuelMove || (Copying && hasLos && _ammoInMag > 0)) return;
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
            if (HoldingStill && !UnderPressure && !_isReloading && _burstShotIndex > 0 && !IsMarksman)
            {
                _nextBurstAllowedTime = Time.time + Mathf.Lerp(.73f, .32f, DuelSkill);
                if (_currentCover && !NearCover)
                {
                    _coordinator?.ReleaseCoverPoint(this);
                    _currentCover = null;
                }
                EnterState(EnemyState.InCover);
                _nextDecisionTime = _nextBurstAllowedTime;
                return;
            }
            if (AfterBurst()) return;

            if ((Role == EnemyRole.Rusher || DuelSkill >= .6f) && _coordinator != null && _coordinator.IsFlanker(this))
            {
                EnterState(EnemyState.Flank);
                return;
            }

            if (_currentCover != null)
            {
                float distToCover = Vector3.Distance(transform.position, _currentCover.CoverPosition);
                if (distToCover > 0.45f)
                {
                    _returningToExistingCover = true;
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
                _currentCover = _coordinator.RequestCoverPoint(
                    this,
                    targetEye,
                    preferFlank: true,
                    excludedCover: GetActiveBlacklistedCover());
                if (_isKillhouseClearDefender && _currentCover != null &&
                    Vector3.Distance(_currentCover.CoverPosition, _defenderHoldAnchor) > _defenderLeashRadius)
                {
                    _coordinator.ReleaseCoverPoint(this);
                    _currentCover = null;
                }
            }

            Vector3 targetPos;
            if (_currentCover != null && (_currentCover.IsFlankNode || Role != EnemyRole.Rusher))
            {
                targetPos = _currentCover.GetNavMeshCoverPosition();
            }
            else if (_isKillhouseClearDefender)
            {
                targetPos = ComputeDefenderHoldPosition(targetEye);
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

        private bool FireSingleShot(Vector3 targetChestPos, bool isBreachBurst = false)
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

            // Muzzle-height safety & barrier check: never detonate a red barrel/propane right in our own face,
            // and never dump an entire magazine into a waist-high concrete wall directly in front of the muzzle.
            if (!isBreachBurst)
            {
                float safetyDist = Mathf.Min(targetDist - 0.35f, 5.6f);
                if (safetyDist > 0.45f
                    && Physics.Raycast(muzzlePos, baseDir, out RaycastHit muzzleBlock, safetyDist, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    bool isHazardAhead = muzzleBlock.collider.GetComponent<TacOps.Combat.TacOpsExplosiveBarrel>() != null
                        || muzzleBlock.collider.GetComponentInParent<TacOps.Combat.TacOpsExplosiveBarrel>() != null
                        || muzzleBlock.collider.GetComponent<TacOpsPropaneTank>() != null
                        || muzzleBlock.collider.GetComponentInParent<TacOpsPropaneTank>() != null;
                    bool isCloseSolidWall = muzzleBlock.distance < 1.25f && muzzleBlock.collider.gameObject.layer != TacOpsLayers.Destructible;
                    if (isHazardAhead || isCloseSolidWall)
                    {
                        if (CarryingMove) return false;
                    _shotsRemainingInBurst = 0;
                        _nextBurstAllowedTime = Time.time + 0.45f;
                        EnterState(EnemyState.AdvanceCover);
                        return false;
                    }
                }
            }

            // Difficulty + weapon-profile aim spread with distance normalization (fair CQB, credible mid-range)
            if (!isBreachBurst) AnnounceBurst();
            float spreadDeg = diff.AimSpreadDegrees * profile.SpreadMultiplier;
            if (!isBreachBurst)
            {
                if (HoldingStill) spreadDeg *= Mathf.Lerp(.94f, .70f, DuelSkill);
                spreadDeg *= 1f - .14f * Readiness;
                if (InDuelMove) spreadDeg *= _duelMove == DuelMove.Jump ? 1.65f : _duelMove == DuelMove.Cut ? 1.16f : 1.28f;
            }
            if (isBreachBurst)
            {
                spreadDeg *= 0.42f;
            }
            else
            {
                // Distance normalization: slightly wider below 6m (prevents instant RNG CQB melt) and
                // slightly steadier at 16-30m (prevents endless mid-range whiffing)
                float distNorm = targetDist < 6.0f
                    ? Mathf.Lerp(1.22f, 1.0f, targetDist / 6.0f)
                    : Mathf.Lerp(1.0f, 0.78f, Mathf.InverseLerp(12f, 30f, targetDist));
                spreadDeg *= distNorm;

                // First-shot humanization (shot 0 slightly wider so bots never frame-1 laser-snap on corner exit),
                // then gentle convergence on rounds 2-4 before blooming on sustained spray
                float burstFactor = _burstShotIndex == 0
                    ? 1.22f
                    : (_burstShotIndex <= 3
                        ? Mathf.Lerp(1.02f, 0.88f, (_burstShotIndex - 1) / 2f)
                        : Mathf.Lerp(0.88f, 1.20f, Mathf.Clamp01((_burstShotIndex - 3) / 5f)));
                spreadDeg *= burstFactor;

            }
            _burstShotIndex++;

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
                            // Killhouse Tactical Clear defenders never friendly-fire one another
                            if (otherBot == _partner || (LanRoom.Teams && otherBot.LanId < 0)) break;
                            if (_isKillhouseClearDefender)
                            {
                                continue;
                            }

                            // True FFA Bot-vs-Bot combat!
                            if (otherBot.IsAlive)
                            {
                                float botVsBotDamage = profile.DamagePerPellet * distanceDamageScale * (otherBot.LanId >= 0 ? 1f : profile.BotVsBotDamageScale);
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

                            float firstShotHsMult = _burstShotIndex <= 1 ? 0.55f : 1.0f;
                            float hsChance = (pelletCount > 1 ? diff.HeadshotChanceVsPlayer * 0.32f : diff.HeadshotChanceVsPlayer) * firstShotHsMult;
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

                        SurfaceType surface = TacOps.Core.EncoreGround.TryRead(in hit, out var terrain) ? terrain : InferWorldSurface(hit.collider);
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
                audioMgr.PlayWeaponFireByCode(code, muzzlePos, false, 0.92f, botWeapon);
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
            if (LanRoom.Playing) LanRoom.Current.BotShot(this, muzzlePos, targetChestPos);

            if (enemyAnimator != null)
            {
                enemyAnimator.TriggerShotRecoil(profile.RecoilAnimStrength);
            }
            return true;
        }

        private void HandleDeath(in DamageInfo fatalInfo, Transform struckBone, bool isHeadshot, int baseScore, int hsBonus)
        {
            Vector3 inheritedVelocity = DeathVelocity();
            EndDuelMove();
            ResetExchange(true);
            _state = EnemyState.Dead;
            _currentHealth = 0f;
            _invulnRemaining = 0f;
            _hitFlashRemaining = 0f;
            _pendingGrenadeThrow = false;
            enemyAnimator?.SetGrenadeWindup(false);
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
                    fatalInfo.WeaponId, weaponAlreadyDropped: true);
            }
            else
            {
                if (_agent != null && _agent.enabled) _agent.enabled = false;
                Destroy(gameObject, 3f);
            }

            DefeatedBy = fatalInfo.IsPlayerSource ? 0 : -1;
            if (LanRoom.Playing && fatalInfo.Attacker &&
                fatalInfo.Attacker.TryGetComponent<TacOpsEnemyAI>(out var attacker) &&
                attacker.LanId >= 0 && attacker.LanId < LanRoom.Humans)
                DefeatedBy = attacker.LanId;
            FatalSource = DefeatedBy >= 0 ? fatalInfo.SourcePosition : Vector3.zero;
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
            if (LanRoom.Playing)
            {
                LanRoom.Current.BotKilled(this, fatalInfo);
                _onKilledCallback?.Invoke(this, entry);
                return;
            }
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

            // Dropped pickup laser state matches whether this enemy actually had a rail laser equipped.
            bool hasLaser = _hasWeaponLaser;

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

            float sideSign = Vector3.Dot(anchorPos - transform.position, transform.right) >= 0f ? 1f : -1f;
            Vector3 sideDir = transform.right * sideSign;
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

            bool armHit = fatalInfo.HitZone == HitZone.Limb && fatalInfo.Point.y > transform.position.y + .91f;
            float release = fatalInfo.IsExplosive ? 2.65f : armHit ? 1.35f : .66f;
            Vector3 tossVel = inheritedVelocity * .82f + sideDir * .58f + hitFlat * release
                + Vector3.up * (fatalInfo.IsExplosive ? 1.7f : -.32f);
            Vector3 spinVel = transform.right * (armHit ? 4.5f : 2.1f) + Vector3.up * (sideSign * 1.6f)
                + transform.forward * (sideSign * UnityEngine.Random.Range(2.4f, 4.8f));
            Vector3 barrel = enemyAnimator && enemyAnimator.MuzzleTransform
                ? enemyAnimator.MuzzleTransform.position - anchorPos : transform.forward;
            Quaternion spawnRot = Quaternion.LookRotation(barrel.sqrMagnitude > .01f ? barrel : transform.forward, Vector3.up)
                * Quaternion.Euler(0f, 0f, sideSign * 12f);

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
                enemyAnimator?.NotifyTeleported();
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

            // Enforce SightFovDegrees cone when target hasn't been seen recently, didn't just damage us,
            // wasn't heard via gunshot/near-miss, and isn't right on top of us (< 5.5m proximity) so genuine flanks work!
            if (dist > 5.5f && (Time.time - _lastSawTargetTime > 2.2f) && (Time.time - _lastDamagedTime > 3.0f) && Time.time > _alertedByAudioUntil)
            {
                Vector3 flatDir = new Vector3(toTarget.x, 0f, toTarget.z);
                if (flatDir.sqrMagnitude > 0.01f)
                {
                    float halfFov = Mathf.Clamp(archetype != null ? archetype.SightFovDegrees * 0.5f : 65f, 45f, 88f);
                    float angle = Vector3.Angle(transform.forward, flatDir.normalized);
                    if (angle > halfFov)
                    {
                        return false;
                    }
                }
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
                return _playerTransform.position + (_playerMotor ? _playerMotor.PeekOffset : Vector3.zero) + Vector3.up * Mathf.Max(0.75f, _playerCharacterController.height * 0.85f);
            }
            return _playerTransform.position + Vector3.up * 1.55f;
        }

        private Vector3 GetPlayerChestPosition()
        {
            if (_playerTransform == null) return transform.position + transform.forward * 10f + Vector3.up * 1.25f;
            if (_playerCharacterController != null)
            {
                return _playerTransform.position + (_playerMotor ? _playerMotor.PeekOffset * .52f : Vector3.zero) + Vector3.up * Mathf.Max(0.55f, _playerCharacterController.height * 0.65f);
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
            if (_targetingPlayer && !hasLos)
            {
                _targetCampDuration = 0f;
                return;
            }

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
            if (Paired && (landPos - _partner.transform.position).sqrMagnitude < 81f) return false;
            if (_targetingPlayer && (Hunting || IsRival) &&
                (now > _contactUntil || (landPos - _contact).sqrMagnitude > 9f)) return false;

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

            // Trace 6-segment parabolic trajectory to ensure NO wall, doorway lintel, or low ceiling bounces the frag back!
            if (!IsParabolicThrowArcClear(throwOrigin, launchVel, flightTime, grav))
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
                enemyAnimator.SetGrenadeWindup(true);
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
                enemyAnimator.SetGrenadeWindup(false);
                enemyAnimator.SetTelegraph(0f, targetEyePos, archetype.VisorAccentColor);
            }

            // Re-verify safe self-distance AND clear immediate launch arc before releasing the live frag
            Vector3 toFlatCheck = _pendingGrenadeLandPos - transform.position;
            toFlatCheck.y = 0f;
            Vector3 fwdCheck = toFlatCheck.sqrMagnitude > 0.01f ? toFlatCheck.normalized : transform.forward;
            Vector3 spawnPosCheck = transform.position + Vector3.up * 1.56f + fwdCheck * 0.45f;
            float launchLen = _pendingGrenadeLaunchVel.magnitude;
            bool clearLane = launchLen > 0.5f
                && !Physics.SphereCast(spawnPosCheck, 0.16f, _pendingGrenadeLaunchVel / launchLen, out _, 3.2f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore);

            if (clearLane && Vector3.Distance(transform.position, _pendingGrenadeLandPos) >= 7.2f)
            {
                Vector3 spawnPos = spawnPosCheck;
                Vector3 fwd = fwdCheck;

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
            if (_targetingPlayer && (Hunting || IsRival) &&
                (Time.time > _contactUntil || (targetChestPos - _contact).sqrMagnitude > 7f)) return false;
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
        /// Tracks displacement during locomotion AND cover/peek stalls (InCover / PeekFire).
        /// Escapes snagged cable spools, sandbags, or dead-end cover angles cleanly after 2.0s stall
        /// by blacklisting the snagged cover point briefly, nudging clear, and repathing.
        /// </summary>
        private void UpdateStuckAgentRecovery(float dt)
        {
            if (_knockbackRemaining > 0.01f || _pendingGrenadeThrow || _agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                _stuckSamplePos = transform.position;
                _stuckSampleTimer = 0f;
                _coverStallTimer = 0f;
                return;
            }

            // 1. Cover / Peek stall recovery (InCover and PeekFire states — cures cable-spool/sandbag loops after 2.0s!)
            if (_state == EnemyState.InCover || _state == EnemyState.PeekFire)
            {
                bool activelyReloading = _isReloading;
                bool firedRecently = (Time.time - _lastShotTime) <= 1.85f;
                bool defenderWaitingQuietly = _isKillhouseClearDefender && Time.time > _alertedByAudioUntil && (Time.time - _lastSawTargetTime) > 3.0f;

                if (activelyReloading || firedRecently || defenderWaitingQuietly)
                {
                    _coverStallTimer = 0f;
                    _stuckSamplePos = transform.position;
                    _stuckSampleTimer = 0f;
                    return;
                }

                Vector3 coverDelta = transform.position - _stuckSamplePos;
                coverDelta.y = 0f;
                if (coverDelta.sqrMagnitude >= 0.45f * 0.45f)
                {
                    _stuckSamplePos = transform.position;
                    _coverStallTimer = 0f;
                    return;
                }

                _coverStallTimer += dt;
                if (_coverStallTimer < 2.0f)
                {
                    return;
                }

                _coverStallTimer = 0f;
                _stuckSamplePos = transform.position;
                EscapeSnaggedCoverOrProp();
                return;
            }

            bool shouldBeMoving = (_state == EnemyState.AdvanceCover || _state == EnemyState.Flank || _state == EnemyState.EvadeGrenade)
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

            EscapeSnaggedCoverOrProp();
        }

        private void EscapeSnaggedCoverOrProp()
        {
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, fwd) * _stuckRecoverySign;
            _stuckRecoverySign = -_stuckRecoverySign;

            // Blacklist current cover briefly so we don't immediately re-pick the same snagged spool/sandbag
            if (_currentCover != null)
            {
                _blacklistedCover = _currentCover;
                _blacklistedCoverUntil = Time.time + 5.5f;
                if (_coordinator != null)
                {
                    _coordinator.ReleaseCoverPoint(this);
                }
                _currentCover = null;
            }

            // Apply a small collision-checked lateral/rear nudge to clear snag edges
            Vector3 probeEye = transform.position + Vector3.up * 0.9f;
            Vector3 nudgeDir = side;
            if (Physics.Raycast(probeEye, nudgeDir, 0.9f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                nudgeDir = -side;
            }
            if (Physics.Raycast(probeEye, nudgeDir, 0.7f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                nudgeDir = -fwd;
            }
            if (!Physics.Raycast(probeEye, nudgeDir, 0.65f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                _agent.Move(nudgeDir * 0.52f);
                enemyAnimator?.NotifyTeleported();
            }

            Vector3[] escapeProbes =
            {
                transform.position + side * 1.85f - fwd * 0.45f,
                transform.position - side * 1.85f - fwd * 0.45f,
                transform.position - fwd * 1.75f
            };

            Vector3 sampledPos = transform.position;
            bool foundSample = false;
            for (int i = 0; i < escapeProbes.Length; i++)
            {
                if (NavMesh.SamplePosition(escapeProbes[i], out NavMeshHit navHit, 2.0f, NavMesh.AllAreas))
                {
                    if ((navHit.position - transform.position).sqrMagnitude >= 0.40f * 0.40f)
                    {
                        sampledPos = navHit.position;
                        foundSample = true;
                        break;
                    }
                }
            }

            if (_state == EnemyState.InCover || _state == EnemyState.PeekFire)
            {
                _consecutiveStuckCount = 0;
                _agent.ResetPath();
                if (_state == EnemyState.PeekFire)
                {
                    _isBreachBurstActive = false;
                    _activePeekLeanTarget = 0f;
                    _coordinator?.ReleaseFireToken(this);
                }
                _state = EnemyState.AdvanceCover;
                _stateEnterTime = Time.time;
                _agent.updateRotation = true;
                Vector3 escapeDest = foundSample
                    ? sampledPos
                    : (_isKillhouseClearDefender ? ComputeDefenderHoldPosition(GetActiveTargetEyePosition()) : ComputeTacticalApproachPosition(GetActiveTargetEyePosition(), preferFlank: true));
                SetAgentDestination(escapeDest, archetype.WalkSpeed, isSprinting: false);
                _nextCoverEvalTime = Time.time + 1.15f;
                return;
            }

            if (_consecutiveStuckCount >= 2)
            {
                _consecutiveStuckCount = 0;
                _agent.ResetPath();
                if (_state == EnemyState.EvadeGrenade)
                {
                    MoveAwayFromHazard();
                }
                else
                {
                    Vector3 targetEye = GetActiveTargetEyePosition();
                    Vector3 altPos = foundSample
                        ? sampledPos
                        : (_isKillhouseClearDefender ? ComputeDefenderHoldPosition(targetEye) : ComputeTacticalApproachPosition(targetEye, preferFlank: true));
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

        private TacOpsCoverPoint GetActiveBlacklistedCover()
        {
            return Time.time < _blacklistedCoverUntil ? _blacklistedCover : null;
        }

        private Vector3 ComputeDefenderHoldPosition(Vector3 threatWorldPos)
        {
            Vector3 toThreat = threatWorldPos - _defenderHoldAnchor;
            toThreat.y = 0f;
            Vector3 lateral = toThreat.sqrMagnitude > 0.25f
                ? Vector3.Cross(Vector3.up, toThreat.normalized) * _stuckRecoverySign
                : transform.right * _stuckRecoverySign;

            Vector3 desired = _defenderHoldAnchor + lateral * UnityEngine.Random.Range(1.2f, Mathf.Min(3.4f, _defenderLeashRadius * 0.45f));
            if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
            {
                return hit.position;
            }
            if (NavMesh.SamplePosition(_defenderHoldAnchor, out NavMeshHit anchorHit, 3.0f, NavMesh.AllAreas))
            {
                return anchorHit.position;
            }
            return transform.position;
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
                if (_harbor && !_seesPlayer) return HarborRecall() + Vector3.up * .34f;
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
                if (_harbor && !_seesPlayer) return HarborRecall();
                return GetPlayerChestPosition();
            }

            if (_targetBot != null && _targetBot.IsAlive)
            {
                return _targetBot.GetOwnEyePosition() - Vector3.up * .37f;
            }

            return transform.position + transform.forward * 10f + Vector3.up * 1.24f;
        }

        private void SelectBestFfaTarget()
        {
            // Killhouse Tactical Clear defenders engage strictly the Player
            if (_isKillhouseClearDefender)
            {
                _targetingPlayer = true;
                _targetBot = null;
                return;
            }

            Vector3 myPos = transform.position;
            bool bestIsPlayer = false;
            TacOpsEnemyAI bestBot = null;
            float bestScore = float.NegativeInfinity;
            float now = Time.time;
            bool hasDuelCommit = now <= _duelCommitUntil;

            // 1. Evaluate Player candidate
            if (_playerTransform != null && _playerTransform.gameObject.activeInHierarchy && (_playerMotor == null || _playerMotor.IsAlive))
            {
                if (_playerHealth == null)
                {
                    _playerHealth = _playerTransform.GetComponent<TacOpsPlayerHealth>() ?? TacOpsPlayerHealth.Instance;
                }

                Vector3 pEye = GetPlayerEyePosition();
                bool los = HasLineOfSightTo(pEye);
                bool invuln = _playerHealth != null && _playerHealth.IsInvulnerable;
                float dist = _harbor && (!los || invuln)
                    ? ((_holdingCorner || now < _contactUntil) ? Vector3.Distance(myPos, HarborRecall()) : 65f)
                    : Vector3.Distance(myPos, _playerTransform.position);

                float score = 100f - dist * 1.45f;
                if (los) score += 70f;
                if (invuln) score -= 165f;
                if (_targetingPlayer) score += 16f;
                if (hasDuelCommit && _duelCommitIsPlayer && !invuln && dist <= 14.0f)
                {
                    // 2.8s close-range duel commitment hysteresis (+55 priority within 14m) stops mid-duel abandonment!
                    score += 55f;
                }
                if (_lastAttackerObject == _playerTransform.gameObject && now - _lastTookDamageTime <= 3.5f)
                {
                    score += 34f;
                }
                if (now <= _alertedByAudioUntil && _heardThreatIsPlayer && !invuln && dist <= 24f)
                {
                    score += 24f;
                }

                if (_holdingCorner && !invuln && now < _holdUntil) score += 44f;
                if (!invuln && los && ((IsRival && _memory.Opponent == 0) || Hunting)) score += Hunting ? 62f : 27f;
                if (los && Paired && _partner._targetingPlayer && _partner._seenPlayerUntil >= now) score += 32f;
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
                bool teams = LanRoom.Teams;
                bool rival = IsRival;
                bool paired = Paired;
                bool recentAttacker = now - _lastTookDamageTime <= 3.5f;
                for (int i = 0; i < units.Count; i++)
                {
                    TacOpsEnemyAI candidate = units[i];
                    if (candidate == null || candidate == this || candidate == _partner || (teams && candidate.LanId < 0) || !candidate.IsAlive)
                    {
                        continue;
                    }

                    float dist = Vector3.Distance(myPos, candidate.transform.position);
                    bool invuln = candidate.IsInvulnerable;
                    bool revenge = !invuln && rival && candidate.LanId == _memory.Opponent;
                    bool current = !_targetingPlayer && _targetBot == candidate;
                    bool committed = hasDuelCommit && !_duelCommitIsPlayer && _duelCommitBot == candidate
                        && !invuln && dist <= 14f;
                    bool attacker = recentAttacker && _lastAttackerObject == candidate.gameObject;
                    bool assisting = paired && _partner._targetBot == candidate;

                    // Visibility only adds bonuses. Skip the bone lookup, smoke test and ray
                    // when even a visible candidate cannot win. Keep the original addition
                    // order for exact float ties, and never reuse sight between frames.
                    float Score(bool visible)
                    {
                        float value = 100f - dist * 1.45f;
                        if (visible) value += 70f;
                        if (invuln) value -= 165f;
                        if (visible && revenge) value += 27f;
                        if (current) value += 16f;
                        if (committed) value += 55f;
                        if (attacker) value += 34f;
                        if (visible && assisting) value += 32f;
                        return value;
                    }

                    float score = Score(true);
                    if (score <= bestScore) continue;
                    if (!HasLineOfSightTo(candidate.GetOwnEyePosition())) score = Score(false);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestIsPlayer = false;
                        bestBot = candidate;
                    }
                }
            }

            if (_targetingPlayer != bestIsPlayer || _targetBot != bestBot)
            {
                // No transferring a charged shot or a remembered corner onto an unrelated target.
                EndDuelMove();
                ResetExchange(true);
                ResetObservation();
                ClearSightHistory();
                _followups = 0;
                _activePeekLeanTarget = _targetCampDuration = 0f;
                if (_harbor)
                {
                    LeaveCorner();
                    _seesPlayer = _wasExposed = false;
                    _readUntil = -1f;
                }
                _lastSawTargetTime = -99f;
                _telegraphElapsed = 0f;
                _telegraphCompleted = false;
            }
            _targetingPlayer = bestIsPlayer;
            _targetBot = bestBot;
        }

        private bool RecentContact => Time.time - _lastSawTargetTime < 3.6f || Time.time < _alertedByAudioUntil;

        private Vector3 PeekThreat(Vector3 observedEye)
        {
            if (!_targetingPlayer || _sampleCount > 0 || _harbor) return observedEye;
            return _lastKnownTargetPos + Vector3.up * .34f;
        }

        private bool TryFollowUp(BotWeaponCombatProfile profile, float distance)
        {
            bool press = DuelSkill > .55f && !BracedRole && UsesCloseFootwork(distance) &&
                (FightingHuman || Chaining);
            int limit = press && Chaining && DuelSkill > .9f ? 3 : DuelSkill >= .6f ? 2 : 1;
            if ((!HoldingStill && !press) || (_targetingPlayer && !_canFollowThrough) ||
                _isBreachBurstActive || _ammoInMag <= 0 || _isReloading || _burstShotIndex == 0 ||
                distance > profile.MaxAttackRange || _followups >= limit ||
                (!press && UnderPressure && _followups > 0) || Time.time < _microStaggerEndTime) return false;
            // A short regroup between strings, respecting the weapon cycle (including bolt actions).
            _followups++;
            _burstShotIndex = 0;
            _shotsRemainingInBurst = Mathf.Min(_ammoInMag,
                Mathf.Clamp(2 + (int)TacOpsMatchSettings.Difficulty, profile.BurstMinShots, profile.BurstMaxShots));
            _nextBurstShotTime = Mathf.Max(_nextBurstShotTime, Time.time +
                UnityEngine.Random.Range(.41f, .58f) * Mathf.Lerp(1f, .31f, DuelSkill));
            MatchBurst(profile, true);
            if (IsMarksman)
            {
                _telegraphCompleted = false;
                _telegraphElapsed = 0f;
            }
            return true;
        }

        private static DifficultyTuning GetDifficultyTuning()
        {
            return TacOpsMatchSettings.Difficulty switch
            {
                BotDifficulty.Recruit => new DifficultyTuning(.62f, 4.4f, 1.18f, .50f, .04f),
                BotDifficulty.Elite => new DifficultyTuning(.30f, 2.18f, .80f, 1.45f, .14f),
                BotDifficulty.Master => new DifficultyTuning(.226f, 1.72f, .69f, 1.90f, .19f),
                _ => new DifficultyTuning(.43f, 3.05f, .96f, .95f, .09f)
            };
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
                    if (enemyAnimator != null && enemyAnimator.IsTelegraphVfxRenderer(r))
                    {
                        continue;
                    }
                    string rName = r.gameObject.name;
                    if (rName == "VisorGlintQuad" || rName.StartsWith("EnemyLaser", StringComparison.Ordinal))
                    {
                        continue;
                    }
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
                    _maxBodyArmor = 75f;
                    _maxHelmetArmor = 50f;
                    break;
                case EnemyRole.HeavyGunner:
                    _maxBodyArmor = 65f;
                    _maxHelmetArmor = 45f;
                    break;
                case EnemyRole.Rifleman:
                    // Light tactical plate carrier (shatters after ~2 rifle torso shots; head stays crisp unarmored)
                    _maxBodyArmor = 40f;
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

        private static bool IsParabolicThrowArcClear(Vector3 origin, Vector3 velocity, float flightTime, float gravity)
        {
            const int segments = 6;
            Vector3 prev = origin;
            for (int i = 1; i <= segments; i++)
            {
                // Check up to 88% of arc so landing near the floor target doesn't false-block the throw
                float t = (flightTime * 0.88f) * (i / (float)segments);
                Vector3 next = origin + velocity * t + Vector3.down * (0.5f * gravity * t * t);
                Vector3 seg = next - prev;
                float segLen = seg.magnitude;
                if (segLen > 0.05f
                    && Physics.SphereCast(prev, 0.16f, seg / segLen, out _, segLen, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    return false;
                }
                prev = next;
            }
            return true;
        }

        private static Vector3 ApplyAngularSpread(Vector3 direction, float maxSpreadDegrees)
        {
            if (maxSpreadDegrees <= 0.01f) return direction;
            // Center-weighted polar Gaussian approximation (smooth radial falloff instead of uniform square scatter)
            float radialNorm = (UnityEngine.Random.value + UnityEngine.Random.value) * 0.5f;
            float angleRad = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float spread = radialNorm * maxSpreadDegrees;
            float yaw = Mathf.Cos(angleRad) * spread;
            float pitch = Mathf.Sin(angleRad) * spread;
            Vector3 right = Vector3.Cross(Vector3.up, direction);
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            return (Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, right.normalized)) * direction;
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

            return info.WeaponId switch
            {
                WeaponId.FragM67 => "FRAG",
                WeaponId.Melee => "MELEE",
                WeaponId.None => "FIREARM",
                _ => TacOpsWeaponPresets.GetShortTag(info.WeaponId)
            };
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

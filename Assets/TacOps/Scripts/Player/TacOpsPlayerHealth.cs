using UnityEngine;
using TacOps.AI;
using TacOps.Contracts;
using TacOps.UI;

namespace TacOps.Player
{
    /// <summary>
    /// Manages player tactical protection layers and rich lethal-hit killer attribution:
    /// - Independent Body Armor (0..100): absorbs 75% of non-headshot damage first.
    /// - Independent Helmet Armor (0..60): absorbs 85% of headshot damage first with metallic dink audio.
    /// - Spawn Invulnerability timer: blocks 100% of incoming damage while active.
    /// - Captures authentic killer callsign, world position, live killer transform, lethal hit direction,
    ///   and headshot flag for physical death-fall camera and cinematic death UI.
    /// Publishes ArmorSnapshot updates via TacOpsEvents.OnArmorChanged.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsPlayerHealth : MonoBehaviour
    {
        public const float DefaultMaxBodyArmor = 100f;
        public const float DefaultMaxHelmetArmor = 60f;
        public const float LightBodyArmorTarget = 50f;
        public const float HeavyBodyArmorTarget = 100f;
        public const float HelmetArmorTarget = 60f;
        public const float BodyArmorAbsorptionRatio = 0.75f;
        public const float HelmetArmorAbsorptionRatio = 0.85f;

        public static TacOpsPlayerHealth Instance { get; private set; }

        [Header("Armor Capacities")]
        [Min(1f)] [SerializeField] private float maxBodyArmor = DefaultMaxBodyArmor;
        [Min(1f)] [SerializeField] private float maxHelmetArmor = DefaultMaxHelmetArmor;

        private float _bodyArmor;
        private float _helmetArmor;
        private float _invulnRemaining;
        private float _nextInvulnBroadcastTime;

        // Rich lethal-hit attribution state
        private bool _isDead;
        private PlayerDeathEvent _lastIncomingHitEvent;
        private Transform _lastIncomingAttackerTransform;
        private float _lastIncomingHitUnscaledTime = -10f;
        private PlayerDeathEvent _lastDeathEvent;
        private Transform _lastKillerTransform;

        public float BodyArmor => _bodyArmor;
        public float MaxBodyArmor => maxBodyArmor;
        public float HelmetArmor => _helmetArmor;
        public float MaxHelmetArmor => maxHelmetArmor;
        public float InvulnRemaining => _invulnRemaining;
        public bool IsInvulnerable => _invulnRemaining > 0.001f;
        public bool IsDead => _isDead;
        public PlayerDeathEvent LastDeathEvent => _lastDeathEvent;
        public Transform LastKillerTransform => _lastKillerTransform;

        public ArmorSnapshot CurrentSnapshot => new ArmorSnapshot
        {
            BodyArmor = _bodyArmor,
            MaxBodyArmor = maxBodyArmor,
            HelmetArmor = _helmetArmor,
            MaxHelmetArmor = maxHelmetArmor,
            InvulnRemaining = _invulnRemaining
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnEnable()
        {
            Instance = this;
            PublishSnapshot();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (_invulnRemaining <= 0f)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _invulnRemaining = Mathf.Max(0f, _invulnRemaining - dt);
            if (_invulnRemaining <= 0.001f)
            {
                _invulnRemaining = 0f;
                PublishSnapshot();
            }
            else if (Time.time >= _nextInvulnBroadcastTime)
            {
                _nextInvulnBroadcastTime = Time.time + 0.08f;
                PublishSnapshot();
            }
        }

        /// <summary>
        /// Resets armor to zero and grants initial spawn invulnerability at fresh match start.
        /// </summary>
        public void ResetForMatch()
        {
            _isDead = false;
            _lastIncomingHitEvent = default;
            _lastIncomingAttackerTransform = null;
            _lastIncomingHitUnscaledTime = -10f;
            _lastDeathEvent = default;
            _lastKillerTransform = null;
            _bodyArmor = 0f;
            _helmetArmor = 0f;
            GrantSpawnInvulnerability(TacOpsMatchSettings.PlayerSpawnInvulnSeconds);
        }

        /// <summary>
        /// Called on FFA respawn: preserves surviving armor durability as an economy sink
        /// and grants fresh spawn invulnerability protection.
        /// </summary>
        public void OnPlayerRespawned()
        {
            _isDead = false;
            _lastIncomingHitEvent = default;
            _lastIncomingAttackerTransform = null;
            _lastIncomingHitUnscaledTime = -10f;
            _lastDeathEvent = default;
            _lastKillerTransform = null;
            GrantSpawnInvulnerability(TacOpsMatchSettings.PlayerSpawnInvulnSeconds);
        }

        /// <summary>
        /// Marks the player as dead and locks in the resolved lethal PlayerDeathEvent for UI and camera consumers.
        /// </summary>
        public void MarkPlayerDead(in PlayerDeathEvent deathEvent, Transform killerTransform = null)
        {
            _isDead = true;
            _lastDeathEvent = deathEvent;
            _lastKillerTransform = killerTransform;
        }

        /// <summary>
        /// Attempts to retrieve the rich killer attribution captured from the most recent unblocked damage hit.
        /// </summary>
        public bool TryGetLatestIncomingHitContext(out PlayerDeathEvent deathEvent, out Transform killerTransform)
        {
            if ((Time.unscaledTime - _lastIncomingHitUnscaledTime) <= 0.75f && !string.IsNullOrEmpty(_lastIncomingHitEvent.KillerName))
            {
                deathEvent = _lastIncomingHitEvent;
                killerTransform = _lastIncomingAttackerTransform;
                return true;
            }

            deathEvent = default;
            killerTransform = null;
            return false;
        }

        public void GrantSpawnInvulnerability(float durationSeconds)
        {
            _invulnRemaining = Mathf.Max(0f, durationSeconds);
            _nextInvulnBroadcastTime = Time.time;
            PublishSnapshot();
        }

        public bool CanGrantBodyArmor(float targetAmount)
        {
            float clampedTarget = Mathf.Clamp(targetAmount, 0f, maxBodyArmor);
            return _bodyArmor < clampedTarget - 0.5f;
        }

        public bool TryGrantBodyArmor(float targetAmount)
        {
            float clampedTarget = Mathf.Clamp(targetAmount, 0f, maxBodyArmor);
            if (_bodyArmor >= clampedTarget - 0.5f)
            {
                return false;
            }

            _bodyArmor = clampedTarget;
            PublishSnapshot();
            return true;
        }

        /// <summary>
        /// Incrementally adds body armor clamped to maxCap (default 100).
        /// Returns false when armor is already at or above the effective cap.
        /// </summary>
        public bool AddArmor(float amount, float maxCap = DefaultMaxBodyArmor)
        {
            if (amount <= 0.001f)
            {
                return false;
            }

            float effectiveCap = Mathf.Clamp(maxCap, 0f, maxBodyArmor);
            if (_bodyArmor >= effectiveCap - 0.5f)
            {
                return false;
            }

            _bodyArmor = Mathf.Min(effectiveCap, _bodyArmor + amount);
            PublishSnapshot();
            return true;
        }

        public bool CanAddArmor(float maxCap = DefaultMaxBodyArmor)
        {
            float effectiveCap = Mathf.Clamp(maxCap, 0f, maxBodyArmor);
            return _bodyArmor < effectiveCap - 0.5f;
        }

        public bool CanGrantHelmetArmor(float targetAmount)
        {
            float clampedTarget = Mathf.Clamp(targetAmount, 0f, maxHelmetArmor);
            return _helmetArmor < clampedTarget - 0.5f;
        }

        public bool TryGrantHelmetArmor(float targetAmount)
        {
            float clampedTarget = Mathf.Clamp(targetAmount, 0f, maxHelmetArmor);
            if (_helmetArmor >= clampedTarget - 0.5f)
            {
                return false;
            }

            _helmetArmor = clampedTarget;
            PublishSnapshot();
            return true;
        }

        /// <summary>
        /// Filters incoming damage through Spawn Invulnerability, Helmet Armor (headshots),
        /// and Body Armor (non-headshots). Returns remaining HP damage to apply.
        /// </summary>
        public float ProcessIncomingDamage(
            in DamageInfo info,
            out bool blockedByInvuln,
            out bool absorbedByHelmet,
            out bool absorbedByBodyArmor,
            out float armorDamageAbsorbed)
        {
            blockedByInvuln = false;
            absorbedByHelmet = false;
            absorbedByBodyArmor = false;
            armorDamageAbsorbed = 0f;

            float incoming = Mathf.Max(0f, info.Amount);
            if (incoming <= 0.001f)
            {
                return 0f;
            }

            if (IsInvulnerable)
            {
                blockedByInvuln = true;
                return 0f;
            }

            CaptureIncomingHitContext(in info);

            bool isHeadshot = !info.IsExplosive && (info.HitZone == HitZone.Head || info.HitZone == HitZone.ArmorVisor);

            if (isHeadshot)
            {
                if (_helmetArmor > 0.001f)
                {
                    float desiredAbsorb = incoming * HelmetArmorAbsorptionRatio;
                    float actualAbsorb = Mathf.Min(_helmetArmor, desiredAbsorb);
                    _helmetArmor = Mathf.Max(0f, _helmetArmor - actualAbsorb);
                    absorbedByHelmet = actualAbsorb > 0.001f;
                    armorDamageAbsorbed = actualAbsorb;
                    incoming = Mathf.Max(0f, incoming - actualAbsorb);
                    PublishSnapshot();
                }
            }
            else if (_bodyArmor > 0.001f)
            {
                float desiredAbsorb = incoming * BodyArmorAbsorptionRatio;
                float actualAbsorb = Mathf.Min(_bodyArmor, desiredAbsorb);
                _bodyArmor = Mathf.Max(0f, _bodyArmor - actualAbsorb);
                absorbedByBodyArmor = actualAbsorb > 0.001f;
                armorDamageAbsorbed = actualAbsorb;
                incoming = Mathf.Max(0f, incoming - actualAbsorb);
                PublishSnapshot();
            }

            return incoming;
        }

        private void CaptureIncomingHitContext(in DamageInfo info)
        {
            Transform killerTf = null;
            TacOpsEnemyAI enemyAi = null;

            if (info.Attacker != null)
            {
                enemyAi = info.Attacker.GetComponent<TacOpsEnemyAI>();
                if (enemyAi == null)
                {
                    enemyAi = info.Attacker.GetComponentInParent<TacOpsEnemyAI>();
                }
                if (enemyAi != null)
                {
                    killerTf = enemyAi.transform;
                }
                else if (info.Attacker != gameObject && !info.Attacker.transform.IsChildOf(transform))
                {
                    killerTf = info.Attacker.transform;
                }
            }

            string killerName;
            if (enemyAi != null)
            {
                killerName = enemyAi.Callsign;
            }
            else if (!string.IsNullOrEmpty(info.AttackerCallsign))
            {
                killerName = TacOpsLoc.LocalizeEnemyName(info.AttackerCallsign);
            }
            else if (info.IsExplosive)
            {
                killerName = TacOpsLoc.Get(LocKey.DeathKillerBlast);
            }
            else
            {
                killerName = TacOpsLoc.Get(LocKey.EnemyHostile);
            }

            bool hasKillerPos = false;
            Vector3 killerPos = Vector3.zero;
            if (killerTf != null)
            {
                killerPos = killerTf.position + Vector3.up * 1.32f;
                hasKillerPos = true;
            }
            else if (info.SourcePosition.sqrMagnitude > 0.0001f)
            {
                killerPos = info.SourcePosition;
                hasKillerPos = true;
            }

            Vector3 hitDir = info.Direction;
            if (hitDir.sqrMagnitude < 0.0001f && hasKillerPos)
            {
                hitDir = transform.position + Vector3.up * 1.2f - killerPos;
            }
            if (hitDir.sqrMagnitude < 0.0001f)
            {
                hitDir = -transform.forward;
            }
            hitDir.Normalize();

            bool isHeadshot = !info.IsExplosive && (info.HitZone == HitZone.Head || info.HitZone == HitZone.ArmorVisor);

            _lastIncomingHitEvent = new PlayerDeathEvent
            {
                KillerName = killerName,
                KillerWorldPosition = killerPos,
                HasKillerPosition = hasKillerPos,
                LethalHitDirection = hitDir,
                KilledByHeadshot = isHeadshot,
                KilledByExplosion = info.IsExplosive,
                KillerWeaponId = info.WeaponId
            };
            _lastIncomingAttackerTransform = killerTf;
            _lastIncomingHitUnscaledTime = Time.unscaledTime;
        }

        public void PublishSnapshot()
        {
            ArmorSnapshot snapshot = CurrentSnapshot;
            TacOpsEvents.RaiseArmorChanged(in snapshot);
        }
    }
}

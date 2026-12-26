using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    /// <summary>
    /// Central squad coordinator for OPERATION: IRON KILLHOUSE.
    /// Manages active enemy units, non-overlapping CoverPoint reservations, flank budget
    /// (max 2 simultaneous flankers), suppressive fire token rotation, shared target intel,
    /// and grenade/explosive danger alerts.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsSquadCoordinator : MonoBehaviour
    {
        public static TacOpsSquadCoordinator Instance { get; private set; }

        [Header("Squad Tactical Budgets")]
        [Min(1)] [SerializeField] private int maxSimultaneousFlankers = 2;
        [Min(1)] [SerializeField] private int maxSimultaneousShooters = 2;
        [Min(0.5f)] [SerializeField] private float fireTokenLeaseSeconds = 2.6f;

        [Header("Grenade & Hazard Detection")]
        [SerializeField] private bool autoScanLayer12Projectiles = true;
        [Min(0.05f)] [SerializeField] private float projectileScanInterval = 0.22f;
        [Min(2f)] [SerializeField] private float autoDetectedGrenadeRadius = 7.8f;

        [Header("Scene Wiring (Optional Auto-Discover)")]
        [SerializeField] private Transform playerTransform;
        [SerializeField] private List<TacOpsCoverPoint> coverPoints = new List<TacOpsCoverPoint>();

        private readonly List<TacOpsEnemyAI> _activeUnits = new List<TacOpsEnemyAI>(24);
        private readonly HashSet<EntityId> _activeFlankers = new HashSet<EntityId>();
        private readonly Dictionary<EntityId, float> _fireTokenLeases = new Dictionary<EntityId, float>(16);
        private readonly Dictionary<EntityId, TacOpsCoverPoint> _unitCoverMap = new Dictionary<EntityId, TacOpsCoverPoint>(24);
        private readonly List<EntityId> _expiredLeaseScratch = new List<EntityId>(16);
        private readonly Collider[] _projectileOverlapBuffer = new Collider[16];

        private Vector3 _lastKnownPlayerPosition;
        private float _lastPlayerSightingTime = -999f;
        private float _nextProjectileScanTime;
        private int _activeCommandersCount;

        public IReadOnlyList<TacOpsEnemyAI> ActiveUnits => _activeUnits;
        public IReadOnlyList<TacOpsCoverPoint> CoverPoints => coverPoints;
        public Transform PlayerTransform => ResolvePlayerTransform();
        public Vector3 LastKnownPlayerPosition => _lastKnownPlayerPosition;
        public bool HasRecentPlayerIntel => Time.time - _lastPlayerSightingTime <= 10f;
        public bool HasCommanderActive => _activeCommandersCount > 0;
        public int ActiveFlankerCount => _activeFlankers.Count;
        public int ActiveShooterCount => _fireTokenLeases.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[TacOpsSquadCoordinator] Multiple instances detected; keeping newest active instance.", this);
            }
            Instance = this;
            TacOpsServices.Register(this);

            RefreshCoverPoints();
            ResolvePlayerTransform();
        }

        private void OnDestroy()
        {
            ReleaseAllReservations();
            TacOpsServices.Unregister(this);
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            PruneDeadUnitsAndExpiredTokens();

            if (autoScanLayer12Projectiles && _activeUnits.Count > 0 && Time.time >= _nextProjectileScanTime)
            {
                _nextProjectileScanTime = Time.time + projectileScanInterval;
                ScanForActiveProjectiles();
            }
        }

        /// <summary>
        /// Refreshes the cover network from serialized references and all active TacOpsCoverPoint instances in the scene.
        /// </summary>
        public void RefreshCoverPoints()
        {
            coverPoints.RemoveAll(c => c == null);

            IReadOnlyList<TacOpsCoverPoint> registered = TacOpsCoverPoint.All;
            for (int i = 0; i < registered.Count; i++)
            {
                TacOpsCoverPoint cp = registered[i];
                if (cp != null && !coverPoints.Contains(cp))
                {
                    coverPoints.Add(cp);
                }
            }

            if (coverPoints.Count == 0)
            {
                TacOpsCoverPoint[] discovered = FindObjectsByType<TacOpsCoverPoint>();
                for (int i = 0; i < discovered.Length; i++)
                {
                    if (discovered[i] != null && !coverPoints.Contains(discovered[i]))
                    {
                        coverPoints.Add(discovered[i]);
                    }
                }
            }
        }

        public void SetPlayerTransform(Transform player)
        {
            playerTransform = player;
            if (player != null)
            {
                _lastKnownPlayerPosition = player.position;
            }
        }

        public Transform ResolvePlayerTransform()
        {
            if (playerTransform != null && playerTransform.gameObject.activeInHierarchy)
            {
                return playerTransform;
            }

            GameObject tagged = GameObject.FindWithTag(TacOpsLayers.TagPlayer);
            if (tagged != null)
            {
                playerTransform = tagged.transform;
                return playerTransform;
            }

            return playerTransform;
        }

        public void RegisterUnit(TacOpsEnemyAI unit)
        {
            if (unit == null || _activeUnits.Contains(unit))
            {
                return;
            }

            _activeUnits.Add(unit);
            if (unit.Role == EnemyRole.Commander)
            {
                _activeCommandersCount++;
            }
        }

        public void UnregisterUnit(TacOpsEnemyAI unit)
        {
            if (unit == null)
            {
                return;
            }

            EntityId id = unit.EntityKey;
            ReleaseCoverPoint(unit);
            _activeFlankers.Remove(id);
            _fireTokenLeases.Remove(id);

            if (_activeUnits.Remove(unit) && unit.Role == EnemyRole.Commander)
            {
                _activeCommandersCount = Mathf.Max(0, _activeCommandersCount - 1);
            }
        }

        public void ReportPlayerSighting(Vector3 worldPosition)
        {
            _lastKnownPlayerPosition = worldPosition;
            _lastPlayerSightingTime = Time.time;
        }

        /// <summary>
        /// Requests a flank slot against the squad's max simultaneous flanker budget (default 2).
        /// </summary>
        public bool RequestFlankSlot(TacOpsEnemyAI unit)
        {
            if (unit == null || !unit.IsAlive)
            {
                return false;
            }

            EntityId id = unit.EntityKey;
            if (_activeFlankers.Contains(id))
            {
                return true;
            }

            int diffBonus;
            switch (TacOpsMatchSettings.Difficulty)
            {
                case BotDifficulty.Recruit: diffBonus = 0; break;
                case BotDifficulty.Elite:   diffBonus = 2; break;
                case BotDifficulty.Master:  diffBonus = 4; break;
                case BotDifficulty.Veteran:
                default:                    diffBonus = 1; break;
            }

            int dynamicBudget = Mathf.Clamp(_activeUnits.Count / 3 + diffBonus, maxSimultaneousFlankers, 10);
            int budget = HasCommanderActive ? dynamicBudget + 1 : dynamicBudget;
            if (_activeFlankers.Count >= budget)
            {
                return false;
            }

            _activeFlankers.Add(id);
            return true;
        }

        public void ReleaseFlankSlot(TacOpsEnemyAI unit)
        {
            if (unit == null)
            {
                return;
            }
            _activeFlankers.Remove(unit.EntityKey);
        }

        public bool IsFlanker(TacOpsEnemyAI unit)
        {
            return unit != null && _activeFlankers.Contains(unit.EntityKey);
        }

        /// <summary>
        /// Suppressive fire rotation token: bots engaging other bots in FFA always fire freely;
        /// bots engaging the Player coordinate bursts using a difficulty-scaled fairness budget.
        /// </summary>
        public bool RequestFireToken(TacOpsEnemyAI unit)
        {
            return RequestFireToken(unit, targetingPlayer: true);
        }

        public bool RequestFireToken(TacOpsEnemyAI unit, bool targetingPlayer)
        {
            if (unit == null || !unit.IsAlive)
            {
                return false;
            }

            // FFA Bot-vs-Bot duels fire freely without consuming the Player fairness budget
            if (!targetingPlayer)
            {
                return true;
            }

            EntityId id = unit.EntityKey;
            float now = Time.time;

            if (_fireTokenLeases.ContainsKey(id))
            {
                _fireTokenLeases[id] = now + fireTokenLeaseSeconds;
                return true;
            }

            int allowedShooters;
            switch (TacOpsMatchSettings.Difficulty)
            {
                case BotDifficulty.Recruit: allowedShooters = 2; break;
                case BotDifficulty.Elite:   allowedShooters = 3; break;
                case BotDifficulty.Master:  allowedShooters = 3; break;
                case BotDifficulty.Veteran:
                default:                    allowedShooters = Mathf.Max(2, maxSimultaneousShooters); break;
            }
            if (HasCommanderActive)
            {
                allowedShooters++;
            }

            bool isPriorityRole = unit.Role == EnemyRole.HeavyGunner || unit.Role == EnemyRole.Commander;
            int hardCap = Mathf.Min(4, allowedShooters + (isPriorityRole ? 1 : 0));

            if (_fireTokenLeases.Count < hardCap)
            {
                _fireTokenLeases[id] = now + fireTokenLeaseSeconds;
                return true;
            }

            return false;
        }

        public void ReleaseFireToken(TacOpsEnemyAI unit)
        {
            if (unit == null)
            {
                return;
            }
            _fireTokenLeases.Remove(unit.EntityKey);
        }

        /// <summary>
        /// Evaluates all unoccupied cover points, selects the highest tactical score for this unit,
        /// and atomically reserves it by EntityId so no two bots ever stack on the same node.
        /// </summary>
        public TacOpsCoverPoint RequestCoverPoint(
            TacOpsEnemyAI unit,
            Vector3 threatEyeWorldPos,
            bool preferFlank = false,
            Vector3? avoidHazardPos = null,
            float avoidRadius = 0f,
            TacOpsCoverPoint excludedCover = null)
        {
            if (unit == null || !unit.IsAlive)
            {
                return null;
            }

            if (coverPoints.Count == 0)
            {
                RefreshCoverPoints();
            }

            EntityId id = unit.EntityKey;
            TacOpsCoverPoint currentCover = GetAssignedCoverPoint(unit);

            BotWeaponCombatProfile wProfile = unit.ActiveWeaponProfile;
            EnemyArchetypeSO arch = unit.Archetype;
            float preferredDist = wProfile.PreferredEngageDistance > 1f
                ? wProfile.PreferredEngageDistance
                : (arch != null ? arch.PreferredEngageDistance : 16f);
            float minDist = wProfile.MinEngageDistance > 0.5f
                ? wProfile.MinEngageDistance
                : (arch != null ? arch.MinEngageDistance : 6f);
            float maxRange = wProfile.MaxAttackRange > 4f
                ? wProfile.MaxAttackRange
                : (arch != null ? arch.MaxAttackRange : 40f);
            bool preferElevated = unit.Role == EnemyRole.Commander || unit.IsMarksman;

            TacOpsCoverPoint bestPoint = null;
            float bestScore = float.NegativeInfinity;
            Vector3 unitPos = unit.transform.position;

            for (int i = 0; i < coverPoints.Count; i++)
            {
                TacOpsCoverPoint candidate = coverPoints[i];
                if (candidate == null || !candidate.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (excludedCover != null && candidate == excludedCover)
                {
                    continue;
                }

                if (!candidate.IsAvailableFor(id))
                {
                    continue;
                }

                float duty = unit.ScorePosition(candidate, threatEyeWorldPos);
                if (float.IsNegativeInfinity(duty)) continue;
                float score = candidate.EvaluateTacticalScore(
                    unitPos,
                    threatEyeWorldPos,
                    preferredDist,
                    minDist,
                    maxRange,
                    preferFlank,
                    avoidHazardPos,
                    avoidRadius,
                    preferElevated);

                // Small hysteresis bonus for keeping current cover if it is still safe and effective.
                score += duty;
                if (candidate == currentCover)
                {
                    score += 6f;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestPoint = candidate;
                }
            }

            if (bestPoint == null)
            {
                return null;
            }

            if (currentCover != null && currentCover != bestPoint)
            {
                currentCover.Release(id);
            }

            if (bestPoint.TryReserve(id))
            {
                _unitCoverMap[id] = bestPoint;
                return bestPoint;
            }

            return null;
        }

        public TacOpsCoverPoint GetAssignedCoverPoint(TacOpsEnemyAI unit)
        {
            if (unit == null)
            {
                return null;
            }

            _unitCoverMap.TryGetValue(unit.EntityKey, out TacOpsCoverPoint assigned);
            return assigned;
        }

        public void ReleaseCoverPoint(TacOpsEnemyAI unit)
        {
            if (unit == null)
            {
                return;
            }

            EntityId id = unit.EntityKey;
            if (_unitCoverMap.TryGetValue(id, out TacOpsCoverPoint assigned))
            {
                if (assigned != null)
                {
                    assigned.Release(id);
                }
                _unitCoverMap.Remove(id);
            }
        }

        /// <summary>
        /// Broadcasts an active grenade or imminent barrel blast to all alive squad members within danger range.
        /// Units inside the blast radius immediately break cover and evade away from the hazard.
        /// </summary>
        public void BroadcastGrenadeDanger(Vector3 dangerWorldPos, float radius)
        {
            float effectiveBaseRadius = Mathf.Max(2f, radius);
            for (int i = _activeUnits.Count - 1; i >= 0; i--)
            {
                TacOpsEnemyAI unit = _activeUnits[i];
                if (unit == null || !unit.IsAlive)
                {
                    continue;
                }

                float unitEvadeRadius = Mathf.Max(effectiveBaseRadius, unit.GrenadeEvadeRadius);
                float distSq = (unit.transform.position - dangerWorldPos).sqrMagnitude;
                if (distSq <= unitEvadeRadius * unitEvadeRadius)
                {
                    unit.NotifyGrenadeDanger(dangerWorldPos, unitEvadeRadius);
                }
            }
        }

        /// <summary>
        /// Static convenience hook for grenades, explosive barrels, or decoupled combat props.
        /// </summary>
        public static void NotifyGrenadeDanger(Vector3 dangerWorldPos, float radius)
        {
            if (Instance != null)
            {
                Instance.BroadcastGrenadeDanger(dangerWorldPos, radius);
            }
        }

        /// <summary>
        /// Clears all reservations and squad trackers cleanly for match reset or redeploy.
        /// </summary>
        public void ResetSquad()
        {
            ReleaseAllReservations();
            _activeUnits.Clear();
            _activeFlankers.Clear();
            _fireTokenLeases.Clear();
            _activeCommandersCount = 0;
            _lastPlayerSightingTime = -999f;
        }

        private void ReleaseAllReservations()
        {
            for (int i = 0; i < coverPoints.Count; i++)
            {
                if (coverPoints[i] != null)
                {
                    coverPoints[i].ForceRelease();
                }
            }
            _unitCoverMap.Clear();
        }

        private void PruneDeadUnitsAndExpiredTokens()
        {
            for (int i = _activeUnits.Count - 1; i >= 0; i--)
            {
                TacOpsEnemyAI unit = _activeUnits[i];
                if (unit == null || !unit.IsAlive)
                {
                    if (unit != null)
                    {
                        UnregisterUnit(unit);
                    }
                    else
                    {
                        _activeUnits.RemoveAt(i);
                    }
                }
            }

            if (_fireTokenLeases.Count == 0)
            {
                return;
            }

            float now = Time.time;
            _expiredLeaseScratch.Clear();
            foreach (KeyValuePair<EntityId, float> kvp in _fireTokenLeases)
            {
                if (now >= kvp.Value)
                {
                    _expiredLeaseScratch.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _expiredLeaseScratch.Count; i++)
            {
                _fireTokenLeases.Remove(_expiredLeaseScratch[i]);
            }
        }

        private void ScanForActiveProjectiles()
        {
            // Sweep around each alive unit (non-alloc) for grenades on Layer 12 (Projectile).
            // Typically 1-9 alive units, so this is tiny and automatically detects thrown player M67 frags
            // without requiring direct cross-assembly coupling to TacOps.Weapons.
            for (int u = 0; u < _activeUnits.Count; u++)
            {
                TacOpsEnemyAI unit = _activeUnits[u];
                if (unit == null || !unit.IsAlive)
                {
                    continue;
                }

                float radius = Mathf.Max(autoDetectedGrenadeRadius, unit.GrenadeEvadeRadius);
                int hitCount = Physics.OverlapSphereNonAlloc(
                    unit.transform.position + Vector3.up * 0.5f,
                    radius,
                    _projectileOverlapBuffer,
                    TacOpsLayers.ProjectileMask,
                    QueryTriggerInteraction.Collide);

                for (int h = 0; h < hitCount; h++)
                {
                    Collider projCol = _projectileOverlapBuffer[h];
                    if (projCol != null && projCol.gameObject.activeInHierarchy)
                    {
                        BroadcastGrenadeDanger(projCol.transform.position, autoDetectedGrenadeRadius);
                    }
                }
            }
        }
    }
}

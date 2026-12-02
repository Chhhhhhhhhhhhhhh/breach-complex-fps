using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TacOps.AI;
using TacOps.Contracts;
using TacOps.Player;
using TacOps.UI;

namespace TacOps.Combat
{
    /// <summary>
    /// Continuous Free-For-All (FFA) Arena Director maintaining exact TacOpsMatchSettings.BotCount (4..16)
    /// living bots with 3.0s bot respawns, 2.5s bot spawn protection, and a gunfire-aware safe respawn
    /// scoring algorithm shared by both Player and Bots.
    /// Preserves all serialized scene wiring and public lifecycle hooks from TacOpsSceneBuilder.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsWaveDirector : MonoBehaviour
    {
        public const int TotalWaveCount = 5;

        private const int GunfireBufferCapacity = 64;
        private const float GunfireWindowSeconds = 6.0f;

        private struct GunfireSample
        {
            public Vector3 Position;
            public float Timestamp;
            public bool Valid;
        }

        private struct SpawnNodeCandidate
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public bool IsPrimarySpawn;
        }

        [Serializable]
        public struct WaveComposition
        {
            public int Riflemen;
            public int Rushers;
            public int HeavyGunners;
            public int Commanders;
            public string CalloutTitle;

            public int TotalCount => Riflemen + Rushers + HeavyGunners + Commanders;
        }

        [Header("Enemy Archetypes (Baked EnemyArchetypeSO Assets)")]
        [SerializeField] private EnemyArchetypeSO riflemanArchetype;
        [SerializeField] private EnemyArchetypeSO rusherArchetype;
        [SerializeField] private EnemyArchetypeSO heavyGunnerArchetype;
        [SerializeField] private EnemyArchetypeSO commanderArchetype;

        [Header("Fallback Prefabs (Used if Archetype.Prefab is null)")]
        [SerializeField] private GameObject fallbackRiflemanPrefab;
        [SerializeField] private GameObject fallbackRusherPrefab;
        [SerializeField] private GameObject fallbackHeavyPrefab;
        [SerializeField] private GameObject fallbackCommanderPrefab;

        [Header("Scene Spawn & Coordination Wiring")]
        [SerializeField] private Transform[] primarySpawnPoints;
        [SerializeField] private Transform[] flankSpawnPoints;
        [SerializeField] private TacOpsSquadCoordinator squadCoordinator;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private Transform enemyContainer;

        [Header("FFA Pacing")]
        [Min(0.05f)] [SerializeField] private float initialSpawnStaggerSeconds = 0.14f;
        [SerializeField] private float initialArenaStartDelay = 0.35f;

        // Retained for scene YAML backward-compatibility
        [SerializeField] private WaveComposition[] waves = new WaveComposition[0];

        private static readonly EnemyRole[] FfaRoleCycle =
        {
            EnemyRole.Rifleman,
            EnemyRole.Rusher,
            EnemyRole.Rifleman,
            EnemyRole.HeavyGunner,
            EnemyRole.Rifleman,
            EnemyRole.Rusher,
            EnemyRole.Rifleman,
            EnemyRole.HeavyGunner,
            EnemyRole.Rusher,
            EnemyRole.Commander
        };

        private readonly List<TacOpsEnemyAI> _aliveEnemies = new List<TacOpsEnemyAI>(20);
        private readonly List<float> _pendingRespawnTimes = new List<float>(20);
        private readonly List<SpawnNodeCandidate> _spawnCandidates = new List<SpawnNodeCandidate>(40);
        private readonly Dictionary<EnemyRole, EnemyArchetypeSO> _runtimeFallbackArchetypes = new Dictionary<EnemyRole, EnemyArchetypeSO>(4);
        private readonly GunfireSample[] _gunfireRingBuffer = new GunfireSample[GunfireBufferCapacity];

        private Transform _playerSpawnPoint;
        private TacOpsPlayerMotor _playerMotor;
        private WaveStatus _currentStatus;
        private Coroutine _arenaCoroutine;
        private bool _arenaRunning;
        private int _gunfireWriteCursor;
        private int _roleCycleCursor;
        private int _spawnSerialCounter;

        public WaveStatus CurrentWaveStatus => _currentStatus;
        public bool IsCampaignRunning => _arenaRunning;
        public int AliveEnemyCount
        {
            get
            {
                PruneNullAliveEntries(queueReplacements: false);
                return _aliveEnemies.Count;
            }
        }
        public IReadOnlyList<TacOpsEnemyAI> AliveEnemies => _aliveEnemies;

        /// <summary>
        /// Finds the closest living FFA bot to a reference world position for fallback threat attribution.
        /// </summary>
        public bool TryGetNearestLivingBot(Vector3 referencePosition, out TacOpsEnemyAI nearestBot)
        {
            nearestBot = null;
            float bestDistSq = float.PositiveInfinity;

            for (int i = 0; i < _aliveEnemies.Count; i++)
            {
                TacOpsEnemyAI bot = _aliveEnemies[i];
                if (bot == null || !bot.IsAlive || !bot.gameObject.activeInHierarchy)
                {
                    continue;
                }

                float distSq = (bot.transform.position - referencePosition).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    nearestBot = bot;
                }
            }

            return nearestBot != null;
        }

        private void Awake()
        {
            if (squadCoordinator == null)
            {
                squadCoordinator = TacOpsSquadCoordinator.Instance != null
                    ? TacOpsSquadCoordinator.Instance
                    : FindAnyObjectByType<TacOpsSquadCoordinator>();
            }

            _currentStatus = new WaveStatus
            {
                WaveNumber = 1,
                TotalWaves = 1,
                EnemiesRemaining = 0,
                EnemiesTotal = TacOpsMatchSettings.BotCount,
                IsIntermission = false,
                IntermissionSecondsRemaining = 0f,
                ObjectiveText = TacOpsLoc.Get(LocKey.HudObjectiveStandby),
                IsActive = false
            };
        }

        private void OnEnable()
        {
            TacOpsLoc.OnLanguageChanged += HandleLanguageChanged;
            TacOpsEvents.OnWeaponFired += HandlePlayerWeaponFired;
            TacOpsEvents.OnHostileShotFired += HandleHostileShotFired;
            TacOpsMatchSettings.OnMatchSettingsChanged += HandleMatchSettingsChanged;
        }

        private void OnDisable()
        {
            TacOpsLoc.OnLanguageChanged -= HandleLanguageChanged;
            TacOpsEvents.OnWeaponFired -= HandlePlayerWeaponFired;
            TacOpsEvents.OnHostileShotFired -= HandleHostileShotFired;
            TacOpsMatchSettings.OnMatchSettingsChanged -= HandleMatchSettingsChanged;
        }

        private void OnDestroy()
        {
            StopCampaignAndCleanup();
            foreach (KeyValuePair<EnemyRole, EnemyArchetypeSO> kvp in _runtimeFallbackArchetypes)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value);
                }
            }
            _runtimeFallbackArchetypes.Clear();
        }

        /// <summary>
        /// Deterministic wiring helper for scene builders.
        /// </summary>
        public void ConfigureWiring(
            EnemyArchetypeSO rifleman,
            EnemyArchetypeSO rusher,
            EnemyArchetypeSO heavy,
            EnemyArchetypeSO commander,
            Transform[] eastBreachSpawns,
            Transform[] flankSpawns,
            TacOpsSquadCoordinator coordinator,
            Transform player)
        {
            riflemanArchetype = rifleman;
            rusherArchetype = rusher;
            heavyGunnerArchetype = heavy;
            commanderArchetype = commander;
            primarySpawnPoints = eastBreachSpawns;
            flankSpawnPoints = flankSpawns;
            squadCoordinator = coordinator;
            playerTransform = player;
        }

        public void SetPlayerSpawnPoint(Transform spawnPoint)
        {
            _playerSpawnPoint = spawnPoint;
        }

        /// <summary>
        /// Records any gunfire location (player or bot) into the 6.0s sliding ring buffer
        /// used by the safe respawn algorithm.
        /// </summary>
        public void RecordGunfire(Vector3 worldPosition)
        {
            _gunfireRingBuffer[_gunfireWriteCursor] = new GunfireSample
            {
                Position = worldPosition,
                Timestamp = Time.time,
                Valid = true
            };
            _gunfireWriteCursor = (_gunfireWriteCursor + 1) % GunfireBufferCapacity;
        }

        /// <summary>
        /// Starts the continuous Free-For-All brawl maintaining TacOpsMatchSettings.BotCount bots.
        /// </summary>
        public void StartCampaign()
        {
            StopCampaignAndCleanup();

            if (squadCoordinator == null)
            {
                squadCoordinator = TacOpsSquadCoordinator.Instance != null
                    ? TacOpsSquadCoordinator.Instance
                    : FindAnyObjectByType<TacOpsSquadCoordinator>();
            }

            ResolvePlayerReference();
            RebuildSpawnCandidatePool();
            ClearGunfireBuffer();
            TacOpsEnemyAI.ResetBotSerialCounter();

            _roleCycleCursor = 0;
            _spawnSerialCounter = 0;
            _arenaRunning = true;
            _arenaCoroutine = StartCoroutine(FfaArenaRoutine());
        }

        /// <summary>
        /// Stops the FFA loop, destroys all living bots, purges ragdolls, and resets arena status.
        /// </summary>
        public void StopCampaignAndCleanup()
        {
            if (_arenaCoroutine != null)
            {
                StopCoroutine(_arenaCoroutine);
                _arenaCoroutine = null;
            }

            _arenaRunning = false;
            _pendingRespawnTimes.Clear();
            ClearGunfireBuffer();

            for (int i = _aliveEnemies.Count - 1; i >= 0; i--)
            {
                TacOpsEnemyAI unit = _aliveEnemies[i];
                if (unit != null)
                {
                    Destroy(unit.gameObject);
                }
            }
            _aliveEnemies.Clear();

            TacOpsEnemyRagdoll.PurgeAllActiveRagdolls();
            if (squadCoordinator != null)
            {
                squadCoordinator.ResetSquad();
            }

            _currentStatus = new WaveStatus
            {
                WaveNumber = 1,
                TotalWaves = 1,
                EnemiesRemaining = 0,
                EnemiesTotal = TacOpsMatchSettings.BotCount,
                IsIntermission = false,
                IntermissionSecondsRemaining = 0f,
                ObjectiveText = TacOpsLoc.Get(LocKey.HudObjectiveStandby),
                IsActive = false
            };
        }

        /// <summary>
        /// Gunfire-Aware Safe Respawn Algorithm shared by Player and Bots:
        /// score(S) = minDistToLivingActors(S) * 1.4f + minDistToRecentGunfire(S) * 1.2f - directLosThreatPenalty(S) + smallJitter
        /// Picks the safest spawn node maximally far from active gunfights and living combatants.
        /// </summary>
        public bool TrySelectSafestSpawn(
            bool forPlayer,
            Transform excludeActor,
            out Vector3 safePosition,
            out Quaternion safeRotation)
        {
            ResolvePlayerReference();
            if (_spawnCandidates.Count == 0)
            {
                RebuildSpawnCandidatePool();
            }

            if (_spawnCandidates.Count == 0)
            {
                safePosition = _playerSpawnPoint != null ? _playerSpawnPoint.position : transform.position;
                safeRotation = _playerSpawnPoint != null ? _playerSpawnPoint.rotation : Quaternion.identity;
                return false;
            }

            float bestScore = float.NegativeInfinity;
            SpawnNodeCandidate bestCandidate = _spawnCandidates[0];
            Vector3 bestGroundedPos = bestCandidate.Position;

            for (int i = 0; i < _spawnCandidates.Count; i++)
            {
                SpawnNodeCandidate cand = _spawnCandidates[i];
                Vector3 pos = cand.Position;

                if (forPlayer)
                {
                    if (!ValidatePlayerStandingClearance(pos))
                    {
                        continue;
                    }
                }
                else
                {
                    if (NavMesh.SamplePosition(pos, out NavMeshHit navHit, 2.5f, NavMesh.AllAreas))
                    {
                        pos = navHit.position;
                    }
                }

                float minDistActors = ComputeMinDistanceToLivingActors(pos, excludeActor);
                float minDistGunfire = ComputeMinDistanceToRecentGunfire(pos);
                float losPenalty = ComputeDirectLosThreatPenalty(pos, excludeActor);
                float smallJitter = UnityEngine.Random.Range(0f, 1.85f);

                float score = (minDistActors * 1.4f)
                    + (minDistGunfire * 1.2f)
                    - losPenalty
                    + smallJitter;

                // Slight tie-breaker favoring dedicated arena spawn nodes over cover fallback nodes
                if (cand.IsPrimarySpawn)
                {
                    score += 1.2f;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestCandidate = cand;
                    bestGroundedPos = pos;
                }
            }

            safePosition = bestGroundedPos;

            if (!forPlayer)
            {
                Vector3 lateralJitter = new Vector3(UnityEngine.Random.Range(-0.65f, 0.65f), 0f, UnityEngine.Random.Range(-0.65f, 0.65f));
                if (NavMesh.SamplePosition(bestGroundedPos + lateralJitter, out NavMeshHit jitterHit, 2.0f, NavMesh.AllAreas))
                {
                    safePosition = jitterHit.position;
                }
            }

            // Orient toward arena center if candidate forward looks straight into a nearby wall
            safeRotation = ResolveSafeFacingRotation(safePosition, bestCandidate.Rotation);
            return true;
        }

        private IEnumerator FfaArenaRoutine()
        {
            float prepRemaining = initialArenaStartDelay;
            while (prepRemaining > 0f && _arenaRunning)
            {
                if (IsPlayingState())
                {
                    prepRemaining -= Time.deltaTime;
                }
                yield return null;
            }

            if (!_arenaRunning)
            {
                yield break;
            }

            int initialTarget = TacOpsMatchSettings.BotCount;
            TacOpsServices.Audio?.PlayUI(SoundEventId.WaveStart, 0.85f);
            TacOpsServices.Audio?.SetCombatIntensity(0.65f);
            BroadcastArenaStatus();

            // Populate initial FFA roster smoothly across the safest distributed nodes
            for (int i = 0; i < initialTarget && _arenaRunning; i++)
            {
                while (_arenaRunning && !IsPlayingState())
                {
                    yield return null;
                }

                if (!_arenaRunning)
                {
                    yield break;
                }

                if (_aliveEnemies.Count < TacOpsMatchSettings.BotCount)
                {
                    EnemyRole role = NextFfaRole();
                    SpawnFfaBot(role, grantInvulnerability: true);
                }

                float wait = initialSpawnStaggerSeconds;
                while (wait > 0f && _arenaRunning)
                {
                    if (IsPlayingState())
                    {
                        wait -= Time.deltaTime;
                    }
                    yield return null;
                }
            }

            BroadcastArenaStatus();

            // Continuous FFA brawl maintenance loop (runs indefinitely, zero wave-clear victory screen!)
            while (_arenaRunning)
            {
                if (!IsPlayingState())
                {
                    yield return null;
                    continue;
                }

                PruneNullAliveEntries(queueReplacements: true);

                int targetBots = TacOpsMatchSettings.BotCount;

                // Ensure total (alive + scheduled respawns) matches targetBots cleanly
                while (_aliveEnemies.Count + _pendingRespawnTimes.Count < targetBots)
                {
                    _pendingRespawnTimes.Add(Time.time + 0.15f);
                }
                while (_pendingRespawnTimes.Count > 0 && _aliveEnemies.Count + _pendingRespawnTimes.Count > targetBots)
                {
                    _pendingRespawnTimes.RemoveAt(_pendingRespawnTimes.Count - 1);
                }

                // Process any expired 3.0s bot respawn timers
                float now = Time.time;
                bool spawnedAny = false;
                for (int i = _pendingRespawnTimes.Count - 1; i >= 0; i--)
                {
                    if (_aliveEnemies.Count >= targetBots)
                    {
                        break;
                    }

                    if (now >= _pendingRespawnTimes[i])
                    {
                        _pendingRespawnTimes.RemoveAt(i);
                        EnemyRole nextRole = NextFfaRole();
                        if (SpawnFfaBot(nextRole, grantInvulnerability: true))
                        {
                            spawnedAny = true;
                        }
                        else
                        {
                            // Retry cleanly in 1.0s if spawn failed temporarily
                            _pendingRespawnTimes.Add(now + 1.0f);
                        }
                        break; // At most 1 bot respawn per frame for smooth frame pacing
                    }
                }

                if (spawnedAny)
                {
                    BroadcastArenaStatus();
                }

                yield return null;
            }
        }

        private EnemyRole NextFfaRole()
        {
            EnemyRole role = FfaRoleCycle[_roleCycleCursor % FfaRoleCycle.Length];
            _roleCycleCursor++;
            return role;
        }

        private bool SpawnFfaBot(EnemyRole role, bool grantInvulnerability)
        {
            EnemyArchetypeSO arch = ResolveArchetype(role);
            GameObject prefab = ResolvePrefab(role, arch);

            if (prefab == null)
            {
                Debug.LogError($"[TacOpsWaveDirector] Missing enemy prefab for role {role}! Assign archetype or fallback prefab in scene.", this);
                return false;
            }

            TrySelectSafestSpawn(forPlayer: false, excludeActor: null, out Vector3 spawnPos, out Quaternion spawnRot);

            _spawnSerialCounter++;
            GameObject instance = Instantiate(prefab, spawnPos, spawnRot, enemyContainer);
            instance.name = $"Bot_{role}_{_spawnSerialCounter:00}";

            TacOpsEnemyAI ai = instance.GetComponent<TacOpsEnemyAI>();
            if (ai == null)
            {
                ai = instance.AddComponent<TacOpsEnemyAI>();
            }

            _aliveEnemies.Add(ai);
            ai.Initialize(arch, squadCoordinator, playerTransform, HandleEnemyKilled);
            if (grantInvulnerability)
            {
                ai.GrantSpawnInvulnerability(TacOpsMatchSettings.BotSpawnInvulnSeconds);
            }

            return true;
        }

        private void HandleEnemyKilled(TacOpsEnemyAI killedUnit, KillFeedEntry entry)
        {
            bool removed = _aliveEnemies.Remove(killedUnit);
            if (removed && _arenaRunning)
            {
                int targetBots = TacOpsMatchSettings.BotCount;
                if (_aliveEnemies.Count + _pendingRespawnTimes.Count < targetBots)
                {
                    _pendingRespawnTimes.Add(Time.time + TacOpsMatchSettings.RespawnSeconds);
                }
            }

            BroadcastArenaStatus();
        }

        private void BroadcastArenaStatus()
        {
            int targetBots = TacOpsMatchSettings.BotCount;
            int alive = _aliveEnemies.Count;

            _currentStatus = new WaveStatus
            {
                WaveNumber = 1,
                TotalWaves = 1,
                EnemiesRemaining = alive,
                EnemiesTotal = targetBots,
                IsIntermission = false,
                IntermissionSecondsRemaining = 0f,
                ObjectiveText = TacOpsLoc.Format(LocKey.HudObjectiveRemainingFormat, alive),
                IsActive = _arenaRunning
            };

            TacOpsEvents.RaiseWaveStatusChanged(in _currentStatus);
            TacOpsGameLoop.Instance?.BroadcastFfaHudNow();
        }

        private void RebuildSpawnCandidatePool()
        {
            _spawnCandidates.Clear();

            AddTransformCandidates(primarySpawnPoints, isPrimary: true);
            AddTransformCandidates(flankSpawnPoints, isPrimary: true);

            if (_playerSpawnPoint != null)
            {
                TryAddUniqueCandidate(_playerSpawnPoint.position, _playerSpawnPoint.rotation, isPrimary: true, minSpacing: 2.0f);
            }

            // Augment with well-spaced arena cover points so 10..16 bots + player always have abundant safe spawn nodes
            if (squadCoordinator != null)
            {
                squadCoordinator.RefreshCoverPoints();
                IReadOnlyList<TacOpsCoverPoint> covers = squadCoordinator.CoverPoints;
                for (int i = 0; i < covers.Count; i++)
                {
                    TacOpsCoverPoint cp = covers[i];
                    if (cp == null || !cp.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    Vector3 coverPos = cp.GetNavMeshCoverPosition();
                    TryAddUniqueCandidate(coverPos, cp.transform.rotation, isPrimary: false, minSpacing: 4.5f);
                }
            }

            if (_spawnCandidates.Count == 0)
            {
                Vector3 fallbackPos = playerTransform != null ? playerTransform.position + Vector3.forward * 14f : transform.position;
                _spawnCandidates.Add(new SpawnNodeCandidate
                {
                    Position = fallbackPos,
                    Rotation = Quaternion.identity,
                    IsPrimarySpawn = true
                });
            }
        }

        private void AddTransformCandidates(Transform[] list, bool isPrimary)
        {
            if (list == null)
            {
                return;
            }

            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null)
                {
                    TryAddUniqueCandidate(list[i].position, list[i].rotation, isPrimary, minSpacing: 1.5f);
                }
            }
        }

        private void TryAddUniqueCandidate(Vector3 pos, Quaternion rot, bool isPrimary, float minSpacing)
        {
            float minSpacingSq = minSpacing * minSpacing;
            for (int i = 0; i < _spawnCandidates.Count; i++)
            {
                Vector3 delta = _spawnCandidates[i].Position - pos;
                delta.y = 0f;
                if (delta.sqrMagnitude < minSpacingSq)
                {
                    return;
                }
            }

            _spawnCandidates.Add(new SpawnNodeCandidate
            {
                Position = pos,
                Rotation = rot,
                IsPrimarySpawn = isPrimary
            });
        }

        private float ComputeMinDistanceToLivingActors(Vector3 candidatePos, Transform excludeActor)
        {
            float minDist = 45f;
            bool foundAny = false;

            if (playerTransform != null && playerTransform != excludeActor && (_playerMotor == null || _playerMotor.IsAlive))
            {
                float d = Vector3.Distance(candidatePos, playerTransform.position);
                if (d < minDist) minDist = d;
                foundAny = true;
            }

            for (int i = 0; i < _aliveEnemies.Count; i++)
            {
                TacOpsEnemyAI bot = _aliveEnemies[i];
                if (bot == null || !bot.IsAlive || bot.transform == excludeActor)
                {
                    continue;
                }

                float d = Vector3.Distance(candidatePos, bot.transform.position);
                if (d < minDist) minDist = d;
                foundAny = true;
            }

            return foundAny ? minDist : 30f;
        }

        private float ComputeMinDistanceToRecentGunfire(Vector3 candidatePos)
        {
            float now = Time.time;
            float minDist = 45f;
            bool foundRecent = false;

            for (int i = 0; i < GunfireBufferCapacity; i++)
            {
                GunfireSample sample = _gunfireRingBuffer[i];
                if (!sample.Valid || (now - sample.Timestamp) > GunfireWindowSeconds)
                {
                    continue;
                }

                float d = Vector3.Distance(candidatePos, sample.Position);
                if (d < minDist) minDist = d;
                foundRecent = true;
            }

            return foundRecent ? minDist : 30f;
        }

        private float ComputeDirectLosThreatPenalty(Vector3 candidatePos, Transform excludeActor)
        {
            Vector3 candidateEye = candidatePos + Vector3.up * 1.55f;
            float penalty = 0f;
            int losThreats = 0;

            if (playerTransform != null && playerTransform != excludeActor && (_playerMotor == null || _playerMotor.IsAlive))
            {
                Vector3 playerEye = playerTransform.position + Vector3.up * 1.55f;
                float dist = Vector3.Distance(candidateEye, playerEye);
                if (dist < 7.5f)
                {
                    penalty += 26f;
                }
                if (dist <= 48f && !Physics.Linecast(candidateEye, playerEye, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    losThreats++;
                    penalty += losThreats == 1 ? 28f : 14f;
                }
            }

            for (int i = 0; i < _aliveEnemies.Count; i++)
            {
                TacOpsEnemyAI bot = _aliveEnemies[i];
                if (bot == null || !bot.IsAlive || bot.transform == excludeActor)
                {
                    continue;
                }

                Vector3 botEye = bot.transform.position + Vector3.up * 1.55f;
                float dist = Vector3.Distance(candidateEye, botEye);
                if (dist < 7.5f)
                {
                    penalty += 22f;
                }
                if (dist <= 48f && !Physics.Linecast(candidateEye, botEye, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    losThreats++;
                    penalty += losThreats == 1 ? 28f : 14f;
                }
            }

            return penalty;
        }

        private static bool ValidatePlayerStandingClearance(Vector3 groundPos)
        {
            Vector3 bottom = groundPos + Vector3.up * 0.45f;
            Vector3 top = groundPos + Vector3.up * 1.55f;
            int mask = TacOpsLayers.WorldGeometryMask & ~TacOpsLayers.PlayerMask;
            return !Physics.CheckCapsule(bottom, top, 0.36f, mask, QueryTriggerInteraction.Ignore);
        }

        private static Quaternion ResolveSafeFacingRotation(Vector3 spawnPos, Quaternion defaultRot)
        {
            Vector3 eye = spawnPos + Vector3.up * 1.55f;
            Vector3 defaultFwd = defaultRot * Vector3.forward;
            defaultFwd.y = 0f;

            if (defaultFwd.sqrMagnitude > 0.01f)
            {
                defaultFwd.Normalize();
                if (!Physics.Raycast(eye, defaultFwd, 3.0f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    return Quaternion.LookRotation(defaultFwd, Vector3.up);
                }
            }

            Vector3 towardCenter = -spawnPos;
            towardCenter.y = 0f;
            if (towardCenter.sqrMagnitude > 0.25f)
            {
                towardCenter.Normalize();
                return Quaternion.LookRotation(towardCenter, Vector3.up);
            }

            return Quaternion.identity;
        }

        private void ClearGunfireBuffer()
        {
            for (int i = 0; i < GunfireBufferCapacity; i++)
            {
                _gunfireRingBuffer[i].Valid = false;
            }
            _gunfireWriteCursor = 0;
        }

        private void HandlePlayerWeaponFired(WeaponId weapon, Vector3 muzzlePos, Vector3 direction)
        {
            if (weapon == WeaponId.M4A1 || weapon == WeaponId.MP7 || weapon == WeaponId.M1911 || weapon == WeaponId.M870)
            {
                RecordGunfire(muzzlePos);
            }
        }

        private void HandleHostileShotFired(Vector3 worldOrigin)
        {
            RecordGunfire(worldOrigin);
        }

        private void HandleMatchSettingsChanged()
        {
            if (_arenaRunning)
            {
                BroadcastArenaStatus();
            }
        }

        private void HandleLanguageChanged(GameLanguage _)
        {
            if (_arenaRunning)
            {
                BroadcastArenaStatus();
            }
        }

        private void ResolvePlayerReference()
        {
            if (playerTransform == null)
            {
                if (squadCoordinator != null && squadCoordinator.PlayerTransform != null)
                {
                    playerTransform = squadCoordinator.PlayerTransform;
                }
                else
                {
                    GameObject tagged = GameObject.FindWithTag(TacOpsLayers.TagPlayer);
                    if (tagged != null) playerTransform = tagged.transform;
                }
            }

            if (_playerMotor == null && playerTransform != null)
            {
                _playerMotor = playerTransform.GetComponent<TacOpsPlayerMotor>();
            }
        }

        private EnemyArchetypeSO ResolveArchetype(EnemyRole role)
        {
            EnemyArchetypeSO configured = null;
            switch (role)
            {
                case EnemyRole.Rifleman:    configured = riflemanArchetype; break;
                case EnemyRole.Rusher:      configured = rusherArchetype; break;
                case EnemyRole.HeavyGunner: configured = heavyGunnerArchetype; break;
                case EnemyRole.Commander:   configured = commanderArchetype; break;
            }

            if (configured != null)
            {
                return configured;
            }

            if (!_runtimeFallbackArchetypes.TryGetValue(role, out EnemyArchetypeSO fallback) || fallback == null)
            {
                fallback = TacOpsEnemyPresets.CreateRuntimePreset(role);
                _runtimeFallbackArchetypes[role] = fallback;
            }
            return fallback;
        }

        private GameObject ResolvePrefab(EnemyRole role, EnemyArchetypeSO arch)
        {
            if (arch != null && arch.Prefab != null)
            {
                return arch.Prefab;
            }

            switch (role)
            {
                case EnemyRole.Rusher:
                    return fallbackRusherPrefab != null ? fallbackRusherPrefab : fallbackRiflemanPrefab;
                case EnemyRole.HeavyGunner:
                    return fallbackHeavyPrefab != null ? fallbackHeavyPrefab : fallbackRiflemanPrefab;
                case EnemyRole.Commander:
                    if (fallbackCommanderPrefab != null) return fallbackCommanderPrefab;
                    if (fallbackHeavyPrefab != null) return fallbackHeavyPrefab;
                    return fallbackRiflemanPrefab;
                case EnemyRole.Rifleman:
                default:
                    return fallbackRiflemanPrefab;
            }
        }

        private void PruneNullAliveEntries(bool queueReplacements)
        {
            bool changed = false;
            for (int i = _aliveEnemies.Count - 1; i >= 0; i--)
            {
                if (_aliveEnemies[i] == null || !_aliveEnemies[i].IsAlive)
                {
                    _aliveEnemies.RemoveAt(i);
                    changed = true;
                    if (queueReplacements && _arenaRunning)
                    {
                        int targetBots = TacOpsMatchSettings.BotCount;
                        if (_aliveEnemies.Count + _pendingRespawnTimes.Count < targetBots)
                        {
                            _pendingRespawnTimes.Add(Time.time + TacOpsMatchSettings.RespawnSeconds);
                        }
                    }
                }
            }

            if (changed && queueReplacements)
            {
                BroadcastArenaStatus();
            }
        }

        private static bool IsPlayingState()
        {
            IGameLoopController loop = TacOpsServices.GameLoop;
            return loop == null || loop.CurrentState == GameState.Playing;
        }
    }
}

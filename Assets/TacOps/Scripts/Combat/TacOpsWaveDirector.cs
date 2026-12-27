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

        private int _rivalSlot;
        private float _rivalUntil;

        private struct BotSlotRecord
        {
            public int SlotId; // Fixed 1..MaxBotCount slot identity reused across respawns
            public EnemyRole Role;
            public WeaponId CurrentWeaponId;
            public int Credits;
            public float PurchasedBodyArmor;
            public float PurchasedHelmetArmor;
            public int Kills;
            public int Deaths;
            public int Score;
            public int RespawnCount;
            public TacOpsEnemyAI.DuelHistory History;
            public bool IsActiveInRoster;
            public bool IsAlive;
            public bool HasPendingRespawn;
            public float RespawnReadyTime;
            public TacOpsEnemyAI ActiveUnit;
        }

        private static readonly EnemyRole[] FfaRoleCycle =
        {
            EnemyRole.Rifleman,     // Slot 01
            EnemyRole.Rusher,       // Slot 02
            EnemyRole.Rifleman,     // Slot 03
            EnemyRole.Rusher,       // Slot 04
            EnemyRole.Rifleman,     // Slot 05
            EnemyRole.HeavyGunner,  // Slot 06
            EnemyRole.Rifleman,     // Slot 07
            EnemyRole.Rusher,       // Slot 08
            EnemyRole.Rifleman,     // Slot 09
            EnemyRole.Commander,    // Slot 10
            EnemyRole.Rifleman,     // Slot 11
            EnemyRole.Rusher,       // Slot 12
            EnemyRole.HeavyGunner,  // Slot 13
            EnemyRole.Rifleman,     // Slot 14
            EnemyRole.Rusher,       // Slot 15
            EnemyRole.Commander     // Slot 16
        };

        private readonly List<TacOpsEnemyAI> _aliveEnemies = new List<TacOpsEnemyAI>(20);
        private readonly BotSlotRecord[] _botSlots = new BotSlotRecord[TacOpsMatchSettings.MaxBotCount];
        private readonly HashSet<int> _processedKillFeedIds = new HashSet<int>();
        private readonly List<SpawnNodeCandidate> _spawnCandidates = new List<SpawnNodeCandidate>(40);
        private readonly Dictionary<EnemyRole, EnemyArchetypeSO> _runtimeFallbackArchetypes = new Dictionary<EnemyRole, EnemyArchetypeSO>(4);
        private readonly GunfireSample[] _gunfireRingBuffer = new GunfireSample[GunfireBufferCapacity];

        private Transform _playerSpawnPoint;
        private TacOpsPlayerMotor _playerMotor;
        private WaveStatus _currentStatus;
        private Coroutine _arenaCoroutine;
        private bool _arenaRunning;
        private bool _slotsInitialized;
        private int _gunfireWriteCursor;
        private float _arenaElapsedSeconds;

        public WaveStatus CurrentWaveStatus => _currentStatus;
        public bool IsCampaignRunning => _arenaRunning;
        public Transform EnemyContainer => enemyContainer;

        /// <summary>
        /// Resolves the scene-wired enemy prefab and archetype for a given role so secondary tactical
        /// directors (such as Killhouse Tactical Clear) reuse exact baked enemy prefabs across all 3 maps.
        /// </summary>
        public bool TryResolveEnemyAssets(EnemyRole role, out GameObject prefab, out EnemyArchetypeSO archetype)
        {
            archetype = ResolveArchetype(role);
            prefab = ResolvePrefab(role, archetype);
            return prefab != null;
        }

        /// <summary>
        /// Copies all discovered scene spawn &amp; cover candidate coordinates for tactical placement fallback.
        /// </summary>
        public void CopySpawnCandidatePositions(List<Vector3> output)
        {
            if (output == null)
            {
                return;
            }

            if (_spawnCandidates.Count == 0)
            {
                RebuildSpawnCandidatePool();
            }

            output.Clear();
            for (int i = 0; i < _spawnCandidates.Count; i++)
            {
                output.Add(_spawnCandidates[i].Position);
            }
        }
        public int ActiveSlotCount
        {
            get
            {
                if (!_slotsInitialized)
                {
                    return TacOpsMatchSettings.BotCount;
                }
                int count = 0;
                int target = TacOpsMatchSettings.BotCount;
                for (int i = 0; i < _botSlots.Length; i++)
                {
                    BotSlotRecord s = _botSlots[i];
                    if (s.SlotId <= target || s.IsActiveInRoster || s.IsAlive || s.Kills > 0 || s.Deaths > 0)
                    {
                        count++;
                    }
                }
                return count;
            }
        }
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
            InitializeBotSlotsForMatch();

            _arenaElapsedSeconds = 0f;
            _arenaRunning = true;
            _arenaCoroutine = StartCoroutine(FfaArenaRoutine());
        }

        /// <summary>
        /// Stops spawning new bots when an FFA match reaches its kill target or time limit,
        /// while preserving all final bot standings for the After-Action screen and scoreboard.
        /// </summary>
        public void HaltSpawnsForMatchEnd()
        {
            if (_arenaCoroutine != null)
            {
                StopCoroutine(_arenaCoroutine);
                _arenaCoroutine = null;
            }

            _arenaRunning = false;
            for (int i = 0; i < _botSlots.Length; i++)
            {
                _botSlots[i].HasPendingRespawn = false;
            }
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
            _processedKillFeedIds.Clear();
            ClearBotSlotRuntimeUnits();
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
            out Quaternion safeRotation,
            bool preferElevation = false)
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
                float losPenalty = ComputeDirectLosThreatPenalty(pos, excludeActor, out int losThreatCount);
                float smallJitter = UnityEngine.Random.Range(0f, 1.65f);

                // Strict 0-LOS + >= 10m spawn protection tiers (solves frame-1 window crossfire spawn traps):
                // Tier A: 0 direct LOS threats AND >= 10m from every living combatant -> +300 safety priority.
                // Tier B: 0 direct LOS threats (< 10m fallback) -> +140 priority.
                // Any candidate < 10m or exposed to direct LOS receives steep escalating penalties.
                float safetyTierBonus = 0f;
                if (losThreatCount == 0 && minDistActors >= 10.0f)
                {
                    safetyTierBonus = 300f;
                }
                else if (losThreatCount == 0)
                {
                    safetyTierBonus = 140f;
                }

                float closeProximityPenalty = minDistActors < 10.0f
                    ? 95f + (10.0f - minDistActors) * 20f
                    : 0f;

                float score = safetyTierBonus
                    + (Mathf.Min(minDistActors, 38f) * 1.55f)
                    + (Mathf.Min(minDistGunfire, 38f) * 1.15f)
                    - losPenalty
                    - closeProximityPenalty
                    + smallJitter;

                // Slight tie-breaker favoring dedicated arena spawn nodes over cover fallback nodes
                // In a pair the other shooter is friendly. Prefer the same lane, with room to move.
                if (!forPlayer && excludeActor != null)
                {
                    float separation = Vector3.Distance(pos, excludeActor.position);
                    if (separation < 3f) continue;
                    if (minDistActors >= 10f && losThreatCount == 0)
                    {
                        score += Mathf.Clamp(160f - Mathf.Abs(separation - 7f) * 9f, 0f, 160f);
                    }
                }
                if (preferElevation && pos.y > 1.8f && minDistActors >= 12f && losThreatCount == 0)
                    score += 115f;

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

            // Sparse maps can have no authored spawn in the teammate's lane. Only use a
            // nearby floor sample if the whole approach is navigable and unseen by opponents.
            if (!forPlayer && excludeActor != null &&
                (excludeActor.position - bestGroundedPos).sqrMagnitude > 16f * 16f)
            {
                Vector3 origin = excludeActor.position;
                for (int i = 0; i < 8; ++i)
                {
                    Vector3 offset = Quaternion.Euler(0f, 45f * i, 0f) * -excludeActor.forward * 6.5f;
                    if (!NavMesh.SamplePosition(origin + offset, out var floor, 1.45f, NavMesh.AllAreas) ||
                        NavMesh.Raycast(origin, floor.position, out _, NavMesh.AllAreas) ||
                        !ValidatePlayerStandingClearance(floor.position) ||
                        ComputeMinDistanceToLivingActors(floor.position, excludeActor) < 12f ||
                        ComputeMinDistanceToRecentGunfire(floor.position) < 10f) continue;
                    ComputeDirectLosThreatPenalty(floor.position, excludeActor, out int threats);
                    if (threats != 0) continue;
                    safePosition = floor.position;
                    safeRotation = ResolveSafeFacingRotation(safePosition, excludeActor.rotation);
                    return true;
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

            // Populate initial persistent FFA bot slots (01..BotCount) smoothly across the safest distributed nodes
            for (int slotIdx = 0; slotIdx < initialTarget && slotIdx < _botSlots.Length && _arenaRunning; slotIdx++)
            {
                while (_arenaRunning && !IsPlayingState())
                {
                    yield return null;
                }

                if (!_arenaRunning)
                {
                    yield break;
                }

                if (slotIdx < TacOpsMatchSettings.BotCount && !_botSlots[slotIdx].IsAlive)
                {
                    SpawnFfaBotForSlot(slotIdx, grantInvulnerability: true);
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

            // Continuous FFA brawl slot maintenance loop (reuses fixed bot slot IDs 01..16 across respawns!)
            while (_arenaRunning)
            {
                if (!IsPlayingState())
                {
                    yield return null;
                    continue;
                }

                _arenaElapsedSeconds += Time.deltaTime;
                PruneNullAliveEntries(queueReplacements: true);

                int targetBots = Mathf.Clamp(TacOpsMatchSettings.BotCount, TacOpsMatchSettings.MinBotCount, _botSlots.Length);
                float now = Time.time;

                for (int i = 0; i < _botSlots.Length; i++)
                {
                    if (i < targetBots)
                    {
                        _botSlots[i].IsActiveInRoster = true;
                        if (!_botSlots[i].IsAlive && !_botSlots[i].HasPendingRespawn)
                        {
                            _botSlots[i].HasPendingRespawn = true;
                            _botSlots[i].RespawnReadyTime = now + 0.15f;
                        }
                    }
                    else
                    {
                        // Do not respawn excess slots above BotCount, preserving already-earned standings rows
                        _botSlots[i].HasPendingRespawn = false;
                    }
                }

                // Process at most 1 expired bot slot respawn per frame for smooth frame pacing
                bool spawnedAny = false;
                for (int i = 0; i < targetBots; i++)
                {
                    if (_botSlots[i].IsAlive || !_botSlots[i].HasPendingRespawn)
                    {
                        continue;
                    }

                    if (now >= _botSlots[i].RespawnReadyTime)
                    {
                        _botSlots[i].HasPendingRespawn = false;
                        if (SpawnFfaBotForSlot(i, grantInvulnerability: true))
                        {
                            spawnedAny = true;
                        }
                        else
                        {
                            // Retry cleanly in 1.0s if spawn failed temporarily
                            _botSlots[i].HasPendingRespawn = true;
                            _botSlots[i].RespawnReadyTime = now + 1.0f;
                        }
                        break;
                    }
                }

                if (spawnedAny)
                {
                    BroadcastArenaStatus();
                }

                yield return null;
            }
        }

        private void InitializeBotSlotsForMatch()
        {
            _rivalSlot = 0;
            _rivalUntil = 0f;
            _processedKillFeedIds.Clear();
            bool economyMode = !TacOpsMatchSettings.IsFullArsenalUnlocked && !TacOpsMatchSettings.IsKillhouseClearMode;
            int targetBots = Mathf.Clamp(TacOpsMatchSettings.BotCount, TacOpsMatchSettings.MinBotCount, _botSlots.Length);
            for (int i = 0; i < _botSlots.Length; i++)
            {
                int slotId = i + 1;
                EnemyRole role = FfaRoleCycle[i % FfaRoleCycle.Length];
                _botSlots[i] = new BotSlotRecord
                {
                    SlotId = slotId,
                    Role = role,
                    CurrentWeaponId = economyMode ? WeaponId.M1911 : TacOpsEnemyPresets.PickVariedBotWeapon(role, slotId),
                    Credits = 300,
                    PurchasedBodyArmor = 0f,
                    PurchasedHelmetArmor = 0f,
                    Kills = 0,
                    Deaths = 0,
                    Score = 0,
                    RespawnCount = 0,
                    IsActiveInRoster = i < targetBots,
                    IsAlive = false,
                    HasPendingRespawn = false,
                    RespawnReadyTime = 0f,
                    ActiveUnit = null
                };
            }
            _slotsInitialized = true;
        }

        private void ClearBotSlotRuntimeUnits()
        {
            for (int i = 0; i < _botSlots.Length; i++)
            {
                _botSlots[i].IsAlive = false;
                _botSlots[i].HasPendingRespawn = false;
                _botSlots[i].RespawnReadyTime = 0f;
                _botSlots[i].ActiveUnit = null;
            }
        }

        private bool SpawnFfaBotForSlot(int slotIndex, bool grantInvulnerability)
        {
            if (slotIndex < 0 || slotIndex >= _botSlots.Length)
            {
                return false;
            }

            if (!_slotsInitialized)
            {
                InitializeBotSlotsForMatch();
            }

            BotSlotRecord slot = _botSlots[slotIndex];
            bool economyMode = !TacOpsMatchSettings.IsFullArsenalUnlocked && !TacOpsMatchSettings.IsKillhouseClearMode;

            // Enforce simultaneous HeavyGunner cap (0 on early Economy start; max 1-2 later/Full Arsenal)
            int activeHeavyCount = CountAliveRole(EnemyRole.HeavyGunner);
            int maxAllowedHeavies;
            if (economyMode)
            {
                maxAllowedHeavies = _arenaElapsedSeconds < 95f
                    ? 0
                    : (TacOpsMatchSettings.BotCount >= 14 && _arenaElapsedSeconds >= 135f ? 2 : 1);
            }
            else
            {
                maxAllowedHeavies = TacOpsMatchSettings.BotCount >= 12 ? 2 : 1;
            }

            EnemyRole effectiveRole = slot.Role;
            bool allowHeavyTier = activeHeavyCount < maxAllowedHeavies;
            if (effectiveRole == EnemyRole.HeavyGunner && !allowHeavyTier)
            {
                effectiveRole = EnemyRole.Rifleman;
            }

            EnemyArchetypeSO arch = ResolveArchetype(effectiveRole);
            GameObject prefab = ResolvePrefab(effectiveRole, arch);

            if (prefab == null)
            {
                Debug.LogError($"[TacOpsWaveDirector] Missing enemy prefab for role {effectiveRole}! Assign archetype or fallback prefab in scene.", this);
                return false;
            }

            TacOpsEnemyAI teammate = null;
            if (TacOpsMatchSettings.BotCount >= 5 && (slot.SlotId == 4 || slot.SlotId == 5))
                teammate = _botSlots[slot.SlotId == 4 ? 4 : 3].ActiveUnit;
            Transform partner = teammate != null && teammate.IsAlive ? teammate.transform : null;
            TrySelectSafestSpawn(false, partner, out Vector3 spawnPos, out Quaternion spawnRot,
                preferElevation: slot.SlotId == 7 && (!economyMode || slot.CurrentWeaponId == WeaponId.SR7));

            GameObject instance = Instantiate(prefab, spawnPos, spawnRot, enemyContainer);
            instance.name = $"Bot_{effectiveRole}_{slot.SlotId:00}";

            TacOpsEnemyAI ai = instance.GetComponent<TacOpsEnemyAI>();
            if (ai == null)
            {
                ai = instance.AddComponent<TacOpsEnemyAI>();
            }

            _aliveEnemies.Add(ai);
            ai.PrepareArena(slot.History, slot.SlotId == _rivalSlot && Time.time < _rivalUntil);
            if (economyMode)
            {
                TacOpsEnemyPresets.ResolveBotEconomyLoadout(
                    effectiveRole,
                    slot.SlotId,
                    _arenaElapsedSeconds,
                    allowHeavyTier,
                    ref slot.Credits,
                    ref slot.CurrentWeaponId,
                    ref slot.PurchasedBodyArmor,
                    ref slot.PurchasedHelmetArmor);

                // In Economy Buy mode, every combatant deploys on fair 100 HP baseline (115 HP max for late Heavy with full plates)
                float fairHp = (effectiveRole == EnemyRole.HeavyGunner && slot.PurchasedBodyArmor >= 99f) ? 115f : 100f;
                ai.Initialize(
                    arch,
                    squadCoordinator,
                    playerTransform,
                    HandleEnemyKilled,
                    slot.SlotId,
                    slot.RespawnCount,
                    weaponOverride: slot.CurrentWeaponId,
                    bodyArmorOverride: slot.PurchasedBodyArmor,
                    helmetArmorOverride: slot.PurchasedHelmetArmor,
                    maxHealthOverride: fairHp);
            }
            else
            {
                // Full arsenal has a dedicated marksman. Economy still pays for its upgrades.
                WeaponId loadout = slot.SlotId == 7 ? WeaponId.SR7 :
                    (slot.SlotId == 4 && TacOpsMatchSettings.BotCount >= 5 ? WeaponId.MP7 : WeaponId.None);
                ai.Initialize(arch, squadCoordinator, playerTransform, HandleEnemyKilled, slot.SlotId, slot.RespawnCount, loadout);
            }
            if (grantInvulnerability)
            {
                ai.GrantSpawnInvulnerability(TacOpsMatchSettings.BotSpawnInvulnSeconds);
            }

            slot.ActiveUnit = ai;
            slot.IsAlive = true;
            slot.IsActiveInRoster = true;
            slot.HasPendingRespawn = false;
            slot.CurrentWeaponId = ai.EquippedWeaponId;
            slot.RespawnCount++;
            _botSlots[slotIndex] = slot;
            return true;
        }

        /// <summary>
        /// Idempotently credits bot-vs-bot kills and victim bot deaths from a KillFeedEntry.
        /// Safe to invoke from both TacOpsGameLoop (on event) and TacOpsWaveDirector (on death callback).
        /// Returns the killer bot's updated kill total (or 0 if the killer was the Player or environment).
        /// </summary>
        public int RecordBotKillFromFeed(in KillFeedEntry entry)
        {
            if (!_slotsInitialized)
            {
                return 0;
            }

            bool isNewEvent = entry.Id <= 0 || _processedKillFeedIds.Add(entry.Id);
            if (!isNewEvent)
            {
                int existingKillerIdx = ResolveBotSlotIndex(entry.KillerSlotId, entry.KillerName);
                return existingKillerIdx >= 0 ? _botSlots[existingKillerIdx].Kills : 0;
            }

            int victimIdx = ResolveBotSlotIndex(entry.VictimSlotId, entry.VictimName);
            if (victimIdx >= 0)
            {
                _botSlots[victimIdx].Deaths++;
                // Curbed eco catch-up stipend ($45, capped to prevent feeding deaths into heavy rifles)
                if (_botSlots[victimIdx].Credits < 900)
                {
                    _botSlots[victimIdx].Credits += 45;
                }
                _botSlots[victimIdx].IsAlive = false;
                _botSlots[victimIdx].ActiveUnit = null;
            }

            // Player-attributed kills carry ScoreAwarded > 0 and are tallied directly by TacOpsGameLoop.
            if (entry.ScoreAwarded > 0)
            {
                return 0;
            }

            int killerIdx = ResolveBotSlotIndex(entry.KillerSlotId, entry.KillerName);
            if (killerIdx >= 0 && killerIdx != victimIdx)
            {
                int scorePoints = entry.IsHeadshot ? 350 : ((entry.IsExplosive || entry.IsMelee) ? 300 : 250);
                // Curb bot-vs-bot runaway kill credits (~50% of scoreboard score) so bots never sprint to $2100 MG-55 early
                int creditGain = entry.IsHeadshot ? 155 : ((entry.IsExplosive || entry.IsMelee) ? 135 : 120);
                _botSlots[killerIdx].Kills++;
                _botSlots[killerIdx].Score += scorePoints;
                _botSlots[killerIdx].Credits += creditGain;
                _botSlots[killerIdx].IsActiveInRoster = true;
                return _botSlots[killerIdx].Kills;
            }

            return 0;
        }

        /// <summary>
        /// Credits the persistent bot slot that eliminated the player and returns that bot's updated kill count.
        /// </summary>
        public int RecordBotKilledPlayer(int killerSlotId, string killerCallsign, bool isHeadshot, bool isExplosive)
        {
            if (!_slotsInitialized)
            {
                return 0;
            }

            int killerIdx = ResolveBotSlotIndex(killerSlotId, killerCallsign);
            if (killerIdx < 0)
            {
                return 0;
            }
            SettleRival(killerIdx + 1, 0);

            int scorePoints = isHeadshot ? 350 : (isExplosive ? 300 : 250);
            int creditGain = isHeadshot ? 225 : (isExplosive ? 200 : 180);
            _botSlots[killerIdx].Kills++;
            _botSlots[killerIdx].Score += scorePoints;
            _botSlots[killerIdx].Credits += creditGain;
            _botSlots[killerIdx].IsActiveInRoster = true;
            return _botSlots[killerIdx].Kills;
        }

        /// <summary>
        /// Looks up a persistent bot slot (1..16) from a localized callsign string such as "突击兵-01".
        /// </summary>
        public bool TryGetBotSlotByCallsign(string callsign, out int slotId)
        {
            slotId = -1;
            int idx = ResolveBotSlotIndex(-1, callsign);
            if (idx >= 0)
            {
                slotId = _botSlots[idx].SlotId;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Appends all active persistent bot standings rows (unsorted) into <paramref name="output"/>.
        /// </summary>
        public void CopyBotStandings(List<FfaStandingEntry> output)
        {
            if (output == null)
            {
                return;
            }

            if (!_slotsInitialized)
            {
                InitializeBotSlotsForMatch();
            }

            int targetBots = Mathf.Clamp(TacOpsMatchSettings.BotCount, TacOpsMatchSettings.MinBotCount, _botSlots.Length);
            for (int i = 0; i < _botSlots.Length; i++)
            {
                BotSlotRecord s = _botSlots[i];
                if (!(i < targetBots || s.IsActiveInRoster || s.IsAlive || s.Kills > 0 || s.Deaths > 0))
                {
                    continue;
                }

                bool aliveNow = s.IsAlive && s.ActiveUnit != null && s.ActiveUnit.IsAlive;
                WeaponId weap = aliveNow ? s.ActiveUnit.EquippedWeaponId : s.CurrentWeaponId;
                output.Add(new FfaStandingEntry
                {
                    SlotId = s.SlotId,
                    Callsign = SlotName(in s),
                    IsPlayer = false,
                    IsAlive = aliveNow,
                    Role = s.Role,
                    CurrentWeaponId = weap,
                    Kills = s.Kills,
                    Deaths = s.Deaths,
                    Score = s.Score,
                    Rank = 0
                });
            }
        }

        private string SlotName(in BotSlotRecord slot)
        {
            if (slot.ActiveUnit != null) return slot.ActiveUnit.Callsign;
            return TacOpsEnemyAI.ArenaName(slot.Role, slot.SlotId,
                slot.SlotId == _rivalSlot && Time.time < _rivalUntil, slot.CurrentWeaponId);
        }

        private int ResolveBotSlotIndex(int explicitSlotId, string callsign)
        {
            if (explicitSlotId >= 1 && explicitSlotId <= _botSlots.Length)
            {
                return explicitSlotId - 1;
            }

            if (string.IsNullOrEmpty(callsign) || string.Equals(callsign, "OPERATOR", StringComparison.OrdinalIgnoreCase))
            {
                return -1;
            }

            int dashIdx = callsign.LastIndexOf('-');
            if (dashIdx >= 0 && dashIdx + 1 < callsign.Length)
            {
                if (int.TryParse(callsign.Substring(dashIdx + 1), out int parsedSlot)
                    && parsedSlot >= 1
                    && parsedSlot <= _botSlots.Length)
                {
                    return parsedSlot - 1;
                }
            }

            for (int i = 0; i < _botSlots.Length; i++)
            {
                if (string.Equals(SlotName(in _botSlots[i]), callsign, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        internal void SettleRival(int slot, int victim)
        {
            if (!_slotsInitialized || slot < 1 || slot > _botSlots.Length) return;
            ref var bot = ref _botSlots[slot - 1];
            if (bot.History.Opponent != victim) return;
            bot.History = default;
            bot.ActiveUnit?.ResolveRevenge();
            if (slot == _rivalSlot) _rivalSlot = 0;
        }

        private void HandleEnemyKilled(TacOpsEnemyAI killedUnit, KillFeedEntry entry)
        {
            _aliveEnemies.Remove(killedUnit);

            if (entry.Id > 0)
            {
                RecordBotKillFromFeed(in entry);
            }

            int slotId = killedUnit != null ? killedUnit.BotSlotId : entry.VictimSlotId;
            if (slotId >= 1 && slotId <= _botSlots.Length)
            {
                int idx = slotId - 1;
                _botSlots[idx].IsAlive = false;
                if (killedUnit != null) _botSlots[idx].History.Patterns = killedUnit.LearnedPatterns;
                ref var memory = ref _botSlots[idx].History;
                int player = killedUnit ? killedUnit.DefeatedBy : -1;
                bool reserved = _rivalSlot == slotId && Time.time < _rivalUntil;
                if (player >= 0 && (!reserved || player == memory.Opponent))
                {
                    memory.Remember(killedUnit.transform.position, killedUnit.FatalSource, Time.time, slotId, player);
                    killedUnit.KeepExample(ref memory, Time.time);
                    memory.Exit = killedUnit.LastHarborExit();
                    if (memory.Losses >= 2 && (_rivalSlot == 0 || _rivalSlot == slotId || Time.time >= _rivalUntil))
                    {
                        _rivalSlot = slotId;
                        _rivalUntil = Time.time + 75f;
                    }
                }
                if (_botSlots[idx].ActiveUnit == killedUnit)
                {
                    _botSlots[idx].ActiveUnit = null;
                }

                if (_arenaRunning && idx < TacOpsMatchSettings.BotCount)
                {
                    _botSlots[idx].HasPendingRespawn = true;
                    _botSlots[idx].RespawnReadyTime = Time.time + TacOpsMatchSettings.RespawnSeconds;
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

        private int CountAliveRole(EnemyRole role)
        {
            int count = 0;
            for (int i = 0; i < _aliveEnemies.Count; i++)
            {
                TacOpsEnemyAI bot = _aliveEnemies[i];
                if (bot != null && bot.IsAlive && bot.Role == role)
                {
                    count++;
                }
            }
            return count;
        }

        private float ComputeDirectLosThreatPenalty(Vector3 candidatePos, Transform excludeActor, out int losThreats)
        {
            Vector3 candidateEye = candidatePos + Vector3.up * 1.55f;
            float penalty = 0f;
            losThreats = 0;

            if (playerTransform != null && playerTransform != excludeActor && (_playerMotor == null || _playerMotor.IsAlive))
            {
                Vector3 playerEye = playerTransform.position + Vector3.up * 1.55f;
                float dist = Vector3.Distance(candidateEye, playerEye);
                if (dist < 10.0f)
                {
                    penalty += 60f + (10.0f - dist) * 14f;
                }
                if (dist <= 56f && !Physics.Linecast(candidateEye, playerEye, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    losThreats++;
                    penalty += losThreats == 1 ? 160f : 80f;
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
                if (dist < 10.0f)
                {
                    penalty += 50f + (10.0f - dist) * 12f;
                }
                if (dist <= 56f && !Physics.Linecast(candidateEye, botEye, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                {
                    losThreats++;
                    penalty += losThreats == 1 ? 160f : 80f;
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
            if (weapon == WeaponId.M4A1
                || weapon == WeaponId.MP7
                || weapon == WeaponId.M1911
                || weapon == WeaponId.M870
                || weapon == WeaponId.HC50
                || weapon == WeaponId.KR76
                || weapon == WeaponId.MG55
                || weapon == WeaponId.SR7)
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
            int targetBots = TacOpsMatchSettings.BotCount;
            for (int i = _aliveEnemies.Count - 1; i >= 0; i--)
            {
                TacOpsEnemyAI unit = _aliveEnemies[i];
                if (unit == null || !unit.IsAlive)
                {
                    _aliveEnemies.RemoveAt(i);
                    changed = true;
                }
            }

            if (_slotsInitialized)
            {
                for (int i = 0; i < _botSlots.Length; i++)
                {
                    if (_botSlots[i].IsAlive && (_botSlots[i].ActiveUnit == null || !_botSlots[i].ActiveUnit.IsAlive))
                    {
                        _botSlots[i].IsAlive = false;
                        _botSlots[i].ActiveUnit = null;
                        changed = true;
                        if (queueReplacements && _arenaRunning && i < targetBots && !_botSlots[i].HasPendingRespawn)
                        {
                            _botSlots[i].HasPendingRespawn = true;
                            _botSlots[i].RespawnReadyTime = Time.time + TacOpsMatchSettings.RespawnSeconds;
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

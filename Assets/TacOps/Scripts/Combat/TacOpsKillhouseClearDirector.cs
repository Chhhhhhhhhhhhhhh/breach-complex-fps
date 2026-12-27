using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using TacOps.AI;
using TacOps.Contracts;
using TacOps.Destruction;
using TacOps.UI;

namespace TacOps.Combat
{
    /// <summary>
    /// Tactical CQB Breach Time-Trial Director for the Killhouse Tactical Clear mode across all 3 maps
    /// (BreachHouse, HarborDepot, Killhouse_Main).
    /// - Populates structured room/sector pockets with non-respawning tactical hostiles + high-vis No-Shoot hostages.
    /// - Tracks millisecond raw time, -1.5s headshot bonuses, -1.0s soft-wall/door breach bonuses, +5.0s hostage penalties.
    /// - Triggers sector-clear split checkpoints (SoundEventId.SplitCheckpoint) and finishes the instant the last hostile drops.
    /// - Awards S/A/B/C/D ratings vs per-map par times (S demands zero hostage hits) and persists atomic per-map KillhouseClearBest.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsKillhouseClearDirector : MonoBehaviour
    {
        public const float HeadshotTimeBonusSeconds = 1.5f;
        public const float BreachTimeBonusSeconds = 1.0f;
        public const float HostagePenaltyTimeSeconds = 5.0f;

        private const string PrefPrefixClearBest = "TacOps_KillhouseClearBest_v1_";

        private readonly struct HostileSlotSpec
        {
            public readonly Vector3 Position;
            public readonly float FacingYaw;
            public readonly EnemyRole Role;
            public readonly WeaponId Weapon;

            public HostileSlotSpec(Vector3 position, float facingYaw, EnemyRole role, WeaponId weapon)
            {
                Position = position;
                FacingYaw = facingYaw;
                Role = role;
                Weapon = weapon;
            }
        }

        private readonly struct HostageSlotSpec
        {
            public readonly Vector3 Position;
            public readonly float FacingYaw;

            public HostageSlotSpec(Vector3 position, float facingYaw)
            {
                Position = position;
                FacingYaw = facingYaw;
            }
        }

        private sealed class SectorSpec
        {
            public string NameZh;
            public string NameEn;
            public HostileSlotSpec[] Hostiles;
            public HostageSlotSpec[] Hostages;
        }

        private sealed class MapCourseSpec
        {
            public float ParS;
            public float ParA;
            public float ParB;
            public float ParC;
            public SectorSpec[] Sectors;
        }

        private readonly List<TacOpsEnemyAI> _activeHostiles = new List<TacOpsEnemyAI>(20);
        private readonly List<TacOpsHostageTarget> _activeHostages = new List<TacOpsHostageTarget>(8);
        private readonly List<Vector3> _fallbackSpawnPool = new List<Vector3>(96);
        private readonly List<Vector3> _usedSpawnPoints = new List<Vector3>(32);
        private NavMeshPath _navPathScratch;

        private void Awake()
        {
            // Native navigation handles must be allocated on the Unity main thread.
            _navPathScratch = new NavMeshPath();
        }

        private readonly List<TacOpsDestructibleWall> _trackedWalls = new List<TacOpsDestructibleWall>(24);
        private readonly List<bool> _wallBreachedFlags = new List<bool>(24);
        private readonly List<TacOpsDestructibleDoor> _trackedDoors = new List<TacOpsDestructibleDoor>(16);
        private readonly List<bool> _doorBreachedFlags = new List<bool>(16);

        private int[] _sectorRemaining = Array.Empty<int>();
        private bool[] _sectorCleared = Array.Empty<bool>();
        private SectorSpec[] _activeSectors = Array.Empty<SectorSpec>();

        private TacOpsWaveDirector _waveDirector;
        private TacOpsSquadCoordinator _squadCoordinator;
        private Transform _playerTransform;
        private Transform _runtimeRoot;
        private Action<KillhouseClearCompletedEvent> _onRunCompletedCallback;

        private string _activeSceneName;
        private bool _isActive;
        private bool _isCompleted;
        private int _hostilesTotal;
        private int _hostilesRemaining;
        private int _roomsTotal;
        private int _roomsCleared;
        private int _hostagesTotal;
        private int _hostagesIntact;
        private int _hostagePenalties;
        private int _headshotCount;
        private int _breachCount;
        private int _currentScore;
        private float _rawElapsedSeconds;
        private float _timeBonusSeconds;
        private float _timePenaltySeconds;
        private float _parS = 52f;
        private float _parA = 72f;
        private float _parB = 98f;
        private float _parC = 130f;
        private float _lastSplitSeconds;
        private string _lastSplitLabel = string.Empty;
        private float _nextHudBroadcastTime;
        private float _nextBreachPollTime;

        public bool IsActive => _isActive;
        public bool IsCompleted => _isCompleted;
        public float RawElapsedSeconds => _rawElapsedSeconds;
        public float NetTimeSeconds => ComputeNetTime(_rawElapsedSeconds, _timeBonusSeconds, _timePenaltySeconds);
        public int HostilesRemaining => _hostilesRemaining;
        public int HostilesTotal => _hostilesTotal;
        public KillhouseClearSnapshot CurrentSnapshot => BuildSnapshot();

        private void OnDestroy()
        {
            StopAndCleanup();
        }

        private void Update()
        {
            if (!_isActive || _isCompleted)
            {
                return;
            }

            IGameLoopController loop = TacOpsServices.GameLoop;
            if (loop != null && loop.CurrentState != GameState.Playing)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                _rawElapsedSeconds += dt;
            }

            if (Time.time >= _nextBreachPollTime)
            {
                _nextBreachPollTime = Time.time + 0.10f;
                PollDestructibleBreaches();
            }

            if (Time.unscaledTime >= _nextHudBroadcastTime)
            {
                _nextHudBroadcastTime = Time.unscaledTime + 0.04f;
                BroadcastHudNow();
            }
        }

        public void StartClearRun(
            TacOpsWaveDirector waveDirector,
            TacOpsSquadCoordinator coordinator,
            Transform playerTransform,
            Action<KillhouseClearCompletedEvent> onRunCompletedCallback)
        {
            StopAndCleanup();

            _waveDirector = waveDirector;
            _squadCoordinator = coordinator != null ? coordinator : TacOpsSquadCoordinator.Instance;
            _playerTransform = playerTransform;
            _onRunCompletedCallback = onRunCompletedCallback;
            _activeSceneName = NormalizeSceneKey(SceneManager.GetActiveScene().name);

            // Reset destructibles so every timed clear begins with intact soft walls and breach doors!
            TacOpsDestructibleWall.ResetAllWalls();
            TacOpsDestructibleDoor.ResetAllDoors();
            TacOpsBreakableGlass.ResetAllGlass();
            TacOpsExplosiveBarrel.ResetAllBarrels();
            TacOpsEnemyAI.ResetBotSerialCounter();

            if (_squadCoordinator != null)
            {
                _squadCoordinator.ResetSquad();
                _squadCoordinator.RefreshCoverPoints();
            }

            CacheTrackedBreachSurfaces();

            _fallbackSpawnPool.Clear();
            if (_waveDirector != null)
            {
                _waveDirector.CopySpawnCandidatePositions(_fallbackSpawnPool);
            }
            TacOpsCoverPoint[] sceneCoverPoints = FindObjectsByType<TacOpsCoverPoint>();
            for (int i = 0; i < sceneCoverPoints.Length; i++)
            {
                if (sceneCoverPoints[i] != null)
                {
                    _fallbackSpawnPool.Add(sceneCoverPoints[i].transform.position);
                }
            }
            _usedSpawnPoints.Clear();

            MapCourseSpec course = BuildCourseForScene(_activeSceneName);
            _parS = course.ParS;
            _parA = course.ParA;
            _parB = course.ParB;
            _parC = course.ParC;
            _activeSectors = course.Sectors ?? Array.Empty<SectorSpec>();
            _roomsTotal = _activeSectors.Length;
            _roomsCleared = 0;
            _sectorRemaining = new int[_roomsTotal];
            _sectorCleared = new bool[_roomsTotal];

            _hostilesTotal = 0;
            _hostilesRemaining = 0;
            _hostagesTotal = 0;
            _hostagesIntact = 0;
            _hostagePenalties = 0;
            _headshotCount = 0;
            _breachCount = 0;
            _currentScore = 0;
            _rawElapsedSeconds = 0f;
            _timeBonusSeconds = 0f;
            _timePenaltySeconds = 0f;
            _lastSplitSeconds = 0f;
            _lastSplitLabel = string.Empty;
            _isCompleted = false;

            GameObject containerGo = new GameObject("KillhouseClear_RuntimeEntities");
            _runtimeRoot = containerGo.transform;

            int botSlotCursor = 1;
            Vector3 playerRefPos = _playerTransform != null ? _playerTransform.position : Vector3.zero;
            if (NavMesh.SamplePosition(playerRefPos, out NavMeshHit playerOriginHit, 3.5f, NavMesh.AllAreas))
            {
                playerRefPos = playerOriginHit.position;
            }

            for (int s = 0; s < _activeSectors.Length; s++)
            {
                SectorSpec sector = _activeSectors[s];
                if (sector == null)
                {
                    continue;
                }

                if (sector.Hostiles != null)
                {
                    for (int h = 0; h < sector.Hostiles.Length; h++)
                    {
                        HostileSlotSpec spec = sector.Hostiles[h];
                        if (SpawnSectorHostile(spec, s, botSlotCursor, playerRefPos))
                        {
                            botSlotCursor++;
                            _sectorRemaining[s]++;
                            _hostilesTotal++;
                            _hostilesRemaining++;
                        }
                    }
                }

                if (sector.Hostages != null)
                {
                    for (int g = 0; g < sector.Hostages.Length; g++)
                    {
                        HostageSlotSpec hSpec = sector.Hostages[g];
                        if (SpawnSectorHostage(hSpec, s, playerRefPos))
                        {
                            _hostagesTotal++;
                            _hostagesIntact++;
                        }
                    }
                }

                if (_sectorRemaining[s] == 0)
                {
                    _sectorCleared[s] = true;
                    _roomsCleared++;
                }
            }

            _isActive = true;
            _nextHudBroadcastTime = Time.unscaledTime;
            _nextBreachPollTime = Time.time + 0.10f;

            TacOpsServices.Audio?.PlayUI(SoundEventId.WaveStart, 0.85f);
            BroadcastHudNow();
            BroadcastWaveStatusBridge();
        }

        public void StopAndCleanup()
        {
            _isActive = false;
            _isCompleted = false;

            for (int i = _activeHostiles.Count - 1; i >= 0; i--)
            {
                if (_activeHostiles[i] != null)
                {
                    Destroy(_activeHostiles[i].gameObject);
                }
            }
            _activeHostiles.Clear();

            for (int i = _activeHostages.Count - 1; i >= 0; i--)
            {
                if (_activeHostages[i] != null)
                {
                    Destroy(_activeHostages[i].gameObject);
                }
            }
            _activeHostages.Clear();

            if (_runtimeRoot != null)
            {
                Destroy(_runtimeRoot.gameObject);
                _runtimeRoot = null;
            }

            _trackedWalls.Clear();
            _wallBreachedFlags.Clear();
            _trackedDoors.Clear();
            _doorBreachedFlags.Clear();

            KillhouseClearSnapshot inactive = new KillhouseClearSnapshot
            {
                IsActive = false,
                TargetParSecondsS = _parS,
                TargetParSecondsA = _parA,
                TargetParSecondsB = _parB
            };
            TacOpsEvents.RaiseKillhouseClearHudChanged(in inactive);
        }

        public KillhouseClearCompletedEvent AbortRunOnPlayerDeath(in MatchStats playerStats)
        {
            _isActive = false;
            _isCompleted = true;

            int eliminated = Mathf.Max(0, _hostilesTotal - _hostilesRemaining);
            float netTime = NetTimeSeconds;
            int score = ComputeFinalScore(completed: false, netTime);

            MatchStats finalStats = playerStats;
            finalStats.Mode = GameModeType.KillhouseClear;
            finalStats.Victory = false;
            finalStats.IsDraw = false;
            finalStats.ElapsedSeconds = netTime;
            finalStats.Score = score;

            KillhouseClearCompletedEvent abortEvent = new KillhouseClearCompletedEvent
            {
                MapSceneName = _activeSceneName,
                Completed = false,
                RawElapsedSeconds = _rawElapsedSeconds,
                TimeBonusSeconds = _timeBonusSeconds,
                TimePenaltySeconds = _timePenaltySeconds,
                NetTimeSeconds = netTime,
                HostilesEliminated = eliminated,
                HostilesTotal = _hostilesTotal,
                Headshots = _headshotCount,
                BreachCount = _breachCount,
                HostagesIntact = _hostagesIntact,
                HostagesTotal = _hostagesTotal,
                HostagePenalties = _hostagePenalties,
                TotalScore = score,
                RatingGrade = "D",
                IsNewBestTime = false,
                PlayerStats = finalStats
            };

            BroadcastHudNow();
            return abortEvent;
        }

        public void BroadcastHudNow()
        {
            KillhouseClearSnapshot snapshot = BuildSnapshot();
            TacOpsEvents.RaiseKillhouseClearHudChanged(in snapshot);
        }

        public static KillhouseClearBest LoadPersonalBest(string sceneName)
        {
            string key = NormalizeSceneKey(sceneName);
            string prefKey = PrefPrefixClearBest + key;
            if (!PlayerPrefs.HasKey(prefKey))
            {
                return new KillhouseClearBest
                {
                    SceneName = key,
                    BestGrade = "--"
                };
            }

            string json = PlayerPrefs.GetString(prefKey, string.Empty);
            if (string.IsNullOrEmpty(json))
            {
                return new KillhouseClearBest
                {
                    SceneName = key,
                    BestGrade = "--"
                };
            }

            try
            {
                KillhouseClearBest parsed = JsonUtility.FromJson<KillhouseClearBest>(json);
                parsed.SceneName = key;
                if (string.IsNullOrEmpty(parsed.BestGrade) || parsed.BestNetTimeSeconds <= 0.1f)
                {
                    parsed.BestGrade = "--";
                }
                return parsed;
            }
            catch
            {
                return new KillhouseClearBest
                {
                    SceneName = key,
                    BestGrade = "--"
                };
            }
        }

        public static bool TrySaveAtomicPersonalBest(in KillhouseClearBest candidate)
        {
            if (candidate.BestNetTimeSeconds <= 0.1f || string.IsNullOrEmpty(candidate.BestGrade) || candidate.BestGrade == "--")
            {
                return false;
            }

            string key = NormalizeSceneKey(candidate.SceneName);
            KillhouseClearBest existing = LoadPersonalBest(key);

            bool isBetter = !existing.HasRecord
                || candidate.BestNetTimeSeconds < existing.BestNetTimeSeconds - 0.005f
                || (Mathf.Abs(candidate.BestNetTimeSeconds - existing.BestNetTimeSeconds) <= 0.005f && candidate.BestScore > existing.BestScore);

            if (!isBetter)
            {
                return false;
            }

            KillhouseClearBest toSave = candidate;
            toSave.SceneName = key;
            PlayerPrefs.SetString(PrefPrefixClearBest + key, JsonUtility.ToJson(toSave));
            PlayerPrefs.Save();
            return true;
        }

        public static void GetMapParTimes(string sceneName, out float parS, out float parA, out float parB, out float parC)
        {
            string key = NormalizeSceneKey(sceneName);
            if (key == TacOpsMapCatalog.SummitLineSceneName)
            {
                parS = 66f; parA = 89f; parB = 119f; parC = 155f;
            }
            else if (key == TacOpsMapCatalog.LastFerrySceneName)
            {
                parS = 76f; parA = 102f; parB = 138f; parC = 175f;
            }
            else if (key == TacOpsMapCatalog.BlackoutSceneName)
            {
                parS = 54f; parA = 73f; parB = 100f; parC = 132f;
            }
            else if (TacOpsMapCatalog.IsHarborDepot(key))
            {
                parS = 68f; parA = 92f; parB = 122f; parC = 160f;
            }
            else if (TacOpsMapCatalog.IsKillhouse(key))
            {
                parS = 42f; parA = 58f; parB = 78f; parC = 105f;
            }
            else
            {
                parS = 52f; parA = 72f; parB = 98f; parC = 130f;
            }
        }

        private bool SpawnSectorHostile(HostileSlotSpec spec, int sectorIndex, int slotId, Vector3 playerRefPos)
        {
            if (_waveDirector == null || !_waveDirector.TryResolveEnemyAssets(spec.Role, out GameObject prefab, out EnemyArchetypeSO arch))
            {
                return false;
            }

            Vector3 resolvedPos = ResolveGroundedNavPosition(spec.Position, playerRefPos, minDistFromPlayer: 7.5f, minDistFromUsed: 2.1f);
            Quaternion resolvedRot = Quaternion.Euler(0f, spec.FacingYaw, 0f);

            Transform parent = _runtimeRoot != null ? _runtimeRoot : (_waveDirector.EnemyContainer != null ? _waveDirector.EnemyContainer : transform);
            GameObject instance = Instantiate(prefab, resolvedPos, resolvedRot, parent);
            instance.name = $"ClearHostile_S{sectorIndex + 1:00}_{slotId:00}";

            TacOpsEnemyAI ai = instance.GetComponent<TacOpsEnemyAI>();
            if (ai == null)
            {
                ai = instance.AddComponent<TacOpsEnemyAI>();
            }

            // Crisp tactical CQB durability: Riflemen/Rushers drop cleanly to headshots/bursts without bullet-sponge bloat
            float clearHp = spec.Role == EnemyRole.Commander ? 120f : (spec.Role == EnemyRole.Rusher ? 85f : 100f);
            float clearArmor = spec.Role == EnemyRole.Commander ? 45f : (spec.Role == EnemyRole.Rifleman ? 25f : 0f);

            ai.Initialize(
                arch,
                _squadCoordinator,
                _playerTransform,
                HandleSectorHostileEliminated,
                persistentSlotId: slotId,
                weaponVariationSeed: slotId,
                weaponOverride: spec.Weapon,
                bodyArmorOverride: clearArmor,
                helmetArmorOverride: 0f,
                maxHealthOverride: clearHp);

            ai.ConfigureKillhouseClearDefender(resolvedPos, leashRadius: 8.5f, sectorIndex: sectorIndex);

            _activeHostiles.Add(ai);
            _usedSpawnPoints.Add(resolvedPos);
            return true;
        }

        private bool SpawnSectorHostage(HostageSlotSpec spec, int sectorIndex, Vector3 playerRefPos)
        {
            Vector3 resolvedPos = ResolveGroundedNavPosition(spec.Position, playerRefPos, minDistFromPlayer: 7.0f, minDistFromUsed: 2.3f);
            Quaternion resolvedRot = Quaternion.Euler(0f, spec.FacingYaw, 0f);

            TacOpsHostageTarget hostage = TacOpsHostageTarget.Spawn(
                resolvedPos,
                resolvedRot,
                sectorIndex,
                _runtimeRoot,
                HandleHostageCompromised);

            _activeHostages.Add(hostage);
            _usedSpawnPoints.Add(resolvedPos);
            return true;
        }

        private void HandleSectorHostileEliminated(TacOpsEnemyAI killedUnit, KillFeedEntry entry)
        {
            if (!_isActive || _isCompleted)
            {
                return;
            }

            _activeHostiles.Remove(killedUnit);
            _hostilesRemaining = Mathf.Max(0, _hostilesRemaining - 1);
            _currentScore += 250;

            if (entry.IsHeadshot)
            {
                _headshotCount++;
                _timeBonusSeconds += HeadshotTimeBonusSeconds;
                _currentScore += 150;
                TacOpsEvents.RaiseCombatToast(TacOpsLoc.Format(LocKey.ClearBonusFormat, HeadshotTimeBonusSeconds), 1.4f);
            }

            int sectorIdx = killedUnit != null ? killedUnit.DefenderSectorIndex : -1;
            bool sectorJustCleared = false;
            if (sectorIdx >= 0 && sectorIdx < _sectorRemaining.Length)
            {
                _sectorRemaining[sectorIdx] = Mathf.Max(0, _sectorRemaining[sectorIdx] - 1);
                if (_sectorRemaining[sectorIdx] == 0 && !_sectorCleared[sectorIdx])
                {
                    _sectorCleared[sectorIdx] = true;
                    _roomsCleared++;
                    sectorJustCleared = true;
                    _lastSplitSeconds = NetTimeSeconds;
                    _lastSplitLabel = GetLocalizedSectorName(sectorIdx);
                }
            }

            // Broadcast updated HUD snapshot (with headshot bonus & NetTimeSeconds) BEFORE triggering split toast
            // so TacOpsHudController.HandleModeSplitTriggered formats the exact up-to-date split timestamp.
            BroadcastHudNow();
            BroadcastWaveStatusBridge();

            if (sectorJustCleared)
            {
                TriggerSectorSplitAnnouncement(sectorIdx);
            }

            if (_hostilesRemaining <= 0)
            {
                CompleteClearRun();
            }
        }

        private void HandleHostageCompromised(TacOpsHostageTarget target, DamageInfo info)
        {
            if (!_isActive || _isCompleted)
            {
                return;
            }

            _hostagesIntact = Mathf.Max(0, _hostagesIntact - 1);
            _hostagePenalties++;
            _timePenaltySeconds += HostagePenaltyTimeSeconds;
            _currentScore = Mathf.Max(0, _currentScore - 500);

            TacOpsServices.Audio?.PlayUI(SoundEventId.HostagePenalty, 0.96f);
            TacOpsEvents.RaiseCombatToast(TacOpsLoc.Get(LocKey.ClearHostagePenaltyToast), 2.4f);
            TacOpsEvents.RaiseNotificationBanner(TacOpsLoc.Get(LocKey.ClearHostagePenaltyToast), 2.4f);
            BroadcastHudNow();
        }

        private void TriggerSectorSplitAnnouncement(int sectorIdx)
        {
            string sectorLabel = GetLocalizedSectorName(sectorIdx);
            float splitNet = NetTimeSeconds;
            _lastSplitSeconds = splitNet;
            _lastSplitLabel = sectorLabel;

            TacOpsServices.Audio?.PlayUI(SoundEventId.SplitCheckpoint, 0.88f);
            // Pass raw sectorLabel only: TacOpsHudController.HandleModeSplitTriggered wraps it once with
            // LocKey.ClearSplitRoomClearedFormat and the current NetTimeSeconds (zero duplicate prefix/timestamp).
            TacOpsEvents.RaiseModeSplitTriggered(sectorLabel);
        }

        private void CompleteClearRun()
        {
            if (_isCompleted)
            {
                return;
            }

            _isCompleted = true;
            _isActive = false;

            float netTime = NetTimeSeconds;
            string grade = EvaluateRatingGrade(netTime, _hostagePenalties);
            int totalScore = ComputeFinalScore(completed: true, netTime);
            _currentScore = totalScore;

            int eliminated = Mathf.Max(0, _hostilesTotal - _hostilesRemaining);
            KillhouseClearBest candidateBest = new KillhouseClearBest
            {
                SceneName = _activeSceneName,
                BestNetTimeSeconds = netTime,
                RawElapsedSeconds = _rawElapsedSeconds,
                BestScore = totalScore,
                HostilesEliminated = eliminated,
                Headshots = _headshotCount,
                BreachCount = _breachCount,
                HostagePenalties = _hostagePenalties,
                BestGrade = grade
            };
            bool isNewBest = TrySaveAtomicPersonalBest(in candidateBest);

            TacOpsGameLoop loop = TacOpsGameLoop.Instance;
            MatchStats playerStats = loop != null ? loop.CurrentStats : default;
            playerStats.Mode = GameModeType.KillhouseClear;
            playerStats.Victory = true;
            playerStats.IsDraw = false;
            playerStats.ElapsedSeconds = netTime;
            playerStats.Score = totalScore;

            KillhouseClearCompletedEvent completedEvent = new KillhouseClearCompletedEvent
            {
                MapSceneName = _activeSceneName,
                Completed = true,
                RawElapsedSeconds = _rawElapsedSeconds,
                TimeBonusSeconds = _timeBonusSeconds,
                TimePenaltySeconds = _timePenaltySeconds,
                NetTimeSeconds = netTime,
                HostilesEliminated = eliminated,
                HostilesTotal = _hostilesTotal,
                Headshots = _headshotCount,
                BreachCount = _breachCount,
                HostagesIntact = _hostagesIntact,
                HostagesTotal = _hostagesTotal,
                HostagePenalties = _hostagePenalties,
                TotalScore = totalScore,
                RatingGrade = grade,
                IsNewBestTime = isNewBest,
                PlayerStats = playerStats
            };

            BroadcastHudNow();
            _onRunCompletedCallback?.Invoke(completedEvent);
        }

        private void CacheTrackedBreachSurfaces()
        {
            _trackedWalls.Clear();
            _wallBreachedFlags.Clear();
            _trackedDoors.Clear();
            _doorBreachedFlags.Clear();

            TacOpsDestructibleWall[] walls = FindObjectsByType<TacOpsDestructibleWall>();
            for (int i = 0; i < walls.Length; i++)
            {
                if (walls[i] != null)
                {
                    _trackedWalls.Add(walls[i]);
                    _wallBreachedFlags.Add(walls[i].IsBreachedWalkable);
                }
            }

            TacOpsDestructibleDoor[] doors = FindObjectsByType<TacOpsDestructibleDoor>();
            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] != null)
                {
                    _trackedDoors.Add(doors[i]);
                    _doorBreachedFlags.Add(doors[i].IsBreached);
                }
            }
        }

        private void PollDestructibleBreaches()
        {
            bool anyNewBreach = false;

            for (int i = 0; i < _trackedWalls.Count; i++)
            {
                if (_wallBreachedFlags[i])
                {
                    continue;
                }

                TacOpsDestructibleWall wall = _trackedWalls[i];
                if (wall != null && wall.IsBreachedWalkable)
                {
                    _wallBreachedFlags[i] = true;
                    AwardBreachBonus();
                    anyNewBreach = true;
                }
            }

            for (int i = 0; i < _trackedDoors.Count; i++)
            {
                if (_doorBreachedFlags[i])
                {
                    continue;
                }

                TacOpsDestructibleDoor door = _trackedDoors[i];
                if (door != null && door.IsBreached)
                {
                    _doorBreachedFlags[i] = true;
                    AwardBreachBonus();
                    anyNewBreach = true;
                }
            }

            if (anyNewBreach)
            {
                BroadcastHudNow();
            }
        }

        private void AwardBreachBonus()
        {
            _breachCount++;
            _timeBonusSeconds += BreachTimeBonusSeconds;
            _currentScore += 120;
            TacOpsEvents.RaiseCombatToast(TacOpsLoc.Format(LocKey.ClearBonusFormat, BreachTimeBonusSeconds), 1.4f);
        }

        private string EvaluateRatingGrade(float netTime, int hostagePenalties)
        {
            if (netTime <= _parS && hostagePenalties == 0) return "S";
            if (netTime <= _parA && hostagePenalties <= 1) return "A";
            if (netTime <= _parB) return "B";
            if (netTime <= _parC) return "C";
            return "D";
        }

        private int ComputeFinalScore(bool completed, float netTime)
        {
            int eliminated = Mathf.Max(0, _hostilesTotal - _hostilesRemaining);
            int score = (eliminated * 250)
                + (_headshotCount * 150)
                + (_breachCount * 120)
                + (_hostagesIntact * 200)
                - (_hostagePenalties * 500);

            if (completed)
            {
                float parMargin = Mathf.Max(0f, _parB - netTime);
                score += Mathf.RoundToInt(parMargin * 18f);
                if (_hostagePenalties == 0)
                {
                    score += 400;
                }
            }

            return Mathf.Max(0, score);
        }

        private KillhouseClearSnapshot BuildSnapshot()
        {
            return new KillhouseClearSnapshot
            {
                IsActive = _isActive,
                HostilesRemaining = _hostilesRemaining,
                HostilesTotal = _hostilesTotal,
                RoomsCleared = _roomsCleared,
                RoomsTotal = _roomsTotal,
                HostagesIntact = _hostagesIntact,
                HostagesTotal = _hostagesTotal,
                HostagePenalties = _hostagePenalties,
                RawElapsedSeconds = _rawElapsedSeconds,
                TimeBonusSeconds = _timeBonusSeconds,
                TimePenaltySeconds = _timePenaltySeconds,
                NetTimeSeconds = NetTimeSeconds,
                TargetParSecondsS = _parS,
                TargetParSecondsA = _parA,
                TargetParSecondsB = _parB,
                BreachCount = _breachCount,
                HeadshotCount = _headshotCount,
                CurrentScore = _currentScore,
                LastSplitSeconds = _lastSplitSeconds,
                LastSplitLabel = _lastSplitLabel
            };
        }

        private void BroadcastWaveStatusBridge()
        {
            WaveStatus status = new WaveStatus
            {
                WaveNumber = Mathf.Clamp(_roomsCleared + 1, 1, Mathf.Max(1, _roomsTotal)),
                TotalWaves = Mathf.Max(1, _roomsTotal),
                EnemiesRemaining = _hostilesRemaining,
                EnemiesTotal = _hostilesTotal,
                IsIntermission = false,
                IntermissionSecondsRemaining = 0f,
                ObjectiveText = TacOpsLoc.Get(LocKey.ClearObjectiveHint),
                IsActive = _isActive
            };
            TacOpsEvents.RaiseWaveStatusChanged(in status);
        }

        private Vector3 ResolveGroundedNavPosition(
            Vector3 preferredPos,
            Vector3 playerRefPos,
            float minDistFromPlayer,
            float minDistFromUsed)
        {
            // Stage 1: Tight NavMesh sample directly at preferredPos, strictly enforcing PathComplete reachability
            // from player spawn, same-floor elevation, standing capsule clearance, and non-container-interior check.
            if (NavMesh.SamplePosition(preferredPos, out NavMeshHit hit, 2.2f, NavMesh.AllAreas)
                && Mathf.Abs(hit.position.y - preferredPos.y) <= 1.25f
                && IsReachableOpenNavPosition(hit.position, playerRefPos, minDistFromPlayer, minDistFromUsed, enforceStrictClearance: true))
            {
                return hit.position;
            }

            // Stage 2: Radial ring search around preferredPos (1.6m / 3.2m / 5.0m x 8 bearings) to escape
            // nearby obstacles/containers while preserving sector locality and elevation.
            float[] ringRadii = { 1.6f, 3.2f, 5.0f };
            Vector3 bestRingPos = preferredPos;
            float bestRingDistSq = float.PositiveInfinity;
            bool foundRing = false;

            for (int r = 0; r < ringRadii.Length; r++)
            {
                float radius = ringRadii[r];
                for (int k = 0; k < 8; k++)
                {
                    float angleRad = k * (Mathf.PI * 0.25f);
                    Vector3 probe = preferredPos + new Vector3(Mathf.Cos(angleRad) * radius, 0f, Mathf.Sin(angleRad) * radius);
                    if (!NavMesh.SamplePosition(probe, out NavMeshHit ringHit, 1.4f, NavMesh.AllAreas))
                    {
                        continue;
                    }

                    if (Mathf.Abs(ringHit.position.y - preferredPos.y) > 1.25f)
                    {
                        continue;
                    }

                    if (!IsReachableOpenNavPosition(ringHit.position, playerRefPos, minDistFromPlayer, minDistFromUsed, enforceStrictClearance: true))
                    {
                        continue;
                    }

                    float dSq = (ringHit.position - preferredPos).sqrMagnitude;
                    if (dSq < bestRingDistSq)
                    {
                        bestRingDistSq = dSq;
                        bestRingPos = ringHit.position;
                        foundRing = true;
                    }
                }

                if (foundRing)
                {
                    return bestRingPos;
                }
            }

            // Stage 3: Fallback to verified PathComplete scene EnemySpawn + CoverPoint pool (same floor first, then any floor).
            if (TryPickBestReachableFromPool(preferredPos, playerRefPos, minDistFromPlayer, minDistFromUsed, maxVerticalDelta: 1.5f, enforceStrictClearance: true, out Vector3 sameFloorFallback))
            {
                return sameFloorFallback;
            }

            if (TryPickBestReachableFromPool(preferredPos, playerRefPos, minDistFromPlayer, minDistFromUsed, maxVerticalDelta: 100f, enforceStrictClearance: true, out Vector3 anyFloorFallback))
            {
                return anyFloorFallback;
            }

            if (TryPickBestReachableFromPool(preferredPos, playerRefPos, minDistFromPlayer * 0.65f, minDistFromUsed * 0.65f, maxVerticalDelta: 100f, enforceStrictClearance: false, out Vector3 relaxedFallback))
            {
                return relaxedFallback;
            }

            // Stage 4: Ultimate reachability guarantee — pick closest PathComplete pool point even under tight spacing.
            if (TryPickBestReachableFromPool(preferredPos, playerRefPos, 2.5f, 0.75f, maxVerticalDelta: 100f, enforceStrictClearance: false, out Vector3 emergencyFallback))
            {
                return emergencyFallback;
            }

            return NavMesh.SamplePosition(preferredPos, out NavMeshHit anyHit, 6.0f, NavMesh.AllAreas)
                ? anyHit.position
                : preferredPos;
        }

        private bool TryPickBestReachableFromPool(
            Vector3 preferredPos,
            Vector3 playerRefPos,
            float minDistFromPlayer,
            float minDistFromUsed,
            float maxVerticalDelta,
            bool enforceStrictClearance,
            out Vector3 resolved)
        {
            resolved = preferredPos;
            float bestDistSq = float.PositiveInfinity;
            bool found = false;

            for (int i = 0; i < _fallbackSpawnPool.Count; i++)
            {
                Vector3 cand = _fallbackSpawnPool[i];
                if (!NavMesh.SamplePosition(cand, out NavMeshHit candHit, 2.0f, NavMesh.AllAreas))
                {
                    continue;
                }

                if (Mathf.Abs(candHit.position.y - preferredPos.y) > maxVerticalDelta)
                {
                    continue;
                }

                if (!IsReachableOpenNavPosition(candHit.position, playerRefPos, minDistFromPlayer, minDistFromUsed, enforceStrictClearance))
                {
                    continue;
                }

                float dSq = (candHit.position - preferredPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    resolved = candHit.position;
                    found = true;
                }
            }

            return found;
        }

        private bool IsReachableOpenNavPosition(
            Vector3 candidate,
            Vector3 playerRefPos,
            float minDistFromPlayer,
            float minDistFromUsed,
            bool enforceStrictClearance)
        {
            if (!IsPositionSpacingClean(candidate, playerRefPos, minDistFromPlayer, minDistFromUsed))
            {
                return false;
            }

            // Strict NavMesh PathComplete reachability check from player spawn prevents ANY spawn inside
            // sealed hollow containers or disconnected NavMesh islands.
            if (!NavMesh.CalculatePath(playerRefPos, candidate, NavMesh.AllAreas, _navPathScratch)
                || _navPathScratch.status != NavMeshPathStatus.PathComplete
                || _navPathScratch.corners == null
                || _navPathScratch.corners.Length == 0)
            {
                return false;
            }

            Vector3 lastCorner = _navPathScratch.corners[_navPathScratch.corners.Length - 1];
            if ((lastCorner - candidate).sqrMagnitude > 0.85f * 0.85f)
            {
                return false;
            }

            if (enforceStrictClearance)
            {
                // Standing humanoid capsule must not clip solid environment geometry (barriers, crates, walls, containers).
                Vector3 capsuleBottom = candidate + Vector3.up * 0.48f;
                Vector3 capsuleTop = candidate + Vector3.up * 1.52f;
                if (Physics.CheckCapsule(capsuleBottom, capsuleTop, 0.34f, TacOpsLayers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                {
                    return false;
                }

                // Outside-in downward roof probe catches hollow single-sided MeshCollider container roofs (~2.59m tall)
                // without ever triggering on 3.30m indoor room ceilings or 3.20m catwalks.
                if (IsUnderContainerRoof(candidate))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsUnderContainerRoof(Vector3 candidate)
        {
            Vector3 probeOrigin = candidate + Vector3.up * 2.95f;
            if (!Physics.Raycast(probeOrigin, Vector3.down, out RaycastHit hit, 1.15f, TacOpsLayers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            Transform t = hit.transform;
            for (int depth = 0; depth < 4 && t != null; depth++)
            {
                if (t.name.IndexOf("Container", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
                t = t.parent;
            }

            return false;
        }

        private bool IsPositionSpacingClean(Vector3 candidate, Vector3 playerRefPos, float minDistFromPlayer, float minDistFromUsed)
        {
            if ((candidate - playerRefPos).sqrMagnitude < minDistFromPlayer * minDistFromPlayer)
            {
                return false;
            }

            float minUsedSq = minDistFromUsed * minDistFromUsed;
            for (int i = 0; i < _usedSpawnPoints.Count; i++)
            {
                if ((candidate - _usedSpawnPoints[i]).sqrMagnitude < minUsedSq)
                {
                    return false;
                }
            }

            return true;
        }

        private string GetLocalizedSectorName(int sectorIdx)
        {
            if (sectorIdx < 0 || sectorIdx >= _activeSectors.Length || _activeSectors[sectorIdx] == null)
            {
                return $"SECTOR {sectorIdx + 1:00}";
            }

            return TacOpsLoc.IsChinese
                ? _activeSectors[sectorIdx].NameZh
                : _activeSectors[sectorIdx].NameEn;
        }

        private static float ComputeNetTime(float raw, float bonus, float penalty)
        {
            return raw <= 0.001f ? 0f : Mathf.Max(0.10f, raw - bonus + penalty);
        }

        private static string NormalizeSceneKey(string sceneName)
        {
            int index = TacOpsMapCatalog.IndexOf(sceneName);
            if (index >= 0) return TacOpsMapCatalog.AllMaps[index].SceneName;
            return string.IsNullOrEmpty(sceneName) ? TacOpsMapCatalog.BreachHouseSceneName : sceneName.Trim();
        }

        private static MapCourseSpec BuildCourseForScene(string sceneName)
        {
            if (TacOpsMapCatalog.IsHarborDepot(sceneName))
            {
                return BuildHarborDepotCourse();
            }
            if (TacOpsMapCatalog.IsKillhouse(sceneName))
            {
                return BuildKillhouseMainCourse();
            }
            if (sceneName == TacOpsMapCatalog.SummitLineSceneName) return BuildSummitLineCourse();
            if (sceneName == TacOpsMapCatalog.LastFerrySceneName) return BuildLastFerryCourse();
            if (sceneName == TacOpsMapCatalog.BlackoutSceneName) return BuildBlackoutCourse();
            return BuildBreachHouseCourse();
        }

        private static MapCourseSpec BuildBreachHouseCourse()
        {
            return new MapCourseSpec
            {
                ParS = 52f,
                ParA = 72f,
                ParB = 98f,
                ParC = 130f,
                Sectors = new[]
                {
                    new SectorSpec
                    {
                        NameZh = "1号扇区 · 一楼前厅",
                        NameEn = "SECTOR 01 · 1F RECEPTION",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3(-10.2f, 0f, -10.4f), 180f, EnemyRole.Rifleman, WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3( -5.5f, 0f,  -4.2f), 175f, EnemyRole.Rusher,   WeaponId.MP7),
                            new HostileSlotSpec(new Vector3( +4.6f, 0f, -10.2f), 185f, EnemyRole.Rifleman, WeaponId.M870)
                        },
                        Hostages = new[]
                        {
                            new HostageSlotSpec(new Vector3( -8.5f, 0f,  -7.2f), 180f)
                        }
                    },
                    new SectorSpec
                    {
                        NameZh = "2号扇区 · 锅炉与货厅",
                        NameEn = "SECTOR 02 · BOILER & CARGO",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3( -7.8f, 0f,  +6.2f), 160f, EnemyRole.Rifleman, WeaponId.KR76),
                            new HostileSlotSpec(new Vector3( -1.2f, 0f,  +1.5f), 180f, EnemyRole.Rusher,   WeaponId.MP7),
                            new HostileSlotSpec(new Vector3( +6.8f, 0f,  +8.5f), 205f, EnemyRole.Rifleman, WeaponId.M4A1)
                        },
                        Hostages = new[]
                        {
                            new HostageSlotSpec(new Vector3( +3.2f, 0f,  +3.8f), 180f)
                        }
                    },
                    new SectorSpec
                    {
                        NameZh = "3号扇区 · 二楼办公区",
                        NameEn = "SECTOR 03 · 2F EXECUTIVE",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3( -7.2f, 3.30f, -10.4f), 180f, EnemyRole.Rifleman,  WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(  0.0f, 3.30f,  -6.0f), 180f, EnemyRole.Commander, WeaponId.KR76),
                            new HostileSlotSpec(new Vector3( +7.2f, 3.30f, -10.4f), 180f, EnemyRole.Rusher,    WeaponId.MP7)
                        },
                        Hostages = new[]
                        {
                            new HostageSlotSpec(new Vector3(  0.0f, 3.30f,  +3.0f), 180f)
                        }
                    },
                    new SectorSpec
                    {
                        NameZh = "4号扇区 · 侧翼与北高台",
                        NameEn = "SECTOR 04 · ANNEX & CATWALK",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3(-25.5f, 0f,    +1.5f),  90f, EnemyRole.Rusher,   WeaponId.M870),
                            new HostileSlotSpec(new Vector3(+25.5f, 0f,    -1.0f), -90f, EnemyRole.Rifleman, WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(  0.0f, 3.20f, +26.5f), 180f, EnemyRole.Rifleman, WeaponId.KR76)
                        },
                        Hostages = Array.Empty<HostageSlotSpec>()
                    }
                }
            };
        }

        private static MapCourseSpec BuildHarborDepotCourse()
        {
            return new MapCourseSpec
            {
                ParS = 68f,
                ParA = 92f,
                ParB = 122f,
                ParC = 160f,
                Sectors = new[]
                {
                    new SectorSpec
                    {
                        NameZh = "1号扇区 · 南货场入口",
                        NameEn = "SECTOR 01 · SOUTH ENTRY",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3( -9.8f, 0f, -26.3f), 170f, EnemyRole.Rifleman, WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3( +9.8f, 0f, -26.3f), 190f, EnemyRole.Rusher,   WeaponId.MP7),
                            new HostileSlotSpec(new Vector3( +4.2f, 0f, -19.2f), 180f, EnemyRole.Rifleman, WeaponId.M870)
                        },
                        Hostages = new[]
                        {
                            new HostageSlotSpec(new Vector3( -4.2f, 0f, -19.2f), 180f)
                        }
                    },
                    new SectorSpec
                    {
                        NameZh = "2号扇区 · 仓库一层",
                        NameEn = "SECTOR 02 · WAREHOUSE 1F",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3(-11.5f, 0f,  -4.0f), 160f, EnemyRole.Rifleman, WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(+12.2f, 0f,  -8.0f), 200f, EnemyRole.Rusher,   WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(-11.8f, 0f, +12.2f), 175f, EnemyRole.Rifleman, WeaponId.KR76),
                            new HostileSlotSpec(new Vector3( +7.5f, 0f, +13.2f), 185f, EnemyRole.Rusher,   WeaponId.M870)
                        },
                        Hostages = new[]
                        {
                            new HostageSlotSpec(new Vector3(  0.0f, 0f,  +2.8f), 180f)
                        }
                    },
                    new SectorSpec
                    {
                        NameZh = "3号扇区 · 仓库二层",
                        NameEn = "SECTOR 03 · WAREHOUSE 2F",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3(-13.5f, 3.30f, -12.0f), 150f, EnemyRole.Rifleman,  WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3( +7.5f, 3.30f, -13.4f), 180f, EnemyRole.Commander, WeaponId.KR76),
                            new HostileSlotSpec(new Vector3( +8.5f, 3.30f, +11.8f), 180f, EnemyRole.Rifleman,  WeaponId.M4A1)
                        },
                        Hostages = new[]
                        {
                            new HostageSlotSpec(new Vector3(  0.0f, 3.30f, -11.2f), 180f)
                        }
                    },
                    new SectorSpec
                    {
                        NameZh = "4号扇区 · 北码头与侧翼",
                        NameEn = "SECTOR 04 · NORTH QUAY",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3(-22.5f, 0f,  -3.5f),  90f, EnemyRole.Rusher,   WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(+21.5f, 0f,  +4.5f), -90f, EnemyRole.Rifleman, WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3( -9.5f, 0f, +24.8f), 175f, EnemyRole.Rifleman, WeaponId.KR76),
                            new HostileSlotSpec(new Vector3( +9.5f, 0f, +24.8f), 185f, EnemyRole.Rifleman, WeaponId.M4A1)
                        },
                        Hostages = new[]
                        {
                            new HostageSlotSpec(new Vector3(  0.0f, 0f, +21.5f), 180f)
                        }
                    }
                }
            };
        }

        private static MapCourseSpec BuildKillhouseMainCourse()
        {
            return new MapCourseSpec
            {
                ParS = 42f,
                ParA = 58f,
                ParB = 78f,
                ParC = 105f,
                Sectors = new[]
                {
                    new SectorSpec
                    {
                        NameZh = "1号扇区 · 西侧突入区",
                        NameEn = "SECTOR 01 · WEST KILLBOX",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3( -7.2f, 0f,  +9.4f), -115f, EnemyRole.Rifleman, WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3( -9.5f, 0f,  -2.5f),  -90f, EnemyRole.Rusher,   WeaponId.MP7)
                        },
                        Hostages = new[]
                        {
                            new HostageSlotSpec(new Vector3( -6.2f, 0f,  -0.4f),  -90f)
                        }
                    },
                    new SectorSpec
                    {
                        NameZh = "2号扇区 · 中央集装箱",
                        NameEn = "SECTOR 02 · CENTER CONTAINERS",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3( +4.2f, 0f,  +8.2f), 180f, EnemyRole.Rifleman, WeaponId.M870),
                            new HostileSlotSpec(new Vector3( +1.7f, 0f,  -1.5f), -90f, EnemyRole.Rusher,   WeaponId.MP7),
                            new HostileSlotSpec(new Vector3( +9.5f, 0f,  +2.0f), -95f, EnemyRole.Rifleman, WeaponId.KR76)
                        },
                        Hostages = Array.Empty<HostageSlotSpec>()
                    },
                    new SectorSpec
                    {
                        NameZh = "3号扇区 · 南侧近战道",
                        NameEn = "SECTOR 03 · SOUTH CQB ALLEY",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3( -6.8f, 0f, -15.6f), -90f, EnemyRole.Rusher,   WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(+10.5f, 0f, -14.5f), -90f, EnemyRole.Rifleman, WeaponId.M4A1)
                        },
                        Hostages = new[]
                        {
                            new HostageSlotSpec(new Vector3( +5.0f, 0f, -15.0f), -90f)
                        }
                    },
                    new SectorSpec
                    {
                        NameZh = "4号扇区 · 天桥与东区",
                        NameEn = "SECTOR 04 · CATWALK & EAST",
                        Hostiles = new[]
                        {
                            new HostileSlotSpec(new Vector3( -2.0f, 3.20f, +17.4f), 180f, EnemyRole.Rifleman,  WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3( +4.0f, 3.20f, +17.4f), 180f, EnemyRole.Commander, WeaponId.KR76),
                            new HostileSlotSpec(new Vector3(+15.0f, 0f,     -1.0f), -90f, EnemyRole.Rifleman,  WeaponId.M4A1)
                        },
                        Hostages = Array.Empty<HostageSlotSpec>()
                    }
                }
            };
        }

#if UNITY_EDITOR
        public static IEnumerable<(string sector,Vector3 point,bool hostage)> WalkCourse(string scene)
        {
            foreach(var sector in BuildCourseForScene(scene).Sectors)
            {
                foreach(var s in sector.Hostiles) yield return (sector.NameEn,s.Position,false);
                foreach(var s in sector.Hostages) yield return (sector.NameEn,s.Position,true);
            }
        }
#endif

        private static MapCourseSpec BuildSummitLineCourse()
        {
            GetMapParTimes(TacOpsMapCatalog.SummitLineSceneName,out float s,out float a,out float b,out float c);
            return new MapCourseSpec
            {
                ParS=s,ParA=a,ParB=b,ParC=c,
                Sectors = new[]
                {
                    new SectorSpec
                    {
                        NameZh="1号扇区 · 救援前场",
                        NameEn="SECTOR 01 · RESCUE YARD",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(-20.329f,0f,-17.56f),132f,EnemyRole.Rifleman,WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(6.025f,0f,-12.27f),219f,EnemyRole.Rusher,WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(11.29f,0.08f,-24.06f),278f,EnemyRole.Rifleman,WeaponId.M870)
                        },
                        Hostages=new[] { new HostageSlotSpec(new Vector3(7.113f,0f,-17.344f),-146f) }
                    },
                    new SectorSpec
                    {
                        NameZh="2号扇区 · 检修车库",
                        NameEn="SECTOR 02 · SERVICE BAYS",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(12.11f,0.081f,2.66f),196f,EnemyRole.Rifleman,WeaponId.KR76),
                            new HostileSlotSpec(new Vector3(2.991f,0.081f,-3.67f),193f,EnemyRole.Rusher,WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(-0.117f,0.081f,8.76f),177f,EnemyRole.Rifleman,WeaponId.M4A1)
                        },
                        Hostages=new[] { new HostageSlotSpec(new Vector3(10.74f,0.081f,9.05f),180f) }
                    },
                    new SectorSpec
                    {
                        NameZh="3号扇区 · 缆车候车厅",
                        NameEn="SECTOR 03 · PLATFORM",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(1.578f,4.05f,7.18f),167f,EnemyRole.Rifleman,WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(-19.72f,4.05f,3.29f),121f,EnemyRole.Rifleman,WeaponId.KR76),
                            new HostileSlotSpec(new Vector3(-10.46f,4.05f,0.377f),96f,EnemyRole.Rusher,WeaponId.MP7)
                        },
                        Hostages=new[] { new HostageSlotSpec(new Vector3(-6.42f,4.05f,8.93f),179f) }
                    },
                    new SectorSpec
                    {
                        NameZh="4号扇区 · 北侧救援站",
                        NameEn="SECTOR 04 · NORTH PATROL",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(-0.689f,0.103f,28.946f),175f,EnemyRole.Rifleman,WeaponId.M870),
                            new HostileSlotSpec(new Vector3(15.36f,3.568f,29.28f),186f,EnemyRole.Rifleman,WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(0.586f,3.568f,24.386f),167f,EnemyRole.Commander,WeaponId.KR76)
                        },
                        Hostages=Array.Empty<HostageSlotSpec>()
                    }
                }
            };
        }

        private static MapCourseSpec BuildLastFerryCourse()
        {
            GetMapParTimes(TacOpsMapCatalog.LastFerrySceneName,out float s,out float a,out float b,out float c);
            return new MapCourseSpec
            {
                ParS=s,ParA=a,ParB=b,ParC=c,
                Sectors = new[]
                {
                    new SectorSpec
                    {
                        NameZh="1号扇区 · 候渡区",
                        NameEn="SECTOR 01 · CHECK-IN",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(-9.83f,0f,-50.27f),93f,EnemyRole.Rifleman,WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(23.33f,0f,-44.98f),-109f,EnemyRole.Rusher,WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(-2.763f,0f,-29.812f),152f,EnemyRole.Rifleman,WeaponId.M870)
                        },
                        Hostages=new[] { new HostageSlotSpec(new Vector3(7.54f,0f,-35.931f),172f) }
                    },
                    new SectorSpec
                    {
                        NameZh="2号扇区 · 艉部坡道",
                        NameEn="SECTOR 02 · STERN RAMP",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(9.12f,1.8f,-1f),193f,EnemyRole.Rifleman,WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(-8.15f,1.8f,4.1f),157f,EnemyRole.Rusher,WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(-1.37f,1.8f,8.71f),179f,EnemyRole.Rifleman,WeaponId.KR76),
                            new HostileSlotSpec(new Vector3(9.31f,1.8f,17.45f),187f,EnemyRole.Rifleman,WeaponId.M870)
                        },
                        Hostages=new[] { new HostageSlotSpec(new Vector3(2.042f,1.8f,-5.364f),167f) }
                    },
                    new SectorSpec
                    {
                        NameZh="3号扇区 · 双侧连桥",
                        NameEn="SECTOR 03 · GANGWAYS",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(-12.5f,5.3f,12.63f),162f,EnemyRole.Rifleman,WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(-12.35f,5.3f,27.32f),164f,EnemyRole.Rifleman,WeaponId.KR76),
                            new HostileSlotSpec(new Vector3(17.46f,5.3f,18.7f),212f,EnemyRole.Rifleman,WeaponId.M4A1)
                        },
                        Hostages=new[] { new HostageSlotSpec(new Vector3(17.89f,5.3f,29.67f),191f) }
                    },
                    new SectorSpec
                    {
                        NameZh="4号扇区 · 船艏车舱",
                        NameEn="SECTOR 04 · BOW DECK",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(3.14f,1.8f,26.63f),175f,EnemyRole.Rusher,WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(14.55f,1.8f,37.15f),197f,EnemyRole.Rifleman,WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(-10.1f,1.8f,43.9f),147f,EnemyRole.Commander,WeaponId.KR76),
                            new HostileSlotSpec(new Vector3(1.25f,1.8f,50.17f),174f,EnemyRole.Rifleman,WeaponId.M4A1)
                        },
                        Hostages=new[] { new HostageSlotSpec(new Vector3(-5.487f,1.8f,30.842f),180f) }
                    }
                }
            };
        }

        private static MapCourseSpec BuildBlackoutCourse()
        {
            GetMapParTimes(TacOpsMapCatalog.BlackoutSceneName,out float s,out float a,out float b,out float c);
            return new MapCourseSpec
            {
                ParS=s,ParA=a,ParB=b,ParC=c,
                Sectors = new[]
                {
                    new SectorSpec
                    {
                        NameZh="1号扇区 · 公交路口",
                        NameEn="SECTOR 01 · BUS JUNCTION",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(-6.778f,0.36f,-2.18f),213f,EnemyRole.Rifleman,WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(-0.515f,0.01f,-2.36f),176f,EnemyRole.Rusher,WeaponId.MP7)
                        },
                        Hostages=new[] { new HostageSlotSpec(new Vector3(-14.42f,0f,-5.39f),132f) }
                    },
                    new SectorSpec
                    {
                        NameZh="2号扇区 · 街角商店",
                        NameEn="SECTOR 02 · CORNER STORE",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(11.024f,0.202f,-1.757f),234f,EnemyRole.Rifleman,WeaponId.M870),
                            new HostileSlotSpec(new Vector3(15.26f,0.202f,2.76f),186f,EnemyRole.Rusher,WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(12.66f,4.31f,-6.21f),103f,EnemyRole.Rifleman,WeaponId.KR76)
                        },
                        Hostages=Array.Empty<HostageSlotSpec>()
                    },
                    new SectorSpec
                    {
                        NameZh="3号扇区 · 桥下车道",
                        NameEn="SECTOR 03 · UNDERPASS",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(24.085f,0f,6.96f),241f,EnemyRole.Rusher,WeaponId.MP7),
                            new HostileSlotSpec(new Vector3(2.21f,0f,9.856f),134f,EnemyRole.Rifleman,WeaponId.M4A1)
                        },
                        Hostages=new[] { new HostageSlotSpec(new Vector3(13.33f,0f,8.05f),175f) }
                    },
                    new SectorSpec
                    {
                        NameZh="4号扇区 · 高架断面",
                        NameEn="SECTOR 04 · BROKEN SPAN",
                        Hostiles=new[]
                        {
                            new HostileSlotSpec(new Vector3(14.53f,6.4f,16.59f),94f,EnemyRole.Rifleman,WeaponId.M4A1),
                            new HostileSlotSpec(new Vector3(0.83f,6.4f,18.57f),121f,EnemyRole.Commander,WeaponId.KR76),
                            new HostileSlotSpec(new Vector3(-17.54f,6.4f,17.45f),99f,EnemyRole.Rifleman,WeaponId.M4A1)
                        },
                        Hostages=Array.Empty<HostageSlotSpec>()
                    }
                }
            };
        }
    }
}

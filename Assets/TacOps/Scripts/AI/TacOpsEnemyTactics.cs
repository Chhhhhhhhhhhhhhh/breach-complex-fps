using UnityEngine;
using UnityEngine.AI;
using TacOps.Combat;
using TacOps.Contracts;
using TacOps.UI;

namespace TacOps.AI
{
    // Specialties sit on top of the existing weapon, difficulty and cover controllers.
    // Only the roster owns memory. It is discarded on a new round, not on a respawn.
    public sealed partial class TacOpsEnemyAI
    {
        internal struct DuelHistory
        {
            public int Losses;
            public int Side;
            public int Exit;
            public float At;
            public OpponentPatterns Patterns;
            public int Opponent;
            public DuelImprint Imitation;
            public Vector3 Fallen, Threat;

            public void Remember(Vector3 fallen, Vector3 source, float now, int slot, int player)
            {
                if (now - At > 75f || player != Opponent)
                {
                    Losses = 0;
                    Imitation = default;
                }
                Opponent = player;
                Losses++;
                Side = Losses == 1 ? ((slot & 1) == 0 ? 1 : -1) : -Side;
                Fallen = fallen;
                Threat = source;
                At = now;
            }
        }

        private enum Maneuver { None, Press, Search, Detour, Perch, Bound, Regroup, Withdraw }
        private DuelHistory _memory;
        private Maneuver _maneuver, _evaluating;
        private float _nextOrder, _endOrder, _nextPush, _nextPerch, _displacedUntil;
        private float _seenPlayerUntil, _contactUntil, _revengeUntil, _nextSearch;
        private Vector3 _goal, _contact, _lastSearch;
        private bool _arenaParticipant, _tryDetour, _firstLook, _hunter, _assault, _duo;
        private TacOpsEnemyAI _partner;
        private float _coveringUntil, _linkCheck, _changeover, _nextRally;
        private Vector3 _coveringPoint;
        private bool _myTurn;
        private NavMeshPath _testPath;
        internal Vector3 FatalSource { get; private set; }
        internal bool IsMarksman => EquippedWeaponId == WeaponId.SR7 || EquippedWeaponId == WeaponId.Oryx;
        private bool IsRival => Time.time < _revengeUntil && _memory.Losses >= 2;
        private bool Paired => _partner != null && _partner.IsAlive && _partner._partner == this;
        private bool PressesTarget => _assault && !_isKillhouseClearDefender && !IsMarksman;
        private bool Hunting => _hunter && TacOpsGameLoop.Instance != null &&
            TacOpsGameLoop.Instance.CurrentStats.CurrentStreak >= 4;

        internal static string ArenaName(EnemyRole role, int slot, bool rival, WeaponId weapon)
        {
            bool zh = TacOpsLoc.IsChinese;
            string title = null;
            if (rival) title = zh ? "宿敌" : "RIVAL";
            else if (slot == 3) title = zh ? "猎手" : "HUNTER";
            else if ((slot == 4 || slot == 5) && TacOpsMatchSettings.BotCount >= 5)
                title = zh ? "精英" : "ELITE";
            else if (weapon == WeaponId.SR7 || weapon == WeaponId.Oryx)
                title = zh ? "狙击手" : "SNIPER";
            return title != null ? $"{title}-{slot:00}" : FormatBotCallsign(role, slot);
        }

        internal void PrepareArena(DuelHistory history, bool rival)
        {
            _arenaParticipant = true;
            _memory = history;
            _revengeUntil = rival ? history.At + 75f : 0f;
        }

        internal void ResolveRevenge()
        {
            _memory = default;
            _revengeUntil = 0f;
            _tryDetour = false;
            _copyIndex = 0;
            _study = default;
            enemyAnimator?.ShowRivalWraps(false);
        }

        private void SetDeployment()
        {
            _maneuver = _evaluating = Maneuver.None;
            SetHarborDeployment();
            _reads = _arenaParticipant ? _memory.Patterns : default;
            ResetObservation();
            ResetDuelMoves();
            _copyAllowed = 0f;
            _study = default;
            DefeatedBy = -1;
            _contactUntil = _seenPlayerUntil = _coveringUntil = -1f;
            _nextOrder = Time.time + .06f + (BotSlotId % 6) * .025f;
            _nextPerch = _nextPush = _nextSearch = _changeover = _linkCheck = _nextRally = 0f;
            _displacedUntil = -1f;
            _partner = null;
            _duo = _arenaParticipant && (BotSlotId == 4 || BotSlotId == 5) && TacOpsMatchSettings.BotCount >= 5;
            _hunter = _arenaParticipant && BotSlotId == 3;
            _assault = _arenaParticipant && !_duo && !_hunter &&
                       (Role == EnemyRole.Rifleman || Role == EnemyRole.Rusher);
            _firstLook = transform.position.y < 1.8f;
            enemyAnimator?.ShowRivalWraps(IsRival);
            _tryDetour = _memory.Losses > 0 && Time.time - _memory.At < 75f;
        }

        private void RememberContact(Vector3 position, bool visible)
        {
            if (!_arenaParticipant) return;
            if (!visible && _seenPlayerUntil > Time.time) return;
            _contact = position;
            _contactUntil = Time.time + (visible ? 6f : 4.5f);
            if (visible) _seenPlayerUntil = Time.time + .45f;
        }

        private void JoinDefendingPair()
        {
            // Clear mode has no respawns and no rival. Only guards from the same room can bound together.
            if (_coordinator == null || _defenderSectorIndex < 0) return;
            foreach (var other in _coordinator.ActiveUnits)
            {
                if (other == null || other == this || !other.IsAlive || !other._isKillhouseClearDefender ||
                    other._defenderSectorIndex != _defenderSectorIndex || other.Paired ||
                    (other.transform.position - transform.position).sqrMagnitude > 22f * 22f) continue;
                LinkPair(other);
                break;
            }
        }

        private void FindArenaPartner()
        {
            if (!_duo || Paired || _coordinator == null || Time.time < _linkCheck) return;
            _linkCheck = Time.time + .55f;
            foreach (var other in _coordinator.ActiveUnits)
            {
                if (other == null || other == this || !other.IsAlive || !other._duo || other.Paired) continue;
                LinkPair(other);
                break;
            }
        }

        private void LinkPair(TacOpsEnemyAI other)
        {
            _partner = other;
            other._partner = this;
            _myTurn = BotSlotId < other.BotSlotId;
            other._myTurn = !_myTurn;
            _coveringUntil = other._coveringUntil = -1f;
            _changeover = other._changeover = Time.time + .2f;
            _nextTargetScanTime = other._nextTargetScanTime = 0f;
            if (_targetBot == other) { _targetBot = null; _targetingPlayer = true; }
            if (other._targetBot == this) { other._targetBot = null; other._targetingPlayer = true; }
        }

        private void AnnounceBurst()
        {
            if (!Paired || Time.time - _lastSawTargetTime > .8f) return;
            _coveringUntil = Time.time + .85f;
            _coveringPoint = _lastKnownTargetPos;
            // Either partner can open a stalled exchange. Never send both at once.
            if (_myTurn && Time.time > _changeover + .35f && _partner._coveringUntil < Time.time &&
                _partner._maneuver == Maneuver.None)
            {
                _myTurn = false;
                _partner._myTurn = true;
                _changeover = _partner._changeover = Time.time;
            }
        }

        // This runs inside the coordinator's existing cover pass, not in Update for every point.
        internal float ScorePosition(TacOpsCoverPoint point, Vector3 threat)
        {
            Vector3 p = point.CoverPosition;
            Vector3 me = transform.position;
            float travel = Vector3.Distance(me, p);
            float distance = Vector3.Distance(p, threat);
            float gain = Vector3.Distance(me, threat) - distance;
            float rank = 0f;
            if (_evaluating == Maneuver.None)
            {
                if (IsMarksman && p.y > 1.8f) rank += 36f;
                if (PressesTarget && gain > 0f) rank += Mathf.Min(gain * 1.2f, 14f);
                if (_memory.Losses > 0 && Time.time - _memory.At < 28f && (p - _memory.Fallen).sqrMagnitude < 25f)
                    rank -= 65f;
                return rank;
            }
            if (travel < 2.35f || (_isKillhouseClearDefender &&
                (p - _defenderHoldAnchor).sqrMagnitude > _defenderLeashRadius * _defenderLeashRadius))
                return float.NegativeInfinity;
            switch (_evaluating)
            {
                case Maneuver.Detour:
                    Vector3 line = Vector3.ProjectOnPlane(_memory.Threat - _memory.Fallen, Vector3.up);
                    if (line.sqrMagnitude < 1f) line = Vector3.ProjectOnPlane(me - _memory.Fallen, Vector3.up);
                    float offset = Vector3.Dot(Vector3.Cross(Vector3.up, line.normalized), p - _memory.Fallen);
                    if (Mathf.Abs(offset) < 3.2f || (p - _memory.Fallen).sqrMagnitude < 36f ||
                        travel > 42f || distance > 38f) return float.NegativeInfinity;
                    rank = Mathf.Clamp(offset * _memory.Side * 3f, -18f, 36f) +
                           (point.IsFlankNode ? 20f : 0f) - Mathf.Abs(distance - 13f) * 2.2f;
                    break;
                case Maneuver.Perch:
                    if (p.y < 1.8f || travel > 54f || distance < 9f) return float.NegativeInfinity;
                    rank = p.y * 4f - travel * .75f;
                    break;
                case Maneuver.Press:
                case Maneuver.Bound:
                    bool bound = _evaluating == Maneuver.Bound;
                    if (travel > (bound ? 14f : 14f) || distance < 3f || gain < (bound ? -1f : 1.4f))
                        return float.NegativeInfinity;
                    rank = gain * 4f - Mathf.Abs(travel - 6f) * 4f;
                    if (bound && Paired)
                    {
                        Vector3 axis = (threat - _partner.transform.position).normalized;
                        float lateral = Vector3.Cross(axis, p - _partner.transform.position).magnitude;
                        if (lateral < 1.6f) return float.NegativeInfinity;
                        rank += Mathf.Min(lateral * 2f, 16f);
                    }
                    break;
                case Maneuver.Regroup:
                case Maneuver.Search:
                    if (gain < 2f || travel > 30f) return float.NegativeInfinity;
                    rank = -distance * 5f;
                    break;
                case Maneuver.Withdraw:
                    if (travel > 12f || gain > 1f || !point.ProvidesProtectionFrom(threat))
                        return float.NegativeInfinity;
                    rank = -travel * 3f;
                    break;
            }
            return rank;
        }

        private bool StartManeuver(Maneuver order, Vector3 threat)
        {
            if (_coordinator == null || _agent == null || !_agent.enabled || !_agent.isOnNavMesh ||
                _maneuver != Maneuver.None || _isReloading || _pendingGrenadeThrow) return false;

            _evaluating = order;
            var next = _coordinator.RequestCoverPoint(this, threat,
                order == Maneuver.Detour || order == Maneuver.Search, excludedCover: GetActiveBlacklistedCover());
            _evaluating = Maneuver.None;
            if (next == null) return false;

            _currentCover = next;
            _goal = next.GetNavMeshCoverPosition();
            _testPath ??= new NavMeshPath();
            if (!_agent.CalculatePath(_goal, _testPath) || _testPath.status != NavMeshPathStatus.PathComplete)
            {
                _coordinator.ReleaseCoverPoint(this);
                _currentCover = null;
                return false;
            }
            _maneuver = order;
            _returningToExistingCover = false;
            float budget = (order == Maneuver.Bound || order == Maneuver.Press) ? 2.5f :
                (order == Maneuver.Perch ? 10f : 6f);
            _endOrder = Time.time + budget;
            _nextCoverEvalTime = _endOrder;
            EnterState(EnemyState.AdvanceCover);
            return true;
        }

        private void FinishManeuver(bool arrived)
        {
            if (_maneuver == Maneuver.Bound && Paired)
            {
                _myTurn = false;
                _partner._myTurn = true;
                _partner._changeover = _changeover = Time.time + (arrived ? .2f : .75f);
                if (arrived) _nextBurstAllowedTime = Mathf.Min(_nextBurstAllowedTime, Time.time + .1f);
            }
            _maneuver = Maneuver.None;
            _nextOrder = Time.time + .34f;
        }

        private bool ContinueManeuver(Vector3 chest, bool visible)
        {
            float now = Time.time;
            bool arrived = HasArrivedAtDestination(.82f) && (_goal - transform.position).sqrMagnitude < 3.24f;
            bool closeFight = visible && (chest - transform.position).sqrMagnitude < 6.5f * 6.5f;
            bool lostCover = _maneuver == Maneuver.Bound && (!Paired ||
                (now - _stateEnterTime > .65f && (_partner._isReloading || now > _partner._coveringUntil + .3f)));
            bool engage = visible && (_maneuver == Maneuver.Search || _maneuver == Maneuver.Regroup ||
                (now - _stateEnterTime > 1.35f && _maneuver != Maneuver.Bound &&
                 (_maneuver != Maneuver.Perch || Time.time - _lastTookDamageTime < .6f)));
            bool unreachable = !_agent.enabled || !_agent.isOnNavMesh ||
                (!_agent.pathPending && _agent.pathStatus != NavMeshPathStatus.PathComplete);
            if (arrived || closeFight || lostCover || engage || unreachable || now >= _endOrder)
            {
                FinishManeuver(arrived);
                if (!arrived)
                {
                    _coordinator.ReleaseCoverPoint(this);
                    _currentCover = null;
                }
                if (visible && !_isReloading && now >= _nextBurstAllowedTime &&
                    _coordinator.RequestFireToken(this, _targetingPlayer))
                    EnterState(EnemyState.PeekFire);
                else EnterState(EnemyState.InCover);
                return true;
            }
            TryKickBlockingDoorAhead(forceImmediate: false);
            enemyAnimator?.SetSprinting(GetAgentHorizontalSpeed() > archetype.WalkSpeed * .6f);
            enemyAnimator?.SetAiming(false, chest);
            return true;
        }

        private bool TryBound()
        {
            if (!Paired || !_myTurn || Time.time < _changeover || _partner._isReloading ||
                _partner._maneuver != Maneuver.None || Time.time >= _partner._coveringUntil ||
                (transform.position - _partner.transform.position).sqrMagnitude > 25f * 25f ||
                (_partner._coveringPoint - transform.position).sqrMagnitude < 7f * 7f) return false;
            _changeover = Time.time + .4f;
            return StartManeuver(Maneuver.Bound, _partner._coveringPoint);
        }

        private bool TickTactics(Vector3 eye, Vector3 chest, bool visible)
        {
            float now = Time.time;
            if (_state == EnemyState.EvadeGrenade || _state == EnemyState.HitStagger || _state == EnemyState.Dead)
                return false;
            if (_maneuver != Maneuver.None) return ContinueManeuver(chest, visible);
            if (now < _nextOrder || _isReloading) return false;
            _nextOrder = now + .21f;
            FindArenaPartner();
            float dist = Vector3.Distance(transform.position, chest);
            if (visible && dist < 5f) return false;
            if (_state == EnemyState.PeekFire)
                return !InDuelMove && !_isBreachBurstActive && _burstShotIndex == 0 && TryBound();

            if (_displacedUntil > now)
            {
                _displacedUntil = -1f;
                if (StartManeuver(Maneuver.Withdraw, _lastKnownTargetPos)) return true;
            }
            if (_tryDetour)
            {
                _tryDetour = false;
                // Only a remembered position and direction, no access to the killer's new location.
                if (StartManeuver(Maneuver.Detour, _memory.Threat)) return true;
            }
            if (Paired)
            {
                if (TryBound()) return true;
                float separation = Vector3.Distance(transform.position, _partner.transform.position);
                if (separation > 19f && !visible && now >= _nextRally && _arenaParticipant &&
                    (_myTurn || separation > 35f))
                {
                    _nextRally = now + 5f;
                    if (StartManeuver(Maneuver.Regroup, _partner.transform.position)) return true;
                }
                if (visible && (_partner._maneuver == Maneuver.Bound || _partner._isReloading || !_myTurn) &&
                    now >= _nextBurstAllowedTime && dist < ActiveWeaponProfile.MaxAttackRange &&
                    _coordinator.RequestFireToken(this, _targetingPlayer))
                {
                    // Hold and cover from here. Don't walk towards a distant reserved peek in mid-burst.
                    if (_currentCover != null && (transform.position - _currentCover.CoverPosition).sqrMagnitude > 5f)
                    {
                        _coordinator.ReleaseCoverPoint(this);
                        _currentCover = null;
                    }
                    EnterState(EnemyState.PeekFire);
                    return true;
                }
            }
            bool runIn = HasMomentum && TrickReady && now >= _nextOpenMove && !_isKillhouseClearDefender &&
                now - _trackStart < .46f && dist < Mathf.Lerp(10f, 21f, DuelSkill);
            if (visible && _targetingPlayer && now >= _nextBurstAllowedTime && _ammoInMag > 0 &&
                (runIn || HoldingStill || Readiness > .12f) && dist < ActiveWeaponProfile.MaxAttackRange &&
                (_coordinator == null || _coordinator.RequestFireToken(this, true)))
            {
                EnterState(EnemyState.PeekFire);
                return true;
            }
            if (!_arenaParticipant) return false;
            if (IsMarksman && now >= _nextPerch && (_firstLook || transform.position.y < 1.65f))
            {
                _firstLook = false;
                _nextPerch = now + 7f;
                if (StartManeuver(Maneuver.Perch, visible ? eye : _lastKnownTargetPos)) return true;
            }
            if ((Hunting || RivalTarget) && !visible && now < _contactUntil && now > _nextSearch &&
                (_contact - transform.position).sqrMagnitude > 6f * 6f)
            {
                _nextSearch = now + 2.1f;
                if ((_contact - _lastSearch).sqrMagnitude > 6.25f || now > _seenPlayerUntil + 3f)
                {
                    _lastSearch = _contact;
                    if (StartManeuver(Maneuver.Search, _contact)) return true;
                }
            }
            if (PressesTarget && visible && now >= _nextBurstAllowedTime && now > _nextPush &&
                dist < Mathf.Min(ActiveWeaponProfile.MaxAttackRange, 23f) && _coordinator != null &&
                _coordinator.RequestFireToken(this, _targetingPlayer))
            {
                if (_currentCover != null && (_currentCover.CoverPosition - transform.position).sqrMagnitude > 5f)
                {
                    _coordinator.ReleaseCoverPoint(this);
                    _currentCover = null;
                }
                EnterState(EnemyState.PeekFire);
                return true;
            }
            return false;
        }

        private bool AfterBurst()
        {
            float now = Time.time;
            if (_isReloading) return false;
            if (TryBound()) return true;
            if (_isKillhouseClearDefender || !_arenaParticipant) return false;
            if (PressesTarget && _burstShotIndex > 0 && now >= _nextPush &&
                now - _lastSawTargetTime < 1.8f && (_lastKnownTargetPos - transform.position).sqrMagnitude > 8f * 8f)
            {
                _nextPush = now + 2.6f;
                if (StartManeuver(Maneuver.Press, _lastKnownTargetPos)) return true;
            }
            if (IsMarksman && _burstShotIndex > 0 && now >= _nextPerch && now - _lastTookDamageTime < 3f)
            {
                _nextPerch = now + 7f;
                if (StartManeuver(Maneuver.Perch, _lastKnownTargetPos)) return true;
            }
            return false;
        }
    }
}

using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    public sealed partial class TacOpsEnemyAI
    {
        // This is a short example, not a recording of inputs or world coordinates. Only
        // the roster slot that lost the fight gets a copy, and only during the rivalry.
        internal enum Gesture : byte { Step, Slide, Jump, Duck, Lean, Plant }

        internal struct Beat
        {
            public Gesture Kind;
            public int Side, Forward;
            public float At;
        }

        internal struct DuelImprint
        {
            private Beat _first, _second, _third, _fourth;
            public int Count, Burst, Shots;
            public float Pause, LastShot;

            public Beat At(int i) => i switch { 0 => _first, 1 => _second, 2 => _third, _ => _fourth };

            public void Record(Gesture kind, int side, int forward, float now, bool refining = false)
            {
                if (Count > 0)
                {
                    Beat prev = At(Count - 1);
                    float gap = now - prev.At;
                    // The pose can reach us a frame before the first displacement. Refine
                    // the launch direction without adding a second gesture to the sequence.
                    if (refining)
                    {
                        if (kind != prev.Kind || gap >= .115f || (side == 0 && forward == 0)) return;
                        now = prev.At;
                        Count--;
                    }
                    else
                    {
                        if (gap < .12f && kind == prev.Kind && side == prev.Side) return;
                        if (gap > 1.22f || prev.Kind == Gesture.Plant) Count = 0;
                        // A running start and the resulting slide should read as one action.
                        else if (prev.Kind == Gesture.Step && kind != Gesture.Step && gap < .22f) Count--;
                        else if (kind == Gesture.Step && gap < .16f) return;
                    }
                }
                if (Count == 4)
                {
                    _first = _second;
                    _second = _third;
                    _third = _fourth;
                    Count--;
                }
                var beat = new Beat { Kind = kind, Side = side, Forward = forward, At = now };
                switch (Count++)
                {
                    case 0: _first = beat; break;
                    case 1: _second = beat; break;
                    case 2: _third = beat; break;
                    default: _fourth = beat; break;
                }
            }

            public void Shot(float now)
            {
                float gap = now - LastShot;
                if (Shots > 0 && gap > .225f)
                {
                    if (gap < 1.1f)
                    {
                        Burst = Shots;
                        Pause = gap;
                    }
                    else { Burst = 0; Pause = 0f; }
                    Shots = 0;
                }
                Shots = Mathf.Min(Shots + 1, 12);
                LastShot = now;
            }
        }

        private struct Observation
        {
            public DuelImprint Example;
            public int Player;
            public float LastSeen;
            public bool Visible;
            private bool _jump, _slide, _duck;
            private int _leanSign, _stepSign;
            private Vector3 _position;
            private float _stepSince, _restSince;
            private bool _stepped;

            public void See(int player, float now, Transform subject, bool airborne, bool slide, bool duck, float lean)
            {
                float dt = now - LastSeen;
                Vector3 delta = subject.position - _position;
                bool switched = Player != player || dt > 1.6f || delta.sqrMagnitude > 25f;
                if (switched) this = default;
                bool continuous = Visible && dt > .0001f && dt < .18f;
                if (!continuous)
                {
                    _jump = _slide = _duck = _stepped = false;
                    _leanSign = _stepSign = 0;
                    _restSince = now;
                }
                LastSeen = now;
                Player = player;
                Visible = true;
                _position = subject.position;
                Vector3 velocity = continuous ? delta / dt : Vector3.zero;
                float across = Vector3.Dot(velocity, subject.right);
                float along = Vector3.Dot(velocity, subject.forward);
                int side = across > 1.05f ? 1 : across < -1.05f ? -1 : 0;
                int advance = along > 1.3f ? 1 : along < -1.3f ? -1 : 0;
                int bank = lean > .42f ? 1 : lean < -.42f ? -1 : 0;
                bool jump = airborne && !slide;
                duck &= !jump && !slide;
                if (slide)
                    Example.Record(Gesture.Slide, side, advance, now, _slide);
                else if (jump && velocity.y > 1.3f)
                    Example.Record(Gesture.Jump, side, advance, now, _jump);
                else if (duck && !_duck && !_slide)
                    Example.Record(Gesture.Duck, side, 0, now);
                else if (!slide && !jump && bank != 0 && bank != _leanSign)
                    Example.Record(Gesture.Lean, bank, 0, now);

                if (slide || jump || bank != 0 || duck) side = 0;
                if (_stepSign != side)
                {
                    _stepSign = side;
                    _stepSince = now;
                    _stepped = false;
                }
                if (side != 0 && !_stepped && now - _stepSince >= .067f)
                {
                    Example.Record(Gesture.Step, side, advance, now);
                    _stepped = true;
                }
                if (velocity.sqrMagnitude > .7f || jump || slide || duck || bank != 0) _restSince = now;
                if (now - _restSince > .52f && Example.Shots >= 3 && now - Example.LastShot < .21f &&
                    (Example.Count == 0 || now - Example.At(Example.Count - 1).At > 1.1f))
                    Example.Record(Gesture.Plant, 0, 0, now);
                _jump = jump && (_jump || velocity.y > 1.3f);
                _slide = slide;
                _duck = duck;
                _leanSign = bank;
            }
        }

        private Observation _study;
        private bool _remoteAir, _remoteCrouch, _remoteSlide;
        private int _copyIndex;
        private float _copyNext, _copyAllowed;
        private bool Copying => _copyIndex > 0;
        private bool RivalTarget => IsRival && FightingHuman &&
            _memory.Opponent == (_targetingPlayer ? 0 : _targetBot.LanId);
        internal int DefeatedBy { get; private set; } = -1;

        private void StudyDuel(bool visible)
        {
            if (!visible || !_arenaParticipant || LanId >= 0 || !FightingHuman ||
                (_targetingPlayer && (!_playerMotor || _playerMotor.IsVaulting)))
            {
                _study.Visible = false;
                return;
            }
            if (_targetingPlayer)
                _study.See(0, Time.time, _playerTransform, !_playerMotor.IsGrounded,
                    _playerMotor.IsSliding, _playerMotor.IsCrouching, _playerMotor.LeanNormalized);
            else
                _study.See(_targetBot.LanId, Time.time, _targetBot.transform, _targetBot._remoteAir,
                    _targetBot._remoteSlide, _targetBot._remoteCrouch, _targetBot._lean);
        }

        // Called once before raycasts, so a lethal round belongs to the observed burst too.
        internal static void ObserveDischarge(int player, Vector3 origin)
        {
            var squad = TacOpsSquadCoordinator.Instance;
            if (!squad) return;
            var units = squad.ActiveUnits;
            float now = Time.time;
            for (int i = 0; i < units.Count; i++)
            {
                var bot = units[i];
                if (bot && bot.IsAlive && bot._study.Visible && bot._study.Player == player &&
                    now - bot._study.LastSeen <= .15f && bot.HasLineOfSightTo(origin))
                    bot._study.Example.Shot(now);
            }
        }

        internal void KeepExample(ref DuelHistory history, float now)
        {
            if (history.Opponent != _study.Player || now - _study.LastSeen > 1.5f) return;
            var example = _study.Example;
            int burst = history.Imitation.Burst;
            float pause = history.Imitation.Pause;
            if (example.Count > 0 && now - example.At(example.Count - 1).At <= 2.4f)
            {
                // A very brief second sighting should not erase a full combination.
                var old = history.Imitation;
                if (example.Count >= 2 || old.Count < 2 || now - old.At(old.Count - 1).At > 28f)
                    history.Imitation = example;
            }
            if (now - example.LastShot <= 1.2f && (example.Burst > 0 || example.Shots >= 3))
            {
                burst = example.Burst > 0 ? example.Burst : example.Shots;
                pause = example.Pause;
            }
            history.Imitation.Burst = burst;
            history.Imitation.Pause = pause;
        }

        private void MatchBurst(BotWeaponCombatProfile profile, bool followup)
        {
            if (_ammoInMag <= 0 || !RivalTarget || _isBreachBurstActive || profile.BurstMaxShots <= 1) return;
            int length = _memory.Imitation.Burst;
            if (length <= 0) return;
            _shotsRemainingInBurst = Mathf.Clamp(length, 1, Mathf.Min(_ammoInMag, profile.BurstMaxShots));
            if (followup && _memory.Imitation.Pause > 0f)
                _nextBurstShotTime = Mathf.Max(_nextBurstShotTime, _lastShotTime +
                    Mathf.Clamp(_memory.Imitation.Pause, .22f, .68f));
        }

        private bool TickImitation(Vector3 eye, float range, bool visible)
        {
            float now = Time.time;
            ref var example = ref _memory.Imitation;
            if (!visible || !RivalTarget || example.Count == 0 || range > ExchangeRange || range <= 1.15f ||
                _isBreachBurstActive || _isReloading || _pendingGrenadeThrow || _ammoInMag <= 0 ||
                _knockbackRemaining > 0f || now < _microStaggerEndTime || !_agent || !_agent.enabled ||
                !_agent.isOnNavMesh || _agent.isOnOffMeshLink)
            {
                _copyIndex = 0;
                return false;
            }
            if (InDuelMove) return Copying;
            if (!Copying)
            {
                if (now < _copyAllowed || _stepsLeft > 0 || _shotsRemainingInBurst <= 0) return false;
                if (now - _stateEnterTime < Mathf.Lerp(.23f, .055f, DuelSkill)) return true;
                _exchange = Exchange.None;
                _copyIndex = 1;
                _copyNext = now;
                _copyAllowed = now + .85f;
            }
            if (now < _copyNext) return true;
            int i = _copyIndex - 1;
            int limit = Mathf.Min(example.Count, 1 + (int)TacOpsMatchSettings.Difficulty);
            if (i >= limit)
            {
                _copyIndex = 0;
                _copyAllowed = now + Mathf.Lerp(3.4f, 1.45f, DuelSkill);
                _nextShift = _nextExchange = now;
                return false;
            }

            Beat beat = example.At(i);
            float duration = i + 1 < limit ? example.At(i + 1).At - beat.At :
                beat.Kind == Gesture.Plant ? .65f : .32f;
            duration = Mathf.Clamp(duration, .17f, .92f) * Mathf.Lerp(1.24f, 1f, DuelSkill);
            _activePeekLeanTarget = _leanGoal = _dipGoal = 0f;
            if (!CopyTravel(beat, eye, range))
            {
                float sign = beat.Side;
                float strength = Mathf.Lerp(.56f, 1f, DuelSkill) * (BracedRole ? .64f : 1f);
                if (beat.Kind == Gesture.Lean || beat.Kind == Gesture.Step || beat.Kind == Gesture.Jump)
                    _leanGoal = sign * strength;
                if (beat.Kind == Gesture.Duck || beat.Kind == Gesture.Slide)
                {
                    _dipGoal = strength;
                    _leanGoal = .34f * sign;
                }
                LimitEvasion(eye);
            }
            else duration = Mathf.Max(duration, _moveDuration + .042f);
            _copyIndex++;
            _copyNext = now + duration;
            _nextShift = _copyNext;
            return true;
        }

        private bool CopyTravel(Beat beat, Vector3 eye, float range)
        {
            if (BracedRole || beat.Kind == Gesture.Duck || beat.Kind == Gesture.Lean || beat.Kind == Gesture.Plant)
                return false;
            Vector3 front = Vector3.ProjectOnPlane(eye - transform.position, Vector3.up).normalized;
            if (front.sqrMagnitude < .9f) return false;
            int side = beat.Side, forward = beat.Forward;
            if (beat.Kind == Gesture.Slide && side == 0 && forward == 0) forward = 1;
            if (forward > 0 && range < (beat.Kind == Gesture.Slide ? 5.4f : 3.6f)) forward = 0;
            if (beat.Kind == Gesture.Jump && side == 0 && forward == 0)
            {
                var origin = _agent.nextPosition;
                if (Physics.CheckCapsule(origin + Vector3.up * 1.6f, origin + Vector3.up * (JumpClearance - .29f),
                    .29f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore)) return false;
                BeginDuelStep(DuelMove.Jump, Vector3.zero, 0f, false, front);
                return true;
            }
            Vector3 direction = (Vector3.Cross(Vector3.up, front) * side + front * forward).normalized;
            if (direction.sqrMagnitude < .9f) return false;
            DuelMove move = beat.Kind == Gesture.Slide ? DuelMove.Slide :
                beat.Kind == Gesture.Jump ? DuelMove.Jump : DuelMove.Cut;
            float length = move == DuelMove.Slide ? 3.55f : move == DuelMove.Jump ? 2.14f : 1.32f;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (TryTravel(_agent.nextPosition + direction * length, eye, move, out var travel))
                {
                    BeginDuelStep(move, travel, side, false, front);
                    return true;
                }
                length *= .73f;
            }
            return false;
        }
    }
}

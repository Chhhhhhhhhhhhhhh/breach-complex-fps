using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    public sealed partial class TacOpsEnemyAI
    {
        // Commit to several related moves. The next landing is checked against current geometry
        // only after the previous step has finished, so a new obstruction cancels the sequence.
        private enum Exchange { None, Rebound, Cutback, LowStep, SlideExit, Weave }
        private Exchange _exchange, _lastExchange;
        private int _stepsLeft, _stepIndex;
        private float _nextStep, _nextExchange, _nextShift, _leanGoal, _dipGoal;
        private float _lean, _dip, _leanSpeed, _dipSpeed;
        private const float ExchangeRange = 26f;
        private bool FightingHuman => _targetingPlayer || (_targetBot && _targetBot.LanId >= 0 && _targetBot.LanId < LanRoom.Humans);
        private bool BracedRole => IsMarksman || Role == EnemyRole.HeavyGunner;
        private bool Chaining => Copying || _stepsLeft > 0 || (_exchange != Exchange.None && InDuelMove);

        private void ResetExchange(bool full)
        {
            _copyIndex = 0;
            _exchange = Exchange.None;
            _stepsLeft = _stepIndex = 0;
            _nextStep = _nextShift = -1f;
            _leanGoal = _dipGoal = 0f;
            if (!full) return;
            _lastExchange = Exchange.None;
            _nextExchange = -1f;
            _lean = _dip = _leanSpeed = _dipSpeed = 0f;
            enemyAnimator?.SetEvasion(0f, 0f);
            if (_capsule) AdjustDuelCapsule(0f, 0f, 0f);
        }

        private bool UsesCloseFootwork(float distance) =>
            TacOpsMatchSettings.Difficulty != BotDifficulty.Recruit &&
            distance <= ExchangeRange && distance > 1.15f && !_isBreachBurstActive;

        private Exchange ChooseExchange(float distance, float skill)
        {
            if (BracedRole) return Exchange.Weave;
            if (distance < 2.25f) return Exchange.LowStep;
            float roll = Random.value;
            bool close = distance < 15f;
            float jump = (close ? .48f : .32f) * skill;
            if (UnderPressure || Readiness > .2f) jump += .08f * skill;
            if (_lastExchange == Exchange.Rebound) jump *= .4f;
            if (Time.time >= _nextTrick)
            {
                if (roll < jump) return Exchange.Rebound;
                if (roll < jump + .18f && distance > 3.8f && _lastExchange != Exchange.SlideExit)
                    return Exchange.SlideExit;
            }
            if (_lastExchange != Exchange.Weave && Random.value < .32f) return Exchange.Weave;
            if (_lastExchange == Exchange.Cutback) return Exchange.LowStep;
            return Random.value < .56f ? Exchange.Cutback : Exchange.LowStep;
        }

        private void TickExchange(Vector3 eye, float distance, bool visible)
        {
            float now = Time.time;
            if (!visible || !UsesCloseFootwork(distance) || _pendingGrenadeThrow || _isReloading ||
                _ammoInMag <= 0 || _knockbackRemaining > 0f || now < _microStaggerEndTime)
            {
                ResetExchange(false);
                return;
            }
            if (InDuelMove || _shotsRemainingInBurst <= 0 || now < _nextStep ||
                !_agent || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink) return;

            float skill = DuelSkill;
            if (_stepsLeft == 0)
            {
                if (now < _nextExchange || now - _stateEnterTime < Mathf.Lerp(.25f, .045f, skill)) return;
                float chance = .2f + .82f * skill + (UnderPressure ? .12f : 0f);
                if (!FightingHuman) chance *= .77f;
                if (distance > 19f) chance *= .82f;
                if (Random.value > chance)
                {
                    _nextExchange = now + Mathf.Lerp(1.35f, .41f, skill);
                    return;
                }
                _exchange = _lastExchange = ChooseExchange(distance, skill);
                _stepIndex = 0;
                int rank = (int)TacOpsMatchSettings.Difficulty;
                _stepsLeft = _exchange switch
                {
                    Exchange.Rebound => rank == 3 ? Random.Range(3, 5) : rank,
                    Exchange.SlideExit => rank == 3 ? 3 : rank,
                    Exchange.Weave => 1,
                    _ => rank + Random.Range(0, 2)
                };
                _nextShift = 0f;
                if (_exchange == Exchange.Weave)
                {
                    _stepsLeft = 0;
                    _nextExchange = now + Random.Range(.68f, 1.16f);
                    return;
                }
            }

            DuelMove move = _exchange switch
            {
                Exchange.Rebound => DuelMove.Jump,
                Exchange.SlideExit when _stepIndex == 0 => DuelMove.Slide,
                Exchange.SlideExit when _stepIndex == 1 && skill > .9f => DuelMove.Jump,
                _ => DuelMove.Cut
            };
            Vector3 front = Vector3.ProjectOnPlane(eye - transform.position, Vector3.up).normalized;
            if (front.sqrMagnitude < .9f) return;
            Vector3 right = Vector3.Cross(Vector3.up, front);
            float side = _lastSide != 0f ? -_lastSide : (Random.value < .5f ? -1f : 1f);
            if (_stepIndex == 0 && HasMomentum && Mathf.Abs(Vector3.Dot(_strideVelocity, right)) > 1.1f)
                side = Mathf.Sign(Vector3.Dot(_strideVelocity, right));

            float length = move switch
            {
                DuelMove.Slide => Random.Range(3.05f, 4.15f),
                DuelMove.Jump => Random.Range(1.52f, 2.38f) + skill * .32f,
                _ when _exchange == Exchange.Cutback && _stepIndex == 0 => Random.Range(.64f, .99f),
                _ => Random.Range(1.05f, 1.92f)
            };
            // Retreat on point-blank passes, close diagonally at medium range.
            float advance = distance < 4.6f ? -.64f :
                (Role == EnemyRole.Rusher && distance > 7f ? .63f : Random.Range(-.22f, .35f));
            if (_stepIndex > 0 && move == DuelMove.Jump && Random.value < .3f) advance *= -1f;

            bool launched = false;
            for (int attempt = 0; attempt < 6; attempt++, side = -side)
            {
                if (attempt == 4) move = DuelMove.Cut;
                float run = attempt < 2 ? length : attempt < 4 ? length * .78f : .74f;
                var direction = (right * side + front * (attempt < 2 ? advance : 0f)).normalized;
                if (!TryTravel(_agent.nextPosition + direction * run, eye, move, out Vector3 travel)) continue;
                BeginDuelStep(move, travel, side, false, front);
                launched = true;
                break;
            }
            if (!launched)
            {
                _exchange = Exchange.Weave;
                _stepsLeft = 0;
                _nextExchange = now + Random.Range(.44f, .79f);
                return;
            }
            _stepIndex++;
            _stepsLeft--;
            _nextShift = 0f;
            _nextStep = now + _moveDuration + Mathf.Lerp(.21f, .035f, skill) + Random.Range(0f, .055f);
            _nextExchange = _nextStep + Mathf.Lerp(1.66f, .15f, skill) * Random.Range(.78f, 1.22f);
        }

        // Weight shifts keep running between foot plants. Airborne and sliding poses take priority.
        private void UpdateEvasion(bool visible, Vector3 eye)
        {
            float now = Time.time;
            float distance = Vector3.Distance(eye, transform.position);
            bool active = visible && _state == EnemyState.PeekFire && (Copying || UsesCloseFootwork(distance)) &&
                !CarryingMove && _duelMove != DuelMove.Shoulder && !_isReloading && !_pendingGrenadeThrow &&
                _knockbackRemaining <= 0f && now >= _microStaggerEndTime;
            if (!active)
            {
                if (_lean == 0f && _dip == 0f && _leanGoal == 0f && _dipGoal == 0f) return;
                _leanGoal = _dipGoal = _nextShift = 0f;
            }
            else if (!Copying && now >= _nextShift)
            {
                float skill = DuelSkill;
                bool weaving = _exchange == Exchange.Weave;
                float beat = Mathf.Lerp(.59f, .205f, skill) * Random.Range(.84f, 1.23f);
                _nextShift = now + beat * (weaving ? .92f : 1.1f);
                float sign = _leanGoal != 0f ? -Mathf.Sign(_leanGoal) :
                    (_lastSide != 0f ? _lastSide : (Random.value > .5f ? 1f : -1f));
                float amplitude = Mathf.Lerp(.14f, 1f, skill) * (weaving ? 1f : Random.Range(.60f, .88f));
                if (distance > 17f) amplitude *= .80f;
                if (BracedRole) amplitude *= .56f;
                if (Mathf.Abs(_activePeekLeanCurrent) > .28f) amplitude *= .44f;
                _leanGoal = sign * amplitude;
                bool dip = _exchange == Exchange.LowStep || (weaving && _dipGoal < .45f && Random.value < .68f);
                _dipGoal = (dip ? Random.Range(.73f, 1f) : Random.Range(.09f, .38f)) * skill;
                if (BracedRole) _dipGoal *= .55f;
                LimitEvasion(eye);
            }
            float ease = active ? Mathf.Lerp(.112f, .066f, DuelSkill) : .053f;
            _lean = Mathf.SmoothDamp(_lean, _leanGoal, ref _leanSpeed, ease);
            _dip = Mathf.SmoothDamp(_dip, _dipGoal, ref _dipSpeed, ease);
            if (!active && Mathf.Abs(_lean) < .003f && _dip < .003f)
                _lean = _dip = _leanSpeed = _dipSpeed = 0f;
            enemyAnimator?.SetEvasion(_lean, _dip);
            if (!CarryingMove) AdjustDuelCapsule(0f, 0f, 0f);
        }

        private void LimitEvasion(Vector3 eye)
        {
            var shoulder = transform.position + Vector3.up * 1.52f;
            if (_leanGoal != 0f && Physics.SphereCast(shoulder, .17f, transform.right * Mathf.Sign(_leanGoal),
                out var wall, .37f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                _leanGoal *= Mathf.InverseLerp(.045f, .37f, wall.distance);
            if (_dipGoal > .48f && Physics.Linecast(shoulder - Vector3.up * (.36f * _dipGoal), eye,
                TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore)) _dipGoal = .15f;
        }
    }
}

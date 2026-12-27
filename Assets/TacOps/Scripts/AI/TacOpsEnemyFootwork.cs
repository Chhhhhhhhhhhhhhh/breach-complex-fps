using UnityEngine;
using UnityEngine.AI;
using TacOps.Contracts;
using TacOps.Audio;
using TacOps.VFX;

namespace TacOps.AI
{
    public sealed partial class TacOpsEnemyAI
    {
        private enum DuelMove { None, Shoulder, Slice, Wide, Slide, Jump, Cut }
        private DuelMove _duelMove, _lastMove;
        private Vector3 _moveStart, _travel, _restCenter;
        private float _moveStartTime, _moveDuration, _movePhase, _jumpHeight, _restHeight;
        private float _nextTrick, _nextOpenMove, _nextShoulder, _lastSide, _underFireUntil;
        private CapsuleCollider _capsule;
        private int _followups;
        private bool InDuelMove => _duelMove != DuelMove.None;
        private bool NearCover => _currentCover &&
            (transform.position - _currentCover.CoverPosition).sqrMagnitude <= 1.65f * 1.65f;
        private bool UnderPressure => Time.time < _underFireUntil || Time.time - _lastTookDamageTime < .65f;
        private bool TrickReady => Time.time >= _nextTrick && !IsMarksman && Role != EnemyRole.HeavyGunner;
        private bool HasMomentum => _strideVelocity.sqrMagnitude > 1.85f * 1.85f;
        private bool CarryingMove => _duelMove == DuelMove.Slide || _duelMove == DuelMove.Jump;
        private const float JumpClearance = 2.58f;

        private void ResetDuelMoves()
        {
            EndDuelMove();
            ResetExchange(true);
            _capsule = bodyCollider as CapsuleCollider;
            if (_capsule)
            {
                _restHeight = _capsule.height;
                _restCenter = _capsule.center;
            }
            _nextTrick = _nextOpenMove = _nextShoulder = _underFireUntil = -1f;
            _lastSide = 0f;
            _lastMove = DuelMove.None;
            _followups = 0;
        }

        private void EndDuelMove()
        {
            if (!InDuelMove) return;
            _duelMove = DuelMove.None;
            if (_capsule)
            {
                _capsule.height = _restHeight;
                _capsule.center = _restCenter;
            }
            enemyAnimator?.SetDuelPose(Vector3.zero, 0f, 0f, 0f);
        }

        private DuelMove PickMove(bool covered, float roll)
        {
            float skill = DuelSkill;
            if (TrickReady)
            {
                float chance = .055f + skill * .59f + .33f * skill * (1f - skill);
                if (_targetingPlayer && (UnderPressure || Readiness > .16f || HasMomentum || !covered))
                    chance += .20f * skill;
                if (_lastMove == DuelMove.Shoulder) chance += .13f * skill;
                if (_lastMove == DuelMove.Jump || _lastMove == DuelMove.Slide) chance *= .82f;
                chance = Mathf.Min(.91f, chance);
                if (roll < chance)
                {
                    bool jump = roll < chance * (.39f * skill);
                    if (_lastMove == DuelMove.Jump) jump = false;
                    if (_lastMove == DuelMove.Slide && skill > .6f && roll < chance * .7f) jump = true;
                    return jump ? DuelMove.Jump : DuelMove.Slide;
                }
                roll = (roll - chance) / (1f - chance);
            }
            if (covered && Time.time >= _nextShoulder && _lastMove != DuelMove.Shoulder &&
                roll < .05f + skill * .19f) return DuelMove.Shoulder;
            return roll < .45f + .21f * skill ? DuelMove.Wide : DuelMove.Slice;
        }

        // One decision per opportunity. Set the retry time even for a failed roll or a blocked lane.
        // This also lets a bot that first saw the player while standing dodge a later burst.
        private void ConsiderCounterMove(Vector3 threatEye, bool visible)
        {
            if (InDuelMove || !_targetingPlayer || !visible || _sampleCount == 0 || !TrickReady ||
                Time.time < _nextOpenMove || _shotsRemainingInBurst <= 0 || _isBreachBurstActive ||
                Time.time < _microStaggerEndTime) return;

            float observed = Time.time - _trackStart;
            bool crossing = observed > Mathf.Lerp(.42f, .21f, DuelSkill) && _stillDuration < .045f;
            if (!UnderPressure && !crossing) return;
            if ((threatEye - transform.position).sqrMagnitude > 24f * 24f) return;
            TryDuelMove(threatEye, false);
        }

        private bool TryDuelMove(Vector3 threatEye, bool covered)
        {
            if (!_agent || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink ||
                _knockbackRemaining > 0f || _isReloading || Time.time < _microStaggerEndTime ||
                _pendingGrenadeThrow || _isBreachBurstActive || _ammoInMag <= 0) return false;

            float skill = DuelSkill;
            float now = Time.time;
            Vector3 front = Vector3.ProjectOnPlane(threatEye - transform.position, Vector3.up);
            float range = front.magnitude;
            if (range < 2.7f) return false;
            if (!covered)
            {
                if (UsesCloseFootwork(range)) return false;
                if (now < _nextOpenMove || IsMarksman || Role == EnemyRole.HeavyGunner || range > 24f)
                    return false;
                if (_targetingPlayer && !UnderPressure &&
                    (_sampleCount == 0 || (!HasMomentum && (now - _trackStart < .2f ||
                    _stillDuration > .045f || Readiness > .1f)))) return false;
                if (HoldingStill && !UnderPressure && !HasMomentum) return false;
                _nextOpenMove = now + Mathf.Lerp(2.3f, .86f, skill);
                float probability = .10f + skill * .53f + .40f * skill * (1f - skill) + (UnderPressure ? .16f : 0f);
                if (_targetingPlayer) probability += .18f * skill;
                if (Role == EnemyRole.Rusher || HasMomentum) probability += .11f;
                if (Random.value > Mathf.Min(.95f, probability)) return false;
            }
            else if (HoldingStill && !UnderPressure && !HasMomentum) return false;

            front.Normalize();
            Vector3 right = covered ? _currentCover.transform.right : Vector3.Cross(Vector3.up, front);
            right = Vector3.ProjectOnPlane(right, Vector3.up).normalized;
            float side = Random.value < .5f ? -1f : 1f;
            float lateralSpeed = Vector3.Dot(_strideVelocity, right);
            if (!covered && Mathf.Abs(lateralSpeed) > 1.3f)
                side = Mathf.Sign(lateralSpeed);
            else if (_lastSide != 0f && Random.value < .48f + skill * .34f) side = -_lastSide;
            DuelMove move = PickMove(covered, Random.value);
            float distance = move switch
            {
                DuelMove.Shoulder => Random.Range(.67f, .96f),
                DuelMove.Slice => Random.Range(.78f, 1.22f),
                DuelMove.Wide => Random.Range(1.38f, 1.98f),
                DuelMove.Slide => Random.Range(3.08f, 3.88f) + .65f * skill,
                _ => Random.Range(1.83f, 2.36f) + .53f * skill
            };
            if (IsMarksman || Role == EnemyRole.HeavyGunner) distance = Mathf.Min(distance, 1.25f);

            bool trick = move == DuelMove.Slide || move == DuelMove.Jump;
            // Preserve a run into a diagonal cut. At a corner, clear the near edge first.
            float advance = !covered && trick ? Mathf.InverseLerp(3f, 7f, range) *
                (Role == EnemyRole.Rusher || PressesTarget ? 1.16f : .67f) : 0f;
            DuelMove fallbackMove = move == DuelMove.Slide ? DuelMove.Jump : DuelMove.Slide;
            Vector3 anchor = covered ? _currentCover.GetNavMeshCoverPosition() : _agent.nextPosition;
            for (int attempt = 0; attempt < (trick ? 6 : 2); attempt++, side = -side)
            {
                if (covered && !(side > 0f ? _currentCover.AllowPeekRight : _currentCover.AllowPeekLeft)) continue;
                // Try the other side, then a shorter line. Swap tricks only if neither side fits.
                if (attempt >= 4)
                {
                    if (skill < .3f) break;
                    move = fallbackMove;
                }
                float run = attempt < 2 ? distance : attempt < 4 ? distance * .74f :
                    (move == DuelMove.Slide ? 2.74f : 2.04f);
                float bias = attempt < 2 ? advance : 0f;
                Vector3 direction = (right * side + front * bias).normalized;
                Vector3 destination = anchor + direction * run;
                if (!TryTravel(destination, threatEye, move, out var travel)) continue;

                BeginDuelStep(move, travel, side, covered, front);
                return true;
            }
            return false;
        }

        private void BeginDuelStep(DuelMove move, Vector3 travel, float side, bool covered, Vector3 front)
        {
            float now = Time.time, skill = DuelSkill;
            _lastSide = side;
            _moveStart = _agent.nextPosition;
            _travel = travel;
            _duelMove = _lastMove = move;
            _moveStartTime = now;
            _movePhase = 0f;
            _jumpHeight = move == DuelMove.Jump ? Mathf.Lerp(.37f, .59f, skill) * Random.Range(.79f, 1f) : 0f;
            _moveDuration = move switch
            {
                DuelMove.Shoulder => Mathf.Lerp(.62f, .39f, skill),
                DuelMove.Slide => Mathf.Clamp(.48f + travel.magnitude * .08f - .055f * skill, .66f, .84f),
                DuelMove.Jump => .14f + Mathf.Sqrt(8f * _jumpHeight / 16f),
                DuelMove.Cut => Mathf.Clamp(travel.magnitude / Mathf.Lerp(3.25f, 5.4f, skill), .215f, .5f),
                _ => Mathf.Clamp(travel.magnitude / Mathf.Lerp(3.1f, 5.6f, skill), .18f, .62f)
            };
            if (move == DuelMove.Slide || move == DuelMove.Jump)
                _nextTrick = now + Mathf.Lerp(6.4f, 1.96f, skill) + Random.Range(0f, .65f);
            if (move == DuelMove.Shoulder) _nextShoulder = now + 3.5f;
            _nextOpenMove = now + Mathf.Lerp(3.9f, 1.45f, skill);
            _activePeekLeanTarget = covered && (move == DuelMove.Shoulder || move == DuelMove.Slice)
                ? Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up, front), travel)) : 0f;
            StopAgentMovement();
            _agent.ResetPath();
        }

        private bool TryTravel(Vector3 destination, Vector3 threatEye, DuelMove move, out Vector3 travel)
        {
            travel = Vector3.zero;
            Vector3 start = _agent.nextPosition;
            if (!NavMesh.SamplePosition(destination, out NavMeshHit floor, .48f, _agent.areaMask) ||
                Mathf.Abs(floor.position.y - start.y) > .25f || _agent.Raycast(floor.position, out _) ||
                (_isKillhouseClearDefender && (floor.position - _defenderHoldAnchor).sqrMagnitude >
                    _defenderLeashRadius * _defenderLeashRadius)) return false;

            Vector3 delta = Vector3.ProjectOnPlane(floor.position - start, Vector3.up);
            float length = delta.magnitude;
            bool trick = move == DuelMove.Jump || move == DuelMove.Slide;
            if (length < (move == DuelMove.Slide ? 2.15f : trick ? 1.3f : .46f) ||
                length > (move == DuelMove.Slide ? 4.85f : trick ? 3.38f : 2.32f) ||
                (move == DuelMove.Shoulder && length > 1.22f)) return false;
            float top = move == DuelMove.Jump ? JumpClearance : 1.91f;
            if (!ClearStep(start, delta, top) ||
                Physics.Linecast(floor.position + Vector3.up * 1.56f, threatEye,
                    TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore)) return false;
            if (move == DuelMove.Slide)
            {
                // The lead boot projects past the root while braking; check the last half metre too.
                if (Physics.SphereCast(start + Vector3.up * .18f, .108f, delta / length, out _,
                        length + .57f, TacOpsLayers.WorldGeometryMask | TacOpsLayers.PlayerMask,
                        QueryTriggerInteraction.Ignore)) return false;
                if (Physics.Linecast(start + delta * .79f + Vector3.up * .89f, threatEye,
                        TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore)) return false;
            }
            if (move == DuelMove.Jump && Physics.CheckCapsule(start + Vector3.up * 1.6f,
                start + Vector3.up * (top - .29f), .29f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                return false;
            if (_coordinator != null)
            {
                foreach (var other in _coordinator.ActiveUnits)
                {
                    if (!other || other == this || !other.IsAlive) continue;
                    Vector3 offset = other.transform.position - start;
                    float t = Mathf.Clamp01(Vector3.Dot(offset, delta) / delta.sqrMagnitude);
                    if ((offset - delta * t).sqrMagnitude < .7f * .7f) return false;
                }
            }
            travel = delta;
            return true;
        }

        private static bool ClearStep(Vector3 from, Vector3 step, float height)
        {
            const float radius = .29f;
            return !Physics.CapsuleCast(from + Vector3.up * .37f, from + Vector3.up * (height - radius),
                radius, step.normalized, step.magnitude + .035f,
                TacOpsLayers.WorldGeometryMask | TacOpsLayers.PlayerMask, QueryTriggerInteraction.Ignore);
        }

        private void SetDuelStance(float slide, float lift, float tuck)
        {
            // The baked nav surface can sit several centimetres above the visible yard.
            float floorOffset = 0f;
            if (slide > 0f && Physics.Raycast(transform.position + Vector3.up * .25f, Vector3.down,
                    out var ground, .48f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                floorOffset = Mathf.Clamp(ground.point.y - transform.position.y, -.13f, .1f);
            AdjustDuelCapsule(slide, lift, floorOffset);
            Vector3 heading = _travel.sqrMagnitude > .001f ? _travel.normalized : transform.forward;
            enemyAnimator?.SetDuelPose(heading, slide, lift, tuck, floorOffset);
        }

        private void AdjustDuelCapsule(float slide, float lift, float floorOffset)
        {
            if (!_capsule) return;
            float grounded = 1f - Mathf.Max(slide, Mathf.Clamp01(lift * 5f));
            float drop = Mathf.Clamp(.835f * slide - Mathf.Min(lift, 0f) + .31f * _dip * grounded,
                0f, Mathf.Max(0f, _restHeight - 2f * _capsule.radius));
            _capsule.height = _restHeight - drop;
            _capsule.center = _restCenter + Vector3.up * (floorOffset * slide + Mathf.Max(lift, 0f) - drop * .5f)
                + Vector3.right * (.086f * _lean * grounded);
        }

        private void SlideContact(bool first)
        {
            Vector3 along = _travel.normalized;
            Vector3 contact = _agent.nextPosition + along * (first ? .14f : -.16f);
            if (first && TacOpsServices.Audio is TacOpsAudioManager audio)
                audio.PlayBotSlide(contact + Vector3.up * .18f, _moveDuration * .84f);
            if (TacOpsServices.Vfx is TacOpsVfxManager fx &&
                Physics.Raycast(contact + Vector3.up * .3f, Vector3.down, out var hit, .68f,
                    TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                fx.SpawnSlideScuff(hit.point + Vector3.up * .038f, along, InferWorldSurface(hit.collider),
                    first ? .86f : .56f);
        }

        private bool TickDuelMove()
        {
            if (!InDuelMove) return false;
            if (!_agent || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink ||
                _knockbackRemaining > 0f || (!CarryingMove && Time.time < _microStaggerEndTime) || _isReloading)
            {
                EndDuelMove();
                return false;
            }

            float previousPhase = _movePhase;
            float elapsed = Time.time - _moveStartTime;
            float t = _movePhase = Mathf.Clamp01(elapsed / _moveDuration);
            float travel = t;
            bool fake = _duelMove == DuelMove.Shoulder;
            if (fake) travel = Mathf.Sin(t * Mathf.PI);
            else if (_duelMove == DuelMove.Cut) travel = t * t * (3f - 2f * t);
            else if (_duelMove == DuelMove.Slide)
            {
                // Integrate a braking curve with zero speed at the plant. Keep the heel out
                // long enough to read the silhouette after the bot clears the corner.
                travel = t * (1.6f - .2f * t - .4f * t * t);
                float sink = Mathf.SmoothStep(0f, 1f, Mathf.Min(t / .19f, (1f - t) / .29f));
                SetDuelStance(sink, 0f, 0f);
            }
            else if (_duelMove == DuelMove.Jump)
            {
                float flight = Mathf.Clamp01((elapsed - .055f) / (_moveDuration - .14f));
                float arc = 4f * flight * (1f - flight);
                float brace = .105f * (Mathf.Max(0f, 1f - Mathf.Abs(elapsed - .055f) / .055f) +
                    Mathf.Max(0f, 1f - Mathf.Abs(elapsed - _moveDuration + .071f) / .07f));
                SetDuelStance(0f, arc * _jumpHeight - brace, arc);
            }

            Vector3 delta = Vector3.ProjectOnPlane(_moveStart + _travel * travel - _agent.nextPosition, Vector3.up);
            delta = Vector3.ClampMagnitude(delta, 10.5f * Mathf.Min(Time.deltaTime, .07f));
            if (delta.sqrMagnitude > .000001f)
            {
                if (_agent.Raycast(_agent.nextPosition + delta, out _) ||
                    !ClearStep(_agent.nextPosition, delta, _duelMove == DuelMove.Jump ? JumpClearance : 1.91f))
                {
                    EndDuelMove();
                    return false;
                }
                _agent.Move(delta);
            }
            if (_duelMove == DuelMove.Slide)
            {
                if (previousPhase < .17f && t >= .17f) SlideContact(true);
                if (previousPhase < .53f && t >= .53f) SlideContact(false);
            }
            else if (_duelMove == DuelMove.Jump && previousPhase < .88f && t >= .88f)
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.FootstepConcrete, transform.position, .63f, .86f);

            if (t < 1f) return fake;
            EndDuelMove();
            if (!fake) return false;

            // A shoulder bait is an actual retreat. It spends no ammunition or firing cooldown.
            EnterState(EnemyState.InCover);
            _nextDecisionTime = Time.time + Random.Range(.12f, .28f);
            return true;
        }

        private bool MustSettle => _duelMove switch
        {
            DuelMove.Jump => _movePhase < Mathf.Lerp(.93f, .24f, DuelSkill),
            DuelMove.Slide => _movePhase < Mathf.Lerp(.78f, .32f, DuelSkill),
            DuelMove.Wide or DuelMove.Slice => _movePhase < Mathf.Lerp(.82f, .37f, DuelSkill),
            _ => false
        };
    }
}

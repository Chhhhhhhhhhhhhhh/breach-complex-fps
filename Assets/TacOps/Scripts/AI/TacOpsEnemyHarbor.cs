using UnityEngine;
using TacOps.Contracts;
using TacOps.Destruction;

namespace TacOps.AI
{
    public sealed partial class TacOpsEnemyAI
    {
        private bool _ferry, _harbor, _seesPlayer, _wasExposed, _holdingCorner, _ownsCornerToken;
        private float _holdStarted, _holdUntil, _switchAt, _cornerCooldown, _readUntil;
        private float _cornerShotAt, _predictionUntil, _readDelay;
        private int _shownExit, _expectedExit, _learnedExit, _suppressLeft;
        private Vector3 _watchPoint, _otherExit, _patrolFocus;
        private float _patrolUntil;
        private int _patrolStep;

        private void SetHarborDeployment()
        {
            _ferry = gameObject.scene.name == TacOpsMapCatalog.LastFerrySceneName;
            _harbor = _arenaParticipant && (_ferry || TacOpsMapCatalog.IsHarborDepot(gameObject.scene.name));
            _wasExposed = _seesPlayer = _holdingCorner = _ownsCornerToken = false;
            _cornerCooldown = _readUntil = _predictionUntil = -1f;
            _expectedExit = _shownExit = _learnedExit = _suppressLeft = 0;
            _patrolUntil = Time.time + 6f;
            _patrolStep = 0;
            _patrolFocus = transform.position + transform.forward * 16f + Vector3.up * 1.25f;
        }

        // Selection and navigation use only information this unit could have acquired.
        // Aim at the last contact during a search, then resume movement on a fixed bearing.
        private Vector3 HarborRecall()
        {
            if (_holdingCorner) return _watchPoint;
            if (Time.time < _contactUntil) return _contact;
            if (Time.time >= _patrolUntil && _coordinator != null && _coordinator.CoverPoints.Count > 0)
            {
                int count = _coordinator.CoverPoints.Count;
                int index = Mathf.Abs(BotSlotId * 13 + (++_patrolStep) * 17) % count;
                var anchor = _coordinator.CoverPoints[index];
                if (anchor) _patrolFocus = anchor.CoverPosition + Vector3.up * 1.25f;
                _patrolUntil = Time.time + 7f;
            }
            return _patrolFocus;
        }

        internal int LastHarborExit()
        {
            if (!_harbor || !_targetingPlayer || !_hadVisual || Time.time - _lastVisualTime > .5f)
                return 0;
            return HarborCrossfire.ReadExit(transform.position, _lastVisibleChest, out _, _ferry);
        }

        private void LeaveCorner()
        {
            if (!_holdingCorner) return;
            _holdingCorner = false;
            if (_ownsCornerToken) _coordinator?.ReleaseFireToken(this);
            _ownsCornerToken = false;
            _nextDecisionTime = Time.time;
            _suppressLeft = 0;
            enemyAnimator?.ClearAimTarget();
        }

        private bool BeginCorner(float now)
        {
            if (now < _cornerCooldown || !_hadVisual || now - _lastVisualTime > .18f ||
                _maneuver != Maneuver.None || _isBreachBurstActive || _isReloading ||
                _ammoInMag == 0 || _state == EnemyState.Flank) return false;
            Vector3 eye = GetOwnEyePosition();
            float d = Vector3.Distance(eye, _lastVisibleChest);
            if (d < 3.1f || d > Mathf.Min(28f, ActiveWeaponProfile.MaxAttackRange) ||
                TacOpsSmokeVolumeRegistry.IsSightBlockedBySmoke(eye, _lastVisibleChest)) return false;
            _shownExit = HarborCrossfire.ReadExit(eye, _lastVisibleChest, out _otherExit, _ferry);
            // Elsewhere on the map, the regular cover and peek behaviour still applies.
            if (_shownExit == 0) return false;
            _watchPoint = _lastVisibleChest;
            _expectedExit = _shownExit;
            _holdStarted = now;
            _holdUntil = now + Mathf.Lerp(1.05f, 1.62f, DuelSkill);
            _cornerCooldown = now + 1.83f;
            _switchAt = float.PositiveInfinity;
            bool recognized = RivalTarget && _memory.Exit == -_shownExit;
            bool habit = _learnedExit == -_shownExit && now < _predictionUntil;
            bool split = Paired && BotSlotId > _partner.BotSlotId && _partner._targetingPlayer &&
                         now - _partner._lastVisualTime < .5f && _partner._hadVisual &&
                         (_partner._lastVisibleChest - _lastVisibleChest).sqrMagnitude < 12.25f;
            // A partner can cover the second exit. A rival remembers only an exit it saw.
            // The first observer keeps watching the original corner if the pair splits.
            if ((split || ((!Paired || !_partner._targetingPlayer) && (recognized || habit))) &&
                !Physics.Linecast(eye, _otherExit, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore) &&
                !TacOpsSmokeVolumeRegistry.IsSightBlockedBySmoke(eye, _otherExit))
            {
                _switchAt = now + (split ? .09f : recognized ? .21f : .36f) * Mathf.Lerp(1.35f, .75f, DuelSkill);
                _holdUntil = now + 1.72f;
            }

            var profile = ActiveWeaponProfile;
            bool wasFiring = _state == EnemyState.PeekFire;
            float reaction = Mathf.Max(.1f, GetDifficultyTuning().ReactionSeconds * profile.TelegraphMultiplier);
            float remaining = wasFiring ? reaction - _telegraphElapsed : reaction - (now - _trackStart);
            _cornerShotAt = Mathf.Max(now + Mathf.Max(.04f, remaining), _nextBurstAllowedTime);
            if (wasFiring) _cornerShotAt = Mathf.Max(_cornerShotAt, _nextBurstShotTime);
            int cap = Role == EnemyRole.HeavyGunner ? 4 : 2;
            _suppressLeft = IsMarksman || profile.BurstMaxShots <= 1 || split ||
                now - _trackStart < .055f ? 0 : Mathf.Min(cap, wasFiring ? _shotsRemainingInBurst : profile.BurstMaxShots);
            if (!wasFiring) _burstShotIndex = 0;
            if (_currentCover != null && (_currentCover.CoverPosition - transform.position).sqrMagnitude > 5f)
            {
                _coordinator?.ReleaseCoverPoint(this);
                _currentCover = null;
            }
            EnterState(EnemyState.InCover);
            _holdingCorner = true;
            _nextTargetScanTime = Mathf.Max(_nextTargetScanTime, now + .36f);
            return true;
        }

        private void ReadReturn(Vector3 seen, float now)
        {
            int reappeared = HarborCrossfire.ReadExit(transform.position, seen, out _, _ferry);
            bool sameCover = Mathf.Abs(reappeared) == Mathf.Abs(_shownExit);
            if (sameCover && now - _holdStarted > .12f)
            {
                // One short-lived expectation per bot. Repeating the first side undoes a feint.
                _learnedExit = reappeared;
                _predictionUntil = now + 13f;
            }
            bool ready = sameCover && reappeared == _expectedExit &&
                Vector3.Angle(_barrelDir, seen - GetOwnEyePosition()) < 9f;
            _readDelay = ready ? Mathf.Lerp(-.025f, -.086f, DuelSkill) : Mathf.Lerp(.18f, .105f, DuelSkill);
            _readUntil = now + .52f;
            LeaveCorner();
            if (!ready) _nextBurstAllowedTime = Mathf.Max(_nextBurstAllowedTime, now + .115f);
        }

        private bool TickHarborDuel(Vector3 chest, bool visible)
        {
            if (!_harbor) return false;
            if (InDuelMove || !_targetingPlayer || IsActiveTargetInvulnerable() || _pendingGrenadeThrow ||
                _state == EnemyState.HitStagger || _state == EnemyState.EvadeGrenade ||
                _isReloading || (_holdingCorner && _state != EnemyState.InCover))
            {
                _wasExposed = false;
                LeaveCorner();
                return false;
            }
            float now = Time.time;
            bool justLost = _wasExposed && !visible;
            _wasExposed = visible;
            if (visible)
            {
                if (!_holdingCorner) return false;
                ReadReturn(chest, now);
                // Reuse the actual peek, fire-token, reaction and tracking rules.
                if (now >= _nextBurstAllowedTime && (_coordinator == null || _coordinator.RequestFireToken(this, true)))
                {
                    EnterState(EnemyState.PeekFire);
                    return true;
                }
                return false;
            }
            if (justLost && !_holdingCorner) BeginCorner(now);
            if (!_holdingCorner) return false;
            Vector3 eye = GetOwnEyePosition();
            if (now >= _holdUntil || TacOpsSmokeVolumeRegistry.IsSightBlockedBySmoke(eye, _watchPoint))
            {
                LeaveCorner();
                return false;
            }
            if (now >= _switchAt)
            {
                _switchAt = float.PositiveInfinity;
                _suppressLeft = 0;
                if (!Physics.Linecast(eye, _otherExit, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore) &&
                    !TacOpsSmokeVolumeRegistry.IsSightBlockedBySmoke(eye, _otherExit))
                {
                    _watchPoint = _otherExit;
                    _expectedExit = -_shownExit;
                }
            }
            Vector3 dir = _watchPoint - eye;
            if (_barrelDir.sqrMagnitude < .01f) _barrelDir = transform.forward;
            _barrelDir = Vector3.RotateTowards(_barrelDir, dir.normalized, 2.9f * Mathf.Min(.05f, Time.deltaTime), 0).normalized;
            Vector3 aim = eye + _barrelDir * dir.magnitude;
            RotateToward(aim, 9f);
            enemyAnimator?.SetCrouch(false);
            enemyAnimator?.SetSprinting(false);
            enemyAnimator?.SetAiming(true, aim);

            // At most one short burst into the observed opening. Never prefire the prediction.
            if (_suppressLeft > 0 && now - _holdStarted < .54f && now >= _cornerShotAt &&
                Vector3.Dot(_barrelDir, dir.normalized) > .992f && _ammoInMag > 0 &&
                (_coordinator == null || _coordinator.RequestFireToken(this, true)))
            {
                _ownsCornerToken = true;
                if (!FireSingleShot(_watchPoint) || _state != EnemyState.InCover || !IsAlive)
                {
                    LeaveCorner();
                    return true;
                }
                --_ammoInMag;
                --_suppressLeft;
                _cornerShotAt = now + Mathf.Max(.055f, ActiveWeaponProfile.FireIntervalSeconds);
                _nextBurstShotTime = _cornerShotAt;
                _nextBurstAllowedTime = _cornerShotAt + .09f;
                if (_ammoInMag == 0) { LeaveCorner(); StartReload(); return true; }
            }
            if (_ownsCornerToken && (_suppressLeft <= 0 || now - _holdStarted >= .54f))
            {
                _coordinator?.ReleaseFireToken(this);
                _ownsCornerToken = false;
            }
            return true;
        }
    }
}

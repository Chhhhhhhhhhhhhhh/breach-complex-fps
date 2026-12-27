using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    public sealed partial class TacOpsEnemyAI
    {
        // Predictive reads and the rival's short example belong to the individual roster slot.
        // No input state, camera direction, ammo counters or positions behind walls.
        internal struct OpponentPatterns
        {
            public Vector3 Edge;
            public float EdgeTime, ReturnScore, ReturnDelay;
            public float RhythmTime, Period, RhythmScore;

            public float EdgeConfidence(float now, float skill) =>
                ReturnScore * Mathf.Clamp01(1f - (now - EdgeTime) / (7f + 21f * skill));

            public void NoticeReturn(Vector3 position, float wait, float now, float skill)
            {
                float old = (position - Edge).sqrMagnitude < 1.44f ? EdgeConfidence(now, skill) : 0f;
                if (old > 0f && Mathf.Abs(ReturnDelay - wait) > .35f) old *= .48f;
                ReturnDelay = old > 0f ? Mathf.Lerp(ReturnDelay, wait, .4f) : wait;
                ReturnScore = Mathf.Min(1f, old + .17f + .36f * skill);
                Edge = position;
                EdgeTime = now;
            }

            public void NoticeTurn(float interval, float now, float skill)
            {
                float previous = now - RhythmTime < 6f + 14f * skill ? RhythmScore : 0f;
                bool consistent = Mathf.Abs(interval - Period) < Mathf.Max(.078f, Period * .24f);
                RhythmScore = consistent ? Mathf.Min(1f, previous + .13f + .37f * skill) : 0f;
                Period = consistent ? Mathf.Lerp(Period, interval, .38f) : interval;
                RhythmTime = now;
            }
        }

        internal OpponentPatterns LearnedPatterns => _reads;
        private OpponentPatterns _reads;
        private float _stillDuration, _hiddenSince, _lastTurn, _returnAdvantageUntil;
        private float _sideSign, _returnConfidence, _lastSideMovement;
        private Vector3 _hiddenEdge, _observerAtLoss, _stillAnchor;

        private static float DuelSkill => (int)TacOpsMatchSettings.Difficulty / 3f;
        private bool HoldingStill => _targetingPlayer && _sampleCount > 0 &&
            _stillDuration >= Mathf.Lerp(.52f, .25f, DuelSkill);
        private float Readiness => _targetingPlayer && _sampleCount > 0 && Time.time < _returnAdvantageUntil
            ? _returnConfidence * DuelSkill : 0f;

        private bool ExpectingReturn(float now)
        {
            if (!_targetingPlayer || _sampleCount != 0 || !_hadVisual || InDuelMove || UnderPressure ||
                now - _hiddenSince > Mathf.Min(1.05f, _reads.ReturnDelay + .16f + .18f * DuelSkill) ||
                (_reads.Edge - _hiddenEdge).sqrMagnitude > 1.44f) return false;
            return _reads.EdgeConfidence(now, DuelSkill) * DuelSkill > .24f;
        }

        private void ResetObservation()
        {
            _hiddenSince = _lastTurn = _returnAdvantageUntil = -100f;
            _sideSign = _stillDuration = _returnConfidence = 0f;
        }

        private void LostPlayer(float now)
        {
            if (_sampleCount == 0) return;
            _hiddenSince = -100f;
            if (now - _trackStart > .105f && !InDuelMove && _maneuver == Maneuver.None &&
                _strideVelocity.sqrMagnitude < 6.25f)
            {
                _hiddenSince = now;
                _hiddenEdge = _lastVisibleChest;
                _observerAtLoss = transform.position;
            }
            _stillDuration = _sideSign = _returnConfidence = 0f;
            _lastTurn = -100f;
        }

        private void SightPlayer(Vector3 chest, float now)
        {
            _stillAnchor = chest;
            _stillDuration = _sideSign = _returnConfidence = 0f;
            _lastTurn = -100f;
            float wait = now - _hiddenSince;
            _hiddenSince = -100f;
            if (wait < .105f || wait > 2.6f || (transform.position - _observerAtLoss).sqrMagnitude > 1.44f)
                return;

            // A correct read saves some reaction time. Changing the angle invalidates the read.
            bool sameEdge = (chest - _hiddenEdge).sqrMagnitude < 1.32f;
            if (sameEdge)
            {
                if ((_reads.Edge - chest).sqrMagnitude < 1.44f)
                {
                    float timing = Mathf.Abs(wait - _reads.ReturnDelay) < .18f ? 1f : .52f;
                    _returnConfidence = _reads.EdgeConfidence(now, DuelSkill) * timing;
                    _returnAdvantageUntil = now + .68f;
                }
                _reads.NoticeReturn(chest, wait, now, DuelSkill);
            }
            else if ((_hiddenEdge - _reads.Edge).sqrMagnitude < 1.44f)
                _reads.ReturnScore *= .26f;
        }

        // Predict a reversal only after multiple regular changes of direction.
        // Both velocity and phase come from the delayed sight samples.
        private Vector3 ReadFootwork(Vector3 point, Vector3 velocity, float observedAt, float dt,
            float lag, Vector3 lead)
        {
            Vector3 delta = point - _stillAnchor;
            delta.y = 0f;
            if (delta.sqrMagnitude > .055f || velocity.sqrMagnitude > .64f)
            {
                _stillAnchor = point;
                _stillDuration = 0f;
            }
            else _stillDuration = Mathf.Min(2f, _stillDuration + Mathf.Min(dt, .07f));

            Vector3 right = Vector3.Cross(Vector3.up, point - transform.position).normalized;
            float lateral = Vector3.Dot(velocity, right);
            if (Mathf.Abs(lateral) < 1.2f)
            {
                if (observedAt - _lastSideMovement > .17f)
                {
                    _sideSign = 0f;
                    _lastTurn = -100f;
                }
                return lead;
            }
            float sign = Mathf.Sign(lateral);
            _lastSideMovement = observedAt;
            if (_sideSign != sign)
            {
                float interval = observedAt - _lastTurn;
                if (_sideSign != 0f && interval < .14f) return lead;
                if (_sideSign != 0f && interval <= .95f)
                    _reads.NoticeTurn(interval, observedAt, DuelSkill);
                _lastTurn = observedAt;
                _sideSign = sign;
            }
            float phase = observedAt - _lastTurn;
            if (_reads.RhythmScore <= 0f || observedAt - _reads.RhythmTime > 6f + 14f * DuelSkill ||
                phase > _reads.Period + .06f) return lead;
            float turn = Mathf.Clamp01((phase + lag - _reads.Period) / lag);
            return lead - right * (Vector3.Dot(lead, right) * turn * 1.55f * _reads.RhythmScore * DuelSkill);
        }
    }
}

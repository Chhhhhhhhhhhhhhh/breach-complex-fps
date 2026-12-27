using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    public sealed partial class TacOpsEnemyAI
    {
        // Use delayed visible samples. Never read the player's input, intended route or future velocity.
        private struct Sighting
        {
            public float Time;
            public Vector3 Chest;
        }

        private const int SampleSlots = 24;
        private readonly Sighting[] _history = new Sighting[SampleSlots];
        private int _sampleHead, _sampleCount;
        private Vector3 _barrelDir, _lastVisibleChest, _sightedPoint;
        private float _lastVisualTime, _trackStart;
        private bool _canFollowThrough, _hadVisual;

        private void ClearSightHistory()
        {
            _sampleCount = 0;
            _canFollowThrough = false;
            _hadVisual = false;
            _barrelDir = Vector3.zero;
        }

        private Vector3 SampleAt(float time)
        {
            Sighting newer = _history[_sampleHead];
            for (int offset = 1; offset < _sampleCount; offset++)
            {
                var older = _history[(_sampleHead + SampleSlots - offset) % SampleSlots];
                if (older.Time <= time)
                    return Vector3.Lerp(older.Chest, newer.Chest, Mathf.InverseLerp(older.Time, newer.Time, time));
                newer = older;
            }
            return newer.Chest;
        }

        private void UpdateTracking(bool visible, Vector3 chest, float now, float dt)
        {
            if (!_targetingPlayer || (_playerHealth != null && _playerHealth.IsInvulnerable))
            {
                ResetObservation();
                ClearSightHistory();
                return;
            }
            if (!visible)
            {
                LostPlayer(now);
                _sampleCount = 0;
                _canFollowThrough = false;
                if (now - _lastVisualTime > 1.15f) ClearSightHistory();
                return;
            }

            float lag, followDegrees, anticipation;
            switch (TacOpsMatchSettings.Difficulty)
            {
                case BotDifficulty.Recruit: lag = .20f; followDegrees = 126f; anticipation = .51f; break;
                case BotDifficulty.Elite: lag = .126f; followDegrees = 212f; anticipation = .83f; break;
                case BotDifficulty.Master: lag = .096f; followDegrees = 258f; anticipation = .93f; break;
                default: lag = .16f; followDegrees = 170f; anticipation = .67f; break;
            }

            if (now - _lastVisualTime > .28f || (chest - _lastVisibleChest).sqrMagnitude > 25f)
                ClearSightHistory();
            if (_sampleCount == 0)
            {
                SightPlayer(chest, now);
                _trackStart = now;
                if (!_hadVisual) _barrelDir = transform.forward;
            }
            if (_sampleCount == 0 || now - _history[_sampleHead].Time >= .015f)
            {
                _sampleHead = (_sampleHead + 1) % SampleSlots;
                _sampleCount = Mathf.Min(_sampleCount + 1, SampleSlots);
                _history[_sampleHead] = new Sighting { Time = now, Chest = chest };
            }
            _hadVisual = true;
            _lastVisualTime = now;
            _lastVisibleChest = chest;

            float observedTime = now - lag;
            Vector3 observed = SampleAt(observedTime);
            // Lead continuous strafing. A reversal or a sudden slide deliberately leaves a tracking error.
            const float baseline = .092f;
            Vector3 velocity = (observed - SampleAt(observedTime - baseline)) / baseline;
            velocity.y = 0f;
            Vector3 lead = Vector3.ClampMagnitude(velocity * (lag * anticipation), 1.08f);
            if (observedTime >= _trackStart)
                lead = ReadFootwork(observed, velocity, observedTime, dt, lag, lead);
            Vector3 eye = GetOwnEyePosition();
            Vector3 target = observed + lead - eye;
            float distance = Mathf.Max(.5f, target.magnitude);
            Vector3 desired = target / distance;
            _barrelDir = Vector3.RotateTowards(_barrelDir, desired,
                followDegrees * Mathf.Deg2Rad * Mathf.Min(dt, .05f), 0f).normalized;
            _sightedPoint = eye + _barrelDir * distance;
            _canFollowThrough = now - _trackStart >= lag && Vector3.Dot(_barrelDir, desired) > .86f;
        }

        private Vector3 ResolveAimTarget(Vector3 chest, bool visible)
        {
            if (_isBreachBurstActive) return _breachAimWorldPoint;
            if (!_targetingPlayer) return visible ? chest : _lastKnownTargetPos;
            if (!_hadVisual) return _lastKnownTargetPos;
            return visible ? _sightedPoint : _lastVisibleChest;
        }
    }
}

using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    public sealed partial class TacOpsEnemyAI
    {
        private Vector3 _previousRoot, _strideVelocity, _balanceVelocity;
        private float _nextBalanceTime;

        // Sample real displacement as well as navigation. StopAgentMovement may already
        // have zeroed the agent's velocity by the time a second round lands.
        private void TrackMovement(float dt)
        {
            Vector3 delta = transform.position - _previousRoot;
            _previousRoot = transform.position;
            if (dt < .0001f) return;
            Vector3 now = delta / dt;
            if (now.sqrMagnitude > 18f * 18f)
            {
                _strideVelocity = Vector3.zero;
                return;
            }
            now.y = Mathf.Clamp(now.y, -6f, .35f);
            float tau = now.sqrMagnitude > _strideVelocity.sqrMagnitude ? .032f : .095f;
            _strideVelocity = Vector3.Lerp(_strideVelocity, now, 1f - Mathf.Exp(-dt / tau));
        }

        private Vector3 DeathVelocity()
        {
            Vector3 v = _agent && _agent.enabled && _agent.isOnNavMesh ? _agent.velocity : Vector3.zero;
            if (_strideVelocity.sqrMagnitude > v.sqrMagnitude) v = _strideVelocity;
            if (_knockbackRemaining > 0f && _knockbackVelocity.sqrMagnitude > v.sqrMagnitude)
                v = _knockbackVelocity;
            v.y = Mathf.Clamp(v.y, -7f, .35f);
            return Vector3.ClampMagnitude(v, 8f);
        }

        private void LoseBalance(Vector3 direction, bool leg, bool broken, float impulse)
        {
            if (Time.time < _nextBalanceTime || _knockbackRemaining > 0f || _state == EnemyState.EvadeGrenade)
                return;
            Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            float speed = broken ? 2.55f : leg ? 1.55f : Mathf.Lerp(.55f, 1.25f, Mathf.InverseLerp(9f, 42f, impulse));
            // On a leg hit the supporting foot slips through the current stride.
            if (leg) flat = Vector3.ClampMagnitude(flat * .65f + Vector3.ProjectOnPlane(_strideVelocity, Vector3.up) * .17f, 1f);
            _balanceVelocity = flat * speed;
            _nextBalanceTime = Time.time + (broken ? .38f : .21f);
        }

        private void StepBalance(float dt)
        {
            if (_balanceVelocity.sqrMagnitude < .0025f) return;
            if (!_agent || !_agent.enabled || !_agent.isOnNavMesh || _agent.isOnOffMeshLink ||
                _knockbackRemaining > 0f || _state == EnemyState.EvadeGrenade)
            {
                _balanceVelocity = Vector3.zero;
                return;
            }
            float retain = Mathf.Exp(-10.5f * dt);
            Vector3 step = _balanceVelocity * ((1f - retain) / 10.5f);
            _balanceVelocity *= retain;
            if (_agent.Raycast(_agent.nextPosition + step, out _) ||
                Physics.SphereCast(transform.position + Vector3.up, .28f, step.normalized, out _,
                    step.magnitude + .045f, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
            {
                _balanceVelocity = Vector3.zero;
                return;
            }
            _agent.Move(step);
        }
    }
}

using UnityEngine;

namespace TacOps.Player
{
    public sealed partial class TacOpsPlayerMotor
    {
        private const float SideStepSeconds = .17f;
        private float _stepRemaining, _stepCooldown, _softLandingTime;
        private Vector3 _stepDirection;

        public bool IsSideStepping => _stepRemaining > 0f;
        public bool HasSoftLanding => _softLandingTime > 0f && _isGrounded;

        private bool TrySideStep(Vector2 move)
        {
            if (_stepCooldown > 0f || !_isGrounded || _isCrouching || _isSliding || _isVaulting ||
                _jumpBufferTimer > 0f || _brakeTime > 0f || _isAiming || _adsBlend > .15f ||
                playerInput.AimHeld || playerInput.CrouchPressedThisFrame || playerInput.RawCrouchHeld ||
                Mathf.Abs(move.x) < .75f || Mathf.Abs(move.y) > .22f) return false;

            _stepDirection = transform.right * Mathf.Sign(move.x);
            _stepRemaining = SideStepSeconds;
            _stepCooldown = 1.05f;
            _lastSprintTapTime = -10f;
            CancelSprintForCombat();
            return true;
        }

        // Fixed world heading, swept through the normal character controller.
        private bool DriveSideStep(float dt)
        {
            if (_stepRemaining <= 0f) return false;
            if (!_isGrounded || _isCrouching || _verticalVelocity > .5f || _isAiming)
            {
                _stepRemaining = 0f;
                return false;
            }
            float t = Mathf.Clamp01(1f - (_stepRemaining - dt * .5f) / SideStepSeconds);
            float brake = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.34f, 1f, t));
            _planarVelocity = _stepDirection * Mathf.Lerp(9.35f, 3.15f, brake);
            _stepRemaining = Mathf.Max(0f, _stepRemaining - dt);
            return true;
        }

        private float SideStepRoll()
        {
            return -1.85f * Vector3.Dot(transform.right, _stepDirection) *
                Mathf.Sin(Mathf.PI * _stepRemaining / SideStepSeconds);
        }
    }
}

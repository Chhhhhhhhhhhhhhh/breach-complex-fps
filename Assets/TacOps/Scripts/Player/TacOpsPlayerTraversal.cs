using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Player
{
    public sealed partial class TacOpsPlayerMotor
    {
        // A wall plant and a vault push-off spend the same opportunity, restored by real ground contact.
        private bool _pushSpent;
        private Vector2 _priorMove;
        private float _landBuffer, _groundGrace, _plantGrace, _brakeTime, _brakeRate;
        private float _bankTime, _bankSign, _plantSpeed;
        private Vector3 _plantNormal;
        private Collider _plantCollider;
        private const float PlantReach = .25f;
        private const float PlantBankDuration = .29f;
        private const int TraverseMask = TacOpsLayers.WorldGeometryMask & ~TacOpsLayers.PlayerMask;

        public bool IsBraking => _brakeTime > 0f && _isGrounded && !_isSliding && !_isVaulting;
        public bool IsSettled => IsBraking && _planarVelocity.sqrMagnitude < .64f;

        // Use the feet and direction of travel, never a target or an aim assist ray.
        public float SlideSupport
        {
            get
            {
                if (!_isSliding || !_isGrounded || _isVaulting) return 0f;
                float aligned = Vector3.Dot(_slideDirection, transform.forward);
                float settled = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.045f, .21f, _slideTimer));
                return settled * Mathf.Lerp(.28f, 1f, Mathf.InverseLerp(-.15f, .94f, aligned));
            }
        }

        public float FootPlant => !_isGrounded || _isVaulting ? 0f :
            _isSliding ? SlideSupport * .55f :
            IsBraking ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, 2.4f, PlanarSpeed)) :
            HasSoftLanding ? .55f : 0f;

        private void ResetTraversal()
        {
            _pushSpent = false;
            _priorMove = Vector2.zero;
            _plantCollider = null;
            _plantNormal = Vector3.zero;
            _landBuffer = _groundGrace = _plantGrace = _brakeTime = _bankTime = _plantSpeed = 0f;
            _stepRemaining = _stepCooldown = _softLandingTime = 0f;
        }

        private void TickTraversalInput(float dt)
        {
            _landBuffer = Mathf.Max(0f, _landBuffer - dt);
            _stepCooldown = Mathf.Max(0f, _stepCooldown - dt);
            _softLandingTime = Mathf.Max(0f, _softLandingTime - dt);
            _groundGrace = Mathf.Max(0f, _groundGrace - dt);
            _plantGrace = Mathf.Max(0f, _plantGrace - dt);
            _bankTime = Mathf.Max(0f, _bankTime - dt);
            _brakeTime = Mathf.Max(0f, _brakeTime - dt);
            if (!_isGrounded && !_isVaulting && playerInput != null && playerInput.CrouchPressedThisFrame)
                _landBuffer = .20f;
        }

        private void CheckCounterStep(Vector2 move, Vector3 wish)
        {
            // Reversing a held key must be distinguishable from turning the camera 180 degrees.
            bool newDirection = (move - _priorMove).sqrMagnitude > .32f;
            _priorMove = move;
            // A simultaneous jump + reverse is an intentional push-off, not a ground stop.
            if (IsSideStepping || !newDirection || _jumpBufferTimer > 0f || !_isGrounded || _isCrouching || _brakeTime > 0f ||
                (_isSliding && _slideTimer < .09f) || wish.sqrMagnitude < .36f) return;
            float speed = _planarVelocity.magnitude;
            if (speed < 2.35f || Vector3.Dot(_planarVelocity, wish.normalized) > -.62f * speed) return;
            if (_isSliding)
            {
                if (!HasStandingCeilingClearance()) return;
                ExitSlideToStand(true, false);
            }
            CancelSprintForCombat();
            _brakeRate = speed / .042f;
            _brakeTime = .078f;
            _groundGrace = 0f;
        }

        private Vector3 CarveSlide(Vector2 move, float speed, float grip, float dt)
        {
            // Mouse yaw is free. Only intentional side input bends the path, never the speed.
            if (Mathf.Abs(move.x) > .12f)
            {
                Vector3 lateral = Vector3.Cross(Vector3.up, _slideDirection);
                float side = Vector3.Dot(transform.right * move.x, lateral);
                float turn = side * Mathf.Lerp(75f, 112f, 1f - grip) * dt;
                _slideDirection = Quaternion.AngleAxis(turn, Vector3.up) * _slideDirection;
                _slideRollSign = Mathf.MoveTowards(_slideRollSign, -Mathf.Sign(side), Mathf.Abs(side) * dt * 6f);
            }
            return _slideDirection * speed;
        }

        private void IntegrateLocomotion(Vector3 wish, float dt)
        {
            float targetSpeed = ComputeTargetMoveSpeed();
            if (_isGrounded)
            {
                _slideJumpMomentumActive = false;
                if (IsBraking)
                {
                    _planarVelocity = Vector3.MoveTowards(_planarVelocity, Vector3.zero, _brakeRate * dt);
                    return;
                }
                bool coasting = wish.sqrMagnitude < .001f;
                float rate = coasting ? groundDeceleration * 1.42f : groundAcceleration;
                _planarVelocity = Vector3.Lerp(_planarVelocity, wish * targetSpeed, 1f - Mathf.Exp(-rate * dt));
                if (coasting && _planarVelocity.sqrMagnitude < .09f) _planarVelocity = Vector3.zero;
                return;
            }

            // Steer the horizontal vector at a bounded turn rate, independent of frame rate.
            float speed = _planarVelocity.magnitude;
            float input = wish.magnitude;
            bool carrying = _slideJumpMomentumActive || speed > walkSpeed + .5f;
            if (input < .03f)
            {
                _planarVelocity *= Mathf.Exp(-(carrying ? .30f : 1.1f) * dt);
                return;
            }
            Vector3 dir = wish / input;
            if (speed < .25f)
            {
                _planarVelocity = Vector3.MoveTowards(_planarVelocity, wish * targetSpeed, airAcceleration * 2.7f * dt);
                return;
            }
            Vector3 heading = _planarVelocity / speed;
            float dot = Vector3.Dot(heading, dir);
            if (dot < -.86f && _bankTime > PlantBankDuration - .12f)
            {
                // Do not erase the push while the player is still releasing the approach key.
                _planarVelocity *= Mathf.Exp(-.30f * dt);
                return;
            }
            if (dot < -.86f)
            {
                // No instantaneous reversal or vertical rotation for antiparallel vectors.
                _planarVelocity = Vector3.MoveTowards(_planarVelocity, Vector3.zero, airAcceleration * 2.7f * dt);
                return;
            }
            float maxTurn = (carrying ? 139f : 178f) * dt * input;
            float angle = Mathf.Clamp(Vector3.SignedAngle(heading, dir, Vector3.up), -maxTurn, maxTurn);
            float drag = Mathf.Lerp(.24f, .84f, Mathf.Clamp01(1f - dot));
            float floor = targetSpeed * input;
            speed = speed > floor ? Mathf.Lerp(speed, floor, 1f - Mathf.Exp(-drag * dt))
                : Mathf.MoveTowards(speed, floor, airAcceleration * 2.5f * dt);
            _planarVelocity = (Quaternion.AngleAxis(angle, Vector3.up) * heading) * speed;
        }

        private bool BeginLandingSlide(float side)
        {
            if (_isSliding || _isVaulting || _slideCooldownTimer > 0f || _brakeTime > 0f ||
                _planarVelocity.magnitude < slideMinTriggerSpeed) return false;
            _landBuffer = _groundGrace = 0f;
            _slideConsumedCrouchHold = true;
            playerInput?.ClearCrouchToggle();
            // This is a continuation, not a fresh sprint impulse.
            StartTacticalSlide(side, Mathf.Min(_planarVelocity.magnitude, tacSprintSpeed * 1.18f));
            return true;
        }

        private void ResolveLanding(Vector2 move)
        {
            _pushSpent = false;
            _plantGrace = 0f;
            _plantCollider = null;
            if (_peakFallSpeed > 2.2f)
            {
                _groundGrace = .075f;
                if (_landBuffer > 0f)
                {
                    _softLandingTime = .16f;
                    BeginLandingSlide(move.x);
                }
            }
            _landBuffer = 0f;
        }

        private static bool SolidWall(Collider surface, Vector3 normal)
        {
            if (surface == null || !surface.enabled || !surface.gameObject.activeInHierarchy ||
                (TraverseMask & (1 << surface.gameObject.layer)) == 0 || Mathf.Abs(normal.y) > .18f)
                return false;
            Rigidbody body = surface.attachedRigidbody;
            return body == null || body.isKinematic;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (_pushSpent || _isVaulting || (_isGrounded && !_isSliding) ||
                !SolidWall(hit.collider, hit.normal) || _planarVelocity.sqrMagnitude < 7.84f) return;
            if (Vector3.Dot(_planarVelocity, hit.normal) > -1.15f) return;
            bool sameContact = _plantGrace > 0f && _plantCollider == hit.collider;
            _plantSpeed = sameContact ? Mathf.Max(_plantSpeed, _planarVelocity.magnitude) : _planarVelocity.magnitude;
            _plantCollider = hit.collider;
            _plantNormal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            _plantGrace = .115f;
        }

        private bool ProbeWall(Vector3 toward, out Vector3 normal)
        {
            normal = Vector3.zero;
            if (toward.sqrMagnitude < .01f) return false;
            Vector3 from = transform.position + Vector3.up * .66f;
            float reach = controller.radius + PlantReach;
            if (!Physics.Raycast(from, toward.normalized, out var wall, reach, TraverseMask, QueryTriggerInteraction.Ignore)
                || !SolidWall(wall.collider, wall.normal)) return false;
            normal = Vector3.ProjectOnPlane(wall.normal, Vector3.up).normalized;
            // A second sample rules out boxes, rail tops, steps and the thin lip of a ledge.
            float height = _isGrounded ? vaultMaxHeight + .11f : 1.12f;
            return Physics.Raycast(transform.position + Vector3.up * height, -normal, out var high,
                reach, TraverseMask, QueryTriggerInteraction.Ignore) && SolidWall(high.collider, high.normal) &&
                Vector3.Dot(normal, high.normal) > .90f;
        }

        private bool TryWallPush(Vector3 wish)
        {
            bool contact = _plantGrace > 0f && _plantCollider != null;
            if (_pushSpent || (_isGrounded && !_isSliding && !contact) || _verticalVelocity < -11f ||
                (_isGrounded && _isSliding && _slideTimer < .09f) || !HasStandingCeilingClearance()) return false;
            float speed = Mathf.Max(_planarVelocity.magnitude, contact ? _plantSpeed : 0f);
            if (speed < 2.8f) return false;
            Vector3 travel = _planarVelocity.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, travel);
            if (!(contact && ProbeWall(-_plantNormal, out Vector3 normal)) &&
                !ProbeWall(travel, out normal) && !ProbeWall(side, out normal) && !ProbeWall(-side, out normal)) return false;

            float into = Vector3.Dot(travel, normal);
            if (into > .22f && !contact) return false;
            Vector3 tangent = Vector3.Cross(Vector3.up, normal);
            float strafe = Vector3.Dot(wish, tangent);
            float carry = Vector3.Dot(travel, tangent);
            float along = Mathf.Abs(strafe) > .20f ? strafe * 1.32f : carry * .94f;
            Vector3 dir = (normal + tangent * along).normalized;
            float pushSpeed = Mathf.Clamp(speed * .85f + 1.25f, 6.45f, tacSprintSpeed * 1.04f);
            if (!ClearLaunch(dir)) return false;
            if (_isSliding) ExitSlideToStand(true, true);
            LaunchFromSurface(dir, pushSpeed, .83f, Vector3.Dot(normal, transform.right));
            return true;
        }

        private bool ClearLaunch(Vector3 dir)
        {
            float radius = Mathf.Max(.18f, controller.radius - .055f);
            if (!HasCapsuleClearanceAt(transform.position + Vector3.up * .04f, standCapsuleHeight + .17f,
                radius, TraverseMask)) return false;
            Vector3 bottom = transform.position + Vector3.up * (radius + .09f);
            Vector3 top = transform.position + Vector3.up * (standCapsuleHeight - radius);
            return !Physics.CapsuleCast(bottom, top, radius, (dir + Vector3.up * .58f).normalized,
                .62f, TraverseMask, QueryTriggerInteraction.Ignore);
        }

        private bool TryVaultPush(float phase)
        {
            if (_jumpBufferTimer <= 0f || _pushSpent || playerInput == null || phase < .47f) return false;
            Vector2 move = playerInput.Move;
            if (Mathf.Abs(move.x) < .47f) return false;
            if (phase > .88f) { _jumpBufferTimer = 0f; return false; }
            if (transform.position.y < _vaultApexPos.y - .115f) return false;
            float sign = Mathf.Sign(move.x);
            Vector3 lateral = Vector3.Cross(Vector3.up, _vaultDirection) * sign;
            Vector3 dir = (lateral + _vaultDirection * Mathf.Lerp(.26f, .85f, Mathf.Clamp01(move.y))).normalized;
            if (!ClearLaunch(dir)) return false;
            float speed = Mathf.Clamp(_vaultExitSpeed * .91f + .85f, 6.35f, tacSprintSpeed);
            _isVaulting = false;
            _vaultTimer = 0f;
            LaunchFromSurface(dir, speed, .73f, sign);
            return true;
        }

        private void LaunchFromSurface(Vector3 direction, float speed, float lift, float sign)
        {
            CancelSprintForCombat();
            _pushSpent = true;
            _slideJumpMomentumActive = true;
            _isCrouching = _pendingAutoStandAfterSlide = false;
            playerInput?.ClearCrouchToggle();
            _isGrounded = false;
            _timeSinceGrounded = coyoteTimeSeconds + .1f;
            _brakeTime = _landBuffer = _groundGrace = _plantGrace = _peakFallSpeed = _jumpBufferTimer = 0f;
            _vaultCooldownTimer = vaultCooldown;
            _bankSign = sign;
            _bankTime = PlantBankDuration;
            _planarVelocity = direction * speed;
            _verticalVelocity = Mathf.Sqrt(2f * Mathf.Abs(gravity) * lift);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.Land, transform.position, .62f, 1.12f);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.Jump, transform.position, .58f, 1.06f);
        }

        private float TakeoffRoll()
        {
            if (_bankTime <= 0f) return 0f;
            float u = 1f - _bankTime / PlantBankDuration;
            return -_bankSign * 2.35f * Mathf.Sin(Mathf.PI * u) * (1f - _adsBlend * .85f);
        }
    }
}

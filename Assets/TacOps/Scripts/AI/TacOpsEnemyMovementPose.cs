using UnityEngine;

namespace TacOps.AI
{
    public sealed partial class TacOpsEnemyAnimator
    {
        private Vector3 _travelDirection;
        private float _slide, _lift, _tuck;
        private Quaternion _bootBindL = Quaternion.identity, _bootBindR = Quaternion.identity;
        private float _leadSide, _slideFloor;

        private float _evadeLean, _evadeDip;

        internal void SetEvasion(float lean, float dip)
        {
            _evadeLean = lean;
            _evadeDip = dip;
        }

        // Shift weight across planted feet, then bank the torso. Head and weapon sockets
        // stay on their real bones so the visible silhouette and the damage zones move together.
        private void ApplyEvasionPose()
        {
            if (!_hips || (_evadeLean == 0f && _evadeDip == 0f)) return;
            float weight = 1f - Mathf.Max(_slide, _tuck);
            if (weight <= .01f) return;
            float lean = _evadeLean * weight;
            float dip = _evadeDip * weight;
            Vector3 left = _footL ? _footL.position : default;
            Vector3 right = _footR ? _footR.position : default;
            if (!_shiftedHip) _beforeHipShift = _hips.localPosition;
            _hips.position += transform.right * (.079f * lean) - Vector3.up * (.294f * dip + .032f * Mathf.Abs(lean));
            _afterHipShift = _hips.localPosition;
            _shiftedHip = true;
            if (_spine)
                _spine.rotation = Quaternion.AngleAxis(-16f * lean, transform.forward)
                    * Quaternion.AngleAxis(11f * dip, transform.right) * _spine.rotation;
            if (_chest)
                _chest.rotation = Quaternion.AngleAxis(-5f * lean, transform.forward)
                    * Quaternion.AngleAxis(-5f * dip, transform.right) * _chest.rotation;
            if (_neck)
                _neck.rotation = Quaternion.AngleAxis(13f * lean, transform.forward)
                    * Quaternion.AngleAxis(-5f * dip, transform.right) * _neck.rotation;
            float bend = Mathf.Clamp01(dip * 1.4f + Mathf.Abs(lean) * .92f);
            float stride = Mathf.InverseLerp(.5f, 4.8f, _currentPlanarSpeed);
            Quaternion facing = Quaternion.AngleAxis(_smoothedLowerBodyYawDeg * .48f, Vector3.up) * transform.rotation;
            float floor = transform.position.y + .103f;
            float airborne = Mathf.Clamp(Mathf.Min(left.y, right.y) - floor, 0f, .29f);
            BraceFoot(_thighL, _shinL, _footL, left, _bootBindL, -1f, facing, bend, stride, floor, airborne);
            BraceFoot(_thighR, _shinR, _footR, right, _bootBindR, 1f, facing, bend, stride, floor, airborne);
        }

        private void BraceFoot(Transform thigh, Transform shin, Transform foot, Vector3 ankle,
            Quaternion bind, float side, Quaternion facing, float bend, float stride, float floor, float airborne)
        {
            if (!foot || !shin || !thigh) return;
            Vector3 outward = facing * Vector3.right * side;
            Vector3 forward = facing * Vector3.forward;
            // Keep the stance wide enough to support a deep dip while preserving the swinging leg.
            float width = Vector3.Dot(ankle - transform.position, outward);
            ankle += outward * (Mathf.Max(0f, .19f - width) * bend * (1f - .46f * stride));
            float step = Mathf.Clamp(ankle.y - airborne - floor, 0f, .19f);
            ankle.y = Mathf.Lerp(ankle.y, floor + step * stride, bend);
            PlantFoot(thigh, shin, foot, ankle, forward + outward * .41f, bend);
            Quaternion boot = facing * Quaternion.Euler(0f, 8f * side, 0f) * bind;
            foot.rotation = Quaternion.Slerp(foot.rotation, boot, bend * (1f - .65f * stride));
        }

        internal void SetDuelPose(Vector3 direction, float slide, float lift, float tuck, float floorOffset = 0f)
        {
            if (direction.sqrMagnitude > .1f && _travelDirection.sqrMagnitude < .1f)
                _leadSide = Vector3.Dot(transform.right, direction) >= 0f ? 1f : -1f;
            _travelDirection = direction;
            _slide = slide;
            _slideFloor = transform.position.y + floorOffset;
            _lift = lift;
            _tuck = tuck;
        }

        // The navigation root stays on the walkable surface. The actual animated skeleton,
        // including its head and limb colliders, moves before the weapon/hand IK is solved.
        private void ApplyDuelPose()
        {
            if (!_hips || (_slide <= 0f && _lift == 0f && _tuck <= 0f)) return;
            _beforeHipShift = _hips.localPosition;
            float side = _leadSide;

            if (_slide > 0f)
            {
                // Use the undisturbed ankle positions during entry and recovery. Moving the hip
                // first and then blending from the translated feet drives both boots underground.
                Vector3 left = _footL ? _footL.position : default;
                Vector3 right = _footR ? _footR.position : default;
                Vector3 seat = transform.position - _travelDirection * .075f;
                seat.y = _slideFloor + .15f * Mathf.Abs(_hips.lossyScale.y);
                _hips.position = Vector3.Lerp(_hips.position, seat, _slide);
                Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                float yaw = Mathf.Clamp(Vector3.SignedAngle(forward, _travelDirection, Vector3.up), -68f, 68f);
                float gaitYaw = IsAnimatorDriven ? _smoothedLowerBodyYawDeg : 0f;
                Quaternion turn = Quaternion.AngleAxis((yaw - gaitYaw) * _slide, Vector3.up);
                _hips.rotation = turn * _hips.rotation;
                if (_spine)
                {
                    // Rotate the pelvis feet-first while keeping the shoulders on the target.
                    Quaternion bank = Quaternion.AngleAxis(25f * _slide, Vector3.Cross(_travelDirection, Vector3.up));
                    _spine.rotation = bank * Quaternion.Inverse(turn) * _spine.rotation;
                    // Retain some gun cant but keep the barrel level during a forward slide.
                    if (_chest)
                    {
                        float lean = Vector3.Dot(forward, _travelDirection);
                        _chest.rotation = Quaternion.AngleAxis(20f * lean * _slide, transform.right) * _chest.rotation;
                    }
                    if (_neck) _neck.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(bank), .48f) * _neck.rotation;
                }

                SlideLeg(_thighL, _shinL, _footL, left, _bootBindL, -1f, side < 0f);
                SlideLeg(_thighR, _shinR, _footR, right, _bootBindR, 1f, side > 0f);
            }
            else
            {
                Vector3 left = _footL ? _footL.position : default;
                Vector3 right = _footR ? _footR.position : default;
                _hips.position += Vector3.up * _lift;
                if (_spine)
                    _spine.rotation = Quaternion.AngleAxis(11f * _tuck, Vector3.Cross(Vector3.up, _travelDirection))
                                    * _spine.rotation;
                JumpLeg(_thighL, _shinL, _footL, left, _bootBindL, -1f, side < 0f);
                JumpLeg(_thighR, _shinR, _footR, right, _bootBindR, 1f, side > 0f);
            }
            _afterHipShift = _hips.localPosition;
            _shiftedHip = true;
        }

        private void JumpLeg(Transform thigh, Transform shin, Transform foot, Vector3 ankle,
            Quaternion bind, float side, bool lead)
        {
            if (!thigh || !shin || !foot) return;
            Vector3 along = _travelDirection;
            Vector3 outward = transform.right * side;
            float height = transform.position.y + .105f + Mathf.Max(0f, _lift);
            Vector3 target = thigh.position + along * (lead ? .12f : -.33f) + outward * .065f;
            if (!lead) target -= transform.forward * .27f;
            target.y = height + (lead ? .38f : .235f);
            // One knee leads and the trailing foot folds back. Keep the boots planted on the brace.
            float brace = Mathf.Clamp01(-_lift / .09f);
            ankle.y = Mathf.Lerp(ankle.y + Mathf.Max(0f, _lift), height, brace);
            Vector3 plant = Vector3.Lerp(ankle, target, _tuck);
            Vector3 pole = transform.forward + outward * .26f + along * (lead ? .70f : .31f);
            PlantFoot(thigh, shin, foot, plant, pole, Mathf.Max(_tuck, brace));
            Quaternion tip = Quaternion.LookRotation(transform.forward + along * .5f) *
                             Quaternion.Euler(lead ? 17f : 38f, 0f, 0f) * bind;
            foot.rotation = Quaternion.Slerp(foot.rotation, tip, _tuck);
        }

        private void SlideLeg(Transform thigh, Transform shin, Transform foot, Vector3 ankle,
            Quaternion bind, float side, bool lead)
        {
            if (!thigh || !shin || !foot) return;
            Vector3 along = _travelDirection;
            Vector3 outward = Vector3.Cross(Vector3.up, along) * side;
            // The raised toe rolls contact back onto the boot heel.
            float height = _slideFloor + (lead ? .124f : .111f)*Mathf.Abs(foot.lossyScale.y);
            float length = Vector3.Distance(thigh.position, shin.position) + Vector3.Distance(shin.position, foot.position);
            float rise = Mathf.Max(0f, thigh.position.y - height);
            float reach = Mathf.Sqrt(Mathf.Max(0f, length * length * .966f - rise * rise));
            Vector3 target = thigh.position + along * (lead ? reach : .355f) + outward * (lead ? .032f : .182f);
            target.y = height;
            Vector3 pole = Vector3.up + outward * (lead ? .21f : 1.03f) + along * .25f;
            pole = Vector3.Slerp(transform.forward + transform.right * (side * .52f), pole, _slide);
            var boot = Quaternion.LookRotation(along + outward * (lead ? .05f : .37f)) *
                       Quaternion.Euler(lead ? -54f : -5f, 0f, 0f) * bind;
            // Tuck the trailing leg under the pelvis first, then draw the extended boot in.
            float extension = lead ? 1f - (1f - _slide) * (1f - _slide) : _slide * _slide;
            Vector3 plant = Vector3.Lerp(ankle, target, extension);
            plant.y = Mathf.Lerp(ankle.y, target.y, _slide);
            PlantFoot(thigh, shin, foot, plant, pole, Mathf.Clamp01(_slide * 7f));
            foot.rotation = Quaternion.Slerp(foot.rotation, boot, _slide);
        }

        // The raw crouch clip was authored with bare boots and an unarmed upper
        // body. Make space for the stock before applying the final aim rotation.
        private void PrepareFittedPose()
        {
            if(!UseFittedGrip || !_spine || !_hips || !_head)return;
            float crouch=_crouchWeight*(1f-Mathf.Max(_slide,_tuck));
            if(crouch>.005f){
                var line=_head.position-_hips.position;
                float pitch=Mathf.Atan2(Vector3.Dot(line,transform.forward),Mathf.Max(.1f,line.y))*Mathf.Rad2Deg;
                float recover=Mathf.Clamp(pitch-17f,0f,26f)*crouch;
                _spine.rotation=Quaternion.AngleAxis(-recover,transform.right)*_spine.rotation;
            }
            float contact=Mathf.Max(crouch,_slide);
            if(contact<.005f)return;
            float floor=Mathf.Lerp(transform.position.y,_slideFloor,_slide);
            SeatBoot(_thighL,_shinL,_footL,_bootBindL,floor,contact);
            SeatBoot(_thighR,_shinR,_footR,_bootBindR,floor,contact);
        }

        private static void SeatBoot(Transform thigh,Transform shin,Transform foot,Quaternion bind,float floor,float weight)
        {
            if(!foot || !shin || !thigh)return;
            var pose=foot.rotation*Quaternion.Inverse(bind);
            float size=Mathf.Abs(foot.lossyScale.y);
            float up=(pose*Vector3.up).y, forward=(pose*Vector3.forward).y;
            float heel=-.096f*up-.079f*forward;
            float toe=Mathf.Min(-.096f*up+.193f*forward,-.072f*up+.239f*forward);
            // The front and rear rows of tread sit below the rounded toe cap.
            float tread=-.104f*up+Mathf.Min(.195f*forward,-.071f*forward);
            float across=Mathf.Abs((pose*Vector3.right).y)*.052f;
            float depth=floor+.0037f-foot.position.y-(Mathf.Min(tread,Mathf.Min(heel,toe))-across)*size;
            if(depth<=0)return;
            PlantFoot(thigh,shin,foot,foot.position+Vector3.up*(Mathf.Min(depth,.09f)*weight),
                shin.position-thigh.position,0f);
        }

        private static void PlantFoot(Transform thigh, Transform shin, Transform foot,
            Vector3 target, Vector3 pole, float blend)
        {
            if (!thigh || !shin || !foot) return;
            Quaternion sole=foot.rotation;
            SolveTwoBone(thigh,shin,foot,target,pole,blend);
            foot.rotation=sole;
        }

        // Aim the upper and lower segment at a reachable point. Callers retain
        // their own contact frame for the boot sole or the weapon grip.
        private static void SolveTwoBone(Transform upper, Transform lower, Transform tip,
            Vector3 target, Vector3 pole, float blend)
        {
            Vector3 root = upper.position;
            float a = Vector3.Distance(root, lower.position);
            float b = Vector3.Distance(lower.position, tip.position);
            if (a < .01f || b < .01f) return;
            Vector3 ray = target - root;
            float distance = Mathf.Clamp(ray.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
            Vector3 axis = ray.normalized;
            float along = (a * a + distance * distance - b * b) / (2f * distance);
            float bend = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 restAxis = (tip.position - root).normalized;
            Vector3 hinge = Vector3.ProjectOnPlane(lower.position - root, restAxis);
            Vector3 oldPole = Vector3.ProjectOnPlane(hinge, axis).normalized;
            Vector3 newPole = Vector3.ProjectOnPlane(pole, axis).normalized;
            Vector3 hingePoint = axis * along + Vector3.Slerp(oldPole, newPole, blend).normalized * bend;
            upper.rotation = Quaternion.FromToRotation(lower.position - root, hingePoint) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(tip.position - lower.position,
                root + axis * distance - lower.position) * lower.rotation;
        }
    }
}

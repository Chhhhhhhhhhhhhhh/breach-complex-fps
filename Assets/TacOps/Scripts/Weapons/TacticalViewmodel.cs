using System;
using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Weapons
{
    // A single clock drives the authored hands, moving weapon parts and camera.
    // Ammo and action cancellation remain authoritative in TacOpsWeaponController.
    [DisallowMultipleComponent]
    public sealed class TacticalViewmodel : MonoBehaviour
    {
        [Serializable]
        public sealed class Motion
        {
            public AnimationClip hands;
            public AnimationClip mechanism;
            public AnimationClip camera;
            public Quaternion cameraRest;
        }

        public WeaponId id;
        public TacticalLocomotion movement;
        public GameObject operatorRoot, weaponRoot;
        public Transform cameraTrack, shoulders;
        // Absolute receiver locations in view camera space, independent of the legacy rig.
        public Vector3 hip, canted;
        public Motion idle, draw, holster, fire, lastShot, inspect, check;
        public Motion[] reloads;
        public AnimationClip cartridges;
        public Motion fastDraw, fastHolster, pickup, pushDoor, firstEquip, install, remove;
        public AnimationClip bipodIdle;
        public Transform[] bipodArms;
        public Transform suppressorJoint;

        private Motion extra;
        private float extraPhase;
        private bool rapid;
        private Pose[] deployedArms;
        private bool legsOut;
        private Transform[] reachBones;
        private Pose[] reachIdle;
        private bool[] leftArm;
        private Transform sleeve;
        private SleeveGrip threadGrip;
        private Vector3 sleevePosition, sleeveOffset;
        private Quaternion sleeveRotation, sleeveAlignment;
        public bool AllowsGrip => extra == null && returnTime <= 0f &&
            (previous == idle || previous == fire || previous == lastShot);
        internal bool CheckingAmmo => inspection == check;

        private Motion reload, inspection, shot, previous;
        private bool nextCheck, endOfMag;
        private float shotTime, shotDuration, drawTime, drawDuration, initialDrawStep;
        private float returnTime, poseWindow;
        private Transform[] bones;
        private Pose[] previousPose;
        private const float ReturnSeconds = 0.095f;
        public bool HasCameraMotion { get; private set; }
        public float InspectDuration => Mathf.Clamp((inspection ?? inspect).hands.length * 0.86f, 2.4f, 7.2f);
        public float CommitPoint => id switch
        {
            // Authored at 30 Hz. Count rounds at the Mk14 magazine latch or
            // after the MX68 belt has been fed and the top cover clicks shut.
            WeaponId.SR7 => reload == reloads[1] ? 72f / 175f : 72f / 124f,
            WeaponId.MG55 => reload == reloads[2] ? 210f / 265f : 184f / 239f,
            WeaponId.HC50 => 0.74f,
            WeaponId.Oryx => 0.61f,
            _ => reload == reloads[0] ? 0.63f : 0.54f
        };

        public void ResetPose()
        {
            if (bones == null)
            {
                // Capture only the imported skeleton. Sights and rails can change at runtime.
                bones = operatorRoot.GetComponentsInChildren<Transform>(true);
                previousPose = new Pose[bones.Length];
            }
            returnTime = shotDuration = drawDuration = 0f;
            previous = null;
            motionPos = motionEuler = Vector3.zero;
            movePhase = jumpTime = walkWeight = 0f;
            inAir = landing = false;
            rapid = false;
            EndAction();
            if (bipodIdle && deployedArms == null)
            {
                // Preserve only the leg joints. The full bipod idle clip also keys
                // the bolt, magazine and trigger, all of which must stay animated.
                bipodIdle.SampleAnimation(weaponRoot, 0f);
                deployedArms = new Pose[bipodArms.Length];
                for (int i=0; i<bipodArms.Length; i++)
                    deployedArms[i] = new Pose(bipodArms[i].localPosition, bipodArms[i].localRotation);
            }
            endOfMag = false;
            reload = reloads[0];
            inspection = inspect;
            Sample(idle, 0f);
        }

        private float movePhase, jumpTime, walkWeight;
        private bool inAir, landing;
        private Vector3 motionPos, motionEuler;

        public void UpdateMovement(float dt, float stride, float speed, float sprint, bool grounded)
        {
            if (!movement || dt <= 0f) return;
            movePhase = Mathf.Repeat(movePhase + dt / movement.idle.seconds, 1f);
            movement.idle.Sample(movePhase, out Vector3 p, out Vector3 r);
            // Three strides in the walk loop and two in the sprint loop.
            float cycles = stride / (2f * Mathf.PI);
            movement.walk.Sample(Mathf.Repeat(cycles / 3f, 1f), out var wp, out var wr);
            movement.sprint.Sample(Mathf.Repeat(cycles / 2f, 1f), out var sp, out var sr);
            float fade = 1f - Mathf.Exp(-18f * dt);
            walkWeight = Mathf.Lerp(walkWeight, Mathf.Clamp01(speed * 1.65f), fade);
            p = Vector3.Lerp(p * .41f, Vector3.Lerp(wp, sp * .63f, sprint), walkWeight);
            r = Vector3.Lerp(r * .5f, Vector3.Lerp(wr, sr, sprint) * .63f, walkWeight);

            if (grounded == inAir)
            {
                inAir = !grounded;
                landing = grounded;
                jumpTime = 0f;
            }
            if (inAir || landing)
            {
                jumpTime += dt;
                Vector3 jp, jr;
                if (landing)
                {
                    movement.land.Sample(jumpTime / movement.land.seconds, out jp, out jr);
                    landing = jumpTime < movement.land.seconds;
                }
                else if (jumpTime < movement.takeoff.seconds)
                    movement.takeoff.Sample(jumpTime / movement.takeoff.seconds, out jp, out jr);
                else
                    movement.air.Sample(Mathf.Repeat((jumpTime - movement.takeoff.seconds) / movement.air.seconds, 1f), out jp, out jr);

                // Retain the motor's impact spring, which scales with landing speed.
                p = p * (landing ? 1f : .25f) + jp * .55f;
                r = r * (landing ? 1f : .25f) + jr * .55f;
            }
            motionPos = Vector3.Lerp(motionPos, p, fade);
            motionEuler = Vector3.Lerp(motionEuler, r, fade);
        }

        public void ApplyMovement(ref Vector3 pos, ref Vector3 euler, float weight)
        {
            pos += motionPos * weight;
            euler += motionEuler * weight;
        }

        public void BeginDraw(float duration, float firstDrawStep = -1f)
        {
            drawTime = 0f;
            initialDrawStep = firstDrawStep;
            drawDuration = Mathf.Max(0.08f, duration);
            shotDuration = 0f;
        }

        internal void SetRapid(bool value) => rapid = value;
        internal bool HasRapid => fastDraw?.hands && fastHolster?.hands;
        internal void SetLegs(bool deployed)
        {
            legsOut = deployed;
            if (deployedArms == null) return;
            // Force the idle sample even if the only change was folding the legs.
            if (!deployed && previous == idle) previous = null;
        }

        internal void BeginAction(Motion action, Transform tube = null)
        {
            EndAction();
            drawDuration = shotDuration = 0f;
            extra = action;
            extraPhase = 0f;
            if (action == pickup || action == pushDoor) PrepareReach();
            if (tube && suppressorJoint)
            {
                // Police uses a separate accessory. The source clip only animates a
                // socket, starting outside the camera for the screw-on motion.
                idle.mechanism.SampleAnimation(weaponRoot, 0f);
                sleeve = tube;
                sleevePosition = tube.localPosition;
                sleeveRotation = tube.localRotation;
                sleeveOffset = suppressorJoint.InverseTransformPoint(tube.position);
                sleeveAlignment = Quaternion.Inverse(suppressorJoint.rotation) * tube.rotation;
                if (threadGrip == null)
                {
                    // Cache the grip while the collar is coaxial with the barrel.
                    const float grip = .38f;
                    install.hands.SampleAnimation(operatorRoot, grip*install.hands.length);
                    install.mechanism.SampleAnimation(weaponRoot, grip*install.mechanism.length);
                    threadGrip = new SleeveGrip(bones, suppressorJoint.TransformPoint(sleeveOffset),
                        suppressorJoint.rotation * sleeveAlignment);
                }
            }
        }

        internal void AdvanceAction(float progress) => extraPhase = progress;
        internal void EndAction()
        {
            if (sleeve) sleeve.SetLocalPositionAndRotation(sleevePosition, sleeveRotation);
            sleeve = null;
            extra = null;
        }

        // The original threading motion holds the wide Chigurh can. The Police
        // barrel ends farther forward and the MCS collar is narrower. Keep the
        // authored turns of the wrist, retarget only during the grasp.
        sealed class SleeveGrip
        {
            readonly Transform upper, forearm, wrist;
            readonly Transform[] ends;
            readonly Pose loose;

            public SleeveGrip(Transform[] nodes, Vector3 position, Quaternion rotation)
            {
                Transform Bone(string key) => Array.Find(nodes, t => t && t.name == key);
                upper = Bone("upperarm_r");
                forearm = Bone("lowerarm_r");
                wrist = Bone("hand_r");
                if (wrist)
                    loose = new Pose(wrist.InverseTransformPoint(position), Quaternion.Inverse(wrist.rotation)*rotation);
                ends = new[] { Bone("thumb_03_r"), Bone("index_03_r"), Bone("middle_03_r"),
                    Bone("ring_03_r"), Bone("pinky_03_r") };
            }

            public void Fit(Transform tube, float t, bool install)
            {
                float phase = install ? Mathf.Min((t-.15f)/.07f, (.74f-t)/.08f)
                    : Mathf.Min((t-.14f)/.09f, (.76f-t)/.07f);
                if (phase <= 0f || !wrist || !forearm || !upper) return;
                float weight = Mathf.SmoothStep(0f, 1f, phase);
                // Once clear of the threads the hand carries the MCS. Continuing
                // to pivot around the old long can pulls the thumb through it.
                float carry = weight * Mathf.SmoothStep(0f,1f, install ? (.37f-t)/.045f : (t-.535f)/.045f);
                if (carry > 0f)
                    tube.SetPositionAndRotation(
                        Vector3.Lerp(tube.position,wrist.TransformPoint(loose.position),carry),
                        Quaternion.Slerp(tube.rotation,wrist.rotation*loose.rotation,carry));
                Vector3 along = tube.forward;
                Vector3 inward = Vector3.ProjectOnPlane(tube.position-wrist.position, along).normalized;
                Vector3 target = wrist.position + (along*.042f + inward*.013f) * weight;
                Quaternion hold = wrist.rotation;
                ProceduralWeaponRig.SolveTwoBoneArmIK(upper, forearm, wrist, target, forearm.position);
                wrist.rotation = hold;
                foreach (var end in ends)
                {
                    if (!end) continue;
                    var knuckle = end.parent.parent;
                    Vector3 offset = Vector3.ProjectOnPlane(end.position-tube.position, along);
                    // The tip of the padded thumb extends past its last joint.
                    // Keep the glove clear of the tube even when the knuckle turns inward.
                    bool thumb = end == ends[0];
                    if (thumb)
                        offset += Vector3.ProjectOnPlane((end.position-end.parent.position).normalized*.013f, along);
                    Vector3 delta = thumb
                        ? offset.normalized * .041f - offset
                        : Vector3.ClampMagnitude(offset,.037f) - offset;
                    Vector3 finger = end.position-knuckle.position;
                    var curl = Quaternion.FromToRotation(finger, finger + delta*weight);
                    knuckle.rotation = Quaternion.RotateTowards(Quaternion.identity,curl,24f) * knuckle.rotation;
                }
            }
        }

        // General interactions were recorded on a TR15. Retain the correct
        // receiver pose and trigger hand for each gun, overlay the reaching arm.
        private void PrepareReach()
        {
            if (reachBones == null)
            {
                var arm = Array.Find(bones, t => t && t.name == "clavicle_l");
                reachBones = Array.FindAll(bones, t => t && t != operatorRoot.transform &&
                    !t.IsChildOf(weaponRoot.transform.parent));
                reachIdle = new Pose[reachBones.Length];
                leftArm = new bool[reachBones.Length];
                for (int i=0; i<reachBones.Length; i++) leftArm[i] = arm && reachBones[i].IsChildOf(arm);
            }
            idle.hands.SampleAnimation(operatorRoot, 0f);
            for (int i=0; i<reachBones.Length; i++)
                reachIdle[i] = new Pose(reachBones[i].localPosition, reachBones[i].localRotation);
        }

        private void SampleReach(float t)
        {
            float reach = Mathf.SmoothStep(0f,1f,Mathf.Min(t/.18f, (1f-t)/.18f));
            for (int i=0; i<reachBones.Length; i++)
            {
                var bone = reachBones[i];
                var pose = reachIdle[i];
                if (!leftArm[i]) bone.SetLocalPositionAndRotation(pose.position, pose.rotation);
                else if (reach < 1f)
                    bone.SetLocalPositionAndRotation(Vector3.Lerp(pose.position,bone.localPosition,reach),
                        Quaternion.Slerp(pose.rotation,bone.localRotation,reach));
            }
        }

        public void BeginShot(int remaining, float cycle)
        {
            endOfMag = remaining == 0 && lastShot.mechanism != null;
            shot = endOfMag ? lastShot : fire;
            shotDuration = Mathf.Clamp(shot.mechanism.length, 0.06f, Mathf.Max(0.08f, cycle));
            shotTime = 0f;
            drawDuration = 0f;
        }

        public void BeginReload(bool empty, int ammo, int capacity)
        {
            int index = empty ? 1 : 0;
            if (id == WeaponId.MG55) index = empty ? 2 : ammo < 12 ? 1 : 0;
            if (id == WeaponId.HC50) index = empty ? 7 : Mathf.Clamp(capacity - ammo - 1, 0, 6);
            reload = reloads[index];
            shotDuration = drawDuration = 0f;
            endOfMag = false;
        }

        // Stages 2 and 3 select the repeated insert and end of a tube reload.
        internal Motion ReloadMotion(int shellStage) =>
            shellStage >= 2 && (id == WeaponId.M870 || id == WeaponId.Chigurh)
                ? reloads[shellStage] : reload;

        public void BeginInspect()
        {
            inspection = nextCheck && check.hands != null ? check : inspect;
            nextCheck = !nextCheck;
            shotDuration = drawDuration = 0f;
        }

        public void Tick(float dt, bool loading, float progress, int shellStage, float shellProgress,
            bool inspecting, float inspectSeconds, float lower, int ammo, bool locked)
        {
            if (loading)
            {
                Play(ReloadMotion(shellStage), shellStage > 0 ? shellProgress : progress, dt);
            }
            else if (lower > 0.001f) Play(rapid && HasRapid ? fastHolster : holster, lower, dt);
            else if (extra != null) Play(extra, extraPhase, dt);
            else if (drawTime < drawDuration)
            {
                // The first LateUpdate can straddle the holster/draw boundary.
                drawTime += initialDrawStep >= 0f ? initialDrawStep : dt;
                initialDrawStep = -1f;
                Play(rapid && HasRapid ? fastDraw : draw, drawTime / drawDuration, dt);
            }
            else if (inspecting) Play(inspection, inspectSeconds / InspectDuration, dt);
            else if (shotTime < shotDuration)
            {
                shotTime += dt;
                Play(shot, shotTime / shotDuration, dt);
            }
            else
            {
                if (ammo > 0) endOfMag = false;
                Play(idle, 0f, dt);
                if ((endOfMag || locked) && lastShot.mechanism)
                    lastShot.mechanism.SampleAnimation(weaponRoot, lastShot.mechanism.length - 0.0001f);
            }

            // The last rounds on the MX68 are modelled individually on the feed belt.
            if (!loading && cartridges && ammo < 12 && shotTime >= shotDuration)
                cartridges.SampleAnimation(weaponRoot, cartridges.length * Mathf.Clamp01(1f - ammo / 12f));
        }

        private void Play(Motion motion, float t, float dt)
        {
            if (motion == idle && previous == idle && returnTime <= 0f) return;
            bool changed = previous != null && previous != motion;
            bool firing = motion == fire || motion == lastShot;
            bool fromReload = changed && (previous == reload || Array.IndexOf(reloads, previous) >= 0);
            bool blendToIdle = motion == idle && previous != fire && previous != lastShot;
            bool leavingAction = previous == install || previous == remove || previous == pickup ||
                previous == pushDoor || previous == firstEquip;
            bool blendToAction = (motion == reload && t > (id == WeaponId.SR7 ? .06f : .12f)) ||
                ((firing || motion == holster || motion == fastHolster) && (fromReload || previous == inspection)) ||
                leavingAction;
            if (changed && (blendToIdle || blendToAction))
            {
                for (int i = 0; i < bones.Length; i++)
                    previousPose[i] = new Pose(bones[i].localPosition, bones[i].localRotation);
                poseWindow = firing ? .042f : motion == holster ? .055f : ReturnSeconds;
                returnTime = poseWindow;
            }
            else if (changed) returnTime = 0f;
            Sample(motion, t);
            if (returnTime <= 0f) return;
            returnTime = Mathf.Max(0f, returnTime - dt);
            float blend = Mathf.SmoothStep(0f, 1f, returnTime / poseWindow);
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                if (firing && bone.IsChildOf(weaponRoot.transform)) continue;
                bone.SetLocalPositionAndRotation(Vector3.Lerp(bone.localPosition, previousPose[i].position, blend),
                    Quaternion.Slerp(bone.localRotation, previousPose[i].rotation, blend));
            }
        }

        public void Sample(Motion motion, float normalizedTime)
        {
            float t = Mathf.Clamp(normalizedTime, 0f, 0.99995f);
            var arms = motion.hands ? motion.hands : idle.hands;
            var gun = motion.mechanism ? motion.mechanism : idle.mechanism;
            // These FBXs share source frames, but the weapon and camera clips
            // omit trailing holds. Normalizing them separately makes the Mk14
            // magazine trail the hand by up to 14 frames during insertion.
            bool sharedFrames = (id == WeaponId.SR7 || id == WeaponId.MG55) &&
                reloads != null && Array.IndexOf(reloads, motion) >= 0;
            // These two clips end with an idle hold. Keep the hand reaching
            // through latch release and blend it directly back to the fore-end.
            float authored = motion == pushDoor ? .64f*t : motion == pickup ? .72f*t : t;
            float handTime = authored * arms.length;
            if (id == WeaponId.HC50 && motion == fastDraw) handTime *= .80f;
            if (motion.hands || previous != motion || returnTime > 0f) arms.SampleAnimation(operatorRoot, handTime);
            float gunTime = t * gun.length;
            if (id == WeaponId.HC50 && motion == fastDraw) gunTime *= .80f;
            if (sharedFrames)
            {
                // Reload_02 alone has one extra leading key on the belt rig.
                float lead = id == WeaponId.MG55 && motion == reloads[1] ? 1f / 30f : 0f;
                gunTime = Mathf.Min(handTime + lead, gun.length);
            }
            gun.SampleAnimation(weaponRoot, gunTime);
            if (motion == pickup || motion == pushDoor) SampleReach(t);
            if (sleeve && motion == extra)
            {
                sleeve.SetPositionAndRotation(suppressorJoint.TransformPoint(sleeveOffset),
                    suppressorJoint.rotation * sleeveAlignment);
                threadGrip.Fit(sleeve, t, motion == install);
            }
            if (legsOut && deployedArms != null && motion != install && motion != remove)
                for (int i=0;i<deployedArms.Length;i++)
                    bipodArms[i].SetLocalPositionAndRotation(deployedArms[i].position, deployedArms[i].rotation);
            HasCameraMotion = motion.camera != null;
            if (HasCameraMotion)
            {
                float cameraTime = sharedFrames ? Mathf.Min(handTime, motion.camera.length) : authored * motion.camera.length;
                motion.camera.SampleAnimation(cameraTrack.parent.gameObject, cameraTime);
                cameraTrack.localRotation *= Quaternion.Inverse(motion.cameraRest);
            }
            else cameraTrack.localRotation = Quaternion.identity;
            previous = motion;
        }
    }
}

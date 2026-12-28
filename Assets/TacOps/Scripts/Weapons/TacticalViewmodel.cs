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
            else if (lower > 0.001f) Play(holster, lower, dt);
            else if (drawTime < drawDuration)
            {
                // The first LateUpdate can straddle the holster/draw boundary.
                drawTime += initialDrawStep >= 0f ? initialDrawStep : dt;
                initialDrawStep = -1f;
                Play(draw, drawTime / drawDuration, dt);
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
            bool blendToAction = (motion == reload && t > (id == WeaponId.SR7 ? .06f : .12f)) ||
                ((firing || motion == holster) && (fromReload || previous == inspection));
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
            float handTime = t * arms.length;
            if (motion.hands || previous != motion || returnTime > 0f) arms.SampleAnimation(operatorRoot, handTime);
            float gunTime = t * gun.length;
            if (sharedFrames)
            {
                // Reload_02 alone has one extra leading key on the belt rig.
                float lead = id == WeaponId.MG55 && motion == reloads[1] ? 1f / 30f : 0f;
                gunTime = Mathf.Min(handTime + lead, gun.length);
            }
            gun.SampleAnimation(weaponRoot, gunTime);
            HasCameraMotion = motion.camera != null;
            if (HasCameraMotion)
            {
                float cameraTime = sharedFrames ? Mathf.Min(handTime, motion.camera.length) : t * motion.camera.length;
                motion.camera.SampleAnimation(cameraTrack.parent.gameObject, cameraTime);
                cameraTrack.localRotation *= Quaternion.Inverse(motion.cameraRest);
            }
            else cameraTrack.localRotation = Quaternion.identity;
            previous = motion;
        }
    }
}

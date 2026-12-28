using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Audio
{
    public sealed partial class TacOpsAudioManager
    {
        private struct StepAttack
        {
            public Vector3 bearing;
            public float time, level;
            public int actor;
        }

        private readonly StepAttack[] _stepAttacks = new StepAttack[12];
        private int _stepAttackIndex;

        // A ray starting inside a collider can miss it. Trace both legs *toward*
        // the candidate opening, so a point inside a solid wall cannot leak sound.
        private static bool OpenStepPath(Vector3 ear, Vector3 sole, Vector3 via, int mask) =>
            !Physics.Linecast(ear, via, mask, QueryTriggerInteraction.Ignore) &&
            !Physics.Linecast(sole, via, mask, QueryTriggerInteraction.Ignore);

        private static float StepEdgeTransmission(Vector3 ear, Vector3 sole, RaycastHit hit, int mask, float distance)
        {
            if (distance >= 18f) return 0f;
            Vector3 side = Vector3.Cross(Vector3.up, sole - ear).normalized * .58f;
            Vector3 edge = hit.point + Vector3.up * .24f;
            bool left = OpenStepPath(ear, sole, edge - side, mask);
            bool right = OpenStepPath(ear, sole, edge + side, mask);
            // Distinguish narrow posts, a door jamb and waist-high cover.
            float open = left && right ? .91f : left || right ? .58f :
                OpenStepPath(ear, sole, hit.point + Vector3.up * .94f, mask) ? .47f : 0f;
            return open * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(11f, 18f, distance));
        }

        // Only soften overlapping attacks from the same direction. Preserve
        // flanks and the first contact of a closer, louder runner.
        private float StepSeparation(Vector3 bearing, float level, int actor)
        {
            float now = Time.unscaledTime;
            float overlap = 0f;
            for (int i = 0; i < _stepAttacks.Length; i++)
            {
                ref StepAttack other = ref _stepAttacks[i];
                float age = now - other.time;
                if (other.actor == actor || other.level <= 0f || age < 0f || age >= .085f) continue;
                float cone = Mathf.InverseLerp(.72f, .97f, Vector3.Dot(other.bearing, bearing));
                overlap += cone * (1f - age / .085f) * Mathf.Clamp01(other.level / level);
            }
            float gain = Mathf.Max(.44f, 1f / (1f + overlap * .41f));
            _stepAttacks[_stepAttackIndex] = new StepAttack
                { time = now, level = level * gain, bearing = bearing, actor = actor };
            _stepAttackIndex = (_stepAttackIndex + 1) % _stepAttacks.Length;
            return gain;
        }

        private void PlayRemoteStep(AudioClip clip, Vector3 position, Vector3 listener, float reach,
            float strength, float amplitude, float pitch, SurfaceType surface, int actor)
        {
            if (!clip || _isPaused || amplitude <= 0f) return;
            Vector3 delta = position - listener;
            float distance = delta.magnitude;
            if (distance >= reach) return;
            // The spatial voice already applies logarithmic distance rolloff.
            // Smooth just the end of the audible range, without double attenuation.
            float tail = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.64f * reach, reach, distance));
            float level = amplitude * tail * Mathf.Min(1f, remoteFootstepMinDistance / Mathf.Max(.01f, distance));
            if (level < .001f) return;
            float air = Mathf.InverseLerp(2f, reach, distance);
            float cutoff = Mathf.Lerp(21000f, 5300f, air);
            float gain = 1f;
            Vector3 sole = position + Vector3.up * .08f;
            int mask = ResolveAcousticMask();
            if (enableSpatialAcoustics &&
                Physics.Linecast(listener, sole, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore))
            {
                // Height alone does not imply a ceiling. Open stairs and
                // balconies should retain their full transient.
                bool slab = Mathf.Abs(hit.normal.y) > .68f && (delta.y > 1f || delta.y < -2.25f);
                bool resonant = surface == SurfaceType.Metal || surface == SurfaceType.Wood;
                float edge = slab ? 0f : StepEdgeTransmission(listener, sole, hit, mask, distance);
                float loss = slab ? (resonant ? 1.85f : 2.35f) : Mathf.Lerp(1.8f, .14f, edge);
                gain = DbToLinear(wallOcclusionAttenuationDb * loss);
#if !UNITY_WEBGL
                float wallHz = ComputeOcclusionCutoffHz(distance);
                float transmitted = slab ? wallHz * (resonant ? .84f : .59f) :
                    Mathf.Lerp(wallHz, 12600f, edge * edge);
                cutoff = Mathf.Min(cutoff, transmitted);
#endif
            }
            else if (enableSpatialAcoustics)
            {
                // At arm's length a sole directly below ear level pans almost
                // centrally. Compress only elevation, never horizontal bearing.
                if (delta.y < -.55f && distance < 4.5f)
                {
                    float sameFloor = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(1.85f, 2.45f, -delta.y));
                    float near = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(2f, 4.5f, distance));
                    position.y = Mathf.Lerp(position.y, listener.y - .55f, sameFloor * near);
                }
                if (_cachedListenerTransform)
                {
                    Vector3 forward = _cachedListenerTransform.forward;
                    forward.y = 0f;
                    float behind = Mathf.Clamp01(-Vector3.Dot(forward.normalized, delta.normalized));
                    cutoff *= 1f - .48f * behind;
                }
            }

            level *= gain;
            if (level < .001f) return;
            float separation = StepSeparation((position - listener).normalized, level, actor);
            int priority = Mathf.RoundToInt(69f + 70f * air + 29f * (1f - gain) +
                31f * (1f - separation) - 6f * strength);
            PlayClipOnSpatialPoolOccluded(clip, AudioBusGroup.SFX, position, amplitude * tail * separation,
                pitch, 1f, remoteFootstepMinDistance, reach, priority, gain, cutoff);
        }
    }
}

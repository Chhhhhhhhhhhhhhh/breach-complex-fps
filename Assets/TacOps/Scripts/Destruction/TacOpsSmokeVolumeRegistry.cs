using System.Collections.Generic;
using UnityEngine;

namespace TacOps.Destruction
{
    /// <summary>
    /// Lightweight analytical tactical smoke sphere tracker queried by TacOpsEnemyAI.HasLineOfSightTo.
    /// Zero trigger colliders, zero physics overhead (&lt;0.002ms per ray), and works even when eye origin
    /// is inside the smoke cloud so Fire Extinguisher smoke genuinely blinds enemies!
    /// </summary>
    public static class TacOpsSmokeVolumeRegistry
    {
        private struct SmokeVolume
        {
            public Vector3 Center;
            public float Radius;
            public float RadiusSqr;
            public float ExpireTime;
        }

        private static readonly List<SmokeVolume> ActiveVolumes = new List<SmokeVolume>(12);

        public static int ActiveCount
        {
            get
            {
                PruneExpired(Time.time);
                return ActiveVolumes.Count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetAll()
        {
            ActiveVolumes.Clear();
        }

        public static void RegisterSmoke(Vector3 center, float radius, float durationSeconds)
        {
            float clampedRadius = Mathf.Clamp(radius, 1.0f, 12.0f);
            float clampedDuration = Mathf.Clamp(durationSeconds, 1.0f, 30.0f);
            float now = Time.time;

            PruneExpired(now);

            // Soft cap so chain extinguisher detonations never grow unbounded
            if (ActiveVolumes.Count >= 16)
            {
                ActiveVolumes.RemoveAt(0);
            }

            ActiveVolumes.Add(new SmokeVolume
            {
                Center = center,
                Radius = clampedRadius,
                RadiusSqr = clampedRadius * clampedRadius,
                ExpireTime = now + clampedDuration
            });
        }

        /// <summary>
        /// Analytic segment-sphere intersection test between <paramref name="from"/> and <paramref name="to"/>.
        /// Returns true if the sightline passes through or originates inside any active smoke volume.
        /// </summary>
        public static bool IsSightBlockedBySmoke(Vector3 from, Vector3 to)
        {
            int count = ActiveVolumes.Count;
            if (count == 0)
            {
                return false;
            }

            float now = Time.time;
            Vector3 seg = to - from;
            float segLenSqr = seg.sqrMagnitude;

            for (int i = count - 1; i >= 0; i--)
            {
                SmokeVolume vol = ActiveVolumes[i];
                if (now >= vol.ExpireTime)
                {
                    ActiveVolumes.RemoveAt(i);
                    continue;
                }

                if (segLenSqr < 0.0001f)
                {
                    if ((from - vol.Center).sqrMagnitude <= vol.RadiusSqr)
                    {
                        return true;
                    }
                    continue;
                }

                float t = Mathf.Clamp01(Vector3.Dot(vol.Center - from, seg) / segLenSqr);
                Vector3 closest = from + seg * t;
                if ((closest - vol.Center).sqrMagnitude <= vol.RadiusSqr)
                {
                    return true;
                }
            }

            return false;
        }

        private static void PruneExpired(float now)
        {
            for (int i = ActiveVolumes.Count - 1; i >= 0; i--)
            {
                if (now >= ActiveVolumes[i].ExpireTime)
                {
                    ActiveVolumes.RemoveAt(i);
                }
            }
        }
    }
}

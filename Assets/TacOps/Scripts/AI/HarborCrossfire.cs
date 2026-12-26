using UnityEngine;

namespace TacOps.AI
{
    // Fixed cover in HarborDepot. An exit number is local to one face of one obstruction.
    // Positive and negative numbers are opposite ends, in world space, even after respawn.
    public static class HarborCrossfire
    {
        public static readonly Vector3 SouthStack = new(-4.05f, 0, -26.1f);
        public static readonly Vector3 EastStack = new(40.7f, 0, -6);
        public static readonly Vector3 Customs = new(0, 0, 32.40f);

        private readonly struct Screen
        {
            public readonly Vector3 Center;
            public readonly float X, Z;
            public Screen(Vector3 center, float x, float z) { Center = center; X = x; Z = z; }
        }

        // Half extents, including the long sides of both old stacks along the warehouse.
        private static readonly Screen[] Obstacles =
        {
            new(SouthStack, 1.22f, 3.03f), new(EastStack, 1.22f, 3.03f),
            new(Customs, 3.4f, 1.43f),
            new(new Vector3(45.5f, 0, -6.5f), 1.22f, 3.03f),
            new(new Vector3(26.5f, 0, -10), 1.22f, 3.03f),
            new(new Vector3(26.5f, 0, 9.5f), 1.22f, 3.03f),
            new(new Vector3(28.5f, 0, -29.5f), 3.03f, 1.22f),
            new(new Vector3(-34.2f, 0, 16.5f), 3.03f, 1.22f),
            new(new Vector3(29f, 0, 34.5f), 3.03f, 1.22f),
            new(new Vector3(0, 0, 27.5f), 3.1f, 1.40f)
        };

        // Only the observer and a previously visible point are inputs. Don't infer a side
        // from a player on top of a box, in an open window or crossing the middle of a lane.
        public static int ReadExit(Vector3 observer, Vector3 seen, out Vector3 opposite)
        {
            int exit = 0;
            float best = 4.84f;
            opposite = default;
            if (seen.y > 2.35f) return 0;
            for (int i = 0; i < Obstacles.Length; ++i)
            {
                var obstacle = Obstacles[i];
                Vector3 p = seen - obstacle.Center;
                if (Mathf.Abs(p.x) > obstacle.X + 2.2f || Mathf.Abs(p.z) > obstacle.Z + 2.2f) continue;
                Vector3 d = observer - obstacle.Center;
                bool alongZ = Mathf.Abs(d.z) >= Mathf.Abs(d.x);
                float width = alongZ ? obstacle.X : obstacle.Z;
                float depth = alongZ ? obstacle.Z : obstacle.X;
                float facing = alongZ ? d.z : d.x;
                if (Mathf.Abs(facing) < depth + 1.8f) continue;
                float lateral = alongZ ? p.x : p.z;
                float side = Mathf.Sign(lateral);
                if (Mathf.Abs(lateral) < width - .38f) continue;
                float edge = Mathf.Sign(facing) * depth;
                float beyond = Mathf.Abs(lateral) - width - .56f;
                float longitudinal = alongZ ? p.z : p.x;
                float missed = Mathf.Max(0, Mathf.Abs(longitudinal) - depth);
                float penalty = beyond * beyond + missed * missed;
                if (penalty >= best) continue;
                best = penalty;
                float mirrored = -side * (width + .62f);
                float near = Mathf.Clamp(longitudinal, -depth, depth);
                near = Mathf.Lerp(near, edge, .40f);
                opposite = obstacle.Center + (alongZ ? new Vector3(mirrored, 1.22f, near) :
                    new Vector3(near, 1.22f, mirrored));
                exit = (i * 2 + (alongZ ? 1 : 2)) * (int)side;
            }
            return exit;
        }
    }
}

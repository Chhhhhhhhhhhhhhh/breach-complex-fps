using UnityEngine;

namespace TacOps.AI
{
    // An exit number is local to one face of one obstruction. Opposite
    // edges have opposite signs, including when the truck is rotated.
    public static class HarborCrossfire
    {
        public static readonly Vector3 SouthStack = new(-4.05f, 0, -26.1f);
        public static readonly Vector3 EastStack = new(40.7f, 0, -6);
        public static readonly Vector3 Customs = new(0, 0, 32.40f);
        private readonly struct Screen
        {
            public readonly Vector3 Center;
            public readonly Quaternion Local, World;
            public readonly float X, Z;
            public Screen(Vector3 center, float x, float z)
            {
                Center = center; X = x; Z = z;
                Local = World = Quaternion.identity;
            }

            public Screen(BoxCollider box, bool truck)
            {
                var tr=box.transform;
                World=tr.rotation;
                Local=Quaternion.Inverse(World);
                var half=Vector3.Scale(box.size, tr.lossyScale)*.5f;
                X=half.x;
                Z=half.z;
                Center=tr.TransformPoint(box.center)-Vector3.up*(half.y+(truck?.9f:.03f));
            }
        }

        // Half extents, including the long sides of both old stacks along the warehouse.
        private static readonly Screen[] Depot =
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

        private static Screen[] Ferry = System.Array.Empty<Screen>();

        // Survey the actual solid cargo and truck bodies once at load time.
        // Open-ended containers have separate side walls and are excluded.
        internal static void Survey(Transform surfaces)
        {
            var screens = new System.Collections.Generic.List<Screen>(24);
            foreach (var box in surfaces.GetComponentsInChildren<BoxCollider>())
            {
                if (box.gameObject.layer!=TacOps.Contracts.TacOpsLayers.Environment || box.name!="Steel") continue;
                var size=box.size;
                if (size.x<2.24f || size.x>2.88f || size.z<5f || size.z>14f ||
                    size.y<2.45f || size.y>3.31f || box.transform.up.y<.995f) continue;
                float baseY=box.transform.position.y-size.y*.5f;
                if (baseY>2.78f || baseY<-.12f) continue;
                screens.Add(new Screen(box,baseY>.61f));
            }
            Ferry=screens.ToArray();
        }

        // Only the observer and a previously visible point are inputs. Don't infer a side
        // from a player on top of a box, in an open window or crossing the middle of a lane.
        public static int ReadExit(Vector3 observer, Vector3 seen, out Vector3 opposite, bool ferry = false)
        {
            var obstacles = ferry ? Ferry : Depot;
            int exit = 0;
            float best = 4.84f;
            opposite = default;
            for (int i = 0; i < obstacles.Length; ++i)
            {
                var obstacle = obstacles[i];
                Vector3 p = obstacle.Local * (seen - obstacle.Center);
                if ((ferry && p.y < .22f) || p.y > 2.35f) continue;
                if (Mathf.Abs(p.x) > obstacle.X + 2.2f || Mathf.Abs(p.z) > obstacle.Z + 2.2f) continue;
                Vector3 d = obstacle.Local * (observer - obstacle.Center);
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
                opposite = obstacle.Center + obstacle.World * (alongZ ? new Vector3(mirrored, 1.22f, near) :
                    new Vector3(near, 1.22f, mirrored));
                exit = (i * 2 + (alongZ ? 1 : 2)) * (int)side;
            }
            return exit;
        }
    }
}

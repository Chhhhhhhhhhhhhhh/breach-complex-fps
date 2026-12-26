using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Editor
{
    // Vehicle coordinates are relative to the prefab, with the forks pointing along +Z.
    // Use the same shapes for the two levels and for navigation, vaults and shot queries.
    internal static class TacOpsPropCollisions
    {
        private static void Box(GameObject root, string name, Vector3 center, Vector3 size, float yaw = 0)
        {
            HarborDepotMaterialLibrary.AddSnugBoxColliderChild(root, name, center, size, TacOpsLayers.Environment);
            if (yaw != 0f) root.transform.Find(name).localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        public static void Forklift(GameObject root)
        {
            // Rounded counterweight and wheelbase, keeping the open space above the engine.
            Box(root, "Col_Chassis", new Vector3(0, .39f, -.44f), new Vector3(1.22f, .74f, 1.54f));
            Box(root, "Col_Engine", new Vector3(0, .89f, -.885f), new Vector3(1.12f, .30f, .77f));
            Box(root, "Col_Counterweight", new Vector3(0, .645f, -1.37f), new Vector3(.84f, .79f, .36f));
            Box(root, "Col_CabSeat", new Vector3(0, 1.245f, -.81f), new Vector3(.45f, .48f, .095f));
            Box(root, "Col_CabRoof", new Vector3(0, 2.095f, -.57f), new Vector3(1.01f, .09f, 1.07f));
            Box(root, "Col_Carriage", new Vector3(0, .49f, .355f), new Vector3(.91f, .81f, .215f));
            for (int i = -1; i <= 1; i += 2)
            {
                string side = i < 0 ? "_L" : "_R";
                Box(root, "Col_CabRear" + side, new Vector3(i * .46f, 1.53f, -1.074f), new Vector3(.065f, 1.08f, .08f));
                Box(root, "Col_CabPost" + side, new Vector3(i * .47f, 1.41f, -.04f), new Vector3(.068f, 1.32f, .075f));
                Box(root, "Col_Mast" + side, new Vector3(i * .329f, 1.51f, .303f), new Vector3(.094f, 1.30f, .117f));
                Box(root, "Col_Tine" + side, new Vector3(i * .281f, .084f, 1.024f), new Vector3(.108f, .064f, 1.15f));
            }
        }

        public static void CableReels(GameObject root)
        {
            // The upright drum and the smaller horizontal reel have different silhouettes.
            // Only the pallet reaches the outer corners at ankle height.
            // The wooden flanges extend beyond the wound cable only at the ends of the drum.
            Box(root, "Col_MainSpool", new Vector3(.489f, .755f, .024f), new Vector3(1.18f, .56f, .795f));
            Box(root, "Col_SpoolLipFront", new Vector3(.489f, .755f, .403f), new Vector3(1.427f, .54f, .055f));
            Box(root, "Col_SpoolLipRear", new Vector3(.489f, .755f, -.387f), new Vector3(1.427f, .54f, .055f));
            Box(root, "Col_SpoolHub", new Vector3(.489f, .755f, .024f), new Vector3(1.109f, 1.109f, .805f));
            Box(root, "Col_SpoolCrown", new Vector3(.489f, .755f, .024f), new Vector3(.56f, 1.474f, .805f));
            Box(root, "Col_SpoolPallet", new Vector3(-.686f, .105f, .052f), new Vector3(1.116f, .20f, .927f));
            var center = new Vector3(-.673f, .401f, .038f);
            var core = new Vector3(.672f, .405f, .672f);
            Box(root, "Col_ReelCore", center, core);
            Box(root, "Col_ReelRim", center, core, 45);
        }
    }
}

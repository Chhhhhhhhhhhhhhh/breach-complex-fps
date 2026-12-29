using UnityEditor;

namespace TacOps.Editor
{
    public static class PackBake
    {
        // Run in the local project containing the licensed source art and scripts.
        [MenuItem("TacOps/Weapons/Rebuild complete field kit")]
        public static void Run()
        {
            TacticalViewmodelBuilder.Build();
            FieldKitBuilder.Bake();
            PackEffectsBuilder.Bake();
            AssetDatabase.SaveAssets();
        }

        public static void BuildWindows()
        {
            Run();
            TacOpsWindowsBuilder.BuildWindowsOnly();
        }
    }
}

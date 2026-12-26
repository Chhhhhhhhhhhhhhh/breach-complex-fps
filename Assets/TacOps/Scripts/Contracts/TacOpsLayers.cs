using UnityEngine;

namespace TacOps.Contracts
{
    /// <summary>
    /// Frozen layer indices, bitmasks, and tag names configured in ProjectSettings/TagManager.asset
    /// and ProjectSettings/DynamicsManager.asset.
    /// </summary>
    public static class TacOpsLayers
    {
        // Built-in Unity layers
        public const int Default       = 0;
        public const int TransparentFX = 1;
        public const int IgnoreRaycast = 2;
        public const int Water         = 4;
        public const int UI            = 5;

        // TacOps custom layers (6..18)
        public const int Player        = 6;
        public const int Viewmodel     = 7;
        public const int EnemyBody     = 8;
        public const int EnemyHitbox   = 9;
        public const int Environment   = 10;
        public const int Destructible  = 11;
        public const int Projectile    = 12;
        public const int Ragdoll       = 13;
        public const int Interactable  = 14;
        public const int Debris        = 15;
        public const int HeldProp      = 16;
        public const int StairWalk     = 17; // smooth support for the player and navigation only
        public const int StairTreads   = 18; // modeled steps for ballistics, sight and dynamic bodies

        // Layer names
        public const string PlayerName       = "Player";
        public const string ViewmodelName    = "Viewmodel";
        public const string EnemyBodyName    = "EnemyBody";
        public const string EnemyHitboxName  = "EnemyHitbox";
        public const string EnvironmentName  = "Environment";
        public const string DestructibleName = "Destructible";
        public const string ProjectileName   = "Projectile";
        public const string RagdollName      = "Ragdoll";
        public const string InteractableName = "Interactable";
        public const string DebrisName       = "Debris";
        public const string HeldPropName     = "HeldProp";

        // Tags
        public const string TagPlayer       = "Player";
        public const string TagEnemy        = "Enemy";
        public const string TagDestructible = "Destructible";
        public const string TagInteractable = "Interactable";
        public const string TagCoverPoint   = "CoverPoint";

        // Single-layer masks
        public const int DefaultMask      = 1 << Default;
        public const int UIMask           = 1 << UI;
        public const int PlayerMask       = 1 << Player;
        public const int ViewmodelMask    = 1 << Viewmodel;
        public const int EnemyBodyMask    = 1 << EnemyBody;
        public const int EnemyHitboxMask  = 1 << EnemyHitbox;
        public const int EnvironmentMask  = (1 << Environment) | (1 << StairTreads);
        public const int NavigationMask   = (1 << Environment) | (1 << StairWalk);
        public const int DestructibleMask = 1 << Destructible;
        public const int ProjectileMask   = 1 << Projectile;
        public const int RagdollMask      = 1 << Ragdoll;
        public const int InteractableMask = 1 << Interactable;
        public const int DebrisMask       = 1 << Debris;
        public const int HeldPropMask     = 1 << HeldProp;

        // Composite gameplay query masks
        public const int WorldGeometryMask   = DefaultMask | EnvironmentMask | DestructibleMask;
        public const int PlayerBulletHitMask = DefaultMask | EnvironmentMask | DestructibleMask | EnemyHitboxMask | HeldPropMask;
        public const int EnemyBulletHitMask  = DefaultMask | EnvironmentMask | DestructibleMask | PlayerMask | HeldPropMask;
        public const int FfaBotBulletHitMask = DefaultMask | EnvironmentMask | DestructibleMask | PlayerMask | EnemyHitboxMask | EnemyBodyMask | HeldPropMask;
        public const int ExplosionTargetMask = PlayerMask | EnemyBodyMask | EnemyHitboxMask | DestructibleMask | RagdollMask | HeldPropMask;
        public const int InteractQueryMask   = InteractableMask;
        public const int GrabQueryMask       = DestructibleMask | InteractableMask | HeldPropMask;
        public const int KickQueryMask       = EnemyBodyMask | EnemyHitboxMask | DestructibleMask | RagdollMask | InteractableMask | HeldPropMask;

        // 3-Camera URP stack culling masks
        public const int MainCameraCullingMask      = ~(ViewmodelMask | UIMask);
        public const int ViewmodelCameraCullingMask = ViewmodelMask;
        public const int UICameraCullingMask        = UIMask;

        /// <summary>
        /// Keep player-only stair supports separate from the visible treads and
        /// enforce debris and held-prop contacts as in DynamicsManager.asset.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void ApplyPhysicsLayerMatrix()
        {
            for (int layer = 0; layer < 32; layer++)
            {
                Physics.IgnoreLayerCollision(StairWalk, layer, layer != Player);
                bool debrisCollides = layer == Default || layer == Environment || layer == StairTreads || layer == Destructible;
                Physics.IgnoreLayerCollision(Debris, layer, !debrisCollides);
            }

            Physics.IgnoreLayerCollision(Player, StairTreads, true);
            Physics.IgnoreLayerCollision(Ragdoll, StairTreads, false);
            Physics.IgnoreLayerCollision(HeldProp, Player, true);
            Physics.IgnoreLayerCollision(HeldProp, Viewmodel, true);
            Physics.IgnoreLayerCollision(HeldProp, EnemyHitbox, true);
            Physics.IgnoreLayerCollision(HeldProp, Ragdoll, true);
            Physics.IgnoreLayerCollision(HeldProp, Debris, true);
        }

        public static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null) return;
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                transforms[i].gameObject.layer = layer;
            }
        }
    }
}

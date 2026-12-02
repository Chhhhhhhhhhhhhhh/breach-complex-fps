using UnityEngine;

namespace TacOps.Contracts
{
    /// <summary>
    /// Data-driven tactical enemy archetype tuning contract for OPERATION: IRON KILLHOUSE.
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyArchetype", menuName = "TacOps/Enemy Archetype")]
    public sealed class EnemyArchetypeSO : ScriptableObject
    {
        [Header("Identity")]
        public EnemyRole Role = EnemyRole.Rifleman;
        public string DisplayName = "RIFLEMAN";
        public GameObject Prefab;

        [Header("Vitals & Hit Multipliers")]
        [Min(10f)] public float MaxHealth = 100f;
        [Min(1f)] public float HeadDamageMultiplier = 2.0f;
        [Min(1f)] public float VisorDamageMultiplier = 2.5f;
        [Range(0.25f, 1.25f)] public float LimbDamageMultiplier = 0.75f;
        [Min(1f)] public float StaggerDamageThreshold = 30f;
        [Min(0.05f)] public float StaggerDuration = 0.28f;

        [Header("Mobility")]
        [Min(0.5f)] public float WalkSpeed = 3.4f;
        [Min(0.5f)] public float SprintSpeed = 5.4f;
        [Min(60f)] public float AngularSpeed = 420f;
        [Min(1f)] public float Acceleration = 12f;

        [Header("Senses & Engagement Ranges")]
        [Min(5f)] public float SightRange = 46f;
        [Range(40f, 180f)] public float SightFovDegrees = 125f;
        [Min(2f)] public float PreferredEngageDistance = 18f;
        [Min(1f)] public float MinEngageDistance = 7f;
        [Min(5f)] public float MaxAttackRange = 42f;

        [Header("Firepower & Telegraph")]
        public WeaponId WeaponId = WeaponId.M4A1;
        public SoundEventId FireSound = SoundEventId.ShotEnemyRifle;
        [Min(1)] public int BurstMinShots = 3;
        [Min(1)] public int BurstMaxShots = 5;
        [Min(0.04f)] public float TimeBetweenBurstShots = 0.11f;
        [Min(0.2f)] public float BurstCooldownMin = 0.85f;
        [Min(0.2f)] public float BurstCooldownMax = 1.65f;
        [Min(1)] public int MagazineCapacity = 30;
        [Min(0.5f)] public float ReloadSeconds = 2.2f;
        [Min(1f)] public float ShotDamage = 11f;
        [Range(0.5f, 12f)] public float AimSpreadDegrees = 3.2f;
        [Min(0.1f)] public float TelegraphSeconds = 0.35f;

        [Header("Tactical AI Weights")]
        [Range(0f, 1f)] public float CoverPreference = 0.75f;
        [Range(0f, 1f)] public float FlankWeight = 0.25f;
        [Min(1f)] public float GrenadeEvadeRadius = 7.5f;
        [Range(0f, 1f)] public float SuppressionTolerance = 0.5f;

        [Header("Scoring & Visual Accent")]
        [Min(10)] public int KillScore = 100;
        [Min(0)] public int HeadshotBonusScore = 50;
        public Color VisorAccentColor = new Color(0.961f, 0.620f, 0.043f, 1f);
    }
}

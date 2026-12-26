using UnityEngine;

namespace TacOps.Contracts
{
    /// <summary>
    /// Data-driven weapon tuning contract for OPERATION: IRON KILLHOUSE.
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponData", menuName = "TacOps/Weapon Data")]
    public sealed class WeaponDataSO : ScriptableObject
    {
        [Header("Identity")]
        public WeaponId WeaponId = WeaponId.M4A1;
        public string WeaponCode = "VX4";
        public string DisplayName = "TR15";
        public WeaponCategory Category = WeaponCategory.AssaultRifle;
        public WeaponSlot Slot = WeaponSlot.Primary;
        [Range(1, 8)] public int ArmorySlotNumber = 5;
        [Min(0)] public int ArmoryCost = 1400;
        public FireMode DefaultFireMode = FireMode.Auto;
        public bool SupportsAutoToggle = true;

        [Header("Damage & Ballistics")]
        [Min(1f)] public float BaseDamage = 32f;
        [Min(1f)] public float HeadshotMultiplier = 2.0f;
        [Range(0.25f, 1.5f)] public float LimbMultiplier = 0.75f;
        [Min(1f)] public float FalloffStartMeters = 25f;
        [Min(2f)] public float FalloffEndMeters = 65f;
        [Range(0.2f, 1f)] public float MinDamageMultiplier = 0.65f;
        [Min(5f)] public float EffectiveRange = 120f;
        [Min(0f)] public float HitImpulse = 14f;
        [Min(1)] public int PelletsPerShot = 1;
        [Min(0.1f)] public float DestructibleDamageMultiplier = 1.0f;
        [Min(0)] public int MaxPenetrations = 1;
        [Range(0f, 1f)] public float ArmorPenetration = 0.45f;
        [Min(100f)] public float TracerVelocityMetersPerSec = 560f;
        [Min(1f)] public float TracerStreakLengthMeters = 5.0f;

        [Header("Cadence & Reload")]
        [Min(30f)] public float RoundsPerMinute = 750f;
        [Min(1)] public int MagazineSize = 30;
        [Min(0)] public int StartingReserveAmmo = 120;
        [Min(0)] public int MaxReserveAmmo = 180;
        [Min(0.2f)] public float TacticalReloadSeconds = 1.65f;
        [Min(0.2f)] public float EmptyReloadSeconds = 2.15f;
        [Min(0.1f)] public float EquipSeconds = 0.35f;
        [Min(0.05f)] public float SprintToFireSeconds = 0.14f;
        public bool SupportsIncrementalShellReload = false;
        [Min(0.08f)] public float ShellReloadStartSeconds = 0.28f;
        [Min(0.10f)] public float ShellInsertSeconds = 0.42f;
        [Min(0.10f)] public float ShellReloadEndSeconds = 0.34f;

        [Header("Camera Recoil")]
        public float RecoilPitchMin = 1.05f;
        public float RecoilPitchMax = 1.45f;
        public float RecoilYawMin = -0.55f;
        public float RecoilYawMax = 0.55f;
        public Vector2[] RecoilPattern = new Vector2[0];
        [Min(0.1f)] public float RecoilHorizontalDriftScale = 1.0f;
        [Min(1f)] public float RecoilSnappiness = 18f;
        [Min(1f)] public float RecoilRecoverySpeed = 9f;
        [Range(0.2f, 1f)] public float AdsRecoilMultiplier = 0.62f;

        [Header("Viewmodel Kick & Handling")]
        public float VisualKickZ = 0.045f;
        public float VisualClimbDeg = 2.6f;
        public float VisualRollDeg = 1.2f;
        public float BoltBlowbackDistance = 0.045f;

        [Header("ADS, Eye-Relief & Optics")]
        public OpticType OpticType = OpticType.RedDot;
        [Range(1.0f, 4.0f)] public float OpticZoomFactor = 1.18f;
        [Range(22f, 85f)] public float AdsFov = 66f;
        [Range(46f, 76f)] public float ViewmodelAdsFov = 62f;
        [Range(0.16f, 0.45f)] public float AdsEyeReliefZ = 0.305f;
        [Min(0.05f)] public float AdsTransitionSeconds = 0.13f;
        [Range(0.3f, 1f)] public float AdsMoveSpeedMultiplier = 0.58f;
        public Vector3 HipLocalOffset = new Vector3(0.185f, -0.185f, 0.435f);
        public Vector3 AdsLocalOffset = new Vector3(0.0f, -0.095f, 0.295f);
        [Min(0.1f)] public float ReticleScale = 1.0f;
        [Min(0f)] public float HipSpreadDegrees = 1.8f;
        [Min(0f)] public float AdsSpreadDegrees = 0.18f;
        [Min(0f)] public float MoveSpreadDegrees = 1.1f;
        [Min(0f)] public float SprintSpreadDegrees = 3.2f;
        [Min(0f)] public float AirSpreadDegrees = 4.0f;
        [Min(0f)] public float SpreadPerShotDegrees = 0.38f;
        [Min(0.1f)] public float MaxSpreadDegrees = 6.5f;
        [Min(0.5f)] public float SpreadRecoveryPerSecond = 8.5f;

        [Header("Tactical Laser & Canted Stance")]
        [HideInInspector] public int PresetRevision = 0;
        public bool HasDefaultLaserAttachment = true;
        public bool AllowOpticAttachment = true;
        public bool AllowMuzzleAttachment = true;
        public bool AllowUnderbarrelAttachment = true;
        public Vector3 TacStanceLocalOffset = new Vector3(-0.154f, 0.076f, -0.163f);
        public Vector3 TacStanceLocalEuler = new Vector3(0.0f, 0.0f, 48.0f);
        [Range(0f, 18f)] public float TacStanceFovZoomDeg = 10.5f;
        [Range(0.25f, 1f)] public float TacStanceSpreadMultiplier = 0.46f;
        [Range(0.5f, 1f)] public float TacStanceMoveSpeedMultiplier = 0.90f;
        [Range(0.4f, 1f)] public float TacStanceRecoilScale = 0.78f;

        [Header("Prefab, Sockets & Audio")]
        public GameObject ViewmodelPrefab;
        public string MuzzleSocketName = "MuzzleSocket";
        public string EjectSocketName = "EjectSocket";
        public string OpticSightAnchorName = "OpticSightAnchor";
        public string BoltCarrierName = "BoltCarrier";
        public string MagazineName = "Magazine";
        public string LeftHandGripSocketName = "LeftHandGripSocket";
        public string RightHandGripSocketName = "RightHandGripSocket";
        public SoundEventId FireSound = SoundEventId.ShotM4A1;
        public SoundEventId ReloadMagOutSound = SoundEventId.ReloadMagOut;
        public SoundEventId ReloadMagInSound = SoundEventId.ReloadMagIn;
        public SoundEventId ReloadBoltSound = SoundEventId.ReloadBoltRack;
        [Min(0f)] public float MuzzleLightIntensity = 4.5f;
        [Min(0.5f)] public float MuzzleLightRange = 6.5f;

        public float SecondsBetweenShots => RoundsPerMinute > 0.01f ? 60f / RoundsPerMinute : 0.1f;

        public float EvaluateDamage(float distanceMeters, HitZone zone)
        {
            float falloffT = FalloffEndMeters > FalloffStartMeters
                ? Mathf.InverseLerp(FalloffStartMeters, FalloffEndMeters, distanceMeters)
                : 0f;
            float distanceScale = Mathf.Lerp(1f, MinDamageMultiplier, falloffT);

            float zoneScale;
            switch (zone)
            {
                case HitZone.Head:       zoneScale = HeadshotMultiplier; break;
                case HitZone.ArmorVisor: zoneScale = HeadshotMultiplier * 1.25f; break;
                case HitZone.Limb:       zoneScale = LimbMultiplier; break;
                case HitZone.Torso:
                default:                 zoneScale = 1f; break;
            }

            return BaseDamage * distanceScale * zoneScale;
        }
    }
}

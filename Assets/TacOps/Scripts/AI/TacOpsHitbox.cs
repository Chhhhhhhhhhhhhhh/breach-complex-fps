using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    /// <summary>
    /// Locational damage collider living on Layer 9 (EnemyHitbox).
    /// Implements IDamageable and forwards zone-scaled damage (Head 2.0x, ArmorVisor 2.5x,
    /// Torso 1.0x, Limb 0.75x) plus the struck bone transform to its parent TacOpsEnemyAI.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsHitbox : MonoBehaviour, IDamageable
    {
        [Header("Hitbox Binding")]
        [SerializeField] private TacOpsEnemyAI owner;
        [SerializeField] private HitZone hitZone = HitZone.Torso;
        [SerializeField] private Transform hitBone;

        [Tooltip("Optional override (> 0). When <= 0, uses the parent EnemyArchetypeSO multiplier for this HitZone.")]
        [SerializeField] private float customDamageMultiplier = -1f;

        private Collider _collider;

        public TacOpsEnemyAI Owner => owner;
        public HitZone HitZone => hitZone;
        public Transform HitBone => hitBone != null ? hitBone : transform;
        public bool IsArmorZone =>
            (hitZone == HitZone.ArmorVisor && (owner == null || owner.HasRemainingHelmetArmor))
            || (hitZone == HitZone.Head && owner != null && owner.HasRemainingHelmetArmor)
            || (hitZone == HitZone.Torso && owner != null && owner.HasRemainingBodyArmor);

        public bool IsAlive => owner != null && owner.IsAlive;
        public float CurrentHealth => owner != null ? owner.CurrentHealth : 0f;
        public float MaxHealth => owner != null ? owner.MaxHealth : 0f;

        private void Awake()
        {
            gameObject.layer = TacOpsLayers.EnemyHitbox;
            _collider = GetComponent<Collider>();

            if (owner == null)
            {
                owner = GetComponentInParent<TacOpsEnemyAI>();
            }

            if (hitBone == null)
            {
                hitBone = transform.parent != null ? transform.parent : transform;
            }
        }

        /// <summary>
        /// Deterministic wiring helper for scene builders and runtime auto-hitbox setup.
        /// </summary>
        public void Configure(TacOpsEnemyAI enemyOwner, HitZone zone, Transform bone, float multiplierOverride = -1f)
        {
            owner = enemyOwner;
            hitZone = zone;
            hitBone = bone != null ? bone : transform;
            customDamageMultiplier = multiplierOverride;
            gameObject.layer = TacOpsLayers.EnemyHitbox;

            if (_collider == null)
            {
                _collider = GetComponent<Collider>();
            }
        }

        public void SetHitboxEnabled(bool enabledState)
        {
            if (_collider == null)
            {
                _collider = GetComponent<Collider>();
            }

            if (_collider != null)
            {
                _collider.enabled = enabledState;
            }
        }

        public float GetEffectiveMultiplier()
        {
            if (customDamageMultiplier > 0f)
            {
                return customDamageMultiplier;
            }

            if (owner != null)
            {
                return owner.GetZoneMultiplier(hitZone);
            }

            switch (hitZone)
            {
                case HitZone.Head:       return 2.0f;
                case HitZone.ArmorVisor: return 2.5f;
                case HitZone.Limb:       return 0.75f;
                case HitZone.Torso:
                default:                 return 1.0f;
            }
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (owner == null || !owner.IsAlive)
            {
                return new HitResult
                {
                    Accepted = false,
                    HitZone = hitZone,
                    SurfaceType = hitZone == HitZone.ArmorVisor ? SurfaceType.Metal : SurfaceType.Flesh,
                    HitPoint = info.Point
                };
            }

            DamageInfo forwarded = info;

            // Explosions apply radial splash at 1.0x torso damage (deduplicated per unit in TacOpsEnemyAI);
            // ballistic and melee hits apply locational zone multipliers cleanly.
            if (forwarded.IsExplosive)
            {
                forwarded.HitZone = HitZone.Torso;
            }
            else
            {
                forwarded.HitZone = hitZone;
                forwarded.Amount *= GetEffectiveMultiplier();
            }

            return owner.ReceiveHitboxDamage(in forwarded, HitBone);
        }
    }
}

using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Combat
{
    public sealed class RangePlate : MonoBehaviour, IDamageable
    {
        FiringRange owner;
        float travel, speed, droppedAt;
        bool paper, down;
        Collider[] solids;

        public bool IsAlive => !down;
        public float CurrentHealth => down ? 0 : 1;
        public float MaxHealth => 1;

        internal void Setup(FiringRange range, float travel, float speed, bool paper = false)
        {
            owner = range;
            this.travel = travel;
            this.speed = speed;
            this.paper = paper;
        }

        internal void ResetPlate()
        {
            if (paper) return;
            down = false;
            transform.localRotation = Quaternion.identity;
            solids ??= GetComponentsInChildren<Collider>();
            foreach (var part in solids) part.enabled = true;
        }

        void Update()
        {
            if (travel > 0)
                transform.localPosition = new Vector3(travel * Mathf.Sin(Time.time * speed), .24f, 0);
            if (!down) return;
            float age = Time.time - droppedAt;
            if (age >= .98f) { ResetPlate(); return; }
            float angle = age < .14f ? 83 * Mathf.Sin(age * 11.22f)
                : age < .6f ? 83
                : age < .88f ? Mathf.SmoothStep(83, -3, (age - .6f) / .28f)
                : Mathf.SmoothStep(-3, 0, (age - .88f) / .1f);
            transform.localRotation = Quaternion.Euler(angle, 0, 0);
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (!owner || down || !info.IsPlayerSource || info.IsExplosive || info.IsMelee || info.Amount <= 0)
                return default;
            var point = transform.InverseTransformPoint(info.Point);
            bool precise = paper ? new Vector2(point.x, point.y + .32f).sqrMagnitude < .085f * .085f : point.y > 1.345f;
            owner.Strike(in info, precise, paper ? transform : null);
            if (!paper)
            {
                droppedAt = Time.time;
                down = true;
                foreach (var part in solids) part.enabled = false;
            }
            return new HitResult {
                Accepted = true, DamageDealt = info.Amount, HitPoint = info.Point,
                SurfaceType = paper ? SurfaceType.Wood : SurfaceType.Metal,
                HitZone = precise ? HitZone.Head : HitZone.Torso, IsHeadshot = precise
            };
        }
    }
}

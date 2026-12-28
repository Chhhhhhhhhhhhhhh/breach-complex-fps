using TacOps.Contracts;
using UnityEngine;

namespace TacOps.Weapons
{
    // One sample per trigger, shared by the aiming system and the visible action.
    // All gains are relative to the authored curves. Never change the fire interval.
    internal readonly struct ShotResponse
    {
        public readonly float Lift, Drift, Attack, Recovery, Travel, Flip, ReturnDelay, ReturnStrength;
        private ShotResponse(float lift, float drift, float attack, float recovery,
            float travel, float flip, float returnMs, float returnStrength)
        {
            Lift = lift;
            Drift = drift;
            Attack = attack;
            Recovery = recovery;
            Travel = travel;
            Flip = flip;
            ReturnDelay = returnMs * .001f;
            ReturnStrength = returnStrength;
        }

        public static float BurstWindow(float cycle) => Mathf.Max(.245f, cycle + .158f);

        public static ShotResponse At(WeaponId id, int index, bool auto)
        {
            int shot = auto ? index : 0;
            // Keep bursts controllable, then let the individual receivers settle at different rates.
            switch (id)
            {
                case WeaponId.M4A1:
                    float rise = Mathf.SmoothStep(0, 1, (shot - 1) / 6f);
                    return new ShotResponse(.86f + .25f*rise, .51f + .50f*rise, 1.07f, 1.07f,
                        1f, 1f, 48, .064f);
                case WeaponId.MP7:
                    float buzz = Mathf.SmoothStep(0, 1, shot / 5f);
                    return new ShotResponse(.82f + .22f*buzz, .65f + .45f*buzz, 1.13f, 1.13f,
                        .89f, .93f, 37, .062f);
                case WeaponId.KR76:
                    float climb = Mathf.SmoothStep(0, 1, shot / 7f);
                    return new ShotResponse((shot == 0 ? 1.02f : .90f) + .23f*climb,
                        .69f + .39f*climb, 1.04f, .98f, 1.08f, 1.08f, 64, .122f);
                case WeaponId.MG55:
                    // The belt feed settles after the first few rounds, then sustained fire walks.
                    float seat = Mathf.SmoothStep(0, 1, shot / 4f);
                    float heat = Mathf.SmoothStep(0, 1, (shot - 6) / 10f);
                    return new ShotResponse(1.01f - .12f*seat + .26f*heat,
                        .81f - .18f*seat + .45f*heat, .96f, .93f, 1.1f - .13f*seat, .92f + .13f*heat, 55, .148f);
                case WeaponId.M1911:  return new ShotResponse(.95f, .78f, 1.13f, 1.11f, .93f, 1.04f, 51, .092f);
                case WeaponId.HC50:   return new ShotResponse(1.04f, .86f, 1.02f, .92f, 1.03f, 1.12f, 0, 0);
                case WeaponId.M870:   return new ShotResponse(1.03f, .84f, .97f, .96f, 1.06f, 1.04f, 85, .14f);
                case WeaponId.Chigurh:return new ShotResponse(.94f, .68f, 1.13f, 1.16f, .86f, .84f, 62, .092f);
                case WeaponId.SR7:    return new ShotResponse(.90f, .68f, 1.08f, 1.18f, .84f, .78f, 68, .098f);
                case WeaponId.Oryx:   return new ShotResponse(1.08f, .76f, .92f, .88f, 1.12f, 1.09f, 0, 0);
                default:              return new ShotResponse(1, 1, 1, 1, 1, 1, 0, 0);
            }
        }
    }
}

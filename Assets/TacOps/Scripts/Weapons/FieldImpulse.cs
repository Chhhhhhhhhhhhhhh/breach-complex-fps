using System;
using TacOps.Contracts;
using UnityEngine;
namespace TacOps.Weapons
{
    // The distributable game code has no compile-time dependency on the optional package.
    public abstract class FieldImpulse : MonoBehaviour
    {
        public static Func<GameObject,WeaponId,FieldImpulse> Create;
        public abstract void Trigger(float interval,bool automatic,bool ads);
        public abstract void Advance(float dt,float ads, out Vector3 offset,out Vector3 angles,out Vector3 shake);
        public abstract void Rest();
    }
}

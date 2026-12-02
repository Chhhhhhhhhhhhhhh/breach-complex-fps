using UnityEngine;

namespace TacOps.Weapons
{
    /// <summary>
    /// Lightweight AnimationEvent receiver attached directly to unified skinned viewmodel Animator
    /// GameObjects (<c>VM_Rig_{M4A1,MP7,M1911}</c>). Catches baked clip events
    /// (<c>OnReloadFoley(string)</c> and <c>OnReloadAmmoCommitted()</c>) and forwards them to
    /// <see cref="TacOpsWeaponController"/> for frame-accurate reload foley and mid-reload ammo commit.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsViewmodelAnimEventRelay : MonoBehaviour
    {
        private TacOpsWeaponController _weaponController;

        public void Bind(TacOpsWeaponController weaponController)
        {
            _weaponController = weaponController;
        }

        private TacOpsWeaponController ResolveController()
        {
            if (_weaponController == null)
            {
                _weaponController = GetComponentInParent<TacOpsWeaponController>();
            }
            return _weaponController;
        }

        /// <summary>
        /// Unity AnimationEvent callback fired on reload foley beats ("MagOut", "MagIn", "BoltSlap").
        /// </summary>
        public void OnReloadFoley(string foleyTag)
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            ResolveController()?.HandleReloadFoleyEvent(foleyTag);
        }

        /// <summary>
        /// Unity AnimationEvent callback fired at the mechanical magazine-lock / bolt-close moment
        /// so HUD ammo commits mid-reload (with full timer fallback inside TacOpsWeaponController).
        /// </summary>
        public void OnReloadAmmoCommitted()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            ResolveController()?.HandleReloadAmmoCommittedEvent();
        }
    }
}

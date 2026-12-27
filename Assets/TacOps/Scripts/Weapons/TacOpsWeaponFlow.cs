using TacOps.Contracts;
using UnityEngine;

namespace TacOps.Weapons
{
    public sealed partial class TacOpsWeaponController
    {
        // A checkpoint owns no ammunition. Only CommitReloadAmmo transfers rounds.
        private struct ReloadCheckpoint
        {
            public int InitialRounds;
            public float Progress;
            public bool Seated;
        }

        private int _reloadInitialRounds;
        private bool NeedsEmergencySidearm => _activeSlot.AmmoInMag == 0 ||
            (_isReloading && _shellReloadPhase == IncrementalReloadPhase.None &&
             _isEmptyReload && _reloadTimer < _reloadDuration * ReadyToFire);

        private float MagazineOut => _activeSlot.WeaponId switch
        {
            // Follow the first frame in which the old magazine or belt box
            // leaves its mount. Empty variants have different opening actions.
            WeaponId.SR7 => _isEmptyReload ? 15f / 175f : 15f / 124f,
            WeaponId.MG55 => _isEmptyReload ? 93f / 265f : 65f / 239f,
            WeaponId.HC50 => .32f,
            _ => _isEmptyReload ? .22f : .25f
        };

        private float ReadyToFire => _activeSlot.WeaponId switch
        {
            WeaponId.MG55 => .92f,
            WeaponId.HC50 => .90f,
            WeaponId.Oryx or WeaponId.SR7 => _isEmptyReload ? .91f : .78f,
            _ => _isEmptyReload ? .88f : .72f
        };

        private void InterruptReload()
        {
            if (_isReloading && _activeSlot != null && _shellReloadPhase == IncrementalReloadPhase.None)
            {
                float t = _reloadTimer / Mathf.Max(.1f, _reloadDuration);
                if ((_reloadAmmoCommitted || t >= MagazineOut) && t < ReadyToFire)
                {
                    // Replay only the unfinished hand motion, including the bolt on an empty reload.
                    float seat = weaponRig && weaponRig.TacticalReloadCommit > 0f
                        ? weaponRig.TacticalReloadCommit : .58f;
                    _activeSlot.Resume = new ReloadCheckpoint
                    {
                        InitialRounds = _reloadInitialRounds,
                        Progress = _reloadAmmoCommitted ? Mathf.Min(t, seat) : MagazineOut,
                        Seated = _reloadAmmoCommitted
                    };
                }
            }
            CancelReload();
        }

        private void TickMagazineTransition(float dt)
        {
            bool pressed = playerInput.FirePressedThisFrame && Time.frameCount > _suppressFireUntilFrame;
            if (pressed && !_reloadAmmoCommitted && _activeSlot.AmmoInMag > 0 &&
                _reloadTimer < MagazineOut * _reloadDuration)
            {
                CancelReload();
                PublishWeaponHud();
                HandleFireInput();
                return;
            }

            if (pressed && _reloadDuration * ReadyToFire - _reloadTimer <= .14f + dt)
                _fireBufferTimer = .17f;

            TickReload(dt);
            bool wantsShot = _fireBufferTimer > 0f || (!_activeSlot.IsSemiAuto && playerInput.FireHeld);
            if (!wantsShot) return;
            if (_isReloading)
            {
                if (!_reloadAmmoCommitted || _reloadTimer < _reloadDuration * ReadyToFire) return;
                // Leave the tail of the action track audible as the hands clear the gun.
                _isReloading = _isEmptyReload = false;
                _reloadTimer = 0f;
                weaponRig?.FinishReload();
                UpdateSlideLockVisual();
                PublishWeaponHud();
            }
            HandleFireInput();
        }
    }
}

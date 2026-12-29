using TacOps.Contracts;
using TacOps.Destruction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TacOps.Weapons
{
    public sealed partial class TacOpsWeaponController
    {
        enum FieldAction { None, Pickup, Equip, Push, Deploy, Stow, Attach, Detach }
        FieldAction fieldAction;
        TacticalViewmodel fieldView;
        TacOpsDestructibleDoor pendingDoor;
        MuzzleAttachment bareMuzzle;
        float actionTime, actionSeconds;
        int actionStart;
        bool latched, rapidSwap, pendingPickup, suppliesOnly, bipodOut;
        float supportWeight;
        public bool IsHandlingKit => fieldAction != FieldAction.None;
        public bool IsBipodDeployed => ActiveWeaponId == WeaponId.Oryx && bipodOut;
        public bool IsBipodBraced => IsBipodDeployed && supportWeight > .7f && CanSettle();
        float Supported => IsBipodDeployed && CanSettle() ? supportWeight : 0f;

        bool CanSettle() => playerMotor && playerMotor.IsGrounded && !playerMotor.IsSliding &&
            !playerMotor.IsVaulting && playerMotor.PlanarSpeed < .48f && !IsHandlingKit &&
            !_isSwapping && !_isReloading && !_isMeleeActive && !_isCookingGrenade && !_isThrowingGrenade;

        void TickBrace(float dt)
        {
            if (!IsBipodDeployed || !CanSettle()) { supportWeight = 0f; return; }
            bool supported = playerMotor.IsCrouching;
            if (!supported)
            {
                var eye = GetEyeTransform();
                Vector3 fore = eye.forward * .66f;
                // A high box or a windowsill supports the rifle without crouching.
                if (!Physics.Raycast(eye.position,eye.forward,.66f,TacOpsLayers.WorldGeometryMask,
                    QueryTriggerInteraction.Ignore) &&
                    Physics.Raycast(eye.position + fore, Vector3.down, out var contact,.68f,
                        TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                    supported = contact.normal.y > .74f && contact.distance > .08f;
            }
            supportWeight = Mathf.MoveTowards(supportWeight, supported ? 1f : 0f, dt * (supported ? 5f : 15f));
        }

        void BindFieldView(GameObject model)
        {
            pendingPickup = false;
            supportWeight = 0f;
            fieldView = model ? model.GetComponent<TacticalViewmodel>() : null;
            if (fieldView) fieldView.SetLegs(IsBipodDeployed);
        }

        internal bool TryPushDoor(TacOpsDestructibleDoor door)
        {
            if (!door || !door.IsAlive || !fieldView || !fieldView.pushDoor.hands ||
                !ReadyForAction() || !playerMotor || !playerMotor.IsCrouching) return false;
            pendingDoor = door;
            BeginFieldAction(FieldAction.Push, fieldView.pushDoor, .64f);
            return true;
        }

        bool ReadyForAction() => fieldView && weaponRig && !IsHandlingKit &&
            !_isSwapping && !_isReloading && !_isMeleeActive && !_isThrowingGrenade && !_isCookingGrenade &&
            _activeSlot != null && _activeSlot.Resume.Progress <= 0f &&
            (_activeSlot.NextShot <= Time.time || _activeSlot.AmmoInMag == 0) &&
            (playerMotor == null || (playerMotor.IsGrounded && !playerMotor.IsVaulting &&
                !playerMotor.IsSliding && !playerMotor.IsSprinting && !playerMotor.IsTacticalSprinting));

        void BeginFieldAction(FieldAction kind, TacticalViewmodel.Motion clip, float seconds, Transform tube = null)
        {
            weaponRig.CancelInspect(true);
            ClearTacStanceState(true);
            ClearSniperScopeState(false);
            _isAiming = false;
            _fireBufferTimer = 0f;
            actionStart = Time.frameCount;
            latched = false;
            actionSeconds = seconds;
            actionTime = 0f;
            fieldAction = kind;
            fieldView.BeginAction(clip, tube);
            if (kind != FieldAction.Push)
            {
                string sound = kind switch {
                    FieldAction.Deploy => "BipodDeploy", FieldAction.Stow => "BipodStow",
                    FieldAction.Attach => "Attach", FieldAction.Detach => "Detach",
                    FieldAction.Equip => "Equip", _ => "Pickup"
                };
                ResolveAudioManager()?.PlayKitAction(fieldView.id,sound,seconds);
            }
        }

        // The workshop may still have time paused when the weapon is bought.
        // Run this on the first controllable frame, after its model is bound.
        bool QueueAcquisition()
        {
            suppliesOnly = false;
            pendingPickup = fieldView && fieldView.pickup.hands;
            return pendingPickup;
        }

        void QueueSupplies()
        {
            // A second purchase while the shop is open must not replace the
            // initial charge / chamber check for a newly issued MKR9.
            if (!pendingPickup && QueueAcquisition()) suppliesOnly = true;
        }

        void BeginDevice()
        {
            if (!ReadyForAction() || !fieldView.install.hands || !fieldView.remove.hands) return;
            if (ActiveWeaponId == WeaponId.Oryx)
            {
                var clip = bipodOut ? fieldView.remove : fieldView.install;
                BeginFieldAction(bipodOut ? FieldAction.Stow : FieldAction.Deploy,
                    clip, Mathf.Clamp(clip.hands.length * .66f, .78f, 1.48f));
                return;
            }
            if (ActiveWeaponId != WeaponId.M870 || !fieldView.suppressorJoint) return;
            var config = _activeSlot.Attachments;
            bool attach = !config.IsSuppressed;
            if (attach)
            {
                bareMuzzle = config.Muzzle;
                // Preview only. The new acoustic/ballistic configuration starts at lockup.
                config.Muzzle = MuzzleAttachment.Suppressor;
                weaponRig.ApplyAttachments(_activeSlot.Data,in config,_activeLoadout.ReticleColor);
            }
            var socket = fieldView.weaponRoot.transform.parent.Find("MuzzleSocket");
            var tube = socket ? socket.Find("TacOps_Attach_Muzzle") : null;
            if (!tube)
            {
                if (attach) RestoreAttachments();
                return;
            }
            var motion = attach ? fieldView.install : fieldView.remove;
            BeginFieldAction(attach ? FieldAction.Attach : FieldAction.Detach,
                motion, Mathf.Clamp(motion.hands.length * .66f,1.45f,2.85f),tube);
        }

        void RestoreAttachments()
        {
            if (weaponRig && _activeSlot != null && _activeSlot.Data && ActiveWeaponId == WeaponId.M870)
                weaponRig.ApplyAttachments(_activeSlot.Data,in _activeSlot.Attachments,_activeLoadout.ReticleColor);
        }

        void FinishFieldAction(bool interrupt = true)
        {
            if (!IsHandlingKit) return;
            if (fieldView) fieldView.EndAction();
            var action = fieldAction;
            fieldAction = FieldAction.None;
            pendingDoor = null;
            if (interrupt) ResolveAudioManager()?.StopKitAction();
            if (action == FieldAction.Attach || action == FieldAction.Detach)
            {
                // A cancelled installation restores the pre-action brake. When
                // interrupted after threading, keep the already seated device.
                if ((action == FieldAction.Attach && !latched) ||
                    (action == FieldAction.Detach && latched)) RestoreAttachments();
                PublishWeaponHud();
            }
        }

        void CommitAction()
        {
            latched = true;
            switch (fieldAction)
            {
                case FieldAction.Push:
                    if (pendingDoor && pendingDoor.IsAlive && playerMotor && playerMotor.IsCrouching)
                    {
                        var eye = GetEyeTransform();
                        if (pendingDoor.CanPush(eye.position, eye.forward))
                        {
                            if (LanRoom.Playing && !LanRoom.Current.Host)
                                LanRoom.Current.PushDoor(pendingDoor,eye.position,eye.forward);
                            else pendingDoor.PushOpen(eye.forward);
                        }
                    }
                    break;
                case FieldAction.Deploy:
                case FieldAction.Stow:
                    bipodOut = fieldAction == FieldAction.Deploy;
                    fieldView.SetLegs(bipodOut);
                    break;
                case FieldAction.Attach:
                case FieldAction.Detach:
                    _activeSlot.Attachments.Muzzle = fieldAction == FieldAction.Attach ?
                        MuzzleAttachment.Suppressor : bareMuzzle;
                    break;
            }
        }

        bool TickFieldAction(float dt)
        {
            TickBrace(dt);
            var kb = Keyboard.current;
            bool device = kb != null && kb.yKey.wasPressedThisFrame &&
                (ActiveWeaponId == WeaponId.Oryx || ActiveWeaponId == WeaponId.M870);
            if (!pendingPickup && !IsHandlingKit && !device) return false;
            bool interrupt = playerInput.FirePressedThisFrame || playerInput.FireHeld ||
                playerInput.MeleePressedThisFrame || playerInput.GrenadePressedThisFrame ||
                playerInput.ReloadPressedThisFrame || playerInput.DropWeaponPressedThisFrame ||
                playerInput.WeaponSlotPressedIndex > 0 || playerInput.QuickSwitchPressedThisFrame ||
                Mathf.Abs(playerInput.WeaponScrollDelta) > .05f ||
                (playerMotor && (playerMotor.IsVaulting || playerMotor.IsSliding ||
                    playerMotor.IsSprinting || playerMotor.IsTacticalSprinting));
            if (interrupt || (IsHandlingKit && actionStart != Time.frameCount &&
                (device || playerInput.AimPressedThisFrame || playerInput.KickPressedThisFrame)))
            {
                pendingPickup = false;
                FinishFieldAction();
                return false;
            }
            if (!IsHandlingKit && device) BeginDevice();
            if (pendingPickup)
            {
                pendingPickup = false;
                if (ReadyForAction() && !playerInput.AimHeld)
                {
                    if (!suppliesOnly && ActiveWeaponId == WeaponId.MP7 && fieldView.firstEquip.hands)
                        BeginFieldAction(FieldAction.Equip, fieldView.firstEquip, 1.28f);
                    else BeginFieldAction(FieldAction.Pickup, fieldView.pickup, .55f);
                }
            }
            if (!IsHandlingKit) return false;
            actionTime += dt;
            float phase = Mathf.Min(1f, actionTime / actionSeconds);
            fieldView.AdvanceAction(phase);
            float commit = fieldAction switch {
                FieldAction.Push => .43f, FieldAction.Attach => .64f,
                FieldAction.Detach => .56f, _ => .80f
            };
            if (!latched && phase >= commit) CommitAction();
            if (phase >= 1f) FinishFieldAction(false);
            return IsHandlingKit;
        }
    }
}

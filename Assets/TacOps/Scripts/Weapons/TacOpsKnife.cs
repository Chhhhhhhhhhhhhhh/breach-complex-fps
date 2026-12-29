using TacOps.Contracts;
using UnityEngine;

namespace TacOps.Weapons
{
    internal interface IKnifeView : System.IDisposable
    {
        bool Equipped { get; }
        bool CanStrike { get; }
        // View-space tangent at the authored contact frame. Zero means a stab.
        Vector2 ContactStroke { get; }
        void Show();
        void Hide();
        void Inspect();
        void Holster();
        void Attack(float duration, float cooldown);
        void Impact();
        void Tick(float dt, float speed, bool grounded, float impactTime, bool held);
    }

    internal static class MatchKnife
    {
        public static bool UseKarambit { get; private set; }
        public static void Lock(bool value) => UseKarambit=value;
    }

    public sealed partial class TacOpsWeaponController
    {
        IKnifeView _knife;
        GameObject _stowedForKnife;
        bool _knifeExit;
        public bool IsKnifeEquipped { get; private set; }
        public bool IsKarambitEquipped => IsKnifeEquipped && _knife is KarambitView;

        void KnifeSurfaceContact(Transform eye, RaycastHit hit, SurfaceType surface, bool leaveMark)
        {
            if (TacOpsServices.Vfx is not VFX.TacOpsVfxManager fx || _knife == null) return;
            var stroke = _knife.ContactStroke;
            bool thrust = stroke == Vector2.zero;
            if (thrust) stroke = new Vector2(.36f, -.94f);
            fx.SpawnKnifeImpact(hit, surface, eye.right * stroke.x + eye.up * stroke.y, thrust, leaveMark);
        }

        void ReleaseKnife()
        {
            LeaveKnife();
            _knife?.Dispose();
            _knife=null;
        }

        bool DrawKnife()
        {
            if(IsKnifeEquipped || !weaponRig || !weaponRig.WeaponPivot || !weaponRig.ActiveWeaponObject ||
               _isCookingGrenade || _isThrowingGrenade || _isMeleeActive || _isSwapping || IsHandlingKit) return false;
            if(_knife!=null && MatchKnife.UseKarambit!=(_knife is KarambitView))ReleaseKnife();
            if(_knife==null)
            {
                var parent=weaponRig.WeaponPivot.parent;
                var audio=ResolveAudioManager();
                _knife=MatchKnife.UseKarambit ? KarambitView.Create(parent,audio) : BalisongView.Create(parent,audio);
            }
            if(_knife == null)return false;
            CancelPendingAutoReload();
            if(_isReloading)InterruptReload();
            pendingPickup=false;
            weaponRig.CancelInspect(instant:true);
            ClearTacStanceState(immediateRigSync:true);
            ClearSniperScopeState(resetZoom:false);
            _isAiming=_wasAiming=_wasAimHeldInput=_rmbHoldConfirmedThisPress=false;
            _fireBufferTimer=_pendingPumpRackTimer=0;
            ResolveAudioManager()?.StopPlayerAction();
            ResolveAudioManager()?.StopKitAction();
            _stowedForKnife=weaponRig.ActiveWeaponObject;
            _stowedForKnife.SetActive(false);
            IsKnifeEquipped=true;
            // Keep the original karambit framing for the complete rig, including the firearm sleeves.
            if(cameraRig)cameraRig.ViewmodelLensScale=IsKarambitEquipped ? 1.87f : 1f;
            _knifeExit=false;
            playerInput.ClearAimLatch();
            _knife.Show();
            if(playerInput.InspectPressedThisFrame)_knife.Inspect();
            PublishWeaponHud();
            return true;
        }

        void LeaveKnife(bool draw=false)
        {
            if(!IsKnifeEquipped)return;
            IsKnifeEquipped=_knifeExit=false;
            if(cameraRig)cameraRig.ViewmodelLensScale=1f;
            _knife?.Hide();
            if(_stowedForKnife && weaponRig && weaponRig.ActiveWeaponObject==_stowedForKnife)
                _stowedForKnife.SetActive(true);
            _stowedForKnife=null;
            if(_isMeleeActive)
            {
                _isMeleeActive=false;
                weaponRig?.SetMeleeState(false,0);
            }
            if(draw && weaponRig)
            {
                _sprintOutTimer=Mathf.Max(_sprintOutTimer,.19f);
                weaponRig.StartEquip(.26f);
                ResolveAudioManager()?.PlayKitAction(ActiveWeaponId,"Draw",.26f);
                PublishWeaponHud();
            }
        }

        bool TickKnife(float dt)
        {
            // Slot 4 only selects the knife. Repeated presses must not cancel
            // the opening, restart a flourish or switch back to a firearm.
            if(!IsKnifeEquipped)return playerInput.WeaponSlot4PressedThisFrame && DrawKnife();
            playerInput.ClearAimLatch();
            if(_isMeleeActive) TickMelee(dt);
            else if(!_knifeExit)
            {
                var claw=_knife as KarambitView;
                bool thrust=claw!=null && playerInput.AimPressedThisFrame;
                bool slot=playerInput.WeaponSlotPressedIndex>0;
                bool swap=slot || Mathf.Abs(playerInput.WeaponScrollDelta)>.01f;
                if(swap || playerInput.InteractPressedThisFrame || IsHandlingKit ||
                    (playerInput.GrenadePressedThisFrame && _fragCount>0))
                {
                    LeaveKnife(draw:swap);
                    return false;
                }
                if(playerInput.QuickSwitchPressedThisFrame)
                {
                    _knifeExit=true;
                    _knife.Holster();
                }
                else if((thrust || playerInput.FireHeld || playerInput.FirePressedThisFrame || playerInput.MeleePressedThisFrame)
                    && _meleeCooldownTimer<=0f && _knife.CanStrike && (!playerMotor || !playerMotor.IsVaulting))
                {
                    float duration=Mathf.Max(.15f,meleeDuration);
                    if(thrust)claw.Thrust(duration,meleeCooldown);
                    else _knife.Attack(duration,meleeCooldown);
                    StartMeleeBash();
                    // TickMelee starts at zero. Advance the visual clock alongside
                    // that timer on the next update, including at low frame rates.
                    return true;
                }
                else if(playerInput.AimPressedThisFrame && _knife is BalisongView butterfly)butterfly.Flip();
                else if(playerInput.InspectPressedThisFrame)_knife.Inspect();
            }
            _knife.Tick(dt,playerMotor?playerMotor.PlanarSpeed:0f,!playerMotor||playerMotor.IsGrounded,meleeHitTimeNormalized,
                playerInput.FireHeld && (!playerMotor || !playerMotor.IsVaulting));
            if(!_knife.Equipped)LeaveKnife(draw:true);
            return true;
        }
    }
}

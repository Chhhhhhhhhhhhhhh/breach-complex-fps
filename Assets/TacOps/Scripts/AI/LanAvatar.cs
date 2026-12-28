using UnityEngine;
using TacOps.Contracts;

namespace TacOps.AI
{
    public sealed partial class TacOpsEnemyAnimator
    {
        internal bool RemotePlayer;
        internal bool BootsCrouched => _targetCrouch;
        internal void CapturePose(ref LanRoom.Frame f)
        {
            f.slide=_slide; f.tuck=_tuck; f.travel=_travelDirection; f.lift=_lift;
            f.lean=(sbyte)Mathf.RoundToInt(_evadeLean*127);
            f.dip=(byte)Mathf.RoundToInt(_evadeDip*255);
            f.flags=LanRoom.Flags(_targetCrouch,_isSprinting,_hasWeaponLaser,_isReloading);
            if(_isAiming)f.flags|=16;
            f.warning=_scopeWarning?-_telegraphProgress:_telegraphProgress;
            Vector3 d=_aimTargetWorldPos-transform.position-Vector3.up*1.45f;
            if(_isAiming && d.sqrMagnitude>.01f)f.pitch=Mathf.DeltaAngle(0,Quaternion.LookRotation(d).eulerAngles.x);
        }
    }

    public sealed partial class TacOpsEnemyAI
    {
        internal int LanId=-1;
        private float _remoteFlight;
        internal Vector3 RemoteMuzzle => enemyAnimator && enemyAnimator.MuzzleTransform ?
            enemyAnimator.MuzzleTransform.position : transform.position+Vector3.up*1.4f;
        internal void Capture(ref LanRoom.Frame f,byte id)
        {
            f.id=id; f.role=(byte)Role; f.weapon=(byte)EquippedWeaponId;
            f.pos=transform.position; f.yaw=transform.eulerAngles.y; f.hp=_currentHealth;
            if(enemyAnimator)enemyAnimator.CapturePose(ref f);
            if(IsRival)f.flags|=32;
        }
        internal void Present(in LanRoom.Frame f,bool snap,float invulnerable)
        {
            Vector3 start = transform.position;
            bool warp=snap || (transform.position-f.pos).sqrMagnitude>9;
            float t=warp ? 1 : 1-Mathf.Exp(-Time.unscaledDeltaTime*36);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position,f.pos,t),
                Quaternion.Slerp(transform.rotation,Quaternion.Euler(0,f.yaw,0),t));
            // A proxy carries the velocity seen on this client, never a network correction.
            if(warp){_previousRoot=transform.position;_strideVelocity=Vector3.zero;}
            else TrackMovement(Time.unscaledDeltaTime);
            _currentHealth=f.hp;_invulnRemaining=invulnerable;
            _assignedWeaponId=(WeaponId)f.weapon;
            _isReloading=(f.flags&8)!=0;_hasWeaponLaser=(f.flags&4)!=0;
            _isCurrentMoveSprint=(f.flags&2)!=0;
            _remoteSlide=f.slide>.5f;_remoteAir=f.tuck>.1f;_remoteCrouch=(f.flags&1)!=0;
            // Remote bodies have no enabled NavMeshAgent. Drive contacts from the
            // interpolated distance once per visual update, never per packet.
            if (warp || f.hp <= 0 || f.slide > .1f)
            {
                _remoteFlight = 0f;
                _groundStride.Stop();
            }
            else if (_remoteAir)
            {
                _remoteFlight += Time.unscaledDeltaTime;
                if (_remoteFlight >= .09f) _groundStride.Stop();
            }
            else
            {
                if (_remoteFlight >= .09f)
                    _groundStride.Land(this, false, _remoteCrouch ? .47f : .79f);
                else
                    _groundStride.Advance(this, transform.position - start, Time.unscaledDeltaTime, false,
                        _remoteCrouch, _isCurrentMoveSprint, LanId >= LanRoom.Humans && Role == EnemyRole.HeavyGunner);
                _remoteFlight = 0f;
            }
            if(!enemyAnimator)return;
            enemyAnimator.RemotePlayer=LanId<LanRoom.Humans;
            if(!enemyAnimator.RemotePlayer)enemyAnimator.ShowRivalWraps((f.flags&32)!=0);
            enemyAnimator.SetSprinting(_isCurrentMoveSprint);
            enemyAnimator.SetCrouch((f.flags&1)!=0);
            enemyAnimator.SetReloading(_isReloading);
            enemyAnimator.SetWeaponLaserEquipped(_hasWeaponLaser);
            enemyAnimator.SetDuelPose(f.travel,f.slide,f.lift,f.tuck);
            _lean=Mathf.Lerp(_lean,f.lean/127f,t);
            _dip=Mathf.Lerp(_dip,f.dip/255f,t);
            AdjustDuelCapsule(f.slide,f.lift,0f);
            enemyAnimator.SetEvasion(_lean,_dip);
            Vector3 aim=transform.position+Vector3.up*1.45f+Quaternion.Euler(f.pitch,f.yaw,0)*Vector3.forward*25;
            enemyAnimator.SetAiming(((f.flags&16)!=0 || enemyAnimator.RemotePlayer) && !_isCurrentMoveSprint && !_isReloading,aim);
            enemyAnimator.SetTelegraph(Mathf.Abs(f.warning),aim,TacOpsPalette.AccentAmber,f.warning<0);
        }
        internal void RemoteFire()
        {
            _lastShotTime=Time.time;
            enemyAnimator?.TriggerFireRecoil();
        }
        internal void RemoteHit(bool head,Vector3 direction)
        {
            enemyAnimator?.TriggerHitReaction(head?HitZone.Head:HitZone.Torso,direction,Vector3.zero,false,
                stride:Vector3.ClampMagnitude(_strideVelocity,7.5f));
        }
        internal void RemoteDown(Vector3 direction,Vector3 point,WeaponId weapon,bool head)
        {
            _state=EnemyState.Dead;_currentHealth=0;
            if(_coordinator)_coordinator.UnregisterUnit(this);
            TacOpsServices.UnregisterRadarTrackable(this);
            if(enemyRagdoll)enemyRagdoll.ActivateRagdoll(point,direction,9f,null,Vector3.ClampMagnitude(_strideVelocity,8f),
                weapon==WeaponId.FragM67,point-direction,6.5f,head?HitZone.Head:HitZone.Torso,weapon,true);
            Destroy(gameObject,3.5f);
        }
    }
}

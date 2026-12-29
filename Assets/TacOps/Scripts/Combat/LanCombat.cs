using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;
using TacOps.AI;
using TacOps.Weapons;
using TacOps.Destruction;

namespace TacOps
{
    internal sealed partial class LanRoom
    {
        readonly Dictionary<int,TacOpsFragGrenade> grenades=new Dictionary<int,TacOpsFragGrenade>();
        int nextGrenade;
        // Bit 0 is kick. Bit 1 means the muzzle differs from the model default.
        // A zero from an earlier build or a bot therefore keeps its factory sound.
        internal static byte MuzzleFlag(WeaponId gun,bool suppressed) =>
            (byte)(suppressed == WeaponAttachmentConfig.DefaultFor(gun).IsSuppressed ? 0 : 2);
        internal static bool MuzzleQuiet(WeaponId gun,byte flags) =>
            WeaponAttachmentConfig.DefaultFor(gun).IsSuppressed ^ ((flags & 2) != 0);

        internal void Shoot(Vector3 pos,Vector3 dir,WeaponId gun,int pellet,bool kick=false,bool suppressed=false)
        {
            var p=new Packet{kind=Kind.Attack,a=(int)gun,flags=kick ? (byte)1 : MuzzleFlag(gun,suppressed),
                b=pellet,c=units[Local].frame.life,point=pos,dir=dir};
            if(Host)ResolveAttack(Local,p);else Send(0,p);
        }
        bool CanAct(int id,Packet p)
        {
            var u=units[id];
            return Here(id) && u.frame.hp>0 && p.c==u.frame.life && (id==0 || u.proxy) &&
                Finite(p.point) && Finite(p.dir) && (p.point-u.frame.pos).sqrMagnitude<9;
        }
        void ResolveAttack(int id,Packet p)
        {
            if(!CanAct(id,p) || p.a<1 || p.a>(int)WeaponId.Oryx || p.a==(int)WeaponId.FragM67 ||
                p.dir.sqrMagnitude<.8f || p.dir.sqrMagnitude>1.2f)return;
            var u=units[id];
            var gun=(WeaponId)p.a;
            var data=gun==WeaponId.Melee?null:weapon.GetWeaponDataAsset(gun);
            if(gun!=WeaponId.Melee && (!data || data.WeaponId!=gun))return;
            if(p.b==0)
            {
                if(Elapsed+.023f<u.nextShot)return;
                float interval=data?data.SecondsBetweenShots:.45f;
                u.nextShot=Mathf.Max(Elapsed-.025f,u.nextShot)+interval*.96f;
                u.pellet=1;
            }
            else if(!data || p.b!=u.pellet || p.b>=data.PelletsPerShot || Elapsed>u.nextShot)return;
            else u.pellet++;
            Vector3 d=p.dir.normalized;
            if(data)
            {
                int sounds=0;
                weapon.ExecuteBallisticRay(p.point,u.proxy?u.proxy.RemoteMuzzle:p.point,d,data,ref sounds,u.proxy,p.b,
                    MuzzleQuiet(gun,p.flags));
                return;
            }
            Physics.SyncTransforms();
            RaycastHit nearest=default;
            float range=2.25f;
            foreach(var h in Physics.SphereCastAll(p.point,.12f,d,range,
                TacOpsLayers.PlayerBulletHitMask | TacOpsLayers.PlayerMask,QueryTriggerInteraction.Ignore))
            {
                if(h.distance>=range || (id==0 ? h.collider.GetComponentInParent<Player.TacOpsPlayerMotor>() :
                    h.collider.GetComponentInParent<TacOpsEnemyAI>()==u.proxy))continue;
                nearest=h;range=h.distance;
            }
            if(!nearest.collider)return;
            if(p.flags==1)
            {
                var kick=nearest.collider.GetComponentInParent<ITacOpsKickable>();
                if(kick!=null){kick.OnKicked(p.point,d,18f,id==0?motor.gameObject:u.proxy.gameObject);return;}
            }
            var target=nearest.collider.GetComponentInParent<IDamageable>();
            if(target==null)return;
            var result=target.ApplyDamage(new DamageInfo{Amount=70,HitZone=HitZone.Torso,WeaponId=gun,IsMelee=true,
                Direction=d,Point=nearest.point,Normal=nearest.normal,Impulse=12,SourcePosition=p.point,
                IsPlayerSource=id==0,Attacker=id==0?motor.gameObject:u.proxy.gameObject});
            if(result.Accepted)Confirm(id,result,nearest.normal,false,false,false);
        }

        internal void Confirm(int id,HitResult hit,Vector3 normal,bool armor,bool broke,bool helmet)
        {
            if(!Here(id))return;
            if(id==0){weapon.LanConfirm(hit,normal,armor,broke,helmet);return;}
            Send(owners[id],new Packet{kind=Kind.Confirm,point=hit.HitPoint,dir=normal,value=hit.DamageDealt,
                a=(int)hit.HitZone,b=(int)hit.SurfaceType,flags=(byte)((hit.IsHeadshot?1:0)|(hit.Killed?2:0)|
                (armor?4:0)|(broke?8:0)|(helmet?16:0))});
        }

        internal void GunShot(int id,WeaponId gun,Vector3 origin,Vector3 end,int surface=0,Vector3 normal=default,
            bool? suppressed=null)
        {
            var p=new Packet{kind=Kind.Shot,actor=(byte)id,a=(int)gun,b=surface,normal=normal,point=end,dir=origin,
                flags=suppressed.HasValue ? MuzzleFlag(gun,suppressed.Value) : (byte)0};
            Broadcast(p);
            if(id!=0 && id<Humans)CombatEvent(p);
        }

        internal void BotShot(TacOpsEnemyAI bot,Vector3 start,Vector3 end)
        {
            if(Host && bot.LanId<0 && BotId(bot)<Limit)GunShot(BotId(bot),bot.EquippedWeaponId,start,end);
        }

        internal int Launch(GameObject source,Vector3 pos,Vector3 velocity,float fuse)
        {
            var p=new Packet{kind=Kind.Frag,point=pos,dir=velocity,value=fuse,c=units[Local].frame.life};
            if(Host){p.a=++nextGrenade;p.actor=(byte)Attacker(source);Broadcast(p);}
            else Send(0,p);
            return p.a;
        }

        void ThrowFrag(int id,Packet p)
        {
            if(!CanAct(id,p) || !(p.value>=0 && p.value<=6) || p.dir.sqrMagnitude>1600)return;
            var u=units[id];
            if(u.grenades<=0 || Elapsed<u.nextFrag)return;
            u.nextFrag=Elapsed+.45f;u.grenades--;
            var frag=TacOpsFragGrenade.CreateFallbackGrenade(p.point,Quaternion.identity);
            frag.Initialize(u.proxy.gameObject,false,p.value,p.dir,Vector3.right*3);
        }
        internal void Blast(int id,Vector3 pos)=>Broadcast(new Packet{kind=Kind.Blast,a=id,point=pos});
        internal void Wall(Vector3 center,Vector3 d,float force)=>
            Broadcast(new Packet{kind=Kind.Wall,point=center,dir=d,value=force});

        void CombatEvent(Packet p)
        {
            switch(p.kind)
            {
                case Kind.Shot:
                    var gun=(WeaponId)p.a;
                    if(p.actor!=Local)
                    {
                        var proxy=units[p.actor].proxy;
                        if(proxy)proxy.RemoteFire();
                        Vector3 direction=p.point-p.dir;
                        bool quiet=MuzzleQuiet(gun,p.flags);
                        if(direction.sqrMagnitude>.001f)
                        {
                            var rotation=Quaternion.LookRotation(direction);
                            if(TacOpsServices.Vfx is VFX.TacOpsVfxManager fx)
                                fx.SpawnMuzzleFlash(p.dir,rotation,gun,false,null,quiet);
                            else TacOpsServices.Vfx?.SpawnMuzzleFlash(p.dir,rotation,gun,false);
                        }
                        if(TacOpsServices.Audio is Audio.TacOpsAudioManager mixer)
                            mixer.PlayWeaponFireByCode(TacOpsWeaponPresets.GetWeaponCode(gun),p.dir,false,1f,gun,quiet);
                        else if(quiet) TacOpsServices.Audio?.PlayWeaponShotSuppressed(gun,p.dir,false);
                        else TacOpsServices.Audio?.PlayWeaponShot(gun,p.dir,false);
                        TacOpsEvents.RaiseHostileShotFired(p.dir);
                    }
                    TacOpsServices.Vfx?.SpawnTracer(p.dir,p.point,p.actor==Local);
                    if(!Host && p.b>0)
                    {
                        var material=(SurfaceType)(p.b-1);
                        if(p.actor==Local && TacOpsServices.Vfx is VFX.TacOpsVfxManager effects)
                            effects.SpawnImpact(p.point,p.normal,material,true,true,p.point-p.dir);
                        else TacOpsServices.Vfx?.SpawnImpact(p.point,p.normal,material);
                        if(TacOpsServices.Audio is Audio.TacOpsAudioManager audio)
                        {
                            if(p.actor==Local) audio.PlayRoundImpact(material,p.point);
                            else audio.PlaySurfaceImpact(material,p.point,.9f);
                        }
                    }
                    break;
                case Kind.Confirm:
                    var hit=new HitResult{Accepted=true,HitPoint=p.point,IsHeadshot=(p.flags&1)!=0,Killed=(p.flags&2)!=0,
                        DamageDealt=p.value,HitZone=(HitZone)p.a,SurfaceType=(SurfaceType)p.b,
                        ScoreAwarded=(p.flags&2)!=0?250:0};
                    weapon.LanConfirm(hit,p.dir,(p.flags&4)!=0,(p.flags&8)!=0,(p.flags&16)!=0);
                    break;
                case Kind.Frag:
                    var frag=TacOpsFragGrenade.CreateFallbackGrenade(p.point,Quaternion.identity);
                    grenades[p.a]=frag;
                    frag.Initialize(null,false,p.value+1,p.dir,Vector3.right*3);
                    break;
                case Kind.Blast:
                    if( grenades.TryGetValue(p.a,out var grenade) && grenade )
                    {
                        grenade.transform.position=p.point;
                        grenade.Detonate();
                    }
                    grenades.Remove(p.a);
                    break;
                case Kind.Prop: BreakProp(p);break;
                case Kind.Wall:
                    foreach(var col in Physics.OverlapSphere(p.point,.045f,TacOpsLayers.DestructibleMask))
                        if(col.TryGetComponent<TacOpsDestructibleCell>(out var cell) && (cell.WorldCenter-p.point).sqrMagnitude<.003f)
                            cell.Shatter(p.dir,p.point,p.value);
                    break;
            }
        }
    }
}

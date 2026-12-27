using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using TacOps.AI;
using TacOps.Contracts;
using TacOps.Core;
using Match = TacOps.Contracts.TacOpsMatchSettings;

namespace TacOps
{
    internal sealed partial class LanRoom
    {
        // Fixed size. One host snapshot fits in a single transport datagram even with 12 bots.
        internal struct Frame : INetworkSerializeByMemcpy
        {
            public Vector3 pos, travel;
            public float yaw, pitch, slide, lift, tuck, hp, warning;
            public int life;
            public byte id, weapon, role, flags;
            public sbyte lean;
            public byte dip;
        }

        sealed class Unit
        {
            public Frame frame;
            public TacOpsEnemyAI proxy, source;
            public EncoreDistrict.Trail trail;
            public int kills, deaths, pellet, grenades;
            public float hurtAt, returnAt, shield, nextShot, received, nextFrag;
        }

        readonly Unit[] units=new Unit[Limit];
        readonly List<Vector3> spawns=new List<Vector3>();
        static bool Finite(Vector3 v)=>v.sqrMagnitude<100000000f;
        internal static int BotId(TacOpsEnemyAI bot)=>Humans+bot.BotSlotId-1;
        internal static byte Flags(bool crouched,bool sprint,bool laser,bool reload) =>
            (byte)((crouched?1:0)|(sprint?2:0)|(laser?4:0)|(reload?8:0));

        void Spawn(int id)
        {
            director.CopySpawnCandidatePositions(spawns);
            Vector3 center=Vector3.zero;
            foreach(var point in spawns)center+=point;
            if(spawns.Count>0)center/=spawns.Count;
            float best=float.NegativeInfinity;
            Vector3 pos=motor.transform.position+Vector3.right*id*2;
            foreach(var point in spawns)
            {
                float enemy=2500,ally=2500;
                for(int k=0;k<Limit;k++)
                {
                    if(k==id || units[k].frame.hp<=0)continue;
                    float d=(point-units[k].frame.pos).sqrMagnitude;
                    if(Mode==LanMode.Coop && k<Humans)ally=Mathf.Min(ally,d);
                    else enemy=Mathf.Min(enemy,d);
                }
                float score=Mathf.Min(enemy,900f)-Mathf.Abs(ally-25f)*.42f+(ally<5?-3000:0)+Random.value*6;
                if(score>best){best=score;pos=point;}
            }
            Vector3 facing=center-pos;
            var p=new Packet{kind=Kind.Spawn,actor=(byte)id,point=pos,value=Mathf.Atan2(facing.x,facing.z)*Mathf.Rad2Deg,
                a=units[id].frame.life+1,extra=Match.PlayerSpawnInvulnSeconds};
            ApplySpawn(p);
            Broadcast(p);
        }

        void ApplySpawn(Packet p)
        {
            Unit u=units[p.actor];
            if(p.a<=u.frame.life)return;
            u.frame=new Frame{id=p.actor,pos=p.point,yaw=p.value,hp=100,life=p.a,weapon=(byte)WeaponId.M4A1};
            u.shield=Elapsed+p.extra;
            u.grenades=3;
            u.received=Time.unscaledTime;
            u.returnAt=0;
            u.trail?.Reset();
            if(Phase!=LanPhase.Live)return;
            if(p.actor==Local)loop.LanRespawn();
            else Show(p.actor,true);
        }

        // A return can exceed the normal movement allowance. Send it reliably
        // and advance the snapshot generation so pre-return input cannot undo it.
        void RecoverGuests()
        {
            for(int i=1;i<Humans;i++)
            {
                var u=units[i];
                if(!Here(i) || u.frame.hp<=0)continue;
                u.trail??=new EncoreDistrict.Trail();
                if(!district.TryReturn(u.trail,u.frame.pos,u.frame.tuck==0,out var point,out var facing))continue;
                var p=new Packet{kind=Kind.Recover,actor=(byte)i,a=u.frame.life+1,point=point,value=facing.eulerAngles.y};
                ApplyRecovery(p);
                Broadcast(p);
            }
        }
        void ApplyRecovery(Packet p)
        {
            var u=units[p.actor];
            if(u.frame.hp<=0 || p.a!=u.frame.life+1 || !Finite(p.point))return;
            u.frame.life=p.a;
            u.frame.pos=p.point;
            u.frame.yaw=p.value;
            u.frame.slide=u.frame.tuck=0;
            u.received=Time.unscaledTime;
            if(p.actor==Local)motor.ReturnToPlay(p.point,Quaternion.Euler(0,p.value,0));
            else Show(p.actor,true);
        }

        void RemoveUnit(int id)
        {
            var u=units[id];
            if(u==null)return;
            if(u.proxy){u.proxy.gameObject.SetActive(false);Destroy(u.proxy.gameObject);}
            u.proxy=null;u.frame.hp=0;
        }

        void Show(int id,bool snap)
        {
            Unit u=units[id];
            ref Frame f=ref u.frame;
            if(id==Local || f.hp<=0)return;
            if(!u.proxy)
            {
                if(!director.TryResolveEnemyAssets((EnemyRole)f.role,out var prefab,out var arch))return;
                var go=Instantiate(prefab,f.pos,Quaternion.Euler(0,f.yaw,0));
                var a=go.GetComponent<TacOpsEnemyAI>();
                if(!a){Destroy(go);return;}
                a.LanId=id;
                a.Initialize(arch,TacOpsSquadCoordinator.Instance,motor.transform,null,
                    id<Humans?20+id:id-Humans+1,0,(WeaponId)f.weapon,0,0,100);
                u.proxy=a;snap=true;
            }
            u.proxy.Present(f,snap,Mathf.Max(0,u.shield-Elapsed));
        }

        internal bool Ally(int id,out Vector3 anchor)
        {
            var u=units[id];
            anchor=u.proxy?u.proxy.transform.position+Vector3.up*(u.frame.slide>.1f?1.20f:(u.frame.flags&1)!=0?1.68f:2.05f):Vector3.zero;
            return Here(id) && id!=Local && u.frame.hp>0 && u.proxy;
        }

        void UpdateActors()
        {
            ref Frame me=ref units[Local].frame;
            if(me.hp>0 && motor.IsAlive)
            {
                me.pos=motor.transform.position;
                me.yaw=motor.transform.eulerAngles.y;
                var cam=Camera.main;
                me.pitch=cam?Mathf.DeltaAngle(0,cam.transform.eulerAngles.x):0;
                me.travel=motor.IsSliding?Vector3.ProjectOnPlane(motor.Velocity,Vector3.up).normalized:Vector3.zero;
                me.slide=motor.IsSliding?1:0;
                me.tuck=motor.IsGrounded?0:.45f;
                me.weapon=(byte)weapon.ActiveWeaponId;
                me.flags=Flags(motor.IsCrouching,motor.IsSprinting||motor.IsTacticalSprinting,weapon.IsLaserEnabled,weapon.IsReloading);
                me.lean=(sbyte)Mathf.RoundToInt(Mathf.Clamp(motor.LeanNormalized,-1f,1f)*127);
                me.warning=0;
            }
            if(Host)
            {
                if(district && district.origin)RecoverGuests();
                foreach(var bot in director.AliveEnemies)
                {
                    if(!bot || !bot.IsAlive || bot.LanId>=0)continue;
                    int id=BotId(bot);
                    if(id<Humans || id>=Limit)continue;
                    var unit=units[id];
                    if(unit.source!=bot){unit.source=bot;unit.frame.life++;}
                    bot.Capture(ref unit.frame,(byte)id);
                }
            }
            for(int i=0;i<(Host?Humans:Humans+Bots);i++)
                if(i!=Local && (i>=Humans || Here(i)))Show(i,false);
        }

        void SendFrames()
        {
            using var w=new FastBufferWriter(1152,Allocator.Temp);
            w.WriteValueSafe((byte)(Host?Kind.Frame:Kind.Input));
            var bus=net.CustomMessagingManager;
            if(!Host)
            {
                w.WriteValueSafe(units[Local].frame);
                bus.SendUnnamedMessage(0,w,NetworkDelivery.UnreliableSequenced);
                return;
            }
            w.WriteValueSafe(Elapsed);
            for(int i=0;i<Humans+Bots;i++)
                if((i>=Humans || Here(i)) && units[i].frame.hp>0)w.WriteValueSafe(units[i].frame);
            for(int i=1;i<Humans;i++)if(Here(i))bus.SendUnnamedMessage(owners[i],w,NetworkDelivery.UnreliableSequenced);
        }

        void ReadFrames(int from,FastBufferReader r)
        {
            if(!Host)r.ReadValueSafe(out Elapsed);
            for(int n=0;n<(Host?1:Limit) && r.Position<r.Length;n++)
            {
                r.ReadValueSafe(out Frame f);
                int i=Host?from:f.id;
                if(i>=Humans+Bots || (i<Humans && !Here(i)) || !Finite(f.pos) || !Finite(f.travel) ||
                    !(Mathf.Abs(f.yaw)<=720 && Mathf.Abs(f.pitch)<=180) || f.role>3 || f.weapon>(byte)WeaponId.Oryx)continue;
                Unit u=units[i];
                if(i<Humans && (f.life!=u.frame.life || u.frame.hp<=0))continue;
                if(Host)
                {
                    float allowance=1.25f+20*Mathf.Min(1,Time.unscaledTime-u.received);
                    if((f.pos-u.frame.pos).sqrMagnitude>allowance*allowance)continue;
                    u.received=Time.unscaledTime;
                    f.id=(byte)i;f.hp=u.frame.hp;f.role=0;f.warning=0;f.flags&=15;
                    if(f.lean==sbyte.MinValue)f.lean=-127;
                    f.dip=0;
                    f.slide=f.slide>.5f?1:0;f.lift=0;f.tuck=f.tuck>0?.45f:0;
                    f.travel=Vector3.ClampMagnitude(f.travel,1);
                }
                else
                {
                    if(f.life<u.frame.life || (i>=Humans && f.life==u.frame.life && u.frame.hp<=0))continue;
                    if(i==Local)
                    {
                        // Health decreases only via reliable damage. Snapshots can top up regenerated HP.
                        if(f.hp>u.frame.hp && Elapsed-u.hurtAt>4)motor.LanHealth(u.frame.hp=f.hp);
                        continue;
                    }
                    if(f.life!=u.frame.life)RemoveUnit(i);
                }
                u.frame=f;
            }
        }
    }
}

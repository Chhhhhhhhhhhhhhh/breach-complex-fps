using UnityEngine;
using System.Collections.Generic;
using TacOps.Contracts;
using TacOps.AI;
using Match = TacOps.Contracts.TacOpsMatchSettings;

namespace TacOps
{
    internal sealed partial class LanRoom
    {
        internal bool Applying {get; private set;}
        internal int PlayersScore {get; private set;}
        internal int BotsScore {get; private set;}
        int leader, serial;

        internal void AppendStandings(List<FfaStandingEntry> output)
        {
            for(int i=0;i<Humans+Bots;i++)
            {
                if(i<Humans && !Here(i))continue;
                var u=units[i];
                output.Add(new FfaStandingEntry {
                    SlotId=Slot(i), Callsign=Label(i), IsPlayer=i==Local, IsAlive=u.frame.hp>0,
                    Role=(EnemyRole)u.frame.role, CurrentWeaponId=(WeaponId)u.frame.weapon,
                    Kills=u.kills, Deaths=u.deaths, Score=250*u.kills });
            }
        }
        int Slot(int id)=>id==Local?0:id<Humans?20+id:id-Humans+1;

        void TickRound()
        {
            Elapsed+=Time.deltaTime;
            bool won=Goal>0 && (Teams?Mathf.Max(PlayersScore,BotsScore):leader)>=Goal;
            if(won || (Seconds>0 && Elapsed>=Seconds))
            {
                Publish(new Packet{kind=Kind.End, value=Elapsed, a=(int)(won?FfaMatchEndReason.KillTargetReached:FfaMatchEndReason.TimeLimitExpired)});
                return;
            }
            for(int i=0;i<Humans;i++)
            {
                if(!Here(i))continue;
                var u=units[i];
                if(u.frame.hp<=0)
                {
                    if(u.returnAt>0 && Elapsed>=u.returnAt)Spawn(i);
                    continue;
                }
                if(u.frame.hp<100 && Elapsed-u.hurtAt>4.5f)
                {
                    u.frame.hp=Mathf.Min(100,u.frame.hp+Time.deltaTime*18);
                    if(i==Local)motor.LanHealth(u.frame.hp);
                }
            }
        }

        int Attacker(GameObject source)
        {
            if(source && source.TryGetComponent<TacOpsEnemyAI>(out var ai))
                return ai.LanId>=0?ai.LanId:BotId(ai);
            return 0;
        }

        internal HitResult Hurt(int victim,in DamageInfo info)
        {
            if(!Host || !Here(victim) || !(info.Amount>0))return default;
            var u=units[victim];
            int killer=Attacker(info.Attacker);
            if(killer>=Limit || (Teams && killer<Humans && killer!=victim))return default;
            if(u.frame.hp<=0 || Elapsed<u.shield)return default;
            float amount=Mathf.Min(u.frame.hp,info.Amount);
            bool head=info.HitZone==HitZone.Head || info.HitZone==HitZone.ArmorVisor;
            bool dead=amount>=u.frame.hp;
            Publish(new Packet{kind=Kind.Hurt,actor=(byte)victim,other=(byte)killer,
                a=(int)info.WeaponId,flags=(byte)(head?1:0),point=info.SourcePosition,dir=info.Direction,
                value=amount,extra=u.frame.hp-amount});
            if(dead)Eliminate(victim,killer,info);
            return new HitResult{Accepted=true, Killed=dead, IsHeadshot=head,DamageDealt=amount,
                HitPoint=info.Point,HitZone=info.HitZone,SurfaceType=SurfaceType.Flesh,TargetName=Label(victim),
                ScoreAwarded=dead?250:0};
        }

        internal void BotKilled(TacOpsEnemyAI bot,in DamageInfo info)
        {
            int id=BotId(bot);
            if(Host && id>=Humans && id<Limit)Eliminate(id,Attacker(info.Attacker),info);
        }
        void Eliminate(int victim,int killer,in DamageInfo info)
        {
            if(killer<0 || killer>=Limit)killer=victim;
            if (victim < Humans && killer >= Humans && director)
                director.SettleRival(killer - Humans + 1, victim);
            bool head=info.HitZone==HitZone.Head || info.HitZone==HitZone.ArmorVisor;
            Publish(new Packet{kind=Kind.Elimination,actor=(byte)victim,other=(byte)killer,a=(int)info.WeaponId,
                b=units[victim].frame.life,flags=(byte)(head?1:0),point=info.Point,dir=info.Direction});
        }
        void Publish(Packet p)
        {
            Broadcast(p);ApplyEvent(p);
        }
        void ApplyEvent(Packet p)
        {
            Unit u=units[p.actor];
            bool head=(p.flags&1)!=0;
            WeaponId gun=(WeaponId)p.a;
            switch(p.kind)
            {
                case Kind.Hurt:
                    u.frame.hp=p.extra;u.hurtAt=Elapsed;
                    if(p.actor==Local)
                    {
                        Applying=true;
                        try
                        {
                            motor.LanHealth(p.value+p.extra);
                            motor.ApplyDamage(new DamageInfo{Amount=p.value,WeaponId=gun,Direction=p.dir,
                                SourcePosition=p.point,AttackerSlotId=Slot(p.other),AttackerCallsign=Label(p.other),
                                HitZone=head?HitZone.Head:HitZone.Torso,IsExplosive=gun==WeaponId.FragM67});
                        }
                        finally{Applying=false;}
                    }
                    else if(u.proxy)u.proxy.RemoteHit(head,p.dir);
                    break;
                case Kind.Elimination:
                    u.deaths++;
                    if(u.frame.life<=p.b)
                    {
                        u.frame.hp=0;u.frame.life=p.b;u.returnAt=Elapsed+Match.RespawnSeconds;
                        if(u.proxy){u.proxy.RemoteDown(p.dir,p.point,gun,head);u.proxy=null;}
                    }
                    if(p.actor!=p.other)
                    {
                        leader=Mathf.Max(leader,++units[p.other].kills);
                        if(p.other<Humans)PlayersScore++;else BotsScore++;
                    }
                    bool mine=p.other==Local && p.actor!=Local;
                    var entry=new KillFeedEntry {Id=++serial,KillerName=Label(p.other),VictimName=Label(p.actor),
                        KillerSlotId=Slot(p.other),VictimSlotId=Slot(p.actor),WeaponId=gun,WeaponName=Weapons.TacOpsWeaponPresets.GetCleanDisplayName(gun),
                        IsMelee=gun==WeaponId.Melee, IsHeadshot=head,IsExplosive=gun==WeaponId.FragM67,
                        ScoreAwarded=mine?250:0,Timestamp=Time.time};
                    TacOpsEvents.RaiseEnemyKilled(in entry);
                    loop.LanScore(units[Local].kills,units[Local].deaths,head && mine);
                    if(mine && !Host && gun==WeaponId.FragM67)
                        weapon.LanConfirm(new HitResult{Accepted=true,Killed=true,ScoreAwarded=250,HitPoint=p.point,
                            TargetName=Label(p.actor),SurfaceType=SurfaceType.Flesh},-p.dir,false,false,false);
                    break;
                case Kind.End:
                    Elapsed=p.value;Phase=LanPhase.Results;menu=false;
                    loop.LanFinish((FfaMatchEndReason)p.a);
                    break;
                default: CombatEvent(p);break;
            }
        }
    }
}

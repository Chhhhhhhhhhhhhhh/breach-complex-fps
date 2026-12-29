using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using TacOps.Audio;
using TacOps.Contracts;
using Object=UnityEngine.Object;

namespace TacOps.Weapons
{
    // The firearm arms and the knife's independent ring pivot use one clock.
    internal sealed class KarambitView : IKnifeView
    {
        const string Root = "TacticalFPS/Karambit/";
        const float Fps = 60f;
        static readonly int[] Chain = { 0, 1, 2, 1, 3, 1 };
        // The blade crosses the centre well before the final held poses in each clip.
        static readonly float[] Contact = { 14.5f, 8f, 9f, 8.7f };
        static readonly string[] Swings = { "swing_0", "swing_1", "swing_2", "swing_3" };

        enum Mode { Idle, Drawing, Turning, Swing, Thrust, Stowing }
        sealed class Clip
        {
            internal Pose[] samples;
            internal int frames;
            internal float End => frames - 1;
        }

        readonly Dictionary<string,Clip> clips = new();
        readonly Transform[] joints;
        readonly Pose[] now, from;
        readonly GameObject root;
        readonly Transform sleeveAnchor;
        readonly TacOpsAudioManager audio;
        readonly AudioClip cloth;
        readonly AudioClip flick;
        Mode mode;
        Clip current;
        float age, fade, clock, pace, sprint, sprintWeight, runFrame, walkWeight, contactAt, lastCut;
        int next, swing;
        bool landed, inspectOnReady;
        Quaternion lastLook;
        Vector3 sway, velocity;

        public bool Equipped => root && root.activeSelf;
        public bool CanStrike => mode!=Mode.Stowing && (mode!=Mode.Drawing || age>=.21f);
        public float ContactFraction => mode==Mode.Thrust ? .8f : .50f;
        public Vector2 ContactStroke => mode == Mode.Thrust ? Vector2.zero : swing switch
        {
            0 => new Vector2(-1f, .29f),
            1 => new Vector2(1f, .41f),
            2 => new Vector2(-1f, -.13f),
            _ => new Vector2(-1f, .09f)
        };

        public static KarambitView Create(Transform parent,TacOpsAudioManager audio)
        {
            var prefab=Resources.Load<GameObject>(Root+"Rig");
            var bank=Resources.Load<TextAsset>(Root+"Moves");
            return parent && prefab && bank ? new KarambitView(parent,audio,prefab,bank) : null;
        }

        KarambitView(Transform parent,TacOpsAudioManager mixer,GameObject prefab,TextAsset data)
        {
            audio=mixer;
            cloth=Resources.Load<AudioClip>("TacticalFPS/Balisong/Twist04");
            flick=Resources.Load<AudioClip>("TacticalFPS/Balisong/Twist07");
            root=Object.Instantiate(prefab,parent,false);
            root.name="Karambit_Hands";
            sleeveAnchor=root.transform.Find("SleeveAnchor");
            TacOpsLayers.SetLayerRecursively(root,TacOpsLayers.Viewmodel);
            root.SetActive(false);
            var bytes=data.bytes;
            using var reader=new BinaryReader(new MemoryStream(bytes,false));
            if(reader.ReadInt32()!=1)throw new InvalidDataException("Unsupported karambit motion format");
            int count=reader.ReadInt32(), total=reader.ReadInt32();
            joints=new Transform[count];
            now=new Pose[count];from=new Pose[count];
            for(int i=0;i<count;i++){
                var path=reader.ReadString();
                joints[i]=root.transform.Find(path);
                if(!joints[i])throw new InvalidDataException("Karambit joint "+path);
            }
            for(int i=0;i<total;i++){
                string name=reader.ReadString();
                var m=new Clip{frames=reader.ReadInt32()};
                m.samples=new Pose[count*m.frames];
                var dest=MemoryMarshal.AsBytes(m.samples.AsSpan());
                bytes.AsSpan((int)reader.BaseStream.Position,dest.Length).CopyTo(dest);
                reader.BaseStream.Position+=dest.Length;
                clips.Add(name,m);
            }
        }

        public void Dispose(){if(root)Object.Destroy(root);}
        public void Hide(){if(root)root.SetActive(false);}
        public void Show()
        {
            root.SetActive(true);
            pace=clock=walkWeight=sprint=sprintWeight=runFrame=0f;
            lastLook=root.transform.parent.rotation;
            sway=velocity=Vector3.zero;
            next=0;
            inspectOnReady=false;
            Begin(Mode.Drawing,"draw",0f);
            ReadPose(current,0f,1f);
            Present(0f);
        }

        void Begin(Mode state,string name,float transition)
        {
            Array.Copy(now,from,now.Length);
            current=clips[name];mode=state;age=0f;fade=transition;
        }

        public void Inspect()
        {
            if(mode==Mode.Drawing)inspectOnReady=true;
            else if(mode==Mode.Idle)Begin(Mode.Turning,"inspect",.11f);
        }
        public void Holster()=>Begin(Mode.Stowing,"holster",.10f);
        public void Impact(){if(mode==Mode.Thrust)landed=true;}

        public void Attack(float duration,float cooldown)
        {
            // Carry the sequence through short gaps between manual clicks.
            if(clock-lastCut>cooldown+.48f || mode==Mode.Thrust || mode==Mode.Turning)next=0;
            lastCut=clock;
            swing=Chain[next];next=(next+1)%Chain.Length;
            Begin(Mode.Swing,Swings[swing],swing==0?.085f:.115f);
            contactAt=duration*ContactFraction;
        }

        public void Thrust(float duration,float cooldown)
        {
            landed=false;
            Begin(Mode.Thrust,"strike_prepare",.085f);
            contactAt=duration*ContactFraction;
        }

        public void Tick(float dt,float speed,bool grounded,float impactTime,bool held)
        {
            if(!Equipped)return;
            float before=age;
            age+=dt;clock+=dt;
            bool Cross(float t)=>before<t && age>=t;
            float frame=age*Fps;
            float rest=0f;
            switch(mode){
                case Mode.Drawing:
                case Mode.Turning:
                case Mode.Stowing:
                    if(mode==Mode.Drawing && Cross(.10f))audio?.PlayKnifeMechanical(flick,.26f);
                    if(mode==Mode.Turning && (Cross(.30f)||Cross(3.34f)||Cross(4.04f)||Cross(4.5f)))
                        audio?.PlayKnifeMechanical(flick,.17f);
                    if(mode==Mode.Stowing){
                        frame*=1.24f;
                        if(Cross(.24f))audio?.PlayKnifeMechanical(cloth,.18f);
                        if(frame>=current.End){Hide();return;}
                    }
                    ReadPose(current,frame,1f);
                    if(frame>=current.End){
                        bool inspect=mode==Mode.Drawing && inspectOnReady;
                        Begin(Mode.Idle,"idle",.05f);
                        if(inspect) Inspect();
                    }
                    break;
                case Mode.Swing:
                    float pivot=Contact[swing];
                    float after=age-contactAt;
                    float key=after<0?pivot*age/contactAt:pivot+Mathf.Min(7f,after*Fps);
                    ReadPose(current,key,1f);
                    rest=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.060f,.30f,after));
                    break;
                case Mode.Thrust:
                    if(age<contactAt)ReadPose(current,Mathf.Lerp(0,35f,age/contactAt),1f);
                    else if(age<contactAt+.039f)
                        ReadPose(current,Mathf.Lerp(35,current.End,(age-contactAt)/.039f),1f);
                    else{
                        float tail=age-contactAt-.039f;
                        ReadPose(clips[landed?"strike_hit":"strike_miss"],tail*(landed?100f:55f),1f);
                        rest=Mathf.SmoothStep(0,1,landed?Mathf.InverseLerp(.43f,.69f,tail):Mathf.InverseLerp(.06f,.29f,tail));
                    }
                    break;
                default:
                    rest=1f;
                    break;
            }
            if(rest>0f){
                var idle=clips["idle"];
                ReadPose(idle,clock*Fps%idle.End,rest);
                if(rest>=1f && mode==Mode.Thrust)Begin(Mode.Idle,"idle",0);
                if(rest>=1f && mode==Mode.Swing && (!held||age>.96f))Begin(Mode.Idle,"idle",0);
            }

            // Keep the player's aim independent of the animated head bone.
            bool running=mode==Mode.Idle && grounded && speed>5.4f;
            sprint=Mathf.MoveTowards(sprint,running?1:0,dt*(running?3.2f:6f));
            sprintWeight=Mathf.MoveTowards(sprintWeight,running?1:0,dt*(running?5f:10f));
            walkWeight=Mathf.MoveTowards(walkWeight,grounded?Mathf.Clamp01(speed/4f):0f,dt*6f);
            pace+=dt*Mathf.Clamp(speed*2.9f,2f,19f);
            if(sprintWeight>0 && mode==Mode.Idle){
                var run=clips["sprint"];
                var prep=clips["sprint_prepare"];
                // The full sprint lowers the ring by 38 cm. Keep a low guard
                // in the narrower first-person lens and enter on the matching stride.
                float amount=sprintWeight*.245f;
                if(sprint<1){
                    runFrame=0f;
                    ReadPose(prep,sprint*prep.End,amount);
                }else{
                    runFrame=(runFrame+dt*Fps)%run.End;
                    ReadPose(run,runFrame,amount);
                }
            }
            if(age<fade){
                float blend=Mathf.SmoothStep(0f,1f,age/fade);
                for(int i=0;i<now.Length;i++){
                    now[i].position=Vector3.LerpUnclamped(from[i].position,now[i].position,blend);
                    now[i].rotation=Quaternion.SlerpUnclamped(from[i].rotation,now[i].rotation,blend);
                }
            }
            Present(dt);
        }

        void ReadPose(Clip clip,float frame,float weight)
        {
            frame=Mathf.Clamp(frame,0f,clip.End);
            int k=(int)frame, a=k*joints.Length,b=Mathf.Min(k+1,clip.frames-1)*joints.Length;
            float u=frame-k;
            for(int i=0;i<joints.Length;i++){
                ref var x=ref clip.samples[a+i];
                ref var y=ref clip.samples[b+i];
                var p=Vector3.LerpUnclamped(x.position,y.position,u);
                var r=Quaternion.SlerpUnclamped(x.rotation,y.rotation,u);
                now[i].position=weight>=1?p:Vector3.LerpUnclamped(now[i].position,p,weight);
                now[i].rotation=weight>=1?r:Quaternion.SlerpUnclamped(now[i].rotation,r,weight);
            }
        }

        void Present(float dt)
        {
            var t=root.transform;
            var view=t.parent.rotation;
            var drift=Quaternion.Inverse(view)*(lastLook*Vector3.forward);
            lastLook=view;
            var target=Vector3.ClampMagnitude(new Vector3(drift.x,drift.y,0)*(.003f/Mathf.Max(dt,.001f)),.017f);
            if(dt>0)sway=Vector3.SmoothDamp(sway,target,ref velocity,.068f,1f,dt);
            var bob=new Vector3(.009f*Mathf.Sin(pace),-.006f*Mathf.Cos(2*pace),0)*walkWeight;
            t.SetLocalPositionAndRotation(new Vector3(0,-1.69505f,.00577f)+bob+sway,Quaternion.identity);
            // Keep the shoulders behind the eye through sway and sprint, as on the firearms.
            if(sleeveAnchor)sleeveAnchor.localPosition=new Vector3(0,-.16f,-.12f)-t.localPosition;
            for(int i=0;i<joints.Length;i++)joints[i].SetLocalPositionAndRotation(now[i].position,now[i].rotation);
        }
    }
}

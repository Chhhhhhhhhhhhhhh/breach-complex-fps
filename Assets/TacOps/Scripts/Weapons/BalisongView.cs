using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using TacOps.Contracts;
using TacOps.Audio;
using Object = UnityEngine.Object;

namespace TacOps.Audio
{
    public sealed partial class TacOpsAudioManager
    {
        internal void PlayKnifeMechanical(AudioClip clip, float level)
        {
            if (_initialized && clip && !_isPaused)
                PlayClipOn2DPool(_edgeVoices, ref _edgeCursor, clip, AudioBusGroup.SFX, level, 1f, 0f);
        }
    }
}

namespace TacOps.Weapons
{
    // The original weapon actions and the two BURNER inspections share a pose bank.
    internal sealed class BalisongView : IKnifeView
    {
        const string Folder = "TacticalFPS/Balisong/";
        const string ToReverse = "BurnerToReverse", ToForward = "BurnerToForward";
        // Seconds in the two original inspections. Each catch and swing fires once.
        enum Cue { Twist, Click }
        static readonly (float time, Cue sound)[] ReverseCues = {
            (.52f,Cue.Twist),(.95f,Cue.Twist),(1.29f,Cue.Twist),(1.60f,Cue.Twist),
            (1.94f,Cue.Twist),(2.29f,Cue.Twist),(2.63f,Cue.Twist),(3.09f,Cue.Twist),
            (3.57f,Cue.Twist),(4.17f,Cue.Twist),(4.43f,Cue.Twist),(4.76f,Cue.Click),
            (5.52f,Cue.Twist),(6.11f,Cue.Twist),(6.43f,Cue.Twist),(6.84f,Cue.Twist),
            (6.92f,Cue.Click),(7.32f,Cue.Twist),(7.72f,Cue.Twist),(8.11f,Cue.Click),
            (8.35f,Cue.Twist)
        };
        static readonly (float time, Cue sound)[] ForwardCues = {
            (.48f,Cue.Twist),(2.51f,Cue.Twist),(4.31f,Cue.Twist),(4.65f,Cue.Click),
            (5.07f,Cue.Twist),(5.36f,Cue.Click),(5.80f,Cue.Twist)
        };
        enum Action { Free, Draw, Open, Flip, Show, Attack, Stow }
        sealed class Clip
        {
            internal string name;
            internal int frames;
            internal Pose[] samples;
        }

        // The source has one twist driver per segment. The FPS glove has
        // two. Restore their spacing or the sleeve stretches the wrist.
        readonly struct Sleeve
        {
            readonly Transform shoulder, elbow, wrist, upper1, upper2, lower1, lower2;
            public Sleeve(Dictionary<string,Transform> bones,string side)
            {
                shoulder=bones["upperarm_"+side];
                elbow=bones["lowerarm_"+side];
                wrist=bones["hand_"+side];
                upper1=bones["upperarm_twist_01_"+side];
                upper2=bones["upperarm_twist_02_"+side];
                lower1=bones["lowerarm_twist_01_"+side];
                lower2=bones["lowerarm_twist_02_"+side];
            }
            public void Fit()
            {
                upper1.position=Vector3.Lerp(shoulder.position,elbow.position,1f/3);
                upper2.SetPositionAndRotation(Vector3.Lerp(shoulder.position,elbow.position,2f/3),
                    Quaternion.Slerp(upper1.rotation,shoulder.rotation,.5f));
                lower1.position=Vector3.Lerp(elbow.position,wrist.position,2f/3);
                lower2.SetPositionAndRotation(Vector3.Lerp(elbow.position,wrist.position,1f/3),
                    Quaternion.Slerp(elbow.rotation,lower1.rotation,.5f));
            }
        }
        readonly Sleeve leftSleeve,rightSleeve;
        readonly GameObject arms;
        readonly Transform anchor;
        readonly Transform[] channels;
        readonly int safe, upper, elbow, wrist, armRoll, forearmRoll;
        // Fixed camera-space framing of the supplied first-person sequence.
        static readonly Quaternion GuardView=Quaternion.Euler(-5.7f,4f,-8.7f);
        readonly Dictionary<string,Clip> motions = new(StringComparer.Ordinal);
        readonly Pose[] pose, previous, resolved;
        readonly int[] parent;
        readonly AudioClip[] catches = new AudioClip[7], twists = new AudioClip[8];
        readonly AudioClip contact;
        readonly TacOpsAudioManager audio;
        Clip clip;
        Action phase;
        bool reverse, air, inspectOnReady;
        float elapsed, seconds, transition, clock, travel, walkWeight, jumpTime, focus;
        int twist, latch, inspectionCue, forwardStrikes, reverseStrikes;
        int lastFrame;
        float cycle, strikeTail, carry;
        bool link;
        Vector3 sway, swaySpeed;
        Quaternion lastView;
        float tickDue, flipReach;
        public bool Equipped => arms && arms.activeSelf;
        // Let the hand settle without moving the first available attack later.
        const float DrawReady = .21f, RaiseSeconds = .70f, OpenSeconds = 1.27f;
        public bool CanStrike => (phase != Action.Draw || elapsed >= DrawReady)
            && phase != Action.Stow;
        public bool Busy => phase != Action.Free;
        public bool Reverse => reverse;
        public string Sequence => clip?.name;
        // Direction of blade travel through contact at frame 12.
        public Vector2 ContactStroke => Sequence switch
        {
            "ReverseCut0" => Vector2.zero,
            "ReverseCut1" => new Vector2(-1f, .12f),
            "Cut1" => new Vector2(-1f, -.08f),
            _ => new Vector2(-.49f, -1f)
        };

        public static BalisongView Create(Transform camera, TacOpsAudioManager audio)
        {
            var knife = Resources.Load<GameObject>(Folder+"Balisong");
            var source = Resources.Load<GameObject>("TacticalFPS/M1911");
            var bank = Resources.Load<TextAsset>(Folder+"Poses");
            return knife && bank && source && camera ? new BalisongView(source, knife, bank, camera, audio) : null;
        }

        BalisongView(GameObject source, GameObject knife, TextAsset bank, Transform camera, TacOpsAudioManager mixer)
        {
            audio = mixer;
            arms = Object.Instantiate(source, camera, false);
            arms.name = "Balisong_Hands";
            arms.SetActive(false);
            var rig = arms.GetComponent<TacticalViewmodel>();
            anchor = rig.shoulders;
            var receiver = rig.weaponRoot.transform.parent;
            receiver.gameObject.SetActive(false);
            foreach (var animator in arms.GetComponentsInChildren<Animator>(true)) animator.enabled=false;
            var model = Object.Instantiate(knife, arms.transform, false);
            model.name = "Balisong";
            TacOpsLayers.SetLayerRecursively(arms, TacOpsLayers.Viewmodel);
            var joints = rig.operatorRoot.GetComponentsInChildren<Transform>(true)
                .Where(t => t != receiver && !t.IsChildOf(receiver)).GroupBy(t=>t.name)
                .ToDictionary(g=>g.Key,g=>g.First());
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) joints[t.name]=t;
            leftSleeve=new Sleeve(joints,"l");
            rightSleeve=new Sleeve(joints,"r");
            var bytes=bank.bytes;
            using var r = new BinaryReader(new MemoryStream(bytes,false));
            if(r.ReadInt32()!=3) throw new InvalidDataException("Unsupported balisong motion format");
            int count=r.ReadInt32(), clips=r.ReadInt32();
            channels=new Transform[count];
            parent=new int[count];
            for(int i=0;i<count;i++)
            {
                string name=r.ReadString();
                parent[i]=r.ReadInt32();
                if(parent[i]>=i || parent[i]<-1) throw new InvalidDataException("Invalid balisong bone hierarchy");
                channels[i]=joints[name];
                switch(name)
                {
                    case "Safe":safe=i;break;
                    case "upperarm_r":upper=i;break;
                    case "lowerarm_r":elbow=i;break;
                    case "hand_r":wrist=i;break;
                    case "upperarm_twist_01_r":armRoll=i;break;
                    case "lowerarm_twist_01_r":forearmRoll=i;break;
                }
            }
            pose=new Pose[count];
            resolved=new Pose[count];
            previous=new Pose[count];
            for(int i=0;i<clips;i++)
            {
                var m=new Clip { name=r.ReadString(),frames=r.ReadInt32() };
                m.samples=new Pose[count*m.frames];
                // Little-endian float3 + quaternion XYZW in the baked motion bank.
                var target=System.Runtime.InteropServices.MemoryMarshal.AsBytes(m.samples.AsSpan());
                bytes.AsSpan((int)r.BaseStream.Position,target.Length).CopyTo(target);
                r.BaseStream.Position+=target.Length;
                motions.Add(m.name,m);
            }
            for(int i=0;i<catches.Length;i++) catches[i]=Resources.Load<AudioClip>(Folder+"Close0"+(i+1));
            for(int i=0;i<twists.Length;i++) twists[i]=Resources.Load<AudioClip>(Folder+"Twist0"+(i+1));
            contact=Resources.Load<AudioClip>(Folder+"CloseHit");
        }

        public void Dispose() { if(arms) Object.Destroy(arms); }
        public void Hide() { if(arms) arms.SetActive(false); }
        public void Show()
        {
            arms.SetActive(true);
            elapsed=clock=travel=walkWeight=jumpTime=focus=flipReach=0f;
            reverse=air=false;
            inspectOnReady=false;
            forwardStrikes=reverseStrikes=0;
            lastView=arms.transform.parent.rotation;
            sway=swaySpeed=Vector3.zero;
            Next("Catch", Action.Draw, RaiseSeconds,0);
            Sample(0f);
            Present();
        }

        void Next(string name,Action mode,float duration,float fade=.06f)
        {
            Array.Copy(pose,previous,pose.Length);
            phase=mode;
            clip=motions[name];
            seconds=duration;
            transition=fade;
            elapsed=0;
            lastFrame=clip.frames-1;
            tickDue=.08f;
        }

        void Rest()
        {
            Next(reverse?"ReverseGuard":"Guard",Action.Free,1f,phase==Action.Attack?.028f:.085f);
            clock=0f;
        }
        void Click() => audio?.PlayKnifeMechanical(catches[latch++%catches.Length],.42f);
        void Twist() => audio?.PlayKnifeMechanical(twists[twist++%twists.Length],.30f);
        public void Impact() => audio?.PlayKnifeMechanical(contact,.41f);
        public void Flip()
        {
            if(Busy)return;
            Next(reverse?"ToFront":"ToBack",Action.Flip,.83f);
        }
        public void Inspect()
        {
            // Buffer a single I during draw. Attacking bypasses the open-to-idle transition.
            if(phase is Action.Draw or Action.Open){inspectOnReady=true;return;}
            if(Busy)return;
            string name=reverse?ToForward:ToReverse;
            var inspection=motions[name];
            inspectionCue=0;
            Next(name,Action.Show,(inspection.frames-1)/60f,.12f);
        }
        public void Holster()
        {
            if(phase==Action.Stow)return;
            inspectOnReady=false;
            Next(reverse?"StowBack":"StowFront",Action.Stow,.36f,.105f);
        }

        public void Attack(float duration,float cooldown)
        {
            inspectOnReady=false;
            int beat=reverse ? reverseStrikes++%2 : forwardStrikes++%2;
            string action=reverse ? (beat==0?"ReverseCut0":"ReverseCut1") : (beat==0?"Cut0":"Cut1");
            float fade=phase==Action.Free || phase==Action.Attack ? .026f : .09f;
            cycle=Mathf.Max(duration,cooldown);
            strikeTail=carry=0f;
            link=true;
            Next(action,Action.Attack,duration,fade);
        }

        bool StrikePose(float dt,float impactTime,bool held)
        {
            // One continuous follow-through spans the real cooldown on hold.
            // Releasing at any point returns to the original single-hit tempo.
            link &= held;
            carry=Mathf.MoveTowards(carry,link?1f:0f,dt/.095f);
            float hit=Mathf.Clamp(impactTime,.12f,.88f)*seconds;
            // Both cuts pass the aim point on frame 12. Keep contact tied to
            // the same timer as the damage trace, regardless of output rate.
            if(elapsed<hit)
            {
                Sample(12f*elapsed/hit);
                SupportElbow();
                return false;
            }
            strikeTail+=Mathf.Min(dt,elapsed-hit)/((link?cycle:seconds)-hit);
            float recoveryTime=Mathf.Clamp01(strikeTail);
            Sample(Mathf.Lerp(12f,lastFrame,recoveryTime));
            // Release towards a moving guard from the second half of the follow-
            // through. A single tap never cuts from the next wind-up to idle.
            float release=(1f-carry)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.38f,1f,recoveryTime));
            if(release>0)
            {
                var idle=motions[reverse?"ReverseGuard":"Guard"];
                Blend(idle,0f,release);
            }
            SupportElbow();
            return recoveryTime>=1f && carry<=0f;
        }

        // A shortened wind-up or a blended return can stretch the forearm.
        // Solve both links in the original elbow plane. Keep the authored
        // hand, finger and weapon orientations at the end of the chain.
        void SupportElbow()
        {
            const float humerus=.3034f, radius=.298f;
            var shoulder=pose[upper].position;
            var hand=pose[wrist].position;
            var axis=hand-shoulder;
            float distance=axis.magnitude;
            if(distance<.01f || distance>=humerus+radius)return;
            axis/=distance;
            var pole=Vector3.ProjectOnPlane(pose[elbow].position-shoulder,axis);
            if(pole.sqrMagnitude<.00001f)return;
            float span=(humerus*humerus-radius*radius+distance*distance)/(2f*distance);
            float depth=Mathf.Sqrt(Mathf.Max(0f,humerus*humerus-span*span));
            var bend=shoulder+axis*span+pole.normalized*depth;
            AlignLink(upper,armRoll,shoulder,bend,.005f);
            AlignLink(elbow,forearmRoll,bend,hand,.14f);
        }
        void AlignLink(int joint,int twistBone,Vector3 from,Vector3 to,float offset)
        {
            var direction=(to-from).normalized;
            var align=Quaternion.FromToRotation(pose[joint].rotation*Vector3.right,direction);
            pose[joint].position=from;
            pose[joint].rotation=align*pose[joint].rotation;
            pose[twistBone].position=from+direction*offset;
            pose[twistBone].rotation=align*pose[twistBone].rotation;
        }

        public void Tick(float dt, float speed, bool grounded, float impactTime, bool held=false)
        {
            if(!Equipped)return;
            float previousTime=elapsed;
            clock+=dt;elapsed+=dt;
            float progress=Mathf.Clamp01(elapsed/seconds);
            if(phase==Action.Free)
            {
                travel+=dt*Mathf.Clamp(speed/3.8f,.45f,1.85f)*30f;
                walkWeight=Mathf.MoveTowards(walkWeight,!grounded ? 0f : Mathf.Clamp01(speed*.46f),dt*7f);
                if(!grounded&&!air) jumpTime=.001f;
                air=!grounded;
                Sample(clock*60f%(clip.frames-1));
                if(walkWeight>.001f)
                {
                    var walk=motions[reverse?"ReverseGuardStride":"GuardStride"];
                    Blend(walk,travel%(walk.frames-1),walkWeight);
                }
                if(jumpTime>0f)
                {
                    var jump=motions[reverse?"ReverseGuardJump":"GuardJump"];
                    jumpTime+=dt*2.8f;
                    float frame=Mathf.Min(jump.frames-1,jumpTime*30);
                    Blend(jump,frame,Mathf.Clamp01(Mathf.Min(frame,jump.frames-1-frame)/4f));
                    if(frame>=jump.frames-1)jumpTime=0f;
                }
            }
            else
            {
                if(phase==Action.Attack)progress=StrikePose(dt,impactTime,held)?1f:0f;
                else Sample(progress*lastFrame);
                bool Crossed(int frame) => previousTime*lastFrame < frame*seconds
                    && elapsed*lastFrame >= frame*seconds;
                if(phase==Action.Draw)
                {
                    // 100 Hz toss. Wrist flick, free rotation, then palm contact.
                    if(Crossed(12)) Twist();
                    if(Crossed(33)) Twist();
                    if(Crossed(52)) Click();
                }
                else if(phase==Action.Open)
                {
                    if(Crossed(12) || Crossed(31) || Crossed(54)) Twist();
                    if(Crossed(76)) Click();
                }
                else if(phase==Action.Show)
                {
                    var cues=clip.name==ToReverse?ReverseCues:ForwardCues;
                    while(inspectionCue<cues.Length && elapsed>=cues[inspectionCue].time)
                    {
                        if(cues[inspectionCue++].sound==Cue.Click) Click();
                        else Twist();
                    }
                }
                else if(phase is Action.Flip or Action.Stow)
                {
                    if(elapsed>=tickDue && progress<.82f)
                    {
                        Twist();
                        tickDue+=.33f;
                    }
                }
                if(progress>=1f)
                {
                    switch(phase)
                    {
                        case Action.Draw: Next("Unfold",Action.Open,OpenSeconds,.05f);break;
                        case Action.Open:
                            Rest();
                            if(inspectOnReady){inspectOnReady=false;Inspect();}
                            break;
                        case Action.Flip: reverse=!reverse;Click();Rest();break;
                        case Action.Stow: Hide();return;
                        case Action.Show: reverse=clip.name==ToReverse;Rest();break;
                        case Action.Attack: Rest();break;
                    }
                }
            }
            focus=Mathf.MoveTowards(focus,phase is Action.Show or Action.Flip or Action.Open or Action.Stow ? 1f : 0f,dt*5.3f);
            flipReach=Mathf.MoveTowards(flipReach,phase==Action.Flip?1f:0f,dt*5.4f);
            // Inertia is translation only. Angular lag on the blade would pull
            // the fingers away from the authored socket during a quick turn.
            var view=arms.transform.parent.rotation;
            Vector3 direction=Quaternion.Inverse(view)*(lastView*Vector3.forward);
            lastView=view;
            var target=Vector3.ClampMagnitude(new Vector3(direction.x,direction.y,0)*
                (.0027f/Mathf.Max(.001f,dt)),.014f);
            sway=Vector3.SmoothDamp(sway,target,ref swaySpeed,.065f,1f,dt);
            Present();
        }

        void Sample(float frame)
        {
            Blend(clip,frame,1);
            if(elapsed>=transition)return;
            float weight=Mathf.SmoothStep(0,1,elapsed/transition);
            for(int i=0;i<pose.Length;i++)
            {
                pose[i].position=Vector3.Lerp(previous[i].position,pose[i].position,weight);
                pose[i].rotation=Quaternion.Slerp(previous[i].rotation,pose[i].rotation,weight);
            }
        }

        void Blend(Clip m,float frame,float weight)
        {
            int k=(int)frame,count=pose.Length;
            int a=k*count,b=Mathf.Min(k+1,m.frames-1)*count;
            float t=frame-k;
            for(int i=0;i<count;i++)
            {
                var x=m.samples[a+i];var y=m.samples[b+i];
                var p=Vector3.LerpUnclamped(x.position,y.position,t);
                var q=Quaternion.SlerpUnclamped(x.rotation,y.rotation,t);
                pose[i].position=weight>=1?p:Vector3.Lerp(pose[i].position,p,weight);
                pose[i].rotation=weight>=1?q:Quaternion.Slerp(pose[i].rotation,q,weight);
            }
        }

        void Present()
        {
            // Interpolate pose channels, but constrain the hardware to its true axes
            // so that the two hinges never separate even at low render rates.
            var root=arms.transform;
            float blend=focus*focus*(3-2*focus);
            root.localPosition=Vector3.Lerp(new Vector3(.034f,-.024f,-.041f),new Vector3(.021f,-.009f,.061f),blend)
                + new Vector3(0,-.032f,.069f)*flipReach + sway*(1f-.8f*blend);
            root.localRotation=Quaternion.Slerp(GuardView,Quaternion.identity,blend);
            anchor.localPosition=new Vector3(0,-.16f,-.12f)-root.localPosition;
            var matrix=root.localToWorldMatrix;
            var rotation=root.rotation;
            for(int i=0;i<channels.Length;i++)
            {
                Pose world=pose[i];
                int previousBone=parent[i];
                if(previousBone>=0)
                {
                    Pose p=resolved[previousBone];
                    world.position=p.position+p.rotation*world.position;
                    world.rotation=p.rotation*world.rotation;
                }
                if(i==safe)world.position+=world.rotation*new Vector3(0,0,.07563723f);
                else if(i==safe+1)world.position=resolved[safe].position;
                else if(i==safe+2)world.position=resolved[safe+1].position+
                    resolved[safe+1].rotation*new Vector3(0,-.017f,0);
                else if(i==safe+3)world.position=resolved[safe+2].position+
                    resolved[safe+2].rotation*new Vector3(0,0,-.1533946f);
                resolved[i]=world;
                channels[i].SetPositionAndRotation(matrix.MultiplyPoint3x4(world.position),rotation*world.rotation);
            }
            leftSleeve.Fit();
            rightSleeve.Fit();
        }
    }
}

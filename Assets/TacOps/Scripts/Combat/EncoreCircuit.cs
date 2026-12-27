using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using TacOps.Contracts;

namespace TacOps.Combat
{
    [DisallowMultipleComponent]
    public sealed class EncoreCircuit : MonoBehaviour
    {
        // Height is explicit: a route on the skywalk or the bridge cannot
        // silently snap to the road below it.
        static readonly Vector3[][] Tracks = {
            new[]{new Vector3(18,0,-37),new Vector3(37,0,-23),new Vector3(40,0,13),new Vector3(22,0,33),
                  new Vector3(-7,0,39),new Vector3(-35,0,22),new Vector3(-40,0,-9),new Vector3(-20,0,-34)},
            new[]{new Vector3(-14,0,-6),new Vector3(-6,0,-15),new Vector3(12,0,-14.5f),new Vector3(20,0,-4),
                  new Vector3(15,0,9),new Vector3(6,0,14),new Vector3(-10,0,11),new Vector3(-19,0,2)},
            new[]{new Vector3(-26.69f,.112f,-30.96f),new Vector3(-30.81f,1.77f,-6.727f),
                  new Vector3(-28.878f,4.05f,8.46f),new Vector3(-14.6f,4.05f,7.391f),
                  new Vector3(5.718f,4.05f,7.858f),new Vector3(20.695f,4.05f,5.688f),
                  new Vector3(31.481f,4.05f,2.257f),new Vector3(24.861f,0,-15.977f)},
            new[]{new Vector3(25.242f,-1.8f,-31.135f),new Vector3(6.867f,.507f,-17.793f),
                  new Vector3(12.497f,1.8f,-7.467f),new Vector3(18.473f,5.3f,2.063f),
                  new Vector3(17.839f,5.3f,29.071f),new Vector3(14.413f,1.8f,41.811f),
                  new Vector3(-9.716f,1.8f,43.153f),new Vector3(-27.895f,5.3f,19.048f)},
            new[]{new Vector3(-8.475f,0,-11.081f),new Vector3(-3.068f,.36f,3.974f),
                  new Vector3(10.72f,.205f,-3.059f),new Vector3(13.344f,0,8.052f),
                  new Vector3(27.009f,.02f,-8.684f),new Vector3(17.857f,6.4f,14.829f),
                  new Vector3(-10.323f,6.4f,13.937f),new Vector3(-17.21f,1.219f,-9.169f)}
        };
        public static Vector3 Anchor(string scene,int gate)
            => Tracks[Math.Max(0,TacOpsMapCatalog.IndexOf(scene))][gate];

        public const int Count=8;
        const float SampleStep=.1f;
        const int MaxSamples=4800;
        const string RecordKey="Encore.Circuit.1.";
        [Serializable] public sealed class Record
        {
            public float time;
            public float[] splits;
            public Vector3[] trace;
        }

        public static float Par(string scene) => TacOpsMapCatalog.IndexOf(scene) switch
        {
            0 => 43, 2 => 22, 3 => 28, _ => 26
        };
        public static Quaternion InitialHeading(string scene,Vector3 from,Quaternion fallback)
        {
            Vector3 heading=Anchor(scene,0)-from;
            if(TacOpsMapCatalog.IsDistrict(scene) && NavMesh.SamplePosition(from,out var a,.736f,NavMesh.AllAreas))
            {
                var first=new NavMeshPath();
                if(NavMesh.CalculatePath(a.position,Anchor(scene,0),NavMesh.AllAreas,first)&&first.status==NavMeshPathStatus.PathComplete)
                {
                    foreach(var q in first.corners)
                    {
                        if((q-from).sqrMagnitude<1.62f)continue;
                        heading=q-from;
                        break;
                    }
                }
            }
            heading.y=0;
            return heading.sqrMagnitude>.01f?Quaternion.LookRotation(heading):fallback;
        }

        public static Record Read(string scene)
        {
            string json=PlayerPrefs.GetString(RecordKey+scene,"");
            if(json.Length==0 || json.Length>500000) return null;
            try
            {
                var data=JsonUtility.FromJson<Record>(json);
                if(data!=null && data.time>0 && data.splits?.Length==Count && data.trace?.Length>1 &&
                    data.trace.Length<=MaxSamples && Mathf.Approximately(data.time,data.splits[Count-1]))return data;
            }
            catch(ArgumentException) { }
            return null;
        }

        public Record Previous {get;private set;}
        public bool IsBest {get;private set;}
        public bool Running {get;private set;}
        public bool Finished => Passed==Count;
        public int Passed {get;private set;}
        public float Elapsed {get;private set;}
        public float Speed {get;private set;}
        public float Distance {get;private set;}
        public Vector3 Guide {get;private set;}
        public float[] Times {get;}=new float[Count];
        public Vector3[] Gates {get;}=new Vector3[Count];
        public bool ValidPath {get;private set;}
        public bool GhostVisible => ghost && ghost.gameObject.activeSelf;
        public string Medal => Elapsed<=Par(gameObject.scene.name)?"S":Elapsed<=Par(gameObject.scene.name)*1.25f?"A":Elapsed<=Par(gameObject.scene.name)*1.65f?"B":"C";

        Transform runner, gate;
        GameObject visuals;
        NavMeshPath path;
        readonly Vector3[] corners=new Vector3[64];
        readonly List<Vector3> trace=new List<Vector3>(720);
        LineRenderer pathStrip,routeHalo,ghost,spark;
        Material signal;
        Action<float> finish;
        Vector3 start,last;
        float nextPath,burst;
        int pathCount;
        readonly Color cyan=new Color(.09f,2.34f,3.3f,.97f);
        readonly Color orange=new Color(3.6f,1.35f,.035f,.95f);

        public void Begin(Transform player,Action<float> done)
        {
            runner=player;
            start=last=runner.position;
            finish=done;
            path=new NavMeshPath();
            string scene=gameObject.scene.name;
            Previous=Read(scene);
            float snapRadius=TacOpsMapCatalog.IsDistrict(scene) ? .86f : 3f;
            for(int j=0;j<Count;j++)
            {
                Vector3 anchor=Anchor(scene,j);
                Gates[j]=NavMesh.SamplePosition(anchor,out var hit,snapRadius,NavMesh.AllAreas)?hit.position:anchor;
            }
            visuals=new GameObject("Circuit");
            visuals.transform.SetParent(transform,true);
            signal=new Material(Resources.Load<Shader>("Encore/Signal"));
            gate=new GameObject("Signal hoop").transform;
            gate.SetParent(visuals.transform,false);
            // Four luminous interrupted arcs, a halo and a printed ground ring.
            for(int j=0;j<4;j++)
            {
                float phase=j*90+5;
                Arc(gate,phase,80,1.52f,.09f,cyan,false);
                Arc(gate,phase,80,1.52f,.28f,new Color(.05f,.86f,1,.17f),false);
                Arc(gate,phase+4,72,1.66f,.025f,Color.white,false);
            }
            Arc(gate,0,360,1.63f,.088f,cyan,true);
            pathStrip=Stroke(visuals.transform,.072f,cyan,true);
            routeHalo=Stroke(visuals.transform,.29f,new Color(.02f,.7f,.98f,.20f),true);
            spark=Stroke(visuals.transform,.061f,cyan,false);
            spark.enabled=false;
            ghost=Stroke(visuals.transform,.13f,orange,true);
            ghost.gameObject.SetActive(false);
            ghost.widthMultiplier=1;
            ghost.widthCurve=AnimationCurve.Linear(0,.015f,1,.19f);
            RefreshPath();
        }

        LineRenderer Stroke(Transform parent,float width,Color color,bool world)
        {
            var go=new GameObject("Ribbon");
            go.transform.SetParent(parent,false);
            var line=go.AddComponent<LineRenderer>();
            line.sharedMaterial=signal;
            line.useWorldSpace=world;
            line.widthMultiplier=width;
            line.numCornerVertices=3;
            line.startColor=line.endColor=color;
            line.shadowCastingMode=ShadowCastingMode.Off;
            line.receiveShadows=false;
            return line;
        }

        void Arc(Transform root,float phase,float span,float radius,float width,Color color,bool ground)
        {
            var line=Stroke(root,width,color,false);
            int n=ground ? 64 : 20;
            line.positionCount=n+1;
            for(int i=0;i<=n;i++)
            {
                float a=(phase+span*i/n)*Mathf.Deg2Rad;
                float x=Mathf.Cos(a)*radius, y=Mathf.Sin(a)*radius;
                line.SetPosition(i,ground ? new Vector3(x,.063f,y) : new Vector3(x,1.52f+y,0));
            }
        }

        void RefreshPath()
        {
            Vector3 target=Gates[Passed];
            var p=runner.position;
            ValidPath=NavMesh.SamplePosition(p,out var hit,4,-1) &&
                NavMesh.CalculatePath(hit.position,target,-1,path) && path.status==NavMeshPathStatus.PathComplete;
            pathCount=ValidPath?path.GetCornersNonAlloc(corners):0;
            if(pathCount<2){corners[0]=p;corners[1]=target;pathCount=2;}
            Vector3 dir=target-corners[pathCount-2];dir.y=0;
            if(gate.position!=target) gate.SetPositionAndRotation(target,dir.sqrMagnitude>.001f?Quaternion.LookRotation(dir):Quaternion.identity);
            Distance=0;
            Guide=target;
            bool found=false;
            pathStrip.positionCount=routeHalo.positionCount=pathCount;
            for(int i=0;i<pathCount;i++)
            {
                Vector3 point=corners[i]+Vector3.up*.095f;
                pathStrip.SetPosition(i,point);routeHalo.SetPosition(i,point);
                if(i>0)
                {
                    Distance+=Vector3.Distance(corners[i-1],corners[i]);
                    if(!found && Distance>1.5f){Guide=corners[i];found=true;}
                }
            }
            nextPath=Time.time+.13f;
        }

        void Update()
        {
            if(!runner || Finished || TacOpsServices.GameLoop?.CurrentState!=GameState.Playing || Time.deltaTime<=0)return;
            Vector3 p=runner.position;
            var step=p-last;step.y=0;
            Speed=Mathf.Lerp(Speed,step.magnitude/Time.deltaTime,1-Mathf.Exp(-11*Time.deltaTime));
            if(!Running)
            {
                var offset=p-start;offset.y=0;
                if(offset.sqrMagnitude<.0225f){last=p;return;}
                Running=true;
                trace.Add(start);
            }
            float before=Elapsed;
            Elapsed+=Time.deltaTime;
            while(trace.Count<MaxSamples && trace.Count*SampleStep<=Elapsed)
                trace.Add(Vector3.Lerp(last,p,(trace.Count*SampleStep-before)/Time.deltaTime));
            last=p;
            if(Time.time>=nextPath)RefreshPath();
            Vector3 foot=p+Vector3.up*.145f;
            pathStrip.SetPosition(0,foot);routeHalo.SetPosition(0,foot);
            UpdateGhost();
            if(burst>0)
            {
                burst-=Time.deltaTime;
                spark.transform.localScale=Vector3.one*(1+(1-burst/.38f)*2.9f);
                Color flash=cyan;flash.a=Mathf.Max(0,burst/.38f);
                spark.startColor=spark.endColor=flash;
                if(burst<=0)spark.enabled=false;
            }
            Vector3 to=Gates[Passed]-p;
            if(Mathf.Abs(to.y)>2.25f || to.x*to.x+to.z*to.z>3.61f)return;
            Times[Passed++]=Elapsed;
            if(!Finished)
            {
                TacOpsServices.Audio?.PlayUI(SoundEventId.SplitCheckpoint,.86f);
                spark.enabled=true;
                spark.transform.SetPositionAndRotation(gate.position+Vector3.up*1.5f,gate.rotation);
                spark.transform.localScale=Vector3.one;
                spark.positionCount=49;
                for(int k=0;k<49;k++) {float r=k*Mathf.PI/24f; spark.SetPosition(k,new Vector3(Mathf.Cos(r),Mathf.Sin(r),0));}
                burst=.38f;
                RefreshPath();
                return;
            }
            Running=false;
            visuals.SetActive(false);
            IsBest=Previous==null || Elapsed<Previous.time;
            if(IsBest)
            {
                if(trace.Count<MaxSamples)trace.Add(p);
                var record=new Record{time=Elapsed,splits=Times,trace=trace.ToArray()};
                try {PlayerPrefs.SetString(RecordKey+gameObject.scene.name,JsonUtility.ToJson(record));PlayerPrefs.Save();}
                catch(PlayerPrefsException){IsBest=false;}
            }
            TacOpsServices.Audio?.PlayUI(SoundEventId.VictorySting,.72f);
            finish?.Invoke(Elapsed);
        }

        void UpdateGhost()
        {
            if(Previous==null)return;
            int index=Mathf.FloorToInt(Elapsed/SampleStep);
            if(index>=Previous.trace.Length-1 || Elapsed>Previous.time){ghost.gameObject.SetActive(false);return;}
            if(!ghost.gameObject.activeSelf) ghost.gameObject.SetActive(true);
            int from=Mathf.Max(0,index-9);
            ghost.positionCount=index-from+2;
            Vector3 lift=Vector3.up*.82f;
            for(int j=from;j<=index;j++) ghost.SetPosition(j-from,Previous.trace[j]+lift);
            ghost.SetPosition(index-from+1,Vector3.Lerp(Previous.trace[index],Previous.trace[index+1],Elapsed/SampleStep-index)+lift);
        }

        void OnDestroy()
        {
            if(signal) Destroy(signal);
            if(visuals) Destroy(visuals);
        }
    }
}

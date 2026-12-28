using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using TacOps.Contracts;
using TacOps.Core;
using TacOps.Combat;

namespace TacOps.Editor
{
    /// <summary>Cross-check the authored anchors against persisted scene physics.</summary>
    public static class EncoreCourseAudit
    {
        const int mask=TacOpsLayers.NavigationMask|TacOpsLayers.DestructibleMask;
        static string V(Vector3 x)=>x.ToString("F2");
        public static void Check()
        {
            Directory.CreateDirectory("Library/MapChecks");
            int errors=0;
            var report=new List<string>();
            void CheckIt(bool ok,string message){
                if(!ok)errors++;
                report.Add((ok?"":"FAIL ")+message);
            }
            foreach(string no in new[]{"09","07","03"})
            {
                string scene=EncoreSurvey.SceneName(no);
                EditorSceneManager.OpenScene($"Assets/TacOps/Scenes/{scene}.unity",OpenSceneMode.Single);
                Physics.SyncTransforms();
                var district=UnityEngine.Object.FindAnyObjectByType<EncoreDistrict>();
                if(!district||!district.canopy||!district.hero||!district.origin||!district.hud)throw new InvalidDataException(scene+" not configured");
                var ui=new UnityEditor.SerializedObject(district.hud);
                string sprite=ui.FindProperty("_radarUpper").objectReferenceValue?.name;
                CheckIt(sprite=="Radar"+no+"Upper" &&
                    ui.FindProperty("_radarFloorplanSprite").objectReferenceValue?.name=="Radar"+no &&
                    ui.FindProperty("_radarRunner").objectReferenceValue==district.hero, no+" navigation layers");
                // The east carriageway crosses the side street's boundary at a
                // different height. Neither layer should shorten the other.
                if(no=="03")
                {
                    var bridge=district.roads.Single(r=>r.mouth.y>EncoreDistrict.FlyoverSoffit&&r.mouth.x>0);
                    var high=bridge.mouth+bridge.inward*2f;
                    var low=new Vector3(high.x,.04f,high.z);
                    CheckIt(!district.Outside(high)&&district.Outside(low)&&
                        district.Outside(bridge.mouth-bridge.inward)&&
                        NavMesh.SamplePosition(high,out var deck,.55f,NavMesh.AllAreas)&&
                        Mathf.Abs(deck.position.y-high.y)<.18f,"03 independent street and flyover limits");
                }
                var path=new NavMeshPath();
                if(!NavMesh.SamplePosition(district.origin.position,out var entry,.65f,-1))throw new InvalidDataException(scene+" entry");
                var player=entry.position;
                var prior=player;
                float distance=0;
                report.Add("Location "+no+" at "+V(prior));
                string Blockers(Vector3 p,float radius)
                {
                    string s="";
                    foreach(var c in Physics.OverlapCapsule(p+Vector3.up*.477f,p+Vector3.up*1.508f,radius,mask,QueryTriggerInteraction.Ignore))
                    {
                        if(c.transform.IsChildOf(district.hero.transform))continue;
                        s+=c.name+V(c.transform.position)+" ";
                    }
                    return s;
                }
                for(int i=0;i<EncoreCircuit.Count;i++)
                {
                    Vector3 marker=EncoreCircuit.Anchor(scene,i);
                    if(!NavMesh.SamplePosition(marker,out var q,.86f,-1)
                        || !NavMesh.CalculatePath(prior,q.position,-1,path)||path.status!=NavMeshPathStatus.PathComplete)
                    {
                        CheckIt(false,no+" Gate "+(i+1)+" at "+V(marker)+" blocked "+Blockers(marker,.43f));continue;
                    }
                    string blocker=Blockers(q.position,.372f);
                    CheckIt(Mathf.Abs(marker.y-q.position.y)<.336f && !district.Outside(q.position)&&blocker.Length==0,
                        no+" Gate "+(i+1)+" "+V(q.position)+" "+blocker);
                    var corner=path.corners;
                    report.Add("   via "+string.Join(";",Array.ConvertAll(corner,V)));
                    float leg=0;
                    var strikes=new HashSet<string>();
                    for(int n=1;n<corner.Length;n++)
                    {
                        Vector3 a=corner[n-1],b=corner[n];
                        float len=Vector3.Distance(a,b);leg+=len;
                        int steps=Mathf.CeilToInt(len/.167f);
                        for(int t=1;t<=steps;t++)
                        {
                            Vector3 p=Vector3.Lerp(a,b,(float)t/steps);
                            if(!NavMesh.SamplePosition(p,out var sample,.54f,-1))continue;
                            string strike=Blockers(sample.position,.281f);
                            if(district.Outside(sample.position))strike+=" outside district";
                            if(strike.Length==0||!strikes.Add(strike))continue;
                            CheckIt(false,"   path to "+(i+1)+" at "+V(sample.position)+" hits "+strike);
                        }
                    }
                    report.Add("   leg "+leg.ToString("F1")+" m");
                    distance+=leg;
                    prior=q.position;
                }
                void Crossing(string label,Vector3 a,Vector3 b,float max)
                {
                    float mm=0;
                    bool ok=NavMesh.SamplePosition(a,out var one,.77f,-1)
                        & NavMesh.SamplePosition(b,out var two,.77f,-1);
                    for(int i=0;i<2&&ok;i++)
                    {
                        if(!NavMesh.CalculatePath(i==0?one.position:two.position,i==0?two.position:one.position,-1,path)
                            ||path.status!=NavMeshPathStatus.PathComplete){ok=false;break;}
                        var v=path.corners;
                        float length=0;
                        for(int j=1;j<v.Length;j++)length+=Vector3.Distance(v[j],v[j-1]);
                        mm=Mathf.Max(mm,length);
                    }
                    CheckIt(ok&&mm<=max,$"{no} {label} {V(a)} to {V(b)} {mm:F1}m (max {max:F1}m)");
                }
                if(no=="09")
                {
                    // A route around the buildings must not mask a blocked flight or a leftover support.
                    Crossing("lookout steps",new(-13.96f,0,23.93f),new(-21.65f,4.05f,23.93f),9.9f);
                    Crossing("station steps",new(-10.34f,0,19.91f),new(-10.34f,4.05f,12.34f),9.8f);
                    Crossing("balcony steps",new(-9.37f,0,24.66f),new(-2.58f,3.57f,24.66f),8.9f);
                    foreach(var p in new[]{new Vector3(-25.44f,4.05f,22.46f),new Vector3(-9.1f,0,23.02f),
                        new Vector3(-11.26f,0,23.93f),new Vector3(-10.34f,0,21.67f)})
                    {
                        string reason=Blockers(p,.34f);
                        CheckIt(reason.Length==0,"09 stair clearance "+V(p)+" "+reason);
                    }
                }
                // Check all four gangways and both approaches to each elevated
                // pier, including links that a speedrun can skip completely.
                if(no=="07")
                {
                    Crossing("west gangway",new(-33.4f,5.3f,19),new(-12.41f,5.3f,19),23);
                    Crossing("east gangway",new(53.7f,5.3f,2),new(18.43f,5.3f,2),37);
                    Crossing("bow west",new(-28.64f,1.8f,43),new(-9.66f,1.8f,43),21);
                    Crossing("bow east",new(50,1.8f,43),new(13.19f,1.8f,43),40);
                    foreach(int d in new[]{-1,1})
                    {
                        Crossing("west steps",new(-33.4f,0,19+d*14.47f),new(-33.4f,5.3f,19),18);
                        Crossing("east steps",new(53.7f,0,2+d*14.47f),new(53.7f,5.3f,2),18);
                    }
                }
                List<Vector3> used=new List<Vector3>();
                foreach(var (sector,point,hostage) in TacOpsKillhouseClearDirector.WalkCourse(scene))
                {
                    string id=no+" "+sector+(hostage?" civilian ":" defender ")+V(point);
                    if(!NavMesh.SamplePosition(point,out var q,.573f,-1)
                        || !NavMesh.CalculatePath(player,q.position,-1,path)||path.status!=NavMeshPathStatus.PathComplete)
                    {
                        CheckIt(false,id+" off mesh "+Blockers(point,.341f));continue;
                    }
                    var p=q.position;
                    string reason=Blockers(p,.341f);
                    foreach(var other in used)
                        if((p-other).magnitude<(hostage?2.32f:2.11f))reason+=" near "+V(other);
                    if((p-player).magnitude<7.55f)reason+=" near start";
                    if(district.Outside(p)||Mathf.Abs(p.y-point.y)>.32f)reason+=" outside";
                    CheckIt(reason.Length==0,id+" -> "+V(p)+" "+reason);
                    used.Add(p);
                }
                string stats=$"[Maps] {no} {distance:F1}m circuit, {used.Count} rescue course anchors.";
                report.Add(stats);
                Debug.Log(stats);
            }
            File.WriteAllLines("Library/MapChecks/courses.txt",report);
            if(errors>0)throw new InvalidDataException("Fix "+errors+" positions, see Library/MapChecks/courses.txt");
            Debug.Log("[Maps] All courses verified.");
        }
    }
}

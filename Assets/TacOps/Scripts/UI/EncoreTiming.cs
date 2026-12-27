using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TacOps.Contracts;
using TacOps.Combat;
using static TacOps.UI.EncoreUI;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        int _modalEscapeFrame=-1;
        public bool BlocksPause => HasModal || _modalEscapeFrame==Time.frameCount;
        RectTransform runHud, runPause, finishCard, compassPointer;
        internal RectTransform CircuitHud => runHud;
        internal void ShowCircuitBearing(bool show)
        {
            if(!compassPointer)return;
            var bearing=compassPointer.parent.gameObject;
            if(bearing.activeSelf!=show)bearing.SetActive(show);
        }
        TMP_Text runClock, runHint, gateTag, speedText, distanceText, deltaText, previousText;
        readonly Image[] sectors=new Image[EncoreCircuit.Count];
        Camera runCamera;
        int lastGate=-1, lastTick=-1;
        float flashAt;
        EncoreCircuit activeRace;

        void TickCircuit()
        {
            if(!TacOpsMatchSettings.IsCircuit || !home) return;
            var race=TacOpsGameLoop.Instance?.Circuit;
            if(!race)return;
            if(activeRace!=race)
            {
                if(runHud)Destroy(runHud.gameObject);
                if(runPause)Destroy(runPause.gameObject);
                if(finishCard)Destroy(finishCard.gameObject);
                runPause=finishCard=null;
                activeRace=race;
                BuildClock(race);
            }
            bool show=_currentState==GameState.Playing;
            if(runHud.gameObject.activeSelf!=show) runHud.gameObject.SetActive(show);
            if(_currentState==GameState.Paused && !_isSettingsOpen)
            {
                if(!runPause)BuildRest(race);
                if(!runPause.gameObject.activeSelf)runPause.gameObject.SetActive(true);
            }
            else if(runPause && runPause.gameObject.activeSelf) runPause.gameObject.SetActive(false);
            if(_currentState==GameState.Victory && race.Finished && !finishCard) BuildResults(race);
            if(!show || race.Finished)return;

            if(lastGate!=race.Passed)
            {
                lastGate=race.Passed;
                flashAt=race.Elapsed;
                gateTag.text=L("信标  ","GATE  ")+(lastGate+1).ToString("00")+" / 08";
                for(int j=0;j<sectors.Length;j++)sectors[j].color=j<lastGate?Gold:j==lastGate?Aqua:RGB(0x59727B,.69f);
                if(lastGate!=0)
                {
                    string delta=race.Previous==null ? "" : "    "+Delta(race.Times[lastGate-1]-race.Previous.splits[lastGate-1]);
                    deltaText.text=L("通过  ","SPLIT  ")+lastGate.ToString("00")+"    "+Clock(race.Times[lastGate-1])+delta;
                }
            }
            float since=race.Elapsed-flashAt;
            deltaText.alpha=lastGate==0 ? 0 : 1-Mathf.SmoothStep(0,1,(since-1.1f)/.5f);
            deltaText.rectTransform.anchoredPosition=new Vector2(560,-225+20*Mathf.Min(since*3,1));
            if(runHint.gameObject.activeSelf==race.Running) runHint.gameObject.SetActive(!race.Running);
            int tick=(int)(race.Elapsed*30);
            if(lastTick!=tick)
            {
                lastTick=tick;
                runClock.text=Clock(race.Elapsed);
                speedText.SetText("{0:1}  M/S",race.Speed);
                distanceText.SetText("{0:0} M",race.Distance);
            }
            if(runCamera)
            {
                Vector3 d=race.Guide-runCamera.transform.position; d.y=0;
                var f=runCamera.transform.forward;f.y=0;
                compassPointer.localRotation=Quaternion.Euler(0,0,-Vector3.SignedAngle(f,d,Vector3.up));
            }
        }

        void BuildClock(EncoreCircuit race)
        {
            runCamera=Camera.main;
            lastGate=lastTick=-1;
            runHud=Center(_titleScreen.Root.transform.parent,"Circuit HUD");
            runHud.SetSiblingIndex(_titleScreen.Root.transform.GetSiblingIndex());
            TacOpsHudController.FieldShade(runHud,"Timing contrast",new Vector2(.5f,1f),940,218,.86f);
            var top=Box(runHud,"Race clock",693,13,534,122,Color.clear);
            gateTag=Caption(top.transform,"",44,19,174,40,23,Frost);
            runClock=Caption(top.transform,"",133,6,350,78,53,Frost,End);
            speedText=Caption(top.transform,"",44,51,169,40,21,Soft);
            for(int i=0;i<8;i++)sectors[i]=Box(top.transform,"Split",45+i*55,95,49,4,Soft);
            previousText=Caption(runHud,"",590,118,740,44,20,Frost,Middle);
            previousText.text=race.Previous==null ? L("金牌   ","GOLD   ")+Clock(EncoreCircuit.Par(_selectedMapScene)):L("最佳   ","BEST   ")+Clock(race.Previous.time);
            deltaText=Caption(runHud,"",560,212,800,58,32,Gold,Middle);
            TacOpsHudController.FieldShade(runHud,"Distance contrast",new Vector2(.5f,0),746,240,.82f);
            var lower=Box(runHud,"Bearing",859,950,202,76,Color.clear);
            compassPointer=Center(lower.transform,"Heading",48,48);
            compassPointer.anchoredPosition=new Vector2(-54,0);
            var l=Box(compassPointer,"A",21,3,6,32,Aqua);
            l.rectTransform.localRotation=Quaternion.Euler(0,0,-29);
            var r=Box(compassPointer,"B",21,6,6,32,Aqua);
            r.rectTransform.localRotation=Quaternion.Euler(0,0,29);
            distanceText=Caption(lower.transform,"",73,0,119,76,33,Frost,Middle);
            runHint=Caption(runHud,"",410,885,1100,60,25,Frost,Middle);
            runHint.text=L("移动开始计时，沿蓝线穿过信标","Move to start    /    Follow the blue line through each gate");
        }

        RectTransform RunOverlay(string name,float w,float h)
        {
            var sheet=Rect(_titleScreen.Root.transform.parent,name,0,0,1,1);Fill(sheet);
            if(_controlsGuideRoot)sheet.SetSiblingIndex(_controlsGuideRoot.transform.GetSiblingIndex());
            var cover=Box(sheet,"Shade",0,0,1,1,RGB(0x050D19,.67f));
            Fill(cover.rectTransform);cover.raycastTarget=true;
            var frame=Center(sheet,"Report",w,h);
            Box(frame,"Backdrop",0,0,w,h,EncoreDesign.Panel);
            Resize(frame,Mathf.Min(1.21f,990f/h));
            EncoreDesign.Icon(frame,"crest",w-95,40,48,48,Gold);
            return frame;
        }

        void RunButton(Transform frame,string name,string label,float x,float y,float w,UnityEngine.Events.UnityAction clicked,bool main=false)
        {
            var slot=Box(frame,name,x,y,w,69,main?Gold:RGB(0x253949));
            Caption(slot.transform,label,0,0,w,69,27,main?Ink:Frost,Middle);
            Press(slot,clicked);
        }

        void BuildRest(EncoreCircuit race)
        {
            var frame=RunOverlay("Rest",720,480);
            runPause=(RectTransform)frame.parent;
            Caption(frame,L("信标竞速    /    已暂停","CIRCUIT    /    PAUSED"),46,36,570,54,29,Gold);
            Caption(frame,Clock(race.Elapsed),42,101,584,105,85,Frost);
            Caption(frame,Zone(region)+"   /   "+race.Passed+"  /  8",46,191,620,55,28,Soft);
            RunButton(frame,"Continue",L("继续","Continue"),46,280,304,OnResumeClicked,true);
            RunButton(frame,"Restart",L("重新开始","Restart"),369,280,304,OnRedeployClicked);
            RunButton(frame,"Settings",L("设置","Settings"),46,363,304,()=>{Destroy(runPause.gameObject);runPause=null;OnOpenSettingsClicked();});
            RunButton(frame,"Home",L("回到主菜单","Main menu"),369,363,304,OnReturnToTitleClicked);
        }

        static string Delta(float t)=>t.ToString("+0.000;-0.000;0.000")+" s";

        void BuildResults(EncoreCircuit race)
        {
            var frame=RunOverlay("Finish",872,850);
            finishCard=(RectTransform)frame.parent;
            Caption(frame,L("信标竞速     /     ","CIRCUIT     /     ")+Zone(region),50,35,690,54,30,Gold);
            Caption(frame,Clock(race.Elapsed),46,90,580,115,100,Frost);
            Caption(frame,race.Medal,688,92,122,115,110,Gold,End);
            Caption(frame,race.IsBest?L("新的个人最佳","NEW PERSONAL BEST"):L("已完成","FINISHED"),52,205,456,46,28,Aqua);
            Caption(frame,L("金牌目标  ","GOLD  ")+Clock(EncoreCircuit.Par(_selectedMapScene)),449,205,371,46,25,Soft,End);
            string[] titles={L("信标","GATE"),L("分段用时","LEG"),L("累计用时","SPLIT"),L("与上次最佳相比","VS BEST")};
            for(int j=0;j<4;j++) Caption(frame,titles[j],65+j*193,272,165,38,20,Soft,j==0?TextAlignmentOptions.MidlineLeft:End);
            for(int i=0;i<EncoreCircuit.Count;i++)
            {
                float y=316+49*i;
                if(i%2==0)Box(frame,"Row",49,y,774,48,RGB(0x192A38));
                Caption(frame,(i+1).ToString("00"),65,y,130,48,26,Gold);
                Caption(frame,Clock(race.Times[i]-(i>0?race.Times[i-1]:0)),258,y,165,48,25,Soft,End);
                Caption(frame,Clock(race.Times[i]),451,y,165,48,25,Frost,End);
                float dt=race.Times[i]-(race.Previous?.splits[i]??0);
                Caption(frame,race.Previous==null?"--":Delta(dt),644,y,165,48,24,dt<0?Aqua:Soft,End);
            }
            RunButton(frame,"Replay",L("再跑一圈","Run again"),49,739,377,OnRedeployClicked,true);
            RunButton(frame,"Home",L("回到主菜单","Main menu"),446,739,377,OnReturnToTitleClicked);
        }
    }
}

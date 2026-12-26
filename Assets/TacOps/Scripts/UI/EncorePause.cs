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
        RectTransform interruption;
        TMP_Text pauseMapName, pauseClock, pauseMode, pauseData, pauseCaption, swapCaption;
        TMP_Text[] destinations;
        TMP_Text[] pauseActions;
        int liveMap;

        void BuildPauseMenu()
        {
            var root=_pauseScreen.Root.transform;
            var card=root.Find("PauseCard");
            if(card)card.gameObject.SetActive(false);
            interruption=Center(root,"Interval",1014,592);
            var dim=Box(root,"Pause shade",0,0,1,1,RGB(0x060D10,.56f)).rectTransform;
            Fill(dim); dim.SetAsFirstSibling();
            Resize(interruption,1.15f);
            var frame=interruption;
            Box(frame,"Glass",0,0,1014,592,EncoreDesign.Panel);
            EncoreDesign.Icon(frame,"crest",48,41,58,40,Gold);
            pauseCaption=Caption(frame,"",121,33,447,57,23,Frost);
            pauseMapName=EncoreDesign.Fit(Caption(frame,"",46,97,562,89,64,Frost),64,39);
            pauseMode=Caption(frame,"",49,185,840,42,24,Soft);
            pauseClock=Caption(frame,"",622,94,340,85,47,Frost,End);
            Box(frame,"Line",49,241,916,1,RGB(0x3A4E5D));
            swapCaption=Caption(frame,"",50,257,383,39,21,Soft);
            pauseData=Caption(frame,"",402,253,561,44,20,Soft,End);
            destinations=new TMP_Text[3];
            for(int j=0;j<3;j++)
            {
                int i=j;
                var t=Box(frame,"Travel"+j,49+311*j,305,292,145,j==liveMap?Gold:Color.clear);
                var ph=Rect(t.transform,"Scene",0,0,292,142).gameObject.AddComponent<RawImage>();
                ph.texture=views[j,weather];ph.raycastTarget=false;
                ph.uvRect=new Rect(0,.07f,1,.86f);
                Shade(ph.transform,false,RGB(0x030910,0),RGB(0x030910,.97f),.45f,.09f);
                destinations[j]=Caption(t.transform,"",17,92,267,46,23,i==liveMap?Gold:Frost);
                Press(t,()=>SelectMapFromPause(TacOpsMapCatalog.AllMaps[i].SceneName));
            }
            pauseActions=new TMP_Text[5];
            UnityEngine.Events.UnityAction[] actions={OnResumeClicked,OnOpenSettingsClicked,()=>SetControlsGuideOpen(true),OnRedeployClicked,OnReturnToTitleClicked};
            for(int j=0;j<5;j++)
            {
                var key=Box(frame,"PauseChoice"+j,49+j*185,478,175,67,j==0?Gold:Color.clear);
                pauseActions[j]=Caption(key.transform,"",0,0,175,67,24,j==0?Ink:Frost,Middle);
                Press(key,actions[j]);
            }
        }

        void RefreshIntermission()
        {
            if(_currentState!=GameState.Paused || TacOpsMatchSettings.IsCircuit || !home) return;
            var loop=TacOpsGameLoop.Instance;
            if(!loop)return;
            liveMap=TacOpsMapCatalog.IsBreachHouse(loop.CurrentMapSceneName)?0:TacOpsMapCatalog.IsHarborDepot(loop.CurrentMapSceneName)?1:2;
            if(!interruption)BuildPauseMenu();
            pauseCaption.text=L("游戏暂停","PAUSED");
            bool clear=TacOpsMatchSettings.IsKillhouseClearMode;
            pauseMode.text=(clear?L("计时清剿","Timed clear"):L("自由乱斗","Free-for-all"))+"     /     "+
                TacOpsLoc.GetDifficultyName(TacOpsMatchSettings.Difficulty)+"     /     "+
                (TacOpsMatchSettings.IsFullArsenalUnlocked?L("全部开放","Full arsenal"):L("经济模式","Economy"));
            pauseMapName.text=Zone(liveMap);
            pauseClock.text=clear && loop.KillhouseClearDirector ? Clock(loop.KillhouseClearDirector.NetTimeSeconds):Clock(loop.CurrentStats.ElapsedSeconds).Substring(0,5);
            pauseData.text=clear && loop.KillhouseClearDirector?
                L("剩余目标   ","REMAINING   ")+loop.KillhouseClearDirector.HostilesRemaining+" / "+loop.KillhouseClearDirector.HostilesTotal :
                L("排名   #","RANK  #")+_latestFfa.PlayerRank+"     /     "+_latestFfa.Kills+" K     "+_latestFfa.Deaths+" D     /     $"+_latestFfa.Credits;
            swapCaption.text=L("切换地图将开始新的一局","Change map to start a new round");
            for(int j=0;j<3;j++)destinations[j].text=Zone(j);
            pauseActions[0].text=L("继续","Continue");
            pauseActions[1].text=L("设置","Settings");
            pauseActions[2].text=L("操作说明","Controls");
            pauseActions[3].text=L("重新开始","Restart");
            pauseActions[4].text=L("主菜单","Main menu");
        }
    }
}

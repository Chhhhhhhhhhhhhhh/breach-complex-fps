using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TacOps.Contracts;
using static TacOps.UI.EncoreUI;
using static TacOps.UI.EncoreDesign;

namespace TacOps.UI
{
    public sealed partial class TacOpsHudController
    {
        int lastLeader=-1;
        TMP_Text positionLabel, counter, creditLabel, timer;
        CanvasGroup scoreGroup;

        // Keep the clock centered even when the player's rank changes from 9 to 10.
        void MountScore()
        {
            var p=(RectTransform)_ffaTopBarRoot.transform;
            p.anchorMin=p.anchorMax=p.pivot=new Vector2(.5f,1);
            p.anchoredPosition=Vector2.zero;
            p.sizeDelta=new Vector2(424,70);
            p.GetComponent<Image>().enabled=false;
            p.Find("LeftAccent")?.gameObject.SetActive(false);
            _ffaTopBarText.gameObject.SetActive(false);
            var font=_ffaTopBarText.font;
            FieldShade(p,"Time contrast",new Vector2(.5f,1),620,132,.72f);
            positionLabel=Fit(Type(p,font,"",2,22,117,48,30,Gold,TextAlignmentOptions.MidlineRight),30,22);
            counter=Fit(Type(p,font,"",304,22,118,48,29,Frost),29,21);
            timer=Fit(Type(p,font,"",143,18,138,56,39,Frost,TextAlignmentOptions.Midline),39,25);
            scoreGroup=EnsureNonBlockingCanvasGroup(p.gameObject);
            Box(p,"Rank separator",138,34,2,24,RGB(0xFFFFFF,.36f));
            Box(p,"Goal separator",285,34,2,24,RGB(0xFFFFFF,.36f));
            creditLabel=Type(p,font,"",0,0,162,32,24,Gold,TextAlignmentOptions.Midline);
            var a=creditLabel.rectTransform;
            a.SetParent(_hudRootGroup.transform,false);
            a.anchorMin=a.anchorMax=a.pivot=Vector2.up;
            a.anchoredPosition=new Vector2(42,-218);
        }

        internal void PracticeScore(TacOps.Combat.FiringRange range)
        {
            if (!positionLabel || !range) return;
            positionLabel.text = $"{range.Hits}<size=80%> / {range.Shots}</size>";
            positionLabel.color = Gold;
            timer.text = range.Shots == 0 ? "—" : (range.Hits * 100f / range.Shots).ToString("0.#") + "%";
            timer.color = Frost;
            counter.text = range.Distance > 0 ? range.Distance.ToString("0.0") + " m" : "— m";
            creditLabel.gameObject.SetActive(false);
        }

        void UpdateScore(int credits,int kills,int goal,int rank,int participants,int seconds)
        {
            if(!positionLabel) MountScore();
            if (TacOpsMatchSettings.InRange)
            {
                var loop = TacOps.Combat.TacOpsGameLoop.Instance;
                if (loop) PracticeScore(loop.GetComponent<TacOps.Combat.FiringRange>());
                return;
            }
            lastLeader=_ffaState.LeaderKills;
            bool solo=participants<=1;
            positionLabel.text=solo?L("练习","SOLO"):$"#{rank}<size=68%><color=#CBD4D9> / {participants}</color></size>";
            positionLabel.color=rank==1 && !solo ? Gold : Frost;
            counter.text=goal>0 && !solo ? $"{kills} <size=77%><color=#CBD4D9>/ {goal}</color></size>" : L("击杀  ","KILLS  ")+kills;
            if(LanRoom.Teams)
            {
                positionLabel.text=L("我方  ","TEAM  ")+LanRoom.Current.PlayersScore;
                positionLabel.color=Gold;
                counter.text="AI  "+LanRoom.Current.BotsScore;
            }
            timer.text=seconds>=0 ? FormatMatchClock(seconds) : L("不限时","OPEN");
            timer.color=seconds>=0 && seconds<=30 ? RGB(0xFF9568) : Frost;
            creditLabel.text="$"+credits;
            creditLabel.gameObject.SetActive(!TacOpsMatchSettings.IsFullArsenalUnlocked);
        }

        void ScaleCornerDisplays()
        {
            if(!_hudRootGroup)return;
            var scaler=_hudRootGroup.GetComponentInParent<CanvasScaler>(true);
            if(scaler)scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
        }
    }
}

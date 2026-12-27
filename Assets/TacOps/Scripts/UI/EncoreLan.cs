using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TacOps.Contracts;
using TacOps.Core;
using static TacOps.UI.EncoreUI;
using static TacOps.UI.EncoreDesign;
using Match = TacOps.Contracts.TacOpsMatchSettings;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        RectTransform lanPanel;
        TMP_Text lanLink, lanIp, lanCode;
        List<string> lanIps;
        LanMode format=LanMode.Mixed;
        string typedIp="",typedCode="",lastStatus;
        int adapter,lanBots,lanFocus,lanKey=-1;
        bool choosing,joining;

        void LanNav(Transform top)
        {
            var item=Box(top,"LAN play",879,14,219,60,RGB(0x182627,.90f));
            Icon(item.transform,"world",18,17,26,26,Gold);
            lanLink=Fit(Caption(item.transform,"",58,0,143,60,22,Gold),22);
            Press(item,OpenLan);
        }

        void OpenLan()
        {
            if (pending || HasModal || LanRoom.Current) return;
            choosing=true; joining=RangeSelected;lanFocus=0;adapter=0;
            lanBots=Mathf.Clamp(Match.BotCount>0?Match.BotCount:6,1,LanRoom.MaxBots);
            lanIps=LanRoom.Addresses();
            LanRoom.Notice=null;
            RedrawLan();
        }

        string FormatName(LanMode f)=>f==LanMode.Duel?L("纯真人乱斗","Players only"):
            f==LanMode.Mixed?L("人机混战","Mixed FFA"):L("组队打人机","Co-op vs AI");

        void ClearLan()
        {
            if(lanPanel){lanPanel.gameObject.SetActive(false); Destroy(lanPanel.gameObject);}
            lanPanel=null;
        }
        void CloseLan()
        {
            var r=LanRoom.Current;
            if(r && LanRoom.Playing){r.ToggleMenu();return;}
            if(r)r.Leave();
            LanRoom.Notice=null;choosing=false;ClearLan();
        }
        void LanAction()
        {
            if(LanRoom.Current){LanRoom.Current.Begin();return;}
            if(joining)
            {
                if(!int.TryParse(typedCode,out int pin))pin=0;
                LanRoom.Open(false,typedIp,pin,LanMode.Duel,region,EncoreWeather.Preview,0);
            }
            else if(!RangeSelected) LanRoom.Open(true,lanIps[adapter],Random.Range(1000,10000),format,region,EncoreWeather.Preview,lanBots);
            RedrawLan();
        }

        void RedrawLan()
        {
            ClearLan();
            var r=LanRoom.Current;
            bool game=LanRoom.Menu;
            float height=game?384:628;
            lanPanel=Center(_titleScreen.Root.transform.parent,"LAN",1020,height);
            var bg=Box(lanPanel,"Scrim",-3200,-1800,7400,4300,RGB(0x02070A,.78f));
            bg.raycastTarget=true;
            Box(lanPanel,"Plate",0,0,1020,height,Panel).raycastTarget=true;
            Box(lanPanel,"Accent",0,0,104,5,Gold);
            Icon(lanPanel,"world",52,49,38,38,Gold);
            string title=game?L("正在联机","Match in progress"):
                !r && RangeSelected?L("加入房间","Join a room"):L("局域网联机","LAN play");
            Caption(lanPanel,title,110,31,580,73,41,Frost);
            Button Action(string text,float x,float y,float w,float h,UnityEngine.Events.UnityAction fn,bool primary=false,bool active=false)
            {
                var a=Box(lanPanel,"Action",x,y,w,h,primary?Gold:active?RGB(0x293F39):RGB(0x1B2A30));
                if(active)Box(a.transform,"Line",0,h-3,w,3,Gold);
                Fit(Caption(a.transform,text,12,0,w-24,h,primary?28:23,primary?Ink:active?Gold:Frost,Middle),primary?28:23,17);
                return Press(a,fn);
            }
            void TextLine(string t,float y,Color c)=>Fit(Caption(lanPanel,t,53,y,916,50,23,c),23,17);
            if(game)
            {
                TextLine(Zone(r.Map)+"     /     "+FormatName(r.Mode)+"     /     "+r.Label(r.Local),129,Soft);
                TextLine(r.Host?L("离开将关闭房间，所有人都会断开。","Leaving will disconnect all players."):
                    L("菜单打开时对局仍在继续。","The match continues while this menu is open."),177,Soft);
                Action(r.Host?L("解散房间","End session"):L("离开对局","Leave match"),52,260,437,75,()=>r.Leave());
                Action(L("继续游戏","Resume"),510,260,458,75,CloseLan,true);
                return;
            }
            Action(L("返回","Back"),818,40,150,57,CloseLan);
            if(r)
            {
                if(r.Phase==LanPhase.Connecting || r.Phase==LanPhase.Loading)
                {
                    Caption(lanPanel,r.Phase==LanPhase.Connecting?L("正在连接房主…","Connecting…"):L("正在等待所有玩家载入…","Waiting for all players…"),52,245,916,89,43,Gold,Middle);
                    TextLine(r.Phase==LanPhase.Connecting?r.Address:Zone(r.Map),512,Soft);
                    return;
                }
                TextLine(Zone(r.Map)+"     /     "+FormatName(r.Mode)+(r.Bots>0?"     /     AI × "+r.Bots:""),128,Soft);
                Caption(lanPanel,r.Address,50,182,473,85,51,Frost);
                Caption(lanPanel,r.Code.ToString("D4"),545,182,175,85,51,Gold);
                Action(L("复制邀请","Copy invite"),735,191,233,66,()=>GUIUtility.systemCopyBuffer=r.JoinText);
                Caption(lanPanel,L("房主地址","Host IP"),53,259,460,50,23,Soft);
                Caption(lanPanel,L("房间码","Code"),545,259,225,50,23,Soft);
                for(int i=0;i<4;i++)
                {
                    float x=52+i*232;
                    Box(lanPanel,"Player slot",x,341,219,92,RGB(0x1B2A30));
                    if(r.Here(i))Box(lanPanel,"Online",x,341,4,92,i==r.Local?Gold:Aqua);
                    Caption(lanPanel,r.Here(i)?r.Label(i)+(i==r.Local?L("   你","   YOU"):i==0?L("   房主","   HOST"):""):"—",
                        x,341,219,92,25,i==r.Local?Gold:Soft,Middle);
                }
                TextLine(r.Host?(r.Count<2?L("请把房主地址和房间码发给朋友","Share the host IP and code with friends"):
                    L("已连接  ","Connected  ")+r.Count+" / 4"):L("等待房主开始","Waiting for host"),517,Soft);
                if(r.Host && r.Count>=2)Action(L("开始对局","Deploy"),635,501,333,82,LanAction,true);
                return;
            }
            if(RangeSelected)
            {
                joining=true;
                TextLine(L("靶场仅限单人。要创建房间，请返回主菜单切换地图。","The range is solo only. Select another map to host a room."),141,Soft);
            }
            else
            {
                Action(L("创建房间","Host"),52,132,449,63,()=>{joining=false;LanRoom.Notice=null;RedrawLan();},false,!joining);
                Action(L("加入房间","Join"),519,132,449,63,()=>{joining=true;LanRoom.Notice=null;RedrawLan();},false,joining);
            }
            if(!joining)
            {
                for(int j=0;j<3;j++)
                {
                    var f=(LanMode)j;
                    Action(FormatName(f),52+j*310,233,296,77,()=>{format=f;RedrawLan();},false,format==f);
                }
                string goal=Match.FfaKillTarget>0?Match.FfaKillTarget+L(" 杀"," kills"):
                   (Match.FfaTimeLimitSeconds==0?L("25 杀","25 kills"):L("不限击杀","No kill limit"));
                string limit=Match.FfaTimeLimitSeconds>0?FormatTime(Match.FfaTimeLimitSeconds):L("不限时","No timer");
                TextLine(Zone(region)+"     /     "+goal+"     /     "+limit+(format==LanMode.Duel?"":"     /     "+values[0].text),330,Soft);
                Action(L("本机   ","IP   ")+lanIps[adapter]+(lanIps.Count>1?"    ›":""),52,397,503,66,()=>{adapter=(adapter+1)%lanIps.Count;RedrawLan();});
                if(format!=LanMode.Duel)
                {
                    Action("−",589,397,70,66,()=>{lanBots=Mathf.Max(1,lanBots-1);RedrawLan();});
                    Caption(lanPanel,"AI    "+lanBots,660,397,234,66,26,Frost,Middle);
                    Action("+",898,397,70,66,()=>{lanBots=Mathf.Min(LanRoom.MaxBots,lanBots+1);RedrawLan();});
                }
            }
            else
            {
                Caption(lanPanel,L("房主地址","Host IP"),52,248,561,48,22,Soft);
                Caption(lanPanel,L("四位房间码","4-digit code"),649,248,315,48,22,Soft);
                var addr=Box(lanPanel,"IP",52,304,570,90,RGB(0x1B2A30));
                var pin=Box(lanPanel,"Code",649,304,319,90,RGB(0x1B2A30));
                Press(addr,()=>{lanFocus=0;RefreshEntry();});
                Press(pin,()=>{lanFocus=1;RefreshEntry();});
                lanIp=Caption(addr.transform,"",24,0,530,90,38,Frost);
                lanCode=Caption(pin.transform,"",24,0,285,90,38,Frost);
                RefreshEntry();
                TextLine(L("Tab   切换输入框       Ctrl + V   粘贴邀请","Tab   Switch fields        Ctrl + V   Paste invite"),410,Soft);
            }
            string note=joining?"v"+Application.version+L("    请使用相同的游戏版本","    Use the same game version"):
                TacOpsMapCatalog.IsDistrict(_selectedMapScene)?L("2–4 人    /    所有玩家均需安装新地图","2–4 players    /    All players need the new maps"):
                L("2–4 人    /    沿用主菜单地图和规则","2–4 players    /    Main menu map and limits");
            Fit(Caption(lanPanel,LanRoom.Notice??note,52,508,560,62,21,LanRoom.Notice==null?Soft:RGB(0xFF986E)),21,15);
            Action(joining?L("连接","Connect"):L("创建","Create"),635,501,333,82,LanAction,true);
        }

        void RefreshEntry()
        {
            if(!lanIp || !lanCode)return;
            lanIp.text=typedIp+(lanFocus==0?"|":"");
            lanCode.text=typedCode+(lanFocus==1?"|":"");
            lanIp.color=lanFocus==0?Gold:Frost;
            lanCode.color=lanFocus==1?Gold:Frost;
        }
        void TypeLan(Keyboard k)
        {
            if(k.tabKey.wasPressedThisFrame)lanFocus=1-lanFocus;
            else if(k.ctrlKey.isPressed && k.vKey.wasPressedThisFrame)
            {
                string raw=GUIUtility.systemCopyBuffer.Trim();
                if(raw.Length>64)return;
                int at=raw.IndexOf('@');
                if(at>0)
                {
                    if(raw.Substring(at+1)!=Application.version)
                    {
                        LanRoom.Notice=L("邀请版本不同，请双方在主菜单检查更新","Different versions. Check for updates on both PCs.");
                        return;
                    }
                    raw=raw.Substring(0,at);
                }
                LanRoom.Notice=null;
                var parts=raw.Split(':');
                if(parts.Length==2 || lanFocus==0)
                {
                    if(!LanRoom.IsLocalIP(parts[0]))return;
                    typedIp=parts[0];lanFocus=1;
                }
                if(lanFocus==1 && (parts.Length==2 || raw.Length==4))
                {
                    string pin=parts[parts.Length-1];
                    if(pin.Length==4 && int.TryParse(pin,out int n) && n>=1000)typedCode=pin;
                }
            }
            else if(k.backspaceKey.wasPressedThisFrame || k.deleteKey.wasPressedThisFrame)
            {
                bool clear=k.ctrlKey.isPressed || k.deleteKey.wasPressedThisFrame;
                if(lanFocus==0)typedIp=clear?"":typedIp.Substring(0,Mathf.Max(0,typedIp.Length-1));
                else typedCode=clear?"":typedCode.Substring(0,Mathf.Max(0,typedCode.Length-1));
            }
            else
            {
                bool dot=k.periodKey.wasPressedThisFrame || k.numpadPeriodKey.wasPressedThisFrame;
                int n=k.digit0Key.wasPressedThisFrame || k.numpad0Key.wasPressedThisFrame?0:-1;
                for(int i=0;i<9;i++)
                    if(k[(Key)((int)Key.Digit1+i)].wasPressedThisFrame ||
                       k[(Key)((int)Key.Numpad1+i)].wasPressedThisFrame)n=i+1;
                if(!dot && n<0)return;
                if(lanFocus==0 && typedIp.Length<15)typedIp+=dot?".":n.ToString();
                else if(lanFocus==1 && n>=0 && typedCode.Length<4)typedCode+=n.ToString();
            }
            RefreshEntry();
        }
        readonly TMP_Text[] teamTags=new TMP_Text[LanRoom.Humans];
        void TrackAllies()
        {
            Camera cam=LanRoom.Teams && LanRoom.Playing && !LanRoom.Menu?Camera.main:null;
            for(int i=0;i<teamTags.Length;i++)
            {
                var tag=teamTags[i];
                if(cam && LanRoom.Current.Ally(i,out var pos))
                {
                    if(!tag)
                    {
                        tag=teamTags[i]=Caption(_titleScreen.Root.transform.parent,LanRoom.Current.Label(i),0,0,90,32,21,Aqua,Middle);
                        tag.outlineWidth=.15f;
                        tag.outlineColor=new Color32(6,24,30,255);
                        tag.rectTransform.pivot=new Vector2(.5f,0);
                        tag.rectTransform.anchoredPosition=Vector2.zero;
                    }
                    Vector3 uv=cam.WorldToViewportPoint(pos);
                    if(uv.z>0 && uv.x>.01f && uv.x<.99f && uv.y>.01f && uv.y<.98f)
                    {
                        tag.rectTransform.anchorMin=tag.rectTransform.anchorMax=new Vector2(uv.x,uv.y);
                        tag.enabled=true;
                        continue;
                    }
                }
                if(tag)tag.enabled=false;
            }
        }
        bool TickLan(Keyboard kb)
        {
            var r=LanRoom.Current;
            TrackAllies();
            if(LanRoom.InRound)
            {
                choosing=false;
                if(!LanRoom.Menu)
                {
                    if(lanPanel)ClearLan();
                    lanKey=-1;
                    return false;
                }
                Cursor.lockState=CursorLockMode.None;
                Cursor.visible=true;
            }
            else if(!r && !choosing && (LanRoom.Notice==null || _currentState!=GameState.Title)){if(lanPanel)ClearLan();return false;}
            else if(!r && !choosing)
            {
                string message=LanRoom.Notice;
                OpenLan();LanRoom.Notice=message;
            }
            int key=r ? ((int)r.Phase+1)*100+(LanRoom.Menu?20:0):0;
            if(r)for(int i=0;i<LanRoom.Humans;i++)if(r.Here(i))key+=1<<i;
            if(!lanPanel || key!=lanKey || lastStatus!=LanRoom.Notice)
            {
                RedrawLan();lanKey=key;lastStatus=LanRoom.Notice;
            }
            if(kb==null || LanRoom.Playing)return true;
            if(kb.escapeKey.wasPressedThisFrame)CloseLan();
            else if(kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)LanAction();
            else if(!r && joining)TypeLan(kb);
            return true;
        }
    }
}

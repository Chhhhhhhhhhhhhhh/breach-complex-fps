using System;
using System.Collections;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using TacOps.Contracts;
using TacOps.Updates;
using static TacOps.UI.EncoreUI;
using static TacOps.UI.EncoreDesign;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        enum CheckState { Idle, Checking, Current, Offline, Invalid, Available, LaunchFailed }
        static EncoreRelease offered;
        static bool checkedThisSession, dismissedUpdate, signalledBoot;
        CheckState checkState;
        RectTransform updatePanel;
        TMP_Text updateLink, updateTitle, updateDetail, updateStatus, updateActionText;
        UnityEngine.UI.Button updateAction;
        bool launchingUpdate;

        void UpdateNav(Transform top)
        {
            var link=Box(top,"Updates",453,14,355,60,Color.clear);
            updateLink=Fit(Caption(link.transform,"",16,0,323,60,21,Soft,Middle),21,17);
            Press(link,OpenUpdates);
            if(offered!=null)checkState=CheckState.Available;
            RefreshUpdateLink();
            StartCoroutine(MenuReady());
        }

        IEnumerator MenuReady()
        {
            // Only a fully initialized title can acknowledge a trial installation.
            while(!home || !home.gameObject.activeInHierarchy || _currentState!=GameState.Title ||
                  _titleScreen==null || _titleScreen.Alpha<.95f) yield return null;
            yield return null;
            if(!signalledBoot && !Application.isEditor)
            {
                signalledBoot=true;
                AcknowledgeBoot();
            }
            if(checkedThisSession || Application.isEditor || Application.isBatchMode) yield break;
            yield return new WaitForSecondsRealtime(1.5f);
            if(!checkedThisSession && !LanRoom.Current && !pending) yield return CheckRelease();
        }

        static void AcknowledgeBoot()
        {
            string[] args=Environment.GetCommandLineArgs();
            int key=Array.IndexOf(args,"-encoreTrial");
            if(key<0 || key+1>=args.Length || !Guid.TryParseExact(args[key+1],"N",out var nonce))return;
            try
            {
                var work=new DirectoryInfo(Path.Combine(Application.dataPath,"..",EncoreRelease.Work));
                if(!work.Exists || (work.Attributes & FileAttributes.ReparsePoint)!=0)return;
                using(var s=new FileStream(Path.Combine(work.FullName,nonce.ToString("N")+".ready"),
                    FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var w=new StreamWriter(s)) w.Write(Application.version);
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
        }

        void RefreshUpdateLink()
        {
            if(!updateLink)return;
            updateLink.text=offered==null?"v"+Application.version+L("    检查更新","    Check for updates"):
                L("发现新版本    v","Update available    v")+offered.version;
            updateLink.color=offered==null?Soft:Gold;
        }

        IEnumerator CheckRelease()
        {
            if(checkState==CheckState.Checking)yield break;
            checkedThisSession=true;
            checkState=CheckState.Checking;
            ShowUpdateState();
            using(var request=UnityWebRequest.Get(EncoreRelease.Feed))
            {
                request.timeout=10;
                request.redirectLimit=5;
                request.SetRequestHeader("Cache-Control","no-cache");
                yield return request.SendWebRequest();
                if(request.result!=UnityWebRequest.Result.Success)
                    checkState=CheckState.Offline;
                else
                {
                    try
                    {
                        var data=EncoreRelease.Read(request.downloadHandler.data);
                        offered=data.NewerThan(Application.version)?data:null;
                        checkState=offered==null?CheckState.Current:CheckState.Available;
                    }
                    catch(Exception) { checkState=CheckState.Invalid; }
                }
            }
            RefreshUpdateLink();
            ShowUpdateState();
        }

        bool TickUpdatePanel(Keyboard kb)
        {
            if(!updatePanel && offered!=null && !dismissedUpdate && _currentState==GameState.Title &&
               home && home.gameObject.activeInHierarchy && _titleScreen.Alpha>.98f &&
               !pending && !HasModal && !choosing && !LanRoom.Current && LanRoom.Notice==null) OpenUpdates();
            if(!updatePanel)return false;
            if(!launchingUpdate && kb!=null && kb.escapeKey.wasPressedThisFrame)
            {
                _modalEscapeFrame=Time.frameCount;
                CloseUpdates();
            }
            return true;
        }

        void OpenUpdates()
        {
            if(HasModal || pending || choosing || LanRoom.Current || _currentState!=GameState.Title)return;
            updatePanel=Center(_titleScreen.Root.transform.parent,"Updates",846,488);
            Box(updatePanel,"Scrim",-3000,-2000,7400,5000,RGB(0x02070A,.77f)).raycastTarget=true;
            Box(updatePanel,"Panel",0,0,846,488,Panel).raycastTarget=true;
            Box(updatePanel,"Accent",0,0,96,5,Gold);
            updateTitle=Fit(Caption(updatePanel,"",52,36,742,70,42,Frost),42,30);
            updateStatus=Fit(Caption(updatePanel,"",54,112,740,40,23,Gold),23,17);
            Box(updatePanel,"Separator",54,177,738,1,Rule);
            updateDetail=Caption(updatePanel,"",54,199,738,128,24,Frost);
            updateDetail.textWrappingMode=TextWrappingModes.Normal;
            updateDetail.overflowMode=TextOverflowModes.Ellipsis;
            updateDetail.richText=false;
            var later=Box(updatePanel,"Later",54,363,271,74,RGB(0x1B2A30));
            Caption(later.transform,L("返回","Back"),0,0,271,74,24,Frost,Middle);
            Press(later,CloseUpdates);
            var action=Box(updatePanel,"Action",345,363,447,74,Gold);
            updateActionText=Fit(Caption(action.transform,"",15,0,417,74,26,Ink,Middle),26,19);
            updateAction=Press(action,UpdateNow);
            if(offered==null && checkState!=CheckState.Checking) StartCoroutine(CheckRelease());
            else ShowUpdateState();
        }

        void CloseUpdates()
        {
            if(launchingUpdate || !updatePanel)return;
            dismissedUpdate=true;
            updatePanel.gameObject.SetActive(false);
            Destroy(updatePanel.gameObject);
            updatePanel=null;
        }

        void ShowUpdateState()
        {
            if(!updatePanel)return;
            bool available=offered!=null;
            updateTitle.text=available?L("发现新版本","Update available"):L("游戏更新","Game updates");
            updateStatus.text=L("当前版本    v","Installed    v")+Application.version;
            updateAction.interactable=checkState!=CheckState.Checking && !launchingUpdate;
            updateActionText.text=available?L("更新并重启","Update and restart"):L("重新检查","Check again");
            if(available)
            {
                bool delta=offered.previous==Application.version && offered.estimate>0;
                long size=delta?offered.estimate:offered.bytes;
                updateStatus.text="v"+Application.version+"     →     v"+offered.version+
                    (delta?L("        预计下载  ","        Estimated  "):L("        完整包  ","        Full size  "))+
                    (size/1048576d).ToString("0.0")+" MB";
                updateDetail.text=L(offered.zh,offered.en);
            }
            switch(checkState)
            {
                case CheckState.Checking:
                    updateActionText.text=L("检查中…","Checking…");
                    updateDetail.text=L("正在检查最新版本，可返回继续游戏。","Checking for updates. You can return to the game.");break;
                case CheckState.Current:
                    updateDetail.text=L("已是最新版本。","Your game is up to date.");
                    updateActionText.text=L("继续游戏","Return to game");break;
                case CheckState.Offline:
                    updateDetail.text=L("暂时无法连接更新服务。你可以继续离线游戏。","Update service unavailable. Offline play is still available.");break;
                case CheckState.Invalid:
                    updateDetail.text=L("版本信息未通过校验，已停止更新。","Update information could not be verified.");break;
                case CheckState.LaunchFailed:
                    updateDetail.text=L("更新器无法启动，请检查游戏目录中的 EncoreUpdate.exe。","Check that EncoreUpdate.exe is in the game folder.");break;
            }
        }

        void UpdateNow()
        {
            if(launchingUpdate || Application.isEditor || LanRoom.Current || pending)return;
            if(checkState==CheckState.Current){CloseUpdates();return;}
            if(offered==null){StartCoroutine(CheckRelease());return;}
            try
            {
                string root=Directory.GetParent(Application.dataPath).FullName;
                string tool=Path.Combine(root,EncoreRelease.Tool);
                if((File.GetAttributes(tool)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                using(var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                    FileName=tool,WorkingDirectory=root,UseShellExecute=false,
                    Arguments="--install "+offered.version+" "+L("zh","en")
                }))
                    if(process==null)throw new IOException();
                launchingUpdate=true;
                OnQuitClicked();
            }
            catch(Exception) {launchingUpdate=false;checkState=CheckState.LaunchFailed;ShowUpdateState();}
        }
    }
}

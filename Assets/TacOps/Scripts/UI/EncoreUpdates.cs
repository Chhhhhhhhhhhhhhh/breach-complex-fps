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
using Process = System.Diagnostics.Process;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        const string AutoCheckKey="Encore.Updates.AutoCheck";
        enum CheckState { Idle, Checking, Current, Ahead, Offline, Invalid, Available, LaunchFailed, Restored }
        static EncoreRelease offered;
        static byte[] signedOffer;
        static EncoreDownload download;
        static bool checkedThisSession, dismissedUpdate, signalledBoot, needsVerification;
        CheckState checkState;
        UnityWebRequest automaticRequest;
        RectTransform updatePanel;
        TMP_Text updateLink, updateTitle, updateDetail, updateStatus, updateActionText, laterText;
        TMP_Text transferLabel, transferValue, autoLabel, autoValue;
        Image progressTrack, progressBar, switchTrack, switchKnob;
        Button updateAction, laterButton;
        bool launchingUpdate;
        float nextUpdatePaint, restartAt;
        static bool AutoCheck => PlayerPrefs.GetInt(AutoCheckKey,1)!=0;
        static string GameFolder => Directory.GetParent(Application.dataPath).FullName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetUpdateSession()
        {
            checkedThisSession=dismissedUpdate=signalledBoot=needsVerification=false;
            offered=null;
            signedOffer=null;
            download=null;
        }

        void UpdateNav(Transform top)
        {
            var link=Box(top,"Updates",453,14,355,60,Color.clear);
            updateLink=Fit(Caption(link.transform,"",10,0,335,60,21,Soft,Middle),21,16);
            Press(link,OpenUpdates);
            var card=_settingsScreen.Root.transform.Find("SettingsCard");
            if(card)
            {
                var setting=Box(card,"AutomaticUpdates",327,19,314,40,Color.clear);
                autoLabel=Fit(Caption(setting.transform,"",4,0,198,40,17,Frost,End),17,14);
                autoValue=Caption(setting.transform,"",208,0,43,40,16,Gold,Middle);
                switchTrack=Box(setting.transform,"Track",259,9,48,22,Gold);
                switchKnob=Box(switchTrack.transform,"Knob",29,3,16,16,Ink);
                Press(setting,ToggleAutomaticUpdates);
                RefreshAutoSwitch();
            }
            if(offered!=null)checkState=CheckState.Available;
            else if(signedOffer!=null)checkState=CheckState.Current;
            RefreshUpdateLink();
            StartCoroutine(MenuReady());
        }

        void ToggleAutomaticUpdates()
        {
            bool enabledNow=!AutoCheck;
            PlayerPrefs.SetInt(AutoCheckKey,enabledNow?1:0);
            PlayerPrefs.Save();
            if(!enabledNow)
            {
                dismissedUpdate=true;
                automaticRequest?.Abort();
            }
            RefreshAutoSwitch();
            if(enabledNow && !checkedThisSession && !Application.isEditor && !Application.isBatchMode &&
                _currentState==GameState.Title && !LanRoom.Current)StartCoroutine(CheckRelease(true));
        }

        void RefreshAutoSwitch()
        {
            if(!autoLabel)return;
            bool on=AutoCheck;
            autoLabel.text=L("自动检查更新","Auto-check for updates");
            autoValue.text=on?L("开","On"):L("关","Off");
            autoValue.color=on?Gold:Soft;
            switchTrack.color=on?Gold:RGB(0x40525B);
            switchKnob.color=on?Ink:Frost;
            switchKnob.rectTransform.anchoredPosition=new Vector2(on?29:3,-3);
        }

        IEnumerator MenuReady()
        {
            while(!home || !home.gameObject.activeInHierarchy || _currentState!=GameState.Title ||
                  _titleScreen==null || _titleScreen.Alpha<.95f)yield return null;
            yield return null;
            if(!signalledBoot && !Application.isEditor)
            {
                signalledBoot=true;
                AcknowledgeBoot();
                string[] args=Environment.GetCommandLineArgs();
                if(Array.IndexOf(args,"-encoreTrial")>=0 || Array.IndexOf(args,"-encoreRollback")>=0)
                    StartCoroutine(CleanRunner());
                if(Array.IndexOf(args,"-encoreRollback")>=0)
                {
                    checkedThisSession=true;
                    checkState=CheckState.Restored;
                    ShowUpdatesPanel();
                    yield break;
                }
            }
            if(checkedThisSession || Application.isEditor || Application.isBatchMode)yield break;
            yield return new WaitForSecondsRealtime(1.5f);
            if(AutoCheck && !checkedThisSession && !LanRoom.Current && !pending &&
               _currentState==GameState.Title)yield return CheckRelease(true);
        }

        static IEnumerator CleanRunner()
        {
            for(int i=0;i<30;i++)
            {
                yield return new WaitForSecondsRealtime(1);
                bool done=false;
                try
                {
                    string work=Transfer.Safe(GameFolder,EncoreRelease.Work);
                    if(File.Exists(Transfer.Safe(work,"active.lock")))continue;
                    Transfer.Remove(Transfer.Safe(work,"runner.exe"));
                    done=true;
                }
                catch(IOException){}
                catch(UnauthorizedAccessException){}
                if(done)yield break;
            }
        }

        static void AcknowledgeBoot()
        {
            string[] args=Environment.GetCommandLineArgs();
            int key=Array.IndexOf(args,"-encoreTrial");
            if(key<0 || key+1>=args.Length || !Guid.TryParseExact(args[key+1],"N",out var nonce))return;
            try
            {
                string work=Transfer.Safe(GameFolder,EncoreRelease.Work);
                using(var s=new FileStream(Transfer.Safe(work,nonce.ToString("N")+".ready"),
                    FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var w=new StreamWriter(s))w.Write(Application.version);
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }

        static float Ratio(EncoreDownload.Snapshot s) => s.Total<=0 ? 0f : Mathf.Clamp01((float)s.Received/s.Total);
        static string Amount(long bytes) => (bytes/1048576d).ToString("0.00")+" MB";

        void RefreshUpdateLink()
        {
            if(!updateLink)return;
            string text=offered==null?"v"+Application.version+L("    检查更新","    Check for updates"):
                L("发现新版本    v","Update available    v")+offered.version;
            if(needsVerification)text=L("建议校验游戏文件","Check game files");
            if(download!=null)
            {
                var s=download.Status;
                switch(s.Phase)
                {
                    case DownloadPhase.Inspecting:text=L("正在比对文件","Comparing files");break;
                    case DownloadPhase.Downloading:text=L("正在下载    ","Downloading    ")+Ratio(s).ToString("P0");break;
                    case DownloadPhase.Checking:text=L("正在校验更新","Verifying update");break;
                    case DownloadPhase.Verified:text=L("游戏文件完整","Files verified");break;
                    case DownloadPhase.RepairAvailable:text=L("修复游戏文件","Repair game files");break;
                    case DownloadPhase.Paused:text=L("继续","Resume");break;
                    case DownloadPhase.Ready:text=download.Repair?L("重启并修复","Restart and repair"):
                        L("重启并更新    v","Restart to update    v")+download.Plan.Release.version;break;
                    default:text=L("更新未完成","Update incomplete");break;
                }
            }
            updateLink.text=text;
            updateLink.color=offered==null && download==null && !needsVerification?Soft:Gold;
        }

        IEnumerator CheckRelease(bool automatic)
        {
            if(checkState==CheckState.Checking || download!=null || (automatic && !AutoCheck))yield break;
            checkedThisSession=true;
            checkState=CheckState.Checking;
            signedOffer=null;
            needsVerification=false;
            ShowUpdateState();
            using(var request=UnityWebRequest.Get(EncoreRelease.Feed))
            {
                if(automatic)automaticRequest=request;
                request.timeout=12;
                request.redirectLimit=5;
                request.SetRequestHeader("Cache-Control","no-cache");
                yield return request.SendWebRequest();
                if(automatic)automaticRequest=null;
                if(automatic && !AutoCheck){checkState=CheckState.Idle;yield break;}
                if(request.result!=UnityWebRequest.Result.Success)checkState=CheckState.Offline;
                else
                {
                    System.Threading.Tasks.Task<bool> quickCheck=null;
                    try
                    {
                        var envelope=request.downloadHandler.data;
                        var release=EncoreRelease.Read(envelope);
                        if(!release.CanApplyTo(Application.version))checkState=CheckState.Ahead;
                        else
                        {
                            signedOffer=envelope;
                            offered=release.NewerThan(Application.version)?release:null;
                            if(offered!=null)checkState=CheckState.Available;
                            else if(Application.isEditor)checkState=CheckState.Current;
                            else
                            {
                                var folder=GameFolder;
                                quickCheck=System.Threading.Tasks.Task.Run(()=>Installation.CoreMatches(folder,release));
                            }
                        }
                    }
                    catch(Exception){checkState=CheckState.Invalid;}
                    if(quickCheck!=null)
                    {
                        while(!quickCheck.IsCompleted)yield return null;
                        needsVerification=quickCheck.IsFaulted || !quickCheck.Result;
                        checkState=CheckState.Current;
                    }
                }
            }
            RefreshUpdateLink();
            ShowUpdateState();
        }

        bool TickUpdatePanel(Keyboard kb)
        {
            if(download!=null && Time.realtimeSinceStartup>=nextUpdatePaint)
            {
                nextUpdatePaint=Time.realtimeSinceStartup+.12f;
                if(updatePanel)ShowUpdateState();
                if(home && home.gameObject.activeInHierarchy)RefreshUpdateLink();
            }
            if(!updatePanel && (offered!=null || needsVerification) && !dismissedUpdate && _currentState==GameState.Title &&
               home && home.gameObject.activeInHierarchy && _titleScreen.Alpha>.98f &&
               !pending && !HasModal && !choosing && !LanRoom.Current && LanRoom.Notice==null)OpenUpdates();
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
            ShowUpdatesPanel();
            if(offered==null && download==null && !needsVerification && checkState!=CheckState.Checking)StartCoroutine(CheckRelease(false));
        }

        void ShowUpdatesPanel()
        {
            updatePanel=Center(_titleScreen.Root.transform.parent,"Updates",846,526);
            Box(updatePanel,"Scrim",-3000,-2000,7400,5000,RGB(0x02070A,.77f)).raycastTarget=true;
            Box(updatePanel,"Panel",0,0,846,526,Panel).raycastTarget=true;
            Box(updatePanel,"Accent",0,0,96,5,Gold);
            updateTitle=Fit(Caption(updatePanel,"",52,32,742,70,42,Frost),42,30);
            updateStatus=Fit(Caption(updatePanel,"",54,102,740,40,23,Gold),23,17);
            Box(updatePanel,"Separator",54,162,738,1,Rule);
            updateDetail=Caption(updatePanel,"",54,182,738,115,23,Frost);
            updateDetail.textWrappingMode=TextWrappingModes.Normal;
            updateDetail.overflowMode=TextOverflowModes.Ellipsis;
            updateDetail.richText=false;
            progressTrack=Box(updatePanel,"Track",54,317,738,6,RGB(0x2A3C42));
            progressBar=Box(progressTrack.transform,"Progress",0,0,0,6,Gold);
            transferLabel=Fit(Caption(updatePanel,"",54,336,442,38,20,Soft),20,16);
            transferValue=Fit(Caption(updatePanel,"",486,336,306,38,20,Frost,End),20,15);
            var later=Box(updatePanel,"Later",54,400,271,74,RGB(0x1B2A30));
            laterText=Fit(Caption(later.transform,"",8,0,255,74,24,Frost,Middle),24,17);
            laterButton=Press(later,CloseUpdates);
            var action=Box(updatePanel,"Action",345,400,447,74,Gold);
            updateActionText=Fit(Caption(action.transform,"",15,0,417,74,26,Ink,Middle),26,19);
            updateAction=Press(action,UpdateNow);
            ShowUpdateState();
        }

        void CloseUpdates()
        {
            if(launchingUpdate || !updatePanel)return;
            dismissedUpdate=true;
            if(download!=null && download.Status.Phase==DownloadPhase.Verified)
            {
                download=null;
                needsVerification=false;
                RefreshUpdateLink();
            }
            updatePanel.gameObject.SetActive(false);
            Destroy(updatePanel.gameObject);
            updatePanel=null;
        }

        void ShowUpdateState()
        {
            if(!updatePanel)return;
            updateTitle.text=offered!=null?L("发现新版本","Update available"):L("游戏更新","Game updates");
            updateStatus.text=L("当前版本    v","Installed    v")+Application.version;
            updateAction.interactable=checkState!=CheckState.Checking;
            updateActionText.text=L("重新检查","Check again");
            laterButton.interactable=!launchingUpdate;
            laterText.text=L("返回","Back");
            updateDetail.text=transferValue.text=transferLabel.text="";
            progressTrack.gameObject.SetActive(download!=null);
            if(offered!=null)
            {
                bool patch=offered.previous==Application.version && offered.estimate>0;
                updateStatus.text="v"+Application.version+"     →     v"+offered.version;
                updateDetail.text=L(offered.zh,offered.en);
                laterText.text=L("稍后","Later");
                updateActionText.text=L("下载更新","Download update");
                transferLabel.text=patch?L("预计下载","Estimated download"):L("完整包大小","Full package");
                transferValue.text=Amount(patch?offered.estimate:offered.bytes);
            }
            switch(checkState)
            {
                case CheckState.Checking:
                    updateActionText.text=L("检查中…","Checking…");
                    updateDetail.text=L("正在检查最新版本，可返回继续游戏。","Looking for updates. You can return to the game.");break;
                case CheckState.Current:
                    updateDetail.text=needsVerification?
                        L("部分核心文件与发布版不一致。请验证游戏完整性，再选择是否修复。","Core files differ from this release. Verify the game before repairing it."):
                        L("版本号一致。若界面仍是旧版或游戏异常，可以检查全部游戏文件。","The versions match. If the menu looks outdated, verify all game files.");
                    updateActionText.text=L("验证游戏完整性","Verify game files");
                    updateAction.interactable=!Application.isEditor;break;
                case CheckState.Ahead:
                    updateDetail.text=L("本机版本高于服务端版本，已跳过更新。","This installation is newer than the release. No update applied.");break;
                case CheckState.Offline:
                    updateDetail.text=L("暂时无法连接更新服务。你可以继续离线游戏。","Update service unavailable. Offline play is still available.");break;
                case CheckState.Invalid:
                    updateDetail.text=L("版本信息未通过校验，已停止更新。","Update information could not be verified.");break;
                case CheckState.Restored:
                    updateTitle.text=L("已恢复原版本","Previous version restored");
                    updateDetail.text=L("上次安装未完成。可继续游戏，稍后再检查更新。","Installation could not finish. You can play and retry later.");break;
            }
            if(download!=null)ShowProgress(download.Status);
            if(checkState==CheckState.LaunchFailed)
            {
                updateTitle.text=L("更新未完成","Update incomplete");
                updateDetail.text=L("请检查游戏目录是否可写，确保 EncoreUpdate.exe 在游戏目录中。","Check the folder permissions and make sure EncoreUpdate.exe is present.");
                updateActionText.text=L("重试","Retry");
            }
            if(launchingUpdate)
            {
                updateAction.interactable=false;
                updateActionText.text=L("准备重启…","Preparing restart…");
            }
        }

        void ShowProgress(EncoreDownload.Snapshot s)
        {
            bool ready=s.Phase==DownloadPhase.Ready;
            float fraction=ready || s.Phase==DownloadPhase.Verified?1:Ratio(s);
            if(download.Repair)updateDetail.text=L("仅处理发布清单中的游戏文件，保留个人设置和截图。","Only published files are checked. Settings and screenshots are kept.");
            progressBar.rectTransform.sizeDelta=new Vector2(738*fraction,6);
            progressBar.color=ready || s.Phase==DownloadPhase.Verified?Aqua:Gold;
            transferLabel.text=s.Full?L("完整包","Full download"):L("更新文件","Game files");
            transferValue.text=s.Total>0?Amount(s.Received)+"  /  "+Amount(s.Total):"";
            updateActionText.text=L("重试","Retry");
            switch(s.Phase)
            {
                case DownloadPhase.Verified:
                    updateTitle.text=L("游戏文件完整","Game files verified");
                    updateDetail.text=download.Plan.Release.files.Length+L(" 个文件全部通过验证，无需修复。"," files verified. No repair needed.");
                    transferLabel.text=L("验证通过","Verified");
                    transferValue.text="100%";
                    updateActionText.text=L("继续游戏","Return to game");break;
                case DownloadPhase.RepairAvailable:
                    updateTitle.text=L("发现异常文件","Repair available");
                    updateDetail.text=s.Changed+L(" 个文件缺失或与发布版不一致。下载完成后可选择重启并修复。"," missing or mismatched files. Restart to install after downloading.");
                    transferLabel.text=L("预计下载","Estimated download");
                    transferValue.text=Amount(s.Total);
                    progressTrack.gameObject.SetActive(false);
                    updateActionText.text=L("下载修复文件","Download repair");break;
                case DownloadPhase.Inspecting:
                case DownloadPhase.Downloading:
                case DownloadPhase.Checking:
                    bool moving=s.Phase==DownloadPhase.Downloading;
                    updateTitle.text=moving?L("正在下载","Downloading"):s.Phase==DownloadPhase.Checking?
                        L("正在校验文件","Verifying files"):L("正在比对文件","Comparing files");
                    laterText.text=L("后台继续","Run in background");
                    updateActionText.text=L("暂停","Pause");
                    if(s.Phase==DownloadPhase.Inspecting)
                    {
                        transferLabel.text=L("已检查文件","Files checked");
                        transferValue.text=s.Received+" / "+download.Plan.Release.files.Length;
                    }
                    if(moving)transferLabel.text+="      "+Mathf.Min(99,Mathf.FloorToInt(fraction*100))+"%";
                    break;
                case DownloadPhase.Paused:
                    updateTitle.text=L("已暂停","Paused");
                    updateActionText.text=s.InspectOnly?L("继续验证","Resume verification"):L("继续下载","Resume download");
                    if(s.InspectOnly){transferLabel.text=L("已检查文件","Files checked");transferValue.text=s.Received+" / "+s.Total;}
                    break;
                case DownloadPhase.Ready:
                    // Do not let an in-flight Pause click become a restart.
                    if(restartAt==0)restartAt=Time.realtimeSinceStartup+.5f;
                    updateAction.interactable=Time.realtimeSinceStartup>=restartAt;
                    updateTitle.text=download.Repair?L("修复文件已就绪","Ready to repair"):L("更新已就绪","Ready to install");
                    transferLabel.text=L("校验通过","Verified");
                    transferValue.text="100%";
                    laterText.text=L("稍后重启","Restart later");
                    updateActionText.text=download.Repair?L("重启并修复","Restart and repair"):L("重启并更新","Restart and update");break;
                case DownloadPhase.NetworkError:
                    updateTitle.text=L("下载中断","Download interrupted");
                    updateDetail.text=L("请检查网络，重试可继续下载。","Check your connection and retry to resume.");break;
                case DownloadPhase.Invalid:
                    updateTitle.text=L("校验未通过","Verification failed");
                    updateDetail.text=L("已停止安装，请重新下载更新。","No changes were installed. Please retry the download.");break;
                case DownloadPhase.Recovery:
                    updateTitle.text=L("上次安装未完成","Unfinished installation");
                    updateDetail.text=L("请先退出游戏，再运行 EncoreUpdate.exe 恢复。","Close the game and run EncoreUpdate.exe to recover.");break;
                default:
                    updateTitle.text=L("文件准备失败","Unable to prepare files");
                    updateDetail.text=L("请检查磁盘空间、写入权限或是否重复打开了更新器。","Check free space, folder permissions and other running updaters.");break;
            }
        }

        void UpdateNow()
        {
            if(launchingUpdate || LanRoom.Current || pending || !updatePanel || _currentState!=GameState.Title)return;
            if(signedOffer==null){StartCoroutine(CheckRelease(false));return;}
            checkState=CheckState.Available;
            if(download!=null)
            {
                var phase=download.Status.Phase;
                if(phase==DownloadPhase.Verified){CloseUpdates();return;}
                if(phase==DownloadPhase.Ready)
                {
                    if(!Application.isEditor && restartAt!=0 && Time.realtimeSinceStartup>=restartAt)
                        StartCoroutine(RestartWithUpdate());
                    return;
                }
                if(phase==DownloadPhase.Inspecting || phase==DownloadPhase.Downloading || phase==DownloadPhase.Checking)
                {
                    download.Pause();
                    return;
                }
            }
            try
            {
                // Retain the exact signed version the player reviewed, even if a newer
                // release appears between the check, download and explicit restart.
                if(Application.isEditor)throw new InvalidOperationException();
                if(download==null)download=new EncoreDownload(GameFolder,signedOffer,Application.version);
                download.Start(Application.version,Application.exitCancellationToken);
            }
            catch(Exception){checkState=CheckState.LaunchFailed;}
            ShowUpdateState();
        }

        IEnumerator RestartWithUpdate()
        {
            launchingUpdate=true;
            ShowUpdateState();
            string id=Guid.NewGuid().ToString("N");
            string work=download.Plan.Work;
            System.Diagnostics.Process child=null;
            string request=null,accepted=null,proceed=null;
            try
            {
                using(download.Plan.Lock())
                {
                    if(download.Plan.UnfinishedInstall)throw new IOException();
                    download.Plan.CreateRunner();
                    request=Transfer.Safe(work,id+".request");
                    accepted=Transfer.Safe(work,id+".accepted");
                    proceed=Transfer.Safe(work,id+".proceed");
                    using(var fs=new FileStream(request,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        fs.Write(signedOffer,0,signedOffer.Length);
                }
                using(var current=Process.GetCurrentProcess())
                    child=Process.Start(new System.Diagnostics.ProcessStartInfo {
                        FileName=Transfer.Safe(work,"runner.exe"),WorkingDirectory=work,
                        Arguments="--apply "+id+" "+current.Id, UseShellExecute=false,
                        CreateNoWindow=true,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden
                    });
            }
            catch(Exception){child=null;}
            if(child!=null)
            {
                using(child)
                {
                    float deadline=Time.realtimeSinceStartup+20;
                    while(!File.Exists(accepted) && !child.HasExited && Time.realtimeSinceStartup<deadline)
                        yield return null;
                    if(File.Exists(accepted) && !child.HasExited)
                    {
                        bool confirmed=false;
                        try
                        {
                            using(File.Open(proceed,FileMode.CreateNew,FileAccess.Write,FileShare.None)){}
                            confirmed=true;
                        }
                        catch(Exception){}
                        if(confirmed){OnQuitClicked();yield break;}
                    }
                }
            }
            try {if(request!=null)Transfer.Remove(request);}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            launchingUpdate=false;
            checkState=CheckState.LaunchFailed;
            ShowUpdateState();
        }
    }
}

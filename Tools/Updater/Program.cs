using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TacOps.Updates;

[assembly: AssemblyTitle("Encore Update")]
[assembly: AssemblyProduct("Iron Killhouse Encore")]
[assembly: AssemblyCompany("IronKillhouse Studio")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace TacOps.Updates
{
    internal sealed class UpdateWindow : Form
    {
        readonly string root;
        readonly string requested;
        readonly int recoveringFrom;
        readonly bool chinese;
        readonly Label heading, status, detail;
        readonly Button primary, back;
        readonly Panel bar, progress;
        readonly Color accent=Color.FromArgb(214,248,66);
        readonly Color light=Color.FromArgb(240,245,248);
        readonly Color dim=Color.FromArgb(174,193,203);
        readonly Color panel=Color.FromArgb(34,49,55);
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        FileStream guard;
        Installation plan;
        bool busy, installing, retry, exit;
        long last;
        string T(string zh,string en){ return chinese?zh:en; }

        [STAThread]
        static void Main(string[] args)
        {
            if(args.Length>0 && args[0]=="--apply")
            {
                // No window, network or new version selection after the game hands off.
                Environment.ExitCode=SilentInstall.Run(args);
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            string path=Path.GetDirectoryName(Application.ExecutablePath);
            bool worker=Path.GetFileName(path)==EncoreRelease.Work;
            if(worker)path=Directory.GetParent(path).FullName;
            else if(args.Length==0 && !Directory.Exists(Path.Combine(path,"IronKillhouse_Data")))
            {
                // A copy in Downloads must not guess between multiple installations.
                using(var picker=new OpenFileDialog {
                    Title=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh"?
                        "请选择平时启动游戏用的 IronKillhouse.exe":"Select the IronKillhouse.exe you normally play",
                    Filter="Iron Killhouse Encore|IronKillhouse.exe",Multiselect=false,
                    CheckFileExists=true,RestoreDirectory=true
                })
                {
                    if(picker.ShowDialog()!=DialogResult.OK ||
                        !String.Equals(Path.GetFileName(picker.FileName),EncoreRelease.Player,StringComparison.OrdinalIgnoreCase))return;
                    path=Path.GetDirectoryName(picker.FileName);
                }
            }
            using(var form=new UpdateWindow(path,args))Application.Run(form);
        }

        UpdateWindow(string path, string[] args)
        {
            root=path;
            requested=args.Length==3 && args[0]=="--install"?args[1]:null;
            if(args.Length==3 && args[0]=="--recover" &&
               String.Equals(Path.GetDirectoryName(Application.ExecutablePath),Transfer.Safe(root,EncoreRelease.Work),StringComparison.OrdinalIgnoreCase))
                Int32.TryParse(args[1],out recoveringFrom);
            chinese=requested!=null || recoveringFrom>0?args[2]=="zh":CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh";
            Text=T("Encore  更新与修复","Encore  Update and repair");
            StartPosition=FormStartPosition.CenterScreen;
            AutoScaleMode=AutoScaleMode.Dpi;
            AutoScaleDimensions=new SizeF(96F,96F);
            ClientSize=new Size(624,369);
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;
            BackColor=Color.FromArgb(13,23,28);
            var line=new Panel{BackColor=accent};
            line.SetBounds(36,0,84,4);Controls.Add(line);
            Copy("IRON KILLHOUSE     /     ENCORE",36,24,552,26,10,accent,true);
            heading=Copy("",34,57,556,53,21,light,true);
            status=Copy("",36,116,552,54,11,dim,false);
            bar=new Panel{BackColor=panel};
            bar.SetBounds(36,181,552,5);Controls.Add(bar);
            progress=new Panel{BackColor=accent,Height=5,Width=0};bar.Controls.Add(progress);
            detail=Copy("",36,194,552,36,10,dim,false);
            var location=new TextBox{Text=Path.Combine(root,EncoreRelease.Player),ReadOnly=true,
                BorderStyle=BorderStyle.None,ForeColor=dim,BackColor=BackColor,
                Font=new Font("Microsoft YaHei UI",9),TabStop=false};
            location.SetBounds(36,237,552,25);Controls.Add(location);
            back=ActionButton(T("关闭","Close"),36,185,false);
            back.Click+=delegate{Close();};
            primary=ActionButton(T("立即更新","Update now"),235,353,true);
            primary.Click+=async delegate{if(retry)await Check();else await Apply();};
            Shown+=async delegate{await Check();};
            FormClosing+=delegate(object sender,FormClosingEventArgs ev) {
                if(!exit && busy)
                {
                    ev.Cancel=true;
                    if(!installing){stop.Cancel();back.Enabled=false;}
                }
            };
            FormClosed+=delegate{if(guard!=null)guard.Dispose();stop.Dispose();};
        }

        Label Copy(string value,int x,int y,int width,int height,float size,Color color,bool bold)
        {
            var control=new Label{Text=value,AutoSize=false,ForeColor=color,UseMnemonic=false,
                TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
            control.SetBounds(x,y,width,height); Controls.Add(control);
            return control;
        }

        Button ActionButton(string value,int x,int width,bool focus)
        {
            var b=new Button{Text=value,FlatStyle=FlatStyle.Flat,BackColor=focus?accent:panel,
                ForeColor=focus?BackColor:light,Font=new Font("Microsoft YaHei UI",11,FontStyle.Bold),Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;b.SetBounds(x,279,width,53);Controls.Add(b);
            return b;
        }

        void Finish()
        {
            exit=true;Close();
        }

        void Problem(Exception ex)
        {
            if(stop.IsCancellationRequested){Finish();return;}
            busy=false;installing=false;retry=true;
            back.Enabled=true; back.Text=T("关闭","Close");
            primary.Visible=true;primary.Enabled=true;primary.Text=T("重试","Retry");
            heading.Text=T("更新未完成","Update paused");
            if(ex is CryptographicException || ex is InvalidDataException || ex is FormatException)
                status.Text=T("校验或启动检查未通过，请重新检查版本。","Verification or start-up check failed. Check for updates again.");
            else if(ex is WebException)
                status.Text=T("无法连接 GitHub。检查网络后可继续下载。","Cannot reach GitHub. Check your connection and retry.");
            else
                status.Text=T("请关闭游戏，确认目录可写、空间充足并且只打开了一个更新器。","Close the game and other updaters. Check free space and folder permissions.");
            detail.Text=File.Exists(Path.Combine(root,EncoreRelease.Work,"pending.json"))?
                T("关闭游戏后重试，以还原上次安装。","Close the game and retry to recover the previous installation."):
                T("可以稍后再次运行更新器。","You can run the updater again later.");
        }

        bool IsInstalledTool()
        {
            return String.Equals(Application.ExecutablePath,Transfer.Safe(root,EncoreRelease.Tool),StringComparison.OrdinalIgnoreCase);
        }

        void HandOff(string work,string arguments)
        {
            string helper=Transfer.Safe(work,"runner.exe");
            File.Copy(Application.ExecutablePath,helper,true);
            using(var proc=Process.Start(new ProcessStartInfo(helper,arguments+" "+T("zh","en")){
                UseShellExecute=false,WorkingDirectory=work}))
                if(proc==null)throw new IOException();
            Finish();
        }

        void WaitForOriginalTool()
        {
            if(recoveringFrom<=0)return;
            try
            {
                using(var parent=Process.GetProcessById(recoveringFrom))
                    if(!parent.WaitForExit(12000))throw new IOException();
            }
            catch(ArgumentException){} // The installed updater has already exited.
        }

        async Task Check()
        {
            if(busy)return;
            busy=true;retry=false;primary.Visible=false;progress.Width=0;detail.Text="";
            heading.Text=T("检查游戏文件","Checking game files");
            status.Text=Transfer.Pinned?T("正在验证内置清单…","Verifying release manifest…"):
                T("正在读取最新正式版…","Looking up the latest release…");
            try
            {
                string game=Transfer.Safe(root,EncoreRelease.Player);
                if(!Directory.Exists(Transfer.Safe(root,"IronKillhouse_Data")) ||
                   (!File.Exists(game) && !Transfer.Pinned && !File.Exists(Path.Combine(root,EncoreRelease.Work,"pending.json"))))
                {
                    heading.Text=T("找不到游戏","Game not found");
                    status.Text=T("请在包含 IronKillhouse.exe 和 IronKillhouse_Data 的游戏目录中运行。","Run this tool next to IronKillhouse.exe and IronKillhouse_Data.");
                    busy=false;return;
                }
                string work=Transfer.Safe(root,EncoreRelease.Work);
                Directory.CreateDirectory(work);
                if(recoveringFrom>0)await Task.Run((Action)WaitForOriginalTool);
                if(guard==null)
                {
                    for(int n=0;;n++)
                    {
                        try
                        {
                            guard=new FileStream(Transfer.Safe(work,"active.lock"),FileMode.OpenOrCreate,
                                FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);
                            break;
                        }
                        catch(IOException){if(n>=12)throw;}
                        await Task.Delay(200,stop.Token);
                    }
                }
                // A recovery may restore the installed updater too. Hand the
                // transaction off before touching any of the old files.
                if(File.Exists(Transfer.Safe(work,"pending.json")))
                {
                    if(IsInstalledTool())
                    {
                        using(var self=Process.GetCurrentProcess())
                            HandOff(work,"--recover "+self.Id);
                        return;
                    }
                    heading.Text=T("正在恢复上次安装","Recovering previous installation");
                    status.Text=T("请关闭游戏，恢复期间请勿重新打开。","Keep the game closed until recovery finishes.");
                    while(Installation.Running(game))await Task.Delay(500,stop.Token);
                }
                await Task.Run(()=>Installation.Recover(root));
                var data=await Task.Run(()=>Transfer.ReadFeed(stop.Token));
                plan=new Installation(root,data);
                var release=plan.Release;
                string current=plan.InstalledVersion();
                bool repair=current==release.version;
                if(!release.CanApplyTo(current))
                {
                    busy=false;
                    heading.Text=T("本机版本较新","Newer game installed");
                    status.Text="v"+current+T("  高于清单版本 v","  is newer than the manifest v")+release.version;
                    detail.Text=T("已停止操作，未降级游戏。","Stopped without downgrading your game.");
                    return;
                }
                heading.Text=repair?T("验证游戏完整性    v","Verify game files    v")+current:
                    "v"+current+"     →     v"+release.version;
                status.Text=T("正在核对游戏文件，请稍候…","Checking game files against the signed manifest…");
                await Task.Run(()=>plan.Plan(stop.Token,current,InspectProgress));
                stop.Token.ThrowIfCancellationRequested();
                busy=false;
                if(plan.Changed.Count==0)
                {
                    progress.Width=bar.Width;
                    heading.Text=T("游戏文件完整    v","Files verified    v")+current;
                    status.Text=release.files.Length+T(" 个文件全部通过校验。"," files verified successfully.");
                    detail.Text=T("如果界面仍是旧版，请核对下方路径或直接从这里启动。","If you still see the old menu, check the path or launch this copy.");
                    primary.Visible=true;primary.Enabled=true;primary.Text=T("启动已验证的游戏","Launch verified game");
                    return;
                }
                progress.Width=0;
                if(repair)
                {
                    heading.Text=T("需要修复    v","Repair needed    v")+current;
                    var first=plan.Changed.FirstOrDefault(e=>e.name==EncoreRelease.Runtime)??plan.Changed[0];
                    status.Text=plan.Changed.Count+T(" 个文件缺失或不匹配"," missing or mismatched file(s)")+"  ·  "+
                        (first.name==EncoreRelease.Runtime?T("配装与游戏逻辑  ","Game logic  "):"")+Path.GetFileName(first.name);
                }
                else status.Text=T(release.zh,release.en);
                detail.Text=plan.Total==0?T("已内置所需文件，无需联网下载。","All required files are included. No download needed."):
                    T("预计下载  ","Estimated download  ")+MB(plan.Total)+" MB";
                if(requested==release.version)await Apply();
                else
                {
                    primary.Visible=true;primary.Enabled=true;
                    primary.Text=repair?T("修复并启动游戏","Repair and launch"):T("更新并启动游戏","Update and launch");
                }
            }
            catch(Exception e){Problem(e);}
        }

        void InspectProgress(int done,int count)
        {
            long now=Stopwatch.GetTimestamp();
            if(done<count && now-last<Stopwatch.Frequency/12)return;
            last=now;
            BeginInvoke((Action)delegate {
                if(!busy || installing)return;
                progress.Width=bar.Width*done/count;
                detail.Text=done+" / "+count+T(" 个文件"," files");
            });
        }

        static string MB(long bytes){return (bytes/1048576d).ToString("0.00");}

        void Report(long done,long total,bool full)
        {
            long now=Stopwatch.GetTimestamp();
            if(done<total && done>0 && now-last<Stopwatch.Frequency/12)return;
            last=now;
            BeginInvoke((Action)delegate {
                if(installing || !busy)return;
                double ratio=(double)done/Math.Max(1,total);
                progress.Width=(int)(bar.Width*Math.Min(1,ratio));
                if(total==0)
                {
                    status.Text=T("正在校验内置文件…","Verifying included files…");
                    detail.Text="";
                    return;
                }
                status.Text=full?T("服务器不支持分段下载，正在下载完整包","Downloading the full archive. Range requests unavailable."):
                    plan.UsePatch?T("正在下载增量补丁","Downloading patch"):T("正在下载变更文件","Downloading changed files");
                detail.Text=MB(done)+" / "+MB(total)+" MB       "+ratio.ToString("P0");
            });
        }

        async Task Apply()
        {
            if(busy)return;
            busy=true;primary.Visible=false;
            back.Text=T("暂停并关闭","Pause and close");
            try
            {
                string work=plan.Work;
                if(plan.Changed.Count==0)
                {
                    if(!Installation.Running(plan.Game))
                    {
                        var player=plan.Release.files.First(e=>e.name==EncoreRelease.Player);
                        if(!Transfer.Valid(Transfer.Safe(root,player.name),player))throw new InvalidDataException();
                        using(var game=Process.Start(new ProcessStartInfo(plan.Game){WorkingDirectory=root,UseShellExecute=false}))
                            if(game==null)throw new IOException();
                    }
                    Finish();
                    return;
                }
                // A running executable cannot be replaced on every supported Windows
                // filesystem. Only hand off when the updater itself has changed.
                if(plan.Changed.Any(e=>e.name==EncoreRelease.Tool) && IsInstalledTool())
                {
                    HandOff(work,"--install "+plan.Release.version);
                    return;
                }
                status.Text=T("正在准备文件…","Preparing files…");
                await Task.Run(()=>plan.Prepare(stop.Token,Report));
                stop.Token.ThrowIfCancellationRequested();
                status.Text=T("请关闭游戏，随后将自动安装。","Close the game to continue installation.");
                while(Installation.Running(plan.Game))await Task.Delay(500,stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                installing=true;
                back.Enabled=false;progress.Width=bar.Width;
                heading.Text=T("安装并复核文件","Installing and verifying");
                detail.Text=T("复核完成后将自动启动游戏，请勿手动打开。","The game will launch after verification.");
                status.Text="Iron Killhouse Encore    v"+plan.Release.version;
                await Task.Run(()=>plan.Install(plan.LaunchAndCheck));
                Finish();
            }
            catch(Exception e){Problem(e);}
        }
    }
}

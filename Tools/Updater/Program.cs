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
            Text=T("Encore  游戏更新","Encore  Game update");
            StartPosition=FormStartPosition.CenterScreen;
            AutoScaleMode=AutoScaleMode.Dpi;
            AutoScaleDimensions=new SizeF(96F,96F);
            ClientSize=new Size(624,337);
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
            b.FlatAppearance.BorderSize=0;b.SetBounds(x,249,width,53);Controls.Add(b);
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
            heading.Text=T("检查更新","Checking for updates");
            status.Text=T("正在读取最新正式版…","Looking up the latest release…");
            try
            {
                string game=Transfer.Safe(root,EncoreRelease.Player);
                if(!Directory.Exists(Transfer.Safe(root,"IronKillhouse_Data")) ||
                   (!File.Exists(game) && !File.Exists(Path.Combine(root,EncoreRelease.Work,"pending.json"))))
                {
                    heading.Text=T("找不到游戏","Game not found");
                    status.Text=T("请把 EncoreUpdate.exe 放到 IronKillhouse.exe 旁边再运行。","Place EncoreUpdate.exe next to IronKillhouse.exe, then run it again.");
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
                string current=Installation.VersionAt(game);
                var data=await Task.Run(()=>Transfer.ReadFeed(stop.Token));
                plan=new Installation(root,data);
                var release=plan.Release;
                if(!release.NewerThan(current))
                {
                    busy=false;
                    heading.Text=T("已是最新版本","Up to date");
                    status.Text="v"+current;
                    return;
                }
                heading.Text="v"+current+"     →     v"+release.version;
                status.Text=T("正在比对游戏文件…","Comparing installed files…");
                await Task.Run(()=>plan.Plan(stop.Token));
                status.Text=T(release.zh,release.en);
                detail.Text=T("需下载  ","Download  ")+MB(plan.Total)+" MB";
                busy=false;
                if(requested==release.version)await Apply();
                else {primary.Visible=true;primary.Enabled=true;primary.Text=T("更新并启动游戏","Update and launch");}
            }
            catch(Exception e){Problem(e);}
        }

        static string MB(long bytes){return (bytes/1048576d).ToString("0.0");}

        void Report(long done,long total,bool full)
        {
            long now=Stopwatch.GetTimestamp();
            if(done<total && done>0 && now-last<Stopwatch.Frequency/12)return;
            last=now;
            BeginInvoke((Action)delegate {
                if(installing || !busy)return;
                double ratio=(double)done/Math.Max(1,total);
                progress.Width=(int)(bar.Width*Math.Min(1,ratio));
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
                // A running executable cannot be replaced on every supported Windows
                // filesystem. Only hand off when the updater itself has changed.
                if(plan.Changed.Any(e=>e.name==EncoreRelease.Tool) && IsInstalledTool())
                {
                    HandOff(work,"--install "+plan.Release.version);
                    return;
                }
                status.Text=T("正在准备更新…","Preparing update…");
                await Task.Run(()=>plan.Prepare(stop.Token,Report));
                stop.Token.ThrowIfCancellationRequested();
                status.Text=T("请关闭游戏，随后将自动安装。","Close the game to continue installation.");
                while(Installation.Running(plan.Game))await Task.Delay(500,stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                installing=true;
                back.Enabled=false;progress.Width=bar.Width;
                heading.Text=T("正在安装","Installing update");
                detail.Text=T("请勿手动打开游戏，安装完成后将自动启动。","Waiting for the new version to start.");
                status.Text="Iron Killhouse Encore    v"+plan.Release.version;
                await Task.Run(()=>plan.Install(plan.LaunchAndCheck));
                Finish();
            }
            catch(Exception e){Problem(e);}
        }
    }
}

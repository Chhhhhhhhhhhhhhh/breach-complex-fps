using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

namespace TacOps.Updates
{
    // The game runs the copy in its staging directory so the installed helper can
    // itself be replaced. No path, URL, command or version comes from the caller.
    internal static class SilentInstall
    {
        internal static int Run(string[] args)
        {
            Guid session;
            int pid;
            if(args.Length!=3 || !Guid.TryParseExact(args[1],"N",out session) ||
               !int.TryParse(args[2],out pid) || pid<=0)return 2;
            string request=null, accepted=null, proceed=null;
            try
            {
                var directory=new DirectoryInfo(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location));
                if(directory.Name!=EncoreRelease.Work || directory.Parent==null ||
                   (directory.Attributes & FileAttributes.ReparsePoint)!=0)return 2;
                string root=directory.Parent.FullName;
                string name=session.ToString("N");
                request=Transfer.Safe(directory.FullName,name+".request");
                accepted=Transfer.Safe(directory.FullName,name+".accepted");
                proceed=Transfer.Safe(directory.FullName,name+".proceed");
                if(new FileInfo(request).Length>EncoreRelease.Limit)return 3;
                var app=new Installation(root,File.ReadAllBytes(request));
                using(app.Lock())
                using(var game=Process.GetProcessById(pid))
                {
                    if(!String.Equals(game.MainModule.FileName,app.Game,StringComparison.OrdinalIgnoreCase)
                        || app.UnfinishedInstall || !app.Release.CanApplyTo(Installation.VersionAt(app.Game)))
                        return 4;
                    // Require a second handshake. A cancelled or timed-out launch
                    // must never install when the user closes the game later.
                    using(File.Open(accepted,FileMode.CreateNew,FileAccess.Write,FileShare.None)){}
                    var timer=Stopwatch.StartNew();
                    while(!File.Exists(proceed))
                    {
                        if(timer.Elapsed.TotalSeconds>35 || game.HasExited && !File.Exists(proceed))return 5;
                        Thread.Sleep(80);
                    }
                    if(!game.WaitForExit(90000) || Installation.Running(app.Game))return 6;
                    try
                    {
                        app.Plan(CancellationToken.None);
                        app.Install(app.LaunchAndCheck);
                    }
                    catch
                    {
                        // Install rolls back before throwing. Relaunch only after
                        // an upgrade. A failed repair might have restored broken files.
                        if(!app.UnfinishedInstall && !Installation.Running(app.Game) &&
                           app.Release.NewerThan(Installation.VersionAt(app.Game)))
                        {
                            using(var restored=Process.Start(new ProcessStartInfo(app.Game,"-encoreRollback"){
                                WorkingDirectory=root,UseShellExecute=false})){}
                        }
                        return 7;
                    }
                }
                return 0;
            }
            catch(Exception){return 8;}
            finally
            {
                foreach(string path in new[]{request,accepted,proceed})
                {
                    try {if(path!=null)Transfer.Remove(path);}
                    catch(IOException){}
                    catch(UnauthorizedAccessException){}
                }
            }
        }
    }
}

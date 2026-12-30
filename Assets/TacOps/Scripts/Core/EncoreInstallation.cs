using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using FileEntry=TacOps.Updates.EncoreRelease.Entry;

namespace TacOps.Updates
{
    internal sealed class Installation
    {
        internal readonly string Root, Work, Game;
        internal readonly List<FileEntry> Changed=new List<FileEntry>();
        internal readonly EncoreRelease Release;
        internal long Total;
        internal bool UsePatch {get; private set;}
        readonly byte[] envelope;
        readonly string cache, journal, completed;
        readonly FileEntry[] managed;

        internal Installation(string folder, byte[] signed)
        {
            Root=Path.GetFullPath(folder);
            Game=Transfer.Safe(Root,EncoreRelease.Player);
            Work=Transfer.Safe(Root,EncoreRelease.Work);
            Directory.CreateDirectory(Work);
            journal=Transfer.Safe(Work,"pending.json");
            completed=Transfer.Safe(Work,"installed.json");
            envelope=signed;
            Release=EncoreRelease.Read(signed);
            if(Release.hash==null || Release.hash.Length!=64 || Release.hash.Any(x=>!Uri.IsHexDigit(x)) ||
                (Release.patchBytes>0 && (Release.patchBytes>2147483648L || Release.patchHash==null ||
                 Release.patchHash.Length!=64 || Release.patchHash.Any(x=>!Uri.IsHexDigit(x)))))
                throw new InvalidDataException();
            cache=Transfer.Safe(Work,Release.hash);
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            managed=Release.files.Concat(Release.retired).ToArray();
            foreach(var e in managed)
            {
                if(e==null || e.name==null || !names.Add(e.name) ||
                   e.name.StartsWith(".",StringComparison.Ordinal) ||
                   e.hash==null || e.hash.Length!=64 ||
                   e.hash.Any(x=>!Uri.IsHexDigit(x)))throw new InvalidDataException();
                Transfer.Safe(Root,e.name);
            }
            foreach(var e in Release.files)
                if(e.bytes<0 || e.bytes>4294967296L || e.packed<0 || e.packed>Release.bytes ||
                   e.offset<30 || e.offset>Release.bytes-e.packed ||
                   (e.method!=0 && e.method!=8) || (e.method==0 && e.bytes!=e.packed))
                    throw new InvalidDataException();
            foreach(string name in new[]{EncoreRelease.Tool,EncoreRelease.Player,"UnityPlayer.dll",
                EncoreRelease.Runtime})
                if(!Release.files.Any(x=>x.name==name))throw new InvalidDataException();
        }

#if ENCORE_UPDATER
        internal static string VersionAt(string game)
        {
            var v=FileVersionInfo.GetVersionInfo(game);
            Version parsed;
            if(v.ProductName!="Iron Killhouse Encore" || !Version.TryParse(v.ProductVersion,out parsed))
                throw new InvalidDataException();
            return v.ProductVersion;
        }

        internal static bool Running(string game)
        {
            foreach(var p in Process.GetProcessesByName("IronKillhouse"))
            using(p)
            {
                try
                {
                    if(String.Equals(p.MainModule.FileName,game,StringComparison.OrdinalIgnoreCase))return true;
                }
                catch(InvalidOperationException) {}
                catch(System.ComponentModel.Win32Exception) { return true; }
            }
            return false;
        }

        internal string InstalledVersion()
        {
            if(File.Exists(Game))return VersionAt(Game);
            // Only the version-specific offline tool can restore a missing player.
            // Require a matching Unity version record, not just a named directory.
            var record=Release.files.FirstOrDefault(e=>e.name=="IronKillhouse_Data/globalgamemanagers");
            if(!Transfer.Pinned || record==null || !Transfer.Valid(Transfer.Safe(Root,record.name),record))
                throw new InvalidDataException();
            return Release.version;
        }

        internal void Plan(CancellationToken cancel)
        {
            Plan(cancel,InstalledVersion());
        }
#endif

        string Temp(FileEntry e, string suffix)
        {
            return Transfer.Safe(cache,Array.IndexOf(managed,e).ToString("D4")+suffix);
        }

        internal void Plan(CancellationToken cancel, string installed, Action<int,int> inspected=null)
        {
            if(!Release.CanApplyTo(installed))throw new InvalidDataException();
            Changed.Clear(); Total=0;
            UsePatch=Release.patchBytes>0 && Release.previous==installed;
            int done=0;
            byte[] buffer=new byte[131072];
            foreach(var entry in Release.files)
            {
                cancel.ThrowIfCancellationRequested();
                string path=Transfer.Safe(Root,entry.name);
                string hash=File.Exists(path)?Transfer.Hash(path,cancel,buffer):null;
                if(inspected!=null)inspected(++done,Release.files.Length);
                if(hash==entry.hash)continue;
                if(String.IsNullOrEmpty(entry.basis) || (entry.basis!="-" && entry.basis!=hash))UsePatch=false;
                Changed.Add(entry);
                Total+=Transfer.NetworkBytes(entry);
            }
            UsePatch=UsePatch && Release.patchBytes<Total;
            if(UsePatch)Total=Release.patchBytes;
        }

        void PreparePatch(Transfer download, CancellationToken cancel)
        {
            string path=Transfer.Safe(cache,Release.patchHash+".patch");
            download.DownloadPatch(path);
            using(var zip=new DeflateStream(File.OpenRead(path),CompressionMode.Decompress))
            using(var patch=new BinaryReader(zip))
            foreach(var e in Release.files)
            {
                if(String.IsNullOrEmpty(e.basis))continue;
                bool needed=Changed.Contains(e);
                string staged=Temp(e,".new");
                using(var input=needed && e.basis!="-"?new FileStream(Transfer.Safe(Root,e.name),
                    FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete):Stream.Null)
                using(var output=needed?File.Create(staged):Stream.Null)
                {
                    byte[] buffer=new byte[8192];
                    for(long cursor=0;cursor<e.bytes;cursor+=buffer.Length)
                    {
                        cancel.ThrowIfCancellationRequested();
                        int size=(int)Math.Min(buffer.Length,e.bytes-cursor);
                        int tag=patch.ReadByte();
                        if(tag>1)throw new InvalidDataException();
                        if(tag==0 && !needed)continue;
                        if(tag==0)input.Position=cursor;
                        var source=tag==0?input:zip;
                        int received=0;
                        while(received<size)
                        {
                            int n=source.Read(buffer,received,size-received);
                            if(n==0)throw new InvalidDataException();
                            received+=n;
                        }
                        if(needed)output.Write(buffer,0,size);
                    }
                }
                if(needed && !Transfer.Valid(staged,e))throw new InvalidDataException();
            }
        }

        internal void Prepare(CancellationToken cancel, Action<long,long,bool> report)
        {
            Directory.CreateDirectory(cache);
            long prior=0, total=Total;
            bool full=false;
            var transfer=new Transfer(Release,cache,cancel,n=>report(prior+n,total,full));
            if(UsePatch)
            {
                PreparePatch(transfer,cancel);
                report(total,total,false);
                return;
            }
            foreach(var entry in Changed)
            {
                transfer.Stage(entry,Temp(entry,".new"),delegate {
                    prior=0; total=Release.bytes; full=true; report(0,total,true);
                });
                if(full)prior=total;
                else prior+=Transfer.NetworkBytes(entry);
                report(prior,total,full);
            }
        }

        internal void CheckStaged(CancellationToken token)
        {
            foreach(var e in Changed)
            {
                token.ThrowIfCancellationRequested();
                if(!Transfer.Valid(Temp(e,".new"),e))throw new InvalidDataException();
            }
        }

        internal FileStream Lock()
        {
            return new FileStream(Transfer.Safe(Work,"active.lock"),FileMode.OpenOrCreate,
                FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);
        }

        internal bool UnfinishedInstall {get {return File.Exists(journal) || File.Exists(completed);}}

        internal static bool CoreMatches(string root,EncoreRelease release)
        {
            // Leave the large data files for an explicit full scan.
            foreach(string name in new[]{EncoreRelease.Player,EncoreRelease.Runtime,EncoreRelease.Tool,
                "IronKillhouse_Data/globalgamemanagers"})
            {
                var file=Array.Find(release.files,e=>e.name==name);
                if(file==null || !Transfer.Valid(Transfer.Safe(root,name),file))return false;
            }
            return true;
        }

        internal string CreateRunner()
        {
            string runner=Transfer.Safe(Work,"runner.exe");
            var tool=Array.Find(Release.files,e=>e.name==EncoreRelease.Tool);
            string source=Changed.Contains(tool)?Temp(tool,".new"):Transfer.Safe(Root,tool.name);
            if(!Transfer.Valid(source,tool))throw new InvalidDataException();
            Transfer.Remove(runner);
            File.Copy(source,runner,false);
            if(!Transfer.Valid(runner,tool))throw new InvalidDataException();
            return runner;
        }

#if ENCORE_UPDATER
        void WriteJournal()
        {
            string writing=Transfer.Safe(Work,"writing.json");
            using(var s=new FileStream(writing,FileMode.Create,FileAccess.Write,FileShare.None))
            { s.Write(envelope,0,envelope.Length);s.Flush(true); }
            File.Move(writing,journal);
        }

        // Deny a second launch during the short file swap. Allow the existing
        // executable to be renamed into its rollback slot while the handle is open.
        FileStream HoldPlayer()
        {
            if(Running(Game))throw new IOException();
            if(!File.Exists(Game))return null;
            var guard=new FileStream(Game,FileMode.Open,FileAccess.Read,FileShare.Delete);
            try
            {
                if(Running(Game))throw new IOException();
                return guard;
            }
            catch {guard.Dispose();throw;}
        }

        void ReplaceStaged(FileEntry e)
        {
            string path=Transfer.Safe(Root,e.name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if(File.Exists(path))File.Move(path,Temp(e,".old"));
            else File.WriteAllText(Temp(e,".added"),"");
            File.Move(Temp(e,".new"),path);
        }

        internal void Install(Func<bool> trial)
        {
            if(Running(Game) || UnfinishedInstall)throw new IOException();
            if(!Release.CanApplyTo(InstalledVersion()))throw new InvalidDataException();
            CheckStaged(CancellationToken.None);
            // Validation can take several seconds. No journal or live file
            // changes if the player opened the game again during validation.
            bool started=false;
            try
            {
                using(HoldPlayer())
                {
                    WriteJournal();
                    started=true;
                    foreach(var e in Changed)
                        if(e.name!=EncoreRelease.Player)ReplaceStaged(e);
                    // Retire only previously published content that still matches its old digest.
                    foreach(var e in Release.retired)
                    {
                        string path=Transfer.Safe(Root,e.name);
                        if(File.Exists(path) && Transfer.Hash(path)==e.hash)File.Move(path,Temp(e,".old"));
                    }
                    var player=Changed.FirstOrDefault(e=>e.name==EncoreRelease.Player);
                    if(player!=null)ReplaceStaged(player);
                }
                // A file not scheduled for replacement can change while the download
                // is running. Only confirm a complete signed installation.
                byte[] buffer=new byte[131072];
                foreach(var entry in Release.files)
                {
                    string file=Transfer.Safe(Root,entry.name);
                    if(!File.Exists(file) || Transfer.Hash(file,CancellationToken.None,buffer)!=entry.hash)
                        throw new InvalidDataException();
                }
                if(VersionAt(Game)!=Release.version || Running(Game) || !trial())throw new InvalidDataException();
                File.Move(journal,completed);
            }
            catch
            {
                if(started && !Running(Game))Rollback();
                throw;
            }
            Clean();
        }

        void Rollback()
        {
            var player=Release.files.First(e=>e.name==EncoreRelease.Player);
            bool replacePlayer=File.Exists(Temp(player,".old")) || File.Exists(Temp(player,".added"));
            if(replacePlayer && File.Exists(Game) && !Transfer.Valid(Game,player))throw new IOException();
            using(HoldPlayer())
            {
                foreach(var e in managed.Reverse())
                    if(e.name!=EncoreRelease.Player)RestoreEntry(e);
                // Rename the trial player away before restoring the old one.
                // The open handle allows a rename but prevents a second launch.
                if(replacePlayer && File.Exists(Game))File.Move(Game,Temp(player,".new"));
                if(File.Exists(Temp(player,".old")))File.Move(Temp(player,".old"),Game);
                Transfer.Remove(Temp(player,".added"));
            }
            File.Delete(journal);
            Clean();
        }

        void RestoreEntry(FileEntry e)
        {
            string path=Transfer.Safe(Root,e.name);
            string old=Temp(e,".old"), added=Temp(e,".added");
            if(!File.Exists(old) && !File.Exists(added))return;
            if(File.Exists(path))
            {
                if(!Transfer.Valid(path,e))throw new IOException();
                File.Delete(path);
            }
            if(File.Exists(old))File.Move(old,path);
            Transfer.Remove(added);
        }

        internal static void Recover(string folder)
        {
            string parent=Transfer.Safe(folder,EncoreRelease.Work);
            foreach(string name in new[]{"installed.json","pending.json"})
            {
                string path=Transfer.Safe(parent,name);
                if(!File.Exists(path))continue;
                if(new FileInfo(path).Length>EncoreRelease.Limit)throw new InvalidDataException();
                var instance=new Installation(folder,File.ReadAllBytes(path));
                if(name=="installed.json")instance.Clean();
                else
                {
                    if(Running(instance.Game))throw new IOException();
                    instance.Rollback();
                }
            }
        }

        void Clean()
        {
            foreach(var e in managed)
            {
                Transfer.Remove(Temp(e,".old"));
                Transfer.Remove(Temp(e,".added"));
                Transfer.Remove(Temp(e,".new"));
                Transfer.Remove(Transfer.Safe(cache,e.hash+".part"));
            }
            Transfer.Remove(Transfer.Safe(cache,Release.hash+".zip.part"));
            if(Release.patchBytes>0)Transfer.Remove(Transfer.Safe(cache,Release.patchHash+".patch"));
            if(Directory.Exists(cache) && !Directory.EnumerateFileSystemEntries(cache).Any())Directory.Delete(cache);
            Transfer.Remove(completed);
        }

        internal bool LaunchAndCheck()
        {
            string id=Guid.NewGuid().ToString("N");
            string flag=Transfer.Safe(Work,id+".ready");
            using(var player=Process.Start(new ProcessStartInfo(Game,"-encoreTrial "+id) {
                WorkingDirectory=Root, UseShellExecute=false
            }))
            {
                if(player==null)return false;
                var clock=Stopwatch.StartNew();
                while(!player.WaitForExit(250))
                {
                    if(File.Exists(flag))
                    {
                        try
                        {
                            if(File.ReadAllText(flag)==Release.version)
                            {
                                Transfer.Remove(flag);
                                return !player.WaitForExit(1200);
                            }
                        }
                        catch(IOException) {}
                    }
                    if(clock.Elapsed.TotalSeconds>120)
                    {
                        // A responsive game may be on a very slow disk. Never terminate
                        // somebody's game. Pending installs are recoverable on the next run.
                        return false;
                    }
                }
                return false;
            }
        }
#endif
    }
}

// Separate integration-test entry point. Not compiled into EncoreUpdate.exe.
// Takes a disposable copy, a signed feed and its ZIP. Never uses the live player.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Security.Cryptography;

namespace TacOps.Updates
{
    static class Checks
    {
        static void Require(bool ok,string label)
        {
            if(!ok)throw new Exception(label);
            Console.WriteLine("OK "+label);
        }

        internal static void Seed(Installation app,string archive, string patch)
        {
            string dir=Transfer.Safe(app.Work,app.Release.hash);
            Directory.CreateDirectory(dir);
            if(app.UsePatch)
            {
                File.Copy(patch,Transfer.Safe(dir,app.Release.patchHash+".patch"),true);
                return;
            }
            using(var file=File.OpenRead(archive))
            foreach(var e in app.Changed)
            {
                var path=Transfer.Safe(dir,e.hash+".part");
                if(e.packed==0 || File.Exists(path))continue;
                using(var target=File.Create(path))
                {
                    file.Position=e.offset;
                    long left=e.packed;
                    byte[] buf=new byte[65536];
                    while(left>0)
                    {
                        int n=file.Read(buf,0,(int)Math.Min(left,buf.Length));
                        if(n==0)throw new EndOfStreamException();
                        target.Write(buf,0,n);left-=n;
                    }
                }
            }
        }

        static void Main(string[] args)
        {
            var folder=Path.GetFullPath(args[0]);
            if(!File.Exists(Path.Combine(folder,".disposable-fixture")))throw new Exception("Expected a disposable fixture");
            var signed=File.ReadAllBytes(args[1]);
            var app=new Installation(folder,signed);
            var c=CancellationToken.None;
            string old=Installation.VersionAt(app.Game);
            Require(app.Release.NewerThan(old) && !app.Release.NewerThan(app.Release.version),"version ordering");
            Require(Transfer.Hash(args[2])==app.Release.hash,"signed ZIP digest");
            var bad=(byte[])signed.Clone();
            bad[26]=bad[26]==65?(byte)66:(byte)65;
            bool refused=false;
            try{EncoreRelease.Read(bad);}catch(CryptographicException){refused=true;}
            Require(refused,"refused modified metadata");
            foreach(string path in new[]{"../other","file:extra","sub/./file","sub\\file"})
            {
                refused=false;
                try{Transfer.Safe(folder,path);}catch(InvalidDataException){refused=true;}
                Require(refused,"refused unsafe path");
            }
            app.Plan(c);
            Require(app.Changed.Count>0 && app.Total<app.Release.bytes,"incremental plan");
            Console.WriteLine("Changed files "+app.Changed.Count+" compressed bytes "+app.Total);
            var before=app.Changed.Select(e=>Transfer.Safe(folder,e.name)).ToDictionary(x=>x,x=>File.Exists(x)?Transfer.Hash(x):null);
            Require(app.UsePatch,"using block patch");
            Seed(app,args[2],args[3]);
            var first=app.Changed.First(e=>e.packed>1);
            string partial=Transfer.Safe(app.Work,app.Release.hash+"/"+app.Release.patchHash+".patch");
            using(var f=File.Open(partial,FileMode.Open,FileAccess.ReadWrite))
            {int original=f.ReadByte();f.Position=0;f.WriteByte((byte)(original^1));}
            refused=false;
            try{app.Prepare(c,delegate{});}catch(InvalidDataException){refused=true;}
            Require(refused && !File.Exists(partial),"bad segment rejected before install");
            Seed(app,args[2],args[3]);app.Prepare(c,delegate{});
            bool trial=false;
            try{app.Install(delegate{trial=true;return false;});}catch(InvalidDataException){}
            Require(trial && before.All(kv=>kv.Value==null?!File.Exists(kv.Key):Transfer.Hash(kv.Key)==kv.Value),"failed boot restored original bytes");
            var extra=app.Release.files.First(e=>String.IsNullOrEmpty(e.basis) && e.name.EndsWith(".dll"));
            File.Delete(Transfer.Safe(folder,extra.name));
            app.Plan(c);
            Require(!app.UsePatch,"missing file falls back to ZIP ranges");
            Seed(app,args[2],args[3]);app.Prepare(c,delegate{});
            app.Install(delegate{return true;});
            Require(app.Release.files.All(e=>Transfer.Valid(Transfer.Safe(folder,e.name),e)),"every installed file matches signed release");
            app.Plan(c);
            Require(app.Changed.Count==0 && File.Exists(Path.Combine(folder,".disposable-fixture")),"unchanged files and player content preserved");
            Require(Directory.GetFileSystemEntries(app.Work).Length==0,"transaction cleanup");
        }
    }
}

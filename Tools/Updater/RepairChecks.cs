// Run on a disposable copy of the target release. Never launch the player.
using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

namespace TacOps.Updates
{
    static class RepairChecks
    {
        static void Require(bool ok,string label)
        {
            if(!ok)throw new Exception(label);
            Console.WriteLine("OK "+label);
        }

        static EncoreDownload.Snapshot Run(EncoreDownload job,string version)
        {
            job.Start(version,CancellationToken.None);
            if(!SpinWait.SpinUntil(delegate {
                var p=job.Status.Phase;
                return p!=DownloadPhase.Inspecting && p!=DownloadPhase.Downloading && p!=DownloadPhase.Checking;
            },180000))throw new TimeoutException();
            return job.Status;
        }

        static void SupplyRanges(Installation plan,string archive)
        {
            Require(!plan.UsePatch,"a same-version repair never applies the previous version's block patch");
            if(archive!=null)Checks.Seed(plan,archive,null);
        }

        static int Main(string[] args)
        {
            try
            {
                string folder=Path.GetFullPath(args[0]);
                if(!File.Exists(Transfer.Safe(folder,".disposable-fixture")))throw new Exception("Expected a disposable copy");
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                byte[] signed=File.ReadAllBytes(args[1]);
                var version=Installation.VersionAt(Transfer.Safe(folder,EncoreRelease.Player));
                string archive=args.Length>=3 && args[2]!="-"?args[2]:null;
                Require(version==EncoreRelease.Read(signed).version,"same version as the signed release");
                if(archive!=null)Require(Transfer.Hash(archive)==EncoreRelease.Read(signed).hash,"verified offline ZIP");
                if(args.Length==4 && args[3]=="--refresh")
                {
                    var refresh=new EncoreDownload(folder,signed,version);
                    var scan=Run(refresh,version);
                    Require(scan.Phase==DownloadPhase.RepairAvailable && scan.Changed>0 &&
                        scan.Total<refresh.Plan.Release.bytes,"same-version reissue offers a selective repair");
                    foreach(var entry in refresh.Plan.Changed)Console.WriteLine(entry.name+" "+entry.packed);
                    Console.WriteLine("Total repair bytes "+scan.Total);
                    SupplyRanges(refresh.Plan,archive);
                    Require(Run(refresh,version).Phase==DownloadPhase.Ready,"refresh staged");
                    refresh.Plan.Install(delegate{return true;});
                    refresh.Plan.Plan(CancellationToken.None);
                    Require(refresh.Plan.Changed.Count==0 && Installation.CoreMatches(folder,refresh.Plan.Release) &&
                        Installation.VersionAt(refresh.Plan.Game)==version,"reissue converges with no repeated repair");
                    return 0;
                }
                bool refused=false;
                byte[] changed=(byte[])signed.Clone();
                changed[26]=changed[26]==65?(byte)66:(byte)65;
                try {EncoreRelease.Read(changed);}
                catch(CryptographicException){refused=true;}
                Require(refused,"tampered release metadata rejected");
                refused=false;
                try {new EncoreDownload(folder,signed,"999.0.0");}
                catch(InvalidDataException){refused=true;}
                Require(refused,"never downgrade a newer build");
                var job=new EncoreDownload(folder,signed,version);
                Require(Installation.CoreMatches(folder,job.Plan.Release),"fast startup check accepts the official player");
                job.Start(version,new CancellationToken(true));
                Require(SpinWait.SpinUntil(()=>job.Status.Phase==DownloadPhase.Paused,5000) &&
                    job.Status.InspectOnly,"cancelled scan never approves a download");
                var result=Run(job,version);
                Require(result.Phase==DownloadPhase.Verified && result.Received==job.Plan.Release.files.Length &&
                    job.Plan.Changed.Count==0 && job.Plan.Total==0,
                    "a clean installation verifies without downloading or restarting");
                string runtime=Transfer.Safe(folder,EncoreRelease.Runtime);
                byte[] bytes=File.ReadAllBytes(runtime);
                bytes[bytes.Length-1]^=1;
                File.WriteAllBytes(runtime,bytes);
                string damaged=Transfer.Hash(runtime);
                Require(!Installation.CoreMatches(folder,job.Plan.Release),"startup check detects a mismatched menu");
                job=new EncoreDownload(folder,signed,version);
                result=Run(job,version);
                Require(result.Phase==DownloadPhase.RepairAvailable && result.Changed==1 && job.Plan.Changed.Count==1 &&
                    job.Plan.Changed[0].name==EncoreRelease.Runtime && !job.Plan.UsePatch &&
                    job.Plan.Total==job.Plan.Changed[0].packed &&
                    !Directory.Exists(Transfer.Safe(job.Plan.Work,job.Plan.Release.hash)) && Transfer.Hash(runtime)==damaged,
                    "same-length runtime mismatch requires confirmation before download");
                Console.WriteLine("Runtime only: "+job.Plan.Total+" download bytes");
                SupplyRanges(job.Plan,archive);
                result=Run(job,version);
                Require(result.Phase==DownloadPhase.Ready && !result.Full && Transfer.Hash(runtime)==damaged,
                    "replacement verified before live files change ("+result.Phase+")");
                bool tried=false;
                try {job.Plan.Install(delegate {tried=true;return false;});}
                catch(InvalidDataException){}
                Require(tried && !job.Plan.UnfinishedInstall && Transfer.Hash(runtime)==damaged,
                    "failed trial restores exact original even for the same version");
                var helper=Transfer.Safe(folder,EncoreRelease.Tool);
                File.Delete(helper);
                job=new EncoreDownload(folder,signed,version);
                result=Run(job,version);
                Require(result.Phase==DownloadPhase.RepairAvailable && result.Changed==2 && job.Plan.Changed.Count==2,
                    "missing updater and damaged runtime are both detected");
                SupplyRanges(job.Plan,archive);
                result=Run(job,version);
                Require(result.Phase==DownloadPhase.Ready && !result.Full,"repair prepares only two entries");
                string runner=job.Plan.CreateRunner();
                Require(!File.Exists(helper) && Transfer.Valid(runner,
                    Array.Find(job.Plan.Release.files,e=>e.name==EncoreRelease.Tool)),
                    "missing helper uses a verified staged installer for the restart");
                File.Delete(runner);
                string config=Transfer.Safe(folder,"IronKillhouse_Data/boot.config");
                byte[] original=File.ReadAllBytes(config);
                File.WriteAllText(config,"outdated");
                tried=false;
                try {job.Plan.Install(delegate {tried=true;return true;});}
                catch(InvalidDataException){}
                finally {File.WriteAllBytes(config,original);}
                Require(!tried && !job.Plan.UnfinishedInstall && !File.Exists(helper) && Transfer.Hash(runtime)==damaged,
                    "a file changed during download prevents launch and rolls back the repair");
                job=new EncoreDownload(folder,signed,version);
                Run(job,version);
                SupplyRanges(job.Plan,archive);
                Require(Run(job,version).Phase==DownloadPhase.Ready,"retry after rollback");
                job.Plan.Install(delegate{return true;});
                job.Plan.Plan(CancellationToken.None);
                Require(job.Plan.Changed.Count==0 && job.Plan.Total==0 && File.Exists(helper) &&
                    File.Exists(Transfer.Safe(folder,".disposable-fixture")) && !job.Plan.UnfinishedInstall &&
                    Directory.GetFileSystemEntries(job.Plan.Work).Length==0,"valid installation, extras preserved, no transaction residue");
                var plan=new Installation(folder,signed);
                File.Delete(plan.Game);
                plan.Plan(CancellationToken.None);
                Require(plan.Changed.Count==1 && plan.Changed[0].name==EncoreRelease.Player && plan.Total>0,
                    "missing player with a matching version record");
                SupplyRanges(plan,archive);
                plan.Prepare(CancellationToken.None,delegate{});
                plan.Install(delegate{return true;});
                Require(Installation.VersionAt(plan.Game)==version,"player restored from the verified release");
                return 0;
            }
            catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}

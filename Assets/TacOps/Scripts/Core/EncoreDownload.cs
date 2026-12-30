using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace TacOps.Updates
{
    internal enum DownloadPhase { Inspecting, Verified, RepairAvailable, Downloading, Checking, Paused, Ready, NetworkError, FileError, Invalid, Recovery }

    // The Unity thread only reads snapshots. All hashing, transfer and reconstruction
    // happen off the render thread and leave the running game's files untouched.
    internal sealed class EncoreDownload
    {
        internal struct Snapshot
        {
            internal DownloadPhase Phase;
            internal long Received, Total;
            internal bool Full, InspectOnly;
            internal int Changed;
        }

        readonly object sync=new object();
        Snapshot state;
        CancellationTokenSource stop;
        bool downloadApproved;
        internal readonly bool Repair;
        internal Snapshot Status {get {lock(sync)return state;}}
        internal readonly Installation Plan;

        internal EncoreDownload(string root, byte[] envelope, string current)
        {
            Plan=new Installation(root,envelope);
            if(!Plan.Release.CanApplyTo(current))throw new InvalidDataException();
            Repair=Plan.Release.version==current;
            downloadApproved=!Repair;
        }

        internal void Start(string current, CancellationToken exit)
        {
            CancellationToken token;
            lock(sync)
            {
                if(stop!=null || state.Phase==DownloadPhase.Ready)return;
                if(state.Phase==DownloadPhase.RepairAvailable)downloadApproved=true;
                stop=CancellationTokenSource.CreateLinkedTokenSource(exit);
                token=stop.Token;
                state=new Snapshot{Phase=DownloadPhase.Inspecting,InspectOnly=!downloadApproved};
            }
            Task.Run(()=>Run(current,token));
        }

        internal void Pause()
        {
            CancellationTokenSource cancel;
            lock(sync)cancel=stop;
            try {if(cancel!=null)cancel.Cancel();}
            catch(ObjectDisposedException){} // Completion won the race.
        }

        void Report(long received,long total,bool full)
        {
            lock(sync)state=new Snapshot{
                Phase=received==total?DownloadPhase.Checking:DownloadPhase.Downloading,
                Received=received,Total=total,Full=full
            };
        }

        void Run(string current,CancellationToken token)
        {
            DownloadPhase result=DownloadPhase.FileError;
            try
            {
                using(Plan.Lock())
                {
                    if(Plan.UnfinishedInstall){result=DownloadPhase.Recovery;return;}
                    Plan.Plan(token,current,(done,count)=>{
                        lock(sync){state.Received=done;state.Total=count;}
                    });
                    token.ThrowIfCancellationRequested();
                    if(Plan.Changed.Count==0){result=DownloadPhase.Verified;return;}
                    if(!downloadApproved)
                    {
                        result=DownloadPhase.RepairAvailable;
                        return;
                    }
                    Report(0,Plan.Total,false);
                    Plan.Prepare(token,Report);
                    token.ThrowIfCancellationRequested();
                    Plan.CheckStaged(token);
                    result=DownloadPhase.Ready;
                }
            }
            catch(OperationCanceledException){result=DownloadPhase.Paused;}
            catch(WebException){result=DownloadPhase.NetworkError;}
            catch(InvalidDataException){result=DownloadPhase.Invalid;}
            catch(CryptographicException){result=DownloadPhase.Invalid;}
            catch(Exception){result=DownloadPhase.FileError;}
            finally
            {
                lock(sync)
                {
                    state.Phase=token.IsCancellationRequested?DownloadPhase.Paused:result;
                    if(state.Phase==DownloadPhase.RepairAvailable)
                    {
                        state.Changed=Plan.Changed.Count;
                        state.Received=0;
                        state.Total=Plan.Total;
                    }
                    stop.Dispose();
                    stop=null;
                }
            }
        }
    }
}

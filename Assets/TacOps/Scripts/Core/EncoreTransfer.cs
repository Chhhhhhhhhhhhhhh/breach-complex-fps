using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

namespace TacOps.Updates
{
    // A range covers raw compressed ZIP entry data. Offsets and hashes are
    // authenticated by the same signed index as the target version.
    internal sealed class Transfer
    {
        readonly CancellationToken cancel;
        readonly Action<long> progress;
        readonly string cache;
        readonly EncoreRelease release;
        string url;
        public bool Full {get; private set;}

        internal Transfer(EncoreRelease release, string cache, CancellationToken cancel, Action<long> progress)
        {
            this.release=release; this.cache=cache; this.cancel=cancel; this.progress=progress;
            url=release.ArchiveUrl();
        }

        static HttpWebRequest Request(string url)
        {
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.UserAgent="IronKillhouse-Encore-Update/1";
            req.Timeout=18000;
            req.ReadWriteTimeout=25000;
            req.MaximumAutomaticRedirections=5;
            req.Headers[HttpRequestHeader.CacheControl]="no-cache";
            return req;
        }

#if ENCORE_UPDATER
        // The optional repair build carries one signed release and a few of its
        // payloads. The installed updater has no resources and follows latest.
        const string BundledIndex="Encore-Win64.json";
        static readonly System.Collections.Generic.HashSet<string> bundled=
            new System.Collections.Generic.HashSet<string>(typeof(Transfer).Assembly.GetManifestResourceNames());
        internal static bool Pinned {get{return bundled.Contains(BundledIndex);}}

        internal static byte[] ReadFeed(CancellationToken cancel)
        {
            if(Pinned)
            {
                cancel.ThrowIfCancellationRequested();
                using(var stream=typeof(Transfer).Assembly.GetManifestResourceStream(BundledIndex))
                using(var reader=new BinaryReader(stream))
                {
                    if(stream.Length>EncoreRelease.Limit)throw new InvalidDataException();
                    return reader.ReadBytes((int)stream.Length);
                }
            }
            var request=Request(EncoreRelease.Feed);
            using(cancel.Register(request.Abort))
            using(var res=(HttpWebResponse)request.GetResponse())
            using(var stream=res.GetResponseStream())
            using(var memory=new MemoryStream())
            {
                if(res.StatusCode!=HttpStatusCode.OK || res.ResponseUri.Scheme!="https" ||
                    res.ContentLength>EncoreRelease.Limit)throw new InvalidDataException();
                byte[] b=new byte[16384];
                int n;
                while((n=stream.Read(b,0,b.Length))!=0)
                {
                    if(memory.Length+n>EncoreRelease.Limit)throw new InvalidDataException();
                    memory.Write(b,0,n);
                }
                return memory.ToArray();
            }
        }

#endif
        internal static long NetworkBytes(EncoreRelease.Entry e)
        {
#if ENCORE_UPDATER
            if(Pinned && bundled.Contains("payload."+e.hash))return 0;
#endif
            return e.packed;
        }

        internal static string Hash(string path, CancellationToken token=default(CancellationToken), byte[] buffer=null)
        {
            using(var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var algo=SHA256.Create())
            {
                if(buffer==null)buffer=new byte[65536];
                int count;
                while((count=s.Read(buffer,0,buffer.Length))>0)
                {
                    token.ThrowIfCancellationRequested();
                    algo.TransformBlock(buffer,0,count,buffer,0);
                }
                algo.TransformFinalBlock(buffer,0,0);
                return BitConverter.ToString(algo.Hash).Replace("-","").ToLowerInvariant();
            }
        }

        internal static bool Valid(string file, EncoreRelease.Entry e)
        {
            var info=new FileInfo(file);
            return info.Exists && info.Length==e.bytes && Hash(file)==e.hash;
        }

        internal static string Safe(string root, string relative)
        {
            if(String.IsNullOrEmpty(relative) || relative.Length>225 || relative.Contains("\\") ||
                Path.IsPathRooted(relative))throw new InvalidDataException();
            string current=root;
            foreach(string part in relative.Split('/'))
            {
                if(part=="" || part=="." || part==".." || part.EndsWith(".") || part.EndsWith(" ") ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new InvalidDataException();
                current=Path.Combine(current,part);
                try
                {
                    if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
                }
                catch(FileNotFoundException) {}
                catch(DirectoryNotFoundException) {}
            }
            return current;
        }

        internal static void Remove(string file)
        {
            if(File.Exists(file)) File.Delete(file);
        }

        // Return false if the server ignores Range. A 200 response is never appended.
        internal bool Download(string target, long offset, long count, bool entire)
        {
            for(int attempt=0; ; attempt++)
            {
                cancel.ThrowIfCancellationRequested();
                long done=File.Exists(target)?new FileInfo(target).Length:0;
                if(done==count)return true;
                if(done>count){ Remove(target); done=0; }
                if(done>0)progress(done);
                var req=Request(url);
                if(!entire || done>0)req.AddRange(offset+done,offset+count-1);
                try
                {
                    using(cancel.Register(req.Abort))
                    using(var response=(HttpWebResponse)req.GetResponse())
                    {
                        if(response.ResponseUri.Scheme!="https")throw new InvalidDataException();
                        if(response.StatusCode==HttpStatusCode.OK)
                        {
                            if(!entire)return false;
                            done=0;
                        }
                        else if(response.StatusCode!=HttpStatusCode.PartialContent ||
                            response.Headers["Content-Range"]!="bytes "+(offset+done)+"-"+(offset+count-1)+"/"+(entire?count:release.bytes))
                            throw new InvalidDataException();
                        if(response.ContentLength>=0 && response.ContentLength!=count-done)throw new InvalidDataException();
                        // Cache only in memory. GitHub's signed redirect has a short lifetime.
                        url=response.ResponseUri.AbsoluteUri;
                        using(var input=response.GetResponseStream())
                        using(var output=new FileStream(target,done==0?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.None))
                        {
                            byte[] buffer=new byte[128*1024];
                            while(done<count)
                            {
                                cancel.ThrowIfCancellationRequested();
                                int n=input.Read(buffer,0,(int)Math.Min(buffer.Length,count-done));
                                if(n==0)throw new EndOfStreamException();
                                output.Write(buffer,0,n);
                                done+=n; progress(done);
                            }
                            output.Flush(true);
                        }
                        return true;
                    }
                }
                catch(Exception e)
                {
                    cancel.ThrowIfCancellationRequested();
                    var web=e as WebException;
                    if(web!=null && web.Response!=null)web.Response.Dispose();
                    if(attempt>=2 || (!(e is WebException) && !(e is IOException)))throw;
                    url=target.EndsWith(".patch",StringComparison.Ordinal)?PatchUrl():release.ArchiveUrl();
                    cancel.WaitHandle.WaitOne(750*(attempt+1));
                }
            }
        }

        string PatchUrl(){return EncoreRelease.Repository+"/releases/download/v"+release.version+"/Encore-Delta.bin";}

        internal void DownloadPatch(string path)
        {
            url=PatchUrl();
            Download(path,0,release.patchBytes,true);
            if(Hash(path)!=release.patchHash){Remove(path);throw new InvalidDataException();}
        }

        internal void Stage(EncoreRelease.Entry item, string staged, Action fullFallback)
        {
            cancel.ThrowIfCancellationRequested();
            if(Valid(staged,item))return;
            Remove(staged);
#if ENCORE_UPDATER
            if(item.packed>0 && NetworkBytes(item)==0)
            {
                using(var packed=typeof(Transfer).Assembly.GetManifestResourceStream("payload."+item.hash))
                using(var source=new DeflateStream(packed,CompressionMode.Decompress))
                    Unpack(item,staged,source);
                return;
            }
#endif
            string part=Safe(cache,item.hash+".part");
            string whole=Safe(cache,release.hash+".zip.part");
            bool needWhole=!Full && (File.Exists(whole) || (item.packed>0 &&
                !Download(part,item.offset,item.packed,false)));
            if(needWhole)
            {
                fullFallback();
                Download(whole,0,release.bytes,true);
                if(Hash(whole)!=release.hash){Remove(whole);throw new InvalidDataException();}
                Full=true;
            }
            try
            {
                if(item.packed==0)Unpack(item,staged,Stream.Null);
                else
                using(var f=File.OpenRead(Full?whole:part))
                {
                    if(Full)f.Position=item.offset;
                    using(var source=item.method==8?(Stream)new DeflateStream(f,CompressionMode.Decompress):f)
                        Unpack(item,staged,source);
                }
                Remove(part);
            }
            catch(InvalidDataException) {Remove(part);Remove(staged);throw;}
        }

        void Unpack(EncoreRelease.Entry item,string staged,Stream source)
        {
            using(var output=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                byte[] buf=new byte[131072];
                long left=item.bytes;
                while(left>0)
                {
                    cancel.ThrowIfCancellationRequested();
                    int n=source.Read(buf,0,(int)Math.Min(left,buf.Length));
                    if(n==0)throw new InvalidDataException();
                    output.Write(buf,0,n);
                    left-=n;
                }
                output.Flush(true);
            }
            if(!Valid(staged,item))throw new InvalidDataException();
        }
    }
}

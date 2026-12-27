using System;
using System.IO;
using System.IO.Compression;

namespace TacOps.Updates
{
    // Producer only. Entries are in the same order as the signed index.
    // A zero tag copies an 8 KiB block from the old file, a one carries new bytes.
    public static class BuildDelta
    {
        public static void Write(string folder, string baseline, string[] names, string result)
        {
            byte[] a=new byte[8192], b=new byte[8192];
            using(var output=new DeflateStream(File.Create(result),CompressionLevel.Optimal))
            foreach(string name in names)
            {
                string previous=Path.Combine(baseline,name);
                using(var current=File.OpenRead(Path.Combine(folder,name)))
                using(var old=File.Exists(previous)?File.OpenRead(previous):Stream.Null)
                {
                    while(current.Position<current.Length)
                    {
                        int size=(int)Math.Min(a.Length,current.Length-current.Position);
                        current.ReadExactly(a,0,size);
                        bool same=old!=Stream.Null && old.Length-old.Position>=size;
                        if(same)
                        {
                            old.ReadExactly(b,0,size);
                            same=a.AsSpan(0,size).SequenceEqual(b.AsSpan(0,size));
                        }
                        output.WriteByte(same?(byte)0:(byte)1);
                        if(!same)output.Write(a,0,size);
                    }
                }
            }
        }
    }
}

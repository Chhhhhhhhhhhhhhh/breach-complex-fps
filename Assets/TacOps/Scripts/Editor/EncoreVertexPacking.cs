using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace TacOps.Editor
{
    // Keep a separate table per mesh. The complete attribute record is the key:
    // adjacent faces sharing a position may have different normals, material
    // bytes, light charts or bevel distances. Even signed zero is preserved.
    internal static class EncoreVertexPacking
    {
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        struct Vertex : IEquatable<Vertex>
        {
            public uint x,y,z,nx,ny,nz,colour,u,v,edge0,edge1;

            public bool Equals(Vertex b) =>
                x==b.x && y==b.y && z==b.z && nx==b.nx && ny==b.ny && nz==b.nz &&
                colour==b.colour && u==b.u && v==b.v && edge0==b.edge0 && edge1==b.edge1;

            public override bool Equals(object obj) => obj is Vertex b && Equals(b);

            public override int GetHashCode()
            {
                unchecked
                {
                    uint h=((x*16777619u)^y)*16777619u^z;
                    h=((h*16777619u^nx)*16777619u^ny)*16777619u^nz;
                    h=((h*16777619u^colour)*16777619u^u)*16777619u^v;
                    h=(h*16777619u^edge0)*16777619u^edge1;
                    return (int)(h^(h>>16));
                }
            }
        }

        // The importer's two temporary byte arrays are consumed in place.
        internal static void Upload(Mesh mesh, byte[] vertices, byte[] indices, int stride,
            VertexAttributeDescriptor[] layout)
        {
            if(stride<=0 || vertices.Length%stride!=0 || indices.Length%sizeof(int)!=0)
                throw new InvalidDataException("Incomplete district mesh.");
            int sourceCount=vertices.Length/stride;
            int count=sourceCount;
            var triangles=MemoryMarshal.Cast<byte,int>(indices.AsSpan());
            // Legacy layouts are copied as supplied. Never compare a prefix of
            // an unfamiliar record or carry a remap across a section boundary.
            bool pack=stride==44;
            int[] remap=pack ? new int[count] : null;
            if(pack)
            {
                var data=MemoryMarshal.Cast<byte,Vertex>(vertices.AsSpan());
                var unique=new Dictionary<Vertex,int>(count);
                for(int i=0;i<data.Length;i++)
                {
                    Vertex key=data[i];
                    if(!unique.TryGetValue(key,out int dst))
                    {
                        dst=unique.Count;
                        unique.Add(key,dst);
                        data[dst]=key;
                    }
                    remap[i]=dst;
                }
                count=unique.Count;
            }

            // Reserve 0xffff. With 65,535 vertices the last index is 65,534.
            ushort[] small=count<=ushort.MaxValue ? new ushort[triangles.Length] : null;
            for(int i=0;i<triangles.Length;i++)
            {
                int src=triangles[i];
                if((uint)src>=(uint)sourceCount)
                    throw new InvalidDataException("Invalid district mesh index.");
                int dst=pack ? remap[src] : src;
                if(small!=null)small[i]=(ushort)dst;
                else triangles[i]=dst;
            }

            const MeshUpdateFlags flags=MeshUpdateFlags.DontRecalculateBounds;
            mesh.SetVertexBufferParams(count,layout);
            mesh.SetVertexBufferData(vertices,0,0,count*stride,0,flags);
            mesh.SetIndexBufferParams(triangles.Length,small!=null ? IndexFormat.UInt16 : IndexFormat.UInt32);
            if(small!=null)mesh.SetIndexBufferData(small,0,0,small.Length,flags);
            else mesh.SetIndexBufferData(indices,0,0,indices.Length,flags);
        }
    }
}

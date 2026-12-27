using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TacOps.Editor
{
    /// <summary>Native BC7 mip chains. No unpack, resizing or compression on the player.</summary>
    [ScriptedImporter(1,"iktile")]
    public sealed class EncoreSurfaceImporter : ScriptedImporter
    {
        public const int Magic=0x314b5449;
        public const int Layers=22;
        public const string Colour="Assets/TacOps/Maps/SurfaceColour.iktile";
        public const string Relief="Assets/TacOps/Maps/SurfaceRelief.iktile";
        public static string Sky(string code)=>"Assets/Resources/Encore/Sky"+code+".iktile";
        public override void OnImportAsset(AssetImportContext ctx)
        {
            using var f=new BinaryReader(File.OpenRead(ctx.assetPath));
            if(f.ReadInt32()!=Magic)throw new InvalidDataException("Bad material header.");
            var w=f.ReadInt32(); var h=f.ReadInt32(); var count=f.ReadInt32();
            var linear=f.ReadBoolean();
            var label=Path.GetFileNameWithoutExtension(ctx.assetPath);
            Texture asset;
            if(w==2048&&h==2048&&count==Layers)
            {
                var layers=new Texture2DArray(w,h,count,TextureFormat.BC7,true,linear);
                for(int slice=0;slice<count;slice++)
                {
                    for(int m=0;m<layers.mipmapCount;++m)
                    {
                        int dx=Math.Max(1,(w>>m)/4),dy=Math.Max(1,(h>>m)/4);
                        var data=f.ReadBytes(dx*dy*16);
                        if(data.Length!=dx*dy*16)throw new EndOfStreamException();
                        layers.SetPixelData(data,m,slice);
                    }
                }
                layers.Apply(false,true);
                layers.wrapMode=TextureWrapMode.Repeat;
                layers.filterMode=FilterMode.Trilinear;
                layers.anisoLevel=12;
                layers.mipMapBias=-.31f;
                asset=layers;
            }
            else if(w==4096&&h==2048&&count==1&&linear)
            {
                var sky=new Texture2D(w,h,TextureFormat.BC7,true,true);
                sky.LoadRawTextureData(f.ReadBytes((int)(f.BaseStream.Length-f.BaseStream.Position)));
                sky.Apply(false,true);
                sky.wrapModeU=TextureWrapMode.Repeat;
                sky.wrapModeV=TextureWrapMode.Clamp;
                sky.filterMode=FilterMode.Trilinear;
                sky.anisoLevel=4;
                asset=sky;
            }
            else throw new InvalidDataException("Bad layer arrangement.");
            if(f.BaseStream.Position!=f.BaseStream.Length)throw new InvalidDataException("Unexpected material payload");
            asset.name=label;
            ctx.AddObjectToAsset("runtime",asset);
            ctx.SetMainObject(asset);
        }
    }

    public static class EncoreSurfaceBuilder
    {
        [Serializable] sealed class Map
        {
            public string file="",sha256="",use="";
            public int size=0;
        }
        [Serializable] sealed class Scan
        {
            public string id="",license="";
            public Map[] maps=null;
        }
        [Serializable] sealed class Library {public Scan[] sources=null;}
        const string Ledger="ArtSource/EncoreMaps/SurfaceProvenance.json";
        const string Root="QA/maps/scans/";
        const string Out="QA/maps/cooked/";
        static readonly string[] Keys={
            "asphalt_02","concrete_wall_006","green_metal_rust","metal_plate_02","weathered_brown_planks",
            "rock_face_03","snow_02","snow_03","asphalt_snow","metal_plate","slate_floor","brown_leather",
            "oak_veneer_02","rustic_stone_wall_02","worn_asphalt","concrete_floor_worn_001","pine_bark","chipped_concrete",
            "poly_wool_herringbone","wool_boucle","rough_wood","snow_05",
            "lago_disola","festival_island_dusk","shanghai_bund"
        };
        static string Hash(byte[] data)
        {
            using var sha=SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
        }
        static byte[] Read(Scan scan,string type)
        {
            var a=scan.maps.Single(t=>t.use==type);
            if(scan.license!="CC0-1.0"||a.file!=Path.GetFileName(a.file)||!a.file.StartsWith(scan.id+"_"))
                throw new InvalidDataException("Unexpected provenance for "+scan.id);
            var data=File.ReadAllBytes(Root+a.file);
            if(data.Length!=a.size||Hash(data)!=a.sha256)throw new InvalidDataException("Changed source "+a.file);
            return data;
        }
        static Color32[] Load(Scan scan,string use)
        {
            var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            try
            {
                if(!ImageConversion.LoadImage(t,Read(scan,use),false)||t.width!=2048 ||
                    (t.height!=2048&&t.height!=2091&&t.height!=2538))
                    throw new InvalidDataException(scan.id+" "+use+" has unexpected dimensions");
                Color32[] raw=t.GetPixels32();
                if(t.height==2048)return raw;
                // The two wool scans have non-square repeats. Preserve a full,
                // seamless repeat through a vertical filter in channel space.
                Color32[] fitted=new Color32[2048*2048];
                for(int y=0;y<2048;y++)
                {
                    float p=(y+.5f)*t.height/2048f-.5f;
                    int row=(int)p;
                    for(int x=0;x<2048;x++)
                    {
                        int offset=row*2048+x;
                        fitted[y*2048+x]=Color32.Lerp(raw[offset],raw[offset+2048],p-row);
                    }
                }
                return fitted;
            }
            finally { Object.DestroyImmediate(t); }
        }
        static void Write(string path,int w,int h,Color32[] pixels,bool linear)
        {
            Texture2D t=new Texture2D(w,h,TextureFormat.RGBA32,true,linear);
            try
            {
                t.SetPixels32(pixels); t.Apply(true);
                EditorUtility.CompressTexture(t,TextureFormat.BC7,TextureCompressionQuality.Normal);
                if(t.format!=TextureFormat.BC7||t.mipmapCount<12)throw new InvalidOperationException("BC7 mip encoding failed");
                File.WriteAllBytes(path,t.GetRawTextureData());
            }
            finally { Object.DestroyImmediate(t); }
        }
        static byte Quant(float x)=>(byte)Math.Clamp((int)(x+.5f),0,255);
        // Store neutral luminance at 124 sRGB. The palette in the mesh is
        // the reference albedo for each part. Keep the scan's local chroma,
        // including cool water spots, oxidised steel and weathered grain.
        static void Tile(Scan source,int slice)
        {
            string a=Out+source.id+".colour",b=Out+source.id+".relief";
            var c=Load(source,"Diffuse");var n=Load(source,"nor_gl");
            var r=Load(source,"Rough");var d=Load(source,"Displacement");var ao=Load(source,"AO");
            long sr=0,sg=0,sb=0,sh=0;
            int total=c.Length;
            for(int i=0;i<total;++i)
            {
                sr+=c[i].r;sg+=c[i].g;sb+=c[i].b;sh+=d[i].r;
            }
            float ar=(float)sr/total,ag=(float)sg/total,ab=(float)sb/total,ah=(float)sh/total;
            float gain=slice switch { 2=>.86f,3=>.86f,6=>1.46f,7=>.736f,10=>.74f,12=>2.94f,14=>.831f,18=>1.25f,19=>1.05f,20=>.991f,21=>1.142f,_=>1f };
            float xr=gain*124/Math.Max(28,ar),xg=gain*124/Math.Max(28,ag),xb=gain*124/Math.Max(28,ab);
            for(int i=0;i<total;++i)
            {
                var s=c[i];
                c[i]=new Color32(Quant(124+(s.r-ar)*xr),Quant(124+(s.g-ag)*xg),Quant(124+(s.b-ab)*xb),Quant(127+(d[i].r-ah)*1.22f));
                n[i]=new Color32(n[i].r,n[i].g,r[i].g,ao[i].r);
            }
            Write(a,2048,2048,c,false);
            Write(b,2048,2048,n,true);
            Debug.Log($"[Maps] Surface {slice,2} {source.id} mean {ar:F0} {ag:F0} {ab:F0}");
        }
        static string Line(BinaryReader f)
        {
            var line=new StringBuilder();
            while(line.Length<=16384)
            {
                byte x=f.ReadByte();
                if(x==10)return line.ToString().Trim();
                line.Append((char)x);
            }
            throw new InvalidDataException("HDR header too long");
        }
        // Read Radiance scan lines, preserving HDR values until the final
        // cube-root encoding. Use the same curve in the sky and IBL shaders.
        static void Panorama(Scan scan,int i)
        {
            using var f=new BinaryReader(new MemoryStream(Read(scan,"hdri")));
            while(Line(f)!=""){}
            if(Line(f)!="-Y 2048 +X 4096")throw new InvalidDataException("Unsupported latitude or longitude order");
            const int W=4096,H=2048;
            var dest=new Color32[W*H];
            float exposure=i==0?1.76f:i==1?.284f:.48f;
            var t=new byte[256*256];
            for(int k=0;k<t.Length;k++)
            {
                double v=(.5+(k&255))*Math.Pow(2,(k>>8)-136)*exposure/18;
                t[k]=Quant(255*(float)Math.Pow(Math.Min(1,v),1.0/3));
            }
            byte[] row=new byte[W*4];
            for(int y=H-1;y>=0;--y)
            {
                if(f.ReadByte()!=2||f.ReadByte()!=2||f.ReadByte()*256+f.ReadByte()!=W)
                    throw new InvalidDataException("Invalid RGBE data");
                for(int channel=0;channel<4;channel++)
                {
                    int offset=channel*W,remain=W;
                    while(remain>0)
                    {
                        int count=f.ReadByte();
                        bool run=count>128;
                        if(run)count-=128;
                        if(count<1||count>remain)throw new InvalidDataException("RGBE run out of bounds");
                        if(run)Array.Fill(row,f.ReadByte(),offset,count);
                        else if(f.Read(row,offset,count)!=count)throw new EndOfStreamException();
                        offset+=count; remain-=count;
                    }
                }
                for(int x=0;x<W;x++)
                {
                    int e=row[W*3+x]<<8;
                    dest[y*W+x]=new Color32(t[e+row[x]],t[e+row[W+x]],t[e+row[W*2+x]],255);
                }
            }
            Write(Out+scan.id+".sky",W,H,dest,true);
            Debug.Log("[Maps] Panorama "+scan.id);
        }
        static void Assemble(string dst,IEnumerable<string> data,bool linear,bool sky)
        {
            using var output=new BinaryWriter(File.Create(Out+Path.GetFileName(dst)));
            output.Write(EncoreSurfaceImporter.Magic);
            output.Write(sky?4096:2048);output.Write(2048);output.Write(sky?1:EncoreSurfaceImporter.Layers);
            output.Write(linear);
            foreach(var file in data)output.Write(File.ReadAllBytes(Out+file));
        }
        public static void Compile()
        {
            var scans=JsonUtility.FromJson<Library>(File.ReadAllText(Ledger)).sources;
            if(!scans.Select(s=>s.id).SequenceEqual(Keys))throw new InvalidDataException("Layer list does not match shader");
            Directory.CreateDirectory(Out);
            int n=EncoreSurfaceImporter.Layers;
            bool resume=Environment.GetCommandLineArgs().Contains("-resumeTiles");
            for(int i=0;i<n;i++)
            {
                string p=Out+scans[i].id;
                if(resume && File.Exists(p+".colour")&&File.Exists(p+".relief"))continue;
                Tile(scans[i],i);
                GC.Collect();
            }
            Assemble(EncoreSurfaceImporter.Colour,Keys.Take(n).Select(id=>id+".colour"),false,false);
            Assemble(EncoreSurfaceImporter.Relief,Keys.Take(n).Select(id=>id+".relief"),true,false);
            var codes=new[]{"09","07","03"};
            for(int i=0;i<3;i++)
            {
                var source=scans[n+i];
                if(!resume||!File.Exists(Out+source.id+".sky"))Panorama(source,i);
                Assemble(EncoreSurfaceImporter.Sky(codes[i]),new[]{source.id+".sky"},true,true);
                GC.Collect();
            }
            Debug.Log("[Maps] Encoded material arrays and panoramas.");
        }
        public static void Verify()
        {
            foreach(string path in new[]{EncoreSurfaceImporter.Colour,EncoreSurfaceImporter.Relief})
            {
                var a=AssetDatabase.LoadAssetAtPath<Texture2DArray>(path);
                if(!a || a.depth!=EncoreSurfaceImporter.Layers || a.width!=2048 || a.mipmapCount!=12 || a.format!=TextureFormat.BC7)
                    throw new IOException("Texture array not loaded "+path);
                Debug.Log($"[Maps] {a.name} {a.width}px x {a.depth} with {a.mipmapCount} levels, {a.graphicsFormat}, aniso {a.anisoLevel}.");
            }
            foreach(string id in new[]{"09","07","03"})
            {
                var sky=AssetDatabase.LoadAssetAtPath<Texture2D>(EncoreSurfaceImporter.Sky(id));
                if(!sky||sky.width!=4096||sky.height!=2048||sky.mipmapCount!=13||sky.format!=TextureFormat.BC7)
                    throw new IOException("Sky not loaded "+id);
            }
        }
    }
}

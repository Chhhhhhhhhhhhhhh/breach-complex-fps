using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace TacOps.Editor
{
    // Unity owns the resulting mesh, texture and material subassets. No map file
    // parsing, run-time welding or Blender dependency in the Windows player.
    [ScriptedImporter(11, "tacmap")]
    public sealed class EncoreMapImporter : ScriptedImporter
    {
        const int Stamp=20261227;
        public const string Folder = "Assets/TacOps/Maps";
        const string ShaderPath = "Assets/Resources/Encore/World.shader";
        public const string MeshRoot = "Encore architecture";
        static readonly VertexAttributeDescriptor[] Format = {
            new(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
            new(VertexAttribute.Normal,VertexAttributeFormat.Float32,3),
            new(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4),
            new(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2)
        };

        // Height of the first roof, slab or vehicle over each 15.6 cm cell.
        // Baked once on import. This is independent of the physics particle
        // budget and lets players see the storm through the doors and windows.
        const int ShelterEdge=1024;
        static void Shelter(Mesh mesh,byte[] height)
        {
            Vector3[] points=mesh.vertices;
            var tri=mesh.triangles;
            const float k=ShelterEdge/160f, o=ShelterEdge*.5f-.5f;
            for(int i=0;i<tri.Length;i+=3)
            {
                Vector3 a=points[tri[i]],b=points[tri[i+1]],c=points[tri[i+2]];
                if(a.y<-.07f&&b.y<-.07f&&c.y<-.07f)continue;
                Vector3 u=b-a,v=c-a;
                float d=u.x*v.z-u.z*v.x;
                if(Mathf.Abs(d)<.147f)continue;
                int minX=Mathf.Max(0,Mathf.CeilToInt(o+k*Mathf.Min(a.x,Mathf.Min(b.x,c.x))));
                int maxX=Mathf.Min(ShelterEdge-1,Mathf.FloorToInt(o+k*Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
                int minZ=Mathf.Max(0,Mathf.CeilToInt(o+k*Mathf.Min(a.z,Mathf.Min(b.z,c.z))));
                int maxZ=Mathf.Min(ShelterEdge-1,Mathf.FloorToInt(o+k*Mathf.Max(a.z,Mathf.Max(b.z,c.z))));
                for(int z=minZ;z<=maxZ;++z)
                for(int x=minX;x<=maxX;++x)
                {
                    float dx=(x-o)/k-a.x,dz=(z-o)/k-a.z;
                    float s=(dx*v.z-dz*v.x)/d,t=(dz*u.x-dx*u.z)/d;
                    if(s<-.0001f||t<-.0001f||s+t>1.0001f)continue;
                    int id=z*ShelterEdge+x;
                    int code=Mathf.Clamp(Mathf.RoundToInt(8*(a.y+s*u.y+t*v.y)+32),1,255);
                    if(height[id]<code)height[id]=(byte)code;
                }
            }
        }

        // The 3D firs carry a diffuse/cutout atlas. It is authored here in
        // shoot coordinates so the same geometry can be reused at every scale.
        static Texture2D Fir()
        {
            const int d=512;
            Color32[] pix=new Color32[d*d];
            var rng=new System.Random(9125);
            float Rand(float a,float b)=>Mathf.Lerp(a,b,(float)rng.NextDouble());
            void Dab(float x,float y,float r,int g,int snow)
            {
                int x0=Math.Max(0,(int)(x-r)),x1=Math.Min(d-1,(int)(x+r+1));
                int y0=Math.Max(0,(int)(y-r)),y1=Math.Min(d-1,(int)(y+r+1));
                for(int j=y0;j<=y1;++j)
                for(int i=x0;i<=x1;++i)
                {
                    float f=(i-x)*(i-x)+(j-y)*(j-y);
                    if(f>r*r)continue;
                    ref Color32 p=ref pix[j*d+i];
                    int ice=(int)(snow*(1-.339f*f/(r*r)));
                    p=new Color32((byte)g,(byte)Mathf.Max(p.g,ice),0,255);
                }
            }
            void Line(Vector2 a,Vector2 b,float radius,float end,int shade,int ice)
            {
                int count=Math.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)));
                for(int i=0;i<=count;++i)
                {
                    float t=(float)i/count;
                    var p=Vector2.Lerp(a,b,t);
                    Dab(p.x,p.y,Mathf.Lerp(radius,end,t),shade,ice);
                }
            }
            void Twig(Vector2 a,Vector2 dir,float leaf,int ice)
            {
                var ortho=new Vector2(dir.y,-dir.x).normalized;
                Line(a,a+dir,2.8f,1.3f,107,0);
                for(int j=0;j<34;++j)
                {
                    float t=Rand(0,.99f);
                    var p=a+t*dir;
                    var b=p+dir.normalized*Rand(.18f,.972f)*leaf+ortho*Rand(-1,1)*leaf*(1-t*.54f);
                    Line(p,b,Rand(1.4f,2.72f),.73f,(int)Rand(90,235),0);
                }
                if(ice>0)
                {
                    for(float t=.16f;t<.91f;t+=.092f)
                    {
                        var c=a+dir*t+ortho*Rand(-3.5f,3.5f);
                        Dab(c.x,c.y,Rand(.59f,1.12f)*leaf*(1-.6f*t),172,ice);
                    }
                }
            }
            Vector2 Stem(float t)=>new Vector2(251+12*Mathf.Sin(t*5),7+468*t);
            for(int u=0;u<30;++u)Line(Stem(u/30f),Stem((u+1)/30f),8-.16f*u,7-.16f*u,99,0);
            for(int sign=-1;sign<=1;sign+=2)
            for(int j=0;j<18;++j)
            {
                float t=(j+Rand(.21f,.93f))*.051f;
                float l=Rand(.76f,1.1f)*(1-.639f*t);
                Vector2 a=Stem(t),end=a+new Vector2(sign*l*174,l*Rand(113,174));
                var dir=end-a;
                Line(a,end,4.6f,1.82f,153,0);
                for(int n=0;n<15;n++)
                {
                    float p=n/15f;
                    Vector2 b=a+p*dir;
                    Vector2 v=dir.normalized*Rand(17,59)*l+new Vector2(sign,-.45f)*(n%2==0?1:-1)*Rand(7,43)*l;
                    Twig(b,v,18*l,rng.NextDouble()<.58?(int)Rand(148,255):0);
                }
                Twig(a,dir*.75f,18*l,rng.NextDouble()>.29f?245:0);
            }
            Twig(Stem(.885f),new Vector2(7,75),14.84f,216);
            Texture2D t0=new Texture2D(d,d,TextureFormat.RGBA32,true,true)
                {name="Rime",wrapMode=TextureWrapMode.Clamp,anisoLevel=2,filterMode=FilterMode.Trilinear};
            t0.SetPixels32(pix);t0.Apply(true,true);return t0;
        }

        [Serializable] sealed class Source
        {
            public float[] pos=null;
            public float size=0,flux=0,warm=0,range=0;
        }
        [Serializable] sealed class Photometry { public Source[] lights=null; }

        // A 4 m lighting cell keeps the six strongest nearby area lights.
        // The irradiance atlas supplies visibility. This grid restores the
        // view-dependent highlights lost in a purely diffuse bake.
        static Texture2D SpecularField(string survey,string id)
        {
            var sources=JsonUtility.FromJson<Photometry>(survey).lights;
            if(sources==null||sources.Length==0)throw new InvalidDataException("Missing fixtures.");
            var points=new Vector3[sources.Length];
            for(int k=0;k<sources.Length;k++)points[k]=SurveyPoint.Vec(sources[k].pos);
            const int Side=48, H=8,K=6,Width=Side*K*2;
            var texture=new Texture2D(Width,Side*H,TextureFormat.RGBAHalf,false,true)
            {
                filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,name="Lamp field "+id
            };
            var colors=new Color[Width*Side*H];
            var rank=new float[K];
            var fixtures=new int[K];
            for(int y=0;y<H;y++)
            for(int z=0;z<Side;z++)
            for(int x=0;x<Side;x++)
            {
                var origin=new Vector3((x-24)*4+2,y*4-4,(z-24)*4+2);
                Array.Clear(rank,0,K);
                for(int i=0;i<sources.Length;i++)
                {
                    Source a=sources[i];
                    float d2=(points[i]-origin).sqrMagnitude;
                    float limit=a.range+1.65f;
                    if(d2>=limit*limit)continue;
                    float t=1-d2/(limit*limit);
                    float v=t*t*Mathf.Pow(a.flux,.68f)/(.98f+d2);
                    if(v<=rank[K-1])continue;
                    int j=K-1;
                    while(j>0&&rank[j-1]<v)
                    {
                        rank[j]=rank[j-1];fixtures[j]=fixtures[j-1];--j;
                    }
                    rank[j]=v; fixtures[j]=i;
                }
                int offset=((y*Side+z)*Width+x*K*2);
                for(int j=0;j<K&&rank[j]>0;++j)
                {
                    int index=fixtures[j];
                    var s=sources[index]; var v=points[index];
                    colors[offset+2*j]=new Color(v.x,v.y,v.z,s.flux);
                    colors[offset+2*j+1]=new Color(1f/(s.range*s.range),s.warm,s.size,1);
                }
            }
            texture.SetPixels(colors);texture.Apply(false,true);
            return texture;
        }

        static void PivotSkin(SurveyPoint p,byte[] data,int stride)
        {
            Vector3 scale=p.name=="Breach"?new Vector3(p.w/1.24f,p.h/2.3f,1):Vector3.one*(p.scale>0?p.scale:1);
            Matrix4x4 toWorld=Matrix4x4.TRS(p.Pos,p.Rot,scale);
            if(p.name=="Breach")toWorld*=Matrix4x4.Translate(Vector3.up*1.14f);
            Matrix4x4 toLocal=toWorld.inverse,normal=toWorld.transpose;
            for(int j=0;j<data.Length;j+=stride)
            {
                var pair=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,Vector3>(new Span<byte>(data,j,24));
                pair[0]=toLocal.MultiplyPoint3x4(pair[0]);
                pair[1]=normal.MultiplyVector(pair[1]).normalized;
                if(pair[0].sqrMagnitude>6.5f||pair[1].sqrMagnitude<.95f)
                    throw new InvalidDataException("Prop outside its local bounds "+p.skin+" "+p.name+" "+pair[0]);
            }
        }

        // Declare the dependencies before importing any district. On a clean
        // checkout Unity must finish importing the texture arrays first.
        static string[] GatherDependenciesFromSourceFile(string assetPath) => new string[]{
            EncoreSurfaceImporter.Colour,EncoreSurfaceImporter.Relief,
            EncoreSurfaceImporter.Sky(Path.GetFileNameWithoutExtension(assetPath)),
            "Assets/TacOps/Maps/Imprints.png",ShaderPath,
            "Assets/Resources/Encore/SafetyGlass.shader","Assets/Resources/Encore/Glare.shader",
            "Assets/Resources/Encore/Updraft.shader"
        };

        [Serializable] sealed class ContactSet { public Contact[] profiles; }
        [Serializable] sealed class Contact
        {
            public string name;
            public int layer;
            public float[] vertices;
            public int[] indices;
        }

        // Only load this extra geometry on import. The player receives cooked
        // static colliders, without a second copy of the render mesh or JSON.
        static void ImportContacts(AssetImportContext ctx, string json)
        {
            var profiles=JsonUtility.FromJson<ContactSet>(json).profiles;
            if(profiles==null)return;
            foreach(var p in profiles)
            {
                if((p.layer!=10 && p.layer!=18) || p.vertices.Length%3!=0 || p.indices.Length%3!=0)
                    throw new InvalidDataException("Bad contact mesh "+p.name);
                var v=new Vector3[p.vertices.Length/3];
                for(int i=0;i<v.Length;i++)
                    v[i]=new Vector3(p.vertices[i*3],p.vertices[i*3+1],p.vertices[i*3+2]);
                var mesh=new Mesh{name="Profile "+p.layer+" "+p.name,indexFormat=IndexFormat.UInt32};
                mesh.vertices=v;
                mesh.triangles=p.indices;
                PhysicsEditorMeshExtensions.SetPreBakeCollisionMesh(mesh,false,true);
                ctx.AddObjectToAsset(mesh.name,mesh);
            }
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var map = Path.GetFileNameWithoutExtension(ctx.assetPath);
            using var bytes=File.OpenRead(ctx.assetPath);
            using var gz=new GZipStream(bytes,CompressionMode.Decompress);
            using var f=new BinaryReader(new BufferedStream(gz,1024*1024));
            int stamp=f.ReadInt32();
            bool edging=stamp is 20261228 or 20261229;
            if(!edging&&stamp!=Stamp)throw new InvalidDataException("Unsupported map revision.");
            var info=new TextAsset(f.ReadString()){name="Survey"};
            ctx.AddObjectToAsset("Survey",info);
            ImportContacts(ctx,info.text);
            int side=f.ReadInt32();
            if(side!=4096&&side!=2048&&side!=6144&&side!=8192)throw new InvalidDataException("Invalid transport size");
            var tex=new Texture2D(side,side,TextureFormat.RGBA32,false,true)
                {name="Transport "+map,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            tex.LoadRawTextureData(f.ReadBytes(side*side*4));tex.Apply(false,true);
            ctx.AddObjectToAsset("GI",tex);
            T Load<T>(string path) where T:UnityEngine.Object
            {
                var o=AssetDatabase.LoadAssetAtPath<T>(path);
                if(!o)throw new FileNotFoundException(path);
                return o;
            }
            var lamps=SpecularField(info.text,map);
            ctx.AddObjectToAsset("Highlights",lamps);
            var labels=Load<Texture2D>("Assets/TacOps/Maps/Imprints.png");
            var colours=Load<Texture2DArray>(EncoreSurfaceImporter.Colour);
            var relief=Load<Texture2DArray>(EncoreSurfaceImporter.Relief);
            var panorama=Load<Texture2D>(EncoreSurfaceImporter.Sky(map));
            var glazing=Load<Shader>("Assets/Resources/Encore/SafetyGlass.shader");
            for(int crack=0;crack<=1;crack++)
            {
                var pane=new Material(glazing){name=crack==0?"Safety glass":"Stressed pane"};
                pane.SetFloat("_Map",int.Parse(map));
                pane.SetFloat("_Impact",crack);
                pane.SetTexture("_Radiance",panorama);
                ctx.AddObjectToAsset("Safety."+crack,pane);
            }
            var shader=Load<Shader>(ShaderPath);
            var mats=new Dictionary<int,Material>();
            Material Palette(int group)
            {
                if(mats.TryGetValue(group,out var cached))return cached;
                Material m=new Material(shader){name="Finish "+map+"."+group};
                bool glass=group==1;
                m.SetTexture("_Transport",tex);
                m.SetTexture("_Labels",labels);
                m.SetTexture("_LampField",lamps);
                m.SetTexture("_SurfaceColour",colours);
                m.SetTexture("_SurfaceRelief",relief);
                m.SetTexture("_Radiance",panorama);
                m.SetFloat("_Map",int.Parse(map));
                m.SetFloat("_Finish",group);
                if(group==0)m.EnableKeyword(map=="09"?"_SOLID_RIDGE":map=="07"?"_SOLID_FERRY":"_SOLID_BRIDGE");
                if(group>=3)m.EnableKeyword("_MASKED_GEOMETRY");
                if(glass)
                {
                    m.SetOverrideTag("RenderType","Transparent");
                    m.SetFloat("_ZWrite",0);
                    m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
                    m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
                    m.renderQueue=(int)RenderQueue.Transparent;
                    m.SetShaderPassEnabled("ShadowCaster",false);
                    m.SetShaderPassEnabled("DepthOnly",false);
                    m.SetShaderPassEnabled("DepthNormals",false);
                }
                if(glass||group==3||group==4)m.SetFloat("_Cull",(float)CullMode.Off);
                if(group>=3)m.renderQueue=(int)RenderQueue.AlphaTest;
                if(group==4)
                {
                    Texture2D branch=Fir();
                    ctx.AddObjectToAsset("Fir",branch);
                    m.SetTexture("_Fir",branch);
                }
                ctx.AddObjectToAsset("Material."+group,m);
                return mats[group]=m;
            }

            var layout=new List<VertexAttributeDescriptor>(Format);
            if(edging)layout.Add(new VertexAttributeDescriptor(VertexAttribute.TexCoord1,VertexAttributeFormat.Float16,4));
            var attributes=layout.ToArray();
            int stride=edging?44:36;
            var canopy=new byte[ShelterEdge*ShelterEdge];
            var prefab=new GameObject(MeshRoot);
            var groups=new Dictionary<int,Transform>();
            var hardware=new Dictionary<int,SurveyPoint>();
            foreach(var p in JsonUtility.FromJson<EncoreSurvey>(info.text).markers)
                if(p.skin>0)hardware.Add(p.skin,p);
            if(hardware.Count>0)Palette(-1);
            int count=f.ReadInt32();
            if (count<1||count>4096)throw new InvalidDataException("Invalid render batches");
            for(int i=0;i<count;++i)
            {
                int kind=f.ReadInt32(),n=f.ReadInt32(),k=f.ReadInt32();
                int group=kind%8,flags=kind/8;
                if(n<=0||k<=0||n>6000000||k>12000000||k%3!=0)throw new InvalidDataException();
                var name=kind<0?$"Fitting {-kind}":$"Section {i:000}";var mesh=new Mesh{name=name};
                var vertices=f.ReadBytes(n*stride);
                if(kind<0)
                {
                    if(!hardware.TryGetValue(-kind,out var shell))throw new InvalidDataException("Unexpected prop "+kind);
                    PivotSkin(shell,vertices,stride);
                    hardware.Remove(-kind);
                }
                EncoreVertexPacking.Upload(mesh,vertices,f.ReadBytes(k*4),stride,attributes);
                mesh.subMeshCount=1;
                mesh.SetSubMesh(0,new SubMeshDescriptor(0,k,MeshTopology.Triangles));
                mesh.RecalculateBounds();
                if(kind>=0&&(flags&1)==0&&group==0)Shelter(mesh,canopy);
                var caster=kind==0||kind==16?EncoreShadowMesh.Create(mesh):null;
                mesh.UploadMeshData(true);
                ctx.AddObjectToAsset(name,mesh);
                if(kind<0)continue;
                if(!groups.TryGetValue(flags,out var parent))
                {
                    string tag=flags==2?"Roof":flags==1?"Horizon":"Play space";
                    parent=new GameObject(tag).transform;
                    parent.SetParent(prefab.transform,false);
                    groups.Add(flags,parent);
                }
                var node=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
                node.transform.SetParent(parent,false);
                node.GetComponent<MeshFilter>().sharedMesh=mesh;
                var r=node.GetComponent<MeshRenderer>();
                r.sharedMaterial=Palette(group);
                r.shadowCastingMode=caster||(flags&1)!=0?ShadowCastingMode.Off:group==4?ShadowCastingMode.TwoSided:
                    group==0?ShadowCastingMode.On:ShadowCastingMode.Off;
                r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
                if(caster)
                {
                    caster.UploadMeshData(true);
                    ctx.AddObjectToAsset("Caster."+i,caster);
                    var child=new GameObject(caster.name,typeof(MeshFilter),typeof(MeshRenderer));
                    child.transform.SetParent(node.transform,false);
                    child.layer=node.layer;
                    child.GetComponent<MeshFilter>().sharedMesh=caster;
                    var proxy=child.GetComponent<MeshRenderer>();
                    proxy.sharedMaterial=r.sharedMaterial;
                    proxy.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
                    proxy.receiveShadows=false;
                    proxy.lightProbeUsage=LightProbeUsage.Off;
                    proxy.reflectionProbeUsage=ReflectionProbeUsage.Off;
                    proxy.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
                }
            }
            if(hardware.Count!=0)throw new InvalidDataException("Missing fitted meshes.");
            var shelter=new Texture2D(ShelterEdge,ShelterEdge,TextureFormat.R8,false,true)
                {name="Canopy",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            shelter.SetPixelData(canopy,0);shelter.Apply(false,true);
            ctx.AddObjectToAsset("Canopy",shelter);
            int exact=f.ReadInt32();
            if(exact>0)
            {
                var col=new Mesh{name="Precise",indexFormat=IndexFormat.UInt32};
                var v=new Vector3[exact*3];var tri=new int[v.Length];
                for(int i=0;i<v.Length;i++){tri[i]=i;v[i]=new Vector3(f.ReadSingle(),f.ReadSingle(),f.ReadSingle());}
                col.SetVertices(v);col.SetTriangles(tri,0);col.RecalculateBounds();
                // Use the same non-convex triangle data as the static MeshCollider.
                // Store its cooked result in the build, including for a clean import.
                PhysicsEditorMeshExtensions.SetPreBakeCollisionMesh(col,false,true);
                ctx.AddObjectToAsset("Precise",col);
            }
            if(f.BaseStream.ReadByte()!=-1)throw new InvalidDataException("Incorrect packet length.");
            // Single batched pass for local scattering at luminous lenses. Every
            // quad uses ordinary depth testing, so intervening objects cut it off.
            var glow=Load<Shader>("Assets/Resources/Encore/Glare.shader");
            var survey=JsonUtility.FromJson<EncoreSurvey>(info.text);
            var centers=new List<Vector3>();var corner=new List<Vector2>();
            var power=new List<Vector2>();var tint=new List<Color32>();var indices=new List<int>();
            foreach(var p in survey.markers)
            {
                if(p.name!="Glow")continue;
                if(!ColorUtility.TryParseHtmlString("#"+p.id,out var c))throw new InvalidDataException("Glare colour");
                c=c.linear;c.a=p.scale;
                int k=centers.Count;
                for(int j=0;j<4;j++)
                {
                    centers.Add(p.Pos);tint.Add(c);
                    corner.Add(new Vector2(j==1||j==2?1:-1,j>1?1:-1));
                    power.Add(new Vector2(p.w,p.h));
                }
                indices.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
            }
            if(centers.Count>0)
            {
                var glowMat=new Material(glow){name="Soft glare"};
                var halo=new Mesh{name="Practical glows"};
                halo.SetVertices(centers);halo.SetColors(tint);halo.SetUVs(0,corner);halo.SetUVs(1,power);
                halo.SetTriangles(indices,0);
                var b=halo.bounds;b.Expand(11);halo.bounds=b;
                halo.UploadMeshData(true);
                ctx.AddObjectToAsset("Glows",halo);ctx.AddObjectToAsset("Glare",glowMat);
                var node=new GameObject("Practical glows",typeof(MeshFilter),typeof(MeshRenderer));
                node.transform.SetParent(prefab.transform,false);
                node.GetComponent<MeshFilter>().sharedMesh=halo;
                var r=node.GetComponent<MeshRenderer>();
                r.sharedMaterial=glowMat;r.shadowCastingMode=ShadowCastingMode.Off;
                r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
            }
            centers.Clear();indices.Clear();corner.Clear();power.Clear();
            foreach(var p in survey.markers)
            {
                if(p.name!="Fire"&&p.name!="Flare"&&p.name!="Steam")continue;
                float type=p.name=="Fire"?1:p.name=="Flare"?2:3;
                int k=centers.Count;
                for(int j=0;j<4;j++)
                {
                    centers.Add(p.Pos);
                    corner.Add(new Vector2(j==1||j==2?1:0,j>1?1:0));
                    power.Add(new Vector2(p.scale,type));
                }
                indices.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
            }
            if(centers.Count>0)
            {
                var plume=new Material(Load<Shader>("Assets/Resources/Encore/Updraft.shader")){name="Street plumes"};
                var embers=new Mesh{name="Heat and vapour"};
                embers.SetVertices(centers);embers.SetUVs(0,corner);embers.SetUVs(1,power);
                embers.SetTriangles(indices,0);
                var b=embers.bounds;b.Expand(21);embers.bounds=b;
                embers.UploadMeshData(true);
                ctx.AddObjectToAsset("Plume",plume);ctx.AddObjectToAsset("Smoke",embers);
                var node=new GameObject("Updraft",typeof(MeshFilter),typeof(MeshRenderer));
                node.transform.SetParent(prefab.transform,false);
                node.GetComponent<MeshFilter>().sharedMesh=embers;
                var r=node.GetComponent<MeshRenderer>();r.sharedMaterial=plume;r.shadowCastingMode=ShadowCastingMode.Off;
                r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
            }
            ctx.AddObjectToAsset("Root",prefab);
            ctx.SetMainObject(prefab);
        }
    }
}

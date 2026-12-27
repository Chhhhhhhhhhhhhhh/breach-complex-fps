using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TacOps.Core
{
    // World-space volume, sampled once for all cameras (including puddles and scopes).
    // Keep the last two complete light fields visible while marching the next one
    // in strips. Reproject wind and camera translation at display rate.
    internal sealed class EncoreClouds
    {
        static readonly int Volume = Shader.PropertyToID("_CloudVolume");
        static readonly int LightField = Shader.PropertyToID("_LightField");
        static readonly int Previous = Shader.PropertyToID("_EarlierClouds");
        static readonly int Next = Shader.PropertyToID("_LaterClouds");
        static readonly int Drift = Shader.PropertyToID("_CloudDrift");
        static readonly int SkyTime = Shader.PropertyToID("_SkyTime");
        static readonly int Sun = Shader.PropertyToID("_Solar");
        static readonly int Origin = Shader.PropertyToID("_Origin");
        static readonly int Strip = Shader.PropertyToID("_Strip");
        readonly Material sky;
        readonly Texture3D volume;
        readonly ComputeShader march;
        readonly RenderTexture[] fields = new RenderTexture[3];
        readonly Vector2[] locations = new Vector2[3];
        int earlier, later, writing, strip, width, strips, steps, kernel;
        bool initialized, reading;
        AsyncGPUReadbackRequest readingSun;
        float visibility = 1;
        public float Sunlight { get; private set; } = 1;

        public EncoreClouds(Material material)
        {
            sky = material;
            var source = Resources.Load<TextAsset>("Encore/CloudVolume");
            if (!source || !SystemInfo.supports3DTextures) return;
            volume = new Texture3D(128,128,128,GraphicsFormat.R8G8B8A8_UNorm,TextureCreationFlags.MipChain)
            {
                name="Cumulus density", wrapMode=TextureWrapMode.Repeat, filterMode=FilterMode.Bilinear
            };
            volume.SetPixelData(source.GetData<byte>(),0);
            volume.Apply(true,true);
            Resources.UnloadAsset(source);
            sky.SetTexture(Volume,volume);
            if (!SystemInfo.supportsComputeShaders ||
                !SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat,GraphicsFormatUsage.LoadStore)) return;
            var shader = Resources.Load<ComputeShader>("Encore/CloudLight");
            if (!shader) return;
            march = Object.Instantiate(shader);
            kernel = march.FindKernel("CloudLight");
            march.SetTexture(kernel,Volume,volume);
        }

        public void Reset()
        {
            initialized=reading=false;
            Sunlight=visibility=1;
            sky.SetFloat("_HasClouds",0);
        }

        void Allocate(int quality)
        {
            int resolution = quality==0 ? 640 : quality==1 ? 1080 : 1536;
            if(width==resolution && fields[0] && fields[0].IsCreated() &&
                fields[1].IsCreated() && fields[2].IsCreated()) return;
            Reset();
            ReleaseFields();
            width=resolution;
            strips=quality==0 ? 8 : quality==1 ? 9 : 12;
            steps=quality==0 ? 20 : quality==1 ? 32 : 46;
            for(int i=0;i<fields.Length;i++)
            {
                var field=new RenderTexture(width,width,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                {
                    name="Cloud lighting "+i, wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear,
                    useMipMap=false, autoGenerateMips=false, enableRandomWrite=true,
                    hideFlags=HideFlags.HideAndDontSave
                };
                field.Create();
                fields[i]=field;
            }
        }

        public void Render(Vector3 position, Vector3 sun, float elapsed, float travel, float cover,
            int quality, float dt, Vector2 seed)
        {
            // One unit is a kilometre. A small vertical drift inside the noise
            // volume allows turrets to boil without lifting the condensation level.
            var offset=new Vector2(position.x*.001f + travel,position.z*.001f-travel*.38f)+seed;
            sky.SetVector(SkyTime,new Vector4(offset.x,offset.y,elapsed,0));
            if (!march) return;
            Allocate(quality);
            if(reading && readingSun.done)
            {
                reading=false;
                if(!readingSun.hasError) visibility=readingSun.GetData<Color32>()[0].a/255f;
            }
            Sunlight=Mathf.Lerp(Sunlight,visibility,1-Mathf.Exp(-1.48f*dt));
            if(!initialized)
            {
                earlier=0; later=1; writing=2; strip=0;
                Configure(offset,elapsed,sun,cover);
                Dispatch(later,0,width);
                Graphics.CopyTexture(fields[later],fields[earlier]);
                locations[earlier]=locations[later]=offset;
                initialized=true;
                sky.SetFloat("_HasClouds",1);
            }
            if(strip==0)
            {
                locations[writing]=offset;
                Configure(offset,elapsed,sun,cover);
            }
            int rows=width/strips;
            Dispatch(writing,strip*rows,rows);
            if(++strip==strips)
            {
                strip=0;
                int spare=earlier;
                earlier=later;
                later=writing;
                writing=spare;
                // A single asynchronous texel controls direct lighting in the arena.
                // Never block the render thread or alter ambient visibility.
                if(!reading && SystemInfo.supportsAsyncGPUReadback)
                {
                    float scale=.5f*width/(1+Mathf.Max(0,sun.y));
                    int x=Mathf.Clamp((int)(width*.5f+sun.x*scale),0,width-1);
                    int y=Mathf.Clamp((int)(width*.5f+sun.z*scale),0,width-1);
                    readingSun=AsyncGPUReadback.Request(fields[later],0,x,1,y,1,0,1,TextureFormat.RGBA32);
                    reading=true;
                }
            }
            sky.SetTexture(Previous,fields[earlier]);
            sky.SetTexture(Next,fields[later]);
            var a=offset-locations[earlier];
            var b=offset-locations[later];
            sky.SetVector(Drift,new Vector4(a.x,a.y,b.x,b.y));
            sky.SetFloat("_CloudBlend",(float)strip/strips);
        }

        void Configure(Vector2 offset,float time,Vector3 sun,float cover)
        {
            march.SetVector(Sun,new Vector4(sun.x,sun.y,sun.z,cover));
            march.SetVector(Origin,new Vector4(offset.x,offset.y,time,steps));
        }

        void Dispatch(int index,int firstRow,int rows)
        {
            march.SetVector(Strip,new Vector4(width,1f/width,firstRow,rows));
            march.SetTexture(kernel,LightField,fields[index]);
            march.Dispatch(kernel,(width+7)/8,(rows+7)/8,1);
        }

        void ReleaseFields()
        {
            foreach(var field in fields)if(field)Object.Destroy(field);
        }

        public void Dispose()
        {
            ReleaseFields();
            if(march)Object.Destroy(march);
            if(volume)Object.Destroy(volume);
        }
    }
}

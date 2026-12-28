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
        int earlier, later, writing, written, width, steps, kernel;
        float progress, fieldSeconds;
        Vector3 bakeSun;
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
            // Wind parallax and lighting interpolation still run every frame.
            // Updating the full volume at a fixed rate keeps high refresh
            // displays from repeatedly integrating the same patch of sky.
            fieldSeconds=quality==0 ? .56f : quality==1 ? .48f : .4f;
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
                if(!readingSun.hasError)
                {
                    var disc=readingSun.GetData<Color32>();
                    int sum=0;
                    for(int i=0;i<disc.Length;i++)sum+=disc[i].a;
                    if(disc.Length!=0)visibility=sum/(255f*disc.Length);
                }
            }
            Sunlight=Mathf.Lerp(Sunlight,visibility,1-Mathf.Exp(-1.48f*dt));
            if(!initialized)
            {
                earlier=0; later=1; writing=2; written=0; progress=0;
                Configure(offset,elapsed,sun,cover);
                Dispatch(later,0,width);
                Graphics.CopyTexture(fields[later],fields[earlier]);
                locations[earlier]=locations[later]=offset;
                initialized=true;
                sky.SetFloat("_HasClouds",1);
            }
            // Only publish complete fields. Never catch up a hitch with a
            // burst of work. The sky follows even sub-row progress continuously.
            if(written==0)
            {
                locations[writing]=offset;
                bakeSun=sun;
                Configure(offset,elapsed,sun,cover);
            }
            progress+=Mathf.Clamp(dt/fieldSeconds,0,.09f);
            int next=Mathf.Min(width,8*Mathf.FloorToInt(progress*(width/8)));
            if(next>written)
            {
                Dispatch(writing,written,next-written);
                written=next;
            }
            if(written==width)
            {
                written=0;
                progress-=1;
                int spare=earlier;
                earlier=later;
                later=writing;
                writing=spare;
                // Integrate the disc instead of a flickering single point at
                // a cloud edge. Use the sun direction of the field just finished.
                if(!reading && SystemInfo.supportsAsyncGPUReadback)
                {
                    float scale=.5f*width/(1+Mathf.Max(0,bakeSun.y));
                    int radius=Mathf.Clamp(Mathf.RoundToInt(.005f*scale),1,4), span=2*radius+1;
                    int x=Mathf.Clamp((int)(width*.5f+bakeSun.x*scale)-radius,0,width-span);
                    int y=Mathf.Clamp((int)(width*.5f+bakeSun.z*scale)-radius,0,width-span);
                    readingSun=AsyncGPUReadback.Request(fields[later],0,x,span,y,span,0,1,TextureFormat.RGBA32);
                    reading=true;
                }
            }
            sky.SetTexture(Previous,fields[earlier]);
            sky.SetTexture(Next,fields[later]);
            var a=offset-locations[earlier];
            var b=offset-locations[later];
            sky.SetVector(Drift,new Vector4(a.x,a.y,b.x,b.y));
            sky.SetFloat("_CloudBlend",progress);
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

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TacOps.Contracts;

namespace TacOps.Core
{
    // Only runtime instances get graded. The baked probes, original materials and
    // source VolumeProfile are shared with the daytime version of the scene.
    public sealed class EncoreAtmosphere : MonoBehaviour
    {
        const string Key = "Encore.Coast.1";
        public static int Preference => Mathf.Clamp(PlayerPrefs.GetInt(Key,0),0,2);
        public static void Choose(int n) => PlayerPrefs.SetInt(Key,Mathf.Clamp(n,0,2));
        public int Weather { get; private set; }
        Material sky, district, flecks;
        Mesh horizon;
        Light sun;
        Camera eye;
        Transform shafts;
        VolumeProfile grade;
        Quaternion dayRotation;
        float baseEnergy;
        Color original;
        ParticleSystem field;
        AudioSource rain;
        AudioClip clip;
        float nextRoofCheck, shelter = 1;

        void Awake()
        {
            sun = RenderSettings.sun;
            eye = Camera.main;
            if (!sun || !eye) { enabled = false; return; }
            original = sun.color;
            baseEnergy = sun.intensity;
            dayRotation = sun.transform.rotation;
            var root = GameObject.Find("GlobalPostProcessVolume");
            if (root && root.TryGetComponent<Volume>(out var volume)) grade = volume.profile;
            shafts = GameObject.Find("TacOps_V14_SunShafts")?.transform;
            sky = new Material(Resources.Load<Shader>("Encore/Coast"));
            if (RenderSettings.skybox && RenderSettings.skybox.HasProperty("_Tex"))
                sky.SetTexture("_Tex", RenderSettings.skybox.GetTexture("_Tex"));
            RenderSettings.skybox = sky;
            foreach (var r in FindObjectsByType<MeshRenderer>())
                if (r.name.Contains("MountainRing") || r.name.Contains("FoothillBerm")) r.enabled = false;
            BuildHorizon();
            gameObject.AddComponent<EncoreYard>();
            Apply(Preference);
            TacOpsGraphicsSettings.OnQualityPresetChanged += OnQuality;
        }

        void OnQuality(int preset)
        {
            if (!field) return;
            var emission = field.emission;
            emission.rateOverTime = (Weather == 2 ? 1800f : 24f) * (preset == 0 ? .38f : preset == 2 ? 1.35f : 1);
        }

        public void Apply(int weather)
        {
            if (!enabled) return;
            Weather = weather;
            GetComponent<EncoreYard>().SetWet(weather==2);
            bool dusk = weather == 0, wet = weather == 2;
            sun.transform.rotation = dusk ? Quaternion.Euler(19,dayRotation.eulerAngles.y+8,0) : dayRotation;
            sun.color = dusk ? new Color(1,.855f,.697f) : wet ? new Color(.815f,.905f,1) : original;
            sun.intensity = baseEnergy * (dusk ? .94f : wet ? .54f : .91f);
            sun.shadowStrength = wet ? .45f : dusk ? .82f : .86f;
            if (shafts) shafts.gameObject.SetActive(!wet);
            bool port = TacOpsMapCatalog.IsHarborDepot(gameObject.scene.name);
            Color haze = dusk ? new Color(.825f,.737f,.683f) : wet ? new Color(.53f,.64f,.69f) : new Color(.765f,.836f,.882f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = haze;
            RenderSettings.fogDensity = (wet ? .014f : dusk ? .0089f : .0071f) * (port ? .76f : 1);
            sky.SetColor("_Haze", haze);
            sky.SetColor("_High", dusk ? new Color(.16f,.315f,.485f) : wet ? new Color(.126f,.205f,.29f) : new Color(.117f,.389f,.687f));
            sky.SetColor("_Cloud", dusk ? new Color(1,.772f,.559f) : wet ? new Color(.48f,.55f,.615f) : new Color(.98f,.977f,.94f));
            sky.SetColor("_SunColor", dusk ? new Color(1,.73f,.4f) : new Color(1,.94f,.82f));
            sky.SetFloat("_Rain", wet ? 1 : 0);
            sky.SetVector("_SunDir", -sun.transform.forward);
            if (grade)
            {
                if (grade.TryGet(out ColorAdjustments c))
                {
                    c.postExposure.Override(wet ? .11f : dusk ? -.10f : -.16f);
                    c.saturation.Override(wet ? -15 : dusk ? -10 : -7);
                    c.contrast.Override(wet ? 5 : 4);
                }
                if (grade.TryGet(out WhiteBalance w)) w.temperature.Override(wet ? 0 : dusk ? 4 : 2);
                if (grade.TryGet(out Vignette v)) {v.intensity.Override(.115f); v.smoothness.Override(.42f);}
                if (grade.TryGet(out Bloom b)) {b.threshold.Override(1.29f); b.intensity.Override(dusk ? .16f : .105f);}
                if (grade.TryGet(out ShadowsMidtonesHighlights s))
                {
                    s.shadows.Override(new Vector4(1.018f,1.003f,.982f,.035f));
                    s.highlights.Override(dusk ? new Vector4(1.016f,1,.979f,-.047f) : new Vector4(1.005f,1,.996f,-.045f));
                }
            }
            BuildParticles(wet);
            if (wet && !rain) CreateRainSound();
            if (rain && !wet) rain.Stop();
            nextRoofCheck = 0;
        }

        // One mesh, no colliders or shadow casters. The shader adds recessed windows.
        void BuildHorizon()
        {
            bool port = TacOpsMapCatalog.IsHarborDepot(gameObject.scene.name);
            var vertices=new List<Vector3>();
            var colors=new List<Color>();
            var uv=new List<Vector2>();
            var indices=new List<int>();
            var random=new System.Random(port ? 119 : 41);
            float R(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
            void Box(Vector3 origin,float wx,float wy,float wz,float light,bool windows)
            {
                Vector3 x=Vector3.right*wx*.5f,z=Vector3.forward*wz*.5f,y=Vector3.up*wy;
                void Face(Vector3 a,Vector3 b,Vector3 rise,float value,bool pane)
                {
                    int start=vertices.Count;
                    Color c=new Color(.44f*value,.63f*value,.82f*value,pane ? 1 : 0);
                    var offset=new Vector2(Mathf.Round(origin.x),Mathf.Round(origin.z));
                    for (int j=0;j<4;j++)
                    {
                        bool u=j==1 || j==2;
                        vertices.Add(origin+(u?b:a)+(j>=2?rise:Vector3.zero));
                        colors.Add(c);
                        uv.Add(offset+new Vector2(u?(a-b).magnitude:0,j>=2?rise.magnitude:0));
                    }
                    indices.Add(start);indices.Add(start+1);indices.Add(start+2);
                    indices.Add(start);indices.Add(start+2);indices.Add(start+3);
                }
                Face(-x-z,x-z,y,light,windows); Face(x+z,-x+z,y,light*.86f,windows);
                Face(x-z,x+z,y,light*.6f,windows); Face(-x+z,-x-z,y,light*.72f,windows);
                Face(-x-z+y,x-z+y,z*2,light,false);
            }
            for(int i=0;i<112;i++)
            {
                float angle=i*2.39996f, radius=R(82,139)+(port ? 24 : 0);
                var p=new Vector3(Mathf.Cos(angle)*radius,-3,Mathf.Sin(angle)*radius);
                float height=R(8,19)+Mathf.Pow(Mathf.Max(0,Mathf.Sin(angle*5)),4)*R(7,31);
                float w=R(6,17),d=R(6,17),l=R(.29f,.77f);
                Box(p,w,height,d,l,true);
                p.y+=height;
                Box(p,w+.25f,.44f,d+.25f,l*.5f,false);
                Box(p,w*.5f,R(1.3f,3.6f),d*.62f,l,false);
                if (i%3==0) Box(p,.19f,R(5,12),.19f,.3f,false);
            }
            horizon=new Mesh {name="Coastal district"};
            horizon.SetVertices(vertices);horizon.SetColors(colors);horizon.SetUVs(0,uv);horizon.SetTriangles(indices,0);
            district=new Material(Resources.Load<Shader>("Encore/District"));
            var go=new GameObject("Beyond the port",typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(transform,true);
            go.GetComponent<MeshFilter>().sharedMesh=horizon;
            var render=go.GetComponent<MeshRenderer>();
            render.sharedMaterial=district;
            render.shadowCastingMode=ShadowCastingMode.Off;
            render.receiveShadows=false;
        }
        void BuildParticles(bool wet)
        {
            if (!field)
            {
                var go=new GameObject("Local weather");
                go.transform.SetParent(transform,false);
                field=go.AddComponent<ParticleSystem>();
                flecks=new Material(Resources.Load<Shader>("Encore/Signal"));
                flecks.SetFloat("_Soft",1);
                var collision=field.collision;
                collision.type=ParticleSystemCollisionType.World;
                collision.collidesWith=(1<<0)|(1<<10)|(1<<11);
                collision.quality=ParticleSystemCollisionQuality.Medium;
                collision.enableDynamicColliders=false;
                collision.lifetimeLoss=1;
                collision.maxCollisionShapes=96;
            }
            field.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            field.transform.SetPositionAndRotation(eye.transform.position+Vector3.up*(wet ? 8 : 1),Quaternion.Euler(90,0,0));
            var m=field.main;
            m.loop=true;
            m.simulationSpace=ParticleSystemSimulationSpace.World;
            m.maxParticles=wet ? 2900 : 200;
            m.startLifetime=wet ? 1.14f : 4.1f;
            m.startSpeed=0;
            m.startSize=wet ? new ParticleSystem.MinMaxCurve(.012f,.026f) : new ParticleSystem.MinMaxCurve(.012f,.049f);
            m.startColor=wet ? new Color(.76f,.9f,1,.53f) : new Color(1,.835f,.53f,.56f);
            var s=field.shape;
            s.enabled=true;s.shapeType=ParticleSystemShapeType.Box;
            s.scale=wet ? new Vector3(21,21,1.5f) : new Vector3(16,16,6);
            var v=field.velocityOverLifetime; v.enabled=true;v.space=ParticleSystemSimulationSpace.World;
            v.x=wet ? -2.1f : .55f; v.y=wet ? -15.6f : .14f; v.z=.44f;
            var col=field.collision;col.enabled=wet;
            var pr=field.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial=flecks;
            pr.renderMode=wet ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            pr.minParticleSize=0;pr.maxParticleSize=.045f;pr.velocityScale=.024f;pr.lengthScale=1.25f;
            pr.shadowCastingMode=ShadowCastingMode.Off;
            OnQuality(TacOpsGraphicsSettings.CurrentPreset);
        }

        void CreateRainSound()
        {
            const int sr=24000;
            var rng=new System.Random(810);
            var samples=new float[4*sr];
            float low=0,mid=0,fast=0;
            for(int i=0;i<samples.Length;i++)
            {
                float n=(float)rng.NextDouble()*2-1;
                low+=.018f*(n-low); mid+=.125f*(n-mid); fast+=.57f*(n-fast);
                samples[i]=low*1.85f+mid*.58f+fast*.17f;
            }
            clip=AudioClip.Create("Rain on sheet metal",samples.Length,1,sr,false);
            clip.SetData(samples,0);
            rain=gameObject.AddComponent<AudioSource>();
            rain.loop=true;rain.playOnAwake=false;rain.clip=clip;rain.volume=0;
        }

        void LateUpdate()
        {
            if (!field || !eye) return;
            var loop=TacOpsServices.GameLoop;
            bool active=loop!=null && loop.CurrentState==GameState.Playing;
            if (!active)
            {
                if (field.isPlaying) field.Pause();
                if (rain && rain.isPlaying) rain.Pause();
                return;
            }
            bool wet=Weather==2;
            Vector3 position=eye.transform.position;
            field.transform.position=position+Vector3.up*(wet ? 8 : 1)+eye.transform.forward*(wet ? 3 : 2);
            if (!field.isPlaying) field.Play();
            if (!wet) return;
            if (Time.time>=nextRoofCheck)
            {
                nextRoofCheck=Time.time+.22f;
                shelter=Physics.Raycast(position,Vector3.up,18,(1<<10)|(1<<11),QueryTriggerInteraction.Ignore) ? .23f : 1f;
            }
            if (!rain.isPlaying) rain.Play();
            var settings=loop.CurrentSettings;
            rain.volume=Mathf.MoveTowards(rain.volume,.42f*shelter*settings.MasterVolume*settings.AmbienceVolume,Time.deltaTime*.42f);
        }

        void OnDestroy()
        {
            TacOpsGraphicsSettings.OnQualityPresetChanged-=OnQuality;
            if (sky) Destroy(sky);
            if (district) Destroy(district);
            if (horizon) Destroy(horizon);
            if (flecks) Destroy(flecks);
            if (clip) Destroy(clip);
        }
    }
}

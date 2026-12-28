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
        public int Weather { get; private set; }
        Material sky, district, dustMat, rainMat, snowMat;
        Mesh horizon;
        Light sun;
        Camera eye;
        VolumeProfile grade;
        EncoreDistrict map;
        EncoreYard yard;
        ParticleSystem dust, drops, flakes;
        AudioSource rain;
        AudioClip clip;
        bool rainPaused;
        EncoreClouds clouds;
        Vector2 skyOrigin;
        Renderer[] shafts;
        MaterialPropertyBlock beams;
        float shaftEnergy;
        float nextRoofCheck, shelter = 1;
        int site, quality, revision;
        float seconds, manualTime, solarTime, travel, lastShaftPower=-1;
        const float ChangeSeconds = 12f;
        readonly WeatherForecast forecast = new();
        readonly WeatherFrame[] samples = new WeatherFrame[EncoreWeather.Count];
        WeatherFrame current, beforeChange;

        void Awake()
        {
            sun = RenderSettings.sun;
            eye = Camera.main;
            if (!sun || !eye) { enabled = false; return; }
            var root = GameObject.Find("GlobalPostProcessVolume");
            if (root && root.TryGetComponent<Volume>(out var volume)) grade = volume.profile;
            map=FindAnyObjectByType<EncoreDistrict>();
            sky = new Material(Resources.Load<Shader>(map ? "Encore/DistrictSky" : "Encore/Coast"));
            clouds=new EncoreClouds(sky);
            sky.SetFloat("_Location",map?map.location:0);
            RenderSettings.skybox = sky;
            // Every pavement shader samples its own surface or planar texture.
            // No scene in this stack needs a full opaque colour resolve.
            var world = eye.GetUniversalAdditionalCameraData();
            world.requiresColorOption = CameraOverrideOption.Off;
#if UNITY_STANDALONE_WIN
            // World AO and decals belong on the base camera, including at
            // the port and range. Grade the full composite once as before.
            var stack = world.cameraStack;
            var pipeline = UniversalRenderPipeline.asset;
            if (stack != null && pipeline && pipeline.rendererDataList.Length>1 &&
                pipeline.rendererDataList[1] && pipeline.rendererDataList[1].name=="EncoreMirror")
            {
                foreach (Camera camera in stack)
                {
                    if (!camera || !camera.TryGetComponent<UniversalAdditionalCameraData>(out var overlay)) continue;
                    if (overlay.renderType != CameraRenderType.Overlay) continue;
                    overlay.SetRenderer(1);
                    overlay.requiresColorOption = CameraOverrideOption.Off;
                    overlay.requiresDepthOption = CameraOverrideOption.Off;
                }
            }
#endif
            if(map)
            {
                eye.farClipPlane=Mathf.Max(eye.farClipPlane,514);
                gameObject.AddComponent<EncoreReflections>().Setup(eye,map.location);
            }
            else
            {
                foreach (var r in FindObjectsByType<MeshRenderer>())
                    if (r.name.Contains("MountainRing") || r.name.Contains("FoothillBerm")) r.enabled = false;
                BuildHorizon();
                yard=gameObject.AddComponent<EncoreYard>();
            }
            site = map ? map.location : 0;
            bool port = TacOpsMapCatalog.IsHarborDepot(gameObject.scene.name);
            for (int i = 0; i < samples.Length; i++)
                samples[i] = EncoreDistrictLighting.Sample(site,i,port,sun.transform.rotation,sun.color,sun.intensity);
            if (map)
            {
                sun.shadows=LightShadows.Soft;
                RenderSettings.ambientMode=AmbientMode.Trilight;
            }
            RenderSettings.fog=true;
            RenderSettings.fogMode=FogMode.ExponentialSquared;
            var beamRoot = GameObject.Find("TacOps_V14_SunShafts");
            if (beamRoot)
            {
                shafts=beamRoot.GetComponentsInChildren<Renderer>();
                beams=new MaterialPropertyBlock();
                if (shafts.Length>0 && shafts[0].sharedMaterial)
                    shaftEnergy=shafts[0].sharedMaterial.GetFloat("_Intensity");
            }
            Texture2D canopy = map ? map.canopy : null;
            ConfigureParticles(ref dust, ref dustMat, transform, eye, false, false);
            ConfigureParticles(ref drops, ref rainMat, transform, eye, true, false, canopy);
            ConfigureParticles(ref flakes, ref snowMat, transform, eye, false, true, canopy);
            CreateRainSound();
            Weather = EncoreWeather.Preview;
            current = samples[Weather];
            OnQuality(TacOpsGraphicsSettings.CurrentPreset);
            TacOpsGraphicsSettings.OnQualityPresetChanged += OnQuality;
        }

        void OnQuality(int preset)
        {
            quality=preset;
            GetComponent<TacOps.Combat.TacOpsGameLoop>()?.RefreshCameraGrade();
            if(map)
            {
                EncoreRadiance.Set(site,quality,Weather);
                // Slots 0 and 1 remain the standard world and the mirror/overlay renderer.
                var pipeline=UniversalRenderPipeline.asset;
                bool optimized=quality==2 && pipeline && pipeline.rendererDataList.Length>2 &&
                    pipeline.rendererDataList[2] && pipeline.rendererDataList[2].name=="EncoreDistrictUltra";
                eye.GetUniversalAdditionalCameraData().SetRenderer(optimized?2:0);
            }
            Present(current);
        }

        public void BeginMatch()
        {
            if (!enabled) return;
            revision = EncoreWeather.Revision;
            manualTime = seconds = solarTime = travel = nextRoofCheck = 0;
            clouds.Reset();
            shelter = 1;
            forecast.Start(LanRoom.InRound ? LanRoom.Current.WeatherPlan : EncoreWeather.NewPlan(),site);
            Weather = forecast.From;
            // A fixed forecast starts consistently. A shared LAN plan seeds
            // the wind field independently of combat random numbers.
            uint pattern = forecast.Plan>=1000 ? (uint)forecast.Plan : 0u;
            skyOrigin=new Vector2(site*.83f+(pattern%307u)*.037f,site*.21f+((pattern>>12)%337u)*.037f);
            Present(samples[Weather]);
            AdvanceSky(0);
        }

        // Apply is also the external control for a local fixed sky. Capture the
        // rendered scene, not the previous goal, when a transition is interrupted.
        public void Apply(int plan)
        {
            if (!enabled || LanRoom.InRound) return;
            revision = EncoreWeather.Revision;
            beforeChange = current;
            manualTime = ChangeSeconds;
            forecast.Start(plan,site);
            seconds = 0;
        }

        void TickWeather(float dt)
        {
            if (!LanRoom.InRound && revision != EncoreWeather.Revision)
                Apply(EncoreWeather.NewPlan());
            if (manualTime > 0)
            {
                manualTime = Mathf.Max(0,manualTime-dt);
                Weather = forecast.From;
                Present(WeatherFrame.Blend(beforeChange,samples[Weather],1-manualTime/ChangeSeconds));
            }
            else
            {
                seconds = LanRoom.InRound ? LanRoom.Current.WeatherSeconds : seconds + dt;
                float t=forecast.At(seconds);
                if (t>0 || Weather!=forecast.From)
                {
                    Weather=forecast.From;
                    Present(WeatherFrame.Blend(samples[Weather],samples[forecast.To],t));
                }
            }
            AdvanceSky(dt);
        }

        void AdvanceSky(float dt)
        {
            // Match time is independent of forecast resets and stops on pause.
            float clock=LanRoom.InRound?LanRoom.Current.WeatherSeconds:solarTime+dt;
            travel+=Mathf.Max(0,clock-solarTime)*Mathf.Lerp(.0065f,.027f,current.wind);
            solarTime=clock;
            float arc=solarTime*.049f;
            float rise=Mathf.Sin(arc*Mathf.Deg2Rad)*Mathf.Lerp(6,-5,current.dusk);
            sun.transform.rotation=Quaternion.AngleAxis(arc,Vector3.up)*current.direction*Quaternion.AngleAxis(rise,Vector3.right);
            var toSun=-sun.transform.forward;
            sky.SetVector("_SunDir",toSun);
            clouds.Render(eye.transform.position,toSun,solarTime,travel,current.cover,quality,dt,skyOrigin);
            float shade=(1-clouds.Sunlight)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.27f,.91f,current.cover)));
            sun.intensity=current.intensity*(1-.24f*shade);
            sun.shadowStrength=current.shadow*(1-.46f*shade);
            float power=shaftEnergy*(1-current.cover)*(1-.88f*shade);
            if(shafts==null || Mathf.Abs(power-lastShaftPower)<.001f)return;
            lastShaftPower=power;
            foreach(var r in shafts)
            {
                if(!r)continue;
                r.GetPropertyBlock(beams);
                beams.SetFloat("_Intensity",power);
                r.SetPropertyBlock(beams);
            }
        }

        void Present(in WeatherFrame f)
        {
            current=f;
            sun.transform.rotation=f.direction;
            sun.color=f.sunlight;
            sun.intensity=f.intensity;
            sun.shadowStrength=f.shadow;
            RenderSettings.fogColor=f.haze;
            RenderSettings.fogDensity=f.density;
            sky.SetVector("_SunDir",-sun.transform.forward);
            sky.SetColor("_Haze",f.haze);
            sky.SetColor("_High",f.high);
            sky.SetColor("_Cloud",f.cloud);
            sky.SetColor("_SunColor",f.halo);
            sky.SetFloat("_Rain",f.cover);
            sky.SetFloat("_Dusk",f.dusk);
            sky.SetFloat("_Whiteout",f.whiteout);
            if (map)
            {
                RenderSettings.ambientSkyColor=Color.Lerp(new Color(.824f,.898f,.996f),new Color(.52f,.626f,.777f),f.dark);
                RenderSettings.ambientEquatorColor=Color.Lerp(new Color(.584f,.617f,.678f),new Color(.414f,.469f,.534f),f.dark);
                RenderSettings.ambientGroundColor=Color.Lerp(new Color(.427f,.401f,.372f),new Color(.325f,.29f,.229f),f.dark);
                Shader.SetGlobalFloat("_EncoreLocalBlend",f.local);
                Shader.SetGlobalVector("_EncoreConditions",new Vector4(site==9?f.snow:f.moisture,f.dusk,quality,f.original));
                Shader.SetGlobalFloat("_EncoreRainfall",f.rain);
                EncoreGround.Wet=site!=9 && f.moisture>.055f;
            }
            else yard.SetWet(f.moisture,f.rain);
            UpdateParticles(in f);
            if (!grade) return;
            if (grade.TryGet(out ColorAdjustments c))
            {
                // Keep snow and lit signage below the shoulder. Separate
                // the old yards' warm key from the blue shadow fill.
                c.postExposure.Override(f.exposure+(map ? .016f : -.046f));
                c.saturation.Override(f.saturation+(map ? 1.25f : 4f));
                c.contrast.Override(f.contrast+(map ? 1.5f : 5f));
            }
            if (grade.TryGet(out WhiteBalance wb)) wb.temperature.Override(f.warmth);
            if (grade.TryGet(out Vignette v))
            {
                v.intensity.Override(map?.14f:.115f);
                v.smoothness.Override(map?.5f:.42f);
            }
            if (grade.TryGet(out Bloom b))
            {
                b.threshold.Override(map?Mathf.Lerp(1.37f,1.06f,f.dark):1.29f);
                b.intensity.Override(map?Mathf.Lerp(.147f,.31f,f.dark):Mathf.Lerp(.105f,.16f,f.dusk));
                if(map)b.scatter.Override(.66f);
            }
            if (grade.TryGet(out ShadowsMidtonesHighlights s))
            {
                s.shadows.Override(map?Vector4.Lerp(new Vector4(.992f,1.008f,1.025f,.021f),new Vector4(.991f,1.016f,1.034f,.033f),f.dark):
                    new Vector4(.986f,1.004f,1.028f,.029f));
                s.highlights.Override(map?new Vector4(1.019f,1.003f,.97f,-.04f):
                    Vector4.Lerp(new Vector4(1.005f,1,.996f,-.045f),new Vector4(1.016f,1,.979f,-.047f),f.dusk));
            }
        }

        void UpdateParticles(in WeatherFrame f)
        {
            float scale = quality == 0 ? .38f : quality == 2 ? 1.28f : 1;
            SetEmission(dust,dustMat,f.motes,21f*scale);
            SetEmission(drops,rainMat,f.rain,(map?2730f:2090f)*scale);
            SetEmission(flakes,snowMat,f.snow,740f*scale);
            var air=flakes.velocityOverLifetime;
            air.x=-.57f-2.5f*f.wind;
            var wind=drops.velocityOverLifetime;
            wind.x=-.61f-2.42f*f.wind;
        }

        static void SetEmission(ParticleSystem source,Material material,float weight,float rate)
        {
            var emission=source.emission;
            emission.rateOverTime=weight*rate;
            material.SetColor("_Color",new Color(1,1,1,Mathf.SmoothStep(0,1,weight*5f)));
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
                // Offset roof equipment, overhangs and lift cores give the
                // skyline stepped silhouettes. All share the same draw.
                if (height>17 && i%4!=1)
                {
                    float side=(i&1)==0 ? 1 : -1;
                    var core=p+new Vector3(w*.29f*side,-height,0);
                    Box(core,.21f*w,height+2.7f,d*1.06f,.68f*l,false);
                    Box(core+Vector3.up*(height+2.7f),.24f*w,.35f,d*1.09f,.36f*l,false);
                    for(int j=1;j<=3;j++)
                    {
                        var vent=p+new Vector3(-.36f*w*side,.44f,(j-2)*d*.19f);
                        Box(vent,.13f*w,1.04f,.14f*d,.63f*l,false);
                        Box(vent+Vector3.up*1.04f,.15f*w,.28f,.16f*d,.24f*l,false);
                    }
                }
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
        static void ConfigureParticles(ref ParticleSystem field,ref Material flecks,Transform host,Camera eye,bool wet,bool snowfall,Texture2D canopy=null)
        {
            if (!field)
            {
                var go=new GameObject(wet?"Rain":snowfall?"Snow":"Air motes");
                go.transform.SetParent(host,false);
                field=go.AddComponent<ParticleSystem>();
                flecks=new Material(Resources.Load<Shader>("Encore/Signal"));
                flecks.SetFloat("_Soft",1);
                var collision=field.collision;
                collision.type=ParticleSystemCollisionType.World;
                collision.collidesWith=TacOpsLayers.WorldGeometryMask;
                collision.quality=ParticleSystemCollisionQuality.Medium;
                collision.enableDynamicColliders=false;
                collision.lifetimeLoss=1;
                collision.maxCollisionShapes=96;
            }
            field.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            field.transform.SetPositionAndRotation(eye.transform.position+Vector3.up*(wet ? 8 : snowfall?7:1),Quaternion.Euler(90,0,0));
            var m=field.main;
            m.loop=true; m.playOnAwake=false;
            m.simulationSpace=ParticleSystemSimulationSpace.World;
            m.maxParticles=wet ? 4370 : snowfall?2890:200;
            m.startLifetime=wet ? 1.23f : snowfall?4.318f:4.1f;
            m.startSpeed=0;
            m.startSize=wet ? new ParticleSystem.MinMaxCurve(.0053f,.0169f) : snowfall?new ParticleSystem.MinMaxCurve(.023f,.065f): new ParticleSystem.MinMaxCurve(.009f,.034f);
            m.startColor=wet ? new Color(.788f,.882f,.987f,.416f) : snowfall?new Color(.901f,.948f,1,.803f):new Color(1,.866f,.61f,.44f);
            var opacity=field.colorOverLifetime;
            var tint=new Gradient();
            tint.SetKeys(new [] { new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1) },
                new [] { new GradientAlphaKey(0,0), new GradientAlphaKey(1,.13f),
                         new GradientAlphaKey(1,.68f), new GradientAlphaKey(0,1) });
            opacity.enabled=true;
            opacity.color=tint;
            var s=field.shape;
            s.enabled=true;s.shapeType=ParticleSystemShapeType.Box;
            s.scale=wet ? new Vector3(25,25,1.5f) : snowfall?new Vector3(26,26,3.4f):new Vector3(16,16,6);
            var v=field.velocityOverLifetime; v.enabled=true;v.space=ParticleSystemSimulationSpace.World;
            v.x=wet ? -2.1f : snowfall?-.72f:-.55f;
            v.y=wet ? -15.6f : snowfall?-2.76f:.14f;
            v.z=wet ? .44f : snowfall?.787f:.12f;
            var noise=field.noise;
            noise.enabled=snowfall;
            if(snowfall)
            {
                noise.quality=ParticleSystemNoiseQuality.Low;
                noise.frequency=.42f;noise.strength=.477f;noise.scrollSpeed=.26f;
            }
            bool roof=canopy&&(wet||snowfall);
            flecks.SetFloat("_Shelter",roof?1:0);
            if(roof)flecks.SetTexture("_Canopy",canopy);
            var col=field.collision;col.enabled=(wet||snowfall)&&!roof;
            var pr=field.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial=flecks;
            pr.renderMode=wet ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            pr.minParticleSize=0;pr.maxParticleSize=.045f;pr.velocityScale=.021f;pr.lengthScale=1.25f;
            pr.shadowCastingMode=ShadowCastingMode.Off;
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

        static void Follow(ParticleSystem source,Vector3 position,float amount,bool playing)
        {
            if (!playing)
            {
                if (source.isPlaying) source.Pause(false);
                return;
            }
            if (amount <= .0001f)
            {
                if (!source.isStopped) source.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            source.transform.position = position;
            if (!source.isPlaying) source.Play(false);
        }

        void LateUpdate()
        {
            if (!eye || !drops) return;
            var loop=TacOpsServices.GameLoop;
            bool active=loop!=null && loop.CurrentState==GameState.Playing;
            if (active) TickWeather(Time.deltaTime);
            var p=eye.transform.position;
            var ahead=eye.transform.forward;
            ahead.y=0;
            Follow(dust,p+Vector3.up+ahead*2,current.motes,active);
            Follow(drops,p+Vector3.up*8+ahead*3+new Vector3(.31f+current.wind*1.24f,0,-.23f),current.rain,active);
            Follow(flakes,p+Vector3.up*7+ahead*2+new Vector3(1.45f+current.wind*6.34f,0,-1.98f),current.snow,active);
            if (!active)
            {
                if (rain.isPlaying) { rain.Pause(); rainPaused=true; }
                return;
            }
            if (current.rain <= 0 && rain.volume <= 0)
            {
                if (rain.isPlaying || rainPaused) rain.Stop();
                rainPaused=false;
                return;
            }
            if (Time.time>=nextRoofCheck)
            {
                nextRoofCheck=Time.time+.22f;
                shelter=Physics.Raycast(p,Vector3.up,24,TacOpsLayers.WorldGeometryMask,QueryTriggerInteraction.Ignore) ? .23f : 1f;
            }
            if (rainPaused) { rain.UnPause(); rainPaused=false; }
            else if (!rain.isPlaying) rain.Play();
            var settings=loop.CurrentSettings;
            float gain=current.rain*.43f*shelter*settings.MasterVolume*settings.AmbienceVolume;
            rain.volume=Mathf.MoveTowards(rain.volume,gain,Time.deltaTime*.57f);
        }

        void OnDestroy()
        {
            TacOpsGraphicsSettings.OnQualityPresetChanged-=OnQuality;
            clouds?.Dispose();
            if (sky) Destroy(sky);
            if (district) Destroy(district);
            if (horizon) Destroy(horizon);
            if (dustMat) Destroy(dustMat);
            if (rainMat) Destroy(rainMat);
            if (snowMat) Destroy(snowMat);
            if (clip) Destroy(clip);
        }
    }
}

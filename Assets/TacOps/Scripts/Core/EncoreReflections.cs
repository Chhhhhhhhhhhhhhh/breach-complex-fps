using TacOps.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TacOps.Core
{
    // Reflect one horizontal surface near the player. The mirrored camera never
    // draws the weapon, UI, VFX or characters and skips shadows/post. Mobile
    // quality and distant high viewpoints use the material response alone.
    [DefaultExecutionOrder(9200),DisallowMultipleComponent]
    public sealed class EncoreReflections : MonoBehaviour
    {
        Camera eye, secondary;
        RenderTexture texture;
        UniversalRenderPipeline.SingleCameraRequest request;
        static readonly int VP=Shader.PropertyToID("_EncoreMirrorVP"),
            Plane=Shader.PropertyToID("_EncoreMirrorPlane"), Reflection=Shader.PropertyToID("_EncoreMirror");
        int site;
        bool skip;
        Vector3 lastEye;
        Quaternion lastRotation;
        float lastPlane=-128, lastFov, lastAspect;
        double capturedAt;
        int lastQuality;

        public void Setup(Camera main,int district)
        {
            eye=main;
            site=district;
        }

        // Reference cameras use the same geometry tests as the player. Art
        // reviews must not change the reflection plane by inspecting a shot ID.
        public static bool TrySurfaceBelow(int site,Vector3 p,out float plane)
        {
            // A dry road never needs a reflection camera. At the shoreline
            // use the actual tide height instead of the boardwalk elevation.
            plane=0;
            if(site==9)return false;
            if(!EncoreGround.Wet)
            {
                if(site==7)plane=-3.15f;
                else if(site==3 && p.x<1f)plane=-3.6f;
                else return false;
                return true;
            }
            if(site==7)
            {
                bool link=Mathf.Abs(p.z-19)<3.2f&&p.x is >-34 and <-14 ||
                    Mathf.Abs(p.z-2)<3.2f&&p.x is >20 and <56;
                if(p.y>6&&link)plane=5.3f;
                else if(p.x>=-15.5f&&p.x<21.6f&&p.z>=-10&&p.z<=54)plane=p.y>6?5.3f:1.8f;
                else if(p.y<1&&p.x>20)plane=-1.8f;
                else if(Mathf.Abs(p.z-43)<3.1f&&p.y>2.53f)plane=1.8f;
                else if(p.y>4&&p.x<0&&p.z<-39)plane=3.42f;
            }
            else if(site==3)
            {
                float x=p.x+6.78f,z=p.z+2.175f;
                if(p.y>7)plane=6.4f;
                else if(p.y>4.9f&&p.x is >=8 and <24 && p.z is >-11 and <5)plane=4.31f;
                else if(p.y<.83f&&p.x<-23)plane=-1.65f;
                else if(Mathf.Abs(.851f*x-.525f*z)<1.92f&&Mathf.Abs(.525f*x+.851f*z)<10.41f)plane=.36f;
                else if(p.x is >=8 and <21.2f && p.z is >-10.6f and <4.55f)plane=.202f;
            }
            return true;
        }

        void LateUpdate()
        {
            if (!eye || !eye.isActiveAndEnabled || skip) return;
            var state=TacOpsServices.GameLoop;
            if(state!=null&&state.CurrentState!=GameState.Playing)return;
            int quality=TacOpsGraphicsSettings.CurrentPreset;
            var p=eye.transform.position;
            if(quality==0 || !TrySurfaceBelow(site,p,out float plane) ||
                p.y-plane<.22f || p.y-plane>9 || eye.transform.forward.y>.73f)
            {
                Shader.SetGlobalVector(Plane,Vector4.zero);
                lastPlane=-128;
                return;
            }
            // The shader reprojects the last image using its own view matrix.
            // Ignore subpixel head bob. Refresh immediately after a cut, a
            // surface change, a large turn, or a significant change in zoom.
            var rotation=eye.transform.rotation;
            double now=Time.realtimeSinceStartupAsDouble;
            if(plane==lastPlane && quality==lastQuality && Mathf.Abs(eye.aspect-lastAspect)<.001f &&
                Mathf.Abs(eye.fieldOfView-lastFov)<3f)
            {
                float travel=(lastEye-p).sqrMagnitude;
                float turn=Quaternion.Angle(lastRotation,rotation);
                // Pure camera rotation doesn't change the reflected point of
                // view. Reproject the cached image until the guard band runs
                // out. Refresh moving viewpoints and animated scenery earlier.
                double rate=travel<.0009f ? (turn<.4f ? 10 : 18) : quality>1 ? 40 : 28;
                if(travel<.16f && turn<6f && now-capturedAt<1.0/rate)return;
            }
            capturedAt=now; lastQuality=quality;
            lastFov=eye.fieldOfView; lastAspect=eye.aspect;
            lastPlane=plane; lastEye=p; lastRotation=rotation;
            try { Capture(eye,plane,quality); }
            catch(System.Exception e)
            {
                skip=true;
                Shader.SetGlobalVector(Plane,Vector4.zero);
                Debug.LogWarning("[Encore] Planar reflection is unavailable on this device. "+e.Message);
            }
        }

        public void Capture(Camera source,float plane,int quality)
        {
            if(!secondary)
            {
                var go=new GameObject("Wet surfaces"){hideFlags=HideFlags.HideAndDontSave};
                secondary=go.AddComponent<Camera>(); secondary.enabled=false;
                var data=secondary.GetUniversalAdditionalCameraData();
                // Renderer 1 draws the wet-surface view in forward, without
                // rerunning the primary camera's decals or ambient occlusion.
                data.SetRenderer(1);
                data.renderShadows=false;data.renderPostProcessing=false;
                data.requiresDepthOption=CameraOverrideOption.Off;
                data.requiresColorOption=CameraOverrideOption.Off;
                data.antialiasing=AntialiasingMode.None;
                data.volumeLayerMask=0;
                request=new UniversalRenderPipeline.SingleCameraRequest();
            }
            int width=quality>1?1280:832;
            int height=Mathf.Max(112,Mathf.RoundToInt(width/Mathf.Max(.5f,source.aspect)));
            if(!texture||texture.width!=width||texture.height!=height)
            {
                ReleaseTexture();
                texture=new RenderTexture(width,height,24,RenderTextureFormat.DefaultHDR,RenderTextureReadWrite.Linear)
                {
                    name="Ground radiance",hideFlags=HideFlags.HideAndDontSave,useMipMap=true,
                    autoGenerateMips=false,filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp
                };
                texture.Create(); request.destination=texture;
            }
            secondary.cullingMask=(1<<0)|(1<<TacOpsLayers.Environment);
            secondary.nearClipPlane=.067f;secondary.farClipPlane=369;
            secondary.clearFlags=CameraClearFlags.Skybox;
            secondary.backgroundColor=RenderSettings.fogColor;
            secondary.allowHDR=true;secondary.allowMSAA=false;
            secondary.useOcclusionCulling=false;
            secondary.aspect=source.aspect;
            secondary.fieldOfView=Mathf.Min(170f,source.fieldOfView+5f);
            var reflect=Matrix4x4.identity;
            reflect.m11=-1f;reflect.m13=2*plane;
            var view=source.worldToCameraMatrix*reflect;
            var p=source.transform.position;p.y=2*plane-p.y;
            var forward=source.transform.forward;forward.y*=-1;
            secondary.transform.SetPositionAndRotation(p,Quaternion.LookRotation(forward,Vector3.up));
            secondary.worldToCameraMatrix=view;
            secondary.ResetProjectionMatrix();
            var normal=view.MultiplyVector(Vector3.up).normalized;
            var point=view.MultiplyPoint(Vector3.up*(plane+.027f));
            secondary.projectionMatrix=secondary.CalculateObliqueMatrix(
                new Vector4(normal.x,normal.y,normal.z,-Vector3.Dot(point,normal)));
            // Z distinguishes a secondary image from the player's camera.
            // Reflected surfaces never need a second round of reflection probes.
            Shader.SetGlobalVector(Plane,new Vector4(plane,0,1,0));
            Shader.SetGlobalTexture(Reflection,Texture2D.blackTexture);
            bool inverted=GL.invertCulling;
            try
            {
                GL.invertCulling=!inverted;
                RenderPipeline.SubmitRenderRequest(secondary,request);
            }
            finally
            {
                GL.invertCulling=inverted;
                Shader.SetGlobalVector(Plane,Vector4.zero);
            }
            texture.GenerateMips();
            Shader.SetGlobalTexture(Reflection,texture);
            Shader.SetGlobalMatrix(VP,secondary.projectionMatrix*view);
            Shader.SetGlobalVector(Plane,new Vector4(plane,1,0,0));
        }
        void ReleaseTexture()
        {
            if(!texture)return;
            texture.Release();
            if(Application.isPlaying)Destroy(texture);else DestroyImmediate(texture);
            texture=null;
        }
        void OnDisable()
        {
            lastPlane=-128;
            Shader.SetGlobalVector(Plane,Vector4.zero);
            Shader.SetGlobalTexture(Reflection,Texture2D.blackTexture);
            ReleaseTexture();
            if(secondary)
            {
                if(Application.isPlaying)Destroy(secondary.gameObject);
                else DestroyImmediate(secondary.gameObject);
            }
        }
    }
}

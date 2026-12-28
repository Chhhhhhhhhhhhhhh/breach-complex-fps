using TacOps.Contracts;
using UnityEngine;
using UnityEngine.UI;
using static TacOps.UI.EncoreUI;

namespace TacOps.UI
{
    // All moving parts share one UI mesh, one transparent atlas and one material.
    [RequireComponent(typeof(CanvasRenderer))]
    [AddComponentMenu("")]
    public sealed class EliminationCrest : MaskableGraphic
    {
        enum Part { Frame, Orbit, Temple, Crown, Bridge, Brow, Cheek, Hinge, Fangs, Nose, Keystone, Lens, Edge, Upper, Lower, Slit }
        const int Cells = 4, PixelsPerUnit = 4, Tile = 128, Side = Cells * Tile;
        const float Half = Tile * .5f / PixelsPerUnit;
        // The plate artwork, hinge locations and travel distances use the same face coordinates.
        static readonly Vector2[] Centres =
        {
            new(0,-8), new(10,0), new(19,5), new(10,16), new(0,5), new(10,7),
            new(12,-7), new(13,-17), new(6,-18), new(0,-7), new(0,16), new(9,-2),
            new(10,6), new(10,5), new(10,-5), new(10,0)
        };
        static Texture2D atlas, relief;
        Material finish;
        float sampledAt=-1, sunlight=1, targetSunlight=1;
        static readonly int KeyDirection = Shader.PropertyToID("_Sun");
        static readonly int KeyTint = Shader.PropertyToID("_Key");
        static readonly int SkyTint = Shader.PropertyToID("_Sky");
        static readonly int BounceTint = Shader.PropertyToID("_Ground");
        public override Texture mainTexture => atlas;
        float time, release;
        bool precision, followUp;
        int streakTier;
        const float TrailDuration=.33f;
        float LockTime => followUp ? .124f : .179f;

        public void Prepare()
        {
            if (!atlas || !relief) atlas = BakePlates();
            if (!finish)
            {
                var shader=Resources.Load<Shader>("Encore/Faceplate");
                if (shader && shader.isSupported)
                {
                    finish=new Material(shader) { name="Elimination metal", hideFlags=HideFlags.HideAndDontSave };
                    finish.SetTexture("_Relief",relief);
                    material=finish;
                }
            }
            SetMaterialDirty();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (!finish) return;
            if (Application.isPlaying) Destroy(finish);
            else DestroyImmediate(finish);
        }

        // Probe only while the confirmation is visible. Let partial cover soften
        // the reflection without making it flicker at the edge of a door.
        float SunVisibility(Vector3 origin,Vector3 direction,float dt)
        {
            float now=Time.unscaledTime;
            float age=now-sampledAt;
            if (age>=.12f || age<0)
            {
                sampledAt=now;
                targetSunlight=Physics.Raycast(origin,direction,120f,TacOpsLayers.WorldGeometryMask,
                    QueryTriggerInteraction.Ignore) ? 0f : 1f;
                if (age>.35f || age<0) sunlight=targetSunlight;
            }
            sunlight=Mathf.Lerp(sunlight,targetSunlight,1-Mathf.Exp(-dt*15f));
            return sunlight;
        }

        // Use the world camera for light direction, independently of the fixed UI anchor.
        public void Relight(Camera eye,float dt)
        {
            if (!finish || !eye) return;
            Light sun=RenderSettings.sun;
            bool lit=sun && sun.isActiveAndEnabled;
            Vector3 toSun=lit ? -sun.transform.forward : Vector3.up;
            Vector3 light=eye.transform.InverseTransformDirection(toSun);
            float exposure=lit ? SunVisibility(eye.transform.position,toSun,dt) : 0f;
            float energy=lit ? Mathf.Clamp01(sun.intensity*.48f)*exposure : 0f;
            Color key=lit ? sun.color.linear : Color.white;
            Color sky=Color.Lerp(RenderSettings.ambientSkyColor.linear,RenderSettings.fogColor.linear,.44f);
            Color ground=RenderSettings.ambientGroundColor.linear;
            finish.SetVector(KeyDirection,new Vector4(light.x,light.y,-light.z,energy));
            finish.SetVector(KeyTint,Color.Lerp(Color.white,key,.81f));
            finish.SetVector(SkyTint,Color.Lerp(new Color(.57f,.63f,.70f),sky,.45f)*(.81f+.19f*exposure));
            finish.SetVector(BounceTint,Color.Lerp(new Color(.32f,.30f,.28f),ground,.38f)+key*(.065f*energy));
        }

        public void Present(float elapsed, float fade, bool headshot, bool repeat, int tier=0)
        {
            // The mesh can stay untouched throughout the long, fully readable hold.
            float t = Mathf.Min(elapsed,tier>0 ? .56f : .32f);
            if (t==time && fade==release && precision==headshot && repeat==followUp && tier==streakTier) return;
            time=t;
            release=fade;
            precision=headshot;
            followUp=repeat;
            streakTier=tier;
            SetVerticesDirty();
        }

        // Hinge points live in the closed mechanism, never in screen space. The visor
        // carries both eye sockets, both temples and the lips of its two shutters.
        readonly struct Joint
        {
            readonly Quaternion rotation;
            readonly Vector3 offset;
            public Joint(Quaternion r, Vector3 p) { rotation=r; offset=p; }
            public Vector3 Point(Vector3 p) => offset+rotation*p;
            public Vector3 Front => rotation*Vector3.back;
            public Vector3 Right => rotation*Vector3.right;
            public Vector3 Up => rotation*Vector3.up;
            public Joint Slide(float x,float y) => new Joint(rotation,Point(new Vector3(x,y,0)));
            public Joint Fold(float x,float y,float pitch,float yaw=0,float roll=0)
            {
                var pin=new Vector3(x,y,0);
                var r=rotation*Quaternion.Euler(pitch,yaw,roll);
                return new Joint(r,Point(pin)-r*pin);
            }
        }

        static float Travel(float t,float start,float stop) =>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,stop,t));

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!atlas || release>=1) return;

            // One drive, two stops. The visor opens on the crossbar, then the lower
            // jaw turns on its own pin below the cheeks. There are no free-flying panels.
            float t=time;
            float width = precision ? Travel(t,.019f,.110f) : Travel(t,0,.074f);
            float roof = precision ? Mathf.Lerp(.57f,1,Travel(t,0,.068f)) : Travel(t,.032f,.114f);
            float lid = precision ? Travel(t,.026f,.105f) : Travel(t,.007f,.081f);
            float cheeks = Travel(t,.056f,.134f);
            float jaw = Travel(t,.103f,.179f);
            float impact = LockTime;
            if (followUp)
            {
                // Short double-action stroke. A second kill never blanks the eyes or
                // flings the completed face apart while the next target is in sight.
                float squeeze=Travel(t,0,.050f)*(1-Travel(t,.055f,.124f));
                width=1-.42f*squeeze;
                roof=1-.49f*squeeze;
                cheeks=1-.62f*squeeze;
                jaw=1-.90f*squeeze;
                lid=1;
            }
            float contact=Travel(t,impact-.022f,impact)*(1-Travel(t,impact,impact+.043f));
            float fold=release*release;
            float yaw=(precision ? 43 : 28)*(1-width)+10*fold;
            float recoil=contact*1.45f;
            var frame=new Joint(Quaternion.identity,new Vector3(0,-recoil,0));
            var visor=frame.Fold(0,0,0,yaw);
            var temple=visor.Fold(16,4,0,19*(1-width)).Slide(0,-3*(1-roof));
            var brow=visor.Fold(2,4,0,0,-12*(1-lid));
            float roofAngle=78*(1-roof)+18*fold;
            var crown=frame.Fold(0,7,roofAngle);
            var cap=frame.Fold(0,7,roofAngle,-yaw*.36f);
            var bridge=frame.Fold(0,1,56*(1-roof));
            var hinge=frame.Fold(0,-4,-59*(1-cheeks)-16*fold);
            // Cheek plates retract under the visor before the jaw hinge closes.
            var cheek=hinge.Slide(-(precision ? 7 : 5)*(1-cheeks),0);
            var chin=hinge.Fold(0,-11,-28*(1-jaw)-16*fold);
            var latch=crown.Fold(0,10,(precision ? 26 : 9)*(1-lid));
            Color metal=precision ? RGB(0xFFBE48) : Color.white;
            Color steel=precision ? RGB(0xECA446) : RGB(0xD4E2EB);
            Color accent=streakTier>=3 ? RGB(0xFF6928) : streakTier==2 ? RGB(0xFFBE30) : Gold;
            Color eyes=Color.Lerp(precision?RGB(0xFFAB19):accent,Color.white,contact*.90f);

            // The paired louvers ignite at the lock. They draw behind the
            // temples and retract before the stationary hold, even on a re-hit.
            float trail=(t-impact+.016f)/TrailDuration;
            if (streakTier>0 && finish && trail>0 && trail<1)
            {
                Flare(mesh,1,trail,accent);
                Flare(mesh,-1,trail,accent);
            }

            Fit(mesh,Part.Frame,hinge,steel,false);
            Fit(mesh,Part.Orbit,visor,Color.white);
            Fit(mesh,Part.Temple,temple,steel);
            Fit(mesh,Part.Crown,cap,metal);
            Fit(mesh,Part.Bridge,bridge,metal,false);
            Fit(mesh,Part.Hinge,chin.Slide(-3*(1-cheeks),0),steel);
            Fit(mesh,Part.Fangs,chin,metal);
            Fit(mesh,Part.Cheek,cheek,metal);
            Fit(mesh,Part.Nose,hinge,metal,false);
            Fit(mesh,Part.Brow,brow,metal);
            Fit(mesh,Part.Keystone,latch,metal,false);
            Fit(mesh,Part.Lens,visor,eyes);
            if (lid<.999f)
            {
                var upper=visor.Fold(0,8,89*lid);
                var lower=visor.Fold(0,-7,-89*lid);
                Fit(mesh,Part.Upper,upper,metal);
                Fit(mesh,Part.Lower,lower,metal);
                var slit=Color.Lerp(eyes,Color.white,.32f);
                slit.a=1-lid;
                Fit(mesh,Part.Slit,visor,slit);
            }
            if(contact>0) Fit(mesh,Part.Edge,brow,new Color(1,1,1,contact*.9f));
        }

        void Flare(VertexHelper mesh, float sign, float phase, Color32 tint)
        {
            int i=mesh.currentVertCount;
            // z=2 distinguishes the emitter from the mirrored metal plates (±1).
            Vector4 state=new(phase,streakTier,2,0);
            void Corner(float u,float v)
            {
                var p=new Vector2(sign*(16+24*u),-17+36*v);
                mesh.AddVert(p,tint,new Vector2(u,v),state,Vector3.back,new Vector4(1,0,0,-1));
            }
            Corner(0,0); Corner(0,1); Corner(1,1); Corner(1,0);
            mesh.AddTriangle(i,i+1,i+2);
            mesh.AddTriangle(i,i+2,i+3);
        }

        // Project each rigid plate only after traversing its hinge chain. A single
        // mirrored transform keeps opposite ends exactly in phase at any frame rate.
        void Fit(VertexHelper mesh,Part part,Joint joint,Color tint,bool pair=true)
        {
            Vector2 centre=joint.Point(Centres[(int)part]);
            Vector2 x=joint.Right, y=joint.Up;
            if (part!=Part.Orbit && part!=Part.Lens && part!=Part.Slit && part!=Part.Edge)
            {
                float pass=(followUp ? .126f : .180f)+(26-Centres[(int)part].y)*.00155f;
                float sheen=1-Mathf.Clamp01(Mathf.Abs(time-pass)/.031f);
                tint=Color.Lerp(tint,Color.white,sheen*.52f);
            }
            Vector2 normal=joint.Front;
            Quad(mesh,part,centre,x,y,tint,normal,1);
            if (!pair) return;
            centre.x=-centre.x;
            x.x=-x.x;
            y.x=-y.x;
            normal.x=-normal.x;
            Quad(mesh,part,centre,x,y,tint,normal,-1);
        }

        void Quad(VertexHelper mesh,Part id,Vector2 centre,Vector2 u,Vector2 v,Color tint,Vector2 tilt,float mirror)
        {
            u *= Half-1;
            v *= Half-1;
            const float pad = 1f * PixelsPerUnit / Side;
            Vector2 uv = new((int)id%Cells/(float)Cells+pad,(int)id/Cells/(float)Cells+pad);
            const float span = 1f / Cells - 2*pad;
            Color32 color32 = tint;
            int i = mesh.currentVertCount;
            // Pass the sweep position through the same UV channel as the bevels.
            // Zero disables the sweep on single kills and during the hold.
            float sweep=streakTier>0 ? Travel(time,LockTime-.035f,LockTime+.175f) : 0;
            void Corner(Vector2 p, Vector2 st)
            {
                float band=sweep>0 && sweep<1 ? 1+(p.y+.44f*Mathf.Abs(p.x)+38-80*sweep)*.07f : 0;
                Vector4 slope = new(tilt.x*1.25f+p.x*.030f,tilt.y*1.25f+p.y*.020f,mirror,band);
                mesh.AddVert(p,color32,st,slope,Vector3.back,new Vector4(1,0,0,-1));
            }
            Corner(centre-u-v,uv);
            Corner(centre-u+v,uv+new Vector2(0,span));
            Corner(centre+u+v,uv+new Vector2(span,span));
            Corner(centre+u-v,uv+new Vector2(span,0));
            mesh.AddTriangle(i,i+1,i+2);
            mesh.AddTriangle(i,i+2,i+3);
        }

        // Rasterize the original vector plates once when the HUD is mounted. A mipmapped
        // shared atlas keeps slanted metal edges clean at the small gameplay size.
        static Texture2D BakePlates()
        {
            var pixels = new Color32[Side*Side];
            var cuts = new int[32];
            void Paint(Part id, int rgb, params float[] polygon)
            {
                int cell = (int)id;
                Vector2 origin = Centres[cell] - Vector2.one*Half;
                int first = cell/Cells*Tile*Side + (cell%Cells)*Tile;
                Color32 fill = RGB(rgb);
                for(int row=0; row<Tile; row++)
                {
                    float y = origin.y+(row+.5f)/PixelsPerUnit;
                    int n=0;
                    for (int a=polygon.Length-2,b=0; b<polygon.Length; a=b,b+=2)
                    {
                        float ay=polygon[a+1], by=polygon[b+1];
                        if ((ay>y)==(by>y)) continue;
                        float x = polygon[a]+(polygon[b]-polygon[a])*(y-ay)/(by-ay);
                        int col = Mathf.Clamp(Mathf.RoundToInt((x-origin.x)*PixelsPerUnit),0,Tile);
                        int j=n++;
                        while (j>0 && cuts[j-1]>col) { cuts[j]=cuts[j-1]; j--; }
                        cuts[j]=col;
                    }
                    for(int i=0; i<n; i+=2)
                        for(int col=cuts[i]; col<cuts[i+1]; col++) pixels[first+row*Side+col]=fill;
                }
            }
            const int Ink=0x0A131D, Dark=0x28394B, Steel=0x6F8494, Satin=0xACBFCD;
            const int Pearl=0xE2EDF3, Snow=0xFAFDFC, White=0xFFFFFF;

            // Sliding inner chassis and deep recessed optical sockets.
            Paint(Part.Frame,Ink, -12,2, 0,5, 12,2, 12,-13, 9,-20, 0,-21, -9,-20, -12,-13);
            Paint(Part.Frame,Steel, -8,-10, -6,-10, -6,-19, -8,-18);
            Paint(Part.Frame,Steel, 8,-10, 6,-10, 6,-19, 8,-18);
            Paint(Part.Frame,Satin, -2,-11, 2,-11, 1,-18, -1,-18);
            Paint(Part.Orbit,Ink, 0,4, 17,9, 20,4, 17,-7, 8,-11, 0,-6);
            Paint(Part.Orbit,Dark, 5,-6, 15,-3, 18,3, 17,-6, 8,-9);
            Paint(Part.Temple,Satin, 15,14, 20,14, 23,8, 22,-1, 18,-7, 16,-3, 18,5);
            Paint(Part.Temple,Steel, 18,5, 23,8, 22,-1, 18,-7, 16,-3);
            Paint(Part.Temple,Ink, 19,4, 22,6, 21,0, 19,-2);
            Paint(Part.Temple,Snow, 17,14, 20,14, 23,8, 21,9);

            // The two crown shields pivot around the inner brow. Wide light planes
            // and a few deep bevels survive even at 720p.
            Paint(Part.Crown,Pearl, 1,25.5f, 10,24.5f, 18,19, 20,13, 16,9, 1,5);
            Paint(Part.Crown,Snow, 1,25.5f, 10,24.5f, 16,19.5f, 11,14, 2,9);
            Paint(Part.Crown,Satin, 18,19, 20,13, 14,9, 10,12);
            Paint(Part.Crown,White, 1,25.5f, 10,24.5f, 18,19, 10,22.3f, 2,23);
            Paint(Part.Crown,Steel, 5,12, 15,17, 13.5f,14.5f, 6,10);
            Paint(Part.Bridge,Pearl, -5,11, 0,15, 5,11, 2,-3, 0,-5, -2,-3);
            Paint(Part.Bridge,Steel, 0,9, 4,9, 2,-3, 0,-5);
            Paint(Part.Brow,Snow, 0,6, 6,10, 17.8f,14, 20,10, 16.5f,5, 12,4, 3,-1, 0,0);
            Paint(Part.Brow,Satin, 2,2, 16,9, 20,10, 16.5f,5, 12,4, 3,-1);
            Paint(Part.Brow,White, 1,5, 6,10, 18,14, 16,11, 6,7);
            Paint(Part.Brow,Steel, 16,9, 20,10, 16.5f,5, 13,4.5f);
            Paint(Part.Keystone,Satin, -3.8f,26, 3.8f,26, 5.8f,21.5f, 3,10, 0,5, -3,10, -5.8f,21.5f);
            Paint(Part.Keystone,Snow, -3.8f,26, 3.8f,26, 3,18, 0,8, -3,18);
            Paint(Part.Keystone,Pearl, 0,26, 3.8f,26, 3,18, 0,8);
            Paint(Part.Keystone,Dark, -1.6f,26, 1.6f,26, .8f,21.5f, -.8f,21.5f);

            // A cheekbone cam locks the descending jaw behind the teeth.
            Paint(Part.Hinge,Steel, 10,-11, 17,-10, 16,-17, 10,-23, 8,-20);
            Paint(Part.Hinge,Pearl, 12,-13, 17,-10, 16,-16, 11,-22, 12,-17);
            Paint(Part.Hinge,Dark, 13,-14, 16,-12, 15,-15, 13,-17);
            Paint(Part.Fangs,Pearl, 0,-10, 7,-11, 11,-13, 11,-20, 9,-22,
                8,-17, 7.4f,-23.5f, 4.8f,-24, 4,-17, 3,-25, .6f,-25, .6f,-17, 0,-17);
            Paint(Part.Fangs,Snow, 0,-11, 10,-13, 8,-16, 0,-17);
            Paint(Part.Fangs,Satin, 2.5f,-17, 4,-17, 3,-25, .6f,-25);
            Paint(Part.Fangs,Steel, 8,-15, 11,-13, 11,-20, 9,-22);
            Paint(Part.Cheek,Snow, 3,-4, 7,-8, 15,-4.5f, 19,.5f, 21,-5, 19,-10,
                10,-14, 6,-12.5f);
            Paint(Part.Cheek,Satin, 7,-8, 15,-4.5f, 19,.5f, 18,-5, 11,-9);
            Paint(Part.Cheek,Steel, 11,-12, 21,-5, 19,-10, 10,-14);
            Paint(Part.Nose,Snow, -2,2, 2,2, 3,-4, 6,-10, 4,-13, 0,-12, -4,-13, -6,-10, -3,-4);
            Paint(Part.Nose,Satin, 0,1, 2,1, 3,-4, 6,-10, 4,-13, 0,-11);
            Paint(Part.Nose,Ink, 0,-4, 3.9f,-11.5f, 0,-10, -3.9f,-11.5f);

            // The slot remains lit until the two halves latch behind the brow and cheek.
            Paint(Part.Upper,Pearl, 0,8, 6,11, 17,11, 21,6, 19,2, 6,1, 0,2);
            Paint(Part.Upper,Snow, 0,8, 6,11, 17,11, 12,6, 3,4);
            Paint(Part.Upper,Steel, 12,6, 17,11, 21,6, 19,2, 16,3);
            Paint(Part.Upper,Ink, 0,3, 17,4, 19,2, 6,1, 0,1);
            Paint(Part.Lower,Satin, 0,-9, 8,-10, 19,-6, 20,1, 0,0);
            Paint(Part.Lower,Pearl, 0,-9, 10,-8, 15,-4, 5,-4, 0,-6);
            Paint(Part.Lower,Steel, 14,-4, 20,1, 19,-6, 8,-10);
            Paint(Part.Lower,Ink, 0,-5, 5,-3, 17,-2, 20,1, 0,2);

            // Only the silhouette and armour seams get an outline. Keep the eye slits unlined.
            Color32 outline = RGB(0x24323C,.60f);
            const int r=PixelsPerUnit;
            for (int y=r; y<Side-r; y++)
            for (int x=r; x<Side-r; x++)
            {
                int i=y*Side+x;
                if (pixels[i].a!=255 ||
                    (pixels[i-1].a==255 && pixels[i+1].a==255 && pixels[i-Side].a==255 && pixels[i+Side].a==255))
                    continue;
                for(int k=-r; k<=r; k++)
                for(int j=-r; j<=r; j++)
                {
                    int p=i+k*Side+j;
                    if(k*k+j*j<=r*r && pixels[p].a==0) pixels[p]=outline;
                }
            }
            Paint(Part.Slit,White, 0,.65f, 17,1.8f, 14,-.5f, 0,-1.8f);
            Paint(Part.Lens,White, 4,-2.5f, 14.5f,2.5f, 13,-1.1f, 8,-3.3f);
            Paint(Part.Edge,White, 2,2, 16,9, 20,10, 16,7.5f);

            relief=BakeRelief(pixels);
            var texture=new Texture2D(Side,Side,TextureFormat.RGBA32,true)
            {
                name="Elimination plates", wrapMode=TextureWrapMode.Clamp,
                filterMode=FilterMode.Trilinear, mipMapBias=-.35f
            };
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }

        // One linear atlas, generated alongside the plate artwork. RG stores
        // bevel slope. The two illuminated tiles use B for their soft spill.
        static Texture2D BakeRelief(Color32[] pixels)
        {
            var data=new Color32[pixels.Length];
            float Height(int i) => pixels[i].a==255 ? .52f+pixels[i].g*(.48f/255) : 0f;
            for(int y=0;y<Side;y++)
            for(int x=0;x<Side;x++)
            {
                int i=y*Side+x;
                Part part=(Part)(y/Tile*Cells+x/Tile);
                int u=x%Tile, v=y%Tile;
                if(part==Part.Lens || part==Part.Slit || part==Part.Edge)
                {
                    Vector2 p=Centres[(int)part]+new Vector2((u+.5f)/PixelsPerUnit-Half,(v+.5f)/PixelsPerUnit-Half);
                    bool slit=part==Part.Slit;
                    Vector2 a=slit ? Vector2.zero : new Vector2(5.5f,-2.1f);
                    Vector2 axis=slit ? new Vector2(15,.7f) : new Vector2(8,3.1f);
                    Vector2 v0=p-a;
                    float t=Mathf.Clamp01(Vector2.Dot(v0,axis)/axis.sqrMagnitude);
                    float spill=part==Part.Edge ? 0 : Mathf.Exp(-.115f*(v0-axis*t).sqrMagnitude);
                    data[i]=new Color32(128,128,(byte)(spill*255),255);
                    continue;
                }

                if(u<4 || v<4 || u>=Tile-4 || v>=Tile-4 || pixels[i].a==0)
                {
                    data[i]=new Color32(128,128,0,0);
                    continue;
                }
                float dx=.48f*(Height(i-4)-Height(i+4))+.32f*(Height(i-2)-Height(i+2));
                float dy=.48f*(Height(i-4*Side)-Height(i+4*Side))+.32f*(Height(i-2*Side)-Height(i+2*Side));
                data[i]=new Color32((byte)(128+dx*127),(byte)(128+dy*127),0,0);
            }
            var texture=new Texture2D(Side,Side,TextureFormat.RGBA32,true,true)
            {
                name="Elimination relief", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Trilinear
            };
            texture.SetPixels32(data);
            texture.Apply(true,true);
            return texture;
        }
    }
}

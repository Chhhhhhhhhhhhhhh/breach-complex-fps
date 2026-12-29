using UnityEngine;
using UnityEngine.UI;

namespace TacOps.UI
{
    public sealed class BenchTrace : MaskableGraphic
    {
        internal enum Kind { Leader, Butterfly, Claw, Dot, Ring, Check }
        internal Kind shape;
        Vector2 pin,pad;
        bool lit;
        public void Set(Vector2 start,Vector2 end,bool selected)
        {
            if((end-pin).sqrMagnitude<.05f && start==pad && lit==selected)return;
            pin=end;pad=start;lit=selected;SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper h)
        {
            h.Clear();
            var rect=rectTransform.rect;
            var center=rect.size*.5f;
            void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color tint)
            {
                int i=h.currentVertCount;
                void Point(Vector2 p)=>h.AddVert(new Vector3(p.x,-p.y,0),tint,Vector2.zero);
                Point(a);Point(b);Point(c);Point(d);
                h.AddTriangle(i,i+1,i+2);h.AddTriangle(i+2,i+3,i);
            }
            void Line(Vector2 a,Vector2 b,float w,Color c)
            {
                Vector2 dir=(b-a).normalized;
                var n=new Vector2(-dir.y,dir.x)*(w*.5f);
                Quad(a-n,a+n,b+n,b-n,c);
            }
            void Circle(Vector2 p,float r,float weight,Color c)
            {
                for(int j=0;j<32;j++){
                    float a=j*Mathf.PI/16,b=(j+1)*Mathf.PI/16;
                    Vector2 u=new Vector2(Mathf.Sin(a),Mathf.Cos(a)),v=new Vector2(Mathf.Sin(b),Mathf.Cos(b));
                    Quad(p+u*r,p+v*r,p+v*(r-weight),p+u*(r-weight),c);
                }
            }
            Vector2 P(float x,float y)=>new Vector2(x,y);
            switch(shape){
                case Kind.Check:
                    Line(P(3,10),P(8,15),2.4f,color);
                    Line(P(6.5f,15),P(17,4.5f),2.4f,color);
                    return;
                case Kind.Dot:Circle(center,9,9,color);return;
                case Kind.Ring:
                    Circle(center,15,1.8f,color);
                    Line(P(0,19),P(7,19),1.8f,color);Line(P(31,19),P(38,19),1.8f,color);
                    Line(P(19,0),P(19,7),1.8f,color);Line(P(19,31),P(19,38),1.8f,color);
                    return;
                case Kind.Butterfly:
                    Quad(P(24,15),P(44,2),P(40,10),P(28,21),color);
                    Line(P(24,16),P(5,29),3.2f,color);
                    Line(P(27,20),P(9,34),3.2f,color);
                    Line(P(5,28),P(10,35),2.1f,color);
                    Circle(P(24,17),2.6f,2.6f,color);
                    Circle(P(27,21),2.6f,2.6f,color);
                    return;
                case Kind.Claw:
                    Circle(P(10,30),6,2.6f,color);
                    Quad(P(10,23),P(20,12),P(25,19),P(16,29),color);
                    Quad(P(18,13),P(29,8),P(32,15),P(23,20),color);
                    Quad(P(27,9),P(37,9),P(35,16),P(29,16),color);
                    Quad(P(36,9),P(42,14),P(37,19),P(33,15),color);
                    Quad(P(42,14),P(43,21),P(38,23),P(37,18),color);
                    Quad(P(43,21),P(41,26),P(37,28),P(38,23),color);
                    Quad(P(41,26),P(39,29),P(33,33),P(37,27),color);
                    return;
            }
            if(pin==pad)return;
            var c=lit?EncoreUI.Gold:EncoreUI.Frost;
            var fine=c;fine.a=.65f;
            var elbow=pad+new Vector2(Mathf.Min(64,(pin.x-pad.x)*.4f),0);
            Line(pad,elbow,1.25f,fine);
            Line(elbow,pin+(elbow-pin).normalized*12,1.25f,fine);
            Circle(pin,12,12,EncoreUI.RGB(0x091316,.74f));
            Circle(pin,12,1.65f,c);
            Circle(pin,4,4,c);
        }
    }

    // A single shared, dithered studio backdrop behind the turntable.
    internal sealed class BenchStudio : MonoBehaviour
    {
        Texture2D bg;
        Material photos;
        public Material Create(RawImage target)
        {
            const int w=960,h=540;
            bg=new Texture2D(w,h,TextureFormat.RGBA32,false){name="Gunsmith light",wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[w*h];
            var rng=new System.Random(482);
            float Glow(float x)=>Mathf.Exp(-x*x);
            for(int j=0;j<h;j++){
                float y=1-j/(float)h;
                float key=Glow((y-.365f)/.272f);
                float soft=Glow((y-.496f)/.134f);
                float floor=Glow((y-.574f)/.089f);
                float low=Glow((y-.598f)/.024f);
                float strip=Glow((y-.162f)/.010f)+.31f*Glow((y-.159f)/.039f);
                float bounce=Glow((y-.557f)/.007f)+.23f*Glow((y-.552f)/.023f);
                for(int i=0;i<w;i++){
                    float x=i/(float)w;
                    float u=x-.59f;
                    float mid=Glow(u/.34f);
                    float side=Glow((x-.92f)/.11f);
                    float screen=Glow((x-.614f)/.255f);
                    float frame=.88f+.12f*Mathf.Cos(33*x+.7f*y);
                    float scatter=Glow((x-.72f+y*.28f)/.19f);
                    float wall=key*(.16f*mid+.47f*screen*frame+.15f*scatter);
                    float light=strip*(.42f*Glow((u-.16f)/.086f)+.21f*Glow((u+.19f)/.072f));
                    float shape=Glow((u+.195f)/.007f)+Glow((u-.235f)/.009f);
                    float reflected=side*(.29f*soft+.22f*bounce);
                    float contact=Glow((u+.01f)/.245f)*low;
                    float n=((float)rng.NextDouble()-.5f)*.012f;
                    float amount=.032f+n+.26f*wall+.090f*floor*mid-.116f*contact-.023f*shape*key;
                    float glow=.26f*light+.14f*reflected;
                    float baseLight=.035f+.021f*mid;
                    pixels[j*w+i]=new Color(baseLight+amount*.65f+glow*.7f,baseLight+.017f+amount*.91f+glow,baseLight+.029f+amount*1.12f+glow*1.12f,1);
                }
            }
            bg.SetPixels32(pixels);bg.Apply(false,true);target.texture=bg;
            var shader=Resources.Load<Shader>("Encore/WorkshopPlates");
            if(shader && shader.isSupported)photos=new Material(shader){hideFlags=HideFlags.DontSave};
            return photos;
        }
        void OnDestroy(){if(bg)Destroy(bg);if(photos)Destroy(photos);}
    }
}

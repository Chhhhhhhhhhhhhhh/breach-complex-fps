using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using TacOps.Contracts;
using static TacOps.UI.EncoreUI;

namespace TacOps.UI
{
    // Geometry is built once per canvas rebuild. No font-dependent symbols or external icon atlas.
    public sealed class EncoreMark : MaskableGraphic
    {
        public string shape;
        VertexHelper vh;
        Vector2 P(float x,float y) => UnityEngine.Rect.NormalizedToPoint(rectTransform.rect,new Vector2(x/32,1-y/32));
        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color tint)
        {
            int i=vh.currentVertCount;
            vh.AddVert(a,tint,Vector2.zero);vh.AddVert(b,tint,Vector2.zero);
            vh.AddVert(c,tint,Vector2.zero);vh.AddVert(d,tint,Vector2.zero);
            vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
        }
        void Line(float x,float y,float xx,float yy,float weight=2.1f)
        {
            var a=P(x,y);var b=P(xx,yy);
            var n=Vector2.Perpendicular((b-a).normalized)*(weight*rectTransform.rect.height/64);
            Quad(a+n,b+n,b-n,a-n,color);
        }
        void Circle(float x,float y,float r,float weight=2f)
        {
            for(int i=0;i<24;i++){
                float a=i*Mathf.PI/12,b=a+Mathf.PI/12;
                Line(x+r*Mathf.Cos(a),y+r*Mathf.Sin(a),x+r*Mathf.Cos(b),y+r*Mathf.Sin(b),weight);
            }
        }
        void Path(params float[] a)
        {
            for(int j=2;j<a.Length;j+=2)Line(a[j-2],a[j-1],a[j],a[j+1]);
        }
        protected override void OnPopulateMesh(VertexHelper v)
        {
            vh=v;v.Clear();
            switch(shape)
            {
                case "crest":
                    // The same forward cut as the Windows mark. No raster scaling in the menus.
                    Quad(P(5.2f,6),P(11.45f,6),P(6.28f,26),P(.03f,26),color);
                    Color white=Frost;white.a=color.a;
                    Quad(P(13.55f,6),P(19.15f,6),P(14.2f,26),P(8.6f,26),white);
                    Quad(P(24.7f,6),P(31.95f,6),P(19.1f,19.85f),P(14.96f,15.96f),white);
                    Quad(P(15.34f,17.01f),P(20.52f,13.5f),P(28.28f,26),P(21.32f,26),white);break;
                case "monitor":
                    Path(3,5,29,5,29,23,3,23,3,5); Line(16,23,16,28); Line(9,28,23,28); break;
                case "mouse":
                    Path(12,3,20,3,25,8,25,23,20,29,12,29,7,23,7,8,12,3);
                    Line(16,3,16,14); Line(7,14,25,14); break;
                case "keyboard":
                    Path(2,7,30,7,30,25,2,25,2,7);
                    for(int y=12;y<=16;y+=4)for(int x=6;x<=24;x+=6)Line(x,y,x+2,y);
                    Line(9,21,23,21); break;
                case "sound":
                    Path(3,12,9,12,16,6,16,26,9,20,3,20,3,12);
                    Path(20,11,23,14,23,18,20,21); Path(24,7,29,13,29,19,24,25); break;
                case "gear":
                    Circle(16,16,10);Circle(16,16,3.7f);
                    for(int i=0;i<8;i++){float a=i*Mathf.PI/4;float x=Mathf.Cos(a),y=Mathf.Sin(a);Line(16+10*x,16+10*y,16+14*x,16+14*y,4);}break;
                case "case":
                    Path(11,9,11,5,21,5,21,9);Path(3,9,29,9,29,26,3,26,3,9);Line(3,16,29,16);Line(10,13,10,20,3);Line(22,13,22,20,3);break;
                case "exit":Path(14,5,5,5,5,27,14,27);Path(20,9,28,16,20,23);Line(12,16,28,16);break;
                case "world":Circle(16,16,13);Path(15,3,11,9,11,23,15,29);Path(17,3,21,9,21,23,17,29);Line(3,16,29,16);break;
                case "next":Path(11,6,21,16,11,26);break;
                case "prev":Path(21,6,11,16,21,26);break;
                case "pin":Path(6,14,6,10,10,5,16,3,22,5,26,10,26,14,23,20,16,29,9,20,6,14);Circle(16,13,3.5f);break;
                case "sun":Circle(16,16,6.5f);for(int i=0;i<8;i++){float a=i*Mathf.PI/4;float x=Mathf.Cos(a),y=Mathf.Sin(a);Line(16+10*x,16+10*y,16+14*x,16+14*y);}break;
                case "dusk":Line(1,20,31,20);Line(7,25,25,25);Path(9,20,9,16,12,12,16,11,20,12,23,16,23,20);Line(16,3,16,8);Line(4,8,8,12);Line(28,8,24,12);break;
                case "cloud":
                    Path(7,24,3,22,2,18,4,14,8,13,11,8,16,6,21,8,24,14,28,15,30,19,28,23,25,24,7,24);
                    break;
                case "mist":
                    Line(3,7,23,7);Line(8,13,30,13);Line(1,19,18,19);Line(21,19,27,19);Line(6,25,29,25);
                    break;
                case "storm":
                    Path(11,20,6,20,2,17,3,12,7,10,11,5,17,5,22,10,27,11,30,16,27,20,22,20);
                    Path(18,13,12,22,18,22,14,30);
                    break;
                case "dawn":
                    Path(7,23,8,18,11,15,16,14,21,15,24,18,25,23);
                    Line(1,23,31,23);Line(7,28,25,28);Line(16,2,16,11);Path(11,7,16,2,21,7);
                    break;
                case "night":
                    Path(21,3,16,5,12,10,12,16,15,21,20,23,26,22,29,19,26,25,20,29,13,29,7,25,3,19,3,12,7,6,13,3,21,3);
                    Line(24,6,24,14);Line(20,10,28,10);break;
                case "snow":
                    for(int i=0;i<6;i++)
                    {
                        float a=i*Mathf.PI/3,x=Mathf.Cos(a),y=Mathf.Sin(a);
                        Line(16,16,16+14*x,16+14*y);
                        for(int s=-1;s<=1;s+=2)Line(16+9*x,16+9*y,16+12*x+4*y*s,16+12*y-4*x*s);
                    }
                    break;
                case "wind":
                    Path(4,11,18,11,21,8,20,5,17,4,14,6);
                    Path(1,16,26,16,30,12,29,9,26,8,24,9);
                    Path(6,21,21,21,24,24,23,27,20,28,17,26);break;
                case "rain":Path(5,20,2,17,3,12,7,10,11,5,17,5,22,10,27,11,30,16,27,20,5,20);for(int i=0;i<3;i++)Line(11+6*i,23,8+6*i,29);break;
                case "target": Circle(16,16,10);Line(1,16,11,16);Line(21,16,31,16);Line(16,1,16,11);Line(16,21,16,31);break;
                case "plus":Line(16,3,16,29,7);Line(3,16,29,16,7);break;
                case "hatch":
                    float step=rectTransform.rect.height*32/rectTransform.rect.width;
                    for(float x=0;x+step<32;x+=step*.55f)
                        Quad(P(x,32),P(x+step*.6f,0),P(x+step*.82f,0),P(x+step*.22f,32),color);break;
            }
            vh=null;
        }
    }

    static class EncoreDesign
    {
        internal static readonly Color Panel=RGB(0x10161A,.986f), Slate=RGB(0x20292E,.96f), Rule=RGB(0xD8E6EA,.15f);
        static readonly Dictionary<WeaponId,Sprite> art=new();
        public static Sprite Portrait(WeaponId id)
        {
            if(!LoadoutSlotRules.IsFirearm(id))return null;
            if(art.TryGetValue(id,out var s)&&s)return s;
            var tex=Resources.Load<Texture2D>("Arsenal/"+id);
            if(!tex)return null;
            s=Sprite.Create(tex,new UnityEngine.Rect(0,0,tex.width,tex.height),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
            s.name=id+" Portrait"; art[id]=s;return s;
        }
        public static EncoreMark Icon(Transform p,string shape,float x,float y,float w,float h,Color c)
        {
            var g=Rect(p,shape,x,y,w,h).gameObject.AddComponent<EncoreMark>();
            g.shape=shape;g.color=c;g.raycastTarget=false;return g;
        }
        public static void At(Transform t,float x,float y,float w,float h)
        {
            if(t is RectTransform r){r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(w,h);}
        }
        public static TMP_Text Fit(TMP_Text t,float size,float min=0)
        {
            if(t){t.fontSize=size;t.fontSizeMax=size;t.fontSizeMin=min>0?min:size*.74f;
                t.enableAutoSizing=true;t.textWrappingMode=TextWrappingModes.NoWrap;
                t.overflowMode=TextOverflowModes.Ellipsis;}
            return t;
        }
        public static void Flat(Image g, Color c)
        {
            if(!g)return;g.sprite=null;g.type=Image.Type.Simple;g.color=c;
        }
        public static void Hero(Transform p, float opacity)
        {
            var art=Photo(p,"Operator");
            art.texture=Resources.Load<Texture2D>("EncoreOperator");
            art.color=new Color(1,1,1,opacity);
            art.transform.SetAsFirstSibling();
        }
    }
}

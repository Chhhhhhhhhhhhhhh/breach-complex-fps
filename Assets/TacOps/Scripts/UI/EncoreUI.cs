using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TacOps.Contracts;

namespace TacOps.UI
{
    // Design coordinates are top/left relative to the existing 1920 x 1080 canvas.
    internal static class EncoreUI
    {
        public static readonly Color Ink = RGB(0x091114);
        public static readonly Color Frost = RGB(0xF2F5F4);
        public static readonly Color Soft = RGB(0xBDCBCE);
        public static readonly Color Gold = RGB(0xD1F447);
        public static readonly Color Aqua = RGB(0x69E7CF);
        public static Color RGB(int packed, float alpha=1) => new Color32((byte)(packed>>16),(byte)(packed>>8),(byte)packed,(byte)(alpha*255));
        public static string L(string zh,string en) => TacOpsLoc.IsChinese ? zh : en;
        public static string Clock(float time)
        {
            int ms=Mathf.Max(0,Mathf.RoundToInt(time*1000));
            return $"{ms/60000:00}:{ms/1000%60:00}.{ms%1000:000}";
        }

        public static RectTransform Rect(Transform parent,string name,float x,float y,float w,float h)
        {
            var r=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.gameObject.layer=parent.gameObject.layer;
            r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
            r.anchoredPosition=new Vector2(x,-y);
            r.sizeDelta=new Vector2(w,h);
            return r;
        }
        public static void Fill(RectTransform r)
        {
            r.pivot=new Vector2(.5f,.5f);
            r.anchorMin=Vector2.zero; r.anchorMax=Vector2.one;
            r.offsetMin=r.offsetMax=Vector2.zero;
        }
        public static RectTransform Center(Transform parent,string name,float w=1920,float h=1080)
        {
            var r=Rect(parent,name,0,0,w,h);
            r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);
            r.anchoredPosition=Vector2.zero;
            return r;
        }
        public static Image Box(Transform parent,string name,float x,float y,float w,float h,Color color)
        {
            var r=Rect(parent,name,x,y,w,h);
            var img=r.gameObject.AddComponent<Image>(); img.color=color; img.raycastTarget=false;
            return img;
        }
        public static RawImage Photo(Transform parent,string name)
        {
            var r=Center(parent,name);
            var im=r.gameObject.AddComponent<RawImage>();im.raycastTarget=false;
            var fit=r.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio=16f/9;fit.aspectMode=AspectRatioFitter.AspectMode.EnvelopeParent;
            return im;
        }
        public static TMP_Text Type(Transform parent,TMP_FontAsset font,string s,float x,float y,float w,float h,float size,Color tint,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
        {
            var t=Rect(parent,"Label",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font=font; t.fontSize=size;t.color=tint; t.alignment=align;
            t.raycastTarget=false;t.textWrappingMode=TextWrappingModes.NoWrap;
            t.overflowMode=TextOverflowModes.Overflow;t.text=s;
            return t;
        }
        public static Button Press(Image image,UnityEngine.Events.UnityAction action, bool primary=false)
        {
            var b=image.gameObject.AddComponent<Button>();
            image.raycastTarget=true;
            b.targetGraphic=image;
            var cb=b.colors;
            cb.normalColor=Color.white;cb.highlightedColor=new Color(1.28f,1.29f,1.35f);
            cb.pressedColor=new Color(.77f,.82f,.86f);cb.selectedColor=Color.white;
            cb.fadeDuration=.09f;b.colors=cb;
            b.navigation=new Navigation{mode=Navigation.Mode.None};
            b.onClick.AddListener(()=>{if(!primary)TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick,.6f);action();});
            image.gameObject.AddComponent<EncoreHover>();
            return b;
        }
        public static void Stripes(Transform parent,float x,float y,int count,float length,float width,Color color)
        {
            for(int i=0;i<count;i++)
            {
                var bar=Box(parent,"Stripe",x+i*width*1.68f,y,width,length,color);
                bar.rectTransform.localRotation=Quaternion.Euler(0,0,-23);
            }
        }
        public static void Shade(Transform parent,bool horizontal,Color first,Color last,float mid=.5f,float knee=.5f)
        {
            var r=Rect(parent,"Shade",0,0,1,1);
            Fill(r);
            r.gameObject.AddComponent<CanvasRenderer>();
            var g=r.gameObject.AddComponent<EncoreGradient>();g.raycastTarget=false;
            g.Horizontal=horizontal;g.First=first;g.Last=last;g.Mid=mid;g.Knee=knee;
        }
    }

    sealed class EncoreHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        Image line;
        public bool Hovered => line && line.enabled;
        public void OnPointerEnter(PointerEventData e)
        {
            if (line==null)
            {
                var r=(RectTransform)transform;
                line=EncoreUI.Box(r,"Focus",0,r.rect.height-3,r.rect.width,3,EncoreUI.Frost);
            }
            line.enabled=true;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiHover,.37f);
        }
        internal void ClearFocus() { if(line) line.enabled=false; }
        public void OnPointerExit(PointerEventData e) => ClearFocus();
        void OnDisable() => ClearFocus();
    }

    [RequireComponent(typeof(CanvasRenderer))]
    sealed class EncoreGradient : Image
    {
        public bool Horizontal;
        public Color First,Last;
        public float Mid,Knee;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect=rectTransform.rect;
            for(int j=0;j<=2;j++)
            {
                var c=j==0 ? First : j==2 ? Last : Color.Lerp(First,Last,Knee);
                float v=j==1 ? Mid : j*.5f;
                for(int k=0;k<2;k++)
                {
                    var p=new Vector2(Horizontal ? v : k,Horizontal ? k : 1-v);
                    vh.AddVert(Rect.NormalizedToPoint(rect,p),c,Vector2.zero);
                }
                if(j==0)continue;
                int i=j*2-2;
                vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i+1,i+3,i+2);
            }
        }
    }
}

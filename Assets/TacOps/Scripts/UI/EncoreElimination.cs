using TacOps.Contracts;
using UnityEngine;
using UnityEngine.UI;
using static TacOps.UI.EncoreUI;

namespace TacOps.UI
{
    // One transparent cutout. Only a fine silhouette follows the skull on bright backgrounds.
    static class EliminationCrest
    {
        const int Scale = 6, Width = 38*Scale, Height = 42*Scale;
        static Texture2D mark;

        public static Texture2D Get()
        {
            if (mark) return mark;
            Color ink = RGB(0x0A1118), light = RGB(0xFAFDFD), cold = RGB(0xCDD9E0);
            var pixels = new Color32[Width*Height];
            float sign = 1;
            Vector2 Point(float x, float y) => new Vector2(Width*.5f+sign*x*Scale,Height*.5f+y*Scale);
            static float Edge(Vector2 a, Vector2 b, Vector2 p) =>
                (b.x-a.x)*(p.y-a.y) - (b.y-a.y)*(p.x-a.x);
            void Triangle(Color32 tint, Vector2 a, Vector2 b, Vector2 c)
            {
                float area = Edge(a,b,c);
                if (Mathf.Abs(area) < .001f) return;
                if (area < 0) (c,b) = (b,c);
                Vector2 lo = Vector2.Min(a,Vector2.Min(b,c)), hi = Vector2.Max(a,Vector2.Max(b,c));
                for(int y=(int)lo.y; y<hi.y; y++)
                for(int x=(int)lo.x; x<hi.x; x++)
                {
                    Vector2 p = new Vector2(x+.5f,y+.5f);
                    if(Edge(a,b,p)>=0 && Edge(b,c,p)>=0 && Edge(c,a,p)>=0) pixels[y*Width+x]=tint;
                }
            }
            void Quad(Color32 tint, float x0,float y0, float x1,float y1, float x2,float y2, float x3,float y3)
            {
                Vector2 a=Point(x0,y0), b=Point(x1,y1), c=Point(x2,y2), d=Point(x3,y3);
                Triangle(tint,a,b,c);
                Triangle(tint,c,d,a);
            }
            for(int side=0; side<2; side++)
            {
                sign = side==0 ? 1 : -1;
                Color face = side==0 ? RGB(0xE1EBEF) : light;
                // Carved temples, brow, cheekbone, and separate teeth.
                Quad(face,0,17,8,16,14,11,0,9);
                Quad(face,0,10,14,11,16,5,0,0);
                Quad(face,0,2,16,5,14,-6,0,-9);
                Quad(face,0,-8,13,-4,13,-10,0,-13);
                Quad(face,0,-10,9,-10,8,-15,0,-16);
                Quad(face,0,-14,1.5f,-14,1.5f,-19,0,-19);
                Quad(face,2.8f,-14,5.1f,-14,5.1f,-18,2.8f,-18.5f);
                Quad(face,6.4f,-13,8.4f,-13,8,-16.5f,6.4f,-17);
                Quad(cold,13,10,16,5,14,-5,12,-2);
                Quad(ink,2,-3,12,1,11,-5,6,-7);
                Quad(ink,2,-3,7,-6,4,-8,2,-6);
                Quad(ink,0,-6,2.6f,-12,0,-11,0,-11);
            }
            // A one-pixel contour protects the white teeth against sky and concrete.
            Color32 edge = RGB(0x0C1319,.81f);
            for (int y=Scale; y<Height-Scale; y++)
            for (int x=Scale; x<Width-Scale; x++)
            {
                int i = y*Width+x;
                if (pixels[i].a != 255) continue;
                for (int k=-Scale;k<=Scale;k++)
                for (int m=-Scale;m<=Scale;m++)
                {
                    if (m*m+k*k > Scale*Scale) continue;
                    int j=i+k*Width+m;
                    if (pixels[j].a==0) pixels[j]=edge;
                }
            }
            mark = new Texture2D(Width, Height, TextureFormat.RGBA32, true)
            {
                name="Skull", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Trilinear, mipMapBias=-.3f
            };
            mark.SetPixels32(pixels);
            mark.Apply(true,true);
            return mark;
        }
    }

    public sealed partial class TacOpsHudController
    {
        static readonly Color PrecisionTint = RGB(0xFFCB62);
        RawImage _killSkull;

        void MountElimination(Transform parent)
        {
            if (_killPopRoot) return;
            _killPopRoot = Center(parent, "KillConfirmPopBadge", 48, 53);
            _killPopGroup = EnsureNonBlockingCanvasGroup(_killPopRoot.gameObject);
            _killPopGroup.alpha = 0;
            _killSkull = _killPopRoot.gameObject.AddComponent<RawImage>();
            _killSkull.raycastTarget = false;
            _killSkull.texture = EliminationCrest.Get();
            _killPopRoot.gameObject.layer = TacOpsLayers.UI;
        }

        void ClearElimination()
        {
            _killPopTimer = _killPopElapsed = 0;
            if (_killPopGroup) _killPopGroup.alpha = 0;
        }

        void ConfirmElimination(bool headshot)
        {
            EnsureKineticFeedbackElements();
            if (!_killSkull) return;
            float y = _scopeOverlayAlpha > .05f ? .19f : .34f;
            _killPopRoot.anchorMin = _killPopRoot.anchorMax = new Vector2(.5f,y);
            _killSkull.color = headshot ? PrecisionTint : Color.white;
            _killPopTimer = headshot ? .76f : .66f;
            _killPopElapsed = 0;
            TickElimination(0);
        }

        void TickElimination(float dt)
        {
            if (_killPopTimer<=0 || !_killPopGroup) return;
            if (_scopeOverlayAlpha > .05f && _killPopRoot.anchorMin.y > .2f)
                _killPopRoot.anchorMin = _killPopRoot.anchorMax = new Vector2(.5f,.19f);
            _killPopElapsed += dt;
            _killPopTimer = Mathf.Max(0, _killPopTimer-dt);
            float snap = Mathf.Exp(-23f*_killPopElapsed);
            float fade = Mathf.SmoothStep(0,1,1 - _killPopTimer/.22f);
            _killPopGroup.alpha = 1-fade;
            _killPopRoot.localScale = Vector3.one*(1 + .28f*snap*Mathf.Cos(34f*_killPopElapsed) - .09f*fade);
            _killPopRoot.anchoredPosition = new Vector2(0,-4*snap + 6*fade);
        }
    }
}

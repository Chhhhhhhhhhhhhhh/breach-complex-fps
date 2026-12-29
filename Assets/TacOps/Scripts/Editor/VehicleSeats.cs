using System.Collections.Generic;
using UnityEngine;

namespace TacOps.Editor
{
    internal sealed partial class YardEquipment
    {
        internal static Mesh Cabin(List<Vector3> shell,List<Vector3> normal,bool tall)
        {
            var e=new YardEquipment(true);
            // Opaque inward-facing lining. Preserve the original obstruction
            // from every angle, including when a player walks up to the glass.
            for(int i=0;i<shell.Count;i+=3)
            {
                int start=e.points.Count;
                for(int j=i;j<i+3;j++)e.Vertex(shell[j],-normal[j],0x334657,Screen,0,0);
                e.Tri(start,start+1,start+2,true);
            }
            e.Contents(tall);
            return e.Bake(tall?"Touring seats":"Street seats");
        }

        // Rings with a flatter centre and soft outer bolsters.
        void Cushion(Vector3 p,float w,float h,float d,int col,float rake)
        {
            const int sides=12;
            int offset=points.Count;
            for(int layer=0;layer<=4;layer++)
            {
                float lift=new[]{-.5f,-.36f,.16f,.38f,.5f}[layer];
                float factor=new[]{.64f,1,.99f,.90f,.53f}[layer];
                float slope=new[]{-1,-.16f,.02f,.32f,1.22f}[layer];
                for(int j=0;j<sides;j++)
                {
                    float a=Mathf.PI*2*j/sides;
                    float x=Mathf.Cos(a),z=Mathf.Sin(a);
                    float sx=Mathf.Sign(x)*Mathf.Pow(Mathf.Abs(x),.43f);
                    float sz=Mathf.Sign(z)*Mathf.Pow(Mathf.Abs(z),.55f);
                    float ridge=Mathf.Max(0,sz)*sx*sx*.19f;
                    var v=p+P(sx*w*.5f*factor,h*lift,sz*.5f*d*factor+ridge*d-lift*rake);
                    var n=P(x*Mathf.Abs(x),slope,z*Mathf.Abs(z)).normalized;
                    Vertex(v,n,col,Canvas,sx,sz);
                }
                if(layer==0)continue;
                for(int j=0;j<sides;j++)
                {
                    int b=offset+layer*sides+j,c=offset+layer*sides+(j+1)%sides;
                    Pair(b-sides,c-sides,c,b,normals[b]+normals[c]+normals[b-sides]+normals[c-sides]);
                }
            }
            for(int i=1;i<sides-1;i++)
            {
                int top=offset+sides*4;
                Tri(offset,offset+i,offset+i+1);
                Tri(top,top+i,top+i+1,true);
            }
        }

        void Contents(bool tall)
        {
            float top=tall?.623f:.482f;
            // Cover the body-coloured top of the underlying lower hull.
            Box(P(0,.050f,0),P(1.618f,.155f,2.57f),0x181e22,Rubber);
            Box(P(0,.111f,1.177f),P(1.53f,.078f,.478f),0x393f46,Rubber,Quaternion.Euler(4,0,0));
            Box(P(0,.131f,-1.117f),P(1.52f,.035f,.463f),0x293135,Rubber);
            Cushion(P(-.421f,.146f,1.118f),.52f,.112f,.28f,0x282c33,0);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*.416f;
                for(int row=0;row<2;row++)
                {
                    float z=row==0?.237f:-.607f;
                    float h=top*(row==0?.76f:.677f);
                    Cushion(P(x,h*.412f,z),.60f,h,.19f,0x34383c,.108f);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var a=P(x+.084f*j,h*.70f,z-.055f);
                        Shaft(a,a+Y*.075f,.009f,0x8d9699,Steel,6,false);
                    }
                    Cushion(P(x,h+.022f,z-.047f),.356f,.163f,.155f,0x60636a,.025f);
                    var low=P(x+.269f*s,0,z+.047f);
                    Shaft(low,low+P(-s*.03f,h*.74f,-.108f),.018f,0x56575a,Canvas,6,false);
                }
                Shaft(P(.849f*s,.015f,.21f),P(.746f*s,top,.227f),.048f,0x272930,Rubber,6,false);
                Shaft(P(.865f*s,.016f,-1.21f),P(.714f*s,top-.06f,-.83f),.053f,0x2b3037,Rubber,7,false);
                Shaft(P(.884f*s,.016f,1.515f),P(.675f*s,top,.755f),.041f,0x333b46,Rubber,7,false);
            }
            var hub=P(-.42f,.151f,.825f);
            var axis=P(0,-.47f,1).normalized;
            var along=Vector3.Cross(axis,X);
            Shaft(hub,hub+axis*.286f,.045f,0x212730,Rubber);
            Shaft(hub-axis*.024f,hub+axis*.028f,.078f,0x464e56,Rubber,10);
            for(int j=0;j<20;j++)
            {
                Vector3 OnRim(int s)
                {
                    float a=s*Mathf.PI/10;
                    return hub+.175f*(Mathf.Cos(a)*X+Mathf.Sin(a)*along);
                }
                Shaft(OnRim(j),OnRim(j+1),.017f,0x333a42,Rubber,6,false);
                if(j==0||j==10||j==15)Shaft(hub,OnRim(j),.019f,0x61656b,Steel,6,false);
            }
            var arm=P(0,top-.016f,.76f);
            Shaft(arm,arm+P(0,-.089f,-.063f),.014f,Black,Rubber);
            Box(arm+P(0,-.092f,-.077f),P(.231f,.067f,.036f),0x30343e,Rubber,Quaternion.Euler(-4,-11,0));
        }
    }
}

using UnityEngine;

namespace TacOps.Editor
{
    internal sealed partial class YardEquipment
    {
        // The three cells share their lacing posts. The folded liner stays
        // inside the cage, even where the aggregate presses it outwards.
        void Gabions()
        {
            const float unit=4f/3;
            const int wire=0x85867e, soil=0x80705d;
            int[] sand={0xbba481,0xaf9776,0xb79f79};
            float Edge(float u)=>1.032f+.018f*Mathf.Cos(2*Mathf.PI*u);
            for(int cell=0;cell<3;cell++)
            {
                float cx=(cell-1)*unit;
                Box(P(cx,.509f,0),P(1.183f,1.018f,.94f),0x867052,Canvas);
                void Liner(Vector3 center,Vector3 side,Vector3 n)
                {
                    float width=side.magnitude;
                    int xCount=close?16:6, yCount=close?10:4;
                    int start=points.Count;
                    Vector3 t=side/width;
                    for(int j=0;j<=yCount;j++)
                    for(int i=0;i<=xCount;i++)
                    {
                        float u=(float)i/xCount,v=(float)j/yCount;
                        float mid=Mathf.Sin(Mathf.PI*u),fold=Mathf.Sin(13*u+1.07f*v+cell);
                        float bulge=Mathf.Sin(Mathf.PI*v);
                        float swell=mid*bulge*(.046f+.008f*fold);
                        float cinch=.011f*Mathf.Sin(6.28f*6*u)*(.46f+.41f*v);
                        var p=center+side*(u-.5f)+n*(swell-.054f+cinch*mid)+Y*(v*(Edge(u)+.02f));
                        var normal=(n-t*(.156f*bulge*Mathf.Cos(u*Mathf.PI)+.046f*fold)-
                              Y*(.137f*mid*Mathf.Cos(Mathf.PI*v))).normalized;
                        float ao=(.63f+.37f*mid)*Mathf.SmoothStep(.47f,1,Mathf.Clamp01(v*3.3f));
                        int a=Vertex(p,normal,sand[cell],Canvas,u,v,ao);
                        if(i>0 && j>0)Pair(a-xCount-2,a-xCount-1,a,a-1,n);
                    }
                    // Keep every wire across the LOD transition. Only the cross-section gets simpler.
                    int divisions=width>1.1f?6:5;
                    for(int i=0;i<=divisions;i++)
                    {
                        var at=center+side*((float)i/divisions-.5f)+n*.003f;
                        Shaft(at+.016f*Y,at+1.083f*Y,i==0||i==divisions?.011f:.0054f,wire,Steel,close?6:4,false);
                    }
                    for(int j=0;j<=5;j++)
                    {
                        var at=center+Y*(.037f+.207f*j)+n*.010f;
                        Shaft(at-side*.5f,at+side*.5f,j==0||j==5?.0087f:.0056f,wire,Steel,close?6:4,false);
                    }
                    // Roped top hem meets the steel outline without a flat lid.
                    int knots=close?8:4;
                    for(int i=0;i<knots;i++)
                    {
                        float a=(float)i/knots,b=(float)(i+1)/knots;
                        var edge=center-n*.053f;
                        Shaft(edge+side*(a-.5f)+Y*(Edge(a)+.012f),
                              edge+side*(b-.5f)+Y*(Edge(b)+.012f),.026f,sand[cell],Canvas,close?7:4,false);
                    }
                }

                for(int side=-1;side<=1;side+=2)
                {
                    Liner(P(cx,0,.527f*side),X*1.296f,Z*side);
                    Liner(P(cx+.648f*side,0,0),Z*1.052f,X*side);
                }
                if(close)
                {
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var origin=P(cx-unit*.5f+.013f,0,.531f*sign);
                        void Spiral(Vector3 p)
                        {
                            const int turns=16,steps=turns*6;
                            int offset=points.Count;
                            for(int k=0;k<=steps;k++)
                            {
                                float phase=k*Mathf.PI/3;
                                var arm=P(Mathf.Cos(phase),0,Mathf.Sin(phase));
                                var center=p+Y*(.05f+1.016f*k/steps)+.023f*arm;
                                for(int f=0;f<4;f++)
                                {
                                    var n=f==0?Y:f==1?arm:f==2?-Y:-arm;
                                    Vertex(center+.0045f*n,n,0xaaa99a,Steel,0,0);
                                }
                                if(k==0)continue;
                                int first=offset+k*4;
                                for(int f=0;f<4;f++)
                                {
                                    int a=first+f,b=first+(f+1)%4;
                                    Pair(a-4,b-4,b,a,normals[a]+normals[b]);
                                }
                            }
                        }
                        Spiral(origin);
                        if(cell==2)Spiral(origin+X*(unit-.026f));
                    }
                }

                int count=close?13:5;
                float Mound(float u,float v)=>1.024f+.104f*Mathf.Sin(u*Mathf.PI)*Mathf.Sin(v*Mathf.PI)+
                    .012f*Mathf.Sin(23*u+cell)*Mathf.Cos(19*v);
                for(int z=0;z<=count;z++)
                for(int x=0;x<=count;x++)
                {
                    float u=(float)x/count,v=(float)z/count;
                    var n=P((Mound(u-.01f,v)-Mound(u+.01f,v))*41f,1,
                             (Mound(u,v-.01f)-Mound(u,v+.01f))*54f).normalized;
                    var p=P(cx+(u-.5f)*1.211f,Mound(u,v),(v-.5f)*.977f);
                    int a=Vertex(p,n,soil,Stone,u,v,.67f+.33f*Mathf.Sin(u*Mathf.PI)*Mathf.Sin(v*Mathf.PI));
                    if(x>0 && z>0)Pair(a-count-2,a-count-1,a,a-1,Y);
                }
                if(!close)continue;
                for(int chip=0;chip<137;chip++)
                {
                    float u=Rand(.037f,.963f),v=Rand(.055f,.945f);
                    float r=Rand(.008f,.029f);
                    var p=P(cx+(u-.5f)*1.211f,Mound(u,v)-.006f,(v-.5f)*.977f);
                    var c=chip%4==0?0x66584d:chip%4==1?0x978675:chip%4==2?0x786960:0x887564;
                    int peak=Vertex(p+Y*(r*.83f),Y,c,Stone,0,0);
                    for(int j=0;j<5;j++)
                    {
                        var q=Quaternion.AngleAxis(72*j+chip*17,Y)*X;
                        Vertex(p+q*Rand(.62f,1.16f)*r-Y*.009f,(q+Y*.38f).normalized,c,Stone,0,0,.7f);
                    }
                    for(int j=0;j<5;j++)Tri(peak,peak+j+1,peak+(j+1)%5+1);
                }
            }
        }
    }
}

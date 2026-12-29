using UnityEngine;

namespace TacOps.Editor
{
    internal sealed partial class YardEquipment
    {
        // Revolve the tyre shoulder, sidewall, rolled rim, dish and hub around
        // the real axle. The source vehicles face local +Z.
        void Wheel(Vector3 center,float radius,float halfWidth,bool large)
        {
            float s=Mathf.Sign(center.x);
            int count=close?(large?40:32):16;
            Vector3 normal=X*s;
            int wheelColour=large?0x58604e:Ochre;
            void Band(float r0,float d0,float r1,float d1,int col,int type)
            {
                int first=points.Count;
                for(int i=0;i<count;i++)
                {
                    float a=2*Mathf.PI*i/count;
                    var radial=Y*Mathf.Cos(a)+Z*Mathf.Sin(a);
                    var n=(radial*(d1-d0)*halfWidth+normal*(r0-r1)*radius).normalized;
                    Vertex(center+radial*(radius*r0)+normal*(d0*halfWidth),n,col,type,a,r0);
                    Vertex(center+radial*(radius*r1)+normal*(d1*halfWidth),n,col,type,a,r1);
                }
                for(int i=0;i<count;i++)
                {
                    int a=first+i*2,b=first+(i+1)%count*2;
                    Pair(a,b,b+1,a+1,normals[a]);
                }
            }
            Band(.985f,-.8f,.985f,.72f,Tire,Rubber);
            Band(.985f,.72f,.943f,.984f,0x28282a,Rubber);
            Band(.943f,.984f,.84f,1.065f,0x313136,Rubber);
            Band(.84f,1.065f,.625f,1.092f,0x323235,Rubber);
            Band(.625f,1.092f,.555f,1.061f,0x232325,Rubber);
            Band(.555f,1.061f,.524f,1.14f,wheelColour,Enamel);
            Band(.524f,1.14f,.471f,1.14f,0x90918b,Steel);
            Band(.471f,1.14f,.418f,1.062f,0x363435,Steel);
            Band(.418f,1.062f,.248f,1.079f,wheelColour,Enamel);
            Band(.248f,1.079f,.202f,1.195f,0x484944,Steel);
            var hub=center+normal*halfWidth*1.17f;
            Shaft(hub-normal*.018f,hub+normal*.025f,radius*.21f,Rim,Steel,close?16:10);
            if(!close)return;
            Shaft(hub+normal*.025f,hub+normal*.032f,radius*.155f,0x6d6b62,Steel,14);
            int bolts=large?10:6;
            for(int i=0;i<bolts;i++)
            {
                float a=2*Mathf.PI*i/bolts;
                var p=center+normal*halfWidth*1.064f+radius*.327f*(Y*Mathf.Sin(a)+Z*Mathf.Cos(a));
                Shaft(p,p+normal*.024f,radius*.058f,Black,Steel,8);
                Shaft(p+normal*.023f,p+normal*.036f,radius*.038f,Bolt,Steel,6);
            }
            // Broad, alternating tread blocks and two embossed sidewall ribs.
            int cleats=large?28:24;
            for(int i=0;i<cleats;i++)
            {
                float t=i*360f/cleats;
                var q=Quaternion.AngleAxis(t,X);
                var p=center+q*Y*(radius*.984f)+normal*halfWidth*.13f;
                Box(p,P(halfWidth*1.65f,.033f*radius,radius*.148f),i%3==1?0x303033:Tire,Rubber,
                    q*Quaternion.AngleAxis(i%2==0?13:-13,Y));
            }
            Band(.915f,1.035f,.896f,1.048f,0x454342,Rubber);
            Band(.710f,1.086f,.692f,1.095f,0x4b4641,Rubber);
        }

        void Loader()
        {
            for(int i=-1;i<=1;i+=2)
            {
                var outward=X*i;
                Wheel(P(.54f*i,.34f,.043f),.337f,.122f,false);
                Wheel(P(.49f*i,.25f,-1.077f),.247f,.092f,false);
                // Stamped side service panel and the replaceable lower step.
                Box(P(.638f*i,.529f,-.601f),P(.036f,.352f,.656f),0x3d3a34);
                Box(P(.66f*i,.534f,-.596f),P(.018f,.303f,.615f),0xd7941e);
                Box(P(.671f*i,.537f,-.676f),P(.012f,.202f,.319f),0x373536,Grille);
                Box(P(.642f*i,.316f,-.508f),P(.124f,.047f,.554f),Rim,Steel);
                Box(P(.644f*i,.693f,-.447f),P(.034f,.035f,.273f),Caution);
                if(!close)continue;
                for(int l=0;l<5;l++)
                    Box(P(.684f*i,.466f+.036f*l,-.676f),P(.022f,.012f,.283f),Grey,Steel);
                for(int j=-1;j<=1;j+=2)
                {
                    var p=P(.666f*i,.532f+.106f*j,-.352f);
                    Shaft(p,p+.016f*outward,.016f,Bolt,Steel,6);
                    var foot=P(.53f*i,1.16f+.197f*j,-1.103f);
                    Shaft(foot,foot+outward*.091f,.023f,Black,Rubber);
                }
                Shaft(P(.621f*i,.944f,-1.103f),P(.621f*i,1.379f,-1.103f),.018f,Caution);
                for(int n=0;n<12;n++)
                    Box(P(.663f*i,.344f,-.726f+.04f*n),P(.077f,.009f,.021f),0x202323,Rubber);
                // Hardened slide rails and hydraulic lift cylinders.
                Shaft(P(.269f*i,.295f,.333f),P(.269f*i,1.37f,.333f),.045f,Rim,Steel,12);
                Shaft(P(.269f*i,1.37f,.333f),P(.269f*i,2.028f,.333f),.025f,0xb5b9ba,Steel,12);
                for(int j=0;j<7;j++)
                    Box(P(.399f*i,.562f+.188f*j,.318f),P(.021f,.085f,.18f),0x343435,Steel);
                var cap=P(.473f*i,2.023f,.064f);
                Box(cap,P(.152f,.106f,.074f),0x202224);
                Shaft(cap+Z*.036f,cap+Z*.054f,.044f,0xf7e1a5,Lens,16);
                Box(P(.489f*i,1.89f,-1.182f),P(.094f,.156f,.066f),Black);
                Box(P(.489f*i,1.91f,-1.219f),P(.072f,.079f,.016f),0xaa2716,Lens);
                Box(P(.489f*i,1.846f,-1.219f),P(.072f,.037f,.016f),0xff992a,Lens);
            }
            Box(P(0,.748f,-1.582f),P(.821f,.236f,.025f),Black,Grille);
            if(!close)return;
            for(int i=0;i<5;i++)Box(P(0,.654f+.046f*i,-1.606f),P(.77f,.016f,.034f),Rim,Steel);
            for(int n=0;n<3;n++)
            {
                var basePos=P(.275f+.043f*n,1.016f,-.464f);
                var tip=basePos+P(0,.24f-.027f*n,.077f);
                Shaft(basePos,tip,.008f,Grey);
                Shaft(tip-.026f*Y,tip+.026f*Y,.021f,n==0?0xbb3419:Black,Rubber);
            }
            Shaft(P(0,2.147f,-.978f),P(0,2.19f,-.978f),.087f,Black,Steel,16);
            Shaft(P(0,2.19f,-.978f),P(0,2.276f,-.978f),.063f,0xff8722,Lens,16);
            Shaft(P(0,2.274f,-.978f),P(0,2.286f,-.978f),.059f,0xffbb35,Lens,16);
        }

        void Truck()
        {
            var slant=P(0,.970f,-.241f);
            var front=P(0,.241f,.970f);
            for(int i=-1;i<=1;i+=2)
            {
                var side=X*i;
                Wheel(P(1.03f*i,.56f,2.007f),.554f,.184f,true);
                Wheel(P(1.03f*i,.56f,-1.773f),.554f,.184f,true);
                var wind=P(.492f*i,2.256f,2.119f);
                Panel(wind,X*.943f,slant*.611f,front,0x324156,Screen);
                Panel(P(1.083f*i,2.26f,1.527f),Z*.838f,Y*.577f,side,0x263746,Screen);
                Box(P(1.238f*i,2.118f,1.943f),P(.103f,.319f,.207f),0x333935);
                Box(P(1.119f*i,2.153f,1.943f),P(.196f,.044f,.046f),0x3a3b3c,Steel);
                Box(P(1.131f*i,2.023f,1.943f),P(.208f,.031f,.045f),Rim,Steel);
                // Deep, louvred grille and lamp surrounds.
                var lamp=P(.932f*i,1.437f,3.193f);
                Box(lamp,P(.26f,.208f,.071f),Black);
                Shaft(lamp+Z*.025f,lamp+Z*.055f,.094f,Grey,Steel,16);
                Shaft(lamp+Z*.055f,lamp+Z*.059f,.079f,0xffedcb,Lens,20);
                if(!close)continue;
                var pivot=P(.283f*i,1.954f,2.206f);
                Shaft(pivot,pivot+P(0,0,.041f),.026f,Rim,Steel);
                var hub=wind+P(.036f*i,-.085f,.052f);
                Shaft(pivot+.041f*Z,hub,.011f,Black);
                var blade=(X*i+.22f*slant).normalized*.311f;
                Shaft(hub-blade,hub+blade,.014f,0x1b1c1b,Rubber);
                for(int k=0;k<3;k++)
                    Box(lamp+P(0,(k-1)*.067f,.074f),P(.223f,.012f,.013f),0x343938,Steel);
                for(int k=0;k<8;k++)
                {
                    var p=P((.071f+k*.069f)*i,1.298f,3.182f);
                    Box(p,P(.013f,.44f,.032f),0x424742,Steel);
                }
                for(int j=-1;j<=1;j+=2)
                {
                    Shaft(P(i*.626f,1.291f+.24f*j,3.206f),P(i*.626f,1.291f+.24f*j,3.242f),.029f,Bolt,Steel,6);
                    var p=P(1.177f*i,1.845f+.061f*j,-1.26f);
                    Box(p,P(.067f,.035f,3.91f),Olive);
                }
                for(int k=0;k<7;k++)
                {
                    var p=P(1.222f*i,1.62f,-3.095f+k*.582f);
                    Box(p,P(.046f,.69f,.055f),0x454d3e);
                    Shaft(p+Y*.258f,p+Y*.258f+side*.035f,.018f,Grey,Steel,6);
                    Shaft(p-Y*.244f,p-Y*.244f+side*.035f,.018f,Grey,Steel,6);
                }
                for(int k=0;k<4;k++)
                    Box(P(i*.712f,1.846f,2.62f+k*.09f),P(.223f,.021f,.049f),Black,Grille);
                Box(P(i*.536f,.811f,3.393f),P(.118f,.142f,.115f),Rim,Steel);
                Shaft(P(i*.536f,.802f,3.4f),P(i*.536f,.802f,3.478f),.043f,Bolt,Steel,8);
            }
            Box(P(0,2.26f,2.122f),P(.049f,.68f,.046f),0x393d37,Steel,Quaternion.Euler(-13.9f,0,0));
        }
    }
}

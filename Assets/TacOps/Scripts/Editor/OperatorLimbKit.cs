using UnityEngine;

namespace TacOps.Editor
{
    internal sealed partial class OperatorKit
    {
        // Authored in the unscaled rest pose. All coordinates in this file are millimetres.
        void LimbKit()
        {
            LKBelt();
            foreach (int sign in new[] {-1, 1})
            {
                string suffix = sign < 0 ? "_L" : "_R";
                Bind("Foot" + suffix);
                int boot=points.Count;
                LKBoot(sign);
                LKFlex(boot,"Shin"+suffix,Vector3.up,127,207,.76f);
                Bind("Shin" + suffix);
                LKKnee(sign);
                Bind("Thigh" + suffix);
                int leg=points.Count;
                LKThigh(sign);
                if(sign>0) LKFlex(leg,"Hips",Vector3.up,870,927,.84f);
                Bind("UpperArm" + suffix);
                LKShoulder(sign);
                Bind("Forearm" + suffix);
                int sleeve=points.Count;
                LKArm(sign);
                LKFlex(sleeve,"Hand"+suffix,Vector3.right*sign,713,756,.77f);
            }
        }

        // Bridge the flexible ends of cuffs and gaiters to the adjoining bone.
        // Preserve the rigid portion at the bottom of the boot and around the watch.
        void LKFlex(int start,string joint,Vector3 axis,float from,float to,float strength)
        {
            int bone=joints[joint];
            for(int i=start;i<points.Count;i++)
            {
                float d=Vector3.Dot(points[i],axis)*1000;
                if(d<=from)continue;
                float f=Mathf.Min(1,(d-from)/(to-from));
                float share=f*f*(3-2*f)*strength;
                var weight=weights[i];
                weight.boneIndex1=bone;
                weight.weight1=share;
                weight.weight0=1-share;
                if(weight.weight1>weight.weight0)
                {
                    weight.boneIndex1=weight.boneIndex0;
                    weight.boneIndex0=bone;
                    weight.weight0=share;
                    weight.weight1=1-share;
                }
                weights[i]=weight;
            }
        }

        static Vector3 LK(float x, float y, float z) => new Vector3(x, y, z) * .001f;

        // Sign-preserving superellipse sections, swept through a changing cross-section.
        // u x v faces down the length of the piece. Section centres follow the anatomy.
        void LKLoft(Vector3 origin, Vector3 u, Vector3 v, int colour, int surface, float power,
            int count, params (float d, float x, float y, float w, float h)[] cuts)
        {
            Vector3 axis = Vector3.Cross(u, v);
            var section = new Vector3[cuts.Length,count];
            var centres = new Vector3[cuts.Length];
            for (int j = 0; j < cuts.Length; j++)
            {
                var s = cuts[j];
                var centre = origin + .001f * (axis * s.d + u * s.x + v * s.y);
                centres[j] = centre;
                for (int i = 0; i < count; i++)
                {
                    float t = (i + .5f) * Mathf.PI * 2 / count;
                    float ca = Mathf.Cos(t), sa = Mathf.Sin(t);
                    float x = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), power) * s.w;
                    float y = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), power) * s.h;
                    section[j,i] = centre + .001f * (u*x + v*y);
                }
            }
            // Side normals are continuous along each last and short armour section.
            // Keep cap normals hard at the boundary so the tread and welt stay sharp.
            int first = points.Count;
            int last = cuts.Length-1;
            for (int j=0;j<=last;j++)
            for (int i=0;i<count;i++)
            {
                int k=(i+1)%count;
                var around=(section[j,k]-section[j,(i+count-1)%count]).normalized;
                var length=(section[Mathf.Min(last,j+1),i]-section[Mathf.Max(0,j-1),i]).normalized;
                Point(section[j,i],Vector3.Cross(around,length).normalized,colour,surface);
                if (j>0)
                {
                    int a=first+(j-1)*count;
                    Panel(a+i,a+k,a+k+count,a+i+count);
                }
            }
            // All vertices of a cap are coplanar. Use the sweep axis explicitly:
            // tiny toe welt triangles fall below Vector3.normalized's threshold.
            for(int cap=0;cap<2;cap++)
            {
                int j=cap*last;
                var normal=j==0?-axis:axis;
                int hub=Point(centres[j],normal,colour,surface);
                for(int i=0;i<count;i++)
                    Point(section[j,i],normal,colour,surface);
                for(int i=0;i<count;i++)
                {
                    int a=hub+1+i, b=hub+1+(i+1)%count;
                    if(j==0) Face(hub,b,a);
                    else Face(hub,a,b);
                }
            }
        }

        // An impact cup with a return lip and a crowned, bevelled face. Local +Z is outward.
        void LKCup(Vector3 centre, Vector3 u, Vector3 v, float w, float h, float crown,
            int colour, int surface)
        {
            Vector3 n = Vector3.Cross(u, v);
            int count=close?20:12;
            float[] radius = close?new[]{.74f,.965f,1,.94f,.75f,.43f}:new[]{.76f,1,.8f,.45f};
            float[] depth = close?new[]{-36f,-18f,-7f,-2f,0,1}:new[]{-35f,-10f,0,1};
            int last=radius.Length-1;
            var ring=new Vector3[last+1,count];
            for(int i=0;i<count;i++)
            {
                float a=(i+.5f)*Mathf.PI*2/count;
                float x=Mathf.Cos(a),y=Mathf.Sin(a);
                y=Mathf.Sign(y)*Mathf.Pow(Mathf.Abs(y),.8f);
                x=Mathf.Sign(x)*Mathf.Pow(Mathf.Abs(x),.8f)*(.964f+.083f*y);
                for(int j=0;j<=last;j++)
                {
                    float f=radius[j];
                    float z=depth[j]-crown*f*f*(.74f*x*x+.26f*y*y);
                    ring[j,i]=centre+.001f*(u*(w*x*f)+v*(h*y*f)+n*z);
                }
            }
            int first=points.Count;
            for(int j=0;j<=last;j++)
            for(int i=0;i<count;i++)
            {
                int k=(i+1)%count;
                var around=ring[j,k]-ring[j,(i+count-1)%count];
                var length=ring[Mathf.Min(last,j+1),i]-ring[Mathf.Max(0,j-1),i];
                Point(ring[j,i],Vector3.Cross(around.normalized,length.normalized).normalized,colour,surface);
                int a=first+(j-1)*count;
                if(j>0) Panel(a+i,a+k,a+k+count,a+i+count);
            }
            for(int i=0;i<count;i++)
            {
                int k=(i+1)%count;
                Tri(ring[0,k],ring[0,i],centre-.042f*n,colour,surface);
                Tri(ring[last,i],ring[last,k],centre+.002f*n,colour,surface);
            }
        }

        void LKBoot(int sign)
        {
            int skin = fast ? 0x393D40 : chief ? 0x393735 : heavy ? 0x4F4E41 : 0x796648;
            int welt = fast || chief ? 0x50514D : heavy ? 0x6B6652 : 0x968363;
            int x = sign * 89;
            var foot = LK(x,0,0);
            var U = Vector3.right;
            var Y = Vector3.up;
            var Z = Vector3.forward;
            int n = close ? 18 : 10;
            // The arch lifts between the block heel and the forefoot. A rounded last
            // with a wider inner toe box makes independent left and right silhouettes.
            LKLoft(foot,U,Y,rubber,Soft,.40f,n,
                (-120,0,26,26,11),(-114,0,23,46,15),(-100,0,21,59,17),(-39,0,21,60,16),(10,sign*3,28,54,10),
                (59,sign*3,19,61,15),(119,0,19,68,15),(164,-sign*5,23,58,16),(186,-sign*8,30,45,12),(197,-sign*11,35,27,10),(201,-sign*11,38,9,6));
            LKLoft(foot,U,Y,skin,Fabric,.66f,n,
                (-111,0,63,43,29),(-91,0,79,56,48),(-40,0,91,57,60),(6,1,87,52,55),
                (52,sign*3,67,58,37),(114,0,57,64,27),(161,-sign*4,52,56,22),(185,-sign*10,48,32,15));
            LKLoft(foot,Z,U,skin,Fabric,.76f,n, (73,-47,0,62,54),(122,-47,0,74,60),
                (155,-52,0,80,61),(180,-58,0,86,64),(207,-65,0,78,65));
            LKLoft(foot,Z,U,dark,Soft,.85f,n, (166,-58,0,84,66),(180,-61,0,88,69),
                (200,-67,0,84,68),(211,-71,0,73,64));
            LKLoft(foot,U,Y,dark,Soft,.76f,n, (122,0,46,66,29),(164,-sign*4,46,58,26),
                (185,-sign*9,45,43,21),(196,-sign*11,42,29,15),(201,-sign*11,41,10,9));
            LKLoft(foot,Z,U,web,Fabric,.61f,n,(78,66,0,45,37),(96,41,0,48,35),
                (120,33,0,34,33),(166,15,0,27,34),(196,10,0,26,34));
            if (!close)
            {
                // Preserve the same ground plane when switching to the coarse tread.
                B(LK(x,6,-72),LK(99,12,56),rubber,0,Soft);
                B(LK(x,6,94),LK(106,12,92),rubber,0,Soft);
                return;
            }

            // Moulded rand, raised counter, web pull and alternating tread blocks.
            LKLoft(foot,U,Y,welt,Soft,.48f,14,(-118,0,38,43,5),(-100,0,37,59,5),
                (-38,0,36,61,5),(12,3*sign,37,57,4),(70,2*sign,34,63,4),
                (120,0,34,69,4),(166,-sign*5,38,60,4),(188,-sign*10,42,42,3),(197,-sign*11,43,30,3),(202,-sign*11,43,9,2));
            LKLoft(foot,U,Y,dark,Soft,.65f,12,(-123,0,62,38,21),(-112,0,70,56,33),(-84,0,59,61,24));
            B(LK(x,155,-134), LK(24,92,9),web,0,Fabric,V(-12,0,0));
            B(LK(x,198,-143), LK(25,17,10),edge,0,Fabric,V(-12,0,0));
            for (int i=0; i<8; i++)
            {
                int z = i < 3 ? -94+23*i : 53+23*(i-3);
                foreach (int s in new[]{-1,1})
                    B(LK(x+s*30,6,z),LK(i<3?49:56,12,17),rubber,0,Soft,V(0,s*13,0));
            }
            for (int s=-1; s<=1; s+=2)
            {
                Cable(.004f,welt,Fabric,5,LK(x+s*50,50,-103),LK(x+s*62,90,-70),
                    LK(x+s*61,127,-43),LK(x+s*50,152,0),LK(x+s*33,177,24));
                Cable(.003f,dark,Soft,5,LK(x+s*61,50,-53),LK(x+s*57,94,-8),
                    LK(x+s*54,86,24),LK(x+s*55,62,70),LK(x+s*63,51,107));
            }
            // Each lace is a pair of diagonals passing between rows of metal hooks.
            Vector3 Eye(int s, int i)
            {
                float t = i/6f;
                // Follow the convex tongue; lay the cords outside the top surface.
                float z = i switch { 0=>106, 1=>84, 2=>67, 3=>58, 4=>49, 5=>43, _=>39 };
                return LK(x+s*(31-6*t),83+110*t,z);
            }
            for (int i=0; i<=6; i++)
            for (int s=-1; s<=1; s+=2)
            {
                var a = Eye(s,i);
                Tube(a-LK(0,6,22),a,.0063f,steel,Metal,7);
                if(i==6) continue;
                Cable(.006f,skin,Fabric,6,a+LK(s*5,0,-7),Eye(s,i+1)+LK(s*5,0,-7));
                var b=Eye(-s,i+1);
                Cable(.0036f,fast || chief ? edge : rubber,Fabric,6,a,(a+b)*.5f+LK(0,2,6+2*s),b);
            }
        }
        void LKKnee(int sign)
        {
            int x=sign*90;
            int z=fast?81:heavy||chief?96:91;
            var U=Vector3.right;
            var Y=Vector3.up;
            float size=fast ? .91f:heavy?1.08f:1;
            // Flexible gaiter follows the shin even with the foot flexed.
            LKLoft(LK(x,0,0),Vector3.forward,U,dark,Fabric,.91f,close?16:10,
                (128,-55,0,55,50),(180,-63,0,75,67),(211,-66,0,82,72),(237,-67,0,76,72));
            LKLoft(LK(x,0,0),Vector3.forward,U,web,Fabric,.86f,close?16:10,
                (196,-67,0,81,70),(209,-68,0,84,73),(221,-68,0,79,72));
            Band(LK(x,468,-39),LK(176,32,200),dark,Fabric,close?16:10,1.045f);
            if (close) Band(LK(x,470,-39),LK(180,20,204),web,Fabric,16,1.042f);
            int pad=points.Count;
            LKCup(LK(x,526,z),U,Y,Mathf.Min(86*size,84),87*size,48,web,Fabric);
            if (close) LKCup(LK(x,525,z+8),U,Y,Mathf.Min(81*size,80),79*size,40,dark,Soft);
            LKCup(LK(x,525,z+16),U,Y,71*size,68*size,37,heavy?cloth:dark,Hard);
            string thigh=sign<0?"Thigh_L":"Thigh_R";
            LKFlex(pad,thigh,Y,468,610,.69f);
            if (heavy || chief)
            {
                // Shin guard overlaps the lower tongue of the knee shell.
                Band(LK(x,297,-61),LK(175,28,182),web,Fabric,close?16:10);
                LKLoft(LK(x,0,0),Vector3.forward,U,dark,Fabric,.82f,close?16:10,
                    (255,-15,0,34,43),(304,-11,0,46,70),(400,-9,0,50,70),(457,0,0,40,59));
                LKCup(LK(x,363,43),U,Y,78,113,42,dark,Hard);
                LKCup(LK(x,361,55),U,Y,66,94,40,cloth,Hard);
                if(close)
                {
                    for(int i=-1; i<=1; i+=2)
                        B(LK(x+i*29,365,48),LK(5,132,6),edge,0,Soft,V(0,i*20,-i*5));
                    B(LK(x,291,50),LK(33,6,3),trim,0,Paint);
                }
            }
            if (!close) return;
            int clips=points.Count;
            for (int i=-1; i<=1; i+=2)
            {
                B(LK(x+i*68,533,z-17),LK(20,46,14),web,0,Fabric,V(0,i*31,0));
                Tube(LK(x+i*58,536,z-11),LK(x+i*63,536,z+1),.005f,steel,Metal,7);
                Cable(.0035f,edge,Soft,5,LK(x-45,525+i*27,z+3),LK(x-28,525+i*38,z+11),
                    LK(x+28,525+i*38,z+11),LK(x+45,525+i*27,z+3));
            }
            LKFlex(clips,thigh,Y,468,610,.69f);
            B(LK(x+sign*88,469,-47),LK(7,35,45),rubber,0,Hard);
            B(LK(x+sign*92,470,-47),LK(4,24,27),steel,0,Metal);
        }

        void LKThigh(int sign)
        {
            int x=sign*99;
            int y=fast?730:702;
            int side=fast?192:heavy||chief?200:194;
            var X=Vector3.right;
            var Y=Vector3.up;
            var Z=Vector3.forward;
            Band(LK(x,608,-14),LK(186,29,232),dark,Fabric,close?16:9,1.01f);
            if (close) Band(LK(x,611,-14),LK(190,15,236),web,Fabric,16,1.02f);
            if(sign>0 || !fast)
                Band(LK(x,y,-14),LK(205,37,281),dark,Fabric,close?18:10,1.02f);
            if (heavy || chief)
            {
                LKLoft(LK(x,0,0),Z,X,dark,Fabric,.8f,close?16:10,
                    (638,73,0,36,50),(672,74,0,44,73),(768,78,0,49,77),(830,80,0,42,60));
                LKCup(LK(x,742,124),X,Y,87,107,56,web,Fabric);
                LKCup(LK(x,742,137),X,Y,80,99,51,cloth,Hard);
                if (close)
                    for(int i=0; i<3; i++)
                        B(LK(x,695+24*i,135+i*2),LK(63,6,4),dark,0,Hard,V(0,0,-8*sign));
            }

            // Drop-leg harness and sidearm on the right. The retention shroud
            // terminates below the grip; the rounded polymer muzzle is closed.
            if (sign>0)
            {
                B(LK(side-6,814,-23),LK(23,218,68),dark,close ? .009f:0,Fabric,V(5,0,-5));
                B(LK(side,728,-33),LK(33,184,148),web,close ? .016f:0,Fabric,V(4,0,0));
                B(LK(side+24,731,-12),LK(47,176,83),rubber,close ? .013f:0,Hard,V(8,0,-3));
                B(LK(side+25,817,-15),LK(31,86,33),steel,close ? .006f:0,Metal,V(8,0,-3));
                B(LK(side+23,837,-69),LK(40,48,116),rubber,close ? .010f:0,Soft,V(15,0,0));
                if (!close) return;
                B(LK(side+22,852,-124),LK(42,53,9),dark,.003f,Hard,V(15,0,0));
                B(LK(side+28,722,-19),LK(51,117,63),dark,.011f,Hard,V(8,0,-3));
                B(LK(side+53,781,-12),LK(7,29,35),steel,0,Metal,V(8,0,0));
                B(LK(side+58,782,-6),LK(5,15,19),web,0,Hard,V(8,0,0));
                for(int i=0;i<5;i++)
                    B(LK(side+43,835+i*4,-60-i*12),LK(4,36,5),dark,0,Soft,V(23,0,0));
                for(int i=0;i<2;i++)
                    Tube(LK(side+42,693+i*46,-24+i*7),LK(side+56,693+i*46,-24+i*7),.005f,steel,Metal,7);
                return;
            }
            int px=-side+2;
            int h=fast?116:164;
            // The bag swells between its webbing straps but tapers under the flap.
            var bag=LK(px,y,-33);
            LKLoft(bag,Z,X,cloth,Fabric,.53f,close?16:10,
                (-h*.49f,5,-5,52,21),(-h*.4f,4,-9,68,31),(-h*.22f,3,-10,73,38),
                (h*.12f,-1,-9,76,38),(h*.38f,-4,-6,72,33),(h*.49f,-6,-4,58,24));
            LKLoft(bag,Z,X,web,Fabric,.55f,close?16:10,
                (h*.09f,-3,-18,66,32),(h*.14f,-3,-19,68,34),(h*.34f,-5,-15,69,33),
                (h*.48f,-6,-11,64,32),(h*.52f,-5,-8,53,24));
            if (!close) return;
            for(int i=-1;i<=1;i+=2)
            {
                Cable(.008f,dark,Fabric,6,LK(px-23,y-h*.47f,-27+i*37),
                    LK(px-41,y-h*.35f,-30+i*37),LK(px-48,y,-33+i*37),
                    LK(px-53,y+h*.15f,-35+i*37),LK(px-44,y+h*.4f,-37+i*37),LK(px-24,y+h*.48f,-37+i*37));
                B(LK(px-53,y-11,-32+i*37),LK(14,34,26),rubber,.004f,Hard,V(-6,0,0));
                B(LK(px-60,y-9,-32+i*37),LK(4,15,15),steel,0,Metal,V(-6,0,0));
            }
            B(LK(px-54,y+34,-34),LK(5,12,30),trim,0,Fabric,V(-6,0,0));
        }

        void LKBelt()
        {
            Bind("Hips");
            int n=close ? 32:18;
            int w=fast?224:heavy||chief?221:215;
            int depth=heavy||chief||fast?170:165;
            var core=LK(0,971,-20);
            LKLoft(core,Vector3.forward,Vector3.right,dark,Fabric,.92f,n,
                (-39,0,0,depth-15,w-14),(-33,-1,0,depth-2,w-3),(-23,0,0,depth,w),
                (22,0,0,depth+3,w+6),(33,1,0,depth+1,w+5),(39,2,0,depth-9,w-7));
            Band(LK(0,973,-20),LK(w*2+8,52,depth*2+8),web,Fabric,n,1.025f);
            if(close) Band(LK(0,973,-20),LK(w*2+11,35,depth*2+12),cloth,Fabric,n,1.025f);
            B(LK(0,972,depth-6),LK(99,60,18),rubber,close ? .008f:0,Hard);
            B(LK(0,972,depth+4),LK(68,43,14),steel,close ? .005f:0,Metal);
            B(LK(0,972,depth+11),LK(49,23,4),dark,0,Hard);
            if(close)
            {
                for(int i=-1;i<=1;i+=2)
                {
                    B(LK(i*29,973,depth+11),LK(10,25,6),rubber,0,Hard);
                    B(LK(i*30,973,depth+15),LK(6,16,3),trim,0,Paint);
                    foreach(int angle in new[]{17,43,73,99,132,158})
                    {
                        float a = angle*i*Mathf.Deg2Rad;
                        B(LK((w+9)*Mathf.Sin(a),971,-20+(depth+9)*Mathf.Cos(a)),
                            LK(22,70,14),dark,0,Fabric,V(0,angle*i,0));
                    }
                }
            }
            // Rear utility pouch, small side pouches and magazine retainers.
            void Pocket(int angle,int width,int height,int thick,int col)
            {
                float a=angle*Mathf.Deg2Rad;
                Vector3 rot=V(0,angle,0);
                Vector3 basis=LK((w+thick*.27f)*Mathf.Sin(a),995-height*.34f,-20+(depth+thick*.27f)*Mathf.Cos(a));
                Vector3 Point(float x,float y,float z)=>basis+Quaternion.Euler(rot)*LK(x,y,z);
                var q=Quaternion.Euler(rot);
                var u=q*Vector3.forward;
                var v=q*Vector3.right;
                float d=thick*.5f, r=width*.5f, h=height*.5f;
                LKLoft(basis,u,v,col,Fabric,.56f,close?14:8,
                    (-h,-3,0,d*.66f,r*.78f),(-h*.86f,-1,0,d*.95f,r*.94f),
                    (-h*.4f,0,0,d,r),(h*.5f,-2,0,d,r*.98f),(h*.91f,-3,0,d*.8f,r*.88f));
                LKLoft(basis,u,v,web,Fabric,.57f,close?14:8,
                    (h*.11f,d*.27f,0,d*.99f,r*.93f),(h*.23f,d*.26f,0,d*1.08f,r*1.025f),
                    (h*.74f,d*.14f,0,d*1.04f,r),(h*.99f,0,0,d*.86f,r*.87f));
                if(!close) return;
                B(Point(0,height*.09f,thick*.5f+8),LK(width*.68f,6,6),edge,0,Fabric,rot);
                B(Point(0,-5,thick*.5f+3),LK(20,height*.57f,12),dark,0,Fabric,rot);
                B(Point(0,-14,thick*.5f+10),LK(27,25,6),rubber,0,Hard,rot);
                B(Point(0,-14,thick*.5f+14),LK(15,11,3),steel,0,Hard,rot);
            }
            Pocket(177,fast?125:164,fast?91:115,74,cloth);
            Pocket(125,85,120,65,dark);
            Pocket(-128,95,104,58,cloth);
            if(!fast)Pocket(-86,73,94,58,web);
            Pocket(-49,49,93,52,dark);
            Pocket(-32,49,93,52,dark);
            if(heavy || chief) Pocket(54,72,99,54,cloth);
            if(!close)return;
            for (int a=0;a<2;a++)
            {
                var rot=V(0,-49+17*a,0);
                var p=LK(-(w+19)*Mathf.Sin((49-17*a)*Mathf.Deg2Rad),1011,-20+(depth+18)*Mathf.Cos((49-17*a)*Mathf.Deg2Rad));
                B(p,LK(38,26,41),rubber,.004f,Hard,rot);
                B(p+LK(0,12,0),LK(40,6,42),steel,0,Metal,rot);
            }
            Cable(.005f,web,Fabric,6,LK(71,992,153),LK(80,920,164),LK(103,893,149),
                LK(125,905,143),LK(133,935,134),LK(124,979,134));
            Tube(LK(127,944,135),LK(121,972,134),.008f,steel,Metal,8);
        }
        void LKShoulder(int sign)
        {
            Vector3 arm=LK(0,1435,-69);
            var U=Vector3.up;
            var Z=Vector3.forward*sign;
            // The outermost sleeve ends before the rival wrap, centred 368 mm from midline.
            LKLoft(arm,U,Z,dark,Fabric,.9f,close?16:10,
                (210,-4,-sign*3,83,102),(240,-1,0,91,105),(294,0,0,92,99),(310,0,0,86,94));
            if (heavy || chief)
            {
                LKLoft(arm,U,Z,cloth,Hard,.92f,close?20:12,
                    (175,31,-sign*10,47,66),(189,26,-sign*4,70,92),(214,23,0,87,114),
                    (241,21,0,97,122),(265,20,0,97,123),(287,15,0,91,116),(302,10,0,82,100));
                LKLoft(arm,U,Z,web,Hard,.94f,close?20:12,
                    (274,18,0,93,120),(284,17,0,97,122),(293,16,0,92,118),(303,10,0,86,106),(310,6,0,77,91));
                if (close)
                {
                    LKLoft(arm,U,Z,dark,Soft,.94f,20,(280,18,0,98,124),(287,17,0,98,125),(291,16,0,95,122));
                    LKLoft(arm,U,Z,edge,Hard,.94f,20,(291,16,0,96,122),(295,15,0,93,119));
                }
            }
            else
            {
                LKLoft(arm,U,Z,web,Fabric,.9f,close?16:10,
                    (216,1,0,89,97),(243,3,0,95,108),(293,2,0,95,103),(309,0,0,88,96));
            }

            int h = heavy || chief ? 115 : 104;
            // A layered, fabric-backed identification patch. The graphic is oriented
            // upwards when the arm hangs down, with the chevron rising towards the neck.
            var top = LK(255*sign,1432+h,-68);
            LKLoft(top,Vector3.forward,Vector3.right,rubber,Soft,.75f,close?16:10,
                (-26,0,0,48,43),(-9,0,0,53,49),(3,0,0,51,47),(8,0,0,45,42));
            LKLoft(top,Vector3.forward,Vector3.right,dark,Fabric,.78f,close?16:10,
                (4,0,0,45,43),(10,0,0,42,39),(12,0,0,39,36));
            int ink = chief ? boneWhite : fast ? trim : edge;
            for(int i=0;i<(chief?3:heavy?2:1);i++)
            {
                float offset=chief ? 19-i*18 : heavy?9-i*18:0;
                for(int hand=-1;hand<=1;hand+=2)
                    B(top+LK(offset*sign,13,15*hand),LK(10,3,35),i==0?ink:web,0,Paint,V(0,sign*hand*26,0));
            }
            if(!close)return;
            for(int hand=-1;hand<=1;hand+=2)
                Tube(top+LK(29*hand,5,-24),top+LK(29*hand,13,-24),.0038f,steel,Metal,7);
            int front=heavy||chief?51:36;
            B(LK(248*sign,1454,front), LK(55,19,9),dark,.003f,Hard);
            B(LK(245*sign,1454,front+5), LK(26,7,3),trim,0,Paint);
            B(LK(226*sign,1454,front+5), LK(5,7,3),edge,0,Paint);
        }

        // A two-part bracer leaves a flexible gap at the wrist. The closure
        // moves around to the outside so it doesn't snag the support hand.
        void LKBracer(int sign,Vector3 arm,Vector3 u,Vector3 v)
        {
            bool rigidShell = heavy || chief;
            int n=close?16:10;
            if (rigidShell)
            {
                LKLoft(arm,u,v,dark,Soft,.73f,n,
                    (532,-5,-9*sign,98,95),(552,-4,-8*sign,96,94));
                LKLoft(arm,u,v,web,Fabric,.74f,n,
                    (619,-2,-5*sign,83,84),(641,-1,-4*sign,78,79));
            }
            else
            {
                int r=fast?65:83;
                LKLoft(arm,u,v,dark,Fabric,.9f,n,
                    (534,-5,-9*sign,r+4,r+2),(555,-3,-8*sign,r+2,r+1));
                LKLoft(arm,u,v,web,Fabric,.92f,n,
                    (609,-2,-6*sign,r-7,r-6),(632,-1,-4*sign,r-10,r-9));
            }
            int near = rigidShell ? 92 : fast ? 66 : 81;
            int far = rigidShell ? 74 : fast ? 55 : 67;
            // Raised bands of binding over the lapped closure, following taper.
            for (int side=-1;side<=1;side+=2)
            {
                Vector3 P(float t,float y,float inset)
                {
                    float radius=near+(far-near)*t;
                    return LK(sign*(539+102*t),1436+y,-81+4*t+side*(radius+inset));
                }
                Vector3 rot=V(0,sign*side*(rigidShell?12:fast?8:10),0);
                var q=Quaternion.Euler(rot);
                var along=q*Vector3.right;
                var vertical=Vector3.up*side;
                LKLoft(P(.5f,0,0),along,vertical,dark,Soft,.72f,n,
                    (-29,0,0,48,29),(-11,0,0,56,38),(0,0,0,54,33),(5,0,0,49,27));
                LKLoft(P(.5f,0,0),along,vertical,rigidShell?web:cloth,rigidShell?Hard:Fabric,.75f,n,
                    (-3,0,0,49,28),(6,0,0,48,27),(9,0,0,42,22));
                if (!close) continue;
                B(P(.73f,0,9),LK(23,63,7),dark,0,Fabric,rot);
                B(P(.73f,0,13),LK(25,32,6),rubber,0,Hard,rot);
                B(P(.73f,0,17),LK(15,15,3),steel,0,Metal,rot);
                for (int i=-1;i<=1;i+=2)
                    B(P(.33f,i*11,9),LK(40,7,3),dark,0,Soft,rot);
                B(P(.14f,0,10),LK(5,29,3),trim,0,Paint,rot);
            }
            if (!close) return;
            LKLoft(arm,u,v,web,Fabric,.92f,n,(539,-5,-9*sign,near+7,near+6),
                (546,-4,-9*sign,near+6,near+5));
            LKLoft(arm,u,v,dark,Fabric,.84f,n,(626,-2,-4*sign,far+8,far+8),
                (632,-1,-4*sign,far+7,far+7));
        }

        void LKArm(int sign)
        {
            var arm=LK(0,1439,-74);
            var U=Vector3.up;
            var Z=Vector3.forward*sign;
            int n=close?14:9;
            // Soft inner gauntlet bridges the short shirt sleeves on the light rig.
            if (fast)
            {
                LKLoft(arm,U,Z,dark,Fabric,.94f,n,(487,0,-7*sign,58,60),(531,0,-7*sign,63,62),
                    (571,2,-7*sign,62,61),(645,2,-3*sign,49,55),(703,2,0,46,48));
            }
            // Taper the backing into the inside of the elbow so the shell stays
            // seated on its strap during deep flexion and the prone reload pose.
            LKLoft(arm,U,Z,dark,Fabric,.96f,n,(451,-10,-9*sign,74,74),(463,-10,-9*sign,84,85),(477,-10,-9*sign,94,95),
                (514,-10,-9*sign,93,94),(534,-9,-9*sign,80,80));
            LKLoft(arm,U,Z,web,Fabric,.93f,n,(476,-10,-9*sign,96,97),(505,-10,-9*sign,96,97));
            // Cupped guards follow the outside of the elbow, down and back in bind pose.
            var across=Vector3.right;
            var rise=V(0,-.73f,.68345f);
            var outside=Vector3.Cross(across,rise);
            var elbow=LK(500*sign,1431,-86)+.084f*outside;
            LKCup(elbow,across,rise,67,66,31,dark,Soft);
            LKCup(elbow+.012f*outside,across,rise,58,54,28,cloth,Hard);
            if (heavy || chief)
            {
                LKLoft(arm,U,Z,dark,Soft,.91f,n,
                    (504,-11,-12*sign,92,95),(544,-9,-9*sign,87,86),
                    (623,-1,-4*sign,75,76),(682,0,0,65,63));
                LKLoft(arm,U,Z,cloth,Hard,.9f,n,
                    (521,-6,-10*sign,96,92),(542,-4,-9*sign,95,93),
                    (634,-2,-4*sign,74,76),(655,0,-3*sign,67,67));
                if (close)
                    for(int i=0;i<3;i++)
                        B(LK(sign*(557+14*i),1521-3*i,-89),LK(6,5,57),dark,0,Soft,V(0,-14*sign,-12*sign));
            }
            LKBracer(sign,arm,U,Z);
            LKLoft(arm,U,Z,dark,Soft,.93f,n,(636,-1,-4*sign,58,60),(666,1,-2*sign,63,65),(692,0,0,62,64),
                (715,1,1*sign,55,56),(739,1,2*sign,46,48),(757,1,3*sign,40,41));
            LKLoft(arm,U,Z,web,Fabric,.9f,n,(667,1,0,62,62),(677,1,0,66,67),(694,1,0,65,66),(706,1,0,60,62));
            if (sign<0)
            {
                var watch=LK(-688,1505,-73);
                Tube(watch-LK(0,6,0),watch+LK(0,8,0),.032f,rubber,Soft,12);
                Tube(watch+LK(0,8,0),watch+LK(0,13,0),.027f,steel,Metal,16);
                Tube(watch+LK(0,13,0),watch+LK(0,14,0),.022f,0x263839,Glass,16);
                if(close)
                {
                    B(watch+LK(-2,15,0),LK(21,1,2),boneWhite,0,Paint,V(0,24,0));
                    B(watch+LK(4,15,8),LK(2,1,16),edge,0,Paint,V(0,26,0));
                    for(int i=0;i<12;i++)
                    {
                        float a=i*30*Mathf.Deg2Rad;
                        B(watch+LK(19*Mathf.Sin(a),15,19*Mathf.Cos(a)),LK(2,1,4),i%3==0?trim:edge,0,Paint,V(0,30*i,0));
                    }
                    Tube(watch+LK(0,3,-29),watch+LK(0,3,-36),.006f,steel,Metal,8);
                }
            }
            if(!close)return;
            LKLoft(arm,U,Z,rubber,Soft,.95f,14,(701,1,0,64,65),(707,1,0,63,64),(714,1,0,57,58));
            B(LK(688*sign,1440,-9),LK(32,35,9),rubber,.003f,Hard);
            B(LK(688*sign,1440,-4),LK(21,19,4),steel,0,Metal);
            for(int a=-1;a<=1;a+=2)
                Tube(elbow+LK(43*a,0,0)-.009f*outside,elbow+LK(43*a,0,0)+.007f*outside,.005f,steel,Metal,7);
        }
    }
}

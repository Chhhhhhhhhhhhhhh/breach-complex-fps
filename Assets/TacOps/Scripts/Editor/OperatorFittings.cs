using UnityEngine;
using System;

namespace TacOps.Editor
{
    internal sealed partial class OperatorKit
    {
        // A single close mesh replaces both the coarse carry model and the
        // separate trim at the first LOD. The original rig is kept intact.
        // Coordinates follow the artist's WeaponMount_R frame in millimetres.
        const int Oxide=0x484c4d, Carbon=0x25292b, BaseCoat=0x383e41,
            EdgeCoat=0x626663, Nickel=0x737573, Grip=0x303234;
        const int Coating=8, Parkerized=9;
        Vector3 W(float side,float along,float h)=>V(side,-along,h)*.001f;
        void Plate(float x,float y,float h,float w,float l,float t,int c,
            float bevel=0,int material=Coating,float tilt=0)
        {
            B(W(x,y,h),V(w,l,t)*.001f,c,bevel*.001f,material,V(tilt,0,0));
        }

        void Pin(float side,float y,float h,float size,int c=Nickel)
        {
            float s=Mathf.Sign(side);
            Tube(W(side-3*s,y,h),W(side+s,y,h),size*.001f,c,Metal,10);
            Tube(W(side+s,y,h),W(side+1.4f*s,y,h),size*.00054f,Carbon,Soft,6);
        }

        void Axial(float y,float end,float h,float r,int c,int count=16,
            int material=Parkerized,float endR=-1,float x=0)
        {
            Tube(W(x,y,h),W(x,end,h),r*.001f,c,material,count,endR*.001f);
        }

        // Rounded receiver sections. Keep broad planes flat, with a narrow
        // turning highlight on the four corners and a separate face at each end.
        void Shell(int tint,int kind,params (float y,float h,float w,float depth,float r)[] shape)
        {
            const int ring=12;
            int first=points.Count;
            for(int j=0;j<shape.Length;++j)
            {
                var (y,h,w,d,r)=shape[j];
                for(int k=0;k<ring;++k)
                {
                    float t=(k/3+(k%3)*.5f)*Mathf.PI*.5f;
                    float nx=Mathf.Cos(t),nz=Mathf.Sin(t);
                    int region=k/3;
                    float x=(w*.5f-r)*(region==1||region==2?-1:1);
                    float z=(d*.5f-r)*(region>=2?-1:1);
                    int prev=Mathf.Max(j-1,0),next=Mathf.Min(j+1,shape.Length-1);
                    float rise=(shape[next].h-shape[prev].h)*nz+
                        (shape[next].w-shape[prev].w)*.5f*Mathf.Abs(nx)+
                        (shape[next].depth-shape[prev].depth)*.5f*Mathf.Abs(nz);
                    float along=rise/(shape[next].y-shape[prev].y);
                    Point(W(x+r*nx,y,h+z+r*nz),V(nx,along,nz).normalized,tint,kind);
                    if(j==0)continue;
                    int a=first+ring*(j-1)+k,b=first+ring*(j-1)+(k+1)%ring;
                    Panel(a,b,b+ring,a+ring);
                }
            }
            for(int i=0;i<2;i++)
            {
                int start=first+i*ring*(shape.Length-1);
                int end=points.Count;
                for(int k=0;k<ring;k++)
                    Point(points[start+k],i==0?Vector3.up:Vector3.down,tint,kind);
                for(int k=1;k<ring-1;k++)
                    Face(end,end+k+i,end+k+1-i);
            }
        }

        Mesh Fittings(string role)
        {
            bool wide=heavy||chief;
            Buttstock(wide);
            Furniture(wide);
            if(wide)BeltHousing();
            else CarbineHousing();
            Sight(wide);
            var mesh=new Mesh{name=role+" field weapon"};
            mesh.SetVertices(points);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetUVs(0,detail);
            mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();mesh.Optimize();
            var limit=wide?.75f:fast?.404f:.585f;
            if(Mathf.Abs(mesh.bounds.min.y+limit)>.001f || mesh.vertexCount>30000)
                throw new InvalidOperationException("Check third-person mesh "+role);
            Debug.Log($"[Wardrobe] {role} field weapon {triangles.Count/3} faces | {mesh.bounds}");
            return mesh;
        }

        void Buttstock(bool wide)
        {
            if(fast)
            {
                // Open twin rails and folded rubber pad.
                for(int s=-1;s<=1;s+=2){
                    Plate(s*20,-133,64,7,152,15,BaseCoat,2,Parkerized);
                    Plate(s*24,-145,64,1,84,5,Carbon);
                    Pin(s*24,-197,64,4);
                }
                Plate(0,-206,49,43,27,103,BaseCoat,8);
                Plate(0,-219,48,46,15,100,Carbon,5,Soft);
                Plate(0,-188,75,42,32,11,Grip,4);
                return;
            }
            if(wide){
                Shell(Grip,Coating,(-253,88,42,28,8),(-231,90,51,39,12),(-104,90,50,40,12),
                    (-83,87,42,33,8),(-27,87,41,34,8));
                Plate(0,-235,111,45,60,14,BaseCoat,5);
                Plate(0,-143,36,32,226,20,BaseCoat,5,Coating,-14);
                Plate(0,-240,47,48,32,119,BaseCoat,7);
                for(int s=-1;s<=1;s+=2){
                    Plate(22*s,-146,91,8,131,12,Oxide,3);
                    Pin(24*s,-231,50,5);
                }
            }else{
                Axial(-171,-21,86,15,Oxide,18);
                Axial(-53,-38,86,19,Carbon,18);
                Axial(-42,-30,86,20,EdgeCoat,18);
                Shell(BaseCoat,Coating,(-245,56,45,111,9),(-220,57,45,110,9),
                    (-197,66,44,88,9),(-176,80,44,59,10),(-108,82,41,53,7),(-85,83,37,43,7));
                for(int s=-1;s<=1;s+=2){
                    Axial(-229,-110,87,10,Grip,12,Coating,9,19*s);
                    Plate(22*s,-216,44,5,34,48,Carbon,2,Soft,-12);
                    Pin(s*24,-223,46,6);
                }
                Plate(0,-147,49,20,84,11,Carbon,3,Coating,-4);
            }
            float back=wide?-260:-249;
            Plate(0,back,51,50,21,124,Carbon,8,Soft,wide?0:-5);
            for(int i=-3;i<4;i++)
                Plate(0,back-10-(wide?0:i*1.2f),52+i*14,40,4,4,Grip,1,Soft);
        }

        void Furniture(bool wide)
        {
            int polymer=fast?0x37383b:0x343738;
            Plate(0,-7,-23,wide?36:33,49,110,polymer,9,Soft,14);
            Plate(0,-20,-73,wide?39:36,52,14,Carbon,4,Soft,14);
            Plate(0,39,5,15,67,8,BaseCoat,3);
            Plate(0,70,22,15,9,39,BaseCoat,3);
            Cable(.0035f,Oxide,Parkerized,8,W(0,28,38),W(0,26,24),W(0,30,15),W(0,36,13));
            for(int i=0;i<4;++i)
                Plate(0,-4-i*4,-11-i*14,wide?37:34,50,3,Carbon,.8f,Soft,14);
            if(!wide){
                var front=fast?174:292;
                var z=fast?-6:21;
                Tube(W(0,front,z-34),W(0,front,z+44),.0135f,Grip,Soft,16,.016f);
                for(int j=0;j<5;++j)
                    Tube(W(0,front,z-27+j*10),W(0,front,z-24+j*10),.0156f,Carbon,Soft,16);
                Plate(0,front,z+32,36,47,16,BaseCoat,4);
                if(fast){
                    Plate(0,-23,-131,24,37,145,Oxide,4,Parkerized,11);
                    Plate(0,-37,-199,32,44,16,Carbon,4,Soft,11);
                    for(int s=-1;s<=1;s+=2)
                        Plate(s*12,-25,-143,2,7,98,Carbon,1,Soft,11);
                }else{
                    // Stepped base and continuous swept cheeks meet under the well.
                    Plate(0,109,-34,30,61,101,Oxide,4,Parkerized,-5);
                    Plate(0,120,-104,31,61,99,Oxide,4,Parkerized,-13);
                    Plate(0,131,-149,35,66,17,Carbon,4,Soft,-13);
                    for(int s=-1;s<=1;s+=2)for(int j=-1;j<=1;++j){
                        Plate(15*s,109+j*16,-28,2,9,70,Carbon,.8f,Soft,-5);
                        Plate(15.5f*s,122+j*16,-110-j*3,2,9,63,Carbon,.8f,Soft,-13);
                    }
                    Plate(0,113,-68,34,65,7,BaseCoat,2,Coating,-10);
                }
            }
        }

        void Rail(float rear,float front,float h)
        {
            Plate(0,(rear+front)*.5f,h,16,front-rear,8,Carbon,1.2f,Parkerized);
            for(float y=rear+4;y<front;y+=11)
            {
                // A trapezoid on each side leaves a readable channel at grazing angles.
                var a=W(-12,y-3,h+6);var b=W(12,y-3,h+6);
                var c=W(-12,y+3,h+6);var d=W(12,y+3,h+6);
                var e=W(-8,y-3,h);var f=W(8,y-3,h);
                var g=W(-8,y+3,h);var j=W(8,y+3,h);
                Quad(a,c,d,b,Oxide,Parkerized);
                Quad(a,b,f,e,BaseCoat,Parkerized);Quad(c,g,j,d,BaseCoat,Parkerized);
                Quad(e,g,c,a,Oxide,Parkerized);Quad(b,d,j,f,Oxide,Parkerized);
            }
        }

        void CarbineHousing()
        {
            float h=fast?68:88;
            int coating=fast?0x3f4148:0x444849;
            if(!fast)
            {
                Shell(BaseCoat,Coating,(-31,72,33,62,6),(-17,74,40,77,7),(122,74,42,78,7),(147,79,42,68,6));
                Plate(0,105,25,46,76,50,BaseCoat,6);
                Plate(0,105,4,49,78,12,Oxide,3);
                Plate(0,-35,103,58,15,14,Oxide,3,Parkerized);
                Shell(coating,Coating,(126,86,47,52,9),(145,85,51,59,10),(393,85,50,58,11),(411,86,43,52,9));
                Axial(399,530,h,11,Oxide,20);
                Axial(420,441,h,14,BaseCoat,20);
                Axial(517,533,h,13,EdgeCoat,18);
                Axial(531,582,h,14,BaseCoat,20);
                Axial(575,585,h,14.6f,Carbon,22);
                Axial(584.7f,585.3f,h,8,0x111318,18,Soft);
                for(int j=0;j<3;j++){
                    float y=544+j*10;
                    Axial(y,y+4,h,14.6f,Oxide,16);
                }
                Rail(-14,397,117);
                Plate(0,344,138,51,89,26,BaseCoat,7);
                Plate(0,334,151,36,42,9,Grip,3,Soft);
                for(int s=-1;s<=1;s+=2){
                    Axial(375,394,138,10,Oxide,14,Coating,-1,s*12);
                    Axial(394,395,138,7,Carbon,14,Soft,-1,s*12);
                    Plate(22*s,80,80,5,69,21,Carbon,2);
                    Plate(25*s,83,80,3,47,14,EdgeCoat,1.4f,Parkerized);
                    Plate(22*s,103,20,4,46,6,Carbon,1);
                    Pin(s*22,9,54,4);
                    Pin(s*23,122,58,4);
                }
            }else{
                Shell(0x333840,Coating,(-67,71,39,55,7),(-53,70,46,72,8),
                    (44,70,45,72,7),(62,71,52,65,9),(191,72,52,65,10),(207,72,47,58,9));
                Plate(0,-68,91,47,16,12,Oxide,3);
                Rail(-50,196,109);
                Axial(196,237,h,19,Carbon,20);
                Axial(228,395,h,20,coating,24);
                Axial(390,404,h,19,Carbon,24,Parkerized,15);
                Axial(403.8f,404.3f,h,9,0x101115,18,Soft);
                for(int j=0;j<10;j++){
                    float y=244+j*7;
                    Axial(y,y+3,h,21,BaseCoat,20);
                }
                for(int s=-1;s<=1;s+=2){
                    Pin(s*22,-48,64,4);Pin(s*24,21,54,4);
                    Plate(s*22,1,83,4,57,16,Carbon,1.4f);
                    Plate(s*24,8,83,3,29,11,Oxide,1.2f);
                }
            }
            for(int s=-1;s<=1;s+=2){
                float center=fast?124:267;
                float span=fast?130:228;
                float x=fast?26:25;
                Plate(x*s,center,h+1,3,span,21,coating,1.4f,Parkerized);
                for(int j=0;j<(fast?6:10);j++)
                {
                    float y=(fast?78:168)+j*(fast?18:22);
                    Plate(s*(x+1.6f),y,h+2,2.1f,fast?12:15,9,Carbon,1);
                    Plate(s*x,y,h-15,2.3f,fast?11:14,4,Carbon,1);
                }
                for(int e=-1;e<=1;e+=2)Pin(s*(x+2),center+e*(span*.5f-6),h+1,3.4f);
            }
        }

        void BeltHousing()
        {
            Shell(0x41474a,Coating,(-44,79,54,68,9),(-26,75,65,83,9),
                (200,75,66,82,10),(255,80,61,72,9),(293,81,53,52,8));
            Plate(0,113,119,73,216,43,Oxide,7);
            Rail(13,215,144);
            // Closed belt bag with stitched vertical retainers.
            Plate(-12,155,-54,105,129,96,chief?0x444949:0x616148,13,Fabric);
            Plate(-12,155,-6,108,134,46,BaseCoat,9,Soft);
            Plate(-12,155,-25,110,136,8,Oxide,3);
            Plate(-12,155,-97,108,134,16,Grip,5);
            Plate(-12,155,25,83,121,37,Carbon,6);
            for(int i=0;i<10;i++){
                float angle=i*.126f;
                float x=-56-34*Mathf.Sin(1.68f*angle);
                float z=10+85*angle;
                Axial(109,175,z,5.4f,0x94734b,12,Metal,5.4f,x);
                Axial(116,134,z,6.4f,Oxide,12,Coating,6.4f,x);
                Axial(175,188,z,4.8f,0x866248,12,Metal,.8f,x);
            }
            Plate(-46,145,104,32,104,19,BaseCoat,4);
            Shell(0x474c4e,Coating,(269,77,70,76,13),(293,73,97,95,17),
                (467,73,96,95,17),(496,77,75,87,16));
            for(int s=-1;s<=1;s+=2){
                for(int i=0;i<6;i++){
                    Plate(s*48,311+i*27,90,2.5f,19,9,Carbon,1);
                    Plate(s*48,311+i*27,64,2.5f,19,9,Carbon,1);
                }
                foreach(float y in new[]{285,473})Pin(s*49,y,79,4);
                Plate(s*35,121,92,6,150,19,Carbon,2);
                Plate(s*38,91,92,4,65,14,Nickel,1.5f,Parkerized);
                foreach(float y in new[]{42,195})Pin(s*37,y,120,5);
                for(int j=0;j<3;j++)
                    Plate(-12+s*52,116+j*39,-62,6,12,59,dark,2,Fabric);
            }
            foreach(float y in new[]{289,470})
                Plate(0,y,73,102,18,100,BaseCoat,8);
            Cable(.0095f,BaseCoat,Coating,12,W(31,256,96),W(62,266,171),W(66,279,177),W(66,360,177));
            Axial(271,371,177,15,Grip,18,Soft,-1,66);
            Axial(485,529,94,26,Oxide,18,Parkerized,18);
            Axial(519,693,94,15,BaseCoat,20);
            Axial(492,615,56,11,Carbon);
            Plate(0,604,91,23,28,91,BaseCoat,4);
            Axial(675,741,94,19,Oxide,20);
            Axial(736,750,94,20,Carbon,20);
            Axial(749.7f,750.3f,94,10,0x101314,18,Soft);
        }

        void Sight(bool wide)
        {
            float z=wide?184:fast?152:165;
            float y=wide?96:fast?54:77;
            float radius=wide?23:fast?16:20;
            float L=wide?57:fast?29:30;
            Plate(0,y,z-26,wide?39:36,wide?83:fast?52:88,24,Carbon,5);
            Plate(0,y,z-15,34,wide?65:42,18,Oxide,3);
            int tint=chief?0x805039:fast?0x426977:0x644536;
            if(!wide&&!fast)
            {
                // The carbine reflex hood has an open centre and a recessed pane.
                for(int s=-1;s<=1;s+=2){
                    Plate(19*s,y,z+2,7,52,43,BaseCoat,3);
                    Plate(21*s,y,z,6,39,19,Carbon,2);
                    Pin(24*s,y-5,z,4);
                }
                Plate(0,y,z+22,44,51,8,BaseCoat,3);
                Plate(0,y+9,z+4,32,2,30,tint,.9f,Glass,-9);
            }
            else{
                Axial(y-L,y+L,z,radius,Grip,24);
                for(int d=-1;d<=1;d+=2)
                {
                    float face=y+L*d;
                    Axial(face-7,face+7,z,radius+2,Oxide,24);
                    float front=face+7*d;
                    Axial(front-d,front+.6f*d,z,radius-1,Carbon,24,Soft);
                    Axial(front+.4f*d,front+1*d,z,radius-4,tint,24,Glass);
                }
                Tube(W(0,y,z+radius-2),W(0,y,z+radius+6),.010f,Oxide,Coating,14);
                Pin(radius+4,y,z,9,Oxide);
            }
            Pin(wide?20:18,y,z-26,5);
        }
    }
}

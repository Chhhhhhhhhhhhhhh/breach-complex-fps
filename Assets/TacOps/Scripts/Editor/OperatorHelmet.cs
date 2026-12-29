using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace TacOps.Editor
{
    internal sealed partial class OperatorKit
    {
        // Sculpted profiles: latitude in metres, half width, front and rear depths.
        // A changing cross-section lets the chin tuck in and the helmet rise over the headset.
        void Profile(int c,int type,int slices,Vector4[] rows,Func<Vector3,float,float,Vector3> shape=null)
        {
            int n=close?slices:Max(10,slices/2),h=rows.Length,baseId=points.Count;
            var p=new Vector3[h,n];
            for(int y=0;y<h;y++)for(int i=0;i<n;i++){
                float a=2*PI*i/n;
                var k=rows[y];var v=V(Sin(a)*k.y,k.x,(k.z+k.w+(k.z-k.w)*Cos(a))*.5f);
                p[y,i]=shape!=null?shape(v,a,y/(h-1f)):v;
            }
            for(int y=0;y<h;y++)for(int i=0;i<n;i++){
                var normal=Vector3.Cross(p[y,(i+1)%n]-p[y,(i+n-1)%n],p[Min(y+1,h-1),i]-p[Max(0,y-1),i]).normalized;
                int b=Point(p[y,i],normal,c,type);
                int j=baseId+y*n+(i+1)%n;
                if(y>0)Panel(b-n,j-n,j,b);
                if(i>0&&i<n-1){
                    if(y==0)Face(baseId,b+1,b);
                    if(y==h-1)Face(baseId+y*n,b,b+1);
                }
            }
        }

        static Vector4 Ring(float y,float width,float front,float back)=>new Vector4(y,width,front,back);
        void Helmet()
        {
            int hood=fast?0x2e343d:heavy?0x393c30:chief?0x292d31:0x47483a;
            int shell=fast?0x3e4953:heavy?0x55583f:chief?0x363b3d:0x70694f;
            int glass=chief?0x984329:heavy?0x9c5e1b:fast?0x196177:0x845032;
            Bind("Neck");
            Band(V(0,1.547f,-.007f),V(.164f,.169f,.182f),hood,Fabric,24);
            // Rolled neck gaiter. Creases follow the jaw rather than rigid parallel rings.
            Profile(chief?0x64493e:dark,Fabric,32,new[]{
                Ring(1.459f,.121f,.132f,-.102f),Ring(1.483f,.129f,.14f,-.114f),
                Ring(1.515f,.135f,.124f,-.121f),Ring(1.52f,.121f,.119f,-.119f),
                Ring(1.537f,.134f,.131f,-.117f),Ring(1.555f,.123f,.125f,-.116f),
                Ring(1.56f,.111f,.11f,-.106f),Ring(1.572f,.122f,.127f,-.107f),
                Ring(1.594f,.114f,.12f,-.099f),Ring(1.603f,.103f,.096f,-.091f)
            },(v,a,h)=>v+V(.0028f*Sin(7*a+6*h),.013f*Sin(2*a+3*h)-.026f*Cos(a),.003f*Cos(8*a+3*h)));
            Bind("Head");
            Profile(hood,Fabric,40,new[]{
                Ring(1.535f,.067f,.078f,-.079f),Ring(1.563f,.073f,.114f,-.082f),
                Ring(1.579f,.078f,.134f,-.085f),Ring(1.6f,.083f,.142f,-.087f),
                Ring(1.616f,.086f,.142f,-.088f),Ring(1.628f,.088f,.14f,-.088f),
                Ring(1.65f,.092f,.139f,-.089f),Ring(1.668f,.095f,.135f,-.09f),
                Ring(1.703f,.098f,.128f,-.092f),Ring(1.744f,.094f,.126f,-.093f),
                Ring(1.773f,.078f,.094f,-.076f),Ring(1.79f,.04f,.047f,-.037f)
            },(v,a,h)=>{
                v.z+=.023f*Pow(Max(0,Cos(a)),36)*Exp(-Pow((v.y-1.661f)/.021f,2));
                if(v.y<1.65f)v.z+=.0023f*Sin(a*3+v.y*306);
                return v;
            });
            if(close){
                for(int s=-1;s<=1;s+=2){
                    Cable(.0014f,dark,Fabric,5,V(.052f*s,1.672f,.123f),V(.049f*s,1.643f,.124f),V(.044f*s,1.615f,.129f),V(.03f*s,1.588f,.134f),V(.014f*s,1.571f,.13f));
                    for(int j=0;j<3;j++)Cable(.0016f,dark,Fabric,5,
                        V(s*.069f,1.604f+.015f*j,.088f),V(s*.073f,1.612f+.016f*j,.079f),V(s*.081f,1.617f+.016f*j,.05f));
                }
            }
            float widen=heavy?1.13f:fast?.96f:1f;
            // High-cut helmet, dropped nape and raised ear clearance.
            Vector3 Cut(Vector3 v,float a,float t){
                v.x*=widen;
                v.z=(v.z-.016f)*widen+.016f;
                v.y+=(-.027f+.052f*Cos(a)+.019f*Sin(a)*Sin(a))*Pow(1-t,2);
                if(heavy)v.y+=.012f;
                return v;
            }
            Profile(shell,heavy || chief ? Hard : 7,44,new[]{
                Ring(1.715f,.111f,.151f,-.12f),Ring(1.723f,.123f,.157f,-.128f),
                Ring(1.741f,.124f,.156f,-.129f),Ring(1.764f,.122f,.147f,-.126f),
                Ring(1.79f,.115f,.134f,-.118f),Ring(1.81f,.103f,.118f,-.105f),
                Ring(1.826f,.086f,.101f,-.089f),Ring(1.839f,.064f,.076f,-.07f),
                Ring(1.847f,.04f,.052f,-.046f),Ring(1.851f,.017f,.025f,-.021f)
            },Cut);
            var rim=new Vector3[close?49:25];
            for(int i=0;i<rim.Length;i++){
                float a=2*PI*i/(rim.Length-1);
                rim[i]=Cut(V(.12f*Sin(a),1.718f,.0145f+.141f*Cos(a)),a,.034f);
            }
            Cable(.005f,rubber,Soft,7,rim);
            // Helmet cover, transverse elastic, counterweight and rear reflective squares.
            float yTop=heavy?1.866f:1.854f;
            B(V(0,1.743f,-.13f*widen),V(.118f,.073f,.041f),web,.009f,Fabric,V(12,0,0));
            B(V(0,1.747f,-.151f*widen),V(.104f,.044f,.008f),dark,.003f,Fabric,V(12,0,0));
            B(V(0,yTop,.002f),V(.044f,.016f,.073f),rubber,.006f,Hard);
            B(V(0,yTop+.008f,.002f),V(.035f,.008f,.047f),chief?trim:web,.003f,Soft);
            for(int s=-1;s<=1;s+=2){
                float x=s*widen;
                if(close){
                    B(V(s*.031f,1.749f,-.156f*widen),V(.023f,.011f,.004f),boneWhite,.001f,Paint,V(12,0,0));
                    Cable(.0035f,dark,Soft,6,V(.048f*x,1.746f,-.144f*widen),V(.059f*x,yTop-.044f,-.087f*widen),
                        V(.052f*x,yTop-.019f,-.057f*widen),V(.043f*x,yTop-.006f,0),V(.038f*x,yTop-.016f,.066f*widen),
                        V(.029f*x,yTop-.043f,.119f*widen),V(.026f*x,yTop-.076f,.147f*widen));
                }
                // Retention rails with a locking hinge and the two-piece comms ear cup.
                B(V(.121f*x,1.751f,.007f),V(.017f,.037f,.144f),dark,.007f,Hard,V(8,0,0));
                B(V(.131f*x,1.754f,.015f),V(.012f,.022f,.119f),shell,.004f,Hard,V(8,0,0));
                if(close)for(int i=-2;i<=2;i++)
                    B(V(.138f*x,1.754f-i*.0026f,.015f+.019f*i),V(.004f,.009f,.011f),rubber,.001f,Soft,V(8,0,0));
                Tube(V(.082f*s,1.677f,.006f),V(.117f*x,1.677f,.006f),.056f,rubber,Soft,20);
                Tube(V(.109f*x,1.677f,.006f),V(.139f*x,1.677f,.006f),.054f,shell,Hard,20,.047f);
                Tube(V(.136f*x,1.677f,.006f),V(.145f*x,1.677f,.006f),.04f,dark,Soft,16,.033f);
                B(V(.144f*x,1.677f,.006f),V(.01f,.048f,.053f),web,.004f,Hard,V(12,0,0));
                if(close){
                    for(int j=-1;j<=1;j+=2){
                        float z=j*.039f+.008f;
                        Cable(.003f,steel,Metal,6,V(.132f*x,1.74f,.005f),V(.145f*x,1.72f,z),V(.145f*x,1.675f,z));
                        Tube(V(.134f*x,1.675f,z),V(.15f*x,1.675f,z),.006f,steel,Metal);
                    }
                    for(int i=0;i<3;i++)B(V(.15f*x,1.67f+i*.008f,.006f),V(.002f,.0035f,.03f),i==2?trim:rubber,0,Hard,V(12,0,0));
                }
                Cable(.009f,dark,Fabric,6,V(.108f*x,1.664f,.046f),V(.088f*s,1.619f,.082f),V(.055f*s,1.583f,.111f),V(.02f*s,1.569f,.123f));
            }
            Goggles(glass);
            if(heavy || fast)Respirator(shell);
            else{
                Cable(.0038f,rubber,Soft,8,V(-.143f,1.653f,.023f),V(-.132f,1.631f,.069f),
                    V(-.1f,1.62f,.117f),V(-.064f,1.621f,.145f),V(-.024f,1.627f,.151f));
                Tube(V(-.044f,1.625f,.151f),V(-.011f,1.629f,.151f),.009f,rubber,Fabric,12);
            }
            Bracket(shell);
            if(close) FinishHelmet(shell, widen);
        }

        void FinishHelmet(int shell,float widen)
        {
            // Edge trims, sunk fasteners and the stitched side panels of the helmet cover.
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*widen, rise=heavy?.011f:0;
                var curve=new[]{V(.114f*x,1.776f+rise,.034f*widen),V(.111f*x,1.79f+rise,.04f*widen),
                    V(.099f*x,1.808f+rise,.038f*widen),V(.079f*x,1.826f+rise,.039f*widen),V(.056f*x,1.84f+rise,.039f*widen)};
                Cable(.002f,web,Fabric,6,curve);
                B(V(.1015f*x,1.797f+rise,-.03f*widen),V(.010f,.036f,.083f),dark,.004f,Fabric,V(5,14*s,32*s));
                B(V(.106f*x,1.8f+rise,-.031f*widen),V(.006f,.03f,.074f),web,.002f,Fabric,V(5,14*s,32*s));
                for(int j=-1;j<=1;j++)
                    B(V(.11f*x+j*.003f*s,1.803f+rise,-.03f*widen+.013f*j),V(.002f,.016f,.006f),
                        j==-1?trim:dark,0,Paint,V(24,14*s,32*s));
                foreach(float z in new[]{-.049f,.069f}){
                    Tube(V(x*.127f,1.75f-.14f*z,z),V(x*.139f,1.75f-.14f*z,z),.007f,steel,Metal,12);
                    Tube(V(x*.139f,1.75f-.14f*z,z),V(x*.141f,1.75f-.14f*z,z),.003f,rubber,Soft,6);
                }
                if(!chief&&!heavy){
                    Cable(.0022f,web,Fabric,5,V(x*.08f,1.749f,.123f),V(x*.085f,1.765f,.111f),
                        V(x*.105f,1.775f,.076f),V(x*.119f,1.771f,.033f));
                }
                // Rolled leather trim underneath the visor.
                if(!heavy)Cable(.0023f,steel,Hard,5,V(.019f*s,1.681f,.166f),V(.03f*s,1.669f,.162f),
                    V(.055f*s,1.671f,.149f),V(.085f*s,1.678f,.117f));
            }
        }

        void Goggles(int glass)
        {
            // Wrap the visor around the temples. The notch is cut into the lens itself.
            float w=heavy?.136f:.112f, z=heavy?.19f:.172f;
            int stops=close?32:16;
            Vector3 Lens(float x,float y,float depth){
                float a=x*1.35f;
                float k=Abs(x);
                float nose=heavy?.002f:.021f*Pow(Clamp01(1-k*4.1f),1.5f);
                float top=1.737f-.012f*k*k-.004f*Cos(x*PI*2);
                float bottom=1.667f+.009f*Cos(a*4+2)*k+.025f*k*k+nose;
                return V(w*Sin(a),Lerp(bottom,top,y),z-(1-Cos(a))*(heavy?.151f:.129f)+depth-.005f*Pow(2*y-1,2));
            }
            void Layer(float sx,float sy,float depth,int tint,int kind){
                int top=close?6:3;
                for(int j=0;j<=top;j++)for(int i=0;i<=stops;i++){
                    float x=(2f*i/stops-1)*sx,y=(j/(float)top-.5f)*sy+.5f;
                    Vector3 normal=Vector3.Cross(Lens(x+.001f,y,depth)-Lens(x-.001f,y,depth),
                        Lens(x,y+.001f,depth)-Lens(x,y-.001f,depth))*1000000f;
                    int b=Point(Lens(x,y,depth),normal.normalized,tint,kind);
                    if(i>0 && j>0) Panel(b-stops-2,b-stops-1,b,b-1);
                }
            }
            Layer(1.065f,1.28f,-.018f,rubber,Soft);
            Layer(1.04f,1.12f,-.004f,steel,Hard);
            Layer(1,.96f,0,glass,Glass);
            for(int top=0;top<2;top++){
                var path=new Vector3[stops+1];
                for(int i=0;i<=stops;i++)path[i]=Lens(2f*i/stops-1,top,-.001f);
                Cable(top==1?.008f:.005f,rubber,Soft,8,path);
            }
            for(int s=-1;s<=1;s+=2){
                B(V(w*s,1.713f,.083f),V(.024f,.043f,.064f),dark,.007f,Hard,V(0,s*7,0));
                Tube(V(w*s,1.713f,.093f),V((w+.017f)*s,1.713f,.093f),.011f,steel,Metal,12);
                if(close)Tube(V((w+.017f)*s,1.713f,.093f),V((w+.019f)*s,1.713f,.093f),.006f,trim,Hard,6);
            }
        }
        void Respirator(int shell)
        {
            var face=heavy?shell:0x333a3c;
            Profile(face,Hard,28,new[]{
                Ring(1.565f,.056f,.137f,.048f),Ring(1.577f,.076f,.153f,.03f),Ring(1.61f,.092f,.166f,.016f),
                Ring(1.64f,.096f,.168f,.011f),Ring(1.667f,.091f,.164f,.017f),
                Ring(1.679f,.082f,.161f,.033f)
            },(p,a,k)=>p+V(0,-.019f*(1-Cos(a))*k,.005f*Cos(a*5)*Max(0,Cos(a))));
            B(V(0,1.621f,.165f),V(.079f,.065f,.025f),rubber,.009f,Soft,V(6,0,0));
            for(int i=-2;i<=2;i++)
                B(V(0,1.622f+i*.01f,.178f+i*.001f),V(.068f-Abs(i)*.007f,.004f,.005f),i==2?trim:steel,0,Hard,V(8,0,0));
            for(int s=-1;s<=1;s+=2){
                Vector3 a=V(s*.066f,1.623f,.112f),dir=V(s*.66f,-.16f,.735f);
                float r=heavy?.046f:.032f;
                Tube(a,a+.044f*dir,r,rubber,Soft,16);
                Tube(a+.037f*dir,a+.067f*dir,r*1.06f,shell,Hard,16,.91f*r);
                Tube(a+.067f*dir,a+.07f*dir,r*.8f,steel,Metal,16);
                if(close){
                    Tube(a+.07f*dir,a+.072f*dir,r*.68f,0x181b1c,Soft,16);
                    for(int i=-2;i<=2;i++)B(a+.073f*dir+V(.001f*s*i,.008f*i,.001f*i),V(r*(1.23f-Abs(i)*.1f),.003f,.003f),steel,0,Hard,V(10,s*42,0));
                }
            }
        }
        void Bracket(int shell)
        {
            int mount=heavy?0x383b32:dark;
            float f=heavy?.17f:.153f;
            B(V(0,1.779f,f-.013f),V(.08f,.064f,.019f),mount,.006f,Hard,V(-24,0,0));
            B(V(0,1.775f,f),V(.052f,.041f,.014f),steel,.004f,Metal,V(-24,0,0));
            B(V(0,1.774f,f+.008f),V(.033f,.017f,.009f),rubber,.003f,Soft,V(-24,0,0));
            if(close)for(int j=-1;j<=1;j+=2)
                Tube(V(j*.031f,1.765f,f-.008f),V(j*.031f,1.765f,f+.008f),.004f,steel,Metal,6);
            if(heavy || fast){
                for(int j=-1;j<=1;j+=2){
                    float w=heavy?.114f:.097f;
                    B(V(j*w,1.77f,.089f),V(.024f,.035f,.079f),mount,.007f,Hard,V(6,j*-24,0));
                    B(V(j*(w-.013f),1.767f,.126f),V(.02f,.011f,.005f),trim,.002f,Paint,V(0,j*24,0));
                }
                return;
            }
            // Stowed hinged binoculars on the commander. A low profile monocular on the rifleman.
            Tube(V(-.029f,1.78f,.17f),V(.029f,1.78f,.17f),.013f,rubber,Hard,12);
            B(V(0,1.803f,.17f),V(.028f,.057f,.024f),steel,.006f,Metal,V(-17,0,0));
            B(V(0,1.83f,.154f),V(chief?.117f:.079f,.019f,.036f),mount,.006f,Hard);
            for(int j=-1;j<=(chief?1:-1);j+=2){
                var a=V(.036f*j,1.82f,.174f);var d=V(j*.12f,.75f,-.65f);
                Tube(a-.021f*d,a+.054f*d,.023f,mount,Hard,16);
                Tube(a+.044f*d,a+.069f*d,.027f,rubber,Soft,16);
                Tube(a-.027f*d,a-.02f*d,.025f,steel,Metal,16);
                Tube(a-.028f*d,a-.027f*d,.019f,0x396254,Glass,16);
                if(close) {
                    Tube(a-.029f*d,a-.028f*d,.016f,0x131a1c,Hard,18);
                    Tube(a-.030f*d,a-.029f*d,.0135f,0x719b90,Glass,20);
                    for(int k=0;k<9;k++){
                        float t=k*PI*2/9;
                        var axis=Vector3.Cross(d,Vector3.right).normalized;
                        var off=(axis*Cos(t)+Vector3.Cross(axis,d)*Sin(t))*.026f;
                        Tube(a+.049f*d+off,a+.063f*d+off,.002f,steel,Hard,5);
                    }
                }
                if(close){
                    Tube(a+.013f*d,a+.017f*d,.024f,rubber,Hard,16);
                    Tube(a+.067f*d,a+.07f*d,.019f,0x3e666b,Glass,16);
                    Tube(a-.016f*d,a-.014f*d,.024f,web,Fabric,16);
                }
            }
        }
    }
}

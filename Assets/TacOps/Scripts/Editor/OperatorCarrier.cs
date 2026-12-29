using UnityEngine;

namespace TacOps.Editor
{
    internal sealed partial class OperatorKit
    {
        // Give the shirt and the stitched carrier the same flex profile. In the
        // imported rig some abdomen vertices followed the thighs and parts of
        // the back followed the upper arms, especially visible during vaults.
        void Carrier()
        {
            int start=points.Count;
            Bind("Chest");
            HarnessPlate(1);
            HarnessPlate(-1);
            foreach (int side in new[] { -1, 1 }) HarnessFlank(side);
            HarnessPlacard();
            HarnessComms();
            HarnessPack();
            Bind("UpperChest");
            int shoulder=points.Count;
            HarnessYoke(-1);
            HarnessYoke(1);
            FitCarrier(start,shoulder);
        }

        static float HarnessFade(float a,float b,float x)
        {
            float t=Mathf.InverseLerp(a,b,x);
            return t*t*(3-2*t);
        }

        void FitCarrier(int start,int shoulder)
        {
            int hips=joints["Hips"],spine=joints["Spine"],chest=joints["Chest"],upper=joints["UpperChest"];
            int left=joints["Shoulder_L"],right=joints["Shoulder_R"];
            // Scratch buffers for the editor bake. Coalesce joints before
            // retaining the four largest influences at the fabric boundary.
            int[] ids=new int[6];
            float[] amounts=new float[6];
            int count=0;
            void Add(int id,float amount)
            {
                if(amount<.00001f)return;
                for(int i=0;i<count;i++)if(ids[i]==id){amounts[i]+=amount;return;}
                ids[count]=id;amounts[count++]=amount;
            }
            for(int i=0;i<points.Count;i++)
            {
                bool fatigues=i<start;
                if(fatigues && detail[i].w!=Fatigues)continue;
                var p=points[i];
                float x=Mathf.Abs(p.x), y=p.y;
                float coreWidth=Mathf.Lerp(.23f,.144f,HarnessFade(1.22f,1.426f,y));
                float amount=fatigues ? HarnessFade(.937f,1.026f,y)*(1-HarnessFade(1.354f,1.483f,y))
                    *(1-HarnessFade(coreWidth-.036f,coreWidth+.038f,x)) : 1;
                if(amount<.00001f)continue;
                int a,b;float blend;
                if(y<1.084f)
                {
                    a=hips;b=spine;blend=HarnessFade(.964f,1.084f,y);
                }
                else if(y<1.221f)
                {
                    a=spine;b=chest;blend=HarnessFade(1.084f,1.221f,y);
                }
                else if(y<1.41f)
                {
                    a=chest;b=upper;blend=HarnessFade(1.221f,1.41f,y);
                }
                else
                {
                    a=upper;b=p.x<0?left:right;
                    blend=i>=shoulder ? .31f*HarnessFade(1.41f,1.50f,y) : 0;
                }
                count=0;
                Add(a,amount*(1-blend)); Add(b,amount*blend);
                var old=weights[i];
                if(amount<1)
                {
                    Add(old.boneIndex0,old.weight0*(1-amount));Add(old.boneIndex1,old.weight1*(1-amount));
                    Add(old.boneIndex2,old.weight2*(1-amount));Add(old.boneIndex3,old.weight3*(1-amount));
                }
                int n=Mathf.Min(count,4);
                float total=0;
                for(int k=0;k<n;k++)
                {
                    int best=k;
                    for(int j=k+1;j<count;j++)if(amounts[j]>amounts[best])best=j;
                    (amounts[k],amounts[best])=(amounts[best],amounts[k]);
                    (ids[k],ids[best])=(ids[best],ids[k]);
                    total+=amounts[k];
                }
                for(int k=n;k<4;k++){amounts[k]=0;ids[k]=0;}
                weights[i]=new BoneWeight{
                    boneIndex0=ids[0],boneIndex1=ids[1],boneIndex2=ids[2],boneIndex3=ids[3],
                    weight0=amounts[0]/total,weight1=amounts[1]/total,weight2=amounts[2]/total,weight3=amounts[3]/total};
                // Compress the shirt only where it is actually under the rig.
                // The hardware, badges and lacing share the same warp as their support.
                float mid=HarnessFade(.993f,1.083f,y)*(1-HarnessFade(1.267f,1.412f,y));
                if(fatigues)
                {
                    p.x*=1-.105f*amount*mid;
                    p.z*=1-amount*(.061f+.06f*mid);
                }
                else
                {
                    float side=HarnessFade(.109f,.233f,x);
                    p.x*=1-mid*(.036f+.074f*side);
                    float back=HarnessFade(.115f,.31f,-p.z);
                    p.z*=1-.054f*mid-.04f*back;
                }
                points[i]=p;
                detail[i]=new Vector4(p.x,p.y,p.z,detail[i].w);
            }
        }

        // A garment ribbon swept along paired edges. A shallow turn-back
        // gives the woven bands a real thickness from oblique viewing angles.
        void HarnessStrip(Vector3[] path, Vector3 half, Vector3[] outward, float thickness,
            int tint, int surface = Fabric, int sideTint = -1)
        {
            if (sideTint < 0) sideTint = tint;
            for (int i = 1; i < path.Length; i++)
            {
                var a = path[i-1] - half;
                var b = path[i-1] + half;
                var c = path[i] + half;
                var d = path[i] - half;
                if (Vector3.Dot(Vector3.Cross(b-a,d-a), outward[i-1]) < 0)
                {
                    (a,b) = (b,a);
                    (c,d) = (d,c);
                }
                var u = thickness * outward[i-1];
                var v = thickness * outward[i];
                Quad(a+u,b+u,c+v,d+v,tint,surface);
                Quad(b,a,d,c,sideTint,surface);
                Quad(a,a+u,d+v,d,sideTint,surface);
                Quad(b,c,c+v,b+u,sideTint,surface);
                if (i==1) Quad(a,b,b+u,a+u,sideTint,surface);
                if (i==path.Length-1) Quad(d,d+v,c+v,c,sideTint,surface);
            }
        }

        float HarnessWidth => heavy ? .173f : chief ? .159f : fast ? .139f : .151f;
        float HarnessDepth => heavy ? .182f : fast ? .164f : .174f;
        float HarnessLow => fast ? 1.113f : heavy ? 1.084f : 1.099f;
        float HarnessHigh => heavy ? 1.439f : fast ? 1.397f : 1.413f;

        // Rolled lower edge, rounded corners and a continuous compound curve
        // from the sternum to the flank. Sample the same profile for the webbing.
        float HarnessSkin(float u,float y,bool front)
        {
            float height=Mathf.InverseLerp(HarnessLow,HarnessHigh,y);
            float baseZ=front ? HarnessDepth : heavy ? .198f : .188f;
            float bow=front ? .037f : .021f;
            float drop=front ? .033f : .012f;
            return baseZ-bow*u*u-drop*HarnessFade(.62f,1,height)-.008f*(1-HarnessFade(0,.22f,height));
        }

        void HarnessPlate(int facing)
        {
            bool front=facing>0;
            float w=HarnessWidth+(front ? 0:.006f);
            int n=close ? 16:10;
            var border=new Vector3[2*n+3];
            var seam=new Vector3[2*n+3];
            float[] levels=close ? new[]{0,.028f,.115f,.30f,.48f,.65f,.78f,.91f,.97f,1}
                                 : new[]{0,.07f,.30f,.52f,.75f,.93f,1};
            Vector3 Shell(int col,int row)
            {
                float t=levels[row];
                float u=Mathf.Sin((col/(float)n-.5f)*Mathf.PI);
                float outer=Mathf.Abs(u);
                float edgeTurn=HarnessFade(.59f,1,outer);
                float low=HarnessLow+.026f*edgeTurn+.005f*outer;
                float high=HarnessHigh-.064f*HarnessFade(.51f,1,outer);
                float y=Mathf.Lerp(low,high,t);
                float taper=1-.064f*HarnessFade(.51f,1,t)-.034f*(1-HarnessFade(0,.13f,t));
                float x=u*w*taper;
                float z=HarnessSkin(u*taper,y,front);
                if(row==0 || row==levels.Length-1)z-=.006f;
                return V(x,y,facing*z);
            }
            int start=points.Count;
            for(int j=0;j<levels.Length;j++)
            for(int i=0;i<=n;i++)
            {
                var dx=Shell(Mathf.Min(i+1,n),j)-Shell(Mathf.Max(i-1,0),j);
                var dy=Shell(i,Mathf.Min(j+1,levels.Length-1))-Shell(i,Mathf.Max(j-1,0));
                var p=Shell(i,j);
                Point(p,Vector3.Cross(dx,dy).normalized*facing,cloth,Fabric);
                if(j==0)border[i]=p;
                else if(j==1)seam[i]=p;
                else if(j==levels.Length-2)seam[2*n+1-i]=p;
                else if(j==levels.Length-1)border[2*n+1-i]=p;
                if(i>0 && j>0)
                {
                    int id=start+j*(n+1)+i;
                    if(front)Panel(id-n-2,id-n-1,id,id-1);
                    else Panel(id-1,id,id-n-1,id-n-2);
                }
            }
            // Build sidewalls on the real curved boundary to avoid open seams.
            var inset=Vector3.forward*(-.052f*facing);
            void Wrap(Vector3 a,Vector3 b)
            {
                if(front) Quad(a+inset,b+inset,b,a,web);
                else Quad(a,b,b+inset,a+inset,web);
            }
            for(int i=0;i<n;i++)
            {
                Wrap(border[i],border[i+1]);
                Wrap(border[n+1+i],border[n+2+i]);
            }
            for(int j=1;j<levels.Length;j++)
            {
                Wrap(Shell(n,j-1),Shell(n,j));
                Wrap(Shell(0,j),Shell(0,j-1));
            }
            for(int s=0;s<2;s++)
            {
                int column=s*n;
                var edgePath=new Vector3[levels.Length];
                for(int j=0;j<levels.Length;j++)edgePath[j]=Shell(column,j);
                Cable(.005f,web,Fabric,6,edgePath);
                var crossPath=new Vector3[n+1];
                var thread=new Vector3[n+1];
                for(int i=0;i<=n;i++){crossPath[i]=border[(n+1)*s+i];thread[i]=seam[(n+1)*s+i];}
                Cable(.005f,web,Fabric,6,crossPath);
                if(close)Cable(.0015f,edge,Fabric,5,thread);
            }
        }

        void HarnessFlank(int side)
        {
            float gap=fast ? -.012f : heavy ? .002f : -.005f;
            float h=heavy ? .079f : fast ? .044f : .064f;
            float y=fast ? 1.183f : 1.177f;
            var outer=new[]{ V(.64f*side,0,.77f),V(.71f*side,0,.7f),V(.9f*side,0,.43f),
                V(side,0,.08f),V(.98f*side,0,-.21f),V(.83f*side,0,-.56f),V(.52f*side,0,-.85f) };
            var flank=new[]{V(.104f*side,y,.128f),V(.164f*side,y,.118f),V((.215f+gap)*side,y,.081f),
                V((.228f+gap)*side,y,.021f),V((.228f+gap)*side,y,-.076f),
                V((.19f+gap)*side,y,-.137f),V(.115f*side,y,-.159f)};
            // The liner bridges the hollow behind the wrap on a forward bend.
            var liner=new Vector3[flank.Length];
            for(int i=0;i<flank.Length;i++)liner[i]=flank[i]-outer[i]*.033f;
            HarnessStrip(liner,Vector3.up*(h-.004f),outer,.036f,dark);
            HarnessStrip(flank,Vector3.up*h,outer,.013f,cloth,Fabric,dark);
            int rows=fast ? 2 : heavy ? 4 : 3;
            for(int j=0;j<rows;j++)
            {
                var tape=new Vector3[flank.Length];
                for(int i=0;i<tape.Length;i++)
                    tape[i]=flank[i]+.012f*outer[i]+Vector3.up*((j-(rows-1)*.5f)*.036f);
                HarnessStrip(tape,Vector3.up*.012f,outer,.005f,web,Fabric,dark);
            }
            float x=(.248f+gap)*side;
            if(close)
            {
                for(int i=0;i<4;i++)
                    B(V(x,y,-.066f+i*.033f),V(.003f,2*h-.007f,.003f),edge);
                B(V(x,y,-.069f),V(.011f,2*h+.003f,.022f),dark,.003f);
            }
            // The side release tab crosses the strap rather than hovering
            // outside the belt. Leave the armpit clear for the aiming pose.
            var rot=V(0,-37*side,0);
            var lockAt=V((.212f+gap)*side,y,.106f);
            B(lockAt,V(.022f,2*h,.036f),dark,.004f,Soft,rot);
            B(lockAt+V(side*.008f,0,.007f),V(.019f,2*h-.025f,.013f),steel,.003f,Hard,rot);
            if(close)
            {
                B(lockAt+V(side*.010f,-h+.009f,.010f),V(.021f,.019f,.028f),trim,.004f,Soft,rot);
                B(lockAt+V(side*.011f,.025f,.009f),V(.017f,.015f,.015f),rubber,.002f,Hard,rot);
            }
        }

        void HarnessYoke(int side)
        {
            float w=heavy ? .041f : fast ? .027f : .034f;
            var path=new[]{V(side*.105f,1.325f,.143f),V(side*.114f,1.396f,.128f),V(side*.122f,1.433f,.105f),
                V(side*.128f,1.462f,.077f),V(side*.133f,1.487f,.048f),V(side*.137f,1.505f,.012f),
                V(side*.139f,1.513f,-.026f),V(side*.138f,1.51f,-.066f),V(side*.135f,1.497f,-.094f),
                V(side*.129f,1.471f,-.124f),V(side*.121f,1.437f,-.152f),V(side*.108f,1.367f,-.181f)};
            var norm=new Vector3[path.Length];
            var pad=new Vector3[path.Length];
            var braid=new Vector3[path.Length];
            for(int i=0;i<path.Length;i++)
            {
                var tangent=path[Mathf.Min(i+1,path.Length-1)]-path[Mathf.Max(0,i-1)];
                norm[i]=Vector3.Cross(Vector3.right,tangent).normalized;
                // Compression liner tucks below the shirt at full arm extension.
                // The shoulder webbing and its stitched edges follow the same curve.
                pad[i]=path[i]-norm[i]*.023f;
                braid[i]=path[i]+norm[i]*.022f;
            }
            HarnessStrip(pad,Vector3.right*(w+.002f),norm,.027f,dark,Fabric,dark);
            HarnessStrip(path,Vector3.right*w,norm,.023f,cloth,Fabric,dark);
            HarnessStrip(braid,Vector3.right*w*.63f,norm,.006f,web,Fabric,dark);
            var buckle=path[1]+norm[1]*.032f;
            var rot=V(-24,0,-side*7);
            var basis=Quaternion.Euler(rot);
            Vector3 At(float x,float y,float z)=>buckle+basis*V(x,y,z);
            B(buckle,V(2*w+.001f,.051f,.013f),rubber,.004f,Hard,rot);
            if(!close)return;
            for(int s=-1;s<=1;s+=2)
            {
                var seam=new Vector3[path.Length];
                for(int j=0;j<path.Length;j++)seam[j]=braid[j]+Vector3.right*s*(w-.003f);
                Cable(.002f,edge,Fabric,5,seam);
                // Individual bartacks on the front and crown, just inside the binding.
                for(int j=2;j<9;j++)
                {
                    var a=braid[j]+norm[j]*.0068f+Vector3.right*s*w*.48f;
                    var b=braid[j+1]+norm[j+1]*.0068f+Vector3.right*s*w*.48f;
                    var thread=Vector3.right*.00105f;
                    for(int k=0;k<3;k++)
                    {
                        var p=Vector3.Lerp(a,b,(k+.1f)/3);
                        var q=Vector3.Lerp(a,b,(k+.73f)/3);
                        Quad(p-thread,p+thread,q+thread,q-thread,edge,Fabric);
                    }
                }
                B(At(0,.014f*s,.007f),V(w*1.31f,.009f,.004f),web,.001f,Fabric,rot);
                B(At(w*.76f*s,0,.006f),V(.007f,.035f,.004f),steel,.001f,Hard,rot);
                Tube(At(w*.76f*s,0,.008f),At(w*.76f*s,0,.010f),.0033f,rubber,Metal,6);
            }
            B(At(0,0,.009f),V(w*1.49f,.009f,.006f),steel,.002f,Hard,rot);
            B(At(0,0,.012f),V(.02f,.013f,.005f),dark,0,Soft,rot);
            B(At(0,0,.015f),V(.012f,.003f,.001f),side<0 ? trim : edge,0,Paint,rot);
            var keeper=braid[4]+norm[4]*.002f;
            B(keeper,V(w*2+.003f,.017f,.029f),dark,.004f,Fabric,V(-35,0,0));
            B(keeper+norm[4]*.016f,V(w*1.45f,.004f,.001f),web,0,Fabric,V(-35,0,0));
        }

        float HarnessFace(float x, float y) => HarnessSkin(x/HarnessWidth,y,true);

        void HarnessPlacard()
        {
            // A low-profile chest rig for the light kit, double-stack ammunition
            // cells on the heavy kit and a command panel on the section leader.
            float level=fast ? 1.136f : heavy ? 1.106f : 1.119f;
            int count=fast ? 4 : heavy ? 2 : 3;
            float pitch=fast ? .052f : heavy ? .124f : .075f;
            float tall=fast ? .091f : heavy ? .106f : .09f;
            float w=pitch-.005f;
            float depth=heavy ? .057f : fast ? .031f : .043f;
            for(int j=0;j<count;j++)
            {
                float x=pitch*(j-(count-1)*.5f);
                float yaw=Mathf.Atan(.074f*x/(HarnessWidth*HarnessWidth))*Mathf.Rad2Deg;
                var axis=V(-2f,yaw,(j%2==0?1:-1)*1.8f);
                var anchor=V(x,level+.005f*Mathf.Abs(x)/pitch,HarnessFace(x,level)-.003f);
                if(heavy || chief && j==2)
                    HarnessLidded(anchor,axis,w,tall,depth,j);
                else HarnessMagazine(anchor,axis,w,tall,depth,j);
            }

            float row=level+tall+.066f;
            if(heavy)row=1.23f;
            if(chief)row=1.27f;
            int rows=fast || chief ? 2 : 3;
            float span=heavy ? .131f : .108f;
            for(int k=0;k<rows;k++)
            {
                float y=row+k*.037f;
                var points=new Vector3[9];
                var front=new Vector3[9];
                for(int j=0;j<9;j++)
                {
                    float x=(j-4)*span*.25f;
                    points[j]=V(x,y,HarnessFace(x,y)+.001f);
                    front[j]=V(x*2.8f,(j<2||j>6) && k==2 ? .38f : .16f,1).normalized;
                }
                HarnessStrip(points,Vector3.up*.011f,front,.005f,web,Fabric,dark);
                if(!close)continue;
                for(int j=1;j<8;j++)
                {
                    float x=points[j].x,z=points[j].z+.006f;
                    B(V(x,y,z),V(.004f,.021f,.002f),edge,0,Fabric,V(-10,x*150f,0));
                }
            }
            HarnessBadge();
        }

        void HarnessMagazine(Vector3 anchor,Vector3 axis,float w,float h,float d,int cell)
        {
            // All attachments sit in the local tangent frame of their pouch.
            var basis=Quaternion.Euler(axis);
            Vector3 At(float x,float y,float z)=>anchor+basis*V(x,y,z);
            void Box(float x,float y,float z,float sx,float sy,float sz,int tint,float bevel,int surface=Fabric)
            {
                B(At(x,y,z),V(sx,sy,sz),tint,close ? bevel:0,surface,axis);
            }
            float lip=h-.008f;
            float top=h+.043f+(cell%2)*.005f;
            int body=fast ? steel : rubber;
            // Metallic mag body, floor plate, ribs and a central traction pad.
            Box(0,h+.008f,d*.52f,w-.014f,.074f,d*.63f,body,.004f,Hard);
            Box(0,top,d*.52f,w-.009f,.012f,d*.70f,dark,.003f,Soft);
            HarnessBag(At(0,h*.5f,d*.5f-.001f),V(w,h,d+.005f),cloth,.052f,axis);
            Box(0,lip,d*.5f,w,.014f,d+.004f,web,.005f);
            for(int j=0;j<2;j++)
                Box(0,h*(.245f+.32f*j),d,w-.003f,.022f,.008f,web,.002f);
            if(!close)return;
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*(.5f*w-.009f),h+.019f,.842f*d,.004f,.03f,.0025f,steel,.0008f,Hard);
                float x=s*(.5f*w-.006f);
                Cable(.0016f,edge,Fabric,4,At(x,h*.88f,d-.0005f),At(x,.017f,d),At(x*.82f,.004f,d-.004f),At(x*.65f,.001f,d*.52f));
                for(int j=0;j<2;j++)
                    Box(x,h*(.245f+.32f*j),d+.004f,.002f,.019f,.0014f,edge,0);
                Cable(.0022f,rubber,Soft,5,At(.33f*s*w,h-.02f,d+.001f),At(.26f*s*w,h+.003f,d+.002f),
                    At(.08f*s*w,top+.005f,d*.86f),At(.09f*s*w,top+.008f,d*.54f),At(.18f*s*w,top,d*.21f),
                    At(.36f*s*w,h+.022f,.001f),At(.31f*s*w,h-.006f,0));
            }
            Box(0,top+.006f,d*.52f,.018f,.009f,d*.67f,cell==1 ? web : dark,.002f);
            Box(0,top+.009f,d*.85f,.016f,.028f,.005f,dark,.001f);
            Box(0,top+.016f,d*.88f+.002f,.013f,.004f,.002f,cell==1 ? trim:edge,0);
            // Small drain grommet, inset at the toe of the pouch.
            Tube(At(0,.009f,d-.001f),At(0,.009f,d+.002f),.004f,steel,Metal,7);
            Tube(At(0,.009f,d+.002f),At(0,.009f,d+.0026f),.0021f,rubber,Soft,6);
        }

        void HarnessLidded(Vector3 anchor,Vector3 axis,float w,float h,float d,int cell)
        {
            var basis=Quaternion.Euler(axis);
            Vector3 At(float x,float y,float z)=>anchor+basis*V(x,y,z);
            void Box(float x,float y,float z,float sx,float sy,float sz,int tint,float bevel,int surface=Fabric)
            {
                B(At(x,y,z),V(sx,sy,sz),tint,close ? bevel:0,surface,axis);
            }
            HarnessBag(At(0,h*.48f,d*.5f-.001f),V(w,h,d+.006f),web,.062f,axis);
            Box(0,h*.665f,d-.001f,w-.011f,.04f,.011f,dark,.004f);
            Box(0,h*.95f,d*.5f,w-.002f,.028f,d+.004f,cloth,.012f);
            Box(0,h*.79f,d+.004f,w-.006f,.049f,.014f,cloth,.005f);
            Box(0,h*.51f,d+.012f,.025f,h-.018f,.006f,dark,.002f);
            Box(0,h*.57f,d+.018f,.035f,.037f,.014f,rubber,.004f,Hard);
            if(!close)return;
            Box(0,h*.56f,d+.025f,.020f,.018f,.004f,steel,.001f,Hard);
            Box(0,h*.56f,d+.028f,.013f,.011f,.003f,rubber,.001f,Soft);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*(w*.5f-.01f);
                Cable(.002f,edge,Fabric,5,At(x,.013f,d),At(s*w*.4f,h*.55f,d),At(x,h*.7f,d+.010f),
                    At(x,h*.92f,d+.01f),At(x,h*1.045f,d-.005f),At(x,h*1.05f,.007f));
                if(heavy)
                {
                    Box(.287f*s*w,h*.3f,d,.019f,.046f,.005f,cloth,0);
                    Box(.287f*s*w,h*.3f,d+.003f,.012f,.016f,.002f,dark,0);
                }
            }
            Box(0,h*.84f,d+.016f,.02f,.006f,.003f,cell==0 ? trim:edge,0);
        }

        void HarnessBadge()
        {
            float y=heavy ? 1.344f : fast ? 1.322f : 1.33f;
            float z=HarnessFace(0,y)+.008f;
            // Low profile administration pouch, or the commander's folded
            // navigation unit. A sewn diagonal unit mark remains legible at range.
            var axis=V(-14,0,0);
            var q=Quaternion.Euler(axis);
            Vector3 Center(float x,float dy,float dz)=>V(x,y,z)+q*V(0,dy,dz);
            float width=chief ? .136f : fast ? .093f : .116f;
            float height=chief ? .08f : .058f;
            if(chief || heavy)
                B(Center(0,-.007f,.004f),V(width+.031f,height+.017f,.026f),dark,.006f,Hard,axis);
            float d=chief || heavy ? .02f:.009f;
            B(Center(0,0,d-.005f),V(width,height,.011f),web,.004f,Fabric,axis);
            B(Center(0,0,d+.0005f),V(width-.008f,height-.008f,.004f),rubber,.001f,chief ? Hard : Fabric,axis);
            int badge=chief ? boneWhite:fast || heavy ? trim:edge;
            float start=fast ? -.017f:-.027f;
            for(int j=0;j<(chief ? 3 : 2);j++)
            {
                float x=start+.014f*j;
                B(Center(x,0,d+.004f),V(.0085f,.027f,.002f),badge,0,Paint,V(-14,0,-27));
            }
            B(Center(.021f,0,d+.004f),V(.023f,.0055f,.002f),chief?trim:edge,0,Paint,axis);
            if(!close)return;
            B(Center(.021f,-.009f,d+.004f),V(.023f,.002f,.002f),web,0,Paint,axis);
            B(Center(.021f,.009f,d+.004f),V(.023f,.002f,.002f),web,0,Paint,axis);
            if(chief || heavy)
            {
                for(int i=-1;i<=1;i+=2)
                {
                    float x=i*(width*.5f+.005f);
                    B(Center(x,0,d-.001f),V(.012f,.036f,.009f),steel,.002f,Metal,axis);
                    Tube(Center(x,-.01f,d),Center(x,-.01f,d+.005f),.004f,rubber,Soft,6);
                    Tube(Center(i*.009f,-height*.5f-.006f,.018f),Center(i*.046f,-height*.5f-.006f,.018f),.005f,steel,Metal,8);
                }
            }
        }

        void HarnessComms()
        {
            float x=heavy ? .154f : fast ? .132f : .142f;
            var radio=V(-x,1.185f,heavy ? .147f: .137f);
            var turn=V(0,-34,-6);
            var q=Quaternion.Euler(turn);
            Vector3 At(float dx,float dy,float dz) => radio + q*V(dx,dy,dz);
            B(radio,V(.061f,.168f,.046f),rubber,.007f,Hard,turn);
            HarnessBag(At(0,-.026f,0),V(.067f,.123f,.058f),cloth,.041f,turn);
            B(At(0,.031f,0),V(.072f,.018f,.059f),web,.003f,Fabric,turn);
            B(At(0,-.033f,.027f),V(.024f,.102f,.009f),web,.003f,Fabric,turn);
            Tube(At(-.017f,.083f,0),At(-.017f,.103f,0),.008f,steel,Metal);
            Tube(At(.015f,.081f,0),At(.015f,.097f,0),.009f,steel,Metal);
            var switchAt=V(-.098f,1.326f,HarnessFace(-.098f,1.326f)+.019f);
            var rot=V(-12,-18,-15);
            var button=Quaternion.Euler(rot);
            Vector3 Mic(float dx,float dy,float dz) => switchAt + button*V(dx,dy,dz);
            B(switchAt,V(.049f,.068f,.03f),rubber,.008f,Soft,rot);
            B(Mic(0,.002f,.014f),V(.039f,.046f,.009f),steel,.0035f,Hard,rot);
            // The handset lead doubles back under the strap instead of
            // crossing the pocket face. The upper radio jack carries a whip.
            Cable(.0034f,rubber,Soft,7,At(.015f,.097f,0),At(.015f,.116f,0),V(-x+.038f,1.3f,.182f),
                Mic(-.008f,-.043f,.001f),Mic(-.008f,-.027f,0));
            Cable(.0037f,dark,Soft,6,At(-.017f,.102f,0),At(-.017f,.155f,0),
                V(-.164f,1.37f,.121f),V(-.165f,1.438f,.077f),V(-.165f,1.461f,.062f));
            if(!close)return;
            for(int i=-2;i<=2;i++)
                B(Mic(0,i*.0065f,.018f),V(.031f-Mathf.Abs(i)*.004f,.0034f,.003f),rubber,0,Soft,rot);
            B(Mic(-.023f,.004f,-.002f),V(.007f,.031f,.024f),steel,.003f,Hard,rot);
            B(Mic(.006f,-.024f,.015f),V(.011f,.003f,.003f),trim,0,Paint,rot);
            B(At(0,.057f,.023f),V(.043f,.021f,.004f),steel,.001f,Metal,turn);
            B(At(0,.057f,.025f),V(.035f,.016f,.002f),0x252923,0,Glass,turn);
            for(int j=0;j<3;j++) B(At(.01f*(j-1),.072f,.024f),V(.006f,.006f,.003f),j==2?trim:edge,0,Soft,turn);
            Cable(.0024f,dark,Soft,5,At(-.017f,.03f,.032f),At(0,.087f,.024f),At(0,.088f,-.026f),At(.01f,.033f,-.03f));
            B(At(0,-.001f,.032f),V(.026f,.018f,.005f),dark,.002f,Hard,turn);
            Tube(At(-.017f,.1f,0),At(-.017f,.123f,0),.006f,rubber,Soft,7,.004f);
            Tube(Mic(-.008f,-.031f,0),Mic(-.008f,-.045f,0),.005f,steel,Soft,6);
            Cable(.0032f,rubber,Soft,6,Mic(.006f,.028f,0),Mic(.006f,.046f,0),V(-.094f,1.394f,.148f),
                V(-.098f,1.439f,.128f),V(-.102f,1.468f,.099f),V(-.119f,1.493f,.072f),V(-.121f,1.51f,.034f));
        }

        // Rounded gussets with a light pinch at each sewn end. A softened
        // superellipse keeps the pack flattened against the carrier plate.
        void HarnessBag(Vector3 center,Vector3 size,int tint,float swell,Vector3 rotation=default)
        {
            int n=close ? 20:12;
            float[] steps=close ? new[]{0,.035f,.094f,.19f,.31f,.43f,.55f,.68f,.79f,.89f,.953f,1} : new[]{0,.086f,.33f,.6f,.89f,1};
            var basis=Quaternion.Euler(rotation);
            int count=steps.Length;
            var rings=new Vector3[count,n];
            for(int row=0;row<count;row++)
            {
                float t=steps[row];
                float roll=1-.275f*(1-HarnessFade(0,.12f,t))-.164f*HarnessFade(.84f,1,t);
                float taper=1-.044f*HarnessFade(.19f,.88f,t);
                for(int i=0;i<n;i++)
                {
                    float a=2*Mathf.PI*i/n;
                    float u=Mathf.Sin(a),v=-Mathf.Cos(a);
                    float x=Mathf.Sign(u)*Mathf.Sqrt(Mathf.Abs(u));
                    float z=Mathf.Sign(v)*Mathf.Sqrt(Mathf.Abs(v));
                    // Soft compression folds at the sides, plus a slight slump
                    // above the reinforced lower gusset. Avoid mirroring folds
                    // across adjacent pockets on a magazine panel.
                    float phase=center.x*35f+x*1.7f;
                    float press=1+swell*(Mathf.Sin(12*t+phase)*.54f+Mathf.Cos(22*t-3*z+phase)*.47f);
                    float gusset=1-.064f*Mathf.Sin(t*Mathf.PI*2+.41f)*x*x;
                    var p=V(.5f*size.x*x*roll*taper*press,(t-.5f)*size.y,
                        .5f*size.z*z*roll*press*gusset);
                    rings[row,i]=center+basis*p;
                }
            }
            int start=points.Count;
            for(int row=0;row<count;row++)
            for(int i=0;i<n;i++)
            {
                var dx=rings[row,(i+1)%n]-rings[row,(i+n-1)%n];
                var dy=rings[Mathf.Min(row+1,count-1),i]-rings[Mathf.Max(0,row-1),i];
                var normal=Vector3.Cross(dy,dx).normalized;
                if(row==0 || row==count-1)
                    normal=(normal+basis*Vector3.up*(row==0 ? -1:1)).normalized;
                Point(rings[row,i],normal,tint,Fabric);
            }
            int high=start+(count-1)*n;
            for(int i=0;i<n;i++)
            {
                int k=(i+1)%n;
                for(int j=0;j<count-1;j++)
                {
                    int b=start+j*n;
                    Panel(b+i,b+i+n,b+k+n,b+k);
                }
                if(i>0 && i<n-1)
                {
                    Face(start,start+i,start+k);
                    Face(high,high+k,high+i);
                }
            }
        }
        void HarnessPack()
        {
            float w=fast ? .082f : heavy ? .134f : chief ? .104f : .114f;
            float h=fast ? .123f : heavy ? .166f : .151f;
            float d=heavy ? .115f : fast ? .068f : .092f;
            float y=fast ? 1.269f : 1.267f;
            float z=heavy ? -.171f : -.164f;
            float back=z-d;
            var baseAt=V(0,y,z-d*.5f);
            HarnessBag(baseAt,V(w*2,h*2,d),cloth,.047f);
            // A wide top grab handle, with the load carried into the side webbing.
            Vector3[] strap={V(-.059f,y+h-.044f,z-.025f),V(-.051f,y+h+.01f,z-.028f),
                V(-.036f,y+h+.032f,z-.034f),V(.036f,y+h+.032f,z-.034f),
                V(.051f,y+h+.01f,z-.028f),V(.059f,y+h-.044f,z-.025f)};
            Vector3[] normals={Vector3.left,Vector3.left,V(-.4f,.92f,0),V(.4f,.92f,0),Vector3.right,Vector3.right};
            HarnessStrip(strap, Vector3.forward*.013f,normals,.01f,dark,Fabric,rubber);
            float pocketW=w*.82f, pocketH=fast ? .063f : heavy ? .091f : .078f;
            float bottom=y-h+.023f;
            float pocketZ=back-(fast ? .018f:.032f);
            int bagTint=chief ? dark : web;
            HarnessBag(V(0,bottom+pocketH,(back+pocketZ)*.5f+.012f),V(2*pocketW,pocketH*2,back-pocketZ+.024f),bagTint,.057f);
            // The heavy support rig uses a separate upper flap over the radio
            // battery. The scout's bladder stays narrow and close to the spine.
            if(heavy || chief)
            {
                var lid=V(0,y+.086f,back-.009f);
                HarnessBag(lid,V(1.72f*w,heavy ? .116f : .095f,.058f),web,.022f);
                B(lid+V(0,.015f,-.031f),V(w*1.64f,.046f,.01f),cloth,.0045f);
                for(int s=-1;s<=1;s+=2)
                {
                    B(lid+V(s*w*.52f,0,-.036f),V(.022f,.076f,.008f),dark,.002f);
                    B(lid+V(s*w*.52f,-.011f,-.041f),V(.03f,.026f,.014f),steel,.004f,Hard);
                    if(close)B(lid+V(s*w*.52f,-.011f,-.048f),V(.019f,.013f,.004f),rubber,.001f,Hard);
                }
            }
            else
            {
                float top=y+h-.06f;
                B(V(0,top,back+.002f),V(w*1.38f,.052f,.019f),web,.007f);
                B(V(0,top,back-.009f),V(w,.037f,.007f),dark,.002f);
                for(int i=-1;i<=1;i+=2)
                    B(V(i*.012f,top,back-.013f),V(.011f,.022f,.002f),fast?trim:edge,0,Paint,V(0,0,-26));
            }
            for(int side=-1;side<=1;side+=2)
            {
                // Compression straps loop across the zipper track and tuck
                // behind the rear plate, with a buckle on the return path.
                var normal=new[]{V(side,0,0),V(side,0,0),V(.78f*side,0,-.62f),V(0,0,-1)};
                for(int i=0;i<2;i++)
                {
                    float level=y+(i==0?-.56f:.49f)*h;
                    float x=side*w;
                    var route=new[]{V(x*.91f,level,z+.011f),V(x,level,z-d*.56f),
                        V(x*.9f,level,z-d*.899f),V(x*.72f,level,back+.002f)};
                    HarnessStrip(route,Vector3.up*.012f,normal,.007f,dark);
                    B(V(x,level,z-d*.55f),V(.018f,.033f,.037f),steel,.004f,Hard);
                    if(close)
                    {
                        B(V(x+side*.009f,level,z-d*.55f),V(.005f,.022f,.026f),rubber,.001f,Hard);
                        B(V(x+side*.012f,level,z-d*.55f),V(.003f,.02f,.009f),web,0);
                    }
                }
                float cx=side*pocketW*.77f;
                B(V(cx,bottom+pocketH,pocketZ+.004f),V(.023f,pocketH*1.8f,.013f),cloth,.004f);
                if(close)
                {
                    Cable(.003f,dark,Fabric,6,V(cx,bottom+.006f,pocketZ+.009f),
                        V(side*pocketW*.965f,bottom+.02f,pocketZ+.007f),V(side*pocketW*.937f,bottom+1.72f*pocketH,pocketZ+.007f),
                        V(side*pocketW*.74f,bottom+1.99f*pocketH,pocketZ+.009f),V(0,bottom+2*pocketH,pocketZ+.009f));
                    for(int i=0;i<3;i++)
                    {
                        float py=bottom+pocketH*(.37f+.63f*i);
                        Tube(V(cx,py,pocketZ+.001f),V(cx,py,pocketZ-.005f),.006f,steel,Metal,7);
                        Tube(V(cx,py,pocketZ-.005f),V(cx,py,pocketZ-.006f),.003f,rubber,Soft,6);
                    }
                    float dz=side>0 ? -.009f:-.005f;
                    Cable(.0027f,rubber,Soft,6,V(cx,bottom+.37f*pocketH,pocketZ-.004f),
                        V(0,bottom+.68f*pocketH,pocketZ+dz),V(-cx,bottom+pocketH,pocketZ-.005f),
                        V(0,bottom+1.32f*pocketH,pocketZ+dz),V(cx,bottom+1.63f*pocketH,pocketZ-.005f));
                    float zip=z-d*.64f;
                    Cable(.004f,dark,Fabric,6,V(side*w*.94f,y-h*.83f,zip),V(side*w,y-h*.38f,zip),
                        V(side*w,y,zip),V(side*w*.96f,y+h*.73f,zip),V(side*w*.86f,y+h*.92f,zip),
                        V(side*w*.67f,y+h,zip),V(0,y+h,zip));
                }
            }
            if(close)
            {
                B(V(-.028f,bottom+2*pocketH,pocketZ+.008f),V(.022f,.011f,.011f),steel,.002f,Metal);
                Cable(.002f,dark,Soft,6,V(-.035f,bottom+2*pocketH,pocketZ+.007f),
                    V(-.052f,bottom+2*pocketH-.024f,pocketZ-.009f),V(-.041f,bottom+2*pocketH-.025f,pocketZ-.009f),
                    V(-.022f,bottom+2*pocketH,pocketZ+.007f));
                B(V(-.047f,bottom+2*pocketH-.025f,pocketZ-.011f),V(.018f,.01f,.006f),trim,.002f,Soft);
            }
            if(!fast)
            {
                float ax=w*.93f;
                Tube(V(ax,y+.044f,z-.039f),V(ax+.006f,y+h+.022f,z-.046f),.009f,rubber,Soft,7,.006f);
                Tube(V(ax+.006f,y+h+.021f,z-.046f),V(ax+.022f,y+h+(chief ? .231f : .156f),z-.083f),.004f,steel,Soft,7,.0027f);
                B(V(ax+.005f,y+h-.017f,z-.046f),V(.022f,.034f,.021f),dark,.004f);
            }
        }
    }
}

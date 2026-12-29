using UnityEngine;
using TacOps.AI;
using static UnityEngine.Mathf;

namespace TacOps.Editor
{
    internal sealed partial class OperatorKit
    {
        // Padded gloves sculpted in each weapon's contact frame. Keep the right hand
        // with its wrist when the AI lets go of the gun at death.
        void Gloves()
        {
            Transform gun=bones[joints["WeaponMount_R"]];
            Transform socket=bones[joints["LeftHandGripSocket"]];
            float reach=-gun.InverseTransformPoint(socket.position).y;
            foreach(bool support in new[]{false,true})
            {
                Bind(support?"Hand_L":"Hand_R");
                var hand=bones[rigid.boneIndex0];
                Quaternion basis=support?OperatorWardrobe.SupportBasis:Quaternion.Inverse(gun.rotation)*hand.rotation;
                var pivot=support?OperatorWardrobe.WristOffset(reach):gun.InverseTransformPoint(hand.position);
                var toModel=root.worldToLocalMatrix*hand.localToWorldMatrix*
                    Matrix4x4.TRS(pivot,basis,Vector3.one).inverse;
                int start=points.Count;
                int leather=fast?0x303538:0x36342f;
                int seam=fast?0x505459:0x514f43;
                int n=close?10:7;
                // Cross-sections along -Y, in millimetres. Z is the top rail.
                if(support && reach>.32f)
                {
                    // Broad handguard, cupped palm and fingers curled around the far edge.
                    LKLoft(Vector3.zero,Vector3.right,Vector3.forward,leather,Fabric,.83f,n,
                        (-85,-89,-57,32,33),(-58,-80,-43,36,38),(-39,-58,-38,39,32),
                        (-18,-42,-42,37,22),(16,-36,-44,35,19),(30,-31,-42,28,15),(39,-34,-42,16,9));
                    for(int j=0;j<4;j++){
                        float y=-28+j*20;
                        Finger(leather,10-j*.55f,V(-38,y,-46),V(-13,y,-39),V(8,y,-35),V(25,y,-30),
                            V(40,y,-21),V(50,y,-6),V(51,y,7-j*3));
                    }
                    Finger(leather,13,V(-70,32,-38),V(-62,17,-18),V(-56,2,4),V(-51,-22,14),V(-48,-38,19));
                }
                else
                {
                    float s=support?-1:1;
                    float z=support?(fast?-23:-10):-24;
                    float side=support?26:32;
                    var w=pivot*1000;
                    LKLoft(Vector3.zero,Vector3.right,Vector3.forward,leather,Fabric,.87f,n,
                        (-w.y-28,w.x+s*4,w.z-7,32,34),(-w.y,w.x,w.z,32,37),
                        (-46,s*(side+3),z+1,26,43),(-25,s*side,z,18,44),
                        (-4,s*side,z-1,14,43),(11,s*side,z,12,35),(18,s*side,z,6,26));
                    for(int j=0;j<4;j++){
                        float a=z+30-j*20;
                        float r=10.5f-j*.55f;
                        if(!support && j==0){
                            Finger(leather,10,V(33,19,8),V(32,-9,9),V(28,-30,10),V(21,-44,11),V(11,-48,9),V(6,-47,6));
                        }else{
                            float f=support?23:35;
                            Finger(leather,r,V(side*s,15,a),V(side*s,-6,a),V((side-4)*s,-f*.73f,a-1),
                                V(s*12,-f,a-1),V(-3*s,-f-2,a-2),V(-s*(15-j),-f+2,a-3),V(-s*(21-j),-f+9,a-4));
                        }
                        if(close){
                            var pos=V(s*(side+13),9,a)*.001f;
                            Tube(pos-Vector3.right*(s*.009f),pos+Vector3.right*(s*.002f),r*.00108f,rubber,Soft,10,r*.00077f);
                            Cable(.0014f,seam,Fabric,5,pos+V(-s*.002f,.013f,-.007f),pos+V(s*.003f,.011f,0),pos+V(-s*.002f,.012f,.007f));
                        }
                    }
                    if(support) Finger(leather,11,V(-39,52,z+9),V(-28,43,z+18),V(-11,30,z+21),
                         V(7,26,z+21),V(22,19,z+19),V(24,4,z+17));
                    else Finger(leather,12,V(18,65,-4),V(2,55,5),V(-17,42,10),V(-27,24,12),V(-29,6,12),V(-27,-9,11));
                    if(close) {
                        Cable(.002f,seam,Fabric,6,V(s*(side+18),39,z-24)*.001f,V(s*(side+19),24,z-14)*.001f,
                              V(s*(side+18),22,z+15)*.001f,V(s*(side+17),34,z+30)*.001f);
                    }
                }
                for(int i=start;i<points.Count;i++){
                    points[i]=toModel.MultiplyPoint3x4(points[i]);
                    normals[i]=toModel.MultiplyVector(normals[i]).normalized;
                    var p=points[i];detail[i]=new Vector4(p.x,p.y,p.z,detail[i].w);
                }
            }
        }
        void Finger(int tint,float radius,params Vector3[] path)
        {
            int n=close?9:6;
            Vector3 u=Vector3.up;
            for(int j=0;j<=path.Length;j++){
                int last=path.Length-1;
                var t=(path[Min(j+1,last)]-path[Min(last-1,Max(0,j-1))]).normalized;
                u=Vector3.ProjectOnPlane(u,t).normalized;
                if(u.sqrMagnitude<.1f)u=Vector3.Cross(t,Vector3.right).normalized;
                var v=Vector3.Cross(t,u);
                float cap=j>last?.96f:j==last?.44f:0;
                var center=(path[Min(j,last)]+t*radius*cap)*.001f;
                int start=points.Count;
                for(int i=0;i<n;i++){
                    float a=2*PI*i/n;
                    var d=u*Cos(a)+v*Sin(a);
                    Point(center+d*(radius*.001f*Sqrt(1-cap*cap)*(j==2?.96f:1)),(d+t*cap*2).normalized,tint,Fabric);
                    if(j>0){int x=start+i,y=start+(i+1)%n;Panel(x-n,y-n,y,x);}
                    if(j>last&&i>0&&i<n-1)Face(start,start+i,start+i+1);
                }
            }
        }
    }
}

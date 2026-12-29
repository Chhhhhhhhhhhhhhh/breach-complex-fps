using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using System;
using System.Collections.Generic;
using System.Linq;
using TacOps.AI;

namespace TacOps.Editor
{
    // All clothing is authored once in the rig's unscaled rest frame, in metres.
    // Baking stitches it into a single skinned draw. No procedural generation on spawn.
    internal sealed partial class OperatorKit
    {
        const int Fabric=0, Hard=1, Metal=2, Glass=3, Soft=4, Paint=5, Fatigues=6;
        const int rubber=0x232528, steel=0x474a4a, boneWhite=0xd9d3ba;
        readonly bool heavy,chief,fast,close;
        readonly int cloth,web,edge,dark,trim;
        readonly List<Vector3> points=new(), normals=new();
        readonly List<Vector4> detail=new();
        readonly List<Color32> colors=new();
        readonly List<BoneWeight> weights=new();
        readonly List<int> triangles=new();
        readonly Dictionary<string,int> joints=new();
        readonly List<Transform> bones=new();
        readonly Transform root;
        BoneWeight rigid;

        OperatorKit(Transform model,string role,bool fine)
        {
            root=model;
            heavy=role=="HeavyGunner";chief=role=="Commander";fast=role=="Rusher";close=fine;
            (cloth,web,edge,dark,trim)=role switch
            {
                "Rusher" => (0x394450,0x555f67,0x788087,0x22282e,0xca502c),
                "HeavyGunner" => (0x585c43,0x77765a,0x979073,0x303326,0xd59436),
                "Commander" => (0x3e4040,0x5e5d58,0x817c72,0x25262a,0x994639),
                _ => (0x87775b,0x70664d,0xb19e79,0x403e32,0xbe8848)
            };
            foreach(var t in model.GetComponentsInChildren<Transform>(true))
                if(!joints.ContainsKey(t.name)) {joints.Add(t.name,bones.Count);bones.Add(t);}
        }
        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
        void Bind(string name) => rigid=new BoneWeight{boneIndex0=joints[name],weight0=1};
        static Color32 Rgb(int hex)=>new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255);
        int Point(Vector3 p,Vector3 n,int tint,int kind)
        {
            int i=points.Count;
            points.Add(p); normals.Add(n);colors.Add(Rgb(tint));weights.Add(rigid);
            detail.Add(new Vector4(p.x,p.y,p.z,kind));return i;
        }
        void Face(int a,int b,int c)
        {
            triangles.Add(a);triangles.Add(b);triangles.Add(c);
        }
        void Panel(int a,int b,int c,int d)
        {
            Face(a,b,c);Face(a,c,d);
        }
        void Tri(Vector3 a,Vector3 b,Vector3 c,int tint,int kind=Fabric)
        {
            var n=Vector3.Cross(b-a,c-a).normalized;
            int i=Point(a,n,tint,kind);Point(b,n,tint,kind);Point(c,n,tint,kind);Face(i,i+1,i+2);
        }
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int tint,int kind=Fabric)
        {
            var n=Vector3.Cross(b-a,d-a).normalized;
            int i=Point(a,n,tint,kind);Point(b,n,tint,kind);Point(c,n,tint,kind);Point(d,n,tint,kind);
            Panel(i,i+1,i+2,i+3);
        }
        // Rounded corners share the same boundary positions on all six panels.
        void B(Vector3 center,Vector3 fullSize,int color,float radius=0,int surface=Fabric,Vector3 rotation=default)
        {
            var h=fullSize*.5f;
            // The padded edges of webbing and fasteners keep their rounded silhouette
            // at distance. Small stitches do not need a bevel on the low mesh.
            var min=Mathf.Min(h.x,Mathf.Min(h.y,h.z));
            bool padded=surface==Fabric||surface==Soft;
            float r=Mathf.Min(radius*(padded?1.36f:1.12f),min*.96f);
            if(!close && (r<.005f || fullSize.sqrMagnitude<.0049f)) r=0;
            int k=r<=.00001f?2:close && r>=.009f && fullSize.sqrMagnitude>.0072f?6:4;
            var g=h-Vector3.one*r;
            float Span(float half,int i){
                if(i==0)return -half;
                if(i==k-1)return half;
                float inner=half-r;
                float step=k==6&&(i==1||i==4)?r*.41421356f:0;
                return (i<k/2?-1:1)*(inner+step);
            }
            var q=Quaternion.Euler(rotation);
            for(int face=0;face<6;face++){
                int z=face/2,x=(z+1)%3,y=(z+2)%3;
                float side=face%2==0?1:-1;
                for(int v=0;v<k;v++)for(int u=0;u<k;u++){
                    Vector3 p=Vector3.zero;p[z]=h[z]*side;
                    p[x]=Span(h[x],u)*side;
                    p[y]=Span(h[y],v);
                    Vector3 n=Vector3.zero;n[z]=side;
                    if(k>2){
                        var f=Vector3.Max(-g,Vector3.Min(g,p));
                        n=(p-f).normalized;p=f+n*r;
                    }
                    int i=Point(center+q*p,q*n,color,surface);
                    if(u>0&&v>0)Panel(i-k-1,i-k,i,i-1);
                }
            }
        }
        void Tube(Vector3 a,Vector3 b,float radius,int color,int surface=Soft,int segments=8,float endRadius=-1)
        {
            if(endRadius<0)endRadius=radius;
            var axis=(b-a).normalized;
            if(axis.sqrMagnitude<.5f)return;
            var u=Vector3.Cross(axis,Mathf.Abs(axis.y)<.94f?Vector3.up:Vector3.right).normalized;
            var v=Vector3.Cross(axis,u);
            if(!close)segments=Mathf.Clamp(segments/2,5,14);
            int start=points.Count;
            for(int i=0;i<segments;i++){
                float t=2*Mathf.PI*i/segments;
                var d=u*Mathf.Cos(t)+v*Mathf.Sin(t);
                var n=(d*(b-a).magnitude+(radius-endRadius)*axis).normalized;
                Point(a+d*radius,n,color,surface);Point(b+d*endRadius,n,color,surface);
                Point(a+d*radius,-axis,color,surface);Point(b+d*endRadius,axis,color,surface);
            }
            for(int j=0;j<segments;j++){
                int i=start+j*4,t=start+((j+1)%segments)*4;
                Panel(i,t,t+1,i+1);
                if(j>0&&j<segments-1){Face(start+2,t+2,i+2);Face(start+3,i+3,t+3);}
            }
        }
        void Cable(float radius,int color,int surface,int segments,params Vector3[] path)
        {
            if(!close)segments=Mathf.Clamp(segments/2,4,8);
            var u=Vector3.zero;
            for(int j=0;j<path.Length;j++){
                var axis=(path[Mathf.Min(j+1,path.Length-1)]-path[Mathf.Max(j-1,0)]).normalized;
                u=Vector3.ProjectOnPlane(u,axis).normalized;
                if(u.sqrMagnitude<.5f)u=Vector3.Cross(axis,Mathf.Abs(axis.y)<.94f?Vector3.up:Vector3.right).normalized;
                var v=Vector3.Cross(axis,u);
                int start=points.Count;
                for(int i=0;i<segments;i++){
                    float t=2*Mathf.PI*i/segments;
                    var d=u*Mathf.Cos(t)+v*Mathf.Sin(t);
                    Point(path[j]+radius*d,d,color,surface);
                    if(j>0){int a=start+i,b=start+(i+1)%segments;Panel(a-segments,b-segments,b,a);}
                }
            }
        }
        void Band(Vector3 center,Vector3 fullSize,int color,int surface=Fabric,int segments=16,float topScale=1)
        {
            if(!close)segments=Mathf.Max(8,segments/2);
            var h=fullSize*.5f;
            int start=points.Count;
            for(int j=0;j<segments;j++){
                float t=Mathf.PI*2*j/segments;
                var d=V(Mathf.Sin(t)*h.x,0,Mathf.Cos(t)*h.z);
                var n=V(Mathf.Sin(t)*h.z,0,Mathf.Cos(t)*h.x).normalized;
                var a=center+d-Vector3.up*h.y;var b=center+d*topScale+Vector3.up*h.y;
                Point(a,n,color,surface);Point(b,n,color,surface);Point(a,Vector3.down,color,surface);Point(b,Vector3.up,color,surface);
            }
            for(int j=0;j<segments;j++){
                int a=start+j*4,b=start+(j+1)%segments*4;
                Panel(a,b,b+1,a+1);
                if(j>0&&j<segments-1){Face(start+2,b+2,a+2);Face(start+3,a+3,b+3);}
            }
        }
    }
}

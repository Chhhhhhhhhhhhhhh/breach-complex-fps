using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TacOps.Combat
{
    // One mesh per moving hinge, plus a stationary set. Shapes are authored
    // in metres so that a bevel stays the same width on a rail and a rivet.
    internal sealed class RangeHardware
    {
        readonly List<Vector3> vertices=new();
        readonly List<Vector3> normals=new();
        readonly List<Color32> paint=new();
        readonly List<Vector4> finish=new();
        readonly List<int> indices=new();
        static readonly Vector3[] Axis={ Vector3.right,Vector3.up,Vector3.forward };
        Matrix4x4 basis;
        Vector4 properties;
        Color32 dye;

        void Start(Transform root,Transform parent,Vector3 p,Material surface)
        {
            basis=root.worldToLocalMatrix*parent.localToWorldMatrix*Matrix4x4.Translate(p);
            var c=surface.GetColor("_BaseColor");
            dye=c;
            properties=new Vector4(surface.GetFloat("_Metallic"), surface.GetFloat("_Smoothness"),
                surface.GetColor("_EmissionColor").maxColorComponent/Mathf.Max(.001f,c.linear.maxColorComponent),0);
        }

        void Vertex(Vector3 p,Vector3 n)
        {
            vertices.Add(basis.MultiplyPoint3x4(p));
            normals.Add(basis.MultiplyVector(n).normalized);
            paint.Add(dye);
            finish.Add(properties);
        }

        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 normal,bool tri=false)
        {
            int i=vertices.Count;
            bool flip=Vector3.Dot(Vector3.Cross(b-a,c-a),normal)<0;
            Vertex(a,normal);
            Vertex(b,normal);
            Vertex(c,normal);
            indices.Add(i);
            indices.Add(i+(flip?2:1));
            indices.Add(i+(flip?1:2));
            if(tri)return;
            Vertex(d,normal);
            indices.Add(i);
            indices.Add(i+(flip?3:2));
            indices.Add(i+(flip?2:3));
        }

        internal void Box(Transform root,Transform parent,Vector3 p,Vector3 size,Material mat)
        {
            Start(root,parent,p,mat);
            float radius=Mathf.Min(.008f,Mathf.Min(size.x,Mathf.Min(size.y,size.z))*.135f);
            if (radius<.0016f) radius=0;
            Vector3 half=size*.5f-Vector3.one*radius;
            for (int i=0;i<3;i++)
            {
                int j=(i+1)%3,k=(i+2)%3;
                Vector3 u=Axis[j]*half[j],v=Axis[k]*half[k];
                for (int sign=-1;sign<=1;sign+=2)
                {
                    Vector3 n=Axis[i]*sign,center=n*(half[i]+radius);
                    Face(center-u-v,center+u-v,center+u+v,center-u+v,n);
                }
            }
            if(radius==0)return;
            properties.w=1;
            for(int i=0;i<3;i++)
            for(int a=-1;a<=1;a+=2)
            for(int b=-1;b<=1;b+=2)
            {
                int j=(i+1)%3,k=(i+2)%3;
                var u=Axis[j]*a;
                var v=Axis[k]*b;
                var mid=u*half[j]+v*half[k];
                var e=Axis[i]*half[i];
                Face(mid-e+u*radius,mid+e+u*radius,mid+e+v*radius,mid-e+v*radius,(u+v).normalized);
            }
            for(int a=-1;a<=1;a+=2)
            for(int b=-1;b<=1;b+=2)
            for(int c=-1;c<=1;c+=2)
            {
                var n=new Vector3(a,b,c);
                var point=Vector3.Scale(n,half);
                Face(point+Vector3.right*(a*radius),point+Vector3.up*(b*radius),
                    point+Vector3.forward*(c*radius),point,n.normalized,true);
            }
        }

        internal void Disc(Transform root,Transform parent,Vector3 p,float diameter,float depth,Material mat)
        {
            Start(root,parent,p,mat);
            int count=diameter<.04f?10:diameter<.13f?20:52;
            var back=Vector3.forward*(.5f*depth);
            var a=Vector3.right*(.5f*diameter);
            for(int i=1;i<=count;i++)
            {
                float theta=i*(Mathf.PI*2/count);
                var b=new Vector3(Mathf.Cos(theta),Mathf.Sin(theta),0)*(.5f*diameter);
                properties.w=0;
                Face(-back,a-back,b-back,default,Vector3.back,true);
                Face(back,a+back,b+back,default,Vector3.forward,true);
                properties.w=1;
                Face(a-back,b-back,b+back,a+back,(a+b).normalized);
                a=b;
            }
        }

        internal Mesh Create()
        {
            var mesh=new Mesh {name="Range hardware",indexFormat=vertices.Count>65534?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(paint);
            mesh.SetUVs(0,finish);
            mesh.SetTriangles(indices,0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}

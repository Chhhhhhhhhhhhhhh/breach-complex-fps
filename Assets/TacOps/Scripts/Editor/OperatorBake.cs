using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using TacOps.AI;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace TacOps.Editor
{
    internal sealed partial class OperatorKit
    {
        // Weld split UV seams before rounding the cloth. All copies of an edge
        // share one interpolated position and skin weights, even during a deep bend.
        void Tailor(SkinnedMeshRenderer skin)
        {
            var m=skin.sharedMesh;
            var pos=m.vertices;var ns=m.normals;var wt=m.boneWeights;var indices=m.triangles;
            var pose=root.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            int[] remap=skin.bones.Select(t=>joints[t.name]).ToArray();
            var ids=new int[pos.Length];
            var welded=new Dictionary<Vector3Int,int>();
            int uniform=chief?0x484644:heavy?0x575844:fast?0x424f58:0x686d50;
            for(int k=0;k<pos.Length;k++){
                Vector3 p=pose.MultiplyPoint3x4(pos[k]), n=pose.MultiplyVector(ns[k]).normalized;
                var key=Vector3Int.RoundToInt(p*100000);
                if(welded.TryGetValue(key,out int index)){
                    normals[index]+=n;
                    ids[k]=index;continue;
                }
                var w=wt[k];
                w.boneIndex0=remap[w.boneIndex0];w.boneIndex1=remap[w.boneIndex1];
                w.boneIndex2=remap[w.boneIndex2];w.boneIndex3=remap[w.boneIndex3];
                rigid=w;
                ids[k]=Point(p,n,uniform,Fatigues);
                welded.Add(key,ids[k]);
            }
            var adjacent=new HashSet<int>[points.Count];
            for(int i=0;i<adjacent.Length;i++)adjacent[i]=new HashSet<int>();
            for(int i=0;i<indices.Length;i+=3)for(int k=0;k<3;k++){
                int a=ids[indices[i+k]],b=ids[indices[i+(k+1)%3]];
                adjacent[a].Add(b);adjacent[b].Add(a);
            }
            var old=points.ToArray();
            for(int i=0;i<old.Length;i++){
                var avg=Vector3.zero;
                foreach(var k in adjacent[i])avg+=old[k];
                if(adjacent[i].Count>1)
                    points[i]+=Vector3.ClampMagnitude((avg/adjacent[i].Count-old[i])*.3f,.0065f);
                normals[i]=normals[i].normalized;
            }
            var edges=new Dictionary<(int,int),int>();
            int Mid(int a,int b){
                if(a>b)(a,b)=(b,a);
                if(edges.TryGetValue((a,b),out int id))return id;
                var d=points[b]-points[a];var n=normals[a];var v=normals[b];
                Vector3 curve=(Vector3.Dot(d,v)*v-Vector3.Dot(d,n)*n)*.125f;
                var p=(points[a]+points[b])*.5f+Vector3.ClampMagnitude(curve,.004f);
                var blend=new Dictionary<int,float>();
                void Add(int i,float f){if(f>0)blend[i]=blend.GetValueOrDefault(i)+f;}
                void Merge(BoneWeight w){
                    Add(w.boneIndex0,w.weight0);Add(w.boneIndex1,w.weight1);
                    Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);
                }
                Merge(weights[a]);Merge(weights[b]);
                var set=blend.OrderByDescending(pair=>pair.Value).Take(4).ToArray();
                float sum=set.Sum(pair=>pair.Value);Array.Resize(ref set,4);
                rigid=new BoneWeight{boneIndex0=set[0].Key,boneIndex1=set[1].Key,boneIndex2=set[2].Key,boneIndex3=set[3].Key,
                    weight0=set[0].Value/sum,weight1=set[1].Value/sum,weight2=set[2].Value/sum,weight3=set[3].Value/sum};
                id=Point(p,(n+v).normalized,uniform,Fatigues);
                edges.Add((a,b),id);return id;
            }
            for(int i=0;i<indices.Length;i+=3){
                int a=ids[indices[i]],b=ids[indices[i+1]],c=ids[indices[i+2]];
                if(a==b||b==c||a==c)continue;
                if(!close){Face(a,b,c);continue;}
                int ab=Mid(a,b),bc=Mid(b,c),ca=Mid(c,a);
                Face(a,ab,ca);Face(ab,b,bc);Face(bc,c,ca);Face(ab,bc,ca);
            }
            for(int i=0;i<points.Count;i++){
                var p=points[i];bool arm=Abs(p.x)>.28f && p.y>1.23f;
                float axis=arm?Abs(p.x):p.y;
                float pinch=Exp(-Pow((axis-.49f)/.114f,2))+.65f*Exp(-Pow((axis-.25f)/.10f,2));
                float f=112*axis+17*p.z+11*p.x;
                p+=normals[i]*((Sin(f)+.35f*Sin(1.8f*f+.8f))*.0038f*pinch);
                points[i]=p;detail[i]=new Vector4(p.x,p.y,p.z,Fatigues);
            }
            var smooth=new Vector3[points.Count];
            for(int i=0;i<triangles.Count;i+=3){
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                var n=Vector3.Cross(points[b]-points[a],points[c]-points[a]).normalized;
                smooth[a]+=n;smooth[b]+=n;smooth[c]+=n;
            }
            for(int i=0;i<smooth.Length;i++)if(smooth[i].sqrMagnitude>1e-7f)
                normals[i]=Vector3.Lerp(normals[i],smooth[i].normalized,.8f).normalized;
        }
        // Approximate contact shadows at bake time in the rest pose. Use a coarse
        // voxel field rather than dozens of material passes for the layered kit.
        void Shade()
        {
            const int pitch=208,row=208*pitch;
            var cells=new bool[row*88];
            int Index(Vector3 p)=>RoundToInt(p.x*90)+104+(RoundToInt(p.y*90)+9)*pitch+(RoundToInt(p.z*90)+46)*row;
            void Mark(Vector3 p){int n=Index(p);if((uint)n<cells.Length)cells[n]=true;}
            for(int i=0;i<triangles.Count;i+=3){
                var a=points[triangles[i]];var b=points[triangles[i+1]];var c=points[triangles[i+2]];
                int steps=Clamp(CeilToInt(Max((b-a).magnitude,(c-a).magnitude)*95),1,46);
                for(int j=0;j<=steps;j++)for(int k=0;k<=steps-j;k++)Mark(a+((b-a)*j+(c-a)*k)/steps);
            }
            var dirs=new List<Vector3>();
            for(int i=0;i<28;i++){
                float h=(i+.5f)/14f-1,r=Sqrt(1-h*h);
                dirs.Add(V(Cos(2.39996f*i)*r,h,Sin(2.39996f*i)*r));
            }
            float[] levels={.015f,.025f,.039f,.061f};
            for(int i=0;i<points.Count;i++){
                Vector3 n=normals[i],p=points[i]+.005f*n;
                float shade=0,total=0;
                foreach(var d in dirs){
                    float cosine=Vector3.Dot(d,n);
                    if(cosine<.15f)continue;
                    total+=cosine;
                    for(int k=0;k<levels.Length;k++){
                        int idx=Index(p+d*levels[k]);
                        if((uint)idx<cells.Length && cells[idx]){
                            shade+=cosine*(1-.18f*k);break;
                        }
                    }
                }
                var c=colors[i];c.a=(byte)RoundToInt(255*Clamp(1-.78f*shade/Max(total,.1f),.36f,1));colors[i]=c;
            }
        }
        Mesh Assemble(string role,out string[] jointNames)
        {
            var skins=root.GetComponentsInChildren<SkinnedMeshRenderer>();
            var gear=skins.First(r=>r.name.StartsWith("Gear_"));
            Tailor(skins.First(r=>r.name.StartsWith("Uniform_")));
            Gloves();
            Helmet();Carrier();LimbKit();
            Shade();

            var used=new HashSet<int>();
            foreach(var w in weights){
                used.Add(w.boneIndex0);
                if(w.weight1>0)used.Add(w.boneIndex1);
                if(w.weight2>0)used.Add(w.boneIndex2);
                if(w.weight3>0)used.Add(w.boneIndex3);
            }
            var selected=used.OrderBy(i=>i).ToArray();
            jointNames=selected.Select(i=>bones[i].name).ToArray();
            int[] map=new int[bones.Count];for(int i=0;i<selected.Length;i++)map[selected[i]]=i;
            var pose=gear.transform.worldToLocalMatrix*root.localToWorldMatrix;
            for(int i=0;i<points.Count;i++){
                points[i]=pose.MultiplyPoint3x4(points[i]);
                normals[i]=pose.MultiplyVector(normals[i]).normalized;
                var w=weights[i];w.boneIndex0=map[w.boneIndex0];w.boneIndex1=map[w.boneIndex1];
                w.boneIndex2=map[w.boneIndex2];w.boneIndex3=map[w.boneIndex3];weights[i]=w;
            }
            var mesh=new Mesh{name=role+(close?" detail":" distance"),indexFormat=points.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(points);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetUVs(0,detail);
            mesh.bindposes=selected.Select(i=>bones[i].worldToLocalMatrix*gear.transform.localToWorldMatrix).ToArray();
            mesh.boneWeights=weights.ToArray();
            mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();mesh.Optimize();
            Debug.Log($"[Operators] {mesh.name}  {mesh.vertexCount} vertices, {triangles.Count/3} triangles, {selected.Length} joints, {mesh.bounds.size}");
            return mesh;
        }

        // Tileable noise bands for woven nylon, finish grain and broad field camouflage.
        static Texture2D Mill()
        {
            const int N=512;
            var tex=new Texture2D(N,N,TextureFormat.RGBA32,true,true){name="Ripstop",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Repeat,anisoLevel=3};
            var pixels=new Color32[N*N];
            var random=new System.Random(163);
            var seed=new float[N*N];for(int i=0;i<seed.Length;i++)seed[i]=(float)random.NextDouble();
            float Noise(int x,int y,int step){
                int a=x/step*step,b=y/step*step,u=(a+step)%N,v=(b+step)%N;
                float fx=SmoothStep(0,1,(x-a)/(float)step),fy=SmoothStep(0,1,(y-b)/(float)step);
                return Lerp(Lerp(seed[a+N*b],seed[u+N*b],fx),Lerp(seed[a+N*v],seed[u+N*v],fx),fy);
            }
            for(int i=0;i<seed.Length;i++){
                int x=i%N,y=i/N;
                float pattern=Noise(x,y,64)*.42f+Noise(x,y,32)*.27f+Noise(x,y,16)*.16f+Noise(x,y,8)*.09f+Noise(x,y,4)*.06f;
                float stitch=.5f+.24f*Sin(x*PI*.5f)*Cos(y*PI*.5f)+.35f*(seed[i]-.5f);
                if(x%32<2 || y%32<2)stitch+=.12f;
                pixels[i]=new Color(pattern,Noise(x,y,8)*.6f+.4f*seed[i],stitch,seed[i]);
            }
            tex.SetPixels32(pixels);tex.Apply(true);return tex;
        }

        const string Output="Assets/Resources/Encore/Operators.asset";
        [MenuItem("TacOps/Characters/Rebuild operator clothing")]
        public static void Bake()
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/TacOps/Shaders/Operator.shader");
            if(!shader || ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("Check operator shader");
            var bank=AssetDatabase.LoadAssetAtPath<OperatorWardrobe>(Output);
            if(!bank){
                bank=ScriptableObject.CreateInstance<OperatorWardrobe>();
                AssetDatabase.CreateAsset(bank,Output);
            }
            var old=AssetDatabase.LoadAllAssetsAtPath(Output).Where(o=>o!=bank).ToList();
            var list=new List<OperatorWardrobe.Outfit>();
            foreach(var role in new[]{"Rifleman","Rusher","HeavyGunner","Commander"}){
                var p=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TacOps/Prefabs/Enemies/PF_Enemy_"+role+".prefab");
                var model=p.transform.Find("Model");
                var near=new OperatorKit(model,role,true).Assemble(role,out var names);
                var far=new OperatorKit(model,role,false).Assemble(role,out var names2);
                if(!names.SequenceEqual(names2))throw new InvalidOperationException("Joint mismatch "+role+": "+string.Join(" ",names.Except(names2)));
                var trim=new OperatorKit(model,role,true).Fittings(role);
                list.Add(new OperatorWardrobe.Outfit{model=role,near=near,far=far,fieldWeapon=trim,joints=names});
            }
            var weave=Mill();
            var mat=new Material(shader){name="Field layers",enableInstancing=false};
            mat.SetTexture("_Weave",weave);
            AssetDatabase.AddObjectToAsset(weave,bank);AssetDatabase.AddObjectToAsset(mat,bank);
            foreach(var item in list){AssetDatabase.AddObjectToAsset(item.near,bank);AssetDatabase.AddObjectToAsset(item.far,bank);AssetDatabase.AddObjectToAsset(item.fieldWeapon,bank);}
            bank.surface=mat;bank.outfits=list.ToArray();
            foreach(var obj in old)AssetDatabase.RemoveObjectFromAsset(obj);
            EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(Output,ImportAssetOptions.ForceSynchronousImport);
        }
    }
}

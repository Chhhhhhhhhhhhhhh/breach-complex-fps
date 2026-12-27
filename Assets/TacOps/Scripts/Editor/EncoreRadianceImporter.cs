using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using TacOps.Core;
using Object=UnityEngine.Object;

namespace TacOps.Editor
{
    [ScriptedImporter(1,"iklight")]
    public sealed class EncoreRadianceImporter : ScriptedImporter
    {
        const int Magic=0x314c4b49;
        const int Side=256;

        public override void OnImportAsset(AssetImportContext ctx)
        {
            using var stream=new BinaryReader(File.OpenRead(ctx.assetPath));
            if(stream.ReadInt32()!=Magic)throw new InvalidDataException("Invalid probe data.");
            int count=stream.ReadInt32();
            if(count<1||count>EncoreRadiance.Capacity)throw new InvalidDataException("Invalid local light count.");
            var data=ScriptableObject.CreateInstance<EncoreRadiance>();
            data.name=Path.GetFileNameWithoutExtension(ctx.assetPath);
            data.centers=new Vector4[EncoreRadiance.Capacity];
            data.halfSizes=new Vector4[EncoreRadiance.Capacity];
            data.faces=new Texture2DArray(Side,Side,count*6,TextureFormat.RGBA32,true,true)
            {
                name=data.name+" local radiance",
                filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp,
                anisoLevel=1
            };
            for(int i=0;i<count;i++)
            {
                Vector4 Read()=>new Vector4(stream.ReadSingle(),stream.ReadSingle(),stream.ReadSingle(),stream.ReadSingle());
                data.centers[i]=Read();data.halfSizes[i]=Read();
                for(int j=0;j<6;j++)
                {
                    var bytes=stream.ReadBytes(3*Side*Side);
                    if(bytes.Length!=3*Side*Side)throw new EndOfStreamException();
                    var colours=new Color32[Side*Side];
                    for(int k=0;k<colours.Length;k++)colours[k]=new Color32(bytes[k*3],bytes[k*3+1],bytes[k*3+2],255);
                    data.faces.SetPixels32(colours,i*6+j,0);
                }
            }
            if(stream.BaseStream.Position!=stream.BaseStream.Length)throw new InvalidDataException("Invalid probe tail.");
            data.faces.Apply(true,true);
            ctx.AddObjectToAsset("Store",data);
            ctx.AddObjectToAsset("Local",data.faces);
            ctx.SetMainObject(data);
        }

        public static void Capture(string code,Camera eye,EncoreSurvey survey)
        {
            var volumes=survey.markers.Where(p=>p.name=="Probe").ToArray();
            if(volumes.Length==0)return;
            if(volumes.Length>EncoreRadiance.Capacity)throw new InvalidDataException("Too many reflection volumes.");
            string staging="QA/maps/Site"+code+".iklight";
            string asset="Assets/Resources/Encore/Site"+code+".iklight";
            var rt=RenderTexture.GetTemporary(Side,Side,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var tex=new Texture2D(Side,Side,TextureFormat.RGBAHalf,false,true);
            var targets=new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
            var saved=eye.transform.rotation;
            var at=eye.transform.position;
            var prev=RenderTexture.active;
            var props=eye.GetUniversalAdditionalCameraData();
            bool post=props.renderPostProcessing;
            float fov=eye.fieldOfView;
            try
            {
                EncoreRadiance.Disable();
                Shader.SetGlobalVector("_EncoreMirrorPlane",Vector4.zero);
                eye.fieldOfView=2*Mathf.Atan(EncoreRadiance.Overscan)*Mathf.Rad2Deg;
                eye.aspect=1;eye.targetTexture=rt;props.renderPostProcessing=false;
                using var writer=new BinaryWriter(File.Create(staging));
                writer.Write(Magic);writer.Write(volumes.Length);
                byte[] bytes=new byte[Side*Side*3];
                byte Pack(float c)=>(byte)Mathf.Clamp(Mathf.Pow(Mathf.Max(0,c)/18f,1f/3f)*255f+.5f,0,255);
                foreach(var box in volumes)
                {
                    Vector3 x=box.Rot*Vector3.right;
                    if(Mathf.Abs(x.y)>.0001||box.Size.x<=0||box.Size.y<=0||box.Size.z<=0)
                        throw new InvalidDataException("Volumes support a yaw rotation only.");
                    eye.transform.position=box.Pos;
                    void Store(Vector3 v,float turn)
                    {
                        writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);writer.Write(turn);
                    }
                    Store(box.Pos,x.x);Store(box.Size*.5f,x.z);
                    for(int k=0;k<6;k++)
                    {
                        Vector3 up=k==2?Vector3.back:k==3?Vector3.forward:Vector3.up;
                        eye.transform.rotation=Quaternion.LookRotation(targets[k],up);
                        eye.Render();
                        RenderTexture.active=rt;
                        tex.ReadPixels(new Rect(0,0,Side,Side),0,0,false);
                        var pixels=tex.GetPixels();
                        for(int p=0;p<pixels.Length;p++)
                        {
                            var c=pixels[p];
                            bytes[p*3]=Pack(c.r);bytes[p*3+1]=Pack(c.g);bytes[p*3+2]=Pack(c.b);
                        }
                        writer.Write(bytes);
                    }
                }
            }
            finally
            {
                eye.targetTexture=null;
                eye.ResetAspect();
                eye.fieldOfView=fov;
                eye.transform.SetPositionAndRotation(at,saved);
                props.renderPostProcessing=post;
                RenderTexture.active=prev;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(tex);
            }
            File.Copy(staging,asset,true);
            AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
            EncoreRadiance.Set(int.Parse(code),2,0);
            Debug.Log($"[Maps] {code} captured {volumes.Length} local reflection volumes.");
        }
    }
}

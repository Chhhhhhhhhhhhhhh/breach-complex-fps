using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using TacOps.Weapons;
using TacOps.Contracts;

namespace TacOps.Editor
{
    public static class WorkshopPortraits
    {
        const string OutDir="Assets/Resources/TacticalFPS/Workshop/";
        [MenuItem("TacOps/Weapons/Render workshop fittings")]
        public static void Render()
        {
            Directory.CreateDirectory(OutDir);
            var root=new GameObject("Fittings");
            var cam=root.AddComponent<Camera>();
            cam.enabled=false;
            cam.orthographic=true;
            cam.cullingMask=1<<30;
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.045f,.06f,.07f,0f);
            cam.nearClipPlane=.02f;cam.farClipPlane=4f;
            var rt=RenderTexture.GetTemporary(384,240,24,RenderTextureFormat.ARGB32);
            var previous=RenderTexture.active;
            using var finish=new TacOps.UI.WorkshopFinish();
            var tex=new Texture2D(384,240,TextureFormat.RGBA32,false);
            cam.targetTexture=rt;cam.aspect=1.6f;
            Vector3 origin=new Vector3(80,80,80);
            var key=new GameObject("Key").AddComponent<Light>();
            key.type=LightType.Directional;key.intensity=2.65f;
            key.transform.rotation=Quaternion.LookRotation(new Vector3(.65f,-1,.6f));key.cullingMask=1<<30;
            var rim=new GameObject("Edge").AddComponent<Light>();
            rim.type=LightType.Point;rim.transform.position=origin+new Vector3(.5f,.25f,.15f);rim.color=new Color(.58f,.8f,1);rim.intensity=1.6f;rim.range=4;rim.cullingMask=1<<30;
            void Part(string name,int slot, WeaponId id, OpticAttachment optic=OpticAttachment.Default, MuzzleAttachment muzzle=MuzzleAttachment.Standard,UnderbarrelAttachment under=UnderbarrelAttachment.None)
            {
                var tpl=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/TacticalFPS/Display/"+id+".prefab");
                var model=Object.Instantiate(tpl,origin,Quaternion.identity);
                try{
                    var cfg=WeaponAttachmentConfig.DefaultFor(id);cfg.Optic=optic;cfg.Muzzle=muzzle;
                    cfg.Underbarrel=slot==2?under:UnderbarrelAttachment.None;
                    cfg.SideRail=slot==3?under:UnderbarrelAttachment.None;
                    ProceduralWeaponRig.ApplyAttachmentsToPreviewModel(model,id,in cfg,ReticleColorOption.Crimson);
                    var target=slot==0?(optic==OpticAttachment.IronSights?"TacticalIron":"TacOps_CustomOpticIdentity"):slot==1?"TacOps_Attach_Muzzle":slot==2?"TacOps_Attach_Underbarrel":"TacOps_Attach_SideRail";
                    var piece=model.GetComponentsInChildren<Transform>(true).First(t=>t.name==target);
                    foreach(var t in model.GetComponentsInChildren<Transform>(true))t.gameObject.layer=t.IsChildOf(piece)?30:29;
                    finish.Apply(model);
                    var parts=piece.GetComponentsInChildren<Renderer>().Where(r=>r.enabled&&!r.name.Contains("Reticle")).ToArray();
                    if(parts.Length==0)throw new InvalidDataException("no renderers "+name);
                    if(name=="Iron") {
                        var first=parts.OrderBy(r=>r.bounds.center.z).First();
                        foreach(var r in parts)if(Mathf.Abs(first.bounds.center.z-r.bounds.center.z)>.07f)r.enabled=false;
                        parts=parts.Where(r=>r.enabled).ToArray();
                    }
                    var b=parts[0].bounds;
                    foreach(var r in parts)b.Encapsulate(r.bounds);
                    if(name=="DMCO")b=new Bounds(piece.TransformPoint(0,.034f,.002f),new Vector3(.062f,.078f,.17f));
                    // Look across and slightly down the rail. The muzzle faces left like the live preview.
                    Vector3 dir=new Vector3(1,-.34f,-.43f).normalized;
                    cam.transform.SetPositionAndRotation(b.center-dir*1.7f,Quaternion.LookRotation(dir,Vector3.up));
                    var h=cam.transform.up;var w=cam.transform.right;
                    float Span(Vector3 a)=>Vector3.Dot(b.extents,new Vector3(Mathf.Abs(a.x),Mathf.Abs(a.y),Mathf.Abs(a.z)));
                    cam.orthographicSize=Mathf.Max(.009f,Mathf.Max(Span(h),Span(w)/cam.aspect))*1.03f;
                    cam.Render();RenderTexture.active=rt;
                    tex.ReadPixels(new Rect(0,0,384,240),0,0);tex.Apply();
                    File.WriteAllBytes(OutDir+name+".png",tex.EncodeToPNG());
                }finally{Object.DestroyImmediate(model);}
            }
            try{
                var ar=WeaponId.M4A1;
                Part("Iron",0,WeaponId.MP7,OpticAttachment.IronSights);
                Part("Micro",0,ar,OpticAttachment.MicroReflex);
                Part("Reflex",0,WeaponId.M1911,OpticAttachment.MicroReflex);
                Part("Holo",0,ar,OpticAttachment.TacticalHolo);
                Part("Dual",0,ar,OpticAttachment.Dual);
                Part("DMCO",0,WeaponId.SR7);
                Part("Phantom",0,WeaponId.SR7,OpticAttachment.Phantom);
                Part("Twin",0,WeaponId.Oryx,OpticAttachment.Dual);
                Part("TR15",1,ar,muzzle:MuzzleAttachment.Suppressor);
                Part("MCS",1,WeaponId.MP7,muzzle:MuzzleAttachment.Suppressor);
                Part("Brake",1,ar,muzzle:MuzzleAttachment.Compensator);
                foreach(var part in new[]{UnderbarrelAttachment.VerticalGrip,UnderbarrelAttachment.Angled,UnderbarrelAttachment.Zetco})
                    Part(part.ToString(),2,ar,under:part);
                foreach(var part in new[]{UnderbarrelAttachment.TacticalLaser,UnderbarrelAttachment.Flashlight})
                    Part(part.ToString(),3,ar,under:part);
            }finally{
                cam.targetTexture=null;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(tex);Object.DestroyImmediate(root);Object.DestroyImmediate(key.gameObject);Object.DestroyImmediate(rim.gameObject);
            }
            AssetDatabase.Refresh();
            foreach(var file in Directory.GetFiles(OutDir,"*.png")){
                var im=(TextureImporter)AssetImporter.GetAtPath(file.Replace('\\','/'));
                im.alphaIsTransparency=true;im.mipmapEnabled=true;im.textureCompression=TextureImporterCompression.CompressedHQ;
                im.SaveAndReimport();
            }
        }
    }
}

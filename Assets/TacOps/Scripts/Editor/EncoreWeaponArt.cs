using UnityEditor;
using UnityEngine;
using System.IO;
using System.Linq;
using TacOps.Contracts;
using TacOps.Weapons;
namespace TacOps.Editor
{
    public static class EncoreWeaponArt
    {
        [MenuItem("TacOps/Weapons/Render arsenal portraits")]
        public static void Render()
        {
            const string folder = "Assets/Resources/Arsenal/";
            Directory.CreateDirectory(folder);
            var stage = new GameObject("Portrait");
            var cam = stage.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.03f,.05f,.06f,0);
            cam.orthographic = true;
            cam.nearClipPlane = .01f; cam.farClipPlane = 4f; cam.cullingMask = 1<<30;
            var pos = new Vector3(300f,300f,300f);
            var light = new GameObject("Key").AddComponent<Light>();
            light.transform.SetParent(stage.transform,false);
            light.type=LightType.Directional;
            light.transform.rotation=Quaternion.LookRotation(new Vector3(.7f,-1f,.5f));
            light.intensity=2.2f;
            light.cullingMask = 1<<30;
            var rt = RenderTexture.GetTemporary(1024,320,24,RenderTextureFormat.ARGB32);
            var old=RenderTexture.active;
            var read=new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);
            cam.targetTexture=rt;
            cam.aspect=(float)rt.width/rt.height;
            try
            {
                foreach(WeaponId id in new WeaponId[]{WeaponId.M4A1,WeaponId.KR76,WeaponId.MG55,WeaponId.M870,WeaponId.SR7,WeaponId.MP7,WeaponId.M1911,WeaponId.HC50,WeaponId.Chigurh,WeaponId.Oryx})
                {
                    var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/TacticalFPS/Display/"+id+".prefab"),pos,Quaternion.identity);
                    try
                    {
                        foreach(var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
                        var renderers=model.GetComponentsInChildren<Renderer>();
                        var b=renderers[0].bounds;
                        foreach(var r in renderers)b.Encapsulate(r.bounds);
                        cam.transform.position=b.center-Vector3.right*2f;
                        cam.transform.rotation=Quaternion.LookRotation(Vector3.right,Vector3.up);
                        cam.orthographicSize=Mathf.Max(b.extents.z/cam.aspect,b.extents.y)*1.08f;
                        cam.Render();
                        RenderTexture.active=rt;
                        read.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);read.Apply();
                        File.WriteAllBytes(folder+id+".png",read.EncodeToPNG());
                        Debug.Log($"[Portrait] {id} {b.size}");
                    }
                    finally {Object.DestroyImmediate(model);}
                }
            }
            finally
            {
                cam.targetTexture=null;
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(read);Object.DestroyImmediate(stage);
            }
            AssetDatabase.Refresh();
        }
        public static void Rebuild()
        {
            TacticalViewmodelBuilder.BuildAdditionalModels();
            Render();
        }
    }
}

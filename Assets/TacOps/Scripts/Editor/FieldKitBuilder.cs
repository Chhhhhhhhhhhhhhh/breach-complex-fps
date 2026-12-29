using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using TacOps.Weapons;
using Object=UnityEngine.Object;

namespace TacOps.Editor
{
    public static class FieldKitBuilder
    {
        const string In="Assets/KINEMATION/TacticalShooterPack/";
        const string Out="Assets/Resources/TacticalFPS/";
        public static void Bake()
        {
            Directory.CreateDirectory(Out+"Rails");
            foreach(string name in new[]{"Grips/TR15_Grip","Grips/AngledForegrip","Grips/Zetco_MountedGrip",
                "Muzzle/TR15_Suppressor","Muzzle/MCS_Suppressor","Sights/MicroRedDot_Canted","Sights/Phantom_TAC","Underbarrel/LS3_Flashlight"})
            {
                string part=Path.GetFileName(name);
                var source=AssetDatabase.LoadAssetAtPath<GameObject>(In+"Prefabs/Attachments/"+Path.GetDirectoryName(name)+"/A_"+part+".prefab");
                if(!source)throw new InvalidDataException(name);
                var obj=Object.Instantiate(source);
                try
                {
                    obj.name=part;
                    obj.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                    foreach(var t in obj.GetComponentsInChildren<Transform>(true))
                        GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
                    foreach(var a in obj.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
                    if(name.StartsWith("Grips/")) Grip(obj,part);
                    if(part=="LS3_Flashlight")
                    {
                        var lamp=obj.GetComponentInChildren<Light>(true);
                        lamp.enabled=false;lamp.type=LightType.Spot;
                        lamp.intensity=39f;lamp.range=32f;lamp.innerSpotAngle=18;lamp.spotAngle=38;
                        lamp.color=new Color(.91f,.968f,1);
                        lamp.shadows=LightShadows.None;
                    }
                    if(part=="MicroRedDot_Canted")
                    {
                        var lens=AssetDatabase.LoadAssetAtPath<Material>("Assets/TacOps/Materials/Weapons/Mat_Wpn_OpticGlass.mat");
                        var p=obj.transform.Find("Reticle");
                        if(p.GetComponent<Renderer>()) Object.DestroyImmediate(p.GetComponent<Renderer>());
                        if(p.GetComponent<MeshFilter>()) Object.DestroyImmediate(p.GetComponent<MeshFilter>());
                        foreach(var r in obj.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            var m=r.sharedMaterials;
                            if(m.Length==2){m[1]=lens;r.sharedMaterials=m;}
                            r.name="AuxiliaryHousing";
                        }
                    }
                    if(part=="Phantom_TAC")
                    {
                        var optical=AssetDatabase.LoadAssetAtPath<GameObject>(Out+"Sights/DMCO.prefab").transform.Find("SR7_PiP_Lens");
                        var p=obj.GetComponentsInChildren<Transform>(true).First(t=>t.name=="Lens");
                        p.SetParent(obj.transform,true);
                        p.name=optical.name;
                        // Seat the PiP surface just outside the opaque rear cap, clear of the rim.
                        p.localPosition=new Vector3(0,.0358f,-.1742f);
                        p.localRotation=optical.localRotation;
                        var mesh=optical.GetComponent<MeshFilter>().sharedMesh;
                        p.GetComponent<MeshFilter>().sharedMesh=mesh;
                        p.localScale=Vector3.one*(.0352f/Mathf.Max(.001f,mesh.bounds.size.x));
                        p.GetComponent<Renderer>().sharedMaterial=optical.GetComponent<Renderer>().sharedMaterial;
                    }
                    foreach(var r in obj.GetComponentsInChildren<Renderer>(true))
                        if(r.sharedMaterials.Any(m=>!m||!m.shader||m.shader.name.Contains("ErrorShader")))
                            throw new InvalidDataException("Failed material "+name+" "+r.name);
                    if(!PrefabUtility.SaveAsPrefabAsset(obj,Out+"Rails/"+part+".prefab"))throw new InvalidDataException(part);
                }
                finally{Object.DestroyImmediate(obj);}
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[PackWork] 8 rail modules baked");
        }
        static void Grip(GameObject root,string name)
        {
            string path=name switch{
                "AngledForegrip"=>"TR15/Character/A_FP_TR15_Idle_Pose_Non_Grip.FBX",
                "TR15_Grip"=>"TR15/Character/A_FP_TR15_Idle_Pose_Grip.FBX",
                _=>"General/Character/A_FP_VerticalGrip.FBX"
            };
            var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(In+"Animations/"+path);
            var vm=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Out+"M4A1.prefab"));
            try
            {
                var arms=vm.GetComponent<TacticalViewmodel>().operatorRoot;
                clip.SampleAnimation(arms,0);
                var hand=arms.GetComponentsInChildren<Transform>(true).First(t=>t.name=="hand_l");
                var digits=hand.GetComponentsInChildren<Transform>(true).Where(t=>t!=hand).ToArray();
                var contact=root.AddComponent<RailContact>();
                contact.palm=root.GetComponentsInChildren<Transform>(true).First(t=>t.name=="LeftHand");
                contact.fingers=digits.Select(t=>t.name).ToArray();
                contact.pose=digits.Select(t=>t.localRotation).ToArray();
                if(!contact.palm||digits.Length<12)throw new InvalidDataException(name);
                var anchor=vm.GetComponentsInChildren<Transform>(true).First(t=>t.name=="Receiver");
                // The Zetco target is parented to a rotated FBX mesh. Orient the
                // actual wrist using the sampled vertical grip and the mount's cant.
                if(name=="Zetco_MountedGrip")
                    contact.palm.rotation=root.transform.rotation*Quaternion.AngleAxis(-45,Vector3.forward)
                        *Quaternion.Inverse(anchor.rotation)*hand.rotation;
            }
            finally{Object.DestroyImmediate(vm);}
        }
    }
}

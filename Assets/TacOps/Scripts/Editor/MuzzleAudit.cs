using System;
using System.Reflection;
using TacOps.Contracts;
using TacOps.VFX;
using UnityEngine;

namespace TacOps.Editor
{
    // Execute TacOps.Editor.MuzzleAudit.Check. No saved scene or player preferences are changed.
    public static class MuzzleAudit
    {
        public static void Check()
        {
            int count=0;
            void Require(bool ok,string name)
            {
                if (!ok) throw new InvalidOperationException("[Muzzle] "+name);
                count++;
            }
            var type=typeof(TacOpsVfxManager);
            var entry=BindingFlags.NonPublic|BindingFlags.Static;
            var shader=Resources.Load<Shader>("Encore/BarrelWake");
            Require(shader && !UnityEditor.ShaderUtil.ShaderHasError(shader),"thermal material");
            var intensity=type.GetMethod("WakeIntensity",entry);
            float Wake(float heat,float ads,float elapsed) =>
                (float)intensity.Invoke(null,new object[]{heat,ads,elapsed});
            Require(Wake(.19f,0f,.1f)==0,"no cold shimmer");
            Require(Wake(1,0,.1f)>.95f,"hot shimmer");
            Require(Wake(1,1,.1f)==0,"clear sight line");
            Require(Wake(1,0,1f)==0,"shimmer expired");
            var meshFactory=type.GetMethod("CaseMesh",entry);
            foreach (bool hull in new[]{false,true})
            {
                var m=(Mesh)meshFactory.Invoke(null,new object[]{hull?1f:.68f,hull});
                try
                {
                    Require(m.subMeshCount==(hull?2:1) && m.triangles.Length==720,"shell topology");
                    Require(m.bounds.size.z>.999f && m.bounds.size.x>1.99f,"shell scale");
                }
                finally { UnityEngine.Object.DestroyImmediate(m); }
            }

            var body=type.GetNestedType("ShellCasingItem",BindingFlags.NonPublic);
            var step=type.GetMethod("StepCase",entry);
            var surface=new GameObject("Case test slope") {layer=TacOpsLayers.Environment};
            var shell=new GameObject("Test case");
            try
            {
                surface.transform.SetPositionAndRotation(new Vector3(265,-.1f,265),Quaternion.Euler(0,0,6));
                surface.AddComponent<BoxCollider>().size=new Vector3(28,.2f,28);
                Physics.SyncTransforms();
                foreach(int fps in new[]{30,60,144,240})
                foreach(bool hull in new[]{false,true})
                {
                    var sample=Activator.CreateInstance(body,true);
                    void Set(string name,object value) => body.GetField(name).SetValue(sample,value);
                    Set("Root",shell);
                    Set("Hull",hull);
                    float radius=hull?.0098f:.0048f;
                    Set("Radius",radius);
                    Set("Velocity",new Vector3(2.63f,1.73f,.83f));
                    Set("AngularVelocity",new Vector3(930,-615,840));
                    shell.transform.SetPositionAndRotation(new Vector3(265,1.37f,265),Quaternion.identity);
                    bool rest=false;
                    for(int i=0;i<fps*2 && !rest;i++)
                    {
                        step.Invoke(null,new object[]{sample,1f/fps});
                        rest=(bool)body.GetField("IsResting").GetValue(sample);
                    }
                    string id=$"{fps} fps hull={hull}";
                    Require(rest && (int)body.GetField("BounceCount").GetValue(sample)>=2,"settling "+id);
                    Require(Mathf.Abs(Vector3.Dot(shell.transform.forward,surface.transform.up))<.01f,"orientation "+id);
                    float height=surface.transform.InverseTransformPoint(shell.transform.position).y-.1f;
                    Require(Mathf.Abs(height-radius)<.0015f,"slope contact "+id);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shell);
                UnityEngine.Object.DestroyImmediate(surface);
            }
            Debug.Log($"[Muzzle] {count} checks passed");
        }
    }
}

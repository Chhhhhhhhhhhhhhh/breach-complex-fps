using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using TacOps.UI;
using TacOps.Contracts;

namespace TacOps.Editor
{
    public static class CrestCheck
    {
        const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
        static void Check(bool ok, string label)
        {
            if(!ok) throw new InvalidOperationException(label);
            Debug.Log("[Crest] PASS "+label);
        }
        // Run in the Unity Editor with -executeMethod TacOps.Editor.CrestCheck.Run.
        public static void Run()
        {
            var owner=new GameObject("Isolated HUD");
            owner.SetActive(false);
            var canvas=new GameObject("TestCanvas",typeof(RectTransform),typeof(Canvas));
            var hud=owner.AddComponent<TacOpsHudController>();
            var type=hud.GetType();
            void Call(string key, params object[] args)=>type.GetMethod(key,Flags).Invoke(hud,args);
            void Set(string name, object value)=>type.GetField(name,Flags).SetValue(hud,value);
            var mesh=new Mesh();
            try
            {
                Debug.Log("[Crest] "+UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline);
                Set("_kineticElementsBuilt",true);
                Call("MountElimination",canvas.transform);
                var graphic=canvas.GetComponentInChildren<Graphic>();
                Check(graphic.TryGetComponent<CanvasRenderer>(out _),"graphic has a canvas renderer");
                var group=graphic.GetComponent<CanvasGroup>();
                var rect=graphic.rectTransform;
                var populate=graphic.GetType().GetMethod("OnPopulateMesh",Flags,null,new[]{typeof(VertexHelper)},null);
                void Sample()
                {
                    using var verts=new VertexHelper();
                    populate.Invoke(graphic,new object[]{verts});
                    verts.FillMesh(mesh);
                }
                void Restart(bool head,WeaponId gun=WeaponId.M4A1)
                {
                    Call("ClearElimination");
                    Call("ConfirmElimination",head,gun);
                    Sample();
                }
                void Next(float delta) { Call("TickElimination",delta); Sample(); }
                void Rehit(bool head,WeaponId gun=WeaponId.M4A1)
                {
                    Set("_confirmationFrame",Time.frameCount-1);
                    Call("ConfirmElimination",head,gun);
                    Sample();
                }

                Restart(false);
                var plates=graphic.mainTexture;
                Check(!graphic.raycastTarget && !group.blocksRaycasts && group.alpha>.99f,"instant nonblocking confirmation");
                var finish=graphic.material;
                Check(finish && finish.shader.name=="Encore/Faceplate" && finish.shader.isSupported,"supported metal shader");
                Check(rect.localScale.x>1.1f && rect.localScale.x<1.25f && rect.localScale.x==rect.localScale.y,
                    "slightly enlarged face with unchanged aspect");
                Check(finish.GetFloat("_MetalLift")>.85f,"lit alloy in shade");
                var normals=finish.GetTexture("_Relief");
                Check(normals && normals.width==plates.width && normals.height==plates.height,"bevel texture matches the atlas");
                var entry=mesh.bounds.size;
                Next(.075f);
                var opening=mesh.bounds.size;
                Next(.16f);
                var locked=mesh.bounds.size;
                Next(.315f);
                var settled=mesh.bounds.size;
                int complete=mesh.vertexCount;
                Next(.70f);
                Check(group.alpha>.999f && mesh.vertexCount==complete && mesh.bounds.size==settled,"normal intact after 1.25 seconds");
                Check(complete>36 && complete<=128,"bounded settled mesh");
                Debug.Log($"[Crest] visor {entry:F1} -> {opening:F1} -> {locked:F1}, settled {settled:F1}");
                Check(entry.y<settled.y*.78f && entry.x<=settled.x+2,"compact closed visor");
                Check(opening.y>entry.y && opening.y<settled.y,"linked hinges open in stages");
                Check(Vector2.Distance(locked,settled)<.1f,"hard stop before 235 ms");
                Next(.14f);
                Check(group.alpha>.05f && group.alpha<.95f,"controlled release");
                Next(.12f);
                Check(group.alpha==0,"normal finish");
                Check(canvas.GetComponentsInChildren<Graphic>().Length==1,"single graphic, no text or backdrop");

                Set("_scopeOverlayAlpha",1f);
                Restart(true);
                Debug.Log($"[Crest] precision {mesh.bounds.size:F1}");
                Check(mesh.bounds.size.y>entry.y+3 && mesh.bounds.size.x<settled.x,"distinct folded precision entrance");
                Next(.19f);
                Set("_scopeOverlayAlpha",0f);
                Next(1.26f);
                Check(rect.anchorMin.y<.20f && group.alpha>.999f,"scoped headshot stays low after release");
                Next(.30f);
                Check(group.alpha==0,"headshot finish");
                Set("_scopeOverlayAlpha",0f);
                Restart(false);
                Check(rect.anchorMin.y>.30f,"reset scope offset");
                Next(.56f);
                Rehit(true);
                Next(.075f);
                Check(group.alpha>.99f && mesh.vertexCount>=complete && mesh.bounds.size.y<settled.y && mesh.bounds.size.x<=settled.x+3,"repeat compresses without erasing the face");
                Next(.40f);
                Check(mesh.vertexCount==complete && mesh.bounds.size==settled,"repeat locks again");
                Call("ConfirmElimination",false,WeaponId.M4A1);
                Check((bool)type.GetField("_precisionKill",Flags).GetValue(hud),"same frame preserves headshot");
                Set("_scopeOverlayAlpha",1f);
                Next(.02f);
                Check(rect.anchorMin.y==.34f,"new ADS does not relocate an existing confirmation");
                Set("_scopeOverlayAlpha",0f);
                Next(.02f);
                Check(rect.anchorMin.y==.34f,"scope release preserves normal position");
                foreach (var rifle in new[]{WeaponId.SR7,WeaponId.Oryx})
                {
                    Set("_scopeOverlayAlpha",0f);
                    Restart(false,rifle);
                    Check(rect.anchorMin==new Vector2(.5f,.19f),"delayed sniper confirmation "+rifle);
                    for(int i=0;i<156;i++)
                    {
                        Set("_scopeOverlayAlpha",i%40<20?1f:0f);
                        if(i==63) Rehit(true,rifle);
                        Next(1f/60);
                        if(rect.anchorMin!=new Vector2(.5f,.19f)||rect.anchorMax!=rect.anchorMin)
                            throw new InvalidOperationException("position changed at frame "+i);
                    }
                    Check(group.alpha>0f && group.alpha<1f,"sniper chain locked through fade "+rifle);
                }
                Set("_scopeOverlayAlpha",0f);
                Restart(false);
                Check(rect.anchorMin.y==.34f,"switching back restores the normal position");
                Call("ClearElimination");
                Check(group.alpha==0f,"clear on reset");
                Check(plates && plates==graphic.mainTexture,"shared atlas");
                Check(graphic.material==finish && finish.GetTexture("_Relief")==normals,"no material churn");

                var channel=new System.Collections.Generic.List<Vector4>();
                void CheckTier(int expected)
                {
                    mesh.GetUVs(1,channel);
                    int vanes=0;
                    bool sweep=false;
                    foreach(var v in channel)
                    {
                        if(v.z>1.5f)
                        {
                            if(v.y!=expected || v.x<=0 || v.x>=1)
                                throw new InvalidOperationException("invalid side emitter");
                            vanes++;
                        }
                        else if(v.w!=0) sweep=true;
                    }
                    Check(vanes==(expected>0?8:0) && sweep==(expected>0),"emitter tier "+expected);
                }
                Set("_lifeEliminations",1);
                Restart(false);
                Next(.265f);
                CheckTier(0);
                foreach(var count in new[]{2,3,4,5,12})
                {
                    Set("_lifeEliminations",count);
                    Rehit(count==3);
                    Next(.21f);
                    CheckTier(count<3?1:count<5?2:3);
                    Next(.32f);
                    Check(mesh.vertexCount==complete && mesh.bounds.size==settled,"clean hold after streak "+count);
                    CheckTier(0);
                }
                Set("_lifeEliminations",1);
                Restart(true);
                Set("_lifeEliminations",3);
                Call("ConfirmElimination",false,WeaponId.M4A1);
                Next(.265f);
                CheckTier(2);
                Check((bool)type.GetField("_precisionKill",Flags).GetValue(hud),"same-frame tier preserves headshot");
                Set("_lifeEliminations",0);
                foreach(int fps in new[]{30,60,144,240})
                {
                    Restart(false);
                    Set("_lifeEliminations",5);
                    int peak=0;
                    for(int i=0;i<fps*3;i++)
                    {
                        if(i==fps/8 || i==fps/2 || i==fps) Rehit(i!=fps/2);
                        Next(1f/fps);
                        peak=Mathf.Max(peak,mesh.vertexCount);
                        if(i<2*fps && (group.alpha<.99f || mesh.vertexCount<4)) throw new InvalidOperationException("visible gap");
                        if(mesh.vertexCount>0 && (!float.IsFinite(mesh.bounds.size.x) || mesh.bounds.extents.x>40 || mesh.bounds.extents.y>40))
                            throw new InvalidOperationException("out of bounds");
                    }
                    Check(peak<=108 && group.alpha==0,"rapid chain "+fps+" fps, peak vertices "+peak);
                }
                for(int i=0;i<32;i++) { Restart(i%2==0); Next(1.8f); }
                Check(canvas.GetComponentsInChildren<Graphic>().Length==1 && group.alpha==0,"no new objects in 32 repeats");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(canvas);
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }
    }
}

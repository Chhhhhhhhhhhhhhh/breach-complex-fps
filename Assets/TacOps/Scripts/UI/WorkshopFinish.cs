using System.Collections.Generic;
using UnityEngine;
namespace TacOps.UI
{
    // Only display models enter this studio. Never edit the firing or pickup materials.
    public sealed class WorkshopFinish : System.IDisposable
    {
        readonly Dictionary<Material,Material> finishes=new();
        Shader shader;
        public void Apply(GameObject model)
        {
            if(!shader)shader=Resources.Load<Shader>("Encore/Armorer");
            if(!shader)return;
            foreach(var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var array=r.sharedMaterials;
                bool changed=false;
                for(int i=0;i<array.Length;i++){
                    var m=array[i];
                    if(!m || m.shader==shader || !m.HasProperty("_BC") || !m.GetTexture("_BC") || !m.HasProperty("_Normal"))continue;
                    if(!finishes.TryGetValue(m,out var f)){
                        f=new Material(shader){name=m.name+" Studio",hideFlags=HideFlags.DontSave};
                        foreach(var key in new[]{"_BC","_Normal","_Roughness","_Metallic"})
                            if(m.HasProperty(key)&&m.GetTexture(key))f.SetTexture(key,m.GetTexture(key));
                        f.SetFloat("_Gain",m.name.Contains("Chigurh")?.77f:1f);
                        finishes[m]=f;
                    }
                    r.SetPropertyBlock(null,i);
                    array[i]=f;changed=true;
                }
                if(changed)r.sharedMaterials=array;
            }
        }
        public void Dispose()
        {
            foreach(var mat in finishes.Values)
                if(Application.isPlaying) Object.Destroy(mat); else Object.DestroyImmediate(mat);
            finishes.Clear();
        }
    }
}

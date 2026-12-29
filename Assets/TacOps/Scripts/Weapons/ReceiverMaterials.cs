using System.Collections.Generic;
using UnityEngine;

namespace TacOps.Weapons
{
    // Per-rig shared finishes. Only replace the opaque parts of the local
    // viewmodel. Lenses, reticles, hands and the source package stay intact.
    internal sealed class ReceiverMaterials
    {
        readonly Dictionary<Material,Material> variants=new();
        Shader coating;
        bool loaded;

        static bool Eligible(Material source)
        {
            if(!source || source.shader.name!="Shader Graphs/Shader_TacticalShooterWeapon")return false;
            bool housing=source.name is "M_TR15_Attachments" or "MI_DMCO" or "MI_MicroRedDot";
            if(!housing && (source.renderQueue>=2450 ||
               !source.name.StartsWith("M_",System.StringComparison.Ordinal)))return false;
            if(!source.HasProperty("_RoughnessRemapping") || !source.HasProperty("_TintColor") ||
               !source.HasProperty("_BC") || !source.HasProperty("_Normal") ||
               !source.HasProperty("_Roughness") || !source.HasProperty("_Metallic"))return false;
            return source.GetTexture("_BC") && source.GetTexture("_Normal")
                && source.GetTexture("_Metallic") && source.GetTexture("_Roughness");
        }

        Material Variant(Material source)
        {
            if(variants.TryGetValue(source,out var ready) && ready)return ready;
            var copy=new Material(coating){name=source.name,hideFlags=HideFlags.DontSave};
            foreach(string id in new[]{"_BC","_Normal","_Roughness","_Metallic","_Emission","_Alpha"})
                if(source.HasProperty(id) && source.GetTexture(id))copy.SetTexture(id,source.GetTexture(id));
            foreach(string id in new[]{"_TintColor","_EmissionColor"})
                if(source.HasProperty(id))copy.SetColor(id,source.GetColor(id));
            foreach(string id in new[]{"_RoughnessRemapping","_MetallicRemapping"})
                if(source.HasProperty(id))copy.SetVector(id,source.GetVector(id));
            if(source.HasProperty("_EmissionStrength"))copy.SetFloat("_EmissionStrength",source.GetFloat("_EmissionStrength"));
            if(source.HasProperty("_Cull"))copy.SetFloat("_Cull",source.GetFloat("_Cull"));
            // The Viper magazine uses the metallic map in both slots.
            if(source.GetTexture("_Roughness")==source.GetTexture("_Metallic"))
                copy.SetFloat("_SharedMask",1);
            if(source.IsKeywordEnabled("_ALPHATEST_ON") && source.HasProperty("_Alpha") && source.GetTexture("_Alpha"))
                copy.SetFloat("_Clip",1);
            copy.renderQueue=source.renderQueue;
            variants[source]=copy;
            return copy;
        }

        internal void Apply(Transform receiver)
        {
            if(!receiver)return;
            if(!loaded) {coating=Resources.Load<Shader>("Encore/Armoury");loaded=true;}
            if(!coating || !coating.isSupported)return;
            foreach(var r in receiver.GetComponentsInChildren<Renderer>(true))
            {
                if(r is not SkinnedMeshRenderer && r is not MeshRenderer)continue;
                var list=r.sharedMaterials;
                bool changed=false;
                for(int i=0;i<list.Length;i++)
                {
                    if(!Eligible(list[i]))continue;
                    list[i]=Variant(list[i]);
                    changed=true;
                }
                if(changed)r.sharedMaterials=list;
            }
        }

        internal void Release()
        {
            foreach(var variant in variants.Values)if(variant)Object.Destroy(variant);
            variants.Clear();
        }
    }
}

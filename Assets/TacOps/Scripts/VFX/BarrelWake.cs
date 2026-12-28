using TacOps.Contracts;
using TacOps.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace TacOps.VFX
{
    public sealed partial class TacOpsVfxManager
    {
        private Transform _hotMuzzle;
        private MeshRenderer _wake;
        private WeaponId _hotWeapon;
        private float _temperature, _coolingTime;

        private void BuildThermalWake()
        {
            // A single folded column in the gun layer. The game disables the full-screen opaque copy.
            var shader=Resources.Load<Shader>("Encore/BarrelWake");
            if (!shader || !shader.isSupported) return;
            var go=new GameObject("Barrel convection") {layer=TacOpsLayers.Viewmodel};
            go.transform.SetParent(_poolRoot,false);
            go.AddComponent<MeshFilter>().sharedMesh=_quadMesh;
            var material=new Material(shader) {name="Warm air"};
            _ownedAssets.Add(material);
            _wake=go.AddComponent<MeshRenderer>();
            _wake.sharedMaterial=material;
            _wake.shadowCastingMode=ShadowCastingMode.Off;
            _wake.receiveShadows=false;
            _wake.enabled=false;
        }

        private static float HeatImpulse(WeaponId weapon, bool suppressed)
        {
            float impulse;
            switch (weapon)
            {
                case WeaponId.M1911:
                case WeaponId.MP7: impulse=.157f; break;
                case WeaponId.MG55: impulse=.225f; break;
                case WeaponId.HC50:
                case WeaponId.SR7: impulse=.31f; break;
                case WeaponId.Chigurh:
                case WeaponId.M870:
                case WeaponId.Oryx: impulse=.42f; break;
                default: impulse=.195f; break;
            }
            return impulse*(suppressed?1.24f:1f);
        }

        private void HeatBarrel(Transform muzzle, WeaponId weapon, bool suppressed)
        {
            if (_hotWeapon!=weapon || _hotMuzzle!=muzzle) ClearThermalWake();
            _hotWeapon=weapon;
            _hotMuzzle=muzzle;
            _temperature=Mathf.Min(1f,_temperature+HeatImpulse(weapon,suppressed));
            _coolingTime=0f;
        }

        private void ClearThermalWake()
        {
            _hotWeapon=WeaponId.None;
            _hotMuzzle=null;
            _temperature=0f;
            if (_wake) _wake.enabled=false;
        }

        private static float WakeIntensity(float heat,float ads,float elapsed)
            => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.21f,.96f,heat))
                *(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.08f,.68f,ads)))
                * (1f-Mathf.InverseLerp(.29f,.84f,elapsed));

        private void TickThermalWake(float dt)
        {
            if (_temperature<=0f) return;
            _coolingTime+=dt;
            _temperature=Mathf.MoveTowards(_temperature,0f,.55f*dt);
            if (!_wake) return;
            _wake.enabled=false;
            if (!_hotMuzzle || !_hotMuzzle.gameObject.activeInHierarchy ||
                TacOpsGraphicsSettings.CurrentPreset==UserSettingsData.GraphicsPresetLow) return;
            float gain=WakeIntensity(_temperature,_muzzleAdsBlend,_coolingTime);
            if (gain<.013f) return;
            var cam=ResolveMainCamera();
            if (!cam) return;
            var eye=cam.transform;
            var origin=_hotMuzzle.position;
            var diff=origin-eye.position;
            if (Vector3.Dot(diff,eye.forward)<.19f || diff.sqrMagnitude>3.2f) return;

            float h=.081f+.133f*_temperature;
            Vector3 drift=Vector3.up*h*.5f+eye.right*(.018f+.04f*_muzzleAdsBlend);
            _wake.transform.SetPositionAndRotation(origin+drift+eye.forward*.026f,eye.rotation);
            _wake.transform.localScale=new Vector3(.049f+.042f*_temperature,h,1f);
            _sharedMpb.Clear();
            _sharedMpb.SetColor(BaseColorId,new Color(.8f,.84f,.9f,gain));
            _wake.SetPropertyBlock(_sharedMpb);
            _wake.enabled=true;
        }

        private bool UseLocalFlash(Vector3 at)
        {
            var camera=ResolveMainCamera();
            if (!camera) return false;
            float range=TacOpsGraphicsSettings.CurrentPreset==UserSettingsData.GraphicsPresetLow ? 12f:32f;
            return (camera.transform.position-at).sqrMagnitude < range*range;
        }

        private void VentGas(ParticleSystem smoke,Vector3 muzzle,Vector3 forward,Vector3 right,
            float size,float alpha,bool suppressed,float ads)
        {
            if (ads>.6f || TacOpsGraphicsSettings.CurrentPreset==UserSettingsData.GraphicsPresetLow) return;
            float heat=_temperature;
            float amount=Mathf.Lerp(.61f,1f,heat)*(1f-Mathf.InverseLerp(.06f,.6f,ads));
            int count=heat>.56f?3:2;
            float phase=(_playerShotCounter%64)*2.4f;
            // Consecutive layers separate into a cooler, slower curl and a narrow fast jet.
            for(int i=0;i<count;i++)
            {
                float t=i/(float)(count-1);
                float spiral=Mathf.Sin(phase+t*2.7f);
                var p=new ParticleSystem.EmitParams
                {
                    position=muzzle+forward*(.023f+.068f*t)+right*(.013f+.024f*ads),
                    velocity=forward*(.10f+t*(suppressed?.46f:.89f))
                        +right*(.22f+.14f*spiral)+Vector3.up*(.15f+.22f*heat-.13f*t),
                    startLifetime=.395f-.175f*t,
                    startSize=size*(1.54f-.49f*t)*amount,
                    startColor=new Color(.73f,.74f,.76f,alpha*.91f*amount),
                    angularVelocity=spiral*102f,
                    rotation=phase*57.3f+52f*t
                };
                smoke.Emit(p,1);
            }
        }
    }
}

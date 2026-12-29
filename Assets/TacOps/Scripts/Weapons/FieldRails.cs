using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using TacOps.Contracts;
using TacOps.Combat;
using System;

namespace TacOps.Weapons
{
    public sealed partial class ProceduralWeaponRig
    {
        private FieldImpulse _packImpulse;
        private Vector3 _kitPos, _kitEuler, _auxEye;
        private Transform _auxReticle, _primaryDot;
        private Light _fieldLamp;
        private float _auxBlend;
        private GripSolve _support;
        public bool IsUsingFlashlight => _fieldLamp && _fieldLamp.enabled;
        private Transform _railOwner;
        private bool _lit;

        private static Transform InstallRail(string part,Transform parent,int layer,bool shadow)
        {
            var prefab=Resources.Load<GameObject>("TacticalFPS/Rails/"+part);
            if(!prefab)return null;
            var item=UnityEngine.Object.Instantiate(prefab,parent,false);
            item.name=part;
            item.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            foreach(var r in item.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode=shadow?ShadowCastingMode.On:ShadowCastingMode.Off;
            TacOpsLayers.SetLayerRecursively(item,layer);
            return item.transform;
        }

        private static void AddAuxiliary(Transform primary,WeaponId id,int layer,bool phantom)
        {
            var frame=InstallRail("MicroRedDot_Canted",primary,layer,layer!=TacOpsLayers.Viewmodel);
            if(!frame)return;
            // The brackets fit under the Phantom's objective bell, forward of the holographic shoe.
            frame.localPosition=phantom?new Vector3(0,-.002f,.076f):new Vector3(0,0,.067f);
            var mark=frame.Find("Reticle");
            mark.name="AuxAim";
            mark.localScale=Vector3.one;
            SpawnCustomReticleQuad(mark,id,CustomReticleStyle.MicroRedDot,.0165f,-.002f);
        }

        static bool MountFieldGrip(Transform receiver,Transform container,WeaponId id,UnderbarrelAttachment type,int layer,bool shadow)
        {
            if(!receiver.Find("TacticalRail"))return false;
            string model=type switch {
                UnderbarrelAttachment.VerticalGrip=>"TR15_Grip",
                UnderbarrelAttachment.Angled=>"AngledForegrip",
                UnderbarrelAttachment.Zetco=>"Zetco_MountedGrip",
                _=>null
            };
            if(model==null||!InstallRail(model,container,layer,shadow))return false;
            TacOpsLayers.SetLayerRecursively(container.gameObject,layer);
            var attachment=receiver.Find("TacticalGrip");
            var pos=attachment?attachment.localPosition:GetVerticalGripLocalPosition(id,false);
            // TacticalGrip is a hand pose socket, not a contact plane. Seat the
            // actual clamp on the two shoulders of the rail, in receiver space.
            // The straight, angled and offset shoes have different recesses.
            pos.z=id switch { WeaponId.SR7=>.218f, WeaponId.Chigurh or WeaponId.M870=>.173f,
                WeaponId.MP7=>.144f,WeaponId.Oryx=>.159f,_=>pos.z};
            var seatMm=id switch
            {
                //                         Straight   Angled   Offset
                WeaponId.Oryx            => new Vector3(-15.5f, -20.5f, -16.5f),
                WeaponId.SR7             => new Vector3(-27.5f, -32.5f, -28.5f),
                WeaponId.M4A1            => new Vector3(-20.5f, -25.0f, -21.5f),
                WeaponId.KR76            => new Vector3(-31.5f, -34.0f, -32.5f),
                WeaponId.MG55            => new Vector3(-25.5f, -27.6f, -26.0f),
                WeaponId.MP7             => new Vector3(-23.0f, -26.0f, -24.5f),
                WeaponId.Chigurh or WeaponId.M870 => new Vector3(-24.5f, -29.0f, -25.0f),
                _ => Vector3.one * (pos.y*1000f)
            };
            bool angled=type==UnderbarrelAttachment.Angled;
            pos.y=.001f*(angled?seatMm.y:type==UnderbarrelAttachment.Zetco?seatMm.z:seatMm.x);
            // The compact handguard ends at a fixed finger stop ahead of the magazine.
            if(id==WeaponId.MP7 && angled)
            {
                pos.z=.153f;
                container.localScale=new Vector3(1f,1f,.46f);
            }
            container.position=receiver.TransformPoint(pos);
            return true;
        }

        // Contact planes taken from the handguard cross-sections of the display meshes.
        // Pistols have a single accessory rail on the frame, below the slide.
        static Vector3 AccessorySeat(WeaponId id) => id switch
        {
            WeaponId.M4A1 => new Vector3(-.016f,.004f,.286f),
            WeaponId.KR76 => new Vector3(-.019f,-.006f,.293f),
            WeaponId.MP7 => new Vector3(-.025f,.010f,.177f),
            WeaponId.MG55 => new Vector3(-.0225f,.016f,.309f),
            WeaponId.SR7 => new Vector3(-.0256f,.004f,.341f),
            WeaponId.Oryx => new Vector3(-.0192f,.005f,.289f),
            WeaponId.M870 => new Vector3(-.020f,.002f,.262f),
            // Keep the aperture below the wide integral suppressor.
            WeaponId.Chigurh => new Vector3(-.021f,-.011f,.270f),
            WeaponId.HC50 => new Vector3(0,-.018f,.120f),
            WeaponId.M1911 => new Vector3(0,-.010f,.094f),
            _ => GetLaserModuleLocalPosition(id)
        };

        private void ClearRailState()
        {
            RestoreFingers();
            _support=null;
            if(_fieldLamp)_fieldLamp.enabled=false;
            _fieldLamp=null;
            ClearBeam();
            if(_packImpulse)_packImpulse.Rest();
            _packImpulse=null;
            _kitPos=_kitEuler=Vector3.zero;
            if(cameraRig)cameraRig.EquipmentShake=Vector3.zero;
            _railOwner=_auxReticle=_primaryDot=null;
            IsUsingAuxSight=false;_lit=false;_auxBlend=0;
        }

        void BindRailState()
        {
            if(!_tactical||!_receiverTransform)return;
            RestoreFingers();
            bool same=_railOwner==_receiverTransform;
            _railOwner=_receiverTransform;
            var primary=_railOwner.Find(CustomOpticContainerName);
            _auxReticle=primary?primary.Find("MicroRedDot_Canted/AuxAim"):null;
            _primaryDot=_auxReticle?primary.Find("OpticalCenter"):null;
            IsUsingAuxSight=same && _auxReticle && IsUsingAuxSight;
            _auxBlend=IsUsingAuxSight?1f:0f;
            if(!_packImpulse && FieldImpulse.Create!=null)_packImpulse=FieldImpulse.Create(_tactical.gameObject,_tactical.id);
            var side=_railOwner.Find(SideRailAttachContainerName);
            var previous=_fieldLamp;
            _fieldLamp=side?side.GetComponentInChildren<Light>(true):null;
            if(previous)previous.enabled=false;
            if(_fieldLamp)
            {
                _fieldLamp.cullingMask=~((1<<TacOpsLayers.Viewmodel)|(1<<TacOpsLayers.Player)|(1<<5));
                if(!same||!previous)_lit=true;
            }
            else{_lit=false;ClearBeam();}
            var tool=_railOwner.Find(UnderbarrelAttachContainerName);
            var contact=tool?tool.GetComponentInChildren<RailContact>(true):null;
            _support=contact?new GripSolve(_tactical.operatorRoot.transform,contact):null;
        }

        private void RestoreFingers()=>_support?.Restore();
        private void UpdateRailState(float dt)
        {
            if(!_tactical)return;
            var kb=Keyboard.current;
            if(kb!=null && TacOpsGameLoop.Instance && TacOpsGameLoop.Instance.CurrentState==GameState.Playing
                && !_isDead && !_isGrenadeActive && !_isMeleeActive && !_isReloading && !_isInspecting
                && _weaponController && !_weaponController.IsHandlingKit && !_weaponController.IsKnifeEquipped)
            {
                if(_auxReticle && kb.jKey.wasPressedThisFrame) ToggleSideSight();
                if(_fieldLamp && kb.kKey.wasPressedThisFrame) _lit=!_lit;
            }
            _auxBlend=Mathf.MoveTowards(_auxBlend,IsUsingAuxSight?1f:0f,dt*6.8f);
            if (_auxReticle)
            {
                // A projected dot is only visible when the eye is behind its window.
                float tilt=_auxBlend*_adsEasedBlend;
                bool visible=tilt>.84f;
                if(_auxReticle.gameObject.activeSelf!=visible) _auxReticle.gameObject.SetActive(visible);
                if(_primaryDot && _primaryDot.gameObject.activeSelf!=(tilt<.17f))
                    _primaryDot.gameObject.SetActive(tilt<.17f);
            }
            if(_packImpulse)
            {
                _packImpulse.Advance(dt,_adsEasedBlend,out _kitPos,out _kitEuler,out var shake);
                if(cameraRig)cameraRig.EquipmentShake=(_weaponController && _weaponController.IsBipodBraced)?shake*.38f:shake;
            }
            _support?.Solve(dt,_tactical.AllowsGrip&&!_isInspecting&&!_isReloading);
        }
        private void ToggleSideSight()
        {
            if(_auxReticle)IsUsingAuxSight=!IsUsingAuxSight;
        }

        // Restore the sampled clip before the next pose, including frames where the idle
        // animation took its fast path and did not write to the arm.
        sealed class GripSolve
        {
            readonly Transform upper, forearm, hand, target;
            readonly Transform[] fingers;
            readonly Quaternion[] posed,baseFingers;
            Quaternion baseUpper,baseFore,baseHand;
            bool applied;
            float amount;
            public GripSolve(Transform root,RailContact contact)
            {
                var nodes=root.GetComponentsInChildren<Transform>(true);
                upper=Array.Find(nodes,t=>t.name=="upperarm_l");
                forearm=Array.Find(nodes,t=>t.name=="lowerarm_l");
                hand=Array.Find(nodes,t=>t.name=="hand_l");
                target=contact.palm;
                posed=contact.pose;
                fingers=new Transform[posed.Length];baseFingers=new Quaternion[posed.Length];
                for(int i=0;i<fingers.Length;i++)
                    fingers[i]=Array.Find(nodes,t=>t.name==contact.fingers[i]);
            }
            public void Restore()
            {
                if(!applied||!upper||!hand)return;
                upper.localRotation=baseUpper;forearm.localRotation=baseFore;hand.localRotation=baseHand;
                for(int i=0;i<fingers.Length;i++)if(fingers[i])fingers[i].localRotation=baseFingers[i];
                applied=false;
            }
            public void Solve(float dt,bool wants)
            {
                if(!target||!upper||!forearm||!hand)return;
                amount=Mathf.MoveTowards(amount,wants?1:0,dt*(wants?9f:15f));
                if(amount<.0001f)return;
                Vector3 a=upper.position,b=forearm.position,c=hand.position;
                var wrist=hand.rotation;
                float l=(b-a).magnitude,r=(c-b).magnitude;
                if(l<.01f||r<.01f)return;
                float weight=Mathf.SmoothStep(0,1,amount);
                var desired=Vector3.Lerp(c,target.position,weight);
                var forward=(desired-a).normalized;
                var plane=Vector3.ProjectOnPlane(b-a,forward);
                if(plane.sqrMagnitude<.00001f)plane=Vector3.ProjectOnPlane(-target.up,forward);
                float d=Mathf.Clamp((desired-a).magnitude,Mathf.Abs(l-r)+.001f,l+r-.001f);
                float x=(d*d+l*l-r*r)/(2*d);
                Vector3 elbow=a+forward*x+plane.normalized*Mathf.Sqrt(Mathf.Max(0,l*l-x*x));
                baseUpper=upper.localRotation;baseFore=forearm.localRotation;baseHand=hand.localRotation;
                upper.rotation=Quaternion.FromToRotation(b-a,elbow-a)*upper.rotation;
                forearm.rotation=Quaternion.FromToRotation(hand.position-forearm.position,a+forward*d-forearm.position)*forearm.rotation;
                hand.rotation=Quaternion.Slerp(wrist,target.rotation,weight);
                for(int i=0;i<fingers.Length;i++)
                {
                    var finger=fingers[i];if(!finger)continue;
                    baseFingers[i]=finger.localRotation;
                    finger.localRotation=Quaternion.Slerp(baseFingers[i],posed[i],weight);
                }
                applied=true;
            }
        }

        const int BeamGrid=15;
        Texture2D _fieldDepth;
        readonly Color32[] _distances=new Color32[BeamGrid*BeamGrid];
        static readonly int BeamId=Shader.PropertyToID("_LS3Position");
        static readonly int BeamMap=Shader.PropertyToID("_LS3Depth");
        bool _shining;
        float _nextCast;
        Vector3 _lastBeam;
        void ClearBeam()
        {
            if(!_shining)return;
            _shining=false;
            Shader.SetGlobalVector(BeamId,Vector4.zero);
            Shader.SetGlobalTexture(BeamMap,Texture2D.whiteTexture);
        }

        // Large environment meshes use custom lighting. Supply a small blocker map
        // to those shaders only while the rail light is on. The URP light handles props.
        void TickBeam()
        {
            bool on=_fieldLamp && _lit && _isViewmodelVisible && !_isDead &&
                _fieldLamp.gameObject.activeInHierarchy && !_isGrenadeActive;
            if(_fieldLamp)_fieldLamp.enabled=on;
            if(!on){ClearBeam();return;}
            var tr=_fieldLamp.transform;
            Vector3 f=tr.forward,origin=tr.position;
            if(!_fieldDepth)
            {
                _fieldDepth=new Texture2D(BeamGrid,BeamGrid,TextureFormat.RGBA32,false,true)
                  {name="LS3 occluders",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            }
            if(!_shining||Time.time>=_nextCast||Vector3.Dot(_lastBeam,f)<.993f)
            {
                _lastBeam=f;
                _nextCast=Time.time+.045f;
                const int mask=TacOpsLayers.EnvironmentMask|TacOpsLayers.DefaultMask|TacOpsLayers.DestructibleMask;
                Vector3 right=tr.right*.3443f,up=tr.up*.3443f;
                for(int y=0;y<BeamGrid;y++)
                for(int x=0;x<BeamGrid;x++)
                {
                    float u=x*(2f/(BeamGrid-1))-1,v=y*(2f/(BeamGrid-1))-1;
                    Vector3 dir=f+right*u+up*v;
                    float z=32;
                    if((u*u+v*v)<1.22f && Physics.Raycast(origin,dir,out var hit,32f,mask,QueryTriggerInteraction.Ignore))
                        z=hit.distance;
                    _distances[y*BeamGrid+x]=new Color32((byte)Mathf.CeilToInt(z*(255f/32)),0,0,255);
                }
                _fieldDepth.SetPixels32(_distances);
                _fieldDepth.Apply(false,false);
                Shader.SetGlobalTexture(BeamMap,_fieldDepth);
            }
            Shader.SetGlobalVector(BeamId,new Vector4(origin.x,origin.y,origin.z,1));
            Shader.SetGlobalVector("_LS3Right",tr.right);
            Shader.SetGlobalVector("_LS3Up",tr.up);
            Shader.SetGlobalVector("_LS3Forward",f);
            _shining=true;
        }
    }
}

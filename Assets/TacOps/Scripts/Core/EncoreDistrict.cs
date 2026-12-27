using System;
using UnityEngine;
using UnityEngine.AI;
using TMPro;
using TacOps.Contracts;
using TacOps.Player;
using TacOps.UI;
using static TacOps.UI.EncoreUI;

namespace TacOps.Core
{
    // These contacts use the real collision surface. A rock face and a flat
    // snow shelf share a mesh, as do the dry and wet stretches of a road.
    internal static class EncoreGround
    {
        internal static bool Wet;
        internal const string Shelf = "Mountain shelf";
        internal static bool TryRead(in RaycastHit hit,out SurfaceType surface)
        {
            surface = SurfaceType.Concrete;
            if(hit.normal.y < .68f || hit.collider == null) return false;
            var name=hit.collider.name;
            if (name==Shelf)
            {
                surface=SurfaceType.Snow;
                return true;
            }
            if (!Wet || name!="Asphalt" || hit.normal.y<.85f) return false;
            // The deck and awnings shield the street below them.
            if (Physics.Raycast(hit.point+Vector3.up*.09f,Vector3.up,14f,
                TacOpsLayers.WorldGeometryMask,QueryTriggerInteraction.Ignore))return false;
            surface=SurfaceType.WetRoad;
            return true;
        }
    }

    // Each rectangle begins across one open road (or mountain trail) and
    // extends away from play. There is no global rectangle around the map.
    [DefaultExecutionOrder(570)]
    public sealed class EncoreDistrict : MonoBehaviour
    {
        [Serializable] public struct Exit
        {
            public Vector3 mouth,inward;
            public float width,depth;
            public bool OnAxis(Vector3 p,float margin=0)
            {
                Vector3 d=p-mouth;
                return Mathf.Abs(d.x*inward.z-d.z*inward.x)<=width*.5f+margin;
            }
            public bool Contains(Vector3 p,float margin=0)
            {
                float distance=Vector3.Dot(mouth-p,inward);
                return distance>=-margin && distance<depth && OnAxis(p,margin);
            }
        }
        public int location;
        public Exit[] roads=Array.Empty<Exit>();
        public float fallbackHeight=-3.1f;
        public Transform origin;
        public Texture2D canopy;
        public Vector4[] effects=Array.Empty<Vector4>();
        public static void SetEffects(Vector4[] positions)
        {
            var block=new Vector4[16];
            int count=Math.Min(positions?.Length??0,block.Length);
            if(count>0)Array.Copy(positions,block,count);
            if(count>0)EncoreLightCells.SetIncidents(block,count);
            Shader.SetGlobalVectorArray("_EncoreIncident",block);
            Shader.SetGlobalInt("_EncoreIncidentCount",count);
        }
        void OnEnable()
        {
            SetEffects(effects);
            if(location==7&&transform.Find("Surfaces") is Transform surfaces)
                AI.HarborCrossfire.Survey(surfaces);
        }
        public TacOpsPlayerMotor hero;
        public TacOpsHudController hud;
        public const float Grace=5;
        public const float FlyoverSoffit=5.03f;
        // The host follows each guest's accepted positions independently.
        internal sealed class Trail
        {
            internal float left=Grace,nextSample;
            internal readonly Vector3[] history=new Vector3[12];
            internal int cursor,n;
            internal void Reset() { left=Grace;nextSample=0;cursor=n=0; }
        }
        readonly Trail local=new Trail();
        bool wasOutside;
        int life;

        public bool Outside(Vector3 p,float margin=0)
        {
            // Two road beds overlap on the east side. Use the upper exits only
            // while on the flyover, including a jump or slide along its rail.
            bool onBridge=false,streetExit=false;
            foreach(var road in roads)
            {
                if(location==3 && road.mouth.y>FlyoverSoffit)
                {
                    if(p.y<FlyoverSoffit || !road.OnAxis(p,margin))continue;
                    onBridge=true;
                    if(road.Contains(p,margin))return true;
                }
                else if(road.Contains(p,margin))streetExit=true;
            }
            return streetExit&&!onBridge;
        }
        void Clear()
        {
            if(wasOutside&&hud)hud.RoutePrompt(false,0,0);
            wasOutside=false;
            local.left=Grace;
        }
        void OnDisable() { Clear();EncoreGround.Wet=false;EncoreRadiance.Disable();Shader.SetGlobalInt("_EncoreIncidentCount",0); }
        void LateUpdate()
        {
            if(!hero||!hero.IsAlive||!origin||TacOpsServices.GameLoop==null ||
                TacOpsServices.GameLoop.CurrentState!=GameState.Playing)
            {
                if(!hero||!hero.IsAlive||!origin) { local.Reset(); Clear(); }
                return;
            }
            if(life!=hero.SpawnSerial)
            {
                life=hero.SpawnSerial;local.Reset();Clear();
            }
            if(Time.deltaTime<=0)return;
            Vector3 here=hero.transform.position;
            if(!TryReturn(local,here,hero.IsGrounded,out var point,out var facing))return;
            // Guests keep the countdown but wait for the host's reliable position reset.
            if(LanRoom.Playing&&!LanRoom.Current.Host)return;
            hero.ReturnToPlay(point,facing);
            Clear();
        }
        internal bool TryReturn(Trail trail,Vector3 here,bool grounded,out Vector3 point,out Quaternion facing)
        {
            point=default;facing=default;
            bool fell=here.y<fallbackHeight;
            bool outOfBounds=Outside(here);
            var history=trail.history;
            if(!outOfBounds&&!fell)
            {
                if(trail==local)Clear();
                trail.left=Grace;
                if(grounded && Time.time>=trail.nextSample)
                {
                    trail.nextSample=Time.time+.14f;
                    // The host sees the guest's own collider as an enemy. Check
                    // occupancy on return, once that collider has moved away.
                    if(!Outside(here,1.25f)&&NavMesh.SamplePosition(here,out var sample,.64f,NavMesh.AllAreas)
                        && Mathf.Abs(here.y-sample.position.y)<.37f && (trail!=local||Safe(sample.position)) &&
                        (trail.n==0||(sample.position-history[(trail.cursor+history.Length-1)%history.Length]).sqrMagnitude>.65f))
                    {
                        history[trail.cursor++]=sample.position;
                        trail.cursor%=history.Length;
                        trail.n=Math.Min(history.Length,trail.n+1);
                    }
                }
                return false;
            }
            var target=origin.position;
            for(int i=0;i<trail.n;i++)
            {
                var candidate=history[(trail.cursor+history.Length-i-1)%history.Length];
                if(!Safe(candidate))continue;
                target=candidate;
                if((target-here).sqrMagnitude>4)break;
            }
            if(outOfBounds&&!fell)
            {
                trail.left=Mathf.Max(0,trail.left-Time.deltaTime);
                if(trail==local)
                {
                    wasOutside=true;
                    Vector3 v=target-here;v.y=0;
                    float angle=Vector3.SignedAngle(hero.transform.forward,v,Vector3.up);
                    if(hud)hud.RoutePrompt(true,trail.left,angle);
                }
                if(trail.left>0)return false;
            }
            Vector3 look=target-here;look.y=0;
            point=target+Vector3.up*.09f;
            facing=look.sqrMagnitude>.04f?Quaternion.LookRotation(look):origin.rotation;
            return true;
        }
        static bool Safe(Vector3 feet)
        {
            int mask=TacOpsLayers.NavigationMask|TacOpsLayers.DestructibleMask|TacOpsLayers.EnemyBodyMask;
            return !Physics.CheckCapsule(feet+Vector3.up*.51f,feet+Vector3.up*1.57f,.351f,mask,QueryTriggerInteraction.Ignore);
        }
    }
}

namespace TacOps.UI
{
    public sealed partial class TacOpsHudController
    {
        RectTransform returnPanel,returnNeedle,returnMeter;
        TMP_Text returnHint,returnSeconds;
        internal void RoutePrompt(bool show,float left,float angle)
        {
            if(!show)
            {
                if(returnPanel)returnPanel.gameObject.SetActive(false);
                if(_cachedShellController)_cachedShellController.ShowCircuitBearing(true);
                return;
            }
            if(!_hudRootGroup || !_ffaTopBarText)return;
            // Circuit deliberately fades the entire combat canvas to zero.
            // Attach the warning to the race overlay when the clock is active.
            var parent=_hudRootGroup.transform;
            if(TacOpsMatchSettings.IsCircuit)
            {
                var shell=ResolveShellController();
                if(!shell || !shell.CircuitHud)return;
                parent=shell.CircuitHud;
                shell.ShowCircuitBearing(false);
            }
            if(returnPanel && returnPanel.parent!=parent)returnPanel.SetParent(parent,false);
            if(!returnPanel)
            {
                returnPanel=Center(parent,"Open road",452,78);
                returnPanel.anchoredPosition=new Vector2(0,175);
                Box(returnPanel,"Glass",0,0,452,78,RGB(0x091114,.9f));
                returnMeter=Box(returnPanel,"Grace",0,74,452,4,Gold).rectTransform;
                returnNeedle=Center(returnPanel,"Needle",48,48);
                returnNeedle.anchoredPosition=new Vector2(-179,2);
                Box(returnNeedle,"Stem",21,7,6,36,Gold);
                for(int k=-1;k<=1;k+=2)
                {
                    var h=Box(returnNeedle,"Wing",24+k*6,12,6,22,Gold).rectTransform;
                    h.pivot=new Vector2(.5f,.5f);
                    h.anchoredPosition=new Vector2(24+k*6,-12);
                    h.localRotation=Quaternion.Euler(0,0,k*42);
                }
                var font=_ffaTopBarText.font;
                returnHint=Type(returnPanel,font,"",87,0,270,74,29,Frost);
                returnSeconds=Type(returnPanel,font,"",345,0,87,74,37,Gold,TextAlignmentOptions.MidlineRight);
            }
            if(!returnPanel.gameObject.activeSelf)returnPanel.gameObject.SetActive(true);
            returnHint.text=L("返回作战区域","RETURN TO COMBAT");
            returnNeedle.localRotation=Quaternion.Euler(0,0,-angle);
            returnMeter.sizeDelta=new Vector2(452*Mathf.Clamp01(left/Core.EncoreDistrict.Grace),4);
            returnSeconds.SetText("{0:1}",Mathf.Max(0,left));
        }
    }
}

namespace TacOps.Player
{
    public sealed partial class TacOpsPlayerMotor
    {
        internal int SpawnSerial { get; private set; }
        internal void ReturnToPlay(Vector3 point,Quaternion facing)
        {
            // Restore movement at a recent safe landing without granting health,
            // armour, ammo, stamina, invulnerability or a free reload.
            if(!_isAlive)return;
            if(controller)controller.enabled=false;
            transform.SetPositionAndRotation(point,facing);
            ConfigureCapsuleImmediate(standCapsuleHeight);
            if(controller)controller.enabled=true;
            ResetTraversal();
            _planarVelocity=Vector3.zero;
            _verticalVelocity=_peakFallSpeed=_timeSinceGrounded=_jumpBufferTimer=0;
            _isGrounded=_wasGrounded=true;
            _isSliding=_isVaulting=_isCrouching=_pendingAutoStandAfterSlide=false;
            _isSprinting=_isTacSprinting=_slideConsumedCrouchHold=_slideJumpMomentumActive=false;
            _vaultTimer=_slideTimer=_leanCurrent=0;
            if(cameraRig)cameraRig.ResetOrientation(facing.eulerAngles.y,0,standEyeHeight);
        }
    }
}

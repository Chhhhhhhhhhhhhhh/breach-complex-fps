using System;
using System.Reflection;
using UnityEngine;
using TacOps.Audio;
using TacOps.Contracts;
using TacOps.Player;
using TacOps.Weapons;

namespace TacOps.Editor
{
    // Run with -executeMethod TacOps.Editor.EncoreFeelAudit.Check. No scene or profile writes.
    public static class EncoreFeelAudit
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static void Set(object obj, string key, object value) =>
            obj.GetType().GetField(key, Private).SetValue(obj, value);
        static T Get<T>(object obj, string key) =>
            (T)obj.GetType().GetField(key, Private).GetValue(obj);
        static void Tick(object obj, string method, params object[] args) =>
            obj.GetType().GetMethod(method, Private).Invoke(obj, args);

        static void CheckInput(GameObject root, int fps, Action<bool,string> test)
        {
            var rig = root.AddComponent<TacOpsCameraRig>();
            var input = root.AddComponent<TacOpsPlayerInput>();
            Set(rig, "playerInput", input);
            Set(rig, "mouseDegreesPerPixel", .12f);
            var look = typeof(TacOpsPlayerInput).GetProperty("Look");
            float dt = 1f/fps;
            rig.AddRecoil(3f, 2f, 28f, 12f, .1f, 0f);
            for(int i=0;i<fps/16;i++) Tick(rig, "UpdateLookAndRecoil", dt);
            var prior = rig.CurrentRecoilDegrees;
            look.SetValue(input, new Vector2(-5f, -5f));
            Tick(rig, "UpdateLookAndRecoil", dt);
            Vector2 correction = rig.CurrentRecoilDegrees - prior + new Vector2(-rig.PitchDegrees, rig.YawDegrees);
            // Compare with the same spring tick under zero input. A correction must not be filtered.
            var reference = new GameObject("Control");
            reference.SetActive(false);
            try
            {
                var control = reference.AddComponent<TacOpsCameraRig>();
                control.AddRecoil(3f, 2f, 28f, 12f, .1f, 0f);
                for(int i=0;i<=fps/16;i++) Tick(control, "UpdateLookAndRecoil", dt);
                correction -= control.CurrentRecoilDegrees - prior;
            }
            finally { UnityEngine.Object.DestroyImmediate(reference); }
            test((correction + Vector2.one * .6f).sqrMagnitude < .00001f, $"counter {fps} fps {correction:F4}");
            look.SetValue(input, Vector2.zero);
            for(int i=0;i<fps*2;i++) Tick(rig,"UpdateLookAndRecoil",dt);
            test(rig.CurrentRecoilDegrees.sqrMagnitude < .00001f && Mathf.Abs(rig.PitchDegrees)+Mathf.Abs(rig.YawDegrees)<.001f,
                $"return {fps} fps");
            // A long spray must recover without dragging aim down several degrees in one frame.
            rig.AddRecoil(22f,0f,28f,12f,.1f,0f);
            float maxReturn=0;
            for(int i=0;i<fps*2;i++)
            {
                float last = rig.CurrentRecoilDegrees.x;
                Tick(rig,"UpdateLookAndRecoil",dt);
                maxReturn=Mathf.Max(maxReturn,(last-rig.CurrentRecoilDegrees.x)*fps);
            }
            test(maxReturn<=64.01f && rig.CurrentRecoilDegrees.sqrMagnitude<.00001f,
                $"long burst return {fps} fps peak {maxReturn:F1} deg/s");
            Set(rig,"playerYawRoot",root.transform);
            var pivot = new GameObject("Eye").transform;
            pivot.SetParent(root.transform,false);
            var holder = new GameObject("Effects").transform;
            holder.SetParent(pivot,false);
            Set(rig,"cameraPitchPivot",pivot);
            Set(rig,"cameraEffectsHolder",holder);
            Set(rig,"_scopeSwayPitch",-2f);
            Set(rig,"_currentLeanOffsetX",.24f);
            Set(rig,"_fireShakeEuler",new Vector3(1,2,3));
            Set(rig,"_fireShakePosZ",-.02f);
            Tick(rig,"ApplyCameraTransforms");
            Ray ray = rig.ShotRay(holder);
            test(Vector3.Angle(ray.direction, Quaternion.Euler(-2,0,0)*Vector3.forward)<.05f &&
                Mathf.Abs(ray.origin.x-.24f)<.001f && Vector3.Angle(ray.direction, holder.forward)>1f,
                $"isolated shot {fps} fps");
            var settings = UserSettingsData.Default;
            settings.ShakeReduction=2;
            Tick(rig,"HandleSettingsChanged",settings);
            Tick(rig,"ApplyCameraTransforms");
            test(Vector3.Angle(ray.direction,holder.forward)<.05f && Vector3.Distance(ray.origin,holder.position)<.001f,
                $"zero shake {fps} fps");
            var motor = root.AddComponent<TacOpsPlayerMotor>();
            Set(motor,"_isGrounded",true);
            Set(motor,"_planarVelocity",Vector3.right * 4.8f);
            for(int i=0;i<Mathf.CeilToInt(fps / 15f);i++) Tick(motor,"IntegrateLocomotion",Vector3.zero,dt);
            test(motor.PlanarSpeed < .50f, $"release {fps} fps {motor.PlanarSpeed:F3} m/s");
            var model = root.AddComponent<ProceduralWeaponRig>();
            Set(model,"_lookDelta",new Vector2(240f/fps,0));
            for(int i=0;i<fps;i++) Tick(model,"UpdateSway",dt);
            float sway = Get<Vector3>(model,"_swayPos").x;
            test(Mathf.Abs(sway + .0088f)<.0003f,$"constant pan {fps} fps {sway * 1000:F2} mm");
            Set(model,"_lookDelta",new Vector2(5400f/fps,0));
            Tick(model,"UpdateSway",dt);
            float whip = Get<Vector3>(model,"_swayPos").magnitude;
            Set(model,"_lookDelta",Vector2.zero);
            float peak=Get<float>(model,"_turnPeak");
            Tick(model,"UpdateSway",dt);
            float caught=Get<Vector3>(model,"_swayPos").magnitude;
            Set(model,"_turnPeak",0f);
            Set(model,"_swayPos",Vector3.right*whip);
            Tick(model,"UpdateSway",dt);
            float normal=Get<Vector3>(model,"_swayPos").magnitude;
            test(peak>35f && caught<normal,$"turn release {fps} fps {normal*1000:F2} -> {caught*1000:F2} mm");
        }

        static void CheckKick(GameObject root, Action<bool,string> test)
        {
            var model = root.AddComponent<ProceduralWeaponRig>();
            var data = ScriptableObject.CreateInstance<WeaponDataSO>();
            try
            {
                data.WeaponId = WeaponId.M4A1;
                model.TriggerRecoilKick(data,0);
                float peak=0, angle=0, elapsed=0, remaining=0;
                for(int i=0;i<=144;i++)
                {
                    float z=-(Get<Vector3>(model,"_recoilPos")+Get<Vector3>(model,"_recoilSettlePos")).z;
                    if(z>peak){peak=z;elapsed=i/480f;}
                    angle=Mathf.Max(angle,-(Get<Vector3>(model,"_recoilEuler")+Get<Vector3>(model,"_recoilSettleEuler")).x);
                    if(i==96)remaining=Mathf.Abs(z);
                    Tick(model,"UpdateRecoilSpring",1f/480f);
                }
                test(peak>=.02f && peak<=.04f && angle>=2f && angle<=5f && elapsed>=.015f && elapsed<=.031f && remaining<peak*.1f,
                    $"rifle {100*peak:F2} cm {angle:F2} deg {1000*elapsed:F1} ms remaining {100*remaining/peak:F1}%");
            }
            finally {UnityEngine.Object.DestroyImmediate(data);}
        }

        static void CheckPellets(GameObject root, Action<bool,string> test)
        {
            // An entire shotgun blast into one helmet still represents a single contact sound.
            var audio = root.AddComponent<TacOpsAudioManager>();
            var empty = ScriptableObject.CreateInstance<TacOpsAudioLibrarySO>();
            try
            {
                Set(audio, "library", empty);
                Set(audio, "_initialized", true);
                for (int i=0;i<8;i++) audio.PlayHitFeedbackV10(true, true, false, -1);
                int contacts = 1 + Get<int>(audio, "_autoBurstHitCount"); // zero-based pitch step
                test(contacts == 1, $"eight simultaneous pellets counted as {contacts} audio hits");
            }
            finally { UnityEngine.Object.DestroyImmediate(empty); }
        }

        static void CheckSwitches(Action<bool,string> test)
        {
            var policy=typeof(TacOpsWeaponController).GetMethod("SwapPhases",BindingFlags.NonPublic|BindingFlags.Static);
            (float stow,float draw) Phases(float from,float to,bool pistol=false,bool empty=false)
                => ((float,float))policy.Invoke(null,new object[]{from,to,pistol,empty});
            var pistol=Phases(.26f,.18f,true);
            var empty=Phases(.26f,.18f,true,true);
            var rifle=Phases(.26f,.28f);
            var heavy=Phases(.26f,.36f);
            var reverse=Phases(.36f,.26f);
            float sidearm=pistol.stow+pistol.draw, emergency=empty.stow+empty.draw;
            float normal=rifle.stow+rifle.draw, support=heavy.stow+heavy.draw;
            test(sidearm>.31f && sidearm<.38f && emergency>.25f && emergency<sidearm-.04f,
                $"sidearm {sidearm:F3}s empty {emergency:F3}s");
            test(normal>.40f && normal<.46f && support>normal && support<.54f,
                $"rifle {normal:F3}s support {support:F3}s");
            test(reverse.stow>rifle.stow && reverse.draw<heavy.draw,"independent stow and raise");
            foreach(int fps in new[]{30,60,144,240})
            {
                float dt=1f/fps;
                bool aligned=true;
                foreach(var p in new[]{pistol,empty,rifle,heavy,reverse})
                {
                    float handoff=Mathf.Ceil(p.stow*fps)*dt;
                    float finish=handoff+Mathf.Ceil((p.draw-(handoff-p.stow))*fps)*dt;
                    aligned &= finish>=p.stow+p.draw-.00001f && finish<p.stow+p.draw+dt+.00001f;
                }
                test(aligned,$"swap boundary {fps} fps");
            }
        }

        static void CheckCarry(Action<bool,string> test)
        {
            float Dip(WeaponId id, int fps, float ads, bool soft=false, bool slide=false)
            {
                var root = new GameObject("Inertia check");
                root.SetActive(false);
                var data = ScriptableObject.CreateInstance<WeaponDataSO>();
                try
                {
                    data.WeaponId = id;
                    var rig = root.AddComponent<ProceduralWeaponRig>();
                    Set(rig,"_activeData",data);
                    Set(rig,"_adsEasedBlend",ads);
                    Set(rig,"_wasGroundedMotion",false);
                    Set(rig,"_peakAirborneFallSpeed",8f);
                    Set(rig,"_softLanding",soft);
                    Set(rig,"_isSliding",slide);
                    float peak = 0;
                    for (int i=0; i<fps; i++)
                    {
                        Tick(rig,"UpdateMotionInertiaAndVault",1f/fps);
                        peak = Mathf.Max(peak, -Get<Vector3>(rig,"_inertiaPos").y * 1000f);
                    }
                    if (Get<Vector3>(rig,"_inertiaPos").magnitude > .00015f)
                        throw new InvalidOperationException("Residual motion " + id);
                    return peak;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(data);
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
            float smgRef=Dip(WeaponId.MP7,240,0), heavyRef=Dip(WeaponId.MG55,240,0);
            foreach(int fps in new[]{30, 60, 144, 240})
            {
                float smg=Dip(WeaponId.MP7, fps,0), rifle=Dip(WeaponId.M4A1,fps,0);
                float lmg=Dip(WeaponId.MG55,fps,0), sniper=Dip(WeaponId.Oryx,fps,0);
                float cushioned=Dip(WeaponId.M4A1,fps,0,true);
                float slide=Dip(WeaponId.M4A1,fps,0,true,true);
                test(slide>0 && slide<cushioned && cushioned<rifle*.65f,
                    $"plant {fps}fps normal {rifle:F2} soft {cushioned:F2} slide {slide:F2} mm");
                test(smg<rifle && rifle<sniper && sniper<lmg && lmg<52,
                    $"landing {fps}fps SMG {smg:F2} rifle {rifle:F2} sniper {sniper:F2} LMG {lmg:F2} mm");
                test(Mathf.Abs(smg/smgRef-1)<.055f && Mathf.Abs(lmg/heavyRef-1)<.055f,
                    $"landing stays within 5.5 percent of 240fps at {fps}fps");
                test(Mathf.Abs(Dip(WeaponId.MP7,fps,1)-Dip(WeaponId.MG55,fps,1))<.01f,
                    $"ADS landing mass attenuated at {fps}fps");
            }
        }

        static void CheckResponse(Action<bool,string> test)
        {
            Vector3 React(HitZone zone, float x, float force, float stride, string field)
            {
                var root = new GameObject("Hit check");
                root.SetActive(false);
                try
                {
                    var a = root.AddComponent<TacOps.AI.TacOpsEnemyAnimator>();
                    UnityEngine.Random.InitState(700);
                    a.TriggerHitReaction(zone,Vector3.back,new Vector3(x,1,0),false,
                        zone==HitZone.Limb,false,force,Vector3.right*stride);
                    return Get<Vector3>(a,field);
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            const string chest="_localTorsoFlinchEuler", brace="_catchEuler";
            float left=React(HitZone.Torso,-.2f,1,0,chest).y;
            float right=React(HitZone.Torso,.2f,1,0,chest).y;
            test(left<0 && right>0,$"opposite shoulder yaw {left:F1} / {right:F1}");
            float light=React(HitZone.Torso,0,.68f,0,chest).x;
            float heavy=React(HitZone.Torso,0,1.34f,0,chest).x;
            test(heavy<light*1.6f && light<0,$"light / heavy chest pitch {light:F1} / {heavy:F1}");
            float reverse=React(HitZone.Limb,.16f,1,-6,brace).z;
            float running=React(HitZone.Limb,.16f,1,6,brace).z;
            test(reverse>0 && running<0,$"stride changes brace direction {reverse:F1} / {running:F1}");
            var head=React(HitZone.Head,.14f,1.45f,2,"_localHeadFlinchVel");
            test(head.x<0 && Mathf.Abs(head.x)<=560f,"head reaction bounded");
        }

        static void CheckTransitions(Action<bool,string> test)
        {
            var go = new GameObject("Shot transitions");
            go.SetActive(false);
            try
            {
                var motor = go.AddComponent<TacOpsPlayerMotor>();
                var rig = go.AddComponent<ProceduralWeaponRig>();
                foreach(int fps in new[]{30,60,144,240})
                {
                    float step = 1f / (.15f * fps);
                    Tick(rig,"AdvanceSight",false,1f);
                    for(int i=0;i<Mathf.CeilToInt(.06f*fps);i++) Tick(rig,"AdvanceSight",true,step);
                    float before = rig.AdsVisualBlend;
                    Tick(rig,"AdvanceSight",false,.0001f);
                    float reverse = rig.AdsVisualBlend;
                    Tick(rig,"AdvanceSight",true,.0001f);
                    test(reverse<before && before-reverse<.0004f && Mathf.Abs(rig.AdsVisualBlend-before)<.0004f,
                        $"ADS interrupted {fps} fps {before:F5} -> {reverse:F5}");
                    Tick(rig,"AdvanceSight",true,1f);
                    Set(rig,"_slideBlend",.85f);
                    Set(rig,"_tacSprintBlend",.92f);
                    Tick(rig,"UpdateStanceBlends",1f/fps);
                    test(Get<float>(rig,"_slideBlend")==0 && Get<float>(rig,"_tacSprintBlend")==0,
                        $"clear optic after slide and sprint {fps} fps");
                }
                Set(motor,"_isGrounded",true);
                Set(motor,"_isSliding",true);
                Set(motor,"_slideDirection",go.transform.forward);
                Set(motor,"_slideTimer",.025f);
                float start = motor.SlideSupport;
                Set(motor,"_slideTimer",.31f);
                float straight = motor.SlideSupport;
                go.transform.rotation=Quaternion.Euler(0,115,0);
                float turn = motor.SlideSupport;
                test(start==0 && straight>.99f && turn<.34f,"slide direction controls support");
                Set(motor,"_isSliding",false);
                Set(motor,"_brakeTime",.07f);
                Set(motor,"_planarVelocity",Vector3.right*4f);
                float braking=motor.FootPlant;
                Set(motor,"_planarVelocity",Vector3.zero);
                test(braking==0 && motor.FootPlant==1,"brake rewards real stop only");
                Set(motor,"_isGrounded",false);
                test(motor.FootPlant==0,"no airborne brace");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        static void CheckArsenal(Action<bool,string> test)
        {
            foreach(var id in TacOpsWeaponPresets.ArsenalSlotOrder)
            {
                var data=TacOpsWeaponPresets.CreateRuntimePreset(id);
                var go=new GameObject("Action test");
                go.SetActive(false);
                try
                {
                    var rig=go.AddComponent<ProceduralWeaponRig>();
                    rig.TriggerRecoilKick(data,0f);
                    float peak=0,flip=0;
                    for(int i=0;i<180;i++)
                    {
                        Tick(rig,"UpdateRecoilSpring",1f/240f);
                        peak=Mathf.Max(peak,-(Get<Vector3>(rig,"_recoilPos")+Get<Vector3>(rig,"_recoilSettlePos")).z);
                        flip=Mathf.Max(flip,-(Get<Vector3>(rig,"_recoilEuler")+Get<Vector3>(rig,"_recoilSettleEuler")).x);
                    }
                    float residual=(Get<Vector3>(rig,"_recoilPos")+Get<Vector3>(rig,"_recoilSettlePos")).magnitude;
                    test(peak>.011f && peak<.082f && flip>1f && flip<11f && residual<.001f,
                        $"impulse {data.DisplayName} {peak*1000:F1} mm {flip:F2} deg at hip, residual {residual*1000:F2} mm");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                    UnityEngine.Object.DestroyImmediate(data);
                }
            }
        }

        public static void Check()
        {
            int failed=0;
            void Test(bool pass,string detail)
            {
                if (!pass) failed++;
                Debug.Log($"[Feel] {(pass ? "PASS" : "FAIL")} {detail}");
            }
            var state = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(42);
                CheckSwitches(Test);
                CheckCarry(Test);
                CheckResponse(Test);
                CheckTransitions(Test);
                CheckArsenal(Test);
                foreach(int fps in new[]{30,60,144,240,0})
                {
                    var root=new GameObject("Feel audit");
                    root.SetActive(false);
                    try
                    {
                        if(fps>0) CheckInput(root,fps,Test);
                        else
                        {
                            CheckKick(root,Test);
                            CheckPellets(root,Test);
                        }
                    }
                    finally {UnityEngine.Object.DestroyImmediate(root);}
                }
            }
            finally {UnityEngine.Random.state=state;}
            if(failed>0)throw new InvalidOperationException($"[Feel] {failed} failed");
        }
    }
}

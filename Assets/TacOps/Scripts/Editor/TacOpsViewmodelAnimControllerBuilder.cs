using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using TacOps.Contracts;
using TacOps.Weapons;

namespace TacOps.Editor
{
    /// <summary>
    /// Idempotent Editor builder for the Phase 7B unified skinned first-person viewmodel rigs
    /// (<c>Assets/TacOps/Models/Weapons/VM_Rig_{M4A1,MP7,M1911}.fbx</c>) and their Generic
    /// AnimatorControllers (<c>Assets/TacOps/Animations/VM_{M4A1,MP7,M1911}.controller</c>).
    /// Configures Generic rigs with <c>optimizeGameObjects = false</c> so live sockets
    /// (<c>Camera_Anim</c>, <c>MuzzleSocket</c>, <c>EjectSocket</c>, <c>OpticSightAnchor</c>,
    /// <c>LaserEmitter</c>, <c>BoltCarrier</c>/<c>Slide</c>) stay accessible at runtime, applies
    /// 0.05 compression tolerances for zero hand-to-magazine drift, and bakes synced reload
    /// AnimationEvents directly onto <c>Reload_Tactical</c> and <c>Reload_Empty</c> clips.
    /// </summary>
    public static class TacOpsViewmodelAnimControllerBuilder
    {
        public const string AnimationsFolder = "Assets/TacOps/Animations";
        public const string M4A1FbxPath = "Assets/TacOps/Models/Weapons/VM_Rig_M4A1.fbx";
        public const string MP7FbxPath = "Assets/TacOps/Models/Weapons/VM_Rig_MP7.fbx";
        public const string M1911FbxPath = "Assets/TacOps/Models/Weapons/VM_Rig_M1911.fbx";
        public const string M870FbxPath = "Assets/TacOps/Models/Weapons/VM_Rig_M870_Breacher.fbx";
        public const string HC50FbxPath = "Assets/TacOps/Models/Weapons/VM_Rig_HC50.fbx";
        public const string KR76FbxPath = "Assets/TacOps/Models/Weapons/VM_Rig_KR76.fbx";
        public const string MG55FbxPath = "Assets/TacOps/Models/Weapons/VM_Rig_MG55.fbx";
        public const string SR7FbxPath = "Assets/TacOps/Models/Weapons/VM_Rig_SR7.fbx";

        public const string M4A1ControllerPath = "Assets/TacOps/Animations/VM_M4A1.controller";
        public const string MP7ControllerPath = "Assets/TacOps/Animations/VM_MP7.controller";
        public const string M1911ControllerPath = "Assets/TacOps/Animations/VM_M1911.controller";
        public const string M870ControllerPath = "Assets/TacOps/Animations/VM_M870.controller";
        public const string HC50ControllerPath = "Assets/TacOps/Animations/VM_HC50.controller";
        public const string KR76ControllerPath = "Assets/TacOps/Animations/VM_KR76.controller";
        public const string MG55ControllerPath = "Assets/TacOps/Animations/VM_MG55.controller";
        public const string SR7ControllerPath = "Assets/TacOps/Animations/VM_SR7.controller";

        private const float CompressionErrorTolerance = 0.05f;

        private readonly struct ViewmodelRigSpec
        {
            public readonly WeaponId WeaponId;
            public readonly string FbxPath;
            public readonly string ControllerPath;

            public ViewmodelRigSpec(WeaponId weaponId, string fbxPath, string controllerPath)
            {
                WeaponId = weaponId;
                FbxPath = fbxPath;
                ControllerPath = controllerPath;
            }
        }

        private static readonly ViewmodelRigSpec[] RigSpecs =
        {
            new ViewmodelRigSpec(WeaponId.M1911, M1911FbxPath, M1911ControllerPath),
            new ViewmodelRigSpec(WeaponId.HC50,  HC50FbxPath,  HC50ControllerPath),
            new ViewmodelRigSpec(WeaponId.MP7,   MP7FbxPath,   MP7ControllerPath),
            new ViewmodelRigSpec(WeaponId.M870,  M870FbxPath,  M870ControllerPath),
            new ViewmodelRigSpec(WeaponId.M4A1,  M4A1FbxPath,  M4A1ControllerPath),
            new ViewmodelRigSpec(WeaponId.KR76,  KR76FbxPath,  KR76ControllerPath),
            new ViewmodelRigSpec(WeaponId.MG55,  MG55FbxPath,  MG55ControllerPath),
            new ViewmodelRigSpec(WeaponId.SR7,   SR7FbxPath,   SR7ControllerPath)
        };

        [MenuItem("TacOps/Build Viewmodel Anim Controllers")]
        public static void BuildAll()
        {
            Dictionary<WeaponId, RuntimeAnimatorController> controllers = BuildAllControllers();
            Debug.Log($"[TacOpsViewmodelAnimControllerBuilder] Built/verified {controllers.Count}/{RigSpecs.Length} viewmodel AnimatorControllers.");
        }

        /// <summary>
        /// Configures ModelImporters and builds/updates AnimatorControllers for every present
        /// <c>VM_Rig_{M4A1,MP7,M1911}.fbx</c>. Gracefully skips any FBX not yet on disk.
        /// </summary>
        public static Dictionary<WeaponId, RuntimeAnimatorController> BuildAllControllers()
        {
            EnsureFolderPath(AnimationsFolder);
            var built = new Dictionary<WeaponId, RuntimeAnimatorController>();

            for (int i = 0; i < RigSpecs.Length; i++)
            {
                ViewmodelRigSpec spec = RigSpecs[i];
                if (!(AssetImporter.GetAtPath(spec.FbxPath) is ModelImporter))
                {
                    Debug.Log($"[TacOpsViewmodelAnimControllerBuilder] Skipping {spec.WeaponId}: FBX not found at '{spec.FbxPath}'.");
                    continue;
                }

                ConfigureViewmodelImporter(spec.WeaponId, spec.FbxPath);
                RuntimeAnimatorController controller = BuildOrUpdateController(spec);
                if (controller != null)
                {
                    built[spec.WeaponId] = controller;
                }
            }

            if (built.Count > 0)
            {
                AssetDatabase.SaveAssets();
            }

            return built;
        }

        public static string GetFbxPath(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.MP7:   return MP7FbxPath;
                case WeaponId.M1911: return M1911FbxPath;
                case WeaponId.M870:  return M870FbxPath;
                case WeaponId.HC50:  return HC50FbxPath;
                case WeaponId.KR76:  return KR76FbxPath;
                case WeaponId.MG55:  return MG55FbxPath;
                case WeaponId.SR7:   return SR7FbxPath;
                case WeaponId.M4A1:
                default:             return M4A1FbxPath;
            }
        }

        public static string GetControllerPath(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.MP7:   return MP7ControllerPath;
                case WeaponId.M1911: return M1911ControllerPath;
                case WeaponId.M870:  return M870ControllerPath;
                case WeaponId.HC50:  return HC50ControllerPath;
                case WeaponId.KR76:  return KR76ControllerPath;
                case WeaponId.MG55:  return MG55ControllerPath;
                case WeaponId.SR7:   return SR7ControllerPath;
                case WeaponId.M4A1:
                default:             return M4A1ControllerPath;
            }
        }

        public static RuntimeAnimatorController LoadController(WeaponId weaponId)
        {
            return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(GetControllerPath(weaponId));
        }

        /// <summary>
        /// Ensures every present viewmodel FBX has Mesh Read/Write enabled so runtime and 3D Loadout
        /// preview can strip static baked rail-laser islands cleanly when Tactical Laser is unequipped.
        /// </summary>
        public static int EnsureAllViewmodelMeshesReadable()
        {
            int updated = 0;
            for (int i = 0; i < RigSpecs.Length; i++)
            {
                ModelImporter importer = AssetImporter.GetAtPath(RigSpecs[i].FbxPath) as ModelImporter;
                if (importer == null || importer.isReadable)
                {
                    continue;
                }

                importer.isReadable = true;
                importer.SaveAndReimport();
                updated++;
            }

            if (updated > 0)
            {
                Debug.Log($"[TacOpsViewmodelAnimControllerBuilder] Enabled isReadable=true on {updated} viewmodel FBX importer(s).");
            }

            return updated;
        }

        /// <summary>
        /// Configures a single unified viewmodel FBX ModelImporter:
        /// Generic rig, CreateFromThisModel Avatar, optimizeGameObjects = false, Optimal compression with
        /// 0.05 position/rotation/scale error, clean stripped clip names, and baked reload AnimationEvents.
        /// </summary>
        public static bool ConfigureViewmodelImporter(WeaponId weaponId, string fbxPath)
        {
            if (string.IsNullOrEmpty(fbxPath))
            {
                return false;
            }

            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                return false;
            }

            bool rigChanged = false;
            if (!importer.importAnimation)
            {
                importer.importAnimation = true;
                rigChanged = true;
            }
            if (importer.animationType != ModelImporterAnimationType.Generic)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                rigChanged = true;
            }
            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                rigChanged = true;
            }
            if (importer.optimizeGameObjects)
            {
                importer.optimizeGameObjects = false;
                rigChanged = true;
            }
            if (!importer.isReadable)
            {
                importer.isReadable = true;
                rigChanged = true;
            }
            if (!string.IsNullOrEmpty(importer.motionNodeName))
            {
                importer.motionNodeName = string.Empty;
                rigChanged = true;
            }
            if (!importer.resampleCurves)
            {
                importer.resampleCurves = true;
                rigChanged = true;
            }
            if (importer.animationCompression != ModelImporterAnimationCompression.Optimal)
            {
                importer.animationCompression = ModelImporterAnimationCompression.Optimal;
                rigChanged = true;
            }
            if (!Mathf.Approximately(importer.animationPositionError, CompressionErrorTolerance))
            {
                importer.animationPositionError = CompressionErrorTolerance;
                rigChanged = true;
            }
            if (!Mathf.Approximately(importer.animationRotationError, CompressionErrorTolerance))
            {
                importer.animationRotationError = CompressionErrorTolerance;
                rigChanged = true;
            }
            if (!Mathf.Approximately(importer.animationScaleError, CompressionErrorTolerance))
            {
                importer.animationScaleError = CompressionErrorTolerance;
                rigChanged = true;
            }

            // Reimport once if rig mode changed so Unity populates defaultClipAnimations cleanly.
            if (rigChanged || importer.defaultClipAnimations == null || importer.defaultClipAnimations.Length == 0)
            {
                importer.SaveAndReimport();
                importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                {
                    return false;
                }
            }

            ModelImporterClipAnimation[] sourceClips = importer.defaultClipAnimations;
            if (sourceClips == null || sourceClips.Length == 0)
            {
                sourceClips = importer.clipAnimations;
            }
            if (sourceClips == null || sourceClips.Length == 0)
            {
                return rigChanged;
            }

            ModelImporterClipAnimation[] configured = new ModelImporterClipAnimation[sourceClips.Length];
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < sourceClips.Length; i++)
            {
                ModelImporterClipAnimation src = sourceClips[i];
                string canonicalName = NormalizeClipName(string.IsNullOrEmpty(src.takeName) ? src.name : src.takeName);
                if (!seenNames.Add(canonicalName))
                {
                    canonicalName = NormalizeClipName(src.name);
                }

                bool shouldLoop = ShouldClipLoop(canonicalName);
                AnimationEvent[] clipEvents = BuildClipAnimationEvents(weaponId, canonicalName);

                ModelImporterClipAnimation clip = new ModelImporterClipAnimation
                {
                    name = canonicalName,
                    takeName = src.takeName,
                    firstFrame = src.firstFrame,
                    lastFrame = src.lastFrame,
                    loopTime = shouldLoop,
                    loopPose = shouldLoop,
                    cycleOffset = 0f,
                    keepOriginalOrientation = true,
                    keepOriginalPositionY = true,
                    keepOriginalPositionXZ = true,
                    lockRootRotation = true,
                    lockRootHeightY = true,
                    lockRootPositionXZ = true,
                    wrapMode = shouldLoop ? WrapMode.Loop : WrapMode.Once,
                    events = clipEvents
                };

                configured[i] = clip;
            }

            if (ClipsDiffer(importer.clipAnimations, configured))
            {
                importer.clipAnimations = configured;
                importer.SaveAndReimport();
                return true;
            }

            return rigChanged;
        }

        /// <summary>
        /// Wires a unified viewmodel prefab's Animator, sets <c>AlwaysAnimate</c> and <c>applyRootMotion = false</c>,
        /// marks all <c>SkinnedMeshRenderer</c>s <c>updateWhenOffscreen = true</c>, and attaches
        /// <c>TacOpsViewmodelAnimEventRelay</c> directly to the Animator's GameObject.
        /// </summary>
        public static bool BindViewmodelPrefabAnimator(GameObject prefabRoot, RuntimeAnimatorController controller)
        {
            if (prefabRoot == null)
            {
                return false;
            }

            bool boundAnimator = false;
            Animator[] animators = prefabRoot.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                Animator anim = animators[i];
                if (anim == null) continue;

                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.updateMode = AnimatorUpdateMode.Normal;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                if (anim.GetComponent<TacOpsViewmodelAnimEventRelay>() == null)
                {
                    anim.gameObject.AddComponent<TacOpsViewmodelAnimEventRelay>();
                }

                boundAnimator = true;
            }

            SkinnedMeshRenderer[] skinnedRenderers = prefabRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinnedRenderers.Length; i++)
            {
                if (skinnedRenderers[i] != null)
                {
                    skinnedRenderers[i].updateWhenOffscreen = true;
                }
            }

            return boundAnimator;
        }

        private static RuntimeAnimatorController BuildOrUpdateController(ViewmodelRigSpec spec)
        {
            Dictionary<string, AnimationClip> clips = LoadClipsFromFbx(spec.FbxPath);
            if (clips.Count == 0)
            {
                Debug.LogWarning($"[TacOpsViewmodelAnimControllerBuilder] No AnimationClips found in '{spec.FbxPath}'; skipping controller '{spec.ControllerPath}'.");
                return null;
            }

            AnimationClip anyFallback = null;
            foreach (KeyValuePair<string, AnimationClip> kvp in clips)
            {
                if (kvp.Value != null)
                {
                    anyFallback = kvp.Value;
                    break;
                }
            }

            AnimationClip idleClip = FindClip(clips, "Idle_Loop") ?? anyFallback;
            AnimationClip reloadTacClip = FindClip(clips, "Reload_Tactical", "Idle_Loop") ?? idleClip;
            AnimationClip reloadEmptyClip = FindClip(clips, "Reload_Empty", "Reload_Tactical", "Idle_Loop") ?? reloadTacClip;
            AnimationClip equipClip = FindClip(clips, "Equip", "Idle_Loop") ?? idleClip;
            clips.TryGetValue("Fire_Pump", out AnimationClip firePumpClip);
            if (firePumpClip == null && spec.WeaponId == WeaponId.M870)
            {
                firePumpClip = FindClip(clips, "Fire_Pump", "Idle_Loop") ?? idleClip;
            }

            if (idleClip == null || reloadTacClip == null || reloadEmptyClip == null || equipClip == null)
            {
                Debug.LogWarning($"[TacOpsViewmodelAnimControllerBuilder] Could not resolve required non-null clips for '{spec.FbxPath}'.");
                return null;
            }

            // Update existing AnimatorController IN-PLACE to preserve its GUID across rebuilds
            // (deleting & recreating changes the GUID and can leave nested prefab overrides stale/null).
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(spec.ControllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(spec.ControllerPath);
            }
            if (controller == null)
            {
                throw new InvalidOperationException($"[TacOpsViewmodelAnimControllerBuilder] Failed to create/load AnimatorController at '{spec.ControllerPath}'.");
            }

            // Clear any extra layers, parameters, and existing states cleanly on Base Layer
            while (controller.layers != null && controller.layers.Length > 1)
            {
                controller.RemoveLayer(controller.layers.Length - 1);
            }
            while (controller.parameters != null && controller.parameters.Length > 0)
            {
                controller.RemoveParameter(controller.parameters.Length - 1);
            }

            AnimatorControllerLayer baseLayer = controller.layers[0];
            baseLayer.name = "Base Layer";
            baseLayer.defaultWeight = 1f;
            baseLayer.blendingMode = AnimatorLayerBlendingMode.Override;
            baseLayer.avatarMask = null;

            AnimatorStateMachine sm = baseLayer.stateMachine;
            sm.name = "Base Layer";
            sm.defaultState = null;

            AnimatorStateTransition[] anyTransitions = sm.anyStateTransitions;
            for (int i = 0; i < anyTransitions.Length; i++)
            {
                sm.RemoveAnyStateTransition(anyTransitions[i]);
            }
            AnimatorTransition[] entryTransitions = sm.entryTransitions;
            for (int i = 0; i < entryTransitions.Length; i++)
            {
                sm.RemoveEntryTransition(entryTransitions[i]);
            }
            ChildAnimatorState[] existingStates = sm.states;
            for (int i = 0; i < existingStates.Length; i++)
            {
                sm.RemoveState(existingStates[i].state);
            }
            ChildAnimatorStateMachine[] existingSubSms = sm.stateMachines;
            for (int i = 0; i < existingSubSms.Length; i++)
            {
                sm.RemoveStateMachine(existingSubSms[i].stateMachine);
            }

            AnimatorState idleState = sm.AddState("Idle_Loop", new Vector3(260f, 120f, 0f));
            idleState.motion = idleClip;
            idleState.speed = 1f;
            idleState.writeDefaultValues = true;

            AnimatorState reloadTacState = sm.AddState("Reload_Tactical", new Vector3(540f, 30f, 0f));
            reloadTacState.motion = reloadTacClip;
            reloadTacState.speed = 1f;
            reloadTacState.writeDefaultValues = true;

            AnimatorState reloadEmptyState = sm.AddState("Reload_Empty", new Vector3(540f, 120f, 0f));
            reloadEmptyState.motion = reloadEmptyClip;
            reloadEmptyState.speed = 1f;
            reloadEmptyState.writeDefaultValues = true;

            AnimatorState equipState = sm.AddState("Equip", new Vector3(540f, 210f, 0f));
            equipState.motion = equipClip;
            equipState.speed = 1f;
            equipState.writeDefaultValues = true;

            AnimatorState firePumpState = null;
            if (firePumpClip != null)
            {
                firePumpState = sm.AddState("Fire_Pump", new Vector3(540f, 300f, 0f));
                firePumpState.motion = firePumpClip;
                firePumpState.speed = 1f;
                firePumpState.writeDefaultValues = true;
            }

            sm.defaultState = idleState;

            ConfigureExitTransition(reloadTacState.AddTransition(idleState), 0.96f, 0.06f);
            ConfigureExitTransition(reloadEmptyState.AddTransition(idleState), 0.96f, 0.06f);
            ConfigureExitTransition(equipState.AddTransition(idleState), 0.94f, 0.06f);
            if (firePumpState != null)
            {
                ConfigureExitTransition(firePumpState.AddTransition(idleState), 0.95f, 0.05f);
            }

            controller.layers = new[] { baseLayer };
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimationEvent[] BuildClipAnimationEvents(WeaponId weaponId, string canonicalClipName)
        {
            if (string.Equals(canonicalClipName, "Fire", StringComparison.OrdinalIgnoreCase))
            {
                if (weaponId == WeaponId.SR7)
                {
                    // SR-7 Fire (42f @ 60fps = 0.70s): F17 bolt-lift & cycle cue
                    return new[] { CreateFoleyEvent(17f / 42f, "BoltSlap") };
                }
                return Array.Empty<AnimationEvent>();
            }

            if (string.Equals(canonicalClipName, "Fire_Pump", StringComparison.OrdinalIgnoreCase))
            {
                if (weaponId == WeaponId.M870)
                {
                    // M870 Fire_Pump (39f @ 60fps = 0.65s): F10 PumpBack, F21 PumpForward
                    return new[]
                    {
                        CreateFoleyEvent(10f / 39f, "PumpBack"),
                        CreateFoleyEvent(21f / 39f, "PumpForward")
                    };
                }
                return Array.Empty<AnimationEvent>();
            }

            if (string.Equals(canonicalClipName, "Reload_Tactical", StringComparison.OrdinalIgnoreCase))
            {
                switch (weaponId)
                {
                    case WeaponId.M870:
                        // M870 Tactical (114f @ 60fps = 1.90s): F30/56/82 ShellIn, F86 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(30f / 114f, "ShellIn"),
                            CreateFoleyEvent(56f / 114f, "ShellIn"),
                            CreateFoleyEvent(82f / 114f, "ShellIn"),
                            CreateAmmoCommitEvent(86f / 114f)
                        };

                    case WeaponId.MP7:
                        // MP7 Tactical (99f @ 60fps = 1.65s): F11 MagOut, F56 MagIn, F64 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(11f / 99f, "MagOut"),
                            CreateFoleyEvent(56f / 99f, "MagIn"),
                            CreateAmmoCommitEvent(64f / 99f)
                        };

                    case WeaponId.M1911:
                        // M1911 Tactical (90f @ 60fps = 1.50s): F10 MagOut, F52 MagIn, F59 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(10f / 90f, "MagOut"),
                            CreateFoleyEvent(52f / 90f, "MagIn"),
                            CreateAmmoCommitEvent(59f / 90f)
                        };

                    case WeaponId.HC50:
                        // HC-50 Tactical (96f @ 60fps = 1.60s): F10 MagOut, F54 MagIn, F62 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(10f / 96f, "MagOut"),
                            CreateFoleyEvent(54f / 96f, "MagIn"),
                            CreateAmmoCommitEvent(62f / 96f)
                        };

                    case WeaponId.KR76:
                        // KR-76 Tactical (120f @ 60fps = 2.00s): F16 MagOut, F64 MagIn, F70 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(16f / 120f, "MagOut"),
                            CreateFoleyEvent(64f / 120f, "MagIn"),
                            CreateAmmoCommitEvent(70f / 120f)
                        };

                    case WeaponId.MG55:
                        // MG-55 Tactical (156f @ 60fps = 2.60s): F42 MagOut, F82 MagIn, F126 BoltSlap (cover close), F130 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(42f / 156f, "MagOut"),
                            CreateFoleyEvent(82f / 156f, "MagIn"),
                            CreateFoleyEvent(126f / 156f, "BoltSlap"),
                            CreateAmmoCommitEvent(130f / 156f)
                        };

                    case WeaponId.SR7:
                        // SR-7 Tactical (126f @ 60fps = 2.10s): F16 MagOut, F68 MagIn, F74 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(16f / 126f, "MagOut"),
                            CreateFoleyEvent(68f / 126f, "MagIn"),
                            CreateAmmoCommitEvent(74f / 126f)
                        };

                    case WeaponId.M4A1:
                    default:
                        // M4A1 Tactical (111f @ 60fps = 1.85s): F14 MagOut, F61 MagIn, F71 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(14f / 111f, "MagOut"),
                            CreateFoleyEvent(61f / 111f, "MagIn"),
                            CreateAmmoCommitEvent(71f / 111f)
                        };
                }
            }

            if (string.Equals(canonicalClipName, "Reload_Empty", StringComparison.OrdinalIgnoreCase))
            {
                switch (weaponId)
                {
                    case WeaponId.M870:
                        // M870 Empty (144f @ 60fps = 2.40s): F31 ShellIn (chamber), F52 PumpForward, F90/114 ShellIn, F118 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(31f / 144f, "ShellIn"),
                            CreateFoleyEvent(52f / 144f, "PumpForward"),
                            CreateFoleyEvent(90f / 144f, "ShellIn"),
                            CreateFoleyEvent(114f / 144f, "ShellIn"),
                            CreateAmmoCommitEvent(118f / 144f)
                        };

                    case WeaponId.MP7:
                        // MP7 Empty (129f @ 60fps = 2.15s): F11 MagOut, F56 MagIn, F93 BoltSlap, F96 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(11f / 129f, "MagOut"),
                            CreateFoleyEvent(56f / 129f, "MagIn"),
                            CreateFoleyEvent(93f / 129f, "BoltSlap"),
                            CreateAmmoCommitEvent(96f / 129f)
                        };

                    case WeaponId.M1911:
                        // M1911 Empty (117f @ 60fps = 1.95s): F10 MagOut, F52 MagIn, F80 BoltSlap (Slide Drop), F84 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(10f / 117f, "MagOut"),
                            CreateFoleyEvent(52f / 117f, "MagIn"),
                            CreateFoleyEvent(80f / 117f, "BoltSlap"),
                            CreateAmmoCommitEvent(84f / 117f)
                        };

                    case WeaponId.HC50:
                        // HC-50 Empty (123f @ 60fps = 2.05s): F10 MagOut, F54 MagIn, F84 BoltSlap (Slide Stop), F88 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(10f / 123f, "MagOut"),
                            CreateFoleyEvent(54f / 123f, "MagIn"),
                            CreateFoleyEvent(84f / 123f, "BoltSlap"),
                            CreateAmmoCommitEvent(88f / 123f)
                        };

                    case WeaponId.KR76:
                        // KR-76 Empty (156f @ 60fps = 2.60s): F16 MagOut, F64 MagIn, F108 BoltSlap (Charging Handle), F113 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(16f / 156f, "MagOut"),
                            CreateFoleyEvent(64f / 156f, "MagIn"),
                            CreateFoleyEvent(108f / 156f, "BoltSlap"),
                            CreateAmmoCommitEvent(113f / 156f)
                        };

                    case WeaponId.MG55:
                        // MG-55 Empty (192f @ 60fps = 3.20s): F42 MagOut, F82 MagIn, F156 BoltSlap, F162 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(42f / 192f, "MagOut"),
                            CreateFoleyEvent(82f / 192f, "MagIn"),
                            CreateFoleyEvent(156f / 192f, "BoltSlap"),
                            CreateAmmoCommitEvent(162f / 192f)
                        };

                    case WeaponId.SR7:
                        // SR-7 Empty (162f @ 60fps = 2.70s): F16 MagOut, F68 MagIn, F122 BoltSlap (Bolt Cycle), F128 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(16f / 162f, "MagOut"),
                            CreateFoleyEvent(68f / 162f, "MagIn"),
                            CreateFoleyEvent(122f / 162f, "BoltSlap"),
                            CreateAmmoCommitEvent(128f / 162f)
                        };

                    case WeaponId.M4A1:
                    default:
                        // M4A1 Empty (141f @ 60fps = 2.35s): F14 MagOut, F61 MagIn, F96 BoltSlap, F101 AmmoCommit
                        return new[]
                        {
                            CreateFoleyEvent(14f / 141f, "MagOut"),
                            CreateFoleyEvent(61f / 141f, "MagIn"),
                            CreateFoleyEvent(96f / 141f, "BoltSlap"),
                            CreateAmmoCommitEvent(101f / 141f)
                        };
                }
            }

            return Array.Empty<AnimationEvent>();
        }

        private static AnimationEvent CreateFoleyEvent(float normalizedTime, string foleyTag)
        {
            return new AnimationEvent
            {
                time = Mathf.Clamp01(normalizedTime),
                functionName = "OnReloadFoley",
                stringParameter = foleyTag
            };
        }

        private static AnimationEvent CreateAmmoCommitEvent(float normalizedTime)
        {
            return new AnimationEvent
            {
                time = Mathf.Clamp01(normalizedTime),
                functionName = "OnReloadAmmoCommitted",
                stringParameter = string.Empty
            };
        }

        private static void ConfigureExitTransition(AnimatorStateTransition transition, float exitTimeNormalized, float durationSeconds)
        {
            transition.hasExitTime = true;
            transition.exitTime = exitTimeNormalized;
            transition.hasFixedDuration = true;
            transition.duration = durationSeconds;
            transition.offset = 0f;
            transition.interruptionSource = TransitionInterruptionSource.Source;
            transition.orderedInterruption = true;
        }

        private static Dictionary<string, AnimationClip> LoadClipsFromFbx(string fbxPath)
        {
            var result = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                AnimationClip clip = assets[i] as AnimationClip;
                if (clip == null || clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string normalized = NormalizeClipName(clip.name);
                if (!result.ContainsKey(clip.name))
                {
                    result[clip.name] = clip;
                }
                if (!result.ContainsKey(normalized))
                {
                    result[normalized] = clip;
                }
            }

            return result;
        }

        private static AnimationClip FindClip(Dictionary<string, AnimationClip> clips, string primaryName, params string[] fallbackNames)
        {
            if (clips.TryGetValue(primaryName, out AnimationClip clip) && clip != null)
            {
                return clip;
            }

            if (fallbackNames != null)
            {
                for (int i = 0; i < fallbackNames.Length; i++)
                {
                    if (clips.TryGetValue(fallbackNames[i], out AnimationClip fb) && fb != null)
                    {
                        Debug.LogWarning($"[TacOpsViewmodelAnimControllerBuilder] Clip '{primaryName}' missing; falling back to '{fallbackNames[i]}'.");
                        return fb;
                    }
                }
            }

            return null;
        }

        private static string NormalizeClipName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName))
            {
                return string.Empty;
            }

            int pipeIndex = rawName.LastIndexOf('|');
            string trimmed = pipeIndex >= 0 && pipeIndex < rawName.Length - 1
                ? rawName.Substring(pipeIndex + 1)
                : rawName;

            return trimmed.Trim();
        }

        private static bool ShouldClipLoop(string clipName)
        {
            if (string.IsNullOrEmpty(clipName))
            {
                return false;
            }

            if (string.Equals(clipName, "Idle_Loop", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(clipName, "Reload_Tactical", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(clipName, "Reload_Empty", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(clipName, "Equip", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(clipName, "Fire_Pump", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(clipName, "Holster", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(clipName, "Melee_Bash", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return clipName.EndsWith("_Loop", StringComparison.OrdinalIgnoreCase);
        }

        private static bool ClipsDiffer(ModelImporterClipAnimation[] existing, ModelImporterClipAnimation[] desired)
        {
            if (existing == null || desired == null || existing.Length != desired.Length)
            {
                return true;
            }

            for (int i = 0; i < desired.Length; i++)
            {
                ModelImporterClipAnimation a = existing[i];
                ModelImporterClipAnimation b = desired[i];
                if (!string.Equals(a.name, b.name, StringComparison.Ordinal) ||
                    !string.Equals(a.takeName, b.takeName, StringComparison.Ordinal) ||
                    a.loopTime != b.loopTime ||
                    a.loopPose != b.loopPose ||
                    !Mathf.Approximately(a.firstFrame, b.firstFrame) ||
                    !Mathf.Approximately(a.lastFrame, b.lastFrame) ||
                    EventsDiffer(a.events, b.events))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool EventsDiffer(AnimationEvent[] existing, AnimationEvent[] desired)
        {
            int countA = existing != null ? existing.Length : 0;
            int countB = desired != null ? desired.Length : 0;
            if (countA != countB)
            {
                return true;
            }

            for (int i = 0; i < countB; i++)
            {
                AnimationEvent a = existing[i];
                AnimationEvent b = desired[i];
                if (!string.Equals(a.functionName, b.functionName, StringComparison.Ordinal) ||
                    !string.Equals(a.stringParameter ?? string.Empty, b.stringParameter ?? string.Empty, StringComparison.Ordinal) ||
                    Mathf.Abs(a.time - b.time) > 0.002f)
                {
                    return true;
                }
            }

            return false;
        }

        private static void EnsureFolderPath(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
            {
                return;
            }

            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}

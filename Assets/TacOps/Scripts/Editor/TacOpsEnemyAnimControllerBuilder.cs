using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace TacOps.Editor
{
    /// <summary>
    /// Idempotent Editor builder for the shared v3 skinned enemy Generic AnimatorController
    /// (<c>Assets/TacOps/Animations/TacOps_Enemy.controller</c>), its arms-only AvatarMask
    /// (<c>Assets/TacOps/Animations/Mask_Enemy_ArmsOnly.mask</c>), and FBX ModelImporter
    /// rig/clip settings (Generic, CreateFromThisModel, optimizeGameObjects = false).
    /// </summary>
    public static class TacOpsEnemyAnimControllerBuilder
    {
        public const string AnimationsFolder = "Assets/TacOps/Animations";
        public const string ControllerAssetPath = "Assets/TacOps/Animations/TacOps_Enemy.controller";
        public const string ArmsOnlyMaskAssetPath = "Assets/TacOps/Animations/Mask_Enemy_ArmsOnly.mask";
        public const string DefaultSampleEnemyFbxPath = "Assets/TacOps/Models/Enemies/Enemy_Rifleman.fbx";

        public static readonly string[] DefaultEnemyFbxPaths =
        {
            "Assets/TacOps/Models/Enemies/Enemy_Rifleman.fbx",
            "Assets/TacOps/Models/Enemies/Enemy_Rusher.fbx",
            "Assets/TacOps/Models/Enemies/Enemy_HeavyGunner.fbx"
        };

        private static readonly HashSet<string> LoopClipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Idle_Loop",
            "Walk_Loop",
            "Jog_Fwd_Loop",
            "Sprint_Loop",
            "Crouch_Idle_Loop",
            "Crouch_Fwd_Loop",
            "Rifle_LowReady_Loop",
            "Rifle_SprintCarry_Loop",
            "Rifle_Aim_Loop"
        };

        private static readonly HashSet<string> OneShotClipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Rifle_Fire",
            "Rifle_Reload",
            "Hit_Chest",
            "Hit_Head",
            "Death01",
            "A_TPose"
        };

        // Clips evaluated on Layer 2 (Additive) use frame 0 of each clip as their additive reference pose
        // so subtracting frame 0 produces pure recoil / stagger deltas with zero T-pose arm drift.
        private static readonly HashSet<string> AdditiveClipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Rifle_Fire",
            "Hit_Chest",
            "Hit_Head"
        };

        private static readonly HashSet<string> ArmRootBoneNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "Shoulder_L",
            "Shoulder_R"
        };

        private static readonly HashSet<string> ExplicitOffBoneNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "Root",
            "Hips",
            "Spine",
            "Chest",
            "UpperChest",
            "Neck",
            "Head",
            "VisorGlintSocket",
            "Thigh_L",
            "Shin_L",
            "Foot_L",
            "Toe_L",
            "Thigh_R",
            "Shin_R",
            "Foot_R",
            "Toe_R"
        };

        [MenuItem("TacOps/Rebuild Enemy Animator Controller")]
        public static void RebuildFromMenu()
        {
            ConfigureAllEnemyModelImporters(DefaultEnemyFbxPaths);
            RuntimeAnimatorController controller = BuildOrUpdateEnemyAnimatorController(DefaultSampleEnemyFbxPath);
            Debug.Log(controller != null
                ? $"[TacOpsEnemyAnimControllerBuilder] Rebuilt {ControllerAssetPath} and {ArmsOnlyMaskAssetPath}."
                : $"[TacOpsEnemyAnimControllerBuilder] Failed to rebuild enemy AnimatorController from {DefaultSampleEnemyFbxPath}.");
        }

        /// <summary>
        /// Configures ModelImporter Generic rig + clip loop/additive settings for every existing FBX in the list.
        /// Safe and idempotent to call before instantiating enemy prefabs in TacOpsSceneBuilder.
        /// </summary>
        public static void ConfigureAllEnemyModelImporters(IEnumerable<string> fbxPaths)
        {
            if (fbxPaths == null)
            {
                return;
            }

            foreach (string path in fbxPaths)
            {
                if (!string.IsNullOrEmpty(path) && AssetImporter.GetAtPath(path) is ModelImporter)
                {
                    ConfigureEnemyModelImporter(path);
                }
            }
        }

        /// <summary>
        /// Configures a single v3 enemy FBX ModelImporter:
        /// Generic rig, CreateFromThisModel Avatar, optimizeGameObjects = false (mandatory for live hitbox/ragdoll bones),
        /// loopTime = true on *_Loop clips, loopTime = false on one-shots, and frame-0 additive reference pose on additive combat clips.
        /// </summary>
        public static bool ConfigureEnemyModelImporter(string fbxPath)
        {
            if (string.IsNullOrEmpty(fbxPath))
            {
                return false;
            }

            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[TacOpsEnemyAnimControllerBuilder] ModelImporter not found at '{fbxPath}'.");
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

            // If rig import mode changed (e.g. from None -> Generic), reimport once first so Unity populates defaultClipAnimations.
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
                bool isAdditive = AdditiveClipNames.Contains(canonicalName);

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
                    hasAdditiveReferencePose = isAdditive,
                    additiveReferencePoseFrame = 0f,
                    wrapMode = shouldLoop ? WrapMode.Loop : WrapMode.Once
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
        /// Configures the sample enemy FBX importer, builds/updates <c>Assets/TacOps/Animations/Mask_Enemy_ArmsOnly.mask</c>,
        /// and builds/updates the 3-layer <c>Assets/TacOps/Animations/TacOps_Enemy.controller</c> shared by all 4 enemy prefabs.
        /// </summary>
        public static RuntimeAnimatorController BuildOrUpdateEnemyAnimatorController(string sampleEnemyFbxPath)
        {
            if (string.IsNullOrEmpty(sampleEnemyFbxPath))
            {
                sampleEnemyFbxPath = DefaultSampleEnemyFbxPath;
            }

            EnsureFolderPath(AnimationsFolder);

            // Ensure sample FBX (and any standard sibling enemy FBXs present in the project) have Generic Avatar + live bones.
            ConfigureEnemyModelImporter(sampleEnemyFbxPath);
            for (int i = 0; i < DefaultEnemyFbxPaths.Length; i++)
            {
                string sibling = DefaultEnemyFbxPaths[i];
                if (!string.Equals(sibling, sampleEnemyFbxPath, StringComparison.OrdinalIgnoreCase) &&
                    AssetImporter.GetAtPath(sibling) is ModelImporter)
                {
                    ConfigureEnemyModelImporter(sibling);
                }
            }

            GameObject samplePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(sampleEnemyFbxPath);
            if (samplePrefab == null)
            {
                throw new InvalidOperationException($"[TacOpsEnemyAnimControllerBuilder] Sample enemy FBX could not be loaded at '{sampleEnemyFbxPath}'.");
            }

            Dictionary<string, AnimationClip> clips = LoadClipsFromFbx(sampleEnemyFbxPath);
            AvatarMask armsOnlyMask = BuildOrUpdateArmsOnlyMask(samplePrefab);

            // Recreate cleanly so repeated builds never accumulate orphaned BlendTree / StateMachine sub-assets.
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(ControllerAssetPath);
            }

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerAssetPath);
            if (controller == null)
            {
                throw new InvalidOperationException($"[TacOpsEnemyAnimControllerBuilder] Failed to create AnimatorController at '{ControllerAssetPath}'.");
            }

            AddControllerParameters(controller);
            BuildControllerLayers(controller, clips, armsOnlyMask);

            EditorUtility.SetDirty(armsOnlyMask);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            return controller;
        }

        /// <summary>
        /// Helper for TacOpsSceneBuilder when assembling enemy prefabs: wires the shared controller onto the
        /// instantiated Model Animator, disables root motion (NavMeshAgent owns world movement), enables AlwaysAnimate,
        /// and sets SkinnedMeshRenderer.updateWhenOffscreen = true so crouched/ragdolled enemies never frustum-cull.
        /// </summary>
        public static void BindEnemyPrefabAnimator(GameObject enemyRoot, RuntimeAnimatorController controller)
        {
            if (enemyRoot == null)
            {
                return;
            }

            Animator[] animators = enemyRoot.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                Animator anim = animators[i];
                if (anim == null)
                {
                    continue;
                }

                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.updateMode = AnimatorUpdateMode.Normal;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            SkinnedMeshRenderer[] skinnedRenderers = enemyRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinnedRenderers.Length; i++)
            {
                if (skinnedRenderers[i] != null)
                {
                    skinnedRenderers[i].updateWhenOffscreen = true;
                }
            }
        }

        private static AvatarMask BuildOrUpdateArmsOnlyMask(GameObject samplePrefab)
        {
            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(ArmsOnlyMaskAssetPath);
            bool created = false;
            if (mask == null)
            {
                mask = new AvatarMask { name = "Mask_Enemy_ArmsOnly" };
                created = true;
            }

            // Set Humanoid body-part flags consistently for clean Inspector preview (Generic rigs use the transform list below).
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                AvatarMaskBodyPart part = (AvatarMaskBodyPart)i;
                bool activePart = part == AvatarMaskBodyPart.LeftArm ||
                                  part == AvatarMaskBodyPart.RightArm ||
                                  part == AvatarMaskBodyPart.LeftFingers ||
                                  part == AvatarMaskBodyPart.RightFingers;
                mask.SetHumanoidBodyPartActive(part, activePart);
            }

            var entries = new List<(string path, bool active)>(96);
            CollectTransformMaskEntries(samplePrefab.transform, samplePrefab.transform, underArmBranch: false, entries);

            mask.transformCount = entries.Count;
            for (int i = 0; i < entries.Count; i++)
            {
                mask.SetTransformPath(i, entries[i].path);
                mask.SetTransformActive(i, entries[i].active);
            }

            if (created)
            {
                AssetDatabase.CreateAsset(mask, ArmsOnlyMaskAssetPath);
            }
            else
            {
                EditorUtility.SetDirty(mask);
            }

            return mask;
        }

        private static void CollectTransformMaskEntries(
            Transform root,
            Transform current,
            bool underArmBranch,
            List<(string path, bool active)> entries)
        {
            for (int i = 0; i < current.childCount; i++)
            {
                Transform child = current.GetChild(i);
                string relPath = AnimationUtility.CalculateTransformPath(child, root);

                bool isExplicitlyOff = ExplicitOffBoneNames.Contains(child.name);
                bool isArmBranch = !isExplicitlyOff && (underArmBranch || IsArmOrFingerTransform(child.name));

                entries.Add((relPath, isArmBranch));
                CollectTransformMaskEntries(root, child, isArmBranch, entries);
            }
        }

        private static bool IsArmOrFingerTransform(string boneName)
        {
            if (string.IsNullOrEmpty(boneName))
            {
                return false;
            }

            if (ArmRootBoneNames.Contains(boneName))
            {
                return true;
            }

            return boneName == "UpperArm_L" || boneName == "UpperArm_R" ||
                   boneName == "Forearm_L" || boneName == "Forearm_R" ||
                   boneName == "Hand_L" || boneName == "Hand_R" ||
                   boneName == "WeaponMount_R" ||
                   boneName.StartsWith("Thumb_", StringComparison.Ordinal) ||
                   boneName.StartsWith("Index_", StringComparison.Ordinal) ||
                   boneName.StartsWith("Middle_", StringComparison.Ordinal) ||
                   boneName.StartsWith("Ring_", StringComparison.Ordinal) ||
                   boneName.StartsWith("Pinky_", StringComparison.Ordinal);
        }

        private static void AddControllerParameters(AnimatorController controller)
        {
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "SpeedNorm",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 0f
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "MoveSpeedMultiplier",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "IsCrouching",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "IsSprinting",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "AimWeight",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 0f
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "IsReloading",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });
            controller.AddParameter("FireTrigger", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("HitChestTrigger", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("HitHeadTrigger", AnimatorControllerParameterType.Trigger);
        }

        private static void BuildControllerLayers(
            AnimatorController controller,
            Dictionary<string, AnimationClip> clips,
            AvatarMask armsOnlyMask)
        {
            // -----------------------------------------------------------------
            // Layer 0: Base_Locomotion (Weight 1.0, Override, Full Body)
            // -----------------------------------------------------------------
            AnimatorControllerLayer layer0 = controller.layers[0];
            layer0.name = "Base_Locomotion";
            layer0.defaultWeight = 1f;
            layer0.blendingMode = AnimatorLayerBlendingMode.Override;
            layer0.avatarMask = null;

            AnimatorStateMachine sm0 = layer0.stateMachine;
            sm0.name = "Base_Locomotion";

            AnimationClip idleClip = FindClip(clips, "Idle_Loop");
            AnimationClip walkClip = FindClip(clips, "Walk_Loop", "Idle_Loop");
            AnimationClip jogClip = FindClip(clips, "Jog_Fwd_Loop", "Walk_Loop", "Idle_Loop");
            AnimationClip sprintClip = FindClip(clips, "Sprint_Loop", "Jog_Fwd_Loop", "Walk_Loop");
            AnimationClip crouchIdleClip = FindClip(clips, "Crouch_Idle_Loop", "Idle_Loop");
            AnimationClip crouchFwdClip = FindClip(clips, "Crouch_Fwd_Loop", "Crouch_Idle_Loop", "Walk_Loop");

            BlendTree standingTree = Create1DBlendTree(controller, "Standing_Locomotion_BT", "SpeedNorm");
            AddBlendTreeChild(standingTree, idleClip, 0.00f);
            AddBlendTreeChild(standingTree, walkClip, 0.35f);
            AddBlendTreeChild(standingTree, jogClip, 0.72f);
            AddBlendTreeChild(standingTree, sprintClip, 1.00f);

            AnimatorState standingState = sm0.AddState("Standing", new Vector3(280f, 80f, 0f));
            standingState.motion = standingTree;
            standingState.speed = 1f;
            standingState.speedParameterActive = true;
            standingState.speedParameter = "MoveSpeedMultiplier";
            standingState.writeDefaultValues = true;

            BlendTree crouchingTree = Create1DBlendTree(controller, "Crouching_Locomotion_BT", "SpeedNorm");
            AddBlendTreeChild(crouchingTree, crouchIdleClip, 0.00f);
            AddBlendTreeChild(crouchingTree, crouchFwdClip, 0.45f);

            AnimatorState crouchingState = sm0.AddState("Crouching", new Vector3(280f, 220f, 0f));
            crouchingState.motion = crouchingTree;
            crouchingState.speed = 1f;
            crouchingState.speedParameterActive = true;
            crouchingState.speedParameter = "MoveSpeedMultiplier";
            crouchingState.writeDefaultValues = true;

            sm0.defaultState = standingState;

            AnimatorStateTransition standToCrouch = standingState.AddTransition(crouchingState);
            ConfigureSmoothTransition(standToCrouch, 0.18f);
            standToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

            AnimatorStateTransition crouchToStand = crouchingState.AddTransition(standingState);
            ConfigureSmoothTransition(crouchToStand, 0.18f);
            crouchToStand.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCrouching");

            // -----------------------------------------------------------------
            // Layer 1: UpperBody_Rifle (Weight 1.0, Override, Mask_Enemy_ArmsOnly)
            // Keeps Spine/Chest/UpperChest/Neck/Head 100% driven by Layer 0's natural torso motion!
            // -----------------------------------------------------------------
            AnimatorStateMachine sm1 = new AnimatorStateMachine
            {
                name = "UpperBody_Rifle",
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(sm1, controller);

            AnimatorControllerLayer layer1 = new AnimatorControllerLayer
            {
                name = "UpperBody_Rifle",
                stateMachine = sm1,
                avatarMask = armsOnlyMask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 1f
            };

            AnimationClip rifleLowReadyClip = FindClip(clips, "Rifle_LowReady_Loop", "Idle_Loop");
            AnimationClip rifleAimClip = FindClip(clips, "Rifle_Aim_Loop", "Rifle_LowReady_Loop");
            AnimationClip rifleSprintCarryClip = FindClip(clips, "Rifle_SprintCarry_Loop", "Rifle_LowReady_Loop");
            AnimationClip rifleReloadClip = FindClip(clips, "Rifle_Reload", "Rifle_LowReady_Loop");

            BlendTree rifleLocomotionTree = Create1DBlendTree(controller, "Rifle_Locomotion_BT", "AimWeight");
            AddBlendTreeChild(rifleLocomotionTree, rifleLowReadyClip, 0.00f);
            AddBlendTreeChild(rifleLocomotionTree, rifleAimClip, 1.00f);

            AnimatorState rifleLocoState = sm1.AddState("Rifle_Locomotion", new Vector3(280f, 80f, 0f));
            rifleLocoState.motion = rifleLocomotionTree;
            rifleLocoState.writeDefaultValues = true;

            AnimatorState rifleSprintState = sm1.AddState("Rifle_SprintCarry", new Vector3(560f, 80f, 0f));
            rifleSprintState.motion = rifleSprintCarryClip;
            rifleSprintState.writeDefaultValues = true;

            AnimatorState rifleReloadState = sm1.AddState("Rifle_Reload", new Vector3(420f, 230f, 0f));
            rifleReloadState.motion = rifleReloadClip;
            rifleReloadState.writeDefaultValues = true;

            sm1.defaultState = rifleLocoState;

            // Rifle_Locomotion -> Rifle_SprintCarry (IsSprinting && AimWeight < 0.35 && !IsReloading)
            AnimatorStateTransition locoToSprint = rifleLocoState.AddTransition(rifleSprintState);
            ConfigureSmoothTransition(locoToSprint, 0.15f);
            locoToSprint.AddCondition(AnimatorConditionMode.If, 0f, "IsSprinting");
            locoToSprint.AddCondition(AnimatorConditionMode.Less, 0.35f, "AimWeight");
            locoToSprint.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsReloading");

            // Rifle_SprintCarry -> Rifle_Locomotion (when !IsSprinting OR AimWeight > 0.35)
            AnimatorStateTransition sprintToLocoStop = rifleSprintState.AddTransition(rifleLocoState);
            ConfigureSmoothTransition(sprintToLocoStop, 0.15f);
            sprintToLocoStop.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSprinting");

            AnimatorStateTransition sprintToLocoAim = rifleSprintState.AddTransition(rifleLocoState);
            ConfigureSmoothTransition(sprintToLocoAim, 0.15f);
            sprintToLocoAim.AddCondition(AnimatorConditionMode.Greater, 0.35f, "AimWeight");

            // -> Rifle_Reload (0.15s smooth crossfade)
            AnimatorStateTransition locoToReload = rifleLocoState.AddTransition(rifleReloadState);
            ConfigureSmoothTransition(locoToReload, 0.15f);
            locoToReload.AddCondition(AnimatorConditionMode.If, 0f, "IsReloading");

            AnimatorStateTransition sprintToReload = rifleSprintState.AddTransition(rifleReloadState);
            ConfigureSmoothTransition(sprintToReload, 0.15f);
            sprintToReload.AddCondition(AnimatorConditionMode.If, 0f, "IsReloading");

            // Rifle_Reload -> SprintCarry or Locomotion (0.15s smooth crossfade)
            AnimatorStateTransition reloadToSprint = rifleReloadState.AddTransition(rifleSprintState);
            ConfigureSmoothTransition(reloadToSprint, 0.15f);
            reloadToSprint.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsReloading");
            reloadToSprint.AddCondition(AnimatorConditionMode.If, 0f, "IsSprinting");
            reloadToSprint.AddCondition(AnimatorConditionMode.Less, 0.35f, "AimWeight");

            AnimatorStateTransition reloadToLoco = rifleReloadState.AddTransition(rifleLocoState);
            ConfigureSmoothTransition(reloadToLoco, 0.15f);
            reloadToLoco.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsReloading");

            // -----------------------------------------------------------------
            // Layer 2: Additive_Combat (Weight 1.0, Additive)
            // -----------------------------------------------------------------
            AnimatorStateMachine sm2 = new AnimatorStateMachine
            {
                name = "Additive_Combat",
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(sm2, controller);

            AnimatorControllerLayer layer2 = new AnimatorControllerLayer
            {
                name = "Additive_Combat",
                stateMachine = sm2,
                avatarMask = null,
                blendingMode = AnimatorLayerBlendingMode.Additive,
                defaultWeight = 1f
            };

            AnimationClip fireClip = FindClip(clips, "Rifle_Fire");
            AnimationClip hitChestClip = FindClip(clips, "Hit_Chest");
            AnimationClip hitHeadClip = FindClip(clips, "Hit_Head", "Hit_Chest");

            AnimatorState emptyState = sm2.AddState("Empty", new Vector3(260f, 120f, 0f));
            emptyState.motion = null;
            emptyState.writeDefaultValues = false;
            sm2.defaultState = emptyState;

            AnimatorState fireState = sm2.AddState("Rifle_Fire", new Vector3(540f, 20f, 0f));
            fireState.motion = fireClip;
            fireState.writeDefaultValues = false;

            AnimatorState hitChestState = sm2.AddState("Hit_Chest", new Vector3(540f, 120f, 0f));
            hitChestState.motion = hitChestClip;
            hitChestState.writeDefaultValues = false;

            AnimatorState hitHeadState = sm2.AddState("Hit_Head", new Vector3(540f, 220f, 0f));
            hitHeadState.motion = hitHeadClip;
            hitHeadState.writeDefaultValues = false;

            AnimatorStateTransition anyToFire = sm2.AddAnyStateTransition(fireState);
            ConfigureTriggerTransition(anyToFire, 0.03f, "FireTrigger");

            AnimatorStateTransition anyToHitChest = sm2.AddAnyStateTransition(hitChestState);
            ConfigureTriggerTransition(anyToHitChest, 0.04f, "HitChestTrigger");

            AnimatorStateTransition anyToHitHead = sm2.AddAnyStateTransition(hitHeadState);
            ConfigureTriggerTransition(anyToHitHead, 0.04f, "HitHeadTrigger");

            ConfigureExitTransition(fireState.AddTransition(emptyState), 0.90f, 0.08f);
            ConfigureExitTransition(hitChestState.AddTransition(emptyState), 0.88f, 0.12f);
            ConfigureExitTransition(hitHeadState.AddTransition(emptyState), 0.88f, 0.12f);

            // Reassign full layers array back to controller (AnimatorController.layers returns a copy).
            controller.layers = new[] { layer0, layer1, layer2 };
        }

        private static BlendTree Create1DBlendTree(AnimatorController controller, string name, string blendParam)
        {
            BlendTree tree = new BlendTree
            {
                name = name,
                blendType = BlendTreeType.Simple1D,
                blendParameter = blendParam,
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            return tree;
        }

        private static void AddBlendTreeChild(BlendTree tree, AnimationClip clip, float threshold)
        {
            if (tree == null || clip == null)
            {
                return;
            }
            tree.AddChild(clip, threshold);
        }

        private static void ConfigureSmoothTransition(AnimatorStateTransition transition, float durationSeconds)
        {
            transition.hasExitTime = false;
            transition.exitTime = 0f;
            transition.hasFixedDuration = true;
            transition.duration = durationSeconds;
            transition.offset = 0f;
            transition.interruptionSource = TransitionInterruptionSource.Source;
            transition.orderedInterruption = true;
        }

        private static void ConfigureTriggerTransition(AnimatorStateTransition transition, float durationSeconds, string triggerName)
        {
            transition.hasExitTime = false;
            transition.exitTime = 0f;
            transition.hasFixedDuration = true;
            transition.duration = durationSeconds;
            transition.canTransitionToSelf = true;
            transition.interruptionSource = TransitionInterruptionSource.None;
            transition.AddCondition(AnimatorConditionMode.If, 0f, triggerName);
        }

        private static void ConfigureExitTransition(AnimatorStateTransition transition, float exitTimeNormalized, float durationSeconds)
        {
            transition.hasExitTime = true;
            transition.exitTime = exitTimeNormalized;
            transition.hasFixedDuration = true;
            transition.duration = durationSeconds;
            transition.offset = 0f;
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

            if (result.Count == 0)
            {
                Debug.LogWarning($"[TacOpsEnemyAnimControllerBuilder] No AnimationClips found inside '{fbxPath}'. Check FBX bake_anim export.");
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
                        Debug.LogWarning($"[TacOpsEnemyAnimControllerBuilder] Clip '{primaryName}' missing; falling back to '{fallbackNames[i]}'.");
                        return fb;
                    }
                }
            }

            Debug.LogWarning($"[TacOpsEnemyAnimControllerBuilder] Clip '{primaryName}' was not found in FBX.");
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

            if (LoopClipNames.Contains(clipName))
            {
                return true;
            }

            if (OneShotClipNames.Contains(clipName))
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
                    a.hasAdditiveReferencePose != b.hasAdditiveReferencePose ||
                    !Mathf.Approximately(a.additiveReferencePoseFrame, b.additiveReferencePoseFrame) ||
                    !Mathf.Approximately(a.firstFrame, b.firstFrame) ||
                    !Mathf.Approximately(a.lastFrame, b.lastFrame))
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

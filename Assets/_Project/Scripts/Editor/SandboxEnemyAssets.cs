using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Rendering;
using UnityEditor.Rendering.Universal;
using UnityEngine;

namespace Sandbox.Editor
{
    internal static class SandboxEnemyAssets
    {
        internal const string DummyMaterials = "Assets/_Project/Materials/HumanDummy";
        private const string DummyModels = "Assets/_Project/Models/HumanDummy";
        private const string DummyPrefabs = "Assets/_Project/Prefabs/HumanDummy";
        private const string AnimationFolder = "Assets/_Project/Animations";
        private const string DummyModelPath = DummyModels + "/HumanCharacterDummy_M.fbx";
        private const string DummyClipPrefix = "HumanCharacterDummy_M@";
        internal const string ControllerPath = AnimationFolder + "/EnemyAnimator.controller";

        private enum ClipRole { Other, Idle, Walk, Run, Attack, Dead }

        [MenuItem("Tools/Sandbox/Prepare Enemy Assets")]
        public static void Prepare()
        {
            foreach (string path in FindFbx(DummyModels))
                ConfigureImporter(path, false);

            // Use the model's bind pose for clips exported from the same skeleton.
            var reference = AssetDatabase.LoadAssetAtPath<Avatar>(DummyModelPath);
            if (reference == null || !reference.isValid || !reference.isHuman)
                throw new InvalidOperationException($"A valid dummy avatar is required at {DummyModelPath}.");

            var clips = new Dictionary<ClipRole, AnimationClip>();
            foreach (string path in FindFbx(AnimationFolder))
            {
                if (!Path.GetFileName(path).StartsWith(DummyClipPrefix, StringComparison.Ordinal))
                    continue;
                if (Path.GetFileNameWithoutExtension(path).StartsWith(DummyClipPrefix + "Pistol ", StringComparison.Ordinal))
                    continue;

                ConfigureImporter(path, true, reference);
                foreach (AnimationClip clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
                {
                    if (!clip.humanMotion || clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                        continue;

                    ClipRole role = GetRole(clip.name, path);
                    if (role != ClipRole.Other && !clips.ContainsKey(role))
                        clips.Add(role, clip);
                }
            }

            foreach (ClipRole role in new[] { ClipRole.Idle, ClipRole.Walk, ClipRole.Run })
                if (!clips.ContainsKey(role))
                    throw new InvalidOperationException($"No humanoid {role} clip found under {AnimationFolder}.");

            UpgradeDummyMaterials();
            GenerateController(clips);
            PreparePistolLocomotion();
            PrepareGetUpAnimations();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/Sandbox/Prepare NPC Get-Up Clips")]
        public static void PrepareGetUpAnimations()
        {
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(DummyModelPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            Add("Standing Up From Front", "GetUpFront", 500f);
            Add("Stand Up From Back", "GetUpBack", 750f);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            void Add(string take, string name, float x)
            {
                string path = $"{AnimationFolder}/{DummyClipPrefix}{take}.fbx";
                ConfigureImporter(path, true, avatar);
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                ModelImporterClipAnimation[] settings = importer.clipAnimations;
                if (settings.Length == 0) settings = importer.defaultClipAnimations;
                bool changed = false;
                foreach (var clip in settings)
                {
                    changed |= clip.loop || clip.loopTime || clip.loopPose || !clip.lockRootHeightY ||
                        !clip.lockRootPositionXZ || !clip.lockRootRotation;
                    clip.loop = clip.loopTime = clip.loopPose = false;
                    clip.lockRootHeightY = clip.lockRootPositionXZ = clip.lockRootRotation = true;
                }
                if (changed)
                {
                    importer.clipAnimations = settings;
                    importer.SaveAndReimport();
                }
                var motion = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                    .Single(clip => clip.humanMotion && !clip.isLooping && !clip.name.StartsWith("__preview__", StringComparison.Ordinal));
                AnimatorState state = machine.states.Select(child => child.state).FirstOrDefault(child => child.name == name)
                    ?? machine.AddState(name, new Vector3(x, 425f));
                state.motion = motion;
                EditorUtility.SetDirty(state);
            }
        }

        internal static void PreparePistolLocomotion()
        {
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(DummyModelPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var idle = LoadPistolClip("Pistol Idle");
            var aim = LoadPistolClip("Pistol Idle 2");
            var walk = LoadPistolClip("Pistol Walk");
            var machine = controller.layers[0].stateMachine;
            foreach (ChildAnimatorState child in machine.states)
                switch (child.state.name)
                {
                    case "Idle": child.state.motion = idle; break;
                    case "Walk": child.state.motion = walk; break;
                    // The imported pistol set has no run take.
                    case "Run": child.state.motion = walk; child.state.speed = 1.7f; break;
                    case "Attack": child.state.motion = aim; break;
                }

            AnimatorState attack = machine.states.Select(child => child.state).Single(state => state.name == "Attack");
            foreach (AnimatorStateTransition transition in attack.transitions)
                if (transition.destinationState == attack)
                    attack.RemoveTransition(transition);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            AnimationClip LoadPistolClip(string take)
            {
                string path = $"{AnimationFolder}/{DummyClipPrefix}{take}.fbx";
                ConfigureImporter(path, true, avatar);
                return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                    .Single(clip => clip.humanMotion && clip.isLooping &&
                        !clip.name.StartsWith("__preview__", StringComparison.Ordinal));
            }
        }

        internal static GameObject LoadVariant(string variant)
        {
            string path = $"{DummyPrefabs}/HumanDummy_M {variant}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Avatar avatar = prefab != null ? prefab.GetComponentInChildren<Animator>(true)?.avatar : null;
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
                throw new InvalidOperationException($"A valid humanoid prefab is required at {path}.");
            return prefab;
        }

        private static IEnumerable<string> FindFbx(string folder) =>
            AssetDatabase.FindAssets("t:Model", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.Ordinal);

        private static void ConfigureImporter(string path, bool configureClips, Avatar sourceAvatar = null)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            bool changed = importer.animationType != ModelImporterAnimationType.Human;
            if (changed)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }

            if (sourceAvatar != null && (importer.avatarSetup != ModelImporterAvatarSetup.CopyFromOther ||
                importer.sourceAvatar != sourceAvatar))
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importer.sourceAvatar = sourceAvatar;
                changed = true;
            }

            if (sourceAvatar != null && importer.importTangents != ModelImporterTangents.None)
            {
                importer.importTangents = ModelImporterTangents.None;
                changed = true;
            }

            if (configureClips)
            {
                if (!importer.importAnimation)
                {
                    importer.importAnimation = true;
                    changed = true;
                }

                ModelImporterClipAnimation[] clips = importer.clipAnimations;
                if (clips.Length == 0)
                    clips = importer.defaultClipAnimations;

                bool clipsChanged = false;
                foreach (ModelImporterClipAnimation clip in clips)
                {
                    ClipRole role = GetRole(clip.name, path);
                    if (role != ClipRole.Idle && role != ClipRole.Walk && role != ClipRole.Run)
                        continue;
                    if (clip.loopTime && clip.loopPose)
                        continue;
                    clip.loopTime = true;
                    clip.loopPose = true;
                    clipsChanged = true;
                }

                if (clipsChanged)
                    importer.clipAnimations = clips;
                changed |= clipsChanged;
            }

            if (changed)
                importer.SaveAndReimport();
        }

        private static ClipRole GetRole(string clipName, string path)
        {
            ClipRole Match(string name)
            {
                string[] words = name.ToLowerInvariant().Split(new[] { ' ', '_', '-', '@', '|' },
                    StringSplitOptions.RemoveEmptyEntries);
                if (words.Any(word => word is "dying" or "death" or "dead")) return ClipRole.Dead;
                if (words.Any(word => word is "attack" or "attacking" or "firing" or "shooting" or "punch" or "punching"))
                    return ClipRole.Attack;
                if (words.Any(word => word is "run" or "running" or "sprint" or "sprinting")) return ClipRole.Run;
                if (words.Any(word => word is "walk" or "walking")) return ClipRole.Walk;
                return words.Contains("idle") ? ClipRole.Idle : ClipRole.Other;
            }

            ClipRole role = Match(clipName);
            return role != ClipRole.Other ? role : Match(Path.GetFileNameWithoutExtension(path));
        }

        private static void UpgradeDummyMaterials()
        {
            var materials = new HashSet<Material>();
            foreach (string path in FindFbx(DummyModels).Concat(
                         AssetDatabase.FindAssets("t:Prefab", new[] { DummyPrefabs })
                             .Select(AssetDatabase.GUIDToAssetPath)))
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                    foreach (Material shared in renderer.sharedMaterials)
                    {
                        // Material variants inherit their shader from the root material.
                        Material material = shared;
                        while (material != null && material.parent != null)
                            material = material.parent;
                        if (material != null)
                            materials.Add(material);
                    }
            }

            foreach (Material material in materials)
            {
                switch (material.shader.name)
                {
                    case "Standard":
                    case "Standard (Specular setup)":
                        new StandardUpgrader(material.shader.name).Upgrade(material, MaterialUpgrader.UpgradeFlags.None);
                        break;
                    case "Unlit/Texture":
                        // The supplied palette is unlit; keep it intact while letting the dummy receive arena lighting.
                        Texture palette = material.mainTexture;
                        Vector2 scale = material.mainTextureScale;
                        Vector2 offset = material.mainTextureOffset;
                        material.shader = Shader.Find("Universal Render Pipeline/Lit");
                        material.SetColor("_BaseColor", Color.white);
                        material.SetTexture("_BaseMap", palette);
                        material.SetTextureScale("_BaseMap", scale);
                        material.SetTextureOffset("_BaseMap", offset);
                        material.SetFloat("_Smoothness", 0.25f);
                        break;
                    default:
                        continue;
                }
                EditorUtility.SetDirty(material);
            }
        }

        private static void GenerateController(Dictionary<ClipRole, AnimationClip> clips)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorControllerLayer[] layers = controller.layers;
            layers[0].iKPass = false;
            controller.layers = layers;
            foreach (AnimatorStateTransition transition in machine.anyStateTransitions)
                machine.RemoveAnyStateTransition(transition);
            foreach (ChildAnimatorState child in machine.states)
                machine.RemoveState(child.state);

            controller.parameters = Array.Empty<AnimatorControllerParameter>();
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsAttacking", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsDead", AnimatorControllerParameterType.Bool);

            AnimatorState AddState(string name, AnimationClip clip, float x, float y)
            {
                AnimatorState state = machine.AddState(name, new Vector3(x, y));
                state.motion = clip;
                return state;
            }

            var idle = AddState("Idle", clips[ClipRole.Idle], 250f, 80f);
            var walk = AddState("Walk", clips[ClipRole.Walk], 500f, 80f);
            var run = AddState("Run", clips[ClipRole.Run], 750f, 80f);
            machine.defaultState = idle;
            SetTransition(idle.AddTransition(walk), "Speed", AnimatorConditionMode.Greater, 0.2f);
            SetTransition(walk.AddTransition(idle), "Speed", AnimatorConditionMode.Less, 0.15f);
            SetTransition(walk.AddTransition(run), "Speed", AnimatorConditionMode.Greater, 3.2f);
            SetTransition(run.AddTransition(walk), "Speed", AnimatorConditionMode.Less, 3f);

            if (clips.TryGetValue(ClipRole.Dead, out AnimationClip deathClip))
            {
                var dead = AddState("Dead", deathClip, 250f, 250f);
                SetTransition(machine.AddAnyStateTransition(dead), "IsDead", AnimatorConditionMode.If);
                SetTransition(dead.AddTransition(idle), "IsDead", AnimatorConditionMode.IfNot);
            }

            if (clips.TryGetValue(ClipRole.Attack, out AnimationClip attackClip))
            {
                var attack = AddState("Attack", attackClip, 500f, 250f);
                var enter = machine.AddAnyStateTransition(attack);
                SetTransition(enter, "IsAttacking", AnimatorConditionMode.If);
                enter.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
                SetTransition(attack.AddTransition(idle), "IsAttacking", AnimatorConditionMode.IfNot);
                var repeat = attack.AddTransition(attack);
                SetTransition(repeat, "IsAttacking", AnimatorConditionMode.If);
                repeat.canTransitionToSelf = true;
                repeat.hasExitTime = true;
                repeat.exitTime = 1f;
            }

            EditorUtility.SetDirty(controller);
        }

        private static void SetTransition(AnimatorStateTransition transition, string parameter,
            AnimatorConditionMode mode, float threshold = 0f)
        {
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = 0.12f;
            transition.canTransitionToSelf = false;
            transition.AddCondition(mode, threshold, parameter);
        }
    }
}

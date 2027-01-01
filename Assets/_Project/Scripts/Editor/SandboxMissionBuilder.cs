using System;
using System.Linq;
using Sandbox.AI;
using Sandbox.Combat;
using Sandbox.Core;
using Sandbox.Inventory;
using Sandbox.SaveSystem;
using Sandbox.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sandbox.Editor
{
    public static partial class SandboxArenaBuilder
    {
        private const string MissionGeometry = "Tactical Compound Mission";

        [MenuItem("Tools/Sandbox/Build Test Arena")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            BuildBase();
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
            GameObject root = scene.GetRootGameObjects().Single(go => go.name == GeneratedRoot);
            Transform map = root.transform.Find("Compound | 56 x 50");
            Transform systems = root.transform.Find("Systems");
            var doors = root.GetComponentsInChildren<InteractableDoor>(true);
            InteractableDoor entrance = doors.Single(door => door.SaveKey == "door.courtyard_gate");
            InteractableDoor vault = doors.Single(door => door.SaveKey == "door.service");
            var pickups = root.GetComponentsInChildren<WorldItemPickup>(true).OrderBy(p => p.name, StringComparer.Ordinal).ToArray();
            var guards = root.GetComponentsInChildren<EnemyAIController>(true).OrderBy(e => e.name, StringComparer.Ordinal).ToArray();
            var barrels = root.GetComponentsInChildren<ExplosiveBarrel>(true).OrderBy(b => b.name, StringComparer.Ordinal).ToArray();
            WorldItemPickup card = pickups.Single(p => p.name == "Keycard");
            ItemData keycard = (ItemData)new SerializedObject(card).FindProperty("item").objectReferenceValue;
            FPSPlayerController player = root.GetComponentInChildren<FPSPlayerController>();

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Build Tactical Compound Mission");
            int undo = Undo.GetCurrentGroup();
            ConfigureCombat(root);
            var debug = systems.GetComponent<SandboxDebugHUD>();
            if (debug != null) Undo.DestroyObjectImmediate(debug);
            var flow = GetOrAdd<GameFlowManager>(systems.gameObject);
            var volume = PrepareDeathVolume(systems);
            SetReferences(flow, ("player", player), ("briefingCamera", PrepareBriefingCamera(systems)), ("saves", systems.GetComponent<SaveManager>()),
                ("audioManager", systems.GetComponent<AudioManager>()), ("securityKeycard", keycard),
                ("securityEntrance", entrance), ("vault", vault), ("deathVolume", volume));
            SetArray(flow, "guards", guards);
            SetArray(flow, "barrels", barrels);
            SetArray(flow, "pickups", pickups);
            PrepareMissionUI(systems, flow);

            Transform existing = map.Find(MissionGeometry);
            if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);
            Transform mission = Group(MissionGeometry, map);
            Undo.RegisterCreatedObjectUndo(mission.gameObject, "Build mission geometry");
            int obstacle = LayerMask.NameToLayer("Obstacle");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Material shell = GetMaterial(lit, "Security Concrete", new Color32(85, 91, 77, 255));
            Material frame = GetMaterial(lit, "Security Charcoal", new Color32(33, 43, 41, 255));
            Material amber = GetMaterial(unlit, "Security Signal", new Color(1.35f, 0.72f, 0.21f));
            Material cyan = GetMaterial(unlit, "Extraction Signal", new Color(0.14f, 1.35f, 1.4f));
            Material pad = GetMaterial(lit, "Extraction Deck", new Color32(28, 76, 73, 255));

            Transform insertion = Group("01 | Insertion", mission);
            BuildWall("Insertion Blast Screen", insertion, -3.5f, -18.2f, 4.4f, 0.55f, 1.85f, obstacle, frame, amber);
            BuildWall("Insertion Flank Cover", insertion, 4.0f, -18.2f, 3.6f, 0.55f, 1.05f, obstacle, shell, frame);

            Transform security = Group("02 | Security Wing", mission);
            const float secFront = 9.0f;
            const float northBack = 24.4f;
            const float westEdge = -27.4f;
            const float secEast = 1.5f;
            DoorWall(entrance, security, "Security Wing", -9.5f, secFront, westEdge, secEast, amber);
            BuildWall("Security East Divider", security, secEast, (secFront + northBack) * 0.5f, 0.52f, northBack - secFront + 0.4f,
                3.4f, obstacle, shell, frame);
            Box("Security Roof", security, new Vector3((westEdge + secEast) * 0.5f, 3.55f, (secFront + northBack) * 0.5f),
                new Vector3(secEast - westEdge, 0.25f, northBack - secFront), frame);
            BuildWall("Security Partition", security, -13.5f, 18.8f, 0.45f, 6.2f, 2.4f, obstacle, shell, frame);
            BuildWall("Security Desk", security, -20.5f, 19.5f, 3.6f, 0.95f, 0.96f, obstacle, frame, shell);
            Move(card.transform, new Vector3(-20.5f, 1.02f, 19.5f));
            Lamp(security, new Vector3(-9.5f, 3.1f, 12.2f), new Color(1f, 0.76f, 0.46f));
            Lamp(security, new Vector3(-20.5f, 3.1f, 17.5f), new Color(1f, 0.80f, 0.52f));
            Lamp(security, new Vector3(-4.5f, 3.1f, 19.0f), new Color(1f, 0.76f, 0.46f));

            Transform extraction = Group("03 | Extraction Vault", mission);
            const float vaultFront = 15.0f;
            const float vaultWest = 6.5f;
            const float eastEdge = 27.4f;
            DoorWall(vault, extraction, "Extraction Vault", 16.0f, vaultFront, vaultWest, eastEdge, cyan);
            BuildWall("Vault West Wall", extraction, vaultWest, (vaultFront + northBack) * 0.5f, 0.52f, northBack - vaultFront + 0.4f,
                3.4f, obstacle, shell, frame);
            Box("Vault Roof", extraction, new Vector3((vaultWest + eastEdge) * 0.5f, 3.55f, (vaultFront + northBack) * 0.5f),
                new Vector3(eastEdge - vaultWest, 0.25f, northBack - vaultFront), frame);
            BuildWall("Vault Staging Cover", extraction, 11.5f, 10.5f, 3.2f, 0.6f, 1.1f, obstacle, shell, frame);
            Vector3 padPosition = new Vector3(16.0f, 0.025f, 21.8f);
            Box("Extraction Landing Pad", extraction, padPosition, new Vector3(4.6f, 0.06f, 2.8f), pad);
            for (int i = -1; i <= 1; i += 2)
            {
                Box("Glowing Pad Boundary", extraction, padPosition + new Vector3(i * 2.22f, 0.04f, 0f),
                    new Vector3(0.14f, 0.03f, 2.68f), cyan);
                Box("Glowing Pad Boundary", extraction, padPosition + new Vector3(0f, 0.04f, i * 1.32f),
                    new Vector3(4.5f, 0.03f, 0.14f), cyan);
            }
            Lamp(extraction, new Vector3(16.0f, 3.05f, 21.4f), new Color(0.22f, 1f, 0.92f));
            Lamp(extraction, new Vector3(11.0f, 3.05f, 18.0f), new Color(0.45f, 0.9f, 1f));
            Transform zone = Group("Extraction Zone", extraction);
            zone.position = padPosition + Vector3.up * 0.9f;
            var extractionTrigger = zone.gameObject.AddComponent<ExtractionZone>();
            var trigger = zone.GetComponent<BoxCollider>();
            trigger.size = new Vector3(4.2f, 1.8f, 2.4f);
            trigger.isTrigger = true;
            var triggerBody = zone.GetComponent<Rigidbody>();
            triggerBody.isKinematic = true;
            triggerBody.useGravity = false;
            SetReferences(extractionTrigger, ("flow", flow));

            SetReferences(systems.GetComponent<ArenaNavigation>(), ("data", BakeNavigation(map)));

            var buildScenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }.Concat(buildScenes).ToArray();
            Undo.CollapseUndoOperations(undo);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException($"Could not save {ScenePath}.");

            void DoorWall(InteractableDoor door, Transform parent, string label, float x, float z, float left, float right, Material lamp)
            {
                var collider = door.GetComponent<BoxCollider>();
                Vector3 centerOffset = door.transform.TransformVector(collider.center);
                float width = collider.size.x * door.transform.lossyScale.x;
                float half = width * 0.5f + 0.02f;
                Move(door.transform, new Vector3(x - centerOffset.x, 0f, z - centerOffset.z));
                float leftWidth = x - half - left;
                float rightWidth = right - x - half;
                BuildWall(label + " West Wall", parent, left + leftWidth * 0.5f, z, leftWidth, 0.52f, 3.4f, obstacle, shell, frame);
                BuildWall(label + " East Wall", parent, right - rightWidth * 0.5f, z, rightWidth, 0.52f, 3.4f, obstacle, shell, frame);
                var header = Box(label + " Header", parent, new Vector3(x, 2.86f, z), new Vector3(width + 0.14f, 1.08f, 0.56f), frame, true);
                header.layer = obstacle;
                Box(label + " Beacon Strip", parent, new Vector3(x, 2.40f, z - 0.30f), new Vector3(width + 0.16f, 0.08f, 0.05f), lamp);
            }
        }

        private static void Move(Transform target, Vector3 position)
        {
            Undo.RecordObject(target, "Position mission actor or prop");
            target.position = position;
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }

        private static void Lamp(Transform parent, Vector3 position, Color color)
        {
            Transform point = Group("Practical Light", parent);
            point.position = position;
            var light = point.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = 6.2f;
            light.intensity = 2.1f;
        }

        private static Camera PrepareBriefingCamera(Transform systems)
        {
            Transform holder = systems.Find("Briefing Camera");
            if (holder == null) holder = Group("Briefing Camera", systems);
            Vector3 eye = new Vector3(22.0f, 12.5f, -22.0f);
            holder.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(-2f, 1.2f, 10f) - eye));
            Camera camera = GetOrAdd<Camera>(holder.gameObject);
            camera.enabled = false;
            camera.fieldOfView = 56f;
            camera.farClipPlane = 150f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = AtmosphereColor;
            GetOrAdd<UniversalAdditionalCameraData>(holder.gameObject).renderPostProcessing = true;
            return camera;
        }

        private static void PrepareMissionUI(Transform systems, GameFlowManager flow)
        {
            const string path = ProjectFolder + "/DataAssets/TacticalPanel.asset";
            const string ui = ProjectFolder + "/Scripts/UI/TacticalMissionUI";
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ui + ".uxml");
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ui + ".tss");
            if (tree == null || theme == null) throw new InvalidOperationException("The tactical HUD UXML or theme did not import.");
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                settings.themeStyleSheet = theme;
                settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                settings.referenceResolution = new Vector2Int(1600, 900);
                settings.screenMatchMode = PanelScreenMatchMode.Expand;
                AssetDatabase.CreateAsset(settings, path);
            }
            Transform holder = systems.Find("Tactical UI");
            if (holder == null) holder = Group("Tactical UI", systems);
            PanelRenderer panel = GetOrAdd<PanelRenderer>(holder.gameObject);
            panel.panelSettings = settings;
            panel.visualTreeAsset = tree;
            EditorUtility.SetDirty(panel);
            SetReferences(GetOrAdd<TacticalMissionUI>(holder.gameObject), ("gameFlow", flow));
        }

        private static Volume PrepareDeathVolume(Transform systems)
        {
            const string path = ProjectFolder + "/DataAssets/MissionDeathLook.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
                var grade = profile.Add<ColorAdjustments>();
                grade.saturation.Override(-90f);
                grade.colorFilter.Override(new Color(1f, 0.69f, 0.67f));
                grade.postExposure.Override(-0.4f);
                var vignette = profile.Add<Vignette>();
                vignette.color.Override(new Color(0.32f, 0.012f, 0.031f));
                vignette.intensity.Override(0.48f);
                vignette.smoothness.Override(0.68f);
                AssetDatabase.AddObjectToAsset(grade, profile);
                AssetDatabase.AddObjectToAsset(vignette, profile);
                EditorUtility.SetDirty(profile);
            }
            Transform holder = systems.Find("Death Look");
            if (holder == null) holder = Group("Death Look", systems);
            var volume = GetOrAdd<Volume>(holder.gameObject);
            volume.isGlobal = true;
            volume.priority = 50f;
            volume.weight = 0f;
            volume.sharedProfile = profile;
            return volume;
        }
    }
}

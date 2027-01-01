using System;
using System.Collections.Generic;
using Sandbox.AI;
using Sandbox.Combat;
using Sandbox.Core;
using Sandbox.Inventory;
using Sandbox.SaveSystem;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Sandbox.Editor
{
    public static partial class SandboxArenaBuilder
    {
        private const string ProjectFolder = "Assets/_Project";
        private const string ScenePath = ProjectFolder + "/Scenes/GameplayArena.unity";
        private const string ArenaMaterials = ProjectFolder + "/Materials/Arena";
        private const string PrefabPath = ProjectFolder + "/Prefabs/SandboxProjectile.prefab";
        private const string DoorModelPath = ProjectFolder + "/Models/Door/Door_Single.fbx";
        private const string GeneratedRoot = "Gameplay Arena (Generated)";
        private static readonly Color AtmosphereColor = new Color32(106, 127, 144, 255);

        private static void BuildBase()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            EnsureFolder("Assets", "_Project");
            EnsureFolder(ProjectFolder, "Scenes");
            EnsureFolder(ProjectFolder, "Materials");
            EnsureFolder(ProjectFolder + "/Materials", "Arena");
            EnsureFolder(ProjectFolder, "Prefabs");
            EnsureFolder(ProjectFolder, "DataAssets");

            (int playerLayer, int obstacleLayer) = EnsureLayers();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("The URP Lit shader is required to build the sandbox arena.");

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(SandboxEnemyAssets.ControllerPath);
            if (controller == null)
            {
                SandboxEnemyAssets.Prepare();
                controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(SandboxEnemyAssets.ControllerPath);
            }
            ChildAnimatorState[] states = controller.layers[0].stateMachine.states;
            bool hasAttack = Array.Exists(states, child => child.state.name == "Attack" && child.state.motion != null);
            bool hasDeath = Array.Exists(states, child => child.state.name == "Dead" && child.state.motion != null);
            GameObject red = SandboxEnemyAssets.LoadVariant("Red");
            var glock = AssetDatabase.LoadAssetAtPath<GameObject>(SandboxGlockBuilder.ModelPath);
            if (glock == null)
                throw new InvalidOperationException($"Glock rig not found at {SandboxGlockBuilder.ModelPath}.");
            var doorModel = AssetDatabase.LoadAssetAtPath<GameObject>(DoorModelPath);
            if (doorModel == null)
                throw new InvalidOperationException($"Door model not found at {DoorModelPath}.");
            var dark = AssetDatabase.LoadAssetAtPath<Material>(SandboxGlockBuilder.ModelFolder + "/Graphite Steel.mat");
            if (dark == null)
                throw new InvalidOperationException("The existing Graphite Steel material is required to build the arena.");

            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null
                    ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                    : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject previousRoot = Array.Find(scene.GetRootGameObjects(), root => root.name == GeneratedRoot);
            var root = new GameObject(GeneratedRoot);
            try
            {
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                Material floor = GetMaterial(shader, "Yard Paving", new Color32(66, 75, 80, 255));
                Material wall = GetMaterial(shader, "Cast Concrete", new Color32(100, 113, 119, 255));
                Material trim = GetMaterial(shader, "Signal Amber", new Color32(214, 143, 64, 255));
                Material crate = GetMaterial(shader, "Olive Crate", new Color32(87, 103, 80, 255));
                Material enemyRed = GetMaterial(shader, "Scout Red", new Color32(204, 36, 42, 255),
                    SandboxEnemyAssets.DummyMaterials);
                Material supplyColor = GetMaterial(unlit, "Supply Mint", new Color32(115, 222, 180, 255));
                Material tracer = GetMaterial(unlit, "Hot Tracer", new Color(2.5f, 1.25f, 0.3f));
                Material brass = GetMaterial(shader, "Spent Brass", new Color32(190, 147, 73, 255));
                Material barrelRed = GetMaterial(shader, "Hazard Vermilion", new Color32(163, 44, 30, 255));

                Transform map = BuildEnvironment(root.transform, obstacleLayer, floor, wall, trim, dark, crate);
                var systems = Group("Systems", root.transform);
                SaveManager save = systems.gameObject.AddComponent<SaveManager>();
                NoiseEvent noise = systems.gameObject.AddComponent<NoiseEvent>();
                HitSparkPool sparks = systems.gameObject.AddComponent<HitSparkPool>();
                SetReferences(sparks, ("template", GetSparkPrefab()));
                ProjectilePool pool = systems.gameObject.AddComponent<ProjectilePool>();
                int hitMask = (1 << obstacleLayer) | 1;
                SetReferences(pool, ("prefab", GetProjectile(tracer, hitMask)), ("hitSparks", sparks), ("noise", noise));
                SetMask(pool, "nearMissObstructionLayers", 1 << obstacleLayer);
                ItemData keycard = GetItem("Keycard", "keycard", "Security Keycard", ItemCategory.Keycard, 0.05f, 0f, 0, 1,
                    "Encrypted Level-3 clearance badge for the north extraction vault.");
                ItemData patch = GetItem("FieldPatch", "field_patch", "Field Bandage", ItemCategory.Medical, 0.35f, 28f, 0, 4,
                    "Compact dressing that restores 28 HP.");
                ItemData kit = GetItem("TraumaKit", "trauma_kit", "Combat Trauma Kit", ItemCategory.Medical, 0.85f, 60f, 0, 2,
                    "Full field medkit that restores 60 HP.");
                ItemData ammoBox = GetItem("AmmoBox9mm", "ammo_9mm", "9mm Ammo Box", ItemCategory.Ammo, 0.65f, 0f, 24, 4,
                    "Box of 24 FMJ 9x19mm rounds for Glock 17 reserve.");

                Material medWhite = GetMaterial(shader, "Medical Case White", new Color32(226, 232, 228, 255));
                Material medCross = GetMaterial(shader, "Medical Cross Red", new Color32(198, 42, 42, 255));
                Material cardBody = GetMaterial(shader, "Keycard Body", new Color32(24, 38, 48, 255));
                Material cardGlow = GetMaterial(unlit, "Keycard Strip", new Color(0.2f, 1.45f, 1.55f));

                Transform interactables = Group("Arena Interactables", root.transform);
                BuildDoor("Security Wing Door", "door.courtyard_gate", interactables, -9.5f, 9.0f,
                    obstacleLayer, doorModel, null);
                BuildDoor("Extraction Vault Door", "door.service", interactables, 16.0f, 15.0f,
                    obstacleLayer, doorModel, keycard);
                SetReferences(systems.gameObject.AddComponent<ArenaNavigation>(), ("data", BakeNavigation(map)));
                ExplosionVfxPool explosion = systems.gameObject.AddComponent<ExplosionVfxPool>();
                SetReferences(explosion, ("template", GetExplosionPrefab()));
                BuildBarrel("Hazard Barrel West", interactables, new Vector3(-9.5f, 0.62f, -5.5f),
                    obstacleLayer, barrelRed, trim, crate, explosion);
                BuildBarrel("Hazard Barrel East", interactables, new Vector3(12.5f, 0.62f, -2.5f),
                    obstacleLayer, barrelRed, trim, crate, explosion);
                BuildBarrel("Hazard Barrel Security", interactables, new Vector3(-3.2f, 0.62f, 12.2f),
                    obstacleLayer, barrelRed, trim, crate, explosion);

                var player = BuildPlayer(root.transform, playerLayer, glock, tracer, brass, pool, noise, hitMask,
                    new[] { patch, kit, ammoBox, keycard });
                Camera view = player.GetComponentInChildren<Camera>();

                var actors = Group("Enemy Routes", root.transform);
                EnemyAIController g1 = BuildEnemy("Guard Courtyard W", actors, new Vector3(-11.0f, 0f, -9.0f),
                    new Vector3(-14.5f, 0f, 1.5f), playerLayer, obstacleLayer, red, controller, hasAttack, hasDeath,
                    enemyRed, dark, supplyColor, noise, view);
                EnemyAIController g2 = BuildEnemy("Guard Courtyard C", actors, new Vector3(2.5f, 0f, -6.5f),
                    new Vector3(-5.0f, 0f, 2.5f), playerLayer, obstacleLayer, red, controller, hasAttack, hasDeath,
                    enemyRed, dark, supplyColor, noise, view);
                EnemyAIController g3 = BuildEnemy("Guard Courtyard E", actors, new Vector3(13.5f, 0f, -10.5f),
                    new Vector3(16.5f, 0f, 2.5f), playerLayer, obstacleLayer, red, controller, hasAttack, hasDeath,
                    enemyRed, dark, supplyColor, noise, view);
                EnemyAIController g4 = BuildEnemy("Guard Security Hall", actors, new Vector3(-10.0f, 0f, 13.0f),
                    new Vector3(-3.5f, 0f, 17.5f), playerLayer, obstacleLayer, red, controller, hasAttack, hasDeath,
                    enemyRed, dark, supplyColor, noise, view);
                EnemyAIController g5 = BuildEnemy("Guard Security Desk", actors, new Vector3(-16.0f, 0f, 16.0f),
                    new Vector3(-22.5f, 0f, 13.0f), playerLayer, obstacleLayer, red, controller, hasAttack, hasDeath,
                    enemyRed, dark, supplyColor, noise, view);
                EnemyAIController g6 = BuildEnemy("Guard Vault Outer", actors, new Vector3(8.5f, 0f, 8.5f),
                    new Vector3(19.5f, 0f, 11.5f), playerLayer, obstacleLayer, red, controller, hasAttack, hasDeath,
                    enemyRed, dark, supplyColor, noise, view);
                EnemyAIController g7 = BuildEnemy("Guard Vault Inner", actors, new Vector3(11.5f, 0f, 19.0f),
                    new Vector3(21.5f, 0f, 18.5f), playerLayer, obstacleLayer, red, controller, hasAttack, hasDeath,
                    enemyRed, dark, supplyColor, noise, view);

                var supplies = Group("Supplies", root.transform);
                BuildPickup("Field Bandage A", supplies, new Vector3(-3.2f, 0.22f, -20.6f), patch, medWhite, medCross, dark, brass, crate, cardBody, cardGlow);
                BuildPickup("Ammo Box Spawn", supplies, new Vector3(3.2f, 0.22f, -20.6f), ammoBox, medWhite, medCross, dark, brass, crate, cardBody, cardGlow);
                BuildPickup("Field Bandage B", supplies, new Vector3(18.5f, 0.22f, -12.0f), patch, medWhite, medCross, dark, brass, crate, cardBody, cardGlow);
                BuildPickup("Ammo Box Yard", supplies, new Vector3(-19.0f, 0.22f, -1.5f), ammoBox, medWhite, medCross, dark, brass, crate, cardBody, cardGlow);
                BuildPickup("Trauma Kit Security", supplies, new Vector3(-23.2f, 0.24f, 18.0f), kit, medWhite, medCross, dark, brass, crate, cardBody, cardGlow);
                BuildPickup("Ammo Box Security", supplies, new Vector3(-17.4f, 0.22f, 20.5f), ammoBox, medWhite, medCross, dark, brass, crate, cardBody, cardGlow);
                BuildPickup("Trauma Kit Vault", supplies, new Vector3(8.5f, 0.24f, 13.0f), kit, medWhite, medCross, dark, brass, crate, cardBody, cardGlow);
                BuildPickup("Keycard", supplies, new Vector3(-20.5f, 1.04f, 19.5f), keycard, medWhite, medCross, dark, brass, crate, cardBody, cardGlow);

                SandboxDebugHUD hud = systems.gameObject.AddComponent<SandboxDebugHUD>();
                SetReferences(hud, ("playerHealth", player.GetComponent<HealthComponent>()),
                    ("weapon", player.GetComponent<PlayerWeapon>()), ("pool", pool),
                    ("inventory", player.GetComponent<InventorySystem>()), ("saveManager", save),
                    ("fps", player.GetComponent<FPSPlayerController>()));
                SetArray(hud, "enemies", new Object[] { g1, g2, g3, g4, g5, g6, g7 });
                BuildLighting(root.transform);
            }
            catch
            {
                Object.DestroyImmediate(root);
                throw;
            }

            Undo.RegisterCreatedObjectUndo(root, "Build Sandbox Arena");
            if (previousRoot != null)
                Undo.DestroyObjectImmediate(previousRoot);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Couldn't save {ScenePath}.");
        }

        private static Transform BuildEnvironment(Transform root, int obstacleLayer, Material floor,
            Material wall, Material trim, Material dark, Material crate)
        {
            Transform map = Group("Compound | 56 x 50", root);
            Box("Ground", map, new Vector3(0f, -0.2f, 0f), new Vector3(56f, 0.4f, 50f), floor, true);
            for (int x = -22; x <= 22; x += 11)
            {
                BuildWall("Perimeter Buttress N", map, x, 24.4f, 0.7f, 0.9f, 4.6f, obstacleLayer, dark, trim);
                BuildWall("Perimeter Buttress S", map, x, -24.4f, 0.7f, 0.9f, 4.6f, obstacleLayer, dark, trim);
            }

            BuildWall("North Perimeter Wall", map, 0f, 24.8f, 56f, 0.8f, 4.4f, obstacleLayer, wall, dark);
            BuildWall("South Perimeter Wall", map, 0f, -24.8f, 56f, 0.8f, 4.4f, obstacleLayer, wall, dark);
            BuildWall("West Perimeter Wall", map, -27.8f, 0f, 0.8f, 50f, 4.4f, obstacleLayer, wall, dark);
            BuildWall("East Perimeter Wall", map, 27.8f, 0f, 0.8f, 50f, 4.4f, obstacleLayer, wall, dark);

            // Courtyard tactical cover (mix of full walls, crouch-height barriers, and prone-friendly low cover)
            BuildWall("Jersey Barrier SW", map, -6.5f, -13.5f, 5.2f, 0.65f, 1.05f, obstacleLayer, wall, trim);
            BuildWall("Jersey Barrier SE", map, 6.5f, -12.5f, 5.2f, 0.65f, 1.05f, obstacleLayer, wall, trim);
            BuildWall("Low Curb Center", map, 0f, -9.0f, 4.2f, 0.55f, 0.58f, obstacleLayer, dark, trim);
            BuildWall("Courtyard Baffle W", map, -8.5f, -1.5f, 1.1f, 6.5f, 2.75f, obstacleLayer, wall, dark);
            BuildWall("Courtyard Baffle E", map, 8.5f, -0.5f, 1.1f, 6.5f, 2.75f, obstacleLayer, wall, dark);
            BuildWall("Center Cover N", map, -1.0f, 3.0f, 5.0f, 0.7f, 1.15f, obstacleLayer, wall, trim);
            BuildWall("Guard Pillar W", map, -18.5f, -10.0f, 1.5f, 1.5f, 3.6f, obstacleLayer, dark, trim);
            BuildWall("Guard Pillar E", map, 19.5f, -8.0f, 1.5f, 1.5f, 3.6f, obstacleLayer, dark, trim);
            BuildWall("Cargo Container W1", map, -21.5f, -4.0f, 2.8f, 5.2f, 2.2f, obstacleLayer, crate, dark);
            BuildWall("Cargo Crate W2", map, -16.5f, 3.5f, 2.2f, 2.2f, 1.15f, obstacleLayer, crate, dark);
            BuildWall("Cargo Container E1", map, 21.5f, -1.5f, 2.8f, 5.6f, 2.2f, obstacleLayer, crate, dark);
            BuildWall("Cargo Crate E2", map, 16.0f, -14.5f, 2.4f, 1.8f, 1.1f, obstacleLayer, crate, dark);
            return map;
        }

        private static void BuildWall(string name, Transform parent, float x, float z, float width, float length, float height,
            int layer, Material wall, Material trim)
        {
            GameObject body = Box(name, parent, new Vector3(x, height * 0.5f, z), new Vector3(width, height, length), wall, true);
            body.layer = layer;
            Box(name + " Cap", parent, new Vector3(x, height + 0.03f, z), new Vector3(width + 0.05f, 0.08f, length + 0.05f), trim);
        }

        private static GameObject BuildPlayer(Transform root, int layer, GameObject glock, Material flash, Material brass,
            ProjectilePool pool, NoiseEvent noise, int hitMask, ItemData[] catalog)
        {
            Transform player = Group("Player", root);
            player.localPosition = new Vector3(0f, 0.035f, -21.5f);
            player.gameObject.tag = "Player";
            player.gameObject.layer = layer;
            CharacterController motor = player.gameObject.AddComponent<CharacterController>();
            ConfigureMotor(motor);
            motor.center = new Vector3(0f, 0.91f, 0f);
            motor.height = 1.82f;
            motor.radius = 0.36f;
            var fps = player.gameObject.AddComponent<FPSPlayerController>();
            InventorySystem inventory = player.gameObject.AddComponent<InventorySystem>();
            SetArray(inventory, "catalog", catalog);
            player.gameObject.AddComponent<PlayerSaveAdapter>();

            Transform cameraRoot = Group("FPS Camera", player);
            cameraRoot.localPosition = new Vector3(0f, 1.68f, 0f);
            cameraRoot.gameObject.tag = "MainCamera";
            Camera camera = cameraRoot.gameObject.AddComponent<Camera>();
            camera.fieldOfView = 72f;
            camera.nearClipPlane = 0.035f;
            camera.farClipPlane = 150f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = AtmosphereColor;
            camera.allowHDR = true;
            var cameraData = cameraRoot.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraData.volumeLayerMask = 1;
            cameraRoot.gameObject.AddComponent<AudioListener>();

            Transform socket = Group("WeaponSocket", cameraRoot);
            socket.localPosition = new Vector3(0.175f, -0.185f, 0.34f);
            SetReferences(fps, ("viewCamera", camera), ("weaponSocket", socket));
            PlayerWeapon weapon = player.gameObject.AddComponent<PlayerWeapon>();
            Transform muzzle = SandboxGlockBuilder.Build(glock, socket, weapon, root, flash, brass);
            SetReferences(weapon, ("muzzle", muzzle), ("pool", pool), ("player", fps), ("noise", noise));
            SetMask(weapon, "aimLayers", hitMask);
            return player.gameObject;
        }

        private static EnemyAIController BuildEnemy(string name, Transform root, Vector3 start, Vector3 end,
            int targetLayer, int obstructionLayer, GameObject prefab, AnimatorController controller,
            bool hasAttack, bool hasDeath, Material body, Material armor, Material green, NoiseEvent noise, Camera view)
        {
            Transform route = Group(name + " Route", root);
            Transform from = Group("A", route);
            from.position = start;
            Transform to = Group("B", route);
            to.position = end;

            Transform enemy = Group(name, root);
            enemy.SetPositionAndRotation(start, Quaternion.LookRotation(end - start));
            Transform visual = Group("VisualRoot", enemy);
            Animator animator = BuildCharacter(visual, prefab, controller, body);
            ConfigureMotor(enemy.gameObject.AddComponent<CharacterController>());
            NavMeshAgent agent = enemy.gameObject.AddComponent<NavMeshAgent>();
            agent.enabled = false;
            agent.radius = 0.43f;
            agent.height = 1.6f;
            agent.stoppingDistance = 0.12f;
            agent.acceleration = 16f;
            AIPerception perception = enemy.gameObject.AddComponent<AIPerception>();
            var settings = new SerializedObject(perception);
            settings.FindProperty("targetLayers").intValue = 1 << targetLayer;
            settings.FindProperty("obstructionLayers").intValue = 1 << obstructionLayer;
            settings.FindProperty("visionRadius").floatValue = 12f;
            settings.FindProperty("eyeOffset").vector3Value = new Vector3(0f, 1.43f, 0f);
            settings.ApplyModifiedPropertiesWithoutUndo();

            EnemyAIController ai = enemy.gameObject.AddComponent<EnemyAIController>();
            SandboxRagdollBuilder.Configure(ai, animator);
            SetReferences(ai, ("livingVisual", hasDeath ? null : visual.gameObject), ("noise", noise));
            SetArray(ai, "waypoints", new Object[] { to, from });
            SetReferences(enemy.gameObject.AddComponent<EnemyAnimationBridge>(), ("animator", animator),
                ("unanimatedAttackRoot", hasAttack ? null : visual));
            Transform bar = Group("World Health", enemy);
            bar.localPosition = Vector3.up * 1.95f;
            Box("Track", bar, Vector3.zero, new Vector3(0.69f, 0.095f, 0.018f), armor);
            Transform fill = Box("Fill", bar, new Vector3(0f, 0f, -0.016f), new Vector3(0.63f, 0.049f, 0.013f), green).transform;
            foreach (Renderer renderer in bar.GetComponentsInChildren<Renderer>())
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            SetReferences(enemy.gameObject.AddComponent<EnemyVisualFeedback>(), ("visualRoot", visual),
                ("healthBar", bar), ("healthFill", fill), ("view", view));
            return ai;
        }

        private static Animator BuildCharacter(Transform visual, GameObject prefab, AnimatorController controller, Material body)
        {
            var character = (GameObject)PrefabUtility.InstantiatePrefab(prefab, visual);
            character.transform.localPosition = Vector3.zero;
            Animator animator = character.GetComponentInChildren<Animator>(true);

            // Measure the rest-pose skin, not the padded bounds used to cull animations.
            float bottom = float.PositiveInfinity;
            float top = float.NegativeInfinity;
            var mesh = new Mesh();
            try
            {
                foreach (SkinnedMeshRenderer skin in character.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    Material[] materials = skin.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        if (materials[i] != null && materials[i].name == "HumanDummy_Red")
                            materials[i] = body;
                    skin.sharedMaterials = materials;

                    skin.BakeMesh(mesh);
                    Matrix4x4 toVisual = visual.worldToLocalMatrix * skin.localToWorldMatrix;
                    foreach (Vector3 vertex in mesh.vertices)
                    {
                        float y = toVisual.MultiplyPoint3x4(vertex).y;
                        bottom = Mathf.Min(bottom, y);
                        top = Mathf.Max(top, y);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }

            if (!(top > bottom))
                throw new InvalidOperationException($"Couldn't measure the skinned geometry of {prefab.name}.");

            float scale = 1.66f / (top - bottom);
            character.transform.localScale *= scale;
            character.transform.localPosition = Vector3.down * (bottom * scale);
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            return animator;
        }

        private static void ConfigureMotor(CharacterController motor)
        {
            motor.center = new Vector3(0f, 0.8f, 0f);
            motor.height = 1.6f;
            motor.radius = 0.43f;
            motor.skinWidth = 0.04f;
            motor.stepOffset = 0.2f;
            motor.minMoveDistance = 0f;
        }

        private static void BuildPickup(string name, Transform parent, Vector3 position, ItemData item,
            Material medWhite, Material medCross, Material dark, Material brass, Material crate, Material cardBody, Material cardGlow)
        {
            Transform pickup = Group(name, parent);
            pickup.localPosition = position;
            if (item.Category == ItemCategory.Keycard)
            {
                // Distinct 3D Security Keycard badge with gold chip, glowing magnetic strip, and point light
                Box("Card Tray", pickup, new Vector3(0f, -0.02f, 0f), new Vector3(0.32f, 0.02f, 0.22f), dark);
                Box("Keycard Body", pickup, new Vector3(0f, 0.005f, 0f), new Vector3(0.24f, 0.016f, 0.15f), cardBody);
                Box("Smart Chip", pickup, new Vector3(-0.06f, 0.015f, 0.01f), new Vector3(0.045f, 0.006f, 0.038f), brass);
                Box("Access Glow Strip", pickup, new Vector3(0.02f, 0.015f, -0.042f), new Vector3(0.18f, 0.008f, 0.024f), cardGlow);
                Box("Badge Clip", pickup, new Vector3(0f, 0.016f, 0.072f), new Vector3(0.04f, 0.012f, 0.022f), dark);
                Transform glow = Group("Keycard Beacon", pickup);
                glow.localPosition = Vector3.up * 0.22f;
                Light beacon = glow.gameObject.AddComponent<Light>();
                beacon.type = LightType.Point;
                beacon.color = new Color(0.25f, 0.92f, 1f);
                beacon.range = 2.8f;
                beacon.intensity = 1.6f;
            }
            else if (item.Category == ItemCategory.Ammo)
            {
                // Distinct military 9mm steel ammo box with brass band and latch
                Box("Ammo Tin", pickup, Vector3.zero, new Vector3(0.42f, 0.24f, 0.22f), crate);
                Box("Tin Lid", pickup, new Vector3(0f, 0.125f, 0f), new Vector3(0.44f, 0.035f, 0.24f), dark);
                Box("Caliber Stripe", pickup, new Vector3(0f, 0.01f, 0.112f), new Vector3(0.32f, 0.065f, 0.012f), brass);
                Box("Front Latch", pickup, new Vector3(0f, 0.08f, 0.118f), new Vector3(0.06f, 0.06f, 0.02f), dark);
            }
            else
            {
                // Distinct white & red-cross field medical kit
                float scale = item.HealAmount >= 50f ? 1.15f : 0.92f;
                Box("Med Case", pickup, Vector3.zero, new Vector3(0.44f, 0.20f, 0.32f) * scale, medWhite);
                Box("Case Trim", pickup, new Vector3(0f, -0.02f, 0f), new Vector3(0.46f, 0.03f, 0.34f) * scale, dark);
                Box("Red Cross H", pickup, new Vector3(0f, 0.105f * scale, 0f), new Vector3(0.18f, 0.014f, 0.055f) * scale, medCross);
                Box("Red Cross V", pickup, new Vector3(0f, 0.105f * scale, 0f), new Vector3(0.055f, 0.014f, 0.18f) * scale, medCross);
                Box("Carry Handle", pickup, new Vector3(0f, 0.01f, 0.17f * scale), new Vector3(0.14f, 0.04f, 0.035f) * scale, dark);
            }
            BoxCollider trigger = pickup.gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(0.68f, 0.45f, 0.56f);
            SetReferences(pickup.gameObject.AddComponent<WorldItemPickup>(), ("item", item));
            RestyleSupply(pickup, item);
        }

        public static void RestyleSupply(Transform pickup, ItemData item)
        {
            if (item == null) return;
            if (item.ItemId == "field_patch")
            {
                Shape("Med Case", new Vector3(0f, -0.035f, 0f), new Vector3(0.27f, 0.078f, 0.19f));
                Shape("Case Trim", new Vector3(0f, -0.021f, 0f), new Vector3(0.074f, 0.095f, 0.194f));
                Shape("Red Cross H", new Vector3(-0.077f, 0.009f, 0f), new Vector3(0.074f, 0.008f, 0.018f));
                Shape("Red Cross V", new Vector3(-0.077f, 0.009f, 0f), new Vector3(0.018f, 0.008f, 0.067f));
                Shape("Carry Handle", new Vector3(0.103f, -0.039f, 0f), new Vector3(0.074f, 0.036f, 0.146f));
            }
            else if (item.Category == ItemCategory.Ammo)
            {
                Shape("Caliber Stripe", new Vector3(-0.104f, 0.01f, 0.113f), new Vector3(0.13f, 0.041f, 0.013f));
                Shape("Front Latch", new Vector3(0.10f, 0.08f, 0.118f), new Vector3(0.06f, 0.06f, 0.02f));
            }

            void Shape(string name, Vector3 position, Vector3 size)
            {
                Transform part = pickup.Find(name);
                if (part == null) return;
                Undo.RecordObject(part, "Refine supply prop");
                part.localPosition = position;
                part.localScale = size;
            }
        }

        private static void BuildDoor(string name, string saveKey, Transform props, float x, float z,
            int layer, GameObject model, ItemData keycard)
        {
            const float clearance = 0.02f;
            Transform hinge = Group(name, props);
            hinge.gameObject.layer = layer;
            var leaf = (GameObject)PrefabUtility.InstantiatePrefab(model, hinge);
            leaf.transform.localPosition = Vector3.zero;
            // The imported leaf lies in the XZ plane. Stand it up without changing its proportions.
            leaf.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * leaf.transform.localRotation;
            Renderer[] renderers = leaf.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                throw new InvalidOperationException($"The door model {model.name} has no visible mesh.");
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
                bounds.Encapsulate(renderer.bounds);
            float scale = 2.28f / bounds.size.y;
            leaf.transform.localScale *= scale;
            Vector3 size = bounds.size * scale;
            float halfOpening = size.x * 0.5f + clearance;
            // The model's handle is on its left edge, so the pivot belongs on the right jamb.
            float leafCenter = -halfOpening;
            leaf.transform.localPosition = new Vector3(leafCenter - bounds.center.x * scale,
                clearance - bounds.min.y * scale, -bounds.center.z * scale);
            hinge.localPosition = new Vector3(x - leafCenter, 0f, z);
            var body = hinge.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var collider = hinge.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(leafCenter, size.y * 0.5f + clearance, 0f);
            collider.size = size;
            var obstacle = hinge.gameObject.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = collider.center;
            obstacle.size = collider.size;
            obstacle.carving = true;
            var door = new SerializedObject(hinge.gameObject.AddComponent<InteractableDoor>());
            door.FindProperty("hinge").objectReferenceValue = hinge;
            door.FindProperty("keycard").objectReferenceValue = keycard;
            door.FindProperty("saveKey").stringValue = saveKey;
            door.FindProperty("openAngle").floatValue = 92f;
            door.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildBarrel(string name, Transform parent, Vector3 position, int layer,
            Material red, Material trim, Material crate, ExplosionVfxPool visual)
        {
            Transform barrel = Group(name, parent);
            barrel.localPosition = position;
            barrel.gameObject.layer = layer;
            Shape(PrimitiveType.Cylinder, "Drum", barrel, Vector3.zero, new Vector3(0.78f, 0.59f, 0.78f), red);
            foreach (float y in new[] { -0.43f, 0.43f })
                Shape(PrimitiveType.Cylinder, "Hazard Band", barrel, Vector3.up * y,
                    new Vector3(0.81f, 0.037f, 0.81f), trim);
            var collider = barrel.gameObject.AddComponent<CapsuleCollider>();
            collider.radius = 0.39f;
            collider.height = 1.23f;
            var health = new SerializedObject(barrel.gameObject.AddComponent<HealthComponent>());
            health.FindProperty("maxHealth").floatValue = 50f;
            health.ApplyModifiedPropertiesWithoutUndo();
            SetReferences(barrel.gameObject.AddComponent<ExplosiveBarrel>(), ("explosionVfx", visual));

            GameObject loose = Box("Loose Crate", parent, position + new Vector3(0.95f, -0.36f, 0.65f),
                new Vector3(0.76f, 0.52f, 0.68f), crate, true);
            loose.layer = layer;
            loose.AddComponent<Rigidbody>().mass = 4f;
        }

        private static ParticleSystem GetExplosionPrefab()
        {
            const string path = ProjectFolder + "/Prefabs/SandboxExplosion.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
                return existing.GetComponent<ParticleSystem>();

            var source = new GameObject("SandboxExplosion");
            try
            {
                var particles = source.AddComponent<ParticleSystem>();
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = particles.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.65f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.0f, 7.4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.64f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.25f, 0.05f), new Color(1f, 0.8f, 0.14f));
                main.gravityModifier = 0.5f;
                main.maxParticles = 48;
                var emission = particles.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)30, (short)42) });
                var shape = particles.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.26f;
                source.GetComponent<ParticleSystemRenderer>().sharedMaterial = GetMaterial(
                    Shader.Find("Universal Render Pipeline/Particles/Unlit"), "Explosion Cinder", new Color(1.8f, 0.8f, 0.35f));
                return PrefabUtility.SaveAsPrefabAsset(source, path).GetComponent<ParticleSystem>();
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }

        private static void BuildLighting(Transform root)
        {
            Transform sun = Group("Courtyard Sun", root);
            sun.rotation = Quaternion.Euler(34f, 118f, 0f);
            Light light = sun.gameObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.4f;
            light.useColorTemperature = true;
            light.colorTemperature = 4800f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.87f;
            RenderSettings.sun = light;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color32(149, 171, 194, 255);
            RenderSettings.ambientEquatorColor = new Color32(91, 108, 128, 255);
            RenderSettings.ambientGroundColor = new Color32(52, 61, 70, 255);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = AtmosphereColor;
            RenderSettings.fogStartDistance = 28f;
            RenderSettings.fogEndDistance = 90f;

            const string profilePath = ProjectFolder + "/DataAssets/CourtyardAtmosphere.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            T GetOverride<T>() where T : VolumeComponent
            {
                if (!profile.TryGet(out T value))
                {
                    value = profile.Add<T>();
                    AssetDatabase.AddObjectToAsset(value, profile);
                }
                value.active = true;
                EditorUtility.SetDirty(value);
                return value;
            }

            Bloom bloom = GetOverride<Bloom>();
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.16f);
            bloom.scatter.Override(0.58f);
            GetOverride<Tonemapping>().mode.Override(TonemappingMode.ACES);
            Vignette vignette = GetOverride<Vignette>();
            vignette.intensity.Override(0.15f);
            vignette.smoothness.Override(0.38f);
            EditorUtility.SetDirty(profile);

            Volume volume = Group("Courtyard Atmosphere (Global)", root).gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = profile;
        }

        private static Projectile GetProjectile(Material color, int hitMask)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            GameObject source = prefab != null ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject("SandboxProjectile");
            try
            {
                source.transform.localScale = Vector3.one;
                if (source.TryGetComponent(out MeshRenderer mesh))
                {
                    Object.DestroyImmediate(mesh);
                    if (source.TryGetComponent(out MeshFilter filter))
                        Object.DestroyImmediate(filter);
                }

                if (!source.TryGetComponent(out TrailRenderer trail))
                    trail = source.AddComponent<TrailRenderer>();
                trail.sharedMaterial = color;
                trail.shadowCastingMode = ShadowCastingMode.Off;
                trail.time = 0.065f;
                trail.startWidth = 0.042f;
                trail.endWidth = 0.004f;
                trail.minVertexDistance = 0.045f;
                trail.emitting = false;
                if (!source.TryGetComponent(out Projectile component))
                    component = source.AddComponent<Projectile>();
                var projectile = new SerializedObject(component);
                projectile.FindProperty("hitLayers").intValue = hitMask;
                projectile.FindProperty("speed").floatValue = 68f;
                projectile.FindProperty("radius").floatValue = 0.032f;
                projectile.FindProperty("trail").objectReferenceValue = trail;
                projectile.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(source, PrefabPath).GetComponent<Projectile>();
            }
            finally
            {
                if (prefab != null)
                    PrefabUtility.UnloadPrefabContents(source);
                else
                    Object.DestroyImmediate(source);
            }
        }

        private static ParticleSystem GetSparkPrefab()
        {
            const string path = ProjectFolder + "/Prefabs/SandboxHitSpark.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
                return existing.GetComponent<ParticleSystem>();

            var source = new GameObject("SandboxHitSpark");
            try
            {
                var particles = source.AddComponent<ParticleSystem>();
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = particles.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.28f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.09f, 0.23f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.3f, 3.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.045f);
                main.maxParticles = 12;
                var emission = particles.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)7, (short)10) });
                var shape = particles.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 47f;
                shape.radius = 0.018f;
                var renderer = source.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 2.8f;
                renderer.velocityScale = 0.08f;
                renderer.sharedMaterial = GetMaterial(Shader.Find("Universal Render Pipeline/Particles/Unlit"),
                    "Impact Gold", new Color32(255, 176, 59, 255));
                return PrefabUtility.SaveAsPrefabAsset(source, path).GetComponent<ParticleSystem>();
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }

        private static NavMeshData BakeNavigation(Transform map)
        {
            const string path = ProjectFolder + "/DataAssets/CourtyardNavMesh.asset";
            var sources = new List<NavMeshBuildSource>();
            int blocked = NavMesh.GetAreaFromName("Not Walkable");
            foreach (BoxCollider box in map.GetComponentsInChildren<BoxCollider>())
            {
                if (box.isTrigger || box.bounds.min.y > 2.1f) continue;
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    size = box.size,
                    transform = box.transform.localToWorldMatrix * Matrix4x4.Translate(box.center),
                    area = box.gameObject.layer == 0 ? 0 : blocked
                });
            }

            var bounds = new Bounds(Vector3.up * 1.5f, new Vector3(60f, 8f, 54f));
            NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(0);
            NavMeshData data = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            if (data == null)
            {
                data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
                if (data == null)
                    throw new InvalidOperationException("The courtyard NavMesh bake returned no data.");
                AssetDatabase.CreateAsset(data, path);
            }
            else if (NavMeshBuilder.UpdateNavMeshData(data, settings, sources, bounds))
                EditorUtility.SetDirty(data);
            else
                throw new InvalidOperationException("The courtyard NavMesh could not be updated.");

            return data;
        }

        private static ItemData GetItem(string assetName, string id, string displayName, ItemCategory category,
            float weightKg, float heal, int ammoAmount, int stack, string description)
        {
            string path = $"{ProjectFolder}/DataAssets/{assetName}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            bool created = item == null;
            if (created)
                item = ScriptableObject.CreateInstance<ItemData>();

            var data = new SerializedObject(item);
            data.FindProperty("itemId").stringValue = id;
            data.FindProperty("displayName").stringValue = displayName;
            data.FindProperty("category").enumValueIndex = (int)category;
            data.FindProperty("description").stringValue = description;
            data.FindProperty("weightKg").floatValue = weightKg;
            data.FindProperty("healAmount").floatValue = heal;
            data.FindProperty("ammoAmount").intValue = ammoAmount;
            data.FindProperty("maxStack").intValue = stack;
            data.ApplyModifiedPropertiesWithoutUndo();
            if (created)
                AssetDatabase.CreateAsset(item, path);
            else
                EditorUtility.SetDirty(item);
            return item;
        }

        private static Material GetMaterial(Shader shader, string name, Color color, string folder = ArenaMaterials)
        {
            string path = $"{folder}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;

            material = new Material(shader) { color = color };
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", 0.27f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static (int, int) EnsureLayers()
        {
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = settings.FindProperty("layers");
            int player = FindOrAddLayer(layers, "Player");
            int obstacle = FindOrAddLayer(layers, "Obstacle");
            settings.ApplyModifiedPropertiesWithoutUndo();
            return (player, obstacle);
        }

        private static int FindOrAddLayer(SerializedProperty layers, string name)
        {
            int free = -1;
            for (int i = 0; i < layers.arraySize; i++)
            {
                string current = layers.GetArrayElementAtIndex(i).stringValue;
                if (current == name)
                    return i;
                if (i >= 8 && free == -1 && string.IsNullOrEmpty(current))
                    free = i;
            }

            if (free < 0)
                throw new InvalidOperationException($"No free layer for '{name}'.");
            layers.GetArrayElementAtIndex(free).stringValue = name;
            return free;
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
                AssetDatabase.CreateFolder(parent, name);
        }

        private static Transform Group(string name, Transform parent)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 scale,
            Material material, bool collider = false) => Shape(PrimitiveType.Cube, name, parent, position, scale,
            material, collider);

        private static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 position,
            Vector3 scale, Material material, bool collider = false)
        {
            GameObject result = GameObject.CreatePrimitive(type);
            result.name = name;
            result.transform.SetParent(parent, false);
            result.transform.localPosition = position;
            result.transform.localScale = scale;
            result.GetComponent<Renderer>().sharedMaterial = material;
            if (!collider)
                Object.DestroyImmediate(result.GetComponent<Collider>());
            return result;
        }

        private static void SetReferences(Object component, params (string Name, Object Value)[] fields)
        {
            var serialized = new SerializedObject(component);
            foreach (var field in fields)
                serialized.FindProperty(field.Name).objectReferenceValue = field.Value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetMask(Object component, string field, int mask)
        {
            var serialized = new SerializedObject(component);
            serialized.FindProperty(field).intValue = mask;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(Object component, string field, IReadOnlyList<Object> references)
        {
            var serialized = new SerializedObject(component);
            SerializedProperty array = serialized.FindProperty(field);
            array.arraySize = references.Count;
            for (int i = 0; i < references.Count; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = references[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

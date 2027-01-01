using System;
using System.Linq;
using Sandbox.AI;
using Sandbox.Combat;
using Sandbox.Core;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sandbox.Editor
{
    public static partial class SandboxArenaBuilder
    {
        public static void ConfigureCombat(GameObject root)
        {
            ProjectilePool pool = root.GetComponentInChildren<ProjectilePool>();
            FPSPlayerController player = root.GetComponentInChildren<FPSPlayerController>();
            PlayerWeapon weapon = player.GetComponent<PlayerWeapon>();
            AudioManager audio = GetOrAdd<AudioManager>(pool.gameObject);
            AudioClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{ProjectFolder}/Audio/{name}.wav")
                ?? throw new InvalidOperationException($"Missing audio clip: {name}");
            SetReferences(audio, ("shot", Clip("Glock/Shot")), ("reload", Clip("Glock/Reload")),
                ("dryFire", Clip("Glock/BlankShot")), ("surfaceImpact", Clip("Glock/WallShot")),
                ("keycard", Clip("Keycard")), ("doorOpen", Clip("Metal_Door_Open")),
                ("doorClose", Clip("Metal_Door_Closed")), ("barrelExplosion", Clip("Explosion_Barrel")));
            SetArray(audio, "footsteps", new Object[] { Clip("Footstep/Foot_Step1"), Clip("Footstep/Foot_Step2"), Clip("Footstep/Foot_Step3") });
            foreach (Component client in root.GetComponentsInChildren<ExplosiveBarrel>(true).Cast<Component>()
                         .Concat(root.GetComponentsInChildren<InteractableDoor>(true)).Append(player).Append(weapon).Append(pool))
                SetReferences(client, ("audioManager", audio));
            var projectile = (Projectile)new SerializedObject(pool).FindProperty("prefab").objectReferenceValue;
            var projectileMask = new SerializedObject(projectile).FindProperty("hitLayers").intValue;
            SetMask(projectile, "hitLayers", projectileMask | 1 << player.gameObject.layer);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(SandboxGlockBuilder.ModelPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(SandboxEnemyAssets.ControllerPath);
            var attack = (AnimationClip)controller.layers[0].stateMachine.states.Single(s => s.state.name == "Attack").state.motion;
            Transform weaponMuzzle = (Transform)new SerializedObject(weapon).FindProperty("muzzle").objectReferenceValue;
            GameObject flashTemplate = weaponMuzzle.Find("Muzzle Flash").gameObject;
            foreach (EnemyAIController enemy in root.GetComponentsInChildren<EnemyAIController>())
            {
                SetReferences(enemy, ("audioManager", audio));
                var animator = enemy.GetComponentInChildren<Animator>();
                ConfigureHitZones(SandboxRagdollBuilder.Configure(enemy, animator));
                SetReferences(enemy.GetComponent<EnemyAnimationBridge>(), ("unanimatedAttackRoot", null));
                Transform bar = enemy.transform.Find("World Health");
                if (bar != null) Undo.DestroyObjectImmediate(bar.gameObject);
                SetReferences(enemy.GetComponent<EnemyVisualFeedback>(), ("healthBar", null), ("healthFill", null));

                Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Transform grip = hand.Find("Pistol Grip");
                if (grip == null)
                {
                    grip = Group("Pistol Grip", hand);
                    Transform gun = ((GameObject)PrefabUtility.InstantiatePrefab(model, grip)).transform;
                    gun.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    gun.localScale = Vector3.one * (0.029f / grip.lossyScale.x);
                    gun.localPosition = -(gun.localRotation * Vector3.Scale(new Vector3(2.2f, -0.6f, 0f), gun.localScale));
                    foreach (Animator modelAnimator in gun.GetComponentsInChildren<Animator>(true)) modelAnimator.enabled = false;
                    Transform muzzle = Group("Muzzle", grip);
                    muzzle.position = gun.TransformPoint(new Vector3(-4.30f, 1.39f, 0f));
                    GameObject flash = Object.Instantiate(flashTemplate, muzzle, false);
                    flash.name = "Muzzle Flash";
                    flash.transform.localScale = Vector3.one / muzzle.lossyScale.x;
                    flash.SetActive(false);
                }
                CalibrateGrip(enemy, animator, hand, grip, attack);
                var dropBody = GetOrAdd<Rigidbody>(grip.gameObject);
                dropBody.mass = 0.8f;
                dropBody.isKinematic = true;
                dropBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var dropCollider = GetOrAdd<BoxCollider>(grip.gameObject);
                dropCollider.size = new Vector3(0.045f, 0.145f, 0.23f) / grip.lossyScale.x;
                dropCollider.center = new Vector3(0f, 0.035f, 0.07f) / grip.lossyScale.x;
                dropCollider.enabled = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                Transform tip = grip.Find("Muzzle");
                EnemyPistol pistol = GetOrAdd<EnemyPistol>(enemy.gameObject);
                SetReferences(pistol, ("projectilePool", pool), ("audioManager", audio), ("muzzle", tip),
                    ("muzzleFlash", tip.Find("Muzzle Flash").gameObject), ("grip", grip), ("animator", animator),
                    ("dropBody", dropBody), ("dropCollider", dropCollider));
                SetMask(pistol, "coverLayers", LayerMask.GetMask("Obstacle"));
            }
        }

        private static void CalibrateGrip(EnemyAIController enemy, Animator animator, Transform hand, Transform grip, AnimationClip attack)
        {
            var probe = Object.Instantiate(animator.gameObject);
            probe.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                probe.transform.SetPositionAndRotation(animator.transform.position, animator.transform.rotation);
                attack.SampleAnimation(probe, attack.length * 0.4f);
                var sampledHand = probe.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.RightHand);
                grip.localRotation = Quaternion.Inverse(sampledHand.rotation) * enemy.transform.rotation;
                Transform knuckle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                grip.localPosition = knuckle != null ? hand.InverseTransformPoint(knuckle.position) * 0.38f : Vector3.zero;
            }
            finally { Object.DestroyImmediate(probe); }
        }

        private static void ConfigureHitZones(EnemyRagdollController ragdoll)
        {
            var data = new SerializedObject(ragdoll);
            var physical = data.FindProperty("ragdollColliders");
            var live = data.FindProperty("liveHitZones");
            if (live.arraySize > 0) return;
            live.arraySize = physical.arraySize;
            for (int i = 0; i < physical.arraySize; i++)
            {
                var part = (CapsuleCollider)physical.GetArrayElementAtIndex(i).objectReferenceValue;
                HitRegion region = i == 2 ? HitRegion.Head : i >= 3 && i <= 6 ? HitRegion.Legs : HitRegion.Torso;
                var hit = Group(region + " Hit Zone", part.transform.parent);
                hit.SetLocalPositionAndRotation(part.transform.localPosition, part.transform.localRotation);
                hit.gameObject.layer = part.gameObject.layer;
                var shape = hit.gameObject.AddComponent<CapsuleCollider>();
                shape.radius = part.radius;
                shape.height = part.height;
                shape.isTrigger = true;
                live.GetArrayElementAtIndex(i).objectReferenceValue = shape;
                Tag(hit.gameObject);
                Tag(part.gameObject);

                void Tag(GameObject target)
                {
                    var tag = new SerializedObject(GetOrAdd<EnemyHitZone>(target));
                    tag.FindProperty("region").enumValueIndex = (int)region;
                    tag.ApplyModifiedProperties();
                }
            }
            data.ApplyModifiedProperties();
        }

        private static T GetOrAdd<T>(GameObject target) where T : Component =>
            target.TryGetComponent(out T existing) ? existing : Undo.AddComponent<T>(target);
    }
}

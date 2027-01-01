using System;
using Sandbox.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Sandbox.Editor
{
    internal static class SandboxGlockBuilder
    {
        internal const string ModelFolder = "Assets/_Project/Models/Glock";
        internal const string ModelPath = ModelFolder + "/Glock17.fbx";

        internal static Transform Build(GameObject prefab, Transform socket, PlayerWeapon weapon, Transform arena,
            Material flashMaterial, Material casingMaterial)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, socket);
            model.transform.localPosition = new Vector3(0f, -0.012f, 0.016f);
            model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            model.transform.localScale = Vector3.one * 0.029f;
            Transform slide = model.transform.Find("body/slide");
            Transform magazine = model.transform.Find("body/mag");
            if (slide == null || magazine == null)
                throw new InvalidOperationException("The Glock FBX must contain body/slide and body/mag.");

            foreach (Animator animator in model.GetComponentsInChildren<Animator>(true))
                animator.enabled = false;
            foreach (SkinnedMeshRenderer renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                renderer.updateWhenOffscreen = true;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            // The FBX lacks sockets. The bore center was measured in the imported model's bind pose.
            Transform muzzle = Create("MuzzlePoint", socket);
            muzzle.localPosition = socket.InverseTransformPoint(model.transform.TransformPoint(new Vector3(-4.30f, 1.39f, 0f)));
            Transform ejection = Create("Ejection Port", socket);
            ejection.localPosition = socket.InverseTransformPoint(model.transform.TransformPoint(new Vector3(0.55f, 1.58f, 0.7f)));
            Transform flashRoot = Create("Muzzle Flash", muzzle);
            Primitive("Flash Core", PrimitiveType.Sphere, flashRoot, new Vector3(0f, 0f, 0.043f),
                new Vector3(0.064f, 0.058f, 0.14f), flashMaterial);
            var flash = flashRoot.gameObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.intensity = 3.5f;
            flash.range = 2.4f;
            flash.color = new Color(1f, 0.61f, 0.24f);
            flashRoot.gameObject.SetActive(false);

            Transform casingContainer = Create("Brass Pool", arena);
            Transform template = Create("Brass Template", casingContainer);
            template.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            Primitive("Brass", PrimitiveType.Cylinder, template, Vector3.zero,
                new Vector3(0.014f, 0.014f, 0.014f), casingMaterial);
            var collider = template.gameObject.AddComponent<CapsuleCollider>();
            collider.radius = 0.007f;
            collider.height = 0.028f;
            Rigidbody casing = template.gameObject.AddComponent<Rigidbody>();
            casing.mass = 0.02f;
            casing.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            casing.maxAngularVelocity = 25f;
            template.gameObject.SetActive(false);

            var visual = new SerializedObject(socket.gameObject.AddComponent<GlockVisualController>());
            visual.FindProperty("weapon").objectReferenceValue = weapon;
            visual.FindProperty("slide").objectReferenceValue = slide;
            visual.FindProperty("magazine").objectReferenceValue = magazine;
            visual.FindProperty("ejectionPort").objectReferenceValue = ejection;
            visual.FindProperty("muzzleFlash").objectReferenceValue = flashRoot.gameObject;
            visual.FindProperty("casingTemplate").objectReferenceValue = casing;
            visual.FindProperty("casingContainer").objectReferenceValue = casingContainer;
            visual.ApplyModifiedPropertiesWithoutUndo();
            return muzzle;
        }

        private static Transform Create(string name, Transform parent)
        {
            Transform child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static void Primitive(string name, PrimitiveType shape, Transform parent, Vector3 position,
            Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            Renderer renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Object.DestroyImmediate(part.GetComponent<Collider>());
        }
    }
}

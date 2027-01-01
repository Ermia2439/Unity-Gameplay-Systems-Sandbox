using System;
using System.Collections.Generic;
using Sandbox.AI;
using UnityEditor;
using UnityEngine;

namespace Sandbox.Editor
{
    public static class SandboxRagdollBuilder
    {
        public static EnemyRagdollController Configure(EnemyAIController enemy, Animator animator)
        {
            if (enemy == null || animator == null || !animator.transform.IsChildOf(enemy.transform))
                throw new ArgumentException("The animator must belong to the enemy hierarchy.");
            if (animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
                throw new ArgumentException("A valid humanoid avatar is required.");

            EnemyRagdollController existing = enemy.GetComponent<EnemyRagdollController>();
            if (existing != null)
                return existing;

            Transform Bone(HumanBodyBones bone) => animator.GetBoneTransform(bone);
            Transform chest = Bone(HumanBodyBones.Chest) ?? Bone(HumanBodyBones.Spine);
            Transform[] bones =
            {
                Bone(HumanBodyBones.Hips), chest, Bone(HumanBodyBones.Head),
                Bone(HumanBodyBones.LeftUpperLeg), Bone(HumanBodyBones.LeftLowerLeg),
                Bone(HumanBodyBones.RightUpperLeg), Bone(HumanBodyBones.RightLowerLeg),
                Bone(HumanBodyBones.LeftUpperArm), Bone(HumanBodyBones.LeftLowerArm),
                Bone(HumanBodyBones.RightUpperArm), Bone(HumanBodyBones.RightLowerArm)
            };
            var unique = new HashSet<Transform>();
            foreach (Transform bone in bones)
            {
                if (bone == null || !unique.Add(bone))
                    throw new InvalidOperationException("The humanoid must have distinct hips, torso, head and limb bones.");
                if (bone.GetComponent<Rigidbody>() != null || bone.GetComponent<Collider>() != null ||
                    bone.GetComponent<Joint>() != null)
                    throw new InvalidOperationException($"Bone {bone.name} already has physics components.");
                Vector3 scale = bone.lossyScale;
                if (scale.x <= 0f || scale.y <= 0f || scale.z <= 0f ||
                    Mathf.Abs(scale.x - scale.y) > scale.x * 0.01f ||
                    Mathf.Abs(scale.x - scale.z) > scale.x * 0.01f)
                    throw new InvalidOperationException($"Bone {bone.name} requires positive uniform scale for ragdoll physics.");
            }

            Transform leftFoot = Bone(HumanBodyBones.LeftFoot);
            Transform rightFoot = Bone(HumanBodyBones.RightFoot);
            Transform leftHand = Bone(HumanBodyBones.LeftHand);
            Transform rightHand = Bone(HumanBodyBones.RightHand);
            if (leftFoot == null || rightFoot == null || leftHand == null || rightHand == null)
                throw new InvalidOperationException("The humanoid must have hands and feet to size its ragdoll.");

            float height = Vector3.Distance(bones[2].position, (leftFoot.position + rightFoot.position) * 0.5f);
            if (height < 0.1f)
                throw new InvalidOperationException("The humanoid is too small to construct a ragdoll.");

            Vector3[] ends =
            {
                bones[1].position, bones[2].position, bones[2].position + animator.transform.up * (height * 0.18f),
                bones[4].position, leftFoot.position, bones[6].position, rightFoot.position,
                bones[8].position, leftHand.position, bones[10].position, rightHand.position
            };
            for (int i = 0; i < bones.Length; i++)
                if (Vector3.Distance(bones[i].position, ends[i]) < height * 0.01f)
                    throw new InvalidOperationException($"Bone {bones[i].name} has a zero-length segment.");

            int[] parents = { -1, 0, 1, 0, 3, 0, 5, 1, 7, 1, 9 };
            float[] masses = { 8f, 10f, 4f, 5f, 3f, 5f, 3f, 2f, 1f, 2f, 1f };
            float[] radii = { .11f, .13f, .09f, .075f, .055f, .075f, .055f, .05f, .04f, .05f, .04f };
            var bodies = new Rigidbody[bones.Length];
            var colliders = new Collider[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                Rigidbody body = bones[i].gameObject.AddComponent<Rigidbody>();
                body.mass = masses[i];
                body.isKinematic = true;
                bodies[i] = body;

                var part = new GameObject("Ragdoll Collider");
                part.layer = enemy.gameObject.layer;
                part.transform.SetParent(bones[i], false);
                Vector3 end = bones[i].InverseTransformPoint(ends[i]);
                part.transform.localPosition = end * 0.5f;
                part.transform.localRotation = Quaternion.FromToRotation(Vector3.up, end.normalized);
                CapsuleCollider capsule = part.AddComponent<CapsuleCollider>();
                capsule.radius = height * radii[i] / bones[i].lossyScale.x;
                capsule.height = Mathf.Max(end.magnitude, capsule.radius * 2f);
                capsule.enabled = false;
                colliders[i] = capsule;

                if (parents[i] >= 0)
                {
                    CharacterJoint joint = bones[i].gameObject.AddComponent<CharacterJoint>();
                    joint.connectedBody = bodies[parents[i]];
                    joint.enableCollision = false;
                    joint.axis = bones[i].InverseTransformDirection(animator.transform.right);
                    joint.swingAxis = bones[i].InverseTransformDirection(animator.transform.forward);
                    joint.lowTwistLimit = new SoftJointLimit { limit = -30f };
                    joint.highTwistLimit = new SoftJointLimit { limit = 30f };
                    joint.swing1Limit = new SoftJointLimit { limit = 45f };
                    joint.swing2Limit = new SoftJointLimit { limit = 45f };
                    joint.enableProjection = true;
                }
            }

            EnemyRagdollController controller = enemy.gameObject.AddComponent<EnemyRagdollController>();
            var serialized = new SerializedObject(controller);
            serialized.FindProperty("animator").objectReferenceValue = animator;
            SerializedProperty bodyArray = serialized.FindProperty("bodies");
            SerializedProperty colliderArray = serialized.FindProperty("ragdollColliders");
            bodyArray.arraySize = bodies.Length;
            colliderArray.arraySize = colliders.Length;
            for (int i = 0; i < bodies.Length; i++)
            {
                bodyArray.GetArrayElementAtIndex(i).objectReferenceValue = bodies[i];
                colliderArray.GetArrayElementAtIndex(i).objectReferenceValue = colliders[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();

            int obstacle = LayerMask.NameToLayer("Obstacle");
            if (Physics.GetIgnoreLayerCollision(enemy.gameObject.layer, 0) ||
                (obstacle >= 0 && Physics.GetIgnoreLayerCollision(enemy.gameObject.layer, obstacle)))
                Debug.LogWarning("The enemy layer cannot collide with the courtyard ground or obstacles. Check the collision matrix.", enemy);
            return controller;
        }
    }
}

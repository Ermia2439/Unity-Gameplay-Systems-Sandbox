using UnityEngine;

namespace Sandbox.AI
{
    [DisallowMultipleComponent]
    public sealed class EnemyRagdollController : MonoBehaviour
    {
        private static readonly int GetUpFront = Animator.StringToHash("Base Layer.GetUpFront");
        private static readonly int GetUpBack = Animator.StringToHash("Base Layer.GetUpBack");
        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        [SerializeField] private Animator animator;
        [SerializeField] private Rigidbody[] bodies = new Rigidbody[0];
        [SerializeField] private Collider[] ragdollColliders = new Collider[0];
        [SerializeField] private Collider[] liveHitZones = new Collider[0];

        public bool HasHitZones => liveHitZones.Length > 0;
        private readonly RaycastHit[] groundHits = new RaycastHit[16];
        private Transform[] poseTransforms;
        private Vector3[] localPositions;
        private Quaternion[] localRotations;
        private Vector3[] localScales;
        private bool animatorWasEnabled;
        private float dynamicTime;
        private float settledTime;
        private Transform hipsBone;
        private Transform chestBone;
        private Vector3 chestForward;
        private int getUpClip;

        internal bool GetUpPlaying => getUpClip != 0 && animator.isActiveAndEnabled &&
            animator.GetCurrentAnimatorStateInfo(0).fullPathHash == getUpClip &&
            animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f;

        internal bool TryGetGround(out Vector3 position)
        {
            position = default;
            if (bodies.Length == 0 || bodies[0] == null) return false;
            Rigidbody hips = bodies[0];
            if (!hips.isKinematic && Mathf.Abs(hips.linearVelocity.y) > 0.8f) return false;
            return TryFindGround(hips.position + Vector3.up * 0.2f, 0.75f, out position);
        }

        internal bool TryFindGround(Vector3 origin, float distance, out Vector3 position)
        {
            position = default;
            float nearest = distance;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, nearest,
                LayerMask.GetMask("Default", "Obstacle"), QueryTriggerInteraction.Ignore);
            if (count == groundHits.Length) return false;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                if (hit.distance >= nearest || hit.normal.y < 0.55f || hit.collider.transform.IsChildOf(transform)) continue;
                nearest = hit.distance;
                position = hit.point;
                found = true;
            }
            return found;
        }

        private void Awake()
        {
            if (animator == null)
                return;

            animatorWasEnabled = animator.enabled;
            if (animator.isHuman)
            {
                hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
                chestBone = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
                if (chestBone != null) chestForward = chestBone.InverseTransformDirection(transform.forward);
            }
            poseTransforms = animator.GetComponentsInChildren<Transform>(true);
            localPositions = new Vector3[poseTransforms.Length];
            localRotations = new Quaternion[poseTransforms.Length];
            localScales = new Vector3[poseTransforms.Length];
            for (int i = 0; i < poseTransforms.Length; i++)
            {
                localPositions[i] = poseTransforms[i].localPosition;
                localRotations[i] = poseTransforms[i].localRotation;
                localScales[i] = poseTransforms[i].localScale;
            }
            ResetRagdoll();
        }

        public bool Activate(Vector3 hitPoint, Vector3 hitImpulse, Vector3 worldVelocity)
        {
            if (animator == null || bodies.Length == 0 || ragdollColliders.Length == 0)
                return false;
            foreach (Rigidbody body in bodies)
                if (body == null || !body.gameObject.activeInHierarchy)
                    return false;
            foreach (Collider part in ragdollColliders)
                if (part == null || !part.gameObject.activeInHierarchy)
                    return false;

            animator.enabled = false;
            getUpClip = 0;
            foreach (Collider part in liveHitZones) part.enabled = false;
            foreach (Rigidbody body in bodies)
            {
                body.isKinematic = false;
                body.detectCollisions = true;
                body.linearVelocity = worldVelocity;
            }
            foreach (Collider part in ragdollColliders)
                part.enabled = true;

            if (hitImpulse.sqrMagnitude > 0f)
            {
                Physics.SyncTransforms();
                Collider nearest = ragdollColliders[0];
                float distance = (nearest.ClosestPoint(hitPoint) - hitPoint).sqrMagnitude;
                for (int i = 1; i < ragdollColliders.Length; i++)
                {
                    Collider part = ragdollColliders[i];
                    float candidate = (part.ClosestPoint(hitPoint) - hitPoint).sqrMagnitude;
                    if (candidate < distance)
                    {
                        nearest = part;
                        distance = candidate;
                    }
                }
                if (nearest.attachedRigidbody != null)
                    nearest.attachedRigidbody.AddForceAtPosition(hitImpulse, hitPoint, ForceMode.Impulse);
            }
            dynamicTime = settledTime = 0f;
            enabled = true;
            return true;
        }

        private void FixedUpdate()
        {
            const float settledSpeedSquared = 0.04f;
            float dt = Time.fixedDeltaTime;
            dynamicTime += dt;
            bool settled = true;
            foreach (Rigidbody body in bodies)
                if (body.linearVelocity.sqrMagnitude >= settledSpeedSquared ||
                    body.angularVelocity.sqrMagnitude >= settledSpeedSquared)
                {
                    settled = false;
                    break;
                }

            settledTime = settled ? settledTime + dt : 0f;
            if (settledTime < 1.5f && dynamicTime < 5f || !TryGetGround(out _))
                return;

            foreach (Rigidbody body in bodies)
                body.isKinematic = true;
            enabled = false;
        }

        internal bool PlayGetUp(Vector3 floor, Vector3 footOffset)
        {
            Vector3 hips = hipsBone != null ? hipsBone.position : bodies[0].position;
            Vector3 bodyAxis = chestBone != null ? Vector3.ProjectOnPlane(chestBone.position - hips, Vector3.up) : Vector3.zero;
            bool faceUp = chestBone != null && Vector3.Dot(chestBone.TransformDirection(chestForward), Vector3.up) >= 0f;
            int clip = faceUp ? GetUpBack : GetUpFront;
            transform.position = floor - transform.TransformVector(footOffset) + Vector3.up * 0.03f;
            ResetRagdoll();
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null || !animator.HasState(0, clip))
                return false;

            animator.SetBool("IsAttacking", false);
            animator.Play(clip, 0, 0f);
            animator.Update(0f);
            if (hipsBone != null && chestBone != null && bodyAxis.sqrMagnitude > 0.0025f)
            {
                Vector3 clipAxis = Vector3.ProjectOnPlane(chestBone.position - hipsBone.position, Vector3.up);
                if (clipAxis.sqrMagnitude > 0.0025f)
                    transform.Rotate(Vector3.up, Vector3.SignedAngle(clipAxis, bodyAxis, Vector3.up), Space.World);
                // Match the first frame to the fallen pelvis without changing floor height.
                transform.position += Vector3.ProjectOnPlane(hips - hipsBone.position, Vector3.up);
            }
            getUpClip = clip;
            return true;
        }

        internal void FinishGetUp()
        {
            if (getUpClip == 0) return;
            getUpClip = 0;
            animator.CrossFadeInFixedTime(Idle, 0.15f, 0);
        }

        public void ResetRagdoll()
        {
            bool wasGettingUp = getUpClip != 0;
            getUpClip = 0;
            enabled = false;
            foreach (Collider part in ragdollColliders)
                if (part != null)
                    part.enabled = false;
            foreach (Rigidbody body in bodies)
            {
                if (body == null)
                    continue;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.isKinematic = true;
                body.detectCollisions = HasHitZones;
            }

            if (poseTransforms != null)
                for (int i = 0; i < poseTransforms.Length; i++)
                {
                    if (poseTransforms[i] == null)
                        continue;
                    poseTransforms[i].localPosition = localPositions[i];
                    poseTransforms[i].localRotation = localRotations[i];
                    poseTransforms[i].localScale = localScales[i];
                }
            if (animator != null)
            {
                animator.enabled = animatorWasEnabled;
                if (wasGettingUp && animator.isActiveAndEnabled) animator.Play(Idle, 0, 0f);
            }
            foreach (Collider part in liveHitZones) part.enabled = true;
        }
    }
}

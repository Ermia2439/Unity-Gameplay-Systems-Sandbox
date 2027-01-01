using Sandbox.Combat;
using Sandbox.Core;
using UnityEngine;

namespace Sandbox.AI
{
    [DisallowMultipleComponent]
    public sealed class EnemyPistol : MonoBehaviour
    {
        [SerializeField] private ProjectilePool projectilePool;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private Transform muzzle;
        [SerializeField] private Transform grip;
        [SerializeField] private Animator animator;
        [SerializeField] private Rigidbody dropBody;
        [SerializeField] private BoxCollider dropCollider;
        [SerializeField] private GameObject muzzleFlash;
        [SerializeField] private LayerMask coverLayers;
        [SerializeField, Range(0f, 10f)] private float spreadDegrees = 2f;

        private float flashUntil;
        private Transform hand;
        private Vector3 heldPosition;
        private Quaternion heldRotation;
        private Vector3 heldScale;
        private bool dropped;
        private float aimWeight;
        private Vector3? aim;

        private void Awake()
        {
            if (grip == null) return;
            hand = grip.parent;
            heldPosition = grip.localPosition;
            heldRotation = grip.localRotation;
            heldScale = grip.localScale;
        }

        public void SetAim(Vector3? target) => aim = target;

        public void Drop(Vector3 velocity)
        {
            if (dropBody == null || dropCollider == null || dropped) return;
            dropped = true;
            grip.SetParent(null, true);
            dropCollider.enabled = true;
            // The prop spawns inside its owner's hand; only the environment should catch this drop.
            foreach (Collider own in GetComponentsInChildren<Collider>(true))
                Physics.IgnoreCollision(dropCollider, own);
            dropBody.isKinematic = false;
            dropBody.linearVelocity = velocity + transform.right * 0.25f;
            dropBody.AddTorque(transform.forward * 0.16f, ForceMode.Impulse);
            if (muzzleFlash != null) muzzleFlash.SetActive(false);
        }

        public void Reattach()
        {
            if (!dropped || grip == null) return;
            dropped = false;
            dropBody.isKinematic = true;
            dropCollider.enabled = false;
            grip.SetParent(hand, false);
            grip.SetLocalPositionAndRotation(heldPosition, heldRotation);
            grip.localScale = heldScale;
        }

        public bool HasClearShot(Vector3 eye, Vector3 target) => muzzle != null &&
            !Physics.Linecast(eye, muzzle.position, coverLayers, QueryTriggerInteraction.Ignore) &&
            !Physics.Linecast(muzzle.position, target, coverLayers, QueryTriggerInteraction.Ignore);

        public bool TryFire(Vector3 target, float damage)
        {
            if (projectilePool == null || muzzle == null || dropped)
                return false;

            Vector3 origin = muzzle.position;
            Vector3 offset = target - origin;
            if (offset.sqrMagnitude < 0.0001f)
                return false;
            Vector2 spread = Random.insideUnitCircle * spreadDegrees;
            Vector3 direction = Quaternion.LookRotation(offset) * Quaternion.Euler(spread.y, spread.x, 0f) * Vector3.forward;
            if (!projectilePool.TrySpawn(origin, direction, transform, damage))
                return false;

            audioManager?.Play(AudioManager.Cue.Shot, origin);
            if (muzzleFlash != null)
            {
                muzzleFlash.SetActive(true);
                flashUntil = Time.time + 0.045f;
            }
            return true;
        }

        private void LateUpdate()
        {
            if (!dropped && hand != null && animator != null && animator.enabled && Time.deltaTime > 0f)
            {
                aimWeight = Mathf.MoveTowards(aimWeight, aim.HasValue ? 1f : 0f, Time.deltaTime * 8f);
                if (aim.HasValue && aimWeight > 0f)
                {
                    Vector3 direction = aim.Value - muzzle.position;
                    if (direction.sqrMagnitude > 0.0001f)
                        hand.rotation = Quaternion.Slerp(Quaternion.identity,
                            Quaternion.FromToRotation(muzzle.forward, direction), aimWeight) * hand.rotation;
                }
            }
            if (muzzleFlash != null && muzzleFlash.activeSelf && Time.time >= flashUntil)
                muzzleFlash.SetActive(false);
        }

        private void OnDisable()
        {
            if (muzzleFlash != null)
                muzzleFlash.SetActive(false);
            aim = null;
            aimWeight = 0f;
        }

        private void OnDestroy()
        {
            if (dropped && grip != null) Destroy(grip.gameObject);
        }
    }
}

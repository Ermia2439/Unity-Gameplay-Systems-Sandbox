using Sandbox.Core;
using UnityEngine;

namespace Sandbox.AI
{
    [DisallowMultipleComponent]
    public sealed class AIPerception : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float visionRadius = 8f;
        [SerializeField, Range(1f, 360f)] private float fieldOfView = 120f;
        [SerializeField, Min(0.02f)] private float scanInterval = 0.15f;
        [SerializeField] private Vector3 eyeOffset = new Vector3(0f, 0.9f, 0f);
        [SerializeField] private LayerMask targetLayers;
        [SerializeField] private LayerMask obstructionLayers;

        private readonly Collider[] hits = new Collider[32];
        private Collider visibleCollider;
        private IDamageable visibleHealth;
        private float nextScan;

        public Transform VisibleTarget { get; private set; }
        public bool HasTarget => visibleCollider != null && visibleCollider.enabled &&
            VisibleTarget != null && VisibleTarget.gameObject.activeInHierarchy &&
            (visibleHealth == null || visibleHealth.IsAlive);

        internal Vector3 EyePosition => transform.TransformPoint(eyeOffset);

        public void ClearTarget()
        {
            VisibleTarget = null;
            visibleCollider = null;
            visibleHealth = null;
            nextScan = 0f;
        }

        public bool Scan(float now)
        {
            Vector3 origin = EyePosition;
            float closest = visionRadius * visionRadius;
            float minDot = Mathf.Cos(fieldOfView * 0.5f * Mathf.Deg2Rad);
            if (now < nextScan)
            {
                if (HasTarget && !TrySee(visibleCollider.bounds, origin, closest, minDot, out _))
                {
                    // Keep the next scheduled acquisition scan instead of scanning twice this frame.
                    VisibleTarget = null;
                    visibleCollider = null;
                    visibleHealth = null;
                }
                return HasTarget;
            }

            ClearTarget();
            nextScan = now + scanInterval;

            int count = Physics.OverlapSphereNonAlloc(origin, visionRadius, hits, targetLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider candidate = hits[i];
                hits[i] = null;
                if (candidate.transform.IsChildOf(transform))
                    continue;

                if (!TrySee(candidate.bounds, origin, closest, minDot, out Vector3 point))
                    continue;

                IDamageable health = candidate.GetComponentInParent<IDamageable>();
                if (health != null && !health.IsAlive)
                    continue;

                closest = (point - origin).sqrMagnitude;
                visibleCollider = candidate;
                visibleHealth = health;
                VisibleTarget = health is Component owner ? owner.transform : candidate.transform;
            }
            return HasTarget;
        }

        private bool CanSee(Vector3 origin, Vector3 offset, float maxDistanceSquared, float minDot) =>
            offset.sqrMagnitude <= maxDistanceSquared &&
            Vector3.Dot(transform.forward, offset) >= minDot * offset.magnitude && !IsObstructed(origin, offset);

        private bool TrySee(Bounds body, Vector3 origin, float rangeSquared, float minDot, out Vector3 point, EnemyPistol pistol = null)
        {
            point = body.center;
            if (CanSee(origin, point - origin, rangeSquared, minDot) && (pistol == null || pistol.HasClearShot(origin, point)))
                return true;
            // A low barrier may hide the torso but leave the upper body exposed.
            point.y += body.extents.y * 0.55f;
            return CanSee(origin, point - origin, rangeSquared, minDot) && (pistol == null || pistol.HasClearShot(origin, point));
        }

        public bool TryGetAttackTarget(out IDamageable target)
        {
            target = null;
            if (!TryGetAimPoint(out _))
                return false;

            target = visibleHealth;
            return true;
        }

        internal bool TryGetAimPoint(out Vector3 point, EnemyPistol pistol = null)
        {
            point = default;
            if (!HasTarget || visibleHealth == null)
                return false;
            return TrySee(visibleCollider.bounds, EyePosition, visionRadius * visionRadius, -1f, out point, pistol);
        }

        private bool IsObstructed(Vector3 origin, Vector3 offset)
        {
            float distance = offset.magnitude;
            return distance > 0f && Physics.Raycast(origin, offset / distance, distance, obstructionLayers,
                QueryTriggerInteraction.Ignore);
        }

        private void OnDisable() => ClearTarget();

        private void OnDrawGizmos()
        {
            Vector3 origin = EyePosition;
            Gizmos.color = new Color(0.32f, 0.72f, 0.78f, 0.35f);
            Gizmos.DrawWireSphere(origin, visionRadius);

            Gizmos.color = Color.cyan;
            const int segments = 24;
            Vector3 previous = origin + Quaternion.AngleAxis(-fieldOfView * 0.5f, transform.up) *
                transform.forward * visionRadius;
            Gizmos.DrawLine(origin, previous);
            for (int i = 1; i <= segments; i++)
            {
                float angle = Mathf.Lerp(-fieldOfView * 0.5f, fieldOfView * 0.5f, i / (float)segments);
                Vector3 point = origin + Quaternion.AngleAxis(angle, transform.up) * transform.forward * visionRadius;
                Gizmos.DrawLine(previous, point);
                previous = point;
            }
            Gizmos.DrawLine(origin, previous);

            if (HasTarget)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(origin, visibleCollider.bounds.center);
            }
        }
    }
}

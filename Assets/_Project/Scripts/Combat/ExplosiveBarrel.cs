using System;
using System.Collections.Generic;
using Sandbox.Core;
using UnityEngine;

namespace Sandbox.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(HealthComponent))]
    public sealed class ExplosiveBarrel : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float blastRadius = 5f;
        [SerializeField, Min(0f)] private float blastDamage = 120f;
        [SerializeField, Min(0f)] private float blastImpulse = 20f;
        [SerializeField] private LayerMask blastLayers = ~0;
        [SerializeField] private ExplosionVfxPool explosionVfx;
        [SerializeField] private AudioManager audioManager;

        private Collider[] overlaps = new Collider[64];
        private readonly HashSet<IDamageable> damaged = new HashSet<IDamageable>();
        private readonly HashSet<Rigidbody> pushed = new HashSet<Rigidbody>();
        private HealthComponent health;
        private bool exploded;

        private void Awake() => health = GetComponent<HealthComponent>();

        private void OnEnable()
        {
            exploded = false;
            health.OnDied += Explode;
        }

        private void OnDisable() => health.OnDied -= Explode;

        private void Explode()
        {
            if (exploded)
                return;
            exploded = true;

            Vector3 origin = transform.position;
            audioManager?.Play(AudioManager.Cue.BarrelExplosion, origin);
            if (explosionVfx != null)
                explosionVfx.Play(origin);

            float radius = Mathf.Max(0.01f, blastRadius);
            int count;
            while (true)
            {
                count = Physics.OverlapSphereNonAlloc(origin, radius, overlaps, blastLayers,
                    QueryTriggerInteraction.Ignore);
                if (count < overlaps.Length)
                    break;
                Array.Resize(ref overlaps, overlaps.Length * 2);
            }

            damaged.Clear();
            pushed.Clear();
            for (int i = 0; i < count; i++)
            {
                Collider hit = overlaps[i];
                overlaps[i] = null;
                if (hit == null || hit.transform.IsChildOf(transform))
                    continue;

                Vector3 point = hit.ClosestPoint(origin);
                Vector3 offset = point - origin;
                float falloff = 1f - Mathf.Clamp01(offset.magnitude / radius);
                Vector3 direction = offset.sqrMagnitude > 0.0001f ? offset.normalized :
                    (hit.bounds.center - origin).normalized;
                if (direction.sqrMagnitude < 0.0001f)
                    direction = Vector3.up;
                Vector3 impulse = direction * (blastImpulse * falloff);

                Rigidbody body = hit.attachedRigidbody;
                if (body != null && !body.isKinematic && pushed.Add(body))
                    body.AddForceAtPosition(impulse, point, ForceMode.Impulse);

                IDamageable target = hit.GetComponentInParent<IDamageable>();
                if (target == null || !damaged.Add(target))
                    continue;

                float damage = blastDamage * falloff;
                if (target is HealthComponent targetHealth)
                    targetHealth.TakeDamage(damage, point, impulse);
                else
                    target.TakeDamage(damage);
            }

            gameObject.SetActive(false);
        }
    }
}

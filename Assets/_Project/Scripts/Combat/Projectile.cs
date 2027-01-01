using System;
using System.Collections.Generic;
using Sandbox.Core;
using Sandbox.AI;
using UnityEngine;

namespace Sandbox.Combat
{
    [DisallowMultipleComponent]
    public sealed class Projectile : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float speed = 24f;
        [SerializeField, Min(0.05f)] private float lifetime = 1.6f;
        [SerializeField, Min(0.01f)] private float radius = 0.09f;
        [SerializeField] private LayerMask hitLayers = ~0;
        [SerializeField] private TrailRenderer trail;

        private readonly RaycastHit[] hits = new RaycastHit[16];
        private readonly Collider[] overlaps = new Collider[16];
        private readonly HashSet<Transform> heardListeners = new HashSet<Transform>();
        private Action<Projectile> release;
        private Action<Vector3, Vector3> impact;
        private NoiseEvent noise;
        private AudioManager audioManager;
        private float impactNoiseRadius;
        private float nearMissRadius;
        private LayerMask nearMissObstructionLayers;
        private float hitImpulse;
        private Transform owner;
        private bool ownerIsEnemy;
        private Vector3 direction;
        private float damage;
        private float remaining;
        private bool checkSpawnOverlap;
        private bool leased;

        internal void Bind(Action<Projectile> returnToPool, Action<Vector3, Vector3> onImpact,
            NoiseEvent noiseChannel, float impactRadius, float missRadius, LayerMask obstructionLayers, float impulse,
            AudioManager audio)
        {
            release = returnToPool;
            impact = onImpact;
            noise = noiseChannel;
            audioManager = audio;
            impactNoiseRadius = impactRadius;
            nearMissRadius = missRadius;
            nearMissObstructionLayers = obstructionLayers;
            hitImpulse = impulse;
        }

        internal void Launch(Vector3 position, Vector3 heading, Transform source, float amount)
        {
            direction = heading.normalized;
            heardListeners.Clear();
            owner = source;
            ownerIsEnemy = source != null && source.TryGetComponent<EnemyAIController>(out _);
            damage = amount;
            remaining = lifetime;
            leased = true;
            checkSpawnOverlap = true;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            gameObject.SetActive(true);
            if (trail != null)
            {
                trail.Clear();
                trail.emitting = true;
            }
        }

        private void Update()
        {
            if (!leased || Time.deltaTime <= 0f)
                return;

            Vector3 origin = transform.position;
            if (checkSpawnOverlap)
            {
                checkSpawnOverlap = false;
                int count = Physics.OverlapSphereNonAlloc(origin, radius, overlaps, hitLayers,
                    QueryTriggerInteraction.Collide);
                Collider contact = null;
                float closest = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    Collider candidate = overlaps[i];
                    overlaps[i] = null;
                    if (!CanHit(candidate))
                        continue;

                    float distanceToCenter = (candidate.bounds.center - origin).sqrMagnitude;
                    if (distanceToCenter < closest)
                    {
                        contact = candidate;
                        closest = distanceToCenter;
                    }
                }

                if (contact != null)
                {
                    Hit(contact, origin, -direction);
                    return;
                }
            }

            float step = Mathf.Min(remaining, Time.deltaTime);
            float distance = speed * step;
            int hitCount = Physics.SphereCastNonAlloc(origin, radius, direction, hits, distance, hitLayers,
                QueryTriggerInteraction.Collide);
            RaycastHit[] travelHits = hits;
            if (hitCount == hits.Length)
            {
                travelHits = Physics.SphereCastAll(origin, radius, direction, distance, hitLayers,
                    QueryTriggerInteraction.Collide);
                hitCount = travelHits.Length;
            }
            RaycastHit nearest = default;
            Collider nearestCollider = null;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = travelHits[i];
                Collider candidate = hit.collider;
                if (candidate != null && hit.distance < nearestDistance && CanHit(candidate))
                {
                    nearestCollider = candidate;
                    nearest = hit;
                    nearestDistance = hit.distance;
                }
            }

            float travelDistance = nearestCollider != null ? nearestDistance : distance;
            if (travelDistance > 0f && noise != null && nearMissRadius > 0f)
                noise.PublishNearMiss(origin, origin + direction * travelDistance, nearMissRadius, owner,
                    nearestCollider != null ? nearestCollider.transform : null, nearMissObstructionLayers, heardListeners);

            if (nearestCollider != null)
            {
                Hit(nearestCollider, nearest.point, nearest.normal);
                return;
            }

            transform.position = origin + direction * distance;
            remaining -= step;
            if (remaining <= 0f)
                ReturnToPool();
        }

        private bool CanHit(Collider candidate) => IsImpactCollider(candidate, owner);

        internal static bool IsImpactCollider(Collider candidate, Transform source) =>
            (source == null || !candidate.transform.IsChildOf(source)) &&
            (!candidate.isTrigger || candidate.TryGetComponent<EnemyHitZone>(out _)) &&
            !(candidate is CharacterController && candidate.TryGetComponent<EnemyAIController>(out var enemy) && enemy.HasHitZones);

        private void Hit(Collider collider, Vector3 point, Vector3 normal)
        {
            try
            {
                IDamageable target = collider.GetComponentInParent<IDamageable>();
                if (target is HealthComponent health)
                {
                    var enemy = health.GetComponent<EnemyAIController>();
                    if (enemy == null || !ownerIsEnemy)
                    {
                        HitRegion region = collider.TryGetComponent<EnemyHitZone>(out var zone) ? zone.Region : HitRegion.Torso;
                        float before = health.CurrentHealth;
                        Vector3 impulse = direction * hitImpulse;
                        health.TakeDamage(region == HitRegion.Head ? before : region == HitRegion.Legs ? damage * 0.65f : damage, point, impulse);
                        if (enemy != null && health.CurrentHealth < before)
                        {
                            if (region == HitRegion.Legs && health.IsAlive) enemy.Trip(point, impulse);
                            enemy.ReactToProjectileHit(owner);
                            if (owner != null && owner.TryGetComponent<PlayerWeapon>(out var weapon))
                                weapon.ReportHit(region);
                        }
                    }
                }
                else
                    target?.TakeDamage(damage);
                if (target == null)
                    audioManager?.Play(AudioManager.Cue.SurfaceImpact, point);
                impact?.Invoke(point, normal);
                if (noise != null && impactNoiseRadius > 0f)
                    noise.PublishImpact(point, impactNoiseRadius, owner, heardListeners);
            }
            finally
            {
                ReturnToPool();
            }
        }

        internal void ReturnToPool()
        {
            leased = false;
            owner = null;
            if (trail != null)
            {
                trail.emitting = false;
                trail.Clear();
            }
            release(this);
        }
    }
}

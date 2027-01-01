using System;
using Sandbox.Core;
using UnityEngine;
using UnityEngine.Pool;

namespace Sandbox.Combat
{
    [DisallowMultipleComponent]
    public sealed class ProjectilePool : MonoBehaviour, IProjectileEmitter
    {
        [SerializeField] private Projectile prefab;
        [SerializeField] private HitSparkPool hitSparks;
        [SerializeField] private NoiseEvent noise;
        [SerializeField] private AudioManager audioManager;
        [SerializeField, Min(0f)] private float impactNoiseRadius = 8f;
        [SerializeField, Min(0f)] private float nearMissRadius = 3.5f;
        [SerializeField] private LayerMask nearMissObstructionLayers = ~0;
        [SerializeField, Min(0f)] private float hitImpulse = 8f;
        [SerializeField, Min(0)] private int prewarmCount = 32;
        [SerializeField, Min(1)] private int capacity = 64;

        private ObjectPool<Projectile> pool;
        private Action<Projectile> returnProjectile;
        private Action<Vector3, Vector3> showImpact;

        public int ActiveCount => pool?.CountActive ?? 0;
        public int InactiveCount => pool?.CountInactive ?? 0;

        private void Awake()
        {
            if (prefab == null)
                return;

            capacity = Mathf.Max(1, capacity);
            int size = Mathf.Clamp(prewarmCount, 0, capacity);
            returnProjectile = Release;
            if (hitSparks != null)
                showImpact = hitSparks.Play;
            pool = new ObjectPool<Projectile>(Create, actionOnRelease: Deactivate,
                actionOnDestroy: DestroyProjectile, collectionCheck: false, defaultCapacity: size, maxSize: capacity);

            // Hold all leases at once so prewarming actually creates distinct instances.
            var warm = new Projectile[size];
            for (int i = 0; i < warm.Length; i++)
                warm[i] = pool.Get();
            for (int i = 0; i < warm.Length; i++)
                pool.Release(warm[i]);
        }

        public bool TrySpawn(Vector3 position, Vector3 direction, Transform owner, float damage)
        {
            if (!isActiveAndEnabled || pool == null || ActiveCount >= capacity || direction.sqrMagnitude < 0.0001f)
                return false;

            pool.Get().Launch(position, direction, owner, damage);
            return true;
        }

        public void ClearActive()
        {
            foreach (Projectile projectile in GetComponentsInChildren<Projectile>())
                projectile.ReturnToPool();
        }

        private Projectile Create()
        {
            Projectile instance = Instantiate(prefab, transform);
            instance.Bind(returnProjectile, showImpact, noise, impactNoiseRadius, nearMissRadius,
                nearMissObstructionLayers, hitImpulse, audioManager);
            instance.gameObject.SetActive(false);
            return instance;
        }

        private void Release(Projectile projectile)
        {
            if (pool == null)
                DestroyProjectile(projectile);
            else
                pool.Release(projectile);
        }

        private static void Deactivate(Projectile projectile) => projectile.gameObject.SetActive(false);

        private static void DestroyProjectile(Projectile projectile)
        {
            if (projectile != null)
                Destroy(projectile.gameObject);
        }

        private void OnDestroy()
        {
            pool?.Dispose();
            pool = null;
        }
    }
}

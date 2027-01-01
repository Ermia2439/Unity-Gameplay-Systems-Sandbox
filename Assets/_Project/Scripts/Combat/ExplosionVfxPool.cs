using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace Sandbox.Combat
{
    [DisallowMultipleComponent]
    public sealed class ExplosionVfxPool : MonoBehaviour
    {
        [SerializeField] private ParticleSystem template;
        [SerializeField, Min(1)] private int capacity = 8;

        private readonly List<ParticleSystem> active = new List<ParticleSystem>();
        private ObjectPool<ParticleSystem> pool;

        private void Awake()
        {
            if (template == null)
                return;

            capacity = Mathf.Max(1, capacity);
            pool = new ObjectPool<ParticleSystem>(Create, actionOnRelease: Deactivate,
                actionOnDestroy: DestroyEffect, collectionCheck: false, defaultCapacity: capacity, maxSize: capacity);
            for (int i = 0; i < capacity; i++)
                active.Add(pool.Get());
            for (int i = 0; i < active.Count; i++)
                pool.Release(active[i]);
            active.Clear();
        }

        public void Play(Vector3 position)
        {
            if (!isActiveAndEnabled || pool == null || active.Count >= capacity)
                return;

            ParticleSystem effect = pool.Get();
            effect.transform.position = position;
            effect.gameObject.SetActive(true);
            effect.Play(true);
            active.Add(effect);
        }

        private void Update()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (active[i].IsAlive(true))
                    continue;
                pool.Release(active[i]);
                active.RemoveAt(i);
            }
        }

        private ParticleSystem Create()
        {
            ParticleSystem effect = Instantiate(template, transform);
            effect.gameObject.SetActive(false);
            return effect;
        }

        private static void Deactivate(ParticleSystem effect)
        {
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.gameObject.SetActive(false);
        }

        private static void DestroyEffect(ParticleSystem effect)
        {
            if (effect != null)
                Destroy(effect.gameObject);
        }

        private void OnDisable()
        {
            if (pool == null)
                return;
            for (int i = 0; i < active.Count; i++)
                pool.Release(active[i]);
            active.Clear();
        }

        private void OnDestroy()
        {
            pool?.Dispose();
            pool = null;
        }
    }
}

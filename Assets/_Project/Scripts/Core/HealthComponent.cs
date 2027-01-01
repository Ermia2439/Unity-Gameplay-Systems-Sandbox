using System;
using UnityEngine;

namespace Sandbox.Core
{
    public class HealthComponent : MonoBehaviour, IDamageable
    {
        [Header("Health Settings")]
        [SerializeField, Min(1f)] private float maxHealth = 100f;

        public float CurrentHealth { get; private set; }
        public float MaxHealth => maxHealth;
        public bool IsAlive => CurrentHealth > 0f;
        public Vector3 LastHitPoint { get; private set; }
        public Vector3 LastHitImpulse { get; private set; }

        public event Action<float, float> OnHealthChanged; // (current, max)
        public event Action OnDied;

        private void Awake()
        {
            ResetHealth();
        }

        private void OnEnable()
        {
            // وقتی آبجکت از ObjectPool دوباره روشن می‌شه، جونش خودکار ریست می‌شه
            ResetHealth();
        }

        public void ResetHealth()
        {
            CurrentHealth = maxHealth;
            LastHitPoint = Vector3.zero;
            LastHitImpulse = Vector3.zero;
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        public void TakeDamage(float amount) => TakeDamage(amount, transform.position, Vector3.zero);

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitImpulse)
        {
            if (!IsAlive || amount <= 0f) return;

            LastHitPoint = hitPoint;
            LastHitImpulse = hitImpulse;
            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);

            if (CurrentHealth <= 0f)
                OnDied?.Invoke();
        }

        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f) return;

            CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        public void SetHealthDirect(float value)
        {
            CurrentHealth = Mathf.Clamp(value, 0f, maxHealth);
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }
    }
}

using System.Collections.Generic;
using Sandbox.Core;
using UnityEngine;

namespace Sandbox.AI
{
    [RequireComponent(typeof(HealthComponent))]
    public sealed class EnemyVisualFeedback : MonoBehaviour
    {
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform healthBar;
        [SerializeField] private Transform healthFill;
        [SerializeField] private Camera view;
        [SerializeField, Min(0.02f)] private float flashDuration = 0.11f;
        [SerializeField, Min(1f)] private float barRange = 21f;

        private readonly List<FlashTarget> targets = new List<FlashTarget>();
        private readonly int colorProperty = Shader.PropertyToID("_BaseColor");
        private readonly int legacyColorProperty = Shader.PropertyToID("_Color");
        private HealthComponent health;
        private MaterialPropertyBlock flashBlock;
        private float previousHealth;
        private float flashUntil;
        private float fullWidth;
        private float fullCenter;

        private struct FlashTarget
        {
            public Renderer renderer;
            public int index;
            public int property;
            public MaterialPropertyBlock original;
        }

        private void Awake()
        {
            health = GetComponent<HealthComponent>();
            if (healthFill != null)
            {
                fullWidth = healthFill.localScale.x;
                fullCenter = healthFill.localPosition.x;
            }
            flashBlock = new MaterialPropertyBlock();
            if (visualRoot != null)
                foreach (Renderer renderer in visualRoot.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        Material material = materials[i];
                        if (material == null)
                            continue;

                        int property = material.HasProperty(colorProperty) ? colorProperty : legacyColorProperty;
                        if (material.HasProperty(property))
                            targets.Add(new FlashTarget
                            {
                                renderer = renderer, index = i, property = property, original = new MaterialPropertyBlock()
                            });
                    }
                }
        }

        private void OnEnable()
        {
            previousHealth = health.CurrentHealth;
            UpdateHealth(previousHealth, health.MaxHealth);
            health.OnHealthChanged += UpdateHealth;
        }

        private void OnDisable()
        {
            health.OnHealthChanged -= UpdateHealth;
            RestoreColors();
        }

        private void UpdateHealth(float value, float max)
        {
            if (healthFill != null)
            {
                float width = fullWidth * Mathf.Clamp01(value / max);
                Vector3 scale = healthFill.localScale;
                scale.x = width;
                healthFill.localScale = scale;
                Vector3 position = healthFill.localPosition;
                position.x = fullCenter - (fullWidth - width) * 0.5f;
                healthFill.localPosition = position;
            }

            if (value < previousHealth && value > 0f)
            {
                foreach (FlashTarget target in targets)
                {
                    if (target.renderer == null)
                        continue;
                    if (flashUntil <= 0f)
                        target.renderer.GetPropertyBlock(target.original, target.index);
                    target.renderer.GetPropertyBlock(flashBlock, target.index);
                    flashBlock.SetColor(target.property, new Color(1f, 0.37f, 0.15f));
                    target.renderer.SetPropertyBlock(flashBlock, target.index);
                }
                flashUntil = Time.time + flashDuration;
            }

            previousHealth = value;
        }

        private void LateUpdate()
        {
            if (flashUntil > 0f && Time.time >= flashUntil)
                RestoreColors();

            if (healthBar == null)
                return;
            bool show = health.IsAlive && view != null &&
                (view.transform.position - healthBar.position).sqrMagnitude <= barRange * barRange;
            if (healthBar.gameObject.activeSelf != show)
                healthBar.gameObject.SetActive(show);
            if (show)
                healthBar.rotation = view.transform.rotation;
        }

        private void RestoreColors()
        {
            if (flashUntil <= 0f)
                return;
            foreach (FlashTarget target in targets)
                if (target.renderer != null)
                    target.renderer.SetPropertyBlock(target.original.isEmpty ? null : target.original, target.index);
            flashUntil = 0f;
        }
    }
}

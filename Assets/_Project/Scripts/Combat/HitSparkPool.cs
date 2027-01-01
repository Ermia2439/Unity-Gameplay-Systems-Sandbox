using UnityEngine;

namespace Sandbox.Combat
{
    [DisallowMultipleComponent]
    public sealed class HitSparkPool : MonoBehaviour
    {
        [SerializeField] private ParticleSystem template;
        [SerializeField, Min(1)] private int capacity = 12;

        private ParticleSystem[] sparks;
        private int next;

        private void Awake()
        {
            if (template == null)
                return;

            sparks = new ParticleSystem[Mathf.Max(1, capacity)];
            for (int i = 0; i < sparks.Length; i++)
            {
                sparks[i] = Instantiate(template, transform);
                sparks[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        public void Play(Vector3 position, Vector3 normal)
        {
            if (sparks == null || !isActiveAndEnabled)
                return;

            ParticleSystem spark = sparks[next];
            next = (next + 1) % sparks.Length;
            spark.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            spark.transform.SetPositionAndRotation(position + normal * 0.015f, Quaternion.LookRotation(normal));
            spark.Play();
        }
    }
}

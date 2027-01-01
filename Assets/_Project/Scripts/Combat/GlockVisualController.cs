using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace Sandbox.Combat
{
    [DisallowMultipleComponent]
    public sealed class GlockVisualController : MonoBehaviour
    {
        [SerializeField] private PlayerWeapon weapon;
        [SerializeField] private Transform slide;
        [SerializeField] private Transform magazine;
        [SerializeField] private Transform ejectionPort;
        [SerializeField] private GameObject muzzleFlash;
        [SerializeField] private Rigidbody casingTemplate;
        [SerializeField] private Transform casingContainer;

        private const float CycleTime = 0.09f;
        private const float FlashTime = 0.045f;
        private const int CasingCapacity = 16;
        private readonly List<(Rigidbody body, float expires)> casings = new List<(Rigidbody, float)>(CasingCapacity);
        private ObjectPool<Rigidbody> casingPool;
        private Vector3 slideRest;
        private Vector3 slideTravel;
        private Vector3 magazineRest;
        private Vector3 magazineTravel;
        private float lastShot = float.NegativeInfinity;

        private void Awake()
        {
            slideRest = slide.localPosition;
            slideTravel = slide.parent.InverseTransformVector(-transform.forward * 0.033f);
            magazineRest = magazine.localPosition;
            magazineTravel = magazine.parent.InverseTransformVector((-transform.up - transform.forward * 0.27f) * 0.15f);
            if (casingTemplate != null)
                casingPool = new ObjectPool<Rigidbody>(() => Instantiate(casingTemplate, casingContainer),
                    actionOnRelease: body => body.gameObject.SetActive(false),
                    actionOnDestroy: body => Destroy(body.gameObject), defaultCapacity: CasingCapacity, maxSize: CasingCapacity);
        }

        private void OnEnable() => weapon.ShotFired += OnShot;

        private void OnDisable()
        {
            if (weapon != null)
                weapon.ShotFired -= OnShot;
            muzzleFlash.SetActive(false);
            foreach (var casing in casings)
                casingPool.Release(casing.body);
            casings.Clear();
        }

        private void OnDestroy() => casingPool?.Dispose();

        private void OnShot()
        {
            lastShot = Time.time;
            slide.localPosition = slideRest + slideTravel;
            muzzleFlash.SetActive(true);
            if (casingPool == null)
                return;

            if (casings.Count == CasingCapacity)
            {
                casingPool.Release(casings[0].body);
                casings.RemoveAt(0);
            }

            Rigidbody body = casingPool.Get();
            body.transform.SetPositionAndRotation(ejectionPort.position, ejectionPort.rotation);
            body.gameObject.SetActive(true);
            body.position = ejectionPort.position;
            body.rotation = ejectionPort.rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.AddForce(ejectionPort.right * 2f + ejectionPort.up * 1.4f - ejectionPort.forward * 0.3f,
                ForceMode.VelocityChange);
            body.AddTorque(ejectionPort.forward * 15f + ejectionPort.up * 10f, ForceMode.VelocityChange);
            casings.Add((body, Time.time + 4f));
        }

        private void LateUpdate()
        {
            float time = Time.time - lastShot;
            float blowback = 1f - Mathf.SmoothStep(0f, 1f, time / CycleTime);
            float reload = weapon.ReloadProgress;
            if (weapon.Ammo == 0)
                blowback = weapon.IsReloading ? 1f - Mathf.SmoothStep(0f, 1f, (reload - 0.85f) / 0.15f) : 1f;
            slide.localPosition = slideRest + slideTravel * blowback;

            float drop = weapon.IsReloading
                ? Mathf.SmoothStep(0f, 1f, reload / 0.26f) * (1f - Mathf.SmoothStep(0f, 1f, (reload - 0.43f) / 0.39f))
                : 0f;
            magazine.localPosition = magazineRest + magazineTravel * drop;
            if (muzzleFlash.activeSelf && time >= FlashTime)
                muzzleFlash.SetActive(false);

            for (int i = casings.Count - 1; i >= 0; i--)
            {
                if (Time.time < casings[i].expires)
                    continue;
                casingPool.Release(casings[i].body);
                casings.RemoveAt(i);
            }
        }
    }
}

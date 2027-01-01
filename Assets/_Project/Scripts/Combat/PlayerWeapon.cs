using System;
using Sandbox.Core;
using Sandbox.AI;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sandbox.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(HealthComponent))]
    public sealed class PlayerWeapon : MonoBehaviour
    {
        [SerializeField] private ProjectilePool pool;
        [SerializeField] private Transform muzzle;
        [SerializeField] private FPSPlayerController player;
        [SerializeField] private NoiseEvent noise;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private LayerMask aimLayers = ~0;
        [SerializeField, Min(1f)] private float aimRange = 80f;
        [SerializeField, Min(0f)] private float noiseRadius = 35f;
        [SerializeField, Min(1)] private int magazineSize = 12;
        [SerializeField, Min(0)] private int startingReserveAmmo = 36;
        [SerializeField, Min(0)] private int maxReserveAmmo = 96;
        [SerializeField, Min(0.1f)] private float reloadTime = 1.15f;
        [SerializeField, Min(0f)] private float damage = 25f;
        [SerializeField, Min(0f)] private float fireInterval = 0.18f;
        [SerializeReference] private IFireStrategy[] strategies = { new SingleShotStrategy(), new BurstFireStrategy() };

        private HealthComponent health;
        private int strategyIndex = -1;
        private int roundsRemaining;
        private float nextShot;
        private float reloadEnds;
        private readonly RaycastHit[] aimHits = new RaycastHit[16];

        public string ActiveStrategyName => CurrentStrategy?.DisplayName ?? "None";
        public bool BlockPointerFire { get; set; }
        public int Ammo { get; private set; }
        public int ReserveAmmo { get; private set; }
        public int MagazineSize => magazineSize;
        public int MaxReserveAmmo => maxReserveAmmo;
        public bool CanAddReserveAmmo => ReserveAmmo < maxReserveAmmo;
        public bool IsReloading { get; private set; }
        public int StrategyIndex => strategyIndex;
        public float ReloadProgress => IsReloading ? Mathf.Clamp01(1f - (reloadEnds - Time.time) / reloadTime) : 1f;
        public event Action ShotFired;
        public event Action<HitRegion> EnemyHit;

        internal void ReportHit(HitRegion region) => EnemyHit?.Invoke(region);

        public bool AddReserveAmmo(int amount)
        {
            if (amount <= 0 || ReserveAmmo >= maxReserveAmmo)
                return false;
            ReserveAmmo = Mathf.Min(maxReserveAmmo, ReserveAmmo + amount);
            return true;
        }

        public void RestoreLoadout(int ammo, int mode, int reserve = -1)
        {
            roundsRemaining = 0;
            Ammo = Mathf.Clamp(ammo, 0, magazineSize);
            ReserveAmmo = reserve >= 0 ? Mathf.Clamp(reserve, 0, maxReserveAmmo) : startingReserveAmmo;
            if (strategies != null && mode >= 0 && mode < strategies.Length && strategies[mode] != null)
                strategyIndex = mode;
            IsReloading = false;
            nextShot = 0f;
        }

        private IFireStrategy CurrentStrategy => strategyIndex >= 0 ? strategies[strategyIndex] : null;

        private void Awake()
        {
            health = GetComponent<HealthComponent>();
            Ammo = magazineSize;
            ReserveAmmo = startingReserveAmmo;
            CycleStrategy();
        }

        private void OnEnable() => health.OnDied += CancelBurst;

        private void OnDisable()
        {
            health.OnDied -= CancelBurst;
            CancelBurst();
        }

        private void CancelBurst()
        {
            if (roundsRemaining == 0) return;
            roundsRemaining = 0;
            nextShot = Time.time + Mathf.Max(fireInterval, CurrentStrategy.TriggerCooldown);
        }

        private void Update()
        {
            if (IsReloading && Time.time >= reloadEnds)
            {
                int needed = magazineSize - Ammo;
                int taken = Mathf.Min(needed, ReserveAmmo);
                Ammo += taken;
                ReserveAmmo -= taken;
                IsReloading = false;
            }
            if (!health.IsAlive)
            {
                CancelBurst();
                return;
            }
            if (player != null && !player.HasGameplayInput)
                return;

#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            bool cycle = keyboard != null && keyboard.qKey.wasPressedThisFrame;
            bool keyFire = player == null && keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
            bool reload = keyboard != null && keyboard.rKey.wasPressedThisFrame;
            bool pointerFire = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            bool cycle = Input.GetKeyDown(KeyCode.Q);
            bool keyFire = player == null && Input.GetKeyDown(KeyCode.Space);
            bool reload = Input.GetKeyDown(KeyCode.R);
            bool pointerFire = Input.GetMouseButtonDown(0);
#endif
            if (cycle)
                CycleStrategy();
            if (reload)
                TryReload();
            if (roundsRemaining > 0 && Time.time >= nextShot)
                FireNextRound(CurrentStrategy);
            if (keyFire || pointerFire && (player != null || !BlockPointerFire))
                TryFire();
        }

        public void TryReload()
        {
            if (IsReloading || Ammo >= magazineSize || !health.IsAlive)
                return;
            if (ReserveAmmo <= 0)
            {
                audioManager?.Play(AudioManager.Cue.DryFire, muzzle != null ? muzzle.position : transform.position);
                return;
            }

            CancelBurst();
            IsReloading = true;
            reloadEnds = Time.time + reloadTime;
            audioManager?.Play(AudioManager.Cue.Reload, muzzle != null ? muzzle.position : transform.position);
        }

        public void CycleStrategy()
        {
            if (strategies == null || strategies.Length == 0)
                return;

            for (int i = 1; i <= strategies.Length; i++)
            {
                int next = (strategyIndex + i) % strategies.Length;
                if (strategies[next] == null)
                    continue;

                if (next != strategyIndex)
                {
                    CancelBurst();
                    strategyIndex = next;
                }
                break;
            }
        }

        public void TryFire()
        {
            if (!health.IsAlive || IsReloading || roundsRemaining > 0 || Time.time < nextShot)
                return;
            if (Ammo <= 0)
            {
                nextShot = Time.time + fireInterval;
                audioManager?.Play(AudioManager.Cue.DryFire, muzzle != null ? muzzle.position : transform.position);
                return;
            }

            IFireStrategy strategy = CurrentStrategy;
            if (pool == null || muzzle == null || strategy == null)
                return;

            roundsRemaining = Mathf.Min(strategy.ShotsPerTrigger, Ammo);
            if (roundsRemaining > 0)
                FireNextRound(strategy);
        }

        private void FireNextRound(IFireStrategy strategy)
        {
            if (pool == null || muzzle == null)
            {
                CancelBurst();
                return;
            }

            Vector3 origin = muzzle.position;
            Vector3 direction = muzzle.forward;
            if (player != null && player.ViewCamera != null)
            {
                Ray aim = player.ViewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                var candidates = aimHits;
                int count = Physics.RaycastNonAlloc(aim, candidates, aimRange, aimLayers, QueryTriggerInteraction.Collide);
                if (count == candidates.Length)
                {
                    candidates = Physics.RaycastAll(aim, aimRange, aimLayers, QueryTriggerInteraction.Collide);
                    count = candidates.Length;
                }
                float nearest = aimRange;
                for (int i = 0; i < count; i++)
                    if (candidates[i].distance < nearest && Projectile.IsImpactCollider(candidates[i].collider, transform))
                        nearest = candidates[i].distance;
                Vector3 target = aim.GetPoint(nearest);
                if (Physics.Linecast(aim.origin, origin, out RaycastHit muzzleBlock, aimLayers, QueryTriggerInteraction.Ignore))
                    origin = muzzleBlock.point + muzzleBlock.normal * 0.04f;

                Vector3 offset = target - origin;
                direction = Vector3.Dot(offset, aim.direction) > 0.03f ? offset.normalized : aim.direction;
            }

            if (strategy.SpreadDegrees > 0f)
            {
                float spreadDegrees = strategy.SpreadDegrees * (player != null ? player.StanceSpreadMultiplier : 1f);
                Vector2 spread = UnityEngine.Random.insideUnitCircle * spreadDegrees;
                direction = Quaternion.LookRotation(direction) * Quaternion.Euler(spread.y, spread.x, 0f) * Vector3.forward;
            }

            var shot = new FireContext(pool, origin, direction, transform, damage);
            if (!strategy.Fire(in shot))
            {
                CancelBurst();
                return;
            }

            Ammo--;
            roundsRemaining--;
            nextShot = Time.time + (roundsRemaining > 0 ? strategy.BurstInterval : Mathf.Max(fireInterval, strategy.TriggerCooldown));
            noise?.PublishGunshot(transform.position, noiseRadius, transform);
            audioManager?.Play(AudioManager.Cue.Shot, origin);
            player?.KickWeapon();
            ShotFired?.Invoke();
        }
    }
}

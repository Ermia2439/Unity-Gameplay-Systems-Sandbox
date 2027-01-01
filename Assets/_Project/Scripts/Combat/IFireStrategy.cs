using UnityEngine;

namespace Sandbox.Combat
{
    public interface IFireStrategy
    {
        string DisplayName { get; }
        int ShotsPerTrigger { get; }
        float BurstInterval { get; }
        float TriggerCooldown { get; }
        float SpreadDegrees { get; }
        bool Fire(in FireContext shot);
    }

    public interface IProjectileEmitter
    {
        bool TrySpawn(Vector3 position, Vector3 direction, Transform owner, float damage);
    }

    public readonly struct FireContext
    {
        private readonly IProjectileEmitter emitter;
        private readonly Vector3 position;
        private readonly Transform owner;
        private readonly float damage;

        public Vector3 Direction { get; }

        public FireContext(IProjectileEmitter emitter, Vector3 position, Vector3 direction, Transform owner, float damage)
        {
            this.emitter = emitter;
            this.position = position;
            Direction = direction;
            this.owner = owner;
            this.damage = damage;
        }

        public bool Emit(Vector3 direction) => emitter.TrySpawn(position, direction, owner, damage);
    }
}

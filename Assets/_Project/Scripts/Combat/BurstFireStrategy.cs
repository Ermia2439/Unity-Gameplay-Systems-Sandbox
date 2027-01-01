using System;

namespace Sandbox.Combat
{
    [Serializable]
    public sealed class BurstFireStrategy : IFireStrategy
    {
        public string DisplayName => "Burst";
        public int ShotsPerTrigger => 3;
        public float BurstInterval => 0.065f;
        public float TriggerCooldown => 0.42f;
        public float SpreadDegrees => 1.8f;

        public bool Fire(in FireContext shot) => shot.Emit(shot.Direction);
    }
}

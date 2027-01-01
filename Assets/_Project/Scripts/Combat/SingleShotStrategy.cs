using System;

namespace Sandbox.Combat
{
    [Serializable]
    public sealed class SingleShotStrategy : IFireStrategy
    {
        public string DisplayName => "Single Shot";
        public int ShotsPerTrigger => 1;
        public float BurstInterval => 0f;
        public float TriggerCooldown => 0f;
        public float SpreadDegrees => 0f;

        public bool Fire(in FireContext shot) => shot.Emit(shot.Direction);
    }
}

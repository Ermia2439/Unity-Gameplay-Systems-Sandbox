using UnityEngine;

namespace Sandbox.AI
{
    public enum HitRegion { Torso, Head, Legs }

    public sealed class EnemyHitZone : MonoBehaviour
    {
        [SerializeField] private HitRegion region;
        public HitRegion Region => region;
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sandbox.Core
{
    [DisallowMultipleComponent]
    public sealed class NoiseEvent : MonoBehaviour
    {
        public event Action<Vector3, float> Raised;
        internal event Action<Vector3, float, Transform> GunshotRaised;
        internal event Action<Vector3, float, Transform, HashSet<Transform>> ImpactRaised;
        internal event Action<Vector3, Vector3, float, Transform, Transform, LayerMask, HashSet<Transform>> NearMissRaised;

        public void Publish(Vector3 position, float radius) => Raised?.Invoke(position, radius);

        internal void PublishGunshot(Vector3 origin, float radius, Transform owner) => GunshotRaised?.Invoke(origin, radius, owner);

        internal void PublishImpact(Vector3 position, float radius, Transform owner, HashSet<Transform> heard) =>
            ImpactRaised?.Invoke(position, radius, owner, heard);

        internal void PublishNearMiss(Vector3 start, Vector3 end, float radius, Transform owner,
            Transform hit, LayerMask obstructionLayers, HashSet<Transform> heard) =>
            NearMissRaised?.Invoke(start, end, radius, owner, hit, obstructionLayers, heard);
    }
}

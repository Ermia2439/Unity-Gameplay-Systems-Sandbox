using UnityEngine;

namespace Sandbox.Core
{
    [RequireComponent(typeof(BoxCollider), typeof(Rigidbody))]
    public sealed class ExtractionZone : MonoBehaviour
    {
        [SerializeField] private GameFlowManager flow;

        private void OnTriggerStay(Collider other)
        {
            if (other.gameObject == flow.Player.gameObject)
                flow.TryExtract();
        }
    }
}

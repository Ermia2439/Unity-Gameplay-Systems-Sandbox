using UnityEngine;
using UnityEngine.AI;

namespace Sandbox.AI
{
    [DefaultExecutionOrder(-100)]
    public sealed class ArenaNavigation : MonoBehaviour
    {
        [SerializeField] private NavMeshData data;
        private NavMeshDataInstance instance;

        private void OnEnable()
        {
            if (data != null)
                instance = NavMesh.AddNavMeshData(data);
        }

        private void OnDisable()
        {
            if (instance.valid)
                instance.Remove();
        }
    }
}

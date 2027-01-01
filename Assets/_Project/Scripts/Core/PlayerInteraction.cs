using UnityEngine;

namespace Sandbox.Core
{
    internal static class PlayerInteraction
    {
        internal static void InteractWithNearest(GameObject player, Vector3 origin, float radius,
            LayerMask layers, Collider[] hits) => FindNearest(player, origin, radius, layers, hits)?.Interact(player);

        internal static IInteractable FindNearest(GameObject player, Vector3 origin, float radius,
            LayerMask layers, Collider[] hits)
        {
            int count = Physics.OverlapSphereNonAlloc(origin, radius, hits, layers, QueryTriggerInteraction.Collide);
            float closest = float.PositiveInfinity;
            IInteractable nearest = null;
            for (int i = 0; i < count; i++)
            {
                Collider hit = hits[i];
                hits[i] = null;
                if (hit.transform.IsChildOf(player.transform))
                    continue;

                float distance = (hit.bounds.ClosestPoint(origin) - origin).sqrMagnitude;
                if (distance >= closest)
                    continue;

                IInteractable item = hit.GetComponentInParent<IInteractable>();
                if (item == null || item is Behaviour behaviour && !behaviour.isActiveAndEnabled)
                    continue;

                nearest = item;
                closest = distance;
            }

            return nearest;
        }
    }
}

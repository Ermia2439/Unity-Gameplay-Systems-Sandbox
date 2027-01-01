using Sandbox.Core;
using UnityEngine;

namespace Sandbox.Inventory
{
    [DisallowMultipleComponent]
    public sealed class WorldItemPickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private ItemData item;
        [SerializeField, Min(1)] private int quantity = 1;
        private InventorySystem dropOwner;

        internal ItemData Item => item;
        internal bool IsDropped { get; private set; }

        internal void InitializeDrop(InventorySystem owner)
        {
            IsDropped = true;
            dropOwner = owner;
            quantity = 1;
        }

        public string InteractionPrompt => item != null ? $"Pick up {item.DisplayName}" : "Pick up";

        public void Interact(GameObject interactor)
        {
            if (isActiveAndEnabled && interactor != null &&
                interactor.TryGetComponent(out InventorySystem inventory) && inventory.AddItem(item, quantity))
            {
                gameObject.SetActive(false);
                if (!IsDropped) return;
                dropOwner?.RemoveDrop(this);
                Destroy(gameObject);
            }
        }
    }
}

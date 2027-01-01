using UnityEngine;

namespace Sandbox.Inventory
{
    public enum ItemCategory { Medical, Ammo, Keycard, Equipment }

    [CreateAssetMenu(menuName = "Sandbox/Item", fileName = "NewItem")]
    public sealed class ItemData : ScriptableObject
    {
        [SerializeField] private string itemId;
        [SerializeField] private string displayName;
        [SerializeField] private ItemCategory category = ItemCategory.Medical;
        [SerializeField] private string description;
        [SerializeField, Min(0f)] private float weightKg = 0.4f;
        [SerializeField, Min(0f)] private float healAmount = 25f;
        [SerializeField, Min(0)] private int ammoAmount;
        [SerializeField, Min(1)] private int maxStack = 3;

        public string ItemId => itemId;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public ItemCategory Category => category;
        public string Description => string.IsNullOrWhiteSpace(description) ? DefaultDescription() : description;
        public float WeightKg => weightKg;
        public float HealAmount => healAmount;
        public int AmmoAmount => ammoAmount;
        public int MaxStack => Mathf.Max(1, maxStack);

        private string DefaultDescription() => category switch
        {
            ItemCategory.Medical => $"Restores {healAmount:0} HP on use.",
            ItemCategory.Ammo => $"Adds {ammoAmount} rounds of 9mm reserve ammo.",
            ItemCategory.Keycard => "Encrypted security credential for locked facility doors.",
            _ => "Tactical field equipment."
        };
    }
}

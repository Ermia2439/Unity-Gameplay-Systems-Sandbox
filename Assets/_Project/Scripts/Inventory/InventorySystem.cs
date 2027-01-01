using System;
using System.Collections.Generic;
using Sandbox.Combat;
using Sandbox.Core;
using UnityEngine;

namespace Sandbox.Inventory
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(HealthComponent))]
    public sealed class InventorySystem : MonoBehaviour, ISaveable
    {
        [SerializeField] private string saveKey = "player.inventory";
        [SerializeField, Min(1)] private int capacity = 10;
        [SerializeField, Min(1f)] private float maxWeightKg = 15f;
        [SerializeField] private ItemData[] catalog = Array.Empty<ItemData>();

        private readonly List<Slot> slots = new List<Slot>();
        private readonly List<WorldItemPickup> droppedPickups = new List<WorldItemPickup>();
        private HealthComponent health;
        private PlayerWeapon weapon;

        public string SaveKey => saveKey;
        public int SlotCount => slots.Count;
        public int Capacity => capacity;
        public float MaxWeightKg => maxWeightKg;
        public float CurrentWeightKg
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < slots.Count; i++)
                    if (slots[i].Item != null)
                        total += slots[i].Item.WeightKg * slots[i].Count;
                return total;
            }
        }
        public event Action OnInventoryChanged;

        public readonly struct Slot
        {
            public ItemData Item { get; }
            public int Count { get; }

            internal Slot(ItemData item, int count)
            {
                Item = item;
                Count = count;
            }
        }

        [Serializable]
        private sealed class SavedInventory
        {
            public SavedSlot[] slots;
            public SavedDrop[] drops;
        }

        [Serializable]
        private struct SavedDrop
        {
            public string itemId;
            public Vector3 position;
        }

        [Serializable]
        private struct SavedSlot
        {
            public string itemId;
            public int count;
        }

        private void Awake()
        {
            health = GetComponent<HealthComponent>();
            weapon = GetComponent<PlayerWeapon>();
            slots.Capacity = capacity;
        }

        public Slot GetSlot(int index) => slots[index];

        public bool AddItem(ItemData item, int quantity = 1)
        {
            if (item == null || quantity <= 0 || FindItem(item.ItemId) != item)
                return false;

            int stackSize = item.MaxStack;
            long available = (long)(capacity - slots.Count) * stackSize;
            for (int i = 0; i < slots.Count; i++)
                if (slots[i].Item == item)
                    available += stackSize - slots[i].Count;

            if (available < quantity)
                return false;

            for (int i = 0; i < slots.Count && quantity > 0; i++)
            {
                Slot slot = slots[i];
                if (slot.Item != item || slot.Count >= stackSize)
                    continue;

                int added = Mathf.Min(quantity, stackSize - slot.Count);
                slots[i] = new Slot(item, slot.Count + added);
                quantity -= added;
            }

            while (quantity > 0)
            {
                int added = Mathf.Min(quantity, stackSize);
                slots.Add(new Slot(item, added));
                quantity -= added;
            }

            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool UseItem(int index)
        {
            if ((uint)index >= (uint)slots.Count || !health.IsAlive)
                return false;

            Slot slot = slots[index];
            ItemData item = slot.Item;
            if (item == null) return false;

            if (item.Category == ItemCategory.Medical && item.HealAmount > 0f)
            {
                if (health.CurrentHealth >= health.MaxHealth)
                    return false;
                ConsumeOne(index);
                health.Heal(item.HealAmount);
                return true;
            }

            if (item.Category == ItemCategory.Ammo && item.AmmoAmount > 0)
            {
                if (weapon == null || !weapon.AddReserveAmmo(item.AmmoAmount))
                    return false;
                ConsumeOne(index);
                return true;
            }

            return false;
        }

        public bool UseQuickHeal()
        {
            if (!health.IsAlive || health.CurrentHealth >= health.MaxHealth)
                return false;
            for (int i = 0; i < slots.Count; i++)
                if (slots[i].Item != null && slots[i].Item.Category == ItemCategory.Medical && slots[i].Item.HealAmount > 0f)
                    return UseItem(i);
            return false;
        }

        public bool DropItem(int index)
        {
            if ((uint)index >= (uint)slots.Count || !health.IsAlive)
                return false;
            ItemData item = slots[index].Item;
            if (item == null || item.Category == ItemCategory.Keycard || !TryGetDropPosition(out Vector3 position))
                return false;
            WorldItemPickup template = FindPickupTemplate(item);
            if (template == null) return false;
            SpawnDrop(template, position);
            ConsumeOne(index);
            return true;
        }

        private bool TryGetDropPosition(out Vector3 position)
        {
            int world = LayerMask.GetMask("Default", "Obstacle");
            Vector3 feet = transform.position;
            Vector3 hand = feet + Vector3.up * 0.4f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 direction = i == 0 ? transform.forward : i == 1 ? transform.right : i == 2 ? -transform.right : -transform.forward;
                Vector3 adjacent = hand + direction * 0.85f;
                if (Physics.Linecast(hand, adjacent, world, QueryTriggerInteraction.Ignore) ||
                    !Physics.Raycast(adjacent, Vector3.down, out RaycastHit ground, 0.95f, world, QueryTriggerInteraction.Ignore) ||
                    ground.normal.y < 0.65f)
                    continue;
                position = ground.point + Vector3.up * 0.21f;
                if (!Physics.CheckSphere(position, 0.20f, world, QueryTriggerInteraction.Ignore))
                    return true;
            }
            position = default;
            return false;
        }

        private WorldItemPickup FindPickupTemplate(ItemData item)
        {
            // Authored pickups double as visual templates, even after they have been collected.
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                foreach (WorldItemPickup pickup in root.GetComponentsInChildren<WorldItemPickup>(true))
                    if (pickup.Item == item && !pickup.IsDropped)
                        return pickup;
            return null;
        }

        private void SpawnDrop(WorldItemPickup template, Vector3 position)
        {
            WorldItemPickup pickup = Instantiate(template, position, Quaternion.identity, template.transform.parent);
            pickup.name = $"Dropped {template.Item.DisplayName}";
            pickup.InitializeDrop(this);
            droppedPickups.Add(pickup);
            pickup.gameObject.SetActive(true);
        }

        internal void RemoveDrop(WorldItemPickup pickup) => droppedPickups.Remove(pickup);

        private void ConsumeOne(int index)
        {
            Slot slot = slots[index];
            if (slot.Count <= 1)
                slots.RemoveAt(index);
            else
                slots[index] = new Slot(slot.Item, slot.Count - 1);
            OnInventoryChanged?.Invoke();
        }

        public string CaptureStateJson()
        {
            var data = new SavedInventory { slots = new SavedSlot[slots.Count], drops = new SavedDrop[droppedPickups.Count] };
            for (int i = 0; i < slots.Count; i++)
                data.slots[i] = new SavedSlot { itemId = slots[i].Item.ItemId, count = slots[i].Count };
            for (int i = 0; i < droppedPickups.Count; i++)
                data.drops[i] = new SavedDrop { itemId = droppedPickups[i].Item.ItemId, position = droppedPickups[i].transform.position };

            return JsonUtility.ToJson(data);
        }

        public void RestoreStateJson(string json)
        {
            SavedInventory data = JsonUtility.FromJson<SavedInventory>(json);
            if (data?.slots == null || data.slots.Length > capacity)
                throw new ArgumentException("Invalid inventory data.");

            var restored = new Slot[data.slots.Length];
            for (int i = 0; i < restored.Length; i++)
            {
                SavedSlot saved = data.slots[i];
                ItemData item = FindItem(saved.itemId);
                if (item == null || saved.count < 1 || saved.count > item.MaxStack)
                    throw new ArgumentException($"Invalid saved stack: {saved.itemId}.");
                restored[i] = new Slot(item, saved.count);
            }

            SavedDrop[] drops = data.drops ?? Array.Empty<SavedDrop>();
            var templates = new WorldItemPickup[drops.Length];
            for (int i = 0; i < drops.Length; i++)
            {
                SavedDrop drop = drops[i];
                ItemData item = FindItem(drop.itemId);
                if (item == null || item.Category == ItemCategory.Keycard || !float.IsFinite(drop.position.x) ||
                    !float.IsFinite(drop.position.y) || !float.IsFinite(drop.position.z) ||
                    (templates[i] = FindPickupTemplate(item)) == null)
                    throw new ArgumentException($"Invalid saved drop: {drop.itemId}.");
            }

            foreach (WorldItemPickup pickup in droppedPickups)
            {
                pickup.gameObject.SetActive(false);
                Destroy(pickup.gameObject);
            }
            droppedPickups.Clear();
            for (int i = 0; i < drops.Length; i++) SpawnDrop(templates[i], drops[i].position);
            slots.Clear();
            slots.AddRange(restored);
            OnInventoryChanged?.Invoke();
        }

        private ItemData FindItem(string itemId)
        {
            if (!string.IsNullOrWhiteSpace(itemId))
                foreach (ItemData item in catalog)
                    if (item != null && string.Equals(item.ItemId, itemId, StringComparison.Ordinal))
                        return item;

            return null;
        }
    }
}

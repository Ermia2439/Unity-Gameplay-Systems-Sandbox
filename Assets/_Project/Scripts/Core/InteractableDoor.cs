using System;
using Newtonsoft.Json;
using Sandbox.Inventory;
using UnityEngine;

namespace Sandbox.Core
{
    [DisallowMultipleComponent]
    public sealed class InteractableDoor : MonoBehaviour, IInteractable, ISaveable
    {
        [SerializeField] private string saveKey;
        [SerializeField] private Transform hinge;
        [SerializeField] private ItemData keycard;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private float openAngle = 90f;
        [SerializeField, Min(0.01f)] private float rotationSpeed = 5f;

        private Quaternion closedRotation;
        private bool initialized;
        private bool isOpen;

        public string SaveKey => saveKey;
        public bool IsOpen => isOpen;
        public string InteractionPrompt => isOpen ? "Close door" :
            keycard != null ? $"Open door (requires {keycard.DisplayName})" : "Open door";

        private sealed class DoorState
        {
            [JsonProperty(Required = Required.Always)] public bool open;
        }

        private void Awake() => Initialize();

        private void Initialize()
        {
            if (initialized)
                return;
            if (hinge == null)
                hinge = transform;
            closedRotation = hinge.localRotation;
            initialized = true;
        }

        private void Update()
        {
            Quaternion target = TargetRotation();
            hinge.localRotation = Quaternion.Slerp(hinge.localRotation, target, rotationSpeed * Time.deltaTime);
        }

        public void Interact(GameObject interactor)
        {
            if (!isActiveAndEnabled || interactor == null)
                return;

            if (!isOpen && keycard != null)
            {
                if (string.IsNullOrWhiteSpace(keycard.ItemId) ||
                    !interactor.TryGetComponent(out InventorySystem inventory))
                    return;

                bool hasKey = false;
                for (int i = 0; i < inventory.SlotCount; i++)
                {
                    InventorySystem.Slot slot = inventory.GetSlot(i);
                    if (slot.Item != null && slot.Count > 0 &&
                        string.Equals(slot.Item.ItemId, keycard.ItemId, StringComparison.Ordinal))
                    {
                        hasKey = true;
                        break;
                    }
                }
                if (!hasKey)
                    return;

                audioManager?.Play(AudioManager.Cue.Keycard, hinge.position);
            }

            isOpen = !isOpen;
            audioManager?.Play(isOpen ? AudioManager.Cue.DoorOpen : AudioManager.Cue.DoorClose, hinge.position);
        }

        public string CaptureStateJson() => JsonConvert.SerializeObject(new DoorState { open = isOpen });

        public void RestoreStateJson(string json)
        {
            DoorState state = JsonConvert.DeserializeObject<DoorState>(json);
            if (state == null)
                throw new ArgumentException("Invalid door state.");

            Initialize();
            isOpen = state.open;
            hinge.localRotation = TargetRotation();
        }

        private Quaternion TargetRotation() => closedRotation * Quaternion.Euler(0f, isOpen ? openAngle : 0f, 0f);
    }
}

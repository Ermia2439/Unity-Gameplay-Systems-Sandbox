using System;
using Newtonsoft.Json;
using Sandbox.Core;
using UnityEngine;

namespace Sandbox.SaveSystem
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController), typeof(HealthComponent))]
    public sealed class PlayerSaveAdapter : MonoBehaviour, ISaveable
    {
        [SerializeField] private string saveKey = "player.state";

        public string SaveKey => saveKey;

        private sealed class PlayerState
        {
            [JsonProperty(Required = Required.Always)] public float x;
            [JsonProperty(Required = Required.Always)] public float y;
            [JsonProperty(Required = Required.Always)] public float z;
            [JsonProperty(Required = Required.Always)] public float facing;
            public float pitch;
            public PlayerStance stance;
            [JsonProperty(Required = Required.Always)] public float health;
        }

        public string CaptureStateJson()
        {
            Vector3 position = transform.position;
            return JsonConvert.SerializeObject(new PlayerState
            {
                x = position.x,
                y = position.y,
                z = position.z,
                facing = transform.eulerAngles.y,
                pitch = TryGetComponent(out FPSPlayerController fps) ? fps.LookPitch : 0f,
                stance = fps != null ? fps.Stance : PlayerStance.Standing,
                health = GetComponent<HealthComponent>().CurrentHealth
            });
        }

        public void RestoreStateJson(string json)
        {
            PlayerState state = JsonConvert.DeserializeObject<PlayerState>(json);
            if (state == null || !float.IsFinite(state.x) || !float.IsFinite(state.y) ||
                !float.IsFinite(state.z) || !float.IsFinite(state.facing) || !float.IsFinite(state.pitch) ||
                !float.IsFinite(state.health) || state.health < 0f || !Enum.IsDefined(typeof(PlayerStance), state.stance))
                throw new ArgumentException("Invalid player state.");

            Vector3 position = new Vector3(state.x, state.y, state.z);
            if (TryGetComponent(out FPSPlayerController fps))
                fps.Teleport(position, state.facing, state.pitch, state.stance);
            else if (TryGetComponent(out SimplePlayerController topDown))
                topDown.Teleport(position, Quaternion.Euler(0f, state.facing, 0f));
            else
                throw new InvalidOperationException("The save adapter requires a player controller.");
            HealthComponent health = GetComponent<HealthComponent>();
            if (state.health == 0f && health.IsAlive)
                health.TakeDamage(health.CurrentHealth);
            else
                health.SetHealthDirect(state.health);
        }
    }
}

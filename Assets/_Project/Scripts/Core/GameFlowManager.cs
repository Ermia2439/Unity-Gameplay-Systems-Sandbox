using System;
using System.Collections;
using System.IO;
using Sandbox.AI;
using Sandbox.Combat;
using Sandbox.Inventory;
using Sandbox.SaveSystem;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sandbox.Core
{
    public enum MissionState { MainMenu, Playing, Paused, PlayerDead, MissionComplete }

    [DefaultExecutionOrder(-100)]
    [AutoStaticsCleanup]
    public sealed partial class GameFlowManager : MonoBehaviour, ISaveable
    {
        private const string SensitivityKey = "sandbox.mouseSensitivity";
        private const string VolumeKey = "sandbox.masterVolume";
        private const float CollapseDuration = 1.5f;
        private static bool startAfterReload;

        [SerializeField] private FPSPlayerController player;
        [SerializeField] private Camera briefingCamera;
        [SerializeField] private SaveManager saves;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private ItemData securityKeycard;
        [SerializeField] private InteractableDoor securityEntrance;
        [SerializeField] private InteractableDoor vault;
        [SerializeField] private Volume deathVolume;
        [SerializeField] private EnemyAIController[] guards = new EnemyAIController[0];
        [SerializeField] private ExplosiveBarrel[] barrels = new ExplosiveBarrel[0];
        [SerializeField] private WorldItemPickup[] pickups = new WorldItemPickup[0];

        private HealthComponent[] guardHealth;
        private HealthComponent[] barrelHealth;
        private bool reloading;
        private bool restoring;
        private bool reachedSecurity;
        private float statusClearAt;
#if ENABLE_INPUT_SYSTEM
        private InputAction pauseAction;
        private InputAction inventoryAction;
#endif

        public MissionState State { get; private set; }
        public FPSPlayerController Player => player;
        public HealthComponent Health { get; private set; }
        public PlayerWeapon Weapon { get; private set; }
        public InventorySystem Inventory { get; private set; }
        public bool InventoryOpen { get; private set; }
        public bool SettingsOpen { get; private set; }
        public bool DeathSequenceFinished { get; private set; }
        public float DeathProgress { get; private set; }
        public float MissionTime { get; private set; }
        public int Eliminations { get; private set; }
        public int TotalGuards => guards != null ? guards.Length : 0;
        public int Headshots { get; private set; }
        public HitRegion LastHit { get; private set; }
        public float HitMarkerUntil { get; private set; }
        public bool HasSave { get; private set; }
        public string StatusMessage { get; private set; } = string.Empty;
        public string SaveKey => "mission.compound";
        public float MouseSensitivity { get => player.MouseSensitivity; set { player.MouseSensitivity = value; PlayerPrefs.SetFloat(SensitivityKey, player.MouseSensitivity); } }
        public float MasterVolume { get => audioManager.MasterVolume; set { audioManager.MasterVolume = value; PlayerPrefs.SetFloat(VolumeKey, audioManager.MasterVolume); } }

        public bool HasKeycard
        {
            get
            {
                for (int i = 0; i < Inventory.SlotCount; i++)
                    if (Inventory.GetSlot(i).Item == securityKeycard) return true;
                return false;
            }
        }

        public string Objective => HasKeycard
            ? (vault.IsOpen ? "Proceed to the extraction pad" : "Unlock the north extraction vault")
            : (reachedSecurity || securityEntrance.IsOpen ? "Locate and recover the security keycard" : "Breach the west security wing");

        private void Awake()
        {
            Health = player.GetComponent<HealthComponent>();
            Weapon = player.GetComponent<PlayerWeapon>();
            Inventory = player.GetComponent<InventorySystem>();
            guardHealth = Array.ConvertAll(guards, guard => guard.GetComponent<HealthComponent>());
            barrelHealth = Array.ConvertAll(barrels, barrel => barrel.GetComponent<HealthComponent>());
            Health.OnDied += BeginDeath;
            Weapon.EnemyHit += RecordHit;
            foreach (HealthComponent guard in guardHealth) guard.OnDied += RecordElimination;
            HasSave = File.Exists(saves.SavePath);
            player.MouseSensitivity = PlayerPrefs.GetFloat(SensitivityKey, player.MouseSensitivity);
            audioManager.MasterVolume = PlayerPrefs.GetFloat(VolumeKey, audioManager.MasterVolume);
#if ENABLE_INPUT_SYSTEM
            pauseAction = new InputAction("Pause", binding: "<Keyboard>/escape");
            pauseAction.AddBinding("<Gamepad>/start");
            inventoryAction = new InputAction("Inventory", binding: "<Keyboard>/tab");
            inventoryAction.AddBinding("<Keyboard>/i");
            inventoryAction.AddBinding("<Gamepad>/select");
            pauseAction.Enable();
            inventoryAction.Enable();
#endif
        }

        private void Start()
        {
            bool start = startAfterReload;
            startAfterReload = false;
            SetState(start ? MissionState.Playing : MissionState.MainMenu);
        }

        private void Update()
        {
            if (reloading) return;
            if (statusClearAt > 0f && Time.unscaledTime >= statusClearAt)
            {
                statusClearAt = 0f;
                StatusMessage = string.Empty;
            }
#if ENABLE_INPUT_SYSTEM
            bool pause = pauseAction.WasPressedThisFrame();
            bool inventory = inventoryAction.WasPressedThisFrame();
            bool quickHeal = Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame;
#else
            bool pause = Input.GetKeyDown(KeyCode.Escape);
            bool inventory = Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.I);
            bool quickHeal = Input.GetKeyDown(KeyCode.H);
#endif
            if (pause) TogglePause();
            else if (inventory) ToggleInventory();
            if (State != MissionState.Playing || InventoryOpen) return;
            if (quickHeal)
                SetTransientStatus(Inventory.UseQuickHeal() ? "Medical supply applied." : "No medical supply needed or available.");
            reachedSecurity |= securityEntrance.IsOpen;
            MissionTime += Time.deltaTime;
        }

        private void SetTransientStatus(string message, float duration = 2.8f)
        {
            StatusMessage = message;
            statusClearAt = Time.unscaledTime + duration;
        }

        public void StartMission()
        {
            if (State != MissionState.MainMenu || reloading) return;
            StatusMessage = string.Empty;
            SetState(MissionState.Playing);
        }

        public void TogglePause()
        {
            if (SettingsOpen) { CloseSettings(); return; }
            if (InventoryOpen) { ToggleInventory(); return; }
            if (State == MissionState.Playing) SetState(MissionState.Paused);
            else if (State == MissionState.Paused) Resume();
        }

        public void Resume()
        {
            if (State == MissionState.Paused) SetState(MissionState.Playing);
        }

        public void ToggleInventory()
        {
            if (State != MissionState.Playing || reloading) return;
            InventoryOpen = !InventoryOpen;
            StatusMessage = string.Empty;
            ApplyInputState();
        }

        public void OpenSettings()
        {
            if (State is MissionState.MainMenu or MissionState.Paused) SettingsOpen = true;
        }

        public void CloseSettings()
        {
            SettingsOpen = false;
            PlayerPrefs.Save();
        }

        public void UseItem(int index)
        {
            if (!InventoryOpen || index < 0 || index >= Inventory.SlotCount) return;
            ItemData item = Inventory.GetSlot(index).Item;
            if (item == securityKeycard || item.Category == ItemCategory.Keycard)
                SetTransientStatus("Security credential active. Vault reader detects it automatically.", 3.5f);
            else if (item.Category == ItemCategory.Ammo)
                SetTransientStatus(Inventory.UseItem(index) ? $"Loaded +{item.AmmoAmount} rounds into reserve." : "Reserve ammunition is already full.", 3f);
            else
                SetTransientStatus(Inventory.UseItem(index) ? $"Applied {item.DisplayName} (+{item.HealAmount:0} HP)." : "Health is already at maximum.", 3f);
        }

        public void DropItem(int index)
        {
            if (!InventoryOpen || index < 0 || index >= Inventory.SlotCount) return;
            ItemData item = Inventory.GetSlot(index).Item;
            if (Inventory.DropItem(index))
                SetTransientStatus($"Dropped {item.DisplayName} nearby. Use [E] to pick it up.", 2.5f);
            else
                SetTransientStatus(item.Category == ItemCategory.Keycard ? "Mission-critical credentials cannot be dropped." :
                    "Cannot drop this item here. It is still in your pack.", 3f);
        }

        public void SaveGame()
        {
            if (State != MissionState.Paused || reloading) return;
            saves.Save();
            StatusMessage = saves.LastMessage;
            HasSave = File.Exists(saves.SavePath);
        }

        public void LoadGame()
        {
            if (State is not (MissionState.MainMenu or MissionState.Paused) || reloading) return;
            bool loaded;
            restoring = true;
            try { loaded = saves.Load(); }
            finally { restoring = false; }
            StatusMessage = saves.LastMessage;
            if (!loaded) return;
            GetComponent<ProjectilePool>().ClearActive();
            SetState(MissionState.Playing);
            if (!Health.IsAlive) BeginDeath();
        }

        public void RestartMission() => Reload(true);
        public void MainMenu() => Reload(false);

        public void Quit()
        {
            PlayerPrefs.Save();
            Application.Quit();
        }

        private void Reload(bool start)
        {
            if (reloading) return;
            reloading = true;
            PlayerPrefs.Save();
            startAfterReload = start;
            player.SetGameplayInput(false);
            Time.timeScale = 0f;
            SceneManager.LoadSceneAsync(gameObject.scene.buildIndex);
        }

        public bool TryExtract()
        {
            if (State != MissionState.Playing || InventoryOpen || !Health.IsAlive || !HasKeycard || !vault.IsOpen) return false;
            SetState(MissionState.MissionComplete);
            return true;
        }

        private void SetState(MissionState state)
        {
            State = state;
            InventoryOpen = SettingsOpen = false;
            bool briefing = state == MissionState.MainMenu;
            briefingCamera.enabled = briefing;
            player.ViewCamera.enabled = !briefing;
            ApplyInputState();
        }

        private void ApplyInputState()
        {
            bool live = State == MissionState.Playing && !InventoryOpen;
            bool cinematic = State == MissionState.PlayerDead;
            player.SetGameplayInput(live);
            player.SetWeaponVisible(State is MissionState.Playing or MissionState.Paused);
            Time.timeScale = cinematic ? 0.28f : live ? 1f : 0f;
            AudioListener.pause = !live && !cinematic;
        }

        private void BeginDeath()
        {
            if (restoring || State != MissionState.Playing) return;
            SetState(MissionState.PlayerDead);
            StartCoroutine(Collapse());
        }

        private IEnumerator Collapse()
        {
            Transform view = player.ViewCamera.transform;
            Vector3 start = view.position;
            Quaternion rotation = view.rotation;
            LayerMask world = LayerMask.GetMask("Default", "Obstacle");
            Vector3 floor = start + player.transform.right * 0.46f;
            if (Physics.Linecast(start, floor, world, QueryTriggerInteraction.Ignore)) floor = start;
            floor = Physics.Raycast(floor, Vector3.down, out RaycastHit hit, 8f, world, QueryTriggerInteraction.Ignore)
                ? hit.point + Vector3.up * 0.16f : floor + Vector3.down * 1.1f;
            if (Physics.Linecast(start, floor, world, QueryTriggerInteraction.Ignore))
                floor = new Vector3(start.x, floor.y, start.z);
            Quaternion collapsed = player.transform.rotation * Quaternion.Euler(12f, 9f, -79f);
            for (float elapsed = 0f; elapsed < CollapseDuration; elapsed += Time.unscaledDeltaTime)
            {
                DeathProgress = Mathf.Clamp01(elapsed / CollapseDuration);
                float amount = Mathf.SmoothStep(0f, 1f, DeathProgress);
                view.SetPositionAndRotation(Vector3.Lerp(start, floor, amount), Quaternion.Slerp(rotation, collapsed, amount));
                deathVolume.weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(DeathProgress * 1.65f));
                yield return null;
            }
            view.SetPositionAndRotation(floor, collapsed);
            deathVolume.weight = DeathProgress = 1f;
            DeathSequenceFinished = true;
            Time.timeScale = 1f;
        }

        private void RecordElimination() { if (!restoring && State == MissionState.Playing) Eliminations++; }
        private void RecordHit(HitRegion region)
        {
            if (State != MissionState.Playing) return;
            if (region == HitRegion.Head) Headshots++;
            if (region != HitRegion.Head && LastHit == HitRegion.Head && Time.unscaledTime < HitMarkerUntil) return;
            LastHit = region;
            HitMarkerUntil = Time.unscaledTime + 0.20f;
        }

        [Serializable]
        private sealed class MissionSave
        {
            public float time;
            public int eliminations, headshots, ammo, reserveAmmo = -1, mode;
            public bool security;
            public float[] guards, barrels;
            public bool[] pickups;
        }

        public string CaptureStateJson() => JsonUtility.ToJson(new MissionSave
        {
            time = MissionTime, eliminations = Eliminations, headshots = Headshots,
            ammo = Weapon.Ammo, reserveAmmo = Weapon.ReserveAmmo, mode = Weapon.StrategyIndex, security = reachedSecurity,
            guards = Array.ConvertAll(guardHealth, guard => guard.CurrentHealth),
            barrels = Array.ConvertAll(barrelHealth, barrel => barrel.CurrentHealth),
            pickups = Array.ConvertAll(pickups, pickup => pickup.gameObject.activeSelf)
        });

        public void RestoreStateJson(string json)
        {
            MissionSave value = JsonUtility.FromJson<MissionSave>(json);
            if (value == null || value.guards?.Length != guards.Length || value.barrels?.Length != barrels.Length ||
                value.pickups?.Length != pickups.Length || !float.IsFinite(value.time) || value.time < 0f ||
                value.eliminations < 0 || value.headshots < 0)
                throw new InvalidDataException("Invalid tactical mission snapshot.");
            MissionTime = value.time;
            Eliminations = value.eliminations;
            Headshots = value.headshots;
            reachedSecurity = value.security;
            HitMarkerUntil = 0f;
            Weapon.RestoreLoadout(value.ammo, value.mode, value.reserveAmmo);
            for (int i = 0; i < guards.Length; i++)
            {
                if (value.guards[i] > 0f)
                {
                    guards[i].Respawn();
                    guardHealth[i].SetHealthDirect(value.guards[i]);
                }
                else guardHealth[i].SetHealthDirect(0f);
            }
            for (int i = 0; i < barrels.Length; i++)
            {
                barrels[i].gameObject.SetActive(value.barrels[i] > 0f);
                barrelHealth[i].SetHealthDirect(value.barrels[i]);
            }
            for (int i = 0; i < pickups.Length; i++) pickups[i].gameObject.SetActive(value.pickups[i]);
        }

        private void OnDestroy()
        {
            Health.OnDied -= BeginDeath;
            Weapon.EnemyHit -= RecordHit;
            foreach (HealthComponent guard in guardHealth) guard.OnDied -= RecordElimination;
#if ENABLE_INPUT_SYSTEM
            pauseAction?.Dispose();
            inventoryAction?.Dispose();
#endif
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}

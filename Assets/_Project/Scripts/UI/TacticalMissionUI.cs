using Sandbox.AI;
using Sandbox.Core;
using Sandbox.Inventory;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sandbox.UI
{
    [DisallowMultipleComponent, RequireComponent(typeof(PanelRenderer))]
    public sealed class TacticalMissionUI : MonoBehaviour
    {
        [SerializeField] private GameFlowManager gameFlow;

        private PanelRenderer panel;
        private int uiVersion = -1;
        private VisualElement hud, mainMenu, pauseMenu, inventory, death, victory, settings;
        private VisualElement healthFill, left, right, top, bottom, hitmarker, deathActions;
        private VisualElement stanceStand, stanceCrouch, stanceProne, invWeightFill;
        private Label objective, hostiles, compassBearing, compassTape, stanceText;
        private Label health, keycard, ammo, mode, ammoAlert, interaction, status, mainStatus, pauseStatus;
        private Label inventoryCount, inventoryStatus, invWeaponStats, invVitalsStats, invKeycardStats, invWeightLabel;
        private Label victoryTime, victoryEliminations, victoryHeadshots;
        private Label sensitivityLabel, volumeLabel;
        private Button mainLoad, pauseLoad;
        private Slider sensitivity, volume;
        private ScrollView inventoryList;
        private int inventoryFingerprint;
        private bool inventoryBuilt;
        private bool focusInitialized, previousInventory, previousSettings, previousDeathFinished;
        private MissionState previousState;
        private float crosshairSpread = 6f;

        public VisualElement Root { get; private set; }

        private void Awake()
        {
            panel = GetComponent<PanelRenderer>();
            panel.RegisterUIReloadCallback(OnUIReload);
        }

        private void OnDestroy()
        {
            if (panel != null)
                panel.UnregisterUIReloadCallback(OnUIReload);
        }

        private void OnUIReload(PanelRenderer renderer, VisualElement root, int version)
        {
            if (version == uiVersion)
                return;
            uiVersion = version;
            Root = root;
            hud = root.Q<VisualElement>("hud");
            mainMenu = root.Q<VisualElement>("main-menu");
            pauseMenu = root.Q<VisualElement>("pause-menu");
            inventory = root.Q<VisualElement>("inventory");
            death = root.Q<VisualElement>("death");
            victory = root.Q<VisualElement>("victory");
            settings = root.Q<VisualElement>("settings");
            healthFill = root.Q<VisualElement>("health-fill");
            stanceStand = root.Q<VisualElement>("stance-stand");
            stanceCrouch = root.Q<VisualElement>("stance-crouch");
            stanceProne = root.Q<VisualElement>("stance-prone");
            invWeightFill = root.Q<VisualElement>("inv-weight-fill");
            left = root.Q<VisualElement>("reticle-left");
            right = root.Q<VisualElement>("reticle-right");
            top = root.Q<VisualElement>("reticle-top");
            bottom = root.Q<VisualElement>("reticle-bottom");
            hitmarker = root.Q<VisualElement>("hitmarker");
            deathActions = root.Q<VisualElement>("death-actions");
            objective = root.Q<Label>("objective-text");
            hostiles = root.Q<Label>("hostiles-text");
            compassBearing = root.Q<Label>("compass-bearing");
            compassTape = root.Q<Label>("compass-tape");
            stanceText = root.Q<Label>("stance-text");
            health = root.Q<Label>("health-text");
            keycard = root.Q<Label>("keycard-text");
            ammo = root.Q<Label>("ammo-text");
            mode = root.Q<Label>("mode-text");
            ammoAlert = root.Q<Label>("ammo-alert");
            interaction = root.Q<Label>("interaction");
            status = root.Q<Label>("status");
            mainStatus = root.Q<Label>("main-status");
            pauseStatus = root.Q<Label>("pause-status");
            inventoryCount = root.Q<Label>("inventory-count");
            inventoryStatus = root.Q<Label>("inventory-status");
            invWeaponStats = root.Q<Label>("inv-weapon-stats");
            invVitalsStats = root.Q<Label>("inv-vitals-stats");
            invKeycardStats = root.Q<Label>("inv-keycard-stats");
            invWeightLabel = root.Q<Label>("inv-weight-label");
            victoryTime = root.Q<Label>("victory-time");
            victoryEliminations = root.Q<Label>("victory-eliminations");
            victoryHeadshots = root.Q<Label>("victory-headshots");
            sensitivityLabel = root.Q<Label>("sensitivity-label");
            volumeLabel = root.Q<Label>("volume-label");
            mainLoad = root.Q<Button>("main-load");
            pauseLoad = root.Q<Button>("pause-load");
            sensitivity = root.Q<Slider>("sensitivity");
            volume = root.Q<Slider>("volume");
            inventoryList = root.Q<ScrollView>("inventory-list");
            inventoryBuilt = false;
            focusInitialized = false;

            root.Q<Button>("start").clicked += () => gameFlow.StartMission();
            mainLoad.clicked += () => gameFlow.LoadGame();
            root.Q<Button>("main-settings").clicked += () => gameFlow.OpenSettings();
            root.Q<Button>("quit").clicked += () => gameFlow.Quit();
            root.Q<Button>("resume").clicked += () => gameFlow.Resume();
            root.Q<Button>("save").clicked += () => gameFlow.SaveGame();
            pauseLoad.clicked += () => gameFlow.LoadGame();
            root.Q<Button>("pause-settings").clicked += () => gameFlow.OpenSettings();
            root.Q<Button>("restart").clicked += () => gameFlow.RestartMission();
            root.Q<Button>("pause-main").clicked += () => gameFlow.MainMenu();
            root.Q<Button>("inventory-close").clicked += () => gameFlow.ToggleInventory();
            root.Q<Button>("respawn").clicked += () => gameFlow.RestartMission();
            root.Q<Button>("death-main").clicked += () => gameFlow.MainMenu();
            root.Q<Button>("replay").clicked += () => gameFlow.RestartMission();
            root.Q<Button>("victory-main").clicked += () => gameFlow.MainMenu();
            root.Q<Button>("settings-close").clicked += () => gameFlow.CloseSettings();
            sensitivity.RegisterValueChangedCallback(evt => gameFlow.MouseSensitivity = evt.newValue);
            volume.RegisterValueChangedCallback(evt => gameFlow.MasterVolume = evt.newValue);
        }

        private void Update()
        {
            if (Root == null || gameFlow == null)
                return;

            MissionState state = gameFlow.State;
            bool playing = state == MissionState.Playing;
            bool inventoryOpen = playing && gameFlow.InventoryOpen;
            Show(hud, playing && !inventoryOpen);
            Show(mainMenu, state == MissionState.MainMenu && !gameFlow.SettingsOpen);
            Show(pauseMenu, state == MissionState.Paused && !gameFlow.SettingsOpen);
            Show(inventory, inventoryOpen);
            Show(death, state == MissionState.PlayerDead);
            Show(victory, state == MissionState.MissionComplete);
            Show(settings, gameFlow.SettingsOpen);
            Show(deathActions, gameFlow.DeathSequenceFinished);
            Show(mainLoad, gameFlow.HasSave);
            pauseLoad.SetEnabled(gameFlow.HasSave);

            if (!focusInitialized || previousState != state || previousInventory != inventoryOpen ||
                previousSettings != gameFlow.SettingsOpen || previousDeathFinished != gameFlow.DeathSequenceFinished)
            {
                string target = gameFlow.SettingsOpen ? "sensitivity" : inventoryOpen ? "inventory-close" :
                    state == MissionState.MainMenu ? "start" : state == MissionState.Paused ? "resume" :
                    state == MissionState.PlayerDead && gameFlow.DeathSequenceFinished ? "respawn" :
                    state == MissionState.MissionComplete ? "replay" : null;
                if (target != null)
                    Root.Q<VisualElement>(target).Focus();
                previousState = state;
                previousInventory = inventoryOpen;
                previousSettings = gameFlow.SettingsOpen;
                previousDeathFinished = gameFlow.DeathSequenceFinished;
                focusInitialized = true;
            }

            if (playing && !inventoryOpen)
            {
                objective.text = gameFlow.Objective;
                int remaining = Mathf.Max(0, gameFlow.TotalGuards - gameFlow.Eliminations);
                hostiles.text = $"HOSTILES REMAINING   {remaining:00} / {gameFlow.TotalGuards:00}";
                var player = gameFlow.Player;
                if (player != null)
                {
                    float deg = player.HeadingDegrees;
                    int sector = Mathf.RoundToInt(deg / 45f) % 8;
                    string[] cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
                    compassBearing.text = $"{Mathf.RoundToInt(deg) % 360:000}°   {cardinals[sector]}";
                    compassTape.text = $"{cardinals[(sector + 7) % 8]}   ·   {cardinals[sector]}   ·   {cardinals[(sector + 1) % 8]}";
                    stanceText.text = player.Stance == PlayerStance.Proning ? "PRONE" : player.Stance == PlayerStance.Crouching ? "CROUCHING" : "STANDING";
                    stanceStand.EnableInClassList("active", player.Stance == PlayerStance.Standing);
                    stanceCrouch.EnableInClassList("active", player.Stance == PlayerStance.Crouching);
                    stanceProne.EnableInClassList("active", player.Stance == PlayerStance.Proning);
                }
                HealthComponent currentHealth = gameFlow.Health;
                float fraction = currentHealth != null && currentHealth.MaxHealth > 0f
                    ? Mathf.Clamp01(currentHealth.CurrentHealth / currentHealth.MaxHealth) : 0f;
                health.text = currentHealth != null ? $"{currentHealth.CurrentHealth:0} / {currentHealth.MaxHealth:0}" : "-- / --";
                healthFill.style.width = Length.Percent(fraction * 100f);
                keycard.text = gameFlow.HasKeycard ? "ACCESS CARD  /  SECURED" : "ACCESS CARD  /  NOT FOUND";
                var weapon = gameFlow.Weapon;
                ammo.text = weapon != null ? $"{weapon.Ammo:00}  |  {weapon.ReserveAmmo:00}" : "--  |  --";
                mode.text = weapon == null ? "NO WEAPON" : weapon.IsReloading ? "RELOADING..." : weapon.ActiveStrategyName.ToUpperInvariant();
                bool lowAmmo = weapon != null && weapon.Ammo <= 3 && !weapon.IsReloading;
                Show(ammoAlert, lowAmmo);
                ammo.EnableInClassList("danger", lowAmmo);
                float stanceMult = player != null ? player.StanceSpreadMultiplier : 1f;
                float spread = (6f + (player != null ? player.MovementRatio * 10f + player.Recoil * 7f : 0f)) * stanceMult;
                crosshairSpread = Mathf.Lerp(crosshairSpread, spread, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
                left.style.left = -crosshairSpread - 9f;
                right.style.left = crosshairSpread;
                top.style.top = -crosshairSpread - 9f;
                bottom.style.top = crosshairSpread;
                Show(hitmarker, Time.unscaledTime < gameFlow.HitMarkerUntil);
                hitmarker.EnableInClassList("head", gameFlow.LastHit == HitRegion.Head);
                interaction.text = !string.IsNullOrEmpty(player?.InteractionPrompt) ? $"[E]  {player.InteractionPrompt}" : string.Empty;
                Show(interaction, !string.IsNullOrEmpty(interaction.text));
                status.text = gameFlow.StatusMessage;
                Show(status, !string.IsNullOrEmpty(status.text));
            }

            if (inventoryOpen)
                RefreshInventory();
            if (state == MissionState.MainMenu)
                mainStatus.text = gameFlow.StatusMessage;
            if (state == MissionState.Paused)
                pauseStatus.text = gameFlow.StatusMessage;
            if (state == MissionState.PlayerDead)
                death.style.opacity = Mathf.Clamp01(gameFlow.DeathProgress * 1.5f);
            if (state == MissionState.MissionComplete)
            {
                int seconds = Mathf.Max(0, Mathf.FloorToInt(gameFlow.MissionTime));
                victoryTime.text = $"MISSION TIME       {seconds / 60:00}:{seconds % 60:00}";
                victoryEliminations.text = $"ELIMINATIONS       {gameFlow.Eliminations}";
                victoryHeadshots.text = $"HEADSHOTS             {gameFlow.Headshots}";
            }
            if (gameFlow.SettingsOpen)
            {
                sensitivity.SetValueWithoutNotify(gameFlow.MouseSensitivity);
                volume.SetValueWithoutNotify(gameFlow.MasterVolume);
                sensitivityLabel.text = $"MOUSE SENSITIVITY    {gameFlow.MouseSensitivity:0.00}";
                volumeLabel.text = $"MASTER VOLUME    {gameFlow.MasterVolume * 100f:0}%";
            }
        }

        private void RefreshInventory()
        {
            InventorySystem items = gameFlow.Inventory;
            inventoryStatus.text = gameFlow.StatusMessage;
            Show(inventoryStatus, !string.IsNullOrEmpty(inventoryStatus.text));
            if (items == null)
                return;

            var weapon = gameFlow.Weapon;
            var player = gameFlow.Player;
            var currentHealth = gameFlow.Health;
            if (weapon != null)
                invWeaponStats.text = $"MAG {weapon.Ammo:00} / {weapon.MagazineSize:00}   |   RESERVE {weapon.ReserveAmmo:00}";
            if (currentHealth != null && player != null)
                invVitalsStats.text = $"HP {currentHealth.CurrentHealth:0} / {currentHealth.MaxHealth:0}   |   {player.Stance.ToString().ToUpperInvariant()}";
            invKeycardStats.text = gameFlow.HasKeycard ? "ACCESS CARD: SECURED" : "ACCESS CARD: NOT FOUND";
            float weightPct = items.MaxWeightKg > 0f ? Mathf.Clamp01(items.CurrentWeightKg / items.MaxWeightKg) * 100f : 0f;
            invWeightLabel.text = $"CARRY WEIGHT   {items.CurrentWeightKg:0.0} / {items.MaxWeightKg:0.0} KG";
            invWeightFill.style.width = Length.Percent(weightPct);

            inventoryCount.text = $"TACTICAL PACK   {items.SlotCount} / {items.Capacity} SLOTS";
            int fingerprint = items.SlotCount;
            for (int i = 0; i < items.SlotCount; i++)
            {
                InventorySystem.Slot slot = items.GetSlot(i);
                unchecked { fingerprint = fingerprint * 31 + slot.Item.ItemId.GetHashCode(); fingerprint = fingerprint * 31 + slot.Count; }
            }
            if (inventoryBuilt && fingerprint == inventoryFingerprint)
                return;
            inventoryBuilt = true;
            inventoryFingerprint = fingerprint;
            inventoryList.Clear();
            if (items.SlotCount == 0)
            {
                var empty = new Label("Pack is empty. Recover supplies, ammunition, or credentials in the compound.");
                empty.AddToClassList("empty-inventory");
                inventoryList.Add(empty);
                return;
            }

            for (int i = 0; i < items.SlotCount; i++)
            {
                int index = i;
                InventorySystem.Slot slot = items.GetSlot(i);
                ItemData item = slot.Item;
                var row = new VisualElement();
                row.AddToClassList("item-row");
                var info = new VisualElement();
                info.AddToClassList("item-info");
                var badge = new Label(item.Category switch
                {
                    ItemCategory.Medical => "MED",
                    ItemCategory.Ammo => "AMMO",
                    ItemCategory.Keycard => "KEY",
                    _ => "GEAR"
                });
                badge.AddToClassList("item-badge");
                badge.AddToClassList(item.Category switch
                {
                    ItemCategory.Medical => "badge-med",
                    ItemCategory.Ammo => "badge-ammo",
                    ItemCategory.Keycard => "badge-key",
                    _ => "badge-gear"
                });
                info.Add(badge);
                var text = new VisualElement();
                var itemName = new Label($"{item.DisplayName}  x{slot.Count}");
                itemName.AddToClassList("item-name");
                var detail = new Label($"{item.Description}  ({item.WeightKg * slot.Count:0.0} kg)");
                detail.AddToClassList("item-detail");
                text.Add(itemName);
                text.Add(detail);
                info.Add(text);
                row.Add(info);

                var buttons = new VisualElement();
                buttons.AddToClassList("item-buttons");
                bool consumable = item.Category is ItemCategory.Medical or ItemCategory.Ammo;
                var use = new Button(() => gameFlow.UseItem(index))
                {
                    text = item.Category == ItemCategory.Ammo ? "LOAD" : consumable ? "USE" : "ACTIVE"
                };
                use.AddToClassList("action");
                use.AddToClassList("item-action");
                buttons.Add(use);
                if (item.Category != ItemCategory.Keycard)
                {
                    var drop = new Button(() => gameFlow.DropItem(index)) { text = "DROP" };
                    drop.AddToClassList("action");
                    drop.AddToClassList("drop-action");
                    buttons.Add(drop);
                }
                row.Add(buttons);
                inventoryList.Add(row);
            }
        }

        private static void Show(VisualElement element, bool visible)
        {
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}

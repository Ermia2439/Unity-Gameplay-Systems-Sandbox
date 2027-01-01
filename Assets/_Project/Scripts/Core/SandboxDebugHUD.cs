using System.Collections.Generic;
using Sandbox.AI;
using Sandbox.Combat;
using Sandbox.Inventory;
using Sandbox.SaveSystem;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sandbox.Core
{
    [DisallowMultipleComponent, DefaultExecutionOrder(-10)]
    public sealed class SandboxDebugHUD : MonoBehaviour
    {
        [SerializeField] private HealthComponent playerHealth;
        [SerializeField] private FPSPlayerController fps;
        [SerializeField] private PlayerWeapon weapon;
        [SerializeField] private ProjectilePool pool;
        [SerializeField] private InventorySystem inventory;
        [SerializeField] private SaveManager saveManager;
        [SerializeField] private EnemyAIController[] enemies = new EnemyAIController[0];
        [SerializeField, Min(0f)] private float nearbyRadius = 15f;

        private const float Margin = 16f;
        private const float Row = 25f;
        private readonly List<string> itemRows = new List<string>();
        private readonly List<string> enemyRows = new List<string>();
        private GUIStyle title;
        private GUIStyle section;
        private GUIStyle text;
        private Vector2 scroll;
        private float nextSample;
        private float healthFraction;
        private string healthText;
        private string poolText;
        private string inventoryTitle;
        private string ammoText;
        private string lastFireMode;
        private int lastAmmo = -1;
        private int lastCapacity;
        private bool wasReloading;
        private int pendingUse = -1;
        private bool inventoryDirty = true;

        private static float HudScale => Mathf.Clamp(Screen.height / 740f, 0.4f, 2.4f);

        private static Rect GetPanel(float scale)
        {
            float screenWidth = Screen.width / scale;
            float screenHeight = Screen.height / scale;
            return new Rect(Margin, Margin,
                Mathf.Max(1f, Mathf.Min(screenWidth - 2f * Margin, Mathf.Clamp(screenWidth * 0.3f, 284f, 336f))),
                Mathf.Max(1f, Mathf.Min(414f, screenHeight - 2f * Margin)));
        }

        private void OnEnable()
        {
            if (inventory != null)
                inventory.OnInventoryChanged += MarkInventoryDirty;
            inventoryDirty = true;
            nextSample = 0f;
        }

        private void OnDisable()
        {
            if (inventory != null)
                inventory.OnInventoryChanged -= MarkInventoryDirty;
            if (weapon != null && fps == null)
                weapon.BlockPointerFire = false;
        }

        private void MarkInventoryDirty() => inventoryDirty = true;

        private void Update()
        {
            if (weapon != null)
            {
#if ENABLE_INPUT_SYSTEM
                Vector2 point = Mouse.current?.position.ReadValue() ?? new Vector2(-1f, -1f);
#else
                Vector2 point = Input.mousePosition;
#endif
                float scale = HudScale;
                weapon.BlockPointerFire = GetPanel(scale).Contains(new Vector2(point.x, Screen.height - point.y) / scale);
            }

            if (pendingUse >= 0)
            {
                inventory?.UseItem(pendingUse);
                pendingUse = -1;
            }

            if (weapon != null && fps != null && (lastAmmo != weapon.Ammo || lastCapacity != weapon.MagazineSize ||
                wasReloading != weapon.IsReloading || lastFireMode != weapon.ActiveStrategyName))
            {
                lastAmmo = weapon.Ammo;
                lastCapacity = weapon.MagazineSize;
                wasReloading = weapon.IsReloading;
                lastFireMode = weapon.ActiveStrategyName;
                ammoText = wasReloading ? $"RELOADING  |  {lastFireMode}" :
                    $"{lastAmmo:00} / {lastCapacity:00}  |  {lastFireMode}";
            }

            if (inventoryDirty)
            {
                inventoryDirty = false;
                itemRows.Clear();
                if (inventory != null)
                    for (int i = 0; i < inventory.SlotCount; i++)
                    {
                        InventorySystem.Slot slot = inventory.GetSlot(i);
                        itemRows.Add($"{slot.Item.DisplayName}  x{slot.Count}");
                    }
                inventoryTitle = inventory != null ? $"INVENTORY  {inventory.SlotCount}/{inventory.Capacity}" : "INVENTORY";
            }

            if (Time.unscaledTime < nextSample)
                return;

            nextSample = Time.unscaledTime + 0.15f;
            if (playerHealth != null)
            {
                healthFraction = playerHealth.CurrentHealth / playerHealth.MaxHealth;
                healthText = $"HP  {playerHealth.CurrentHealth:0} / {playerHealth.MaxHealth:0}";
            }
            poolText = pool != null ? $"Projectiles  {pool.ActiveCount} active / {pool.InactiveCount} inactive" : "No projectile pool";

            enemyRows.Clear();
            if (playerHealth != null)
                foreach (EnemyAIController enemy in enemies)
                    if (enemy != null && (enemy.transform.position - playerHealth.transform.position).sqrMagnitude <=
                        nearbyRadius * nearbyRadius)
                        enemyRows.Add($"{enemy.name}   /   {enemy.CurrentStateName}");
        }

        private void OnGUI()
        {
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                section = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold };
                section.normal.textColor = new Color32(113, 220, 207, 255);
                text = new GUIStyle(GUI.skin.label) { fontSize = 12, clipping = TextClipping.Clip };
            }

            float scale = HudScale;
            Matrix4x4 previousMatrix = GUI.matrix;
            GUIUtility.ScaleAroundPivot(Vector2.one * scale, Vector2.zero);
            if (fps != null && fps.HasGameplayInput)
            {
                DrawCombatOverlay(scale);
                GUI.matrix = previousMatrix;
                return;
            }

            Rect panel = GetPanel(scale);
            Fill(panel, new Color32(14, 25, 35, 245));
            Fill(new Rect(panel.x, panel.y, panel.width, 3f), new Color32(83, 211, 189, 255));

            GUI.BeginGroup(panel);
            float width = panel.width - 32f;
            GUI.Label(new Rect(16f, 11f, width, 29f), fps != null ? "FIELD TERMINAL" : "FIELD SANDBOX", title);
            GUI.Label(new Rect(16f, 42f, width, 20f), healthText ?? "No player", text);
            Fill(new Rect(16f, 64f, width, 5f), new Color32(55, 68, 81, 255));
            Fill(new Rect(16f, 64f, width * healthFraction, 5f), new Color32(83, 211, 189, 255));
            GUI.Label(new Rect(16f, 77f, width, 20f), weapon != null ? WeaponStatus() : "No weapon", text);
            GUI.Label(new Rect(16f, 97f, width, 20f), poolText ?? "", text);

            float footer = panel.height - 85f;
            float listHeight = Mathf.Max(25f, footer - 122f);
            float contentHeight = 50f + (Mathf.Max(1, itemRows.Count) + Mathf.Max(1, enemyRows.Count)) * Row;
            float listWidth = width - (contentHeight > listHeight ? 18f : 0f);
            scroll = GUI.BeginScrollView(new Rect(16f, 122f, width, listHeight), scroll,
                new Rect(0f, 0f, listWidth, contentHeight));
            GUI.Label(new Rect(0f, 0f, listWidth, 20f), "NEARBY ENEMIES", section);
            float y = 22f;
            if (enemyRows.Count == 0)
            {
                GUI.Label(new Rect(0f, y, listWidth, Row), "None in range", text);
                y += Row;
            }
            foreach (string row in enemyRows)
            {
                GUI.Label(new Rect(0f, y, listWidth, Row), row, text);
                y += Row;
            }
            GUI.Label(new Rect(0f, y + 3f, listWidth, 20f), inventoryTitle ?? "INVENTORY", section);
            y += 25f;
            if (itemRows.Count == 0)
                GUI.Label(new Rect(0f, y, listWidth, Row), "Empty. Press E near a supply.", text);
            for (int i = 0; i < itemRows.Count; i++)
            {
                if (GUI.Button(new Rect(0f, y, listWidth, Row - 3f), itemRows[i]))
                    pendingUse = i;
                y += Row;
            }
            GUI.EndScrollView();

            float small = (width - 8f) * 0.25f;
            bool guiEnabled = GUI.enabled;
            GUI.enabled = guiEnabled && saveManager != null;
            if (GUI.Button(new Rect(16f, footer + 4f, small, 24f), "Save"))
                saveManager.Save();
            if (GUI.Button(new Rect(20f + small, footer + 4f, small, 24f), "Load"))
                saveManager.Load();
            GUI.enabled = guiEnabled;
            if (GUI.Button(new Rect(24f + 2f * small, footer + 4f, 2f * small, 24f), "Respawn Enemies"))
                foreach (EnemyAIController enemy in enemies)
                    if (enemy != null)
                        enemy.Respawn();

            GUI.Label(new Rect(16f, footer + 30f, width, 18f), saveManager?.LastMessage ?? "", text);
            GUI.Label(new Rect(16f, footer + 49f, width, 16f), fps != null
                ? "[TAB] TOGGLE MOUSE" : "WASD / ARROWS   MOVE     E   PICK UP", section);
            GUI.Label(new Rect(16f, footer + 65f, width, 16f), fps != null
                ? "E  PICK UP     R  RELOAD     Q  FIRE MODE" : "SPACE / LMB   FIRE     Q   SWITCH", section);
            GUI.EndGroup();
            GUI.matrix = previousMatrix;
        }

        private string WeaponStatus() => fps == null ? weapon.ActiveStrategyName : ammoText ?? "";

        private void DrawCombatOverlay(float scale)
        {
            float w = Screen.width / scale;
            float h = Screen.height / scale;
            float x = w * 0.5f;
            float y = h * 0.5f;
            if (playerHealth != null && playerHealth.IsAlive)
            {
                DrawReticle(x, y, 3f, new Color32(10, 14, 16, 210));
                DrawReticle(x, y, 1f, new Color32(237, 244, 237, 245));
            }

            float right = w - 246f;
            float bottom = h - 99f;
            Fill(new Rect(right, bottom, 230f, 82f), new Color32(14, 23, 28, 228));
            Fill(new Rect(right, bottom, 230f, 2f), new Color32(113, 220, 207, 255));
            GUI.Label(new Rect(right + 12f, bottom + 7f, 208f, 18f), "AMMO  /  FIRE MODE", section);
            GUI.Label(new Rect(right + 12f, bottom + 25f, 208f, 22f), weapon != null ? WeaponStatus() : "No weapon", text);
            GUI.Label(new Rect(right + 12f, bottom + 50f, 208f, 20f), poolText ?? "", text);

            Fill(new Rect(16f, bottom, 195f, 82f), new Color32(14, 23, 28, 228));
            GUI.Label(new Rect(26f, bottom + 5f, 170f, 19f), healthText ?? "", section);
            Fill(new Rect(28f, bottom + 28f, 170f, 4f), new Color32(63, 76, 78, 255));
            Fill(new Rect(28f, bottom + 28f, 170f * healthFraction, 4f), new Color32(113, 220, 207, 255));
            GUI.Label(new Rect(26f, bottom + 41f, 170f, 20f), "[Tab] Toggle Mouse", text);
            GUI.Label(new Rect(26f, bottom + 59f, 170f, 18f), "[E] PICK UP   [R] RELOAD", section);
        }

        private static void DrawReticle(float x, float y, float thickness, Color color)
        {
            float half = thickness * 0.5f;
            Fill(new Rect(x - 13f, y - half, 8f, thickness), color);
            Fill(new Rect(x + 5f, y - half, 8f, thickness), color);
            Fill(new Rect(x - half, y - 13f, thickness, 8f), color);
            Fill(new Rect(x - half, y + 5f, thickness, 8f), color);
            Fill(new Rect(x - half, y - half, thickness, thickness), color);
        }

        private static void Fill(Rect rect, Color color)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}

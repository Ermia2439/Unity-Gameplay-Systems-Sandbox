<p align="center">
  <strong>English</strong> &nbsp;|&nbsp; <a href="README.fa.md">فارسی</a>
</p>

# Gameplay Systems Sandbox — Tactical FPS Mission (Unity 6 URP)

A modular first-person tactical mission built in **Unity 6 (`6000.7.1f1`, URP)** focused on clean C# gameplay systems architecture: Finite State Machine AI, hit-zone and physics ragdoll recovery, Strategy-pattern weapon fire modes, object pooling, JSON save/load persistence, and an Arma 3-inspired tactical HUD implemented with **Unity UI Toolkit**.

> **Playable Build (Windows):** Download the latest standalone `.exe` from the [Releases](../../releases) tab.

## Screenshots

| Main Menu & Mission Briefing | Tactical HUD & Compound Combat |
| :---: | :---: |
| <img src="docs/screenshots/main-menu.png" alt="Main Menu" width="440" /> | <img src="docs/screenshots/gameplay.png" alt="Gameplay HUD" width="440" /> |

## Core Gameplay Systems

### Player Controller & Tactical Stances (`Sandbox.Core`)
- **3-State Posture System (`FPSPlayerController`)**: Smooth transitions between **Standing**, **Crouching (`X` / `C` / `Left Ctrl`)**, and **Prone (`Z`)** with dynamic `CharacterController` height/camera interpolation.
- **Headroom Clearance Check**: Zero-allocation `Physics.OverlapCapsuleNonAlloc` prevents standing up under low cover or ceilings.
- **Stance Modifiers**: Movement speed, footstep noise/cadence, weapon recoil, and crosshair spread scale realistically with posture.

### Combat, Weapons & Object Pooling (`Sandbox.Combat`)
- **Strategy Pattern Fire Modes (`IFireStrategy`)**: Runtime switching (`Q`) between `SingleShotStrategy` and 3-round `BurstFireStrategy` on a custom-rigged Glock 17 (`GlockVisualController`).
- **Magazine & Reserve Ammunition**: 12-round magazine with 9x19mm reserve tracking, dry-fire feedback, reload timing, and refillable 9mm ammo boxes.
- **Zero-GC Pooling**: Dedicated pools for projectiles (`ProjectilePool`), surface impact sparks (`HitSparkPool`), and barrel explosions (`ExplosionVfxPool`).
- **Explosive Hazards (`ExplosiveBarrel`)**: Radial blast damage, physics impulse, and chain reactions.

### AI, Perception & Ragdoll Recovery (`Sandbox.AI`)
- **Finite State Machine (`StateMachine`, `EnemyAIController`)**: Patrol, investigate, chase, and ranged combat states driven by `NavMeshAgent`.
- **Dual-Sense Perception (`AIPerception`, `NoiseEvent`)**: Line-of-sight vision cones with obstacle occlusion plus audio event propagation from gunshots and explosions.
- **Hit Zones & Ragdoll Physics (`EnemyHitZone`, `EnemyRagdollController`)**: Body-part multipliers (headshots, leg knockdowns) transitioning cleanly between Animator, physics ragdoll, and front/back stand-up recovery animations.

### Tactical Inventory & JSON Save System (`Sandbox.Inventory`, `Sandbox.SaveSystem`)
- **Data-Driven Items (`ItemData` ScriptableObjects)**: Categorized supplies (`Medical`, `Ammo`, `Keycard`, `Equipment`) with weight (`kg`), stack limits, and distinct 3D world pickups.
- **Loadout Management (`InventorySystem`)**: Carry-weight tracking, quick-heal (`H`), reserve ammo loading, item dropping, and mission-critical keycard protection.
- **Persistence (`SaveManager`, `ISaveable`)**: Serializes player transform, health, weapon ammo/reserve, inventory slots, door states, guard health, barrels, and mission stats to JSON.

### Tactical HUD & UI Toolkit (`Sandbox.UI`)
- Built with UXML/USS (`TacticalMissionUI`): top-center bearing compass, 3-bar stance indicator, remaining hostiles readout, dynamic stance-scaled reticle with headshot hitmarkers, and a split-column Arma 3-style loadout screen.

### Audio & Editor Tooling (`Sandbox.Core`, `Sandbox.Editor`)
- **Pooled Audio (`AudioManager`)**: Custom-mastered weapon, footstep, door, keycard, and explosion SFX with non-repeating randomized footsteps, 3D spatial attenuation, and dual-layer (3D + 2D shockwave) barrel explosions.
- **Procedural Compound Builder (`SandboxArenaBuilder`, `SandboxMissionBuilder`)**: Reconstructs the 56x50m multi-room tactical compound, 7 armed guards, 3 explosive barrels, 3D pickups, lighting, and `NavMeshData` via `Tools > Sandbox > Build Test Arena`.

## Controls

| Key | Action |
| :--- | :--- |
| `W A S D` | Move |
| `Left Shift` | Sprint (auto-stands from crouch) |
| `X` / `C` / `Left Ctrl` | Toggle Crouch |
| `Z` | Toggle Prone |
| `Space` | Jump / Stand up from crouch or prone |
| `Left Mouse` | Fire |
| `R` | Reload |
| `Q` | Cycle Fire Mode |
| `E` | Interact (Doors / Pickups) |
| `H` | Quick Heal |
| `Tab` / `I` | Tactical Loadout / Inventory |
| `Esc` | Pause / Settings / Save & Load |

## Project Structure

```text
Assets/_Project/
├── Animations/      # Animator controller & humanoid pistol/locomotion/stand-up clips
├── Audio/           # Weapon, footstep, door, keycard, and explosion SFX
├── DataAssets/      # ScriptableObject items, NavMeshData, InputActions, URP volumes
├── Materials/       # Arena concrete, tactical props, and character materials
├── Models/          # Custom Glock 17, metal door PBR assets, and character rigs
├── Prefabs/         # Pooled projectile, hit spark, explosion, and enemy prefabs
├── Scenes/          # GameplayArena.unity (main tactical mission)
└── Scripts/
    ├── AI/          # FSM, perception, hit zones, ragdoll, animation bridge
    ├── Combat/      # Weapon controller, fire strategies, pools, explosive barrels
    ├── Core/        # FPS controller, game flow, audio, health, doors, extraction
    ├── Editor/      # Automated arena/mission builder & ragdoll setup tools
    ├── Inventory/   # ScriptableObject items, weight-tracked inventory, pickups
    ├── SaveSystem/  # ISaveable JSON persistence & player save adapter
    └── UI/          # UI Toolkit UXML, USS, and tactical HUD controller
```

## Getting Started

1. Open the project in **Unity `6000.7.1f1`** (Universal Render Pipeline).
2. Open `Assets/_Project/Scenes/GameplayArena.unity`.
3. Press **Play** to run the mission (or use `Tools > Sandbox > Build Test Arena` to regenerate the compound and NavMesh).

## Authors & Co-Developers

Built as an equal collaborative project:

- **Ermia Jabbary** ([@Ermia2439](https://github.com/Ermia2439)) — Co-Developer | Unity Gameplay Programming, Systems Architecture, 3D Modeling & Technical Art
- **[@ilyaijn85](https://github.com/ilyaijn85)** — Co-Developer | Unity Gameplay & Systems Development, 3D Modeling & Assets, Sound Design & Audio Mastering

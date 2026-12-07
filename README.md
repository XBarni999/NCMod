# NCMod - Nuclear Option Trainer & Cockpit Physics

Latest release: **1.3.1** (2026-12-07), built against Nuclear Option **0.34.6**. See [CHANGELOG.md](CHANGELOG.md) and [Releases](https://github.com/XBarni999/NCMod/releases).

[![Game Version](https://img.shields.io/badge/Nuclear%20Option-v0.34.x-blue?style=flat-square)](https://store.steampowered.com/app/2168680/Nuclear_Option/)
[![BepInEx](https://img.shields.io/badge/BepInEx-5.x-green?style=flat-square)](https://github.com/BepInEx/BepInEx)

**NCMod** is an all-in-one quality-of-life, procedural cockpit physics, and in-game trainer mod for **Nuclear Option**.

It introduces immersive G-force head movement, aerodynamic turbulence shake, sonic boom cockpit impulses, HUD unclutter toggles, and host-only gameplay cheats (unlimited ammunition, fuel, rank & mission funds editing).

---

##  Features

### 1. Procedural Cockpit Physics & Head Movement
* **Calm acceleration and braking**: Longitudinal acceleration is excluded from head movement. The vanilla acceleration spring and jerk shake are suppressed while NCMod camera physics is enabled. Native damage, blast, collision and aerodynamic shake remain active.
* **Turn following**: Smooth, limited head rotation follows yaw and pitch without accumulating into the free-look pose.
* **G-Force Translation & Rotation**: Your pilot's view moves dynamically under positive/negative Gs, lateral slips, and pitch/roll rates without clipping outside the cockpit.
* **Turbulence & High-Speed Shake**: Native aerodynamic shake, a narrow transonic buffet band and high-G turns create subtle vibrations. Acceleration sampling uses physics time instead of render-frame time; engines are no longer scanned or polled for camera effects.
* **Sonic Boom Impulse**: Distinct physical jolt and enhanced sonic boom audio effect inside the cockpit when breaking Mach 1.

### 2. HUD & Marker Controls (Immersion Enhancements)
* **HUD Toggle (`F8`)**: Hide screen-space UI elements while keeping functional physical cockpit MFDs and instruments running.
* **Target Markers Toggle (`F9`)**: Hide 3D floating diamond target brackets for an authentic simulator visual experience.

### 3. Trainer & Cheats Menu (`Insert` / `F10`)
The dark, draggable panel has Flight, Camera / HUD and Funds / Rank tabs, a 640 x 520 px default size, scrolling for small screens, and a cursor that unlocks while the menu is open.

Drag the resize grip in its bottom-right corner to resize it; the chosen size is saved in the BepInEx config under `Menu.Width` / `Menu.Height`.

* **Air start**: Move your current aircraft vertically to **500, 1000, 2000 or 5000 metres above local ground / sea level**. Keeps your airframe and loadout; requires the local server host (including single-player). Choose a height under **On next aircraft spawn** to apply automatically after entering each new aircraft, or choose **Off** (default).
* **Airframe-aware speed**: Rotorcraft start at 40 m/s (144 km/h), propeller / propfan aircraft at 100 m/s (360 km/h), jets at 180 m/s (648 km/h). Fixed-wing speed is raised to at least 1.35 times the aircraft's takeoff / approach speed and capped at 80% of its design maximum. A ground start adds launch speed, enables ignition and releases the brakes. Airborne moves preserve velocity. Both retain aircraft attitude and landing gear position.

* **Unlimited Ammo**: Instant weapon replenish for your aircraft.
  Guns, missile launchers, and mounted weapons are refilled on the local aircraft.
* **Unlimited Fuel**: Lock internal and external fuel reserves.
* **Funds & Rank Adjuster**: Modify mission cash and pilot rank in real-time (requires the local server host (including single-player)).

---

##  Keybindings & Controls

| Key | Action | Description |
|---|---|---|
| **`Insert`** or **`F10`** | **Toggle Menu** | Opens/closes the Trainer GUI window |
| **`F8`** | **Toggle HUD** | Toggles screen-space HUD overlay |
| **`F9`** | **Toggle Target Markers** | Toggles floating target indicators |

*(All keys are fully customizable in `BepInEx/config/ua.ncmod.nuclearoption.trainer.cfg`)*.

---


## Host restriction and safer air starts (1.3.0)

The entire mod activates only while the local player is the server host. Single-player counts as hosting; joining another server as a client leaves the menu, shortcuts, camera effects, HUD changes and trainer patches inactive. Host controls affect the host's aircraft/account, not remote players. Losing authority restores HUD/cursor/camera state, cancels pending air starts and removes the mod's Harmony patches.

The damage feed, its controls and its damage/detachment hooks have been removed. Old DamageFeed config entries are ignored. Config writes are deferred until settings stop changing, avoiding disk writes on every slider movement.

The menu has larger text and controls, a Close button, separate scrolling per tab, a highlighted automatic-height selection, disabled teleport buttons when unavailable, independent shake adjustment and a camera reset button. Insert/F10 still opens the movable, resizable menu.

Air starts now run before the game's aerodynamic jobs sample the aircraft. Attached registered parts and connected aircraft rigidbodies receive the same vertical offset and, for a ground start, the same change in velocity. External/world-anchored connections block the operation. Interpolation is disabled across the jump, cached collision contact is excluded for one physics step, and joint break thresholds are saved, temporarily relaxed for three physics steps, then restored. Pilot and aircraft acceleration history is rebased; existing damage is not repaired. Normal weapon damage remains enabled, and normal collision/joint behavior resumes after the brief transition. Repeated teleports have a one-second cooldown.

### Validation

Release compilation against the installed 0.34.6 assemblies: zero warnings/errors. The compatibility tool resolves all 22 game targets across 10 patch classes and checks injected field/parameter names. It also checks that damage-feed types are absent.

```powershell
dotnet build Tests/Compatibility.csproj -c Release -p:GameDir="F:\path\to\Nuclear Option"
& ./Tests/bin/Release/net472/Compatibility.exe "F:\path\to\Nuclear Option" "./bin/Release/NCMod.NuclearOptionTrainer.dll"
```

These are build/metadata checks, not an in-game result. Flight stability, rendered menu layout and host/client transitions still need live testing. Test repeated air starts with loaded aircraft, swept wings and rotorcraft; verify wings, engines, landing gear and pilot health after the transition. A client joining another host must have no NCMod effects or working shortcuts.
##  Installation

1. Install **[BepInEx 5](https://github.com/BepInEx/BepInEx/releases)** into your Nuclear Option root folder.
2. Download `NCMod.NuclearOptionTrainer.dll` from the latest release.
3. Place `NCMod.NuclearOptionTrainer.dll` into your `Nuclear Option/BepInEx/plugins/` directory.
4. Launch Nuclear Option. Press **`Insert`** or **`F10`** in-flight to open the menu.

---

##  Configuration (`ua.ncmod.nuclearoption.trainer.cfg`)

| Category | Setting | Default | Description |
|---|---|---|---|
| **CockpitPhysics** | `PositionStrength` | `1.0` | Translation strength from acceleration and Gs |
| **CockpitPhysics** | `RotationStrength` | `1.0` | Head pitch/roll rotation under Gs |
| **CockpitPhysics** | `ShakeStrength` | `1.0` | Turbulence, buffet, and vibration amplitude |
| **CockpitPhysics** | `SonicBoomShakeStrength` | `1.0` | Cockpit impulse when passing Mach 1 |
| **CockpitPhysics** | `SonicBoomVolumeMultiplier` | `1.8` | Cockpit sonic boom volume scale |
| **AirStart** | `Altitude` | `0` | Automatic air-start height: 0 off; 500/1000/2000/5000 m |
| **Cheats** | `UnlimitedAmmo` | `false` | Unlimited ammunition |
| **Cheats** | `UnlimitedFuel` | `false` | Unlimited fuel |

---

##  Building from Source

```powershell
# Build mod with .NET SDK
dotnet build NCMod.csproj -c Release -p:GameDir="F:\path\to\Nuclear Option"
```

---

## СЂСџвЂњСљ Credits

Created by **XBarni999**.  
Developed for **Nuclear Option** by Shockfront Studios.

This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright (c) 2026 Shockfront Studios Pty Ltd. All rights reserved. Nuclear Option and Shockfront Studios are trademarks or registered trademarks of Shockfront Studios Pty Ltd. Original mod content and all other trademarks belong to their respective owners.

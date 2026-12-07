# Changelog

## 1.3.1 - 2026-12-07

- Translate the airframe vertically without changing attitude, angular velocity or landing gear. Preserve in-flight velocity and add a shared velocity offset for ground takeoff. Rebase acceleration to the actual cockpit and pilot rigidbodies.

## 1.3.0 - 2026-12-06

- Remove the damage feed, damage/detachment patches, event buffers, reflection-based damage attribution and overlay allocations.
- Activate the entire mod only for the local server host, including single-player. Clients have no active patches, menu, shortcuts or camera/HUD effects; authority loss restores state and cancels queued air starts.
- Move air starts before aerodynamic job sampling; include connected aircraft bodies, reject external/world anchors, preserve existing cruise speed where suitable, reset aircraft/pilot velocity history, and use the current sea-level datum.
- Clear cached collision contact for one physics step and temporarily relax saved joint thresholds for three steps. Restore original thresholds/interpolation, including on failure, shutdown and authority loss. Add a one-second teleport cooldown.
- Improve menu readability, Close button, independent tab scrolling, selected automatic-height controls, teleport availability, shake adjustment and camera reset.
- Defer configuration saves while sliders are moving and cache HUD reflection metadata.
- Make GameDir configurable and target the installed Nuclear Option 0.34.6 libraries by default.

Validation: Release build has zero warnings/errors. Compatibility check passes for 10 patch classes / 22 game targets and injected field/parameter names. Live flight, menu rendering and host/client transitions remain unverified.


## 1.2.0 - 2026-10-06

- Fix pilot death after air start by rebasing each living pilot's velocity history alongside the aircraft, preventing artificial lethal G-force damage from the speed discontinuity. Normal G-force damage remains active.
- Fix aircraft destruction during air starts: move all registered attached part bodies, including unparented jointed AeroParts, together before physics simulation. Clear interpolation across the jump and reject joints to external loads.
- Fix collapsed menu content; default to 640 x 520 px, support title-bar dragging and bottom-right resizing, and save the selected dimensions.
- Add a dark tabbed trainer menu with a scrollable body and automatic cursor handling.
- Add current-aircraft air starts at 500, 1000, 2000 and 5000 m above local terrain, plus an optional automatic preset for newly entered aircraft.
- Select starting airspeed by rotorcraft, propeller / propfan or jet class and aircraft takeoff, approach and maximum speed parameters.
- Remove camera translation and pitch from thrust / braking, suppress the vanilla acceleration spring and acceleration-derived jerk shake, and preserve native combat / aerodynamic shake.
- Add gentle turn following and transonic buffet; fix Mach 1 crossing detection and offset feedback into native free-look smoothing.
- Sample acceleration against physics time and remove per-frame engine polling and its component scan.

Validation: Release build against Nuclear Option 0.34.1 passes. Released after user flight testing and approval. Aircraft assembly and pilot velocity-history fixes are included.

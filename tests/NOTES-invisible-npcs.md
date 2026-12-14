# Invisible goons and cops (Siesta#43)

## Report

- Hours of co-op as host, about 50 mods, Siesta 1.3.3, Drip 0.1.0, Chassis, MiniMapPlus 1.1.5.
- Invisible cartel goons shot the player, cops were invisible at times.
- Clips: Drip paint lands on invisible shapes. Some look like an NPC capsule, two look like a car body.
- Log: no error near the clip times. The 519 NREs in `NPCScheduleManager.DisableSchedule` come from vanilla
  `SmokeCigarette.End` on an NPC without `NetworkedEquipper` (noise).
- Telemetry in the log alternates between normal culling and phases with nearly every NPC Full (full=167).

## Measured

- `tests/goon_wake_check.py`: pooled goons have their schedule off; goons walking their exit event are exempt
  (`building-transit`), goons in combat too. Attacking goons stayed visible with the 1.3.3 wake.
- `tests/camera_guard_check.py --old`: with a top-down camera tagged MainCamera ahead of the player camera,
  `Camera.main` is that camera and the 1.3.3 guard counts the whole town as on screen: 0 NPCs culled. This
  matches the full=167 phases in the tester log. It turns culling off; it does not hide anything.
- `tests/camera_guard_check.py`: the guard now looks through the player camera, culling stays on (52 culled),
  NPCs 45-85 m in view are drawn.
- `tests/lod_hide_show_check.py` is broken by the environment, not by Siesta: NPC bodies now sit under
  `NPCs/<region>/<name>` instead of `@Managers/@NPCs`, and the bridge returns at most 2000 objects.

## Still open

- No reproduction of an NPC that stays invisible in front of the player.
- Two clips look like an invisible car (vehicle side: vanilla `LandVehicle.SetVisible`, Chassis interior).
- `Show` after the game hid the NPC itself (despawned goon, deactivated cop) makes it visible again: opposite
  symptom, same gap.

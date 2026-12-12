# Invisible goons and cops (tester report, co-op host, Siesta 1.3.3)

Paused on 2026-12-12, resumes Monday. Branch `fix/wake-respects-behaviour`.

## Report

- Hours of co-op as host, about 50 mods, Siesta 1.3.3, Drip 0.1.0, Chassis, MiniMapPlus 1.1.5.
- Invisible cartel goons shot the player, cops were invisible at times.
- Clips: Drip paint lands on invisible shapes. Some look like an NPC capsule, two look like a car body.
- Log: 2980 x "already hidden ... left as it is" (expected, re-logged after each sleep), 519 x NRE in
  `NPCScheduleManager.DisableSchedule` from Siesta (vanilla `SmokeCigarette.End` on an NPC without
  `NetworkedEquipper`, noise only), no error near the clip times.

## Measured in mptest2 (debug build of this branch)

- Pooled goons have their schedule off. Siesta never pauses a schedule there.
- Goons walking their exit event are exempt from deep (`building-transit`), goons in combat too.
- An ambush with Siesta on (old wake) left attacking goons visible: no reproduction yet.

## Changes on the branch (built, not proved against the report)

- `LodLevers.RestoreDeep`: the wake leaves the schedule to the game while another behaviour (combat, flee)
  runs, and leaves awareness off indoors.
- `Exemptions`: an NPC hidden by the game (not by Siesta) stays out of deep.
- Debug commands: `siesta goons`, `siesta ambush [n] [dist] [0=no attack]`, `siesta goonattack`,
  `siesta oldwake on|off`.
- `tests/goon_wake_check.py`: needs a rework, goons from earlier runs stay spawned and the pool runs dry.

## Next candidates

1. On-screen guard uses `Camera.main`. The tester runs MiniMapPlus; the tester log shows cameras going from 1
   to 5 at load. If a minimap camera is tagged MainCamera, NPCs 40-88 m in front of the player stay hidden.
   Vanilla uses `PlayerSingleton<PlayerCamera>` for this. Reproduce with a second MainCamera, then switch.
2. Show after the game hid the NPC itself (despawned goon, deactivated cop): `Show` makes it visible again.
   Opposite symptom, but the same "restore only what is still ours" gap.
3. Invisible car shapes in two clips: vehicle side (vanilla `LandVehicle.SetVisible`, Chassis interior),
   not Siesta.

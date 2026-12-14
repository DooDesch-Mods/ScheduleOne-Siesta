# Changelog

All notable changes to Siesta are documented here. This project adheres to
[Semantic Versioning](https://semver.org/).

## [1.3.4] - 2026-12-14

### Fixed

- With a minimap mod installed, Siesta hid no NPCs at all and gave no FPS gain. It now checks what you see through
  your own view.
- An NPC woken while it fights or flees no longer starts its daily routine on top of that.

## [1.3.3] - 2026-11-23

### Fixed

- Phone contacts from other mods (Empire 2.0, Drug Pack) no longer show up as bodies behind the gas mart.

### Changed

- The GitHub release also carries the mod manager ZIP for import as a local mod.

## [1.3.2] - 2026-11-01

### Fixed

- The first night after starting the game with NPC packs logged an error. The memory cleanup from 1.3.1 caused it.

## [1.3.1] - 2026-11-01

### Fixed

- Reloading a save in one session adds about 5 to 15 MB of memory per load instead of about 150 MB. `FreeOldSceneMemory`
  switches this off.
- Log lines stop getting slower with every reload of a save: the game added more log handlers with each load and
  never removed them.

## [1.3.0] - 2026-10-21

### Added

- `ThrottleFarMovement` (on by default, host only): distant NPCs and NPCs stuck on a spot they cannot reach
  check their movement 5 times a second instead of every physics step.

### Fixed

- More NPCs Forked: 54-60 FPS instead of 2-11 on a test save. Its extra NPCs got stuck and re-planned their
  path on every physics step.
  - Right after loading a save it can still be slow for up to a minute.
- More NPCs Forked: its search for dealers and office boards froze the game for up to 6 s. Now it is a single
  pause of about a second.
- Distant NPCs pause their walk again on game version 0.4.7, which removed the pause Siesta 1.2.3 used.

## [1.2.3] - 2026-08-28

### Fixed

- Log spam and stutter gone: an NPC that failed to come back was retried every frame, 231 errors in
  ten seconds. It is reported once now.
- NPCs no longer freeze in place or stay invisible. An error while restoring one made Siesta forget
  what it had switched off, and it never switched it back on.
- Spinning the camera in a crowd used to restore every NPC coming back into view in the same frame.
  They now share the `BudgetPerFrame` limit (32).

## [1.2.2] - 2026-08-05

### Fixed

- NPCs added by other mods show up again. Siesta was hiding them in the fraction of a second before
  the game had finished spawning them, which made the spawn fail and lost the NPC for that session.
  Measured on a 177-NPC pack: every one of them was refused before, none are now. If you have been
  missing modded NPCs, this is the one to update for.

## [1.2.1] - 2026-08-05

### Fixed

- NPCs from Fannso's MoreNPCs work again. Siesta was switching off that mod's whole per-frame loop,
  which left Dominic, Silas and Thomas locked, their dialogue stale and their building setup
  unfinished. Only the one watcher that cannot run on a mismatched build is skipped now, and only
  after it has actually failed once.

### Removed

- The `MoreNpcsAutoCompat` setting is gone. The MoreNPCs handling no longer has a wrong case to opt
  out of. Delete the line from `UserData/MelonPreferences.cfg` if you want a tidy file; leaving it
  does nothing.

## [1.2.0] - 2026-08-01

### Fixed

- Works on Schedule I 0.4.6f11. Update S1API to 3.1.1 with it.

### Changed

- NPCs the game flagged as important are no longer exempt from culling. 0.4.6f11 deleted that flag
  and put nothing in its place. Police, dealers and employees on a job, customers waiting on a
  delivery, and anyone fleeing, fighting or talking are still exempt.

## [1.1.1] - 2026-07-22

### Fixed

- NPCs walking into a building are no longer deep-culled mid-approach. Pausing them there stranded
  groups at the door (visible as door clusters with big NPC packs) and re-ran the fragile building
  enter path on every wake. NPCs whose active schedule step is a stay-in-building event now keep
  simulating until they are inside; once inside, the existing in-building rule takes over.

## [1.1.0] - 2026-06-21

A correctness pass so NPCs feel like vanilla under heavy population (MoreNPCs), plus a real per-NPC saving.

### Fixed
- NPCs no longer freeze mid-action when they go far off-screen. Police (pursuit/patrol/checkpoint/sentry), and
  civilians who are fleeing, in combat, cowering, calling the police, or buying are now exempt from the deep cull, so
  they keep behaving. This fixes the "NPC stood frozen until I walked up / interacted" reports.
- Waking a culled NPC is now reliable: the navmesh agent is restored and re-seated before the schedule re-evaluates,
  so NPCs resume their action immediately instead of standing inert, and the "not on navmesh" log spam is gone.
- Cosmetic culling no longer freezes a roaming NPC mid-route (the host re-enables its nav agent after hiding it).
- NPC models no longer pop on inside a building or vehicle when restored.
- NPCs in a conversation, and NPCs indoors, are no longer deep-culled.
- A one-off wake failure no longer pins an NPC to Full for the whole session (it retries after a short backoff).

### Added
- Awareness throttle on deep-culled NPCs: their 10Hz vision sweep is paused (the same call the game makes when an NPC
  enters a building), recovering a real per-NPC cost. Local and multiplayer-safe.
- Instant promote pass: a far NPC that suddenly comes near or on-screen is restored the same frame, so fast turns in a
  dense (MoreNPCs) crowd no longer leave a visibly frozen or hidden NPC.
- Daily reconcile on the natural midnight rollover so distant culled NPCs are never left a day behind.

## [1.0.0] - 2026-06-20

Initial release.

### Added
- Distance/visibility LOD for all NPCs (base game + any NPC-adding mod) via the game NPC registry.
- Three tiers: Full, Cosmetic (renderer hidden, AI untouched), Deep (movement + schedule paused).
- Clean wake-up: schedule re-enable + `EnforceState` time catch-up, movement resume, NavMesh repair,
  then reveal - no T-pose, no off-NavMesh agents (failed wakes are kept Full for the session).
- Functionality-preservation exemptions: dealers/employees/customers mid-task, story/`IsImportant`,
  in-dialogue/in-vehicle/KO'd/panicking NPCs, and anyone near any player are never deep-culled.
- Multiplayer safety: cosmetic culling is local per-client; deep culling is host-authoritative only.
- Budgeted, allocation-free re-evaluation loop with distance hysteresis.
- `RestoreAll` before save / scene change / quit so NPCs are never persisted in a culled state.
- Configurable distances, tier toggles, on-screen guard and an optional FPS counter (MelonPreferences).
- Optional, opt-in compatibility shim for the CrossCompat/Mono *Fannso's MoreNPCs* build on standard
  IL2CPP (`MoreNpcsCompatShim`, default off).
- Debug build only: on-screen HUD, hotkeys (F6-F10) and a `siesta ...` dev-console bridge.

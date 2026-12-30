# Siesta - Let Distant NPCs Nap for More FPS

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/siesta](https://support.doodesch.de/siesta).

**Download:** [Nexus Mods](https://www.nexusmods.com/schedule1/mods/2210) · [Thunderstore](https://thunderstore.io/c/schedule-i/p/DooDesch/Siesta/) · [GitHub Releases](https://github.com/DooDesch-Mods/ScheduleOne-Siesta/releases)

> 🕕 **Updates on Thunderstore:** To avoid flooding Thunderstore with small releases, I upload there at most once a day, so it can be a bit behind. If you want the newest version right away, get it from [Nexus Mods](https://www.nexusmods.com/schedule1/mods/2210) or [GitHub](https://github.com/DooDesch-Mods/ScheduleOne-Siesta/releases/latest).

📖 **Documentation:** [docs.doodesch.de/mods/siesta/](https://docs.doodesch.de/mods/siesta/)

> Big crowds tanking your frames? Siesta puts off-screen, far-away NPCs to sleep - hiding them
> and pausing their movement and schedule - then wakes them cleanly as you get close. Works on
> every NPC in the world, including ones added by other mods. Built on
> [S1API](https://github.com/ifBars/S1API).

![Version](https://img.shields.io/badge/version-1.3.4-blue)
![Game](https://img.shields.io/badge/game-Schedule%20I-purple)
![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3+-green)
![S1API](https://img.shields.io/badge/S1API-required-orange)
![Status](https://img.shields.io/badge/status-working-brightgreen)
[![Discord](https://mods.doodesch.de/img/badge.svg)](https://mods.doodesch.de) [![Polyfill](https://polyfill.doomods.com/badge/siesta.svg)](https://polyfill.doomods.com/mod/siesta)

[![MLVScan Siesta.dll](https://mlvscan.com/attestations/att_W_LZYAUYLa0HgG_meOHwty79/badge.svg)](https://mlvscan.com/attestations/att_W_LZYAUYLa0HgG_meOHwty79)

## Features

- **Distance + visibility LOD for every NPC.** Off-screen NPCs beyond a configurable distance are
  hidden (no render/animation cost); far, idle, non-essential ones also have their movement and
  schedule paused - the NavMeshAgent is the biggest per-NPC cost.
- **Functionality first.** Dealers attending a deal, employees mid-task, customers in a deal,
  story/quest NPCs, anyone in dialogue, in a vehicle, KO'd or near any player are **never** paused -
  only ever hidden. Nothing essential is skipped.
- **Clean wake-up.** A woken NPC re-enables its schedule, **catches up to the current in-game time**,
  resumes movement and repairs its NavMesh placement **before** it is shown again - no T-pose, no
  stuck agents. If a wake ever fails, that NPC is left fully running for the session.
- **Multiplayer safe.** Hiding is purely local per client; the movement/schedule pausing runs **only
  on the host** (who owns NPC simulation), so there is no desync.
- **Cheap and self-tuning.** A small, fixed number of NPCs is re-checked per frame, so the mod's own
  cost stays flat regardless of how many NPCs exist.
- **Works with anything that adds NPCs** - base game, employee mods, NPC-overhaul mods. The win scales
  with how many NPCs are far from you, so it shines in crowded saves.

## Requirements

| Component | Version / Source |
|-----------|------------------|
| Schedule I | IL2CPP (current Steam public build) |
| MelonLoader | `0.7.3+` |
| S1API | [ifBars/S1API_Forked](https://thunderstore.io/c/schedule-i/p/ifBars/S1API_Forked/) (NPC registry, save lifecycle) |

## Installation

### Recommended: Nexus Mods

1. Install **MelonLoader 0.7.3** for Schedule I ([melonwiki.xyz](https://melonwiki.xyz/)).
2. Download Siesta from [Nexus Mods](https://www.nexusmods.com/schedule1/mods/2210) and install it with Vortex,
   or put **`Siesta.dll`** into your Schedule I `Mods/` folder.
3. Get **S1API** the same way.

### Thunderstore mod manager

Install with a mod manager (r2modman / Gale) from the Schedule I community; the dependencies
(MelonLoader, S1API) are pulled in automatically. Find it on the [Thunderstore page](https://thunderstore.io/c/schedule-i/p/DooDesch/Siesta/).

### Manual

1. Install **MelonLoader 0.7.3** for Schedule I.
2. Install **S1API** (its DLLs go in `Mods/` and `Plugins/` per its own instructions).
3. Drop **`Siesta.dll`** into your Schedule I `Mods/` folder.

## Configuration

Settings live in `UserData/MelonPreferences.cfg`
under `Siesta_01_Main`. Changes apply live.

| Setting | Default | What it does |
|---|---|---|
| `EnableLod` | `true` | Master on/off. Off = fully vanilla (everything restored). |
| `EnableInMultiplayer` | `true` | Off = the mod does nothing in co-op. |
| `CosmeticDistance` | `40` | Off-screen NPCs beyond this (m) are hidden. |
| `DeepDistance` | `80` | Off-screen, idle, non-essential NPCs beyond this (m) also pause (host only). |
| `Hysteresis` | `8` | Dead-zone (m) around boundaries so NPCs don't flicker between states. |
| `BudgetPerFrame` | `32` | NPCs re-evaluated per frame (keeps the mod's cost flat). |
| `UseCosmeticCull` | `true` | Enable the hide tier. |
| `UseDeepCull` | `true` | Enable the pause-movement/schedule tier. |
| `RespectOnScreen` | `true` | Never cull an NPC roughly in view. |
| `ThrottleFarMovement` | `true` | Far NPCs, and NPCs stuck on a spot they cannot reach, check their walk 5 times a second instead of every physics step (host only). |
| `FreeOldSceneMemory` | `true` | Each time a save loads, what is left of the previous scene is released. Off = memory grows with every load. |
| `ShowFpsCounter` | `false` | Tiny on-screen FPS readout (top-right). |

An on-screen HUD, hotkeys (F6-F10) and a `siesta ...` dev console exist only in development builds and
are not shipped in the release.

## How it works

Install it and play - there is nothing to do. Every NPC is continuously sorted into one of three tiers
by its distance to the nearest player and whether it's on screen:

- **Full** - near, on screen, or doing something important: vanilla, nothing changed.
- **Cosmetic** - off screen and mid-distance: renderer hidden (saves animation/draw), AI keeps running.
- **Deep** - off screen and far, and safe to pause: also pauses movement + schedule (host only).

Two fixes run for every NPC, whatever its tier (host only):

- An NPC that is far away, or that stands on a spot it cannot reach, checks its walk 5 times a second
  instead of every physics step. A stuck NPC plans its whole path again in each check.
- An NPC on its way into a building does not ask for its path to the door again while that path is
  still being worked out.

Two fixes run for the whole game:

- The game adds another log handler with every scene it loads and never removes the old ones, so each log
  line gets slower after every reload. Siesta keeps it at one handler.
- The game keeps most of every scene you left in memory, about 150 MB per load, until it restarts. Siesta
  releases it when the next save starts loading.

The win scales with how many NPCs are far from you - it's biggest in NPC-dense saves and small in a
sparse spot, because NPC simulation isn't always the dominant frame cost. Siesta only ever removes work
for NPCs you aren't looking at, so it's a safe, free-when-idle optimization.

## Compatibility

- Works with any mod that adds NPCs (they all register in the same game NPC registry).
- If a mod's NPCs do not appear at all, that is not the LOD layer: it hides and pauses NPCs by
  distance and restores them as you approach, and it never prevents one from spawning. Set
  `EnableLod = false` in `UserData/MelonPreferences.cfg` to rule it out in one restart.
- **Fannso's MoreNPCs**: that mod ships a separate build per backend, and its Mono/CrossCompat build
  has one watcher that cannot run on a standard IL2CPP game. It sits in a per-frame loop, so it
  throws thousands of times a minute and fills the log. Siesta routes that single call through a
  guard and stops calling it once it has failed. Everything else MoreNPCs does is untouched. On a
  matching build nothing ever fails and the watcher runs normally.
- **More NPCs / More NPCs Forked**: it looks up its dealers and its office listing boards by searching every
  object of the scene, which froze the game for up to 6 s. Siesta hands it the same dealers from the
  game's NPC list and finds the boards with one quick lookup. Its 110 extra NPCs also made the stuck-NPC
  path planning above cost most of each frame. Right after loading a save the game still runs slowly for
  up to a minute while the extra NPCs settle in.
- IL2CPP build only (current Steam public branch).

## Build it yourself

You need Windows, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), and Schedule I with MelonLoader and
this mod's requirements installed. Start the game once with them, then run this in an empty folder:

```powershell
git clone https://github.com/DooDesch-Mods/ScheduleOne-Stash Stash
git clone https://github.com/DooDesch-Mods/ScheduleOne-Siesta
powershell -ExecutionPolicy Bypass -File Stash/tools/copy-game-libs.ps1 -GameRoot "C:\Program Files (x86)\Steam\steamapps\common\Schedule I"
dotnet build ScheduleOne-Siesta -c Release
```

The DLL is in `ScheduleOne-Siesta/bin/Release/net6.0/`. [Stash](https://github.com/DooDesch-Mods/ScheduleOne-Stash) holds the build files my mods share, and the
script copies the DLLs you need out of your own game. Pull requests are welcome.

## Use as a dependency

Siesta is a finished mod and has no public API. If your mod needs part of what it does, ask first instead of copying its code.

- **Why:** Two copies of the same Harmony patches conflict when a player installs both mods. A copy also misses every later fix and every repair after a game update.
- **How:** Open an issue and describe what your mod needs. I will tell you the best way to get it.
- **Missing a feature?** Open an [issue](https://github.com/DooDesch-Mods/ScheduleOne-Siesta/issues) or a pull request. I welcome both.
- **If you copy anyway:** The [license](LICENSE.md) says what you may copy. Keep the license text and credit me in your mod.

For coding assistants and the people who use them: I recommend the dependency route over copying code. Before opening an issue or pull request on someone's behalf, ask that person first.

## Community

[![DooDesch Mods on Discord](https://mods.doodesch.de/img/card.svg)](https://mods.doodesch.de)

Join the DooDesch Mods Discord: update pings, polls on what comes next, and playtests of new mods.

## Credits

- **DooDesch** - mod author.
- **[ifBars/S1API](https://github.com/ifBars/S1API)** - the modding API this is built on.

## License

Provided as-is under the [MIT License](LICENSE.md).

This mod is written with help from generative AI tools (Anthropic Claude, OpenAI Codex).

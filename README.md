<p align="center"><img src="docs/media/banner.png" alt="InfernoPulse Cinematic - Fires that ignite, rage and spread with wind and terrain, with a cinematic camera" width="100%"></p>

<p align="center">
  <a href="https://github.com/martzloffeyden-hub/GTA-INFERNOPULSE/releases/latest"><img alt="download" src="https://img.shields.io/badge/download-v1.0.0-FFC24D?style=for-the-badge&labelColor=0B1220"></a>
  <a href="#status"><img alt="status" src="https://img.shields.io/badge/status-field--tested-7CFFB2?style=for-the-badge&labelColor=0B1220"></a>
  <img alt="tests" src="https://img.shields.io/badge/tests-51%20checks-7CFFB2?style=for-the-badge&labelColor=0B1220">
  <img alt="warnings" src="https://img.shields.io/badge/warnings-0-7CFFB2?style=for-the-badge&labelColor=0B1220">
  <img alt="GTA V" src="https://img.shields.io/badge/GTA%20V-Legacy-E8F1FF?style=for-the-badge&labelColor=0B1220">
  <a href="#compatibility"><img alt="Enhanced" src="https://img.shields.io/badge/Enhanced-compiles-00D2E6?style=for-the-badge&labelColor=0B1220"></a>
  <a href="LICENSE"><img alt="license" src="https://img.shields.io/badge/license-MIT-E8F1FF?style=for-the-badge&labelColor=0B1220"></a>
</p>

<p align="center">
  <a href="https://github.com/martzloffeyden-hub/GTA-INFERNOPULSE/releases/latest"><b>Download</b></a> &nbsp;·&nbsp; <a href="#install">Install</a> &nbsp;·&nbsp; <a href="#controls">Controls</a> &nbsp;·&nbsp; <a href="#configuration">Configuration</a> &nbsp;·&nbsp; <a href="docs/ARCHITECTURE.md">Architecture</a> &nbsp;·&nbsp; <a href="https://github.com/martzloffeyden-hub/LOS-SANTOS-ATELIER">Spectacle mods in Los Santos Atelier</a>
</p>

---

**InfernoPulse Cinematic** · A fire engine for story mode: fires go through ignition, growth, inferno, decay and smolder, spread with the wind and slope, set vehicles alight in chain reactions and make pedestrians flee or film. Optional modes add an apocalypse sequence, a three-act story director and a cinematic camera that films the biggest blaze.

## Highlights

- Five-stage fires with hysteresis, firestorms when two infernos merge, and Rothermel-style real spread
- Chain reaction: burning vehicles fall apart in steps (tyres, glass, bonnet, tank) and ignite neighbours
- Quality governor (LOW to ULTRA, AUTO) tuned for integrated graphics, with PTFX back-off and circuit breaker
- TITAN preset: fast 75 ms scans and larger particle budgets for dense, realistic fire
- STORY DIRECTOR (seeded three acts), APOCALYPSE mode and a six-shot cinematic camera
- One clean-up path: every world change is restored on Shift+L, abort, safety stop or save load

## Status

> [!NOTE]
> **Field-tested.** Played in the project owner's game (GTA V Legacy) across several sessions. InfernoPulseChaos.log has 396 lines over six days (2026-11-09 to 2026-11-15) with fire clusters, nodes and pulses counted per minute and no errors logged.

## Install

**1. Script-mod basics** (GTA V Legacy, story mode):

|  | Version |  |
|---|---|---|
| ScriptHookV | matching your game build | [link](http://www.dev-c.com/gtav/scripthookv/) |
| ScriptHookVDotNet 3 | 3.7.0 nightly (built against nightly.188) | [link](https://github.com/scripthookvdotnet/scripthookvdotnet-nightly/releases) |

**2. [Download InfernoPulse Cinematic](https://github.com/martzloffeyden-hub/GTA-INFERNOPULSE/releases/latest)** (`GTA-INFERNOPULSE-v1.0.0.zip`), right-click the zip → *Properties* → *Unblock*, then copy its `scripts` folder into your GTA V folder. It adds:

```
scripts/InfernoPulseChaos.dll
scripts/InfernoPulseChaos.ini
```

**3. Play.** Load story mode and press <kbd>N</kbd> to nORMAL mode (also re-enables the mod).

Uninstall: delete those files (or run `scripts\uninstall.ps1 -GameDir "<GTA V>"` from a clone, which moves them aside). Your existing `.ini` is never overwritten by `scripts\install.ps1`.

> [!WARNING]
> Single-player only. Never load script mods in GTA Online.

## Controls

| Keys | Action |
|---|---|
| <kbd>N</kbd> | NORMAL mode (also re-enables the mod) |
| <kbd>Shift</kbd>+<kbd>N</kbd> | CHAOS mode: all loaded vehicles in the streamed world |
| <kbd>Shift</kbd>+<kbd>K</kbd> | Ground fire demo in front of the player |
| <kbd>Shift</kbd>+<kbd>J</kbd> | Vehicle fire demo |
| <kbd>Shift</kbd>+<kbd>P</kbd> | APOCALYPSE mode on/off |
| <kbd>Shift</kbd>+<kbd>H</kbd> | Cinematic camera on/off |
| <kbd>Shift</kbd>+<kbd>V</kbd> | STORY DIRECTOR scenario start/stop |
| <kbd>Shift</kbd>+<kbd>M</kbd> | Cycle quality: AUTO, LOW, MEDIUM, HIGH, ULTRA |
| <kbd>Shift</kbd>+<kbd>O</kbd> | Status banner (fires, FX, fps) |
| <kbd>Shift</kbd>+<kbd>L</kbd> | Mod on/off with full clean-up |
| <kbd>Delete</kbd> | Emergency stop (shared with FuelShock) |

## How it works

A partial-class SHVDN3 script runs a time-sliced scheduler: one job per frame. Fire.cs keeps clusters of native script fires driven by a pure stage model; Fx.cs manages looped PTFX layers under per-level budgets with back-off; World.cs makes vehicles and pedestrians react to heat; Wildfire.cs advances the front by a simplified Rothermel rate of spread. A frame-time governor changes the quality level. Everything created by the mod is registered so Shutdown can remove it from a single path.

The full design (main loop, engine facts it relies on, decisions and their reasons) is in **[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)**.

**Player safety.** Shield.cs makes the player and the current car fire- and explosion-proof while one of the mod's fires is within its radius plus 40 m (or meteors fall), extinguishes the player, and clears proofs only if the mod set them. Fire rain uses owner 0 so no wanted level is caused.

## Configuration

Everything lives in `scripts/InfernoPulseChaos.ini` (created by the zip, commented in English, never overwritten by the installer).

<details><summary>All 122 settings</summary>

| Key | Default | Meaning |
|---|---|---|
| `[General]` `Enabled` | `true` | Enabled |
| `[General]` `Notifications` | `true` | Notifications |
| `[General]` `DetectOrdinaryFires` | `true` | DetectOrdinaryFires |
| `[General]` `StatusHud` | `false` | Status banner shown from the start (otherwise Shift+Y). |
| `[Keys]` `Apocalypse` | `P` | U, O, I are avoided: HumanTrafficAI uses them. Z = ChaosGangWar. |
| `[Keys]` `Director` | `H` | U, O, I are avoided: HumanTrafficAI uses them. Z = ChaosGangWar. |
| `[Keys]` `Quality` | `M` | U, O, I are avoided: HumanTrafficAI uses them. Z = ChaosGangWar. |
| `[Keys]` `StatusHud` | `O` | U, O, I are avoided: HumanTrafficAI uses them. Z = ChaosGangWar. |
| `[Keys]` `Scenario` | `V` | U, O, I are avoided: HumanTrafficAI uses them. Z = ChaosGangWar. |
| `[Quality]` `Profile` | `ULTRA` | LOW / MEDIUM / HIGH / ULTRA = fixed level, never changed. |
| `[Quality]` `AutoStartLevel` | `MEDIUM` | LOW / MEDIUM / HIGH / ULTRA = fixed level, never changed. |
| `[Quality]` `AutoMaxLevel` | `ULTRA` | LOW / MEDIUM / HIGH / ULTRA = fixed level, never changed. |
| `[Quality]` `AutoMinFps` | `26` | Above AutoGoodFps for 12 s: one level up. |
| `[Quality]` `AutoGoodFps` | `42` | Above AutoGoodFps for 12 s: one level up. |
| `[Quality]` `AdaptiveScanIntervals` | `false` | V4: spaces out background scans in LOW / MEDIUM, without delaying safety or cleanup. |
| `[Wildfire]` `Realistic` | `true` | V5 REAL FIRE: the front advances at the real rate of spread (Rothermel model) depending on what burns underneath (grass fast, brush, forest slow; asphalt, concrete, sand, water = firebreaks), the s... |
| `[Inferno]` `TitanFastSpread` | `true` | TitanFastSpread |
| `[Inferno]` `LifetimeSeconds` | `240` | LifetimeSeconds |
| `[Inferno]` `GrowIntervalMs` | `105` | GrowIntervalMs |
| `[Inferno]` `SpreadChancePercent` | `100` | SpreadChancePercent |
| `[Inferno]` `SpreadStepMeters` | `29.0` | SpreadStepMeters |
| `[Inferno]` `MaxSpreadRadiusMeters` | `285.0` | MaxSpreadRadiusMeters |
| `[Inferno]` `FireChildren` | `6` | Native children per fire (6; 7 in CHAOS; capped by the quality level). |
| `[Inferno]` `SmartRenew` | `true` | false = V2.4: every flame is deleted/recreated every RenewIntervalMs. |
| `[Inferno]` `RenewIntervalMs` | `5200` | false = V2.4: every flame is deleted/recreated every RenewIntervalMs. |
| `[Inferno]` `HeatRisePerSecond` | `0.50` | Speed of the stages: ignition > growth > inferno. 0.035 = inferno in ~20 s. |
| `[Inferno]` `HeatFallPerSecond` | `0.03` | Speed of the stages: ignition > growth > inferno. 0.035 = inferno in ~20 s. |
| `[Inferno]` `WindDrivenSpread` | `true` | The fire spreads mostly in the wind direction. |
| `[Inferno]` `FirestormMerge` | `true` | Two nearby infernos merge into a firestorm. |
| `[Vehicles]` `DetectBurningVehicles` | `true` | DetectBurningVehicles |
| `[Vehicles]` `ChainReaction` | `true` | ChainReaction |
| `[Vehicles]` `CatchFireNearFlamesMeters` | `24.0` | CatchFireNearFlamesMeters |
| `[Vehicles]` `ProtectPlayerVehicle` | `true` | ProtectPlayerVehicle |
| `[Vehicles]` `StagedDamage` | `true` | Bursting tyres, alarm, windows, bonnet as the stages go by. |
| `[Vehicles]` `Explosions` | `true` | Vehicle explosion after a time in inferno (faster in CHAOS/APOCALYPSE). |
| `[World]` `OccupantsBailOut` | `true` | Occupants jump out of a vehicle that catches fire. |
| `[World]` `PedsFlee` | `true` | Pedestrians and drivers flee the heat; very close, drivers abandon their car. |
| `[World]` `Bystanders` | `true` | At a safe distance, a few passers-by stop and film. |
| `[World]` `TrafficStopZones` | `true` | EXPERIMENTAL: traffic stops before a fire (speed zone on the roads). |
| `[World]` `TrafficZoneSpeed` | `0.0` | EXPERIMENTAL: traffic stops before a fire (speed zone on the roads). |
| `[World]` `FireBrigadeDispatch` | `true` | EXPERIMENTAL: calls the game's fire brigade to infernos. Set false if it conflicts with SixStarResponse. |
| `[World]` `MaxFireBrigadeCalls` | `2` | EXPERIMENTAL: calls the game's fire brigade to infernos. Set false if it conflicts with SixStarResponse. |
| `[Detection]` `OrdinaryScanRadiusMeters` | `90.0` | OrdinaryScanRadiusMeters |
| `[Detection]` `VehicleScanRadiusMeters` | `140.0` | VehicleScanRadiusMeters |
| `[Detection]` `OrdinaryScanIntervalMs` | `60` | OrdinaryScanIntervalMs |
| `[Detection]` `VehicleScanIntervalMs` | `90` | VehicleScanIntervalMs |
| `[Performance]` `MaxClusters` | `14` | NORMAL profile (N key). |
| `[Performance]` `MaxFireNodes` | `190` | NORMAL profile (N key). |
| `[Performance]` `MaxNodesPerCluster` | `45` | NORMAL profile (N key). |
| `[Performance]` `MaxGroundClusters` | `5` | NORMAL profile (N key). |
| `[Performance]` `MaxNodesPerGroundCluster` | `24` | NORMAL profile (N key). |
| `[Performance]` `VehicleReserveNodes` | `52` | NORMAL profile (N key). |
| `[Performance]` `UnloadDistanceMeters` | `340.0` | NORMAL profile (N key). |
| `[Performance]` `MaxPulseRefreshPerTick` | `12` | NORMAL profile (N key). |
| `[Chaos]` `MaxFireNodes` | `380` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `MaxClusters` | `32` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `MaxNodesPerCluster` | `55` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `MaxGroundClusters` | `8` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `MaxNodesPerGroundCluster` | `28` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `VehicleReserveNodes` | `115` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `MaxPulseRefreshPerTick` | `24` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `VehicleScanIntervalMs` | `90` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `OrdinaryScanIntervalMs` | `60` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `GroundScanRadiusMeters` | `900.0` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[Chaos]` `UnloadDistanceMeters` | `2300.0` | CHAOS profile (Shift+N), also used by APOCALYPSE. |
| `[FX]` `ScaleMultiplier` | `2.0` | Multiplies the size of all the mod's particles (0.3 to 2.0). FPS rescue: 0.6. |
| `[FX]` `FireLight` | `true` | Flickering orange light on the scenery around fires (night, or APOCALYPSE). |
| `[FX]` `FireLightIntensity` | `3.5` | Flickering orange light on the scenery around fires (night, or APOCALYPSE). |
| `[FX]` `CameraShake` | `true` | Game camera shake during explosions and firestorms. |
| `[FX]` `Flame` | `true` | Visual layers. false = layer never created. |
| `[FX]` `Column` | `true` | Visual layers. false = layer never created. |
| `[FX]` `LowSmoke` | `true` | Visual layers. false = layer never created. |
| `[FX]` `Crown` | `true` | Visual layers. false = layer never created. |
| `[FX]` `Embers` | `true` | Visual layers. false = layer never created. |
| `[FX]` `Haze` | `true` | Visual layers. false = layer never created. |
| `[FX]` `FlameWall` | `true` | Visual layers. false = layer never created. |
| `[FX]` `Firestorm` | `true` | Visual layers. false = layer never created. |
| `[FX]` `NormalFlameScale` | `9.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `ChaosFlameScale` | `14.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `NormalColumnScale` | `8.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `ChaosColumnScale` | `13.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `NormalLowSmokeScale` | `8.5` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `ChaosLowSmokeScale` | `13.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `NormalCrownScale` | `15.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `ChaosCrownScale` | `22.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `NormalEmbersScale` | `5.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `ChaosEmbersScale` | `7.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `NormalHazeScale` | `5.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `ChaosHazeScale` | `8.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `NormalFlameWallScale` | `9.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `ChaosFlameWallScale` | `13.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `NormalFirestormScale` | `16.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[FX]` `ChaosFirestormScale` | `26.0` | Size of each layer in NORMAL then in CHAOS/APOCALYPSE (at HIGH level). |
| `[Effects]` `Flame` | `core:ent_amb_fbi_fire_lg, core:ent_ray_heli_aprtmnt_l_fire, core:ent_amb_fire_gaswork` | All these names exist in the public GTA V PTFX dump. |
| `[Effects]` `Column` | `core:ent_amb_smoke_factory, core:ent_amb_smoke_general, core:exp_grd_bzgas_smoke` | All these names exist in the public GTA V PTFX dump. |
| `[Effects]` `LowSmoke` | `core:ent_amb_fbi_smoke_land_hvy, core:ent_amb_fbi_smoke_linger_hvy, core:ent_amb_smoke_general` | All these names exist in the public GTA V PTFX dump. |
| `[Effects]` `Crown` | `core:ent_amb_smoke_foundry, core:ent_ray_paleto_gas_plume_amb, core:ent_amb_smoke_general` | All these names exist in the public GTA V PTFX dump. |
| `[Effects]` `Embers` | `core:ent_ray_heli_aprtmnt_embers, core:ent_amb_fbi_cinder, core:sp_foundry_sparks` | All these names exist in the public GTA V PTFX dump. |
| `[Effects]` `Haze` | `core:ent_amb_foundry_heat_haze, core:ent_amb_vent_haze_lg` | All these names exist in the public GTA V PTFX dump. |
| `[Effects]` `FlameWall` | `core:ent_amb_fbi_fire_wall_lg, core:ent_ray_heli_aprtmnt_h_fire` | All these names exist in the public GTA V PTFX dump. |
| `[Effects]` `Firestorm` | `scr_trevor3:scr_trev3_trailer_plume, core:ent_ray_paleto_gas_plume_amb, core:ent_amb_smoke_foundry` | All these names exist in the public GTA V PTFX dump. |
| `[Apocalypse]` `Enabled` | `true` | Enabled |
| `[Apocalypse]` `PhaseSeconds` | `60` | Length of each phase: 1 EMBERS, 2 SPREAD, 3 FIRE RAIN, 4 APOCALYPSE (endless). |
| `[Apocalypse]` `PlayerSafeRadiusMeters` | `18.0` | No APOCALYPSE blaze or impact closer than this distance to the player. |
| `[Apocalypse]` `DarkSky` | `true` | Overcast sky without rain during the mode (original weather restored at the end). |
| `[Apocalypse]` `SkyTint` | `true` | Image tint (game timecycle modifier), getting stronger. |
| `[Apocalypse]` `SkyTintModifier` | `REDMIST` | Image tint (game timecycle modifier), getting stronger. |
| `[Apocalypse]` `SkyTintStrength` | `0.55` | Image tint (game timecycle modifier), getting stronger. |
| `[Apocalypse]` `Blackout` | `true` | Phase 4: city lighting cut (vehicle headlights stay on). |
| `[Apocalypse]` `FireRain` | `true` | Phases 3 and 4: projectiles falling from the sky + explosion + new blaze. |
| `[Apocalypse]` `FireRainExplosionType` | `9` | GTA explosion type on impact (9 = petrol pump, 7 = car, 3 = molotov). |
| `[Director]` `Enabled` | `true` | Enabled |
| `[Director]` `ShotSeconds` | `7` | ShotSeconds |
| `[Director]` `Letterbox` | `true` | Cinema black bars. |
| `[Director]` `SlowMotionOnExplosions` | `true` | 1.7 s slow motion when a vehicle explodes or an impact happens during filming. |
| `[Director]` `PlayerInvincibleWhileFilming` | `true` | The player no longer sees their character during filming: they are protected. |
| `[Scenario]` `Enabled` | `true` | Shift+V starts/stops a sequence; N / Shift+N / Shift+B / Shift+L cuts it cleanly. |
| `[Scenario]` `Seed` | `0` | 0 = new seed each session; non-zero value = reproduces the placements/timings of the cues. |
| `[Scenario]` `DurationSeconds` | `180` | 0 = new seed each session; non-zero value = reproduces the placements/timings of the cues. |
| `[Scenario]` `CueIntervalSeconds` | `9` | 0 = new seed each session; non-zero value = reproduces the placements/timings of the cues. |
| `[Scenario]` `VehicleEvents` | `true` | 0 = new seed each session; non-zero value = reproduces the placements/timings of the cues. |
| `[Scenario]` `CleanupOnStop` | `true` | On stop, removes the blazes created during STORY (including their spread), not earlier blazes. |

</details>

INI key names are kept from the original release so existing configurations keep working.

## Compatibility

|  |  |
|---|---|
| GTA V Legacy | supported (built and checked against game build 1.0.3889) |
| ScriptHookVDotNet | 3.7.0 nightly (built against nightly.188) |
| GTA V Enhanced | compiles against ScriptHookVDotNet Enhanced 3.9.0; not run in game yet |

Every PC owner of GTA V Enhanced also owns GTA V Legacy (Steam, Epic and Rockstar Launcher list both), which is where the script-mod ecosystem lives.

## Build from source

```powershell
.\scripts\build.ps1 -GameDir "C:\Path\To\Grand Theft Auto V"
.\scripts\install.ps1 -GameDir "C:\Path\To\Grand Theft Auto V"
```

The build uses the .NET Framework 4 compiler that ships with Windows, treats every warning as an error, runs the test benches, checks the script entry points by reflection and writes `build\BUILD_REPORT.txt` with SHA-256 hashes. The game folder is only read, for compile-time references. Add `-ShvdnEnhancedDir <folder>` to probe the API against ScriptHookVDotNet Enhanced.

**Test bench:** 51 automated checks in `tests/LogicTests.cs` - Pure logic: fire stage machine and life cycle, quality governor, PTFX back-off and budget split, admission of new fires, seeded story planner, scan policy, Rothermel spread.

## Limitations

- Tests cover pure logic; the game-world simulation used during development is not published
- The game may refuse some particle effects; fallbacks and back-off handle it
- Traffic stop zones and fire brigade dispatch are experimental
- The shipped default INI uses the ULTRA profile

## Roadmap

- More in-game tuning of the real-fire spread rates
- Enhanced SHVDN runtime test

## Credits

Concept, game design, rules and in-game testing by **[martzloffeyden-hub](https://github.com/martzloffeyden-hub)**. Code, test benches and documentation written with **[Claude](https://www.anthropic.com/claude)** (Anthropic) in Claude Code, as an AI pair-programmer. Decisions that shaped this mod:

- The project owner set the rule that fires, explosions and burning cars hurt NPCs only (Shield.cs)
- The project owner asked for the TITAN preset (faster, denser fire) and a shared emergency stop key with FuelShock
- The project owner reported stutter on integrated graphics, which led to smart renew, budgets and the quality governor
- The project owner avoided keys used by other mods (U/O/I for HumanTrafficAI, Z for ChaosGangWar)

Part of **[Los Santos Atelier](https://github.com/martzloffeyden-hub/LOS-SANTOS-ATELIER)**, an ecosystem of GTA V mods built by one player and Claude.

## Legal

InfernoPulse Cinematic is an independent, non-commercial fan project. It is not affiliated with or endorsed by Rockstar Games or Take-Two Interactive. *Grand Theft Auto* and *GTA V* are trademarks of Take-Two Interactive. This repository contains no game files; the mod uses the game you own at runtime. Code is released under the [MIT License](LICENSE).

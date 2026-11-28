# InfernoPulse Cinematic - architecture

## The problem

GTA V fires are single native flames that go out quickly and look the same everywhere. InfernoPulse builds a fire
engine on top of the native fire and particle (PTFX) systems: fires that ignite, grow, rage, decay and smolder,
spread with the wind and the terrain, set vehicles alight, make pedestrians flee or film, and can be filmed by an
optional cinematic camera. It must do this on a laptop with integrated graphics, so almost every design decision is
about budgets and clean-up.

The assembly keeps the historical name `InfernoPulseChaos` (script class `InfernoPulseChaos`, partial class split
over several files).

## Files

| File | Role |
| --- | --- |
| `src/Core.cs` | Configuration, time-sliced scheduler, hotkeys, logging, HUD banner, single clean-up path (`Shutdown`) |
| `src/Fire.cs` | Fire clusters of native script fires with five stages; the only place that creates a native fire (`StartFlame`) |
| `src/Fx.cs` | Looped particle layers and fire light; the only place that creates a looped PTFX (`FxStart`), circuit breaker |
| `src/World.cs` | World reactions: burning vehicles, chain reaction, staged destruction, pedestrians, traffic stop zones, fire brigade |
| `src/Apocalypse.cs` | Four-phase escalation (embers, spread, fire rain, apocalypse) |
| `src/Director.cs` | Optional cinematic camera: six shot types, cuts, wall avoidance, slow motion on explosions |
| `src/Scene.cs` | STORY DIRECTOR: seeded three-act scenario |
| `src/Wildfire.cs`, `src/WildfireGame.cs` | "Real fire" spread, a simplified Rothermel model (pure logic + game glue) |
| `src/Logic.cs` | Pure decision logic with no GTA types: stage machine, quality governor, PTFX back-off, admission, scenario planner |
| `src/Shield.cs` | NPC-only protection |
| `tests/LogicTests.cs` | Test bench for `Logic.cs` and `Wildfire.cs` |

## Main loop

The V2.4 design did everything in one 250 ms tick. V3 onward runs every frame but executes at most one job per
frame from a scheduler (fire stages, FX, vehicle scan, pedestrian reactions, statistics, scans). Per frame only
cheap work happens (light drawing, camera). A quality governor (`QualityGovernor` in `Logic.cs`) measures frame
times and moves between LOW / MEDIUM / HIGH / ULTRA: below `AutoMinFps` for 2.5 s (or 4 freezes over 140 ms in 6 s)
it goes down, above `AutoGoodFps` for 12 s it goes up, and a failed upgrade lengthens the delay before the next try.
All caps (looped particles, native fires, simultaneous blazes, children per fire, lights) come from tables indexed
by the level.

## Key design decisions

- **Stages with hysteresis.** A fire moves ignition, growth, inferno, decay, smolder by heat bands with hysteresis, so
  a fire sitting on a threshold does not flap. Heat drives spread, particle layers and what the fire ignites.
- **Smart renew.** V2.4 deleted and recreated every native fire on a timer (41,707 recreations in one session,
  the main stutter source, according to the project's own measurements). V3 asks the game whether a flame still
  burns and relights only dead ones (`SmartRenew`; `false` restores the old behaviour).
- **Refuse rather than evict.** A new fire never evicts a living one, except an old fire that is much farther away.
  A burned-out fire hands its slot to a new one, which lets a fire front travel along a street.
- **PTFX back-off and circuit breaker.** A refused effect is retried at 1.5, 3, 6, 12, 24 then 30 s and moves to the
  next fallback name; a refusal right next to the camera means the particle system is saturated and pauses creation.
- **Single creation points.** Native fires only in `StartFlame`, looped PTFX only in `FxStart`; the loop registry
  `fxLive` lets `Shutdown` stop everything even if the clusters are in a bad state.
- **One clean-up path.** Shift+L, script abort, the safety stop after repeated errors, a save-game reload and the
  shared emergency key all end in the same `Shutdown`, which undoes the 12 world changes (weather, time scale, camera,
  lights, traffic zones, fire brigade...). A game time that jumps backwards means a save was loaded: handles are
  forgotten, never stopped, because the numbers may belong to something else.
- **Subsystem isolation.** An error inside one module disables that module after repeated failures; a broken engine
  cleans up and stops.
- **Real fire (V5).** The front advances at a Rothermel-style rate of spread by surface material, slope, wind, rain
  and night; roads, concrete, rock, sand and water are firebreaks; strong wind throws embers up to 300 m. The
  apocalypse mode then drops embers instead of meteors. Set `false` in the ini for the old cinematic spread.
- **TITAN preset.** `TitanFastSpread` (the `titanFast` flag) is the realism/speed tier: 75 ms scans, larger FX
  budgets (x2.0, x2.7 in intense modes), more native children and fast heat growth.

## TITAN lineage

The project went through InfernoPulse V1, Chaos V2 to V2.3, Cinematic V2.4, V3.0, V4.0 (Story Director) and a V4.1/V4.2
"TITAN PRESET" with a shared emergency stop (Delete) with FuelShock, then the V5 "real fire" refactoring. Dates are
in `facts.json`.

## Player safety

The project owner's rule: nothing the mod does can kill the player. `Shield.cs` runs every 250 ms: while the player
is within the radius of one of the mod's fires (+40 m) or meteors are falling, the player and the current car are
made fire- and explosion-proof and the player is extinguished; the proofs are removed only if this mod set them (the
car proof is dropped when the player leaves the car). Fire rain impacts use owner 0 so that nobody is blamed and no
wanted level appears. During the cinematic camera the player is protected as well.

## Interop

Shared emergency stop with FuelShock: the Delete key (no modifier) stops this mod; the code does not assume that other
scripts stop. No AppDomain keys are used. The ini notes that HumanTrafficAI uses U/O/I and ChaosGangWar uses Z, so
those keys are avoided.

## Test bench

`tests/LogicTests.cs` (51 checks) compiles with `Logic.cs` and `Wildfire.cs` only. It proves: stage transitions and
hysteresis, heat clamping, the full life cycle visiting five stages once, quality governor behaviour (stable fps
upgrade, sustained drops, freezes, manual profile, pause frames), PTFX back-off caps, budget splitting, admission of
new fires, scenario planner determinism for a seed, scan policy, Rothermel spread values (grass in calm and wind,
backing fire, uphill/downhill, rain, night, firebreaks, embers).

## Limitations

- Nothing replaces a gameplay test: the checks cover pure logic only.
- Particle names come from a public PTFX dump; the game may still refuse some effects, hence the fallbacks.
- Traffic stop zones and fire brigade dispatch are marked EXPERIMENTAL in the ini.
- The game-world simulation harness used during development (a fake GTA world) is not published.

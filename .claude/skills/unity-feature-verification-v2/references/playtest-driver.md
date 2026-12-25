# Playtest Driver

What to verify, when to repeat a run and which statuses to record is defined by the
[verification skill](../SKILL.md#agent-playtest).
This page explains how to write a scenario and how `Tools/AI/Playtest/Invoke-Playtest.ps1` behaves. Read
"Run" and "Scenario" before writing one; the other sections when a result points to them.

## Run

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/Playtest/Invoke-Playtest.ps1 -Scenario <file> -Label <feature>/<MS-ID>/<CASE-ID>
```

| Need | Arguments |
| --- | --- |
| Compile check of all scenarios, no Play Mode | `-CompileOnly -Scenario <a.cs>,<b.cs>` |
| Network case or batch | `-Network -NetworkProfile <ideal\|standard> -Scenario "<a.cs>,<b.cs>" -Label <feature>/<MS-ID>` |
| Another gameplay scene | `-Scene <scene name>` |
| Close an open network session | `-Network -Session Close -Scenario <file>` |

- The Editor must be in Edit Mode with the first build scene (`Scene_Preloader`) open. The
  playtester reports a wrong scene; the coordinator opens the right one if the open scene
  has no unsaved changes.
- Start a command that can take more than 8 minutes (a network batch, `standard`) with
  `run_in_background` and wait for the completion notice: no polling, no second run.
- `result.json` in the evidence folder holds `status`, `message`, `next_step` and the
  results of each case.

## Scenario

One file per case at `.ai/features/<feature>/playtest/<CASE-ID>.cs` (bugfix:
`.ai/bugs/<bug-id>/playtest/<CASE-ID>.cs`) with `PlaytestScenario.Run(Playtest pt)`. The
API is in [PlaytestHarness.cs](../../../../Tools/AI/Playtest/PlaytestHarness.cs); examples are in
[Scenarios](../../../../Tools/AI/Playtest/Scenarios).

- Solo start: `pt.WaitForScene()`, then `pt.StartSinglePlayer()`.
- Prepare before measuring, with the helpers of `Playtest` (example:
  [Setup-TechnicalPrototype.cs](../../../../Tools/AI/Playtest/Scenarios/Setup-TechnicalPrototype.cs)):

  | Need | Helper |
  | --- | --- |
  | Own character, input component, current reader | `pt.LocalPlayer`, `Playtest.InputComponent`, `Playtest.InputReader` |
  | A place without obstacles, with free paths | `Playtest.FindFreeGround(player, near, distance, directions)`, `Playtest.IsFree(...)` |
  | Put a character there (host or solo) | `await pt.PlacePlayer(player, place)` |
  | Character and camera at rest | `await pt.WaitSettled()`, `await pt.WaitStill(() => value, name)` |
  | Sticks | `pt.Pad.Stick(raw)`, `pt.Pad.RightStick(raw)`; `VirtualPad.AfterDeadZone(wanted)` gives the raw value the game reads as `wanted`. The real mouse and keyboard are off while the pad is used |
  | Own reader (I2), put back at the end | `pt.ReplaceInputReader(reader)` |
  | Any other condition of the setup | `Playtest.Require(ok, problem)` |

  A setup problem throws, so the case ends `inconclusive` with the reason in `error` and never
  `failed`. Take a tolerance from the requirement or the configured value, not from a guess.
- Extra data (a new kind, config entry, object): `ScriptableObject.CreateInstance`,
  `Object.Instantiate` or the feature's API at runtime. A change to a loaded asset persists
  in the Editor and can be saved.
- `await pt.CaptureScreen("<name>")` saves the Game view with UI and hides the debug
  overlays; they return at the end of the scenario. `pt.SetDebugTool("Visualization", true)`
  is for a case about a debug channel. `pt.CaptureCamera` renders the camera without UI. The
  virtual player may render no Game view: the capture fails with a note; check the fact in
  the host.

Network scenario (pattern: [network testing](../../unity-networking/references/network-testing.md)):

- The same file runs in the host (main Editor) and the client (MPPM virtual player); branch
  on `pt.IsHost`/`pt.IsClient` and start with `pt.StartNetwork()`.
- Exchange steps with `pt.Signal`/`pt.WaitSignal` and values with `pt.Publish`/`pt.WaitValue`.
  The side that observes the replicated result makes the check. Wait for agreement within a
  tolerance; do not compare at one instant.
- When one role's scenario fails, the other role's waits end at once: judge the role that
  failed first.
- Never restart a Fusion session inside a scenario, and do not depend on what an earlier
  case left behind.

**Baseline.** A feature that can leave shared state dirty (a dead player, damaged health,
leftover enemies) adds `_baseline.cs` next to its scenarios: `public static class
PlaytestBaseline { public static string Problem(Playtest pt) }` returns `null` for the
starting state, else a short reason. The driver compiles it into every scenario of that
folder; the check runs at the end of `pt.StartNetwork()`. Without the file only the session
is checked.

## Network Batch

- The driver starts MPPM once per profile. The first scenario starts the Fusion session, the
  next ones reuse it; each case has its own verdict and evidence.
- After each case the driver reads `session_intact` and `state_clean` from both roles. If
  either is false, the next case gets a fresh MPPM session.
- Under `standard` a case that failed in `ideal` is `not_run` in `poor`.
- `-MaxBatchMinutes` (45) limits one profile. At the limit the remaining cases are `not_run`
  and the batch is `inconclusive`.
- `good`, `typical` and `lag<ms>[jit<ms>][loss<percent>]` are for diagnosing a failure.

**`setup_failed`.** The baseline was dirty at the start of a case; this is not a verdict
about the product. In a reused session the driver restarts it and runs the case once more
(`setup_retry`). In a session that was just opened it stops the batch.
A single case is not repeated by the driver.

## Stalls and Leftover Play Mode

- Every Unity CLI call is killed after its own timeout plus 120 s (600 s without one), and
  one invocation stops after `-MaxRunMinutes` (15; in a batch each step is one invocation). The driver then writes `diagnosis.txt`
  (Editor and virtual player state, signals, last commands, suggested action), stops Play
  Mode and returns `stalled` with the diagnosis in `message`. A stalled case stops its batch;
  the cases it kept from starting are `not_run`.
- `.ai/evidence/playtest/.active-run.json` records the process that owns Play Mode. When a
  new run finds Play Mode left by a process that is gone, and the record is younger than
  3 hours, the driver stops it and goes on. Play Mode with a live owner, an older record or
  no record belongs to the developer: exit 6.

## Project Check

After a run the driver compares `Assets/`, `ProjectSettings/` and `Packages/` with the state
before it. A change of line endings only is ignored; any other change is `project_changed`
(exit 7) with the file names in `message`.

---
name: unity-feature-verification-v2
description: Verify one reviewed TroughGame milestone: split its cases between the agent (pass/fail criteria) and the developer (feel and what the agent cannot observe), have the independent unity-playtester run the agent cases, and collect developer cases for the final developer playtest. Dispatched by the feature coordinator at the verification stage. Do not fix code or start another stage.
disable-model-invocation: true
---

# Milestone Verification V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the verification stage specifics. Editor control happens only through the
`unity-playtester` subagent and `Tools/AI/Playtest/Invoke-Playtest.ps1`; no code,
asset or instrumentation edits. Acceptance here concerns only the selected milestone.

## Inputs

Feature ID, selected `MS-*` with its `FEAT-*`, accepted requirements, plan, the
subtasks' architecture and the reviewed implementation. Technical checks from implementation and review are not
repeated here, except PlayMode tests: implementation runs only those of its own change,
this stage runs the milestone's set.

## Case Owners

The developer's playtest is the final check of how the feature feels, not a re-run of
criteria a script can decide. Every case has an `owner`:

| Owner | Cases | Closed by |
| --- | --- | --- |
| `agent` | a pass/fail criterion the agent can observe at I1–I3: state, counts, outputs, errors, reactions to gamepad input; and a plain visible fact decided from a Game view screenshot next to the state check (level V): an element is shown or hidden, a bar changed, an object appeared or disappeared | `agent_passed` with evidence |
| `developer` | feel (impact, speed, responsiveness, weight), whether a visual reads well or looks right, animation quality, camera, audio, balance; keyboard/mouse input; anything the agent cannot observe | the developer's result at the final developer playtest |

A visible fact is not a matter of taste: "the health bar is shown and shorter after the hit" is an
`agent` case with `pt.CaptureScreen` and a `pt.Check` on the state; "the hit feedback feels heavy" stays
with the developer. A screenshot never replaces the state check; it confirms what the state check says
is on screen.

An agent case that ends `inconclusive` or cannot run (Editor or network tooling
unavailable) moves to `owner: developer` with the reason. Do not give the developer a
case only to confirm what the agent already verified.

## Task

1. Derive a focused set of cases from the milestone's agreed behavior and criteria, with
   adjacent, edge and network-role cases only where needed. Inspect the
   implementation to find the actual controls, scene and observable output; do not
   test behavior later milestones will add. One case may cover several subtasks.
2. Give each case an owner, starting conditions, actions and a mandatory observable
   expected result. Developer cases name what to judge ("enemy hit reads as heavy",
   "count is readable at a glance"), not only what to see. For intermediate milestones
   existing debug visualization or logs are valid: name the signal and where to look,
   after checking that it exists. With no observation available, report the gap.
3. Run the agent playtest (below) for the agent cases. `agent_failed` reopens the
   affected subtask (coordinator, Milestone Rework); Manual: present the failing case
   with its evidence and the developer decides. Never diagnose or fix here.
4. Record developer cases as `pending_developer`. A case about a visible fact stays with the agent when a
   screenshot can show it; do not hand it to the developer for lack of an overlay-free view. They are played once at the end of
   the feature: Automatic at `manual_check`, Manual at the start of `acceptance`. A
   developer checkpoint in `checkpoints` moves them earlier.
5. Manual: present the result and ask for acceptance of this milestone's verification.
   Automatic: record it and continue.

## Response Standard

1. **Agent cases:** a table of `CASE-*` with a short name, expected result, status with
   input level and evidence link. *(S)*
2. **Developer cases:** a table of `CASE-*`, what to judge and how to reach it; marked
   for the final developer playtest. *(S)*
3. **Not verified:** what neither the agent cases nor the developer cases cover, and
   why. *(S)*
4. **Decision:** Manual: accept this milestone's verification, or name the case to
   correct. *(S)*

No request to re-check agent cases, no build summary. Ask for screenshots or logs only
to clarify a failure.

## Final Developer Playtest

Before the list, in every mode and class, the coordinator runs the
[Source Recheck](../unity-feature-acceptance-v2/SKILL.md#source-recheck) when the requirements have a Notion source.

At `manual_check` (Automatic) or the start of `acceptance` (Manual) the coordinator
lists every `pending_developer` case of the feature, grouped by scene or setup, each
with starting conditions, actions and what to judge, plus what the agent verified and
what it could not. In Automatic the list is part of the
[final message](../unity-feature-acceptance-v2/SKILL.md#final-message-in-automatic).
The developer answers once: all fine, or the case IDs and what felt
or looked wrong. Matching cases become `passed`; remarks go to
[unity-feature-rework](../unity-feature-rework/SKILL.md).

## Agent Playtest

The coordinator dispatches the independent `unity-playtester` subagent with this
skill's path, the feature, milestone and subtask IDs, class, requirements, the `architecture.md` files, the
agent `CASE-*` list and the comparison base. It never runs in the implementer's context.

- **Scope by class.** S: the smoke scenario, plus a case scenario when the behavior is
  observable. M: smoke and one case scenario per agent case. L/XL: as M, plus the
  PlayMode regression tests for key `AC-*` that the architectures planned and
  implementation added, run only as `Tools/AI/validate-unity.ps1 -Mode PlayMode
  [-Filter <name>]`. Before and after the tests record
  `git status --porcelain --ignored -- Assets ProjectSettings Packages`; a difference
  stops verification as `project_changed`, and the report names the files. A tracked file
  whose `git diff --ignore-cr-at-eol` is empty changed only its line endings: it is not a
  project change. The playtest driver applies the same rule itself.
- **Network cases.** A case about replication, roles or latency runs with `-Network`:
  host in the main Editor, client in the MPPM virtual player, the same scenario file in
  both (`pt.Role`, `pt.IsHost`/`pt.IsClient`). Start with `pt.StartNetwork()`; exchange
  steps and values with `pt.Signal`/`pt.WaitSignal` and `pt.Publish`/`pt.WaitValue` (when one role's scenario fails,
  the other role's waits end at once; judge the role that failed first); the
  side that observes the replicated result makes the `pt.Check`. Example:
  `Tools/AI/Playtest/Scenarios/Network-Move-TechnicalPrototype.cs`. Never restart a
  Fusion session inside a scenario.
- **Network batch with state-based restart.** Run the milestone's network cases in one command:
  `-Scenario "<case1>.cs,<case2>.cs"` with `-Label <feature>/<MS-ID>`. The driver starts
  MPPM once per profile; the first scenario starts the Fusion session and the next ones
  reuse it, each with its own verdict and evidence. Nobody labels a case as destructive: after every
  scenario the driver reads `session_intact` and `state_clean` from the host and client results and gives
  the next scenario a fresh MPPM session when either is false (a peer left, or the shared game state is not
  the starting one). Write each scenario so that it does not depend on what an earlier one left behind.
  Group the cases of one command by scene and starting conditions; start a fresh command only after a fix or
  for a re-run of the failed cases.
- **Baseline.** A feature that can leave the shared state dirty (a dead player, damaged health, leftover enemies)
  adds `.ai/features/<feature>/playtest/_baseline.cs`: `public static class PlaytestBaseline { public static string
  Problem(Playtest pt) }` returns `null` when the state is the starting one, else a short reason. The driver
  compiles the `_baseline.cs` that sits next to a scenario into every run of that scenario (also `-CompileOnly`);
  the playtester passes nothing. No baseline file means only the session itself is checked. The harness runs the check at the end of `pt.StartNetwork()`.
- **`setup_failed`.** When the baseline is dirty at the start of a case, the harness ends that case as
  `inconclusive` with `setup_failed`; it is not a product verdict. In a reused session the driver restarts the
  session and runs that case once more (recorded as `setup_retry`). In a session that was just opened it stops the
  batch and reports the remaining cases as `not_run`. `setup_failed` is reported with both evidence paths and the
  baseline text; it never counts as `agent_failed` and is never re-run to diagnose it.
- **Run budget.** Per milestone and profile: at most `2 x <number of agent cases>` calls of `Invoke-Playtest.ps1`
  (compile-only checks and the batch's own child steps are not counted) and `-MaxBatchMinutes` (45 by default)
  for one batch of one network profile (the timer restarts for each profile of `standard`). The playtester counts its calls and returns the count. When a limit is reached it stops and
  reports the cases not run, whatever the reason; the coordinator or the developer decides the next step. A batch that
  hits the time limit ends `inconclusive` with the unstarted cases `not_run`.
- **Network profiles.** `ideal` (no simulation) by default. `standard` (`ideal` and `poor`:
  200 ms, jitter 50 ms, loss 5%) runs once per task: on the final network milestone marked
  in the plan (its verification covers the network cases of all milestones), in a bugfix
  or rework whose fix changes network code (final retest), or when the developer asks.
  Under `standard`, `agent_passed` only when both profiles pass; a case that fails `ideal` is not started in
  `poor` (`not_run`) and runs in both after the fix. A case that passes
  `ideal` and fails `poor` is a finding (the mechanic is not ready for a bad connection),
  never a reason to drop the profile or loosen the check; record the failing profile.
  `good` (40 ms), `typical` (100 ms, loss 1%) and `lag<ms>[jit<ms>][loss<percent>]` are
  for diagnosing a failure. Compare replicated values by waiting for agreement within a
  tolerance, not at one instant.
- **Start scene.** The Editor must have the first build scene (`Scene_Preloader`) open;
  otherwise the driver exits 6 before playing. The playtester reports it; the coordinator
  opens the scene if it has no unsaved changes.
- **Stalls.** The driver bounds itself: every Unity CLI call is killed after its own `--timeout` plus 120 s (600 s
  without one), and one invocation stops after `-MaxRunMinutes` (15 by default; each batch step is one invocation).
  A stall writes `diagnosis.txt` (Editor status, clone state, signals, last commands, suggested action), stops Play
  Mode through the normal cleanup (also after a stalled `-Session Attached` step) and returns status `stalled` (exit 6)
  with the diagnosis in `message`; a killed CLI call writes its diagnosis at once, and once one call was killed the
  cleanup and diagnosis calls are limited to 45 s each. A stall inside a batch or a `standard` run is `stalled` at the
  top level too, with the stalled case's message; the cases it kept from starting are listed as `not_run`. The
  playtester does not wait on a quiet run: it starts every command that can take more than 8 minutes (a network
  batch, `-NetworkProfile standard`) with `run_in_background` and takes the result from the completion notice, with no
  polling and no second run meanwhile; a single case runs in the foreground. On `stalled` it does at most one recovery,
  chosen from the diagnosis: Editor compiling or reloading -> run the case once more when it is ready; virtual player
  not answering -> `-Session Close`, then the case once more; Editor idle but no progress -> the case once more in a
  fresh session. A second stall, an unreachable Editor or a modal dialog is reported with `diagnosis.txt` and the
  evidence path; the playtester starts no Editor and does not repeat the run to diagnose it.
- **Leftover Play Mode.** The driver records its Play Mode owner in `.ai/evidence/playtest/.active-run.json`. When
  a start finds the Editor in Play Mode and the recorded owner process is gone (an interrupted run), the driver
  stops that Play Mode itself and goes on. The owner counts as gone when its process ended or was replaced by an
  unrelated one (start time differs); a record older than 3 hours is ignored, and a record found while the Editor is in
  Edit mode is deleted. Play Mode with a live owner or with no record is the developer's: exit 6 as before. An interrupted playtester is not asked about again; the next run recovers.
- **Scenarios.** One file per case at `.ai/features/<feature>/playtest/<CASE-ID>.cs`
  (bugfix: `.ai/bugs/<bug-id>/playtest/<CASE-ID>.cs`)
  defining `PlaytestScenario.Run(Playtest pt)` (see `Tools/AI/Playtest/PlaytestHarness.cs`
  and `Scenarios/Smoke-TechnicalPrototype.cs`). Write it from the expected result
  before the first run; every claim is a `pt.Check(...)`. Start through the player's
  path (`pt.StartSinglePlayer()`) or note the shortcut.
- **Temporary data.** A case that needs extra data (a new kind, config entry or
  object) builds it inside the scenario at runtime: `ScriptableObject.CreateInstance`,
  `Object.Instantiate` copies or the feature's own API. Never write under `Assets/` and
  never mutate loaded asset objects: in the Editor such changes persist and can be
  saved. Nobody prepares assets on disk for a playtest. When the behavior needs an
  authored asset on disk (Inspector or import workflow), cover it with an EditMode test
  at implementation or make it a developer case.
- **Input level.** I1 virtual gamepad (device path), I2 replaced input reader, I3
  direct gameplay API. An AC about controls needs I1; keyboard and mouse need Game view
  focus and stay with the developer. Name the level for every case.
- **Screenshots (evidence level V).** `await pt.CaptureScreen("<name>")` saves the Game view, UI included, into the
  evidence folder; it hides the Debug Console, cheats, visualization and the Fusion start GUI first and restores
  them at the end of the scenario (`pt.HideDebugOverlays()`, `pt.SetDebugTool("Visualization", true)` give
  scenario-level control, for a case that is about a debug channel). `pt.CaptureCamera` renders the main camera
  without UI. The playtester opens each screenshot with `Read`, states what is visible, and records the file in the
  case evidence next to the state check it confirms; a screenshot that does not show the fact is `inconclusive`,
  not `agent_passed`. A client in the virtual player may render no Game view: its capture then fails with a note and
  the fact is checked in the host.
- **Compile first.** Check all scenarios without entering Play Mode:
  `Invoke-Playtest.ps1 -CompileOnly -Scenario <file>[,<file>...]`. Fix compile errors
  there, not through a run.
- **Run.** `powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/Playtest/Invoke-Playtest.ps1 -Scenario <file> -Label <feature>/<MS-ID>/<CASE-ID>`
  (network cases: add `-Network -NetworkProfile <ideal|standard>` as chosen above; the verdict covers both roles).
  Exit 0 `agent_passed`; 1 `agent_failed`; 5 `inconclusive`; 4 Editor unavailable
  (report `unavailable`); 6 not completed: a scenario that does
  not compile is fixed and run once more, any other reason (Editor busy or already in
  Play Mode) is `inconclusive` with that reason; 7 project changed: stop and report,
  this is a mandatory stop.
- **Failure and repeats.** Read the failed checks, then re-run once (a batched case
  alone, in a fresh session); differing outcomes are `inconclusive` with both evidence paths. A mistake in
  the scenario's setup (not in its expected result) may be fixed before that run. When
  the same check fails twice, stop: report it with both evidence paths and do not run the
  case again to diagnose it.

Case statuses recorded by the coordinator: `agent_passed` (with input level and
evidence), `agent_failed`, `inconclusive` (including `setup_failed`, `stalled` and `not_run`, with the reason),
`pending_developer`, and `passed`/`failed` only from the developer's result.

## Automatic Mode

The coordinator does not stop here: it runs the agent cases and the available
automated checks (EditMode/PlayMode tests through `./Tools/AI/validate-unity.ps1`),
records actual statuses including `unavailable`, and collects developer cases for
`manual_check`. A passing test marks a case `agent_passed` only when it exercises that
case's expected behavior. `agent_failed` reopens the affected subtask's implementation and resets the
milestone's `review` and `verification` to `pending` (coordinator, Milestone Rework; at most
2 attempts, then a mandatory stop). Never present agent results as the developer
playtest.

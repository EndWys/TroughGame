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
repeated here, except PlayMode tests, which run only at this stage.

## Case Owners

The developer's playtest is the final check of how the feature feels, not a re-run of
criteria a script can decide. Every case has an `owner`:

| Owner | Cases | Closed by |
| --- | --- | --- |
| `agent` | a pass/fail criterion the agent can observe at I1–I3: state, counts, outputs, errors, reactions to gamepad input | `agent_passed` with evidence |
| `developer` | feel (impact, speed, responsiveness, weight), readability and convenience of UI or tools, animation, camera, visuals, audio, balance; keyboard/mouse input; anything the agent cannot observe | the developer's result at the final developer playtest |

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
4. Record developer cases as `pending_developer`. They are played once at the end of
   the feature: Automatic at `manual_check`, Manual at the start of `acceptance`. A
   developer checkpoint in `checkpoints` (or an XL milestone) moves them earlier.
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

At `manual_check` (Automatic) or the start of `acceptance` (Manual) the coordinator
lists every `pending_developer` case of the feature, grouped by scene or setup, each
with starting conditions, actions and what to judge, plus what the agent verified and
what it could not. The developer answers once: all fine, or the case IDs and what felt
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
  `git status --porcelain --ignored -- Assets ProjectSettings Packages`; any difference
  stops verification as `project_changed`.
- **Network cases.** A case about replication, roles or latency runs with `-Network`:
  host in the main Editor, client in the MPPM virtual player, the same scenario file in
  both (`pt.Role`, `pt.IsHost`/`pt.IsClient`). Start with `pt.StartNetwork()`; exchange
  steps and values with `pt.Signal`/`pt.WaitSignal` and `pt.Publish`/`pt.WaitValue`; the
  side that observes the replicated result makes the `pt.Check`. Example:
  `Tools/AI/Playtest/Scenarios/Network-Move-TechnicalPrototype.cs`. Never restart a
  Fusion session inside a scenario.
- **One session for all network cases.** Run the milestone's network cases in one command:
  `-Scenario "<case1>.cs,<case2>.cs"` with `-Label <feature>/<MS-ID>`. The driver starts
  MPPM once per profile; the first scenario starts the Fusion session and the next ones
  reuse it, each with its own verdict and evidence. Scenarios therefore share game state:
  write each one so that it does not depend on what an earlier one left behind. After a
  case that leaves, rejoins or ends the session the driver restarts MPPM before the next one. A
  case that needs a fresh session for another reason runs as its own command. Start a
  new run only after a fix or for a re-run of the failed cases.
- **Network profiles.** `ideal` (no simulation) by default. `standard` (`ideal` and `poor`:
  200 ms, jitter 50 ms, loss 5%) runs once per task: on the final network milestone marked
  in the plan (its verification covers the network cases of all milestones), in a bugfix
  or rework whose fix changes network code (final retest), or when the developer asks.
  Under `standard`, `agent_passed` only when both profiles pass. A case that passes
  `ideal` and fails `poor` is a finding (the mechanic is not ready for a bad connection),
  never a reason to drop the profile or loosen the check; record the failing profile.
  `good` (40 ms), `typical` (100 ms, loss 1%) and `lag<ms>[jit<ms>][loss<percent>]` are
  for diagnosing a failure. Compare replicated values by waiting for agreement within a
  tolerance, not at one instant.
- **Start scene.** The Editor must have the first build scene (`Scene_Preloader`) open;
  otherwise the driver exits 6 before playing. The playtester reports it; the coordinator
  opens the scene if it has no unsaved changes.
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
  alone); differing outcomes are `inconclusive` with both evidence paths. A mistake in
  the scenario's setup (not in its expected result) may be fixed before that run. When
  the same check fails twice, stop: report it with both evidence paths and do not run the
  case again to diagnose it.

Case statuses recorded by the coordinator: `agent_passed` (with input level and
evidence), `agent_failed`, `inconclusive`, `pending_developer`, and `passed`/`failed`
only from the developer's result.

## Automatic Mode

The coordinator does not stop here: it runs the agent cases and the available
automated checks (EditMode/PlayMode tests through `./Tools/AI/validate-unity.ps1`),
records actual statuses including `unavailable`, and collects developer cases for
`manual_check`. A passing test marks a case `agent_passed` only when it exercises that
case's expected behavior. `agent_failed` reopens the affected subtask's implementation and resets the
milestone's `review` and `verification` to `pending` (coordinator, Milestone Rework; at most
2 attempts, then a mandatory stop). Never present agent results as the developer
playtest.

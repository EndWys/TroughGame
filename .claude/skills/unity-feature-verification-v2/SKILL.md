---
name: unity-feature-verification-v2
description: Prepare observable Play Mode scenarios for one reviewed TroughGame subtask, have the independent unity-playtester run them as an agent playtest, and obtain the developer's playtest result. Run only when explicitly dispatched at the new workflow's verification stage or directly requested. Do not fix code or start another stage.
disable-model-invocation: true
---

# Developer Playtest V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the verification stage specifics. Editor control happens only through the
`unity-playtester` subagent and `Tools/AI/Playtest/Invoke-Playtest.ps1`; no code,
asset or instrumentation edits. Acceptance here concerns only the selected subtask.

## Inputs

Feature ID, selected `FEAT-*`, accepted requirements, plan, architecture and the
reviewed implementation. Technical checks from implementation and review are not
repeated here.

## Task

1. Derive a focused set of cases from the subtask's agreed behavior and criteria, with
   adjacent, edge and network-role cases only where needed. Inspect the
   implementation to find the actual controls, scene and observable output; do not
   test behavior later subtasks will add.
2. Give each case starting conditions, developer actions and a mandatory observable
   expected result, preferably visible game or UI behavior. For intermediate subtasks
   existing debug visualization or logs are valid: name the signal and where to look,
   after checking that it exists. With no observation available, report the gap.
3. Run the agent playtest (below); it is evidence for the developer, not their result.
   Manual: present an `agent_failed` or `inconclusive` case with its evidence first; the
   developer decides whether the subtask returns to implementation before their playtest.
   Present the cases with the agent status per case and wait. Confirmation that all
   cases match is acceptance. For a mismatch, identify the case, expected and reported
   behavior, ask only for missing information and return it to the coordinator without
   diagnosing or fixing. After a correction, present only the affected cases.

## Response Standard

For each case:

- **Case ID and name:** stable `CASE-01`, preserved through retests.
- **Starting conditions:** scene, setup and peer roles as needed.
- **Actions:** short ordered steps.
- **Expected result:** concrete visible behavior, or the exact debug signal and its
  location.
- **Agent playtest:** status with input level and evidence link, and what the run did
  not verify; ask the developer to focus on unverified and failed parts.

End with one request: confirm that all cases match, or name the failing case IDs and
what happened instead. Ask for screenshots or logs only to clarify a failure; no
results table or build summary. Class S: the same items, one line each.

## Agent Playtest

The coordinator dispatches the independent `unity-playtester` subagent with this
skill's path, the feature and subtask IDs, class, requirements, `architecture.md`, the
`CASE-*` list and the comparison base. It never runs in the implementer's context.

- **Scope by class.** S: the smoke scenario, plus a case scenario when the behavior is
  observable. M: smoke and one case scenario per `CASE-*`. L/XL: as M, plus the PlayMode
  regression tests for key `AC-*` that the architecture planned and implementation added.
  Network cases need the network test tooling; until it exists they are
  `inconclusive` with that reason.
- **Scenarios.** One file per case at `.ai/features/<feature>/playtest/<CASE-ID>.cs`
  (bugfix: `.ai/bugs/<bug-id>/playtest/<CASE-ID>.cs`)
  defining `PlaytestScenario.Run(Playtest pt)` (see `Tools/AI/Playtest/PlaytestHarness.cs`
  and `Scenarios/Smoke-TechnicalPrototype.cs`). Write it from the expected result
  before the first run; every claim is a `pt.Check(...)`. Start through the player's
  path (`pt.StartSinglePlayer()`) or note the shortcut.
- **Input level.** I1 virtual gamepad (device path), I2 replaced input reader, I3
  direct gameplay API. An AC about controls needs I1; keyboard and mouse need Game view
  focus and stay with the developer. Name the level for every case.
- **Run.** `powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/Playtest/Invoke-Playtest.ps1 -Scenario <file> -Label <feature>/<FEAT-ID>/<CASE-ID>`.
  Exit 0 `agent_passed`; 1 `agent_failed`; 5 `inconclusive`; 4 Editor unavailable
  (report `unavailable`, never start an Editor); 6 not completed: a scenario that does
  not compile is fixed and run once more, any other reason (Editor busy or already in
  Play Mode) is `inconclusive` with that reason; 7 project changed: stop and report,
  this is a mandatory stop.
- **Flaky result.** Re-run a failure once; differing outcomes are `inconclusive` with
  both evidence paths.
- **Never verified by the agent:** feel (responsiveness, weight, readability),
  animation and camera quality, audio, balance. These stay `pending_developer` even
  when the mechanics are `agent_passed`.

Case statuses recorded by the coordinator: `agent_passed` (with input level),
`agent_failed`, `inconclusive`, `pending_developer`, and `passed`/`failed` only from
the developer's result.

## Automatic Mode

The coordinator does not stop here:

- Derive the same `CASE-*` list and record each case as `pending_developer`.
- Run the agent playtest and the available automated checks (EditMode/PlayMode tests
  through `./Tools/AI/validate-unity.ps1`); record actual statuses, including
  `unavailable`. A passing check marks a case `agent_passed` only when it exercises
  that case's expected behavior. `agent_failed` returns the subtask to implementation
  (at most 2 attempts, then a mandatory stop).
- Never present automated results as the developer playtest; every case still goes to
  the `manual_check` list.

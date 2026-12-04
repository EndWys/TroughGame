---
name: unity-feature-verification-v2
description: Prepare observable Play Mode scenarios for one reviewed TroughGame subtask, have the independent unity-playtester run them as an agent playtest, and obtain the developer's playtest result. Run only when explicitly dispatched at the new workflow's verification stage or directly requested. Do not fix code or start another stage.
disable-model-invocation: true
---

# Developer Playtest V2

## Entry and Inputs

Run at `verification` with permission to enter this stage, or on a direct developer
request to use this skill. Inputs are the feature ID, selected `FEAT-*`, accepted
requirements/plan/architecture and developer-accepted implementation. This stage
prepares the developer's playtest and receives their result; it does not repeat
technical checks from implementation or diff review.

## Task

1. Derive a focused set of playtest cases from the selected subtask's agreed behavior
   and acceptance criteria. Include relevant adjacent/edge cases and network roles
   only where needed. Inspect the implementation as necessary to identify the actual
   controls, scene and observable output; do not invent requirements or test features
   that this subtask has not implemented yet.
2. Give each case clear starting conditions, developer actions and a mandatory
   observable expected result. Prefer visible game/UI behavior. For intermediate
   subtasks without a final presentation, existing debug visualization or logs are
   valid: name exactly what should appear and where to look. Do not claim such output
   exists without checking. If no observation is available, report that gap to the
   coordinator instead of inventing instrumentation or declaring the case testable.
3. Before presenting, run the agent playtest (below) when it applies; it is
   evidence for the developer, not their result. Present the cases with the
   agent's status per case and wait for the developer's result. A confirmation that all
   cases behave as described is acceptance. For a mismatch, identify the case and
   expected versus reported actual behavior; ask only for missing information needed
   to understand that mismatch. Return issues to the coordinator without diagnosing
   or fixing them. After a correction, provide only the affected cases for retest.

## Response Standard

Use the developer's language. Provide the scenarios as a list; each case contains:

- **Case ID and name:** stable IDs such as `CASE-01`, preserved during retest.
- **Starting conditions:** scene, setup and peer roles only as needed to run it.
- **Actions:** short ordered steps the developer can follow.
- **Expected result:** concrete visible behavior for the important steps/outcome;
  for debug/log-based cases, the exact observable signal and its location.
- **Agent playtest:** the agent status with input level and evidence link, and what
  the run did not verify (for example feel, visuals, keyboard/mouse bindings).
  Ask the developer to focus on unverified and failed parts.

End with one request: confirm that all cases match the described behavior, or name
the failing case IDs and describe what happened instead. Do not require a full test
report, screenshots or logs for every case; ask for them only to clarify a failure.
No routine test/build summaries or separate results table. On the developer's reply,
acknowledge acceptance briefly or summarize the specific mismatches and missing data.

## Output and Completion

The output is the case list and the developer's acceptance or reported mismatches
in chat. The coordinator records the result and handles authorized transitions or
corrections. Missing results or failing cases keep acceptance pending; silence and
earlier diff acceptance are not a playtest result. No extra approval is needed after
the developer explicitly confirms that all cases match.

Editor control only through the `unity-playtester` subagent and
`Tools/AI/Playtest/Invoke-Playtest.ps1`; in both modes, no code/asset edits, instrumentation, MD reports,
state edits, Notion calls, subagents or Git mutations belong here. Do not invoke
`unity-bugfix` or start another stage. This acceptance concerns only the selected
subtask, not completion of the whole feature.

## Agent Playtest

The coordinator dispatches the independent `unity-playtester` subagent with this skill's
path, the feature/subtask IDs, class, requirements, the subtask's `architecture.md`,
the `CASE-*` list and the comparison base. It never runs in the implementer's context.

- **Scope by class.** S: smoke (P0), plus a scenario when the behavior is observable.
  M: P0 and one scenario (P1) per `CASE-*`. L/XL: as M, plus the PlayMode regression
  tests (P2) for key `AC-*` that the architecture planned and implementation added.
  Network cases need the network test tooling; until it exists they are
  `inconclusive` with that reason.
- **Scenarios.** One file per case at `.ai/features/<feature>/playtest/<CASE-ID>.cs`
  defining `PlaytestScenario.Run(Playtest pt)` (see `Tools/AI/Playtest/PlaytestHarness.cs`
  and `Scenarios/Smoke-TechnicalPrototype.cs`). Write it from the expected result
  before the first run; every claim is a `pt.Check(...)`. Start through the player's path
  (`pt.StartSinglePlayer()`) or note the shortcut.
- **Input level.** I1 virtual gamepad (device path), I2 replaced input reader, I3 direct
  gameplay API. An AC about controls needs I1; keyboard and mouse need Game view focus
  and stay with the developer. Name the level for every case.
- **Run.** `powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/Playtest/Invoke-Playtest.ps1 -Scenario <file> -Label <feature>/<FEAT-ID>/<CASE-ID>`.
  Exit 0 `agent_passed`; 1 `agent_failed`; 5 `inconclusive`; 4 Editor unavailable
  (report `unavailable`, never start an Editor); 6 not completed; 7 project changed:
  stop and report, this is a mandatory stop.
- **Flaky result.** Re-run a failure once; differing outcomes are `inconclusive` with
  both evidence paths.
- **Never verified by the agent:** feel (responsiveness, weight, readability), animation
  and camera quality, audio, balance. Such aspects stay `pending_developer` even when
  the mechanics are `agent_passed`.

Case statuses recorded by the coordinator: `agent_passed` (with input level),
`agent_failed`, `inconclusive`, `pending_developer`, and `passed`/`failed` only from the
developer's result.

## Automatic Mode

Manual mode follows the sections above unchanged. With `mode: automatic` the
coordinator does not stop here:

- Derive the same `CASE-*` list and record each case as `pending_developer`.
- Run the agent playtest above and the available automated checks (EditMode/PlayMode
  tests through `./Tools/AI/validate-unity.ps1`); record actual statuses, including
  `unavailable`. A passing check marks a case `agent_passed` only when it actually
  exercises that case's expected behavior. `agent_failed` is a failed check: the
  coordinator returns the subtask to implementation (at most 2 attempts, then a
  mandatory stop).
- Never present automated results as the developer playtest; every case still goes
  to the `manual_check` list. Code and test edits remain out of scope here.

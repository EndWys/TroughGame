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

The developer's playtest judges how the feature feels; it does not repeat criteria a
script can decide. Every case has an `owner`:

| Owner | Cases | Closed by |
| --- | --- | --- |
| `agent` | a pass/fail criterion observable at I1-I3 (state, counts, outputs, errors, reactions to gamepad input), or a plain visible fact (an element is shown, a bar changed, an object disappeared) decided by a state check plus a Game view screenshot (level V) | `agent_passed` with evidence |
| `developer` | feel, whether a visual reads well or looks right, animation quality, camera, audio, balance; keyboard and mouse input; anything the agent cannot observe | the developer's result at the final developer playtest |

"The health bar is shown and shorter after the hit" is an `agent` case; "the hit feels
heavy" is a `developer` case. An agent case that ends `inconclusive` or cannot run moves
to `owner: developer` with the reason. Do not give the developer a case only to confirm
what the agent verified.

## Task

1. Derive a focused set of cases from the milestone's agreed behavior and criteria, with
   adjacent, edge and network-role cases only where needed. Inspect the implementation
   for the actual controls, scene and observable output; do not test behavior later
   milestones will add. One case may cover several subtasks.
2. Give each case an owner, starting conditions, actions and an observable expected
   result. Developer cases name what to judge ("count is readable at a glance"). Debug
   visualization or logs are valid signals for an intermediate milestone once you checked
   that they exist. With no observation available, report the gap.
3. Map the agent cases to the milestone's PlayMode tests: a case is covered when a test
   exercises its expected behavior at the input level the case needs. Name that test in the
   case. Run the agent playtest (below) for the smoke scenario and the cases without a test,
   in Automatic without a stop together with the available EditMode/PlayMode tests
   (`Tools/AI/validate-unity.ps1`).
   Record actual statuses including `unavailable`. `agent_failed` reopens the affected
   subtask (coordinator, Milestone Rework); Manual: present the failing case with its
   evidence and the developer decides. Never diagnose or fix here.
4. Record developer cases as `pending_developer`. They are played once at the end of the
   feature: Automatic at `manual_check`, Manual at the start of `acceptance`. A developer
   checkpoint in `checkpoints` moves them earlier.
5. Manual: present the result and ask for acceptance of this milestone's verification.
   Automatic: record it and continue. Never present agent results as the developer
   playtest.

Case statuses the coordinator records: `agent_passed` (with input level and evidence; a
passing test counts only when it exercises the case's expected behavior), `agent_failed`,
`inconclusive` (also `setup_failed`, `stalled` and `not_run`, with the reason),
`unavailable`, `pending_developer`, and `passed`/`failed` only from the developer.

## Response Standard

1. **Agent cases:** a table of `CASE-*` with a short name, expected result, status with
   input level and evidence link. *(S)*
2. **Developer cases:** a table of `CASE-*`, what to judge and how to reach it; marked
   for the final developer playtest. *(S)*
3. **Not verified:** what no case covers, and why. *(S)*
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
The developer answers once: all fine, or the case IDs and what felt or looked wrong.
Matching cases become `passed`; remarks go to
[unity-feature-rework](../unity-feature-rework/SKILL.md).

## Agent Playtest

The coordinator dispatches the independent `unity-playtester` with this skill's path, the
feature, milestone and subtask IDs, class, requirements, the `architecture.md` files, the
agent `CASE-*` list (covered cases with their test names, the rest for scenarios) and the
comparison base. It never runs in the implementer's context.
How to write scenarios and how the driver works:
[playtest driver](references/playtest-driver.md).

- **Scope by class.** S: the smoke scenario, plus a case scenario when the behavior is
  observable and no test covers it; PlayMode tests that cover a case run too. M: smoke, one
  case scenario per agent case that no test covers, and the PlayMode tests that cover the
  others. L/XL: as M, plus the PlayMode regression tests for key `AC-*` that the
  architectures planned. PlayMode tests run only as `Tools/AI/validate-unity.ps1 -Mode
  PlayMode [-Filter <name>]`. Before and after those tests record `git status --porcelain
  --ignored -- Assets ProjectSettings Packages`; a difference stops verification as
  `project_changed` and the report names the files. A tracked file with an empty `git diff
  --ignore-cr-at-eol` is not a change.
- **Tests before scenarios.** A covered case gets no scenario: its test passing on the
  reviewed code is `agent_passed`, with the test name, its result and the input level as
  evidence. A failed or missing test closes nothing. A solo test with a replaced reader (I2)
  does not cover replication, roles, latency, an AC about controls (I1) or a visible fact.
- **Scenario from the expected result.** Write it before the first run; every claim is a
  `pt.Check`. Start through the player's path or note the shortcut. Build extra data in
  memory; never write under `Assets/` or mutate loaded assets. Behavior that needs an
  authored asset on disk is covered by an EditMode test or a developer case.
- **Input level, named for every case.** I1 virtual gamepad (device path), I2 replaced
  input reader, I3 direct gameplay API. An AC about controls needs I1.
- **Visible facts.** Capture the Game view, open the image with `Read` and state what is
  visible. It confirms the state check and never replaces it; an image that does not show
  the fact is `inconclusive`.
- **Network cases.** A case about replication, roles or latency runs with `-Network`, all
  cases of the milestone with the same scene and starting conditions in one command.
  Start another command only after a fix or to re-run failed cases.
- **Network profiles.** `ideal` by default. `standard` (`ideal`, then `poor`: 200 ms,
  jitter 50 ms, loss 5%) once per task: on the final network milestone marked in the plan,
  for the network cases of all milestones; at the final retest of a bugfix or rework that
  changes network code; or when the developer asks. Then `agent_passed` needs both
  profiles; a case that failed in `ideal` runs in both after the fix. Passing `ideal` and
  failing `poor` is a finding, never a reason to drop the profile or loosen the check; record
  the failing profile.
- **Compile first** with `-CompileOnly`, then run. Exit codes: 0 `agent_passed`,
  1 `agent_failed`, 5 `inconclusive`, 4 `unavailable`, 6 not completed or `stalled`,
  7 `project_changed` (mandatory stop). Every result that is not a pass says in
  `next_step` what to do; follow it.
- **Repeats.** One repeat per case, alone: after `agent_failed`, or after `inconclusive`
  when a mistake in the scenario itself caused it (an exception, a wrong setup) and is fixed
  first. A second and last repeat only when the evidence of the first one (error, trace,
  screenshot) proves another mistake in the setup or the measurement; fix it, leave the
  case's expected result as it is and name the mistake in the report. Without that proof the
  same check failing twice is `agent_failed` and different outcomes are `inconclusive`.
  Report every evidence path and do not run the case again to diagnose it. `setup_failed` is
  not repeated. A stall allows one recovery.
- **Run budget.** Per milestone and profile at most `2 x <number of scenarios>` calls of
  `Invoke-Playtest.ps1`, the smoke scenario and all repeats included, compile checks not,
  and 45 minutes per batch profile. The playtester returns its count. At the limit it stops
  and reports the cases not run; the coordinator or the developer decides the next step.

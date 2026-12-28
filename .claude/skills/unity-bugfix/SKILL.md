---
name: unity-bugfix
description: Developer-invoked TroughGame bugfix process for one defect, started or resumed by /unity-bugfix: record, reproduce, fix, review and retest.
disable-model-invocation: true
argument-hint: "[defect description or resume <bug>]"
---

# Bugfix Workflow

Invocation follows [AGENTS.md](../../../AGENTS.md) Skill Selection; a request to fix
code, a bug report or a failed check alone is not an invocation. Once started, continue
the same bug across turns; the developer can return to other work at any time.

## Start and Records

At start ask once for the mode (Manual or Automatic) and the task ID, and record them
with the developer's quote; the mode changes only by developer command. Standalone:
create the branch with [git-flow Start](../git-flow/SKILL.md#start) (type `bugfix`),
then one short `.ai/bugs/<bug-id>/case.md` from the [case template](templates/case.md)
(mode, expected/actual, cause and evidence, agreed action, changes, verification); no
state YAML. `<bug-id>` is the branch name without `bugfix/` (`tg-14-enemy-stuck`). Embedded in a feature (manually requested):
reuse the feature's artifacts and its bug case; never a new FEAT or duplicate state,
evidence or checkpoints. On resume keep the existing case, state and approvals as they
are. A `run-card.md` only on developer request, from the
[run card template](../unity-feature-development-v2/templates/run-card.md) with
`node ./Tools/AI/Run-Report.mjs --bug <bug-id>`. No mandatory tables, matrices or audit
reports.

## Process

1. **Analyze.** Establish expected/actual behavior, a minimal reproducer and available
   evidence. Inspect existing code/logs first. Explain the likely cause and confidence;
   distinguish a confirmed mechanism from a hypothesis. Ask only blocking questions.
2. **Agree the next action.** A confirmed cause leads to an exact fix proposal:
   affected files/objects, before/after behavior, risks and checks. If evidence is
   insufficient, propose the smallest useful diagnostic action with expected outcomes,
   impact and a stop condition. Diagnostic approval does not authorize a production
   fix. Do not invent alternative fixes or repeat approval for an unchanged plan.
3. **Fix.** Implement the agreed correction within scope. Remove temporary probes
   unless their retention is accepted. Changed scope or an invalidated hypothesis
   returns to step 1; do not silently redesign the feature.
4. **Verify.** Run the applicable project checks from AGENTS.md, repeat the original
   case and check affected adjacent behavior; add a regression test only when it
   meaningfully protects behavior, and see it fail once without the fix. When the defect is observable in Play Mode, the
   `unity-playtester` subagent reproduces the original case as a scenario in
   `.ai/bugs/<bug-id>/playtest/` (embedded: the host feature's `playtest/`), following
   the Agent Playtest and Case Owners sections of
   [unity-feature-verification-v2](../unity-feature-verification-v2/SKILL.md).
   Compilation alone does not prove the defect fixed.
5. **Accept and deliver.** Present cause, correction, the reviewed final diff and actual
   results with limits. The developer accepts the diff; a developer retest is needed
   only when the defect concerns feel or something the agent cannot observe, otherwise
   the developer accepts the agent evidence. A failed retest returns to step 1.
   Standalone: one scoped local commit, staging only the bugfix's paths and related
   records. Manual: after the developer accepts the diff and the verification and the
   checks pass. Automatic: already made before this step, see [Modes](#modes). The same
   question asks whether to publish, and with "yes" run
   [git-flow Publish](../git-flow/SKILL.md#publish). Embedded: return to the same
   feature subtask under its gates; commits belong to the feature. A developer
   instruction to fix and continue already authorizes that return.

## Modes

- **Manual**: every approval in steps 2 and 5 is the developer's.
- **Automatic**: go from analysis to fix without asking only when the cause is
  **confirmed** (a reproduced mechanism, not a hypothesis). A hypothesis, a needed
  probe, a scope change or any of the coordinator's
  [mandatory stops](../unity-feature-development-v2/SKILL.md#mandatory-stops-in-automatic)
  stops for the developer. After the fix: checks, independent review by
  `unity-code-reviewer` (fix P0–P2, at most 2 rounds; open P0–P2 after round 2 stops),
  one scoped local commit when no P0–P2 is open and the checks pass, then **stop for the
  developer decision** (retest only as in step 5). Remarks are recorded verbatim in `case.md` and handled by
  [unity-feature-rework](../unity-feature-rework/SKILL.md).

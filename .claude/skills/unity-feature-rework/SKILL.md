---
name: unity-feature-rework
description: Handle developer remarks after the TroughGame manual check (or a bugfix retest): record them verbatim, classify each as defect, misread or new, fix within scope and repeat only affected checks. Dispatched by the feature coordinator or the bugfix workflow.
disable-model-invocation: true
---

# Feature Rework

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this skill
edits code and records within the existing scope and commits under the active mode's rule.

## Entry and Inputs

Run when the developer reports remarks at the final developer playtest (`manual_check`
in Automatic, start of `acceptance` in Manual), or after a bugfix retest. Inputs are
the feature or bug ID, the developer's message, `requirements.md`, `feature-plan.md`, state and the commits made.
Rework never starts a new workflow and never changes accepted scope by itself.

## Task

1. The coordinator records each remark **verbatim** with stable IDs `RW-01`, ... and
   the case or criterion it concerns: for a feature in state under
   `rework.remarks.<RW-ID>`, for a bugfix in the bug's `case.md`. Do not paraphrase away detail.
2. Classify each remark, citing the `RQ-*`/`AC-*` or case it relates to:
   - **defect**: agreed behavior is not delivered. Fix it within the current scope.
     Automatic: fix without waiting. Manual: present the fix and wait for permission.
   - **misread**: the agreed criterion was understood differently than the developer
     meant. Propose the rewritten criterion and get the developer's confirmation
     before changing code.
   - **new**: behavior outside accepted scope. Propose a separate task or an explicit
     scope extension; do nothing until the developer decides.
   Ask one AskUserQuestion round only for remarks whose class is unclear.
3. After corrections, repeat only the affected checks: the relevant automated checks,
   an independent re-review of the changed code, an agent playtest of the affected
   `CASE-*` items by `unity-playtester` (re-running their existing scenarios), and those
   developer cases, which return to the developer as `pending_developer`. Before the
   playtest list each case with the changed behavior it checks; a case without such a
   reason, or one that automated tests already cover, is not run. An affected agent
   case covered by a test that passed in this round and exercises its expected behavior is
   recorded `agent_passed` with that test as evidence; developer cases still return as
   `pending_developer`. Each listed case runs once per round; repeat it only after a
   failure or when later code changes that behavior. Make one
   scoped local commit per rework round under the active mode's commit rule.
4. Increment the round once per developer feedback round (`rework.round` in state, or
   the round number in `case.md`).

## Escalation

Return to `requirements` (stop and ask the developer) on the third rework round or the
second `misread` in the same feature: the agreed contract is not working. Any
mandatory stop of the coordinator applies here unchanged.

## Response

Show a compact table: RW-ID, quote (shortened only for
display), class, action, status. Then list re-run checks with actual statuses and the
cases waiting for the developer. Never present agent checks as developer acceptance.

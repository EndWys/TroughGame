---
name: unity-feature-acceptance-v2
description: Summarize delivery of a complete TroughGame feature against agreed requirements and obtain developer whole-feature acceptance. Run only when explicitly dispatched at the new workflow's acceptance stage or directly requested. Reuse prior results; do not repeat tests/reviews, write reports or finalize Notion.
disable-model-invocation: true
---

# Whole-Feature Acceptance V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the acceptance stage specifics. The stage answers in chat; its only subagent
is `unity-acceptance`.

## Inputs

Feature ID, accepted `requirements.md` and `feature-plan.md`, relevant decisions and
the coordinator's recorded subtask review and playtest results. This is not another
review or playtest.

## Task

1. Compare the delivered result with the accepted requirements and plan, using
   recorded handoffs, review acceptance and developer playtest results. Follow a
   reference only to establish a fact; do not rescan the project.
2. Account for every `RQ-*`/`AC-*` and planned subtask with the supporting accepted
   subtask or case. Accepted subtasks alone do not prove untested cross-subtask
   behavior; report that gap without running tests.
3. Separate agreed exclusions and deferred scope from unfinished required behavior.
   Never narrow a requirement, turn a missing result into a pass or treat an agent
   summary as developer acceptance.
4. Outstanding mandatory work prevents a ready-for-acceptance conclusion; return the
   gap to the coordinator.

## Response Standard

1. **Feature result:** what was delivered and how the parts work together. *(S)*
2. **Requirements coverage:** a table of `RQ/AC`, delivered behavior, supporting
   subtask or case; group related criteria; make missing results visible. *(S)*
3. **Gaps or agreed limitations:** remaining behavior, impact and needed decision,
   required work separated from deferred items. *(S)*
4. **Developer decision:** accept the whole feature or name behavior to correct; with
   gaps, ask only for the missing result or scope decision. *(S)*

## Independent Coverage and Modes

For classes M, L and XL the coordinator may dispatch the read-only `unity-acceptance`
subagent with this skill's path, `requirements.md`, `feature-plan.md` and the state
file; it returns the coverage table built from recorded facts only. Class S skips the
subagent. Manual S: the verification response of the single subtask adds the coverage
table, and one developer confirmation records both verification and acceptance.
Automatic S: a short coverage table after `manual_check`, then the developer decision.

In Automatic mode this stage starts after `manual_check` and uses the developer's
manual-check results; cases still `pending_developer` or only `agent_passed` are
limitations, not coverage. Whole-feature acceptance is always the developer's decision
and does not itself publish to Notion or authorize another transition.

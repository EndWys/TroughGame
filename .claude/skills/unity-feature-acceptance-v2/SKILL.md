---
name: unity-feature-acceptance-v2
description: Summarize delivery of a complete TroughGame feature against agreed requirements and obtain developer whole-feature acceptance. Dispatched by the feature coordinator at the acceptance stage. Reuse prior results; do not repeat tests/reviews, write reports or finalize Notion.
disable-model-invocation: true
---

# Whole-Feature Acceptance V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the acceptance stage specifics. The stage answers in chat; its subagents
are `unity-acceptance` and, for the Source Recheck, `notion-requirements`.

## Inputs

Feature ID, accepted `requirements.md` and `feature-plan.md`, relevant decisions and
the coordinator's recorded milestone review and playtest results. This is not another
review or playtest.

## Source Recheck

When the requirements have a Notion source, the coordinator re-reads it once, before
the final developer playtest list is presented (Automatic: before `manual_check`; Manual: at the start of
this stage; Manual S: before the milestone verification response that carries the list). It dispatches `notion-requirements` with the
[intake skill](../notion-feature-requirements/SKILL.md), the source IDs from
`requirements.md` and the question "current rules and acceptance criteria of these
pages and their tasks", then compares the answer with `requirements.md` and
`decisions.md`:

- no difference: record it in one line in `state.yaml` (`results.acceptance.summary`);
- a difference: show the developer both wordings with the delivered behavior and ask
  whether to extend the scope now, plan a separate task or keep the accepted
  requirement. The accepted requirements stay the contract until that answer; a changed
  card alone changes nothing.

If Notion cannot be read, report the recheck as `unavailable` and continue.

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
   gaps, ask only for the missing result or scope decision. In the same message ask
   whether to publish the branch (push, PR into `main`, PR review) and, only when a run
   card is due and the app usage tool is missing, for the current `/usage` values. *(S)*

## Independent Coverage and Modes

For classes M, L and XL the coordinator may dispatch the read-only `unity-acceptance`
subagent with this skill's path, `requirements.md`, `feature-plan.md` and the state
file; it returns the coverage table built from recorded facts only. Class S skips the
subagent. Manual S: the verification response of the single milestone also carries the
final developer playtest and the coverage table; one developer answer records
verification, the developer cases and acceptance. Automatic S: a short coverage table
after `manual_check`, then the developer decision.

Manual mode: this stage starts with the final developer playtest (see
[verification](../unity-feature-verification-v2/SKILL.md), Final Developer Playtest) of
every `pending_developer` case; remarks go to rework before the coverage summary.

In Automatic mode this stage starts after `manual_check` and uses the developer's
manual-check results. Agent cases closed with `agent_passed` count as coverage; cases
still `pending_developer` or agent cases that did not pass are
limitations, not coverage. Whole-feature acceptance is always the developer's decision
and does not itself publish to Notion or authorize another transition.

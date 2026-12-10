---
name: unity-feature-review-v2
description: Review one implemented TroughGame subtask against accepted requirements, architecture and project rules, then obtain developer diff acceptance. Dispatched by the feature coordinator at the review stage. Do not fix code, create reports or start another stage.
disable-model-invocation: true
---

# Feature Review V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the review stage specifics. The stage is read-only and answers in chat only.

## Inputs and Execution

Feature ID, selected `FEAT-*`, accepted requirements, plan and architecture, the
implementation handoff, actual check results and the change set with its comparison
base. The read-only `unity-code-reviewer` subagent runs this skill in both modes; the
coordinator passes it requirements, plan, architecture, the base and check results,
but not the implementer's conclusions.

With focus `network` (L/XL subtasks that change Fusion networking) the review covers
only the Network item of the Review Standard, checked against
[NETWORK_STANDARD.md](../../../docs/NETWORK_STANDARD.md); findings share the subtask's
ID series.

## Task

Apply the [Review Standard](../../../docs/ai-workflow/review-standard.md) to the
subtask's change set against its base: staged and unstaged edits and untracked files
since that base. Earlier accepted subtasks are not this diff.

## Response Standard

1. **Review result:** one line with the number of proposed corrections. *(S)*
2. **Findings:** a table of ID, type, severity, short problem with a file/line or
   asset reference, ordered by severity. IDs are subtask-scoped (`FEAT-01-REV-001`);
   no fixes in this table. *(S)*
3. **Proposed solutions:** for each ID, as the Review Standard's Findings section
   describes. *(S: one or two lines each)*
4. **Developer decision:** which IDs to fix and which solutions are authorized,
   rejected or need clarification. With no findings, ask only to continue. *(S)*

## Completion

- Manual: the coordinator presents the response; the stage completes on the
  developer's decision on findings and acceptance of the reviewed diff. Pending fixes
  or gaps keep it open; later material edits need their own review.
- Automatic: return findings with severity without asking. The coordinator fixes
  `P0`–`P2`, records `P3` as deferred and requests one re-review; at most 2 rounds,
  any open `P0`–`P2` after round 2 is a mandatory stop. With no open `P0`–`P2` and passing
  checks the coordinator commits the subtask. Reviewer approval is `agent_passed`.

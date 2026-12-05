---
name: unity-feature-review-v2
description: Review one implemented TroughGame subtask against accepted requirements, architecture and project rules, then obtain developer diff acceptance. Run only when explicitly dispatched at the new workflow's review stage or directly requested. Do not fix code, create reports or start another stage.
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
only authority and peer roles, RPCs and their frequency, replicated state size,
recipient scope and late-join/reconnect behavior; findings share the subtask's ID series.

## Task

1. Establish the actual change set: staged and unstaged edits, untracked files and
   assets with `.meta` files, against the task's base. Earlier accepted work is not
   this diff; resolve ambiguous boundaries first.
2. Read the diff and surrounding callers and contracts, not only the summary. Compare
   behavior and integration with requirements and architecture; apply AGENTS and the
   relevant standards.
3. Check logic, input and state validation, ownership and dependency direction,
   lifecycle and initialization, cleanup and error paths, contracts; network
   authority, configuration, prefab and scene references and UI bindings where they
   apply. For network changes check transmitted data size, update and RPC frequency,
   redundant replication and recipient scope. Check allocations and algorithmic cost
   against call frequency. Base performance findings on concrete code, never on
   invented measurements.
4. Check every new or changed type and asset against `docs/CONVENTIONS.md` (read the
   matching sections): Script Categories and Suffixes (folder and suffix match the
   role; Static: `Validate*` only in static `*Validation` classes, stateless helpers as
   specifically named `*Utility`), Naming, Member Order, Access Modifiers, Unity
   Resource Naming. `Validate-Architecture` does not cover all of these; a deviation
   is a finding even when the architecture document proposed it.
5. Examine check results and test coverage: missing required evidence is a gap, and
   compilation alone does not prove correctness. Live asset inspection is read-only.
6. Keep only evidence-backed findings; no speculative bugs, invented requirements or
   unrelated refactoring. On re-review inspect the correction and affected
   interactions and keep unresolved findings.

## Response Standard

1. **Review result:** one line with the number of proposed corrections. *(S)*
2. **Findings:** a table of ID, type, severity, short problem with a file/line or
   asset reference, ordered by severity. IDs are feature-scoped (`FEAT-01-REV-001`),
   stable across rounds and never reused; no fixes in this table. *(S)*
3. **Proposed solutions:** for each ID, current → proposed behavior, entities to
   change, the changed call chain as `Object/Class.Method()` — role where it changes,
   a short code change or labeled pseudocode, or asset values for integration fixes,
   and why it resolves the finding. If a fix needs developer input, ask the exact
   question. *(S: one or two lines each)*
4. **Developer decision:** which IDs to fix and which solutions are authorized,
   rejected or need clarification. With no findings, ask only to continue. *(S)*

Severity: `P0` critical (blocks core use or severe loss), `P1` high (substantial
correctness or contract failure), `P2` medium (localized defect or meaningful
performance issue), `P3` low (minor). Justify it by impact; severity alone authorizes
nothing. Missing scope or evidence is a blocker, never a clean result.

## Completion

- Manual: the coordinator presents the response; the stage completes on the
  developer's decision on findings and acceptance of the reviewed diff. Pending fixes
  or gaps keep it open; later material edits need their own review.
- Automatic: return findings with severity without asking. The coordinator fixes
  `P0`–`P2`, records `P3` as deferred and requests one re-review; at most 2 rounds,
  any open `P0`–`P2` after round 2 is a mandatory stop. With no open `P0`–`P2` and passing
  checks the coordinator commits the subtask. Reviewer approval is `agent_passed`.

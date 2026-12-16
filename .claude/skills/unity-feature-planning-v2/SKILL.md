---
name: unity-feature-planning-v2
description: Research existing TroughGame mechanisms and obtain developer acceptance of an ordered, verifiable feature subtask plan. Dispatched by the feature coordinator at the planning stage. Do not design subtask architecture, implement code or start other stages.
disable-model-invocation: true
---

# Feature Planning V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the planning stage specifics.

## Inputs

Feature ID, accepted `requirements.md`, relevant developer decisions and any existing
plan. Unaccepted or materially incomplete requirements are a gap to report. Owned
document: `.ai/features/<feature>/feature-plan.md` from the
[feature plan template](templates/feature-plan.md).

## Task

1. Read the accepted requirements and the applicable architecture and conventions.
   Inspect the code, configuration, assets and tests of the boundaries that matter,
   following callers and implementations. Scene, UI and lifecycle detail belongs to
   architecture and implementation.
2. Identify mechanisms to reuse or extend: names, roles and their effect on the plan.
   Separate observed facts, inferences and open questions; no search dumps or
   inventories of unrelated systems. File paths are optional.
3. Split the work into focused `FEAT-*` subtasks, each reviewable on its own, with an
   observable outcome, scope, related `RQ-*`/`AC-*`, justified dependencies and a
   short note on how its result can be checked (gameplay scenario, asset inspection or
   automated test). Prefer small coherent changes without fragmenting trivial edits;
   do not split only by interfaces, DTOs or files. A subtask is a module with its own
   observable outcome; parts that can only be checked together form one subtask. Cover
   every requirement and add no mechanics outside the contract. Group the subtasks of
   every class into milestones `MS-*`, each with a result the developer can playtest:
   review and agent playtest run once per milestone. Mark the last milestone that changes
   networking as the final network milestone (it runs the `standard` profiles). Keep within the coordinator's
   subtask and milestone limits for the class; to exceed them, state why and ask the
   developer. A blocking design unknown becomes a spike subtask whose result is a
   decision.
4. Resolve unknowns that change scope, ownership, feasibility or order before asking
   for acceptance; leave bounded design details to architecture. For each subtask
   explain the added logic, the operating concept, expected created/changed assets and
   key entities with roles, labelling proposed ones. No signatures, exhaustive file
   lists or estimates.
5. Write `feature-plan.md` and present it.

## Response Standard

1. Research summary: existing mechanisms that affect the plan, reuse or new work and
   why.
2. Each subtask before the table: purpose, concept of how it works, expected assets,
   key existing or proposed entities and their responsibilities. *(S: one short paragraph)*
3. One plan table: milestone, `FEAT-ID`, observable outcome, covered `RQ/AC`, scope, dependencies
   with reason, how to check; explicit order. *(S)*
4. Blocking questions or material risks, if any. *(S)*
5. The acceptance decision requested. *(S)*

No detailed architecture or artificial alternative plans.

## Completion

On an authorized revision preserve completed work, task IDs and prior acceptance; do
not add, remove, split or reorder accepted tasks on your own. Return the document,
task order, open blockers and acceptance basis. Automatic: also self-check that the
order respects dependencies.

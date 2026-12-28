---
name: unity-feature-retrospective-v2
description: Review the completed TroughGame feature-development process and propose a few evidence-based workflow improvements or none. Dispatched by the feature coordinator at the retrospective stage. Do not change rules, reopen implementation, publish to Notion or create reports.
disable-model-invocation: true
---

# Feature Retrospective V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the retrospective specifics. The stage answers in chat and edits nothing,
including `process-history.md`.

## Inputs

`.ai/features/<feature>/process-history.md` (primary source, written by the
coordinator), `state.yaml` and, when present, `state-closed.yaml` (what review and agent
playtest caught, repeated stages) and `run-card.md`, the same two state files of the two
latest earlier features (only for repeated mistakes), explicit developer feedback and the
sources the history references. The subject is the process, not the game code.

## Task

1. Compare the review and playtest findings, deferred ones included, across this
   feature's milestones and with the `state.yaml` and `state-closed.yaml` of the two
   latest earlier features. The same kind of mistake at least twice is a repeated mistake.
2. Find concrete process problems that caused unnecessary work, unclear decisions,
   repeated corrections, inconsistent responses or avoidable tool or context use.
   Missing history is not proof of a clean process; state the evidence limit rather
   than reconstructing events.
3. Separate a correctable workflow problem from a one-off bug, a resolved issue or an
   impression. An ignored existing rule may need a targeted clarification, not a copy.
4. Propose at most three improvements, each with the problem, its evidence, the exact
   change, the owning file and the expected benefit. For a repeated mistake choose the
   change by [Repeated Mistakes](../../../docs/ai-workflow/review-standard.md#repeated-mistakes).
   Prefer small corrections and removals; no new documents or gates without demonstrated need.
   With nothing supported, say so.

## Response Standard

1. **Process result:** one sentence: whether improvements were found and how many.
2. **Proposals:** separate `RET-*` entries (not a table): problem and evidence, the
   suggested change or removal and its target, expected effect without invented
   numbers.
3. **Developer decision:** which proposals to accept, reject or defer, and whether to
   finish the workflow. Accepting a proposal does not implement it.

Class S, and class M without process events: no separate stage, but still a short check
before the one line in the final report. From the state files of step 1 and the
conversation check for repeated mistakes, repeated stages or scenario runs, review rounds
and developer interventions, and that the final report has no question the developer
still had to raise. Name each gap
as a one-line `RET-*` proposal with its target file, or write "none".
Automatic mode: no separate stop; append the proposals (or "none") to the final
feature report. An approved change is separate authorized work, never a self-edit here.

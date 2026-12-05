---
name: unity-feature-requirements-v2
description: Prepare and obtain developer acceptance of a TroughGame feature's behavior, scope and acceptance criteria. Dispatched by the feature coordinator at the requirements stage. Read project facts as needed, but do not design architecture or start other stages.
disable-model-invocation: true
---

# Feature Requirements V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the requirements stage specifics.

## Inputs

Feature ID, selected specification or text, developer answers and any existing
requirements. Owned document: `.ai/features/<feature>/requirements.md` from the
[requirements template](templates/requirements.md).

## Notion Source Selection

When the developer selects Notion as a source, this stage owns the intake, directly
invoked or coordinator-driven. Reuse a supplied usable packet for the selected sources.
Otherwise dispatch the `notion-requirements` subagent (this stage's only subagent) with
the repository root, the absolute path of
[notion-feature-requirements](../notion-feature-requirements/SKILL.md), the selected
source URLs/IDs or titles and only the necessary feature context and questions. An
ambiguous title needs source selection, not a guess. Incomplete intake may request only
the missing source; do not re-read usable sources on resume or ordinary edits. Missing
access blocks source-dependent work. Local documents and developer text need no Notion. An accepted
spike report (`.ai/spikes/<id>/spike.md` on its `spike/*` branch) is a valid source; cite
branch, commit and path.

## Task

1. Research first. Read the sources, existing requirements and the project facts needed
   to understand current behavior (mechanics, scenes, input, network authority).
   Reading facts is allowed; designing a solution is not. Keep a source for each
   requirement (document section, URL, project file or developer statement) and
   separate facts from interpretation.
2. Write short, stable `RQ-*` requirements and observable `AC-*` criteria linked to
   them. A criterion describes conditions, action and expected behavior, not the
   presence of a class or asset. Mark newly derived criteria as proposals until
   accepted. Do not invent mechanics or turn guesses into scope.
3. Build a readiness list: each point is clear (sourced), assumed (state it) or open.
   Ask only about points that change behavior, scope or acceptance, in **one**
   AskUserQuestion round with concrete options, recommended first. With no source
   describing the feature at all, ask for one before writing anything speculative.
4. Write `requirements.md`; keep unresolved material questions visible.
5. Present the proposal and resolve feedback within this stage.
   - Manual, or class L/XL in any mode: request acceptance or corrections and stop.
   - Class XL: reference the design document instead of copying it; keep only the
     RQ/AC this feature delivers.
   - Automatic, class S: when nothing is open, return `agent_passed` without stopping.
   - Automatic, class M: stop only when material assumptions remain; otherwise return
     `agent_passed` with the assumptions listed for the manual check.

## Response Standard

1. Goal: the expected game outcome in one or two sentences. *(S)*
2. Requirements: each `RQ-*`, its behavior or constraint and source. *(S)*
3. Acceptance criteria: each `AC-*`, the observable condition and related `RQ-*`. *(S)*
4. Scope boundaries, dependencies and blocking questions, if any. *(S)*
5. The acceptance decision requested. *(S)*

No implementation inventories, architecture options, invented estimates or raw
source dumps.

## Completion

Return the document path, open questions and the actual acceptance basis. The stage
is accepted only after material questions are resolved and the developer accepts the
content.

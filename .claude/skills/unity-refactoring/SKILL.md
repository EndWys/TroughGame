---
name: unity-refactoring
description: Investigate a TroughGame refactoring problem or assess the developer's proposed plan and agree a concrete solution. Developer-invoked only, started by /unity-refactoring.
disable-model-invocation: true
argument-hint: "[problem or proposed plan]"
---

# Manual Refactoring

Invocation follows [AGENTS.md](../../../AGENTS.md) Skill Selection; once started,
continue the same process across feedback and resume. The result is an agreed
refactoring solution. Accepting it does not authorize implementation. Intended
observable behavior is preserved; a requested behavior change is a separate developer
decision.

## Task

1. Establish the problem, the desired improvement, the affected area and the behavior
   or contracts that must not change. Separate the reported symptom, a suggested cause
   and confirmed evidence.
2. Inspect the relevant implementation, callers, dependencies and current Git changes,
   including Unity assets, initialization or serialization boundaries when affected.
   Stay on the problem and its consequences. A developer plan is assessed for
   feasibility, benefit, compatibility and gaps: reuse sound decisions, name concrete
   faults, neither endorse it blindly nor restart a broad investigation.
3. Ask focused questions only about what inspection cannot establish, and keep
   researching meanwhile. A diagnostic probe or change not already authorized needs
   permission. Research is sufficient when the mechanism is supported, scope and
   invariants are clear, the proposal is feasible and no open choice blocks it.
4. Choose proportionate transformations from the [technique guide](references/techniques.md),
   by their established names; describe a custom transformation plainly without
   inventing a name. Name a design pattern only when it explains the resulting
   structure and solves a concrete need.
5. Present the proposal and refine the same proposal from feedback. Agreement is the
   developer's actual decision, never silence or the mention of a technique.

## Response Standard

For a ready proposal, in order:

1. **Problem:** the mechanism, its evidence and the development difficulty, with
   entity/method names and links.
2. **Goal and preserved behavior:** the structural improvement and the observable
   results, public contracts or data compatibility to keep.
3. **Techniques and pattern:** what applies where and why; a custom transformation;
   the pattern or "none needed"; for a developer plan, whether it fits and what to
   correct.
4. **Concrete solutions:** a numbered list in execution order. Each item: a short
   action title; current → proposed organization of the entities, methods,
   responsibilities or dependencies; how it resolves the problem; a changed call chain
   or a short labeled code/pseudocode fragment when it clarifies; dependencies on
   earlier items. Split large work into reviewable parts; no invented detail for
   trivial edits.
5. **Result verification:** signs that the goal is met and the planned checks of
   preserved behavior (only relevant ones, described as planned).
6. **Developer decision:** accept or correct the exact solution; remaining choices;
   implementation is a separate permission.

Without enough evidence, report the established facts, the focused questions and the
next investigation instead of a proposal built on assumptions.

## Output and Implementation

The proposal lives in chat; create a working document only on request and update that
same document. Temporary evidence goes to ignored `.ai/evidence/`. No workflow state,
reports, Notion or subagents. Inside an active feature, keep its scope and return the
proposal to that feature without a new FEAT or state.

After a separate implementation permission, apply the agreed numbered changes within
scope, run the applicable checks and report actual changes, the achieved improvement
and verification results. A material change to the solution goes back to the
developer before that edit. Commit, push and merge follow [AGENTS.md](../../../AGENTS.md).

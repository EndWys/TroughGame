---
name: unity-feature-architecture-v2
description: Design and obtain developer acceptance of a technical solution for one agreed TroughGame feature subtask. Dispatched by the feature coordinator at the architecture stage. Do not implement, rewrite the feature plan or start another stage.
disable-model-invocation: true
---

# Feature Architecture V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the architecture stage specifics.

## Inputs

Feature ID, selected `FEAT-*`, accepted `requirements.md` and `feature-plan.md`,
relevant decisions. Check that the subtask is in the accepted plan and its
prerequisites exist. Owned document:
`.ai/features/<feature>/subtasks/<subtask>/architecture.md` from the
[architecture template](templates/architecture.md).

## Task

1. Inspect the subtask's actual integration points: scripts, types, assets, objects
   and callers. Follow AGENTS, architecture rules and naming; use scene, UI and
   lifecycle guidance only where needed. Reuse planning findings.
2. Explain current behavior and the proposed change: entities, roles and ownership,
   what is reused, changed or created, and each key execution chain from trigger to
   observable result. Choose one coherent solution; no speculative extension points or
   alternatives without a real tradeoff.
3. Specify the boundaries implementation must respect: affected scripts, types and
   assets, dependency direction, significant data and contracts. Show signatures or
   serialized fields where they determine integration, and short illustrative code for
   key decisions; no full implementations. Name the owning context and feature.
   Place and name every proposed type by `docs/CONVENTIONS.md` Script Categories and
   Suffixes (for example `Validate*` only in static `*Validation` classes).
4. Cover relevant runtime details: DI and initialization, readiness and cleanup,
   subscriptions and async work, network authority and peer roles, serialized
   references, UI state ownership. For runtime UI use `unity-ui-toolkit` for the
   architecture and resource proposal within this stage only. For Fusion network code
   use `unity-networking`: an authority table, replicated fields, input and spawn path,
   tick/render split and network cases, by `docs/NETWORK_STANDARD.md`.
5. State how to verify the behavior: automated checks and runtime scenarios with
   expected outcomes. Name the observable state an agent playtest can check (accessor,
   component field, event) and, for class L/XL, the PlayMode regression tests for key
   `AC-*`. Resolve unknowns that affect behavior, ownership or integration first.
6. Write `architecture.md` (class S: a few lines) and present it.

## Response Standard

A concise preview the developer can judge before code exists:

1. **Subtask and scope:** the FEAT, its result and boundary.
2. **Expected behavior:** current → proposed, with consequential conditions.
3. **Entities:** scripts/types, prefabs and other assets with state (`reuse`, `change`,
   `new`), role or change, owner and important contracts or references.
4. **Decisions and risks.**
5. **Verification:** checks and expected observable results, including agent
   playtest observables.

Full answer adds:

- **Key execution chains:** trigger → entities and actions → state change or result;
  every distinct chain.
- **Key code or pseudocode:** the few most important decisions, each with a short
  explanation.
- **Dependencies and runtime details:** why and how this subtask uses each key dependency
  and its contract; ownership, initialization, lifetime, network roles, UI.

Do not repeat the feature plan or generic checklists.

## Completion

Read-only Unity CLI inspection is allowed; do not modify objects to test a design.
Return the document, open blockers and acceptance basis.

---
name: unity-feature-implementation-v2
description: Implement one agreed TroughGame subtask from its accepted architecture and report actual changes and technical checks. Dispatched by the feature coordinator at the implementation stage. Do not redesign, start review/acceptance or create workflow reports.
disable-model-invocation: true
---

# Feature Implementation V2

Follow [Common Stage Rules](../unity-feature-development-v2/stage-rules.md); this file
adds only the implementation stage specifics. This stage edits code, assets, scenes
and tests and runs the technical checks; it does not commit, call Notion or dispatch
subagents. The coordinator's Delegation and Models table says when `unity-implementer`
runs the whole stage; that agent follows this skill unchanged.

## Inputs

Feature ID, selected `FEAT-*`, accepted requirements, plan and this subtask's
`architecture.md`, relevant decisions. Output: the scoped code, asset and test diff
and actual check results; no implementation document.

## Task

1. Inspect the current implementation and Git changes first. Preserve unrelated and
   staged user changes; resolve overlapping edits before touching them. Do not
   regenerate the plan or architecture.
2. **Code:** implement the agreed logic, data and contracts, including DI
   registrations, initialization and lifecycle. Routine details inside the accepted
   design need no approval. No neighboring features or unrelated refactoring; a change
   to agreed ownership, contracts, behavior or scope returns to the coordinator first.
3. **Assets and Unity integration:** create or update the agreed configuration,
   prefabs and scene objects with components, hierarchy, serialized values and
   references, following placement and scene standards. Use the installed Unity CLI
   skill with explicit project targeting; preserve GUIDs and `.meta` files. Missing
   Editor access blocks dependent asset work, not independent code work.
4. **UI:** for runtime UI use [unity-ui-toolkit](../unity-ui-toolkit/SKILL.md) for
   implementation and its UI checks, within the accepted architecture. **Network:** for
   Fusion code use [unity-networking](../unity-networking/SKILL.md) and its checklist.
5. Run the technical checks below. Fix failures caused by this change within the
   accepted solution and repeat them; report a failed assumption or design change
   instead of patching around it. Ordinary corrections stay in this subtask.
6. Compare the diff with the architecture and task boundary; remove owned temporary
   diagnostics and generated files. This is not the review stage.

## Technical Checks

Run the AGENTS checks: strict architecture validation and `git diff --check`;
`dotnet build` only as the AGENTS fallback when the Editor is unavailable. After
runtime, source or asset changes run
`Tools/AI/validate-unity.ps1` against the connected Editor for compilation and the
relevant EditMode tests, filtered to the change (`-Filter` takes one test name or
namespace prefix; run once per filter). When the subtask adds or changes PlayMode tests, or
changes behavior an existing one covers, run those tests by `-Filter`. These are the
light checks of a subtask: the full PlayMode set and agent playtests run once, at
milestone verification.
Add regression tests, PlayMode ones included, where they meaningfully protect the
change. Keep actual outcomes for the coordinator's state; automated tests do not
replace the developer's playtest.

## Response Standard

Describe the actual implementation, not the design proposal (Automatic: only the *(S)*
items, see Common Stage Rules, Response):

1. **Implementation brief:** the subtask, the new or changed functionality and how it
   works, in a short paragraph; no check statuses. *(S)*
2. **Important details:** each main mechanism, what triggers it, how it processes
   state and what it produces. *(S: two or three bullets)*
3. **Call chains:** each key runtime flow as an ordered list of
   `Object/Class.Method()` — its role, using real methods; mark callbacks and events.
4. **Objects and scripts:** a table of entity, file link, state (`new`, `changed`,
   `reused`, `removed`), role or change, usage; scripts and Unity objects in separate
   tables. *(S)*
5. **Unity integration:** for each new or changed prefab or scene, a compact tree of
   relevant GameObjects and components, new items marked, important assignments as
   owner.component.field → target; then tables of created and changed assets (name,
   type, purpose, where used).
6. **Key implemented code:** the fragments that show the core behavior, each with a
   title, file link with line, a focused code block and a plain explanation.
7. **Blocking or remaining issues:** only unresolved errors, incomplete integration,
   unavailable mandatory checks or open design decisions, with impact and action. *(S)*

Use the same entity names across sections; no pasted classes or diffs.

## Completion

Report ready only when the agreed integration is complete and required checks pass;
otherwise return what is implemented, the exact failed or unavailable work and its
impact. A handoff does not accept the diff. Manual: the subtask completes on the
developer's acceptance of the diff. Automatic: with the light checks passed the
coordinator commits the subtask and continues; review happens at the milestone.

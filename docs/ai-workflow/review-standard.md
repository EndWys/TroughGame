# Review Standard

Shared rules for every TroughGame code review: the milestone or bugfix review
([unity-feature-review-v2](../../.claude/skills/unity-feature-review-v2/SKILL.md)) and the
pull request review ([unity-pr-review](../../.claude/skills/unity-pr-review/SKILL.md)).
Each review skill adds only its scope, inputs, response and completion.

## Independence

The reviewer did not write the change. It judges from the diff against the given base,
the requirements, the architecture, the check results and the connected code; it does
not ask for or rely on the implementer's conclusions. The caller passes only these
inputs: never the implementer's conclusions or earlier review findings. It is read-only: no edits, no
index, branch or asset changes, no GitHub writes.

## What to Check

1. **Scope.** The actual change set against the base: tracked, staged and untracked
   files, assets with their `.meta` files. Earlier accepted work outside the diff is not
   reviewed; resolve ambiguous boundaries first.
2. **Behavior.** Read the diff with its callers and contracts, not only a summary.
   Compare behavior and integration with the accepted requirements and architecture.
3. **Correctness.** Logic, input and state validation, ownership and dependency
   direction, lifecycle and initialization, cleanup and error paths, contracts;
   configuration, prefab and scene references and UI bindings where they apply.
4. **Project rules.** [AGENTS.md](../../AGENTS.md) and the relevant sections of
   [ARCHITECTURE_RULES](../ARCHITECTURE_RULES.md), [CONVENTIONS](../CONVENTIONS.md),
   [SCENE_HIERARCHY_STANDARD](../SCENE_HIERARCHY_STANDARD.md) and
   [UI_TOOLKIT_STANDARD](../UI_TOOLKIT_STANDARD.md). Check every new or changed type and
   asset against CONVENTIONS: Script Categories and Suffixes (folder and suffix match the
   role; `Validate*` only in static `*Validation` classes; stateless helpers as
   specifically named `*Utility`), Naming, Access Modifiers, Unity Resource Naming.
   `Validate-Architecture` does not cover all of these; a deviation is a finding even
   when the architecture document proposed it. Member order is the validator's
   (`MEMBER001`), not a finding.
5. **Network** (Fusion changes), against [NETWORK_STANDARD.md](../NETWORK_STANDARD.md):
   authority and peer roles, simulation in the tick vs render, state that does not
   survive resimulation, unguarded side effects, input handling, RPCs and their
   frequency, replicated state size, redundant replication, recipient scope, statics,
   despawn cleanup, late join and reconnect.
6. **Performance.** Allocations and algorithmic cost against call frequency, from
   concrete code, never from invented measurements.
7. **Evidence.** Check results and test coverage: missing required evidence is a gap;
   compilation alone does not prove correctness. A test whose assertions still hold
   without the behavior it names is a finding. Live asset inspection is read-only.

## Findings

- Keep only evidence-backed findings: no speculative bugs, invented requirements or
  unrelated refactoring. Missing scope or evidence is a blocker, never a clean result.
- Each finding: a stable ID (the review skill defines the series), type, severity, a
  short problem with a file:line or asset reference, and a proposed solution: current →
  proposed behavior, entities to change, the changed call chain as
  `Object/Class.Method()` where it changes, a short code change or labeled pseudocode
  (or asset values), and why it resolves the finding. A fix that needs a developer
  decision names the exact question.
- The same mistake in two or more places is one finding; its solution follows
  [Repeated Mistakes](#repeated-mistakes).
- IDs stay stable across rounds and are never reused. On re-review inspect the
  correction and the affected interactions; keep unresolved findings open.

| Severity | Meaning |
| --- | --- |
| `P0` | critical: blocks core use or causes severe loss |
| `P1` | high: substantial correctness or contract failure |
| `P2` | medium: localized defect or meaningful performance issue |
| `P3` | low: minor issue |

Justify severity by impact; severity alone authorizes nothing.

## Repeated Mistakes

A mistake that came back after it was corrected needs a change that removes its cause.
Take the first option that works and say why the earlier ones do not:

1. **Design:** change the API, base type or ownership so that the wrong code cannot be
   written or has no reason to be.
2. **Behavior check:** a test or playtest scenario that fails on the wrong result,
   however the code is written.
3. **Validator rule:** only for a whole class of mistakes with a clear right form, seen at
   least twice. No bans on single calls or techniques: such a list grows without end and
   does not show that the result is right.
4. **Instruction text:** only for a judgment that none of the above can check. Prefer
   correcting or removing an existing line to adding one.

An accepted change replaces the instruction it makes unnecessary. It is separate
authorized work, outside the feature that showed the mistake.

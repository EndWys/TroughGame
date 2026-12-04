---
name: unity-feature-development-v2
description: Coordinate the new TroughGame feature workflow only when explicitly invoked by the developer. Route one stage at a time to its skill in Manual or Automatic mode, delegating only to authorized roles. Never start implicitly or substitute the legacy workflow.
disable-model-invocation: true
argument-hint: "[feature name or resume <feature>]"
---

# Feature Workflow Coordinator V2

## Entry and Scope

Start only on a direct developer command to use this new workflow. Developing this
skill pack is not a command to start a game feature. Do not load the legacy
`unity-feature-development` workflow or its references as a fallback.
After the initial invocation, continue the same feature without repeated invocation.

This skill owns routing, mode, task class, the compact `state.yaml`, optional
`decisions.md` and `process-history.md`, not requirements, design, implementation or
stage-specific response formats. Stage skills are manual-only: read the stage
`SKILL.md` by path (Read), do not call it through the Skill tool. After context
compaction, re-read `state.yaml` and the current stage `SKILL.md` before continuing.

## Mode and Task Class

At the start of a new feature ask once, in one AskUserQuestion round:

- **Mode**: `manual` (stop for developer acceptance after every stage) or
  `automatic` (proceed without "continue?" questions up to `manual_check`).
- **Task class**: propose one from the signals below with a one-line reason; the
  developer confirms. The highest matching signal decides.

| Class | Signals | Route |
| --- | --- | --- |
| S | 1–3 files; no networking, scene/prefab structure or new contracts | short requirements; one subtask; architecture in a few lines; independent review; acceptance merged with verification; retrospective as one line in the final report |
| M | one mechanism; several files, assets or prefabs; no new network contracts | all stages; retrospective as one line unless `process-history.md` has events |
| L | several systems; network authority or replication; new contracts or data; scene changes | all stages; requirements always confirmed by the developer; planning and architecture by `unity-planner`; network review pass for Fusion changes |
| XL | a whole game system or epic; needs a design document; unknowns need a prototype; more than about six subtasks | as L, plus milestones (below) |

Class XL: requirements reference the design document (GDD/Notion page) instead of
copying it and keep only the RQ/AC this feature delivers. Planning groups the `FEAT-*`
subtasks into milestones `MS-*`, each ending in a playable or observable result; the
coordinator adds a developer playtest checkpoint after every milestone. The first
architecture of each milestone stops for developer acceptance in both modes. An
unknown that blocks the design becomes an explicit spike subtask whose result is a
decision, not production code.

Record `mode`, `task_class` and `mode_authorization` (quote or message reference) in
state. Change mode or class only by developer command; propose reclassification when
the scope grows. Developer-added stops go to `checkpoints` (for example "playtest after
FEAT-02"). For class L, propose such a checkpoint when the next subtask depends on
unverified network behavior.

Permission mode: Manual expects the `default` permission mode (the `stage-gate` hook
denies early `Assets/` edits under `auto`, `acceptEdits`, `dontAsk` or
`bypassPermissions`). Automatic works in `acceptEdits` or `auto`, never
`bypassPermissions`. If the session's mode does not match, tell the developer once at
the start.

Existing features with `schema_version: 1` (for example `combat-system`): on resume
ask mode and class, add the schema 2 fields, keep every accepted result and decision.
Never migrate silently.

## Stage Route

| Stage | Skill | Result before transition |
| --- | --- | --- |
| `requirements` | `unity-feature-requirements-v2` | Agreed behavior, scope and acceptance criteria |
| `planning` | `unity-feature-planning-v2` | Project research and an ordered subtask plan |
| `architecture` | `unity-feature-architecture-v2` | Technical solution for the current subtask |
| `implementation` | `unity-feature-implementation-v2` | Implemented subtask and actual technical check results |
| `review` | `unity-feature-review-v2` (via `unity-code-reviewer`) | Findings resolved; diff accepted (Manual) or no open P0–P2 (Automatic) |
| `verification` | `unity-feature-verification-v2` (agent playtest via `unity-playtester`) | Manual: playtest accepted. Automatic: cases collected, agent playtest and available checks run |
| `manual_check` | this skill (Automatic only) | Developer manual check of the whole feature |
| `acceptance` | `unity-feature-acceptance-v2` | Whole-feature coverage and developer readiness acceptance |
| `notion_finalization` | `notion-feature-finalization` (via `notion-finalizer`) | Verified synchronization or not applicable |
| `retrospective` | `unity-feature-retrospective-v2` | Brief process proposals, or none |

Repeat architecture → implementation → review → verification for each planned
subtask. Then: Manual → acceptance; Automatic → `manual_check` → acceptance. Then
notion_finalization → retrospective → complete. Plan changes require an explicit
developer decision; do not add a plan-update stage.

### Behavior by Mode

| Stage | Manual | Automatic |
| --- | --- | --- |
| requirements | developer accepts the document | research, then one question round only on unclear points. S: no stop when clear; M: stop on material assumptions; L/XL: always stop |
| planning, architecture | developer accepts the document | write it (L/XL: `unity-planner`), self-check RQ/AC coverage, set `agent_passed`, continue; XL: the first architecture of each milestone stops |
| implementation | permission to enter | implement and run all technical checks |
| review | developer decides each finding | independent reviewer; fix P0–P2, record P3; at most 2 rounds; then local commit |
| verification | agent playtest first, then the developer playtests the subtask | agent playtest and EditMode/PlayMode checks; `agent_failed` returns to implementation; collect `CASE-*` as `pending_developer` |
| manual_check | — | **stop**: all pending cases, what was not verified, list of commits |
| acceptance | developer acceptance | independent coverage summary + developer decision after manual check |
| notion_finalization | permission to enter | only after acceptance and a separate explicit "yes" |
| retrospective | developer decides proposals | short proposals in the final report, no separate stop, no self-editing of the process |

### Mandatory Stops in Automatic

Stop, record the blocker and ask the developer when any of these occurs:

- a change to accepted requirements, scope or contracts; a conflict with `docs/` standards;
- a new package or `.asmdef`, moving `ProjectContext.prefab`, changes to shared
  PanelSettings or ProjectSettings;
- deleting assets this feature did not create; mass scene or prefab changes;
- the Editor is unavailable for a required operation (finish independent code work first);
- checks still fail after 2 fix attempts, or P0/P1 remain after 2 review rounds;
- an agent playtest reports `project_changed` (exit 7);
- UI without a design source;
- push, PR, merge, release or any Notion write;
- a developer checkpoint from `checkpoints`.

## Dispatch and Transitions

1. Identify the feature and current stage from the developer's instruction and local
   records. For a new feature, copy the [state template](templates/state.yaml) to
   `.ai/features/<feature>/state.yaml`, set its ID, mode, class and authorization. On
   resume, read state and only the artifacts the stage needs; do not replay accepted work.
2. Permission to enter the stage:
   - Manual: initial invocation permits requirements; later permission must name the
     next stage or clearly authorize continuing. Acceptance alone is not permission.
   - Automatic: `mode_authorization` covers transitions up to `manual_check` except
     mandatory stops. After `manual_check`, require developer decisions as in Manual.
   Preserve already granted permission; do not ask for it again.
3. Read the stage skill at `.claude/skills/<skill-name>/SKILL.md`. Pass the feature,
   mode, class, current subtask, relevant approved inputs and scope. Missing skill or
   mandatory input: report the exact gap and stop dependent work.
4. Let that skill produce its result and checks. Do not duplicate its instructions,
   response or report in the coordinator.
5. Record the material result and developer decision in state. Manual: name the next
   stage and wait. Automatic: continue unless a mandatory stop applies. Passing checks,
   silence and an agent's recommendation are never developer acceptance; agent-checked
   results get `agent_passed`, never `accepted`.

Feedback requesting a correction authorizes that return within existing scope. A
failed check alone does not authorize changing stage or scope. Keep the same subtask;
do not start `unity-bugfix`, create a new task, or replace the accepted plan.

## Delegation and Models

Selecting this workflow authorizes only these subagents (`.claude/agents/`):

| Role | Who | Model / effort | When |
| --- | --- | --- | --- |
| Coordinator, requirements, S/M planning and architecture, default implementation | main session | session model; Sonnet recommended | always |
| Planning and architecture | `unity-planner` | sonnet / high | L and XL |
| Delegated implementation | `unity-implementer` | sonnet / medium | large M/L/XL subtasks; by default the coordinator implements |
| Independent review | `unity-code-reviewer` | sonnet / medium; pass effort `high` for L/XL | review stage, both modes; one reviewer per subtask round |
| Network review pass | `unity-code-reviewer` with focus `network` | sonnet / medium | L/XL subtasks that change Fusion networking: authority, RPCs, replicated state |
| Agent playtest | `unity-playtester` | sonnet / medium | verification stage, both modes, all classes (scope by class); also rework and bugfix retests |
| Coverage check | `unity-acceptance` | haiku / low | M/L/XL acceptance; not for S |
| Notion intake | `notion-requirements` | sonnet / low | requirements with a selected Notion source |
| Notion finalization | `notion-finalizer` | sonnet / low | notion_finalization |

Use Opus only when the developer asks for it in this feature; then pass it as the
per-invocation model of `unity-planner` (XL decomposition or architecture) or ask the
developer to switch the session model. Never escalate on your own. Record a model
override or a substituted role in `process-history.md`.

A subagent starts with an empty context. Pass it the absolute path of the stage
`SKILL.md`, the feature/subtask IDs, mode, class and the paths of the artifacts it needs.
`unity-planner` writes `feature-plan.md` or the subtask's `architecture.md`; the
coordinator presents the result and records acceptance as for its own documents.
The reviewer receives requirements, architecture, the comparison base and check
results, but not the implementer's conclusions. The coordinator records the
returned result in state; subagents do not write workflow state.

## Commits

- Manual: one scoped local commit per subtask after developer diff acceptance,
  required playtest acceptance and passing applicable checks.
- Automatic: one scoped local commit per subtask after independent review with no
  open P0–P2 and passing applicable checks. Record the commit in state.
- Stage only the subtask's paths and related records. Push, PR, merge, release and
  Notion writes need the manual check and a separate explicit developer "yes".

## Rework After Manual Check

Developer remarks after `manual_check` (or after verification in Manual) go to
[unity-feature-rework](../unity-feature-rework/SKILL.md): record them verbatim,
classify as defect / misread / new, repeat only affected checks.

## Files and Project Rules

Follow AGENTS and the applicable architecture, naming, scene and UI standards. Read
standards by relevant sections; do not load all standards/references on every handoff.

Use only the agreed feature files under `.ai/features/<feature>/`: `state.yaml`,
`requirements.md`, `feature-plan.md`, optional `decisions.md`/`process-history.md`, and
`subtasks/<subtask>/architecture.md`. Requirements, planning and architecture skills
own their documents; the coordinator alone writes state, decisions and process history.
Do not copy full artifacts into state or create extra reports, journals, templates
or scripts. Tool evidence belongs in ignored `.ai/evidence/`. Preserve existing
records and unrelated Git changes. Workflow CHANGELOG records workflow changes,
not feature progress.

## State and Decisions

Follow the compact format and field rules in the [state template](templates/state.yaml).
Keep stage/subtask, accepted outcomes, brief check results and next action current.
Add only planned subtasks; preserve their IDs. Store review dispositions and developer
playtest observations when needed to resume and establish final coverage. For
accepted documents, reference their acceptance basis instead of duplicating it.
Record permission for the next action separately from acceptance of the last result.
Store process events only in `process-history.md`.

Create `decisions.md` from the [decision template](templates/decisions.md) only for a
significant accepted product/design decision. Keep choice, reason, impact and human
confirmation; no routine approval ledger or unaccepted options. Append stable `DEC-*`
records, marking an old record superseded when a new accepted decision replaces it.

## Process History

Create `.ai/features/<feature>/process-history.md` from the
[process history template](templates/process-history.md) only at the first significant
process event. Record developer-reported instruction/response problems, avoidable
returns or repeated corrections, consequential tool blockers, mandatory stops in
Automatic and agreed process adjustments. Do not log routine commands, code edits,
successful checks, normal approval waits or approvals recorded elsewhere.
The coordinator is the sole writer; retrospective reads it. Keep it local.

## Existing Specializations

At requirements, pass selected sources and any existing Notion packet to
`unity-feature-requirements-v2`; that stage alone owns Notion intake through the
`notion-requirements` subagent. At finalization only, dispatch `notion-finalizer` after
whole-feature acceptance and an explicit "yes". The main agent never calls Notion MCP.
`unity-ui-toolkit` may supply UI guidance inside the current stage; it does not create
a parallel workflow or authorize a transition.

Complete only after the planned subtasks, whole-feature acceptance, finalization or
its explicit not-applicable result, and retrospective are finished. Preserve accepted
development on publication failure; retry only the pending finalization.

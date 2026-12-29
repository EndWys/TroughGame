---
name: unity-feature-development-v2
description: Coordinate the TroughGame feature workflow started by /unity-feature-development-v2. Route one stage at a time to its skill in Manual or Automatic mode, delegating only to authorized roles.
disable-model-invocation: true
argument-hint: "[feature name or resume <feature>]"
---

# Feature Workflow Coordinator V2

## Entry and Scope

Invocation follows [AGENTS.md](../../../AGENTS.md) Skill Selection; developing this skill
pack is not an invocation. Once started, continue the same feature across turns.

This skill owns routing, mode, task class, the compact `state.yaml`, optional
`decisions.md` and `process-history.md`. Rules shared by all stages (ownership,
documents, default prohibitions, response length by class, statuses) are in
[Common Stage Rules](stage-rules.md). Stage skills have model invocation disabled:
read the stage `SKILL.md` by path, never through the Skill tool. After context compaction, re-read
`state.yaml` and the current stage `SKILL.md` before continuing.

## Mode and Task Class

At the start of a new feature ask once, in one AskUserQuestion round:

- **Mode**: `manual` (stop for developer acceptance after every stage) or
  `automatic` (proceed without "continue?" questions up to `manual_check`).
- **Task class**: propose one from the signals below with a one-line reason; the
  developer confirms. The highest matching signal decides.
- **Task ID** for the branch name (`tg-<n>`, see git-flow), unless the request already
  gives it.

| Class | Signals | Route |
| --- | --- | --- |
| S | 1–3 files; no networking, scene/prefab structure or new contracts | short requirements; one subtask; architecture in a few lines; independent review; acceptance without `unity-acceptance` (Manual: merged into the verification response); retrospective as one line in the final report after the short check of the retrospective skill |
| M | one mechanism; several files, assets or prefabs; no new network contracts | all stages; retrospective as one line (same check) unless `process-history.md` has events |
| L | several systems; network authority or replication; new contracts or data; scene changes | all stages; requirements always confirmed by the developer; planning and architecture by `unity-planner`; network review pass for Fusion changes |
| XL | a whole game system or epic; needs a design document; unknowns need a prototype; more than about six subtasks | as L, plus the XL rules (below) |

Every class groups its `FEAT-*` subtasks into milestones `MS-*`, each ending in a
playable or observable result. A subtask is the unit of architecture and implementation;
a milestone is the unit of independent review and agent playtest. Planning keeps within
these limits and exceeds them only with the developer's accepted reason:

| Class | Subtasks | Milestones |
| --- | --- | --- |
| S | 1 | 1 |
| M | up to 3 | 1 |
| L | up to 6 | up to 2 |
| XL | up to 12 | up to 5 |

Class XL: requirements reference the design document (GDD/Notion page) instead of
copying it and keep only the RQ/AC this feature delivers. Automatic adds no stops for
XL: developer cases wait for `manual_check`, and the developer adds a stop through
`checkpoints` when wanted. An unknown that blocks the design becomes an explicit spike
subtask whose result is a decision, not production code.

Record `mode`, `task_class` and `mode_authorization` (quote or message reference) in
state.

Change mode or class only by developer command; propose reclassification when the
scope grows and record it in `class_history`. Developer-added stops go to `checkpoints`
(for example "playtest after FEAT-02"). For class L, propose such a checkpoint when the
next subtask depends on unverified network behavior.

Permission mode: Manual runs in `default`; Automatic in `acceptEdits` or `auto`; never
`bypassPermissions`. Before implementation the `stage-gate` hook asks before `Assets/`
edits of the current Manual feature; under `auto`, `acceptEdits`, `dontAsk` and
`bypassPermissions` it denies them, because those modes could approve without the developer. A denial means the stage has no
permission for `Assets/` yet.

## Stage Route

Per milestone: for each of its subtasks architecture → implementation (with light
checks), then one review and one verification of the whole milestone. A subtask gets no
reviewer and no playtest of its own; the developer may request either by command
(record it in `checkpoints`). Then Manual → acceptance; Automatic → `manual_check` → acceptance. Then
notion_finalization → retrospective → complete. Plan changes need an explicit developer
decision; there is no plan-update stage.

| Stage | Skill (role) | Manual | Automatic |
| --- | --- | --- | --- |
| `requirements` | `unity-feature-requirements-v2` | developer accepts the document | one question round only on unclear points. S: no stop when clear; M: stop on material assumptions; L/XL: always stop |
| `planning`, `architecture` | `unity-feature-planning-v2`, `unity-feature-architecture-v2` (L/XL: `unity-planner`) | developer accepts the document | self-check RQ/AC coverage, `agent_passed`, continue |
| `implementation` | `unity-feature-implementation-v2` | permission to enter; developer accepts the subtask diff | implement, run the light checks, local commit |
| `review` (milestone) | `unity-feature-review-v2` (`unity-code-reviewer`) | developer decides each finding and accepts the fixes | fix P0–P2 and simple P3, defer other P3 with a reason, at most 2 rounds, then commit the fixes |
| `verification` (milestone) | `unity-feature-verification-v2` (`unity-playtester`) | agent playtest; developer accepts the milestone verification | agent playtest and EditMode/PlayMode checks; `agent_failed` reopens the affected subtask (see Milestone Rework) |
| `manual_check` | this skill | — | first the [Source Recheck](../unity-feature-acceptance-v2/SKILL.md#source-recheck) for Notion sources and the coverage check of `acceptance`, then **stop** with the one [final message](../unity-feature-acceptance-v2/SKILL.md#final-message-in-automatic) |
| `acceptance` | `unity-feature-acceptance-v2` | final developer playtest, then developer acceptance | decided by the answer to the final message; no second question unless a point is unanswered |
| `notion_finalization` | `notion-feature-finalization` (`notion-finalizer`) | permission to enter | only after acceptance and an explicit "yes" to the listed Notion changes, given in the final message |
| `retrospective` | `unity-feature-retrospective-v2` | developer decides proposals | short proposals in the final report, no stop, no self-editing of the process |

Developer remarks after the final developer playtest go to
[unity-feature-rework](../unity-feature-rework/SKILL.md).

### Milestone Rework

When `agent_failed` or a fix of a review finding changes code of a milestone's subtask,
set that subtask's `implementation` back to `in_progress` and the milestone's `review`
and `verification` to `pending` (keep findings and case results as history). After the
fix and the light checks the milestone is reviewed and verified again; the review base
stays the milestone's `base_commit`. In Automatic the attempt limits below still count.

### Mandatory Stops in Automatic

Stop, record the blocker and ask the developer when any of these occurs:

- a change to accepted requirements, scope or contracts; a conflict with `docs/` standards;
- a new package or `.asmdef`, moving `ProjectContext.prefab`, changes to shared
  PanelSettings or ProjectSettings;
- deleting assets this feature did not create; mass scene or prefab changes;
- the Editor is unavailable for a required operation (finish independent code work first);
- checks still fail after 2 fix attempts, or open P0–P2 remain after 2 review rounds;
- an agent playtest reports `project_changed` (exit 7; the driver already ignores
  line-ending-only rewrites and names the changed files);
- UI without a design source;
- push or PR without the developer's explicit "yes"; merge, release or any Notion write;
- a developer checkpoint from `checkpoints`.

## Dispatch and Transitions

1. Identify the feature and stage from the developer's instruction and local records.
   New feature: after the mode and class answer, create the branch with
   [git-flow Start](../git-flow/SKILL.md#start), then copy the
   [state template](templates/state.yaml) to `.ai/features/<feature>/state.yaml` with
   ID, mode, class, authorization and `git`. The feature folder name and `feature` ID
   equal the branch name without its type prefix (`feature/tg-13-camera-look-ahead` →
   `tg-13-camera-look-ahead`); the hooks find the current feature by it. Resume: switch to the branch in
   `git.branch` if needed, read state and only the artifacts the stage needs; do not
   replay accepted work.
2. Permission to enter the stage:
   - Manual: the initial invocation permits requirements; later permission must name the
     next stage or clearly authorize continuing. Ask in one question with the options
     "Accept and continue to <next stage>", "Accept and stop" and "Correct".
   - Automatic: `mode_authorization` covers transitions up to `manual_check` except
     mandatory stops; after it, developer decisions as in Manual.
   Granted permission is kept; do not ask again.
3. Read `.claude/skills/<skill-name>/SKILL.md` and pass feature, mode, class, current
   subtask, approved inputs and scope. A missing skill or input: report the exact gap.
4. Let the stage produce its result and checks; do not repeat its response.
5. Record the result and the developer decision in state. Manual: name the next stage
   and wait. Automatic: continue unless a mandatory stop applies.

A correction request authorizes the return within existing scope; a failed check alone
does not change stage or scope. Keep the same subtask; do not start `unity-bugfix`, a
new task or a new plan. `unity-ui-toolkit` gives UI guidance and `unity-networking`
network guidance inside the current stage only.

## Delegation and Models

Selecting this workflow authorizes only these subagents (`.claude/agents/`):

| Role | Who | When |
| --- | --- | --- |
| Coordinator, requirements, S/M planning and architecture, implementation of S and small subtasks | main session (the developer's session model) | always |
| Planning and architecture | `unity-planner` | L and XL |
| Delegated implementation | `unity-implementer` | L/XL subtasks and large M ones; the coordinator implements a subtask itself when it changes only a few files or needs the current conversation |
| Independent review | `unity-code-reviewer` (pass effort `high` for L/XL) | review stage, both modes; one reviewer per milestone round |
| Network review pass | `unity-code-reviewer` with focus `network` | L/XL milestones that change Fusion networking: authority, RPCs, replicated state |
| Agent playtest | `unity-playtester` | verification stage, both modes, all classes (scope by class); also rework and bugfix retests |
| Coverage check | `unity-acceptance` | M/L/XL acceptance; not for S |
| Notion intake | `notion-requirements` | requirements with a selected Notion source; Source Recheck before the final developer playtest |
| Notion finalization | `notion-finalizer` | notion_finalization |
| Pull request review | `unity-pr-reviewer` | after the PR is created by git-flow publish |

Subagent model and effort are set in their frontmatter. `unity-planner` runs on Opus by
standing developer authorization (CLAUDE.md); any other role on Opus needs the developer's
request, applied as the per-invocation model or by switching the session model. Models
and tokens per role are not recorded by hand: `Tools/AI/Run-Report.mjs` reads them from
the session logs.

A subagent starts with an empty context: pass the absolute path of the stage
`SKILL.md`, feature and subtask or milestone IDs, mode, class and the artifact paths it needs; reviewer
inputs follow the [Review Standard](../../../docs/ai-workflow/review-standard.md#independence).
The coordinator presents `unity-planner` documents as
its own and records every returned result; subagents never write workflow state.

## Records

Feature files live only in `.ai/features/<feature>/`: `state.yaml`, `requirements.md`,
`feature-plan.md`, `subtasks/<subtask>/architecture.md`, `playtest/<CASE-ID>.cs`,
and when needed `state-closed.yaml`, `decisions.md`, `process-history.md` and
`run-card.md`. Read `docs/` standards by section.

- **State:** the [state template](templates/state.yaml) defines fields; the
  `state-check` hook validates each edit (fix the record, never accepted results). Run
  `node ./Tools/AI/Validate-WorkflowState.mjs <feature>` before presenting a stage
  result or the `manual_check` list. Reference acceptance instead of copying documents;
  record permission for the next action separately from acceptance.
- **Closed milestones:** `state.yaml` holds the current work. Before the first subtask of
  the next milestone run `node ./Tools/AI/Close-Milestone.mjs <feature> <MS-ID>`: it moves
  the finished milestone's checks, findings and case results, deferred `P3` included, to
  `state-closed.yaml`; statuses, commits, open findings and `pending_developer` cases
  stay. Do not read `state-closed.yaml` on resume; read it for the coverage check, the
  list of deferred findings, the retrospective and a returned case or milestone. When a
  closed milestone is reopened, number new findings after its highest closed ID. A new
  result of a closed case or finding goes to `state.yaml` as the full entry under the
  same ID and replaces the closed one.
- **Decisions:** `decisions.md` from the [decision template](templates/decisions.md),
  only for a significant accepted product or design decision.
- **Process history:** `process-history.md` from the
  [process history template](templates/process-history.md), created at the first
  developer-reported instruction or response problem, avoidable return or repeated
  correction, consequential tool blocker, mandatory stop or agreed process adjustment;
  also a model override or substituted role. The coordinator is the only writer.
- **Public repository:** records never name the developer's other programs, windows,
  accounts or private files; write "another program".
- **Run card:** only on developer request, any class: `run-card.md` from the
  [run card template](templates/run-card.md) with the output of
  `node ./Tools/AI/Run-Report.mjs --feature <feature>` (check the listed sessions; narrow
  with `--since` or `--session`). It can be written after the feature too.

## Commits and Completion

One scoped local commit per subtask, staging only its paths and related records; record it
in state. Manual: after the developer accepts the diff and the light checks pass.
Automatic: after the light checks pass. Fixes from the milestone's review and playtest,
and each rework round, are committed separately under the same rule. Record a milestone's
`base_commit` before its first subtask; it is the review comparison base. At completion make one
final local commit of `.ai/features/<feature>/` only; it needs no separate request.

The whole-feature acceptance question also asks whether to publish the branch and whether
to write the listed changes to Notion; each point needs its own "yes". With the "yes" to
publish, after Notion finalization (when it was permitted) and the final records commit run
[git-flow Publish](../git-flow/SKILL.md#publish): push, PR into `main` and the
independent PR review; then record the PR URL (`git.pr`) and the review result
(`run-card.md` when present, else `git.pr_review`) in one records commit, push it under the same "yes" and present both.
Without it, stop with the branch local. Merge is always the developer's.

Complete only after the planned subtasks, whole-feature acceptance, Notion finalization
or its not-applicable result, retrospective and the final records commit;
publication follows and does not reopen the feature. A Notion failure keeps accepted
development; retry only the pending finalization.

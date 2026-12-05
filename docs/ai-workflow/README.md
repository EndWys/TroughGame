# TroughGame Workflows

The project runs its agent workflows in Claude Code. `AGENTS.md` holds the project
rules; `CLAUDE.md` imports it and adds only Claude-specific notes. The V2 coordinator
owns stage routing; [Common Stage Rules](../../.claude/skills/unity-feature-development-v2/stage-rules.md)
hold what every stage shares (ownership, default prohibitions, response length by class,
statuses); stage skills own only their specific outputs and response formats.

| Workflow | Entry / reference |
| --- | --- |
| New feature | [unity-feature-development-v2](../../.claude/skills/unity-feature-development-v2/SKILL.md) |
| Rework after manual check | [unity-feature-rework](../../.claude/skills/unity-feature-rework/SKILL.md) (dispatched by the coordinator or bugfix) |
| Manual bugfix | [unity-bugfix](../../.claude/skills/unity-bugfix/SKILL.md) |
| Manual refactoring | [unity-refactoring](../../.claude/skills/unity-refactoring/SKILL.md) |
| Runtime UI specialization | [unity-ui-toolkit](../../.claude/skills/unity-ui-toolkit/SKILL.md) |
| Notion requirements/finalization | [Notion integration](../notion/feature-integration.md) |

## Start

Start a feature with `/unity-feature-development-v2 <feature or source>`, a bugfix
with `/unity-bugfix <defect>`, a refactoring with `/unity-refactoring <problem>`.
These skills are manual-only (`disable-model-invocation`); Claude never starts them
from an ordinary request. Stage skills are read by the coordinator by path.
Invocation and Git permissions are defined in [AGENTS.md](../../AGENTS.md).

## Modes and Task Classes

At the start the coordinator asks for the mode and proposes a task class; both are
recorded in `state.yaml` (schema 2) and change only by developer command.

- **Manual**: the developer accepts every stage. Permission mode `default`; under
  `auto`/`acceptEdits` the `stage-gate` hook denies early `Assets/` edits.
- **Automatic**: no "continue?" questions up to `manual_check`, where the developer
  checks the whole feature. Mandatory stops (scope/contract change, new package or
  `.asmdef`, unavailable Editor, repeated failures, push/PR/merge/Notion) still apply.
  Use permission mode `acceptEdits`, or `auto` if you enable it yourself; never
  `bypassPermissions`.
- **Classes**: S (1–3 files, short route), M (one mechanism, all stages), L (several
  systems or networking; requirements always confirmed, `unity-planner` plans),
  XL (a whole game system or epic: design-document reference, milestones `MS-*` with a
  playtest after each, spike subtasks for unknowns). Signals and routing are in the coordinator.

Remarks after the manual check are recorded verbatim and classified as defect /
misread / new by `unity-feature-rework`. Features with schema 1 state (for example
`combat-system`) are asked for mode and class on resume; nothing is migrated silently.

## Roles (`.claude/agents/`)

| Agent | Model / effort | Use |
| --- | --- | --- |
| `unity-planner` | sonnet / high | planning and architecture for L/XL; writes only those documents |
| `unity-code-reviewer` | sonnet / medium (high for L/XL) | independent read-only review; `network` focus pass for Fusion changes in L/XL |
| `unity-implementer` | sonnet / medium | large M/L/XL subtasks only |
| `unity-playtester` | sonnet / medium | agent playtest at verification (scenarios per `CASE-*`, evidence, statuses); Play Mode only through `Invoke-Playtest.ps1` |
| `unity-acceptance` | haiku / low | read-only RQ/AC coverage for M/L/XL |
| `notion-requirements` | sonnet / low | read-only Notion intake at requirements |
| `notion-finalizer` | sonnet / low | Notion finalization after acceptance and an explicit "yes" |

Selecting a workflow authorizes only these roles. The coordinator runs on the session
model (Sonnet recommended; a skill cannot pin it); Opus only on developer request.

## Hooks and Permissions (`.claude/`)

`settings.json` allows the validators, `dotnet build` and read-only Git, and denies
push, force, `reset --hard`, merge and rebase. Hooks in `hooks/`:

| Hook | Rule |
| --- | --- |
| `guard` | blocks push, pull, merge, rebase, `reset --hard`, force flags, hook bypass |
| `asset-guard` | blocks text edits of `.unity`/`.prefab`/`.meta` and new `.asmdef`; asks for `ProjectSettings/`, `Packages/`, serialized assets |
| `agent-guard` | keeps reviewer/acceptance read-only, planner in plan/architecture documents, playtester in playtest files and `Invoke-Playtest.ps1`, implementer out of commits and state, finalizer in receipts |
| `notion-guard` | Notion MCP only from the two Notion agents |
| `stage-gate` | current feature (named in the branch, else the latest updated schema 2 state; schema 1 never gates) in Manual mode before implementation: `Assets/` edits ask first (denied under `auto`/`acceptEdits`) |
| `state-check` | after an edit of `.ai/features/*/state.yaml`, validates it and returns errors to the agent |
| `session-start` | branch, uncommitted paths, active feature, mode, stage, next step, invalid state |
| `rework-reminder` | at `manual_check`, routes remarks to rework |

Hooks are a safety net, not a sandbox: code run through `node -e`, `python -c` or the
Unity CLI is not inspected. Run `node .claude/hooks/test/run-tests.mjs` after changing them.
`node ./Tools/AI/Run-Report.mjs --feature <name>` prints tokens by session, model and agent,
wall and active time for the feature's `run-card.md` (written before the retrospective).
`node ./Tools/AI/Validate-WorkflowState.mjs [feature]` checks state by hand: required fields,
enums, stage order, subtask and case evidence, review rounds and rework escalation.
Chat answers follow the project output style `.claude/output-styles/trough-plain.md`
(concise technical register; tables for files, checks, stages, subtasks, findings and cases);
it applies from the next session and not to subagents or workflow documents.
Personal overrides go to the ignored `CLAUDE.local.md` and `.claude/settings.local.json`.

## Tools

- `./Tools/AI/validate-unity.ps1`: connected-Editor compilation and scoped EditMode/PlayMode tests.
- `./Tools/Architecture/Validate-Architecture.ps1`: project architecture validation.
- `./Tools/AI/Test-WorkflowTools.ps1`: regression checks for the Unity validation helper.
- `./Tools/AI/Playtest/Invoke-Playtest.ps1 -Scenario <file.cs>`: agent playtest in the connected
  Editor (Play Mode, harness + scenario via `script run`, virtual gamepad input, camera frames,
  console check, proof that `Assets/`/`ProjectSettings/`/`Packages/` did not change). Evidence in
  `.ai/evidence/playtest/`. Smoke scenario: `Tools/AI/Playtest/Scenarios/Smoke-TechnicalPrototype.cs`.
  Run by `unity-playtester` at verification.
- Plugin `unity@unity-agent-plugin` (user scope): skill `unity:using-unity` with sub-skills
  `unity-cli`, `unity-pipeline` and `create-ui` (UI Toolkit part).

[CHANGELOG.md](CHANGELOG.md) records workflow changes.

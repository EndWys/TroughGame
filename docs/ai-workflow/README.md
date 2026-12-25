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
| Spike (one question, no code for `main`) | [unity-spike](../../.claude/skills/unity-spike/SKILL.md) |
| Manual refactoring | [unity-refactoring](../../.claude/skills/unity-refactoring/SKILL.md) |
| Runtime UI specialization | [unity-ui-toolkit](../../.claude/skills/unity-ui-toolkit/SKILL.md) |
| Fusion network code specialization | [unity-networking](../../.claude/skills/unity-networking/SKILL.md) |
| Notion requirements/finalization, GD documentation | [Notion and TroughGame](../notion/README.md) |
| Branch, push and PR | [git-flow](../../.claude/skills/git-flow/SKILL.md) (`/git-flow start`, `/git-flow publish`; also run by the coordinator and bugfix) |
| Pull request review | [unity-pr-review](../../.claude/skills/unity-pr-review/SKILL.md) (`unity-pr-reviewer`; review criteria in the [Review Standard](review-standard.md)) |

## Start

Start a feature with `/unity-feature-development-v2 <feature or source>`, a bugfix
with `/unity-bugfix <defect>`, a refactoring with `/unity-refactoring <problem>`, a spike with `/unity-spike <question>`.
A spike is a separate lightweight process: no stages or reviews, a usage budget, a
report in `.ai/spikes/`; its branch is pushed for reference and never gets a PR.
The feature and bugfix workflows create their branch from `origin/main` themselves and,
after the developer's "yes", push it and open a PR into `main`; merge stays with the
developer. These skills are developer-invoked only; the coordinator reads stage skills by path. Invocation
and Git permissions are defined in [AGENTS.md](../../AGENTS.md).

## Modes and Task Classes

At the start the coordinator asks for the mode and proposes a task class; both are
recorded in `state.yaml` (schema 2) and change only by developer command.

- **Manual**: the developer accepts every stage, in one answer with permission for the
  next one.
- **Automatic**: no "continue?" questions up to `manual_check`, where the developer
  checks the whole feature; the coordinator's
  [mandatory stops](../../.claude/skills/unity-feature-development-v2/SKILL.md#mandatory-stops-in-automatic)
  still apply.
- **Permission modes** for each workflow mode are in the coordinator's
  [Mode and Task Class](../../.claude/skills/unity-feature-development-v2/SKILL.md#mode-and-task-class).
- **Classes**: S (1–3 files, short route), M (one mechanism, all stages), L (several
  systems or networking; requirements always confirmed, `unity-planner` plans),
  XL (a whole game system or epic: design-document reference, spike subtasks for
  unknowns). Signals and routing are in the coordinator.
- **Milestones**: every class groups subtasks into milestones `MS-*`. A subtask gets
  architecture, implementation and light checks; review and agent playtest run once per
  milestone. The coordinator limits the number of subtasks and milestones per class.

Remarks after the manual check are recorded verbatim and classified as defect /
misread / new by `unity-feature-rework`.

## Roles (`.claude/agents/`)

The authorized roles are listed in [AGENTS.md](../../AGENTS.md); when each one is used is
in the coordinator's [Delegation and Models](../../.claude/skills/unity-feature-development-v2/SKILL.md#delegation-and-models);
model and effort are in each agent's frontmatter. The coordinator runs on the
developer's session model; model limits are in `CLAUDE.md`.

## Hooks and Permissions (`.claude/`)

`settings.json` allows the validators, hook tests, `dotnet build` and read-only Git, and
denies push to `main`, branch deletion, force and `reset --hard` as a fallback for the
`guard` hook, which owns the full Git policy. Hooks in `hooks/`:

| Hook | Rule |
| --- | --- |
| `guard` | allows only `git push [-u] origin <branch>` to a non-main branch; blocks pull, merge, rebase, `reset --hard`, force flags, hook bypass, `gh pr merge` and PR approval |
| `asset-guard` | blocks text edits of `.unity`/`.prefab`/`.meta` and new `.asmdef`; asks for `ProjectSettings/`, `Packages/`, serialized assets |
| `agent-guard` | keeps reviewer/acceptance read-only (Unity CLI: read-only queries only), planner in plan/architecture documents, playtester in playtest files and `Invoke-Playtest.ps1`, implementer out of commits and state, `notion-finalizer` and `notion-gd` in receipts |
| `notion-guard` | Notion MCP: any tool for the main session and `notion-gd`; `notion-finalizer` only search, fetch, queries, page updates and async checks; `notion-requirements` search/fetch; other subagents none |
| `stage-gate` | current feature (folder named by the branch, else the latest updated state) in Manual mode before implementation: `Assets/` edits ask first, denied under `auto`, `acceptEdits`, `dontAsk` and `bypassPermissions` |
| `state-check` | after an edit of `.ai/features/*/state.yaml` or `state-closed.yaml`, validates both together and returns errors to the agent |
| `session-start` | branch, uncommitted paths, active feature, mode, stage, next step, invalid state; the bugfix case of the current branch |
| `rework-reminder` | at the final developer playtest (`manual_check` in Automatic, `acceptance` in Manual), routes remarks to rework |

Hooks are a safety net, not a sandbox: code run through `node -e`, `python -c` or the
Unity CLI is not inspected. Run `node .claude/hooks/test/run-tests.mjs` after changing them.
`node ./Tools/AI/Run-Report.mjs --feature <name>` prints tokens by session, model and agent,
wall and active time; `run-card.md` is written only on developer request.
`node ./Tools/AI/Close-Milestone.mjs <feature> <MS-ID>` moves a finished milestone's details from
`state.yaml` to `state-closed.yaml`.
`node ./Tools/AI/Validate-WorkflowState.mjs [feature]` checks state by hand: required fields,
enums, stage order, subtask, milestone and case evidence, review rounds and rework escalation.
Chat answers follow the project output style `.claude/output-styles/trough-plain.md`
(concise technical register; tables for files, checks, stages, subtasks, findings and cases);
it applies from the next session and not to subagents or workflow documents.
Personal overrides go to the ignored `CLAUDE.local.md` and `.claude/settings.local.json`.

## Tools

- `./Tools/AI/validate-unity.ps1`: connected-Editor compilation and scoped EditMode/PlayMode tests. One run
  at a time; it waits 480 s for PlayMode and 300 s for EditMode tests (`-TimeoutSeconds` changes it).
- `./Tools/Architecture/Validate-Architecture.ps1`: project architecture validation.
- `./Tools/AI/Test-WorkflowTools.ps1`: regression checks for the Unity validation helper.
- `./Tools/AI/Playtest/Invoke-Playtest.ps1 -Scenario <file.cs>`: agent playtest in the connected
  Editor (Play Mode, harness + scenario via `script run`, virtual gamepad input, camera frames,
  console check, proof that `Assets/`/`ProjectSettings/`/`Packages/` did not change). Evidence in
  `.ai/evidence/playtest/`. Smoke scenario: `Tools/AI/Playtest/Scenarios/Smoke-TechnicalPrototype.cs`.
  `-Network [-NetworkProfile standard|ideal|good|typical|poor|lag<ms>[jit<ms>][loss<percent>]]`
  (`standard` runs `ideal` and `poor`, once per task; several `-Scenario` files share one MPPM start per profile): host in the main Editor and client in a
  Multiplayer Play Mode virtual player (scenario `Assets/Settings/PlayMode/AgentNetTest.asset`), one
  scenario file in both roles; example `Scenarios/Network-Move-TechnicalPrototype.cs`.
  Run by `unity-playtester` at verification.
- `.github/workflows/workflow-checks.yml` (CI on every PR into `main`, Windows runner):
  hook and state tests, workflow state files, workflow tool checks, architecture rules
  (Strict) and `git diff --check` of the PR. Unity compilation and tests need the Editor and
  stay local; CI does not replace `validate-unity.ps1`.
- Plugin `unity@unity-agent-plugin` (user scope): skill `unity:using-unity` with sub-skills
  `unity-cli`, `unity-pipeline` and `create-ui` (UI Toolkit part).

[CHANGELOG.md](CHANGELOG.md) records workflow changes.

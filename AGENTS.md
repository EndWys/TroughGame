# AGENTS.md

## Project Standards

Use the authoritative document for the task; do not duplicate its rules here:

- [Architecture](docs/ARCHITECTURE_RULES.md): contexts, features, ownership, DI and initialization.
- [Conventions](docs/CONVENTIONS.md): folders, naming, resources and code style.
- [Scene hierarchy](docs/SCENE_HIERARCHY_STANDARD.md): authored scene objects.
- [Runtime UI](docs/UI_TOOLKIT_STANDARD.md): UI Toolkit architecture and resources.
- [Network code](docs/NETWORK_STANDARD.md): Fusion authority, simulation, replicated state, input, RPCs, spawning.

Keep `Shared` .NET-only and namespaces `Shared` or `ProjectCore.<Context>`.
Use DI and the unified initialization flow; avoid hidden cross-system startup chains.
Do not add `.asmdef` files or move `Assets/ProjectCore/Resources/ProjectContext.prefab`.

## Developer Interaction

- Respond in the developer's language. Write agent-instruction Markdown in English;
  actual project content follows its agreed language.
- Preserve accepted scope and prior authorization. Silence is not approval; do not
  ask again for an unchanged authorized action. Follow the selected skill's gates.
- Create only requested documents or files prescribed by the active skill.
  Keep root README short; details belong to their owning documentation.
- Delegate only to the authorized roles below; other subagent work requires
  developer authorization.
- "Developer-invoked only" means a skill starts only on the developer's direct request
  (its slash command or an explicit instruction), never on the agent's own initiative.

## Workflow Modes

Feature and bugfix workflows run in one of two modes, chosen by the developer at
task start, recorded in the workflow state and changed only by developer command.
The coordinator skill owns stage routing, task classes (S/M/L/XL), models and stop rules.

- **Manual**: stop for developer acceptance after every stage.
- **Automatic**: proceed without "continue?" questions up to the developer manual
  check; stop only on the coordinator's
  [mandatory stop list](.claude/skills/unity-feature-development-v2/SKILL.md#mandatory-stops-in-automatic).

## Authorized Subagents

Selecting a feature or bugfix workflow authorizes only the roles defined in
`.claude/agents/`: `unity-planner`, `unity-code-reviewer`, `unity-playtester`,
`unity-implementer` (subtasks the coordinator delegates),
`unity-acceptance`, `unity-pr-reviewer` (pull request review), and
`notion-requirements`/`notion-finalizer` (the feature workflow's Notion callers). Each follows
the skill it is given by path; the coordinator decides when each is used. A spike may
use only `unity-playtester` ([unity-spike](.claude/skills/unity-spike/SKILL.md));
`/unity-pr-review` dispatches `unity-pr-reviewer`; `/notion-gd` dispatches `notion-gd`,
which may delete and move pages after the GD's confirmation.

Reviewer inputs and independence: [Review Standard](docs/ai-workflow/review-standard.md#independence).

## Skill Selection

- New feature workflow: [unity-feature-development-v2](.claude/skills/unity-feature-development-v2/SKILL.md),
  only on a direct developer request to use it. Continue that feature through its
  flow; do not create workflow state for ordinary edits or tooling work.
- [unity-bugfix](.claude/skills/unity-bugfix/SKILL.md) is developer-invoked only. Defects during
  feature/UI work remain corrections in the active subtask, without automatic invocation.
- [unity-spike](.claude/skills/unity-spike/SKILL.md) is developer-invoked only and standalone: a
  lightweight answer to one question on a `spike/*` branch that never enters `main`.
  Feature and bugfix workflows never start it.
- [unity-refactoring](.claude/skills/unity-refactoring/SKILL.md) is developer-invoked only.
  Code smells, review findings and developer plans do not trigger it automatically;
  feature/UI/bugfix workflows must not load it without a direct developer request.
- [unity-ui-toolkit](.claude/skills/unity-ui-toolkit/SKILL.md) may be selected for relevant
  runtime UI work; it cannot start a feature or bugfix workflow.
- [unity-networking](.claude/skills/unity-networking/SKILL.md) is used for any work that adds
  or changes Fusion network code; it cannot start a feature or bugfix workflow.
- Feature-workflow Notion calls are limited to [requirements intake](.claude/skills/notion-feature-requirements/SKILL.md),
  one read-only [Source Recheck](.claude/skills/unity-feature-acceptance-v2/SKILL.md#source-recheck)
  of the same sources before the final developer playtest, and [whole-feature finalization](.claude/skills/notion-feature-finalization/SKILL.md).
  Use the Notion subagents; during the feature workflow the main agent does not call
  Notion MCP. In `/notion-gd` work it may. Follow
  [Notion rules](docs/notion/README.md); do not publish process history
  or invoke Notion for intermediate changes.
- [notion-gd](.claude/skills/notion-gd/SKILL.md) is developer-invoked only: game-design
  documentation work in Notion with the GD. Creative and content decisions stay with
  the GD; feature and bugfix workflows never start it.

Preserve existing feature/bug records; do not silently migrate or restart them.
Skill-owned state, templates, response formats and stage transitions stay in the skills.

## Unity and Checks

Use the installed `unity:using-unity` skill (sub-skills `unity-cli`, `unity-pipeline`) for
Editor operations with explicit project targeting.
Do not start a fallback Editor. Use `./Tools/AI/validate-unity.ps1` for applicable
connected-Editor compilation/tests. Report blocking failures and unavailable required
checks honestly; do not claim unexecuted checks passed.

Run `validate-unity.ps1` as one foreground call with a 600000 ms tool timeout; do not run
it in the background or poll it. It prints a short result; the full one is in
`evidence.result`. A check that already passed on identical `Assets/`, `Packages/` and
`ProjectSettings/` is reported as reused; pass `-Force` only when something outside them
changed (not available to `unity-playtester`, which accepts the reused result).

Run when relevant (forward slashes work in both PowerShell and Git Bash):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/validate-unity.ps1 -Mode Diagnose
powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/Architecture/Validate-Architecture.ps1 -Mode Strict
dotnet build ./ProjectCore.Runtime.csproj --no-restore -v:minimal
node ./Tools/AI/Validate-WorkflowState.mjs
git diff --check
```

`dotnet build` uses the Unity-generated, ignored `ProjectCore.Runtime.csproj`, which lists
files explicitly and goes stale when files are added. It is a fallback only: when
`validate-unity.ps1` compiled in the connected Editor, record `dotnet build` as `not_run`
(Editor compile is authoritative). Without an Editor, run it only if the csproj lists the
changed `.cs` files; otherwise record it `unavailable` (stale csproj).
`Validate-WorkflowState.mjs` exits 2 when no `state.yaml` exists: nothing to check,
record `not_run`.

## Git

- Preserve user work and unrelated staged changes. Never revert them without instruction.
- Preserve Unity GUIDs and keep `.meta` files with their assets during moves/renames.
- One scoped local commit per feature subtask or standalone bugfix, staging only its
  paths and related records:
  - Feature subtask, Manual: after developer diff acceptance and passing light checks.
    Automatic: after passing light checks. Independent review and agent playtest run
    once per milestone; its fixes are committed separately.
  - Standalone bugfix: Manual after developer diff acceptance, accepted verification and
    passing checks; Automatic after independent review with no open P0–P2 findings and
    passing checks.
- At feature completion, one final local commit of the feature's workflow records
  (`.ai/features/<feature>/` only) without a separate request. After git-flow publish,
  one more records commit (PR URL and PR review result) is made and pushed under the
  same publish "yes".
- Branches and publication follow [git-flow](.claude/skills/git-flow/SKILL.md): a
  feature or standalone bugfix starts on its own branch from `origin/main`.
- Push and PR: the agent runs them through git-flow only after the developer manual
  check and the developer's explicit "yes" to publish (it may be asked together with the
  whole-feature acceptance question); never to `main`, never forced. Merge, rebase and
  release stay with the developer. Notion writes: in the feature workflow only its
  finalization subagent after a "yes" to the listed changes; `/notion-gd` work follows that skill's gates.
  Tooling commits also need separate developer authorization.
- A spike commits freely on its own `spike/*` branch and is pushed only after its
  report is accepted; it never gets a PR ([unity-spike](.claude/skills/unity-spike/SKILL.md)).

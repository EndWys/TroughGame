# AGENTS.md

## Project Standards

Use the authoritative document for the task; do not duplicate its rules here:

- [Project overview](docs/project-overview.md): technology, contexts, reusable features.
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
  ask again for an unchanged authorized action.
- Create only requested documents or files prescribed by the active skill.
  Keep root README short; details belong to their owning documentation.

## Skill Selection

- **Developer-invoked only** (a slash command or an explicit instruction):
  [feature workflow](.claude/skills/unity-feature-development-v2/SKILL.md),
  [bugfix](.claude/skills/unity-bugfix/SKILL.md), [spike](.claude/skills/unity-spike/SKILL.md),
  [refactoring](.claude/skills/unity-refactoring/SKILL.md),
  [notion-gd](.claude/skills/notion-gd/SKILL.md) and
  [process review](.claude/skills/process-review/SKILL.md) (also by its scheduled task).
  A bug report, code smell, developer plan, review finding or failed check is not a request,
  and none of these skills starts another.
  A defect found during feature or UI work is a correction in the active subtask.
- [unity-ui-toolkit](.claude/skills/unity-ui-toolkit/SKILL.md) for runtime UI work and
  [unity-networking](.claude/skills/unity-networking/SKILL.md) for any work that adds or changes
  Fusion network code. They add guidance to the current work and start no workflow.
- Ordinary edits and tooling work get no workflow state. Preserve existing feature and bug
  records; do not silently migrate or restart them.
- **Mode.** The feature and bugfix workflows run in Manual (a stop after every stage) or
  Automatic (stops only on the coordinator's
  [mandatory stop list](.claude/skills/unity-feature-development-v2/SKILL.md#mandatory-stops-in-automatic)
  and at the developer manual check). The developer chooses it at the start; it changes only
  by developer command.
- **Subagents.** Starting a workflow or skill authorizes only the roles from `.claude/agents/`
  that it names, as it describes; the process review may also use the built-in `web-fetch`.
  Any other subagent work needs developer authorization.
- **Notion.** The feature workflow reaches Notion only at the points and through the
  subagents listed in the [Notion rules](docs/notion/README.md); the main agent does not call
  Notion MCP during it. Notion changes there need a "yes" to the listed changes. Process
  history is never published.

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

Strict architecture validation passes with warnings: correct its `MEMBER001` (member
order) for the members you added or edited; review does not check the order.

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
- Commits are local and scoped to one task. The feature workflow, bugfix and spike commit as
  their skills say; tooling and other commits need developer authorization.
- Branches, push and PR follow [git-flow](.claude/skills/git-flow/SKILL.md): a task starts on its
  own branch from `origin/main`. Push and PR only after the developer's explicit "yes" to
  publish, for a feature or bugfix after the developer has checked the result. Never push to
  `main`, never force. Merge, rebase and release stay with the developer.

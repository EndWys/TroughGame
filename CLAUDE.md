# CLAUDE.md

@AGENTS.md

`AGENTS.md` is the source of project rules. This file adds only Claude Code specifics;
do not duplicate rules from `AGENTS.md`, skills or `docs/` here.

## Shell

- The Bash tool runs Git Bash. Use forward slashes in commands: `./Tools/AI/validate-unity.ps1`,
  never unquoted `.\Tools\...`.
- Run project PowerShell scripts as
  `powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/<path>.ps1 ...`.
- The repository may be owned by another Windows SID. If git reports "dubious ownership",
  use `git -c safe.directory=D:/Repositories/TroughGame ...`; do not change global git config.

## Unity

- Always target this project explicitly (`--project-path D:/Repositories/TroughGame`).
  The sibling clone `D:/Repositories/TroughGame_clone_0` is a different project; never
  operate on it unless the developer names it.
- Do not start a fallback Editor. When the Editor or Unity CLI is unavailable, report
  the required check as `unavailable`, never as passed.

## Responses

- Chat answers to the developer follow the project output style
  [`trough-plain`](.claude/output-styles/trough-plain.md) (`outputStyle` in
  `.claude/settings.json`). It does not apply to subagent prompts, subagent reports or
  workflow documents.

## Context and Limits

- Read `docs/ARCHITECTURE_RULES.md` and `docs/CONVENTIONS.md` by the sections the task
  needs (Grep for headings first); do not import or read them whole by default.
- After context compaction during a workflow, re-read the active
  `.ai/features/<feature>/state.yaml` (or `.ai/bugs/<bug>/`) and the `SKILL.md` of the
  current stage before continuing.
- Workflow skills are manual-only: the coordinator reads stage `SKILL.md` files by path;
  it does not invoke them through the Skill tool.
- Use Opus-class models and high reasoning effort only when the developer asks for them.

---
name: git-flow
description: TroughGame branch and publication steps. start creates the task branch from origin/main; publish pushes it, opens a PR into main and runs the independent PR review. Used by the feature coordinator and unity-bugfix, or started by /git-flow start|publish.
disable-model-invocation: true
argument-hint: "start <task-id> <name> [feature|bugfix|tooling|spike] | publish"
---

# Git Flow

The main session runs these steps; no subagent pushes or creates PRs. The Git rules in
[AGENTS.md](../../../AGENTS.md) still apply: merge, rebase, pull, force, push to `main`
and release stay with the developer.

## Start

Input: task ID (`tg-<n>`, the developer's own numbering), a short name and the type
(`feature` by default, `bugfix`, `tooling`, `spike`). The feature coordinator asks for the task
ID together with mode and class; without one, propose the number after the highest
`tg-` branch in `git branch -a` and ask once.

1. `git status --porcelain`. Uncommitted tracked changes: stop and ask whether to
   commit, stash or leave them, unless the developer already said so in this task; never
   carry them into the new branch silently.
   Untracked files that belong to no task may stay.
2. `git fetch origin`.
3. Branch name: `<type>/<task-id>-<name>` in lowercase with hyphens, for example
   `feature/tg-13-camera-look-ahead`, `bugfix/tg-14-enemy-stuck`.
4. Already exists (resume): `git switch <branch>` and report how far it is behind
   `origin/main`; do not merge or rebase. Otherwise
   `git switch --no-track -c <branch> origin/main`. Base on another branch only when the
   developer names it.
5. Record the branch and the base commit: feature `state.yaml` (`git.branch`,
   `git.base`), bugfix `case.md`.

## Publish

A `spike/*` branch is only pushed (step 2) when its report is accepted; it never gets
a PR into `main` ([unity-spike](../unity-spike/SKILL.md)).

Precondition: the developer's explicit "yes" to publish this branch in the current
session (the feature coordinator asks for it with the whole-feature acceptance), all
work and records of this task committed, the current branch is not `main`. Uncommitted
files that belong to no task or that the developer told to leave do not block publishing:
name them in the report and never stage them.

1. `git fetch origin`; report when the branch is behind `origin/main` (the developer
   decides about updating it; the agent does not merge or rebase).
2. `git push -u origin <branch>`. A rejected push is reported, never forced.
3. Write the PR body from the [PR template](templates/pr-body.md) to a temporary file:
   facts from the requirements, commits, run card or `case.md`; no invented results.
4. `gh pr create --base main --head <branch> --title "<task-id>: <short title>" --body-file <file>`.
   If a PR for the branch exists (`gh pr view <branch>`), update nothing and use it.
5. Run [unity-pr-review](../unity-pr-review/SKILL.md) for the PR and present its result
   with the PR URL. Its Completion section covers posting, fixes and re-pushes.
6. Record the PR URL and the PR review result (feature: `state.yaml` `git.pr` and
   `run-card.md` when present, else `git.pr_review`; bugfix: `case.md`) in one commit `<task-id>: record PR #<n>` and push
   it with step 2's command; the publish "yes" covers this records push.

## Tools

`gh` (GitHub CLI) must be installed and signed in by the developer (`gh auth login`).
If `gh` is missing or not signed in, push the branch, report `unavailable` for the PR
and give the developer the compare URL; never ask for or handle tokens.

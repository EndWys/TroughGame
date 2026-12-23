---
name: unity-pr-review
description: Independent review of a whole TroughGame pull request (all commits of a branch against main) by the read-only unity-pr-reviewer subagent. Dispatched by git-flow publish or started by /unity-pr-review <PR number or branch>. Does not fix code, merge or post to GitHub by itself.
disable-model-invocation: true
argument-hint: "[PR number or branch]"
---

# Pull Request Review

A separate process from the milestone review. The milestone review checks one
milestone's change set before the PR; this review checks the whole branch as it will
enter `main`. Both
apply the [Review Standard](../../../docs/ai-workflow/review-standard.md).

## Dispatch

`git-flow publish` runs it right after it creates the PR; the developer can also start
it with `/unity-pr-review <PR number or branch>` for any open PR. The main session
dispatches the `unity-pr-reviewer` subagent with this skill's absolute path, the PR
number and URL, the head branch, the base `origin/main` and, when the branch belongs
to a feature or bugfix, the paths of its accepted requirements and the run card (when present), `state.yaml` (with
`state-closed.yaml` when present) or `case.md` with check results; no earlier review findings (Review Standard,
Independence).

## Worker Task

1. Establish the scope: `git fetch origin`, then `git diff origin/main...<branch>` and
   `git log origin/main..<branch>`; `gh pr view <n>` and `gh pr checks <n>` for the
   description and CI status. Report whether the branch is behind `origin/main`.
2. Apply the Review Standard to the whole diff. Look especially at what a subtask
   review cannot see: integration between subtasks, the final state of files changed
   several times, and the branch as a unit.
3. Check the branch hygiene:
   - nothing outside the PR's purpose: unrelated files, other features' code, debug
     output, temporary files, scratch or `.ai/evidence/` content;
   - every asset has its `.meta`; no `ProjectSettings/` or `Packages/` change without a
     reason in the requirements or the PR description;
   - commits are scoped and their messages describe them;
   - the PR description matches the diff: what it claims, what it leaves out, which
     checks it reports and their actual results.
4. Return the result to the main session; do not ask the developer and do not write to
   GitHub.

## Response Standard

1. **PR result:** PR number and branch, number of findings, CI status, whether the
   branch is behind `main`.
2. **Findings:** a table of ID (`PR-<number>-REV-001`), type, severity, short problem
   with a file:line reference, ordered by severity.
3. **Proposed solutions:** per ID, as the Review Standard's Findings section describes.
4. **Developer decision**, asked by the main session:
   - which findings to fix: fixes go to the same branch as new commits, then one
     re-review of the changed part;
   - whether to post the review to the PR as a comment.

## Completion

- **Post:** only after the developer's explicit "yes" the main session posts the
  result with `gh pr comment <n> --body-file <file>`. The reviewer uses the developer's
  GitHub account, so it never approves or requests changes on the PR.
- **Fixes:** the main session commits accepted fixes on the branch. Pushing them
  follows the developer's decision on the findings ("fix and update the PR" covers the
  push); then the reviewer checks only the corrected findings, at most 2 rounds.
- **Merge** stays with the developer; no agent merges or enables auto-merge.
- Feature or bugfix records note the PR review result (`run-card.md` or `git.pr_review`, `case.md`)
  through git-flow Publish step 6 (one records commit, pushed under the publish "yes").

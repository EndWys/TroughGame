---
name: unity-spike
description: Standalone, lightweight TroughGame spike that answers one question (feasibility, tool, technique, feel) within a usage budget and ends with a report, never with code for main. Started or resumed only by /unity-spike.
disable-model-invocation: true
argument-hint: "[question or resume <spike-id>]"
---

# Spike

A separate process for one question, independent of the feature and bugfix workflows:
no stages, classes, modes, `state.yaml`, reviews or acceptance gates. Its product is
knowledge in a report; spike code never enters `main`. A result worth keeping is built
again by a new feature, bugfix or tooling task that cites the report.

Not to be confused with a feature's spike subtask (planning, XL), which stays inside its
feature. A feature or bugfix never starts this process, and a spike never turns into a
feature in place.

## Lightweight by Design

A spike must cost clearly less than a feature of the same size:

- no subagents, except `unity-playtester` when Play Mode evidence is what answers the
  question;
- read only the code and documents the question needs; `docs/` standards, CONVENTIONS
  and architecture rules are not applied or checked;
- the main session runs on Sonnet (a skill cannot pin the model; recommend it once at
  the start if the session runs on another model); Opus only on developer request;
- short answers to the developer: the frame, the stops and the report, nothing else.

## Start

1. On `/unity-spike <question>` ask once, in one message:
   - the question and what counts as an answer;
   - the budget: a share of the 5-hour plan limit (default 25%);
   - the task ID.
   With the budget, read the start usage with `mcp__ccd_session_mgmt__get_usage`; if the
   tool is missing or fails, ask for `/usage` once and record "unknown" without an answer.
2. Create the branch with [git-flow Start](../git-flow/SKILL.md#start), type `spike`:
   `spike/<task-id>-<name>`.
3. Write the frame in `.ai/spikes/<task-id>-<name>/spike.md` from the
   [template](templates/spike.md): question, hypothesis, answer criterion, budget and
   start usage, out of scope. **Stop** once: the developer accepts the frame. This is the
   only planned stop before the report.

On resume read `spike.md` and continue; never restart or rewrite the frame.

## Experiment

Work toward the answer without "continue?" questions. Commit freely on the spike
branch. Compilation (`validate-unity.ps1 -Mode Compile`) is the only required check;
run the playtest harness or tests only when they produce the answer. Record findings in
`spike.md` as they appear: what was tried, what happened, evidence paths.

Check usage with `get_usage` after each larger step. Stop and report when the question
is answered, the budget is spent, or one of these happens:

- a new package, a `ProjectSettings/` change or deletion of assets the spike did not
  create;
- any Notion write; push to `main`, merge or release;
- the question changes or the work leaves the frame's scope;
- the same attempt fails twice with no new idea.

Project rules that protect the repository still apply: [AGENTS.md](../../../AGENTS.md)
Git rules, `ProjectContext.prefab`, Unity GUIDs and `.meta` files, hooks.

## Report

Complete `spike.md`: the answer (yes / no / partial), evidence, what was learned, risks,
the recommendation (discard / feature / bugfix / tooling task, with an estimated class),
and the usage spent. The chat answer gives the same items briefly and asks one question:
accept the report and push the branch?

## Completion

- After the developer's "yes": commit the report and push with
  `git push -u origin spike/<task-id>-<name>`. A spike branch never gets a PR into `main`
  (`guard` denies `gh pr create` from `spike/*`); it stays as a reference.
- A follow-up task cites the report by branch, commit and path in its requirements and
  implements the result from `main` under its own process.
- Discarded spikes keep their pushed branch; deleting it is the developer's decision.

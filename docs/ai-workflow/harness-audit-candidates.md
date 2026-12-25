# Harness Audit: Removal and Simplification Candidates

Audit of 2026-12-23 against [harness-audit-criteria.md](harness-audit-criteria.md).
Applied on 2026-12-23: R1, R2, R5, S3, S4, S5 and S6 (see [CHANGELOG](CHANGELOG.md)); their line numbers are from before the
change. S1 was applied on 2026-12-25; the comparison on tg-34 proved neither a gain nor a loss. S2 and S9 are postponed: in
tg-34 the planner used 8% of the session's tokens and the pull request review 2%. R4 (as one merged page), S7, S8 and S10
were applied on 2026-12-25. R3 and R6 are not decided; for R3, the retrospectives of tg-31 and tg-34 led to tg-32 and tg-35,
which speaks for keeping the stage.

## Evidence and limits

- Main evidence is one XL feature, `tg-22-combat-system`, run mostly on 5.5 models. Its
  5.6 share is 427 of 3,636 requests, so effects specific to 5.6 are not proven here.
- `Run-Report.mjs` counts whole sessions. Its totals (625.8M tokens, 96% of them cached
  reads) include tooling work done in the same sessions. Tokens are not cost:
  models have different prices.
- Hook denials were counted from tool errors in 157 session logs, 2026-12-04 to 12-23.
  A hook that asks and is approved leaves no error, so it is not counted.
- `.claude/settings.local.json` was not read. `Tools/AI` sources were searched, not reviewed.

| Agent | Runs | Tokens, M | Share |
| --- | --: | --: | --: |
| Main session | 10 sessions | 273.5 | 44% |
| `unity-implementer` | 18 | 127.0 | 20% |
| `unity-playtester` | 17 | 125.9 | 20% |
| `unity-planner` | 13 | 65.5 | 10% |
| `unity-code-reviewer` | 15 | 20.5 | 3% |
| `unity-pr-reviewer` | 8 | 12.6 | 2% |
| `unity-acceptance` | 1 | 0.2 | under 0.1% |

## Remove

Ranked by expected benefit. Confidence is about the claim that nothing useful is lost.

| ID | Component | Where | Why (criterion) | What replaces it | Risk | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| R1 | XL stops in Automatic: developer playtest after every milestone, acceptance of each milestone's first architecture | [coordinator](../../.claude/skills/unity-feature-development-v2/SKILL.md) lines 53-55 and 94, [verification](../../.claude/skills/unity-feature-verification-v2/SKILL.md) 55-56, [architecture](../../.claude/skills/unity-feature-architecture-v2/SKILL.md) 73-74, [README](README.md) 48-49 | A4, G2. It contradicts "no stops up to `manual_check`". The developer cancelled it on 2026-12-20 for tg-22; the rule text still holds it. | `checkpoints`, set by the developer when wanted | A wrong architecture is found later | high |
| R2 | Cost ceremony: start and end usage, permission mode, `models` per milestone, the run card's hand-filled tables | coordinator 62-67, 177-180, 207-214; [run card template](../../.claude/skills/unity-feature-development-v2/templates/run-card.md) | B3. The tg-22 run card was filled at the end, but its usage percentages span limit resets and show no cost, developer turns include service messages, and playtest call counts are `unknown` outside MS-04 and MS-05. | `Run-Report.mjs` on request; it rebuilds the token tables from logs afterwards | Usage percent at start cannot be rebuilt | high |
| R3 | Retrospective as a stage with its own skill | [retrospective](../../.claude/skills/unity-feature-retrospective-v2/SKILL.md), coordinator 35-36, 101 | B3. The process fixes tg-23 to tg-28 came during the run from developer remarks; the tg-22 retrospective has not run yet. S and most M features already reduce it to one line. | At most three proposals in the final report; `process-history.md` stays | Fewer planned process reviews | medium |
| R4 | `project-map.md` and `project-overview.md` | `docs/project-map.md` (merged), [overview](../project-overview.md) | A1, A3. They restate the code structure, are linked only from `docs/README.md`, and the map lists neither `Match` nor `NetworkSession`. | Code, `ARCHITECTURE_RULES.md`; move the startup chain there if it is missing | A reader loses a short introduction | medium |
| R5 | Advice to switch the session from Opus to Sonnet | coordinator 68-69, README 61-62 | F1. Written before 5.6. The developer chooses the session model with `/model`. The Opus limit in `CLAUDE.md` stays. | nothing | none found | high |
| R6 | Old entries of the workflow changelog | [CHANGELOG](CHANGELOG.md), 31.6 KB | A1. Git history holds the changes. No stage loads the file, so the benefit is small. | Git log; keep the reasons for guards that still exist | Reasons for old rules are harder to find | medium |

## Simplify

| ID | Component | Where | Problem and evidence (criterion) | Proposed form | Risk | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| S1 | Verification skill and the playtester prompt | verification, 212 lines, 16.7 KB; [playtester](../../.claude/agents/unity-playtester.md) | B1, C5. Lines 103-126 and 137-158 describe what the driver does itself. MS-04 took 29 calls, 13 of them re-runs. | Keep case owners, input levels, budget and stop rules, about 80 lines; the driver's messages say what to do next; details go to a driver README | A stall is handled worse | high |
| S2 | `architecture.md` per subtask | architecture skill 47-66 | B3, G6. 12 documents, 494 KB, 72% of the feature's records. Planner: 13 runs, 65.5M tokens. | Decisions, contracts, ownership or authority table, verification. No code listings; one document per milestone when subtasks share a design | Implementer has less guidance | medium |
| S3 | `state.yaml` and its 462-line validator | [state template](../../.claude/skills/unity-feature-development-v2/templates/state.yaml), `.claude/hooks/lib/state-validate.mjs` | G9. 77.7 KB, although the template says "not an event log". It is re-read after compaction. 35 of 47 recorded findings are deferred `P3`. | Stage, mode, milestone statuses, open findings, next action. Details of closed milestones and deferred `P3` go to one separate file | Resume and coverage check need the second file | high |
| S4 | Rules on who implements and which tests run | coordinator 166, [implementation](../../.claude/skills/unity-feature-implementation-v2/SKILL.md) 12-13 and 51-52, verification 17-18 | A4. "By default the coordinator implements", but `unity-implementer` ran 18 times. PlayMode tests are banned at implementation, but state records them there for at least six subtasks. | One rule each: when to delegate; targeted PlayMode tests allowed at implementation, full set at the milestone | none found | high |
| S5 | Mandatory stop on any project change | coordinator 124, verification 191-192, `Invoke-Playtest.ps1` 341 | G2. MS-04 stopped when the Editor rewrote one asset with different line endings only. | The driver ignores a change with no content difference and names the changed files; a real change still stops | A real change is missed if the comparison is wrong | high |
| S6 | `agent-guard` command parsing | `.claude/hooks/agent-guard.mjs` | E3. At least 18 false denials: temp paths in variables, `/dev/null)`, `=>` and `>=` read as redirects, read-only `gh run view`. | Fix these cases and add tests; keep the role limits | A looser guard; it is a safety net, not a sandbox | high |
| S7 | Mode and class matrix, response standards | coordinator 33-50 and 91-101; response sections of all stage skills | A5, B1. Automatic uses only the *(S)* items before `manual_check`; the full lists serve only Manual. One logged Manual feature was class M. | One common format in `stage-rules.md`; a stage adds only its own items | Manual answers become less uniform | medium |
| S8 | `AGENTS.md`, Skill Selection and Git | [AGENTS.md](../../AGENTS.md) 55-83 and the Git section | A5. Loaded in every session; repeats skill descriptions, `git-flow` and the coordinator. The developer-invoked skills are already closed to the model in frontmatter. | A list of links and only the rules that no skill or hook enforces | A rule loses its only copy; check each line first | medium |
| S9 | Pull request review after milestone reviews | [unity-pr-review](../../.claude/skills/unity-pr-review/SKILL.md) | C1. PR #23: five `P3`, no `P0`-`P2`. On tooling branches the same review is the only one, and its findings were fixed in most of them. | Full review for tooling and bugfix; for a feature, integration between milestones and branch hygiene only | One sample; one `P3` was a real one-tick shift | medium |
| S10 | Output style | [trough-plain](../../.claude/output-styles/trough-plain.md), 104 lines | G1. Loaded in every session, many small format rules, written before 5.6. | Language, result first, self-contained statements, links, exact statuses | The developer's own preference; compare real answers first | low |

## Measure before deciding

| Component | Question |
| --- | --- |
| `unity-planner`, Opus with `high` | Is `medium` enough on Opus 5.6? |
| `unity-code-reviewer`, `high` for L/XL | Does `medium` on Sonnet 5.6 find the same `P2`? |
| `unity-playtester` on Sonnet, since 2026-12-25 | Is it cheaper per finished case than Haiku was (tg-22: 13 re-runs of 29 calls, tg-34: 9 of 16)? |
| `stage-gate` hook | It has no recorded denial, but an approved request is not visible in the logs. Does it ever act in a Manual run? |

## Keep

| Component | Evidence or reason |
| --- | --- |
| `unity-acceptance` | Its only run found criteria without cases (`AC-001`, `AC-002`, `AC-007`) and changed expectations in `CASE-028` to `CASE-030`. Tests for `AC-002` and `AC-007` followed. |
| Milestone review | Found three `P2`: `MS-03-REV-001`, `MS-04-REV-007`, `MS-05-REV-001`. |
| `guard`, `asset-guard`, `notion-guard`, developer "yes" before publishing | They protect irreversible or shared actions. |
| `validate-unity.ps1`, `Validate-Architecture.ps1`, CI, playtest driver | Deterministic checks. |
| Unity GUID, `.meta`, `ProjectContext.prefab`, network standard | Facts the model cannot infer. |
| `process-history.md` | Short, and the source of most evidence here. |

## Order of work

1. Corrections that need no comparison run: R1, R5, S4, S5, S6.
2. One at a time, each compared on a real M or L feature: S1, S2. S3 and R2 change records only and were applied
   without a comparison run.
3. After that: R3, S7, S8, S9. R4, R6 and S10 at any time.

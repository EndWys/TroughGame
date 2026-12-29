# Workflow Version History

## Simple P3 Before the Playtest, Fewer PlayMode Runs — 2026-12-28

- Automatic: the coordinator corrects a `P3` that concerns only tests, unused code or a local check together with
  `P0`–`P2`, without an extra re-review. Other `P3` are deferred with a reason.
- A subtask runs only the PlayMode tests it added or changed. The full set runs once, at milestone verification; its
  absence is not a review finding.
- Unstable PlayMode tests are repaired: two animation tests judge an evenly rendered attack, the dash tests write
  positions inside a tick.
- Reason: first process review, `PRO-2026-12-28-1` to `-3`. In tg-31 and tg-34 deferred `P3` came back in the pull request
  review (11 and 13 minutes), in tg-34 16 runs of unchanged tests found nothing, and 2 of 4 full runs failed without a
  defect. Expected effects are in the [journal](../../.claude/skills/process-review/journal.md).

## Independent Process Review — 2026-12-28

- New skill `process-review`, started weekly by a scheduled task or by `/process-review`. It stops at once when nothing was
  merged since the last review; its own commits do not count.
- It first examines the latest features by session logs and records, then whether earlier process changes helped, and once
  a week looks for current practices. At most three proposals; accepted ones go through a PR of their own.
- It does not follow the feature, review or Notion rules, it examines them. `journal.md` keeps changes, their expected
  effect and declined proposals.
- `Run-Report.mjs --branch` counts only the work done on one branch.
- Reason: 15 of the last 20 pull requests changed the process, each after a separate discussion, and their effect was not
  checked in one place. To be watched: the share of process PRs should fall.

## Repeated Mistakes Are Removed at Their Cause — 2026-12-26

- `review-standard.md` has the section "Repeated Mistakes": a change of design first, then a behavior check, then a
  validator rule for a whole class of mistakes, instruction text last. Review and retrospective use it. The retrospective
  compares its findings with the two latest earlier features.
- A new regression test must be seen failing once without the behavior it protects. The reviewer reports tests that
  cannot fail.
- `Validate-Architecture` says what it expected, how to remove the cause and which section of the standard owns the rule.
  The JSON report has `Fix` and `Standard`.
- New Warning `MEMBER001`: order of members in a class. `Strict` reports it only for members on lines added against
  `origin/main`; older deviations stay and are listed by `Report`. The reviewer no longer checks the order, the author
  corrects it (`AGENTS.md`). Unity callbacks such as `OnValidate` belong to the lifecycle group.
- Reason: reviews of tg-22 and tg-34 found four tests that could not fail, and the same member order finding came back in
  three reviews of tg-22. To be watched on the next feature: repeated findings, and false `MEMBER001` warnings.

## Shorter Always-Loaded Instructions, One Response Format — 2026-12-25

- `AGENTS.md`: 143 to 94 lines. Skill descriptions, the list of subagents and the commit rules of single workflows are no
  longer repeated there. The commit rule of feature subtasks moved to the coordinator skill, the one of a bugfix to its
  skill. The checks section did not change.
- Stage answers share one format in `stage-rules.md`: result, the stage's items, open points, one decision. A stage names
  only its items; "Full answer adds" replaces the *(S)* marks and is used for classes M to XL
  in Manual and, in Automatic, from `manual_check` on.
- Output style `trough-plain`: 104 to 52 lines, the same principles without the list of table types.
- `docs/project-map.md` and `docs/project-overview.md` are one page, `project-overview.md`, corrected against the code
  (`Match` and `NetworkSession` were missing). The startup order is only in `ARCHITECTURE_RULES.md`.
- Reason: audit candidates R4, S7, S8 and S10. To be watched on the next feature: a rule that was followed before and is
  not any more, and answers the developer has to ask about again.

## Playtest: Tests First, Setup Helpers, Sonnet — 2026-12-25

- An agent case whose expected behavior a PlayMode test already exercises is closed by that test. Scenarios are written
  for the smoke run, network cases and what no test covers.
- `PlaytestHarness.cs` has setup helpers: a free place, putting a character there, waiting until character and camera
  rest, the right stick, the stick value after both dead zones, the input component and its reader. A setup problem ends
  the case `inconclusive`, not `failed`. `Scenarios/Setup-TechnicalPrototype.cs` checks them.
- The real mouse and keyboard are off while a scenario uses the virtual pad: a nudged mouse took the camera over.
- A case may be repeated a second time when evidence proves another mistake in the scenario's setup or measurement. The
  run budget is unchanged, but counts scenarios instead of agent cases.
- `unity-playtester` returns one report after its last run, and runs on Sonnet instead of Haiku.
- Reason: in tg-34 all nine scenarios failed on their first run because of their own mistakes, 8 of 11 agent cases ended
  without a full verdict, and an interim report took the place of the final one. To be compared on the next M or L
  feature: scenarios that pass at once, cases without a verdict, playtester tokens. The model changed together with the
  rules, so their effects cannot be told apart.

## Shorter Verification Skill — 2026-12-25

- The verification skill keeps case owners, input levels, network profiles, repeats and the run budget. How to write
  scenarios and how the driver handles batches, baselines, stalls and leftover Play Mode moved to
  `references/playtest-driver.md` of the same skill; the playtester reads its later sections only when a result points to them.
- `Invoke-Playtest.ps1` returns `next_step` with every result that is not a pass: repeat once, fix the setup, one
  recovery after a stall, or report.
- One rule changed: a case that ends `inconclusive` because of a mistake in its own scenario gets the one repeat a failed
  case has. The other rules are meant to be the same.
- Reason: audit candidate S1. The skill described what the driver does itself, and in milestone MS-04 of tg-22 the
  playtester made 29 calls, 13 of them re-runs. To be compared on the next M or L feature.

## Failed Network Cases End at Once, One Final Question — 2026-12-25

- Playtest harness: when one role's scenario fails, the other role's waits end at once. Under `standard` a scenario that
  failed in `ideal` is not started in `poor`.
- `validate-unity.ps1` waits 480 s for PlayMode tests and advises an Editor restart only when the Editor does not answer.
  A failed compilation without compiler errors is `not_completed`, not a verdict about the code. The state `compiling`
  is no longer read as a failure when the previous compilation had failed.
- Automatic: the coverage check runs before `manual_check`; playtest, acceptance, publication and the Notion changes are
  asked in one message, each point with its own "yes".
- `agent-guard` names the Write or Edit tool when it refuses a shell write of the planner or playtester. `git-flow`:
  uncommitted files of no task do not block publishing. Records never name the developer's other programs.
- Reason: in the attack-aim feature (tg-31) three failed runs of one network case took about 24 minutes, almost all of it
  waiting for a role that had already stopped; the developer answered three times after the playtest.

## Less Record Keeping: Run Card on Request, Closed Milestones Apart — 2026-12-23

- The coordinator no longer records start and end usage, permission mode or models per milestone. `run-card.md` is
  written only on developer request, from a shorter template; `Run-Report.mjs` gives models, time and tokens.
- `Tools/AI/Close-Milestone.mjs` moves a finished milestone's checks, findings and case results from `state.yaml` to
  `state-closed.yaml` before the next milestone starts. The validator and `state-check` check both files as one record
  and warn when a finished milestone was not moved. Existing completed features are not migrated.
- Reason: the hand-filled cost values of the combat feature could not be compared; its `state.yaml` grew to 81 KB and
  was re-read after each compaction. On a copy of it the moves leave 36 KB: the
  last milestone stays in `state.yaml`.

## Fewer False Stops: XL, Line Endings, agent-guard — 2026-12-23

- Automatic adds no stops for class XL: no developer playtest after each milestone and no acceptance of each milestone's
  first architecture. The developer adds stops through `checkpoints`.
- The coordinator no longer recommends switching the session model.
- `unity-implementer` implements L/XL and large M subtasks; the coordinator implements small ones itself. Implementation
  runs the PlayMode tests of its own change; the milestone's full set still runs at verification.
- The playtest driver ignores a tracked file whose line endings alone changed (`project_check.line_ending_only`) and
  names the changed files in `project_changed`. A content change still stops.
- `agent-guard` follows `cd`, expands temp variables and variables set in the same command, skips here-document bodies
  and allows `gh run view|list`. A `cd` or variable that ended or may not have happened does not count.
- The smoke scenario compiles again after the combat member renames.
- Reason: the developer cancelled the XL stops in the combat feature; the old delegation and PlayMode rules did not
  match practice; one milestone stopped on a line-ending rewrite; the guard refused commands that wrote only to temp.

## Source Recheck, Editor Reload Wait, Targeted Rework Playtest — 2026-12-23

- Before the final developer playtest the coordinator re-reads the feature's Notion sources through
  `notion-requirements` and shows the developer any difference from the accepted requirements.
- `validate-unity.ps1` waits up to 120 s per run for an open Editor that is reloading scripts instead of failing. An
  Editor is open when it holds `Temp/UnityLockfile`; without it the script still fails at once. A test run whose
  connection was closed is not repeated, because it may have started.
- Rework playtests run only cases with a stated link to the changed behavior, once per round.
- Reason: in the combat feature the cards changed after intake and the difference surfaced only at Notion
  finalization; two test runs failed during a domain reload; three regression cases were run or repeated needlessly.

## Playtest Reliability: State-Based Restart, Run Budget, Screenshots — 2026-12-21

- A network batch no longer reuses one session blindly. After each scenario the driver reads `session_intact`
  and `state_clean` (the feature's optional `_baseline.cs`, class `PlaytestBaseline`) and gives the next scenario a
  fresh MPPM session when either is false. No case needs a "destructive" label.
- `setup_failed`: a dirty baseline at the start of a case is not a verdict. In a reused session the case runs once
  more in a fresh one (`setup_retry`); in a fresh session the batch stops and the rest are `not_run`.
- Run budget: `-MaxBatchMinutes` (default 45) per batch and at most 2 playtest calls per agent case per
  milestone and profile; at a limit the playtester stops and reports.
- Stalls: every Unity CLI call is a child process killed after its timeout; `-MaxRunMinutes` (15) caps one
  invocation; a stall writes `diagnosis.txt`, stops Play Mode and ends as `stalled` with a suggested action. The
  playtester runs long commands in the background and does one recovery from the diagnosis, then reports.
- Leftover Play Mode of an interrupted run is stopped by the next driver start (owner marker
  `.ai/evidence/playtest/.active-run.json`); the developer is no longer asked.
- Harness: `pt.CaptureScreen` (Game view with UI), `pt.HideDebugOverlays`, `pt.SetDebugTool`; evidence level V lets
  the agent close plain visible-fact cases from a screenshot plus the state check. The developer keeps feel,
  whether a visual looks right, audio and balance.
- Models: `unity-planner` on Opus (standing authorization); experiment: `unity-playtester` on Haiku; models
  and playtest call counts are recorded per milestone in `state.yaml` (`models`).
- Reason: in combat MS-03 one shared session ran 16 network cases after a case that killed the client player;
  every later case failed in its own setup, and the loop ran about 1.5 hours.

## Cheaper Implementer, No Repeated Checks — 2026-12-16

- `unity-implementer` gets only `Read, Grep, Glob, Bash, Write, Edit`.
- `validate-unity.ps1` prints a short result (the command log stays in `result.json`),
  runs as one foreground call, and reuses a pass on identical `Assets/`, `Packages/` and
  `ProjectSettings/` unless `-Force`.
- `Invoke-Playtest.ps1 -CompileOnly` checks scenarios without Play Mode; after the same
  check has failed twice the playtester reports it.
- Reason: in the combat FEAT-001/002 runs the implementer started at about 60k tokens of
  context against 11–14k for agents with a tool list, and repeated requests while
  waiting for checks.

## PlayMode Runs That Did Not Finish — 2026-12-16

- `validate-unity.ps1` reads the result of `test status` and `recompile_status` also when the
  CLI exits non-zero. A failed test made the CLI exit 6 and the script waited 600 s for a
  result it already had, then reported `not_completed` without the failing tests.
- A second concurrent run, or a test run still going in the Editor, is refused at once.
- The default test wait is 300 s instead of 600 s; on expiry the message asks to restart
  the Editor.
- New `-ProjectRoot` parameter.
- Reason: in the combat FEAT-002 run about 33 of 44 minutes went into runs that did not
  finish: one hid three failed tests, then two overlapping runs hung the Editor (the
  overlap as the cause of the hang is likely, not proven).

## Shared Network Session — 2026-12-16

- `Invoke-Playtest.ps1 -Network` accepts several scenario files and runs them in one MPPM
  start per profile; the first starts the Fusion session, the next ones reuse it. When a
  scenario leaves the session, MPPM is restarted before the next one.
- Network cases run on `ideal` by default; `standard` runs once per task (final network
  milestone, network bugfix or rework retest, or developer command).
- The driver refuses to play when the open Editor scene is not the first build scene.
- The virtual player's own `Asset Database is set to Read Only` error no longer fails a
  network case; its count stays in the client notes. Deleting the clone's Library cache
  did not stop it.
- New parameters: `-ProjectRoot` (run tools from a worktree) and `-Session`.
- Measured on the three network cases of combat FEAT-001, `ideal` only: 2 min 48 s for one
  batch. The previous `standard` run of the same cases took six MPPM starts, about 12 min.
  The batch under `standard` (two MPPM starts for six case runs) took 5 min 43 s.
- Trade-off: batched cases share game state, and latency defects surface at the end of a
  task instead of at each milestone.

## Checks per Milestone — 2026-12-16

- A subtask keeps architecture, implementation and light checks (compile, filtered
  EditMode tests, strict architecture check, `git diff --check`). Independent review,
  PlayMode tests and agent playtest run once per milestone `MS-*`.
- Every class groups subtasks into milestones. Limits: S 1 subtask, 1 milestone; M 3, 1;
  L 6, 2; XL 12, 5.
- State: new `milestones` mapping and `current_milestone`; subtasks verified under the
  previous rules keep their own `review` and `verification`.
- Reason: the first XL run (combat system) planned 18 subtasks, and two of them cost
  about 70 and 95 minutes of agent work and 99.5 million tokens together with planning.
- Trade-off: a defect is found at the end of its milestone, after later subtasks were
  built on it.

## GD Documentation in Notion — 2026-12-10

- New developer-invoked skill `notion-gd` and subagent `notion-gd`: game-design
  documentation work in Notion with the GD (operations `G-*`, edit classes
  form/fact/content, feature brainstorm). Creative and content decisions stay with the GD.
- `notion-guard`: the main session and `notion-gd` may use any Notion tool;
  `notion-finalizer` is limited to search, fetch, queries, page updates and async checks.
  `agent-guard`: `notion-gd` writes only recovery receipts and runs no shell.
- `notion-feature-finalization`: does not edit the root page; drift outside the feature
  workflow is `G-SYNC`.
- GD follow-up (same day): Publication Boundary (no development logs or implementation
  detail in Notion, finalization writes decisions as rules into the contract),
  automatic quick `G-SYNC` (pages changed since the «Сверено» watermark on the root
  page) at the start of every `/notion-gd` invocation, full sync only on GD command and
  split across parallel workers, readback only after structural edits or warnings,
  `G-REFS` with schemes added to every formatted or drafted page lacking the media
  minimum. Reason: the first full pass took about 30 minutes and 446 tool calls.
- GD follow-up: Notion does not depend on branches or developer feature work; page
  bodies carry no implementation state, progress shows only as feature/task status, and
  `G-SYNC` no longer reads the repository.
- GD decisions: Single Source (one home page per topic, duplicates removed by the
  agent), no history blocks or source text in pages, task pages without code detail,
  English game terms kept, dates in a `Дата` property instead of titles.
- GD decision: target space structure (navigation root, concept doc, development plan,
  decision hub, ideas, one card per feature without separate specifications, task board).
- GD decision: `notion-gd` and the main session may delete, move and upload in Notion
  (deletion after the GD's confirmation); limits stay on the feature-workflow agents.
  Schemes are SVG images instead of Mermaid code blocks. Specifications are merged into
  feature cards; the root page is navigation only, so finalization no longer edits it.
  Feature status is `Статус` with four values; «Готова к реализации» or later marks a
  card as the accepted source for development. Who sets each status is written down in the
  GD skill; Notion process documents were brought in line with the current rules. The
  decision hub and technical decisions page are now rows of the «Идеи и решения» database.
- `notion-feature-requirements`: agent drafts, ideas under discussion and agent
  proposals are labelled as not accepted.
- Process rationale: `docs/notion/proposals/gd-process.md`; the documentation standard
  lives in Notion.

## Harness Review Fixes — 2026-12-10

- `agent-guard`: reviewers, `unity-acceptance` and `unity-planner` may run read-only
  `unity command` queries (the playtester's list), as their instructions say.
- `settings.json`: deny rules keep only push to `main`, branch deletion, force and
  `reset --hard` as a fallback for `guard`; merge/rebase/`-f` patterns removed (they
  blocked `git merge --abort`). Hook tests are allowed.
- Publication: one records commit (PR URL, PR review result) after git-flow publish,
  pushed under the same "yes" (`AGENTS.md`, coordinator, `git-flow`, `unity-pr-review`).
- `rework-reminder` also fires at Manual `acceptance`, where the final developer
  playtest happens.
- Permission mode: Manual runs in `default`; one wording in the coordinator,
  `stage-gate` and the README.
- `AGENTS.md`: spike exceptions (commits on `spike/*`, `unity-playtester` only),
  "developer-invoked only" replaces "manual-only", `Validate-WorkflowState` exit 2 means
  nothing to check.
- Schema 1 state support and the `combat-system` references removed (no such records
  remain). Feature folder and bug ID equal the branch name without its type prefix.
- Bug case template moved to `.claude/skills/unity-bugfix/templates/case.md` and linked;
  `session-start` shows the bugfix case of the current branch.
- Single owners for repeated rules: reviewer inputs in `review-standard.md`
  (Independence), no fallback Editor in `AGENTS.md`, model limits in `CLAUDE.md`; copies
  in agents, skills and the README are replaced by references or removed.
- Run card only for class L/XL or on developer request; S/M retrospective checks state
  and the conversation; the PR review result goes to `git.pr_review` without a run card.
- Automatic mode: stage responses before `manual_check` give only the *(S)* items.
- `-NetworkProfile standard` runs `ideal` and `poor` (two MPPM starts instead of four);
  `good` and `typical` stay for diagnosis.
- Hook command parsing ignores redirections (`2>&1`, `> file`): `guard` no longer blocks
  `git push -u origin <branch> 2>&1`. Read-only agents may run `unity --version`.

## Network Code Standard — 2026-12-10

- `docs/NETWORK_STANDARD.md`: rules for Fusion 2 code: roles and authority, the tick and
  render split, resimulation (what rolls back, guarding side effects), replicated state
  (types, models, accessor/mutator contracts, timers), change detection, input
  (`NetworkButtons`), RPCs, entities and spawning, statics, session and scene lifetime,
  verification, and known deviations of current code.
- New specialization skill `unity-networking` with guides: new network entity,
  replicated state, network input, RPCs and events, network state machines, network
  testing; checklist before review.
- Wiring: `AGENTS.md` (standard and skill selection), `ARCHITECTURE_RULES.md`,
  architecture/implementation/development/review skills, `review-standard.md` Network
  item, docs maps.

## Network Playtest — 2026-12-09

- `Invoke-Playtest.ps1 -Network` runs one scenario at once as host (main Editor) and client
  (Multiplayer Play Mode virtual player): it activates the MPPM scenario
  `Assets/Settings/PlayMode/AgentNetTest.asset`, starts it, compiles the scenario in the
  clone, starts both roles (each `script run` returns at once; results come back as files,
  because the CLI serializes long parallel calls), stops the scenario and checks both
  consoles. The client joins through `FusionBootstrap`'s own MPPM auto-connect. One verdict
  for both roles; the same exit codes.
- `-NetworkProfile` applies Fusion network conditions in memory in both processes and
  restores them after the run: `ideal` (none), `good` (40 ms, jitter 10 ms), `typical`
  (100 ms, jitter 20 ms, loss 1%), `poor` (200 ms, jitter 50 ms, loss 5%) or
  `lag<ms>[jit<ms>][loss<percent>]`. `standard` runs the four named profiles one after
  another with one verdict; verification requires it for every network case.
- Harness: `pt.Role`, `pt.StartNetwork()`, `pt.Signal`/`WaitSignal`, `pt.Publish`/`WaitValue`,
  `pt.PlayerObject(id)`, `pt.Rtt`. Example `Scenarios/Network-Move-TechnicalPrototype.cs`.
- Project: package `com.unity.multiplayer.playmode` 2.0.2 (Editor-only) and its
  `ProjectSettings/VirtualProjectsConfig.json`. Based on spikes tg-15 and tg-16.

## CI for Pull Requests — 2026-12-05

- GitHub Actions workflow `Workflow checks` runs on every PR into `main` (and by hand):
  hook and state tests, `Validate-WorkflowState` (no state files is not an error),
  `Test-WorkflowTools`, `Validate-Architecture -Mode Strict` and `git diff --check` of the
  PR. Unity compilation and tests stay local in the connected Editor.

## Spike Track — 2026-12-05

- New manual-only skill `unity-spike`: a standalone, lightweight process for one
  question (feasibility, tool, technique, feel), separate from feature and bugfix
  workflows. One stop for the frame, a usage budget read with `get_usage`, compile as
  the only required check, no reviews or state, a report in `.ai/spikes/<id>/spike.md`.
- Spike branches (`spike/<task-id>-<name>`, git-flow type `spike`) are pushed for
  reference and never get a PR into `main`; `guard` denies `gh pr create` from them
  (`--head`, `-H` in any form, or the current branch; allowed when Git cannot name it).
  A follow-up task cites the report in its requirements and rebuilds the result.

## Notion Agents Without Inline MCP Servers — 2026-12-05

- `notion-requirements` and `notion-finalizer` drop the inline `mcpServers` entry, which
  gave them no tools; both use the user-scope `notion` server through their `tools`
  list. `docs/notion/README.md` describes only that setup.

## PR #11 Copilot Review Fixes — 2026-12-05

- `agent-guard`: `unity-playtester` no longer runs `unity command test run`; PlayMode
  regression tests go only through `validate-unity.ps1 -Mode PlayMode [-Filter <name>]`,
  with a before/after `git status` of `Assets/`, `ProjectSettings/` and `Packages/`.
- State validator: in Manual mode requirements, planning, acceptance and each
  subtask's architecture, review and verification count as done only when `accepted`
  (or `not_applicable`); `complete` and `agent_passed` no longer pass these gates.
- `Invoke-Playtest.ps1` confirms through `editor status` that Play Mode stopped; an
  unconfirmed stop returns `not_completed` (exit 6) instead of the scenario verdict.
  The project snapshot also lists ignored files; edits inside already ignored files
  remain undetected.

## PR #11 Review Fixes — 2026-12-05

- `guard`: option flags before `pr` or `merge` (`-R`, `--repo`) no longer hide
  `gh pr merge` or PR approval; pushes to tags or other non-branch refs are denied.
- AGENTS.md: the publish "yes" may be asked with the whole-feature acceptance question,
  as the coordinator, bugfix and git-flow already do.
- Bug case template gains mode, branch, base and PR fields; the legacy bug
  `state.yaml` template is removed.
- In the Claude desktop app the coordinator reads usage and the permission mode with
  the app's session tools; it asks the developer only where they are missing or a read
  fails, and records "unknown" without an answer (PR-11-REV-007).
- `settings.json` allows read-only `git fetch` and `gh pr view|diff|checks` without a
  prompt (PR-11-REV-006). A short tag name in `git push origin <name>` stays
  indistinguishable from a branch for `guard` (PR-11-REV-008, accepted).
- `Claude outputs/` (local working notes) is ignored by Git.

## Git Flow and Pull Request Review — 2026-12-05

- New skill `git-flow`: `start` creates `<type>/<task-id>-<name>` from `origin/main`;
  `publish` pushes the branch, opens a PR into `main` from `templates/pr-body.md` and
  runs the PR review. The coordinator asks for the task ID with mode and class and
  starts the branch; the acceptance question also asks whether to publish. unity-bugfix
  uses the same steps. Merge stays with the developer.
- New process `unity-pr-review` with the read-only `unity-pr-reviewer` subagent: the
  whole branch against `main`, branch hygiene and the PR description; findings go to
  chat and are posted as a PR comment only after the developer's "yes".
- New shared [Review Standard](review-standard.md): what to check, findings and
  severities for both the subtask review and the PR review.
- Hooks: `guard` blocks `gh pr merge` and PR approval; `agent-guard` keeps
  `unity-pr-reviewer` read-only and limits read-only agents to `gh` queries.
- `guard` allows only `git push [-u] origin <branch>` to a named non-main branch (no
  tags, force or deletion); `settings.json` denies push to `main` and branch deletion.

## Pilot 2 Fixes (camera-look-ahead) — 2026-12-05

- The coordinator asks for the session's permission mode at the start, with `/usage`.
- The end `/usage` values are requested with the whole-feature acceptance question,
  the last planned developer turn, instead of after completion.
- The one-line retrospective of class S (and M without process events) checks the run
  card for `unknown` or empty fields, repeated stages or runs and developer
  interventions, and names each gap as a `RET-*` proposal.

## Simplification — 2026-12-05

- Notion: the two Notion skills own dispatch and worker rules; `docs/notion/README.md`
  is a short overview; `feature-integration.md`, `operation-contract.md` and
  `documentation-standard.md` removed (Git history keeps them).
- Invocation: AGENTS.md Skill Selection is the only owner of invocation rules; stage
  skill descriptions say only which stage dispatches them; bugfix, refactoring and
  coordinator keep one sentence each; the duplicate CLAUDE.md line is removed.
- Roles: AGENTS.md lists the authorized roles; the coordinator table says when each is
  used; model and effort live only in agent frontmatter; the README roles table is a link.
- Mandatory stops and permission modes: listed only in the coordinator; AGENTS.md,
  the workflow README and unity-bugfix link to it.
- `state.yaml` template: the comment block is a field and value list (87 → 63 lines);
  status meanings stay in the coordinator, stage-rules and verification.
- unity-ui-toolkit: process rules (gates, approvals, bugfix, Notion, commits) removed;
  `SKILL.md` maps UI phases to host stages; `workflow-integration.md` removed;
  `response-formats.md` keeps only UI content tables (4,734 → 3,561 words).
- unity-refactoring: `SKILL.md` condensed with the same task, response items and
  permissions (844 → 559 words).
- unity-bugfix: mode and records merged into Start and Records; acceptance and
  delivery merged into step 5; general check and Editor rules point to AGENTS.md
  (690 → 559 words).
- Coordinator: Stage Route and Behavior by Mode are one table; Feature Files, State and
  Decisions, Process History, run card and Rework are one Records section; Notion, UI
  and Commits merged; acceptance rules owned by stage-rules are not repeated
  (2,233 → 1,740 words).

## Process Review Fixes — 2026-12-05

- Coordinator asks for `/usage` values at the start and before the run card, names the session
  model and recommends Sonnet once when Opus was not requested; reclassification goes to
  `class_history`.
- Manual works in `default` or `acceptEdits`; the `stage-gate` denial explains that `Assets/`
  edits need permission to enter implementation instead of asking to change the permission mode.
- Manual asks acceptance and the next-stage permission in one question.
- State template comments match case owners; requirements no longer names the next stage;
  review finding IDs are subtask-scoped; README stops include release.
- `validate-unity.ps1 -Filter` rejects `|` alternatives (one name or prefix per run).
- Removed the superseded `docs/notion/IMPLEMENTATION_REPORT.md` (kept in Git history).

## Pilot Fixes (enemy-count-cheat) — 2026-12-05

- `stage-gate` checks only the current feature (named in the branch, else the latest updated
  state with a mode); schema 1 records without mode never gate.
- The coordinator makes one final local commit of `.ai/features/<feature>/` at completion;
  `process-history.md` is committed with the records, never published to Notion.
- `trough-plain`: self-contained statements (object, action, place; IDs explained).
- Case owners: `agent` cases (pass/fail criteria) close with `agent_passed`; `developer` cases
  (feel, UI readability, keyboard/mouse, visuals, audio) wait for one final developer playtest
  (`manual_check` in Automatic, start of `acceptance` in Manual). Validator rules and tests added.
- Review and architecture check types against `docs/CONVENTIONS.md` (categories, suffixes, Static).
- Playtest scenarios build extra test data in memory; nobody writes or mutates assets for a playtest.
- `dotnet build` is a fallback when the Editor is unavailable (stale Unity-generated csproj).
- `.gitattributes`: Unity serialized YAML has `-whitespace`, so `git diff --check` ignores the
  trailing spaces the Editor writes.

## Response Style — 2026-12-04

- Project output style `trough-plain` (`.claude/output-styles/`, `"outputStyle"` in
  `.claude/settings.json`), adapted from the PNN `pnn-plain` style: answer length by question,
  strict technical register, result first, tables for files, checks, stages, subtasks, findings,
  cases and rework remarks, facts with references. Chat answers only; subagents and workflow
  documents keep their own formats. `stage-rules.md`: the stage defines content, the style form.

## Instruction Audit Fixes — 2026-12-04

- Bugfix playtest scenarios live in `.ai/bugs/<bug-id>/playtest/`; `agent-guard` allows them.
- Class S: acceptance without `unity-acceptance`; Manual merges it into the verification
  response, Automatic adds a short coverage table after `manual_check`.
- Playtest exit 6: a non-compiling scenario is fixed and run once more, otherwise `inconclusive`.
  Manual: `agent_failed`/`inconclusive` cases go to the developer before their playtest.
- Any open P0–P2 after the second review round is a mandatory stop (feature and bugfix).
- Rework remarks are recorded by the coordinator: in state for a feature, in `case.md` for a bugfix.
- Aligned retrospective (S always one line), run card timing, UI prototype in Automatic, Notion
  wording (`disable-model-invocation`, no separate Notion dispatcher); playtest tiers are named
  smoke / case scenario / regression instead of P0–P2.

## Unity Pipeline 1.0.1 — 2026-12-04

- `com.unity.pipeline` 0.7.0-exp.1 → 1.0.1, matching Unity CLI 1.0.1 (the CLI updated itself; with
  the old package every `unity status` logged an unknown `editor status` command error).
- Pipeline 1.0 renames commands into groups (`editor status`, `script run`, `console clear`,
  `editor.playmode start`/`stop`, `script recompile`, `test run`/`status`), uses kebab-case
  parameters (`--dry-run`, `--async-tests`, `--filter-type`), prints only the result JSON on stdout
  and reports failures on stderr. `Invoke-Playtest.ps1`, `validate-unity.ps1`, the workflow-tool fake
  CLI and the playtester read-only list in `agent-guard` follow the new contract.
- Verified live: `validate-unity` Diagnose and Compile, the smoke playtest (7/7, clean console), and
  `unity status` no longer writes console errors.

## Playtest Dry Run Fixes — 2026-12-04

- `Invoke-Playtest.ps1`: the compile check passes `--timeout_ms`/`--timeout` and retries one
  `EDITOR_TIMEOUT` (reported as a timeout, not a compile error); the scenario run gets an Editor-side
  budget of twice `-TimeoutSeconds` instead of the 30 s default.
- `Invoke-Playtest.ps1` and `validate-unity.ps1` poll the Pipeline `editor_status` instead of
  `unity status`: CLI 1.0.1 sends it to Pipeline 0.7.0-exp.1 as an unknown `editor status` command,
  which logged console errors and failed the playtest console gate.
- `settings.json` allows `Invoke-Playtest.ps1`, `Validate-WorkflowState.mjs` and `Run-Report.mjs`.
- Verified: `unity-playtester` ran the smoke scenario end to end (7/7 checks, clean console,
  project unchanged, no permission prompts).

## Run Card — 2026-12-04

- New `templates/run-card.md`: task, class and mode, executors with actual models, review and
  agent/developer playtest results, rework, costs and tokens. The coordinator writes
  `.ai/features/<feature>/run-card.md` before the retrospective (or on an early stop) and asks
  for `/usage` at the start; the retrospective reads it. Bugfix adds one on request.
- `Tools/AI/Run-Report.mjs` sums transcript token usage (de-duplicated by message ID) by session,
  model and agent, with wall and active time, for `--feature`, `--bug`, `--session` or `--latest`.

## Workflow State Validator — 2026-12-04

- `Tools/AI/Validate-WorkflowState.mjs` (logic in `.claude/hooks/lib/state-validate.mjs`) checks
  schema 2 state: required fields and enums, stage order against results, current subtask,
  subtask stage order, open P0–P2 after review, case evidence (`input_level`, evidence, developer
  source), review rounds in Automatic, rework IDs and escalation warnings. Schema 1 only warns.
- New PostToolUse hook `state-check` returns validation errors after every `state.yaml` edit;
  `session-start` flags an invalid state. 29 new test cases.

## Shorter Stage Instructions — 2026-12-04

- Removed the completed `CLAUDE_MIGRATION_PLAN.md`, `bugfix-reference.md` (it restated
  `unity-bugfix`) and the Codex-era CHANGELOG entries; they remain in Git history.
- New `unity-feature-development-v2/stage-rules.md` holds the rules every stage repeated:
  entry and ownership, document revisions, default prohibitions, response length by class,
  statuses and the Automatic self-check. Stage skills now state only their specifics and
  mark the response items kept for class S; stage skills shrank from about 840 to 550 lines.
- The coordinator refers to AGENTS for commits and drops the legacy-workflow note.

## Agent Playtest in Verification — 2026-12-04

- New `unity-playtester` (sonnet / medium) runs the agent playtest at verification in both
  modes: scenarios per `CASE-*` in `.ai/features/<f>/playtest/`, input levels I1/I2/I3, scope by
  class, statuses `agent_passed`/`agent_failed`/`inconclusive`. `agent-guard` limits it to
  playtest files, `Invoke-Playtest.ps1` and read-only `unity command` queries.
- Automatic: `agent_failed` returns the subtask to implementation; `project_changed` is a
  mandatory stop. Architecture names observable state and, for L/XL, PlayMode regression tests.

## Agent Playtest Harness — 2026-12-04

- Added `Tools/AI/Playtest/`: `Invoke-Playtest.ps1` (exit 0 passed, 1 failed, 4 editor unavailable,
  5 inconclusive, 6 not completed, 7 project changed), `PlaytestHarness.cs` (scene readiness, Fusion
  single-player start through `FusionBootstrap`, virtual gamepad input, checks, trace, camera frames,
  Editor console errors) and the P0 smoke scenario for `Scene_TechnicalPrototype`.
- Verified live: smoke passed 7/7 in about 40 s; a deliberate failing scenario returned `failed`
  with the logged error. Workflow stages and roles are not changed yet.

## Task Classes S/M/L/XL and Role Models — 2026-12-04

- Classes are chosen by signals (files, networking, scenes, contracts, design unknowns).
  New class XL for a whole game system or epic: design-document reference instead of
  copied requirements, milestones `MS-*` with a developer playtest after each, the first
  architecture of a milestone always stops, spike subtasks for blocking unknowns.
- New `unity-planner` (sonnet / high) writes planning and architecture for L/XL;
  `agent-guard` limits it to those documents. `unity-implementer` effort low → medium.
  Reviewer gets effort high and a `network` focus pass for Fusion changes in L/XL.
  The coordinator table lists every role with its model; Opus only on developer request.
- `stage-gate` denies early `Assets/` edits in Manual mode under `auto`, `acceptEdits`,
  `dontAsk` or `bypassPermissions`, since those modes may resolve its question unattended.

## Asset Guard Shell Edits — 2026-12-04

- `asset-guard` now asks (not only denies) for in-place shell edits (`sed -i`, `perl -i`,
  `tee`, redirects, `Set-Content`/`Add-Content`/`Out-File`) of `ProjectSettings/`,
  `Packages/` and serialized assets, matching `Edit`/`Write`. A deny still wins.

## Notion MCP Connection — 2026-12-04

- The inline `mcpServers` entry in `notion-requirements` / `notion-finalizer` did not give
  the agents Notion tools. The working setup is a user-scope server
  (`claude mcp add --transport http notion https://mcp.notion.com/mcp --scope user`) with
  OAuth through `/mcp`; recorded in `docs/notion/README.md`.
- Verified live: `notion-requirements` fetched the TroughGame root page; `notion-guard`
  denied a main-session `notion-search` and a non-read `notion-get-self` from
  `notion-requirements`. `notion-finalizer` writes were not exercised.

## Unity Plugin Skill Names — 2026-12-04

- Confirmed against `unity@unity-agent-plugin` 0.1.10-beta: the only client skill is
  `unity:using-unity`; Editor and UI guidance are its sub-skills `unity-cli`,
  `unity-pipeline` and `create-ui`. Replaced the nonexistent `unity:unity-cli` and
  `unity:ui-uitk` in `AGENTS.md` and `unity-ui-toolkit`.
- `validate-unity.ps1` keeps `--caller plugin --skill <task skill>`: per the plugin's
  `unity-cli` guidance these flags only label the invocation with the calling skill.

## Claude Code Migration — 2026-12-04

- Moved the skill pack from `.agents/skills/` to `.claude/skills/` (Git history kept);
  removed Codex `agents/openai.yaml`. Manual-only skills use `disable-model-invocation`;
  `unity-ui-toolkit` keeps automatic selection. Invocation is `/skill-name`.
- Added `CLAUDE.md` (imports `AGENTS.md`), `.claude/rules/unity-assets.md`, and ignored
  `CLAUDE.local.md` / `.claude/settings.local.json`.
- Added Manual and Automatic modes, task classes S/M/L, mandatory stops, the
  `manual_check` stage and state schema 2 (`agent_passed`, `pending_developer`).
  Existing schema 1 features are asked for mode and class on resume, not migrated silently.
- Added `unity-feature-rework` (defect / misread / new); bugfix gained both modes.
- Added subagents `unity-code-reviewer`, `unity-implementer`, `unity-acceptance`,
  `notion-requirements`, `notion-finalizer`; Notion handoff uses them instead of `fork_turns`.
- Added project permissions and hooks (`guard`, `asset-guard`, `agent-guard`,
  `notion-guard`, `stage-gate`, `session-start`, `rework-reminder`) with tests.
- Automatic mode may make one local commit per subtask after independent review and
  green checks; push, PR, merge, release and Notion writes still need an explicit "yes".

## Earlier History

Codex-era versions (1.2-tg.1 to 1.7-tg.1, V2 Activation, Manual Refactoring;
2026-10-12 to 2026-10-19) and the completed Claude migration plan are in Git history.

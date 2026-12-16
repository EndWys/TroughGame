# Run Card: <feature> (<FEAT range>)

<!-- Written by the coordinator before the retrospective (or when the developer stops the run), to compare
runs and configurations by data. Facts only; "unknown" when a value is not available. No
secrets, dumps or personal data. Generate the token table with Tools/AI/Run-Report.mjs. -->

## Task

| Field | Value |
| --- | --- |
| Request (developer's wording, short) | |
| Class and reason; reclassified? | |
| Mode; `mode_authorization` | |
| Permission mode (app session info, or the developer at start) | default / acceptEdits / auto |
| Milestones and subtasks planned / delivered | |
| Base commit → last commit; branch | |
| Process snapshot | last commit touching `.claude/` (`git log -1 --format=%h -- .claude`) |

## Executors

| Role | Agent | Model / effort (actual) | Runs | Substitutions and why |
| --- | --- | --- | --- | --- |
| Coordinator | main session | | | |
| Planning / architecture | main session or `unity-planner` | | | |
| Implementation | main session or `unity-implementer` | | | |
| Review | `unity-code-reviewer` | | | |
| Agent playtest | `unity-playtester` | | | |
| Coverage | `unity-acceptance` | | | |

## Results

- **Commits:** one line per subtask.
- **Review:** rounds per milestone; findings by severity (P0/P1/P2/P3) and how many were fixed,
  deferred or rejected.
- **Agent playtest:** cases `agent_passed` (by input level) / `agent_failed` / `inconclusive`;
  failures the agent found before the developer.
- **Developer playtest:** cases passed / failed; problems the agent playtest missed.
- **Checks unavailable:** which and why.
- **Acceptance:** accepted / gaps.

## Rework

| Round | Remarks: defect / misread / new | Extra stages repeated |
| --- | --- | --- |

## Costs

| Metric | Value |
| --- | --- |
| Wall time / active time (from the report) | |
| Developer turns (from the report) | |
| Developer interventions (corrections or redirections, not approvals) | |
| Mandatory stops in Automatic (which) | |
| Repeated stages (which, why) | |
| Usage before → after: 5-hour % / weekly % (app usage tool, or the developer's `/usage`) | |
| Limit hit or model switch | |

### Tokens

<!-- node ./Tools/AI/Run-Report.mjs --feature <feature> [--since <ISO>] ; paste the output. -->

## Observations

At most three facts for the retrospective (what slowed the run, what the agent playtest or
review caught, what the class or mode got wrong). No proposals here.

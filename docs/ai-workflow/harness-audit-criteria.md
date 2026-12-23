# Harness Audit Criteria

Criteria for auditing this repository's agent harness on Claude Opus 5.6 and Claude
Sonnet 5.6. Revised 2026-12-23. First result: [harness-audit-candidates.md](harness-audit-candidates.md).
Sources 1-9 were read through a fetch subagent and partly summarized; 10-11 were read in full.

## Scope

`AGENTS.md`, `CLAUDE.md`, `.claude/` (agents, skills, hooks, rules, settings, output
style), `docs/` files that skills load, and `Tools/AI/`.

## Ground rules

- A finding is a hypothesis. Remove or weaken a component only after a comparison run.
- The goal is instructions that still fit the current model, not the shortest text.
- Re-run the audit when the default model changes.
- Behavior listed in group G is a possibility from the vendor guides. Change the harness
  only where a run of this project shows it. The sample prompts in sources 10 and 11 are
  for direct API applications; Claude Code does not need them.
- The audit reports; it does not edit harness files without developer approval.

## Criteria

`S` lists source IDs from the table at the end.

### A. Instruction files

| ID | Check | Fails when | S |
| --- | --- | --- | --- |
| A1 | Each line of `AGENTS.md`/`CLAUDE.md` gives something the agent cannot get from code, or would not look up. | A line restates the file tree or architecture that the code shows. | 1, 4, 5 |
| A2 | Size: under 200 lines per file; entry file works as a map to other documents. | Long procedures sit in the entry file instead of a skill. | 1, 3, 5 |
| A3 | Every path, command, tool name and model name exists. | A stale reference is found. | 7, 8 |
| A4 | No two instructions contradict each other. | Two files give different rules for one action. | 7 |
| A5 | Each rule has one owner document. | The same rule is written in two or more places. | 1 |
| A6 | No pressure wording (`CRITICAL`, `MUST`, all caps) used to force compliance. | A rule relies on emphasis; a rule with no exceptions is not a hook. | 2, 5, 7 |
| A7 | Rules state the goal and reason; exact steps only for fragile or order-dependent actions. | A fixed script covers open-ended work. | 1, 7 |

### B. Skills and workflow

| ID | Check | Fails when | S |
| --- | --- | --- | --- |
| B1 | A skill loads only what its stage needs; long material is split into files. | A stage reads whole documents by default. | 1, 3 |
| B2 | Completion criteria are written and testable. | "Done" is left to the agent's opinion. | 6, 7 |
| B3 | Each stage, gate and state file has a named failure it prevents. | A stage exists and nobody can name the failure. | 6, 9 |
| B4 | No generic "double-check your work" steps. Checks against written criteria stay. | A bolt-on self-check follows a step. | 2, 7 |
| B5 | Side-effecting skills start only on the developer's request. | A publish or delete skill can start on the model's choice. | 5 |

### C. Verification and review

| ID | Check | Fails when | S |
| --- | --- | --- | --- |
| C1 | Review runs on the finished result, not on every step. A per-unit review is justified by findings. | Several reviewers cover the same change, or one finds nothing over many runs. | 7, 9 |
| C2 | The reviewer is a separate agent with read-only tools where possible. | The author grades its own work. | 5, 6 |
| C3 | Results come with evidence: command, output, exit code. | "Tests pass" is accepted without output. | 5 |
| C4 | Deterministic checks (compile, tests, validators, lint) cover what text rules ask for. | A recurring defect has only a written rule. | 5, 8 |
| C5 | Check failure messages tell the agent how to fix the problem. | A hook or validator only says "blocked". | 3 |
| C6 | The reviewer prompt limits scope (no style remarks unless wanted). | Review produces findings only to report something. | 5 |

### D. Delegation

| ID | Check | Fails when | S |
| --- | --- | --- | --- |
| D1 | Delegation is for isolated or parallel work; no mandate to delegate. | A subagent is required for a task of a few tool calls. | 2, 5, 9 |
| D2 | Each fixed specialist role has a measured or named benefit. | Roles mirror an organisation chart. | 9 |
| D3 | A subagent gets the context it needs and returns a short result. | The caller has to redo the subagent's reading. | 5 |

### E. Hooks, permissions, tools

| ID | Check | Fails when | S |
| --- | --- | --- | --- |
| E1 | Irreversible actions are blocked or confirmed in code, not only in text. | Push, delete or external writes depend on a written rule. | 2, 5 |
| E2 | The enforced set stays small; each hook or deny rule is a rule with no exceptions. | A hook enforces a preference. | 5 |
| E3 | Hooks have tests, and a false block is recoverable. | A guard blocks legitimate work with no way out. | 8 |
| E4 | No duplicate or overlapping tools and scripts. | Two scripts do one job. | 7, 9 |
| E5 | No silent truncation and no error reported as success. | A script exits 0 on failure. | 9 |

### F. Budgets and settings

| ID | Check | Fails when | S |
| --- | --- | --- | --- |
| F1 | Model, effort, caps and timeouts are set per current model and have a recorded reason. | A value was copied from an older model. | 2, 9 |
| F2 | Quality problems are addressed with effort or criteria before new instructions. | A booster line was added instead. | 2, 7 |
| F3 | Long unattended runs show time limits and can report a broken task. | A run cannot say that a file or credential is missing. | 7, 9 |
| F4 | No model-specific workarounds left from older models (forced reasoning tags, "do not be lazy", todo scaffolds). | A workaround has no current failure behind it. | 7, 9 |

### G. Behavior of Opus 5.6 and Sonnet 5.6

| ID | Model | Check | Fails when | S |
| --- | --- | --- | --- | --- |
| G1 | both | Style and format rules (output style, response standards, memory) still give the wanted text when followed literally. | A blanket rule (drop grammar, never use X) or a rule written for an older model distorts answers. | 10, 11 |
| G2 | both | Stop and ask-first rules cover only irreversible, permissioned or scope-changing actions. | A run stops over a minor side effect, or two stop rules disagree. | 9, 10, 11 |
| G3 | both | Effort is explicit for every role and was tested on this model; `medium` is the starting point. | A level was carried over from 5.5; the same name does not mean the same amount of thinking. | 10, 11 |
| G4 | Opus | Warnings and notes from other agents are inputs to check, not orders. | Work stays unfinished because of another agent's remark. | 10 |
| G5 | Opus | Slow checks are filtered, reused and bounded in time. | The same long check repeats on unchanged files. | 10 |
| G6 | Opus | A stage names what to read. | A stage reads much more than its result needs. | 10 |
| G7 | Sonnet | Final reports list changes, failures, assumptions and unverified items. | The caller finds an omitted failure later. | 11 |
| G8 | Sonnet | The scope limit is stated once, clearly. | The diff holds changes nobody asked for. | 11 |
| G9 | Sonnet | State needed after compaction (paths, IDs, decisions) is on disk and short. | A resumed session loses file paths or reads a large log to find the next step. | 11 |

## Measuring a change

1. Choose several real past tasks of this project as the test set (vendor guides and
   papers give no fixed number that fits this repository).
2. Change one component at a time.
3. Before removing a guard, reproduce the failure it was added for.
4. Compare result quality, tool calls, tokens or cost, and time. Task success alone
   can hide a cost difference.
5. Keep the change only if quality does not drop. No finding means no change.

## Keep by default

Facts the model cannot infer (Unity GUID and `.meta` rules, project boundaries,
environment traps), deterministic checks, security guards, developer approval before
irreversible actions, and components with a measured benefit.

## Finding format

`criterion ID | file:line | problem | evidence | proposed change (keep, rewrite, remove,
add, measure) | confidence (high, medium, low)`

## Candidate lists

An audit ends with two ranked lists, **remove** and **simplify**, plus what to measure
and what to keep. A component goes to **remove** when nothing would be lost or a named
replacement already exists. It goes to **simplify** when its purpose holds but its size,
duplication or conditions do not. A component with a recorded catch is not a removal candidate.

## Sources

| ID | Source | Type and limits |
| --- | --- | --- |
| 1 | [Context engineering for Claude 5](https://claude.dev/blog/the-new-rules-of-context-engineering-for-claude-5-generation-models/), 2026-07 | Vendor-style blog; domain ownership not confirmed |
| 2 | [Claude prompting best practices](https://platform.claude.com/docs/en/build-with-claude/prompt-engineering/claude-prompting-best-practices) | Anthropic docs, undated |
| 3 | [OpenAI: Harness engineering](https://openai.com/index/harness-engineering/), 2026-02 | OpenAI experience report, Codex |
| 4 | [Evaluating AGENTS.md](https://arxiv.org/abs/2602.11988), v3 2026-09 | Preprint: context files did not raise success, cost rose over 20% |
| 5 | [Claude Code best practices](https://code.claude.com/docs/en/best-practices) | Anthropic docs, undated |
| 6 | [Harness design for long-running apps](https://www.anthropic.com/engineering/harness-design-long-running-apps), 2026-03 | Anthropic engineering, older models |
| 7 | [claude-api prompt audit](https://raw.githubusercontent.com/anthropics/skills/main/skills/claude-api/shared/prompt-audit.md) | Anthropic repository, marked educational |
| 8 | [When Instruction Files Go Stale](https://arxiv.org/abs/2611.09802), 2026-11, and [Lessons Outlive Their Failures](https://arxiv.org/abs/2610.32578), 2026-10 | Preprints, small samples |
| 9 | [claude-api harness audit](https://raw.githubusercontent.com/anthropics/skills/main/skills/claude-api/shared/harness-audit.md) | Anthropic repository, marked educational |
| 10 | [Prompting Claude Opus 5.6](https://platform.claude.com/docs/en/build-with-claude/prompt-engineering/prompting-claude-opus-5-6) | Anthropic docs, read 2026-12-23 |
| 11 | [Prompting Claude Sonnet 5.6](https://platform.claude.com/docs/en/build-with-claude/prompt-engineering/prompting-claude-sonnet-5-6) | Anthropic docs, read 2026-12-23 |

Related: [Unhobbling agent harnesses](https://claude.dev/blog/unhobbling-agent-harnesses/), 2026-12.

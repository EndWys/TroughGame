---
name: unity-bugfix
description: Run the TroughGame bugfix process only when the developer explicitly requests this skill or starts/resumes the bugfix workflow. Never select automatically for a defect, failed test, review feedback or feature correction.
disable-model-invocation: true
argument-hint: "[defect description or resume <bug>]"
---

# Manual Bugfix Workflow

## Invocation

Start only on a direct developer command naming `/unity-bugfix`, this skill, or
explicitly starting/resuming the bugfix workflow. A generic request to fix code,
reported bug, failed check, task URL or feature-workflow reference is not a command
to invoke this skill. Never invoke it automatically from feature or UI work.
Once manually started, continue the same authorized bug process across turns without
asking to invoke it again. Do not treat an old automatic invocation as authorization
to resume it. The developer can return to ordinary feature work at any time.

## Process

1. **Analyze.** Establish expected/actual behavior, a minimal reproducer and available
   evidence. Inspect existing code/logs first. Explain the likely cause and confidence;
   distinguish a confirmed mechanism from a hypothesis. Ask only blocking questions.
2. **Agree the next action.** A confirmed cause leads to an exact fix proposal:
   affected files/objects, before/after behavior, risks and checks. If evidence is
   insufficient, propose the smallest useful diagnostic action with expected outcomes,
   impact and a stop condition. Get approval for new probes or the fix unless already
   authorized. Diagnostic approval does not authorize a production fix. Do not invent
   alternative fixes or repeat approval for an unchanged plan.
3. **Fix.** Implement the agreed correction within scope. Remove temporary probes
   unless their retention is accepted. Changed scope or an invalidated hypothesis
   returns to analysis/proposal; do not silently redesign the feature.
4. **Verify and accept.** Run relevant project checks, repeat the original case and
   check affected adjacent behavior. When the defect is observable in Play Mode, the
   `unity-playtester` subagent reproduces the original case as a scenario in
   `.ai/bugs/<bug-id>/playtest/` (embedded: the host feature's `playtest/`) before the
   developer decision (see the Agent Playtest and Case Owners sections of
   [unity-feature-verification-v2](../unity-feature-verification-v2/SKILL.md)). Review the
   final diff and report actual results and limitations. Obtain developer diff
   acceptance; a developer retest is needed only when the defect concerns feel or
   something the agent cannot observe, otherwise the developer accepts the agent
   evidence. One response can cover both when its evidence is explicit. Failed
   retest returns to analysis. Compilation alone does not prove the defect fixed.
5. **Deliver.** Summarize cause, correction and verification. For an embedded fix,
   return to the same feature subtask/checkpoint under its existing gates. A developer
   instruction to fix and continue already authorizes that return; no extra ceremony.

## Records and Integration

Keep one short case: expected/actual, cause/evidence, agreed action, changes and
verification. On a developer request (for example a pilot) add `run-card.md` next to it
from the [feature run card template](../unity-feature-development-v2/templates/run-card.md)
with `node ./Tools/AI/Run-Report.mjs --bug <bug-id>`. No mandatory response tables, likelihood/complexity matrix, separate
audit report or repeated stage receipts. Use a table only when it improves clarity.
For standalone work use `.ai/bugs/<bug-id>/case.md`; new work needs no state YAML.
For a manually requested embedded process reuse the current feature artifact or its
existing bug case. Never create a new FEAT or duplicate state/evidence/checkpoints.
Preserve existing case/state/approvals on resume; do not migrate or regenerate them.

Follow AGENTS and local architecture/conventions. Use the installed Unity CLI skill for Editor
operations and UI Toolkit guidance when relevant; do not start a fallback Editor.
Apply relevant architecture/build/diff and connected-Editor checks. State unavailable
checks honestly and add a regression test only when it meaningfully protects behavior.
After accepted standalone diff/retest and passing checks, the existing permission for
one scoped local fix commit remains; preserve unrelated staged work. Embedded commits
belong to the host. No push/merge/release or Notion invocation is authorized here.

## Modes

At start ask once for the mode (Manual or Automatic) and record it with the
developer's quote in the case. Change it only by developer command.

- **Manual**: the process above unchanged; every approval in steps 2–4 is the
  developer's.
- **Automatic**: proceed from analysis to fix without asking only when the cause is
  **confirmed** by evidence (reproduced mechanism, not a hypothesis). A hypothesis, a
  needed diagnostic probe, a scope change, or any mandatory stop from the feature
  coordinator (new package or `.asmdef`, unavailable Editor, push/PR/Notion) stops for
  the developer. After the fix, run the checks and an independent review by the
  `unity-code-reviewer` subagent (fix P0–P2, max 2 rounds; open P0–P2 after round 2 stops), make one scoped local
  commit, then **stop for the developer decision** (retest only as in step 4). Remarks are recorded
  verbatim in `case.md` and handled as in [unity-feature-rework](../unity-feature-rework/SKILL.md).

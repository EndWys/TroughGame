# Process Review Journal

Memory of the [process review](SKILL.md): what was changed, what it should achieve, what
was declined. Newest first; one row per proposal. Older audit decisions are in
[harness-audit-candidates.md](../../../docs/ai-workflow/harness-audit-candidates.md).

Status: `proposed` (no answer yet), `watching`, `helped`, `no effect`, `harmful`, `declined`, `removed`.

## Reviews

| Date | Reviewed up to | Work | Result |
| --- | --- | --- | --- |
| 2026-12-28 | 8d07b00e | tg-31, tg-34; process changes tg-32 to tg-37 | Trial run, 3 proposals |

## Changes and Proposals

| ID | Change | Expected effect | Status | Evidence |
| --- | --- | --- | --- | --- |
| PRO-2026-12-28-1 | Correct simple `P3` findings (tests, unused code, a local check) before the playtest instead of deferring them | The pull request review of the next feature repeats no finding of the milestone review | watching | tg-31 and tg-34: 11 and 13 minutes of fixes after the PR review |
| PRO-2026-12-28-2 | After a subtask run only the PlayMode tests it added or changed | At most three PlayMode runs per subtask in the next L feature when nothing fails | watching | tg-34: 16 runs, 15 minutes, no failure |
| PRO-2026-12-28-3 | Repair three PlayMode tests that fail now and then without a defect | Five full PlayMode runs in a row pass on the same code | watching | tg-34: 2 of 4 full runs failed, one test each. Causes reproduced: long Editor frames in two animation tests, positions written between ticks in the dash tests (`EnemyAttackPlayModeTests` had the same) |
| tg-37 | Repeated mistakes are removed at their cause; new regression tests must fail once; member order checked by `MEMBER001` | No repeated finding of one kind across milestones; no review finding about a test that cannot fail | watching | |
| tg-36 | Shorter `AGENTS.md`, one response format, shorter output style | No loss of a rule that was followed before; no answer the developer has to ask about again | watching | |
| tg-35 | Playtest: covered cases closed by tests, setup helpers, Sonnet playtester | More scenarios pass on the first run than 0 of 9 in tg-34; fewer cases without a verdict than 8 of 11 | watching | |
| tg-33 | Shorter verification skill, the playtest driver names the next step | Fewer repeated playtest runs | no effect | tg-34: 9 of 16 calls were repeats, caused by scenario mistakes; tg-35 addresses those |
| tg-32 | One final question to the developer | One answer after the manual check | no effect | tg-31 and tg-34 needed two more answers each, the second about deferred `P3` |
| tg-32 | PlayMode test limit 480 s instead of 300 s | No false "Editor is hung" | helped | Three full runs in tg-34 took about 400 s |
| tg-32 | A failed role ends a network case at once | Failed network cases end early | helped | `CASE-007` in tg-31: 475-479 s; failed network cases in tg-34: 31-149 s |

## Practices

| Date | Practice | Source | Used |
| --- | --- | --- | --- |
| 2026-12-28 | Check a failing test on the base commit before blaming the change | [Tian Pan](https://tianpan.co/blog/2026-07-02-flaky-tests-poison-agent-loops), secondary | no |
| 2026-12-28 | One completion check instead of a reviewer per step | [Unhobbling agent harnesses](https://claude.dev/blog/unhobbling-agent-harnesses/) | tg-23 |
| 2026-12-28 | `/skill-doctor` shows context cost and use of each skill | [Claude Code, what's new](https://code.claude.com/docs/en/whats-new) | no |

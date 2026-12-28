#!/usr/bin/env node
// Regression checks for process-review.mjs on a temporary repository and transcripts.
// Run: node .claude/skills/process-review/scripts/test.mjs
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const script = path.join(path.dirname(fileURLToPath(import.meta.url)), 'process-review.mjs');
const runReport = path.join(path.dirname(script), '..', '..', '..', '..', 'Tools', 'AI', 'Run-Report.mjs');
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'trough-process-review-'));
const repo = path.join(root, 'repo'); const logs = path.join(root, 'logs');
let failed = 0; let count = 0;
function check(name, ok, detail = '') { count += 1; if (!ok) { failed += 1; console.error(`FAIL ${name} ${detail}`); } }
function git(...a) {
  const r = spawnSync('git', ['-C', repo, '-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'commit.gpgsign=false', ...a], { encoding: 'utf8' });
  if (r.status !== 0) throw new Error(r.stderr);
  return r.stdout.trim();
}
function commit(file, ...messages) { return write(file, "git:\n  branch: 'feature/tg-1-x'  # e.g. feature/other\n", ...messages); }
function write(file, text, ...messages) {
  fs.mkdirSync(path.dirname(path.join(repo, file)), { recursive: true });
  fs.appendFileSync(path.join(repo, file), text);
  git('add', '-A'); git('commit', '-q', ...messages.flatMap((m) => ['-m', m]));
  git('update-ref', 'refs/remotes/origin/main', 'HEAD');
  return git('rev-parse', 'HEAD');
}
function run(...a) {
  const r = spawnSync(process.execPath, [script, ...a, '--repo', repo, '--project', logs, '--json'], { encoding: 'utf8' });
  return { code: r.status, out: r.stdout.trim() ? JSON.parse(r.stdout) : null, err: r.stderr };
}

try {
  fs.mkdirSync(repo); git('init', '-q');
  const base = commit('README.md', 'base');
  check('no recorded review is an error', run('scope').code === 2);
  check('no work: exit 3', run('scope', '--since', base).code === 3);
  commit('.claude/a.md', 'own change', 'Process-Review: 2026-12-28');
  const own = run('scope', '--since', base);
  check('own commits alone are not work', own.code === 3 && own.out.own.length === 1, JSON.stringify(own.out));
  commit('.claude/a.md', 'own change', 'Process-Review: 2026-12-28', 'Co-Authored-By: x <x@y>');
  check('the trailer counts in any paragraph', run('scope', '--since', base).out.own.length === 2);
  commit('.claude/b.md', 'process change');
  commit('.ai/features/tg-1-x/state.yaml', 'feature work');
  write('.ai/features/tg-1-x/state.yaml', '  branch: feature/tg-1-second\n', 'second branch');
  write('.ai/bugs/tg-2-y/case.md', '- **Branch / base:** current branch `bugfix/tg-2-y`\n', 'bug');
  fs.rmSync(path.join(repo, '.ai', 'features'), { recursive: true }); // another branch may be checked out
  const s = run('scope', '--since', base);
  check('other commits are work', s.code === 0 && s.out.work.length === 4);
  check('process and project commits are told apart', s.out?.work.map((w) => w.process).join() === 'false,false,false,true');
  check('every branch of a feature is named', JSON.stringify(s.out?.features) === '[{"id":"tg-1-x","branches":["feature/tg-1-x","feature/tg-1-second"]}]', JSON.stringify(s.out?.features));
  check('the branch of a bug is named', JSON.stringify(s.out?.bugs) === '[{"id":"tg-2-y","branches":["bugfix/tg-2-y"]}]', JSON.stringify(s.out?.bugs));
  check('practices are due before the first search', s.out?.practicesDue === true);
  check('record needs the reviewed commit', run('record').code === 2);
  const head = s.out?.head || 'HEAD';
  commit('late.md', 'merged during the review');
  run('record', '--practices', '--head', head);
  const late = run('scope');
  check('work merged during the review is not lost', late.code === 0 && late.out.work.length === 1);
  const row = (id, status) => `| ${id} | change | effect | ${status} | |\n`;
  const journal = '.claude/skills/process-review/journal.md';
  write(journal, row('PRO-1', 'proposed') + row('PRO-2', 'declined') + row('PRO-3', 'watching') + row('PRO-5', 'proposed'), 'journal', 'Process-Review: d');
  run('record', '--head', 'origin/main');
  const evidenceDir = path.join(repo, '.ai', 'evidence', 'process-review');
  fs.writeFileSync(path.join(evidenceDir, 'pending-journal.md'), row('PRO-2', 'proposed') + row('PRO-4', 'proposed') + row('PRO-5', 'declined'));
  const after = run('scope');
  check('open proposals are named without new work, an answer in either file closes one', after.code === 3 && after.out.open.map((x) => x.id).join() === 'PRO-1,PRO-4', JSON.stringify(after.out?.open));
  check('a recorded review leaves nothing to do', after.code === 3 && after.out.practicesDue === false);
  const stateFile = path.join(repo, '.ai', 'evidence', 'process-review', 'state.json');
  const state = JSON.parse(fs.readFileSync(stateFile, 'utf8'));
  const searched = (days) => fs.writeFileSync(stateFile, JSON.stringify({ ...state, practicesAt: new Date(Date.now() - days * 86400000).toISOString() }));
  searched(5);
  check('practices are not due within the week', run('scope').out.practicesDue === false);
  searched(6.9); // the weekly run starts earlier in the day than the last search ended
  check('practices are due at the next weekly run', run('scope').out.practicesDue === true);
  run('record', '--head', 'origin/main');
  check('record without --practices keeps the search date', run('scope').out.practicesDue === true);

  const at = (minute) => new Date(Date.UTC(2026, 0, 1, 10, minute)).toISOString();
  const use = (id, minute, command, gitBranch = 'feature/x') => ({ type: 'assistant', gitBranch, timestamp: at(minute), message: { content: [{ type: 'tool_use', id, name: 'Bash', input: { command } }] } });
  const result = (id, minute, extra = {}) => ({ type: 'user', gitBranch: 'feature/x', timestamp: at(minute), message: { content: [{ type: 'tool_result', tool_use_id: id, content: 'boom', ...extra }] } });
  const writeLog = (file, rows) => { fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, rows.map((r) => JSON.stringify(r)).join('\n')); };
  writeLog(path.join(logs, 's1.jsonl'), [use('a', 0, 'test'), result('a', 5), use('b', 6, 'test'), result('b', 6, { is_error: true }),
    use('c', 7, 'test'), result('c', 7), use('d', 8, 'other', 'main'),
    use('g', 9, 'gh pr checks 1'), result('g', 9, { is_error: true, content: 'Exit code 8 pending' }),
    { type: 'user', gitBranch: 'feature/x', timestamp: at(10), origin: { kind: 'human' }, message: { content: '<system-reminder>service</system-reminder> Fix this' } },
    { type: 'user', gitBranch: 'feature/x', timestamp: at(11), origin: { kind: 'task-notification' }, message: { content: 'noise' } },
    { type: 'user', gitBranch: 'feature/x', timestamp: at(12), toolUseResult: { answers: { 'Which class?': 'M' } }, message: { content: [] } }]);
  // A resumed session repeats old lines: the same call must count once.
  writeLog(path.join(logs, 's2.jsonl'), [use('a', 0, 'test'), result('a', 5)]);
  const sub = path.join(logs, 's1', 'subagents');
  writeLog(path.join(sub, 'agent-1.jsonl'), [{ type: 'user', gitBranch: 'feature/x', timestamp: at(0), message: { content: 'task' } }, use('e', 40, 'read'), result('e', 41), use('f', 45, 'read more')]);
  fs.writeFileSync(path.join(sub, 'agent-1.meta.json'), '{"agentType":"unity-implementer"}');
  const f = run('friction', '--branch', 'feature/x').out;
  check('calls of the branch count once', f.calls === 6, String(f.calls));
  check('failed calls are listed, pending CI is not', f.errors.length === 1 && f.errors[0].error === 'boom');
  check('slow calls are listed', f.slow.length === 1 && f.slow[0].ms === 300000, JSON.stringify(f.slow));
  check('repeated calls are listed', f.repeated.length === 1 && f.repeated[0].count === 3);
  check('subagent time starts at its first answer', f.runs.length === 1 && f.runs[0].agent === 'unity-implementer' && f.runs[0].minutes === 5 && f.runs[0].wall === 5, JSON.stringify(f.runs));
  const t = run('turns', '--branch', 'feature/x').out.turns.map((x) => x.text);
  check('turns keep only the developer', t.join('|') === 'Fix this|Which class? -> M', t.join('|'));
  const local = (minute) => { const d = new Date(at(minute)); const two = (v) => String(v).padStart(2, '0'); return `${d.getFullYear()}${two(d.getMonth() + 1)}${two(d.getDate())}-${two(d.getHours())}${two(d.getMinutes())}00`; };
  const evidence = (rel, json) => { const dir = path.join(repo, '.ai', 'evidence', rel); fs.mkdirSync(dir, { recursive: true }); fs.writeFileSync(path.join(dir, 'result.json'), `\uFEFF${JSON.stringify(json)}`); };
  evidence(`validation/${local(20)}-PlayMode`, { requested_mode: 'PlayMode', status: 'failed', details: { summary: { total: 2 }, results: [{ fullName: 'A.B.Tests.One', status: 'Failed' }, { fullName: 'A.B.Tests.Two', status: 'Passed' }] } });
  evidence(`playtest/x/MS-01/${local(21)}-1`, { status: 'passed', mode: 'network', scenario_file: 'C.cs', scenario: { cases: [{ scenario: 'C', profile: 'poor', status: 'passed' }] } });
  evidence(`playtest/x/MS-01/${local(22)}-1`, { status: 'passed', mode: 'single', scenario_file: 'C.cs', scenario: { cases: [{ scenario: 'C' }] } });
  evidence(`validation/${local(300)}-EditMode`, { requested_mode: 'EditMode', status: 'passed' });
  const rr = run('runs', '--branch', 'feature/x').out.runs;
  check('runs of the branch period are listed with failed tests', rr.length === 3 && rr[2].what === 'C.cs single compile only' && !rr[2].failed.length && rr[0].failed.join() === 'Tests.One' && rr[1].kind === 'playtest', JSON.stringify(rr));
  const usage = (id, minute, gitBranch) => ({ type: 'assistant', gitBranch, timestamp: at(minute), message: { id, model: 'm', usage: { output_tokens: 10 } } });
  const logs2 = path.join(root, 'logs2');
  writeLog(path.join(logs2, 's3.jsonl'), [usage('m1', 0, 'feature/x'), usage('m2', 4, 'feature/x'), usage('m3', 6, 'main')]);
  writeLog(path.join(logs2, 's3', 'subagents', 'agent-1.jsonl'), [usage('m4', 2, 'feature/x'), usage('m5', 7, 'main')]);
  const report = JSON.parse(spawnSync(process.execPath, [runReport, '--branch', 'feature/x', '--project', logs2, '--json'], { encoding: 'utf8' }).stdout);
  check('Run-Report --branch counts only that branch', report.total.output === 30 && report.activeMinutes === 4 && report.sessions[0].branches.join() === 'feature/x', JSON.stringify(report.total));
  check('a branch without logs is an error', run('friction', '--branch', 'feature/none').code === 2);
} finally {
  if (path.basename(root).startsWith('trough-process-review-')) fs.rmSync(root, { recursive: true, force: true });
}
console.log(failed ? `${failed} of ${count} process review checks failed` : `All ${count} process review checks passed`);
process.exitCode = failed ? 1 : 0;

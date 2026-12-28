#!/usr/bin/env node
// Facts for the process review: is there work to review, and where did agents lose time.
//
//   node .claude/skills/process-review/scripts/process-review.mjs scope [--since <commit>] [--json]
//       Work merged into origin/main after the last review and proposals without an answer. Commits with a line
//       "Process-Review:" are the review's own changes and do not count. Exit 0: work, 3: no new work, 2: error.
//   ... friction --branch <name> [--json]
//       Session logs of one branch: failed, repeated and slow tool calls, subagent runs, compactions.
//   ... runs --branch <name> [--json]
//       Unity test runs and playtests made while the branch was worked on: seconds, status, failed tests.
//   ... turns --branch <name> [--json]
//       The developer's own messages and answers to questions, without service text.
//   ... record --head <commit printed by scope> [--practices]
//       Marks that commit as reviewed; --practices also marks the search for practices as done.
//
// Options: --repo <dir>, --project <transcripts dir>. State: .ai/evidence/process-review/state.json (local, ignored).
// Reads local files only. Fetch origin before "scope".
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const PRACTICES_DAYS = 6; // less than a week: the search is recorded at the end of a run, the next run may start earlier in the day
const ACTIVE_GAP_MS = 10 * 60 * 1000; // longer pauses are not work, as in Run-Report.mjs
const SLOW_MS = 3 * 60 * 1000;
const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(name); return i >= 0 ? args[i + 1] : undefined; };
const flag = (name) => args.includes(name);
const repo = path.resolve(opt('--repo') || path.join(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..', '..'));
const stateFile = path.join(repo, '.ai', 'evidence', 'process-review', 'state.json');

function git(...a) {
  const r = spawnSync('git', ['-c', `safe.directory=${repo.replace(/\\/g, '/')}`, '-c', 'core.quotepath=off', '-C', repo, ...a],
    { encoding: 'utf8', maxBuffer: 256 * 1024 * 1024 });
  if (r.status !== 0) throw new Error(`git ${a[0]}: ${(r.stderr || r.error?.message || '').trim()}`);
  return r.stdout;
}
function readState() {
  if (!fs.existsSync(stateFile)) return {};
  return JSON.parse(fs.readFileSync(stateFile, 'utf8'));
}
const isProcess = (f) => /^(\.claude\/|\.github\/|docs\/|Tools\/|AGENTS\.md$|CLAUDE\.md$)/.test(f);

function scope() {
  const state = readState();
  const since = opt('--since') || state.reviewed;
  if (!since) throw new Error('No previous review is recorded. Pass --since <commit>.');
  const head = git('rev-parse', 'origin/main').trim();
  const log = git('log', '--no-merges', '--name-only', '--format=%x1e%h%x1f%cs%x1f%s%x1f%B%x1f',
    `${since}..${head}`);
  const work = []; const own = []; const features = new Set(); const bugs = new Set();
  for (const entry of log.split('\x1e').slice(1)) {
    const [hash, date, subject, message, names] = entry.split('\x1f');
    if (/^Process-Review:[ \t]*\S/m.test(message)) { own.push({ hash, subject }); continue; }
    const files = names.split('\n').map((f) => f.trim()).filter(Boolean);
    for (const f of files) {
      const m = /^\.ai\/(features|bugs)\/([^/]+)\//.exec(f);
      if (m) (m[1] === 'features' ? features : bugs).add(m[2]);
    }
    work.push({ hash, date, subject, process: files.length > 0 && files.every(isProcess) });
  }
  const age = state.practicesAt ? (Date.now() - Date.parse(state.practicesAt)) / 86400000 : Infinity;
  return { since, head, lastReview: state.reviewedAt || null, practicesDue: !(age < PRACTICES_DAYS),
    features: [...features].map((id) => ({ id, branches: branches(head, `.ai/features/${id}/state.yaml`, /^\s*branch:\s*['"]?([^\s'"#]+)/gm) })),
    bugs: [...bugs].map((id) => ({ id, branches: branches(head, `.ai/bugs/${id}/case.md`, /`((?:feature|bugfix|tooling)\/[\w.-]+)`/g) })),
    open: openProposals(head), work, own };
}
// Records come from the reviewed commit: another branch may be checked out.
function show(head, file) { try { return git('show', `${head}:${file}`); } catch { return ''; } }
function branches(head, file, pattern) { return [...new Set([...show(head, file).matchAll(pattern)].map((m) => m[1]))]; }
// Journal rows: | ID | change | effect | status | evidence |. An answer in either file closes a
// proposal; between two answers the merged journal wins.
function openProposals(head) {
  const pending = path.join(path.dirname(stateFile), 'pending-journal.md');
  const rows = new Map();
  for (const text of [fs.existsSync(pending) ? fs.readFileSync(pending, 'utf8') : '', show(head, '.claude/skills/process-review/journal.md')]) {
    for (const line of text.split('\n')) {
      const cells = line.split('|').map((c) => c.trim());
      if (/^PRO-/.test(cells[1] || '') && (cells[4] !== 'proposed' || !rows.has(cells[1]))) rows.set(cells[1], { id: cells[1], change: cells[2], status: cells[4] });
    }
  }
  return [...rows.values()].filter((x) => x.status === 'proposed').sort((a, b) => a.id.localeCompare(b.id));
}

function readLines(file, needle) {
  const text = fs.readFileSync(file, 'utf8');
  if (!text.includes(needle)) return [];
  const out = [];
  for (const line of text.split('\n')) {
    if (!line.includes(needle)) continue;
    try { out.push(JSON.parse(line)); } catch { /* partial line */ }
  }
  return out;
}
function transcripts() {
  const root = path.join(process.env.CLAUDE_CONFIG_DIR || path.join(os.homedir(), '.claude'), 'projects');
  const dir = opt('--project') || path.join(root, repo.replace(/[^A-Za-z0-9]/g, '-'));
  if (!fs.existsSync(dir)) throw new Error(`No transcripts folder: ${dir}`);
  const out = [];
  for (const f of fs.readdirSync(dir).filter((x) => x.endsWith('.jsonl'))) {
    const id = path.basename(f, '.jsonl');
    out.push({ session: id, agent: 'main session', file: path.join(dir, f) });
    const sub = path.join(dir, id, 'subagents');
    if (!fs.existsSync(sub)) continue;
    for (const s of fs.readdirSync(sub).filter((x) => /^agent-.*\.jsonl$/.test(x))) {
      let agent = 'subagent';
      try { agent = JSON.parse(fs.readFileSync(path.join(sub, s.replace(/\.jsonl$/, '.meta.json')), 'utf8')).agentType || agent; } catch { /* no meta */ }
      out.push({ session: id, agent, file: path.join(sub, s) });
    }
  }
  return out;
}
const short = (s, n = 160) => { const t = String(s).replace(/\s+/g, ' ').trim(); return t.length > n ? `${t.slice(0, n)}...` : t; };
const fullLabel = (name, input = {}) => `${name}: ${input.command ?? input.file_path ?? input.pattern ?? input.description ?? input.url ?? JSON.stringify(input)}`.replace(/\s+/g, ' ').trim();
// Long commands usually differ at the end (a test filter, a case), so both ends stay.
const label = (t) => (t.length > 200 ? `${t.slice(0, 90)} ... ${t.slice(-100)}` : t);
const resultText = (c) => (typeof c === 'string' ? c : Array.isArray(c) ? c.map((x) => x.text || '').join(' ') : '');

function friction() {
  const branch = opt('--branch');
  if (!branch) throw new Error('Pass --branch <name>.');
  const calls = new Map(); const runs = []; const sessions = new Set(); let compactions = 0;
  for (const t of transcripts()) {
    const lines = readLines(t.file, JSON.stringify(branch)).filter((j) => j.gitBranch === branch && j.timestamp);
    if (!lines.length) continue;
    sessions.add(t.session);
    // The first lines of a subagent log can carry the parent's time, so only its own answers count.
    const stamps = lines.filter((j) => j.type === 'assistant').map((j) => Date.parse(j.timestamp)).sort((a, b) => a - b);
    if (t.agent !== 'main session' && stamps.length) {
      const active = stamps.slice(1).reduce((sum, v, i) => sum + (v - stamps[i] <= ACTIVE_GAP_MS ? v - stamps[i] : 0), 0);
      runs.push({ agent: t.agent, start: new Date(stamps[0]).toISOString(), minutes: Math.round(active / 60000), wall: Math.round((stamps.at(-1) - stamps[0]) / 60000) });
    }
    for (const j of lines) {
      if (j.isCompactSummary) compactions += 1;
      if (!Array.isArray(j.message?.content)) continue;
      for (const c of j.message.content) {
        if (c.type === 'tool_use' && !calls.has(c.id)) calls.set(c.id, { agent: t.agent, tool: c.name, label: fullLabel(c.name, c.input), at: j.timestamp });
        if (c.type === 'tool_result') {
          const call = calls.get(c.tool_use_id);
          if (!call || call.ms !== undefined) continue;
          call.ms = Date.parse(j.timestamp) - Date.parse(call.at);
          if (c.is_error) call.error = short(resultText(c.content), 200);
        }
      }
    }
  }
  const all = [...calls.values()].filter((c) => !c.tool.startsWith('mcp__ccd_')); // the app's own task list
  const repeated = new Map();
  // `gh pr checks` exits with 8 while CI is running.
  const failed = all.filter((c) => c.error !== undefined && !(/gh pr checks/.test(c.label) && /^Exit code 8\b/.test(c.error)));
  for (const c of all) { const k = `${c.agent} | ${label(c.label)}`; repeated.set(k, (repeated.get(k) || 0) + 1); }
  return { branch, sessions: [...sessions], calls: all.length, compactions,
    runs: runs.sort((a, b) => a.start.localeCompare(b.start)),
    errors: failed,
    slow: all.filter((c) => c.ms >= SLOW_MS && c.tool !== 'Agent').sort((a, b) => b.ms - a.ms).slice(0, 15),
    repeated: [...repeated].filter(([, n]) => n >= 3).sort((a, b) => b[1] - a[1]).slice(0, 15).map(([call, count]) => ({ call, count })) };
}

function branchLines(needMain = false) {
  const branch = opt('--branch');
  if (!branch) throw new Error('Pass --branch <name>.');
  const out = transcripts().filter((t) => !needMain || t.agent === 'main session')
    .flatMap((t) => readLines(t.file, JSON.stringify(branch)).filter((j) => j.gitBranch === branch && j.timestamp));
  if (!out.length) throw new Error(`No session logs of branch ${branch} on this computer.`);
  return out.sort((a, b) => a.timestamp.localeCompare(b.timestamp));
}

// Folder names start with the local start time: 20261225-120405-...
function startOf(name) {
  const m = /^(\d{4})(\d\d)(\d\d)-(\d\d)(\d\d)(\d\d)/.exec(name);
  return m ? new Date(+m[1], m[2] - 1, +m[3], +m[4], +m[5], +m[6]).getTime() : NaN;
}
function runs() {
  const lines = branchLines();
  const from = Date.parse(lines[0].timestamp); const to = Date.parse(lines.at(-1).timestamp);
  const out = [];
  const visit = (kind, dir, depth) => {
    if (!fs.existsSync(dir)) return;
    for (const e of fs.readdirSync(dir, { withFileTypes: true }).filter((x) => x.isDirectory())) {
      const full = path.join(dir, e.name); const start = startOf(e.name); const file = path.join(full, 'result.json');
      if (Number.isNaN(start)) { if (depth > 0) visit(kind, full, depth - 1); continue; }
      if (start < from || start > to || !fs.existsSync(file)) continue;
      let j; try { j = JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '')); } catch { continue; }
      const sum = j.details?.summary;
      const cases = j.scenario?.cases;
      out.push({ kind, start: new Date(start).toISOString(), what: kind === 'tests' ? j.requested_mode : `${path.basename(j.scenario_file || '')} ${j.mode || ''}${Array.isArray(cases) && cases.length && cases.every((c) => !c.status) ? ' compile only' : ''}`.trim(),
        seconds: Math.round((fs.statSync(file).mtimeMs - start) / 1000), status: j.status, total: sum?.total ?? null,
        failed: kind === 'tests' ? (j.details?.results || []).filter((x) => x.status === 'Failed').map((x) => x.fullName.split('.').slice(-2).join('.'))
          : (Array.isArray(cases) ? cases : []).filter((c) => c.status && c.status !== 'passed').map((c) => `${c.scenario}@${c.profile}=${c.status}`) });
    }
  };
  visit('tests', path.join(repo, '.ai', 'evidence', 'validation'), 0);
  visit('playtest', path.join(repo, '.ai', 'evidence', 'playtest'), 4);
  return { branch: opt('--branch'), runs: out.sort((a, b) => a.start.localeCompare(b.start)) };
}

function turns() {
  const out = []; const seen = new Set();
  const push = (at, kind, text) => { const k = at + text; if (text && !seen.has(k)) { seen.add(k); out.push({ at, kind, text }); } };
  for (const j of branchLines(true)) {
    if (j.type !== 'user') continue;
    const answers = j.toolUseResult?.answers;
    if (answers && typeof answers === 'object') { for (const [q, a] of Object.entries(answers)) push(j.timestamp, 'answer', `${short(q, 120)} -> ${short(a, 400)}`); continue; }
    if (j.toolUseResult || j.isMeta || j.isCompactSummary || (j.origin && j.origin.kind !== 'human')) continue;
    const c = j.message?.content;
    const raw = typeof c === 'string' ? c : (c || []).filter((x) => x.type === 'text').map((x) => x.text).join(' ');
    const text = raw.replace(/<system-reminder>[\s\S]*?<\/system-reminder>/g, '').trim();
    if (/^(<task-notification>|<side-sessions-event>|<local-command|Another Claude session sent|Tool loaded\.$)/.test(text)) continue;
    push(j.timestamp, 'message', short(text, 600));
  }
  return { branch: opt('--branch'), turns: out };
}

function record() {
  if (!opt('--head')) throw new Error('Pass --head <commit printed by scope>.');
  const reviewed = git('rev-parse', '--verify', `${opt('--head')}^{commit}`).trim();
  const state = readState();
  const now = new Date().toISOString();
  const next = { ...state, reviewed, reviewedAt: now, ...(flag('--practices') ? { practicesAt: now } : {}) };
  fs.mkdirSync(path.dirname(stateFile), { recursive: true });
  fs.writeFileSync(stateFile, `${JSON.stringify(next, null, 2)}\n`);
  return next;
}

const print = {
  scope: (s) => [
    `${s.work.length} commit(s) to review since ${s.since.slice(0, 8)} (last review: ${s.lastReview || 'none'}); ${s.own.length} own commit(s) skipped.`,
    `Reviewed commit for "record --head": ${s.head}`,
    `Search for practices: ${s.practicesDue ? 'due' : 'not due'}.`,
    ...s.open.map((o) => `Proposal without an answer: ${o.id} ${o.change}`),
    ...s.features.map((f) => `Feature ${f.id}, branches: ${f.branches.join(', ') || 'unknown'}`), ...s.bugs.map((b) => `Bug ${b.id}, branches: ${b.branches.join(', ') || 'unknown'}`),
    ...s.work.map((w) => `${w.date} ${w.hash} [${w.process ? 'process' : 'project'}] ${w.subject}`)],
  friction: (f) => [
    `${f.branch}: ${f.sessions.length} session(s), ${f.calls} tool calls, ${f.errors.length} failed, ${f.compactions} compaction(s).`,
    '', `Subagent runs, minutes: active (pauses over ${ACTIVE_GAP_MS / 60000} min left out, long test runs too) / from start to end:`, ...f.runs.map((r) => `  ${r.start.slice(0, 16)} ${r.agent} ${r.minutes} / ${r.wall}`),
    '', 'Failed calls:', ...f.errors.map((c) => `  ${c.at.slice(0, 16)} ${c.agent} | ${label(c.label)}\n      ${c.error}`),
    '', `Slow calls, ${SLOW_MS / 60000} min or more (may include waiting for the developer; background runs are missing, see "runs"):`, ...f.slow.map((c) => `  ${Math.round(c.ms / 60000)} min ${c.agent} | ${label(c.label)}`),
    '', 'Same call three times or more:', ...f.repeated.map((r) => `  ${r.count}x ${label(r.call)}`)],
  runs: (x) => [`${x.branch}: ${x.runs.length} runs. Other branches worked on at the same time are included; a batch and its scenarios are separate rows.`,
    ...x.runs.map((r) => `${r.start.slice(0, 16)} ${r.kind} ${r.what} ${r.seconds} s ${r.status}${r.total === null ? '' : ` ${r.total} tests`}${r.failed.length ? ` | ${r.failed.join(', ')}` : ''}`)],
  turns: (x) => x.turns.map((t) => `${t.at.slice(0, 16)} ${t.kind}: ${t.text}`),
  record: (s) => [`Reviewed up to ${s.reviewed.slice(0, 8)}; practices searched ${s.practicesAt || 'never'}.`],
};
try {
  const command = { scope, friction, runs, turns, record }[args[0]];
  if (!command) throw new Error('Use: scope | friction, runs or turns --branch <name> | record --head <commit>');
  const result = command();
  console.log(flag('--json') ? JSON.stringify(result, null, 2) : print[args[0]](result).join('\n'));
  if (args[0] === 'scope' && !result.work.length) process.exitCode = 3;
  if (args[0] === 'friction' && !result.calls) throw new Error(`No session logs of branch ${result.branch} on this computer.`);
} catch (e) {
  console.error(e.message);
  process.exitCode = 2;
}

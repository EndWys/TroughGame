#!/usr/bin/env node
// Token usage and time of Claude Code sessions for a TroughGame run card, by session, model and agent.
//
// Usage:
//   node ./Tools/AI/Run-Report.mjs --feature <name>        all sessions whose transcript mentions .ai/features/<name>/
//   node ./Tools/AI/Run-Report.mjs --bug <id>              all sessions that mention .ai/bugs/<id>/
//   node ./Tools/AI/Run-Report.mjs --branch <name>         only messages written while this Git branch was checked out
//   node ./Tools/AI/Run-Report.mjs --session <id> [--session <id> ...]
//   node ./Tools/AI/Run-Report.mjs --latest | --transcript <file.jsonl>
//   Options: --since <ISO> --until <ISO> (keep only messages in the window), --project <dir>, --json.
// --feature/--bug match any session that mentions the folder, including sessions that only discussed it:
// check the session list and narrow with --branch, --session or --since/--until when needed.
//
// Transcript layout (Claude Code, checked 2026-12-04):
//   ~/.claude/projects/<project-slug>/<sessionId>.jsonl                          main conversation
//   ~/.claude/projects/<project-slug>/<sessionId>/subagents/agent-<id>.jsonl      each subagent
//   ~/.claude/projects/<project-slug>/<sessionId>/subagents/agent-<id>.meta.json  {agentType, model, ...}
// One API message is written once per content block with the same usage: lines are de-duplicated by message.id.
// Reads local transcripts only; prints counts, never message content.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(name); return i >= 0 ? args[i + 1] : undefined; };
const opts = (name) => args.flatMap((a, i) => (a === name && args[i + 1] ? [args[i + 1]] : []));
const flag = (name) => args.includes(name);
const ACTIVE_GAP_MS = 10 * 60 * 1000; // pauses longer than this do not count as active time

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const projectsRoot = path.join(process.env.CLAUDE_CONFIG_DIR || path.join(os.homedir(), '.claude'), 'projects');
const projectDir = opt('--project') || path.join(projectsRoot, repo.replace(/[^A-Za-z0-9]/g, '-'));
const since = opt('--since') ? Date.parse(opt('--since')) : -Infinity;
const until = opt('--until') ? Date.parse(opt('--until')) : Infinity;
const branch = opt('--branch');
const onBranch = (j) => !branch || j.gitBranch === branch;
const inWindow = (ts) => { const t = Date.parse(ts); return Number.isNaN(t) || (t >= since && t <= until); };

function readLines(file) {
  const out = [];
  for (const line of fs.readFileSync(file, 'utf8').split('\n')) {
    if (!line.trim()) continue;
    try { out.push(JSON.parse(line)); } catch { /* partial line */ }
  }
  return out;
}

function mainTranscripts() {
  if (!fs.existsSync(projectDir)) throw new Error(`No transcripts folder: ${projectDir}`);
  return fs.readdirSync(projectDir).filter((f) => f.endsWith('.jsonl')).map((f) => path.join(projectDir, f));
}

function selectTranscripts() {
  if (opt('--transcript')) return [path.resolve(opt('--transcript'))];
  const sessions = opts('--session');
  if (sessions.length) {
    return sessions.map((id) => {
      const f = path.join(projectDir, `${id}.jsonl`);
      if (!fs.existsSync(f)) throw new Error(`Transcript for session ${id} not found in ${projectDir}`);
      return f;
    });
  }
  const all = mainTranscripts();
  if (flag('--latest')) return [all.sort((a, b) => fs.statSync(b).mtimeMs - fs.statSync(a).mtimeMs)[0]].filter(Boolean);
  const name = opt('--feature') || opt('--bug');
  if (!name && branch) return all.filter((f) => fs.readFileSync(f, 'utf8').includes(`"gitBranch":${JSON.stringify(branch)}`));
  if (!name) throw new Error('Pass --feature <name>, --bug <id>, --branch <name>, --session <id>, --transcript <file> or --latest');
  const needle = `${opt('--feature') ? '.ai/features/' : '.ai/bugs/'}${name}/`;
  const alt = needle.replace(/\//g, '\\\\');
  return all.filter((f) => { const t = fs.readFileSync(f, 'utf8'); return t.includes(needle) || t.includes(alt); });
}

const zero = () => ({ requests: 0, input: 0, cacheWrite: 0, cacheRead: 0, output: 0 });
function add(acc, u) {
  acc.requests += 1;
  acc.input += u.input_tokens || 0;
  acc.cacheWrite += u.cache_creation_input_tokens || 0;
  acc.cacheRead += u.cache_read_input_tokens || 0;
  acc.output += u.output_tokens || 0;
}
function usage(lines) {
  const byId = new Map();
  for (const j of lines) {
    if (j.type !== 'assistant' || !j.message?.usage || j.message.model === '<synthetic>' || !inWindow(j.timestamp) || !onBranch(j)) continue;
    byId.set(j.message.id || j.requestId || j.uuid, { model: j.message.model || 'unknown', u: j.message.usage, ts: j.timestamp });
  }
  return [...byId.values()];
}
// Turns typed by a person: not tool results, hook or system injections.
const isHumanTurn = (j) => j.type === 'user' && !j.isMeta && !j.toolUseResult && !j.isCompactSummary && inWindow(j.timestamp) && onBranch(j)
  && (typeof j.message?.content === 'string' || (Array.isArray(j.message?.content) && j.message.content.some((c) => c.type === 'text')));

function summarize(files) {
  const total = zero(); const byModel = new Map(); const byAgent = new Map(); const sessions = [];
  const stamps = [];
  for (const main of files) {
    const id = path.basename(main, '.jsonl');
    const lines = readLines(main);
    const sess = { id, ...zero(), turns: lines.filter(isHumanTurn).length, subagents: 0, first: null, last: null, branches: new Set() };
    const sources = [{ agent: 'main session', model: null, lines }];
    const subDir = path.join(path.dirname(main), id, 'subagents');
    if (fs.existsSync(subDir)) {
      for (const f of fs.readdirSync(subDir).filter((x) => /^agent-.*\.jsonl$/.test(x))) {
        let meta = {};
        try { meta = JSON.parse(fs.readFileSync(path.join(subDir, f.replace(/\.jsonl$/, '.meta.json')), 'utf8')); } catch { /* no meta */ }
        sources.push({ agent: meta.agentType || 'subagent', lines: readLines(path.join(subDir, f)) });
      }
    }
    for (const j of lines) {
      if (j.gitBranch && inWindow(j.timestamp) && onBranch(j)) sess.branches.add(j.gitBranch);
      if (j.timestamp && inWindow(j.timestamp) && onBranch(j) && (j.type === 'user' || j.type === 'assistant')) stamps.push(Date.parse(j.timestamp));
    }
    for (const s of sources) {
      const rows = usage(s.lines);
      if (!rows.length) continue;
      if (s.agent !== 'main session') sess.subagents += 1;
      const a = byAgent.get(s.agent) || { ...zero(), runs: 0, models: new Set() };
      a.runs += 1;
      for (const r of rows) {
        const m = byModel.get(r.model) || zero();
        add(m, r.u); byModel.set(r.model, m);
        add(a, r.u); a.models.add(r.model);
        add(sess, r.u); add(total, r.u);
        if (r.ts) { if (!sess.first || r.ts < sess.first) sess.first = r.ts; if (!sess.last || r.ts > sess.last) sess.last = r.ts; }
      }
      byAgent.set(s.agent, a);
    }
    if (sess.requests) sessions.push(sess);
  }
  stamps.sort((a, b) => a - b);
  let active = 0;
  for (let i = 1; i < stamps.length; i++) { const d = stamps[i] - stamps[i - 1]; if (d <= ACTIVE_GAP_MS) active += d; }
  const first = stamps[0]; const last = stamps[stamps.length - 1];
  return { total, byModel, byAgent, sessions: sessions.sort((a, b) => String(a.first).localeCompare(String(b.first))),
    first: first ? new Date(first).toISOString() : null, last: last ? new Date(last).toISOString() : null,
    wallMinutes: first ? Math.round((last - first) / 60000) : 0, activeMinutes: Math.round(active / 60000),
    humanTurns: sessions.reduce((n, s) => n + s.turns, 0) };
}

const n = (x) => x.toLocaleString('en-US');
const sum = (v) => v.input + v.cacheWrite + v.cacheRead + v.output;
const hm = (m) => `${Math.floor(m / 60)} h ${m % 60} min`;
function toMarkdown(s) {
  const head = (first) => [`| ${first} | Requests | Input | Cache write | Cache read | Output | Total |`, '|---|--:|--:|--:|--:|--:|--:|'];
  const row = (name, v) => `| ${name} | ${n(v.requests)} | ${n(v.input)} | ${n(v.cacheWrite)} | ${n(v.cacheRead)} | ${n(v.output)} | ${n(sum(v))} |`;
  const out = [
    `${s.first || '?'} → ${s.last || '?'} · wall ${hm(s.wallMinutes)} · active ${hm(s.activeMinutes)} (pauses over ${ACTIVE_GAP_MS / 60000} min excluded) · developer turns ${s.humanTurns}`, '',
    '**By session**', '', ...head('Session · branch · turns · subagents'),
    ...s.sessions.map((x) => row(`\`${x.id.slice(0, 8)}\` · ${[...x.branches].join(', ') || '?'} · ${x.turns} · ${x.subagents}`, x)),
    row('**Total**', s.total), '',
    '**By model**', '', ...head('Model'),
    ...[...s.byModel].sort((a, b) => b[1].output - a[1].output).map(([k, v]) => row(k, v)), '',
    '**By agent**', '', ...head('Agent (runs) · models'),
    ...[...s.byAgent].sort((a, b) => b[1].output - a[1].output).map(([k, v]) => row(`${k} (${v.runs}) · ${[...v.models].join(', ')}`, v)),
  ];
  return out.join('\n');
}
function toJson(s) {
  const obj = (m) => Object.fromEntries([...m].map(([k, v]) => [k, { ...v, models: v.models ? [...v.models] : undefined }]));
  return { ...s, sessions: s.sessions.map((x) => ({ ...x, branches: [...x.branches] })), byModel: obj(s.byModel), byAgent: obj(s.byAgent) };
}

try {
  const files = selectTranscripts();
  if (!files.length) { console.error('No matching session transcripts.'); process.exit(2); }
  const s = summarize(files);
  console.log(flag('--json') ? JSON.stringify(toJson(s), null, 2) : toMarkdown(s));
} catch (e) {
  console.error(e.message);
  process.exit(2);
}

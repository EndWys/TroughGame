#!/usr/bin/env node
// Moves the details of a finished milestone (checks, findings, case results, notes of it and its subtasks) from
// .ai/features/<feature>/state.yaml to state-closed.yaml. Statuses, commits, open findings and cases that still wait
// stay. Nothing is written unless both files together hold exactly the record that existed before.
// Usage: node ./Tools/AI/Close-Milestone.mjs <feature> <MS-ID>
// Exit codes: 0 moved or nothing to move, 1 refused (state unchanged), 2 bad usage.
import fs from 'node:fs';
import path from 'node:path';
import { isDeepStrictEqual } from 'node:util';
import { fileURLToPath } from 'node:url';
import { parseYaml, checkStateText, movable, mergeClosed } from '../../.claude/hooks/lib/state-validate.mjs';

const root = process.env.TROUGH_GUARD_ROOT || path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const [feature, ms] = process.argv.slice(2);
const stop = (code, message) => { console.error(message); process.exit(code); };
if (!/^[\w.-]+$/.test(feature ?? '') || !/^MS-\d{2,}$/.test(ms ?? '')) stop(2, 'Usage: node ./Tools/AI/Close-Milestone.mjs <feature> <MS-ID>');
const dir = path.join(root, '.ai', 'features', feature);
const stateFile = path.join(dir, 'state.yaml');
const closedFile = path.join(dir, 'state-closed.yaml');
if (!fs.existsSync(stateFile)) stop(2, `Not found: ${stateFile}`);

const text = fs.readFileSync(stateFile, 'utf8');
const closedText = fs.existsSync(closedFile) ? fs.readFileSync(closedFile, 'utf8') : undefined;
const check = (t, closed) => checkStateText(t, { folder: feature, closed }).errors;
const before = check(text, closedText);
if (before.length) stop(1, `state.yaml is invalid, fix it first:\n${before.join('\n')}`);
const state = parseYaml(text);
const milestone = state.milestones?.[ms];
if (!milestone) stop(1, `${ms} is not in state.yaml.`);
const DONE = ['accepted', 'agent_passed', 'complete', 'not_applicable'];
for (const gate of ['review', 'verification']) {
  if (!DONE.includes(milestone[gate]?.status)) stop(1, `${ms} is not finished: ${gate} is "${milestone[gate]?.status}".`);
}

// ---------- cut lines of state.yaml ----------
const eol = text.includes('\r\n') ? '\r\n' : '\n';
const lines = text.split(/\r?\n/);
const isBlank = (l) => /^\s*(#.*)?$/.test(l);
const indentOf = (l) => l.match(/^ */)[0].length;
// Child keys of the block that starts after `from` and is indented deeper than `parent`.
function children(from, to, parent) {
  const out = []; let indent = null;
  for (let i = from; i < to; i++) {
    if (isBlank(lines[i])) continue;
    const at = indentOf(lines[i]);
    if (at <= parent) break;
    indent ??= at;
    if (at !== indent || lines[i].trim().startsWith('-')) continue;
    const key = lines[i].trim().match(/^('[^']*'|"[^"]*"|[^:]+):(\s|$)/)?.[1].replace(/^(['"])(.*)\1$/, '$2');
    if (key !== undefined) out.push({ key, start: i, indent });
  }
  return out;
}
function find(keys) {
  let from = 0; let parent = -1; let hit = null;
  for (const key of keys) {
    hit = children(from, lines.length, parent).find((c) => c.key === key);
    if (!hit) return null;
    from = hit.start + 1; parent = hit.indent;
  }
  let end = hit.start + 1;
  let last = hit.start;
  for (; end < lines.length; end++) {
    if (isBlank(lines[end])) continue;
    const at = indentOf(lines[end]);
    if (at < hit.indent || (at === hit.indent && !lines[end].trim().startsWith('-'))) break;
    last = end;
  }
  return { start: hit.start, end: last + 1 };
}

const get = (o, keys) => keys.reduce((x, k) => x?.[k], o);
const moved = {}; const inline = [];
for (const keys of movable(state, ms)) {
  const range = find(keys);
  if (!range) { inline.push(keys.join('.')); continue; }
  lines.splice(range.start, range.end - range.start);
  let o = moved;
  for (const k of keys.slice(0, -1)) o = o[k] ??= {};
  o[keys.at(-1)] = get(state, keys);
  // `cases:` or `findings:` left without entries would read as null
  const list = keys.slice(0, -1);
  if (['cases', 'findings'].includes(list.at(-1))) {
    const r = find(list);
    if (r && r.end === r.start + 1 && /:\s*(#.*)?$/.test(lines[r.start])) lines.splice(r.start, 1);
  }
}
if (!Object.keys(moved).length) { console.log(`${ms}: nothing to move.${inline.length ? ` Written inline, not moved: ${inline.join(', ')}` : ''}`); process.exit(0); }

// ---------- write state-closed.yaml ----------
const isMap = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);
const scalar = (v) => {
  if (typeof v !== 'string') return String(v);
  return /[\r\n]/.test(v) ? JSON.stringify(v) : `'${v.replace(/'/g, "''")}'`;
};
function dump(v, pad) {
  if (isMap(v)) {
    return Object.entries(v).map(([k, x]) => {
      const key = /^[\w.-]+$/.test(k) ? k : `'${k.replace(/'/g, "''")}'`;
      const nested = (isMap(x) || Array.isArray(x)) && Object.keys(x).length;
      return nested ? `${pad}${key}:\n${dump(x, `${pad}  `)}` : `${pad}${key}: ${isMap(x) ? '{}' : Array.isArray(x) ? '[]' : scalar(x)}`;
    }).join('\n');
  }
  return v.map((x) => {
    if (!isMap(x) && !Array.isArray(x)) return `${pad}- ${scalar(x)}`;
    if (isMap(x) && Object.keys(x).length) return `${pad}- ${dump(x, `${pad}  `).trimStart()}`;
    throw new Error('nested or empty list items are not supported');
  }).join('\n');
}
const old = closedText === undefined ? { feature: state.feature } : parseYaml(closedText);
const newState = lines.join(eol);
let newClosed;
try {
  newClosed = `# Details of closed milestones, written by Tools/AI/Close-Milestone.mjs. The same ID in state.yaml is newer.\n${dump(mergeClosed(old, moved), '')}\n`.replace(/\n/g, eol);
  const errors = check(newState, newClosed);
  if (errors.length) throw new Error(errors.join('\n'));
  if (!isDeepStrictEqual(mergeClosed(parseYaml(newClosed), parseYaml(newState)), mergeClosed(old, state))) throw new Error('the two files would not hold the same record');
} catch (e) { stop(1, `Not moved, files unchanged: ${e.message}`); }
fs.writeFileSync(closedFile, newClosed);
fs.writeFileSync(stateFile, newState);
const kb = (t) => `${(Buffer.byteLength(t) / 1024).toFixed(1)} KB`;
console.log(`${ms}: details moved to state-closed.yaml. state.yaml ${kb(text)} -> ${kb(newState)}.${inline.length ? ` Written inline, not moved: ${inline.join(', ')}` : ''}`);

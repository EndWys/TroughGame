// Read-only access to workflow state: active features under .ai/features/*/state.yaml.
// Minimal line parser for the compact state format (top-level scalars and rework.round); no YAML dependency.
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { ROOT } from './shell.mjs';

const unquote = (v) => String(v ?? '').trim().replace(/\s+#.*$/, '').replace(/^(['"])(.*)\1$/, '$2');

export function parseState(text) {
  const s = {}; let block = null;
  for (const line of String(text).split(/\r?\n/)) {
    if (/^\s*(#|$)/.test(line)) continue;
    const top = line.match(/^([A-Za-z_]+):\s*(.*)$/);
    if (top) { block = top[1]; if (top[2] !== '') s[top[1]] = unquote(top[2]); continue; }
    const sub = line.match(/^ {2}([A-Za-z_]+):\s*(.*)$/);
    if (sub && block === 'next_action' && sub[1] === 'description') s.next_action = unquote(sub[2]);
    if (sub && block === 'next_action' && sub[1] === 'owner') s.next_owner = unquote(sub[2]);
    if (sub && block === 'rework' && sub[1] === 'round') s.rework_round = Number(unquote(sub[2])) || 0;
  }
  if (s.rework && /round:\s*(\d+)/.test(s.rework)) s.rework_round = Number(s.rework.match(/round:\s*(\d+)/)[1]);
  return s;
}

export function features(root = ROOT) {
  const dir = path.join(root, '.ai', 'features');
  let names = [];
  try { names = fs.readdirSync(dir, { withFileTypes: true }).filter((d) => d.isDirectory() && !d.name.startsWith('_')).map((d) => d.name); }
  catch { return []; }
  const out = [];
  for (const name of names) {
    try {
      const file = path.join(dir, name, 'state.yaml');
      const st = parseState(fs.readFileSync(file, 'utf8'));
      out.push({ name, ...st, mode: st.mode || null, mtime: fs.statSync(file).mtimeMs });
    } catch { /* no state.yaml */ }
  }
  return out;
}

export const active = (root = ROOT) => features(root).filter((f) => f.stage && f.stage !== 'complete' && f.status !== 'complete');

// The feature the current work belongs to: among active features with a recorded mode, the one whose folder is
// named by a segment of the current Git branch (feature/<feature>), otherwise the most recently updated state.
export function current(root = ROOT, list = active(root), branch = git(root, 'branch', '--show-current') || '') {
  const gated = list.filter((f) => f.mode);
  const segments = branch.toLowerCase().split('/');
  const byBranch = gated.filter((f) => segments.includes(f.name.toLowerCase()));
  if (byBranch.length === 1) return byBranch[0];
  return gated.sort((a, b) => (b.mtime || 0) - (a.mtime || 0))[0] || null;
}

// The bugfix of the current branch: .ai/bugs/<segment>/case.md for a segment of the branch name, or null.
export function currentBug(root = ROOT, branch = git(root, 'branch', '--show-current') || '') {
  for (const seg of branch.split('/').filter(Boolean)) {
    if (seg.startsWith('_')) continue;
    const file = path.join(root, '.ai', 'bugs', seg, 'case.md');
    if (fs.existsSync(file)) return { name: seg, file: `.ai/bugs/${seg}/case.md` };
  }
  return null;
}

export function git(dir, ...args) {
  try {
    return execFileSync('git', ['-c', `safe.directory=${String(dir).replace(/\\/g, '/')}`, '-C', dir, ...args],
      { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], timeout: 4000, windowsHide: true }).trim();
  } catch { return null; }
}

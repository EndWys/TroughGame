// Shared helpers for TroughGame hooks: project root, path normalisation, a small shell splitter
// and hook output helpers. Adapted from pnn-claude-workflow/plugins/pnn-wp/hooks/lib/shell.mjs.
import os from 'node:os';
import path from 'node:path';

// Lowercase forward-slash path; Git Bash /d/... becomes d:/...
export const norm = (p) => String(p || '').replace(/\\/g, '/').replace(/^\/([a-z])\//i, '$1:/').replace(/\/+$/, '').toLowerCase();
export const ROOT = norm(process.env.TROUGH_GUARD_ROOT || process.env.CLAUDE_PROJECT_DIR || 'D:/Repositories/TroughGame');
export const under = (p, root) => { const n = norm(p); const r = norm(root); return n === r || n.startsWith(r + '/'); };
export const inProject = (p) => under(p, ROOT);
// Path relative to the project root, forward slashes, original case lost; null outside the project.
export const rel = (abs) => (inProject(abs) ? norm(abs).slice(ROOT.length).replace(/^\//, '') : null);
export const resolveFrom = (dir, p) => path.resolve(String(dir || ROOT).replace(/^\/([a-z])\//i, '$1:/'), String(p).replace(/^\/([a-z])\//i, '$1:/'));
export const exe = (t) => path.basename(String(t || '')).toLowerCase().replace(/\.exe$/, '');
export const TEMP_DIRS = [os.tmpdir(), '/tmp'];

// Split a command line into simple segments on && || ; | & and newlines (quotes respected).
// `posix`: a backslash escapes the next character (Bash tool); PowerShell paths keep it literal.
export function segments(cmd, posix = false) {
  const out = []; let cur = ''; let q = null;
  for (let i = 0; i < cmd.length; i++) {
    const c = cmd[i];
    if (posix && c === '\\' && q !== "'") { cur += cmd[i + 1] === '\n' ? ' ' : c + (cmd[i + 1] ?? ''); i++; continue; }
    if (q) { cur += c; if (c === q) q = null; continue; }
    if (c === '"' || c === "'") { q = c; cur += c; continue; }
    if (c === '&' && (cmd[i - 1] === '>' || cmd[i + 1] === '>')) { cur += c; continue; }
    if (c === '\n' || c === ';' || c === '|' || c === '&') { out.push(cur); cur = ''; continue; }
    cur += c;
  }
  out.push(cur);
  return out.map((s) => s.trim()).filter(Boolean);
}

// Redirections (`2>&1`, `> file`, `>>log`, `< in`) are not arguments; redirectTargets() checks their files.
const REDIRECT_ALONE = /^(\d*|&)(>>?|<)$/;
const REDIRECT_JOINED = /^(\d*|&)(>>?|<).+$/;
export function tokens(seg) {
  const out = []; const re = /"([^"]*)"|'([^']*)'|(\S+)/g; let m; let skip = false;
  while ((m = re.exec(seg))) {
    const plain = m[3];
    if (skip) { skip = false; continue; }
    if (plain !== undefined && REDIRECT_ALONE.test(plain)) { skip = true; continue; }
    if (plain !== undefined && REDIRECT_JOINED.test(plain)) continue;
    out.push(m[1] ?? m[2] ?? plain);
  }
  while (out.length && /^[A-Za-z_][A-Za-z0-9_]*=/.test(out[0])) out.shift();
  while (out.length && ['sudo', 'command', 'exec', 'time', '&', '.'].includes(out[0])) out.shift();
  return out;
}

// File targets of output redirections outside quotes; 2>&1 and null devices are ignored.
export function redirectTargets(cmd, posix = false) {
  const out = []; let q = null;
  for (let i = 0; i < cmd.length; i++) {
    const c = cmd[i];
    if (posix && c === '\\' && q !== "'") { i++; continue; }
    if (q) { if (c === q) q = null; continue; }
    if (c === '"' || c === "'") { q = c; continue; }
    if (c !== '>') continue;
    const prev = cmd[i - 1];
    if (prev === '=' || prev === '-') continue;
    let j = i + 1;
    if (cmd[j] === '>') j++;
    if (cmd[j] === '&') { i = j; continue; }
    while (cmd[j] === ' ' || cmd[j] === '\t') j++;
    let t = '';
    if (cmd[j] === '"' || cmd[j] === "'") { const e = cmd.indexOf(cmd[j], j + 1); t = cmd.slice(j + 1, e < 0 ? undefined : e); j = e < 0 ? cmd.length : e + 1; }
    else { while (j < cmd.length && !/[\s;|&<>)]/.test(cmd[j])) t += cmd[j++]; }
    i = j - 1;
    if (t && !/^(\/dev\/null|\$null|nul)$/i.test(t)) out.push(t);
  }
  return out;
}

// Parse `git [-C dir] [-c k=v] <sub> args...`
export function parseGit(tok, dir) {
  let i = 1; let d = dir; const config = [];
  while (i < tok.length && tok[i].startsWith('-')) {
    if (tok[i] === '-C') { d = resolveFrom(d, tok[i + 1] || '.'); i += 2; continue; }
    if (tok[i] === '-c') { config.push(tok[i + 1] || ''); i += 2; continue; }
    if (tok[i] === '--git-dir' || tok[i] === '--work-tree') { i += 2; continue; }
    i++;
  }
  return { sub: tok[i], args: tok.slice(i + 1), dir: d, config };
}

// Iterate command segments, following cd/Set-Location; callback returns a reason string or null.
export function walkCommand(cmd, cwd, check) {
  let dir = cwd;
  for (const seg of segments(cmd)) {
    const tok = tokens(seg);
    if (!tok.length) continue;
    const n = exe(tok[0]);
    if (['cd', 'set-location', 'pushd', 'sl'].includes(n) && tok[1]) { dir = resolveFrom(dir, tok[1]); continue; }
    const r = check(tok, dir);
    if (r) return r;
  }
  return null;
}

// Remove here-document bodies: they are data, not commands. A body fed to a shell stays, and so does a `<<` without
// a closing line.
export function stripHeredocs(cmd) {
  const lines = cmd.split('\n'); const out = []; let q = null;
  for (let n = 0; n < lines.length; n++) {
    const line = lines[n]; const ends = [];
    out.push(line);
    for (let i = 0; i < line.length; i++) {
      const c = line[i];
      if (c === '\\' && q !== "'") { i++; continue; }
      if (q) { if (c === q) q = null; continue; }
      if (c === '"' || c === "'") { q = c; continue; }
      if (!line.startsWith('<<', i)) continue;
      if (line[i + 2] === '<') { i += 2; continue; }
      const m = /^<<(-?)[ \t]*(["']?)([A-Za-z_]\w*)\2/.exec(line.slice(i));
      if (m) { ends.push({ word: m[3], tabs: m[1] === '-' }); i += m[0].length - 1; }
    }
    if (!ends.length || /(^|[\s|;&(\/])(ba|z|da)?sh(\.exe)?(\s|$)|(powershell|pwsh)/i.test(line)) continue;
    for (const { word, tabs } of ends) {
      const close = lines.findIndex((l, k) => k > n && (tabs ? l.replace(/^\t+/, '') : l).replace(/\r$/, '') === word);
      if (close < 0) break;
      n = close;
    }
  }
  return out.join('\n');
}

// Walk a command like the shell does: follow `cd`, expand variables assigned earlier in the same command and the
// temp variables, skip here-document bodies. check({ tok, redirects, at }) gets one simple command; at(path) is the
// absolute path. A path that starts with an unknown variable or substitution resolves inside the project, so the
// callers' "temp only" rules refuse it.
export function walkShell(cmd, cwd, posix, check) {
  const tmp = os.tmpdir().replace(/\\/g, '/');
  const env = posix ? { TEMP: tmp, TMP: tmp, TMPDIR: tmp } : {};
  const expand = (s) => (posix
    ? s.replace(/\$\{(\w+)\}|\$(\w+)/g, (all, a, b) => (Object.hasOwn(env, a ?? b) ? env[a ?? b] : all))
    : s.replace(/\$env:te?mp\b|\$\{env:te?mp\}/gi, () => tmp));
  let dir = cwd;
  const at = (p) => {
    let s = expand(String(p));
    if (posix && /^\/tmp(\/|$)/.test(s)) s = tmp + s.slice(4); // Git Bash mounts the Windows temp folder there
    return /^[$`~%]/.test(s) ? `${ROOT}/${s}` : resolveFrom(dir, s);
  };
  for (const seg of segments(posix ? stripHeredocs(cmd) : cmd, posix)) {
    const r = check({ tok: tokens(seg), redirects: redirectTargets(seg, posix), at, dir });
    if (r) return r;
    let rest = seg.replace(/^(?:(?:do|then|else|!)\s+|[({]\s*)+/, '');
    const loop = posix && /^(?:for|read)\s+(?:-\w+\s+)*(\w+)/.exec(rest);
    if (loop) delete env[loop[1]];
    const assigned = {}; let m;
    while (posix && (m = /^(?:export\s+)?([A-Za-z_]\w*)=("[^"]*"|'[^']*'|\S*)\s*/.exec(rest))) {
      assigned[m[1]] = expand(m[2].replace(/^(["'])(.*)\1$/s, '$2'));
      rest = rest.slice(m[0].length);
    }
    if (!rest || rest.startsWith('$(')) Object.assign(env, assigned); // `A=x command` does not change A for later commands
    const tok = tokens(rest);
    if (tok[1] && ['cd', 'set-location', 'pushd', 'sl'].includes(exe(tok[0]))) dir = at(tok[1]);
  }
  return null;
}

export const agentName = (input) => String(input?.agent_type || '').replace(/^.*:/, '');

export function readStdin(handler) {
  let buf = '';
  process.stdin.setEncoding('utf8');
  process.stdin.on('data', (d) => { buf += d; });
  process.stdin.on('end', () => {
    let input;
    try { input = JSON.parse(buf); } catch { return; }
    try { handler(input); } catch (e) { process.stderr.write(`TroughGame hook error (allowed): ${e.message}\n`); }
  });
}

const decide = (decision, reason) => process.stdout.write(JSON.stringify({
  hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: decision, permissionDecisionReason: reason },
}));
export const deny = (reason) => decide('deny', reason);
export const ask = (reason) => decide('ask', reason);
export const context = (event, text) => process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: event, additionalContext: text } }));

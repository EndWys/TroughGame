// Shared helpers for TroughGame hooks: project root, path normalisation, a small shell splitter
// and hook output helpers. Adapted from pnn-claude-workflow/plugins/pnn-wp/hooks/lib/shell.mjs.
import fs from 'node:fs';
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
export function segments(cmd) {
  const out = []; let cur = ''; let q = null;
  for (let i = 0; i < cmd.length; i++) {
    const c = cmd[i];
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
// `posix`: a backslash escapes the next character (Bash tool); PowerShell paths keep it literal.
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
    if (!ends.length || /(^|[\s|;&(\/])(ba|z|da)?sh(\.exe)?(\s|$)|(powershell|pwsh)|(^\s*|[|;&({]\s*|\b(then|do|else)\s+)(\.|source|eval)\s/i.test(line)) continue;
    for (const { word, tabs } of ends) {
      const close = lines.findIndex((l, k) => k > n && (tabs ? l.replace(/^\t+/, '') : l).replace(/\r$/, '') === word);
      if (close < 0) break;
      n = close;
    }
  }
  return out.join('\n');
}

// Simple commands with the operators around them (`&&`, `||`, `;`, `|`, `&`, newline), quotes respected.
function parts(cmd, posix) {
  const out = []; let text = ''; let q = null; let before = null;
  const push = (op) => {
    if (text.trim()) { out.push({ text: text.trim(), before, after: op }); before = op; } else if (op && op !== '\n') before ??= op;
    text = '';
  };
  for (let i = 0; i < cmd.length; i++) {
    const c = cmd[i];
    if (posix && c === '\\' && q !== "'") { text += cmd[i + 1] === '\n' ? ' ' : c + (cmd[i + 1] ?? ''); i++; continue; }
    if (q) { text += c; if (c === q) q = null; continue; }
    if (c === '"' || c === "'") { q = c; text += c; continue; }
    if (c === '&' && (cmd[i - 1] === '>' || cmd[i + 1] === '>')) { text += c; continue; }
    if (c === '&' || c === '|') {
      if (cmd[i + 1] === c) { push(c + c); i++; } else { push(c); if (c === '|' && cmd[i + 1] === '&') i++; }
      continue;
    }
    if (c === ';' || c === '\n') { push(c); continue; }
    text += c;
  }
  push(null);
  return out;
}

// The text split at unquoted parentheses: [{ text, paren }], `paren` is the one that follows the text.
function pieces(s) {
  const out = []; let text = ''; let q = null;
  for (let i = 0; i < s.length; i++) {
    const c = s[i];
    if (c === '\\' && q !== "'") { text += c + (s[i + 1] ?? ''); i++; continue; }
    if (q) { if (c === q) q = null; } else if (c === '"' || c === "'") q = c;
    else if (c === '(' || c === ')') { out.push({ text, paren: c }); text = ''; continue; }
    text += c;
  }
  out.push({ text, paren: null });
  return out;
}

// Walk a command like the shell does: follow `cd`, expand variables assigned earlier in the same command and the
// temp variables, skip here-document bodies. check({ tok, redirects, at, dir }) gets one simple command; at(path) is
// the absolute path. Whatever may not have happened does not count: a `cd` or assignment ends with its subshell,
// pipeline, background job or if/loop, and after a condition that may have failed. An unknown folder is the project
// root and an unknown variable stays unresolved inside the project, so the callers' "temp only" rules refuse both.
export function walkShell(cmd, cwd, posix, check) {
  const tmp = os.tmpdir().replace(/\\/g, '/');
  let st = { dir: cwd, env: posix ? { TEMP: tmp, TMP: tmp, TMPDIR: tmp } : {} };
  const clone = (s) => ({ dir: s.dir, env: { ...s.env } });
  const expand = (s) => (posix
    ? s.replace(/\$\{(\w+)\}|\$(\w+)/g, (all, a, b) => (Object.hasOwn(st.env, a ?? b) ? st.env[a ?? b] : all))
    : s.replace(/\$env:te?mp\b|\$\{env:te?mp\}/gi, () => tmp));
  const at = (p) => {
    let s = expand(String(p));
    if (posix && /^\/tmp(\/|$)/.test(s)) s = tmp + s.slice(4); // Git Bash mounts the Windows temp folder there
    return /^[$`~%]/.test(s) ? `${ROOT}/${s}` : resolveFrom(st.dir, s);
  };
  // Forget what differs from `from`: it may or may not have happened.
  const settle = (from) => {
    if (st.dir !== from.dir) st.dir = ROOT;
    for (const k of Object.keys(st.env)) if (st.env[k] !== from.env[k]) delete st.env[k];
  };
  const stack = []; const made = new Set();
  let list = { start: clone(st), certain: true, taint: false }; // the current `a && b || c` list
  let frozen = false; // after a function definition: its body runs at an unknown time
  const newList = () => { list = { start: clone(st), certain: true, taint: false }; };
  const open = () => stack.push({ paren: true, st: clone(st), list: { ...list } });
  const close = () => { if (stack.at(-1)?.paren) { const f = stack.pop(); st = f.st; list = { ...f.list, certain: false }; } };

  // Effect of assignments, `read`, `for` and `cd`; returns true when the command cannot fail in practice.
  const apply = (rest, inPipe) => {
    const assigned = {}; let m; let s = rest;
    while (posix && (m = /^(?:(?:export|local|declare|readonly|typeset)\s+(?:-\w+\s+)*)?([A-Za-z_]\w*)=("[^"]*"|'[^']*'|\S*)\s*/.exec(s))) {
      assigned[m[1]] = /\$\(|`/.test(m[2]) ? null : expand(m[2].replace(/^(["'])(.*)\1$/s, '$2'));
      s = s.slice(m[0].length);
    }
    const computed = Object.values(assigned).includes(null);
    if (!inPipe) for (const [k, v] of Object.entries(assigned)) {
      if (v === null) delete st.env[k];
      else if (!s) { st.env[k] = v; if (!list.certain) list.taint = true; } // `A=x command` leaves A unchanged
    }
    if (posix && (m = /^(?:for|select|unset|read)\s+(.*)/s.exec(s))) for (const w of m[1].split(/\s+/)) delete st.env[w];
    if (!s) return !computed;
    const tok = tokens(s); const name = exe(tok[0]); const args = tok.slice(1);
    if (name === 'mkdir') args.filter((a) => !a.startsWith('-')).forEach((a) => made.add(norm(at(a))));
    if (inPipe || frozen) return false;
    if (['popd', 'pop-location'].includes(name)) { st.dir = ROOT; return true; }
    if (['cd', 'pushd', 'set-location', 'push-location', 'sl'].includes(name)) {
      const target = args.find((a) => a === '-' || !a.startsWith('-'));
      if (!target || target === '-') { st.dir = ROOT; return true; }
      st.dir = at(target);
      if (!list.certain || !(made.has(norm(st.dir)) || fs.existsSync(st.dir))) list.taint = true;
      return true;
    }
    return ['mkdir', 'echo', 'set', 'true', ':'].includes(name);
  };

  const all = parts(posix ? stripHeredocs(cmd) : cmd, posix);
  for (let n = 0; n < all.length; n++) {
    const { text, before, after } = all[n];
    const lead = posix ? /^[({!\s]*/.exec(text)[0] : '';
    for (const c of lead) if (c === '(') open();
    const body = text.slice(lead.length);
    const word = posix ? /^\w+/.exec(body)?.[0] : null;
    const top = stack.at(-1);
    if (['fi', 'done', 'esac'].includes(word) && top && !top.paren) { stack.pop(); settle(top.st); newList(); }
    if (['else', 'elif'].includes(word) && top && !top.paren) { st = clone(top.st); newList(); }
    if (['if', 'for', 'while', 'until', 'case', 'select'].includes(word)) stack.push({ paren: false, st: clone(st) });
    if (posix && /^(?:function\s+[\w-]+|[\w-]+\s*\(\s*\))/.test(body)) { frozen = true; st = { dir: ROOT, env: {} }; }

    const split = posix ? pieces(body) : [{ text: body, paren: null }];
    const redirects = (p) => [...redirectTargets(p.text, posix), ...(p.paren === '(' && /[^=-]>\s*$|^>\s*$/.test(p.text) ? ['>('] : [])];
    let r = check({ tok: tokens(body), redirects: redirects(split[0]), at, dir: st.dir });
    if (r) return r;
    const inPipe = before === '|' || after === '|';
    const sure = apply(body.replace(/^(?:(?:if|elif|while|until|do|then|else|time|!)\s+|[({]\s*)+/, ''), inPipe);
    for (let i = 0; i < split.length; i++) {
      if (i) { r = check({ tok: [], redirects: redirects(split[i]), at, dir: st.dir }); if (r) return r; }
      if (split[i].paren === '(') open();
      if (split[i].paren === ')') close();
    }
    if (frozen) { st = { dir: ROOT, env: {} }; continue; }
    if (after === '&&') { if (!sure) list.certain = false; } else if (after === '||') {
      // `list || exit`: past it everything before succeeded; otherwise the `cd` may be what failed
      if (/^[({\s]*(exit|return)\b/.test(all[n + 1]?.text ?? '')) list.taint = false;
      else { list.certain = false; if (st.dir !== list.start.dir) st.dir = ROOT; }
    } else if (after === '&') { st = clone(list.start); newList(); } else if (after !== '|') { if (list.taint) settle(list.start); newList(); }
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

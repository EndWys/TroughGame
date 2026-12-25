#!/usr/bin/env node
// PreToolUse (Bash|PowerShell|Write|Edit|MultiEdit|NotebookEdit), by agent_type:
// - unity-code-reviewer, unity-pr-reviewer, unity-acceptance: read-only; no file writes (temp dir only),
//   no Git or asset changes, `gh` only for read-only queries, `unity` only for read-only queries (UNITY_READ).
// - notion-finalizer, notion-gd: may write only a recovery receipt under .ai/notion/operations/; no shell.
// - unity-implementer: no commits/branch changes and no writes to workflow state (.ai/features, .ai/bugs).
// - unity-planner: writes only feature-plan.md or subtasks/<FEAT>/architecture.md; shell is read-only (as above).
// - unity-playtester: writes only playtest scenarios/evidence; Play Mode only via Invoke-Playtest.ps1 and
//   PlayMode tests only via validate-unity.ps1 -Mode PlayMode [-Filter <name>];
//   other `unity command` calls must be read-only queries.
// The main session and other agents are not affected. A safety net, not a sandbox.
import { readStdin, deny, exe, resolveFrom, under, rel, TEMP_DIRS, ROOT, walkShell, parseGit, agentName } from './lib/shell.mjs';

const READ_ONLY = new Set(['unity-code-reviewer', 'unity-pr-reviewer', 'unity-acceptance']);
const RECEIPTS = `${ROOT}/.ai/notion/operations`;
const NOTION_WRITERS = new Set(['notion-finalizer', 'notion-gd']);
const inTemp = (p) => TEMP_DIRS.some((t) => under(p, t)) && !under(p, ROOT);

const GIT_WRITE = new Set(['add', 'commit', 'checkout', 'switch', 'reset', 'merge', 'rebase', 'push', 'pull', 'cherry-pick', 'revert',
  'clean', 'rm', 'mv', 'restore', 'apply', 'am', 'gc', 'prune', 'update-ref', 'update-index', 'filter-branch', 'notes', 'submodule', 'tag', 'worktree']);
const IMPLEMENTER_GIT = new Set(['commit', 'checkout', 'switch', 'reset', 'merge', 'rebase', 'push', 'pull', 'cherry-pick', 'revert', 'tag', 'worktree', 'stash']);
const SH_WRITE = new Set(['rm', 'rmdir', 'mv', 'cp', 'touch', 'mkdir', 'tee', 'truncate', 'chmod', 'ln', 'rsync', 'install', 'dd']);
const PS_WRITE = new Set(['remove-item', 'ri', 'del', 'erase', 'rd', 'move-item', 'mi', 'move', 'rename-item', 'ren', 'rni',
  'set-content', 'sc', 'add-content', 'ac', 'out-file', 'new-item', 'ni', 'md', 'copy-item', 'cpi', 'copy', 'clear-content', 'clc']);

function gitWrite(tok, dir, set) {
  if (exe(tok[0]) !== 'git') return null;
  const { sub, args } = parseGit(tok, dir);
  if (set.has(sub)) return `git ${sub}`;
  if (sub === 'stash' && !['list', 'show'].includes(args[0])) return 'git stash';
  if (sub === 'branch' && args.some((a) => /^-(d|D|m|M|c|C|f)$|^--(delete|move|copy|force|set-upstream-to)/.test(a))) return 'git branch change';
  if (sub === 'config' && !args.some((a) => /^(--get|--get-all|--get-regexp|--list|-l)$/.test(a))) return 'git config';
  return null;
}

// gh queries a read-only agent may run: `gh pr view|diff|checks|list|status`, `gh run view|list`,
// `gh repo view`, `gh auth status`.
const GH_READ = { pr: new Set(['view', 'diff', 'checks', 'list', 'status']), run: new Set(['view', 'list']), repo: new Set(['view']), auth: new Set(['status']) };
function ghWrite(name, args) {
  if (name !== 'gh') return null;
  const words = args.filter((a) => !a.startsWith('-'));
  if (args.includes('--version') || args.includes('--help')) return null;
  const [group, sub] = words;
  return GH_READ[group]?.has(sub) ? null : `gh ${[group, sub].filter(Boolean).join(' ')} may write to GitHub`;
}

function readOnlyShell(cmd, cwd, posix) {
  return walkShell(cmd, cwd, posix, ({ tok, redirects, at, dir }) => {
    for (const t of redirects) if (!inTemp(at(t))) return `redirect to ${t}`;
    if (!tok.length) return null;
    const name = exe(tok[0]); const args = tok.slice(1);
    const g = gitWrite(tok, dir, GIT_WRITE); if (g) return `${g} changes Git state`;
    const gh = ghWrite(name, args); if (gh) return gh;
    if ((name === 'sed' || name === 'perl') && args.some((a) => /^-[a-z]*i/.test(a) || a.startsWith('--in-place'))) return `${name} -i edits files`;
    if (SH_WRITE.has(name) || PS_WRITE.has(name)) {
      const bad = args.filter((a) => !a.startsWith('-')).find((p) => !inTemp(at(p)));
      if (bad) return `${tok[0]} ${bad} changes files`;
    }
    if (name === 'unity') return unityReadReason(args);
    return null;
  });
}

const isState = (abs) => { const r = rel(abs); return r !== null && /^\.ai\/(features|bugs)\//.test(r); };
const isPlaytestPath = (abs) => { const r = rel(abs); return r !== null && (/^\.ai\/evidence\/playtest(\/|$)/.test(r) || /^\.ai\/(features|bugs)\/[^/]+\/playtest(\/|$)/.test(r)); };
const PLAYTEST_SCRIPT = /(^|[\/])tools[\/]ai[\/]playtest[\/]invoke-playtest\.ps1$/i;
const VALIDATE_SCRIPT = /(^|[\/])tools[\/]ai[\/]validate-unity\.ps1$/i;
// The playtester runs PlayMode regression tests only as `validate-unity.ps1 -Mode PlayMode [-Filter <name>]`.
function playModeTests(scriptArgs) {
  const a = scriptArgs.map((x) => x.toLowerCase());
  const mode = a.indexOf('-mode');
  if (mode < 0 || a[mode + 1] !== 'playmode') return false;
  for (let i = 0; i < a.length; i++) {
    if (i === mode) { i++; continue; }
    if (a[i] === '-filter' && scriptArgs[i + 1]) { i++; continue; }
    return false;
  }
  return true;
}
// Pipeline 1.0 command names are "<group> <name>" (two tokens after `unity command`).
const UNITY_READ = new Set(['editor status', 'console get', 'console status', 'scene list_open', 'scene get_hierarchy', 'gameobject find',
  'component get_properties', 'component get_fields', 'asset find', 'test list', 'test status', 'diagnostics get_performance']);
const UNITY_FLAGS = new Set(['--no-banner', '--no-pager', '--detach', '--result-only']);

function unityCommandName(args) {
  const words = [];
  for (let i = 1; i < args.length && words.length < 2; i++) {
    const a = args[i];
    if (a.startsWith('--')) { if (words.length) break; if (!UNITY_FLAGS.has(a) && !a.includes('=')) i++; continue; }
    words.push(...a.toLowerCase().split(/\s+/).filter(Boolean));
  }
  return words.length ? words.slice(0, 2).join(' ') : null;
}

// null for `unity status`, `--help`, `--version` and read-only `unity command <group> <name>` queries; otherwise the reason.
function unityReadReason(args) {
  if (args[0] === 'status' || args.includes('--help') || args.includes('--version')) return null;
  if (args[0] !== 'command') return `unity ${args[0] || ''} is not a read-only query`;
  const sub = unityCommandName(args);
  return sub && UNITY_READ.has(sub) ? null : `unity command ${sub || ''} is not a read-only query`;
}

function playtesterShell(cmd, cwd, posix) {
  const ok = (p) => isPlaytestPath(p) || inTemp(p);
  return walkShell(cmd, cwd, posix, ({ tok, redirects, at, dir }) => {
    for (const t of redirects) if (!ok(at(t))) return `redirect to ${t}`;
    if (!tok.length) return null;
    const name = exe(tok[0]); const args = tok.slice(1);
    if (name === 'powershell' || name === 'pwsh') {
      const i = args.findIndex((a) => /^-file$/i.test(a));
      if (i >= 0 && PLAYTEST_SCRIPT.test(args[i + 1] || '')) return null;
      if (i >= 0 && VALIDATE_SCRIPT.test(args[i + 1] || '') && playModeTests(args.slice(i + 2))) return null;
      return 'PowerShell may run only Tools/AI/Playtest/Invoke-Playtest.ps1 or validate-unity.ps1 -Mode PlayMode [-Filter <name>]';
    }
    if (PLAYTEST_SCRIPT.test(tok[0])) return null;
    if (name === 'unity') {
      const r = unityReadReason(args);
      return r ? `${r}; run Play Mode through Invoke-Playtest.ps1` : null;
    }
    const g = gitWrite(tok, dir, GIT_WRITE); if (g) return `${g} changes Git state`;
    if ((name === 'sed' || name === 'perl') && args.some((a) => /^-[a-z]*i/.test(a) || a.startsWith('--in-place'))) return `${name} -i edits files`;
    if (SH_WRITE.has(name) || PS_WRITE.has(name)) {
      const bad = args.filter((a) => !a.startsWith('-')).find((p) => !ok(at(p)));
      if (bad) return `${tok[0]} ${bad} changes files`;
    }
    return null;
  });
}

const isPlanDoc = (abs) => { const r = rel(abs); return r !== null && /^\.ai\/features\/[^/]+\/(feature-plan\.md|subtasks\/[^/]+\/architecture\.md)$/.test(r); };

export function decide(input) {
  const agent = agentName(input);
  const tool = input.tool_name; const ti = input.tool_input || {}; const cwd = input.cwd || process.cwd();
  const file = ti.file_path || ti.notebook_path;
  const isWrite = ['Write', 'Edit', 'MultiEdit', 'NotebookEdit'].includes(tool);
  const posix = tool === 'Bash';
  const isShell = (tool === 'Bash' || tool === 'PowerShell') && typeof ti.command === 'string';

  if (READ_ONLY.has(agent)) {
    if (isWrite && file && !inTemp(resolveFrom(cwd, file))) return `${tool} ${file}: this agent is read-only; return findings to the coordinator`;
    if (isShell) { const r = readOnlyShell(ti.command, cwd, posix); if (r) return `${r}: this agent is read-only; return findings to the coordinator`; }
    return null;
  }
  if (agent === 'unity-playtester') {
    if (isWrite && file && !isPlaytestPath(resolveFrom(cwd, file)) && !inTemp(resolveFrom(cwd, file))) return `${tool} ${file}: unity-playtester writes only .ai/features/<f>/playtest/, .ai/bugs/<id>/playtest/ and .ai/evidence/playtest/`;
    if (isShell) { const r = playtesterShell(ti.command, cwd, posix); if (r) return `${r}: unity-playtester only runs Invoke-Playtest.ps1, PlayMode tests through validate-unity.ps1 and read-only queries; change scenario files with the Edit or Write tool`; }
    return null;
  }
  if (agent === 'unity-planner') {
    if (isWrite && file && !isPlanDoc(resolveFrom(cwd, file)) && !inTemp(resolveFrom(cwd, file))) return `${tool} ${file}: unity-planner writes only feature-plan.md or subtasks/<FEAT>/architecture.md`;
    if (isShell) { const r = readOnlyShell(ti.command, cwd, posix); if (r) return `${r}: unity-planner's shell is read-only; write feature-plan.md or architecture.md with the Write or Edit tool`; }
    return null;
  }
  if (NOTION_WRITERS.has(agent)) {
    if (isWrite && file && !under(resolveFrom(cwd, file), RECEIPTS)) return `${tool} ${file}: ${agent} may write only recovery receipts under .ai/notion/operations/`;
    if (isShell) return `${agent} does not run shell commands`;
    return null;
  }
  if (agent === 'unity-implementer') {
    if (isWrite && file && isState(resolveFrom(cwd, file))) return `${tool} ${file}: workflow state belongs to the coordinator`;
    if (isShell) {
      return walkShell(ti.command, cwd, posix, ({ tok, redirects, at, dir }) => {
        const state = redirects.find((t) => isState(at(t)));
        if (state) return `redirect to ${state}: workflow state belongs to the coordinator`;
        const g = tok.length ? gitWrite(tok, dir, IMPLEMENTER_GIT) : null;
        return g ? `${g}: commits and branch changes belong to the coordinator` : null;
      });
    }
  }
  return null;
}

readStdin((input) => {
  const r = decide(input);
  if (r) deny(`TroughGame agent guard (${agentName(input)}): ${r}.`);
});

#!/usr/bin/env node
// PreToolUse (Bash|PowerShell|Write|Edit|MultiEdit|NotebookEdit), by agent_type:
// - unity-code-reviewer, unity-acceptance: read-only; no file writes (temp dir only), no Git or asset changes.
// - notion-finalizer: may write only a recovery receipt under .ai/notion/operations/.
// - unity-implementer: no commits/branch changes and no writes to workflow state (.ai/features, .ai/bugs).
// - unity-planner: writes only feature-plan.md or subtasks/<FEAT>/architecture.md; shell is read-only.
// The main session and other agents are not affected. A safety net, not a sandbox.
import { readStdin, deny, exe, resolveFrom, redirectTargets, under, rel, TEMP_DIRS, ROOT, walkCommand, parseGit, agentName } from './lib/shell.mjs';

const READ_ONLY = new Set(['unity-code-reviewer', 'unity-acceptance']);
const RECEIPTS = `${ROOT}/.ai/notion/operations`;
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

function readOnlyShell(cmd, cwd) {
  for (const t of redirectTargets(cmd)) if (!inTemp(resolveFrom(cwd, t))) return `redirect to ${t}`;
  return walkCommand(cmd, cwd, (tok, dir) => {
    const name = exe(tok[0]); const args = tok.slice(1);
    const g = gitWrite(tok, dir, GIT_WRITE); if (g) return `${g} changes Git state`;
    if ((name === 'sed' || name === 'perl') && args.some((a) => /^-[a-z]*i/.test(a) || a.startsWith('--in-place'))) return `${name} -i edits files`;
    if (SH_WRITE.has(name) || PS_WRITE.has(name)) {
      const bad = args.filter((a) => !a.startsWith('-')).find((p) => !inTemp(resolveFrom(dir, p)));
      if (bad) return `${tok[0]} ${bad} changes files`;
    }
    if (name === 'unity' && args.some((a) => /^(command|exec|eval|run|execute|import|refresh|build|test)$/i.test(a))) return 'Unity CLI command may change the project';
    return null;
  });
}

const isState = (abs) => { const r = rel(abs); return r !== null && /^\.ai\/(features|bugs)\//.test(r); };
const isPlanDoc = (abs) => { const r = rel(abs); return r !== null && /^\.ai\/features\/[^/]+\/(feature-plan\.md|subtasks\/[^/]+\/architecture\.md)$/.test(r); };

export function decide(input) {
  const agent = agentName(input);
  const tool = input.tool_name; const ti = input.tool_input || {}; const cwd = input.cwd || process.cwd();
  const file = ti.file_path || ti.notebook_path;
  const isWrite = ['Write', 'Edit', 'MultiEdit', 'NotebookEdit'].includes(tool);
  const isShell = (tool === 'Bash' || tool === 'PowerShell') && typeof ti.command === 'string';

  if (READ_ONLY.has(agent)) {
    if (isWrite && file && !inTemp(resolveFrom(cwd, file))) return `${tool} ${file}: this agent is read-only; return findings to the coordinator`;
    if (isShell) { const r = readOnlyShell(ti.command, cwd); if (r) return `${r}: this agent is read-only; return findings to the coordinator`; }
    return null;
  }
  if (agent === 'unity-planner') {
    if (isWrite && file && !isPlanDoc(resolveFrom(cwd, file)) && !inTemp(resolveFrom(cwd, file))) return `${tool} ${file}: unity-planner writes only feature-plan.md or subtasks/<FEAT>/architecture.md`;
    if (isShell) { const r = readOnlyShell(ti.command, cwd); if (r) return `${r}: unity-planner inspects only; return the document to the coordinator`; }
    return null;
  }
  if (agent === 'notion-finalizer') {
    if (isWrite && file && !under(resolveFrom(cwd, file), RECEIPTS)) return `${tool} ${file}: notion-finalizer may write only recovery receipts under .ai/notion/operations/`;
    if (isShell) return 'notion-finalizer does not run shell commands';
    return null;
  }
  if (agent === 'unity-implementer') {
    if (isWrite && file && isState(resolveFrom(cwd, file))) return `${tool} ${file}: workflow state belongs to the coordinator`;
    if (isShell) {
      for (const t of redirectTargets(ti.command)) if (isState(resolveFrom(cwd, t))) return `redirect to ${t}: workflow state belongs to the coordinator`;
      const r = walkCommand(ti.command, cwd, (tok, dir) => gitWrite(tok, dir, IMPLEMENTER_GIT));
      if (r) return `${r}: commits and branch changes belong to the coordinator`;
    }
  }
  return null;
}

readStdin((input) => {
  const r = decide(input);
  if (r) deny(`TroughGame agent guard (${agentName(input)}): ${r}.`);
});

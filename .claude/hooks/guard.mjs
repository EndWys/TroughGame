#!/usr/bin/env node
// PreToolUse (Bash|PowerShell): blocks force operations, reset --hard, merge, rebase and pull.
// git push is allowed only as `git push [-u] origin <branch>` to a branch other than main/master, without
// force, delete, --all, --mirror or --tags (git-flow publish, after the developer's explicit "yes").
// Merge and release are the developer's: they run the command themselves.
// Also blocks `gh pr merge` and PR approval or change requests: merge stays with the developer.
// A safety net, not a sandbox: code run through node -e, python -c or the Unity CLI is not inspected.
import { readStdin, deny, walkCommand, parseGit, exe } from './lib/shell.mjs';

const HINT = 'Ask the developer; they run it themselves after a separate explicit "yes" (allowed push: `git push -u origin <feature branch>`).';
const isForce = (a) => a === '--force' || a.startsWith('--force-with-lease') || a === '--force-if-includes'
  || (/^-[a-zA-Z]*f[a-zA-Z]*$/.test(a) && !a.startsWith('--'));

function ghReason(tok) {
  const args = tok.slice(1); const words = args.filter((a) => !a.startsWith('-'));
  if (words[0] !== 'pr') return null;
  if (words[1] === 'merge') return 'gh pr merge';
  if (words[1] === 'review' && args.some((a) => /^(--approve|-a|--request-changes|-r)$/.test(a))) return 'gh pr review approval or change request';
  return null;
}

const PROTECTED = new Set(['main', 'master', 'head']);
function pushReason(args) {
  const opts = args.filter((a) => a.startsWith('-'));
  const words = args.filter((a) => !a.startsWith('-'));
  const allowedOpts = new Set(['-u', '--set-upstream']);
  const bad = opts.find((o) => !allowedOpts.has(o));
  if (bad) return `git push ${bad}`;
  const [remote, ...refs] = words;
  if (remote !== 'origin' || refs.length !== 1) return 'git push without exactly `origin <branch>`';
  const [src, dst = src] = refs[0].split(':');
  const target = dst.replace(/^refs\/heads\//, '').toLowerCase();
  if (!src) return 'git push deleting a remote branch';
  if (src.startsWith('+')) return 'git push +refspec forces the update';
  if (PROTECTED.has(target) || PROTECTED.has(src.toLowerCase())) return `git push to ${dst || src}`;
  return null;
}

export function gitReason(tok, dir) {
  if (exe(tok[0]) === 'gh') return ghReason(tok);
  if (exe(tok[0]) !== 'git') return null;
  const { sub, args, config } = parseGit(tok, dir);
  if (config.some((c) => /^core\.hookspath=/i.test(c))) return 'git -c core.hooksPath=... bypasses repository hooks';
  switch (sub) {
    case 'push': return pushReason(args);
    case 'reset': return args.includes('--hard') ? 'git reset --hard discards work' : null;
    case 'merge':
    case 'rebase':
      return args.some((a) => a === '--abort' || a === '--quit') ? null : `git ${sub}`;
    case 'pull': return 'git pull (fetch + merge/rebase)';
    case 'clean': return args.some(isForce) ? 'git clean -f deletes untracked files' : null;
    case 'checkout':
    case 'switch':
    case 'branch':
      return args.some(isForce) ? `git ${sub} with force discards work or moves a branch` : null;
    case 'commit':
      return args.includes('--no-verify') || args.includes('-n') ? 'git commit --no-verify bypasses hooks' : null;
    default: return null;
  }
}

readStdin((input) => {
  const cmd = input?.tool_input?.command;
  if (typeof cmd !== 'string' || !cmd.trim()) return;
  const reason = walkCommand(cmd, input.cwd || process.cwd(), gitReason);
  if (reason) deny(`TroughGame guard: ${reason} is blocked for the agent. ${HINT}`);
});

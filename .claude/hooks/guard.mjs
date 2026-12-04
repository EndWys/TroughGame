#!/usr/bin/env node
// PreToolUse (Bash|PowerShell): blocks git push, force operations, reset --hard, merge and rebase.
// Push, merge and release are the developer's: they run the command themselves (for example with `!` in the prompt).
// A safety net, not a sandbox: code run through node -e, python -c or the Unity CLI is not inspected.
import { readStdin, deny, walkCommand, parseGit, exe } from './lib/shell.mjs';

const HINT = 'Ask the developer; they run it themselves after a separate explicit "yes".';
const isForce = (a) => a === '--force' || a.startsWith('--force-with-lease') || a === '--force-if-includes'
  || (/^-[a-zA-Z]*f[a-zA-Z]*$/.test(a) && !a.startsWith('--'));

export function gitReason(tok, dir) {
  if (exe(tok[0]) !== 'git') return null;
  const { sub, args, config } = parseGit(tok, dir);
  if (config.some((c) => /^core\.hookspath=/i.test(c))) return 'git -c core.hooksPath=... bypasses repository hooks';
  switch (sub) {
    case 'push': return 'git push';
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

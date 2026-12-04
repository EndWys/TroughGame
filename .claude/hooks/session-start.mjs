#!/usr/bin/env node
// SessionStart: short read-only summary - branch, uncommitted paths, active features with mode, stage and next step.
import { readStdin, context, ROOT } from './lib/shell.mjs';
import { active, git } from './lib/state.mjs';

export function summary(root = ROOT, features = active(root)) {
  const lines = ['TroughGame state at session start (read-only):'];
  const branch = git(root, 'branch', '--show-current');
  if (branch === null) lines.push('- Git: unavailable.');
  else {
    const dirty = (git(root, 'status', '--porcelain') || '').split('\n').filter(Boolean).length;
    lines.push(`- Branch ${branch || 'detached'}; ${dirty ? `${dirty} uncommitted path(s)` : 'clean'}.`);
  }
  if (!features.length) lines.push('- No active feature workflow.');
  for (const f of features) {
    const mode = f.mode ? `${f.mode}${f.task_class ? `, class ${f.task_class}` : ''}` : 'mode not set (schema 1: ask mode and class on resume, migrate nothing silently)';
    lines.push(`- Feature ${f.name}: ${mode}; stage ${f.stage}${f.current_subtask && f.current_subtask !== 'null' ? ` (${f.current_subtask})` : ''}, status ${f.status || '?'}.`);
    if (f.next_action) lines.push(`  Next (${f.next_owner || '?'}): ${f.next_action}`);
  }
  if (features.length) lines.push('Resume a feature only on a developer request; re-read its state.yaml and the current stage SKILL.md first.');
  return lines.join('\n');
}

readStdin(() => context('SessionStart', summary()));

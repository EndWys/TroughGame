#!/usr/bin/env node
// SessionStart: short read-only summary - branch, uncommitted paths, active features with mode, stage and next step.
import { readStdin, context, ROOT } from './lib/shell.mjs';
import fs from 'node:fs';
import path from 'node:path';
import { active, git } from './lib/state.mjs';
import { checkStateText } from './lib/state-validate.mjs';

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
    try {
      const { errors } = checkStateText(fs.readFileSync(path.join(root, '.ai', 'features', f.name, 'state.yaml'), 'utf8'), { folder: f.name });
      if (errors.length) lines.push(`  State invalid (${errors.length} error(s)), first: ${errors[0]}. Run node ./Tools/AI/Validate-WorkflowState.mjs ${f.name}.`);
    } catch { /* unreadable state is reported by the validator */ }
  }
  if (features.length) lines.push('Resume a feature only on a developer request; re-read its state.yaml and the current stage SKILL.md first.');
  return lines.join('\n');
}

readStdin(() => context('SessionStart', summary()));

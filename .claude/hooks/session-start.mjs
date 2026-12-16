#!/usr/bin/env node
// SessionStart: short read-only summary - branch, uncommitted paths, active features with mode, stage and next step,
// and the bugfix case of the current branch.
import { readStdin, context, ROOT } from './lib/shell.mjs';
import fs from 'node:fs';
import path from 'node:path';
import { active, git, currentBug } from './lib/state.mjs';
import { checkStateText } from './lib/state-validate.mjs';

export function summary(root = ROOT, features = active(root), bug = currentBug(root)) {
  const lines = ['TroughGame state at session start (read-only):'];
  const branch = git(root, 'branch', '--show-current');
  if (branch === null) lines.push('- Git: unavailable.');
  else {
    const dirty = (git(root, 'status', '--porcelain') || '').split('\n').filter(Boolean).length;
    lines.push(`- Branch ${branch || 'detached'}; ${dirty ? `${dirty} uncommitted path(s)` : 'clean'}.`);
  }
  if (!features.length) lines.push('- No active feature workflow.');
  for (const f of features) {
    const mode = f.mode ? `${f.mode}${f.task_class ? `, class ${f.task_class}` : ''}` : 'mode not set';
    lines.push(`- Feature ${f.name}: ${mode}; stage ${f.stage}${[f.current_milestone, f.current_subtask].filter((v) => v && v !== 'null').map((v) => ` (${v})`).join('')}, status ${f.status || '?'}.`);
    if (f.next_action) lines.push(`  Next (${f.next_owner || '?'}): ${f.next_action}`);
    try {
      const { errors } = checkStateText(fs.readFileSync(path.join(root, '.ai', 'features', f.name, 'state.yaml'), 'utf8'), { folder: f.name });
      if (errors.length) lines.push(`  State invalid (${errors.length} error(s)), first: ${errors[0]}. Run node ./Tools/AI/Validate-WorkflowState.mjs ${f.name}.`);
    } catch { /* unreadable state is reported by the validator */ }
  }
  if (bug) lines.push(`- Bugfix ${bug.name}: ${bug.file}.`);
  if (features.length || bug) lines.push('Resume a feature or bugfix only on a developer request; re-read its state.yaml or case.md and the current SKILL.md first.');
  return lines.join('\n');
}

readStdin(() => context('SessionStart', summary()));

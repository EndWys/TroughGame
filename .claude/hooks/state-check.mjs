#!/usr/bin/env node
// PostToolUse (Write|Edit|MultiEdit): after a change to .ai/features/<feature>/state.yaml or state-closed.yaml, validate both and
// feed any errors back to the agent so the record is corrected right away. Read-only; never edits.
import fs from 'node:fs';
import path from 'node:path';
import { readStdin, resolveFrom, rel } from './lib/shell.mjs';
import { checkStateFile } from './lib/state-validate.mjs';

readStdin((input) => {
  const p = input?.tool_input?.file_path;
  if (!p) return;
  const abs = resolveFrom(input.cwd, p);
  const r = rel(abs);
  const m = r && r.match(/^\.ai\/features\/([^/]+)\/state(?:-closed)?\.yaml$/);
  if (!m || m[1].startsWith('_')) return;
  const file = path.join(path.dirname(abs), 'state.yaml');
  if (!fs.existsSync(file)) return;
  const { errors, warnings } = checkStateFile(file);
  if (!errors.length && !warnings.length) return;
  const lines = [...errors.map((e) => `error: ${e}`), ...warnings.map((w) => `warning: ${w}`)];
  const head = `state.yaml of ${m[1]} ${errors.length ? 'is invalid' : 'has warnings'} (node ./Tools/AI/Validate-WorkflowState.mjs ${m[1]}):`;
  const body = `${head}\n${lines.join('\n')}`;
  if (errors.length) process.stdout.write(JSON.stringify({ decision: 'block', reason: `${body}\nFix the state record; do not change accepted results to make it pass.` }));
  else process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PostToolUse', additionalContext: body } }));
});

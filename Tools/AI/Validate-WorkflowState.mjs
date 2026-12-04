#!/usr/bin/env node
// Validates feature workflow state files (.ai/features/<feature>/state.yaml).
// Usage: node ./Tools/AI/Validate-WorkflowState.mjs [feature-name | path/to/state.yaml ...] [--json]
// No arguments: every feature folder (folders starting with "_" are skipped).
// Exit codes: 0 valid (warnings allowed), 1 errors found, 2 nothing to check or bad usage.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { checkStateText } from '../../.claude/hooks/lib/state-validate.mjs';

const root = process.env.TROUGH_GUARD_ROOT || path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const args = process.argv.slice(2);
const json = args.includes('--json');
const targets = args.filter((a) => a !== '--json');
const featuresDir = path.join(root, '.ai', 'features');

let files = [];
if (targets.length === 0) {
  try {
    files = fs.readdirSync(featuresDir, { withFileTypes: true })
      .filter((d) => d.isDirectory() && !d.name.startsWith('_'))
      .map((d) => path.join(featuresDir, d.name, 'state.yaml'))
      .filter((f) => fs.existsSync(f));
  } catch { files = []; }
} else {
  files = targets.map((t) => (/\.ya?ml$/i.test(t) ? path.resolve(t) : path.join(featuresDir, t, 'state.yaml')));
}
if (files.length === 0) { console.error('No state.yaml to check.'); process.exit(2); }

const report = [];
for (const file of files) {
  const folder = path.basename(path.dirname(file));
  if (!fs.existsSync(file)) { report.push({ file, errors: ['file not found'], warnings: [] }); continue; }
  const r = checkStateText(fs.readFileSync(file, 'utf8'), { folder });
  report.push({ file: path.relative(root, file).replace(/\\/g, '/'), ...r });
}
const failed = report.filter((r) => r.errors.length).length;
if (json) console.log(JSON.stringify({ ok: failed === 0, files: report }, null, 2));
else {
  for (const r of report) {
    console.log(`${r.errors.length ? 'INVALID' : 'valid'}  ${r.file}${r.schema ? ` (schema ${r.schema})` : ''}`);
    for (const e of r.errors) console.log(`  error: ${e}`);
    for (const w of r.warnings) console.log(`  warning: ${w}`);
  }
  console.log(failed ? `Workflow state: ${failed} of ${report.length} file(s) invalid.` : `Workflow state: ${report.length} file(s) valid.`);
}
process.exit(failed ? 1 : 0);

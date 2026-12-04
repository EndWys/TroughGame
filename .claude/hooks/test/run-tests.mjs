#!/usr/bin/env node
// Feeds sample hook JSON to each TroughGame hook and checks the decision. Uses a temporary fixture root
// (TROUGH_GUARD_ROOT) so feature state and existing files are controlled. Run: node .claude/hooks/test/run-tests.mjs
import { spawnSync } from 'node:child_process';
import path from 'node:path';
import os from 'node:os';
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const hook = (n) => path.join(here, '..', `${n}.mjs`);
const ROOT = fs.mkdtempSync(path.join(os.tmpdir(), 'trough-hooks-'));
const R = ROOT.replace(/\\/g, '/');
const TMP = os.tmpdir().replace(/\\/g, '/');

function feature(name, body) {
  fs.mkdirSync(path.join(ROOT, '.ai', 'features', name), { recursive: true });
  fs.writeFileSync(path.join(ROOT, '.ai', 'features', name, 'state.yaml'), body);
}
function resetFeatures() { fs.rmSync(path.join(ROOT, '.ai', 'features'), { recursive: true, force: true }); }
fs.mkdirSync(path.join(ROOT, 'Assets', 'Code'), { recursive: true });
fs.writeFileSync(path.join(ROOT, 'Assets', 'Code', 'Existing.asmdef'), '{}');

function run(name, input) {
  const r = spawnSync(process.execPath, [hook(name)], {
    input: JSON.stringify(input), encoding: 'utf8', env: { ...process.env, TROUGH_GUARD_ROOT: ROOT, CLAUDE_PROJECT_DIR: ROOT },
  });
  let decision = 'allow'; let ctx = '';
  if (r.stdout.trim()) {
    const o = JSON.parse(r.stdout).hookSpecificOutput || {};
    decision = o.permissionDecision || 'allow'; ctx = o.additionalContext || '';
  }
  return { decision, ctx, err: r.stderr.trim(), out: r.stdout.trim() };
}
const sh = (command, extra = {}, tool = 'Bash') => ({ hook_event_name: 'PreToolUse', tool_name: tool, cwd: ROOT, tool_input: { command }, ...extra });
const file = (tool, p, extra = {}) => ({ hook_event_name: 'PreToolUse', tool_name: tool, cwd: ROOT, tool_input: { file_path: p }, ...extra });
const mcp = (tool, agent) => ({ hook_event_name: 'PreToolUse', tool_name: tool, cwd: ROOT, tool_input: {}, ...(agent ? { agent_type: agent } : {}) });
const as = (agent) => ({ agent_type: agent });

const cases = [
  // guard
  ['guard', 'deny', sh('git push')],
  ['guard', 'deny', sh('git push -u origin HEAD')],
  ['guard', 'deny', sh('git -c safe.directory=D:/Repositories/TroughGame push origin feature/x')],
  ['guard', 'deny', sh('git status && git push --force origin x')],
  ['guard', 'deny', sh('git push origin x', {}, 'PowerShell')],
  ['guard', 'deny', sh('git reset --hard HEAD~1')],
  ['guard', 'deny', sh('git merge main')],
  ['guard', 'deny', sh('git rebase -i main')],
  ['guard', 'deny', sh('git pull')],
  ['guard', 'deny', sh('git clean -fd')],
  ['guard', 'deny', sh('git checkout -f main')],
  ['guard', 'deny', sh('git branch -f main HEAD~1')],
  ['guard', 'deny', sh('git commit --no-verify -m x')],
  ['guard', 'deny', sh('git -c core.hooksPath=/dev/null commit -m x')],
  ['guard', 'deny', sh('cd /d/x && git push')],
  ['guard', 'allow', sh('git status')],
  ['guard', 'allow', sh('git diff --check')],
  ['guard', 'allow', sh('git log --oneline -5')],
  ['guard', 'allow', sh('git commit -m "feat: x"')],
  ['guard', 'allow', sh('git merge --abort')],
  ['guard', 'allow', sh('git reset --soft HEAD~1')],
  ['guard', 'allow', sh('git mv Assets/A.cs Assets/B.cs')],
  ['guard', 'allow', sh('echo "git push is blocked"')],
  // asset-guard
  ['asset-guard', 'deny', file('Edit', `${R}/Assets/Scenes/Main.unity`)],
  ['asset-guard', 'deny', file('Write', `${R}/Assets/Prefabs/Player.prefab`)],
  ['asset-guard', 'deny', file('Edit', `${R}/Assets/Code/Player.cs.meta`)],
  ['asset-guard', 'deny', file('Write', `${R}/Assets/Code/New.asmdef`)],
  ['asset-guard', 'deny', file('Write', 'Assets/Code/New.asmref')],
  ['asset-guard', 'deny', sh("sed -i 's/a/b/' Assets/Prefabs/Player.prefab")],
  ['asset-guard', 'deny', sh('echo x > Assets/Scenes/Main.unity')],
  ['asset-guard', 'deny', sh('Set-Content Assets/Prefabs/P.prefab x', {}, 'PowerShell')],
  ['asset-guard', 'ask', file('Edit', `${R}/Assets/Code/Existing.asmdef`)],
  ['asset-guard', 'ask', file('Edit', `${R}/ProjectSettings/ProjectSettings.asset`)],
  ['asset-guard', 'ask', file('Edit', `${R}/Packages/manifest.json`)],
  ['asset-guard', 'ask', file('Edit', `${R}/Assets/UI/PanelSettings.asset`)],
  ['asset-guard', 'ask', sh("sed -i 's/a/b/' Packages/manifest.json")],
  ['asset-guard', 'ask', sh('echo x >> ProjectSettings/ProjectSettings.asset')],
  ['asset-guard', 'ask', sh('Set-Content Packages/manifest.json x', {}, 'PowerShell')],
  ['asset-guard', 'ask', sh('tee Assets/UI/PanelSettings.asset < x')],
  ['asset-guard', 'deny', sh("sed -i 's/a/b/' Packages/manifest.json Assets/P.prefab")],
  ['asset-guard', 'allow', sh('cat Packages/manifest.json')],
  ['asset-guard', 'allow', file('Edit', `${R}/Assets/Code/Player.cs`)],
  ['asset-guard', 'allow', file('Write', `${R}/Assets/UI/Hud.uxml`)],
  ['asset-guard', 'allow', file('Edit', `${R}/docs/README.md`)],
  ['asset-guard', 'allow', file('Edit', 'D:/Elsewhere/Foo.prefab')],
  ['asset-guard', 'allow', sh('git mv Assets/A.prefab Assets/B.prefab')],
  ['asset-guard', 'allow', sh('grep -n m_Name Assets/Prefabs/Player.prefab')],
  // agent-guard
  ['agent-guard', 'deny', file('Write', `${R}/Assets/Code/X.cs`, as('unity-code-reviewer'))],
  ['agent-guard', 'deny', file('Edit', `${R}/.ai/features/f/state.yaml`, as('unity-acceptance'))],
  ['agent-guard', 'deny', sh('git add -A', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('git stash', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('git diff > review.txt', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('rm Assets/Code/X.cs', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('Remove-Item Assets/X.cs', as('unity-code-reviewer'), 'PowerShell')],
  ['agent-guard', 'allow', sh('git diff main...HEAD', as('unity-code-reviewer'))],
  ['agent-guard', 'allow', sh('git log --oneline && git show HEAD --stat', as('unity-code-reviewer'))],
  ['agent-guard', 'allow', sh(`git diff > ${TMP}/r.txt`, as('unity-code-reviewer'))],
  ['agent-guard', 'deny', file('Write', `${R}/docs/x.md`, as('notion-finalizer'))],
  ['agent-guard', 'allow', file('Write', `${R}/.ai/notion/operations/op-1.md`, as('notion-finalizer'))],
  ['agent-guard', 'deny', sh('git commit -m x', as('unity-implementer'))],
  ['agent-guard', 'deny', sh('git switch -c other', as('unity-implementer'))],
  ['agent-guard', 'deny', file('Edit', `${R}/.ai/features/f/state.yaml`, as('unity-implementer'))],
  ['agent-guard', 'allow', sh('git mv Assets/A.cs Assets/B.cs', as('unity-implementer'))],
  ['agent-guard', 'allow', file('Edit', `${R}/Assets/Code/X.cs`, as('unity-implementer'))],
  ['agent-guard', 'allow', file('Write', `${R}/Assets/Code/X.cs`)],
  ['agent-guard', 'allow', file('Write', `${R}/.ai/features/f/playtest/CASE-01.cs`, as('unity-playtester'))],
  ['agent-guard', 'allow', file('Write', `${R}/.ai/evidence/playtest/f/verdict.md`, as('unity-playtester'))],
  ['agent-guard', 'deny', file('Edit', `${R}/Assets/Code/X.cs`, as('unity-playtester'))],
  ['agent-guard', 'deny', file('Edit', `${R}/.ai/features/f/state.yaml`, as('unity-playtester'))],
  ['agent-guard', 'allow', sh('powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/Playtest/Invoke-Playtest.ps1 -Scenario .ai/features/f/playtest/CASE-01.cs', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('powershell -NoProfile -File ./Tools/AI/validate-unity.ps1 -Mode Compile', as('unity-playtester'))],
  ['agent-guard', 'allow', sh('unity command --project-path D:/Repositories/TroughGame --caller plugin editor_status --format json', as('unity-playtester'))],
  ['agent-guard', 'allow', sh('unity command console --level error --project-path D:/Repositories/TroughGame', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('unity command --project-path D:/Repositories/TroughGame eval --code "x"', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('unity command editor_play', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('unity command set_component_properties --target 1', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('git commit -m x', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('rm Assets/Code/X.cs', as('unity-playtester'))],
  ['agent-guard', 'allow', sh('git diff main...HEAD --stat', as('unity-playtester'))],
  ['agent-guard', 'allow', file('Write', `${R}/.ai/features/f/feature-plan.md`, as('unity-planner'))],
  ['agent-guard', 'allow', file('Edit', `${R}/.ai/features/f/subtasks/FEAT-01/architecture.md`, as('unity-planner'))],
  ['agent-guard', 'deny', file('Edit', `${R}/.ai/features/f/state.yaml`, as('unity-planner'))],
  ['agent-guard', 'deny', file('Edit', `${R}/.ai/features/f/requirements.md`, as('unity-planner'))],
  ['agent-guard', 'deny', file('Write', `${R}/Assets/Code/X.cs`, as('unity-planner'))],
  ['agent-guard', 'deny', sh('git commit -m x', as('unity-planner'))],
  ['agent-guard', 'allow', sh('git log --oneline -5', as('unity-planner'))],
  ['agent-guard', 'allow', sh('git add Assets/Code/X.cs')],
  // notion-guard
  ['notion-guard', 'deny', mcp('mcp__notion__notion-fetch')],
  ['notion-guard', 'deny', mcp('mcp__claude_ai_Notion__notion-search')],
  ['notion-guard', 'deny', mcp('mcp__notion__notion-update-page', 'unity-code-reviewer')],
  ['notion-guard', 'deny', mcp('mcp__notion__notion-update-page', 'notion-requirements')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-fetch', 'notion-requirements')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-search', 'notion-requirements')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-update-page', 'notion-finalizer')],
  ['notion-guard', 'allow', mcp('mcp__figma__get_metadata')],
];

const stateful = [
  // [description, features, hook, input, expected decision or context check]
  ['manual requirements: Assets edit asks', { f1: 'schema_version: 2\nmode: manual\nstage: requirements\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`), 'ask'],
  ['schema 1 (no mode) architecture: asks', { f1: 'schema_version: 1\nstage: architecture\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`), 'ask'],
  ['manual requirements under auto permission mode: denied', { f1: 'mode: manual\nstage: requirements\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`, { permission_mode: 'auto' }), 'deny'],
  ['manual requirements under default permission mode: asks', { f1: 'mode: manual\nstage: requirements\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`, { permission_mode: 'default' }), 'ask'],
  ['automatic planning under auto permission mode: allowed', { f1: 'mode: automatic\nstage: planning\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`, { permission_mode: 'auto' }), 'allow'],
  ['manual implementation: allowed', { f1: 'mode: manual\nstage: implementation\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`), 'allow'],
  ['automatic planning: allowed', { f1: 'mode: automatic\nstage: planning\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`), 'allow'],
  ['manual requirements, docs edit: allowed', { f1: 'mode: manual\nstage: requirements\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/docs/x.md`), 'allow'],
  ['complete feature ignored', { f1: 'mode: manual\nstage: complete\nstatus: complete\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`), 'allow'],
  ['manual_check: rework reminder', { f1: 'mode: automatic\nstage: manual_check\nstatus: waiting_for_approval\nrework:\n  round: 1\n' },
    'rework-reminder', { hook_event_name: 'UserPromptSubmit', cwd: ROOT, prompt: 'x' }, (r) => /unity-feature-rework/.test(r.ctx) && /round 1/.test(r.ctx)],
  ['no manual_check: silent', { f1: 'mode: automatic\nstage: review\nstatus: in_progress\n' },
    'rework-reminder', { hook_event_name: 'UserPromptSubmit', cwd: ROOT, prompt: 'x' }, (r) => r.out === ''],
  ['session start lists feature, mode, stage, next step', {
    f1: "schema_version: 2\nmode: automatic\ntask_class: S\nstage: review\nstatus: in_progress\ncurrent_subtask: FEAT-01\nnext_action:\n  owner: agent\n  description: 'Run review round 2.'\n",
    old: 'schema_version: 1\nstage: requirements\nstatus: waiting_for_approval\nnext_action:\n  owner: developer\n  description: Accept requirements.\n',
  }, 'session-start', { hook_event_name: 'SessionStart', cwd: ROOT },
  (r) => /Feature f1: automatic, class S; stage review \(FEAT-01\)/.test(r.ctx) && /Run review round 2\./.test(r.ctx)
    && /Feature old: mode not set/.test(r.ctx) && /Branch|Git: unavailable/.test(r.ctx)],
];

let fail = 0;
for (const [h, want, input] of cases) {
  const r = run(h, input);
  if (r.decision !== want) { fail++; console.log(`FAIL ${h}: want ${want}, got ${r.decision} :: ${JSON.stringify(input.tool_input || input.tool_name)} ${input.agent_type || ''} ${r.err}`); }
}
for (const [desc, feats, h, input, want] of stateful) {
  resetFeatures();
  for (const [n, body] of Object.entries(feats)) feature(n, body);
  const r = run(h, input);
  const ok = typeof want === 'function' ? want(r) : r.decision === want;
  if (!ok) { fail++; console.log(`FAIL ${h} (${desc}): got ${r.decision} ${r.ctx} ${r.err}`); }
}
fs.rmSync(ROOT, { recursive: true, force: true });
const total = cases.length + stateful.length;
console.log(fail ? `${fail}/${total} hook cases failed` : `All ${total} hook cases passed`);
process.exit(fail ? 1 : 0);

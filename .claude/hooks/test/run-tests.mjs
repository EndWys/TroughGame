#!/usr/bin/env node
// Feeds sample hook JSON to each TroughGame hook and checks the decision. Uses a temporary fixture root
// (TROUGH_GUARD_ROOT) so feature state and existing files are controlled. Run: node .claude/hooks/test/run-tests.mjs
import { spawnSync } from 'node:child_process';
import path from 'node:path';
import os from 'node:os';
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
import { checkStateText, parseYaml } from '../lib/state-validate.mjs';
import { currentBug } from '../lib/state.mjs';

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
// A Git repository on a spike branch, for `gh pr create` without --head (the guard reads the current branch).
const SPIKE_REPO = fs.mkdtempSync(path.join(os.tmpdir(), 'trough-spike-'));
const NO_REPO = fs.mkdtempSync(path.join(os.tmpdir(), 'trough-norepo-'));
spawnSync('git', ['init', '-q', '-b', 'spike/tg-99-x', SPIKE_REPO]);
spawnSync('git', ['-C', SPIKE_REPO, '-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-q', '--allow-empty', '-m', 'x']);
const sh = (command, extra = {}, tool = 'Bash') => ({ hook_event_name: 'PreToolUse', tool_name: tool, cwd: ROOT, tool_input: { command }, ...extra });
const file = (tool, p, extra = {}) => ({ hook_event_name: 'PreToolUse', tool_name: tool, cwd: ROOT, tool_input: { file_path: p }, ...extra });
const mcp = (tool, agent) => ({ hook_event_name: 'PreToolUse', tool_name: tool, cwd: ROOT, tool_input: {}, ...(agent ? { agent_type: agent } : {}) });
const as = (agent) => ({ agent_type: agent });

const cases = [
  // guard
  ['guard', 'deny', sh('git push')],
  ['guard', 'deny', sh('git push -u origin HEAD')],
  ['guard', 'deny', sh('git push origin main')],
  ['guard', 'deny', sh('git push origin feature/x:main')],
  ['guard', 'deny', sh('git push origin :feature/x')],
  ['guard', 'deny', sh('git push --delete origin feature/x')],
  ['guard', 'deny', sh('git push --all origin')],
  ['guard', 'deny', sh('git push --tags origin feature/x')],
  ['guard', 'deny', sh('git push upstream feature/x')],
  ['guard', 'deny', sh('git status && git push --force origin x')],
  ['guard', 'deny', sh('git push --force-with-lease origin feature/x')],
  ['guard', 'deny', sh('git push origin +feature/x')],
  ['guard', 'allow', sh('git push -u origin feature/tg-13-camera-look-ahead')],
  ['guard', 'allow', sh('git push -u origin feature/tg-13-x 2>&1 | tail -4')],
  ['guard', 'allow', sh('git push -u origin feature/tg-13-x > push.log 2>&1')],
  ['guard', 'deny', sh('git push origin main 2>&1')],
  ['guard', 'deny', sh('git push --force origin feature/x >push.log')],
  ['guard', 'allow', sh('git -c safe.directory=D:/Repositories/TroughGame push origin feature/x')],
  ['guard', 'allow', sh('git push origin bugfix/tg-14-x', {}, 'PowerShell')],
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
  ['guard', 'deny', sh('gh pr merge 12 --squash')],
  ['guard', 'deny', sh('gh pr review 12 --approve')],
  ['guard', 'deny', sh('gh --repo EndWys/TroughGame pr merge 11')],
  ['guard', 'deny', sh('gh pr -R EndWys/TroughGame merge 11')],
  ['guard', 'deny', sh('gh pr review -R o/r 12 --approve')],
  ['guard', 'deny', sh('git push origin tooling/x:refs/tags/v1')],
  ['guard', 'deny', sh('git push origin refs/tags/v1')],
  ['guard', 'allow', sh('git push origin feature/x:refs/heads/feature/x')],
  ['guard', 'allow', sh('gh pr view -R o/r 12')],
  ['guard', 'allow', sh('gh pr create --base main --head feature/x --title t --body-file b.md')],
  ['guard', 'allow', sh('gh pr comment 12 --body-file r.md')],
  ['guard', 'deny', sh('gh pr create --base main --head spike/tg-15-net --title t --body-file b.md')],
  ['guard', 'deny', sh('gh pr create -H spike/x -B main -t t')],
  ['guard', 'deny', sh('gh pr create --head=EndWys:spike/x --base main')],
  ['guard', 'allow', sh('gh pr create -H tooling/tg-14-x -B main -t t')],
  ['guard', 'deny', sh('gh pr create -Hspike/x -B main')],
  ['guard', 'deny', sh('gh pr create --base main --title t', { cwd: SPIKE_REPO })],
  ['guard', 'allow', sh('gh pr create --base main --title t', { cwd: NO_REPO })],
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
  ['agent-guard', 'allow', sh('unity command console get --level error --project-path D:/Repositories/TroughGame', as('unity-code-reviewer'))],
  ['agent-guard', 'allow', sh('unity status', as('unity-code-reviewer'))],
  ['agent-guard', 'allow', sh('unity --version', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('unity command --project-path D:/Repositories/TroughGame script eval --code "x"', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('unity command component set_properties --target 1', as('unity-acceptance'))],
  ['agent-guard', 'allow', sh('unity command "scene get_hierarchy" --project-path D:/Repositories/TroughGame', as('unity-planner'))],
  ['agent-guard', 'deny', sh('unity command test run --mode editor', as('unity-planner'))],
  ['agent-guard', 'allow', sh('git log --oneline && git show HEAD --stat', as('unity-code-reviewer'))],
  ['agent-guard', 'allow', sh(`git diff > ${TMP}/r.txt`, as('unity-code-reviewer'))],
  ['agent-guard', 'allow', sh('git fetch origin && git diff origin/main...feature/x', as('unity-pr-reviewer'))],
  ['agent-guard', 'allow', sh('gh pr view 12 --json title,body && gh pr checks 12', as('unity-pr-reviewer'))],
  ['agent-guard', 'allow', sh('gh pr diff 12', as('unity-pr-reviewer'))],
  ['agent-guard', 'deny', sh('gh pr comment 12 --body x', as('unity-pr-reviewer'))],
  ['agent-guard', 'deny', sh('gh pr review 12 --comment -b x', as('unity-pr-reviewer'))],
  ['agent-guard', 'deny', sh('gh api repos/o/r/issues/12/comments -f body=x', as('unity-pr-reviewer'))],
  ['agent-guard', 'deny', sh('git checkout feature/x', as('unity-pr-reviewer'))],
  ['agent-guard', 'deny', file('Write', `${R}/docs/review.md`, as('unity-pr-reviewer'))],
  ['agent-guard', 'deny', file('Write', `${R}/docs/x.md`, as('notion-finalizer'))],
  ['agent-guard', 'allow', file('Write', `${R}/.ai/notion/operations/op-1.md`, as('notion-finalizer'))],
  ['agent-guard', 'deny', file('Write', `${R}/docs/x.md`, as('notion-gd'))],
  ['agent-guard', 'allow', file('Write', `${R}/.ai/notion/operations/op-2.md`, as('notion-gd'))],
  ['agent-guard', 'deny', sh('git status', as('notion-gd'))],
  ['agent-guard', 'deny', sh('git commit -m x', as('unity-implementer'))],
  ['agent-guard', 'deny', sh('git switch -c other', as('unity-implementer'))],
  ['agent-guard', 'deny', file('Edit', `${R}/.ai/features/f/state.yaml`, as('unity-implementer'))],
  ['agent-guard', 'allow', sh('git mv Assets/A.cs Assets/B.cs', as('unity-implementer'))],
  ['agent-guard', 'allow', file('Edit', `${R}/Assets/Code/X.cs`, as('unity-implementer'))],
  ['agent-guard', 'allow', file('Write', `${R}/Assets/Code/X.cs`)],
  ['agent-guard', 'allow', file('Write', `${R}/.ai/features/f/playtest/CASE-01.cs`, as('unity-playtester'))],
  ['agent-guard', 'allow', file('Write', `${R}/.ai/evidence/playtest/f/verdict.md`, as('unity-playtester'))],
  ['agent-guard', 'allow', file('Write', `${R}/.ai/bugs/b/playtest/CASE-01.cs`, as('unity-playtester'))],
  ['agent-guard', 'deny', file('Write', `${R}/.ai/bugs/b/case.md`, as('unity-playtester'))],
  ['agent-guard', 'deny', file('Edit', `${R}/Assets/Code/X.cs`, as('unity-playtester'))],
  ['agent-guard', 'deny', file('Edit', `${R}/.ai/features/f/state.yaml`, as('unity-playtester'))],
  ['agent-guard', 'allow', sh('powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/Playtest/Invoke-Playtest.ps1 -Scenario .ai/features/f/playtest/CASE-01.cs', as('unity-playtester'))],
  ['agent-guard', 'allow', sh('powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/Playtest/Invoke-Playtest.ps1 -Network -NetworkProfile ideal -Scenario ".ai/features/f/playtest/CASE-01.cs,.ai/features/f/playtest/CASE-02.cs" -Label f/MS-01', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('powershell -NoProfile -File ./Tools/AI/validate-unity.ps1 -Mode Compile', as('unity-playtester'))],
  ['agent-guard', 'allow', sh('powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/validate-unity.ps1 -Mode PlayMode -Filter ProjectCore.TechnicalPrototype.Enemy', as('unity-playtester'))],
  ['agent-guard', 'allow', sh('powershell -NoProfile -File ./Tools/AI/validate-unity.ps1 -Mode PlayMode', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('powershell -NoProfile -File ./Tools/AI/validate-unity.ps1 -Mode PlayMode -UnityCliPath C:/x.exe', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('powershell -NoProfile -File ./Tools/AI/validate-unity.ps1 -Mode PlayMode -OutputDirectory Assets', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('unity command "test run" --mode playmode --project-path D:/Repositories/TroughGame', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('unity command test run --mode editor', as('unity-playtester'))],
  ['agent-guard', 'allow', sh('unity command --project-path D:/Repositories/TroughGame --caller plugin editor status --format json', as('unity-playtester'))],
  ['agent-guard', 'allow', sh('unity command console get --level error --project-path D:/Repositories/TroughGame', as('unity-playtester'))],
  ['agent-guard', 'allow', sh('unity command "scene get_hierarchy" --project-path D:/Repositories/TroughGame', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('unity command --project-path D:/Repositories/TroughGame script eval --code "x"', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('unity command editor.playmode start', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('unity command component set_properties --target 1', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('unity command editor --project-path D:/Repositories/TroughGame', as('unity-playtester'))],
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
  // agent-guard: temp paths, substitutions and here-documents that are not project writes
  ['agent-guard', 'allow', sh('git status --porcelain > "$TMPDIR/before.txt" 2>/dev/null; cat "$TMPDIR/before.txt"', as('unity-playtester'))],
  ['agent-guard', 'allow', sh(`S="${TMP}/s"; git status > "$S/a.txt"; mkdir -p $S && cat > \${S}/b.txt`, as('unity-code-reviewer'))],
  ['agent-guard', 'allow', sh('git ls-files > /tmp/all.txt; grep -c meta /tmp/all.txt', as('unity-pr-reviewer'))],
  ['agent-guard', 'allow', sh('git diff > $env:TEMP/r.txt', as('unity-code-reviewer'), 'PowerShell')],
  ['agent-guard', 'allow', sh('for f in $(ls .ai 2>/dev/null); do head -3 $f; done', as('unity-pr-reviewer'))],
  ['agent-guard', 'allow', sh('grep -noE "\\"[A-Z](Sprite|Hit)[<>{}/]*\\"" Assets/Code/X.cs | head', as('unity-playtester'))],
  ['agent-guard', 'allow', sh("python - <<'EOF'\nif a >=4 and (p[1])!=(y2): print(\"it's > x\")\nrm = 1\nEOF\ngit status", as('unity-planner'))],
  ['agent-guard', 'allow', sh("mkdir -p .ai/evidence/playtest && cd .ai/features/f/playtest && cat > CASE-01.cs <<'EOF'\nx.Where(e => Enemies() > 3);\nEOF", as('unity-playtester'))],
  ['agent-guard', 'allow', sh('gh run view 475 --json status && gh run list', as('unity-pr-reviewer'))],
  ['agent-guard', 'allow', sh('mkdir -p .ai/features/f/playtest', as('unity-playtester'))],
  // agent-guard: the role limits stay
  ['agent-guard', 'deny', sh('mkdir -p .ai/features/f/other', as('unity-playtester'))],
  // a `cd` or variable that no longer applies, or may not have happened
  ...[
    '(cd /tmp && ls); rm -rf Assets/Code', '(cd /tmp && ls) && rm Assets/x', '(cd /tmp && ls) > notes.txt', 'cd /tmp && ls; cd - && rm Assets/x',
    'pushd /tmp; popd; rm Assets/x', 'cd /tmp; cd; rm Assets/x', 'cd /tmp | cat; rm Assets/x', 'cd /tmp & rm Assets/x', 'cd /tmp && ls & rm Assets/x',
    'cd /tmp/missing-dir || true; rm Assets/x', 'cd /tmp/missing-dir; rm Assets/x', 'cd /tmp && ls || rm Assets/x', 'false && cd /tmp; rm Assets/x',
    'if false; then cd /tmp; fi; rm Assets/x', 'if false; then cd /tmp; else echo x > notes.txt; fi', 'x=$(cd /tmp; ls); rm Assets/x', 'f() { cd /tmp; }; rm Assets/x',
    'S=/tmp; S=$(git rev-parse --show-toplevel); echo x > $S/n.txt', 'S=Assets; false && S=/tmp; echo x > $S/n.txt', 'S=/tmp; unset S; echo x > $S/n.txt',
    'S=/tmp; declare S=Assets; echo x > $S/n.txt', 'git ls-files | while read S; do echo x > $S; done', 'ls > >(tee notes.txt)', '(rm Assets/x)',
    ". /dev/stdin <<'EOF'\nrm Assets/x\nEOF", "ls; source /dev/stdin <<'EOF'\nrm Assets/x\nEOF", "if true; then . /dev/stdin <<'EOF'\nrm Assets/x\nEOF\nfi",
  ].map((c) => ['agent-guard', 'deny', sh(c, as('unity-code-reviewer'))]),
  ['agent-guard', 'deny', sh('cd $env:TEMP; Pop-Location; Remove-Item Assets/x', as('unity-code-reviewer'), 'PowerShell')],
  ['agent-guard', 'deny', sh('(cd .ai/features/f/playtest && ls); echo x > notes.txt', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('(cd /tmp && ls); echo x > .ai/features/f/state.yaml', as('unity-implementer'))],
  ...[
    "git diff -- . > /tmp/d.diff; cat > /tmp/n.md <<'EOF'\nrename a -> b when x > y\nEOF", "grep -rn source . | head; cat <<'EOF'\nrm is mentioned here\nEOF",
    'cd /tmp; echo x > a.txt', 'cd /tmp || exit 1; echo x > a.txt', 'mkdir -p /tmp/new-dir && cd /tmp/new-dir; echo x > a.txt', '(cd /tmp && echo x > a.txt)',
    'cd /tmp && git diff > a.txt && rm a.txt', 'S=/tmp; for f in a b; do echo $f > $S/$f.txt; done > /dev/null', 'cd /tmp\nn=$(ls | wc -l); echo $n > a.txt',
    'if [ -d /tmp/x ]; then S=/tmp/x; echo x > $S/a.txt; fi', 'awk "{ if (a > 3) print }" x.txt; cat a.txt &&\n cat b.txt > /tmp/c.txt',
  ].map((c) => ['agent-guard', 'allow', sh(c, as('unity-code-reviewer'))]),
  ['agent-guard', 'deny', sh('gh run rerun 475', as('unity-pr-reviewer'))],
  ['agent-guard', 'deny', sh('gh run cancel 475', as('unity-pr-reviewer'))],
  ['agent-guard', 'deny', sh('S=Assets; git diff > $S/x.txt', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh(`S=${TMP}; S=Assets; git diff > $S/x.txt`, as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh(`S=${TMP}; for S in Assets; do echo x > $S/x.txt; done`, as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('TEMP=Assets; echo x > $TEMP/x.txt', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('cd /tmp; echo x > $UNKNOWN/x.txt', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh(`cd /tmp; (cd ${R} && echo x > notes.txt)`, as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('echo x > /tmp/../Assets.txt'.replace('/tmp/..', R), as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh("cat > Assets/Code/X.cs <<'EOF'\nx\nEOF", as('unity-planner'))],
  ['agent-guard', 'deny', sh("cat > /tmp/a.txt <<'EOF'\nx\nEOF\nrm Assets/Code/X.cs", as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh("bash <<'EOF'\nrm Assets/Code/X.cs\nEOF", as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('echo "$(git log)" > notes.txt)', as('unity-code-reviewer'))],
  ['agent-guard', 'deny', sh('sed -i s/a/b/ Assets/Code/X.cs', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('cd .ai/features/f/playtest && echo x > ../state.yaml', as('unity-playtester'))],
  ['agent-guard', 'deny', sh('cd .ai/features/f && echo x > state.yaml', as('unity-implementer'))],
  ['agent-guard', 'deny', sh('cat > /dev/null <<EOF\nx\nEOF\ngit commit -m x', as('unity-implementer'))],
  // notion-guard
  ['notion-guard', 'allow', mcp('mcp__notion__notion-fetch')],
  ['notion-guard', 'allow', mcp('mcp__claude_ai_Notion__notion-search')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-delete-pages')],
  ['notion-guard', 'deny', mcp('mcp__notion__notion-delete-pages', 'notion-finalizer')],
  ['notion-guard', 'deny', mcp('mcp__notion__notion-update-page', 'unity-code-reviewer')],
  ['notion-guard', 'deny', mcp('mcp__notion__notion-update-page', 'notion-requirements')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-fetch', 'notion-requirements')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-search', 'notion-requirements')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-update-page', 'notion-finalizer')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-get-async-task', 'notion-finalizer')],
  ['notion-guard', 'deny', mcp('mcp__notion__notion-create-pages', 'notion-finalizer')],
  ['notion-guard', 'deny', mcp('mcp__notion__notion-update-data-source', 'notion-finalizer')],
  ['notion-guard', 'deny', mcp('mcp__notion__notion-create-comment', 'notion-finalizer')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-fetch', 'notion-gd')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-create-pages', 'notion-gd')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-update-page', 'notion-gd')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-create-file-upload', 'notion-gd')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-update-data-source', 'notion-gd')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-delete-pages', 'notion-gd')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-move-pages', 'notion-gd')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-create-comment', 'notion-gd')],
  ['notion-guard', 'allow', mcp('mcp__notion__notion-create-database', 'notion-gd')],
  ['notion-guard', 'allow', mcp('mcp__figma__get_metadata')],
];

const stateful = [
  // [description, features, hook, input, expected decision or context check]
  ['manual requirements: Assets edit asks', { f1: 'schema_version: 2\nmode: manual\nstage: requirements\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`), 'ask'],
  ['state without mode, architecture: not gated', { f1: 'stage: architecture\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`, { permission_mode: 'auto' }), 'allow'],
  ['early state without mode + manual implementation of the current feature: allowed', {
    f1: 'stage: requirements\nstatus: waiting_for_approval\n',
    f2: 'schema_version: 2\nmode: manual\nstage: implementation\nstatus: in_progress\n' },
    'stage-gate', file('Edit', `${R}/Assets/Code/X.cs`, { permission_mode: 'auto' }), 'allow'],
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
  ['manual acceptance: rework reminder', { f1: 'mode: manual\nstage: acceptance\nstatus: waiting_for_approval\n' },
    'rework-reminder', { hook_event_name: 'UserPromptSubmit', cwd: ROOT, prompt: 'x' }, (r) => /unity-feature-rework/.test(r.ctx) && /at acceptance/.test(r.ctx)],
  ['automatic acceptance: silent', { f1: 'mode: automatic\nstage: acceptance\nstatus: waiting_for_approval\n' },
    'rework-reminder', { hook_event_name: 'UserPromptSubmit', cwd: ROOT, prompt: 'x' }, (r) => r.out === ''],
  ['no manual_check: silent', { f1: 'mode: automatic\nstage: review\nstatus: in_progress\n' },
    'rework-reminder', { hook_event_name: 'UserPromptSubmit', cwd: ROOT, prompt: 'x' }, (r) => r.out === ''],
  ['session start lists feature, mode, stage, next step', {
    f1: "schema_version: 2\nmode: automatic\ntask_class: S\nstage: review\nstatus: in_progress\ncurrent_subtask: FEAT-01\nnext_action:\n  owner: agent\n  description: 'Run review round 2.'\n",
    old: 'stage: requirements\nstatus: waiting_for_approval\nnext_action:\n  owner: developer\n  description: Accept requirements.\n',
  }, 'session-start', { hook_event_name: 'SessionStart', cwd: ROOT },
  (r) => /Feature f1: automatic, class S; stage review \(FEAT-01\)/.test(r.ctx) && /Run review round 2\./.test(r.ctx)
    && /Feature old: mode not set/.test(r.ctx) && /Branch|Git: unavailable/.test(r.ctx)],
];

// ---------- state validator ----------
const VALID = `schema_version: 2
workflow: unity-feature-development-v2
feature: demo
mode: automatic
task_class: M
mode_authorization: 'Developer: "automatic, M"'
checkpoints: []
rework:
  round: 1
  remarks:
    RW-01: {quote: "Attack misses # on gamepad", class: defect, status: fixed}
stage: verification
status: in_progress
current_subtask: FEAT-01
results:
  requirements: {status: agent_passed, source: requirements.md}
  planning:
    status: agent_passed
  manual_check:
    status: pending
  acceptance:
    status: pending
  notion_finalization:
    status: pending
  retrospective:
    status: pending
subtasks:
  FEAT-01:
    architecture: {status: agent_passed}
    implementation: {status: complete}
    review:
      status: agent_passed
      round: 1
      findings:
        FEAT-01-REV-001: {severity: P2, decision: fix, status: fixed}
    verification:
      status: in_progress
      cases:
        CASE-01: {status: agent_passed, input_level: I1, evidence: .ai/evidence/playtest/x}
    checks:
      - name: dotnet build
        status: passed
      - {name: validate-unity, status: unavailable}
next_action:
  owner: agent
  description: |
    Run the agent playtest.
`;
const MANUAL = [
  ['mode: automatic', 'mode: manual'],
  ['  requirements: {status: agent_passed, source: requirements.md}', '  requirements: {status: accepted, source: x}'],
  ['  planning:\n    status: agent_passed', '  planning: {status: accepted, source: x}'],
  ['  manual_check:\n    status: pending', '  manual_check:\n    status: not_applicable\n    summary: manual mode'],
  ['    architecture: {status: agent_passed}', '    architecture: {status: accepted, source: x}'],
  ['      status: agent_passed\n      round: 1', '      status: accepted\n      source: x\n      round: 1'],
].reduce((t, [from, to]) => { if (!t.includes(from)) throw new Error(`fixture text not found: ${from}`); return t.replace(from, to); }, VALID);
const sub = (from, to) => { if (!VALID.includes(from)) throw new Error(`fixture text not found: ${from}`); return VALID.replace(from, to); };
// Current layout: review and verification belong to the milestone.
const MILESTONE = VALID
  .replace('current_subtask: FEAT-01\n', 'current_subtask: null\ncurrent_milestone: MS-01\n')
  .replace(/subtasks:\n  FEAT-01:\n[\s\S]*?(?=next_action:)/, `subtasks:
  FEAT-01:
    architecture: {status: agent_passed}
    implementation: {status: complete}
  FEAT-02:
    architecture: {status: agent_passed}
    implementation: {status: complete}
milestones:
  MS-01:
    subtasks: [FEAT-01, FEAT-02]
    review:
      status: agent_passed
      round: 1
      findings:
        MS-01-REV-001: {severity: P2, decision: fix, status: fixed}
    verification:
      status: in_progress
      cases:
        CASE-01: {status: agent_passed, input_level: I1, evidence: .ai/evidence/playtest/x}
`);
const ms = (from, to) => { if (!MILESTONE.includes(from)) throw new Error(`fixture text not found: ${from}`); return MILESTONE.replace(from, to); };
const mod = (base, ...pairs) => pairs.reduce((t, [from, to]) => { if (!t.includes(from)) throw new Error(`fixture text not found: ${from}`); return t.replace(from, to); }, base);
const FEAT2_DONE = '  FEAT-02:\n    architecture: {status: agent_passed}\n    implementation: {status: complete}';
// MS-02 at review while MS-01 has not passed its verification.
const SECOND = mod(MILESTONE,
  ['stage: verification', 'stage: review'],
  ['current_milestone: MS-01', 'current_milestone: MS-02'],
  ['milestones:\n', '  FEAT-03:\n    architecture: {status: agent_passed}\n    implementation: {status: complete}\nmilestones:\n'],
  ['next_action:', '  MS-02:\n    subtasks: [FEAT-03]\n    review: {status: pending, round: 0}\n    verification: {status: pending}\nnext_action:']);
// A failed playtest reopens one subtask and resets the milestone gates.
const REOPENED = mod(MILESTONE,
  ['stage: verification', 'stage: implementation'],
  ['current_subtask: null\ncurrent_milestone: MS-01', 'current_subtask: FEAT-02\ncurrent_milestone: null'],
  [FEAT2_DONE, FEAT2_DONE.replace('complete', 'in_progress')],
  ['      status: agent_passed\n      round: 1', '      status: pending\n      round: 1']);
const warnCases = [
  ['class S with 2 subtasks warns', mod(MILESTONE, ['task_class: M', 'task_class: S']), /plans up to 1/],
  ['class M with 4 subtasks warns', mod(MILESTONE,
    ['  FEAT-02:\n', '  FEAT-04:\n    architecture: {status: agent_passed}\n    implementation: {status: complete}\n  FEAT-05:\n    architecture: {status: agent_passed}\n    implementation: {status: complete}\n  FEAT-02:\n'],
    ['subtasks: [FEAT-01, FEAT-02]', 'subtasks: [FEAT-01, FEAT-02, FEAT-04, FEAT-05]']), /plans up to 3/],
];
const stateCases = [
  ['milestone gate waits for the earlier milestone', SECOND, /milestones\.MS-01\.verification/],
  ['reopened subtask with reset milestone gates', REOPENED, null],
  ['valid milestone state', MILESTONE, null],
  ['milestone review before implementation', ms('  FEAT-02:\n    architecture: {status: agent_passed}\n    implementation: {status: complete}', '  FEAT-02:\n    architecture: {status: agent_passed}\n    implementation: {status: in_progress}'), /implementation is not done: FEAT-02/],
  ['subtask outside every milestone', ms('subtasks: [FEAT-01, FEAT-02]', 'subtasks: [FEAT-01]'), /not listed in any milestone/],
  ['milestone verification before review', ms('      status: agent_passed\n      round: 1', '      status: in_progress\n      round: 1'), /milestones\.MS-01\.review/],
  ['bad milestone finding ID', ms('MS-01-REV-001:', 'FEAT-01-REV-001:'), /must start with MS-01-REV-/],
  ['gate stage without milestone', ms('current_milestone: MS-01', 'current_milestone: null'), /current_subtask: required/],
  ['valid automatic state', VALID, null],
  ['folder mismatch', VALID, /does not match folder/, 'other'],
  ['bad mode', sub('mode: automatic', 'mode: auto'), /mode: "auto"/],
  ['missing authorization', sub(`mode_authorization: 'Developer: "automatic, M"'`, "mode_authorization: ''"), /mode_authorization/],
  ['bad class', sub('task_class: M', 'task_class: XXL'), /task_class/],
  ['stage before planning done', sub('  planning:\n    status: agent_passed', '  planning:\n    status: waiting_for_approval'), /results\.planning/],
  ['accepted without source', sub('  planning:\n    status: agent_passed', '  planning:\n    status: accepted'), /accepted without source/],
  ['current subtask unknown', sub('current_subtask: FEAT-01', 'current_subtask: FEAT-09'), /not in subtasks/],
  ['verification before review', sub('    review:\n      status: agent_passed', '    review:\n      status: in_progress'), /review is "in_progress"/],
  ['open P1 after review', sub('{severity: P2, decision: fix, status: fixed}', '{severity: P1, decision: fix, status: open}'), /open P1/],
  ['bad finding ID', sub('FEAT-01-REV-001:', 'REV-1:'), /must start with FEAT-01-REV-/],
  ['agent_passed without input level', sub('input_level: I1, ', ''), /input_level/],
  ['developer pass without source', sub('{status: agent_passed, input_level: I1, evidence: .ai/evidence/playtest/x}', '{status: passed}'), /developer's result/],
  ['agent case inconclusive closes verification', sub('{status: agent_passed, input_level: I1, evidence: .ai/evidence/playtest/x}', '{owner: agent, status: inconclusive, evidence: .ai/evidence/playtest/x}').replace('      status: in_progress\n      cases:', '      status: agent_passed\n      cases:'), /cases are open: CASE-01/],
  ['developer case waits for final playtest', sub('{status: agent_passed, input_level: I1, evidence: .ai/evidence/playtest/x}', '{owner: developer, status: pending_developer}').replace('      status: in_progress\n      cases:', '      status: agent_passed\n      cases:'), null],
  ['pending_developer on agent case', sub('{status: agent_passed, input_level: I1, evidence: .ai/evidence/playtest/x}', '{owner: agent, status: pending_developer}'), /hand it to the developer/],
  ['bad case owner', sub('{status: agent_passed, input_level: I1, evidence: .ai/evidence/playtest/x}', '{owner: bot, status: pending}'), /owner/],
  ['acceptance with a developer case still waiting', sub('{status: agent_passed, input_level: I1, evidence: .ai/evidence/playtest/x}', '{owner: developer, status: pending_developer}').replace('  acceptance:\n    status: pending', '  acceptance:\n    status: accepted\n    source: x'), /wait for the developer playtest/],
  ['bad check status', sub('status: unavailable}', 'status: skipped}'), /checks\[validate-unity\]/],
  ['automatic review round 3', sub('      round: 1\n', '      round: 3\n'), /at most 2/],
  ['manual_check not_applicable in automatic', sub('  manual_check:\n    status: pending', '  manual_check:\n    status: not_applicable'), /not_applicable in automatic/],
  ['waiting needs developer owner', sub('status: in_progress\ncurrent_subtask', 'status: waiting_for_approval\ncurrent_subtask'), /must be developer/],
  ['blocked needs blocker', sub('status: in_progress\ncurrent_subtask', 'status: blocked\ncurrent_subtask'), /no blocker/],
  ['remark without quote', sub('quote: "Attack misses # on gamepad", ', ''), /quote/],
  ['L requires developer-accepted requirements', sub('task_class: M', 'task_class: L'), /class L requires developer acceptance/],
  ['manual: accepted stages pass', MANUAL, null],
  ['manual: planning complete is not acceptance', MANUAL.replace('  planning: {status: accepted, source: x}', '  planning: {status: complete}'), /results\.planning is "complete", expected accepted \(manual mode\)/],
  ['manual: requirements agent_passed is not acceptance', MANUAL.replace('  requirements: {status: accepted, source: x}', '  requirements: {status: agent_passed}'), /results\.requirements is "agent_passed", expected accepted/],
  ['manual: architecture agent_passed blocks review', MANUAL.replace('    architecture: {status: accepted, source: x}', '    architecture: {status: agent_passed}'), /architecture is "agent_passed", expected accepted/],
  ['manual: review complete blocks verification', MANUAL.replace('      status: accepted\n      source: x\n      round: 1', '      status: complete\n      round: 1'), /review is "complete", expected accepted/],
  ['manual mode has no manual_check stage', sub('mode: automatic', 'mode: manual').replace('stage: verification', 'stage: manual_check'), /only automatic mode/],
  ['YAML error is reported', sub('  planning:\n', '  planning\n'), /^YAML: line \d+/],
  ['duplicate key', sub('checkpoints: []', 'checkpoints: []\ncheckpoints: []'), /duplicate key/],
  ['schema 1 is no longer supported', 'schema_version: 1\nworkflow: unity-feature-development-v2\nfeature: demo\nstage: requirements\nstatus: waiting_for_approval\n', /expected 2/],
];
let stateFail = 0;
for (const [desc, text, want, folder = 'demo'] of stateCases) {
  const { errors } = checkStateText(text, { folder });
  const ok = want === null ? errors.length === 0 : errors.some((e) => want.test(e));
  if (!ok) { stateFail++; console.log(`FAIL state (${desc}): ${errors.join(' | ') || 'no errors'}`); }
}
{
  const y = parseYaml(VALID);
  const ok = y.rework.remarks['RW-01'].quote === 'Attack misses # on gamepad' && y.next_action.description === 'Run the agent playtest.'
    && y.subtasks['FEAT-01'].checks[1].name === 'validate-unity' && y.subtasks['FEAT-01'].checks[0].status === 'passed';
  if (!ok) { stateFail++; console.log(`FAIL state (parser shapes): ${JSON.stringify(y.subtasks['FEAT-01'].checks)}`); }
}
for (const [desc, text, want] of warnCases) {
  const { warnings } = checkStateText(text, { folder: 'demo' });
  if (!warnings.some((w) => want.test(w))) { stateFail++; console.log(`FAIL state warning (${desc}): ${warnings.join(' | ') || 'no warnings'}`); }
}
// state-closed.yaml: details of finished milestones, checked together with state.yaml.
const NEXT = mod(MILESTONE,
  ['stage: verification', 'stage: implementation'],
  ['current_subtask: null\ncurrent_milestone: MS-01', 'current_subtask: FEAT-03\ncurrent_milestone: null'],
  ['      status: in_progress\n      cases:\n', "      status: agent_passed\n      cases:\n        CASE-02: {owner: developer, status: pending_developer}\n"],
  ['CASE-01: {status:', 'CASE-01: {owner: agent, status:'],
  ['        MS-01-REV-001: {severity: P2, decision: fix, status: fixed}\n', "        MS-01-REV-001: {severity: P2, decision: fix, status: fixed}\n        MS-01-REV-002:\n          severity: P3\n          decision: defer\n          status: deferred\n          summary: 'Name isn''t clear: #1'\n"],
  ['milestones:\n', '    checks:\n    - {name: validate-unity, status: passed}\n  FEAT-03:\n    architecture: {status: agent_passed}\n    implementation: {status: in_progress}\nmilestones:\n'],
  ['next_action:', '  MS-02:\n    subtasks: [FEAT-03]\n    review: {status: pending, round: 0}\n    verification: {status: pending}\nnext_action:']);
const CLOSED = 'feature: demo\nmilestones:\n  MS-01:\n    verification:\n      cases:\n        CASE-07: {owner: developer, status: pending_developer}\n';
const closedCases = [
  ['valid pair', NEXT, CLOSED, null],
  ['closed file of another feature', NEXT, CLOSED.replace('demo', 'other'), /does not match state\.yaml/],
  ['closed milestone unknown to state', NEXT, CLOSED.replace('MS-01', 'MS-09'), /MS-09 is not in state\.yaml/],
  ['closed records follow the same rules', NEXT, CLOSED.replace('pending_developer', 'passed'), /CASE-07: passed needs/],
  ['closed YAML error', NEXT, 'feature demo\n', /^state-closed\.yaml: YAML/],
  ['a closed case still waits for the developer', mod(MANUAL, ['    checks:', '        CASE-07: {owner: developer, status: agent_failed}\n    checks:']), 'feature: demo\nsubtasks:\n  FEAT-01:\n    verification:\n      cases:\n        CASE-07: {status: passed}\n', /CASE-07: agent_failed needs an evidence/],
];
for (const [desc, text, closed, want] of closedCases) {
  const { errors } = checkStateText(text, { folder: 'demo', closed });
  if (want === null ? errors.length : !errors.some((e) => want.test(e))) { stateFail++; console.log(`FAIL closed state (${desc}): ${errors.join(' | ') || 'no errors'}`); }
}
{
  const dir = path.join(ROOT, '.ai', 'features', 'demo');
  const close = (ms) => spawnSync(process.execPath, [fileURLToPath(new URL('../../../Tools/AI/Close-Milestone.mjs', import.meta.url)), 'demo', ms], { encoding: 'utf8', env: { ...process.env, TROUGH_GUARD_ROOT: ROOT } });
  const read = (f) => fs.readFileSync(path.join(dir, f), 'utf8');
  const expect = (desc, ok, info) => { if (!ok) { stateFail++; console.log(`FAIL Close-Milestone (${desc}): ${info}`); } };
  const warned = (r) => r.warnings.some((w) => /Close-Milestone\.mjs demo MS-01/.test(w));
  expect('warning before the move', warned(checkStateText(NEXT, { folder: 'demo' })), 'no warning');
  feature('demo', NEXT.replace(/\n/g, '\r\n'));
  const open = close('MS-02');
  expect('unfinished milestone refused', open.status === 1 && !fs.existsSync(path.join(dir, 'state-closed.yaml')), open.stderr);
  const first = close('MS-01'); const state = first.status === 0 ? read('state.yaml') : ''; const closed = first.status === 0 ? read('state-closed.yaml') : '';
  expect('details moved, waiting case kept', first.status === 0 && !/REV-00|CASE-01|checks/.test(state) && /CASE-02/.test(state) && /REV-002/.test(closed) && !/CASE-02/.test(closed) && !/[^\r]\n/.test(state), `${first.stderr}${state}${closed}`);
  const pair = checkStateText(state, { folder: 'demo', closed });
  expect('no warning after the move', !pair.errors.length && !warned(pair), JSON.stringify(pair));
  // a returned case: the new result in state.yaml replaces the closed one, also after a second close
  feature('demo', state.replace('        CASE-02:', '        CASE-01: {owner: agent, status: agent_passed, input_level: I2, evidence: .ai/evidence/playtest/y}\r\n        CASE-02:'));
  const again = close('MS-01');
  expect('second close keeps the newer result', again.status === 0 && /playtest\/y/.test(read('state-closed.yaml')) && !/playtest\/x/.test(read('state-closed.yaml')) && /REV-002/.test(read('state-closed.yaml')), again.stderr);
  resetFeatures();
}
const stateCheck = (p) => ({ hook_event_name: 'PostToolUse', tool_name: 'Edit', cwd: ROOT, tool_input: { file_path: p } });
stateful.push(
  ['state-check blocks an invalid state edit', { f1: 'schema_version: 2\nworkflow: unity-feature-development-v2\nfeature: f1\nmode: auto\n' },
    'state-check', stateCheck(`${R}/.ai/features/f1/state.yaml`), (r) => /"decision":"block"/.test(r.out) && /mode: \\"auto\\"/.test(r.out)],
  ['state-check is silent on a valid state', { demo: VALID },
    'state-check', stateCheck(`${R}/.ai/features/demo/state.yaml`), (r) => r.out === ''],
  ['state-check ignores other files', { f1: 'mode: auto\n' },
    'state-check', stateCheck(`${R}/.ai/features/f1/requirements.md`), (r) => r.out === ''],
  ['session start flags an invalid state', { f1: 'schema_version: 2\nworkflow: unity-feature-development-v2\nfeature: f1\nmode: auto\nstage: review\nstatus: in_progress\n' },
    'session-start', { hook_event_name: 'SessionStart', cwd: ROOT }, (r) => /State invalid/.test(r.ctx)],
);

let fail = 0;
{
  // currentBug: the case.md of the bugfix named by a branch segment.
  fs.mkdirSync(path.join(ROOT, '.ai', 'bugs', 'tg-14-enemy-stuck'), { recursive: true });
  fs.writeFileSync(path.join(ROOT, '.ai', 'bugs', 'tg-14-enemy-stuck', 'case.md'), '# Bug Case\n');
  const hit = currentBug(ROOT, 'bugfix/tg-14-enemy-stuck'); const miss = currentBug(ROOT, 'feature/tg-15-x');
  if (hit?.file !== '.ai/bugs/tg-14-enemy-stuck/case.md' || miss !== null) { fail++; console.log(`FAIL currentBug: ${JSON.stringify(hit)} ${JSON.stringify(miss)}`); }
}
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
for (const d of [ROOT, SPIKE_REPO, NO_REPO]) fs.rmSync(d, { recursive: true, force: true });
fail += stateFail;
const total = cases.length + stateful.length + stateCases.length + closedCases.length + 5 + warnCases.length + 1;
console.log(fail ? `${fail}/${total} hook and state cases failed` : `All ${total} hook and state cases passed`);
process.exit(fail ? 1 : 0);

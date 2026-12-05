#!/usr/bin/env node
// PreToolUse (Edit|Write|MultiEdit|NotebookEdit|Bash|PowerShell): protects serialized Unity assets.
// Denies text edits of .unity, .prefab and .meta files and the creation of .asmdef/.asmref files;
// asks before edits in ProjectSettings/, Packages/, existing .asmdef files and other serialized assets.
import fs from 'node:fs';
import { readStdin, deny, ask, resolveFrom, rel, redirectTargets, walkCommand, exe } from './lib/shell.mjs';

const DENY_EXT = /\.(unity|prefab|meta)$/i;
const ASM_EXT = /\.(asmdef|asmref)$/i;
const ASK_EXT = /\.(asset|mat|controller|overridecontroller|anim|physicmaterial|physicsmaterial2d|lighting|playable|mask|spriteatlas|spriteatlasv2|terrainlayer)$/i;
const STD = 'Change scenes, prefabs and serialized assets through the Unity Editor (Unity CLI) or ask the developer; see .claude/rules/unity-assets.md.';

export function fileDecision(abs) {
  const r = rel(abs);
  if (r === null) return null;
  if (DENY_EXT.test(r)) return { deny: `text edit of ${r} is blocked. ${STD}` };
  if (ASM_EXT.test(r)) {
    return fs.existsSync(abs)
      ? { ask: `${r} is an assembly definition; changing it needs developer approval.` }
      : { deny: `creating ${r} is blocked: the project adds no new .asmdef/.asmref files (AGENTS.md).` };
  }
  if (/^(projectsettings|packages)\//.test(r)) return { ask: `${r} is project-wide configuration (ProjectSettings/ or Packages/); a change is a mandatory stop.` };
  if (r.startsWith('assets/') && ASK_EXT.test(r)) return { ask: `${r} is a serialized Unity asset; prefer the Editor. Approve only a deliberate text edit.` };
  return null;
}

const INPLACE = (name, args) => (name === 'sed' && args.some((a) => /^-[a-z]*i/.test(a) || a.startsWith('--in-place')))
  || (name === 'perl' && args.some((a) => /^-[a-z]*i/.test(a)));
const PS_WRITE = new Set(['set-content', 'sc', 'add-content', 'ac', 'out-file', 'clear-content', 'clc']);

// A deny anywhere wins; otherwise the first ask (ProjectSettings/, Packages/, serialized assets).
function shellDecision(cmd, cwd) {
  let askFound = null;
  for (const t of redirectTargets(cmd)) {
    const d = fileDecision(resolveFrom(cwd, t));
    if (d?.deny) return d;
    if (d?.ask && !askFound) askFound = d;
  }
  let found = null;
  walkCommand(cmd, cwd, (tok, dir) => {
    const name = exe(tok[0]); const args = tok.slice(1);
    if (!INPLACE(name, args) && !PS_WRITE.has(name) && name !== 'tee') return null;
    for (const a of args.filter((x) => !x.startsWith('-'))) {
      const d = fileDecision(resolveFrom(dir, a));
      if (d?.deny) { found = d; return 'stop'; }
      if (d?.ask && !askFound) askFound = d;
    }
    return null;
  });
  return found || askFound;
}

readStdin((input) => {
  const tool = input.tool_name; const ti = input.tool_input || {}; const cwd = input.cwd || process.cwd();
  let d = null;
  if (['Write', 'Edit', 'MultiEdit', 'NotebookEdit'].includes(tool)) {
    const f = ti.file_path || ti.notebook_path;
    if (f) d = fileDecision(resolveFrom(cwd, f));
  } else if ((tool === 'Bash' || tool === 'PowerShell') && typeof ti.command === 'string') {
    d = shellDecision(ti.command, cwd);
  }
  if (d?.deny) deny(`TroughGame asset guard: ${d.deny}`);
  else if (d?.ask) ask(`TroughGame asset guard: ${d.ask}`);
});

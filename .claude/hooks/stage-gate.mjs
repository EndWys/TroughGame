#!/usr/bin/env node
// PreToolUse (Edit|Write|MultiEdit|NotebookEdit): while an active feature runs in Manual mode at a stage before
// implementation (requirements, planning, architecture), an edit under Assets/ asks the developer first.
// Under a permission mode that may resolve "ask" without the developer (auto, acceptEdits, dontAsk,
// bypassPermissions) the same edit is denied: Manual mode expects the `default` permission mode.
import { readStdin, ask, deny, resolveFrom, rel } from './lib/shell.mjs';
import { active } from './lib/state.mjs';

const EARLY = new Set(['requirements', 'planning', 'architecture']);
const UNATTENDED = new Set(['auto', 'acceptEdits', 'dontAsk', 'bypassPermissions']);
export const unattended = (input) => UNATTENDED.has(input?.permission_mode);

export function decide(input, features = active()) {
  const f = input?.tool_input?.file_path || input?.tool_input?.notebook_path;
  if (!f) return null;
  const r = rel(resolveFrom(input.cwd || process.cwd(), f));
  if (r === null || !r.startsWith('assets/')) return null;
  const hit = features.find((x) => (x.mode || 'manual') === 'manual' && EARLY.has(x.stage));
  return hit ? `feature ${hit.name} is in Manual mode at stage ${hit.stage}; editing ${r} belongs to implementation and needs developer permission` : null;
}

readStdin((input) => {
  const r = decide(input);
  if (!r) return;
  if (unattended(input)) deny(`TroughGame stage gate: ${r}. Permission mode ${input.permission_mode} may approve this without you; switch the session to the default permission mode for Manual mode.`);
  else ask(`TroughGame stage gate: ${r}.`);
});

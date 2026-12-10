#!/usr/bin/env node
// PreToolUse (Edit|Write|MultiEdit|NotebookEdit): while the current feature (lib/state.mjs current(): the folder
// named by the branch, else the latest updated state; a state without mode never gates) runs in Manual mode
// at a stage before implementation (requirements, planning, architecture), an edit under Assets/ asks first.
// Under a permission mode that may resolve "ask" without the developer (auto, acceptEdits, dontAsk,
// bypassPermissions) the same edit is denied: Manual mode runs in the `default` permission mode (coordinator).
import { readStdin, ask, deny, resolveFrom, rel } from './lib/shell.mjs';
import { current } from './lib/state.mjs';

const EARLY = new Set(['requirements', 'planning', 'architecture']);
const UNATTENDED = new Set(['auto', 'acceptEdits', 'dontAsk', 'bypassPermissions']);
export const unattended = (input) => UNATTENDED.has(input?.permission_mode);

export function decide(input, feature = current()) {
  const f = input?.tool_input?.file_path || input?.tool_input?.notebook_path;
  if (!f) return null;
  const r = rel(resolveFrom(input.cwd || process.cwd(), f));
  if (r === null || !r.startsWith('assets/')) return null;
  const hit = feature && feature.mode === 'manual' && EARLY.has(feature.stage) ? feature : null;
  return hit ? `feature ${hit.name} is in Manual mode at stage ${hit.stage}; editing ${r} belongs to implementation and needs developer permission` : null;
}

readStdin((input) => {
  const r = decide(input);
  if (!r) return;
  if (unattended(input)) deny(`TroughGame stage gate: ${r}. Permission mode ${input.permission_mode} could approve it without the developer, so it is denied: finish the current stage and get the developer's permission to enter implementation first.`);
  else ask(`TroughGame stage gate: ${r}.`);
});

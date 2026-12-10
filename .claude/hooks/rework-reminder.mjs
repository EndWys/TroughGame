#!/usr/bin/env node
// UserPromptSubmit: at the final developer playtest (manual_check in Automatic mode, acceptance in Manual mode),
// route developer remarks to unity-feature-rework.
import { readStdin, context } from './lib/shell.mjs';
import { active } from './lib/state.mjs';

export function reminder(features = active()) {
  const waiting = features.filter((f) => f.stage === 'manual_check' || (f.stage === 'acceptance' && f.mode === 'manual'));
  if (!waiting.length) return null;
  return [
    'TroughGame workflow state:',
    ...waiting.map((f) => `- ${f.name} waits for the final developer playtest at ${f.stage} (rework round ${f.rework_round || 0}).`),
    'If this message reports a defect, a different reading of a criterion or a new request for that feature, follow',
    '.claude/skills/unity-feature-rework/SKILL.md: record the remarks verbatim and classify them before editing code.',
    'If the developer accepts the playtest, continue the stage. Unrelated messages: ignore this note.',
  ].join('\n');
}

readStdin(() => { const r = reminder(); if (r) context('UserPromptSubmit', r); });

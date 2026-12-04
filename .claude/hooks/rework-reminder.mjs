#!/usr/bin/env node
// UserPromptSubmit: while a feature waits at manual_check (Automatic mode), route developer remarks to unity-feature-rework.
import { readStdin, context } from './lib/shell.mjs';
import { active } from './lib/state.mjs';

export function reminder(features = active()) {
  const waiting = features.filter((f) => f.stage === 'manual_check');
  if (!waiting.length) return null;
  return [
    'TroughGame workflow state:',
    ...waiting.map((f) => `- ${f.name} waits for the developer manual check (rework round ${f.rework_round || 0}).`),
    'If this message reports a defect, a different reading of a criterion or a new request for that feature, follow',
    '.claude/skills/unity-feature-rework/SKILL.md: record the remarks verbatim and classify them before editing code.',
    'If the developer accepts the manual check, continue to acceptance. Unrelated messages: ignore this note.',
  ].join('\n');
}

readStdin(() => { const r = reminder(); if (r) context('UserPromptSubmit', r); });

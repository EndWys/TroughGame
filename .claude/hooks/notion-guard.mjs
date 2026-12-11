#!/usr/bin/env node
// PreToolUse (mcp__.*[Nn]otion.*): limits apply to the development-flow agents only.
// - main session, notion-gd: any Notion tool (GD documentation work).
// - notion-finalizer: search, fetch, queries, page updates and async task checks only.
// - notion-requirements: search and fetch only.
// - other subagents: no Notion.
import { readStdin, deny, agentName } from './lib/shell.mjs';

const READ = /(^|__)notion-(search|fetch)$/i;
const FINALIZE = /(^|__)notion-(search|fetch|query-data-sources|update-page|get-async-task)$/i;

export function decide(input) {
  const tool = String(input.tool_name || '');
  if (!/^mcp__.*notion/i.test(tool)) return null;
  const agent = agentName(input);
  if (!agent || agent === 'notion-gd') return null;
  if (agent === 'notion-finalizer') return FINALIZE.test(tool) ? null : `${tool}: notion-finalizer may only read and update pages`;
  if (agent === 'notion-requirements') return READ.test(tool) ? null : `${tool}: notion-requirements is read-only (search and fetch only)`;
  return `${tool}: Notion MCP is not available to ${agent}`;
}

readStdin((input) => { const r = decide(input); if (r) deny(`TroughGame Notion guard: ${r}.`); });

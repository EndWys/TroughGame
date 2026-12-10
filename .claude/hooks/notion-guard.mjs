#!/usr/bin/env node
// PreToolUse (mcp__.*[Nn]otion.*): only the Notion subagents may call Notion MCP. The main session never calls Notion (AGENTS.md).
// - notion-finalizer: any Notion tool (its skill limits the operations).
// - notion-requirements: search and fetch only.
// - notion-gd: reads, page create/update, file upload and data source update; no delete, move, duplicate,
//   comments, database creation or other tools.
import { readStdin, deny, agentName } from './lib/shell.mjs';

const READ = /(^|__)notion-(search|fetch)$/i;
const GD = /(^|__)notion-(search|fetch|query-data-sources|get-comments|create-pages|update-page|create-file-upload|update-data-source)$/i;

export function decide(input) {
  const tool = String(input.tool_name || '');
  if (!/^mcp__.*notion/i.test(tool)) return null;
  const agent = agentName(input);
  if (agent === 'notion-finalizer') return null;
  if (agent === 'notion-requirements') return READ.test(tool) ? null : `${tool}: notion-requirements is read-only (search and fetch only)`;
  if (agent === 'notion-gd') return GD.test(tool) ? null : `${tool}: notion-gd may only read, create/update pages, upload files and update data sources`;
  return `${tool}: Notion MCP may be called only by the notion-requirements, notion-finalizer and notion-gd subagents, never by ${agent || 'the main session'}`;
}

readStdin((input) => { const r = decide(input); if (r) deny(`TroughGame Notion guard: ${r}.`); });

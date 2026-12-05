#!/usr/bin/env node
// PreToolUse (mcp__.*[Nn]otion.*): only the notion-requirements and notion-finalizer subagents may call Notion MCP;
// notion-requirements may only search and fetch. The main session never calls Notion (AGENTS.md).
import { readStdin, deny, agentName } from './lib/shell.mjs';

const READ = /(^|__)notion-(search|fetch)$/i;

export function decide(input) {
  const tool = String(input.tool_name || '');
  if (!/^mcp__.*notion/i.test(tool)) return null;
  const agent = agentName(input);
  if (agent === 'notion-finalizer') return null;
  if (agent === 'notion-requirements') return READ.test(tool) ? null : `${tool}: notion-requirements is read-only (search and fetch only)`;
  return `${tool}: Notion MCP may be called only by the notion-requirements and notion-finalizer subagents, never by ${agent || 'the main session'}`;
}

readStdin((input) => { const r = decide(input); if (r) deny(`TroughGame Notion guard: ${r}.`); });

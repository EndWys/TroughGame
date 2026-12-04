# Notion and TroughGame

## Two Explicit Skills

| Skill | Invocation |
| --- | --- |
| [notion-feature-requirements](../../.claude/skills/notion-feature-requirements/SKILL.md) | Selected Notion sources at feature requirements intake; read-only |
| [notion-feature-finalization](../../.claude/skills/notion-feature-finalization/SKILL.md) | Whole-feature acceptance, before retrospective; exact statuses and concise decisions |

Implicit invocation is disabled. No separate Notion dispatcher, progress publication, bugfix operation,
automatic refresh, scheduler or mandatory journal helper remains.
Main agents dispatch the `notion-requirements` or `notion-finalizer` subagent only at these
two points. No Notion operation
is required for code edits, patches, accepted subtasks or routine resume.

## Connection

Notion is reached through the remote MCP server `https://mcp.notion.com/mcp`, added once
per developer at user scope:

```powershell
claude mcp add --transport http notion https://mcp.notion.com/mcp --scope user
```

Then sign in through `/mcp` (OAuth). The inline `mcpServers` entry in the Notion agents'
frontmatter alone gave the agents no `mcp__notion__*` tools (checked 2026-12-04). The user-scope
server also exposes Notion tools to the main session and to other projects; in this
repository `notion-guard` denies them to the main session and limits `notion-requirements`
to search and fetch.

## Rules

- [Integration and publication boundary](feature-integration.md).
- [Small worker handoff](operation-contract.md).
- [Notion MCP procedure](mcp-procedure.md).
- [Live project documentation standard](documentation-standard.md).
- [Static project IDs](project.json), verified live only as needed by the worker.

This tooling change does not edit Notion pages or repair historical remote content.

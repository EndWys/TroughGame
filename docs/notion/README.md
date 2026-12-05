# Notion and TroughGame

Notion holds the game specification and the task board. The feature workflow touches
it at exactly two points, each through its own subagent:

| Point | Skill | Subagent | Work |
| --- | --- | --- | --- |
| `requirements`, Notion sources selected | [notion-feature-requirements](../../.claude/skills/notion-feature-requirements/SKILL.md) | `notion-requirements` | read-only intake |
| `notion_finalization`, after whole-feature acceptance and an explicit "yes" | [notion-feature-finalization](../../.claude/skills/notion-feature-finalization/SKILL.md) | `notion-finalizer` | task/feature statuses and short accepted deltas |

The main agent never calls Notion MCP (`notion-guard` enforces it). Resume, planning,
implementation, review, tests, bugfixes and retrospectives never call Notion; workflow
progress is never published. A separate explicit Notion request from the developer is
a separate task and does not widen these two points. Local architecture, code and
asset standards keep authority over anything a Notion page says.

## Connection

Notion is reached through the remote MCP server `https://mcp.notion.com/mcp`, added once
per developer at user scope:

```powershell
claude mcp add --transport http notion https://mcp.notion.com/mcp --scope user
```

Then sign in through `/mcp` (OAuth). The inline `mcpServers` entry in the Notion agents'
frontmatter alone gave the agents no `mcp__notion__*` tools (checked 2026-12-04). The
user-scope server also exposes Notion tools to the main session; in this repository
`notion-guard` denies them there and limits `notion-requirements` to search and fetch.

## Worker References

- [Notion MCP procedure](mcp-procedure.md): reading, verified writes, recovery.
- [Static project IDs](project.json), verified live only as needed.
- The live [project documentation standard](https://app.notion.com/p/3f7ad1247d5881409ce4f30510f6a1b0)
  governs Notion content language, structure and presentation; it does not authorize
  extra operations.

The retired 2026-10-12 integration and its documents are in Git history only.

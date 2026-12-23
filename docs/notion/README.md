# Notion and TroughGame

Notion holds the game specification and the task board. The feature workflow touches
it at exactly three points, each through a Notion subagent:

| Point | Skill | Subagent | Work |
| --- | --- | --- | --- |
| `requirements`, Notion sources selected | [notion-feature-requirements](../../.claude/skills/notion-feature-requirements/SKILL.md) | `notion-requirements` | read-only intake |
| once before the final developer playtest, requirements with a Notion source | [Source Recheck](../../.claude/skills/unity-feature-acceptance-v2/SKILL.md#source-recheck) | `notion-requirements` | read-only comparison with the accepted requirements |
| `notion_finalization`, after whole-feature acceptance and an explicit "yes" | [notion-feature-finalization](../../.claude/skills/notion-feature-finalization/SKILL.md) | `notion-finalizer` | task/feature statuses and short accepted deltas |

During the feature workflow the main agent does not call Notion MCP. Resume, planning,
implementation, review, tests, bugfixes and retrospectives never call Notion; workflow
progress is never published. A separate explicit Notion request from the developer is
a separate task and does not widen these three points. Local architecture, code and
asset standards keep authority over anything a Notion page says.

## Game-Design Documentation

Separate from the feature workflow, the developer starts
[notion-gd](../../.claude/skills/notion-gd/SKILL.md) (`/notion-gd`) for game-design
documentation work with the GD. The main session may call Notion there; large passes go
to the subagent `notion-gd`. The agent handles form and fact edits itself; content changes, approvals
and schema changes need the GD's decision. Every invocation starts with an automatic
quick fact sync of pages changed since the last sync (a full sync runs only on the GD's
command), and formatting adds references and schemes. Notion holds
only human-readable feature descriptions; development logs and implementation detail
stay in the repository ([Publication Boundary](../../.claude/skills/notion-gd/SKILL.md#publication-boundary)).
Why the process is built this way: [gd-process.md](proposals/gd-process.md). The live
documentation standard in Notion is authoritative.

## Connection

Notion is reached through the remote MCP server `https://mcp.notion.com/mcp`, added once
per developer at user scope:

```powershell
claude mcp add --transport http notion https://mcp.notion.com/mcp --scope user
```

Then sign in through `/mcp` (OAuth). The Notion agents get their `mcp__notion__*` tools
from this server through their `tools` list; they declare no server of their own. The
user-scope server also exposes Notion tools to the main session. In this repository
`notion-guard` allows the main session and `notion-gd` every Notion tool,
`notion-finalizer` only search, fetch, queries, page updates and async checks, `notion-requirements` search and
fetch, and other subagents none.

## Worker References

- [Notion MCP procedure](mcp-procedure.md): reading, verified writes, recovery.
- [Static project IDs](project.json), verified live only as needed.
- The live [project documentation standard](https://app.notion.com/p/3f7ad1247d5881409ce4f30510f6a1b0)
  governs Notion content language, structure and presentation; it does not authorize
  extra operations.

The retired 2026-10-12 integration and its documents are in Git history only.

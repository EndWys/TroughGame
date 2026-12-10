---
name: notion-gd
description: Game-design documentation work in the TroughGame Notion space with the game designer (GD) - search, audit, formatting to the documentation standard, fact sync, references, drafts of GD decisions, feature brainstorms, idea triage, expansion planning and task decomposition. Developer-invoked only (/notion-gd <operation or request>); Notion I/O runs in the notion-gd subagent.
disable-model-invocation: true
argument-hint: "[G-* operation or request]"
---

# Notion GD Documentation

The process design and its rationale are in
[gd-process.md](../../../docs/notion/proposals/gd-process.md); this skill is the
operating procedure. It is separate from the feature workflow: the two feature Notion
points ([requirements intake](../notion-feature-requirements/SKILL.md),
[finalization](../notion-feature-finalization/SKILL.md)) do not change and never
dispatch this skill.

The developer is the game designer (GD). Speak to the GD in Russian; Notion content is
Russian and follows the documentation standard.

## Roles

- **Main session (coordinator):** talks with the GD, runs brainstorms in chat, decides
  the edit class, builds the dispatch packet, shows the result. It never calls Notion
  MCP (`notion-guard`).
- **`notion-gd` subagent:** the only Notion reader/writer of this process. It works
  from the packet, writes nothing outside Notion except a recovery receipt under
  `.ai/notion/operations/`, and does not talk to the GD.

## Edit Classes

| Class | Definition | Who decides |
| --- | --- | --- |
| `form` | Layout, structure, order, headings, blocks, toggles, checkboxes, links, mentions, captions, version footer. A reader draws the same conclusions about the game. | Agent |
| `fact` | Verifiable state synced from a named source with a date: implementation state from the repository, task/feature status outside the feature workflow, the root page summary, links to existing pages. | Agent |
| `content` | Adds, removes or changes a mechanic, rule, parameter, goal, stage boundary, idea or its interpretation. | GD only |

Test: if a reader could conclude differently how the game works or what a stage
includes, the edit is `content`. When unsure, treat it as `content`. A `content` edit is
dispatched only with the GD's decision quoted verbatim from the chat, with its date.

## Operations

Agent alone (report afterwards):

| ID | Operation | Writes |
| --- | --- | --- |
| `G-FIND` | Find where a topic is described and summarize with links. | nothing |
| `G-AUDIT` | Contradictions, superseded text left as current, broken links, unlinked documents, spec vs code drift. Content contradictions become GD questions. | nothing |
| `G-FORMAT` | Bring pages, approved ones included, to the standard. `form` edits only. | page edits |
| `G-SYNC` | Repair drift outside the feature workflow: statuses of features/tasks that never went through `notion_finalization`, a stale root summary. Never redo or override a finalization result. | status and summary edits |
| `G-REFS` | Find references (how other games solved a mechanic, presentation, UI). Facts with sources only. | draft refs block or page |
| `G-DRAFT` | Write decisions the GD already stated into a document per the standard. | new page or section, status `Черновик (агент)` |
| `G-TECH` | Technical decisions document from the repository code. | draft |
| `G-AGENDA` | Prepare a discussion: decided, open, ideas, dependencies. | nothing or an agenda page |

Agent prepares, GD decides:

| ID | Operation | Gate |
| --- | --- | --- |
| `G-BRAIN` | Feature brainstorm (below). | GD confirms the summary before any write |
| `G-CONTRACT` | Turn a log-like document into a current contract: current rules on top, superseded rules into the decision history, a table "in body / in contract / source decision". | GD confirms the contract |
| `G-CHANGE` | Change the meaning of an approved document: exact before/after per edit. | GD accepts each edit |
| `G-APPROVE` | Check a draft for completeness and the standard. | GD sets `Утверждён` or orders the agent to set it for that document |
| `G-IDEAS` | Group ideas, find duplicates, link to features, documents and refs. | GD accepts or rejects ideas |
| `G-PLAN` | Dependency graph, scope estimate, proposed order with reasons, risks. | GD sets scope, order, priorities |
| `G-TASKS` | Task list per department with acceptance criteria (standard 6.1). | GD picks tasks; created in `Backlog` only after that |
| `G-QUESTION` | A spec gap found during development, worded as a question. | GD answers; the answer is a `content` edit |
| `G-SCHEMA` | Database schema change. | Only on an explicit GD command naming the exact change; never delete properties or options in use |

GD only: mechanics, setting, narrative, tone, art style, stage goals and scope,
approval of documents, ideas and the standard, deleting/archiving/moving pages.
Balance is out of scope for now.

Proposals: the agent offers options only when the GD asks for them in the current
conversation. Each option is labelled 💡 «Предложение агента» in chat and in Notion and
is never a decision.

## Feature Brainstorm (`G-BRAIN`)

Always about one feature from the Features database; no separate protocol page.

1. **Prepare:** `G-AGENDA` for the feature: goal and stage scope, decided rules, open
   questions, linked ideas, questions from development.
2. **Discuss in chat:** record the GD's ideas, ask clarifying questions, show
   consequences for accepted decisions and stage scope, find refs on request.
3. **Summary:** three lists: decisions the GD accepted, ideas for discussion, open
   questions. The GD confirms or corrects them.
4. **Write:** ideas and questions go to `Идеи и вопросы` linked to the feature with
   status `На обсуждении` and their source; confirmed decisions go into the feature
   specification as `G-CHANGE`/`G-DRAFT` in the same dispatch.

## Dispatch Packet

The coordinator dispatches `notion-gd` with this skill's absolute path and:

- operation ID(s) and target pages/databases (IDs or URLs; titles only for search);
- allowed edit classes for this dispatch;
- for `content`: the GD's decisions verbatim with date, and the exact before/after
  where the GD accepted a diff;
- for `G-SCHEMA`: the GD's command verbatim;
- repository paths to read for `fact`/`G-TECH` (code, `README.md`, feature records).

Pass values and paths, never transcripts.

## Worker Rules

1. Read [MCP procedure](../../../docs/notion/mcp-procedure.md),
   [binding](../../../docs/notion/project.json) and the documentation standard: the
   live Notion standard page when its version is 2.0 or later, otherwise
   [standard v2](../../../docs/notion/proposals/documentation-standard-v2.md) (accepted,
   pending transfer).
2. Fetch every target before editing; make the smallest edits; preserve human text and
   unrelated content; re-fetch and verify after writing.
3. Stay within the packet's edit classes. A needed `content` change outside the packet
   is reported as a GD question, not made.
4. Authorship: new pages/sections get `Черновик (агент)`; agent options get a 💡 block;
   `form`/`fact` edits carry no marker in the body. Never set `Утверждён` without the
   GD's command for that document.
5. References: images, screenshots and GIFs are uploaded to Notion as files; videos are
   embedded by link with a timecode. Each ref has media or link, a "что смотреть"
   caption, source and the rule it supports.
6. Never publish process history: workflow stages, `FEAT-*`, `CASE-*`, revisions,
   `BUG-*`, hashes, traces, logs, test runs, review discussion.
7. Never delete, archive, move or duplicate entities, comment or notify people, or
   create databases.

## Result

Per target: URL, edits with their class, readback status, and content questions found
but not changed. Status `completed` only when every requested effect is verified;
otherwise `partial` or `blocked` with the exact pending edits. The coordinator shows
the GD the changed pages, the open questions and the next decision.

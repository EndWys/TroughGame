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
| `form` | Layout, structure, order, headings, blocks, toggles, checkboxes, links, mentions, captions, version footer, removal of published process history and implementation detail (Publication Boundary), references and schemes that illustrate rules already in the page. A reader draws the same conclusions about the game. | Agent |
| `fact` | Verifiable state synced from Notion itself with a date: task/feature status the GD set or confirmed outside the feature workflow, the root page summary, counts, links and relations to existing pages, and a superseded rule replaced by a later GD decision that is already recorded in Notion with its date and leaves one reading. | Agent |
| `content` | Adds, removes or changes a mechanic, rule, parameter, goal, stage boundary, idea or its interpretation. | GD only |

Test: if a reader could conclude differently how the game works or what a stage
includes, the edit is `content`. When unsure, treat it as `content`. A `content` edit is
dispatched only with the GD's decision quoted verbatim from the chat, with its date.
A recorded later decision with two possible readings, or a rule found only inside
removed process history, is a GD question, not a `fact` edit.

## Publication Boundary

Notion holds feature descriptions a person reads and scans quickly: goals, rules,
parameters, scope, references, schemes, open questions, readiness with a date. Never in
Notion, and removed wherever found:

- development logs and process history: workflow stages, revisions, `FEAT-*`,
  `CASE-*`, `BUG-*`, `R*` IDs, approvals, review discussion, diagnostics, test runs and
  counts, hashes, trace paths, retrospectives;
- implementation specifications: class, file, method and network-code names, code
  paths, data formats. The technical decisions document states decisions in words at
  the architecture level, without code paths.

The repository (`.ai/features/`, `.ai/bugs/`, `docs/`) keeps that material.

Notion does not depend on repository branches or on the developer agent's feature
work. Page bodies never state implementation state (what code exists, what a branch
contains, what checks passed); progress shows only as the status of features and tasks,
set by `notion_finalization` or by the GD. The agent may read code and branches to
analyse a topic for the GD, never to write their state into Notion.

## Automatic Upkeep

The GD's standing order: the space stays current, readable and illustrated without
per-edit confirmation. The coordinator therefore:

1. Starts every `/notion-gd` invocation with a quick `G-SYNC` (below) in the same
   dispatch as the requested operation, without asking.
2. Runs a full `G-SYNC` only on a GD command or before a stage is closed.
3. Adds `G-REFS` to every `G-FORMAT` and `G-DRAFT` target that lacks the media minimum
   of the standard.
4. Reports what changed afterwards. Only `content` questions stop for the GD.

### Sync Levels

The watermark is the line «Сверено: <дата>» in the progress summary block of the root
page; every sync updates it last, after its edits succeed. Without the line, the quick
sync takes the root summary date as the watermark and adds the line.

| Level | Reads | Body fetches |
| --- | --- | --- |
| Quick (default) | `rows` queries of Tasks, Features, Documents and Ideas with only status, relation and `last_edited_time` properties; the root page. | Only pages edited in Notion after the watermark. |
| Full | Every page of the space. | All; split across 2–3 parallel workers by database, with disjoint page sets. |

`G-FORMAT` and `G-REFS` without an explicit target list cover only pages edited after
the watermark. Prefer `rows` mode over SQL (SQL has a shared workspace limit).

## Operations

Agent alone (report afterwards):

| ID | Operation | Writes |
| --- | --- | --- |
| `G-FIND` | Find where a topic is described and summarize with links. | nothing |
| `G-AUDIT` | Contradictions, superseded text left as current, broken links, unlinked documents, implementation-state statements in page bodies. Content contradictions become GD questions. | nothing |
| `G-FORMAT` | Bring pages, approved ones included, to the standard. `form` edits only, removal of published process history included. | page edits |
| `G-SYNC` | Quick at the start of every invocation, full on a GD command (Sync Levels). Page bodies, properties and relations against Notion sources: task board, recorded GD decisions, root summary and counts; removes implementation-state statements (Publication Boundary). Repairs drift outside the feature workflow; never redoes or overrides a finalization result. | `fact` edits with date and source, watermark |
| `G-REFS` | Find references for rules already in a page (how other games solved a mechanic, presentation, UI) and draw schemes of described phases, states and flows. Facts with sources only; a ref never adds a rule. | refs and schemes in the page |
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
- repository paths to read for `G-TECH` or for an analysis the GD asked for;
- for `G-SYNC`: the level (quick or full).

Pass values and paths, never transcripts.

## Worker Rules

1. Read [MCP procedure](../../../docs/notion/mcp-procedure.md),
   [binding](../../../docs/notion/project.json) and the live Notion documentation
   standard page (`standards[0]` in the binding, v2.0 or later).
2. Fetch every target once before editing; make the smallest edits, all replacements
   of one page in one `update_content` call; preserve human text and unrelated
   content. Re-fetch only after a structural edit (toggles, moved or wrapped blocks,
   `insert_content` of nested blocks, `replace_content`) or when the call returned a
   warning or an async task; an `update_content` or property update without warnings
   is verified by its result.
3. Stay within the packet's edit classes. A needed `content` change outside the packet
   is reported as a GD question, not made.
4. Authorship: new pages/sections get `Черновик (агент)`; agent options get a 💡 block;
   `form`/`fact` edits carry no marker in the body. Never set `Утверждён` without the
   GD's command for that document.
5. References: each ref has media or link, a "что смотреть" caption, source and the
   rule it supports, and stands next to that rule or in the collapsed «Референсы»
   section. Videos are embedded by link with a timecode. Images and GIFs are embedded
   from a stable public source URL (official site, store page, press kit, wiki) with
   the source in the caption; a file the GD provides is uploaded with
   `notion-create-file-upload`. Schemes are Mermaid code blocks built only from rules
   already in the page. Prefer fewer precise refs to many loose ones.
6. Apply the Publication Boundary on every page touched: remove process history and
   implementation detail; a rule that exists only inside the removed text becomes a
   GD question and the text stays until the GD answers.
7. Never delete, archive, move or duplicate entities, comment or notify people, or
   create databases.

## Result

Per target: URL, edits with their class, readback status, and content questions found
but not changed. Status `completed` only when every requested effect is verified;
otherwise `partial` or `blocked` with the exact pending edits. The coordinator shows
the GD the changed pages, the open questions and the next decision.

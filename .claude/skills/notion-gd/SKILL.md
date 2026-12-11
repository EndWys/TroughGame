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
  the edit class, builds the dispatch packet, shows the result. It may call Notion MCP
  directly for small edits and deletions. It uploads the GD's local files itself (the
  worker has no shell to send them) and passes the upload ID in the packet.
- **`notion-gd` subagent:** does large passes over the space. It works
  from the packet, writes nothing outside Notion except a recovery receipt under
  `.ai/notion/operations/`, and does not talk to the GD.

## Edit Classes

| Class | Definition | Who decides |
| --- | --- | --- |
| `form` | Layout, structure, order, headings, blocks, toggles, checkboxes, links, mentions, captions, version footer, removal of published process history and implementation detail (Publication Boundary), removal of history blocks and of duplicated text (Single Source), references and schemes that illustrate rules already in the page. A reader draws the same conclusions about the game. | Agent |
| `fact` | Verifiable state synced from Notion itself with a date: task/feature status the GD set or confirmed outside the feature workflow, links and relations to existing pages, and a superseded rule replaced by a later GD decision that is already recorded in Notion with its date and leaves one reading. | Agent |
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
  paths, data formats. Rows of category «Техника» state decisions in words at
  the architecture level, without code paths.

The repository (`.ai/features/`, `.ai/bugs/`, `docs/`) keeps that material.

Notion does not depend on repository branches or on the developer agent's feature
work. Page bodies never state implementation state (what code exists, what a branch
contains, what checks passed); progress shows only as the status of features and tasks,
set by `notion_finalization` or by the GD. The agent may read code and branches to
analyse a topic for the GD, never to write their state into Notion.

## Space Structure

The GD's target structure (2026-12-10). A page outside it needs the GD's decision.

| Page or database | Holds |
| --- | --- |
| Root page | Navigation only. |
| Concept doc | A short description of the game. |
| Development plan | The project stages. |
| «Идеи и решения» database | The library of ideas, open questions and decisions that features build on: one per row, `Состояние` «На обсуждении», «Принято» or «Отложено», `Категория` «Дизайн игры», «Визуал» or «Техника». An accepted row is a decision (for example Photon Fusion Host Mode, dark fantasy style). Large material is the body of its row. A rejected idea is deleted after the GD confirms. A decision that grows into a feature keeps its rules in the feature card and only a short linking row here. |
| Features database | One card per feature with its most detailed description; no separate specification page. Status `Статус`: «Запланирована» (ideas still to be written), «Готова к реализации» (full card and written tasks), «В работе» (being done or partly done), «Реализована». |
| Task board | Tasks and their states; the implementation tasks of a feature for each specialist. |

## Feature Status

| Status | Set when | Who sets it |
| --- | --- | --- |
| «Запланирована» | A new feature, or one that is still a sketch of ideas. | Agent, on card creation |
| «Готова к реализации» | The card has its full description with no blocking open question, and its tasks are written. | Agent checks and proposes; set after the GD's "yes" |
| «В работе» | A Dev or Art task of the feature is `In progress`, `Review` or `Done`. | `G-SYNC` (`fact`) |
| «Реализована» | The developer accepted the whole feature. | `notion_finalization`; outside the workflow, the GD |

The agent never lowers a status on its own: a status that contradicts the task board is
a GD question.

## Single Source

Each topic has one home page; a topic with its own feature page keeps its rules,
parameters and tasks there. Any other page that touches it carries at most a few words
on the connection and a mention link. The agent finds and removes duplicates itself in
every `G-FORMAT`, `G-SYNC` and `G-DRAFT` target. Text present only in the duplicate is
moved to the home page first; two copies that disagree are a GD question.

## No History In Pages

Pages show only what is current. No decision-history sections, no imported source text,
no historical snapshot pages: a superseded rule is replaced, and Notion version history
keeps the old text. The agent deletes fully historical or obsolete pages after the GD
confirms the list in chat and after it moved anything unique and still valid into its
home page.

Task pages follow the same boundary: no class, file or asset names and no description
of the code. Task state is only the board status. Established game and design terms in
English (combat, hitbox, hitstun and the like) stay as they are, even when code uses
the same word.

Dates never go into page titles; Documents use the `Дата` property.

## Automatic Upkeep

The GD's standing order: the space stays current, readable and illustrated without
per-edit confirmation. The coordinator therefore:

1. Starts every `/notion-gd` invocation with a quick `G-SYNC` (below) in the same
   dispatch as the requested operation, without asking.
2. Runs a full `G-SYNC` only on a GD command or before a stage is closed.
3. Adds `G-REFS` to every `G-FORMAT` and `G-DRAFT` target that lacks references or
   schemes the standard expects.
4. Reports what changed afterwards. Only `content` questions stop for the GD.

### Sync Levels

The watermark is the line «Сверено: <дата> <время> UTC» on the root page. It holds the
time the sync started (the coordinator passes it in the packet) and every sync writes it
last, after its edits succeed. Without the line, the quick sync reads every page once and
adds it.

| Level | Reads | Body fetches |
| --- | --- | --- |
| Quick (default) | `rows` queries of Tasks, Features, Documents and Ideas with only status, relation and `Изменено` (last edited time) properties; the root page. | Only pages edited in Notion after the watermark. |
| Full | Every page of the space. | All; split across 2–3 parallel workers by database, with disjoint page sets. |

`G-FORMAT` and `G-REFS` without an explicit target list cover only pages edited after
the watermark. Prefer `rows` mode over SQL (SQL has a shared workspace limit). `Изменено` is the
last-edited property of all four databases: compare it with the watermark and report every
row edited after it. When a query is refused for the usage limit, read the database
through its saved view, which returns the same properties.

## Operations

Agent alone (report afterwards):

| ID | Operation | Writes |
| --- | --- | --- |
| `G-FIND` | Find where a topic is described and summarize with links. | nothing |
| `G-AUDIT` | Contradictions, superseded text left as current, broken links, unlinked documents, implementation-state statements in page bodies. Content contradictions become GD questions. | nothing |
| `G-FORMAT` | Bring pages, approved ones included, to the standard. `form` edits only, removal of published process history included. | page edits |
| `G-SYNC` | Quick at the start of every invocation, full on a GD command (Sync Levels). Page bodies, properties and relations against Notion sources: task board, feature statuses (Feature Status), recorded GD decisions; removes implementation-state statements (Publication Boundary). Repairs drift outside the feature workflow; never redoes or overrides a finalization result. | `fact` edits with date and source, watermark |
| `G-REFS` | Find references for rules already in a page (how other games solved a mechanic, presentation, UI) and draw schemes of described phases, states and flows. Facts with sources only; a ref never adds a rule. | refs and schemes in the page |
| `G-DRAFT` | Write decisions the GD already stated into a document per the standard. | new page or section, status `Черновик (агент)` |
| `G-TECH` | «Техника» rows in «Идеи и решения» from the repository code. | rows «На обсуждении» |
| `G-AGENDA` | Prepare a discussion: decided, open, ideas, dependencies. | nothing or an agenda page |

Agent prepares, GD decides:

| ID | Operation | Gate |
| --- | --- | --- |
| `G-BRAIN` | Feature brainstorm (below). | GD confirms the summary before any write |
| `G-CONTRACT` | Turn a log-like document into a current contract: current rules on top, superseded rules removed, a table "in body / in contract / source decision". | GD confirms the contract |
| `G-CHANGE` | Change the meaning of an approved document: exact before/after per edit. | GD accepts each edit |
| `G-APPROVE` | Check a draft for completeness and the standard. | GD sets `Утверждён` or orders the agent to set it for that document |
| `G-IDEAS` | Group ideas, find duplicates, link to features, documents and refs. | GD accepts, postpones or rejects ideas |
| `G-PLAN` | Dependency graph, scope estimate, proposed order with reasons, risks. | GD sets scope, order, priorities |
| `G-TASKS` | Task list per department with acceptance criteria (standard 8.4 and 8.8). | GD picks tasks; created in `Backlog` only after that |
| `G-QUESTION` | A spec gap found during development, worded as a question. | GD answers; the answer is a `content` edit |
| `G-SCHEMA` | Database schema change. | Only on an explicit GD command naming the exact change; never delete properties or options in use |

GD only: mechanics, setting, narrative, tone, art style, stage goals and scope,
approval of documents, ideas and the standard, the decision to delete or move pages (the agent carries it out).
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
4. **Write:** ideas and questions go to «Идеи и решения» linked to the feature with
   `Состояние` «На обсуждении» and their source; confirmed decisions go into the feature
   card as `G-CHANGE`/`G-DRAFT` in the same dispatch.

## Dispatch Packet

The coordinator dispatches `notion-gd` with this skill's absolute path and:

- operation ID(s) and target pages/databases (IDs or URLs; titles only for search);
- allowed edit classes for this dispatch;
- for `content`: the GD's decisions verbatim with date, and the exact before/after
  where the GD accepted a diff;
- for `G-SCHEMA`: the GD's command verbatim;
- repository paths to read for `G-TECH` or for an analysis the GD asked for;
- for `G-SYNC`: the level (quick or full) and the current UTC time for the watermark.

Pass values and paths, never transcripts.

## Worker Rules

1. Read [MCP procedure](../../../docs/notion/mcp-procedure.md),
   [binding](../../../docs/notion/project.json) and the live Notion documentation
   standard page (`standards[0]` in the binding; the live version is authoritative).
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
5. References are media only: an image, GIF or video that shows the mechanic, with a
   one-line caption saying what to take from it, visible next to the rule. Articles and
   wiki pages are never references; a feature card lists them in the collapsed
   «Источники» block at its end, and task cards carry no sources. Without suitable media
   add no reference and report the gap to the GD. The agent cannot watch video: a video
   or GIF it picked is marked «проверить» until the GD has seen it. Images and GIFs come
   from a stable public source URL; a file the GD provides is uploaded by the coordinator
   and placed by the ID in the packet. Schemes are SVG images, never code blocks (Mermaid
   shows its source): upload the SVG text with `notion-create-attachment` and place it as
   an image block with a short caption. Dark background `#1f1f1f`, boxes `#2b2b2b` with
   `#9a9a9a` border, text `#f0f0f0` 16px, arrows `#bbbbbb`, no overlaps, width about
   1200. Build schemes only from rules already in the page. Which block fits which
   content is defined by the documentation standard.
6. Apply the Publication Boundary on every page touched: remove process history,
   implementation detail, history blocks, imported source text and duplicates. Before
   removing, compare with the home page: a current rule found only in the removed text
   is moved there first when a recorded GD decision leaves one reading; otherwise it
   becomes a GD question and the text stays until the GD answers.
7. Delete or move pages and databases only when the packet quotes the GD's
   confirmation of that list. Comment or notify people only on a GD command.

## Result

Per target: URL, edits with their class, readback status, and content questions found
but not changed. Status `completed` only when every requested effect is verified;
otherwise `partial` or `blocked` with the exact pending edits. The coordinator shows
the GD the changed pages, the open questions and the next decision.

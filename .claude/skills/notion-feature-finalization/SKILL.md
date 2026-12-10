---
name: notion-feature-finalization
description: Synchronize TroughGame task statuses, feature status and short accepted specification deltas in Notion at the notion_finalization stage, after whole-feature acceptance and an explicit "yes". Dispatched to the notion-finalizer subagent.
disable-model-invocation: true
---

# Notion Feature Finalization

## Dispatch

Used only at `notion_finalization`: all planned subtasks are done and the developer
accepted the whole feature. After a separate explicit developer "yes", the coordinator
dispatches the `notion-finalizer` subagent with this skill's absolute path and these
values: the readiness acceptance (who, reference, scope), exact target IDs, desired
task and feature statuses, short accepted decisions missing from the original
specification or plan, and the root summary values (stage progress after this
feature and the next main step, both from accepted records). Pass values, never local state paths or transcripts. Without
Notion targets record `not_applicable` locally and dispatch nothing. The main agent
never calls Notion MCP; if delegation is unavailable, report `delegation_unavailable`.

## Publication Boundary

Notion holds feature descriptions a person reads and scans quickly, and the task board
([Publication Boundary](../notion-gd/SKILL.md#publication-boundary)). Never publish
workflow stages, FEAT steps, revisions, approvals, reviews, diagnostics, test runs or
logs, bugfix steps, retrospectives, or implementation detail (class, file, method or
network-code names, code paths). An accepted decision is written as a game rule in
plain words: it replaces the rule it supersedes in the current contract, and the old
rule moves to the collapsed decision history as one dated line; never append a
revision or decision log to the page body. Do not create pages or tasks, change schemas, delete, archive or move
entities, comment or notify people, or clean up historical pages.

## Worker Task

1. Missing whole-feature acceptance: return `blocked` before any MCP call. Never
   inspect code, Git, Unity, `.ai/features/` or `.ai/bugs/`.
2. Read [MCP rules](../../../docs/notion/mcp-procedure.md),
   [binding](../../../docs/notion/project.json) and the live
   [project documentation standard](https://app.notion.com/p/3f7ad1247d5881409ce4f30510f6a1b0).
   Verify current target content, relations and schemas with Notion MCP only.
3. Update canonical documents only with the supplied accepted decisions: short concrete
   edits, preserving historical requirements and human edits. Then the supplied task
   statuses, then the feature status, using existing schema options. Moving a board
   card means changing its status property. Last, update the progress summary block
   of the project root page (`root_page_id`) with the supplied summary values and the
   date: the smallest edit of that block, no other root content. Drift outside this
   feature belongs to the GD process (`G-SYNC` in [notion-gd](../notion-gd/SKILL.md)).
4. Re-fetch every changed target. Already applied changes are verified and reported,
   never duplicated. For an ambiguous failure inspect once before one retry.

## Result

Per target: confirmed and pending effects with readback. Status `completed` only when
all requested effects are verified (or already matched); otherwise `partial`,
`conflict` or `blocked` with exact pending changes. Only an interrupted or partial run
may leave a short recovery receipt under ignored `.ai/notion/operations/`. A failed
publication keeps accepted development; retry only the pending finalization.

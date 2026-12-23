---
name: notion-feature-requirements
description: Read-only intake of TroughGame feature requirements from Notion pages the developer selected, at the feature requirements stage and once more for the Source Recheck before the final developer playtest. Dispatched to the notion-requirements subagent.
disable-model-invocation: true
---

# Notion Feature Requirements

## Dispatch

Used at `requirements` when the developer selected Notion sources or asked for a
new intake, and once more for the
[Source Recheck](../unity-feature-acceptance-v2/SKILL.md#source-recheck) of the same sources. The requirements stage
(for the recheck, the coordinator) dispatches the `notion-requirements` subagent with
this skill's absolute path, the repository root, the selected feature/source IDs, URLs
or page titles and the specific questions. The main agent never calls Notion MCP; if
delegation is unavailable, report `delegation_unavailable`.

## Worker Task

1. Read [MCP rules](../../../docs/notion/mcp-procedure.md),
   [project binding](../../../docs/notion/project.json) and the live
   [project documentation standard](https://app.notion.com/p/3f7ad1247d5881409ce4f30510f6a1b0).
   Use Notion MCP only. Resolve the exact sources and their linked pages,
   plans, decisions and tasks; stay within the selected feature. Resolve a page title
   through bounded project search; with several candidates, return their URLs for the
   developer to choose instead of guessing.
2. Collect goal, explicit requirements, exclusions, dependencies, accepted decisions,
   task IDs and observable acceptance criteria, citing source URL/section for each.
   Label proposed criteria and missing or conflicting information. Page statuses do
   not establish developer approval. A feature card is an accepted design source only
   with feature status «Готова к реализации», «В работе» or «Реализована»; a
   «Запланирована» card is a draft. Documents with `Статус документа`
   `Черновик (агент)` or `На ревью ГД`, «Идеи и решения» rows `На обсуждении` or `Отложено` (rows `Принято` are accepted
   decisions) and 💡 «Предложение
   агента» blocks are not accepted requirements: label them as such.
3. Never open `.ai/features/`, `.ai/bugs/`, code, Git or Unity; never write to Notion,
   claim tasks or change statuses; do not ask the developer.

## Result

One concise packet: sources, requirements and criteria, blocking questions. Status
`completed` only for a usable source-backed packet; otherwise `blocked` with the exact
missing source, access or question. The local requirements accepted by the developer
then own the contract; resume and later stages reuse it without Notion, except the Source Recheck.

# Notion MCP Procedure

## Purpose

Define read and verified-write procedures for separate Notion workers. Discover
actual tools from the current connection; do not copy an API manual or assume another
installation's capabilities. Use Notion MCP exclusively, not browser automation,
web search or a separate HTTP client for Notion content. Apply these rules only within
the [permitted Notion operations](README.md): the feature operations listed there
and the `notion-gd` process.

## Reading and Preparation

Use Notion search for **every content search**. Fetch content/schema by exact supplied/
resolved IDs. Prefer relation IDs/saved views for bounded selection; check pagination/
completeness. Fetch `collection://` schemas; distinguish database/source/view IDs.
Task `Статус` was observed as `select`, not `status`. Actual schema controls query
fields, not assumed SQL names. Do not expand to unrelated projects/services for missing
requirements.
Before content edits read `notion://docs/enhanced-markdown-spec` through Notion fetch/
resource reader, never web tools. Use native mentions for pages/databases/people/dates;
preserve icons, exact child tags, existing style. `<page>`/`<database>` tags can move
entities; mentions reference them. Table cells contain rich text; indentation affects
nested blocks.

## Writing and Verification

Fetch targets once before edits. Prefer smallest unique `update_content` replacements,
all replacements of one page in one call; `insert_content` adds blocks at a position.
Preserve unrelated content. Re-fetch only after structural edits (toggles, moved or
wrapped blocks, nested inserts, `replace_content`), warnings or async results; an
`update_content` or property update that returned no warning is verified by its
result. A skill may require a full readback for its own targets. Report warnings/
truncation/unknown blocks. Do not bypass child-deletion protection; routine publication never
removes/archives/moves entities.
For asynchronous writes retain operation/task ID and await final outcome before
readback. Accepted request is not completed publication. On timeout/ambiguous failure
fetch the target and compare the requested delta with current content/properties.
Reconcile once, then return `partial`/`blocked` if uncertainty remains. Skip already
applied edits. The feature operations never create pages or tasks; `notion-gd` creates
them within its gates. No operation appends audit markers.

## Limits and Recovery

Auth failure stops live operations until the connection changes. Distinguish auth,
page permission, unsupported capability, quota, missing content, schema mismatch.
When advanced analysis is unavailable, use bounded row/view queries only if they
preserve scope/completeness; otherwise report the limit. If MCP requires its access/
upgrade card, follow returned tool instructions and include its recovery link in
caller handoff.

## Related Documents

- [Notion and TroughGame](README.md): the two operations and the publication boundary.

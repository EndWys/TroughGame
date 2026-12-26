# Common Stage Rules

Every stage skill of the feature workflow (requirements, planning, architecture,
implementation, review, verification, acceptance, retrospective) and the rework skill
follow these rules. A stage skill states only what differs from them. Project-wide
rules (Git, push/PR, Notion, Editor, checks) stay in `AGENTS.md`.

## Entry and Ownership

- A stage runs when the coordinator dispatches it with permission to enter, or when the
  developer directly asks for that skill. Without a feature or subtask ID, resolve the
  ID with the developer before choosing a destination.
- Missing accepted input or an unresolved material choice: report the exact gap and
  return `blocked`; do not guess, choose another task or rewrite an earlier document.
- The coordinator alone writes `state.yaml`, `state-closed.yaml`, `decisions.md` and `process-history.md`,
  selects tasks and starts stages. A stage returns its result and never starts,
  prescribes or skips another stage. A change to accepted requirements, scope,
  ownership or contracts goes back to the coordinator for a developer decision.

## Documents

- A stage edits only the document it owns, from its template, replacing template
  instructions and omitting empty optional sections.
- On feedback, edit the same document in place: no numbered revisions, alternative
  files or change reports. A revision keeps stable IDs and the prior acceptance basis
  and shows the material delta. An unchanged accepted document needs no new approval.
- Tool evidence goes to ignored `.ai/evidence/`.

## Default Prohibitions

Unless the stage skill explicitly names it, a stage does not: edit code, assets,
scenes or settings; run tests, builds or experiments; control the Editor (read-only
Unity CLI inspection for research is allowed); commit or mutate Git; dispatch
subagents; call Notion; invoke `unity-bugfix`; create reports, journals or templates.

## Response

Every stage answers the same way; its Response Standard names only its own content.

1. **Result** in one or two sentences.
2. **The stage's items**, in their order. "Full answer adds" marks the items of the long form.
3. **Open:** blocking questions, risks, what is not done or not verified; only if any.
4. **Decision:** the one decision requested from the developer, usually to accept the shown
   result. In Automatic there is none before `manual_check`, unless the stage stops.

| When | Length |
| --- | --- |
| Class S; Automatic before `manual_check`, any class | without the "Full answer adds" items, a few lines each |
| Manual, and Automatic from `manual_check` on: class M | the full answer, short entries |
| Manual, and Automatic from `manual_check` on: class L, XL | the full answer |

- The complete result is in chat; a file link only supplements it. Documents stay complete
  whatever the length of the answer. Omit empty sections and tables.
- Planned checks are described as planned, never as passed; proposed entities and
  pseudocode are labeled as proposed. No reminders about later stages.
- Language and form follow the output style [`trough-plain`](../../output-styles/trough-plain.md).

## Statuses and Acceptance

- `blocked`: missing material input or an open choice that changes behavior.
- `waiting_for_approval`: a complete proposal awaiting the developer.
- `agent_passed`: an agent self-check or independent agent check passed; never
  developer acceptance.
- Acceptance is the developer's explicit decision on the exact content shown. Silence,
  passing checks, document status and agent recommendations are not acceptance, and
  acceptance of a result is not permission to enter the next stage.

## Automatic Mode

With `mode: automatic` a document stage writes its document, self-checks it against
the `RQ-*`/`AC-*` it covers, the accepted plan and the `docs/` standards, and returns
`agent_passed` with a short coverage note instead of waiting. It returns `blocked` only
for a coordinator mandatory stop or an open choice that changes behavior, ownership,
network authority or contracts. Stage-specific exceptions are listed in the stage.

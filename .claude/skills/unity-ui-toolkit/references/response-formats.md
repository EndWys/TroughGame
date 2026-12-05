# UI Content Forms

These tables are the UI-specific content of the host stage results (architecture,
prototype, review and verification). The host stage's Response Standard and the
project output style define order and form. Omit inapplicable tables; use verified
names; show the proposal in chat, not only as a link.

## Analysis

| Region / Behavior | Source / Observed Fact | Inference / Open Decision | Existing Counterpart |
| --- | --- | --- | --- |
| Actual region/state | Mockup/code/runtime evidence | Reason and confidence | View/template/service/resource path |

Describe the intended behavior, design/source dimensions, relevant states and
actual host. For a defect, show the relevant expected and actual evidence.

## Consolidated Architecture and Resources

Show an indented proposed hierarchy with meaningful element names, template reuse,
viewport/row/overlay boundaries and binding points before implementation.

| File / Type / Element | Reuse / Create / Change | Responsibility / Exact API | Owner / Lifetime |
| --- | --- | --- | --- |
| Concrete proposed name/path | Action | Observable role and changed signatures | Construction/release point |

| Element / Target Property | Presentation Property / Action / View Contract | Mode / Trigger / Synchronization | Validation / Effect |
| --- | --- | --- | --- |
| Actual UXML name/property | Exact ViewModel or Presenter/View member | ToTarget / TwoWay / input event / explicit View update | Domain authority, busy/error/cancel |

| Resource / Purpose / Owner | Searched Locations / Found Path | Fit / Import / Size / States | Proposed Decision |
| --- | --- | --- | --- |
| Sprite/font/icon and owning scope | Feature and root CommonUI locations actually inspected | Reuse evidence or mismatch | Reuse / supplied / missing / root promotion / generated placeholder |

Explain the selected pattern and actual execution chain, DI/factory ownership, hide/close policy,
panel/scaling/adaptive choices, dynamic collection strategy and planned checks.
Present meaningful options only.

Only when proposing MVP, add this comparison and the exact View interface and
Presenter signatures to the existing architecture inventory:

| Proposed Pattern | Compact MVVM Alternative | Concrete Benefit / Cost | State / Action Owner and Check |
| --- | --- | --- | --- |
| MVP for the actual unit | Specific properties/actions and synchronization | Reduced code/coordination or clearer interaction, with tradeoffs | Exact Presenter/View responsibilities and observable verification |

Do not require this comparison for an ordinary MVVM window.

## Visual Prototype

Show source and actual render evidence where available, with resolution/panel/data
context. Name mock behavior and remaining functional work.

| Region / State | Target | Actual Result / Difference | Correction / Decision |
| --- | --- | --- | --- |
| Actual region | Approved design | Screenshot/evidence or not rendered | Exact adjustment or accepted deviation |

List used/generated resources and placeholders still requiring replacement. Name the
binding, command and lifecycle work that follows; do not claim complete behavior.

## Implementation, Review and Verification

| Files / Types / Assets | Exact Change | Resulting Behavior / Architecture |
| --- | --- | --- |
| Complete relevant changed set | Members/bindings/styles/references | Observable effect and ownership |

| Criterion / Scenario | Resolution / Data / Input / Lifecycle | Actual Result / Evidence | Limit / Next Action |
| --- | --- | --- | --- |
| Approved visual/functional AC or original bug | Executed setup | Passed / failed / not tested + evidence | Remaining check/correction |

Explain binding/input execution, cleanup, navigation and list behavior where
changed; report audit findings and unresolved limits.

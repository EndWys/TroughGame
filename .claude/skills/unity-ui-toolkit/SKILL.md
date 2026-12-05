---
name: unity-ui-toolkit
description: Design, implement, bind and verify TroughGame runtime UI Toolkit screens, popups and reusable widgets with MVVM by default and scoped, approved MVP alternatives. Use for new UI and UI layout, input, binding or collection defects, including work inside the feature or bugfix workflow. Exclude uGUI, IMGUI and unrelated gameplay changes.
---

# Unity UI Toolkit Development

## Scope

UI technical work from design analysis to functional verification: reproduce the
approved design with adaptive layout, reusable resources, MVVM by default, data binding
and input. The skill specializes the host process (a feature subtask, a manually
started bugfix or a direct developer request); it creates no state, approvals, commits
or Notion calls of its own and dispatches no agent. Host stages, gates, modes and
invocation rules come from [AGENTS.md](../../../AGENTS.md) and the host skill. UI
defects are corrections in the current host scope; they never start `unity-bugfix`.

## Documents

[UI_TOOLKIT_STANDARD.md](../../../docs/UI_TOOLKIT_STANDARD.md) owns runtime UI
architecture; architecture and naming standards apply as usual. Read the installed
`unity:using-unity` sub-skill `create-ui` (UI Toolkit part) for UITK operations and
`unity-cli` before Editor operations; verify APIs against the project's Unity version.
Local standards and developer decisions win over generic plugin examples: this skill
includes functional logic and binding, and runtime geometry/style updates allowed by the
UI standard are fine.

| When to read | Reference |
| --- | --- |
| Design analysis, hierarchy, existing assets, prototype resources | [design-and-resources.md](references/design-and-resources.md) |
| Panel scaling, aspect ratios, adaptive layout | [responsive-layout.md](references/responsive-layout.md) |
| Pattern selection, ViewModel/Presenter, commands, DI and lifecycle | [mvvm-and-binding.md](references/mvvm-and-binding.md) |
| Scrolls, variable rows, virtualization, recycling | [dynamic-collections.md](references/dynamic-collections.md) |
| UI content of architecture, prototype and verification results | [response-formats.md](references/response-formats.md) |
| Implementation audit, visual and functional checks | [validation.md](references/validation.md) |

## Inputs and Ownership

Inspect the supplied design, actual views and base classes, definitions, catalogs,
UIDocument/PanelSettings, domain contracts and owning resources. Use the Template
ScreenNavigation/Popup infrastructure when it applies. Place types in the actual owning
context or feature (flat namespaces, `.meta` preserved, no `.asmdef`, Shared stays
.NET-only); do not migrate unrelated UI. Common UI assets use the root
`Assets/ProjectCore/Assets` layout from CONVENTIONS; another concrete context's UI assets
need an approved promotion before reuse.

MVP is an architecture choice, not an alternative used by habit: show its concrete
benefit against a compact MVVM alternative. One presentation owner per unit; manual
callbacks alone do not require MVP; decorative or stateless elements need no ViewModel
or Presenter.

## Phases in the Host Stages

| Phase | Host stage | Deliverable |
| --- | --- | --- |
| Analyze | requirements / planning research | design facts and inferences, existing implementation, behavior and states, reusable resources |
| Plan | subtask `architecture.md` | hierarchy, exact files and types, pattern and contracts, lifetime, resource inventory, resolution/check matrix; an MVP choice is accepted in the same architecture |
| Visual prototype | implementation | approved structure, styles and resources with preview data and render evidence; mock actions are not presented as working behavior |
| Functional implementation | implementation | binding, input and commands, dynamic content, lifecycle, navigation, service integration |
| Verification | review / verification | exact changes, visual and functional results, remaining limits |

- Manual: the developer accepts the visual prototype before full functional wiring; this
  acceptance covers only that prototype revision, never the subtask diff.
- Automatic: the prototype does not stop the run; compare it with the design source by
  render evidence, record the differences, and add the prototype to the developer cases
  as `pending_developer`. Agent render checks are `agent_passed`, never developer visual
  acceptance. UI without a design source is a mandatory stop.
- Targeted edits and defects skip unaffected phases with a stated reason; no forced
  redesign or MVVM migration.
- A change of behavior, owner, contracts, layout policy or resources goes back to the
  host's architecture acceptance. Keep proposals and decisions in the host artifact;
  temporary screenshots and logs go to ignored `.ai/evidence/`, linked, not embedded.

UI work is complete when the approved visual and behavior criteria are covered,
resources are final or accepted placeholders, and the result is returned to the host.

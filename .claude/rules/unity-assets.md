---
paths:
  - "Assets/**"
---

# Unity Assets

- Preserve Unity GUIDs. Keep every `.meta` file with its asset on create, move, rename
  and delete; use `git mv` for both. Never hand-write or regenerate `.meta` files.
- Do not edit `.unity`, `.prefab` or other serialized YAML assets as text. Change scenes
  and prefabs through the Unity Editor (Unity CLI) or ask the developer.
- Do not add `.asmdef` files. Do not move `Assets/ProjectCore/Resources/ProjectContext.prefab`.
- Do not delete assets this task did not create without developer approval.
- Standards: [Architecture](../../docs/ARCHITECTURE_RULES.md),
  [Conventions](../../docs/CONVENTIONS.md),
  [Scene hierarchy](../../docs/SCENE_HIERARCHY_STANDARD.md),
  [Runtime UI](../../docs/UI_TOOLKIT_STANDARD.md). Read only the relevant sections.

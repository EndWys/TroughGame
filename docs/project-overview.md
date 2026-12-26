# TroughGame: Project Overview

A multiplayer game about dungeons, currently developed through the TechnicalPrototype
gameplay context. This page helps to find code and documents; checked against the code on
2026-12-25. Current code wins over it. Policy belongs to [ARCHITECTURE_RULES.md](ARCHITECTURE_RULES.md),
[CONVENTIONS.md](CONVENTIONS.md) and the other standards in [the documentation index](README.md).

Product documents are under `docs/Project docs/`; read the one the developer selects for a
feature. Their presence alone approves no feature and resolves no product decision.

## Technology

| Concern | Technology | Version source |
| --- | --- | --- |
| Editor | Unity 6 | `ProjectSettings/ProjectVersion.txt` |
| DI | Zenject, context installers | in the project |
| Networking | Photon Fusion 2.0.9; [standard](NETWORK_STANDARD.md), [skill](../.claude/skills/unity-networking/SKILL.md) | `Assets/ThirdParty/Photon/Fusion` |
| Async, rendering, input | UniTask, URP, Input System | `Packages/manifest.json` |
| Runtime UI | UI Toolkit with Template ScreenNavigation and Popup; [standard](UI_TOOLKIT_STANDARD.md), [skill](../.claude/skills/unity-ui-toolkit/SKILL.md) | the Editor |
| Editor automation | `com.unity.pipeline` and the installed Unity CLI | `Packages/manifest.json` |
| Tests | Unity Test Framework | `Packages/manifest.json` |

## Contexts

Paths are relative to `Assets/ProjectCore/Contexts/<context>/`.

| Context | Role and entry | Features |
| --- | --- | --- |
| Template | Reusable features and the feature framework in `Scripts/Initialization/` (`BaseFeature`, `BaseFeatureInstaller`, `FeatureInitializationFlow`) | see [Reusable Capabilities](#reusable-capabilities) |
| Project | Persistent services; `Scripts/Init/ProjectContextInstaller.cs` registers Template features. Catalog instances: `Assets/Catalogs` | none of its own |
| Preloader | Startup; `Scripts/Init/PreloaderContextInstaller.cs`, `Assets/Scenes/Scene_Preloader.unity` | ApplicationInitialization (`ApplicationEntryPoint`) |
| GameCore | Shared gameplay foundations; `Scripts/Init/GameCoreFeatureGroup.cs` | NetworkEntities, CameraTarget, MovementSimulation, Movement, Combat; Input is registered by the gameplay installer |
| TechnicalPrototype | Current gameplay; `Scripts/Init/TechnicalPrototypeContextInstaller.cs`, `Assets/Scenes/Scene_TechnicalPrototype.unity` | NetworkSession, Player, Enemy, Match, LocalCamera |
| Prototype | Legacy experiments outside the supported scene flow; not a place for new work | Player, Prototype |

`Assets/ProjectCore/Shared/` holds .NET-only primitives. The persistent Zenject prefab is
`Assets/ProjectCore/Resources/ProjectContext.prefab`. `Player` and `Enemy` of
TechnicalPrototype are the reference network entities.

## Startup

`ProjectContext -> Scene_Preloader -> gameplay scene`. `ApplicationEntryPoint` is the only
startup callback; later scenes load through `ISceneFlowService` and `IGameSceneLifecycle`.
The full order: [Initialization Flow](ARCHITECTURE_RULES.md#initialization-flow).

## Reusable Capabilities

Before adding a new implementation check the Template features: AppTime, Cheat,
CommandLine, DebugConsole, DebugTools, DebugVisualization, LoadingScreen, LocalConfig,
LocalSave, Logging, ObjectFactory, Popup, SceneFlow, SceneLoadingScreenBridge and
ScreenNavigation. Guides, where they exist, are in
[the documentation index](README.md#capability-guides).
`ObjectFactoryFeature` installs the context-local `IClassFactory`; objects created at
runtime with injected dependencies use the factory of their context.

## Tests

The Editor and Play test assemblies are in `Template/Tests/`; GameCore (Editor) and
TechnicalPrototype (Editor and Play) join them through `.asmref`. New fixtures go to the
owning context's `Tests/Editor` or `Tests/Play`. Rules: [Tests](ARCHITECTURE_RULES.md#tests).

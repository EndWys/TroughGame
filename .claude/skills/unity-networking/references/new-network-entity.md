# New Network Entity

Applies to any gameplay context. Current reference implementations, in the
TechnicalPrototype test-ground context: `Enemy` (AI-driven, no input authority)
and `Player` (input authority, predicted). Folders and suffixes follow CONVENTIONS;
the entity lives in the feature that owns it.

## Parts

| Part | Example (Enemy) | Place |
| --- | --- | --- |
| Entity type code | `NetworkEntityType.Enemy = 2`, `EnemyNetworkEntityConstants.Enemy` | GameCore enum + `NetworkEntityIdValidation.IsSupportedType` (never renumber); feature `Static/Constants` |
| Root | `EnemyNetworkEntityComponent : BaseNetworkEntityRoot` | `Scripts/Components` |
| Child components | `EnemyInputSourceComponent`, state machines, `TransformMovementBodyComponent` | `Scripts/Components`, each `INetworkEntityComponent` |
| Installer | `EnemyNetworkEntityInstaller : BaseNetworkEntityInstaller<EnemyNetworkEntityComponent>` on the prefab's `GameObjectContext` | `Scripts/Init` |
| Spawn payload | `PlayerSpawnPayload : INetworkEntitySpawnPayload` (readonly struct) | `Scripts/DataHolders/Payloads` |
| Factory | `EnemyNetworkEntityFactory : BaseNetworkEntityFactory<TPayload>` | `Scripts/Managers/Factories`, bound in the feature: `BindAsSingle<INetworkEntityFactory, EnemyNetworkEntityFactory>()` |
| Spawner caller | `EnemySpawnComponent`, `PlayerSpawnComponent` (`BaseNetworkCallbacksBehaviour`) | scene component; acts only when `HasStateAuthority` |
| Prefab | `Prefab_Enemy_NetworkEntity.prefab` | feature `Assets/Prefabs`; `NetworkObject`, label `FusionPrefab`, `NetworkTransform` (`SyncParent`/`SyncScale` off), `GameObjectContext` |
| Tests | `EnemyPrefabTests` | context `Tests/Editor` |

## Steps

1. Add the type code and `IsSupportedType` together (Network Entities protocol). A new
   code is a GameCore protocol change and makes the subtask class L; record it in the
   architecture. Prefer reusing an entity with replicated state (for example one
   persistent object per spawn point with an available/cooldown state) when the design
   allows it.
2. Root: subclass `BaseNetworkEntityRoot`; serialize references to the child components;
   return them from `CreateComponents()` in tick order (producers first). Put the
   entity's `[Networked]` state here (see [replicated-state.md](replicated-state.md)).
   Opt into prediction in `BeforeComponentsInitialized` only when the entity has an input
   authority: `if (HasStateAuthority || HasInputAuthority) Runner.SetIsSimulated(Object, true);`.
   Parent to the entities container in `AfterComponentsInitialized`.
3. Children: subclass `BaseNetworkEntityComponent` (plain MonoBehaviour, gets
   `ParentNetworkBehaviour` injected) unless the child needs its own `[Networked]` state
   or its own `Runner`/authority access; then a `NetworkBehaviour` implementing
   `INetworkEntityComponent` (`TransformMovementBodyComponent` and `CameraTargetComponent`
   are such children for `Runner` and authority checks). Logic in `NetworkTick`, visuals in `ClientRender`.
4. Installer: `BindAdditionalComponents()` binds child components and per-entity
   services (`BindComponentFromInstance`, `BindInterfacesAndSelfTo<...>().FromInstance`,
   `Bind<IService>().To<Service>().AsSingle()`). The base binds the root's interfaces,
   so children depend on accessor/mutator interfaces, not on the root type.
5. Factory: reject a peer without state authority (`EnemyNetworkEntityFactory.EnsureHost`),
   validate runner, prefab registration (`runner.Prefabs.GetId`) and the root
   component; create the ID with `NetworkEntityIdFactory.Create(EntityType)`; call
   `runner.Spawn(prefab, position, rotation, inputAuthority, onBeforeSpawned)` and set the
   ID and initial `[Networked]` values inside `onBeforeSpawned`. `Despawn` calls
   `entity.Runner.Despawn(entity.Object)` when the object is valid.
6. Spawner: call `NetworkEntitySpawner.Spawn(runner, prefab, payload, inputAuthority)`
   only on the state authority; for players also `runner.SetPlayerObject` and despawn in
   `OnPlayerLeft`.
7. `Despawned` (and `OnDestroy` as a fallback) undoes registrations: registry is handled
   by the root; camera targets, callbacks and subscriptions by their components.
8. EditMode prefab test: components present, `FusionPrefab` label, `NetworkTransform`
   settings, serialized references wired.
9. Network `CASE-*`: the entity appears on both peers with the same ID and position,
   despawns on both, and (for players) leave and rejoin work. See
   [network-testing.md](network-testing.md).

An entity that must look the same on all peers needs a `NetworkTransform` even when it
never moves: the spawn pose applies only on the spawning peer.

## Do Not

- `Instantiate`/`Destroy` a networked prefab, spawn on a client, or reconstruct IDs
  locally on peers (peers read the replicated ID).
- Reference scene objects from the prefab; scene services come by DI from the scene
  container (`ZenjectNetworkObjectProvider`).
- Copy the legacy `Prototype` context player (older pattern, see known deviations).
- Copy TechnicalPrototype names, scene objects or configs into another context; copy the
  pattern and give the new entity its own context's names.

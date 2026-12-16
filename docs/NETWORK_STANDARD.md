# Network Code Standard (Photon Fusion 2)

## Purpose and Scope

Rules for gameplay code that runs inside the Fusion simulation: networked entities,
replicated state, input, RPCs, spawning, session and scene changes, and how such code
is verified. The project uses Fusion 2.0.9 (`Assets/ThirdParty/Photon/Fusion`,
host/client server mode with client-side prediction; `Single` for solo play).
[Architecture rules](ARCHITECTURE_RULES.md) own contexts, DI and initialization;
[conventions](CONVENTIONS.md) own folders, names and style;
[Network Entities](features/NETWORK_ENTITIES.md) owns the entity ID protocol, registry
and lifetime. This standard adds the simulation rules on top of them.

The rules apply to every gameplay context and scene that runs a Fusion session, and to
GameCore features used by them. Today the only such context is `TechnicalPrototype`
(`Scene_TechnicalPrototype`), a test ground for mechanics, not the final gameplay
scene. Its types are cited as the current reference implementations, not as the place
where the rules apply. When a rule names a service that exists only in
`TechnicalPrototype` today (`NetworkSession`), a new gameplay context reuses it through
an approved promotion to GameCore or provides its own implementation of the same
contract; that choice is an architecture decision of the change. The legacy `Prototype`
context is outside the supported scene flow and is not a reference.

Existing code is migrated only within an approved change. Deviations of current code
are listed in [Known Deviations](#known-deviations); new code follows the standard.
Statements marked *(project rule)* are TroughGame decisions; the rest restate Fusion
behaviour. Fusion API names and signatures are verified against the installed SDK API
reference (`Assets/ThirdParty/Photon/Fusion/Assemblies/*.xml`); behavioural statements
follow the Photon Fusion 2 manual (doc.photonengine.com/fusion/v2: networked
properties, player input, RPCs, network behaviour, simulation loop, change detection,
spawning, network transform). Behaviour the SDK reference does not describe is marked
*(Fusion manual; not in the SDK reference)*; confirm it in a playtest before relying on
it for a critical decision.

## Roles and Authority

| Peer role | Check | Typical work |
| --- | --- | --- |
| State authority (the host for host-spawned objects) | `HasStateAuthority` | decides and writes the authoritative state; spawns and despawns |
| Input authority (the owning player's client; the host for its own player) | `HasInputAuthority` | produces input; predicts its own entity; owns local-only presentation (camera, HUD) |
| Proxy (neither) | `!HasStateAuthority && !HasInputAuthority` | shows replicated state; does not decide gameplay |

- Only the state authority spawns, despawns and makes decisions that other peers must
  accept (damage, death, scoring, target selection, AI). Clients ask through input or
  an RPC to the state authority; they never write authoritative state "for" the host.
- Check the single authority you need (`HasStateAuthority`, `HasInputAuthority`);
  `IsProxy` evaluates both and is slower.
- Client prediction is opt-in per entity *(project rule)*: the root calls
  `Runner.SetIsSimulated(Object, true)` only for the input authority (and state
  authority), as `PlayerNetworkEntityComponent.BeforeComponentsInitialized` does. Proxies
  are not simulated; their components must not assume `NetworkTick` runs for them.
- Code that reads input runs only where `GetInput` succeeds (input and state
  authority); proxies get `false`.

## Simulation Loop

- Gameplay logic runs in `FixedUpdateNetwork` (in project entities:
  `INetworkEntityComponent.NetworkTick`, called by `BaseNetworkEntityRoot`). Never in
  `Update`, `FixedUpdate`, coroutines or async continuations.
- Time in the simulation is `Runner.DeltaTime` (the fixed tick interval), durations are
  `TickTimer` values. `Time.deltaTime`, `Time.time` and wall-clock time are forbidden
  in simulation code.
- Visual work runs in `Render` (`INetworkEntityComponent.ClientRender`): animation,
  VFX, audio, camera, UI. `Render` reads networked state and never writes it.
- On a predicting client the same tick runs several times: once forward, then again
  during resimulation after a server snapshot. Only `[Networked]` state is rolled back
  before a resimulation; plain fields, transforms without a network component, and
  services keep the values of the last run. Rules:
  - simulation state that affects later ticks is `[Networked]`, or derived each tick
    from `[Networked]` state and input; never accumulate it in plain fields;
  - one-shot side effects outside the state (spawn requests, sounds, VFX, logs, events
    to other systems, analytics) are guarded with `Runner.IsForward` (new tick) or
    triggered from `Render` / change detection on replicated state;
  - RPCs cannot be sent during resimulation; send them from forward ticks only. *(Fusion manual; not in the SDK reference)*
  - Objects simulated only on the state authority (host-only spawners, AI without an
    input authority) are never resimulated; host-local plain fields are allowed there
    for caches that can be rebuilt. Anything a late joiner, a client or a session
    restart needs is still `[Networked]`. *(project rule)*
  - The project has no `Runner.IsForward` usage yet; the first guarded side effect
    becomes the reference.
- Tick order between entities is not defined. Do not rely on another entity having
  already ticked in the same tick: read its state as of the previous tick, or let one
  owner (usually the state authority of the interaction) decide the whole interaction.
  *(project rule)*
- Gameplay queries (contact, overlap, range) run inside `NetworkTick` on the state
  authority against simulation positions: registry distance checks or explicit physics
  queries (`Physics2D.Overlap*`, as `LevelCollisionService` does). Unity physics
  callbacks (`OnTrigger*`, `OnCollision*`) run outside the tick and never decide
  gameplay. *(project rule)*
- Randomness in predicted code must give the same result on every run of a tick
  *(project rule)*: derive it from replicated values (tick number, entity ID, a
  networked seed), never `UnityEngine.Random` or `System.Random` with shared state.

## Replicated State

- Replicated state is an auto-property with `[Networked]` on a `NetworkBehaviour`; no
  custom getter/setter body (wrap it with a separate public property or method).
- Allowed types: blittable primitives and Unity value types (`Vector2`, `Vector3`,
  `Quaternion`), enums, `NetworkBool` (prefer it to `bool` in structs and input),
  `TickTimer`, `PlayerRef`, `NetworkId`, `NetworkButtons`, `NetworkString<_N>`, network
  collections with `[Capacity]`, and structs implementing `INetworkStruct` that contain
  only such values. No reference types, `string`, managed arrays or `List<T>`.
- Entity state lives on the entity root *(project rule)*: `[Networked]` properties
  sit on the `BaseNetworkEntityRoot` subclass, or on a dedicated `NetworkBehaviour`
  component of the same prefab when a reusable feature owns the state (no such
  component exists yet). Grouped values are one `INetworkStruct`
  model (`InputBufferStateModel`, `EnemyDashStateModel`) written as a whole value.
- Access goes through narrow contracts *(project rule)*: the root implements
  `I<Name>Accessor` (read) and `I<Name>Mutator` (write) interfaces; components and
  controllers depend on those interfaces through the entity installer, never on the
  root type. Public setters stay private; mutators validate arguments.
- Store project types in their compact protocol form and expose the domain type:
  `NetworkEntityIdData` is stored as one `uint` (see Network Entities).
- Keep state minimal: replicate inputs to the decision and the decision, not values
  every peer can derive. Do not replicate the same fact twice; every replicated field
  changes the network layout, so all peers must run the same build.
- Timers are `TickTimer` created with `TickTimer.CreateFromSeconds(Runner, seconds)`;
  `ExpiredOrNotRunning(Runner)` is also true for a stopped timer, so check `IsRunning`
  when "finished" and "never started" differ (`IsStateTimerFinished`).
- Initial values are set by the state authority before replication: in the
  `onBeforeSpawned` callback of `Runner.Spawn` (as the entity factories do with
  `SetEntityId`) or in `Spawned` on the state authority.

## Change Detection and Presentation

- `[OnChangedRender(nameof(Method))]` calls a method on the same behaviour when the
  value changes in `Render`; it does not fire for the initial value on a client. *(Fusion manual; not in the SDK reference)*.
  Presentation therefore initializes from current state in `Spawned` /
  `AfterComponentsInitialized` and updates on change, as
  `PlayerNetworkEntityComponent.NotifyMovementStateChanged` does.
- For gameplay reactions in host mode use a `ChangeDetector`
  (`GetChangeDetector(...)`) inside `FixedUpdateNetwork`; in `Render` for visuals.
- A value that can change and return within one snapshot (a repeated trigger) needs a
  counter, not a bool: replicate an incrementing count or the tick of the last event.
- Presentation reaches other components through the entity mediator payloads
  *(project rule)*, never by reading another entity's private state.

## Input

- One `INetworkInput` struct per controllable entity type (`PlayerInputData`) with
  value fields only; buttons are one `NetworkButtons` field, axes are clamped
  vectors. *(project rule for new input)*
- `OnInput` (in a `BaseNetworkCallbacksBehaviour`) fills the struct from
  `ILocalInputReader` and calls `input.Set(...)`. It may run zero, one or several times
  per frame, so presses must be accumulated between calls; GameCore
  `LocalInputProvider.Capture()` already collects action transitions since the previous
  capture, so call it once per `OnInput`.
- Press/release edges come from `NetworkButtons.GetPressed(previous)` /
  `GetReleased(previous)` / `WasPressed(previous, button)` against the previous
  buttons stored in a `[Networked] NetworkButtons` on the entity; a `bool pressed` in
  the input struct can be lost or doubled across ticks and resimulation.
- The simulation reads input only through `GetInput<T>(out T)` in `NetworkTick`
  (`PlayerInputSourceComponent` turns it into an input frame for the state machine).
  It returns `false` on proxies and can return `false` on the state authority when
  input is late; keep the previous valid input or treat it as neutral, explicitly.
- Input is intent; the state authority validates it (cooldowns, locks, ranges) in the
  simulation. Unity Input System, `Input.*` and UI events are never read in
  `NetworkTick`.
- Buffered commands (dodge, jump) use the GameCore input buffer
  (`IInputBufferController`, networked `InputBufferStateModel`), not local queues.

## RPCs

- Prefer replicated state. An RPC is for a discrete event that has no lasting state
  or that must reach only some peers (a client request to the host, a cosmetic
  one-off). Lasting effects (health, score, ownership) are `[Networked]` state: late
  joiners never receive past RPCs.
- Declaration: `[Rpc(sources, targets)]` on a `void` method of a `NetworkBehaviour`
  whose name starts or ends with `RPC`; parameters are value types as for networked
  state. Clients send requests with `RpcSources.InputAuthority, RpcTargets.StateAuthority`;
  the state authority validates every argument before acting.
- Never send an RPC every tick or as a replacement for input or state. Unreliable RPCs
  can be lost; reliable is the default.
- In Fusion 2.0 an RPC may first arrive during resimulation *(Fusion manual; not in the SDK reference)*; act on it in a forward
  tick (store it in state, apply when `Runner.IsForward`).

## Entities, Spawning and Lifetime

- A new networked entity follows the GameCore Network Entities pattern:
  `BaseNetworkEntityRoot` subclass + `GameObjectContext` with a
  `BaseNetworkEntityInstaller<TRoot>` + child components implementing
  `INetworkEntityComponent` listed in `CreateComponents()` + a typed
  `BaseNetworkEntityFactory<TPayload>` + a spawn payload + a `NetworkEntityType` code
  (protocol rules in Network Entities). Prefabs carry a `NetworkObject`, the label
  `FusionPrefab` and, for moving entities, a `NetworkTransform` (`SyncParent` and
  `SyncScale` off unless needed). The spawn position and rotation apply only on the
  spawning peer: an entity whose pose other peers must see needs a `NetworkTransform`
  even if it never moves.
- A new `NetworkEntityType` code is a protocol change in GameCore
  (`NetworkEntityIdValidation.IsSupportedType`) and makes the subtask class L.
- Factories reject calls from a peer without state authority (`EnemyNetworkEntityFactory.EnsureHost`).
- An entity may despawn itself from its own `NetworkTick` on the state authority
  (collected, dead); stop processing that tick after the call.
- Scene-owned `NetworkBehaviour`s (spawn components on scene `NetworkObject`s) own
  session-level state such as spawn points and respawn timers; that state follows the
  same rules (`[Networked]` when clients or late joiners need it). Only the state
  authority acts in their callbacks.
- Spawning goes through `NetworkEntitySpawner` on the state authority; never
  `Instantiate` or `Destroy` networked prefabs. Objects are created by
  `ZenjectNetworkObjectProvider`, which injects them from the scene container.
- Component order in `CreateComponents()` is the tick order; list producers (input,
  sensors) before consumers (state machines, movement body).
- `Spawned` replaces `Awake`/`Start`; `Despawned(runner, hasState)` replaces
  `OnDestroy` and must undo every registration made in `Spawned`/`Init` (registry,
  camera target, callbacks). `BaseNetworkCallbacksBehaviour` adds and removes runner
  callbacks this way.
- Teleports use the transform component's teleport API so interpolation does not
  smear the jump.

## Scope, Static State and Multiple Peers

- No static mutable state, singletons or service locators in simulation code. Fusion
  can run several peers in one process (Multi-Peer, tests), and statics are shared
  between them. Dependencies come from the scene container via DI.
- Simulation state belongs to the gameplay `SceneContext`; `ProjectContext` services
  must not hold per-session state that survives a session restart *(project rule)*.

## Session and Scene Lifetime

- Sessions start through `FusionBootstrap` and end through the gameplay context's
  session service: it shuts the runners down and reloads or leaves the scene through
  `ISceneFlowService` (reference: `INetworkSessionService.LeaveAsync` of
  `TechnicalPrototype` `NetworkSession`). Never
  `FusionBootstrap.Shutdown()`/`ShutdownAll()` or `SceneManager.LoadScene*` for a
  gameplay scene: they bypass Scene Flow and leave the new scene uninitialized
  (bug tg-18).
- Every per-session object (registries, timers, subscriptions) must be released on
  `Despawned` / scene exit, so leaving and rejoining in one Play session starts clean.
- Late join: a peer that joins mid-session sees current `[Networked]` values and
  nothing else; every visible fact must be reconstructible from state.

## Verification

- EditMode tests cover pure logic (validation, ID protocol, state rules) and prefab
  composition (`PlayerPrefabTests`, `EnemyPrefabTests`: required components, labels,
  `NetworkTransform` settings, serialized references).
- Behaviour that depends on replication, roles or latency is a network `CASE-*`:
  agent playtest with `Tools/AI/Playtest/Invoke-Playtest.ps1 -Network`, host and client
  in one scenario; `ideal` by default, `standard` (ideal and poor) once per task on
  the final network milestone. Rules: [verification skill](../.claude/skills/unity-feature-verification-v2/SKILL.md).
- A network case checks what the other peer observes (the host sees the client's
  action, the client sees the host's decision), compares by waiting for agreement
  within a tolerance, and includes leave and rejoin when the change touches session or
  scene lifetime.

## Known Deviations

Current code that does not follow this standard. Fix only within an approved change
that touches it; do not copy these patterns.

| Where | Deviation | Standard |
| --- | --- | --- |
| `TechnicalPrototype` `PlayerInputData.DodgePressed` | dodge is a `bool` edge computed on the client and sent in the input struct | `NetworkButtons` in input; edges from networked previous buttons in the simulation |
| `GameCore` `TransformMovementBodyComponent._velocity` | predicted velocity is a plain field, not rolled back on resimulation | `[Networked]` or derived each tick |
| `GameCore` `TickTimerExtensions.IsEnabled` | returns `ExpiredOrNotRunning` (true when the timer is not active); the name reads the opposite | name by meaning (`IsInactive`) when touched |
| `TechnicalPrototype` `PlayerNetworkEntityFactory` | no state-authority guard (Enemy factory has `EnsureHost`) | factories check state authority |
| `TechnicalPrototype` `EnemySpawnComponent.Update` | debug spawn reads `Keyboard.current` in `Update` | debug input through the debug tooling, spawn on the state authority |
| legacy `Prototype` context | older player prefab with `NetworkRigidbody3D` | not a reference; follow the current reference entities |
| `GameCore` `BaseNetworkStateMachine` | unused legacy base (no subclasses); keeps the state on the machine and calls `SetIsSimulated(Object, true)` on every peer | do not use; network state machines derive from `BaseNetworkEntityStateMachine` |

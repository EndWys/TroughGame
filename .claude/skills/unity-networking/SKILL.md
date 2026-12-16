---
name: unity-networking
description: Design, implement, review and verify TroughGame Photon Fusion 2 network code - networked entities, replicated [Networked] state, network input, RPCs, spawning, authority and prediction, session and scene lifetime, and network playtests. Use for any feature, bugfix or review that adds or changes Fusion code (NetworkBehaviour, FixedUpdateNetwork/NetworkTick, INetworkInput, Rpc, Runner.Spawn, NetworkEntities). Exclude purely local presentation with no networked state.
---

# Unity Networking (Photon Fusion 2)

## Scope

Network technical work inside a host process: a feature subtask, a manually started
bugfix, a review, or a direct developer request. The skill specializes that process; it
creates no state, approvals, commits or Notion calls of its own and dispatches no agent.
Host stages, gates, modes and invocation rules come from [AGENTS.md](../../../AGENTS.md)
and the host skill. Network defects found during feature work stay corrections in the
current subtask; they never start `unity-bugfix`.

## Documents

[NETWORK_STANDARD.md](../../../docs/NETWORK_STANDARD.md) owns the rules (authority,
simulation loop, replicated state, input, RPCs, spawning, statics, session lifetime,
verification, known deviations). [Network Entities](../../../docs/features/NETWORK_ENTITIES.md)
owns the entity ID protocol and registry. Architecture, conventions and DI rules apply
as usual. Verify Fusion APIs against the installed SDK (2.0.9,
`Assets/ThirdParty/Photon/Fusion/Assemblies/*.xml`), not against memory or other
versions; per the Fusion 2 manual, 2.1 differs in places (RPC delivery during
resimulation).

| When | Reference |
| --- | --- |
| A new networked entity type (prefab, root, installer, factory, payload, ID type) | [new-network-entity.md](references/new-network-entity.md) |
| A new replicated value or state model, accessors/mutators, change detection, timers | [replicated-state.md](references/replicated-state.md) |
| A new player action or input field, buttons, buffered commands | [network-input.md](references/network-input.md) |
| An event between peers: RPC or state, client requests to the host | [rpc-and-events.md](references/rpc-and-events.md) |
| A networked state machine (movement, behaviour, abilities) | [network-state-machine.md](references/network-state-machine.md) |
| Network `CASE-*` design and `-Network` playtest scenarios | [network-testing.md](references/network-testing.md) |

## Inputs

The guidance applies to any gameplay context or scene with a Fusion session. Before
designing, read the code the change touches and its nearest reference. GameCore
`NetworkEntities`, `Input`, `MovementSimulation` and `Movement` are shared foundations.
The current reference implementations live in `TechnicalPrototype` (`Player` and `Enemy`
entities, `NetworkSession`), today's test-ground gameplay context; copy their patterns,
not their context-specific names, scene or configs. A new gameplay context that needs a
TechnicalPrototype-only service (session leave, spawners) decides in its architecture
whether to promote it to GameCore or implement the same contract. The legacy `Prototype`
context is not a reference; do not copy it.

## Work in the Host Stages

| Host stage | Network deliverable |
| --- | --- |
| Requirements | which facts other peers must see, who decides them (state authority), late join and leave/rejoin expectations, latency expectations |
| Planning / architecture | an **authority table** (per value or action: who writes, who reads, how it reaches others: state, input, RPC), the replicated fields with types and owner, input changes, spawn path, what runs in `NetworkTick` vs `ClientRender`, resimulation guards, network `CASE-*` list. A new network contract or layout change makes the feature class L at least. |
| Implementation | follow the references; EditMode tests for pure logic and prefab composition |
| Review | the `network` focus of the review checks the diff against NETWORK_STANDARD; a deviation from it is a finding, even when the architecture proposed it |
| Verification | network `CASE-*` through `Invoke-Playtest.ps1 -Network`, profile per the verification skill (`standard` once per task); leave and rejoin when session or scene lifetime changed |

Checklist before handing code to review:

1. Every gameplay decision runs on the state authority; clients send input or an RPC.
2. Simulation code uses `NetworkTick`, `Runner.DeltaTime` and `TickTimer`; visuals only in
   `ClientRender`/`OnChangedRender`.
3. State that later ticks depend on is `[Networked]`; one-shot side effects are guarded by
   `Runner.IsForward` or driven by replicated state.
4. No statics, singletons or `Random` in simulation; dependencies by DI.
5. New input uses `NetworkButtons` with networked previous buttons.
6. Spawn/despawn through the factory and `NetworkEntitySpawner`; `Despawned` undoes
   every registration.
7. Session exit through the gameplay context's session service (today
   `INetworkSessionService`); no direct scene loads.
8. Network cases defined; the verification skill selects their profile and batching.

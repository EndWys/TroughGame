# Network State Machines

Reference: TechnicalPrototype `PlayerEntityStateMachine` and `EnemyEntityStateMachine`
(`BaseEntityStateMachine` → `BaseNetworkEntityStateMachine`); states derive from
`BaseEntityState` and create processors through `IClassFactory`. The enemy AI machine
`EnemyBehaviourStateMachine` stays separate on the older base and only reads the enemy
entity state.

## Shape

- The current and previous state are `[Networked]` enum properties on the entity root
  (`CurrentState`, `PreviousState`), written only through
  `IStateDataMutator<TStatesType>.ChangeState`. The state machine component holds no
  state of its own between ticks; it reads the current state from the mutator.
- States are plain classes created in `CreateStatesDictionary()`; they keep no mutable
  fields across ticks. Durations use the root's networked `TickTimer`
  (`StartStateTimer`, `IsStateTimerFinished`) or a networked state model.
- `UpdateStates(payload)` runs in `NetworkTick` with a payload built from the input
  frame and replicated state; `Tick` returns the next state, `Enter`/`Exit` run on
  transitions.
- Because a predicting client re-runs ticks, `Enter`/`Exit`/`Tick` may run several times
  for the same transition. They change only networked state; sounds, VFX and events to
  other systems come from `OnChangedRender` on the state property (the root notifies
  through the mediator) or are guarded by `Runner.IsForward`.

## Add a State

1. Add the enum value (append; the enum is part of the network layout).
2. Add the state class and register it in `CreateStatesDictionary()`.
3. Put timers and parameters in networked state or configs, never in state fields.
4. Presentation: handle the new state in the mediator subscribers (animator, debug
   visualization).
5. Tests: EditMode tests for transition rules with fake accessors/mutators; a network
   `CASE-*` when the transition is triggered by a client action or seen by other peers.

## Do Not

- Use `GameCore` `BaseNetworkStateMachine`: an unused legacy base that keeps the state
  on the machine and marks every peer as simulated.
- Store re-entry or restore in fields ("restart requested", "already entered"): derive
  them from networked data (for example an execution counter in a networked model) and make
  states idempotent for local runtime such as velocity.
- Keep counters, cached targets or "already did it" flags in plain fields of states or
  the machine.

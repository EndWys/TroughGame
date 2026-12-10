# Replicated State

## Decide First

For every new value answer, in the architecture's authority table:

1. Must another peer see it, or does a later tick depend on it after a resimulation?
   No to both: a plain field or a value computed in `ClientRender`.
2. Can every peer derive it from replicated values and input? Yes: derive it, do not
   replicate it.
3. Who writes it? Only the state authority (and the predicting input authority for its
   own entity, inside `NetworkTick`).
4. Is it lasting state or a one-off event? Events go to [rpc-and-events.md](rpc-and-events.md)
   or become a counter in state.

## Add a Value

```csharp
// Root (e.g. EnemyNetworkEntityComponent): state stays private to writes.
[Networked] private EnemyDashStateModel DashStateValue { get; set; }

public TickTimer DashCooldownTimer => DashStateValue.CooldownTimer;   // accessor

public void StopDash()                                                  // mutator
{
    EnemyDashStateModel state = DashStateValue;   // copy, change, write back whole
    state.ActionTimer = TickTimer.None;
    DashStateValue = state;
}
```

- Group values that change together into one `INetworkStruct` model in
  `Scripts/DataHolders/Models` (`InputBufferStateModel`, `EnemyDashStateModel`): value
  fields only (`NetworkBool`, enums, vectors, `TickTimer`, `uint` IDs). No references,
  strings, managed arrays.
- Expose reads through an `I<Name>Accessor` and writes through an `I<Name>Mutator`
  implemented by the root; mutators validate arguments and throw on misuse. Consumers
  (controllers, states, components) depend on the interfaces; the base installer binds
  them.
- Collections: `NetworkArray<T>` / `NetworkDictionary<K,V>` / `NetworkString<_N>` with
  `[Capacity(n)]`; choose the smallest capacity that the design proves sufficient and
  state it in the architecture.
- Domain types are stored in compact protocol form (entity IDs as `uint`).
- Initial values: set by the state authority in the factory's `onBeforeSpawned`.

## Timers

- `TickTimer.CreateFromSeconds(Runner, seconds)` to start, `TickTimer.None` to stop.
- `ExpiredOrNotRunning(Runner)` is true for a stopped timer too. "Finished" means
  `timer.IsRunning && timer.ExpiredOrNotRunning(Runner)`; "ready again" (cooldown)
  means `!timer.IsRunning || timer.ExpiredOrNotRunning(Runner)`.
- `TickTimerExtensions.IsEnabled/IsDisabled` are misleadingly named (known deviation);
  prefer the explicit expressions above.

## Presentation of State

```csharp
[Networked, OnChangedRender(nameof(OnCurrentStateChanged))]
public PlayerMovementState CurrentState { get; private set; }

private void OnCurrentStateChanged() => NotifyMovementStateChanged();
```

- `OnChangedRender` runs in the render phase and not for the initial value: also call
  the presentation update once after spawn (`AfterComponentsInitialized`).
- Gameplay reactions to a change in host mode: `ChangeDetector` from
  `GetChangeDetector(...)` in `FixedUpdateNetwork`.
- Repeated events (hit, shot): replicate a counter or the tick of the last event, and
  react to its change; a bool that flips and back within one snapshot is lost.
- Presentation is sent to the entity's own components through the mediator payloads;
  other entities read only through their accessor contracts or the registry.

## Review Questions

- Who writes the value, and can a client write it? (It must not, except prediction of
  its own entity.)
- Does any plain field carry simulation state between ticks? (Resimulation will not
  restore it.)
- Is anything replicated that peers can derive? Is the struct size and capacity
  justified?
- Is the initial value correct on a late-joining peer?

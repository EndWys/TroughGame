# RPCs and Events

## Choose the Channel

| Need | Channel |
| --- | --- |
| A value other peers must see now and after joining (health, state, target, score) | `[Networked]` state |
| A player's continuous intent (move, attack, dodge) | input struct |
| A repeated gameplay event others react to (hit, shot) | counter or last-event tick in state, reaction on change |
| A client request to the host outside the input stream (pick an item, choose a class, ready) | RPC client → state authority |
| A one-off cosmetic message with no lasting effect (emote, ping) | RPC, may be unreliable |
| An event inside one entity (state changed → animation) | mediator payload, not network |

The project has no RPCs yet; the first one needs an architecture decision that names
why state or input does not fit.

## Declare

```csharp
[Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
private void RPC_RequestPickup(uint itemEntityIdValue)
{
    // Runs on the state authority: validate everything the client sent.
    var itemId = new NetworkEntityIdData(itemEntityIdValue);
    if (!itemId.IsValid) return;
    // ... decide, then write [Networked] state.
}
```

- `void` method on a `NetworkBehaviour`, name starting or ending with `RPC`.
- Parameters: value types allowed in networked state (IDs as `uint`, vectors, enums,
  `NetworkString`). No references or managed collections.
- Reliable by default; unreliable only for cosmetic messages.
- Send from forward ticks or from non-simulation code (UI action); RPCs cannot be sent
  during resimulation. In Fusion 2.0 a received RPC may first arrive during a
  resimulation (Fusion manual; not in the SDK reference): store the request and apply
  it when `Runner.IsForward`.

## Rules

- The receiver validates; the sender is never trusted.
- No RPC per tick, no RPC to replicate state, no state that exists only in RPCs (late
  joiners never receive them).
- Lasting effects of an RPC are written to `[Networked]` state by the state authority.

## Verify

- Network `CASE-*`: the request from the client takes effect on the host, the result
  is visible on the client, an invalid request is rejected; under `poor` the request is
  applied once.

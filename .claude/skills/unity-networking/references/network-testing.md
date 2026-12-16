# Network Testing

Verification rules and statuses belong to the
[verification skill](../../unity-feature-verification-v2/SKILL.md); this page helps to
design network cases and scenarios.

## Which Cases

A change is a network case when another peer must observe it, when the client
predicts it, or when it depends on roles, latency, spawning or session lifetime. Typical
set for a new mechanic:

| Case | Checks |
| --- | --- |
| Client action, host observes | the client's input or RPC takes effect on the state authority once |
| Host decision, client observes | state decided by the host appears on the client (state, position, despawn) |
| Prediction | the client's own entity reacts immediately and ends in the same state as the host |
| Late join / rejoin | when session or scene lifetime is touched: leave and join again, the entity works and the console is clean |
| Invalid request | when an RPC or a client request is added: an invalid request is rejected |

The verification skill decides the profile (`ideal` by default, `standard` once per task)
and how cases share one session; a failure under `poor` is a finding.

## Scenario Pattern

One file for both roles; the side that observes the result makes the check. Example
for the current test-ground scene: `Tools/AI/Playtest/Scenarios/Network-Move-TechnicalPrototype.cs`.
For another gameplay scene pass `-Scene <scene name>` to `Invoke-Playtest.ps1` and use
that scene's own entities and session service.

```csharp
if (!await pt.WaitForScene()) return;
if (!await pt.StartNetwork()) return;
if (pt.IsClient)
{
    // act through the device path (pt.Pad), then publish what the client saw
    pt.Publish("client.x", Playtest.F(x));
    pt.Signal("client.acted");
    await pt.WaitSignal("host.checked");
}
else
{
    await pt.WaitSignal("client.acted");
    float expected = float.Parse(pt.Read("client.x"), CultureInfo.InvariantCulture);
    bool same = await pt.Until(() => Mathf.Abs(Observed() - expected) < tolerance, 3f);
    pt.Check("host.sees_client_action", same, $"...");
    pt.Signal("host.checked");
}
```

- Wait for agreement with `pt.Until` and a tolerance; never compare at one instant
  (latency differs per profile).
- Find entities by player ID (`pt.PlayerObject(id)`) or the registry
  (`pt.Resolve<NetworkEntityRegistry>()`); publish IDs, not object names.
- Leave and rejoin go through the scene's session service (today
  `INetworkSessionService.LeaveAsync`), never
  `FusionBootstrap.Shutdown()`.
- One command is one MPPM start per profile (about 3 minutes for three short cases);
  keep one case per scenario file and pass all files in that command. Do not assume a
  fresh session: entities and positions may come from an earlier case.

## Before the Network Run

- EditMode tests for logic and prefab composition pass.
- A `-NetworkProfile ideal` run passes before any `standard` run.

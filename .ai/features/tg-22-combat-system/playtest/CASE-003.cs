// CASE-003 Host -> client and prediction (I1 on host and client). Host walks and dodges; the client proxy must repeat
// CurrentState and Animator MovementState and converge to the host position (0.05). The client then dodges its own
// entity: it must enter Dodge before the host confirms (predicted), and agree with the host on state/position afterwards.
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static string Pos(Vector3 v) => $"{Playtest.F(v.x)};{Playtest.F(v.y)}";

    static bool Near(string published, Vector3 v, out float diff)
    {
        string[] a = published.Split(';');
        float x = float.Parse(a[0], CultureInfo.InvariantCulture), y = float.Parse(a[1], CultureInfo.InvariantCulture);
        diff = Mathf.Max(Mathf.Abs(v.x - x), Mathf.Abs(v.y - y));
        return diff < 0.05f;
    }

    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartNetwork()) return;

        int hostId = 1;
        Fusion.NetworkObject hostObj = null, clientObj = null;
        int clientId = -1;
        if (pt.IsClient)
        {
            clientId = pt.Runner.LocalPlayer.PlayerId;
            pt.Publish("client.player_id", clientId);
        }
        else clientId = int.Parse(await pt.WaitValue("client.player_id"), CultureInfo.InvariantCulture);
        bool ok = await pt.Until(() => (hostObj = pt.PlayerObject(hostId)) != null && (clientObj = pt.PlayerObject(clientId)) != null
            && hostObj.GetComponent<PlayerNetworkEntityComponent>() != null && clientObj.GetComponent<PlayerNetworkEntityComponent>() != null, pt.TimeoutSeconds);
        pt.Check(pt.Role + ".both_players_present", ok, $"host={hostId} client={clientId}");
        if (!ok) return;
        var hp = hostObj.GetComponent<PlayerNetworkEntityComponent>();
        var cp = clientObj.GetComponent<PlayerNetworkEntityComponent>();
        var hostAnim = hostObj.GetComponentInChildren<Animator>();
        var clientAnim = clientObj.GetComponentInChildren<Animator>();
        await pt.Seconds(1f);

        // ---- Phase 1: host drives its own entity; the client observes the proxy.
        if (pt.IsHost)
        {
            pt.Signal("p1.start");
            pt.Pad.Stick(Vector2.left);
            pt.Check("host.locomotion", await pt.Until(() => hp.CurrentState == PlayerEntityState.Locomotion, 5f), $"state={hp.CurrentState}");
            await pt.Seconds(0.8f);
            pt.Pad.Down(GamepadButton.South);
            pt.Check("host.dodge", await pt.Until(() => hp.CurrentState == PlayerEntityState.Dodge, 3f), $"state={hp.CurrentState}");
            pt.Pad.Up(GamepadButton.South);
            await pt.Until(() => hp.CurrentState == PlayerEntityState.Locomotion, 3f);
            await pt.Seconds(0.3f);
            pt.Pad.Neutral();
            await pt.Until(() => hp.CurrentState == PlayerEntityState.Idle, 5f);
            await pt.Seconds(1.5f);
            pt.Publish("host.pos", Pos(hostObj.transform.position));
            pt.Signal("p1.done");
            await pt.WaitSignal("p1.compared");
        }
        else
        {
            await pt.WaitSignal("p1.start");
            var seen = new List<PlayerEntityState>(); var anims = new List<int>();
            await pt.Until(() => pt.Read("host.pos") != null, pt.TimeoutSeconds, () =>
            {
                if (seen.Count == 0 || seen[seen.Count - 1] != hp.CurrentState) seen.Add(hp.CurrentState);
                int a = hostAnim.GetInteger("MovementState");
                if (anims.Count == 0 || anims[anims.Count - 1] != a) anims.Add(a);
            });
            pt.Note("client saw host states: " + string.Join(",", seen) + " anims: " + string.Join(",", anims));
            pt.Check("client.proxy_states", seen.Contains(PlayerEntityState.Locomotion) && seen.Contains(PlayerEntityState.Dodge), string.Join(",", seen));
            pt.Check("client.proxy_anim", anims.Contains(1) && anims.Contains(2), string.Join(",", anims));
            float diff = float.NaN;
            bool same = await pt.Until(() => Near(pt.Read("host.pos"), hostObj.transform.position, out diff), 5f);
            pt.Check("client.proxy_position", same, $"host={pt.Read("host.pos")} proxy={Playtest.F(hostObj.transform.position)} diff={Playtest.F(diff)}");
            pt.Check("client.proxy_idle", await pt.Until(() => hp.CurrentState == PlayerEntityState.Idle && hostAnim.GetInteger("MovementState") == 0, 3f), $"state={hp.CurrentState}");
            pt.Signal("p1.compared");
        }
        if (pt.IsHost) { }

        // ---- Phase 2: the client drives its own (predicted) entity; host confirms.
        if (pt.IsClient)
        {
            await pt.WaitSignal("p1.done");
            pt.Pad.Stick(Vector2.right);
            pt.Check("client.locomotion", await pt.Until(() => cp.CurrentState == PlayerEntityState.Locomotion, 5f), $"state={cp.CurrentState}");
            await pt.Seconds(0.8f);
            pt.Pad.Down(GamepadButton.South);
            float pressedAt = Time.realtimeSinceStartup;
            bool dodge = await pt.Until(() => cp.CurrentState == PlayerEntityState.Dodge, 3f);
            pt.Pad.Up(GamepadButton.South);
            pt.Check("client.dodge_entered", dodge, $"state={cp.CurrentState} after {Playtest.F(Time.realtimeSinceStartup - pressedAt)}s rtt={Playtest.F((float)pt.Rtt)}");
            await pt.Until(() => cp.CurrentState == PlayerEntityState.Locomotion, 3f);
            await pt.Seconds(0.3f);
            pt.Pad.Neutral();
            pt.Check("client.idle", await pt.Until(() => cp.CurrentState == PlayerEntityState.Idle, 5f), $"state={cp.CurrentState}");
            await pt.Seconds(1.5f);
            pt.Publish("client.pos", Pos(clientObj.transform.position));
            await pt.WaitSignal("p2.compared");
        }
        else
        {
            var seen = new List<PlayerEntityState>();
            await pt.Until(() => pt.Read("client.pos") != null, pt.TimeoutSeconds, () =>
            {
                if (seen.Count == 0 || seen[seen.Count - 1] != cp.CurrentState) seen.Add(cp.CurrentState);
            });
            pt.Note("host saw client states: " + string.Join(",", seen));
            pt.Check("host.confirmed_dodge", seen.Contains(PlayerEntityState.Dodge), string.Join(",", seen));
            float diff = float.NaN;
            bool same = await pt.Until(() => Near(pt.Read("client.pos"), clientObj.transform.position, out diff), 5f);
            pt.Check("host.position_matches_client", same, $"client={pt.Read("client.pos")} host={Playtest.F(clientObj.transform.position)} diff={Playtest.F(diff)}");
            pt.Check("host.client_idle", await pt.Until(() => cp.CurrentState == PlayerEntityState.Idle, 3f), $"state={cp.CurrentState}");
            pt.Signal("p2.compared");
        }
    }
}

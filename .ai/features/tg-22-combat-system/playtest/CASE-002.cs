// CASE-002 client -> Host (I1 on the client). Client walks and dodges with a virtual gamepad; the host must see the
// client's player pass the same states (Locomotion, Dodge, Idle) and the same final position within 0.05.
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartNetwork()) return;

        if (pt.IsClient)
        {
            int me = pt.Runner.LocalPlayer.PlayerId;
            Fusion.NetworkObject obj = null;
            bool spawned = await pt.Until(() => (obj = pt.PlayerObject(me)) != null && obj.GetComponent<PlayerNetworkEntityComponent>() != null, pt.TimeoutSeconds);
            pt.Check("client.player_spawned", spawned, $"player id {me}");
            pt.Publish("client.player_id", spawned ? me : -1);
            if (!spawned) { pt.Publish("client.pos", "none"); return; }
            var p = obj.GetComponent<PlayerNetworkEntityComponent>();
            await pt.Seconds(1f);
            pt.Signal("client.ready");
            await pt.WaitSignal("host.watching");
            pt.Pad.Stick(Vector2.right);
            bool loco = await pt.Until(() => p.CurrentState == PlayerEntityState.Locomotion, 5f);
            pt.Check("client.locomotion", loco, $"state={p.CurrentState}");
            await pt.Seconds(0.8f);
            pt.Pad.Down(GamepadButton.South);
            bool dodge = await pt.Until(() => p.CurrentState == PlayerEntityState.Dodge, 3f);
            pt.Pad.Up(GamepadButton.South);
            pt.Check("client.dodge_entered", dodge, $"state={p.CurrentState}");
            bool back = await pt.Until(() => p.CurrentState == PlayerEntityState.Locomotion, 3f);
            pt.Check("client.dodge_returns", back, $"state={p.CurrentState}");
            await pt.Seconds(0.3f);
            pt.Pad.Neutral();
            bool idle = await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 5f);
            pt.Check("client.idle", idle, $"state={p.CurrentState}");
            await pt.Seconds(1f);
            Vector3 pos = obj.transform.position;
            pt.Publish("client.pos", $"{Playtest.F(pos.x)};{Playtest.F(pos.y)}");
            await pt.WaitSignal("host.compared");
        }
        else
        {
            if (!await pt.WaitSignal("client.ready")) { pt.Check("host.client_ready", false, "client.ready missing"); return; }
            int clientId = int.Parse(await pt.WaitValue("client.player_id"), CultureInfo.InvariantCulture);
            Fusion.NetworkObject obj = null;
            bool found = await pt.Until(() => (obj = pt.PlayerObject(clientId)) != null && obj.GetComponent<PlayerNetworkEntityComponent>() != null, pt.TimeoutSeconds);
            pt.Check("host.sees_client_player", found, $"client id {clientId}");
            if (!found) { pt.Signal("host.compared"); return; }
            var p = obj.GetComponent<PlayerNetworkEntityComponent>();
            var seen = new List<PlayerEntityState>();
            pt.Signal("host.watching");
            await pt.Until(() => pt.Read("client.pos") != null, pt.TimeoutSeconds, () =>
            {
                if (seen.Count == 0 || seen[seen.Count - 1] != p.CurrentState) seen.Add(p.CurrentState);
            });
            pt.Note("host saw client states: " + string.Join(",", seen));
            pt.Check("host.saw_locomotion", seen.Contains(PlayerEntityState.Locomotion), string.Join(",", seen));
            pt.Check("host.saw_dodge", seen.Contains(PlayerEntityState.Dodge), string.Join(",", seen));
            string[] parts = (pt.Read("client.pos") ?? "none").Split(';');
            if (parts.Length == 2)
            {
                float cx = float.Parse(parts[0], CultureInfo.InvariantCulture), cy = float.Parse(parts[1], CultureInfo.InvariantCulture);
                float dx = float.NaN;
                bool same = await pt.Until(() =>
                {
                    Vector3 hp = obj.transform.position;
                    dx = Mathf.Max(Mathf.Abs(hp.x - cx), Mathf.Abs(hp.y - cy));
                    return dx < 0.05f;
                }, 5f);
                pt.Check("host.position_matches_client", same, $"client=({cx},{cy}) host={Playtest.F(obj.transform.position)} maxdiff={Playtest.F(dx)}");
            }
            else pt.Check("host.position_matches_client", false, "no client position");
            pt.Check("host.final_idle", await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 3f), $"state={p.CurrentState}");
            pt.Signal("host.compared");
        }
    }
}

// Network example for Scene_TechnicalPrototype: host in the main Editor, client in the MPPM virtual
// player. The client moves its player with a virtual gamepad (I1); the host must see the same position.
// Run: Invoke-Playtest.ps1 -Network -Scenario Tools/AI/Playtest/Scenarios/Network-Move-TechnicalPrototype.cs
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartNetwork()) return;
        pt.Sample("rtt", pt.Rtt);

        if (pt.IsClient)
        {
            int me = pt.Runner.LocalPlayer.PlayerId;
            Fusion.NetworkObject player = null;
            bool spawned = await pt.Until(() => (player = pt.PlayerObject(me)) != null, pt.TimeoutSeconds);
            pt.Check("client.player_spawned", spawned, $"player id {me}");
            if (!spawned) return;

            float startX = player.transform.position.x;
            pt.Pad.Stick(Vector2.right);
            await pt.Seconds(1.2f, _ => pt.Sample("client.x", Playtest.F(player.transform.position.x)));
            pt.Pad.Neutral();
            await pt.Seconds(1f);
            float endX = player.transform.position.x;
            pt.Check("client.moved_right", endX - startX > 0.5f, $"x {Playtest.F(startX)} -> {Playtest.F(endX)}");

            pt.Publish("client.player_id", me);
            pt.Publish("client.x", Playtest.F(endX));
            pt.Signal("client.moved");
            await pt.WaitSignal("host.compared");
        }
        else
        {
            bool moved = await pt.WaitSignal("client.moved");
            pt.Check("host.client_signal", moved, "client.moved");
            if (!moved) return;
            int clientId = int.Parse(pt.Read("client.player_id"), CultureInfo.InvariantCulture);
            float clientX = float.Parse(pt.Read("client.x"), CultureInfo.InvariantCulture);
            Fusion.NetworkObject player = pt.PlayerObject(clientId);
            float hostX = float.NaN;
            bool same = await pt.Until(() => player != null && Mathf.Abs((hostX = player.transform.position.x) - clientX) < 0.05f, 3f);
            pt.Check("host.sees_client_position", same, $"client x={Playtest.F(clientX)} host x={Playtest.F(hostX)}");
            pt.Signal("host.compared");
        }
    }
}

// CASE-004 client Leave. The client leaves through INetworkSessionService (the "Leave Session" path); the host must drop
// the client's player from NetworkEntityRegistry, keep its own player and camera target, and have a clean console.
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;
using ProjectCore.GameCore;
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
            bool spawned = await pt.Until(() => (obj = pt.PlayerObject(me)) != null, pt.TimeoutSeconds);
            pt.Check("client.player_spawned", spawned, $"player id {me}");
            pt.Publish("client.player_id", spawned ? me : -1);
            await pt.Seconds(1.5f);
            pt.Signal("client.about_to_leave");
            var service = pt.Resolve<INetworkSessionService>();
            var bootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
            var leave = service.LeaveAsync(bootstrap);
            pt.Note("client LeaveAsync started");
            await pt.WaitSignal("host.checked", 60f);
        }
        else
        {
            if (!await pt.WaitSignal("client.about_to_leave")) { pt.Check("host.client_signal", false, "no leave signal"); return; }
            int clientId = int.Parse(await pt.WaitValue("client.player_id"), CultureInfo.InvariantCulture);
            var registry = pt.Resolve<NetworkEntityRegistry>();
            var camera = pt.Resolve<ICameraTargetRegistry>();
            Fusion.NetworkObject hostObj = pt.PlayerObject(pt.Runner.LocalPlayer.PlayerId);
            int before = registry.GetByType(NetworkEntityType.Player).Count;
            pt.Check("host.two_players_before", before == 2, $"registry players={before}");
            var targetBefore = camera.CurrentTarget;
            pt.Check("host.camera_target_before", targetBefore != null, $"target={targetBefore}");
            bool gone = await pt.Until(() => pt.PlayerObject(clientId) == null && registry.GetByType(NetworkEntityType.Player).Count == 1, pt.TimeoutSeconds);
            pt.Check("host.client_entity_removed", gone, $"registry players={registry.GetByType(NetworkEntityType.Player).Count} clientObj={(pt.PlayerObject(clientId) != null)}");
            await pt.Seconds(1f);
            pt.Check("host.camera_unchanged", ReferenceEquals(camera.CurrentTarget, targetBefore) && camera.CurrentTarget != null, $"target={camera.CurrentTarget}");
            pt.Check("host.own_player_alive", hostObj != null && hostObj.Runner != null && hostObj.GetComponent<PlayerNetworkEntityComponent>().CurrentState == PlayerEntityState.Idle,
                $"state={(hostObj != null ? hostObj.GetComponent<PlayerNetworkEntityComponent>().CurrentState.ToString() : "null")}");
            pt.Signal("host.checked");
        }
    }
}

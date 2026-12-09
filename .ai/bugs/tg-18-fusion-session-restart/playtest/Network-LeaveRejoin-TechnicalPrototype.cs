// tg-18 CASE-02: network leave and rejoin in the same Play Mode. Host (main Editor) and client (MPPM virtual
// player). Round 1: normal start, client moves (I1). Then the client leaves, then the host leaves, both through
// the game path INetworkSessionService.LeaveAsync. Round 2: host starts again, client joins again; the client's
// virtual gamepad must move its player and the host must see it. Console errors of both processes fail the run.
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartNetwork()) return;
        if (!await Round(pt, "r1", Vector2.right)) return;

        // Leave: client first, then host, both through the game path.
        if (pt.IsClient)
        {
            if (!await Leave(pt)) return;
            pt.Signal("client.left");
            if (!await pt.WaitSignal("host.left")) { pt.Check("leave.host_signal", false, "host.left"); return; }
        }
        else
        {
            if (!await pt.WaitSignal("client.left")) { pt.Check("leave.client_signal", false, "client.left"); return; }
            if (!await Leave(pt)) return;
            pt.Signal("host.left");
        }

        // Rejoin in the same Play Mode.
        if (pt.IsHost)
        {
            var bootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
            bootstrap.StartHost();
            bool up = await pt.Until(() => bootstrap.CurrentStage == FusionBootstrap.Stage.AllConnected && pt.Runner != null && pt.Runner.IsRunning, pt.TimeoutSeconds);
            pt.Check("rejoin.host_started", up, $"stage={bootstrap.CurrentStage}");
            if (!up) return;
            await pt.Seconds(1f);
            pt.Signal("r2.host_started");
        }
        else
        {
            if (!await pt.WaitSignal("r2.host_started")) { pt.Check("rejoin.host_signal", false, "r2.host_started"); return; }
            var bootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
            bool auto = bootstrap.AutoConnectVirtualInstances && FusionMppm.Status == FusionMppmStatus.VirtualInstance;
            pt.Note("rejoin client path: " + (auto ? "MPPM auto-connect" : "StartClient"));
            if (!auto) bootstrap.StartClient();
        }
        bool two = await pt.Until(() => pt.Runner != null && pt.Runner.IsRunning && pt.Runner.ActivePlayers.Count() >= 2, pt.TimeoutSeconds);
        pt.Check("rejoin.two_players", two, $"role={pt.Role} players={(pt.Runner != null && pt.Runner.IsRunning ? pt.Runner.ActivePlayers.Count() : 0)}");
        if (!two) return;
        pt.Signal("r2.ready." + pt.Role);
        if (!await pt.WaitSignal("r2.ready." + (pt.IsHost ? "client" : "host"))) return;
        await pt.Seconds(1f);
        await Round(pt, "r2", Vector2.left);
    }

    private static async Task<bool> Leave(Playtest pt)
    {
        var bootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
        var oldContext = Object.FindFirstObjectByType<SceneContext>();
        var leave = pt.Resolve<INetworkSessionService>().LeaveAsync(bootstrap).Preserve();
        bool done = await pt.Until(() => leave.Status != Cysharp.Threading.Tasks.UniTaskStatus.Pending, pt.TimeoutSeconds);
        bool ok = done && leave.Status == Cysharp.Threading.Tasks.UniTaskStatus.Succeeded && leave.GetAwaiter().GetResult().IsSuccess;
        pt.Check("leave.result." + pt.Role, ok, $"status={leave.Status}");
        if (!ok) return false;
        bool reloaded = await pt.Until(() =>
        {
            var context = Object.FindFirstObjectByType<SceneContext>();
            var b = Object.FindFirstObjectByType<FusionBootstrap>();
            return oldContext == null && context != null && b != null && b != bootstrap &&
                   b.CurrentStage == FusionBootstrap.Stage.Disconnected && SceneManager.GetActiveScene().name == pt.ExpectedScene;
        }, pt.TimeoutSeconds);
        pt.Check("leave.scene_reloaded." + pt.Role, reloaded, $"active={SceneManager.GetActiveScene().name}");
        await pt.Seconds(0.5f);
        return reloaded;
    }

    // Client moves its player with the gamepad; host compares the replicated position.
    private static async Task<bool> Round(Playtest pt, string tag, Vector2 dir)
    {
        if (pt.IsClient)
        {
            int me = pt.Runner.LocalPlayer.PlayerId;
            NetworkObject player = null;
            bool spawned = await pt.Until(() => (player = pt.PlayerObject(me)) != null, pt.TimeoutSeconds);
            pt.Check($"{tag}.client.player_spawned", spawned, $"player id {me}");
            if (!spawned) return false;
            float startX = player.transform.position.x;
            pt.Pad.Stick(dir);
            await pt.Seconds(1.2f);
            pt.Pad.Neutral();
            await pt.Seconds(1f);
            float dx = (player.transform.position.x - startX) * dir.x;
            pt.Check($"{tag}.client.moved", dx > 0.5f, $"dx*dir={Playtest.F(dx)}");
            pt.Publish($"{tag}.client.player_id", me);
            pt.Publish($"{tag}.client.x", Playtest.F(player.transform.position.x));
            pt.Signal($"{tag}.client.moved");
            await pt.WaitSignal($"{tag}.host.compared");
            return dx > 0.5f;
        }
        else
        {
            bool moved = await pt.WaitSignal($"{tag}.client.moved");
            pt.Check($"{tag}.host.client_signal", moved, "client.moved");
            if (!moved) return false;
            int clientId = int.Parse(pt.Read($"{tag}.client.player_id"), CultureInfo.InvariantCulture);
            float clientX = float.Parse(pt.Read($"{tag}.client.x"), CultureInfo.InvariantCulture);
            NetworkObject player = pt.PlayerObject(clientId);
            float hostX = float.NaN;
            bool same = await pt.Until(() => (player = player != null ? player : pt.PlayerObject(clientId)) != null && Mathf.Abs((hostX = player.transform.position.x) - clientX) < 0.05f, 3f);
            pt.Check($"{tag}.host.sees_client_position", same, $"client x={Playtest.F(clientX)} host x={Playtest.F(hostX)}");
            pt.Signal($"{tag}.host.compared");
            return same;
        }
    }
}

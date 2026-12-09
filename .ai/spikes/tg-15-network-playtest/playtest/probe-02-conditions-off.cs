// Spike tg-15 probe 2 (off): host + client in Multi-Peer mode with NetworkConditions.Enabled=false
// (150 ms delay, 5% loss, set in memory); measures round-trip time on each runner.
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        var config = NetworkProjectConfig.Global;
        config.PeerMode = NetworkProjectConfig.PeerModes.Multiple;
        var nc = config.NetworkConditions;
        nc.Enabled = false; nc.DelayMin = 0.15; nc.DelayMax = 0.15; nc.AdditionalJitter = 0; nc.LossChanceMin = 0.05; nc.LossChanceMax = 0.05;
        config.NetworkConditions = nc;
        pt.Note("conditions.enabled=" + config.NetworkConditions.Enabled + " delay=" + config.NetworkConditions.DelayMin + " loss=" + config.NetworkConditions.LossChanceMin);

        var boot = Object.FindFirstObjectByType<FusionBootstrap>();
        pt.StartPath = "FusionBootstrap.StartHostPlusClients(1)";
        boot.StartHostPlusClients(1);
        bool connected = await pt.Until(() => boot.CurrentStage == FusionBootstrap.Stage.AllConnected, pt.TimeoutSeconds);
        pt.Check("start.all_connected", connected, boot.CurrentStage.ToString());
        if (!connected) return;
        await pt.Seconds(2f);

        var runners = NetworkRunner.Instances.Where(r => r != null && r.IsRunning).ToList();
        var client = runners.FirstOrDefault(r => !r.IsServer);
        var host = runners.FirstOrDefault(r => r.IsServer);
        pt.Check("runners.host_and_client", client != null && host != null, "runners=" + runners.Count);
        if (client == null || host == null) return;
        double sum = 0, max = 0; int n = 0;
        await pt.Seconds(3f, _ =>
        {
            double rtt = client.GetPlayerRtt(client.LocalPlayer);
            sum += rtt; n++; if (rtt > max) max = rtt;
        });
        double avg = n > 0 ? sum / n : -1;
        pt.Note("client.rtt.avg=" + avg.ToString("0.000") + " max=" + max.ToString("0.000") + " samples=" + n);
        pt.Note("host.rtt.client=" + host.GetPlayerRtt(client.LocalPlayer).ToString("0.000"));
        pt.Note("ticks host=" + host.Tick.Raw + " client=" + client.Tick.Raw);
        pt.Check("client.rtt_measured", n > 0 && avg >= 0, "avg=" + avg.ToString("0.000"));
    }
}

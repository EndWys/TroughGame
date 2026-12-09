// Spike tg-15 probe 1: start a host and one client in Multi-Peer mode (in-memory PeerMode) and
// report runners, scenes, Zenject scene contexts and player entities per peer.
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        var config = NetworkProjectConfig.Global;
        pt.Note($"peerMode.before={config.PeerMode}");
        config.PeerMode = NetworkProjectConfig.PeerModes.Multiple;

        var boot = Object.FindFirstObjectByType<FusionBootstrap>();
        pt.Check("bootstrap.found", boot != null);
        if (boot == null) return;
        pt.StartPath = "FusionBootstrap.StartHostPlusClients(1)";
        boot.StartHostPlusClients(1);
        bool connected = await pt.Until(() => boot.CurrentStage == FusionBootstrap.Stage.AllConnected, pt.TimeoutSeconds);
        pt.Check("start.all_connected", connected, boot.CurrentStage.ToString());
        await pt.Seconds(3f);

        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var s = SceneManager.GetSceneAt(i);
            pt.Note($"scene[{i}] {s.name} handle={s.handle} loaded={s.isLoaded} roots={s.rootCount}");
        }

        var runners = NetworkRunner.Instances.Where(r => r != null && r.IsRunning).ToList();
        pt.Check("runners.count", runners.Count == 2, $"running runners: {runners.Count}");
        foreach (var r in runners)
        {
            string role = r.IsServer ? "host" : "client";
            var scene = r.SimulationUnityScene;
            var contexts = scene.IsValid()
                ? scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SceneContext>(true)).ToList()
                : new System.Collections.Generic.List<SceneContext>();
            int players = -1;
            string error = "";
            try
            {
                if (contexts.Count > 0)
                    players = contexts[0].Container.Resolve<NetworkEntityRegistry>()
                        .GetByType(PlayerNetworkEntityConstants.Player).Count();
            }
            catch (System.Exception e) { error = e.GetType().Name + ": " + e.Message; }
            pt.Note($"{role}: player={r.LocalPlayer} provideInput={r.ProvideInput} tick={r.Tick.Raw} scene={scene.name}/{scene.handle} sceneContexts={contexts.Count} players={players} {error}");
            pt.Check($"{role}.scene_context", contexts.Count == 1, $"contexts={contexts.Count}");
            pt.Check($"{role}.players_replicated", players == 2, $"players={players} {error}");
        }
        pt.Note($"sceneContexts.total={Object.FindObjectsByType<SceneContext>(FindObjectsSortMode.None).Length}");
        pt.CaptureCamera("01-host-plus-client");
    }
}

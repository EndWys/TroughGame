// tg-18 retest: start single player -> leave through the game path (INetworkSessionService.LeaveAsync,
// the "Leave Session" button of NetworkSessionDebugGUIComponent) -> start again in the same Play Mode ->
// virtual gamepad input must move the player and the console must stay clean.
// Diagnostics record which SceneContext / LocalInputProvider is live and whether Scene Flow knows the scene.
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Fusion;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using ProjectCore.Template;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        Diagnose(pt, "before-first-start");
        if (!await pt.StartSinglePlayer()) return;
        if (!await MoveRight(pt, "first")) return;

        var firstContext = Object.FindFirstObjectByType<SceneContext>();
        var firstBootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
        Diagnose(pt, "first-session");

        var leave = pt.Resolve<INetworkSessionService>().LeaveAsync(firstBootstrap).Preserve();
        bool left = await pt.Until(() => leave.Status != Cysharp.Threading.Tasks.UniTaskStatus.Pending, pt.TimeoutSeconds);
        bool leaveOk = left && leave.Status == Cysharp.Threading.Tasks.UniTaskStatus.Succeeded && leave.GetAwaiter().GetResult().IsSuccess;
        pt.Check("leave.result", leaveOk, $"status={leave.Status}");
        if (!leaveOk) return;
        bool reloaded = await pt.Until(() =>
        {
            var context = Object.FindFirstObjectByType<SceneContext>();
            var bootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
            return firstContext == null && context != null && bootstrap != null && bootstrap != firstBootstrap &&
                   bootstrap.CurrentStage == FusionBootstrap.Stage.Disconnected &&
                   SceneManager.GetActiveScene().name == pt.ExpectedScene;
        }, pt.TimeoutSeconds);
        pt.Check("leave.scene_reloaded", reloaded, $"active={SceneManager.GetActiveScene().name}");
        if (!reloaded) return;
        await pt.Seconds(0.5f);
        Diagnose(pt, "after-shutdown");

        if (!await pt.StartSinglePlayer()) return;
        Diagnose(pt, "second-session");
        await MoveRight(pt, "second");
        await pt.Seconds(0.5f);
    }

    private static async Task<bool> MoveRight(Playtest pt, string label)
    {
        var registry = pt.Resolve<NetworkEntityRegistry>();
        PlayerNetworkEntityComponent player = null;
        bool spawned = await pt.Until(() =>
            (player = registry.GetByType(PlayerNetworkEntityConstants.Player).OfType<PlayerNetworkEntityComponent>().FirstOrDefault()) != null,
            pt.TimeoutSeconds);
        pt.Check($"{label}.player_spawned", spawned, spawned ? player.name : "no player entity");
        if (!spawned) return false;

        Vector3 start = player.transform.position;
        pt.Pad.Stick(Vector2.right);
        await pt.Seconds(0.8f);
        pt.Pad.Neutral();
        await pt.Seconds(0.3f);
        float dx = player.transform.position.x - start.x;
        pt.Check($"{label}.input_move_right", dx > 0.5f, $"dx={Playtest.F(dx)}");
        pt.CaptureCamera($"{label}-moved");
        return dx > 0.5f;
    }

    private static void Diagnose(Playtest pt, string label)
    {
        var context = Object.FindFirstObjectByType<SceneContext>();
        var reader = context?.Container.Resolve<ILocalInputReader>();
        object actions = reader?.GetType().GetField("_inputActions", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(reader);
        var sceneFlow = ProjectContext.Instance.Container.Resolve<ISceneFlowService>();
        var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(i => SceneManager.GetSceneAt(i).name);
        var registry = context?.Container.Resolve<NetworkEntityRegistry>();
        pt.Sample($"diag.{label}",
            $"sceneContext={context?.GetInstanceID()} reader={reader?.GetHashCode()} inputInitialized={actions != null} " +
            $"sceneFlowCurrent={(sceneFlow.CurrentSceneDefinition != null ? sceneFlow.CurrentSceneDefinition.name : "null")} " +
            $"registry={registry?.GetHashCode()} players={registry?.GetByType(PlayerNetworkEntityConstants.Player).Count} " +
            $"scenes=[{string.Join(",", scenes)}] runners={NetworkRunner.Instances.Count}");
    }
}

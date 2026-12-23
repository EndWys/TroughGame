// Smoke scenario for Scene_TechnicalPrototype: the real start path, a spawned player that reacts to
// device-level input (I1, virtual gamepad), and a clean console. Run with Invoke-Playtest.ps1.
using System.Linq;
using System.Threading.Tasks;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;

        var registry = pt.Resolve<NetworkEntityRegistry>();
        PlayerNetworkEntityComponent player = null;
        bool spawned = await pt.Until(() =>
            (player = registry.GetByType(PlayerNetworkEntityConstants.Player).OfType<PlayerNetworkEntityComponent>().FirstOrDefault()) != null,
            pt.TimeoutSeconds);
        pt.Check("player.spawned", spawned, spawned ? player.name : "no player entity");
        if (!spawned) return;
        pt.CaptureCamera("01-started");

        Vector3 start = player.transform.position;
        int ticksBefore = pt.Tick;
        pt.Pad.Stick(Vector2.right);
        await pt.Seconds(0.8f, _ => pt.Sample("position", Playtest.F(player.transform.position)));
        pt.Pad.Neutral();
        await pt.Seconds(0.3f);
        float dx = player.transform.position.x - start.x;
        pt.Check("simulation.ticks", pt.Tick > ticksBefore, $"ticks {ticksBefore} -> {pt.Tick}");
        pt.Check("input.move_right", dx > 0.5f, $"dx={Playtest.F(dx)}");

        uint executionBefore = player.CombatAction.ExecutionId;
        var phases = new System.Collections.Generic.List<string>();
        string last = null;
        await pt.Pad.Tap(GamepadButton.West);
        bool attacked = await pt.Until(() => player.CombatAction.ExecutionId != executionBefore, 1f,
            () => Track(player, phases, ref last, pt));
        await pt.Seconds(1.2f, _ => Track(player, phases, ref last, pt));
        pt.Check("input.attack_executes", attacked, $"execution {executionBefore} -> {player.CombatAction.ExecutionId}");
        // Preparation lasts a few ticks, so frame sampling may miss it.
        pt.Check("attack.phase_order", phases.Where(p => p == "Active" || p == "Recovery").SequenceEqual(new[] { "Active", "Recovery" }),
            string.Join(">", phases));
        pt.CaptureCamera("02-after-attack");
        await pt.Seconds(1f);
    }

    private static void Track(PlayerNetworkEntityComponent player, System.Collections.Generic.List<string> phases, ref string last, Playtest pt)
    {
        string phase = player.GetComponentInChildren<PlayerEntityStateMachine>().CurrentActionPhase.ToString();
        if (phase == last) return;
        phases.Add(phase);
        last = phase;
        pt.Sample("attack.phase", phase);
    }
}

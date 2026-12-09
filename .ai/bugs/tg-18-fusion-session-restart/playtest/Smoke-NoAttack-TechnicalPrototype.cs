// tg-18 CASE-04 (adapted): the stock Smoke-TechnicalPrototype.cs does not compile on this branch because it
// uses PlayerNetworkEntityComponent.ActionState/ActionSnapshot (attack action), which do not exist here.
// This copy keeps everything else: real start path, spawned player, tick advance, I1 gamepad move, clean console.
using System.Linq;
using System.Threading.Tasks;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;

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
        pt.CaptureCamera("02-moved");
        await pt.Seconds(1f);
    }
}

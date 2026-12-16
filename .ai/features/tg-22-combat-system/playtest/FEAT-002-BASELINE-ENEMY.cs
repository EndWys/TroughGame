// FEAT-002 BASELINE (HEAD 4181d1e, before enemy state machine replacement). Enemy chase, player stationary, Solo, input level I3.
// Spawns the Enemy at consecutive spawn points (round-robin, up to 3 phases; DespawnEnemies between phases) and records per phase:
// spawn distance to player, time to first position change, time to stop, stop distance, behaviour state, target id.
// Observables common to old/new code only.
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I3");
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;
        int me = pt.Runner.LocalPlayer.PlayerId;
        Fusion.NetworkObject pobj = null;
        bool spawned = await pt.Until(() => (pobj = pt.PlayerObject(me)) != null, pt.TimeoutSeconds);
        pt.Check("player_spawned", spawned);
        if (!spawned) return;
        await pt.Seconds(1f);
        var registry = pt.Resolve<NetworkEntityRegistry>();
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        pt.Check("spawner_found", spawner != null);
        if (spawner == null) return;
        pt.Check("registry_empty_before", registry.GetByType(EnemyNetworkEntityConstants.Enemy).Count == 0);
        Vector3 playerPos = pobj.transform.position;
        pt.Note($"player_pos={Playtest.F(playerPos)}");

        for (int phase = 0; phase < 3; phase++)
        {
            string k = $"p{phase}.";
            pt.Check(k + "spawn_called", spawner.SpawnEnemy());
            EnemyNetworkEntityComponent e = null;
            bool found = await pt.Until(() => (e = registry.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().FirstOrDefault()) != null, 5f);
            pt.Check(k + "enemy_in_registry", found);
            if (!found) return;
            await Playtest.NextFrame();
            Vector3 start = e.transform.position;
            pt.Sample(k + "spawn_pos", Playtest.F(start));
            pt.Sample(k + "start_distance", Playtest.F(Vector3.Distance(start, playerPos)));
            float t0 = Time.realtimeSinceStartup; int tick0 = pt.Tick;
            float tMove = -1f; int tickMove = -1;
            bool moved = await pt.Until(() =>
            {
                if (tMove < 0 && Vector3.Distance(e.transform.position, start) > 0.01f) { tMove = Time.realtimeSinceStartup - t0; tickMove = pt.Tick - tick0; }
                return tMove >= 0;
            }, 10f);
            pt.Check(k + "enemy_moved", moved, $"time_to_first_move={Playtest.F(tMove)}s ticks={tickMove}");
            pt.Sample(k + "time_to_first_move_s", Playtest.F(tMove));
            pt.Sample(k + "ticks_to_first_move", tickMove);

            Vector3 last = e.transform.position; float stableSince = Time.realtimeSinceStartup; float tEnd = Time.realtimeSinceStartup + 25f;
            float firstStop = -1f;
            while (Time.realtimeSinceStartup < tEnd)
            {
                await pt.Seconds(0.1f);
                Vector3 cur = e.transform.position;
                if (Vector3.Distance(cur, last) > 0.005f) { last = cur; stableSince = Time.realtimeSinceStartup; }
                else if (Time.realtimeSinceStartup - stableSince >= 2f) { firstStop = stableSince - t0; break; }
                pt.Sample(k + "chase.frame", $"t={Playtest.F(Time.realtimeSinceStartup - t0)} pos={Playtest.F(cur)} dist={Playtest.F(Vector3.Distance(cur, playerPos))}");
            }
            pt.Check(k + "enemy_stopped", firstStop >= 0, $"stopped_at={Playtest.F(firstStop)}s since spawn");
            Vector3 fin = e.transform.position;
            pt.Sample(k + "stop_distance", Playtest.F(Vector3.Distance(fin, playerPos)));
            pt.Sample(k + "time_to_stop_s", Playtest.F(firstStop));
            pt.Sample(k + "final_pos", Playtest.F(fin));
            pt.Sample(k + "behaviour_state", e.CurrentBehaviourState.ToString());
            pt.Sample(k + "target_id", e.TargetEntityId.ToString());
            pt.Check(k + "target_assigned", e.TargetEntityId.IsValid, $"target={e.TargetEntityId} behaviour={e.CurrentBehaviourState}");
            pt.Sample(k + "player_moved_by", Playtest.F(Vector3.Distance(playerPos, pobj.transform.position)));

            spawner.DespawnEnemies();
            bool gone = await pt.Until(() => registry.GetByType(EnemyNetworkEntityConstants.Enemy).Count == 0, 5f);
            pt.Check(k + "registry_empty_after_despawn", gone);
            if (!gone) return;
            await pt.Seconds(0.3f);
        }
    }
}

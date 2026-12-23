// FEAT-002 CASE-005. Solo Enemy chases: baseline measurements (FEAT-002-BASELINE-ENEMY) plus CurrentEntityState Idle -> Locomotion. Level I3.
// Expected (baseline tolerances): first position change <= 0.2 s; stop <= 0.8 s; stop distance 0.414 +/- 0.05; behaviour Chasing;
// target Player:0; registry empty after DespawnEnemies; player not moved.
using System.Collections.Generic;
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
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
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
            float t0 = Time.realtimeSinceStartup; int tick0 = pt.Tick;
            pt.Check(k + "spawn_called", spawner.SpawnEnemy());
            var e = registry.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().FirstOrDefault();
            if (e == null) await pt.Until(() => (e = registry.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().FirstOrDefault()) != null, 5f);
            pt.Check(k + "enemy_in_registry", e != null);
            if (e == null) return;
            var states = new List<EnemyEntityState>();
            var previousAtFirst = e.PreviousEntityState;
            void Watch() { if (states.Count == 0 || states[states.Count - 1] != e.CurrentEntityState) states.Add(e.CurrentEntityState); }
            Watch();
            Vector3 start = e.transform.position;
            var machine = e.GetComponentInChildren<EnemyEntityStateMachine>();
            pt.Check(k + "entity_state_machine_available", machine != null && machine.IsComponentAvailable);
            float tMove = -1f; int tickMove = -1;
            bool moved = await pt.Until(() =>
            {
                Watch();
                if (tMove < 0 && Vector3.Distance(e.transform.position, start) > 0.01f) { tMove = Time.realtimeSinceStartup - t0; tickMove = pt.Tick - tick0; }
                return tMove >= 0;
            }, 10f);
            pt.Check(k + "first_move_within_0.2s", moved && tMove <= 0.2f, $"time_to_first_move={Playtest.F(tMove)}s ticks={tickMove} (baseline 0.01-0.058s, 2-4 ticks)");

            Vector3 last = e.transform.position; float stableSince = Time.realtimeSinceStartup; float tEnd = Time.realtimeSinceStartup + 25f;
            float firstStop = -1f;
            while (Time.realtimeSinceStartup < tEnd)
            {
                await pt.Seconds(0.1f, _ => Watch());
                Vector3 cur = e.transform.position;
                if (Vector3.Distance(cur, last) > 0.005f) { last = cur; stableSince = Time.realtimeSinceStartup; }
                else if (Time.realtimeSinceStartup - stableSince >= 2f) { firstStop = stableSince - t0; break; }
                pt.Sample(k + "chase.frame", $"t={Playtest.F(Time.realtimeSinceStartup - t0)} pos={Playtest.F(cur)} state={e.CurrentEntityState}");
            }
            pt.Check(k + "stopped_within_0.8s", firstStop >= 0 && firstStop <= 0.8f, $"stopped_at={Playtest.F(firstStop)}s (baseline 0.363-0.429)");
            float stopDistance = Vector3.Distance(e.transform.position, playerPos);
            pt.Check(k + "stop_distance_0.414", Mathf.Abs(stopDistance - 0.414f) <= 0.05f, $"stop_distance={Playtest.F(stopDistance)} (baseline 0.414+/-0.05) final={Playtest.F(e.transform.position)}");
            string sequence = string.Join(">", states);
            pt.Sample(k + "entity_state_sequence", sequence);
            bool idleThenLoco = (states.Count >= 2 && states[0] == EnemyEntityState.Idle && states[1] == EnemyEntityState.Locomotion)
                || (states[0] == EnemyEntityState.Locomotion && previousAtFirst == EnemyEntityState.Idle);
            pt.Check(k + "entity_state_idle_to_locomotion", idleThenLoco, $"sequence={sequence} previous_at_first={previousAtFirst} final={e.CurrentEntityState} final_previous={e.PreviousEntityState}");
            pt.Check(k + "no_dash_state", !states.Contains(EnemyEntityState.Dash), sequence);
            pt.Check(k + "behaviour_chasing", e.CurrentBehaviourState == EnemyBehaviourStateType.Chasing, e.CurrentBehaviourState.ToString());
            pt.Check(k + "target_player0", e.TargetEntityId.ToString() == "Player:0", e.TargetEntityId.ToString());
            float playerMoved = Vector3.Distance(playerPos, pobj.transform.position);
            pt.Check(k + "player_not_moved", playerMoved < 0.01f, Playtest.F(playerMoved));
            if (phase == 0) pt.CaptureCamera("enemy_stopped");

            spawner.DespawnEnemies();
            bool gone = await pt.Until(() => registry.GetByType(EnemyNetworkEntityConstants.Enemy).Count == 0, 5f);
            pt.Check(k + "registry_empty_after_despawn", gone);
            if (!gone) return;
            await pt.Seconds(0.3f);
        }
    }
}

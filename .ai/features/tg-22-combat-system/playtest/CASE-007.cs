// FEAT-002 CASE-007. Solo despawn/respawn of Enemy and Dash Enemy. Level I3.
// Expected: DespawnEnemies empties the registry and removes the enemy objects; respawn gives new enemies with new ids,
// entity state Idle -> Locomotion, component available, they move; console clean.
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
        var seenIds = new HashSet<string>();
        List<EnemyNetworkEntityComponent> All() => registry.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();

        for (int cycle = 0; cycle < 3; cycle++)
        {
            string k = $"c{cycle}.";
            pt.Check(k + "registry_empty_before", All().Count == 0);
            pt.Check(k + "spawn_enemy", spawner.SpawnEnemy());
            pt.Check(k + "spawn_dash_enemy", spawner.SpawnDashEnemy());
            if (All().Count < 2) await pt.Until(() => All().Count == 2, 5f);
            var list = All();
            pt.Check(k + "two_enemies_in_registry", list.Count == 2, $"count={list.Count}");
            if (list.Count != 2) return;
            var states = list.ToDictionary(x => x, x => new List<EnemyEntityState> { x.CurrentEntityState });
            var previousAtFirst = list.ToDictionary(x => x, x => x.PreviousEntityState);
            var starts = list.ToDictionary(x => x, x => x.transform.position);
            var moved = new HashSet<EnemyNetworkEntityComponent>();
            void Watch()
            {
                foreach (var x in list)
                {
                    if (states[x][states[x].Count - 1] != x.CurrentEntityState) states[x].Add(x.CurrentEntityState);
                    if (Vector3.Distance(x.transform.position, starts[x]) > 0.01f) moved.Add(x);
                }
            }
            await pt.Seconds(2f, _ => Watch());
            for (int n = 0; n < list.Count; n++)
            {
                var x = list[n];
                string id = x.EntityId.ToString();
                pt.Check(k + $"e{n}.new_id", x.EntityId.IsValid && seenIds.Add(id), $"id={id}");
                var s = states[x];
                string seq = string.Join(">", s);
                bool ok = (s.Count >= 2 && s[0] == EnemyEntityState.Idle && s[1] == EnemyEntityState.Locomotion)
                    || (s[0] == EnemyEntityState.Locomotion && previousAtFirst[x] == EnemyEntityState.Idle);
                pt.Check(k + $"e{n}.idle_to_locomotion", ok, $"sequence={seq} previous_at_first={previousAtFirst[x]} now={x.CurrentEntityState}");
                var machine = x.GetComponentInChildren<EnemyEntityStateMachine>();
                pt.Check(k + $"e{n}.component_available", machine != null && machine.IsComponentAvailable);
                pt.Check(k + $"e{n}.moved", moved.Contains(x), Playtest.F(x.transform.position));
                pt.Check(k + $"e{n}.chasing_player0", x.CurrentBehaviourState == EnemyBehaviourStateType.Chasing && x.TargetEntityId.ToString() == "Player:0", $"{x.CurrentBehaviourState} {x.TargetEntityId}");
            }
            int despawned = spawner.DespawnEnemies();
            pt.Check(k + "despawned_two", despawned == 2, $"despawned={despawned}");
            bool gone = await pt.Until(() => All().Count == 0, 5f);
            pt.Check(k + "registry_empty_after_despawn", gone, $"count={All().Count}");
            pt.Check(k + "no_enemy_ids_left", !registry.EntitiesById.Keys.Any(i => seenIds.Contains(i.ToString())), string.Join(",", registry.EntitiesById.Keys));
            await pt.Seconds(0.5f);
            int left = Object.FindObjectsByType<EnemyNetworkEntityComponent>(FindObjectsSortMode.None).Length;
            pt.Check(k + "no_enemy_objects_left", left == 0, $"left={left}");
        }
    }
}

// FEAT-006 CASE-012 (N4). Host + Client (-Network, ideal). Run LAST in the batch: it permanently kills the client player (no revive before FEAT-016).
// I3 on the host (TryApplyDamage(5) on the client player until it dies; expected accepted hits = ceil(HP/5), 20 from full HP 100),
// I1 on the client (stick right + West attack + South dodge pressed after death).
// Expected: two enemies are first targeting the client player (placed next to it). After the lethal hit the client player is
//  Health 0 / PlayerEntityState.Dead on BOTH peers; a dead player accepts no more damage; client input after death neither moves the
//  player (position within 0.05), nor leaves Dead, nor attacks (an enemy pinned in front keeps 50 HP, probe HasHitbox false);
//  both enemies switch their TargetEntityId to the Host player (and not the client's) on both peers. Consoles clean.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static NetworkEntityRegistry Reg;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static EnemyNetworkEntityComponent Enemy(string id) => Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
    static void Place(Transform t, Vector3 p) { t.position = p; Physics2D.SyncTransforms(); }

    static async Task<bool> Setup(Playtest pt)
    {
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return false;
        if (!await pt.StartNetwork()) return false;
        pt.Publish("pid." + pt.Role, pt.Runner.LocalPlayer.PlayerId);
        int hid = int.Parse(await pt.WaitValue("pid.host"), CultureInfo.InvariantCulture);
        int cid = int.Parse(await pt.WaitValue("pid.client"), CultureInfo.InvariantCulture);
        Fusion.NetworkObject ho = null, co = null;
        bool ok = await pt.Until(() => (ho = pt.PlayerObject(hid)) != null && (co = pt.PlayerObject(cid)) != null
            && ho.GetComponent<PlayerNetworkEntityComponent>() != null && co.GetComponent<PlayerNetworkEntityComponent>() != null, 15f);
        pt.Check(pt.Role + ".players_visible", ok, $"host id {hid}, client id {cid}");
        if (!ok) return false;
        HostP = ho.GetComponent<PlayerNetworkEntityComponent>(); ClientP = co.GetComponent<PlayerNetworkEntityComponent>();
        Reg = pt.Resolve<NetworkEntityRegistry>();
        return true;
    }

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I3 (host kills client player) + I1 (client input after death)");
        if (!await Setup(pt)) return;
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    static async Task Host(Playtest pt)
    {
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 5f);
        pt.Check("host.client_alive_before", !ClientP.IsDead && ClientP.CurrentState != PlayerEntityState.Dead, $"hp={ClientP.Health} state={ClientP.CurrentState}");
        pt.Check("host.two_enemies_spawned", spawner.SpawnEnemy() && spawner.SpawnEnemy() && await pt.Until(() => Enemies().Count == 2, 5f));
        var es = Enemies();
        if (es.Count != 2) return;
        string cidStr = ClientP.EntityId.ToString(), hidStr = HostP.EntityId.ToString();
        pt.Publish("ids", es[0].EntityId + "," + es[1].EntityId + "," + hidStr + "," + cidStr);
        // Place both enemies next to the client player on the side away from the Host player, so the client is the nearest target.
        Vector3 away = (ClientP.transform.position - HostP.transform.position);
        away = away.sqrMagnitude < 0.01f ? Vector3.right : away.normalized;
        Place(es[0].transform, ClientP.transform.position + away * 0.5f + Vector3.up * 0.15f);
        Place(es[1].transform, ClientP.transform.position + away * 0.5f - Vector3.up * 0.15f);
        bool targetingClient = await pt.Until(() => es.All(e => e.TargetEntityId.ToString() == cidStr), 6f);
        pt.Check("host.enemies_target_client_before", targetingClient, $"{es[0].TargetEntityId}/{es[1].TargetEntityId} client={cidStr}");

        // Lethal damage by direct Host API.
        var hurtbox = ClientP.GetComponentInChildren<CombatHurtboxComponent>();
        int hp0 = ClientP.Health, accepted = 0;
        for (int i = 0; i < 40 && !ClientP.IsDead; i++) if (hurtbox.TryApplyDamage(5)) accepted++;
        int expectedHits = (hp0 + 4) / 5;
        pt.Check("host.client_dead_after_lethal_hits", ClientP.IsDead && ClientP.Health == 0, $"hp0={hp0} accepted={accepted} hp={ClientP.Health}");
        pt.Check("host.accepted_hits_match_hp", accepted == expectedHits && (hp0 != 100 || accepted == 20), $"accepted={accepted} expected={expectedHits}");
        pt.Check("host.dead_player_rejects_damage", !hurtbox.TryApplyDamage(5) && ClientP.Health == 0);
        pt.Check("host.state_dead", await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Dead, 3f), $"state={ClientP.CurrentState}");
        Vector3 deadPos = ClientP.transform.position;
        pt.Publish("dead", "1");

        // The client now presses move/attack/dodge. An enemy is held in front of the dead player: it must not lose HP.
        var victim = es[0];
        var probe = ClientP.GetComponentInChildren<CombatHitProbeComponent>();
        int victimHp = victim.Health;
        await pt.Until(() => pt.Read("client.input_done") != null, 12f, () =>
        {
            if (victim != null && !victim.IsDead) Place(victim.transform, ClientP.transform.position + new Vector3(0.5f, 0f, 0f));
        });
        pt.Check("host.client_input_done", pt.Read("client.input_done") != null);
        pt.Check("host.dead_player_state_stays_dead", ClientP.CurrentState == PlayerEntityState.Dead, $"state={ClientP.CurrentState}");
        pt.Check("host.dead_player_not_moved", Vector3.Distance(deadPos, ClientP.transform.position) < 0.05f, $"moved={Playtest.F(Vector3.Distance(deadPos, ClientP.transform.position))}");
        pt.Check("host.dead_player_did_not_attack", victim.Health == victimHp && !probe.HasHitbox,$"victim hp {victimHp}->{victim.Health} hasHitbox={probe.HasHitbox}");

        // Enemies leave the dead player and target the Host player.
        bool switched = await pt.Until(() => es.All(e => e.TargetEntityId.ToString() == hidStr), 8f);
        pt.Check("host.enemies_target_host_player", switched, $"{es[0].TargetEntityId}/{es[1].TargetEntityId} host={hidStr} client={cidStr}");
        pt.Check("host.enemies_not_targeting_dead_client", es.All(e => e.TargetEntityId.ToString() != cidStr));
        pt.Publish("switched", switched ? "1" : "0");
        await pt.WaitValue("client.final", 10f);
        spawner.DespawnEnemies();
        pt.Check("host.cleanup", await pt.Until(() => Enemies().Count == 0, 5f));
    }

    static async Task Client(Playtest pt)
    {
        string ids = await pt.WaitValue("ids");
        if (ids == null) { pt.Check("client.ids", false); return; }
        var id = ids.Split(',');
        EnemyNetworkEntityComponent a = null, b = null;
        bool seen = await pt.Until(() => (a = Enemy(id[0])) != null && (b = Enemy(id[1])) != null, 10f);
        pt.Check("client.sees_enemies", seen, ids);
        if (!seen) return;
        if (await pt.WaitValue("dead", 30f) == null) { pt.Check("client.dead_signal", false); return; }
        bool dead = await pt.Until(() => ClientP.IsDead && ClientP.CurrentState == PlayerEntityState.Dead, 4f);
        pt.Check("client.sees_own_player_dead", dead, $"hp={ClientP.Health} state={ClientP.CurrentState}");
        Vector3 deadPos = ClientP.transform.position;
        var seenStates = new HashSet<PlayerEntityState>();
        void Rec() => seenStates.Add(ClientP.CurrentState);
        // Input after death: move right, attack, dodge.
        pt.Pad.Stick(Vector2.right);
        await pt.Seconds(0.6f, _ => Rec());
        await pt.Pad.Tap(GamepadButton.West, 0.15f);
        await pt.Seconds(0.5f, _ => Rec());
        await pt.Pad.Tap(GamepadButton.South, 0.15f);
        await pt.Seconds(0.5f, _ => Rec());
        pt.Pad.Neutral();
        pt.Check("client.state_only_dead_after_input", seenStates.Count == 1 && seenStates.Contains(PlayerEntityState.Dead), string.Join(",", seenStates));
        pt.Check("client.dead_player_not_moved", Vector3.Distance(deadPos, ClientP.transform.position) < 0.05f, $"moved={Playtest.F(Vector3.Distance(deadPos, ClientP.transform.position))}");
        pt.Publish("client.input_done", "1");
        bool switched = await pt.Until(() => a.TargetEntityId.ToString() == id[2] && b.TargetEntityId.ToString() == id[2], 10f);
        pt.Check("client.enemies_target_host_player", switched, $"{a.TargetEntityId}/{b.TargetEntityId} host={id[2]}");
        pt.Publish("client.final", "1");
        await pt.Until(() => Enemies().Count == 0, 6f);
    }
}

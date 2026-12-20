// FEAT-008 CASE-034 (N-kill: 20 enemy hits kill the client player). Host + Client (-Network, ideal). Run LAST in the batch: it permanently kills the
// client player (no revive before FEAT-016). Level I3 (Host spawns four Enemies around the client player; no player input).
// Expected: four enemies hit the standing client player until it dies. HP goes 100 -> 0 in steps that are multiples of 5 (sum 100);
//  the client player's ReceivedHitId rises by exactly 20 (20 accepted hits; the lethal one counts); the client player is Dead (HP 0,
//  PlayerEntityState.Dead) on BOTH peers; every enemy then targets the Host player (not the dead client) on both peers. Consoles clean.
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
    const string Level = "I3";
    static NetworkEntityRegistry Reg;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static EnemyNetworkEntityComponent Enemy(string id) => Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
    static void Place(Transform t, Vector3 p) { t.position = p; Physics2D.SyncTransforms(); }
    static bool Alive(UnityEngine.Object o) { var b = o as NetworkBehaviour; return b != null && b.Object != null && b.Object.IsValid; }
    static string Join<T>(IEnumerable<T> items) => string.Join(",", items.Select(i => Convert.ToString(i, CultureInfo.InvariantCulture)));

    static async Task<EnemyNetworkEntityComponent> Spawn(Playtest pt, bool dash)
    {
        var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>();
        var known = Enemies().Select(x => x.EntityId.ToString()).ToList();
        bool ok = dash ? spawner.SpawnDashEnemy() : spawner.SpawnEnemy();
        EnemyNetworkEntityComponent fresh = null;
        bool seen = ok && await pt.Until(() => (fresh = Enemies().FirstOrDefault(x => !known.Contains(x.EntityId.ToString()))) != null, 6f);
        pt.Check("host.spawn_" + (dash ? "dash_enemy" : "enemy"), seen, $"spawned={ok} count={Enemies().Count}");
        return fresh;
    }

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

    static bool IsActor(Transform t) => t.GetComponentInParent<PlayerNetworkEntityComponent>() != null || t.GetComponentInParent<EnemyNetworkEntityComponent>() != null;
    static bool FreeAt(Vector2 p, float r)
    {
        foreach (var c in Physics2D.OverlapCircleAll(p, r)) if (!c.isTrigger && !IsActor(c.transform)) return false;
        return true;
    }

    static async Task<bool> Normalize(Playtest pt)
    {
        var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        bool clean = await pt.Until(() => Enemies().Count == 0, 8f);
        foreach (var p in new[] { HostP, ClientP })
            if (!p.IsDead) { p.SetCombatHealth(new CombatHealthStateModel { Health = 100 }); p.ClearInvulnerability(); p.SetSelectedAttackIndex(0); }
        var runner = pt.Runner;
        bool calm = await pt.Until(() => new[] { HostP, ClientP }.All(p => !p.IsDead && !p.IsHitstunActive
            && (p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion)
            && p.CombatHitReaction.ProtectionTimer.ExpiredOrNotRunning(runner)), 8f);
        bool apart = await Separate(pt, 6f);
        pt.Check("host.normalized", clean && calm && apart, $"enemiesGone={clean} calm={calm} apart={apart} hp={HostP.Health}/{ClientP.Health} dist={Playtest.F(Vector2.Distance(HostP.transform.position, ClientP.transform.position))}");
        return clean && calm && apart;
    }

    static async Task<bool> Separate(Playtest pt, float minDistance)
    {
        if (Vector2.Distance(HostP.transform.position, ClientP.transform.position) >= minDistance) return true;
        Vector2 c = ClientP.transform.position;
        foreach (float dist in new[] { 7f, 6.5f, 6f })
            for (int a = 0; a < 360; a += 20)
            {
                Vector2 d = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
                Vector2 spot = c + d * dist;
                if (!FreeAt(spot, 0.5f) || !FreeAt(spot + Vector2.right * 1.4f, 0.4f)) continue;
                HostP.transform.position = spot;
                Physics2D.SyncTransforms();
                await pt.Seconds(0.4f);
                return Vector2.Distance(HostP.transform.position, ClientP.transform.position) >= minDistance;
            }
        return false;
    }

    static async Task<bool> ClientSync(Playtest pt)
    {
        bool s = await pt.WaitSignal("norm");
        bool v = s && await pt.Until(() => ClientP.Health == 100 && HostP.Health == 100 && !ClientP.IsHitstunActive
            && Vector2.Distance(HostP.transform.position, ClientP.transform.position) >= 5.5f, 10f);
        pt.Check("client.normalized_view", v, $"signal={s} enemies={Enemies().Count} hp={HostP.Health}/{ClientP.Health}");
        return v;
    }

    static void Cleanup(Playtest pt)
    {
        try { if (pt.IsHost && pt.Runner != null && pt.Runner.IsRunning) UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>().DespawnEnemies(); } catch { }
    }

    public static async Task Run(Playtest pt)
    {
        try { await RunBody(pt); } finally { Cleanup(pt); }
    }

    static async Task RunBody(Playtest pt)
    {
        pt.MarkInputLevel(Level);
        if (!await Setup(pt)) return;
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    static async Task Host(Playtest pt)
    {
        if (!await Normalize(pt)) return;
        pt.Signal("norm");
        // Counting starts before the enemies exist: a chasing enemy may reach the client before the placement below.
        uint ev0 = ClientP.CombatHitReaction.ReceivedHitId;
        var series = new List<int> { ClientP.Health };
        void Rec() { if (ClientP.Health != series[series.Count - 1]) series.Add(ClientP.Health); }
        var list = new List<EnemyNetworkEntityComponent>();
        for (int i = 0; i < 4; i++) { var x = await Spawn(pt, false); if (x == null) return; list.Add(x); }
        string cid = ClientP.EntityId.ToString(), hid = HostP.EntityId.ToString();
        pt.Publish("enemies", string.Join(",", list.Select(x => x.EntityId.ToString())) + "|" + hid);
        if (!await pt.WaitSignal("watching")) { pt.Check("host.client_watching", false); return; }
        Vector3 away = ClientP.transform.position - HostP.transform.position;
        away = away.sqrMagnitude < 0.01f ? Vector3.right : away.normalized;
        Vector3 side = new Vector3(-away.y, away.x, 0f);
        Vector3 c = ClientP.transform.position;
        Vector3[] spots = { c + away * 0.5f, c + side * 0.5f, c - side * 0.5f, c + away * 0.5f + side * 0.15f };
        for (int i = 0; i < 4; i++) Place(list[i].transform, spots[i]);
        bool dead = await pt.Until(() => ClientP.IsDead, 90f, Rec);
        await pt.Seconds(0.3f, _ => Rec());
        pt.Check("host.client_player_dead", dead && ClientP.Health == 0, $"hp={ClientP.Health}");
        pt.Check("host.state_dead", await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Dead, 3f), $"state={ClientP.CurrentState}");
        var steps = new List<int>(); for (int i = 1; i < series.Count; i++) steps.Add(series[i - 1] - series[i]);
        pt.Check("host.hp_steps_multiples_of_5_sum_100", steps.Count > 0 && steps.All(s => s > 0 && s % 5 == 0) && steps.Sum() == 100, $"series={Join(series)}");
        uint accepted = ClientP.CombatHitReaction.ReceivedHitId - ev0;
        pt.Check("host.exactly_20_accepted_hits", accepted == 20, $"receivedHitId +{accepted}");
        bool retarget = await pt.Until(() => list.Where(Alive).All(x => x.TargetEntityId.ToString() == hid), 12f);
        pt.Check("host.enemies_target_host_player", retarget, string.Join("/", list.Where(Alive).Select(x => x.TargetEntityId.ToString())) + $" host={hid} client={cid}");
        pt.Check("host.no_enemy_targets_dead_client", list.Where(Alive).All(x => x.TargetEntityId.ToString() != cid));
        pt.Publish("res", Join(series) + "|" + accepted + "|" + (retarget ? "1" : "0"));
        pt.Check("host.client_done", await pt.WaitSignal("client.done", 30f));
        UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>().DespawnEnemies();
        pt.Check("host.cleanup", await pt.Until(() => Enemies().Count == 0, 6f));
    }

    static async Task Client(Playtest pt)
    {
        if (!await ClientSync(pt)) return;
        string ids = await pt.WaitValue("enemies");
        if (ids == null) { pt.Check("client.ids", false); return; }
        var parts = ids.Split('|'); var idList = parts[0].Split(','); string hid = parts[1];
        var list = new List<EnemyNetworkEntityComponent>();
        pt.Check("client.sees_4_enemies", await pt.Until(() => { list = idList.Select(Enemy).Where(Alive).ToList(); return list.Count == 4; }, 10f), ids);
        uint ev0 = ClientP.CombatHitReaction.ReceivedHitId;
        var series = new List<int> { ClientP.Health };
        void Rec() { if (ClientP.Health != series[series.Count - 1]) series.Add(ClientP.Health); }
        pt.Signal("watching");
        await pt.Until(() => { Rec(); return pt.Read("res") != null; }, 100f);
        await pt.Seconds(0.3f, _ => Rec());
        string res = pt.Read("res");
        if (res == null) { pt.Check("client.result_received", false); return; }
        var r = res.Split('|');
        pt.Check("client.sees_own_player_dead", ClientP.IsDead && ClientP.Health == 0 && ClientP.CurrentState == PlayerEntityState.Dead, $"hp={ClientP.Health} state={ClientP.CurrentState}");
        bool decreasing = series.Zip(series.Skip(1), (a, b) => a - b).All(d => d > 0 && d % 5 == 0);
        pt.Check("client.hp_series_100_to_0_in_multiples_of_5", series[0] == 100 && series[series.Count - 1] == 0 && decreasing, $"client={Join(series)} host={r[0]} (sampling may coalesce steps)");
        pt.Check("client.received_hit_id_plus_20", ClientP.CombatHitReaction.ReceivedHitId - ev0 == 20, $"+{ClientP.CombatHitReaction.ReceivedHitId - ev0}");
        var alive = idList.Select(Enemy).Where(Alive).ToList();
        pt.Check("client.enemies_target_host_player", r[2] == "1" && await pt.Until(() => idList.Select(Enemy).Where(Alive).All(x => x.TargetEntityId.ToString() == hid), 8f),
            string.Join("/", alive.Select(x => x.TargetEntityId.ToString())) + $" host={hid}");
        pt.Signal("client.done");
        await pt.Until(() => Enemies().Count == 0, 8f);
    }
}

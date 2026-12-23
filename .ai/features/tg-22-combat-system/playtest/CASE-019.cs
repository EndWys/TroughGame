// FEAT-008 CASE-019 (N1). Host + Client (-Network, ideal). Level I3 (Host spawns/places the enemy; no player input).
// Expected: an Enemy next to the client player (the Host player is far away) attacks three times. Client player HP goes
//  100 -> 95 -> 90 -> 85 (one 5-damage step per execution), the same series on both peers;
//  the enemy's CombatAction.ExecutionId list (one entry per execution) is identical on both peers and has 3 entries;
//  the client peer sees the enemy in state Attack 3 times; the enemy's probe never holds more than one hit per execution;
//  the enemy and the Host player lose no HP.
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

    // Host only: enemies gone, players alive with full HP, selection slot 0, no hitstun/protection, players far apart.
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
        bool v = s && await pt.Until(() => ClientP.Health == 100 && HostP.Health == 100
            && ClientP.SelectedAttackIndex == 0 && HostP.SelectedAttackIndex == 0 && !ClientP.IsHitstunActive
            && Vector2.Distance(HostP.transform.position, ClientP.transform.position) >= 5.5f, 10f);
        pt.Check("client.normalized_view", v, $"signal={s} enemies={Enemies().Count} hp={HostP.Health}/{ClientP.Health} sel={HostP.SelectedAttackIndex}/{ClientP.SelectedAttackIndex} dist={Playtest.F(Vector2.Distance(HostP.transform.position, ClientP.transform.position))}");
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
        var e = await Spawn(pt, false);
        if (e == null) return;
        // Teleporting a chasing enemy next to the target makes its first attack use the pre-teleport move direction (a scenario artifact, not game play):
        // keep the AI disabled while placing, then let it select the target from the settled position.
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        string cid = ClientP.EntityId.ToString();
        pt.Publish("enemy", e.EntityId.ToString());
        if (!await pt.WaitSignal("watching")) { pt.Check("host.client_watching", false); return; }
        Vector3 away = ClientP.transform.position - HostP.transform.position;
        away = away.sqrMagnitude < 0.01f ? Vector3.right : away.normalized;
        Place(e.transform, ClientP.transform.position + away * 0.5f);
        await pt.Seconds(0.3f);
        e.ChangeState(EnemyBehaviourStateType.TargetSelection);
        pt.Check("host.targets_client", await pt.Until(() => e.TargetEntityId.ToString() == cid, 8f), $"target={e.TargetEntityId} client={cid}");
        var probe = e.GetComponentInChildren<CombatHitProbeComponent>();
        var series = new List<int> { ClientP.Health };
        var execs = new List<uint>();
        int maxHit = 0;
        var info = new Dictionary<uint, string>();
        var startHp = new Dictionary<uint, int>();
        bool Rec()
        {
            if (ClientP.Health != series[series.Count - 1]) series.Add(ClientP.Health);
            if (e.CombatAction.ActionId != 0 && !execs.Contains(e.CombatAction.ExecutionId))
            {
                execs.Add(e.CombatAction.ExecutionId);
                startHp[e.CombatAction.ExecutionId] = ClientP.Health;
                info[e.CombatAction.ExecutionId] = $"start dist={Playtest.F(Vector2.Distance(e.transform.position, ClientP.transform.position))} dir={Playtest.F((Vector3)e.CombatAction.Direction)} hp={ClientP.Health}";
            }
            if (e.CombatAction.ActionId != 0 && info.ContainsKey(e.CombatAction.ExecutionId)) info[e.CombatAction.ExecutionId] = info[e.CombatAction.ExecutionId].Split(new[] { " end hp=" }, StringSplitOptions.None)[0] + $" end hp={ClientP.Health} state={e.CurrentEntityState}";
            maxHit = Math.Max(maxHit, probe.HitCount);
            return ClientP.Health <= 85;
        }
        bool three = await pt.Until(Rec, 25f);
        int enemyHp = e.Health;
        UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>().DespawnEnemies();
        await pt.Seconds(1.5f, _ => { if (Alive(e)) Rec(); });
        string s = Join(series), x = Join(execs);
        foreach (var kv in info) pt.Note($"execution {kv.Key}: {kv.Value}");
        pt.Check("host.hp_series_100_95_90_85", three && s == "100,95,90,85", s);
        pt.Check("host.three_executions", execs.Count == 3, x);
        pt.Check("host.one_hit_per_execution", maxHit == 1, $"maxHitCount={maxHit}");
        pt.Check("host.enemy_unhurt", enemyHp == 50, $"enemyHp={enemyHp}");
        pt.Check("host.host_player_unhurt", HostP.Health == 100, $"hp={HostP.Health}");
        pt.Publish("res", s + "|" + x);
        pt.Check("host.client_done", await pt.WaitSignal("client.done"));
    }

    static async Task Client(Playtest pt)
    {
        if (!await ClientSync(pt)) return;
        string id = await pt.WaitValue("enemy");
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 8f), id);
        if (e == null) return;
        var series = new List<int> { ClientP.Health };
        var execs = new List<uint>();
        int attacks = 0; bool prev = false;
        void Rec()
        {
            if (ClientP.Health != series[series.Count - 1]) series.Add(ClientP.Health);
            if (Alive(e))
            {
                if (e.CombatAction.ActionId != 0 && !execs.Contains(e.CombatAction.ExecutionId)) execs.Add(e.CombatAction.ExecutionId);
                bool a = e.CurrentEntityState == EnemyEntityState.Attack;
                if (a && !prev) attacks++;
                prev = a;
            }
        }
        pt.Signal("watching");
        await pt.Until(() => { Rec(); return pt.Read("res") != null; }, 40f);
        await pt.Seconds(0.4f, _ => Rec());
        string res = pt.Read("res");
        if (res == null) { pt.Check("client.result_received", false); return; }
        var parts = res.Split('|');
        pt.Check("client.hp_series_equal_host", Join(series) == parts[0], $"client={Join(series)} host={parts[0]}");
        pt.Check("client.execution_ids_equal_host", Join(execs) == parts[1], $"client={Join(execs)} host={parts[1]}");
        pt.Check("client.saw_attack_state_3_times", attacks == 3, $"attacks={attacks}");
        pt.Check("client.host_player_unhurt_view", HostP.Health == 100);
        pt.Signal("client.done");
    }
}

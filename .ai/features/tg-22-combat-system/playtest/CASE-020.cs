// FEAT-008 CASE-020 (N2). Host + Client (-Network, ideal). Level I3: the Host scripts the client player's invulnerability with
// the same API the Dodge state uses (StartInvulnerability); a real client Dodge is not aligned with the enemy's 6-tick Active window.
// Expected, one enemy executing the short attack (42 ticks: Preparation 18, Active 6, Recovery 18) three times on the client player:
//  step 0 control (no protection): HP -5 and one received-hit event;
//  step 1 invulnerability from the start of the execution to tick 30 (covers Active): HP unchanged, no received-hit event, probe no hit;
//  step 2 invulnerability that ends at tick 12 (before Active; "Dodge Recovery/outside"): HP -5 and one received-hit event.
// Both peers see the same HP and ReceivedHitId series.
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
    static bool Alive(UnityEngine.Object o) => o != null;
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
        string cid = ClientP.EntityId.ToString();
        pt.Publish("enemy", e.EntityId.ToString());
        if (!await pt.WaitSignal("watching")) { pt.Check("host.client_watching", false); return; }
        Vector3 away = ClientP.transform.position - HostP.transform.position;
        away = away.sqrMagnitude < 0.01f ? Vector3.right : away.normalized;
        Place(e.transform, ClientP.transform.position + away * 0.5f);
        pt.Check("host.targets_client", await pt.Until(() => e.TargetEntityId.ToString() == cid, 8f), $"target={e.TargetEntityId} client={cid}");
        var probe = e.GetComponentInChildren<CombatHitProbeComponent>();
        var hpSeries = new List<int> { ClientP.Health };
        var evSeries = new List<uint> { ClientP.CombatHitReaction.ReceivedHitId };
        void Rec()
        {
            if (ClientP.Health != hpSeries[hpSeries.Count - 1]) hpSeries.Add(ClientP.Health);
            if (ClientP.CombatHitReaction.ReceivedHitId != evSeries[evSeries.Count - 1]) evSeries.Add(ClientP.CombatHitReaction.ReceivedHitId);
        }
        uint last = e.CombatAction.ExecutionId;
        for (int step = 0; step < 3; step++)
        {
            bool started = await pt.Until(() => e.CurrentEntityState == EnemyEntityState.Attack && e.CombatAction.ExecutionId != last, 10f, Rec);
            last = e.CombatAction.ExecutionId;
            int total = 42, elapsed = total - e.ActionRemainingTicks;
            pt.Check($"host.step{step}.caught_execution_start", started && elapsed >= 0 && elapsed <= 12, $"started={started} elapsedTicks={elapsed}");
            int hp0 = ClientP.Health; uint ev0 = ClientP.CombatHitReaction.ReceivedHitId;
            if (step == 1) ClientP.StartInvulnerability(0, 30 - elapsed);
            else if (step == 2) ClientP.StartInvulnerability(0, Math.Max(1, 12 - elapsed));
            await pt.Until(() => e.CurrentEntityState != EnemyEntityState.Attack, 4f, Rec);
            await pt.Seconds(0.15f, _ => Rec());
            int dHp = hp0 - ClientP.Health; uint dEv = ClientP.CombatHitReaction.ReceivedHitId - ev0;
            int expectedHp = step == 1 ? 0 : 5; uint expectedEv = step == 1 ? 0u : 1u;
            pt.Check($"host.step{step}.hp_change_{expectedHp}", dHp == expectedHp, $"hp {hp0}->{ClientP.Health}");
            pt.Check($"host.step{step}.hit_events_{expectedEv}", dEv == expectedEv, $"events {ev0}->{ClientP.CombatHitReaction.ReceivedHitId}");
            if (step == 1) pt.Check("host.step1.probe_had_no_hit", probe.HitCount == 0, $"hitCount={probe.HitCount}");
        }
        UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>().DespawnEnemies();
        await pt.Seconds(0.5f, _ => Rec());
        pt.Publish("res", Join(hpSeries) + "|" + Join(evSeries));
        pt.Check("host.client_done", await pt.WaitSignal("client.done"));
    }

    static async Task Client(Playtest pt)
    {
        if (!await ClientSync(pt)) return;
        string id = await pt.WaitValue("enemy");
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 8f), id);
        if (e == null) return;
        var hpSeries = new List<int> { ClientP.Health };
        var evSeries = new List<uint> { ClientP.CombatHitReaction.ReceivedHitId };
        void Rec()
        {
            if (ClientP.Health != hpSeries[hpSeries.Count - 1]) hpSeries.Add(ClientP.Health);
            if (ClientP.CombatHitReaction.ReceivedHitId != evSeries[evSeries.Count - 1]) evSeries.Add(ClientP.CombatHitReaction.ReceivedHitId);
        }
        pt.Signal("watching");
        await pt.Until(() => { Rec(); return pt.Read("res") != null; }, 45f);
        await pt.Seconds(0.4f, _ => Rec());
        string res = pt.Read("res");
        if (res == null) { pt.Check("client.result_received", false); return; }
        var parts = res.Split('|');
        pt.Check("client.hp_series_equal_host", Join(hpSeries) == parts[0], $"client={Join(hpSeries)} host={parts[0]}");
        pt.Check("client.received_hit_events_equal_host", Join(evSeries) == parts[1], $"client={Join(evSeries)} host={parts[1]}");
        pt.Signal("client.done");
    }
}

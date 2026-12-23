// FEAT-008 CASE-021 (N3 + dash vs invulnerability). Host + Client (-Network, ideal). Level I3 (Host places players and enemy, scripts the
// invulnerability with StartInvulnerability).
// Expected: a Dash Enemy dashes along a free line at the client player (the Host player stands off the line).
//  Part A: Dash state seen on the client, client HP -5 exactly once over the whole action on both peers, probe HitCount 1, the Host
//   player unhurt, ActionId 101, displacement about 2.5.
//  Part B (a second Dash Enemy; client invulnerable for the whole flight): client HP unchanged, probe HitCount 0, Dash state still seen.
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
    static void Place(Transform t, Vector3 p) { t.position = p; Physics2D.SyncTransforms(); }
    static string N(float v) => v.ToString("R", CultureInfo.InvariantCulture);
    static float Pf(string s) => float.Parse(s, CultureInfo.InvariantCulture);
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
    static bool FindLine(Vector2 o, bool lateral, out Vector2 dir)
    {
        for (int a = 0; a < 360; a += 15)
        {
            Vector2 d = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
            Vector2 perp = new Vector2(-d.y, d.x);
            bool ok = true;
            foreach (var h in Physics2D.CircleCastAll(o, 0.3f, d, 5f)) if (h.collider != null && !h.collider.isTrigger && !IsActor(h.collider.transform)) ok = false;
            foreach (float dist in new[] { 0.3f, 2f, 3.4f, 3.75f, 4.5f }) if (!FreeAt(o + d * dist, 0.3f)) ok = false;
            if (lateral && !FreeAt(o + d * 3.4f + perp * 1.6f, 0.3f)) ok = false;
            if (ok) { dir = d; return true; }
        }
        dir = default;
        return false;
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
        pt.Check("host.normalized", clean && calm, $"enemiesGone={clean} calm={calm} hp={HostP.Health}/{ClientP.Health}");
        return clean && calm;
    }

    static async Task<bool> ClientSync(Playtest pt)
    {
        bool s = await pt.WaitSignal("norm");
        bool v = s && await pt.Until(() => ClientP.Health == 100 && HostP.Health == 100 && !ClientP.IsHitstunActive, 10f);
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
        if (!await DashRunHost(pt, "A", false, false)) return;
        await DashRunHost(pt, "B", false, true);
    }

    static async Task Client(Playtest pt)
    {
        if (!await ClientSync(pt)) return;
        if (!await DashRunClient(pt, "A", false, false)) return;
        await DashRunClient(pt, "B", false, true);
    }

    // One Dash Enemy run on a free straight line. Players are placed first (teleported by the Host and confirmed on the client),
    // then the enemy is spawned and put at the line origin, 3.4 from the nearest player.
    static async Task<bool> DashRunHost(Playtest pt, string tag, bool both, bool invul)
    {
        var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);
        foreach (var p in new[] { HostP, ClientP }) { p.SetCombatHealth(new CombatHealthStateModel { Health = 100 }); p.ClearInvulnerability(); }
        var runner = pt.Runner;
        await pt.Until(() => new[] { HostP, ClientP }.All(p => !p.IsHitstunActive && p.CombatHitReaction.ProtectionTimer.ExpiredOrNotRunning(runner)), 6f);
        Vector2 o = ClientP.transform.position;
        Vector2 dir;
        bool found = FindLine(o, !both, out dir);
        if (!found) { o = HostP.transform.position; found = FindLine(o, !both, out dir); }
        pt.Check($"host.{tag}.free_line", found, $"origin={Playtest.F((Vector3)o)}");
        if (!found) return false;
        Vector2 perp = new Vector2(-dir.y, dir.x);
        Vector2 hostSpot = both ? o + dir * 3.4f : o + dir * 3.4f + perp * 1.6f;
        Vector2 clientSpot = both ? o + dir * 3.75f : o + dir * 3.4f;
        HostP.transform.position = hostSpot; ClientP.transform.position = clientSpot;
        Physics2D.SyncTransforms();
        pt.Publish($"{tag}.spots", $"{N(hostSpot.x)}|{N(hostSpot.y)}|{N(clientSpot.x)}|{N(clientSpot.y)}");
        pt.Check($"host.{tag}.client_saw_spots", await pt.WaitSignal($"{tag}.placed", 12f));
        pt.Check($"host.{tag}.players_kept_spots", Vector2.Distance(HostP.transform.position, hostSpot) < 0.2f && Vector2.Distance(ClientP.transform.position, clientSpot) < 0.2f,
            $"host={Playtest.F(HostP.transform.position)} client={Playtest.F(ClientP.transform.position)}");
        var e = await Spawn(pt, true);
        if (e == null) return false;
        Place(e.transform, o);
        var probe = e.GetComponentInChildren<CombatHitProbeComponent>();
        bool dashed = await pt.Until(() => e.CurrentEntityState == EnemyEntityState.Dash, 20f);
        pt.Check($"host.{tag}.dash_started", dashed, $"state={e.CurrentEntityState} target={e.TargetEntityId} client={ClientP.EntityId} host={HostP.EntityId}");
        if (!dashed) return false;
        int elapsed = 75 - e.ActionRemainingTicks;
        if (invul) ClientP.StartInvulnerability(0, 70 - elapsed);
        int h0 = HostP.Health, c0 = ClientP.Health, maxHit = 0;
        ushort actionId = e.CombatAction.ActionId;
        Vector3 start = e.transform.position;
        await pt.Until(() => e.CurrentEntityState != EnemyEntityState.Dash, 6f, () => maxHit = Math.Max(maxHit, probe.HitCount));
        Vector3 end = e.transform.position;
        int exitHostHp = HostP.Health, exitClientHp = ClientP.Health;
        spawner.DespawnEnemies();
        await pt.Seconds(0.6f);
        float disp = Vector3.Distance(start, end);
        pt.Check($"host.{tag}.dash_action_id_101", actionId == 101, $"actionId={actionId}");
        pt.Check($"host.{tag}.displacement_about_2.5", disp >= 2.2f && disp <= 3.0f, $"displacement={Playtest.F(disp)} (Dash state start to end)");
        int expectClient = invul ? 0 : 5, expectHost = both ? 5 : 0;
        pt.Check($"host.{tag}.client_hp_change_{expectClient}", c0 - exitClientHp == expectClient, $"{c0}->{exitClientHp}");
        pt.Check($"host.{tag}.host_hp_change_{expectHost}", h0 - exitHostHp == expectHost, $"{h0}->{exitHostHp}");
        pt.Check($"host.{tag}.no_further_hit_after_flight", ClientP.Health == exitClientHp && HostP.Health == exitHostHp, $"client={ClientP.Health} host={HostP.Health}");
        int expectMax = invul ? 0 : both ? 2 : 1;
        pt.Check($"host.{tag}.probe_hit_count_{expectMax}", maxHit == expectMax, $"maxHitCount={maxHit}");
        pt.Publish($"{tag}.res", $"{h0 - exitHostHp}|{c0 - exitClientHp}|{maxHit}");
        bool done = await pt.WaitSignal($"{tag}.client.done", 20f);
        pt.Check($"host.{tag}.client_done", done);
        return done;
    }

    static async Task<bool> DashRunClient(Playtest pt, string tag, bool both, bool invul)
    {
        string spots = await pt.WaitValue($"{tag}.spots", 40f);
        if (spots == null) { pt.Check($"client.{tag}.spots_received", false); return false; }
        var sp = spots.Split('|').Select(Pf).ToArray();
        Vector2 hs = new Vector2(sp[0], sp[1]), cs = new Vector2(sp[2], sp[3]);
        bool seen = await pt.Until(() => Vector2.Distance(HostP.transform.position, hs) < 0.2f && Vector2.Distance(ClientP.transform.position, cs) < 0.2f, 8f);
        pt.Check($"client.{tag}.players_at_spots", seen, $"host={Playtest.F(HostP.transform.position)} want {Playtest.F((Vector3)hs)} client={Playtest.F(ClientP.transform.position)} want {Playtest.F((Vector3)cs)}");
        var hSeries = new List<int> { HostP.Health }; var cSeries = new List<int> { ClientP.Health };
        var states = new List<EnemyEntityState>();
        void Rec()
        {
            if (HostP.Health != hSeries[hSeries.Count - 1]) hSeries.Add(HostP.Health);
            if (ClientP.Health != cSeries[cSeries.Count - 1]) cSeries.Add(ClientP.Health);
            var e = Enemies().FirstOrDefault();
            if (e != null && Alive(e) && (states.Count == 0 || states[states.Count - 1] != e.CurrentEntityState)) states.Add(e.CurrentEntityState);
        }
        pt.Signal($"{tag}.placed");
        await pt.Until(() => { Rec(); return pt.Read($"{tag}.res") != null; }, 60f);
        await pt.Seconds(0.5f, _ => Rec());
        string res = pt.Read($"{tag}.res");
        if (res == null) { pt.Check($"client.{tag}.result_received", false); return false; }
        var parts = res.Split('|');
        int hostDelta = int.Parse(parts[0], CultureInfo.InvariantCulture), clientDelta = int.Parse(parts[1], CultureInfo.InvariantCulture);
        pt.Check($"client.{tag}.enemy_dash_state_seen", states.Contains(EnemyEntityState.Dash), Join(states));
        pt.Check($"client.{tag}.client_hp_matches_host", 100 - ClientP.Health == clientDelta && cSeries.Count == (clientDelta > 0 ? 2 : 1), $"series={Join(cSeries)} hostDelta={clientDelta}");
        pt.Check($"client.{tag}.host_player_hp_matches_host", 100 - HostP.Health == hostDelta && hSeries.Count == (hostDelta > 0 ? 2 : 1), $"series={Join(hSeries)} hostDelta={hostDelta}");
        pt.Signal($"{tag}.client.done");
        return true;
    }
}

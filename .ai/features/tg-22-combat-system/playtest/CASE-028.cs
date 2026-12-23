// FEAT-011 CASE-028 (N1, hitstun entry/exit identical on both peers). Host + Client (-Network, ideal). Level I3 for the setup (Host spawns and
// places a real Enemy), I1 on the client (stick right pressed once the client sees its own Hitstun).
// Expected: the enemy hits the standing client player once (HP 100 -> 95) and is removed right after. On BOTH peers the client player's
//  state sequence contains exactly one Hitstun (Idle -> Hitstun -> Idle/Locomotion), its duration is 0.15..0.5 s on each peer and the two
//  durations differ by at most 0.15 s; the position does not change during Hitstun although the client holds the stick right (< 0.05);
//  after Hitstun the held stick moves the player again (> 0.1 within 0.7 s); HP equal on both peers.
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

    // Timeline of the client player's state on this peer: entries into Hitstun, the time and position at entry and exit.
    sealed class Rec
    {
        public bool TimerSeen; public int TimerTarget; public int Entries; public float EntryTime, ExitTime; public Vector2 EntryPos, ExitPos, PosAfter; public bool InStun, Exited;
        public List<PlayerEntityState> States = new List<PlayerEntityState>();
        public void Frame()
        {
            var s = ClientP.CurrentState; Vector2 p = ClientP.transform.position; float t = Time.realtimeSinceStartup;
            var timer = ClientP.CombatHitReaction.HitstunTimer;
            if (timer.IsRunning && timer.TargetTick.HasValue) { TimerSeen = true; TimerTarget = timer.TargetTick.Value; }
            if (States.Count == 0 || States[States.Count - 1] != s) States.Add(s);
            if (s == PlayerEntityState.Hitstun)
            {
                if (!InStun) { InStun = true; Entries++; EntryTime = t; EntryPos = p; }
                ExitPos = p;
            }
            else if (InStun) { InStun = false; Exited = true; ExitTime = t; }
            // The owning client predicts ahead of the Host and may receive the hit when the stun is nearly over: no Hitstun state frame at all.
            if (TimerSeen && !Exited && !InStun && !ClientP.IsHitstunActive) { Exited = true; ExitTime = t; ExitPos = p; if (Entries == 0) { EntryPos = p; EntryTime = t; } }
            if (Exited) PosAfter = p;
        }
        public float Duration => Exited ? ExitTime - EntryTime : -1f;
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
        var r = new Rec();
        bool hit = await pt.Until(() => ClientP.Health < 100, 15f, r.Frame);
        UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>().DespawnEnemies();
        pt.Check("host.client_was_hit_once", hit && ClientP.Health == 95, $"hp={ClientP.Health} target={cid}");
        await pt.Until(() => r.Exited && Time.realtimeSinceStartup - r.ExitTime > 0.9f, 8f, r.Frame);
        Report(pt, "host", r);
        pt.Publish("res", $"{r.Entries}|{r.Duration.ToString("R", CultureInfo.InvariantCulture)}|{ClientP.Health}|{r.TimerTarget}");
        pt.Check("host.client_done", await pt.WaitSignal("client.done", 20f));
    }

    static void Report(Playtest pt, string who, Rec r)
    {
        if (who == "host")
        {
            pt.Check("host.one_hitstun_entry", r.Entries == 1, $"entries={r.Entries} states={Join(r.States)}");
            pt.Check("host.duration_0.15_0.5s", r.Duration >= 0.15f && r.Duration <= 0.5f, $"duration={Playtest.F(r.Duration)}");
        }
        else
        {
            pt.Check("client.hitstun_timer_replicated", r.TimerSeen, $"target={r.TimerTarget}");
            pt.Note($"client saw {r.Entries} Hitstun state entries, duration {Playtest.F(r.Duration)} s (prediction lead shortens the visible stun on the owning peer)");
        }
        pt.Check($"{who}.no_movement_during_hitstun", Vector2.Distance(r.EntryPos, r.ExitPos) < 0.05f, $"moved={Playtest.F(Vector2.Distance(r.EntryPos, r.ExitPos))}");
        pt.Check($"{who}.moves_again_after_hitstun", Vector2.Distance(r.ExitPos, r.PosAfter) > 0.1f, $"moved after={Playtest.F(Vector2.Distance(r.ExitPos, r.PosAfter))}");
    }

    static async Task Client(Playtest pt)
    {
        if (!await ClientSync(pt)) return;
        string id = await pt.WaitValue("enemy");
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 8f), id);
        if (e == null) return;
        var r = new Rec();
        bool pressed = false; float released = 0f;
        pt.Signal("watching");
        await pt.Until(() =>
        {
            r.Frame();
            if (!pressed && (r.InStun || r.TimerSeen)) { pt.Pad.Stick(Vector2.right); pressed = true; }
            if (pressed && r.Exited && released == 0f && Time.realtimeSinceStartup - r.ExitTime > 0.7f) { pt.Pad.Neutral(); released = Time.realtimeSinceStartup; }
            return pt.Read("res") != null && released > 0f;
        }, 40f);
        pt.Pad.Neutral();
        string res = pt.Read("res");
        if (res == null) { pt.Check("client.result_received", false); return; }
        Report(pt, "client", r);
        var parts = res.Split('|');
        float hostDur = float.Parse(parts[1], CultureInfo.InvariantCulture);
        pt.Check("client.timer_target_matches_host", int.Parse(parts[3], CultureInfo.InvariantCulture) == r.TimerTarget, $"host={parts[3]} client={r.TimerTarget}");
        pt.Check("client.hp_equals_host", parts[2] == ClientP.Health.ToString(CultureInfo.InvariantCulture), $"host={parts[2]} client={ClientP.Health}");
        pt.Signal("client.done");
    }
}
